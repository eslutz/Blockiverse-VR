using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Blockiverse.Persistence;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    // ADR 0013 step 3: the frontier streams around a focus point, and edits survive
    // a column being dropped and generated again.
    public sealed class FrontierStreamerEditModeTests
    {
        const int Seed = 6401;

        static VoxelWorld CoreWorld() => new VoxelWorld(new WorldBounds(64, 128, 64), 16, Seed,
            TerrainRevision.GradedSettlements);

        // Exercise the production generator, but choose the exact frame when
        // the worker starts, including late jobs from a world just retired.
        sealed class ControlledJobs : TaskScheduler
        {
            readonly List<Task> tasks = new();
            protected override void QueueTask(Task task) => tasks.Add(task);
            protected override IEnumerable<Task> GetScheduledTasks() => tasks;
            protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => false;
            public void Finish(int index)
            {
                var task = tasks[index];
                tasks.RemoveAt(index);
                TryExecuteTask(task);
                Assert.That(task.IsCanceled || task.Status == TaskStatus.RanToCompletion, Is.True);
            }
        }

        [Test]
        public void ADelayedRetiredJobCannotReplaceTheReturningColumnsLatestEdits()
        {
            var world = CoreWorld();
            var jobs = new ControlledJobs();
            var streamer = new FrontierStreamer(world, Seed, jobs) { ViewChunks = 0 };
            var focus = new BlockPosition(-8, 100, 8);
            int publications = 0;
            streamer.ColumnLoaded += (_, _) => publications++;
            streamer.Update(focus);
            streamer.UnloadAll();
            streamer.Update(focus);
            jobs.Finish(1);
            Assert.That(streamer.Update(focus), Is.EqualTo(1));
            for (int x = -16; x < 0; ++x)
            for (int z = 0; z < 16; ++z)
                world.SetBlock(new BlockPosition(x, focus.Y, z), BlockRegistry.Graystone);
            jobs.Finish(0);
            Assert.That(streamer.Update(focus), Is.Zero);
            Assert.That(publications, Is.EqualTo(1));
            streamer.Update(Array.Empty<BlockPosition>(), FrontierStreamer.IdleGraceSeconds);
            Assert.That(world.FrontierColumnCount, Is.Zero);
            streamer.Update(focus);
            jobs.Finish(0);
            // A host edit can arrive after generation but before adoption.
            world.RecordUnloadedChange(focus, BlockRegistry.Glowwick);
            Assert.That(streamer.Update(focus), Is.EqualTo(1));
            Assert.That(world.GetBlock(focus), Is.EqualTo(BlockRegistry.Glowwick));
            Assert.That(world.GetBlock(new BlockPosition(-1, focus.Y, 15)), Is.EqualTo(BlockRegistry.Graystone));
            Assert.That(publications, Is.EqualTo(2));
            streamer.UnloadAll();
        }

        [Test]
        public void TerrainPumpsShareActualWorkTimeAcrossCallsAndAllMakeProgress()
        {
            long clock = 0;
            var budget = new TerrainWorkBudget(1, () => clock);
            var service = new int[3];
            for (int frame = 1; frame <= 12; frame++)
            {
                budget.BeginFrame(frame);
                clock += System.Diagnostics.Stopwatch.Frequency; // unrelated work
                Assert.That(budget.SpentMilliseconds, Is.Zero);
                int admitted = 0;
                foreach (TerrainWorkBudget.Work lane in Enum.GetValues(typeof(TerrainWorkBudget.Work)))
                {
                    budget.BeginFrame(frame); // A second pump must not reset the budget.
                    if (!budget.TryBegin(lane, out var charge)) continue;
                    using (charge)
                        clock += System.Diagnostics.Stopwatch.Frequency;
                    service[(int)lane]++;
                    admitted++;
                }
                Assert.That(admitted, Is.EqualTo(1));
                Assert.That(budget.SpentMilliseconds, Is.EqualTo(1000).Within(0.01));
            }
            CollectionAssert.AreEqual(new[] { 4, 4, 4 }, service);
            budget.BeginFrame(20);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Mesh, out var next), Is.True,
                "An obsolete reservation cannot lock the scheduler after a gap.");
            next.Dispose();
        }

        [Test]
        public void ColumnFramesLeaveHeadroomAndStillAcceptThePlayersEdit()
        {
            long clock = 0;
            long quarterMs = System.Diagnostics.Stopwatch.Frequency / 4000;
            var budget = new TerrainWorkBudget(3, () => clock);
            budget.BeginFrame(1);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Column, out var column), Is.True);
            using (column) clock += 9 * quarterMs;
            budget.BeginFrame(1);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Collider, out _), Is.False);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Mesh, out _), Is.False);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Mesh, out var edit, directEdit: true), Is.True);
            using (edit) clock += 4 * quarterMs;
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Mesh, out _, directEdit: true), Is.False);

            budget.BeginFrame(2);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Collider, out var cook), Is.True);
            using (cook) clock += 9 * quarterMs;
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Column, out _), Is.False);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Mesh, out var mesh), Is.True);
            mesh.Dispose();
            budget.BeginFrame(3);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Mesh, out _), Is.False);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Column, out var deferred), Is.True);
            deferred.Dispose();
        }

        [Test]
        public void ReturningToAColumnCancelsItsRetirementAndReleasesTheReservedTurn()
        {
            var world = CoreWorld();
            var streamer = new FrontierStreamer(world, Seed) { ViewChunks = 0 };
            var focus = new[] { new BlockPosition(-8, 70, 8) };
            streamer.LoadAround(focus[0], 0);
            long clock = 0;
            var budget = new TerrainWorkBudget(1, () => clock);
            budget.BeginFrame(1);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Mesh, out var mesh), Is.True);
            using (mesh) clock += System.Diagnostics.Stopwatch.Frequency;
            streamer.Update(Array.Empty<BlockPosition>(), FrontierStreamer.IdleGraceSeconds, budget);
            Assert.That(world.FrontierColumnCount, Is.EqualTo(1));
            budget.BeginFrame(2);
            streamer.Update(focus, 0, budget);
            Assert.That(world.FrontierColumnCount, Is.EqualTo(1));
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Collider, out var cook), Is.True,
                "Do not stall current footing when the old retirement no longer applies.");
            cook.Dispose();
            streamer.UnloadAll();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WithdrawnCollisionCannotBlockOtherWorkOrRefundAlreadySpentTime(bool beforeFrame)
        {
            long clock = 0;
            var budget = new TerrainWorkBudget(1, () => clock);
            budget.BeginFrame(1);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Mesh, out var mesh), Is.True);
            using (mesh) clock += System.Diagnostics.Stopwatch.Frequency;
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Collider, out _), Is.False);
            if (beforeFrame) budget.Withdraw(TerrainWorkBudget.Work.Collider);
            Assert.That(budget.SpentMilliseconds, Is.EqualTo(1000).Within(.01));
            budget.BeginFrame(2);
            if (!beforeFrame) budget.Withdraw(TerrainWorkBudget.Work.Collider);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Column, out var column), Is.True);
            column.Dispose();
        }

        [Test]
        public void SlowColumnRetirementStopsAfterOneUnitAndKeepsQueuedColumns()
        {
            var world = CoreWorld();
            var streamer = new FrontierStreamer(world, Seed);
            streamer.LoadAround(new BlockPosition(-40, 70, 30), 1);
            int baseline = world.FrontierColumnCount;
            long clock = 0;
            var budget = new TerrainWorkBudget(1, () => clock);
            streamer.ColumnUnloaded += (_, _) => clock += System.Diagnostics.Stopwatch.Frequency;
            for (int frame = 1; frame <= baseline; frame++)
            {
                budget.BeginFrame(frame);
                streamer.Update(Array.Empty<BlockPosition>(), FrontierStreamer.IdleGraceSeconds, budget);
                streamer.Update(Array.Empty<BlockPosition>(), 0, budget);
                Assert.That(world.FrontierColumnCount, Is.EqualTo(baseline - frame));
            }
        }

        [Test]
        public void ObsoleteColumnsNeverPublishAfterFocusChangesOrTeardown()
        {
            var world = CoreWorld();
            var jobs = new ControlledJobs();
            var streamer = new FrontierStreamer(world, Seed, jobs) { ViewChunks = 0 };
            var visited = new List<(int, int)>();
            streamer.ColumnLoaded += (x, z) => visited.Add((x, z));
            var oldFocus = new[] { new BlockPosition(-40, 70, 30) };
            var newFocus = new[] { new BlockPosition(100, 70, 8) };
            long clock = 0;
            var budget = new TerrainWorkBudget(1, () => clock);
            budget.BeginFrame(1);
            Assert.That(budget.TryBegin(TerrainWorkBudget.Work.Mesh, out var charge), Is.True);
            using (charge)
                clock += System.Diagnostics.Stopwatch.Frequency;
            streamer.Update(oldFocus, 0, budget);
            Assert.That(streamer.Busy, Is.True);
            streamer.UnloadAll();
            Assert.That(streamer.Busy, Is.False);
            streamer.Update(oldFocus, 0, budget);
            jobs.Finish(0);
            jobs.Finish(0);
            Assert.That(streamer.AwaitingAdoption, Is.True);
            Assert.That(streamer.Update(oldFocus, 0, budget), Is.Zero);
            Assert.That(streamer.AwaitingAdoption, Is.True, "Budget rejection must preserve completed work.");
            streamer.Update(newFocus, 0, budget);
            Assert.That(world.FrontierColumnCount, Is.Zero);
            jobs.Finish(0);
            budget.BeginFrame(2);
            streamer.Update(newFocus, 0, budget);
            CollectionAssert.AreEqual(new[] { (6, 0) }, visited);
            Assert.That(world.Contains(oldFocus[0]), Is.False);
            Assert.That(world.GetBlock(new BlockPosition(100, 0, 8)), Is.EqualTo(BlockRegistry.Deepmantle));
            streamer.UnloadAll();
        }

        [Test]
        public void SynchronousLandingPublishesOnlyOnceDuringBackgroundGeneration()
        {
            var world = CoreWorld();
            var streamer = new FrontierStreamer(world, Seed) { ViewChunks = 0 };
            var focus = new BlockPosition(-40, 70, 30);
            int publications = 0;
            streamer.ColumnLoaded += (_, _) => publications++;
            streamer.Update(focus);
            streamer.LoadNow(-3, 1);
            world.SetBlock(focus, BlockRegistry.Glowwick);
            for (int i = 0; i < 2000 && streamer.Busy; i++)
            {
                streamer.Update(focus);
                System.Threading.Thread.Sleep(1);
            }
            Assert.That(streamer.Busy, Is.False);
            Assert.That(publications, Is.EqualTo(1));
            Assert.That(world.GetBlock(focus), Is.EqualTo(BlockRegistry.Glowwick));
            streamer.UnloadAll();
        }

        [Test]
        public void CancelledGenerationDoesNotWriteToTheScratchColumn()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            var generator = new FrontierGenerator(Seed, world.Bounds.Height);
            Assert.Throws<OperationCanceledException>(() =>
                generator.Generate(world, -1, 0, new System.Threading.CancellationToken(true)));
            Assert.That(world.GetBlock(new BlockPosition(-16, 0, 0)), Is.EqualTo(BlockRegistry.Air));
        }

        [Test]
        public void StationaryDemandIsCachedAndEmptyServersReleaseGraduallyWithoutLosingChanges()
        {
            var world = CoreWorld();
            var streamer = new FrontierStreamer(world, Seed) { ViewChunks = 1 };
            var head = new BlockPosition(-8, 70, 8);
            streamer.LoadAround(head, 1);
            world.SetBlock(head, BlockRegistry.Glowwick);
            for (int i = 0; i < 100; i++) streamer.Update(head);
            Assert.That(streamer.DemandRebuilds, Is.EqualTo(1));
            var empty = Array.Empty<BlockPosition>();
            int loaded = world.FrontierColumnCount;
            streamer.Update(empty, 1);
            Assert.That(world.FrontierColumnCount, Is.EqualTo(loaded));
            streamer.Update(empty, FrontierStreamer.IdleGraceSeconds);
            Assert.That(world.FrontierColumnCount, Is.EqualTo(loaded - 2));
            for (int i = 0; i < 100; i++) streamer.Update(empty, 1);
            Assert.That(world.FrontierColumnCount, Is.Zero);
            Assert.That(streamer.DemandRebuilds, Is.EqualTo(2));
            streamer.LoadNow(-1, 0);
            Assert.That(world.GetBlock(head), Is.EqualTo(BlockRegistry.Glowwick));
            streamer.UnloadAll();
        }

        [Test]
        public void LoadsAroundTheFocusAndKeepsEditsAcrossAReload()
        {
            var world = CoreWorld();
            var streamer = new FrontierStreamer(world, Seed);
            var loaded = new List<(int, int)>();
            var dropped = new List<(int, int)>();
            streamer.ColumnLoaded += (x, z) => loaded.Add((x, z));
            streamer.ColumnUnloaded += (x, z) => dropped.Add((x, z));

            streamer.LoadAround(new BlockPosition(-8, 70, 8), 1);
            // Columns (0, 0) and (0, 1) are the core and never frontier; (0, -1) lies past its edge.
            Assert.That(loaded, Is.EquivalentTo(new[] { (-2, -1), (-1, -1), (0, -1), (-2, 0), (-1, 0), (-2, 1), (-1, 1) }));
            Assert.That(world.FrontierColumnCount, Is.EqualTo(7));

            var generator = new FrontierGenerator(Seed, world.Bounds.Height);
            int x = -8, z = 8, surface = generator.SurfaceY(x, z);
            var top = new BlockPosition(x, surface, z);
            Assert.That(world.GetBlock(top), Is.Not.EqualTo(BlockRegistry.Air), "the column is generated");
            Assert.That(world.GetBlock(new BlockPosition(x, 0, z)), Is.EqualTo(BlockRegistry.Deepmantle));

            world.SetBlock(top, BlockRegistry.Bedroll);
            world.SetBlock(new BlockPosition(x, surface - 3, z), BlockRegistry.Air);

            streamer.ViewChunks = 1;
            for (int i = 0; i < 4; i++) streamer.Update(new BlockPosition(2000, 70, 2000));
            streamer.UnloadAll();
            Assert.That(dropped, Has.Member((-1, 0)));
            Assert.That(world.Contains(top), Is.False);

            streamer.LoadNow(-1, 0);
            Assert.That(world.GetBlock(top), Is.EqualTo(BlockRegistry.Bedroll), "the edit came back");
            Assert.That(world.GetBlock(new BlockPosition(x, surface - 3, z)), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.HasBlockChange(top), Is.True);
        }

        [Test]
        public void UpdateStreamsInTheBackgroundAndStopsAtTheLimit()
        {
            var world = CoreWorld();
            var streamer = new FrontierStreamer(world, Seed) { ViewChunks = 1 };
            var focus = new BlockPosition(-40, 70, 30);
            for (int i = 0; i < 2000 && (streamer.Busy || world.FrontierColumnCount < 5); i++)
            {
                streamer.Update(focus);
                System.Threading.Thread.Sleep(1);
            }
            // A round view: the focus column and its four neighbours.
            Assert.That(world.FrontierColumnCount, Is.EqualTo(5));

            int edge = world.Bounds.Width / 2 + FrontierStreamer.LimitBlocks;
            Assert.That(streamer.Allows((edge - 16) / 16, 0), Is.True, "the last column inside the limit");
            Assert.That(streamer.Allows(edge / 16, 0), Is.False, "past the limit");
            Assert.That(streamer.PastLimit(edge, 0), Is.True);
            Assert.That(streamer.PastLimit(edge - 1, 0), Is.False);
            Assert.That(streamer.Allows(1, 1), Is.False, "the core is never frontier");
        }

        [Test]
        public void SkyLightCoversLoadedFrontierColumns()
        {
            var world = CoreWorld();
            var sky = new VoxelSkyLightMap(world, BlockRegistry.Default);
            var streamer = new FrontierStreamer(world, Seed);
            streamer.ColumnLoaded += sky.LoadColumn;
            streamer.LoadNow(-1, 2);

            int x = -5, z = 40, surface = new FrontierGenerator(Seed, 128).SurfaceY(x, z);
            Assert.That(sky.HasSkyAccess(new BlockPosition(x, 120, z)), Is.True);
            Assert.That(sky.SkyTransmittance(new BlockPosition(x, 2, z)), Is.EqualTo(0f), "deep underground is dark");

            var roof = new BlockPosition(x, 110, z);
            world.SetBlock(roof, BlockRegistry.Graystone);
            Assert.That(sky.ApplyChange(new BlockChange(roof, BlockRegistry.Air, BlockRegistry.Graystone), out _, out int newTop), Is.True);
            Assert.That(newTop, Is.EqualTo(110));
            Assert.That(sky.HasSkyAccess(new BlockPosition(x, surface + 1, z)), Is.False);
        }

        [Test]
        public void FrontierChunksMeshAndMarkTheirNeighbours()
        {
            var world = CoreWorld();
            var sky = new VoxelSkyLightMap(world, BlockRegistry.Default);
            var queue = new ChunkRebuildQueue(world, sky);
            var streamer = new FrontierStreamer(world, Seed);
            streamer.ColumnLoaded += sky.LoadColumn;
            streamer.LoadNow(-1, 1);

            int surface = new FrontierGenerator(Seed, 128).SurfaceY(-8, 24);
            var chunk = new ChunkCoordinate(-1, surface / 16, 1);
            Assert.That(world.IsChunkEmpty(chunk), Is.False);
            var mesh = ChunkMeshBuilder.Build(world, BlockRegistry.Default, chunk, out _, out _, sky, null);
            Assert.That(mesh.FaceCount, Is.GreaterThan(0), "the frontier surface has faces");

            queue.MarkColumn(-1, 1);
            var dirty = new List<ChunkCoordinate>();
            queue.DrainDirtyChunks(dirty, int.MaxValue);
            Assert.That(dirty, Has.Member(chunk));
            Assert.That(dirty, Has.Member(new ChunkCoordinate(0, surface / 16, 1)), "the core edge beside it is refreshed");
            Assert.That(dirty, Has.No.Member(new ChunkCoordinate(-2, surface / 16, 1)), "an unloaded column is not");

            // An edit at the frontier marks frontier chunks, not clamped core ones.
            var edit = new BlockPosition(-8, surface, 24);
            world.SetBlock(edit, BlockRegistry.Air);
            dirty.Clear();
            queue.DrainDirtyChunks(dirty, int.MaxValue);
            Assert.That(dirty, Has.Member(chunk));
            queue.Detach();
        }

        [Test]
        public void FrontierEditsSaveAndComeBackWhenTheirColumnLoads()
        {
            var world = CoreWorld();
            var streamer = new FrontierStreamer(world, Seed);
            streamer.LoadNow(-1, 0);
            streamer.LoadNow(-19, -19);
            var generator = new FrontierGenerator(Seed, 128);
            int surface = generator.SurfaceY(-8, 8);
            var placed = new BlockPosition(-8, surface + 1, 8);
            var dug = new BlockPosition(-8, surface - 3, 8);
            BlockId before = world.GetBlock(dug);
            var far = new BlockPosition(-300, generator.SurfaceY(-300, -300) + 1, -300);
            world.SetBlock(placed, BlockRegistry.Graystone);
            world.SetBlock(dug, BlockRegistry.Air);
            world.SetBlock(far, BlockRegistry.Glowwick);

            string path = Path.Combine(Path.GetTempPath(), "bv-frontier-" + Guid.NewGuid().ToString("N") + ".vxlworld");
            try
            {
                var service = new WorldSaveService();
                service.Save(path, "frontier", world);
                string[] regions = Directory.GetFiles(Path.Combine(path, "dimensions", "main", "regions"), "*.vxlr");
                Assert.That(Array.ConvertAll(regions, Path.GetFileName), Is.EquivalentTo(new[] { "r.-1.0.vxlr", "r.-1.-1.vxlr" }));

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                var loaded = CoreWorld();
                result.ApplyTo(loaded, preserveLoadedBlockChanges: true);
                Assert.That(loaded.Contains(placed), Is.False, "nothing is streamed yet");
                Assert.That(loaded.HasBlockChange(placed) && loaded.HasBlockChange(dug) && loaded.HasBlockChange(far), Is.True);

                var again = new FrontierStreamer(loaded, Seed);
                again.LoadNow(-1, 0);
                Assert.That(loaded.GetBlock(placed), Is.EqualTo(BlockRegistry.Graystone));
                Assert.That(loaded.GetBlock(dug), Is.EqualTo(BlockRegistry.Air));
                BlockChange digging = default;
                foreach (var change in loaded.GetChangedBlocks())
                    if (change.Position == dug) digging = change;
                Assert.That(digging.PreviousBlock, Is.EqualTo(before), "the regenerated block replaces the placeholder");

                // Putting the original block back is no longer an edit at all.
                loaded.SetBlock(dug, before);
                Assert.That(loaded.HasBlockChange(dug), Is.False);
                again.LoadNow(-19, -19);
                Assert.That(loaded.GetBlock(far), Is.EqualTo(BlockRegistry.Glowwick));
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            }
        }

        // Step 6: the host simulates the frontier and broadcasts what changed; a client that
        // loaded the column later, and never simulates it, ends up with the same blocks.
        [Test]
        public void ClientMirrorsTheHostsFrontierSimulation()
        {
            var host = CoreWorld();
            var client = CoreWorld();
            client.SimulatesFrontier = false;
            var hostStream = new FrontierStreamer(host, Seed);
            var clientStream = new FrontierStreamer(client, Seed);
            var wire = new List<BlockChange>();
            host.BlockChanged += change => { if (!host.Bounds.Contains(change.Position)) wire.Add(change); };

            void Deliver()
            {
                foreach (var change in wire)
                {
                    if (client.Contains(change.Position)) client.SetBlock(change.Position, change.NewBlock);
                    else client.RecordUnloadedChange(change.Position, change.NewBlock);
                }
                wire.Clear();
            }

            hostStream.LoadNow(-1, 0);
            var generator = new FrontierGenerator(Seed, 128);
            int x = -9, z = 6, surface = generator.SurfaceY(x, z);
            var soil = new BlockPosition(x, surface, z);
            var sapling = new BlockPosition(x, surface + 1, z);
            host.SetBlock(soil, BlockRegistry.MeadowTurf);
            host.SetBlock(sapling, BlockRegistry.Sapling);
            var lone = new BlockPosition(-3, surface + 6, 12);
            host.SetBlock(lone, BlockRegistry.Leafmoss);

            var hostTrees = new VegetationService();
            var clientTrees = new VegetationService();
            hostTrees.TrackSapling(sapling);
            clientTrees.TrackSapling(sapling);
            hostTrees.MarkLeafDecayCandidate(lone);
            clientTrees.MarkLeafDecayCandidate(lone);

            for (int t = 0; t < 400; t++)
            {
                if (t == 150)
                {
                    clientStream.LoadNow(-1, 0);
                    Deliver();
                }
                hostTrees.TickSapling(host, 100);
                hostTrees.TickLeafDecay(host, 100);
                clientTrees.TickSapling(client, 100);
                clientTrees.TickLeafDecay(client, 100);
                if (t > 150) Deliver();
            }
            Deliver();

            Assert.That(host.GetBlock(sapling), Is.Not.EqualTo(BlockRegistry.Sapling), "the host grew the sapling");
            int differences = 0;
            for (int y = 0; y < 128; y++)
            for (int zz = 0; zz < 16; zz++)
            for (int xx = -16; xx < 0; xx++)
            {
                var p = new BlockPosition(xx, y, zz);
                if (host.GetBlock(p) != client.GetBlock(p)) differences++;
            }
            Assert.That(differences, Is.Zero);
        }

        [Test]
        public void LimitBoundsSavedPositions()
        {
            var bounds = new WorldBounds(64, 128, 64);
            Assert.That(bounds.WithinLimit(new BlockPosition(32 - 8192, 0, 32 + 8191)), Is.True);
            Assert.That(bounds.WithinLimit(new BlockPosition(32 - 8193, 0, 0)), Is.False);
            Assert.That(bounds.WithinLimit(new BlockPosition(0, 128, 0)), Is.False);
        }
    }
}
