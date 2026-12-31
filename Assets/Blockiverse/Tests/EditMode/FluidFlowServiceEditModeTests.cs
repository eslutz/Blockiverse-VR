using System.Collections.Generic;
using System.Reflection;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class FluidFlowServiceEditModeTests
    {
        // ── FluidBlocks classification ────────────────────────────────────────

        [Test]
        public void FluidBlocksClassifyFamiliesAndCanonicalBehavior()
        {
            // Source/flow ids map onto their family and back.
            foreach (FluidFamily family in new[] { FluidFamily.Freshwater, FluidFamily.Brine, FluidFamily.Emberflow })
            {
                Assert.That(FluidBlocks.IsSource(FluidBlocks.SourceOf(family)), Is.True);
                Assert.That(FluidBlocks.IsFlow(FluidBlocks.FlowOf(family)), Is.True);
                Assert.That(FluidBlocks.TryGetFamily(FluidBlocks.SourceOf(family), out FluidFamily fromSource), Is.True);
                Assert.That(fromSource, Is.EqualTo(family));
                Assert.That(FluidBlocks.TryGetFamily(FluidBlocks.FlowOf(family), out FluidFamily fromFlow), Is.True);
                Assert.That(fromFlow, Is.EqualTo(family));
                Assert.That(FluidBlocks.IsFluid(FluidBlocks.SourceOf(family)), Is.True);
                Assert.That(FluidBlocks.IsFluid(FluidBlocks.FlowOf(family)), Is.True);
            }

            Assert.That(FluidBlocks.IsFluid(BlockRegistry.Graystone), Is.False);
            Assert.That(FluidBlocks.TryGetFamily(BlockRegistry.Air, out _), Is.False);

            // Drinkable/irrigating water covers the source and its flowing cells, nothing else.
            Assert.That(FluidBlocks.IsFreshwater(BlockRegistry.Freshwater), Is.True);
            Assert.That(FluidBlocks.IsFreshwater(BlockRegistry.FreshwaterFlow), Is.True);
            Assert.That(FluidBlocks.IsFreshwater(BlockRegistry.Brine), Is.False);
            Assert.That(FluidBlocks.IsFreshwater(BlockRegistry.Emberflow), Is.False);

            // §5.4 fluid behavior table.
            Assert.That(FluidBlocks.FlowDistance(FluidFamily.Freshwater), Is.EqualTo(10));
            Assert.That(FluidBlocks.FlowDistance(FluidFamily.Brine), Is.EqualTo(8));
            Assert.That(FluidBlocks.FlowDistance(FluidFamily.Emberflow), Is.EqualTo(4));
            Assert.That(FluidBlocks.TickCadence(FluidFamily.Freshwater), Is.EqualTo(5));
            Assert.That(FluidBlocks.TickCadence(FluidFamily.Brine), Is.EqualTo(6));
            Assert.That(FluidBlocks.TickCadence(FluidFamily.Emberflow), Is.EqualTo(12));
        }

        // ── Flow simulation ───────────────────────────────────────────────────

        [Test]
        public void FreshwaterSourceSpreadsOnItsCadenceToItsFlowDistance()
        {
            VoxelWorld world = CreateFlooredWorld();
            FluidFlowService service = CreateWiredService(world);
            var source = new BlockPosition(16, 1, 16);
            world.SetBlock(source, BlockRegistry.Freshwater);

            service.Tick(world, 4);
            Assert.That(world.GetBlock(new BlockPosition(17, 1, 16)), Is.EqualTo(BlockRegistry.Air),
                "No spread before the §5.4 freshwater cadence (every 5 ticks).");

            service.Tick(world, 5);
            Assert.That(world.GetBlock(new BlockPosition(17, 1, 16)), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            Assert.That(world.GetBlock(new BlockPosition(15, 1, 16)), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            Assert.That(world.GetBlock(new BlockPosition(16, 1, 17)), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            Assert.That(world.GetBlock(new BlockPosition(16, 1, 15)), Is.EqualTo(BlockRegistry.FreshwaterFlow));

            // Let the pool spread out fully, then verify the §5.4 horizontal span: the source
            // plus its flowing cells cover 10 blocks; the 11th cell stays dry.
            service.Tick(world, 65);
            Assert.That(world.GetBlock(new BlockPosition(16 + 9, 1, 16)), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            Assert.That(world.GetBlock(new BlockPosition(16 + 10, 1, 16)), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.GetBlock(new BlockPosition(16 - 9, 1, 16)), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            Assert.That(world.GetBlock(new BlockPosition(16 - 10, 1, 16)), Is.EqualTo(BlockRegistry.Air));
        }

        [Test]
        public void MidairSourcePoursASingleColumnAndPoolsFromTheLanding()
        {
            VoxelWorld world = CreateFlooredWorld();
            FluidFlowService service = CreateWiredService(world);
            var source = new BlockPosition(16, 5, 16);
            world.SetBlock(source, BlockRegistry.Freshwater);

            service.Tick(world, 5);
            Assert.That(world.GetBlock(new BlockPosition(16, 4, 16)), Is.EqualTo(BlockRegistry.FreshwaterFlow),
                "Fall-first: air below means the fluid pours down before spreading sideways.");
            Assert.That(world.GetBlock(new BlockPosition(17, 5, 16)), Is.EqualTo(BlockRegistry.Air));

            // Land and fully spread the floor pool.
            service.Tick(world, 80);

            // The source keeps feeding its column instead of fanning out at altitude.
            Assert.That(world.GetBlock(new BlockPosition(17, 5, 16)), Is.EqualTo(BlockRegistry.Air),
                "A fed column never spreads sideways in midair.");

            // The landing restarts the full horizontal budget: the floor pool spans 9 cells out
            // from the landing column even though the source sits far above the floor.
            Assert.That(world.GetBlock(new BlockPosition(16 + 9, 1, 16)), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            Assert.That(world.GetBlock(new BlockPosition(16 + 10, 1, 16)), Is.EqualTo(BlockRegistry.Air));
        }

        [Test]
        public void FlowRetractsFullyWhenItsSourceIsRemoved()
        {
            VoxelWorld world = CreateFlooredWorld();
            FluidFlowService service = CreateWiredService(world);
            var source = new BlockPosition(16, 1, 16);
            world.SetBlock(source, BlockRegistry.Freshwater);
            service.Tick(world, 70);

            Assert.That(CountBlocks(world, BlockRegistry.FreshwaterFlow), Is.GreaterThan(0));

            // Mining the source drops the support gradient; the pool retracts outward-in.
            world.SetBlock(source, BlockRegistry.Air);
            service.Tick(world, 170);

            Assert.That(CountBlocks(world, BlockRegistry.FreshwaterFlow), Is.Zero,
                "Flowing cells retract once their source support is gone.");
            Assert.That(service.ActiveCellCount, Is.Zero,
                "A drained pool settles the simulation back to idle.");
        }

        [Test]
        public void FreshwaterQuenchesAdjacentEmberflowSourcesIntoBlackBasalt()
        {
            VoxelWorld world = CreateFlooredWorld();
            FluidFlowService service = CreateWiredService(world);
            world.SetBlock(new BlockPosition(10, 1, 16), BlockRegistry.Emberflow);
            world.SetBlock(new BlockPosition(12, 1, 16), BlockRegistry.Freshwater);

            // Step 1 (tick 5): water spreads to x=11. Step 2 (tick 10): the new flow cell
            // touches the emberflow source and quenches it (§5.4).
            service.Tick(world, 10);

            Assert.That(world.GetBlock(new BlockPosition(10, 1, 16)), Is.EqualTo(BlockRegistry.BlackBasalt));
        }

        [Test]
        public void EmberflowBurnsAdjacentFlammableBlocksAway()
        {
            VoxelWorld world = CreateFlooredWorld();
            FluidFlowService service = CreateWiredService(world);
            world.SetBlock(new BlockPosition(15, 1, 16), BlockRegistry.BranchwoodLog);
            world.SetBlock(new BlockPosition(17, 1, 16), BlockRegistry.Leafmoss);
            world.SetBlock(new BlockPosition(16, 1, 15), BlockRegistry.WorkPlank);
            world.SetBlock(new BlockPosition(16, 1, 17), BlockRegistry.Thornbrush);
            world.SetBlock(new BlockPosition(16, 1, 16), BlockRegistry.Emberflow);

            // 80 emberflow steps; every flammable neighbour rolls the deterministic 25%
            // per-step ignition chance, so this seeded run burns all four away.
            service.Tick(world, 12 * 80);

            Assert.That(world.GetBlock(new BlockPosition(15, 1, 16)), Is.Not.EqualTo(BlockRegistry.BranchwoodLog));
            Assert.That(world.GetBlock(new BlockPosition(17, 1, 16)), Is.Not.EqualTo(BlockRegistry.Leafmoss));
            Assert.That(world.GetBlock(new BlockPosition(16, 1, 15)), Is.Not.EqualTo(BlockRegistry.WorkPlank));
            Assert.That(world.GetBlock(new BlockPosition(16, 1, 17)), Is.Not.EqualTo(BlockRegistry.Thornbrush));
        }

        // ── Lockstep guarantees ───────────────────────────────────────────────

        [Test]
        public void FlowSimulationIsIndependentOfTickBatching()
        {
            VoxelWorld worldA = CreateInteractionScenario(out FluidFlowService serviceA);
            VoxelWorld worldB = CreateInteractionScenario(out FluidFlowService serviceB);

            // Peer A advances one tick at a time; peer B receives the same ticks in ragged
            // batches (frame hitches). Both must produce the identical world.
            for (long tick = 1; tick <= 240; tick++)
                serviceA.Tick(worldA, tick);

            foreach (long tick in new long[] { 4, 11, 12, 13, 24, 39, 60, 61, 120, 239, 240 })
                serviceB.Tick(worldB, tick);

            AssertWorldsMatch(worldA, worldB);
        }

        [Test]
        public void ConfigureRebuiltServiceMatchesContinuouslyRunService()
        {
            VoxelWorld worldA = CreateFlooredWorld();
            FluidFlowService serviceA = CreateWiredService(worldA);
            VoxelWorld worldB = CreateFlooredWorld();
            var initialB = new FluidFlowService();
            initialB.Configure(worldB, seed: 1, worldTick: 0);
            FluidFlowService currentB = initialB;
            // Late-join style rewiring: the lambda always routes to the current service.
            worldB.BlockChanged += change => currentB.OnBlockChanged(worldB, change);

            var source = new BlockPosition(16, 4, 16);
            worldA.SetBlock(source, BlockRegistry.Freshwater);
            worldB.SetBlock(source, BlockRegistry.Freshwater);
            serviceA.Tick(worldA, 60);
            initialB.Tick(worldB, 60);

            // Peer B reconstructs its simulation from the synced world alone (late joiner /
            // loaded save): a fresh Configure must recover identical flow bookkeeping.
            var lateJoiner = new FluidFlowService();
            lateJoiner.Configure(worldB, seed: 1, worldTick: 60);
            currentB = lateJoiner;

            worldA.SetBlock(source, BlockRegistry.Air);
            worldB.SetBlock(source, BlockRegistry.Air);
            serviceA.Tick(worldA, 200);
            lateJoiner.Tick(worldB, 200);

            AssertWorldsMatch(worldA, worldB);
            Assert.That(lateJoiner.ActiveCellCount, Is.EqualTo(serviceA.ActiveCellCount));
        }

        [Test]
        public void ConfigureReactivatesWalledInReactingCellsMatchingTheContinuousSim()
        {
            // Regression: a Configure-rebuilt sim (save load / late-join) must re-activate cells
            // whose only action is a reaction (emberflow igniting a flammable, freshwater
            // quenching an emberflow source) even when they have NO air neighbor — otherwise the
            // rebuilt peer leaves them dormant and diverges from the continuously-run host.

            // Peer A (continuous): build the walled-in emberflow + flammable by editing through
            // the wired service, so OnBlockChanged activates the emberflow cell.
            VoxelWorld worldA = CreateFlooredWorld();
            FluidFlowService serviceA = CreateWiredService(worldA, seed: 3);
            BuildWalledEmberflowAdjacentToFlammable(worldA, trackChange: true);

            // Peer B (rebuilt): build the identical final state silently, then Configure fresh.
            VoxelWorld worldB = CreateFlooredWorld();
            BuildWalledEmberflowAdjacentToFlammable(worldB, trackChange: false);
            var serviceB = new FluidFlowService();
            serviceB.Configure(worldB, seed: 3, worldTick: 0);

            serviceA.Tick(worldA, 12 * 200);
            serviceB.Tick(worldB, 12 * 200);

            // The scenario must actually fire on the continuous peer (the flammable burns),
            // otherwise the test would pass trivially without exercising the activation gap.
            Assert.That(worldA.GetBlock(new BlockPosition(17, 1, 16)), Is.Not.EqualTo(BlockRegistry.BranchwoodLog),
                "Continuous peer should have ignited the walled-in flammable.");
            AssertWorldsMatch(worldA, worldB);
        }

        [Test]
        public void LiveFlowLevelsImproveWhenNewSourceCreatesBetterSupportPath()
        {
            VoxelWorld liveWorld = CreateFlooredWorld();
            FluidFlowService live = CreateWiredService(liveWorld);
            var originalSource = new BlockPosition(8, 1, 8);
            var newSource = new BlockPosition(14, 1, 8);
            var improvedNeighbor = new BlockPosition(13, 1, 8);

            liveWorld.SetBlock(originalSource, BlockRegistry.Freshwater);
            live.Tick(liveWorld, 80);
            Assert.That(liveWorld.GetBlock(improvedNeighbor), Is.EqualTo(BlockRegistry.FreshwaterFlow));

            liveWorld.SetBlock(newSource, BlockRegistry.Freshwater);

            var rebuilt = new FluidFlowService();
            rebuilt.Configure(liveWorld, seed: 1, worldTick: 80);

            Assert.That(
                FlowLevel(live, improvedNeighbor),
                Is.EqualTo(FlowLevel(rebuilt, improvedNeighbor)),
                "Live level bookkeeping must converge to the same best support path Configure reconstructs.");
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        [TestCase(FluidFamily.Emberflow)]
        public void FlowsFavorAnOpenDropUntilItsFloorIsSealed(FluidFamily family)
        {
            VoxelWorld world = CreateFlooredWorld();
            FluidFlowService sim = CreateWiredService(world);
            int cadence = FluidBlocks.TickCadence(family);
            var source = new BlockPosition(16, 2, 16);
            for (int x = 14; x <= 18; x++)
            for (int z = 14; z <= 18; z++)
                if (x != 17 || z != 16)
                    world.SetBlock(new BlockPosition(x, 1, z), BlockRegistry.Graystone);
            var lip = new BlockPosition(17, 2, 16);
            var chute = new BlockPosition(17, 1, 16);
            var back = new BlockPosition(15, 2, 16);
            world.SetBlock(source, FluidBlocks.SourceOf(family));
            sim.Tick(world, cadence);
            Assert.That(world.GetBlock(lip), Is.EqualTo(FluidBlocks.FlowOf(family)));
            Assert.That(world.GetBlock(back), Is.EqualTo(BlockRegistry.Air));
            sim.Tick(world, cadence * 4);
            Assert.That(world.GetBlock(chute), Is.EqualTo(FluidBlocks.FlowOf(family)));
            Assert.That(world.GetBlock(back), Is.EqualTo(BlockRegistry.Air));
            world.SetBlock(chute, BlockRegistry.Graystone);
            sim.Tick(world, cadence * 5);
            Assert.That(world.GetBlock(back), Is.EqualTo(FluidBlocks.FlowOf(family)));
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        [TestCase(FluidFamily.Emberflow)]
        public void PhysicalSurfaceFollowsBothTrianglesAcrossAChunkBoundary(FluidFamily family)
        {
            VoxelWorld world = CreateFlooredWorld();
            FluidFlowService sim = CreateWiredService(world);
            int reach = FluidBlocks.FlowDistance(family);
            var source = new BlockPosition(18 - reach, 1, 15);
            world.SetBlock(source, FluidBlocks.SourceOf(family));
            sim.Tick(world, 120);
            var left = new BlockPosition(15, 1, 15);
            var right = new BlockPosition(16, 1, 15);
            var tail = new BlockPosition(17, 1, 15);
            float rim = FluidSurface.WorldY(world, left, 16, 15.3f);
            Assert.That(FluidSurface.WorldY(world, right, 16, 15.3f), Is.EqualTo(rim).Within(.00001f));
            float depth = FluidSurface.WorldY(world, tail, 17.8f, 15.75f) - 1;
            Assert.That(depth, Is.InRange(.12f, .49f));
            Assert.That(rim, Is.GreaterThan(1 + depth));
            var air = new BlockPosition(17, 2, 15);
            var dry = FluidSubmersion.Sample(world, tail, tail, air, capsuleX: 17.8f, capsuleZ: 15.75f,
                feetY: 1 + depth + .01f, bodyY: 1.9f);
            Assert.That(dry.InFluid, Is.False);
            var wading = FluidSubmersion.Sample(world, tail, tail, air, capsuleX: 17.8f, capsuleZ: 15.75f,
                feetY: 1.02f, bodyY: 1.9f);
            Assert.That(wading.Immersion, Is.EqualTo(FluidImmersion.Feet));
            Assert.That(wading.SurfaceY, Is.EqualTo(1 + depth).Within(.00001f));

            int triangles = 0;
            for (int cx = 1; cx <= 2; cx++)
            {
                ChunkMeshBuilder.Build(world, BlockRegistry.Default, new ChunkCoordinate(cx, 0, 1), out ChunkMeshData mesh);
                for (int i = 0; i < mesh.Triangles.Count; i += 3)
                {
                    var a = mesh.Vertices[mesh.Triangles[i]];
                    var b = mesh.Vertices[mesh.Triangles[i + 1]];
                    var c = mesh.Vertices[mesh.Triangles[i + 2]];
                    if (UnityEngine.Vector3.Cross(b - a, c - a).y <= 0) continue;
                    var center = (a + b + c) / 3;
                    var cell = new BlockPosition((int)center.x, 1, (int)center.z);
                    Assert.That(FluidSurface.WorldY(world, cell, center.x, center.z),
                        Is.EqualTo(center.y).Within(.00001f), $"top at {center}");
                    triangles++;
                }
            }
            Assert.That(triangles, Is.GreaterThanOrEqualTo(reach * 2));
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        [TestCase(FluidFamily.Emberflow)]
        public void RestoringSourceBeforeDrainNotifiesTheNextChunkWithoutReplacingItsCells(FluidFamily family)
        {
            var world = CreateFlooredWorld();
            var sim = CreateWiredService(world);
            var source = new BlockPosition(6, 1, 12);
            var downstream = new BlockPosition(8, 1, 12);
            world.SetBlock(source, FluidBlocks.SourceOf(family));
            sim.Tick(world, 60);
            float height = FluidSurface.WorldY(world, downstream, 8.5f, 12.5f);
            world.SetBlock(source, BlockRegistry.Air);
            Assert.That(world.FlowLevel(downstream), Is.Zero);
            Assert.That(FluidSurface.WorldY(world, downstream, 8.5f, 12.5f), Is.LessThan(height));

            int publishedLevel = 0;
            world.FlowLevelChanged += p =>
            {
                if (p.Equals(downstream))
                    publishedLevel = world.FlowLevel(p);
            };
            world.SetBlock(source, FluidBlocks.SourceOf(family));
            Assert.That(publishedLevel, Is.EqualTo(FluidBlocks.FlowDistance(family) - 2));
            Assert.That(world.GetBlock(downstream), Is.EqualTo(FluidBlocks.FlowOf(family)));
            Assert.That(FluidSurface.WorldY(world, downstream, 8.5f, 12.5f), Is.EqualTo(height));
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        [TestCase(FluidFamily.Emberflow)]
        public void PluggingMiddleSpringKeepsTheNearestFeedOnBothSides(FluidFamily family)
        {
            var world = CreateFlooredWorld();
            var sim = CreateWiredService(world);
            var source = FluidBlocks.SourceOf(family);
            var left = new BlockPosition(14, 1, 16);
            var right = new BlockPosition(16, 1, 16);
            foreach (int x in new[] { 12, 15, 18 })
                world.SetBlock(new BlockPosition(x, 1, 16), source);
            sim.Tick(world, 180);

            // The first surviving feed can reach the far side around the plug,
            // but the spring two steps away must win on each side immediately.
            world.SetBlock(new BlockPosition(15, 1, 16), BlockRegistry.Graystone);
            int level = FluidBlocks.FlowDistance(family) - 2;
            Assert.That(world.FlowLevel(left), Is.EqualTo(level));
            Assert.That(world.FlowLevel(right), Is.EqualTo(level));
            var restored = RestorePool(world, 180, out _);
            Assert.That(restored.FlowLevel(left), Is.EqualTo(world.FlowLevel(left)));
            Assert.That(restored.FlowLevel(right), Is.EqualTo(world.FlowLevel(right)));
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        [TestCase(FluidFamily.Emberflow)]
        public void RejoiningAtAnExhaustedEdgeCannotSpreadANewFeedOneStepEarly(FluidFamily family)
        {
            var world = CreateFlooredWorld();
            var sim = CreateWiredService(world);
            var source = FluidBlocks.SourceOf(family);
            int reach = FluidBlocks.FlowDistance(family);
            int interval = FluidBlocks.TickCadence(family);
            var edge = new BlockPosition(16, 1, 16);
            var beyond = new BlockPosition(17, 1, 16);
            world.SetBlock(new BlockPosition(16, 1, 17 - reach), source);
            sim.Tick(world, 180);
            Assert.That(world.FlowLevel(edge), Is.EqualTo(1));
            world.SetBlock(new BlockPosition(14, 1, 16), source);
            var guest = RestorePool(world, 180, out var replay);

            for (int step = 1; step <= 2; step++)
            {
                int tick = 180 + step * interval;
                sim.Tick(world, tick);
                replay.Tick(guest, tick);
                Assert.That(world.FlowLevel(edge), Is.EqualTo(reach - 2));
                Assert.That(world.GetBlock(beyond), Is.EqualTo(step == 1 ? BlockRegistry.Air : FluidBlocks.FlowOf(family)));
                Assert.That(guest.GetBlock(beyond), Is.EqualTo(world.GetBlock(beyond)));
                Assert.That(guest.FlowLevel(edge), Is.EqualTo(world.FlowLevel(edge)));
            }
        }

        static VoxelWorld RestorePool(VoxelWorld world, int tick, out FluidFlowService service)
        {
            var restored = CreateFlooredWorld();
            foreach (var change in world.GetChangedBlocks())
                restored.SetBlock(change.Position, change.NewBlock);
            service = CreateWiredService(restored);
            service.SyncToWorldTick(tick);
            return restored;
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        public void ExcavatedBankAtADeepSourceFillsAcrossTheChunkSeamAndSurvivesRestore(FluidFamily family)
        {
            var world = CreateFlooredWorld();
            for (int z = 7; z <= 9; ++z)
            for (int x = 14; x <= 19; ++x)
            for (int y = 1; y <= 2; ++y)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone);
            var deep = new BlockPosition(15, 1, 8);
            var lake = new BlockPosition(15, 2, 8);
            var bank = new BlockPosition(16, 2, 8);
            var sealedOff = new BlockPosition(18, 2, 8);
            var source = FluidBlocks.SourceOf(family);
            world.SetBlock(lake, source);
            world.SetBlock(deep, source);
            var live = CreateWiredService(world);
            Assert.That(live.ActiveCellCount, Is.Zero);
            Assert.That(BankArea(world), Is.Zero, "Solid bank covers the feeder.");
            world.SetBlock(bank, BlockRegistry.Air);
            world.SetBlock(sealedOff, BlockRegistry.Air);
            Assert.That(BankArea(world), Is.EqualTo(1f), "The new opening exposes a full side until the first tick.");
            var guest = RestorePool(world, 0, out var replay);
            int cadence = FluidBlocks.TickCadence(family);
            live.Tick(world, cadence - 1);
            Assert.That(world.GetBlock(bank), Is.EqualTo(BlockRegistry.Air));
            live.Tick(world, cadence);
            replay.Tick(guest, cadence);
            var reload = RestorePool(world, cadence, out var restored);
            live.Tick(world, 90);
            replay.Tick(guest, 90);
            restored.Tick(reload, 90);
            foreach (var view in new[] { world, guest, reload })
            {
                Assert.That(view.GetBlock(deep), Is.EqualTo(source));
                Assert.That(view.GetBlock(lake), Is.EqualTo(source));
                Assert.That(view.GetBlock(bank), Is.EqualTo(FluidBlocks.FlowOf(family)));
                Assert.That(view.FlowLevel(bank), Is.EqualTo(FluidBlocks.FlowDistance(family) - 1));
                Assert.That(view.GetBlock(sealedOff), Is.EqualTo(BlockRegistry.Air));
                Assert.That(FluidSurface.Corner(view, 16, 2, 8, family), Is.EqualTo(1));
                float budget = FluidBlocks.FlowDistance(family);
                Assert.That(FluidSurface.Corner(view, 17, 2, 8, family),
                    Is.EqualTo((budget - .5f) / (budget + .5f)).Within(.00001f));
                Assert.That(BankArea(view), Is.Zero, "No curtain between the source and its fed cell.");
            }
            AssertWorldsMatch(world, guest);
            AssertWorldsMatch(world, reload);
            Assert.That(live.ActiveCellCount + replay.ActiveCellCount + restored.ActiveCellCount, Is.Zero);
        }

        [Test]
        public void RemovingABankAndItsRoofPreservesTheSlopeAcrossChunksThenDrains()
        {
            foreach (var family in new[] { FluidFamily.Freshwater, FluidFamily.Brine })
            foreach (int sign in new[] { 1, -1 })
            {
                var world = CreateFlooredWorld();
                var block = new BlockPosition(sign > 0 ? 16 : 15, 1, 12);
                var roof = block + new BlockPosition(0, 1, 0);
                var spring = block + new BlockPosition(-sign, 0, 0);
                world.SetBlock(block, BlockRegistry.MeadowTurf);
                world.SetBlock(roof, BlockRegistry.MeadowTurf);
                world.SetBlock(spring, FluidBlocks.SourceOf(family));
                var service = CreateWiredService(world);
                world.SetBlock(block, BlockRegistry.Air);
                service.Tick(world, 120);
                CheckBank();
                world.SetBlock(roof, BlockRegistry.Air);
                service.Tick(world, 240);
                CheckBank();
                world.SetBlock(spring, BlockRegistry.Air);
                service.Tick(world, 480);
                Assert.That(CountBlocks(world, FluidBlocks.FlowOf(family)), Is.Zero);

                void CheckBank()
                {
                    var flow = FluidBlocks.FlowOf(family);
                    var reach = FluidBlocks.FlowDistance(family);
                    Assert.That(world.GetBlock(block), Is.EqualTo(flow));
                    Assert.That(world.GetBlock(spring + new BlockPosition((reach - 1) * sign, 0, 0)), Is.EqualTo(flow));
                    Assert.That(world.GetBlock(spring + new BlockPosition(reach * sign, 0, 0)), Is.EqualTo(BlockRegistry.Air));
                    ChunkMeshBuilder.Build(world, BlockRegistry.Default, world.GetChunkCoordinate(block), out var mesh);
                    float covered = 0f;
                    for (int i = 0; i < mesh.Triangles.Count; i += 3)
                    {
                        var a = mesh.Vertices[mesh.Triangles[i]];
                        var b = mesh.Vertices[mesh.Triangles[i + 1]];
                        var c = mesh.Vertices[mesh.Triangles[i + 2]];
                        var center = (a + b + c) / 3;
                        if ((int)center.x != block.X || (int)center.z != block.Z || center.y <= 1f) continue;
                        covered += UnityEngine.Mathf.Max(0, UnityEngine.Vector3.Cross(b - a, c - a).y) * .5f;
                    }
                    Assert.That(covered, Is.EqualTo(1f).Within(.001f), $"Gap at {block}, roof {world.GetBlock(roof)}");
                }
            }
        }

        [Test]
        public void FlowUnderBankKeepsItsExposedSlopingTop()
        {
            var world = CreateFlooredWorld();
            var flow = CreateWiredService(world);
            world.SetBlock(new BlockPosition(12, 2, 12), BlockRegistry.MeadowTurf);
            world.SetBlock(new BlockPosition(11, 1, 12), BlockRegistry.Freshwater);
            flow.Tick(world, 50);
            ChunkMeshBuilder.Build(world, BlockRegistry.Default, new ChunkCoordinate(1, 0, 1), out var mesh);
            int found = 0;
            for (int i = 0; i < mesh.Triangles.Count; i += 3)
            {
                var a = mesh.Vertices[mesh.Triangles[i]];
                var b = mesh.Vertices[mesh.Triangles[i + 1]];
                var c = mesh.Vertices[mesh.Triangles[i + 2]];
                var center = (a + b + c) / 3;
                if ((int)center.x == 12 && (int)center.z == 12 && center.y > 1 && center.y < 2 &&
                    UnityEngine.Vector3.Cross(b - a, c - a).y > 0) found++;
            }
            Assert.That(found, Is.EqualTo(2));
        }

        static float BankArea(VoxelWorld world)
        {
            float area = 0;
            for (int cx = 1; cx <= 2; ++cx)
            {
                ChunkMeshBuilder.Build(world, BlockRegistry.Default, new ChunkCoordinate(cx, 0, 1), out var mesh);
                for (int i = 0; i < mesh.Triangles.Count; i += 3)
                {
                    var a = mesh.Vertices[mesh.Triangles[i]];
                    var b = mesh.Vertices[mesh.Triangles[i + 1]];
                    var c = mesh.Vertices[mesh.Triangles[i + 2]];
                    if (a.x == 16 && b.x == 16 && c.x == 16)
                        area += .5f * UnityEngine.Vector3.Cross(b - a, c - a).magnitude;
                }
            }
            return area;
        }

        [Test]
        public void RemovingOneOfTwoSpringsPreservesTheOtherGradientAndMatchesReload()
        {
            var world = CreateFlooredWorld();
            var sim = CreateWiredService(world);
            var west = new BlockPosition(10, 1, 16);
            var east = new BlockPosition(16, 1, 16);
            var shared = new BlockPosition(15, 1, 16);
            world.SetBlock(west, BlockRegistry.Freshwater);
            world.SetBlock(east, BlockRegistry.Freshwater);
            sim.Tick(world, 55);
            Assert.That(world.FlowLevel(shared), Is.EqualTo(9));
            bool refreshed = false;
            world.FlowLevelChanged += cell => refreshed |= cell.Equals(shared);
            world.SetBlock(east, BlockRegistry.Air);
            Assert.That(refreshed, Is.True);
            Assert.That(world.FlowLevel(shared), Is.EqualTo(5));
            var restored = RestorePool(world, 55, out var replay);
            for (int tick = 55; tick <= 110; tick += 5)
            {
                sim.Tick(world, tick);
                replay.Tick(restored, tick);
                for (int x = 0; x < 32; x++)
                for (int z = 0; z < 32; z++)
                {
                    var p = new BlockPosition(x, 1, z);
                    Assert.That(world.GetBlock(p), Is.EqualTo(restored.GetBlock(p)));
                    Assert.That(world.FlowLevel(p), Is.EqualTo(restored.FlowLevel(p)));
                }
            }
        }

        [Test]
        public void RemovingAChuteDrainsFromTheTopAndThePoolRecedesSymmetrically()
        {
            var world = CreateFlooredWorld();
            var sim = CreateWiredService(world);
            var source = new BlockPosition(16, 5, 16);
            world.SetBlock(source, BlockRegistry.Freshwater);
            sim.Tick(world, 80);
            int radius = FluidBlocks.FlowDistance(FluidFamily.Freshwater) - 1;
            var east = new BlockPosition(16 + radius, 1, 16);
            var west = new BlockPosition(16 - radius, 1, 16);
            var top = new BlockPosition(16, 4, 16);
            var middle = new BlockPosition(16, 3, 16);
            Assert.That(world.GetBlock(east), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            Assert.That(world.GetBlock(west), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            float before = FluidSurface.WorldY(world, east, east.X + .5f, 16.5f);
            world.SetBlock(source, BlockRegistry.Air);
            Assert.That(FluidSurface.WorldY(world, east, east.X + .5f, 16.5f), Is.LessThanOrEqualTo(before));
            Assert.That(FluidSurface.WorldY(world, east, east.X + .5f, 16.5f), Is.LessThan(1.2f));
            Assert.That(world.GetBlock(top), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            sim.Tick(world, 85);
            Assert.That(world.GetBlock(top), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.GetBlock(middle), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            Assert.That(world.GetBlock(east), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.GetBlock(west), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.GetBlock(new BlockPosition(east.X - 1, 1, 16)), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            Assert.That(world.GetBlock(new BlockPosition(west.X + 1, 1, 16)), Is.EqualTo(BlockRegistry.FreshwaterFlow));
            sim.Tick(world, 90);
            Assert.That(world.GetBlock(middle), Is.EqualTo(BlockRegistry.Air));
            sim.Tick(world, 150);
            Assert.That(CountBlocks(world, BlockRegistry.FreshwaterFlow), Is.Zero);
            Assert.That(sim.ActiveCellCount, Is.Zero);
        }

        [Test]
        public void ThinCoverWashesAwayWhileSolidSnowKeepsItsBank()
        {
            var world = CreateFlooredWorld();
            var sim = CreateWiredService(world);
            var drift = new BlockPosition(15, 1, 16);
            var bank = new BlockPosition(17, 1, 16);
            world.SetBlock(drift, BlockRegistry.SnowDrift);
            world.SetBlock(bank, BlockRegistry.Snowpack);
            world.SetBlock(new BlockPosition(16, 1, 16), BlockRegistry.Brine);
            sim.Tick(world, 6);
            Assert.That(world.GetBlock(drift), Is.EqualTo(BlockRegistry.BrineFlow));
            Assert.That(world.GetBlock(bank), Is.EqualTo(BlockRegistry.Snowpack));
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        // An emberflow source at (16,1,16) whose only non-solid neighbor is a flammable log at
        // (17,1,16); every other orthogonal neighbor is stone, so it has no air neighbor and is
        // actionable ONLY through ignition.
        static void BuildWalledEmberflowAdjacentToFlammable(VoxelWorld world, bool trackChange)
        {
            world.SetBlock(new BlockPosition(15, 1, 16), BlockRegistry.Graystone, trackChange);
            world.SetBlock(new BlockPosition(16, 1, 15), BlockRegistry.Graystone, trackChange);
            world.SetBlock(new BlockPosition(16, 1, 17), BlockRegistry.Graystone, trackChange);
            world.SetBlock(new BlockPosition(16, 2, 16), BlockRegistry.Graystone, trackChange);
            world.SetBlock(new BlockPosition(17, 1, 16), BlockRegistry.BranchwoodLog, trackChange);
            world.SetBlock(new BlockPosition(16, 1, 16), BlockRegistry.Emberflow, trackChange);
        }

        // 32×8×32 world with a solid graystone floor at y=0.
        static VoxelWorld CreateFlooredWorld()
        {
            var world = new VoxelWorld(new WorldBounds(32, 8, 32), chunkSize: 8, seed: 1);
            for (int x = 0; x < world.Bounds.Width; x++)
            {
                for (int z = 0; z < world.Bounds.Depth; z++)
                    world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.Graystone);
            }

            return world;
        }

        // Configures a service on the world and wires it to block changes the way
        // CreativeWorldManager does in production.
        static FluidFlowService CreateWiredService(VoxelWorld world, int seed = 1)
        {
            var service = new FluidFlowService();
            service.Configure(world, seed, worldTick: 0);
            world.BlockChanged += change => service.OnBlockChanged(world, change);
            return service;
        }

        // Freshwater pool meeting an emberflow cascade with flammables in reach — exercises
        // spreading, falling, ignition, and spread-blocking between families.
        static VoxelWorld CreateInteractionScenario(out FluidFlowService service)
        {
            VoxelWorld world = CreateFlooredWorld();
            service = CreateWiredService(world, seed: 7);

            world.SetBlock(new BlockPosition(22, 1, 16), BlockRegistry.Graystone);
            world.SetBlock(new BlockPosition(21, 1, 16), BlockRegistry.BranchwoodLog);
            world.SetBlock(new BlockPosition(22, 1, 17), BlockRegistry.Leafmoss);
            world.SetBlock(new BlockPosition(22, 2, 16), BlockRegistry.Emberflow);
            world.SetBlock(new BlockPosition(12, 1, 16), BlockRegistry.Freshwater);
            return world;
        }

        static int CountBlocks(VoxelWorld world, BlockId blockId)
        {
            int count = 0;
            for (int y = 0; y < world.Bounds.Height; y++)
            {
                for (int x = 0; x < world.Bounds.Width; x++)
                {
                    for (int z = 0; z < world.Bounds.Depth; z++)
                    {
                        if (world.GetBlock(new BlockPosition(x, y, z)) == blockId)
                            count++;
                    }
                }
            }

            return count;
        }

        static void AssertWorldsMatch(VoxelWorld expected, VoxelWorld actual)
        {
            for (int y = 0; y < expected.Bounds.Height; y++)
            {
                for (int x = 0; x < expected.Bounds.Width; x++)
                {
                    for (int z = 0; z < expected.Bounds.Depth; z++)
                    {
                        var position = new BlockPosition(x, y, z);
                        Assert.That(actual.GetBlock(position), Is.EqualTo(expected.GetBlock(position)),
                            $"Worlds diverged at {position}.");
                    }
                }
            }
        }

        static int FlowLevel(FluidFlowService service, BlockPosition position)
        {
            FieldInfo field = typeof(FluidFlowService).GetField(
                "flowLevels",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var levels = (Dictionary<BlockPosition, int>)field.GetValue(service);
            return levels.TryGetValue(position, out int level) ? level : -1;
        }
    }
}
