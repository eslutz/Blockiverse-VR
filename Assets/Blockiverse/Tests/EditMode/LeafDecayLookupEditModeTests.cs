using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    // A decay pass reads each section of blocks once instead of a box of blocks per leaf. Every
    // peer has to remove the same leaves on the same tick, so the pass is held to the plain
    // search (VegetationService.HasNearbyLog) on generated terrain, leaf by leaf and in order.
    public sealed class LeafDecayLookupEditModeTests
    {
        const int Reach = 5, Interval = 120;

        // Which leaves the plain search removes, asked of the world as it stands before the pass.
        static List<BlockPosition> Expected(VoxelWorld world, IEnumerable<BlockPosition> leaves) =>
            leaves.Where(p => world.Simulates(p) && world.GetBlock(p) == BlockRegistry.Leafmoss &&
                !BlockState.IsPersistent(world.GetBlockState(p)) &&
                !VegetationService.HasNearbyLog(world, p, Reach)).ToList();

        static (int removed, int kept) CheckPass(VoxelWorld world, VegetationService trees,
            ICollection<BlockPosition> leaves, string stage)
        {
            var expected = Expected(world, leaves);
            var removed = new List<BlockPosition>();
            void Record(BlockChange change)
            {
                Assert.That(change.NewBlock, Is.EqualTo(BlockRegistry.Air), stage);
                removed.Add(change.Position);
            }
            world.BlockChanged += Record;
            trees.TickLeafDecay(world, Interval);
            world.BlockChanged -= Record;
            Assert.That(removed, Is.EqualTo(expected), stage);
            return (removed.Count, leaves.Count(p => world.Contains(p) && world.GetBlock(p) == BlockRegistry.Leafmoss));
        }

        // Every third log goes, some become smooth logs, all without telling the service.
        static void Fell(VoxelWorld world, IEnumerable<BlockPosition> logs)
        {
            int i = 0;
            foreach (var log in logs)
            {
                // Whole trunks, picked by their column, so that canopies lose all support.
                int pick = (int)((uint)(log.X * 31 + log.Z * 17) % 3);
                if (pick == 0) world.SetBlock(log, BlockRegistry.Air);
                else if (pick == 1 && i++ % 2 == 0) world.SetBlock(log, BlockRegistry.SmoothBranchwood);
            }
        }

        static readonly HashSet<BlockId> Leaves = new() { BlockRegistry.Leafmoss };
        static readonly HashSet<BlockId> Logs = new() { BlockRegistry.BranchwoodLog, BlockRegistry.SmoothBranchwood };

        static List<BlockPosition> InColumns(VoxelWorld world, IEnumerable<(int x, int z)> columns, HashSet<BlockId> blocks)
        {
            var found = new List<BlockPosition>();
            foreach (var (x, z) in columns) world.CollectColumnBlockPositions(x, z, blocks, found);
            return found;
        }

        [TestCase(6401)]
        [TestCase(2718)]
        public void APassRemovesExactlyTheLeavesThePlainSearchRemoves(int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(64, 128, 64, 16, seed);
            var world = new SurvivalTerrainPreset(BlockRegistry.Default, settings).GenerateNewWorld();
            var stream = new FrontierStreamer(world, seed);
            var trees = new VegetationService();
            int removed = 0, kept = 0;
            void Count((int removed, int kept) pass) { removed += pass.removed; kept += pass.kept; }

            // The core, whose first pass checks every leaf, with trees standing and felled.
            var leaves = new List<BlockPosition>();
            var logs = new List<BlockPosition>();
            world.CollectBlockPositions(Logs, logs);
            Fell(world, logs);
            // Leaves and logs face each other across the seam on both sides, so that ignoring it
            // changes the answer in the core and in the frontier.
            foreach (int x in new[] { -1, 64 })
                stream.LoadNow(x < 0 ? -1 : 4, 1);
            for (int z = 18; z < 30; z += 11)
            {
                world.SetBlock(new BlockPosition(1, 120, z), BlockRegistry.Leafmoss);
                world.SetBlock(new BlockPosition(-2, 120, z), BlockRegistry.BranchwoodLog);
                world.SetBlock(new BlockPosition(62, 120, z), BlockRegistry.BranchwoodLog);
                world.SetBlock(new BlockPosition(65, 120, z), BlockRegistry.Leafmoss);
            }
            world.CollectBlockPositions(BlockRegistry.Leafmoss, leaves);
            Count(CheckPass(world, trees, leaves, "core"));

            // Two blocks of frontier, west and north (negative) and east (positive) of the core.
            var columns = new List<(int x, int z)>();
            for (int z = -4; z < 5; z++)
            for (int x = -8; x < 0; x++) columns.Add((x, z));
            for (int z = 0; z < 4; z++)
            for (int x = 4; x < 10; x++) columns.Add((x, z));
            // In halves: at the first pass, trees at the border have unloaded neighbours.
            var first = columns.Where(c => ((c.x + c.z) & 1) == 0).ToList();
            var second = columns.Except(first).ToList();
            foreach (var half in new[] { first, second })
            {
                foreach (var (x, z) in half) stream.LoadNow(x, z);
                Fell(world, InColumns(world, half, Logs));
                foreach (var (x, z) in half) trees.TrackFrontierColumn(world, x, z);
                Count(CheckPass(world, trees, InColumns(world, half, Leaves), $"frontier from {half[0]}"));
            }

            // The world moves on between passes: what one pass read must not answer the next.
            var standing = InColumns(world, columns, Logs);
            foreach (var log in standing) world.SetBlock(log, BlockRegistry.Air);
            foreach (var (x, z) in columns) trees.TrackFrontierColumn(world, x, z);
            Count(CheckPass(world, trees, InColumns(world, columns, Leaves), "all felled"));

            Assert.That(removed, Is.GreaterThan(500), "leaves without support");
            Assert.That(kept, Is.GreaterThan(500), "leaves with support");
        }

        [Test]
        public void SupportReachesFiveBlocksOnEveryAxisAndNoFurther()
        {
            // (16, 16, 16) has its reach in eight sections; the frontier leaf adds negative ones.
            foreach (var leaf in new[] { new BlockPosition(16, 16, 16), new BlockPosition(15, 31, 47), new BlockPosition(-16, 32, 16) })
            foreach (int distance in new[] { 5, 6 })
            foreach (var axis in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1), (1, 1, 1), (-1, -1, -1) })
            {
                var world = new VoxelWorld(new WorldBounds(64, 64, 64), 16, 1);
                for (int x = -3; x < 0; x++) for (int z = 0; z < 4; z++) world.LoadFrontierColumn(x, z);
                var log = new BlockPosition(leaf.X + axis.Item1 * distance, leaf.Y + axis.Item2 * distance, leaf.Z + axis.Item3 * distance);
                world.SetBlock(leaf, BlockRegistry.Leafmoss);
                world.SetBlock(log, BlockRegistry.BranchwoodLog);
                var trees = new VegetationService();
                trees.MarkLeafDecayCandidate(leaf);
                trees.TickLeafDecay(world, Interval);
                Assert.That(world.GetBlock(leaf) == BlockRegistry.Leafmoss, Is.EqualTo(world.SimSees(leaf, log) && distance == 5),
                    $"log at {log} for the leaf at {leaf}");
            }
        }

        [Test]
        public void NewlyLoadedCanopyRechecksRemovedLogsAndDoesNotDependOnOtherColumnsStayingLoaded()
        {
            var world = new VoxelWorld(new WorldBounds(64, 128, 64), 16, 6401);
            var trees = new VegetationService();
            trees.TickLeafDecay(world, Interval);
            world.LoadFrontierColumn(-1, 0);
            world.LoadFrontierColumn(-2, 0);
            var trunk = new BlockPosition(-4, 29, 5);
            var crown = new BlockPosition(-9, 34, 10);
            var hedge = new BlockPosition(-8, 34, 10);
            var edge = new BlockPosition(-16, 34, 10);
            var adjacent = new BlockPosition(-17, 34, 10);
            world.SetBlock(trunk, BlockRegistry.SmoothBranchwood);
            world.SetBlock(adjacent, BlockRegistry.BranchwoodLog);
            world.SetBlock(crown, BlockRegistry.Leafmoss);
            world.SetBlock(edge, BlockRegistry.Leafmoss);
            world.SetBlock(hedge, BlockRegistry.Leafmoss, true, BlockState.Persistent);
            trees.TrackFrontierColumn(world, -1, 0);
            world.UnloadFrontierColumn(-2, 0);
            world.SetBlock(trunk, BlockRegistry.Air);
            trees.MarkLeafDecayCandidates(world, trunk);
            trees.TickLeafDecay(world, Interval - 1);
            Assert.That(world.GetBlock(crown), Is.EqualTo(BlockRegistry.Leafmoss));
            Assert.That(world.GetBlock(edge), Is.EqualTo(BlockRegistry.Leafmoss));
            trees.TickLeafDecay(world, 1);
            Assert.That(world.GetBlock(crown), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.GetBlock(edge), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.GetBlock(hedge), Is.EqualTo(BlockRegistry.Leafmoss));
        }

        [Test]
        public void DensePlayerBuildChecksAllLogsAndStillRegistersLateSaplings()
        {
            var world = new VoxelWorld(new WorldBounds(64, 128, 64), 16, 6401);
            var trees = new VegetationService();
            trees.TickLeafDecay(world, Interval);
            world.LoadFrontierColumn(-1, 0);
            for (int y = 1; y <= 40; y++)
                world.SetBlock(new BlockPosition(-15, y, 1), BlockRegistry.BranchwoodLog);
            world.SetBlock(new BlockPosition(-2, 47, 14), BlockRegistry.SmoothBranchwood);
            var supported = new BlockPosition(-2, 52, 14);
            var orphan = new BlockPosition(-2, 53, 14);
            world.SetBlock(supported, BlockRegistry.Leafmoss);
            world.SetBlock(orphan, BlockRegistry.Leafmoss);
            world.SetBlock(new BlockPosition(-8, 60, 7), BlockRegistry.Sapling_S1);
            trees.TrackFrontierColumn(world, -1, 0);
            trees.TrackFrontierColumn(world, -1, 0);
            Assert.That(trees.TrackedSaplingCount, Is.EqualTo(1));
            trees.TickLeafDecay(world, Interval);
            Assert.That(world.GetBlock(supported), Is.EqualTo(BlockRegistry.Leafmoss));
            Assert.That(world.GetBlock(orphan), Is.EqualTo(BlockRegistry.Air));
        }

        [Test]
        public void NewColumnsPreserveDecayOrderAndReportBothLoadingAndTickCost()
        {
            // Roughly one decay interval of cold streaming. Measure adoption as well
            // as the subsequent sweep so moving work between them stays visible.
            var world = new VoxelWorld(new WorldBounds(384, 128, 384), 16, 6401);
            var stream = new FrontierStreamer(world, 6401);
            var columns = new List<(int x, int z)>();
            for (int z = -4; z <= 10; z++)
            for (int x = 24; x <= 36; x++)
            {
                stream.LoadNow(x, z);
                columns.Add((x, z));
            }
            var leaves = InColumns(world, columns, Leaves);
            Assert.That(leaves.Count, Is.GreaterThan(500));
            var trees = new VegetationService();
            trees.TickLeafDecay(world, Interval);
            var expected = Expected(world, leaves);
            var removed = new List<BlockPosition>();
            world.BlockChanged += change => removed.Add(change.Position);
            var loads = new long[columns.Count];
            var watch = new Stopwatch();
            for (int trial = 0; trial < 5; trial++)
            {
                for (int i = 0; i < columns.Count; i++)
                {
                    var (x, z) = columns[i];
                    watch.Restart();
                    trees.TrackFrontierColumn(world, x, z);
                    loads[i] = watch.ElapsedTicks;
                }
                watch.Restart();
                trees.TickLeafDecay(world, Interval);
                watch.Stop();
                Assert.That(removed, Is.EqualTo(expected), "exact change order including repeated tracking");
                System.Array.Sort(loads);
                double ms = 1000.0 / Stopwatch.Frequency;
                TestContext.WriteLine($"Stream {trial}: {leaves.Count} leaves, {removed.Count} removed, " +
                    $"tracking {loads.Sum() * ms:F3} ms, p95 {loads[loads.Length * 95 / 100] * ms:F3} ms, " +
                    $"max {loads[loads.Length - 1] * ms:F3} ms, tick {watch.Elapsed.TotalMilliseconds:F3} ms");
            }
        }

        // For a reader of the log, not a limit: machines differ too much to assert a time.
        [Test]
        public void ReportTheTimeOfAPassOverNewTerrain()
        {
            var world = new VoxelWorld(new WorldBounds(64, 128, 64), 16, 6401);
            var stream = new FrontierStreamer(world, 6401);
            var trees = new VegetationService();
            trees.TickLeafDecay(world, Interval);
            var rows = new List<string>();
            for (int batch = 0; batch < 8; batch++)
            {
                var columns = new List<(int x, int z)>();
                for (int z = 0; z < 6; z++)
                for (int x = 0; x < 6; x++) columns.Add((4 + batch * 6 + x, z));
                foreach (var (x, z) in columns) stream.LoadNow(x, z);
                var leaves = InColumns(world, columns, Leaves);
                var clock = Stopwatch.StartNew();
                int unsupported = Expected(world, leaves).Count;
                double plain = clock.Elapsed.TotalMilliseconds;
                // The best of five: the first includes compiling the code.
                double pass = double.MaxValue;
                for (int run = 0; run < 5; run++)
                {
                    foreach (var (x, z) in columns) trees.TrackFrontierColumn(world, x, z);
                    clock.Restart();
                    trees.TickLeafDecay(world, Interval);
                    pass = System.Math.Min(pass, clock.Elapsed.TotalMilliseconds);
                }
                rows.Add($"{leaves.Count} leaves, {unsupported} without support: plain {plain:0.0} ms, pass {pass:0.0} ms");
            }
            Assert.That(rows, Has.Count.EqualTo(8));
            TestContext.WriteLine(string.Join("\n", rows));
        }
    }
}
