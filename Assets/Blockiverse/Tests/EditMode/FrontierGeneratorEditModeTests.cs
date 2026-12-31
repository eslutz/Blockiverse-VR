using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    // ADR 0013 step 2: the frontier generator.
    public sealed class FrontierGeneratorEditModeTests
    {
        const int Edge = WorldConstants.ChunkSize;

        static IEnumerable<BlockPosition> Column(int cx, int cz, int height)
        {
            for (int y = 0; y < height; y++)
            for (int z = cz * Edge; z < (cz + 1) * Edge; z++)
            for (int x = cx * Edge; x < (cx + 1) * Edge; x++)
                yield return new BlockPosition(x, y, z);
        }

        [TestCase(6401)]
        [TestCase(2718)]
        public void CancelledAndUnrelatedColumnsDoNotChangeSubsequentTerrainOrTreeState(int seed)
        {
            var bounds = new WorldBounds(64, 128, 64);
            var expected = new VoxelWorld(bounds, Edge, seed);
            var actual = new VoxelWorld(bounds, Edge, seed);
            var generator = new FrontierGenerator(seed, bounds.Height);
            expected.LoadFrontierColumn(-5, 6);
            new FrontierGenerator(seed, bounds.Height).Generate(expected, -5, 6);

            actual.LoadFrontierColumn(-5, 6);
            Assert.Throws<OperationCanceledException>(() =>
                generator.Generate(actual, -5, 6, new System.Threading.CancellationToken(true)));
            generator.Generate(actual, 0, 0);
            generator.Generate(actual, -5, 6);
            foreach (var cell in Column(-5, 6, bounds.Height))
                if (expected.GetBlock(cell) != actual.GetBlock(cell) ||
                    expected.GetBlockState(cell) != actual.GetBlockState(cell))
                    Assert.Fail($"Unexpected block or state at {cell} after cancellation and reuse");
        }

        // Underground, away from spawn and every generated site, a frontier
        // column holds what the core generator put there: strata, caves and veins.
        [TestCase(6401)]
        [TestCase(671)]
        public void UndergroundMatchesTheCoreGenerator(int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, seed);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var core = preset.GenerateNewWorld();
            var frontier = new FrontierGenerator(seed, 128);
            var compared = 0;
            var mismatches = new List<string>();
            int columns = 0;
            for (int cx = 2; cx < 10 && columns < 6; cx++)
            for (int cz = 2; cz < 10 && columns < 6; cz++)
            {
                int midX = cx * Edge + 8, midZ = cz * Edge + 8;
                if (Math.Abs(midX - settings.SpawnPosition.X) < 48 && Math.Abs(midZ - settings.SpawnPosition.Z) < 48) continue;
                if (preset.Sites.Landmarks.Any(s => Math.Abs(s.Feet.X - midX) < s.Radius + 30 && Math.Abs(s.Feet.Z - midZ) < s.Radius + 30))
                    continue;
                columns++;
                var copy = new VoxelWorld(core.Bounds, 16, seed);
                frontier.Generate(copy, cx, cz);
                foreach (var p in Column(cx, cz, 40))
                {
                    compared++;
                    if (core.GetBlock(p) != copy.GetBlock(p) && mismatches.Count < 20)
                        mismatches.Add($"{p}: core {core.GetBlock(p).Value} frontier {copy.GetBlock(p).Value}");
                }
            }
            Assume.That(columns, Is.GreaterThan(0), "no column clear of sites on this seed");
            Assert.That(mismatches, Is.Empty, $"{mismatches.Count} of {compared} cells differ");
        }

        [Test]
        public void AColumnIsTheSameWhateverOrderItsNeighboursGenerateInAndStaysInsideItself()
        {
            var bounds = new WorldBounds(96, 128, 96);
            var frontier = new FrontierGenerator(1234, 128);
            var alone = new VoxelWorld(bounds, 16, 1234);
            frontier.Generate(alone, 2, 2);
            foreach (var p in Column(1, 2, 128).Concat(Column(3, 2, 128)).Concat(Column(2, 1, 128)).Concat(Column(2, 3, 128)))
                Assert.That(alone.GetBlock(p), Is.EqualTo(BlockRegistry.Air), $"wrote outside its column at {p}");

            var crowd = new VoxelWorld(bounds, 16, 1234);
            foreach (var (x, z) in new[] { (3, 2), (2, 3), (1, 2), (2, 1), (2, 2) })
                frontier.Generate(crowd, x, z);
            foreach (var p in Column(2, 2, 128))
                Assert.That(crowd.GetBlock(p), Is.EqualTo(alone.GetBlock(p)), $"{p}");
        }

        [Test]
        public void FrontierLandHasSoilWaterOresAndTrees()
        {
            var frontier = new FrontierGenerator(6401, 128);
            var world = new VoxelWorld(new WorldBounds(256, 128, 256), 16, 6401);
            for (int cx = 0; cx < 16; cx++)
            for (int cz = 0; cz < 16; cz++)
                frontier.Generate(world, cx, cz);
            var found = new HashSet<BlockId>();
            foreach (var id in new[]
            {
                BlockRegistry.Deepmantle, BlockRegistry.Graystone, BlockRegistry.Freshwater, BlockRegistry.BranchwoodLog,
                BlockRegistry.RosycopperBloom
            })
            {
                var hits = new List<BlockPosition>();
                world.CollectBlockPositions(id, hits);
                if (hits.Count > 0) found.Add(id);
            }
            Assert.That(found, Is.SupersetOf(new[]
            {
                BlockRegistry.Deepmantle, BlockRegistry.Graystone, BlockRegistry.BranchwoodLog, BlockRegistry.RosycopperBloom
            }));
            for (int x = 0; x < 256; x += 37)
            for (int z = 0; z < 256; z += 41)
            {
                int surface = frontier.SurfaceY(x, z);
                Assert.That(world.GetBlock(new BlockPosition(x, 0, z)), Is.EqualTo(BlockRegistry.Deepmantle));
                // Caves never reach the top three blocks, so the surface is always solid ground.
                Assert.That(world.GetBlock(new BlockPosition(x, surface, z)), Is.Not.EqualTo(BlockRegistry.Air));
            }
        }
    }
}
