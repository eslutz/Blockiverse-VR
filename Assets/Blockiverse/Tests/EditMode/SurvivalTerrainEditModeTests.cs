using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class SurvivalTerrainEditModeTests
    {
        const int EasterEggSeed = 8675309;
        const int EasterEggWatchpostOffsetX = 8;
        const int EasterEggWatchpostOffsetZ = -2;

        [Test]
        public void SurvivalTerrainSettingsUseExpectedBoundsChunkAndSeed()
        {
            const int seed = 642064;

            WorldGenerationSettings settings = WorldGenerationSettings.CreateDefaultSurvivalTerrain(seed);

            Assert.That(settings.Bounds, Is.EqualTo(new WorldBounds(128, WorldConstants.WorldMaxY + 1, 128)));
            Assert.That(settings.ChunkSize, Is.EqualTo(WorldConstants.ChunkSize));
            Assert.That(settings.Seed, Is.EqualTo(seed));
            Assert.That(settings.Bounds.Contains(settings.SpawnPosition), Is.True);
        }

        [TestCase(6401)]
        [TestCase(112358)]
        [TestCase(424242)]
        [TestCase(97531)]
        public void SurvivalTerrainSpawnFloorMatchesSurroundingTerrainAboveSeaLevel(int seed)
        {
            // This catches a return to the old fixed sea-level spawn pad, which could carve a
            // deep hole when the terrain around the world centre was elevated.
            WorldGenerationSettings settings = WorldGenerationSettings.CreateDefaultSurvivalTerrain(seed);
            var resolver = new SurvivalBiomeResolver(seed, settings.Bounds.Height);
            var surroundingHeights = new List<int>();

            for (int dx = -8; dx <= 8; dx++)
            {
                for (int dz = -8; dz <= 8; dz++)
                {
                    int distanceSquared = dx * dx + dz * dz;
                    if (distanceSquared < 36 || distanceSquared > 64)
                        continue;

                    surroundingHeights.Add(resolver.SurfaceHeight(
                        settings.Bounds.Width / 2 + dx,
                        settings.Bounds.Depth / 2 + dz));
                }
            }

            surroundingHeights.Sort();
            int expectedFloor = Math.Max(WorldConstants.SeaLevel, surroundingHeights[surroundingHeights.Count / 2]);
            Assert.That(settings.SpawnPosition.Y - 1, Is.EqualTo(expectedFloor));
        }

        [Test]
        public void WetSpawnStartsAboveWaterAndExistingSavesKeepTheirOriginalTerrain()
        {
            const int seed = 6401;
            var fresh = WorldSaveGeneration.GenerateDefaultWorld(seed);
            BlockPosition spawn = fresh.Settings.SpawnPosition;
            Assert.That(spawn, Is.EqualTo(new BlockPosition(64, WorldConstants.SeaLevel + 1, 64)));
            Assert.That(fresh.World.GetBlock(spawn), Is.EqualTo(BlockRegistry.Air));
            Assert.That(fresh.World.GetBlock(new BlockPosition(64, spawn.Y - 1, 64)), Is.Not.EqualTo(BlockRegistry.Air));
            var save = new WorldSaveData
            {
                SchemaVersion = WorldSaveService.CurrentSchemaVersion, Seed = seed,
                Width = 128, Height = 128, Depth = 128, ChunkSize = WorldConstants.ChunkSize,
                WorldPreset = "survival_terrain",
            };
            Assert.That(WorldSaveGeneration.Regenerate(save).Settings.SpawnPosition, Is.EqualTo(new BlockPosition(64, 61, 64)));
            save.HasSpawnPosition = true;
            save.SpawnX = 64;
            save.SpawnZ = 64;
            save.SpawnY = 63;
            Assert.That(WorldSaveGeneration.Regenerate(save).Settings.SpawnPosition, Is.EqualTo(new BlockPosition(64, 63, 64)));
        }

        [Test]
        public void GeneratedWorldsFitUnderCanonicalHeightWithAirHeadroom()
        {
            // R4b: the world is capped at WorldMaxY (127). Terrain peaks plus everything authored on
            // top of them (trees, surface ruins, surface nodes) must stay strictly under the ceiling
            // so the topmost layer is always air — no clamped plateaus pressed against the lid.
            foreach (int seed in new[] { 6401, 112358, 424242, 97531, EasterEggSeed })
            {
                VoxelWorld world = GenerateSurvivalWorld(seed);
                int highestNonAir = HighestNonAirY(world);

                Assert.That(highestNonAir, Is.LessThan(WorldConstants.WorldMaxY),
                    $"Seed {seed}: generated content reached the world ceiling (y={highestNonAir}); expected air headroom under WorldMaxY ({WorldConstants.WorldMaxY}).");
            }
        }

        [Test]
        public void FlatBuilderPresetFitsWellUnderCanonicalHeight()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(
                width: 64,
                height: WorldConstants.WorldMaxY + 1,
                depth: 64,
                chunkSize: WorldConstants.ChunkSize,
                seed: 1001,
                groundHeight: WorldConstants.SeaLevel);

            VoxelWorld flat = new FlatBuilderPreset(registry, settings).Generate();
            Assert.That(HighestNonAirY(flat), Is.LessThan(WorldConstants.WorldMaxY),
                "Flat builder ground must sit well under the world ceiling.");
        }

        static int HighestNonAirY(VoxelWorld world)
        {
            for (int y = world.Bounds.Height - 1; y >= 0; y--)
            {
                for (int x = 0; x < world.Bounds.Width; x++)
                {
                    for (int z = 0; z < world.Bounds.Depth; z++)
                    {
                        if (world.GetBlock(new BlockPosition(x, y, z)) != BlockRegistry.Air)
                            return y;
                    }
                }
            }

            return -1;
        }

        [Test]
        public void SurvivalTerrainPresetIsDeterministicForSameSeed()
        {
            VoxelWorld first = GenerateSurvivalWorld(seed: EasterEggSeed);
            VoxelWorld second = GenerateSurvivalWorld(seed: EasterEggSeed);

            AssertWorldsEqual(first, second);
        }

        [Test]
        public void EasterEggSeedPlacesGuaranteedWatchpostNearSpawn()
        {
            (VoxelWorld world, SurvivalTerrainPreset preset, WorldGenerationSettings settings) =
                GenerateSurvivalPreset(EasterEggSeed);

            BlockPosition stationPos = EasterEggWatchpostStationPosition(settings);
            BlockPosition cratePos = EasterEggWatchpostCratePosition(settings);
            BlockPosition lightPos = EasterEggWatchpostLightPosition(settings);

            Assert.That(world.GetBlock(stationPos), Is.EqualTo(BlockRegistry.MendBench),
                $"Expected the guaranteed weathered watchpost Mend Bench at {stationPos}.");
            Assert.That(world.GetBlock(cratePos), Is.EqualTo(BlockRegistry.StorageCrate),
                $"Expected the guaranteed weathered watchpost Storage Crate at {cratePos}.");
            Assert.That(world.GetBlock(lightPos), Is.EqualTo(BlockRegistry.Glowwick),
                $"Expected the guaranteed weathered watchpost Glowwick at {lightPos}.");

            Assert.That(preset.ContainerLoot.Any(loot => loot.Position.Equals(cratePos) && loot.Items.Count > 0), Is.True,
                "The guaranteed watchpost crate should emit deterministic loot through the preset container-loot sink.");
        }

        [Test]
        public void AdjacentSeedDoesNotPlaceGuaranteedWatchpostAtEasterEggCoordinates()
        {
            (VoxelWorld world, _, WorldGenerationSettings settings) =
                GenerateSurvivalPreset(EasterEggSeed + 1);

            bool hasGuaranteedWatchpost =
                world.GetBlock(EasterEggWatchpostStationPosition(settings)) == BlockRegistry.MendBench &&
                world.GetBlock(EasterEggWatchpostCratePosition(settings)) == BlockRegistry.StorageCrate &&
                world.GetBlock(EasterEggWatchpostLightPosition(settings)) == BlockRegistry.Glowwick;

            Assert.That(hasGuaranteedWatchpost, Is.False,
                "The guaranteed near-spawn watchpost must be gated to the explicit Easter egg seed.");
        }

        [Test]
        public void SurvivalTerrainPresetVariesTerrainForDifferentSeeds()
        {
            VoxelWorld first = GenerateSurvivalWorld(seed: 1401);
            VoxelWorld second = GenerateSurvivalWorld(seed: 2609);

            int differentColumns = 0;
            for (int x = 0; x < first.Bounds.Width; x += 2)
            {
                for (int z = 0; z < first.Bounds.Depth; z += 2)
                {
                    if (FindSurfaceY(first, x, z) != FindSurfaceY(second, x, z))
                        differentColumns++;
                }
            }

            Assert.That(differentColumns, Is.GreaterThan(512));
        }

        [Test]
        public void SurvivalTerrainKeepsFluidBelowTheWaterTable()
        {
            // Terrain heights straddle sea level, but a single seed's map can sit entirely above
            // it — scan a few seeds and validate the first that generates water (same pattern as
            // the container-loot seed scan).
            bool foundFluid = false;

            for (int seed = 1; seed <= 6 && !foundFluid; seed++)
            {
                var (world, preset, _) = GenerateSurvivalPreset(seed);
                int fluidBelowTable = 0;
                int fluidAtOrAboveTable = 0;

                for (int y = 0; y < world.Bounds.Height; y++)
                {
                    for (int x = 0; x < world.Bounds.Width; x++)
                    {
                        for (int z = 0; z < world.Bounds.Depth; z++)
                        {
                            BlockId block = world.GetBlock(new BlockPosition(x, y, z));
                            if (block != BlockRegistry.Freshwater && block != BlockRegistry.Brine)
                                continue;

                            // Spring pools and masonry cisterns are individually
                            // sealed structures, independent of the terrain flood.
                            if (IsBasin(preset.Sites, x, y, z, block))
                            {
                                foreach (var d in BasinWalls)
                                {
                                    var wall = world.GetBlock(new BlockPosition(x + d.X, y + d.Y, z + d.Z));
                                    Assert.That(wall == block || BlockRegistry.Default.Get(wall).IsSolid, Is.True,
                                        $"Seed {seed}: leaking basin at {x},{y},{z} toward {d}.");
                                }
                            }
                            else if (y < WorldConstants.SeaLevel) fluidBelowTable++;
                            else fluidAtOrAboveTable++;
                        }
                    }
                }

                Assert.That(fluidAtOrAboveTable, Is.Zero,
                    $"Seed {seed}: fluid above the §5.4 water table (the fill tops out at SeaLevel-1).");
                foundFluid = fluidBelowTable > 0;
            }

            Assert.That(foundFluid, Is.True,
                "Expected at least one scanned seed to flood columns below sea level (§5.4).");
        }

        static readonly BlockPosition[] BasinWalls =
        {
            new(0, -1, 0), new(-1, 0, 0), new(1, 0, 0), new(0, 0, -1), new(0, 0, 1)
        };

        static bool IsBasin(WorldSites sites, int x, int y, int z, BlockId fluid)
        {
            foreach (var p in sites.Pools)
            {
                int dx = x - p.X, dz = z - p.Z;
                if (dx * dx + dz * dz < 25 && y < p.Y && y >= p.Y - 5) return true;
            }
            if (fluid == BlockRegistry.Freshwater && sites.TryFind(WorldSites.Village, out var v))
                return x - v.X is >= 4 and <= 9 && z - v.Z is >= 5 and <= 9 &&
                    y - v.Y < 0 && y - v.Y >= (z - v.Z == 5 ? -1 : -2);
            if (fluid == BlockRegistry.Brine && sites.TryFind(WorldSites.Market, out var m))
                return x - m.X is >= 11 and <= 14 && z - m.Z is >= -6 and <= -3 &&
                    y - m.Y < 0 && y - m.Y >= 10 - (x - m.X);
            return false;
        }

        [Test]
        public void SurvivalTerrainPlacesEmberflowPoolsOnlyInDeepCaves()
        {
            // Deep cave pockets roll a 10% emberflow flood (§5.4/§5.5), so a single seed may
            // legitimately have none — scan seeds for the first that places a pool, while
            // validating the depth ceiling on every world along the way.
            bool foundEmberflow = false;

            for (int seed = 1; seed <= 8 && !foundEmberflow; seed++)
            {
                VoxelWorld world = GenerateSurvivalWorld(seed);
                int sourcesBelowCeiling = 0;
                int sourcesAtOrAboveCeiling = 0;
                int flowCells = 0;

                for (int y = 0; y < world.Bounds.Height; y++)
                {
                    for (int x = 0; x < world.Bounds.Width; x++)
                    {
                        for (int z = 0; z < world.Bounds.Depth; z++)
                        {
                            BlockId block = world.GetBlock(new BlockPosition(x, y, z));
                            if (block == BlockRegistry.Emberflow)
                            {
                                if (y < 18)
                                    sourcesBelowCeiling++;
                                else
                                    sourcesAtOrAboveCeiling++;
                            }
                            else if (block == BlockRegistry.EmberflowFlow)
                            {
                                flowCells++;
                            }
                        }
                    }
                }

                Assert.That(sourcesAtOrAboveCeiling, Is.Zero,
                    $"Seed {seed}: emberflow above the §5.4 deep-cave ceiling (y<18).");
                Assert.That(flowCells, Is.Zero,
                    $"Seed {seed}: worldgen places only emberflow sources; flow cells come from the simulation.");
                foundEmberflow = sourcesBelowCeiling > 0;
            }

            Assert.That(foundEmberflow, Is.True,
                "Expected at least one scanned seed to flood a deep cave pocket with emberflow (§5.4).");
        }

        [Test]
        public void SurvivalTerrainPresetFailsFastWhenWorldHeightCannotFitTerrainBand()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(
                width: 32,
                height: 64,
                depth: 32,
                chunkSize: WorldConstants.ChunkSize,
                seed: 24601,
                groundHeight: 32);

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new SurvivalTerrainPreset(registry, settings).Generate());

            Assert.That(exception.Message, Does.Contain("world height"));
        }

        [Test]
        public void SurvivalTerrainPresetKeepsSpawnAreaClearAndFloored()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            WorldGenerationSettings settings = WorldGenerationSettings.CreateDefaultSurvivalTerrain(seed: 112358);
            VoxelWorld world = new SurvivalTerrainPreset(registry, settings).Generate();

            const int clearRadius = 3;
            const int headroom = 3;
            BlockPosition spawn = settings.SpawnPosition;

            for (int dx = -clearRadius; dx <= clearRadius; dx++)
            {
                for (int dz = -clearRadius; dz <= clearRadius; dz++)
                {
                    if (dx * dx + dz * dz > clearRadius * clearRadius)
                        continue;

                    int x = spawn.X + dx;
                    int z = spawn.Z + dz;
                    var floorPosition = new BlockPosition(x, spawn.Y - 1, z);
                    BlockId floorBlock = world.GetBlock(floorPosition);

                    Assert.That(registry.Get(floorBlock).IsSolid, Is.True, $"Expected solid spawn floor at {floorPosition}.");
                    Assert.That(registry.Get(floorBlock).Category, Is.EqualTo(BlockCategory.Terrain), $"Expected terrain spawn floor at {floorPosition}.");

                    var supportPosition = new BlockPosition(x, spawn.Y - 2, z);
                    Assert.That(world.GetBlock(supportPosition), Is.Not.EqualTo(BlockRegistry.Air), $"Expected solid spawn support at {supportPosition}.");

                    for (int y = spawn.Y; y <= spawn.Y + headroom; y++)
                    {
                        var clearPosition = new BlockPosition(x, y, z);
                        Assert.That(world.GetBlock(clearPosition), Is.EqualTo(BlockRegistry.Air), $"Expected clear spawn air at {clearPosition}.");
                    }
                }
            }
        }

        [Test]
        public void SurvivalTerrainPresetCarvesBoundedUndergroundCavesBelowSurface()
        {
            VoxelWorld world = GenerateSurvivalWorld(seed: 424242);
            int undergroundAir = 0;
            int undergroundSolid = 0;

            for (int x = 0; x < world.Bounds.Width; x++)
            {
                for (int z = 0; z < world.Bounds.Depth; z++)
                {
                    int surfaceY = FindSurfaceY(world, x, z);
                    for (int y = 1; y <= surfaceY - 3; y++)
                    {
                        BlockId block = world.GetBlock(new BlockPosition(x, y, z));
                        if (block == BlockRegistry.Air)
                            undergroundAir++;
                        else
                            undergroundSolid++;
                    }
                }
            }

            Assert.That(undergroundAir, Is.InRange(1500, 200000));
            Assert.That(undergroundAir, Is.LessThan(undergroundSolid / 5));
        }

        [Test]
        public void SurvivalTerrainPresetPlacesRenderableTerrainLayers()
        {
            VoxelWorld world = GenerateSurvivalWorld(seed: 5050);

            int graystoneCount = 0;
            int subsoilCount = 0;
            int surfaceCount = 0;

            for (int x = 0; x < world.Bounds.Width; x += 4)
            {
                for (int z = 0; z < world.Bounds.Depth; z += 4)
                {
                    int surfaceY = FindSurfaceY(world, x, z);

                    for (int y = 0; y < surfaceY - 4; y++)
                    {
                        BlockId block = world.GetBlock(new BlockPosition(x, y, z));
                        if (block == BlockRegistry.Graystone) graystoneCount++;
                    }

                    for (int y = surfaceY - 3; y < surfaceY; y++)
                    {
                        BlockId block = world.GetBlock(new BlockPosition(x, y, z));
                        if (block == BlockRegistry.LooseLoam || block == BlockRegistry.Graystone) subsoilCount++;
                    }

                    BlockId surf = world.GetBlock(new BlockPosition(x, surfaceY, z));
                    if (surf == BlockRegistry.MeadowTurf || surf == BlockRegistry.LooseLoam || surf == BlockRegistry.Graystone)
                        surfaceCount++;
                }
            }

            Assert.That(graystoneCount, Is.GreaterThan(0), "Expected Graystone in deep layers.");
            Assert.That(subsoilCount, Is.GreaterThan(0), "Expected subsoil blocks near surface.");
            Assert.That(surfaceCount, Is.GreaterThan(0), "Expected renderable surface blocks.");
        }

        [Test]
        public void SurvivalTerrainPresetPlacesOrderedUndergroundResourceVeins()
        {
            VoxelWorld world = GenerateSurvivalWorld(seed: 97531);
            var resourceCounts = new Dictionary<BlockId, int>
            {
                { BlockRegistry.EmbercoalSeam, 0 },
                { BlockRegistry.RosycopperBloom, 0 },
                { BlockRegistry.RustcoreOre, 0 }
            };

            for (int x = 0; x < world.Bounds.Width; x++)
            {
                for (int z = 0; z < world.Bounds.Depth; z++)
                {
                    int surfaceY = FindSurfaceY(world, x, z);
                    for (int y = 0; y < world.Bounds.Height; y++)
                    {
                        BlockId block = world.GetBlock(new BlockPosition(x, y, z));
                        if (!resourceCounts.ContainsKey(block))
                            continue;

                        Assert.That(y, Is.LessThanOrEqualTo(surfaceY - 3), $"Expected resource {block} below surface at ({x}, {y}, {z}).");
                        resourceCounts[block]++;
                    }
                }
            }

            Assert.That(resourceCounts[BlockRegistry.EmbercoalSeam], Is.InRange(3000, 80000));
            Assert.That(resourceCounts[BlockRegistry.RosycopperBloom], Is.InRange(1000, 50000));
            Assert.That(resourceCounts[BlockRegistry.RustcoreOre], Is.InRange(400, 25000));
            Assert.That(resourceCounts[BlockRegistry.EmbercoalSeam], Is.GreaterThan(resourceCounts[BlockRegistry.RosycopperBloom]));
            Assert.That(resourceCounts[BlockRegistry.RosycopperBloom], Is.GreaterThan(resourceCounts[BlockRegistry.RustcoreOre]));
        }

        [Test]
        public void ResourceRichTuningPreservesResourceIdentityAndDepthBands()
        {
            IReadOnlyList<ResourceVeinTuning> defaults = SurvivalResourceTuning.CreateDefault().ResourceVeins;
            IReadOnlyList<ResourceVeinTuning> rich = SurvivalResourceTuning.CreateResourceRich().ResourceVeins;

            Assert.That(rich.Count, Is.EqualTo(defaults.Count));

            for (int i = 0; i < defaults.Count; i++)
            {
                ResourceVeinTuning expected = defaults[i];
                ResourceVeinTuning actual = rich[i];

                Assert.That(actual.ResourceBlock, Is.EqualTo(expected.ResourceBlock));
                Assert.That(actual.Salt, Is.EqualTo(expected.Salt));
                Assert.That(actual.MinY, Is.EqualTo(expected.MinY));
                Assert.That(actual.MaxY, Is.EqualTo(expected.MaxY));
                Assert.That(actual.VerticalRadius, Is.EqualTo(expected.VerticalRadius));
                Assert.That(actual.ChancePermille, Is.EqualTo(Math.Min(1000, expected.ChancePermille * 2)));
                Assert.That(actual.Radius, Is.EqualTo(expected.Radius + 1));
            }
        }

        [Test]
        public void EasterEggSeedUsesRicherImplicitResourceTuning()
        {
            (VoxelWorld richWorld, _, _) = GenerateSurvivalPreset(EasterEggSeed);
            (VoxelWorld defaultWorld, _, _) = GenerateSurvivalPreset(EasterEggSeed, SurvivalResourceTuning.CreateDefault());

            int richResourceBlocks = CountResourceBlocks(richWorld);
            int defaultResourceBlocks = CountResourceBlocks(defaultWorld);

            Assert.That(richResourceBlocks, Is.GreaterThan(defaultResourceBlocks * 2),
                "The Easter egg seed should use the richer implicit resource profile unless explicit tuning is injected.");
        }

        [Test]
        public void SurvivalTerrainPresetSurfaceHeightsStayWithinCanonicalBounds()
        {
            VoxelWorld world = GenerateSurvivalWorld(seed: 7777);

            for (int x = 0; x < world.Bounds.Width; x += 4)
            {
                for (int z = 0; z < world.Bounds.Depth; z += 4)
                {
                    int surfaceY = FindSurfaceY(world, x, z);
                    Assert.That(surfaceY, Is.InRange(40, 190), $"Surface height out of canonical range at ({x},{z}).");
                }
            }
        }

        [Test]
        public void CreativeValidationWorldUsesGeneratedSurvivalTerrain()
        {
            GeneratedCreativeWorld generatedWorld = CreativeWorldManager.CreateDefaultGeneratedWorld(seed: 97531);
            VoxelWorld world = generatedWorld.World;

            Assert.That(generatedWorld.Settings.Bounds, Is.EqualTo(new WorldBounds(128, WorldConstants.WorldMaxY + 1, 128)));
            Assert.That(world.Bounds, Is.EqualTo(generatedWorld.Settings.Bounds));

            int[] sampledSurfaceHeights = Enumerable.Range(0, world.Bounds.Width / 8)
                .Select(index => FindSurfaceY(world, index * 8, index * 8))
                .Distinct()
                .ToArray();

            Assert.That(sampledSurfaceHeights.Length, Is.GreaterThan(1), "Creative validation should use varied survival terrain.");
            Assert.That(CountBlocks(world, BlockRegistry.EmbercoalSeam), Is.GreaterThan(0));
            Assert.That(world.GetBlock(generatedWorld.Settings.SpawnPosition), Is.EqualTo(BlockRegistry.Air));
        }

        [Test]
        public void FlatBuilderPresetGeneratesGroundAtSeaLevel()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(32, 128, 32, WorldConstants.ChunkSize, 1001, WorldConstants.SeaLevel);
            VoxelWorld world = new FlatBuilderPreset(registry, settings).Generate();

            int groundY = WorldConstants.SeaLevel - 1;
            for (int x = 0; x < world.Bounds.Width; x += 4)
            {
                for (int z = 0; z < world.Bounds.Depth; z += 4)
                {
                    Assert.That(world.GetBlock(new BlockPosition(x, groundY, z)), Is.EqualTo(BlockRegistry.MeadowTurf));
                    Assert.That(world.GetBlock(new BlockPosition(x, groundY - 1, z)), Is.EqualTo(BlockRegistry.LooseLoam));
                    Assert.That(world.GetBlock(new BlockPosition(x, groundY + 1, z)), Is.EqualTo(BlockRegistry.Air));
                }
            }
        }

        [Test]
        public void SurvivalTerrainGeneratesWildPlants()
        {
            VoxelWorld world = GenerateSurvivalWorld(seed: 6401);

            int wild = CountBlocks(world, BlockRegistry.Berrybush)
                     + CountBlocks(world, BlockRegistry.Reedgrass)
                     + CountBlocks(world, BlockRegistry.Thornbrush)
                     + CountBlocks(world, BlockRegistry.GrainStalk);

            Assert.That(wild, Is.GreaterThan(0), "The survival preset should scatter wild plants across biomes.");
        }

        [Test]
        public void SurvivalTerrainPlacesSurfaceResourceNodesAboveSolidGroundOutsideSpawn()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            WorldGenerationSettings settings = WorldGenerationSettings.CreateDefaultSurvivalTerrain(seed: 6401);
            VoxelWorld world = new SurvivalTerrainPreset(registry, settings).Generate();

            // The full SurfaceNodeTable block set (gathering nodes scattered at surfaceY + 1).
            var nodeBlocks = new HashSet<BlockId>
            {
                BlockRegistry.SurfacePebbles,
                BlockRegistry.FlintyShingle,
                BlockRegistry.ResinKnot,
                BlockRegistry.ShellgritBed,
                BlockRegistry.BrightsaltCrust,
            };

            // Mirrors SurvivalTerrainPreset.SpawnProtectedRadius: generated scatter must never
            // land within this horizontal distance of the spawn column.
            const int spawnProtectedRadius = 4;
            BlockPosition spawn = settings.SpawnPosition;
            int pebbleCount = 0;

            for (int x = 0; x < world.Bounds.Width; x++)
            {
                for (int z = 0; z < world.Bounds.Depth; z++)
                {
                    for (int y = 1; y < world.Bounds.Height; y++)
                    {
                        BlockId block = world.GetBlock(new BlockPosition(x, y, z));
                        if (!nodeBlocks.Contains(block))
                            continue;

                        if (block == BlockRegistry.SurfacePebbles)
                            pebbleCount++;

                        BlockId support = world.GetBlock(new BlockPosition(x, y - 1, z));
                        Assert.That(support, Is.Not.EqualTo(BlockRegistry.Air),
                            $"Expected the surface node {block} at ({x}, {y}, {z}) to sit directly above a surface block.");
                        Assert.That(registry.Get(support).IsSolid, Is.True,
                            $"Expected the surface node {block} at ({x}, {y}, {z}) to sit on a solid surface block, not {support}.");

                        int dx = x - spawn.X;
                        int dz = z - spawn.Z;
                        Assert.That(dx * dx + dz * dz, Is.GreaterThan(spawnProtectedRadius * spawnProtectedRadius),
                            $"Surface node {block} at ({x}, {y}, {z}) violates the spawn-protected radius.");
                    }
                }
            }

            Assert.That(pebbleCount, Is.GreaterThan(0),
                "The survival preset should scatter SurfacePebbles nodes one block above the surface.");
        }

        [Test]
        public void SurvivalTerrainExposesDeterministicContainerLoot()
        {
            // Loot is biome-weighted toward the no-loot pathmark_stones, and §5.4 lakes/seas now
            // skip structures on flooded columns, so any single seed may place zero loot crates.
            // Search a range of seeds for one that does, then assert the contents are deterministic
            // and correctly anchored on StorageCrate blocks.
            int seedWithLoot = -1;
            for (int seed = 1; seed <= 80 && seedWithLoot < 0; seed++)
            {
                var probe = new SurvivalTerrainPreset(BlockRegistry.CreateDefault(),
                    WorldGenerationSettings.CreateDefaultSurvivalTerrain(seed));
                probe.Generate();
                if (probe.ContainerLoot.Count > 0)
                    seedWithLoot = seed;
            }

            Assert.That(seedWithLoot, Is.GreaterThan(0),
                "At least one of the probed seeds should place a loot-bearing structure.");

            WorldGenerationSettings settings = WorldGenerationSettings.CreateDefaultSurvivalTerrain(seedWithLoot);
            var presetA = new SurvivalTerrainPreset(BlockRegistry.CreateDefault(), settings);
            VoxelWorld world = presetA.Generate();
            var presetB = new SurvivalTerrainPreset(BlockRegistry.CreateDefault(), settings);
            presetB.Generate();

            Assert.That(presetB.ContainerLoot.Count, Is.EqualTo(presetA.ContainerLoot.Count),
                "Container loot must be deterministic for the same seed.");

            foreach (StructureContainerLoot loot in presetA.ContainerLoot)
            {
                Assert.That(world.GetBlock(loot.Position), Is.EqualTo(BlockRegistry.StorageCrate));
                Assert.That(loot.Items.Count, Is.GreaterThan(0));
            }
        }

        static VoxelWorld GenerateSurvivalWorld(int seed)
        {
            (VoxelWorld world, _, _) = GenerateSurvivalPreset(seed);
            return world;
        }

        static (VoxelWorld world, SurvivalTerrainPreset preset, WorldGenerationSettings settings) GenerateSurvivalPreset(
            int seed,
            SurvivalResourceTuning resourceTuning = null)
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            WorldGenerationSettings settings = WorldGenerationSettings.CreateDefaultSurvivalTerrain(seed);
            var preset = new SurvivalTerrainPreset(registry, settings, resourceTuning);
            VoxelWorld world = preset.Generate();
            return (world, preset, settings);
        }

        static int CountResourceBlocks(VoxelWorld world)
        {
            var resourceBlocks = new HashSet<BlockId>(
                SurvivalResourceTuning.CreateDefault().ResourceVeins.Select(vein => vein.ResourceBlock));

            int count = 0;
            for (int y = 0; y < world.Bounds.Height; y++)
            {
                for (int x = 0; x < world.Bounds.Width; x++)
                {
                    for (int z = 0; z < world.Bounds.Depth; z++)
                    {
                        if (resourceBlocks.Contains(world.GetBlock(new BlockPosition(x, y, z))))
                            count++;
                    }
                }
            }

            return count;
        }

        static BlockPosition EasterEggWatchpostStationPosition(WorldGenerationSettings settings)
        {
            int baseX = settings.SpawnPosition.X + EasterEggWatchpostOffsetX;
            int baseY = settings.SpawnPosition.Y;
            int baseZ = settings.SpawnPosition.Z + EasterEggWatchpostOffsetZ;
            return new BlockPosition(baseX + 1, baseY, baseZ + 1);
        }

        static BlockPosition EasterEggWatchpostCratePosition(WorldGenerationSettings settings)
        {
            int baseX = settings.SpawnPosition.X + EasterEggWatchpostOffsetX;
            int baseY = settings.SpawnPosition.Y;
            int baseZ = settings.SpawnPosition.Z + EasterEggWatchpostOffsetZ;
            return new BlockPosition(baseX + 2, baseY, baseZ + 2);
        }

        static BlockPosition EasterEggWatchpostLightPosition(WorldGenerationSettings settings)
        {
            BlockPosition crate = EasterEggWatchpostCratePosition(settings);
            return new BlockPosition(crate.X, crate.Y + 1, crate.Z);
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

        static int FindSurfaceY(VoxelWorld world, int x, int z)
        {
            for (int y = world.Bounds.Height - 1; y >= 0; y--)
            {
                if (world.GetBlock(new BlockPosition(x, y, z)) != BlockRegistry.Air)
                    return y;
            }

            Assert.Fail($"Expected at least one solid block in column ({x}, {z}).");
            return -1;
        }

        static void AssertWorldsEqual(VoxelWorld first, VoxelWorld second)
        {
            Assert.That(second.Bounds, Is.EqualTo(first.Bounds));
            Assert.That(second.ChunkSize, Is.EqualTo(first.ChunkSize));
            Assert.That(second.Seed, Is.EqualTo(first.Seed));

            for (int y = 0; y < first.Bounds.Height; y++)
            {
                for (int x = 0; x < first.Bounds.Width; x++)
                {
                    for (int z = 0; z < first.Bounds.Depth; z++)
                    {
                        var position = new BlockPosition(x, y, z);
                        Assert.That(second.GetBlock(position), Is.EqualTo(first.GetBlock(position)), $"Mismatched block at {position}.");
                    }
                }
            }
        }
    }
}
