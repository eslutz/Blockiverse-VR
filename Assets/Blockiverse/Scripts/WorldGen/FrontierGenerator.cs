using System;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    // ADR 0013 step 2: the land beyond a world's generated core, one 16×16 chunk
    // column at a time, as a pure function of (seed, column). It writes only the
    // column it is asked for, so columns can generate in any order or on any peer.
    //
    // Fill, strata, fluids, caves and ore veins reproduce what the core generator
    // would place at the same coordinates: caves and veins come from hashed
    // world-coordinate grids, and every carve or vein write reads only its own
    // block, so replaying the covering cells in the core's order gives each block
    // the same history. Two differences are deliberate: core tunnels are clamped
    // to the core's bounds, and frontier trees are planted per chunk (trunks away
    // from the chunk's edge, so a canopy never crosses into a neighbour).
    // Structures and general ground cover stay in the core. Reed banks use local water.
    public sealed class FrontierGenerator
    {
        const int Edge = WorldConstants.ChunkSize;
        const int CaveCell = 16, CaveLayer = 8;
        // A cave centre can carve up to its own radius (6) plus a tunnel end (±6)
        // plus the tunnel's radius (2) from its cell.
        const int CaveReach = 14;
        const int VeinCell = 8;
        const int EmberflowMaxY = 18;
        const int TreeMargin = 4;
        const int TreeBudgetSalt = 6113, TreePickSalt = 6121;

        readonly int seed, height;
        readonly SurvivalBiomeResolver resolver;
        readonly SurvivalResourceTuning tuning;
        readonly VegetationService trees = new();

        public FrontierGenerator(int seed, int height, SurvivalResourceTuning tuning = null)
        {
            if (height <= WorldConstants.SeaLevel) throw new ArgumentOutOfRangeException(nameof(height));
            this.seed = seed;
            this.height = height;
            resolver = new SurvivalBiomeResolver(seed, height);
            this.tuning = tuning ?? SurvivalTerrainPreset.CreateResourceTuning(seed);
            trees.Configure(biomeAt: null, seed: seed);
        }

        public int SurfaceY(int x, int z) => resolver.SurfaceHeight(x, z);
        public TerrainBiome BiomeAt(int x, int z) => resolver.Classify(x, z, SurfaceY(x, z));

        public void Generate(VoxelWorld world, int chunkX, int chunkZ,
            System.Threading.CancellationToken cancellation = default)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            int x0 = chunkX * Edge, z0 = chunkZ * Edge;
            // One fixed 16 x 16 column per call. Neither cancellation nor a second
            // generator on a worker can leak partially filled scratch into another column.
            Span<int> heights = stackalloc int[Edge * Edge];
            Span<TerrainBiome> biomes = stackalloc TerrainBiome[Edge * Edge];
            for (int lz = 0; lz < Edge; lz++)
            for (int lx = 0; lx < Edge; lx++)
            {
                if (lx == 0) cancellation.ThrowIfCancellationRequested();
                int x = x0 + lx, z = z0 + lz, i = lx + lz * Edge;
                int surface = heights[i] = SurfaceY(x, z);
                var biome = biomes[i] = resolver.Classify(x, z, surface);
                int subsoil = SurvivalTerrainPreset.SubsoilDepth(seed, x, z);
                for (int y = 0; y < surface; y++)
                    Put(x, y, z, SurvivalTerrainPreset.TerrainBlock(seed, y, surface, subsoil, biome, x, z));
                Put(x, surface, z, SurvivalTerrainPreset.SurfaceBlock(seed, biome, x, z));
                if (surface + 1 >= WorldConstants.SeaLevel) continue;
                var fluid = biome == TerrainBiome.Dunes ? BlockRegistry.Brine : BlockRegistry.Freshwater;
                for (int y = surface + 1; y < WorldConstants.SeaLevel; y++) Put(x, y, z, fluid);
            }

            cancellation.ThrowIfCancellationRequested();
            CarveCaves(world, x0, z0);
            foreach (var vein in tuning.ResourceVeins)
            {
                cancellation.ThrowIfCancellationRequested();
                PlaceVeins(world, x0, z0, vein);
            }
            cancellation.ThrowIfCancellationRequested();
            PlantTrees(world, chunkX, chunkZ, heights, biomes);
            for (int i = 0; i < heights.Length; i++)
            {
                if (biomes[i] is not (TerrainBiome.Wetland or TerrainBiome.Dunes)) continue;
                var bank = new BlockPosition(x0 + i % Edge, heights[i], z0 + i / Edge);
                ShorelineHabitat.Populate(world, biomes[i], bank, streamed: true);
            }

            void Put(int x, int y, int z, BlockId block) =>
                world.SetBlock(new BlockPosition(x, y, z), block, trackChange: false);
        }

        bool InColumn(int x, int z, int x0, int z0) => x >= x0 && x < x0 + Edge && z >= z0 && z < z0 + Edge;

        static int FloorDiv(int value, int size) => value >= 0 ? value / size : -((-value + size - 1) / size);

        static int Range(uint hash, int shift, int count) => (int)((hash >> shift) % (uint)count);

        static uint Hash(int seed, int x, int y, int z, int salt) => DeterministicHash.Hash(seed, x, y, z, salt);

        // Mirrors SurvivalTerrainPreset.CarveCaves, limited to the cells that can reach this column.
        void CarveCaves(VoxelWorld world, int x0, int z0)
        {
            int firstX = FloorDiv(x0 - CaveReach, CaveCell), lastX = FloorDiv(x0 + Edge - 1 + CaveReach, CaveCell);
            int firstZ = FloorDiv(z0 - CaveReach, CaveCell), lastZ = FloorDiv(z0 + Edge - 1 + CaveReach, CaveCell);
            for (int gridX = firstX; gridX <= lastX; gridX++)
            for (int gridZ = firstZ; gridZ <= lastZ; gridZ++)
            for (int cellY = 8; cellY < height - 8; cellY += CaveLayer)
            {
                int cellX = gridX * CaveCell, cellZ = gridZ * CaveCell, gridY = cellY / CaveLayer;
                uint hash = Hash(seed, gridX, gridY, gridZ, 503);
                if (hash % 1000u >= 340u) continue;
                int centerX = cellX + Range(hash, 0, CaveCell);
                int centerY = cellY + Range(hash, 8, CaveLayer);
                int centerZ = cellZ + Range(hash, 16, CaveCell);
                if (centerY < 4 || centerY >= height || centerY > SurfaceY(centerX, centerZ) - 5) continue;

                uint radiusHash = Hash(seed, gridX, gridY, gridZ, 504);
                int radiusX = 3 + Range(radiusHash, 0, 4);
                int radiusY = 2 + Range(radiusHash, 8, 2);
                int radiusZ = 3 + Range(radiusHash, 16, 4);

                BlockId fill = BlockRegistry.Air;
                uint floodRoll = Hash(seed, gridX, gridY, gridZ, 521);
                if (centerY < EmberflowMaxY && floodRoll % 100u < 10u)
                    fill = BlockRegistry.Emberflow;
                else if (centerY < WorldConstants.SeaLevel && floodRoll % 100u < 35u)
                    fill = BiomeAt(centerX, centerZ) == TerrainBiome.Dunes ? BlockRegistry.Brine : BlockRegistry.Freshwater;

                Ellipsoid(centerX, centerY, centerZ, radiusX, radiusY, radiusZ);

                uint tunnelHash = Hash(seed, gridX, gridY, gridZ, 509);
                int endX = centerX - 6 + Range(tunnelHash, 0, 13);
                int endY = Math.Max(3, Math.Min(height - 4, centerY - 2 + Range(tunnelHash, 8, 5)));
                int endZ = centerZ - 6 + Range(tunnelHash, 16, 13);
                int steps = Math.Max(Math.Abs(endX - centerX), Math.Max(Math.Abs(endY - centerY), Math.Abs(endZ - centerZ)));
                for (int step = 0; steps > 0 && step <= steps; step++)
                    Ellipsoid(centerX + (endX - centerX) * step / steps, centerY + (endY - centerY) * step / steps,
                        centerZ + (endZ - centerZ) * step / steps, 2, 1, 2);

                void Ellipsoid(int cx, int cy, int cz, int rx, int ry, int rz)
                {
                    if (cx + rx < x0 || cx - rx >= x0 + Edge || cz + rz < z0 || cz - rz >= z0 + Edge) return;
                    for (int dx = -rx; dx <= rx; dx++)
                    for (int dy = -ry; dy <= ry; dy++)
                    for (int dz = -rz; dz <= rz; dz++)
                    {
                        double normalized = dx * dx / (double)(rx * rx) + dy * dy / (double)(ry * ry) + dz * dz / (double)(rz * rz);
                        if (normalized > 1d) continue;
                        Carve(cx + dx, cy + dy, cz + dz);
                    }
                }

                void Carve(int x, int y, int z)
                {
                    if (!InColumn(x, z, x0, z0) || y < 0 || y >= height) return;
                    if (y <= WorldConstants.BedrockTopY || y > SurfaceY(x, z) - 3) return;
                    var position = new BlockPosition(x, y, z);
                    var existing = world.GetBlock(position);
                    if (FluidBlocks.IsFluid(existing)) return;
                    int ceiling = fill == BlockRegistry.Emberflow ? EmberflowMaxY : WorldConstants.SeaLevel;
                    var block = fill != BlockRegistry.Air && y < ceiling ? fill : BlockRegistry.Air;
                    if (existing != block) world.SetBlock(position, block, trackChange: false);
                }
            }
        }

        // Mirrors SurvivalTerrainPreset.PlaceResourceVeins for one vein type.
        void PlaceVeins(VoxelWorld world, int x0, int z0, ResourceVeinTuning vein)
        {
            if (vein.ChancePermille == 0) return;
            int minY = vein.MinY, maxY = Math.Max(minY, Math.Min(vein.MaxY, height - 4));
            int r = vein.Radius, vr = vein.VerticalRadius;
            int firstX = FloorDiv(x0 - r - VeinCell, VeinCell), lastX = FloorDiv(x0 + Edge - 1 + r, VeinCell);
            int firstZ = FloorDiv(z0 - r - VeinCell, VeinCell), lastZ = FloorDiv(z0 + Edge - 1 + r, VeinCell);
            for (int gridX = firstX; gridX <= lastX; gridX++)
            for (int gridZ = firstZ; gridZ <= lastZ; gridZ++)
            for (int cellY = minY - minY % VeinCell; cellY <= maxY; cellY += VeinCell)
            {
                int gridY = cellY / VeinCell;
                uint hash = Hash(seed, gridX, gridY, gridZ, vein.Salt);
                if (hash % 1000u >= vein.ChancePermille) continue;
                int centerX = gridX * VeinCell + Range(hash, 0, VeinCell);
                int centerY = cellY + Range(hash, 8, VeinCell);
                int centerZ = gridZ * VeinCell + Range(hash, 16, VeinCell);
                if (centerY < minY || centerY > maxY) continue;
                for (int dx = -r; dx <= r; dx++)
                for (int dy = -vr; dy <= vr; dy++)
                for (int dz = -r; dz <= r; dz++)
                {
                    double normalized = dx * dx / (double)(r * r) + dy * dy / (double)(vr * vr) + dz * dz / (double)(r * r);
                    if (normalized > 1d) continue;
                    int x = centerX + dx, y = centerY + dy, z = centerZ + dz;
                    if (!InColumn(x, z, x0, z0) || y < 0 || y >= height) continue;
                    if (y < minY || y > maxY || y > SurfaceY(x, z) - 3) continue;
                    var position = new BlockPosition(x, y, z);
                    var existing = world.GetBlock(position);
                    if (existing == BlockRegistry.Air || existing == vein.ResourceBlock) continue;
                    world.SetBlock(position, vein.ResourceBlock, trackChange: false);
                }
            }
        }

        // The same per-biome densities as the core, sampled inside the chunk only.
        void PlantTrees(VoxelWorld world, int chunkX, int chunkZ, ReadOnlySpan<int> heights, ReadOnlySpan<TerrainBiome> biomes)
        {
            const int span = Edge - 2 * TreeMargin;
            Span<int> candidates = stackalloc int[span * span];
            Span<int> counts = stackalloc int[(int)TerrainBiome.Highlands + 1];
            counts.Clear();
            int n = 0;
            for (int lz = TreeMargin; lz < Edge - TreeMargin; lz++)
            for (int lx = TreeMargin; lx < Edge - TreeMargin; lx++)
            {
                int i = lx + lz * Edge;
                counts[(int)biomes[i]]++;
                candidates[n++] = i;
            }
            int remaining = 0;
            for (int b = 0; b < counts.Length; b++)
            {
                if (counts[b] == 0) continue;
                var profile = BiomeTreePlacement.Profile((TerrainBiome)b);
                uint roll = Hash(seed, chunkX, b, chunkZ, TreeBudgetSalt);
                int target = profile.min + (int)(roll % (uint)(profile.max - profile.min + 1));
                counts[b] = (counts[b] * target + span * span / 2) / (span * span);
                remaining += counts[b];
            }
            // Each candidate is removed on its only attempt.
            Span<(int x, int z)> trunks = stackalloc (int, int)[span * span];
            int planted = 0;
            while (remaining > 0 && n > 0)
            {
                int pick = (int)(Hash(seed, chunkX, n, chunkZ, TreePickSalt) % (uint)n);
                int i = candidates[pick];
                candidates[pick] = candidates[--n];
                var biome = biomes[i];
                // Dune trees need an oasis search across neighbouring chunks; leave them to the core.
                if (counts[(int)biome] == 0 || biome == TerrainBiome.Dunes) continue;
                int spacing = BiomeTreePlacement.Profile(biome).spacing;
                int lx = i % Edge, lz = i / Edge;
                bool crowded = false;
                foreach (var t in trunks.Slice(0, planted))
                    crowded |= (t.x - lx) * (t.x - lx) + (t.z - lz) * (t.z - lz) < spacing * spacing;
                if (crowded) continue;
                int x = chunkX * Edge + lx, z = chunkZ * Edge + lz, y = heights[i];
                var feet = new BlockPosition(x, y + 1, z);
                if (y + 12 >= height || world.GetBlock(feet) != BlockRegistry.Air ||
                    !SpawnVegetation.Natural(world.GetBlock(new BlockPosition(x, y, z)))) continue;
                trees.PlaceBiomeTree(world, feet, biome);
                if (world.GetBlock(feet) != BlockRegistry.BranchwoodLog) continue;
                counts[(int)biome]--;
                remaining--;
                trunks[planted++] = (lx, lz);
            }
        }
    }
}
