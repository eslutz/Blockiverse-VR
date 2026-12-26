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
