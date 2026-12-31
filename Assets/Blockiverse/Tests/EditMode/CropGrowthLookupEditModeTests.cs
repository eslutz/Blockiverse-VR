using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    // The growth check asks for light and water only when the roll does not decide alone. Every
    // peer has to grow the same crops on the same tick, so it is held to asking for both every
    // time, on generated terrain, crop by crop and in order.
    public sealed class CropGrowthLookupEditModeTests
    {
        // Every cell of the box, as the rules describe it.
        static bool PlainWater(VoxelWorld world, BlockPosition at)
        {
            for (int y = -1; y <= 1; y++)
            for (int z = -4; z <= 4; z++)
            for (int x = -4; x <= 4; x++)
            {
                var cell = new BlockPosition(at.X + x, at.Y + y, at.Z + z);
                if (world.SimSees(at, cell) && FluidBlocks.IsFreshwater(world.GetBlock(cell))) return true;
            }
            return false;
        }

        sealed class Peer
        {
            public readonly VoxelWorld World;
            public readonly FarmingService Farm = new();
            public readonly List<BlockChange> Grown = new();
            readonly VoxelSkyLightMap sky;
            public int LightAsked;
            public HashSet<BlockPosition> BushSamples;

            public Peer(int seed, IEnumerable<(int x, int z)> columns)
            {
                World = new SurvivalTerrainPreset(BlockRegistry.Default,
                    WorldGenerationSettings.CreateSurvivalTerrain(96, 128, 96, 16, seed)).GenerateNewWorld();
                var stream = new FrontierStreamer(World, seed);
                foreach (var (x, z) in columns) stream.LoadNow(x, z);
                sky = new VoxelSkyLightMap(World, BlockRegistry.Default);
                Farm.ConfigureDeterministicGrowth(seed);
                Farm.ScanAndTrackCrops(World);
                foreach (var (x, z) in columns) Farm.TrackFrontierColumn(World, x, z);
                World.BlockChanged += Grown.Add;
            }

            public int Light(BlockPosition at)
            {
                if (BushSamples != null && FarmingService.IsBerrybushStage(World.GetBlock(at)))
                    Assert.That(BushSamples.Add(at), Is.True, $"Repeated berry light sample at {at}");
                else LightAsked++;
                return Mathf.RoundToInt(Mathf.Clamp01(VoxelLightSampler.SampleSkyExposure(World, BlockRegistry.Default, at,
                    skyLight: sky, simulation: true)) * 15);
            }

            public CropGrowthConditions Both(BlockPosition at)
            {
                var soil = new BlockPosition(at.X, at.Y - 1, at.Z);
                return new CropGrowthConditions(Light(at), World.Contains(soil) && PlainWater(World, soil));
            }
        }

        static List<(int x, int z)> Columns()
        {
            var columns = new List<(int, int)>();
            for (int z = -3; z < 9; z++)
            for (int x = -5; x < 11; x++)
                if (x < 0 || z < 0 || x >= 6 || z >= 6) columns.Add((x, z));
            return columns;
        }

        [TestCase(6401)]
        [TestCase(2718)]
        public void TheSameCropsGrowInTheSameOrder(int seed)
        {
            var columns = Columns();
            Peer plain = new(seed, columns), quick = new(seed, columns);
            // Generated plants are few near water. Rows across a pond, some in the dark, and one on
            // each side of the seam, reach every branch.
            foreach (var peer in new[] { plain, quick })
            {
                foreach (int left in new[] { 8, 88 })
                for (int z = 20; z < 40; z++)
                for (int x = left; x < left + 16; x++)
                {
                    peer.World.SetBlock(new BlockPosition(x, 119, z), x == left + 7 && z < 30 ? BlockRegistry.Freshwater : BlockRegistry.TendedSoil);
                    if (x == left + 7) continue;
                    var at = new BlockPosition(x, 120, z);
                    peer.World.SetBlock(at, (z % 3) switch { 0 => BlockRegistry.GrainStalk, 1 => BlockRegistry.Berrybush, _ => BlockRegistry.Reedgrass });
                    if (x % 4 == 0) for (int d = 0; d < 5; d++) peer.World.SetBlock(new BlockPosition(x, 121 + d, z), BlockRegistry.Graystone);
                    peer.Farm.TrackCrop(at);
                }
                peer.Grown.Clear();
            }

            plain.Farm.TickGrowth(plain.World, 0, plain.Both);
            quick.Farm.TickGrowth(quick.World, 0, quick.Light);
            // The jump makes crops catch up over several checks at once.
            foreach (int check in new[] { 1, 2, 3, 6 })
            {
                int before = plain.Grown.Count;
                plain.LightAsked = quick.LightAsked = 0;
                plain.BushSamples = new();
                quick.BushSamples = new();
                plain.Farm.TickGrowth(plain.World, (long)check * plain.World.GrowthIntervalTicks, plain.Both);
                quick.Farm.TickGrowth(quick.World, (long)check * quick.World.GrowthIntervalTicks, quick.Light);
                Assert.That(quick.Grown, Is.EqualTo(plain.Grown), $"check {check}");
                Assert.That(plain.Grown.Count - before, Is.GreaterThan(60), $"crops that grew in check {check}");
                // Only probabilistic crops can skip a light check on the strength of a roll.
                // Every productive bush must check daylight even for the first partial day.
                Assert.That(quick.BushSamples.Count, Is.GreaterThan(100));
                Assert.That(quick.BushSamples.SetEquals(plain.BushSamples), Is.True);
                Assert.That(quick.LightAsked, Is.LessThan(plain.LightAsked / 2), $"check {check}");
            }
            Assert.That(quick.Farm.TrackedCropCount, Is.EqualTo(plain.Farm.TrackedCropCount));
            Assert.That(plain.Grown.Any(c => c.Position.X < 0 || c.Position.X >= 96), "The frontier grew too.");
        }

        [Test]
        public void WaterIsFoundInEverySectionTheBoxTouches()
        {
            // The corners of a section, in the core and in negative frontier columns.
            foreach (var soil in new[] { new BlockPosition(16, 16, 16), new BlockPosition(15, 31, 47), new BlockPosition(-16, 32, 16), new BlockPosition(-1, 15, 31), new BlockPosition(1, 16, 1) })
            for (int dy = -2; dy <= 2; dy++)
            foreach (int dz in new[] { -5, -4, 0, 4, 5 })
            foreach (int dx in new[] { -5, -4, 0, 4, 5 })
            foreach (var water in new[] { BlockRegistry.Freshwater, BlockRegistry.FreshwaterFlow })
            {
                var world = new VoxelWorld(new WorldBounds(64, 64, 64), 16, 1);
                for (int x = -3; x < 0; x++) for (int z = -1; z < 4; z++) world.LoadFrontierColumn(x, z);
                for (int x = 0; x < 4; x++) world.LoadFrontierColumn(x, -1);
                world.SetBlock(new BlockPosition(soil.X + dx, soil.Y + dy, soil.Z + dz), water);
                Assert.That(FarmingService.HasFreshwaterNearby(world, soil), Is.EqualTo(PlainWater(world, soil)), $"soil {soil} water {dx} {dy} {dz}");
            }
        }

        [Test]
        public void IrrigationUsesLiveWaterAfterEditsAndStreamingAtPartialCoreEdges()
        {
            var world = new VoxelWorld(new WorldBounds(29, 19, 31), 8, 1);
            var core = new BlockPosition(28, 18, 30);
            var edge = new BlockPosition(32, 18, 30);
            var neighbor = new BlockPosition(33, 17, 32);
            world.LoadFrontierColumn(2, 1);
            world.LoadFrontierColumn(2, 2);

            world.SetBlock(core, BlockRegistry.Freshwater);
            Assert.That(FarmingService.HasFreshwaterNearby(world, core), Is.True);
            Assert.That(FarmingService.HasFreshwaterNearby(world, edge), Is.False, "across core seam");
            world.SetBlock(core, BlockRegistry.Brine);
            world.SetBlock(neighbor, BlockRegistry.FreshwaterFlow);
            Assert.That(FarmingService.HasFreshwaterNearby(world, edge), Is.True);
            Assert.That(FarmingService.HasFreshwaterNearby(world, core), Is.False, "stale freshwater palette");
            world.UnloadFrontierColumn(2, 2);
            Assert.That(FarmingService.HasFreshwaterNearby(world, edge), Is.False, "unloaded water");
            world.LoadFrontierColumn(2, 2);
            world.SetBlock(neighbor, BlockRegistry.Freshwater);
            Assert.That(FarmingService.HasFreshwaterNearby(world, edge), Is.True);
            world.SetBlock(neighbor, BlockRegistry.Air);
            Assert.That(FarmingService.HasFreshwaterNearby(world, edge), Is.False, "removed water");
        }

        [Test]
        public void TicksBetweenGrowthChecksReuseTheLightReaderWithoutAllocating()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 1);
            var farm = new FarmingService();
            farm.ConfigureDeterministicGrowth(world.Seed);
            var at = new BlockPosition(8, 1, 8);
            world.SetBlock(at, BlockRegistry.Reedgrass);
            farm.TrackCrop(at);
            Func<BlockPosition, int> read = _ => throw new InvalidOperationException("Unexpected light request");
            farm.TickGrowth(world, 0, read);
            farm.TickGrowth(world, 1, read);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 2; tick < world.GrowthIntervalTicks; tick++) farm.TickGrowth(world, tick, read);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(bytes, Is.Zero);
        }

        // For a reader of the log, not a limit: machines differ too much to assert a time.
        [Test]
        public void ReportTheTimeOfAGrowthCheck()
        {
            foreach (int seed in new[] { 6401, 2718 })
            {
                Peer plain = new(seed, Columns()), quick = new(seed, Columns());
                plain.Farm.TickGrowth(plain.World, 0, plain.Both);
                quick.Farm.TickGrowth(quick.World, 0, quick.Light);
                for (int check = 1; check <= 3; check++)
                {
                    var watch = Stopwatch.StartNew();
                    plain.Farm.TickGrowth(plain.World, (long)check * plain.World.GrowthIntervalTicks, plain.Both);
                    double slow = watch.Elapsed.TotalMilliseconds;
                    watch.Restart();
                    quick.Farm.TickGrowth(quick.World, (long)check * quick.World.GrowthIntervalTicks, quick.Light);
                    TestContext.WriteLine($"seed {seed} check {check}: {plain.Farm.TrackedCropCount} crops, asking always {slow:F1} ms, now {watch.Elapsed.TotalMilliseconds:F1} ms");
                }
                Assert.That(quick.Grown, Is.EqualTo(plain.Grown));
            }
        }
    }
}
