#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    // Optional soak test. Copy into the isolated EditMode test assembly only.
    // No scenes, network, player data or graphics are required.
    public sealed class BlockiverseFluidReplayReview
    {
        const int Side = 12, Height = 8, ChunkSize = 4;
        static readonly WorldBounds Bounds = new(Side, Height, Side);
        static readonly BlockId[] Edits =
        {
            BlockRegistry.Freshwater, BlockRegistry.Brine, BlockRegistry.Emberflow,
            BlockRegistry.Graystone, BlockRegistry.Air, BlockRegistry.SnowDust,
            BlockRegistry.BranchwoodLog, BlockRegistry.Air
        };

        // Bound the work per case so the full soak fits Unity's normal per-test timeout.
        static IEnumerable<TestCaseData> SeedBatches()
        {
            string setting = Environment.GetEnvironmentVariable("BLOCKIVERSE_FLUID_REPLAY_SEEDS");
            int count = string.IsNullOrEmpty(setting) ? 100 : int.Parse(setting);
            if (count < 1 || count > 10000)
                throw new ArgumentOutOfRangeException(nameof(count), "Expected between 1 and 10,000 seeds.");
            const int batchSize = 250;
            for (int first = 1; first <= count; first += batchSize)
                yield return new TestCaseData(first, Math.Min(first + batchSize - 1, count));
        }

        [TestCaseSource(nameof(SeedBatches))]
        public void ReloadAndBatchedClocksKeepEveryFluidCellInSync(int first, int last)
        {
            var cells = new List<BlockPosition>(Side * Height * Side);
            for (int y = 0; y < Height; y++)
            for (int z = 0; z < Side; z++)
            for (int x = 0; x < Side; x++) cells.Add(new BlockPosition(x, y, z));
            for (int seed = first; seed <= last; seed++)
                Replay(seed, cells);
        }

        static FluidFlowService Bind(VoxelWorld world, int seed, int tick)
        {
            var service = new FluidFlowService();
            service.Configure(world, seed, tick);
            world.BlockChanged += change => service.OnBlockChanged(world, change);
            return service;
        }

        static void Replay(int seed, List<BlockPosition> cells)
        {
            var random = new Random(seed);
            var world = new VoxelWorld(Bounds, ChunkSize, seed);
            foreach (var cell in cells)
                if (cell.Y == 0 || cell.Y <= 2 && random.Next(100) < (cell.Y == 1 ? 20 : 9))
                    world.SetBlock(cell, BlockRegistry.Graystone, false);
            int tick = 0;
            var live = Bind(world, seed, tick);
            var springs = new List<BlockPosition>();

            for (int step = 0; step < 55; step++)
            {
                var cell = new BlockPosition(random.Next(1, Side - 1), random.Next(1, 6), random.Next(1, Side - 1));
                var edit = Edits[step == 0 ? seed % 3 : random.Next(Edits.Length)];
                if (edit == BlockRegistry.Air && springs.Count != 0 && random.Next(3) != 0)
                {
                    int index = random.Next(springs.Count);
                    cell = springs[index];
                    springs.RemoveAt(index);
                }
                if (FluidBlocks.IsSource(edit)) springs.Add(cell);
                world.SetBlock(cell, edit);
                CompareAfter(random.Next(1, 19));
            }

            foreach (var cell in cells)
                if (FluidBlocks.IsSource(world.GetBlock(cell)))
                    world.SetBlock(cell, BlockRegistry.Air);
            CompareAfter(350);
            foreach (var cell in cells)
                if (FluidBlocks.IsFluid(world.GetBlock(cell)))
                    Assert.Fail($"Residual fluid at {cell}, seed {seed}");
            Assert.That(live.ActiveCellCount, Is.Zero, $"Residual active cells, seed {seed}");

            void CompareAfter(int ticks)
            {
                // Transmit block IDs, never derived levels or the host worklist.
                var copy = new VoxelWorld(Bounds, ChunkSize, seed);
                foreach (var p in cells)
                {
                    var id = world.GetBlock(p);
                    if (id != BlockRegistry.Air) copy.SetBlock(p, id, false);
                }
                var restored = Bind(copy, seed, tick);
                Compare(copy);
                int end = tick + ticks;
                live.Tick(world, end);
                for (int t = tick + 1; t <= end; t++)
                    restored.Tick(copy, t);
                tick = end;
                Compare(copy);
            }

            void Compare(VoxelWorld copy)
            {
                foreach (var p in cells)
                {
                    if (world.GetBlock(p) == copy.GetBlock(p) && world.FlowLevel(p) == copy.FlowLevel(p))
                        continue;
                    Assert.Fail($"World mismatch at {p}, seed {seed}, tick {tick}. " +
                        $"Live ID {world.GetBlock(p)} level {world.FlowLevel(p)}. " +
                        $"Restored ID {copy.GetBlock(p)} level {copy.FlowLevel(p)}.");
                }
            }
        }
    }
}
#endif
