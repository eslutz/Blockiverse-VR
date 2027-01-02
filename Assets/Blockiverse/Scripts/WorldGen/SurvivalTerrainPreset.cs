using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    /// <summary>Canonical biome vocabulary (voxel_biome_vegetation_ruleset §7). Public because
    /// BiomeVegetationProfile exposes it and EditMode tests assert per-biome profiles; this repo has
    /// no InternalsVisibleTo, so anything reachable across an asmdef boundary must be public.</summary>
    public enum TerrainBiome { Meadow, Pinewild, Wetland, Drybrush, Dunes, Tundra, Highlands }

    public sealed class SurvivalTerrainPreset
    {
        static readonly ProfilerMarker s_BuildBiomeMapMarker = new ProfilerMarker("SurvivalTerrain.BuildBiomeMap");
        static readonly ProfilerMarker s_BuildSurfaceHeightsMarker = new ProfilerMarker("SurvivalTerrain.BuildSurfaceHeights");
        static readonly ProfilerMarker s_FillTerrainMarker = new ProfilerMarker("SurvivalTerrain.FillTerrain");
        static readonly ProfilerMarker s_PlaceFluidsMarker = new ProfilerMarker("SurvivalTerrain.PlaceFluids");
        static readonly ProfilerMarker s_CarveCavesMarker = new ProfilerMarker("SurvivalTerrain.CarveCaves");
        static readonly ProfilerMarker s_PlaceResourceVeinsMarker = new ProfilerMarker("SurvivalTerrain.PlaceResourceVeins");
        static readonly ProfilerMarker s_PlaceStructuresMarker = new ProfilerMarker("SurvivalTerrain.PlaceStructures");
        static readonly ProfilerMarker s_PlaceSparseVegetationMarker = new ProfilerMarker("SurvivalTerrain.PlaceSparseVegetation");
        static readonly ProfilerMarker s_PlaceWildPlantsMarker = new ProfilerMarker("SurvivalTerrain.PlaceWildPlants");
        static readonly ProfilerMarker s_PlaceGroundCoverMarker = new ProfilerMarker("SurvivalTerrain.PlaceGroundCover");
        static readonly ProfilerMarker s_PlaceSurfaceResourceNodesMarker = new ProfilerMarker("SurvivalTerrain.PlaceSurfaceResourceNodes");
        static readonly ProfilerMarker s_ApplySpawnSafetyMarker = new ProfilerMarker("SurvivalTerrain.ApplySpawnSafety");
        static readonly ProfilerMarker s_PlaceEasterEggWatchpostMarker = new ProfilerMarker("SurvivalTerrain.PlaceEasterEggWatchpost");

        const int SpawnClearanceRadius = 3;
        const int SpawnHeadroom = 3;
        const int SpawnProtectedRadius = 4;
        // §5.5: emberflow pools only occur in deep caves, below this height.
        const int EmberflowMaxY = 18;
        const int EasterEggSeed = 8675309;
        const int EasterEggWatchpostOffsetX = 8;
        const int EasterEggWatchpostOffsetZ = -2;
        const int EasterEggWatchpostFootprintSize = 5;
        const int EasterEggWatchpostHeadroom = 4;
        const string EasterEggWatchpostId = "weathered_watchpost";

        readonly BlockRegistry registry;
        readonly WorldGenerationSettings settings;
        readonly SurvivalResourceTuning resourceTuning;
        readonly SurvivalBiomeResolver biomeResolver;
        readonly List<StructureContainerLoot> containerLoot = new();

        public SurvivalTerrainPreset(BlockRegistry registry, WorldGenerationSettings settings, SurvivalResourceTuning resourceTuning = null)
        {
            this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.resourceTuning = resourceTuning ?? CreateResourceTuning(settings.Seed);
            this.biomeResolver = new SurvivalBiomeResolver(settings.Seed, settings.Bounds.Height, settings.SpawnPosition, settings.Options.Biome);
        }

        // Container loot rolled during the most recent Generate() call (structure crates → contents).
        // Deterministic from the world seed, so callers can build container inventories without
        // transmitting them across the network.
        public IReadOnlyList<StructureContainerLoot> ContainerLoot => containerLoot;
        public WorldSites Sites { get; private set; }

        // Saves and late joiners rebuild the original seed, then replay the host's changes.
        // Only a genuinely new world gets a supply pass, recorded as ordinary block edits.
        public VoxelWorld Generate() => Generate(TerrainRevision.Original);
        public VoxelWorld Generate(TerrainRevision revision) => revision != TerrainRevision.StructurePilot
            ? GenerateCore(revision, newWorld: false)
            : throw new ArgumentException("The structure pilot needs its authored catalog.", nameof(revision));
        public VoxelWorld GenerateNewWorld() => GenerateCore(TerrainRevision.GradedSettlements, newWorld: true);

        public VoxelWorld GenerateStructurePilot(IReadOnlyList<StructureTemplate> catalog) =>
            GenerateCore(TerrainRevision.StructurePilot, newWorld: true, new SettlementTemplatePilot(registry, catalog));

        VoxelWorld GenerateCore(TerrainRevision revision, bool newWorld, SettlementTemplatePilot pilot = null)
        {
            ValidateSettings();
            ValidateRegistry();

            var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed, revision) { CreationOptions = settings.Options };
            
            TerrainBiome[] biomeMap;
            using (s_BuildBiomeMapMarker.Auto())
            {
                biomeMap = BuildBiomeMap();
            }

            int[] surfaceHeights;
            using (s_BuildSurfaceHeightsMarker.Auto())
            {
                surfaceHeights = BuildSurfaceHeights(biomeMap);
                Sites = new WorldSites(settings.Bounds.Width, surfaceHeights);
            }

            using (s_FillTerrainMarker.Auto())
            {
                FillTerrain(world, surfaceHeights, biomeMap);
            }

            using (s_PlaceFluidsMarker.Auto())
            {
                PlaceFluids(world, surfaceHeights, biomeMap);
            }

            using (s_CarveCavesMarker.Auto())
            {
                CarveCaves(world, surfaceHeights, biomeMap);
            }

            PondLayout.BankVeins bankVeins;
            using (s_PlaceResourceVeinsMarker.Auto())
            {
                bankVeins = PlaceResourceVeins(world, surfaceHeights);
            }

            containerLoot.Clear();
            using (s_PlaceStructuresMarker.Auto())
            {
                StructureService.PlaceStructures(world, registry, settings, settings.Seed, biomeResolver.BiomeIndexAt, containerLoot, Sites);
            }

            using (s_PlaceSparseVegetationMarker.Auto())
            {
                if (revision == TerrainRevision.Original)
                    PlaceOriginalTrees(world, surfaceHeights, biomeMap);
                else
                    BiomeTreePlacement.Place(world, settings.SpawnPosition, surfaceHeights, biomeMap);
            }

            using (s_PlaceWildPlantsMarker.Auto())
            {
                PlaceWildPlants(world, surfaceHeights, biomeMap);
            }

            using (s_PlaceSurfaceResourceNodesMarker.Auto())
            {
                PlaceSurfaceResourceNodes(world, surfaceHeights, biomeMap);
            }

            // LAST of the surface passes: groundcover fills the gaps left by trees, wild plants and
            // resource nodes, and refuses any column that is already occupied. Running it earlier
            // would have those passes overwrite it, silently thinning the layer.
            using (s_PlaceGroundCoverMarker.Auto())
            {
                PlaceGroundCover(world, surfaceHeights, biomeMap);
            }

            using (s_ApplySpawnSafetyMarker.Auto())
            {
                // Finish before the new-world-only supply pass. Settlements must be
                // present on regeneration, including headless hosts and late joins.
                SettlementLayout.Place(world, settings, Sites, biomeMap, pilot);
                PondLayout.Place(world, settings, Sites, biomeMap, bankVeins);
                ApplySpawnSafety(world, biomeMap);
                // Grade construction and finish ponds first. Shoreline crops require actual water.
                for (int z = 0; z < settings.Bounds.Depth; z++)
                for (int x = 0; x < settings.Bounds.Width; x++)
                {
                    int i = SurfaceIndex(x, z);
                    if (biomeMap[i] is not (TerrainBiome.Wetland or TerrainBiome.Dunes) ||
                        IsInsideSpawnProtectedColumn(x, z) || Sites.OnTrail(x, z) || Sites.TemplateReserves(x, z)) continue;
                    ShorelineHabitat.Populate(world, biomeMap[i], new BlockPosition(x, surfaceHeights[i], z), streamed: false);
                }
            }

            using (s_PlaceEasterEggWatchpostMarker.Auto())
            {
                PlaceEasterEggWatchpost(world);
            }

            if (newWorld)
            {
                SpawnVegetation.Populate(world, settings.SpawnPosition, surfaceHeights, biomeMap, SpawnSurface, Sites);
                SettlementFurnishings.Place(world, Sites);
                Sites.PlaceLighting(world);
                RefreshEditedBanks(world, surfaceHeights, biomeMap);
            }

            pilot?.ValidateFinal(world, Sites);
            return world;
        }

        // Supply islands can move the shoreline, and a bridge lamp can replace water
        // with a supporting plank. Revisit only banks whose two-step probe could have
        // changed. Keep corrections in the same save and late-join delta as the edits.
        void RefreshEditedBanks(VoxelWorld world, int[] heights, TerrainBiome[] biomes)
        {
            var banks = new HashSet<int>();
            foreach (var change in world.GetChangedBlocks())
            {
                var p = change.Position;
                for (int dx = -2; dx <= 2; dx++)
                for (int dz = -2; dz <= 2; dz++)
                {
                    int x = p.X + dx, z = p.Z + dz;
                    if (Math.Abs(dx) + Math.Abs(dz) > 2 || !IsColumnInBounds(x, z)) continue;
                    int i = SurfaceIndex(x, z);
                    if (biomes[i] is not (TerrainBiome.Wetland or TerrainBiome.Dunes) ||
                        Math.Abs(heights[i] - p.Y) > 1 || IsInsideSpawnProtectedColumn(x, z) ||
                        Sites.OnTrail(x, z) || Sites.TemplateReserves(x, z)) continue;
                    banks.Add(i);
                }
            }
            int width = settings.Bounds.Width;
            foreach (int i in banks)
                ShorelineHabitat.Populate(world, biomes[i], new BlockPosition(i % width, heights[i], i / width),
                    streamed: false, afterSpawnChanges: true);
        }

        internal static SurvivalResourceTuning CreateResourceTuning(int seed)
        {
            return seed == EasterEggSeed
                ? SurvivalResourceTuning.CreateResourceRich()
                : SurvivalResourceTuning.CreateDefault();
        }

        void ValidateSettings()
        {
            if (settings.Bounds.Height < 128)
                throw new InvalidOperationException("Survival terrain generation requires a world height of at least 128 blocks.");

            if (!settings.Bounds.Contains(settings.SpawnPosition))
                throw new InvalidOperationException("Survival terrain generation requires a spawn position inside the world bounds.");

            if (settings.SpawnPosition.Y + SpawnHeadroom >= settings.Bounds.Height)
                throw new InvalidOperationException("Survival terrain generation requires enough headroom above the spawn position.");
        }

        void ValidateRegistry()
        {
            registry.Get(BlockRegistry.Air);
            registry.Get(BlockRegistry.MeadowTurf);
            registry.Get(BlockRegistry.LooseLoam);
            registry.Get(BlockRegistry.Graystone);
            registry.Get(BlockRegistry.Worldroot);
            registry.Get(BlockRegistry.Deepmantle);

            foreach (ResourceVeinTuning vein in resourceTuning.ResourceVeins)
                registry.Get(vein.ResourceBlock);
        }

        TerrainBiome[] BuildBiomeMap()
        {
            WorldBounds bounds = settings.Bounds;
            var biomeMap = new TerrainBiome[bounds.Width * bounds.Depth];

            for (int x = 0; x < bounds.Width; x++)
            {
                for (int z = 0; z < bounds.Depth; z++)
                {
                    int surfaceY = CalculateSurfaceHeight(x, z);
                    biomeMap[SurfaceIndex(x, z)] = ClassifyBiome(x, z, surfaceY);
                }
            }

            return biomeMap;
        }

        TerrainBiome ClassifyBiome(int x, int z, int surfaceY) =>
            biomeResolver.Classify(x, z, surfaceY);

        int[] BuildSurfaceHeights(TerrainBiome[] biomeMap)
        {
            WorldBounds bounds = settings.Bounds;
            int[] surfaceHeights = new int[bounds.Width * bounds.Depth];

            for (int x = 0; x < bounds.Width; x++)
            {
                for (int z = 0; z < bounds.Depth; z++)
                    surfaceHeights[SurfaceIndex(x, z)] = CalculateSurfaceHeight(x, z);
            }

            FlattenSpawnSurface(surfaceHeights);
            return surfaceHeights;
        }

        int CalculateSurfaceHeight(int x, int z) => biomeResolver.SurfaceHeight(x, z);

        void FlattenSpawnSurface(int[] surfaceHeights)
        {
            BlockPosition spawn = settings.SpawnPosition;
            int floorY = spawn.Y - 1;
            int flattenRadius = SpawnClearanceRadius + 1;
            const int blendRadius = 8;

            for (int dx = -blendRadius; dx <= blendRadius; dx++)
            {
                for (int dz = -blendRadius; dz <= blendRadius; dz++)
                {
                    int distanceSquared = dx * dx + dz * dz;
                    if (distanceSquared > blendRadius * blendRadius)
                        continue;

                    int x = spawn.X + dx;
                    int z = spawn.Z + dz;
                    if (!IsColumnInBounds(x, z))
                        continue;

                    int index = SurfaceIndex(x, z);
                    if (distanceSquared <= flattenRadius * flattenRadius)
                    {
                        surfaceHeights[index] = floorY;
                        continue;
                    }

                    double distance = Math.Sqrt(distanceSquared);
                    double progress = (distance - flattenRadius) / (blendRadius - flattenRadius);
                    double smoothProgress = progress * progress * (3d - 2d * progress);
                    int naturalHeight = surfaceHeights[index];
                    surfaceHeights[index] = (int)Math.Round(floorY + (naturalHeight - floorY) * smoothProgress);
                }
            }
        }

        void FillTerrain(VoxelWorld world, int[] surfaceHeights, TerrainBiome[] biomeMap)
        {
            WorldBounds bounds = world.Bounds;

            for (int x = 0; x < bounds.Width; x++)
            {
                for (int z = 0; z < bounds.Depth; z++)
                {
                    int surfaceY = surfaceHeights[SurfaceIndex(x, z)];
                    TerrainBiome biome = biomeMap[SurfaceIndex(x, z)];
                    int subsoilDepth = SubsoilDepth(settings.Seed, x, z);

                    for (int y = 0; y <= surfaceY; y++)
                    {
                        BlockId block = TerrainBlock(settings.Seed, y, surfaceY, subsoilDepth, biome, x, z);
                        world.SetBlock(new BlockPosition(x, y, z), block, trackChange: false);
                    }

                    BlockId surfaceBlock = SurfaceBlock(settings.Seed, biome, x, z);
                    world.SetBlock(new BlockPosition(x, surfaceY, z), surfaceBlock, trackChange: false);
                }
            }
        }

        // Shared with FrontierGenerator: a column's fill is a pure function of the seed.
        internal static int SubsoilDepth(int seed, int x, int z) => 3 + (int)(Hash(seed, x, 0, z, salt: 999) % 4u);

        internal static BlockId TerrainBlock(int seed, int y, int surfaceY, int subsoilDepth, TerrainBiome biome, int x, int z)
        {
            // Canonical depth bands: Deepmantle bedrock, a Worldroot mantle above it, then the
            // stone column with low-frequency strata patches.
            if (y <= WorldConstants.BedrockTopY)
                return BlockRegistry.Deepmantle;

            if (y <= WorldConstants.BedrockTopY + 9)
                return BlockRegistry.Worldroot;

            if (y >= surfaceY - subsoilDepth)
                return SelectSubsoilBlock(biome);

            return StoneBlock(seed, y, x, z);
        }

        // Strata patches over the Graystone base, in 8³ cells so veins of slate/limestone/
        // granite/basalt read as coherent pockets rather than noise.
        static BlockId StoneBlock(int seed, int y, int x, int z)
        {
            uint roll = Hash(seed, x >> 3, y >> 3, z >> 3, salt: 2657) % 1000u;

            if (roll < 90)
                return y < 64 ? BlockRegistry.DarkSlate : BlockRegistry.WhiteLimestone;

            if (roll >= 910)
                return y < 48 ? BlockRegistry.BlackBasalt : BlockRegistry.WarmGranite;

            return BlockRegistry.Graystone;
        }

        static BlockId SelectSubsoilBlock(TerrainBiome biome)
        {
            return biome switch
            {
                TerrainBiome.Highlands => BlockRegistry.Graystone,
                TerrainBiome.Dunes     => BlockRegistry.PaleSand,
                TerrainBiome.Wetland   => BlockRegistry.Claybed,
                TerrainBiome.Drybrush  => BlockRegistry.Rootsoil,
                TerrainBiome.Pinewild  => BlockRegistry.Rootsoil,
                TerrainBiome.Tundra    => BlockRegistry.Rootsoil,
                _ => BlockRegistry.LooseLoam,
            };
        }

        internal static BlockId SurfaceBlock(int seed, TerrainBiome biome, int x, int z)
        {
            switch (biome)
            {
                case TerrainBiome.Highlands:
                {
                    // Scree patches over bare rock.
                    uint roll = Hash(seed, x, 0, z, salt: 2741) % 100u;
                    return roll < 15 ? BlockRegistry.ShingleGravel : BlockRegistry.Graystone;
                }
                case TerrainBiome.Tundra:
                {
                    // Mostly snow-covered turf with packed-snow drifts and rare frostglass sheets.
                    uint roll = Hash(seed, x, 0, z, salt: 2837) % 100u;
                    if (roll < 35) return BlockRegistry.Snowpack;
                    if (roll < 41) return BlockRegistry.Frostglass;
                    return BlockRegistry.SnowcapTurf;
                }
                case TerrainBiome.Drybrush:
                    return BlockRegistry.DryTurf;
                case TerrainBiome.Dunes:
                    return BlockRegistry.PaleSand;
                case TerrainBiome.Pinewild:
                    return BlockRegistry.Rootsoil;
                case TerrainBiome.Wetland:
                {
                    // Only the later shoreline pass can turn rootsoil into river silt.
                    uint roll = Hash(seed, x, 0, z, salt: 2903) % 100u;
                    return roll < 40 ? BlockRegistry.Rootsoil : BlockRegistry.Claybed;
                }
                default:
                    return BlockRegistry.MeadowTurf;
            }
        }

        // §5.4: after solid terrain, columns whose surface sits below sea level fill with a still
        // fluid — freshwater everywhere, brine in the dunes (salt basins/coastlines). The water
        // top sits at SeaLevel-1 so shorelines keep a one-block step down from dry land.
        void PlaceFluids(VoxelWorld world, int[] surfaceHeights, TerrainBiome[] biomeMap)
        {
            WorldBounds bounds = world.Bounds;

            for (int x = 0; x < bounds.Width; x++)
            {
                for (int z = 0; z < bounds.Depth; z++)
                {
                    int surfaceY = surfaceHeights[SurfaceIndex(x, z)];
                    if (surfaceY + 1 >= WorldConstants.SeaLevel)
                        continue;

                    // The spawn clearing stays dry, matching the cave/structure protection.
                    if (IsInsideSpawnProtectedColumn(x, z))
                        continue;

                    BlockId fluid = biomeMap[SurfaceIndex(x, z)] == TerrainBiome.Dunes
                        ? BlockRegistry.Brine
                        : BlockRegistry.Freshwater;

                    for (int y = surfaceY + 1; y < WorldConstants.SeaLevel; y++)
                        world.SetBlock(new BlockPosition(x, y, z), fluid, trackChange: false);
                }
            }
        }

        void CarveCaves(VoxelWorld world, int[] surfaceHeights, TerrainBiome[] biomeMap)
        {
            WorldBounds bounds = world.Bounds;
            const int horizontalCellSize = 16;
            const int verticalCellSize = 8;

            for (int cellX = 0; cellX < bounds.Width; cellX += horizontalCellSize)
            {
                for (int cellZ = 0; cellZ < bounds.Depth; cellZ += horizontalCellSize)
                {
                    for (int cellY = 8; cellY < bounds.Height - 8; cellY += verticalCellSize)
                    {
                        int gridX = cellX / horizontalCellSize;
                        int gridY = cellY / verticalCellSize;
                        int gridZ = cellZ / horizontalCellSize;
                        uint hash = Hash(settings.Seed, gridX, gridY, gridZ, salt: 503);

                        if (hash % 1000u >= 340u)
                            continue;

                        int centerX = cellX + Range(hash, 0, horizontalCellSize);
                        int centerY = cellY + Range(hash, 8, verticalCellSize);
                        int centerZ = cellZ + Range(hash, 16, horizontalCellSize);

                        if (!CanCarveAt(centerX, centerY, centerZ, surfaceHeights))
                            continue;

                        // Cave radii come from a dedicated hash: a shift of 32 on a uint aliases to 0
                        // (C# masks shift counts to 5 bits), which correlated radiusZ with the
                        // cave center bits above.
                        uint radiusHash = Hash(settings.Seed, gridX, gridY, gridZ, salt: 504);
                        int radiusX = 3 + Range(radiusHash, 0, 4);
                        int radiusY = 2 + Range(radiusHash, 8, 2);
                        int radiusZ = 3 + Range(radiusHash, 16, 4);

                        // §5.5: deep caves (below y=18) roll a 10% chance to pool with emberflow;
                        // otherwise caves below sea level have a 35% chance to flood with water.
                        // The water follows the surface biome above the cave (brine under the
                        // dunes), like §5.4 lakes.
                        BlockId carveFill = BlockRegistry.Air;
                        uint floodRoll = Hash(settings.Seed, gridX, gridY, gridZ, salt: 521);
                        if (centerY < EmberflowMaxY && floodRoll % 100u < 10u)
                        {
                            carveFill = BlockRegistry.Emberflow;
                        }
                        else if (centerY < WorldConstants.SeaLevel && floodRoll % 100u < 35u)
                        {
                            carveFill = biomeMap[SurfaceIndex(centerX, centerZ)] == TerrainBiome.Dunes
                                ? BlockRegistry.Brine
                                : BlockRegistry.Freshwater;
                        }

                        CarveEllipsoid(world, surfaceHeights, centerX, centerY, centerZ, radiusX, radiusY, radiusZ, carveFill);

                        // Tunnel endpoints come from a dedicated hash: shifts of 40/48/56 on a uint
                        // alias to 8/16/24 (C# masks shift counts to 5 bits), which correlated the
                        // endpoints with the cave center/radius bits above.
                        uint tunnelHash = Hash(settings.Seed, gridX, gridY, gridZ, salt: 509);
                        int endX = Clamp(centerX - 6 + Range(tunnelHash, 0, 13), 1, bounds.Width - 2);
                        int endY = Clamp(centerY - 2 + Range(tunnelHash, 8, 5), 3, bounds.Height - 4);
                        int endZ = Clamp(centerZ - 6 + Range(tunnelHash, 16, 13), 1, bounds.Depth - 2);
                        CarveTunnel(world, surfaceHeights, centerX, centerY, centerZ, endX, endY, endZ, carveFill);
                        Sites.RecordCave(world, centerX, centerY, centerZ);
                    }
                }
            }
        }

        void CarveTunnel(VoxelWorld world, int[] surfaceHeights, int startX, int startY, int startZ, int endX, int endY, int endZ, BlockId carveFill)
        {
            int steps = Max(Abs(endX - startX), Abs(endY - startY), Abs(endZ - startZ));
            if (steps == 0)
                return;

            for (int step = 0; step <= steps; step++)
            {
                int x = startX + (endX - startX) * step / steps;
                int y = startY + (endY - startY) * step / steps;
                int z = startZ + (endZ - startZ) * step / steps;
                CarveEllipsoid(world, surfaceHeights, x, y, z, radiusX: 2, radiusY: 1, radiusZ: 2, carveFill);
            }
        }

        void CarveEllipsoid(VoxelWorld world, int[] surfaceHeights, int centerX, int centerY, int centerZ, int radiusX, int radiusY, int radiusZ, BlockId carveFill)
        {
            for (int dx = -radiusX; dx <= radiusX; dx++)
            {
                for (int dy = -radiusY; dy <= radiusY; dy++)
                {
                    for (int dz = -radiusZ; dz <= radiusZ; dz++)
                    {
                        double normalized =
                            dx * dx / (double)(radiusX * radiusX) +
                            dy * dy / (double)(radiusY * radiusY) +
                            dz * dz / (double)(radiusZ * radiusZ);

                        if (normalized > 1d)
                            continue;

                        TryCarveCaveBlock(world, surfaceHeights, centerX + dx, centerY + dy, centerZ + dz, carveFill);
                    }
                }
            }
        }

        bool CanCarveAt(int x, int y, int z, int[] surfaceHeights)
        {
            if (!settings.Bounds.Contains(new BlockPosition(x, y, z)))
                return false;

            return y <= surfaceHeights[SurfaceIndex(x, z)] - 5 && y >= 4 && !IsInsideSpawnProtectedColumn(x, z);
        }

        void TryCarveCaveBlock(VoxelWorld world, int[] surfaceHeights, int x, int y, int z, BlockId carveFill)
        {
            var position = new BlockPosition(x, y, z);
            if (!world.Contains(position))
                return;

            if (y <= WorldConstants.BedrockTopY || y > surfaceHeights[SurfaceIndex(x, z)] - 3)
                return;

            if (IsInsideSpawnProtectedColumn(x, z))
                return;

            BlockId existing = world.GetBlock(position);

            // Never carve through fluid: cutting a lake or flooded-cave boundary at generation
            // time would dump the neighboring pocket's fluid through the hole.
            if (FluidBlocks.IsFluid(existing))
                return;

            // Flooded caves fill below their fluid's ceiling and stay open air above it: water
            // pools cap at the §5.4 water table, emberflow pools at the §5.5 deep-cave band.
            int fluidCeiling = carveFill == BlockRegistry.Emberflow ? EmberflowMaxY : WorldConstants.SeaLevel;
            BlockId fill = carveFill != BlockRegistry.Air && y < fluidCeiling
                ? carveFill
                : BlockRegistry.Air;

            if (existing != fill)
                world.SetBlock(position, fill, trackChange: false);
        }

        PondLayout.BankVeins PlaceResourceVeins(VoxelWorld world, int[] surfaceHeights)
        {
            var banks = new PondLayout.BankVeins();
            foreach (ResourceVeinTuning vein in resourceTuning.ResourceVeins)
            {
                int placed = PlaceResourceVeins(
                    world,
                    surfaceHeights,
                    vein.ResourceBlock,
                    vein.Salt,
                    vein.MinY,
                    vein.MaxY,
                    vein.ChancePermille,
                    vein.Radius,
                    vein.VerticalRadius);

                // A low island can end below the shallowest ore bands. Count
                // during placement to avoid a second scan of the world. Keep
                // disabled veins disabled in custom resource tunings.
                if (vein.ChancePermille == 0) continue;
                if (vein.ResourceBlock == BlockRegistry.RosycopperBloom && placed < 64)
                    banks.Copper = vein;
                if (vein.ResourceBlock == BlockRegistry.NiterstonePocket && placed < 8)
                    banks.Niter = vein;
            }
            return banks;
        }

        int PlaceResourceVeins(
            VoxelWorld world,
            int[] surfaceHeights,
            BlockId resource,
            int salt,
            int minY,
            int maxY,
            int chancePermille,
            int radius,
            int verticalRadius)
        {
            WorldBounds bounds = world.Bounds;
            const int cellSize = 8;
            int placed = 0;

            maxY = Clamp(maxY, minY, bounds.Height - 4);

            for (int cellX = 0; cellX < bounds.Width; cellX += cellSize)
            {
                for (int cellZ = 0; cellZ < bounds.Depth; cellZ += cellSize)
                {
                    for (int cellY = minY - minY % cellSize; cellY <= maxY; cellY += cellSize)
                    {
                        int gridX = cellX / cellSize;
                        int gridY = cellY / cellSize;
                        int gridZ = cellZ / cellSize;
                        uint hash = Hash(settings.Seed, gridX, gridY, gridZ, salt);

                        if (hash % 1000u >= chancePermille)
                            continue;

                        int centerX = cellX + Range(hash, 0, cellSize);
                        int centerY = cellY + Range(hash, 8, cellSize);
                        int centerZ = cellZ + Range(hash, 16, cellSize);

                        if (centerY < minY || centerY > maxY)
                            continue;

                        placed += CarveResourceVein(world, surfaceHeights, resource, centerX, centerY, centerZ, radius, verticalRadius, minY, maxY);
                    }
                }
            }
            return placed;
        }

        int CarveResourceVein(
            VoxelWorld world,
            int[] surfaceHeights,
            BlockId resource,
            int centerX,
            int centerY,
            int centerZ,
            int radius,
            int verticalRadius,
            int minY,
            int maxY)
        {
            int placed = 0;
            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dy = -verticalRadius; dy <= verticalRadius; dy++)
                {
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        double normalized =
                            dx * dx / (double)(radius * radius) +
                            dy * dy / (double)(verticalRadius * verticalRadius) +
                            dz * dz / (double)(radius * radius);

                        if (normalized > 1d)
                            continue;

                        if (TryPlaceResourceBlock(world, surfaceHeights, resource, centerX + dx, centerY + dy, centerZ + dz, minY, maxY))
                            placed++;
                    }
                }
            }
            return placed;
        }

        bool TryPlaceResourceBlock(VoxelWorld world, int[] surfaceHeights, BlockId resource, int x, int y, int z, int minY, int maxY)
        {
            var position = new BlockPosition(x, y, z);
            if (!world.Contains(position))
                return false;

            if (y < minY || y > maxY || y > surfaceHeights[SurfaceIndex(x, z)] - 3)
                return false;

            if (IsInsideSpawnProtectedColumn(x, z))
                return false;

            var existing = world.GetBlock(position);
            if (existing == BlockRegistry.Air || existing == resource)
                return false;

            world.SetBlock(position, resource, trackChange: false);
            return true;
        }

        // §12 GROUND_COVER_SAMPLE_COUNT.
        const int GroundCoverSampleCount = 96;

        // Backstop for the density lever while it is unmeasured on device.
        const int MaxGroundCoverPerChunk = 48;

        // DISTINCT salts, and distinct from the wild-plant salt 2389. Regions store only changed
        // blocks as a delta against regenerated terrain, so reusing a salt would silently change
        // what every existing world looks like underneath its saved edits.
        const int GroundCoverPositionSalt = 3571;
        const int GroundCoverChanceSalt = 3583;
        const int GroundCoverPickSalt = 3593;

        void PlaceOriginalTrees(VoxelWorld world, int[] surfaceHeights, TerrainBiome[] biomeMap)
        {
            WorldBounds bounds = world.Bounds;
            var vegetation = new VegetationService();
            // Same seed the sapling path gets, so a wild Windbranch and a grown one bend alike.
            vegetation.Configure(biomeAt: null, seed: settings.Seed);

            for (int x = 0; x < bounds.Width; x++)
            {
                for (int z = 0; z < bounds.Depth; z++)
                {
                    if (IsInsideSpawnProtectedColumn(x, z))
                        continue;

                    TerrainBiome biome = biomeMap[SurfaceIndex(x, z)];
                    int treeDensityPercent = BiomeVegetationProfiles.For(biome).TreeDensityPercent;

                    if (treeDensityPercent == 0)
                        continue;

                    // Tree density is in percent (0–100) gated against hash % 100u — unlike the
                    // permille (0–1000) densities used by the vegetation profiles and SurfaceNodeTable.
                    // Changing the modulus or unit here changes generation for existing seeds.
                    uint hash = Hash(settings.Seed, x, 0, z, salt: 1301);
                    if (hash % 100u >= (uint)treeDensityPercent)
                        continue;

                    int surfaceY = surfaceHeights[SurfaceIndex(x, z)];
                    var basePos  = new BlockPosition(x, surfaceY + 1, z);

                    // Skip flooded columns (§5.4): trees don't grow under lakes, and planting one
                    // would overwrite the water volume.
                    if (!world.Contains(basePos) || world.GetBlock(basePos) != BlockRegistry.Air)
                        continue;

                    vegetation.PlaceBiomeTree(world, basePos, biome);
                }
            }
        }

        // Scatters single-block wild plants (berrybush, reedgrass, thornbrush, grain stalk) on the
        // surface by biome. These feed the harvest → regrowth loop (FarmingService owns berrybush;
        // VegetationService's wild-regrowth queue owns grain/reed/thorn). Placement is deterministic
        // from the seed and only lands on a clear column with a solid surface block below.
        void PlaceWildPlants(VoxelWorld world, int[] surfaceHeights, TerrainBiome[] biomeMap)
        {
            WorldBounds bounds = world.Bounds;

            for (int x = 0; x < bounds.Width; x++)
            {
                for (int z = 0; z < bounds.Depth; z++)
                {
                    if (IsInsideSpawnProtectedColumn(x, z))
                        continue;

                    TerrainBiome biome = biomeMap[SurfaceIndex(x, z)];
                    BiomeVegetationProfile profile = BiomeVegetationProfiles.For(biome);
                    int densityThreshold = profile.WildPlantDensityPermille;
                    if (densityThreshold == 0)
                        continue;

                    // Salt 2389 is load-bearing: it is what makes existing seeds keep the wild
                    // plants they already have. The groundcover pass below uses its own salts for
                    // the same reason.
                    uint hash = Hash(settings.Seed, x, 0, z, salt: 2389);
                    if (hash % 1000u >= (uint)densityThreshold)
                        continue;

                    int surfaceY = surfaceHeights[SurfaceIndex(x, z)];
                    var plantPos = new BlockPosition(x, surfaceY + 1, z);
                    if (!world.Contains(plantPos))
                        continue;

                    // Only place on an empty column above a solid surface (don't overwrite trees/structures).
                    if (world.GetBlock(plantPos) != BlockRegistry.Air)
                        continue;

                    BlockId surface = world.GetBlock(new BlockPosition(x, surfaceY, z));
                    if (surface == BlockRegistry.Air)
                        continue;

                    if (!BiomeVegetationProfiles.TryPickPlant(
                            profile.WildPlants, surface, Hash(settings.Seed, x, 1, z, salt: 2389), out BlockId plant))
                        continue;

                    world.SetBlock(plantPos, plant, trackChange: false);
                }
            }
        }

        // The dense decorative layer (§12). Sampled PER CHUNK rather than per column: groundcover
        // runs an order of magnitude denser than the wild plants, and a per-column roll per species
        // would walk the whole surface map once per species for no extra fidelity.
        //
        // GroundCoverSampleCount samples per chunk, each an independent hashed position, so the
        // result is deterministic from the seed and independent of iteration order. Samples are
        // drawn WITH replacement over 256 columns, so effective coverage is below the raw count —
        // that is the ruleset's model, not an approximation of it.
        void PlaceGroundCover(VoxelWorld world, int[] surfaceHeights, TerrainBiome[] biomeMap)
        {
            WorldBounds bounds = world.Bounds;
            int chunkSize = settings.ChunkSize;

            for (int chunkX = 0; chunkX * chunkSize < bounds.Width; chunkX++)
            {
                for (int chunkZ = 0; chunkZ * chunkSize < bounds.Depth; chunkZ++)
                {
                    int placedInChunk = 0;

                    for (int sample = 0; sample < GroundCoverSampleCount; sample++)
                    {
                        // Hard per-chunk cap. Density is shipped at half the ruleset values pending
                        // a device capture, and this is the backstop that keeps a pathological
                        // biome/surface combination from carpeting a chunk regardless.
                        if (placedInChunk >= MaxGroundCoverPerChunk)
                            break;

                        uint positionHash = Hash(settings.Seed, chunkX, sample, chunkZ, salt: GroundCoverPositionSalt);
                        int x = chunkX * chunkSize + (int)(positionHash % (uint)chunkSize);
                        int z = chunkZ * chunkSize + (int)((positionHash / (uint)chunkSize) % (uint)chunkSize);

                        if (x >= bounds.Width || z >= bounds.Depth)
                            continue;
                        if (IsInsideSpawnProtectedColumn(x, z))
                            continue;

                        TerrainBiome biome = biomeMap[SurfaceIndex(x, z)];
                        BiomeVegetationProfile profile = BiomeVegetationProfiles.For(biome);
                        if (profile.GroundCoverChancePermille == 0)
                            continue;

                        uint chanceHash = Hash(settings.Seed, x, sample, z, salt: GroundCoverChanceSalt);
                        if (chanceHash % 1000u >= (uint)profile.GroundCoverChancePermille)
                            continue;

                        int surfaceY = surfaceHeights[SurfaceIndex(x, z)];
                        var plantPos = new BlockPosition(x, surfaceY + 1, z);
                        if (!bounds.Contains(plantPos))
                            continue;

                        // Never overwrite terrain, trees, structures, fluids or the wild plants
                        // placed before this pass — groundcover fills the gaps between them.
                        if (world.GetBlock(plantPos) != BlockRegistry.Air)
                            continue;

                        BlockId surface = world.GetBlock(new BlockPosition(x, surfaceY, z));
                        if (surface == BlockRegistry.Air || FluidBlocks.IsFluid(surface))
                            continue;

                        uint pickHash = Hash(settings.Seed, x, sample, z, salt: GroundCoverPickSalt);
                        if (!BiomeVegetationProfiles.TryPickPlant(profile.GroundCover, surface, pickHash, out BlockId plant))
                            continue;

                        world.SetBlock(plantPos, plant, trackChange: false);
                        placedInChunk++;
                    }
                }
            }
        }


        // Per-biome surface node scatter (block, density in permille, salt). These are the
        // renewable-ish gathering nodes (§3) that feed early recipes: pebbles/flint for tools and
        // campfires, brightsalt/shellgrit/resin for glass, preservation, and bandages.
        // ORDER MATTERS: PlaceSurfaceResourceNodes evaluates entries in declaration order with
        // first-match-wins (it breaks after the first same-biome entry whose roll passes), so
        // later same-biome rows have a slightly reduced effective rate. Reordering rows changes
        // generated terrain for existing seeds — saves store only deltas against seed-regenerated
        // terrain, so a reorder would silently corrupt existing worlds.
        static readonly (TerrainBiome biome, BlockId block, int permille, int salt)[] SurfaceNodeTable =
        {
            (TerrainBiome.Meadow,    BlockRegistry.SurfacePebbles,  24, 3001),
            (TerrainBiome.Meadow,    BlockRegistry.FlintyShingle,   12, 3109),
            (TerrainBiome.Meadow,    BlockRegistry.ResinKnot,       10, 3407),
            (TerrainBiome.Pinewild,  BlockRegistry.SurfacePebbles,  16, 3001),
            (TerrainBiome.Pinewild,  BlockRegistry.ResinKnot,       28, 3407),
            (TerrainBiome.Wetland,   BlockRegistry.SurfacePebbles,  14, 3001),
            (TerrainBiome.Wetland,   BlockRegistry.ShellgritBed,    36, 3301),
            (TerrainBiome.Drybrush,  BlockRegistry.SurfacePebbles,  22, 3001),
            (TerrainBiome.Drybrush,  BlockRegistry.FlintyShingle,   18, 3109),
            (TerrainBiome.Drybrush,  BlockRegistry.BrightsaltCrust, 12, 3203),
            (TerrainBiome.Dunes,     BlockRegistry.BrightsaltCrust, 30, 3203),
            (TerrainBiome.Dunes,     BlockRegistry.FlintyShingle,   10, 3109),
            (TerrainBiome.Tundra,    BlockRegistry.SurfacePebbles,  16, 3001),
            (TerrainBiome.Tundra,    BlockRegistry.FlintyShingle,   10, 3109),
            (TerrainBiome.Highlands, BlockRegistry.SurfacePebbles,  26, 3001),
            (TerrainBiome.Highlands, BlockRegistry.FlintyShingle,   20, 3109),
        };

        // Scatters single-block resource nodes on clear surface columns, after vegetation and
        // wild plants so it never overwrites them (first occupant of the cell wins).
        void PlaceSurfaceResourceNodes(VoxelWorld world, int[] surfaceHeights, TerrainBiome[] biomeMap)
        {
            WorldBounds bounds = world.Bounds;

            for (int x = 0; x < bounds.Width; x++)
            {
                for (int z = 0; z < bounds.Depth; z++)
                {
                    if (IsInsideSpawnProtectedColumn(x, z))
                        continue;

                    TerrainBiome biome = biomeMap[SurfaceIndex(x, z)];
                    int surfaceY = surfaceHeights[SurfaceIndex(x, z)];
                    var nodePos = new BlockPosition(x, surfaceY + 1, z);
                    if (!world.Contains(nodePos))
                        continue;

                    if (world.GetBlock(nodePos) != BlockRegistry.Air)
                        continue;
                    if (world.GetBlock(new BlockPosition(x, surfaceY, z)) == BlockRegistry.Air)
                        continue;

                    foreach ((TerrainBiome nodeBiome, BlockId block, int permille, int salt) in SurfaceNodeTable)
                    {
                        if (nodeBiome != biome)
                            continue;

                        if (Hash(settings.Seed, x, 0, z, salt) % 1000u >= (uint)permille)
                            continue;

                        world.SetBlock(nodePos, block, trackChange: false);
                        break;
                    }
                }
            }
        }

        BlockId SpawnSurface(TerrainBiome biome, int x, int z)
        {
            // Keep the local material and its footstep sound without putting ice under a new player.
            BlockId surface = SurfaceBlock(settings.Seed, biome, x, z);
            return surface == BlockRegistry.Frostglass ? BlockRegistry.SnowcapTurf : surface;
        }

        void ApplySpawnSafety(VoxelWorld world, TerrainBiome[] biomes)
        {
            BlockPosition spawn = settings.SpawnPosition;
            int floorY = spawn.Y - 1;

            for (int dx = -SpawnClearanceRadius; dx <= SpawnClearanceRadius; dx++)
            {
                for (int dz = -SpawnClearanceRadius; dz <= SpawnClearanceRadius; dz++)
                {
                    if (dx * dx + dz * dz > SpawnClearanceRadius * SpawnClearanceRadius)
                        continue;

                    int x = spawn.X + dx;
                    int z = spawn.Z + dz;
                    if (!IsColumnInBounds(x, z))
                        continue;

                    TerrainBiome biome = world.TerrainRevision == TerrainRevision.Original
                        ? TerrainBiome.Meadow
                        : biomes[SurfaceIndex(x, z)];
                    for (int y = 0; y < floorY; y++)
                    {
                        BlockId support = y >= floorY - 3 ? SelectSubsoilBlock(biome) : BlockRegistry.Graystone;
                        world.SetBlock(new BlockPosition(x, y, z), support, trackChange: false);
                    }

                    world.SetBlock(new BlockPosition(x, floorY, z), SpawnSurface(biome, x, z), trackChange: false);

                    for (int y = spawn.Y; y <= spawn.Y + SpawnHeadroom; y++)
                    {
                        if (y < world.Bounds.Height)
                            world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Air, trackChange: false);
                    }
                }
            }
        }

        void PlaceEasterEggWatchpost(VoxelWorld world)
        {
            if (settings.Seed != EasterEggSeed)
                return;

            BlockPosition spawn = settings.SpawnPosition;
            int anchorX = spawn.X + EasterEggWatchpostOffsetX;
            int anchorZ = spawn.Z + EasterEggWatchpostOffsetZ;
            int surfaceY = spawn.Y - 1;

            if (!CanPrepareEasterEggWatchpostFootprint(anchorX, surfaceY, anchorZ))
                return;

            PrepareEasterEggWatchpostFootprint(world, anchorX, surfaceY, anchorZ);
            StructureService.TryPlaceStructureAt(world, EasterEggWatchpostId, anchorX, surfaceY, anchorZ, settings.Seed, containerLoot);
        }

        bool CanPrepareEasterEggWatchpostFootprint(int anchorX, int surfaceY, int anchorZ)
        {
            if (surfaceY < 1 || surfaceY + EasterEggWatchpostHeadroom >= settings.Bounds.Height)
                return false;

            for (int dx = 0; dx < EasterEggWatchpostFootprintSize; dx++)
            {
                for (int dz = 0; dz < EasterEggWatchpostFootprintSize; dz++)
                {
                    int x = anchorX + dx;
                    int z = anchorZ + dz;

                    if (!IsColumnInBounds(x, z) || IsInsideSpawnProtectedColumn(x, z))
                        return false;
                }
            }

            return true;
        }

        void PrepareEasterEggWatchpostFootprint(VoxelWorld world, int anchorX, int surfaceY, int anchorZ)
        {
            for (int dx = 0; dx < EasterEggWatchpostFootprintSize; dx++)
            {
                for (int dz = 0; dz < EasterEggWatchpostFootprintSize; dz++)
                {
                    int x = anchorX + dx;
                    int z = anchorZ + dz;

                    for (int y = 0; y < surfaceY; y++)
                    {
                        BlockId support = y >= surfaceY - 3 ? BlockRegistry.LooseLoam : BlockRegistry.Graystone;
                        world.SetBlock(new BlockPosition(x, y, z), support, trackChange: false);
                    }

                    BlockId floor = dx == 0 || dz == 0 || dx == EasterEggWatchpostFootprintSize - 1 || dz == EasterEggWatchpostFootprintSize - 1
                        ? BlockRegistry.CutstoneBlock
                        : BlockRegistry.MeadowTurf;

                    world.SetBlock(new BlockPosition(x, surfaceY, z), floor, trackChange: false);

                    for (int y = surfaceY + 1; y <= surfaceY + EasterEggWatchpostHeadroom; y++)
                        world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Air, trackChange: false);
                }
            }
        }

        bool IsInsideSpawnProtectedColumn(int x, int z)
        {
            BlockPosition spawn = settings.SpawnPosition;
            int dx = x - spawn.X;
            int dz = z - spawn.Z;
            return dx * dx + dz * dz <= SpawnProtectedRadius * SpawnProtectedRadius;
        }

        bool IsColumnInBounds(int x, int z)
        {
            return x >= 0 && x < settings.Bounds.Width && z >= 0 && z < settings.Bounds.Depth;
        }

        int SurfaceIndex(int x, int z)
        {
            return x + settings.Bounds.Width * z;
        }

        static uint Hash(int seed, int x, int y, int z, int salt)
        {
            return DeterministicHash.Hash(seed, x, y, z, salt);
        }

        static int Range(uint hash, int shift, int count)
        {
            return (int)((hash >> shift) % (uint)count);
        }

        static int Clamp(int value, int min, int max)
        {
            if (value < min)
                return min;

            if (value > max)
                return max;

            return value;
        }

        static int Abs(int value)
        {
            return value < 0 ? -value : value;
        }

        static int Max(int first, int second, int third)
        {
            if (first >= second && first >= third)
                return first;

            return second >= third ? second : third;
        }
    }
}
