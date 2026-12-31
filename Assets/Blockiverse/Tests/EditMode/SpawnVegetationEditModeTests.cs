using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class SpawnVegetationEditModeTests
    {
        [Test]
        public void WildReedsRequireConnectedShallowWaterOfTheCorrectKind()
        {
            var world = new VoxelWorld(new WorldBounds(32, 32, 32), 16, 6401);
            var bank = new BlockPosition(15, 8, 8);
            var middle = new BlockPosition(16, 8, 8);
            var water = new BlockPosition(17, 8, 8);
            world.SetBlock(bank, BlockRegistry.Claybed);
            world.SetBlock(middle, BlockRegistry.Claybed);
            world.SetBlock(water, BlockRegistry.Freshwater);
            Assert.That(ShorelineHabitat.Connected(world, bank, BlockRegistry.Freshwater));
            Assert.That(ShorelineHabitat.Connected(world, bank, BlockRegistry.Brine), Is.False);
            Assert.That(ShorelineHabitat.Connected(world, bank, BlockRegistry.Freshwater, streamed: true), Is.False,
                "A frontier worker must never depend on the generation order of adjacent columns.");
            world.SetBlock(water, BlockRegistry.Brine);
            Assert.That(ShorelineHabitat.Connected(world, bank, BlockRegistry.Brine));
            world.SetBlock(new BlockPosition(16, 9, 8), BlockRegistry.Graystone);
            Assert.That(ShorelineHabitat.Connected(world, bank, BlockRegistry.Brine), Is.False);
            world.SetBlock(new BlockPosition(16, 9, 8), BlockRegistry.Air);
            world.SetBlock(water, BlockRegistry.Air);
            world.SetBlock(new BlockPosition(17, 6, 8), BlockRegistry.Brine);
            Assert.That(ShorelineHabitat.Connected(world, bank, BlockRegistry.Brine), Is.False);
            world.SetBlock(new BlockPosition(18, 8, 8), BlockRegistry.Freshwater);
            Assert.That(ShorelineHabitat.Connected(world, bank, BlockRegistry.Freshwater), Is.False);
        }

        [TestCase(101652131)] // The supply island fills part of the original channel.
        [TestCase(6401)]      // A waterside lamp replaces a shallow cell with a plank.
        [TestCase(424242)]    // Salt and fresh banks occur in the same world.
        public void InlandWetlandSoilIsNotASourceOfReedsOrSilt(int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, seed,
                options: new WorldCreationOptions(StartingBiome.Wetland));
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = terrain.GenerateNewWorld();
            int fresh = 0, clay = 0, reeds = 0;
            for (int x = 0; x < world.Bounds.Width; x++)
            for (int z = 0; z < world.Bounds.Depth; z++)
            for (int y = 42; y < world.Bounds.Height - 1; y++)
            {
                var p = new BlockPosition(x, y, z);
                var block = world.GetBlock(p);
                if (block == BlockRegistry.Freshwater) fresh++;
                if (block == BlockRegistry.Claybed) clay++;
                if (block == BlockRegistry.Reedgrass || block == BlockRegistry.SaltReed)
                {
                    reeds++;
                    var support = new BlockPosition(x, y - 1, z);
                    var water = block == BlockRegistry.Reedgrass ? BlockRegistry.Freshwater : BlockRegistry.Brine;
                    Assert.That(ShorelineHabitat.Connected(world, support, water), Is.True, p.ToString());
                }
                if (block == BlockRegistry.RiverSilt)
                    Assert.That(world.GetBlock(new BlockPosition(x, y + 1, z)) == BlockRegistry.Freshwater ||
                        ShorelineHabitat.Connected(world, p, BlockRegistry.Freshwater), Is.True, p.ToString());
            }
            Assert.That(fresh, Is.Positive);
            Assert.That(clay, Is.Positive);
            Assert.That(reeds, Is.Positive);
        }

        [TestCase(101652131, 192)] // Tiny wetland island from the first-session test.
        [TestCase(6401, 128)]
        [TestCase(97531, 128)]
        [TestCase(424242, 128)]
        [TestCase(94, 192)] // Dunes
        public void NewSurvivalWorldHasHandHarvestableResourcesNearAClearStart(int seed, int width)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(width, 128, width, 16, seed);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = terrain.GenerateNewWorld();
            var rules = BlockHarvestRuleSet.CreateDefault();
            BlockPosition spawn = settings.SpawnPosition;
            int logs = 0, fiber = 0, food = 0, water = 0;
            // Count the actual hand drop instead of assuming a mature plant or a sickle.
            for (int dx = -16; dx <= 16; dx++)
            for (int dz = -16; dz <= 16; dz++)
            {
                int distance = dx * dx + dz * dz;
                if (distance > 16 * 16) continue;
                for (int y = 40; y < world.Bounds.Height; y++)
                {
                    var block = world.GetBlock(new BlockPosition(spawn.X + dx, y, spawn.Z + dz));
                    if (block == BlockRegistry.Freshwater || block == BlockRegistry.Brine) water++;
                    if (block == BlockRegistry.Air || !rules.TryGet(block, out BlockHarvestRule rule)) continue;
                    if (block == BlockRegistry.BranchwoodLog)
                    {
                        Assert.That(distance, Is.GreaterThan(25), "Tree in the approach");
                        logs += rule.Drop.Count;
                    }
                    if (rule.Drop.ItemId == ItemId.ReedFiber) fiber += rule.Drop.Count;
                    if (rule.Drop.ItemId == ItemId.BerryCluster) food += rule.Drop.Count;
                }
            }
            Assert.That(logs, Is.GreaterThanOrEqualTo(16));
            Assert.That(fiber, Is.GreaterThanOrEqualTo(12));
            if (seed == 94) Assert.That(water, Is.Positive);
            else Assert.That(food, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void StarterPlantsUseTheExistingSaveAndLateJoinDeltaPathOnlyOnce()
        {
            const int seed = 101652131;
            var fresh = WorldSaveGeneration.GenerateNewWorld("survival_terrain", seed, 192, 192);
            var duplicate = WorldSaveGeneration.GenerateNewWorld("survival_terrain", seed, 192, 192);
            Assert.That(duplicate.World.GetChangedBlocks(), Is.EquivalentTo(fresh.World.GetChangedBlocks()));
            var supply = fresh.World.GetChangedBlocks().First(c => c.NewBlock == BlockRegistry.Reedgrass ||
                c.NewBlock == BlockRegistry.MeadowTuft || c.NewBlock == BlockRegistry.BranchwoodLog);
            fresh.World.SetBlock(supply.Position, BlockRegistry.Air);
            var path = Path.Combine(Path.GetTempPath(), $"blockiverse-supply-{Guid.NewGuid():N}.vxlworld");
            try
            {
                var service = new WorldSaveService();
                service.Save(path, "Pine Inlet", fresh.World,
                    extras: new WorldSaveExtras { HasSpawnPosition = true, SpawnPosition = fresh.Settings.SpawnPosition });
                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                var saved = WorldSaveGeneration.Regenerate(result.Data);
                var joining = WorldSaveGeneration.GenerateWorld(
                    fresh.GenerationPreset, BlockRegistry.Default, fresh.Settings);
                Assert.That(result.Data.TerrainRevision, Is.EqualTo(TerrainRevision.GradedSettlements));
                var earlier = WorldSaveGeneration.GenerateWorld(CreativeWorldGenerationPreset.SurvivalSpacedVegetation,
                    BlockRegistry.Default, fresh.Settings);
                Assert.That(earlier.World.TerrainRevision, Is.EqualTo(TerrainRevision.SpacedVegetation));
                Assert.Throws<InvalidOperationException>(() => result.ApplyTo(earlier.World));
                Assert.Throws<IOException>(() => service.Save(path, "Old base", earlier.World));
                Assert.That(service.Load(path).Data.TerrainRevision, Is.EqualTo(TerrainRevision.GradedSettlements));
                var original = WorldSaveGeneration.GenerateWorld(CreativeWorldGenerationPreset.SurvivalLite,
                    BlockRegistry.Default, fresh.Settings);
                Assert.Throws<InvalidOperationException>(() => result.ApplyTo(original.World));
                Assert.That(saved.GenerationPreset, Is.EqualTo(fresh.GenerationPreset));
                Assert.That(saved.World.GetChangedBlocks(), Is.Empty);
                Assert.That(joining.World.GetChangedBlocks(), Is.Empty);
                result.ApplyTo(saved.World, preserveLoadedBlockChanges: true);
                foreach (BlockChange c in saved.World.GetChangedBlocks())
                    joining.World.SetBlock(c.Position, c.NewBlock);
                foreach (BlockChange c in duplicate.World.GetChangedBlocks())
                {
                    var expected = fresh.World.GetBlock(c.Position);
                    Assert.That(saved.World.GetBlock(c.Position), Is.EqualTo(expected));
                    Assert.That(joining.World.GetBlock(c.Position), Is.EqualTo(expected));
                }
                Assert.That(saved.World.GetBlock(supply.Position), Is.EqualTo(BlockRegistry.Air));
                AssertIdenticalBlocks(fresh.World, saved.World);
                AssertIdenticalBlocks(fresh.World, joining.World);
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            }
        }

        static void AssertIdenticalBlocks(VoxelWorld expected, VoxelWorld actual)
        {
            for (int y = 0; y < expected.Bounds.Height; y++)
            for (int z = 0; z < expected.Bounds.Depth; z++)
            for (int x = 0; x < expected.Bounds.Width; x++)
            {
                var p = new BlockPosition(x, y, z);
                if (expected.GetBlock(p) != actual.GetBlock(p))
                    Assert.Fail($"Terrain mismatch at {p}: expected {expected.GetBlock(p)}, got {actual.GetBlock(p)}.");
            }
        }

        [TestCase(94, TerrainBiome.Dunes)]
        [TestCase(38, TerrainBiome.Tundra)]
        [TestCase(323, TerrainBiome.Highlands)]
        public void NewStartsUseLocalGroundAndOriginalSavesKeepTheirMeadowFloor(int seed, TerrainBiome biome)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, seed);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var spawn = settings.SpawnPosition;
            var floor = new BlockPosition(spawn.X, spawn.Y - 1, spawn.Z);
            Assert.That((TerrainBiome)new SurvivalBiomeResolver(seed, 128).BiomeIndexAt(spawn.X, spawn.Z), Is.EqualTo(biome));
            Assert.That(terrain.Generate().GetBlock(floor), Is.EqualTo(BlockRegistry.MeadowTurf));
            var ground = terrain.GenerateNewWorld().GetBlock(floor);
            if (biome == TerrainBiome.Dunes)
                Assert.That(ground, Is.EqualTo(BlockRegistry.PaleSand));
            else if (biome == TerrainBiome.Tundra)
                Assert.That(ground, Is.EqualTo(BlockRegistry.Snowpack).Or.EqualTo(BlockRegistry.SnowcapTurf));
            else Assert.That(ground, Is.EqualTo(BlockRegistry.Graystone).Or.EqualTo(BlockRegistry.ShingleGravel));
        }

        [Test]
        public void GeneratedTreesLeaveGapsAcrossChunkEdgesAndStayWithinChunkBudgets()
        {
            const int size = 192, seed = 323;
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(size, 128, size, 16, seed);
            var generator = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = generator.Generate(TerrainRevision.SpacedVegetation);
            var resolver = new SurvivalBiomeResolver(seed, 128);
            var roots = new List<(int x, int z, int distance)>();
            var counts = new Dictionary<(int, int, TerrainBiome), int>();
            int canopies = 0;
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                int height = resolver.SurfaceHeight(x, z);
                if ((x - size / 2) * (x - size / 2) + (z - size / 2) * (z - size / 2) <= 8 * 8) continue;
                for (int y = height + 1; y < world.Bounds.Height; y++)
                    if (world.GetBlock(new BlockPosition(x, y, z)) == BlockRegistry.Leafmoss)
                    {
                        canopies++;
                        break;
                    }
                if (world.GetBlock(new BlockPosition(x, height + 1, z)) != BlockRegistry.BranchwoodLog) continue;
                // Distinguish trees from the logs used in generated structures.
                if (world.GetBlock(new BlockPosition(x, height + 3, z)) != BlockRegistry.BranchwoodLog ||
                    world.GetBlock(new BlockPosition(x, height + 4, z)) != BlockRegistry.BranchwoodLog) continue;
                TerrainBiome b = (TerrainBiome)resolver.BiomeIndexAt(x, z);
                (int max, int distance) = b switch
                {
                    TerrainBiome.Highlands => (4, 9), TerrainBiome.Meadow => (5, 6),
                    TerrainBiome.Pinewild => (16, 5), TerrainBiome.Wetland => (6, 6),
                    TerrainBiome.Dunes => (1, 12), TerrainBiome.Drybrush => (4, 7),
                    _ => (3, 7)
                };
                var key = (x / 16, z / 16, b);
                counts.TryGetValue(key, out int count);
                counts[key] = count + 1;
                Assert.That(count + 1, Is.LessThanOrEqualTo(max), key.ToString());
                foreach (var root in roots)
                {
                    int limit = Math.Max(distance, root.distance);
                    if ((x - root.x) * (x - root.x) + (z - root.z) * (z - root.z) < limit * limit)
                        Assert.Fail($"Trees too close at {x},{z} and {root.x},{root.z}.");
                }
                roots.Add((x, z, distance));
            }
            Assert.That(roots.Count, Is.GreaterThan(15));
            Assert.That(canopies, Is.LessThan(size * size / 2));
            Assert.That(world.GetChangedBlocks(), Is.Empty);
        }

        [Test]
        public void MissingRevisionRebuildsTheOriginalSeedAndUnknownRevisionDoesNotOpen()
        {
            var root = Path.Combine(Path.GetTempPath(), $"blockiverse-revision-{Guid.NewGuid():N}");
            var path = Path.Combine(root, "old.vxlworld");
            var service = new WorldSaveService();
            try
            {
                var settings = WorldGenerationSettings.CreateSurvivalTerrain(64, 128, 64, 16, 6401);
                var original = new SurvivalTerrainPreset(BlockRegistry.Default, settings).Generate();
                service.Save(path, "Legacy", original,
                    extras: new WorldSaveExtras { HasSpawnPosition = true, SpawnPosition = settings.SpawnPosition });
                var manifest = Path.Combine(path, "manifest.json");
                string json = File.ReadAllText(manifest);
                string missing = string.Join("\n", File.ReadAllLines(manifest).Where(line => !line.Contains("TerrainRevision")));
                Assert.That(missing, Does.Not.Contain("TerrainRevision"));
                File.WriteAllText(manifest, missing);
                var legacy = service.Load(path);
                Assert.That(legacy.Success, Is.True, legacy.Error);
                var restored = WorldSaveGeneration.Regenerate(legacy.Data);
                Assert.That(restored.GenerationPreset, Is.EqualTo(CreativeWorldGenerationPreset.SurvivalLite));
                AssertIdenticalBlocks(original, restored.World);

                var unknown = UnityEngine.JsonUtility.FromJson<VxlwManifest>(json);
                unknown.TerrainRevision = (TerrainRevision)129;
                File.WriteAllText(manifest, UnityEngine.JsonUtility.ToJson(unknown));
                Assert.That(service.Load(path).Success, Is.False);
                Assert.That(WorldSaveService.EnumerateSaves(root), Is.Empty);
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    WorldSaveGeneration.GenerateWorld((CreativeWorldGenerationPreset)129, BlockRegistry.Default, settings));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
        }

        [Test]
        public void StartingMaterialsUseSurvivalRulesetMiningHardness()
        {
            var rules = BlockHarvestRuleSet.CreateDefault();
            Assert.That(rules.Get(BlockRegistry.BranchwoodLog).Hardness, Is.EqualTo(1.6f));
            foreach (var id in new[] { BlockRegistry.Reedgrass, BlockRegistry.Reedgrass_S1,
                                      BlockRegistry.Reedgrass_S2, BlockRegistry.Reedgrass_S3 })
                Assert.That(rules.Get(id).Hardness, Is.EqualTo(0.1f));
        }
    }
}
