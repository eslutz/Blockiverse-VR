using System;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    // Vegetation §8-9. Targets are per 16x16 chunk, apportioned by area at biome edges.
    // This pass is part of the deterministic baseline. Only §20 supplies become edits.
    internal static class BiomeTreePlacement
    {
        const int Edge = WorldConstants.ChunkSize;
        const int Area = Edge * Edge;
        const int BiomeCount = (int)TerrainBiome.Highlands + 1;
        const int BudgetSalt = 5741;
        const int RoundingSalt = 5743;
        const int ShuffleSalt = 5749;
        const int MaxSpacing = 12;

        internal static (int min, int max, int spacing) Profile(TerrainBiome biome) => biome switch
        {
            TerrainBiome.Meadow => (2, 5, 6),
            TerrainBiome.Pinewild => (8, 16, 5),
            TerrainBiome.Wetland => (2, 6, 6),
            TerrainBiome.Drybrush => (1, 4, 7),
            TerrainBiome.Dunes => (0, 1, MaxSpacing),
            TerrainBiome.Tundra => (0, 3, 7),
            TerrainBiome.Highlands => (0, 4, 9),
            _ => throw new ArgumentOutOfRangeException(nameof(biome))
        };

        public static void Place(VoxelWorld world, BlockPosition spawn, int[] heights, TerrainBiome[] biomes)
        {
            var trees = new VegetationService();
            trees.Configure(biomeAt: null, seed: world.Seed);
            int width = world.Bounds.Width, depth = world.Bounds.Depth;
            var indices = new int[Area];
            var counts = new int[BiomeCount];
            // Zero means clear, -1 inside an existing exclusion radius, otherwise squared
            // distance to the closest trunk. Both species' limits apply across chunk edges.
            var distances = new short[heights.Length];
            for (int cz = 0; cz < depth; cz += Edge)
            for (int cx = 0; cx < width; cx += Edge)
            {
                Array.Clear(counts, 0, counts.Length);
                int n = 0;
                for (int z = cz; z < Math.Min(cz + Edge, depth); z++)
                for (int x = cx; x < Math.Min(cx + Edge, width); x++)
                {
                    int index = x + z * width;
                    counts[(int)biomes[index]]++;
                    indices[n++] = index;
                }

                int remaining = 0;
                for (int i = 0; i < counts.Length; i++)
                {
                    if (counts[i] == 0) continue;
                    var profile = Profile((TerrainBiome)i);
                    uint roll = DeterministicHash.Hash(world.Seed, cx, i, cz, BudgetSalt);
                    int target = profile.min + (int)(roll % (uint)(profile.max - profile.min + 1));
                    uint rounding = DeterministicHash.Hash(world.Seed, cx, i, cz, RoundingSalt);
                    counts[i] = (counts[i] * target + (int)(rounding % Area)) / Area;
                    remaining += counts[i];
                }

                // Sample without replacement. If a chunk is flooded or occupied, leave gaps.
                while (remaining > 0 && n > 0)
                {
                    int pick = (int)(DeterministicHash.Hash(world.Seed, cx, n, cz, ShuffleSalt) % (uint)n);
                    int index = indices[pick];
                    indices[pick] = indices[--n];
                    TerrainBiome biome = biomes[index];
                    if (counts[(int)biome] == 0) continue;
                    int spacing = Profile(biome).spacing;
                    if (distances[index] != 0 && distances[index] < spacing * spacing) continue;
                    int x = index % width, z = index / width, y = heights[index];
                    int dx = x - spawn.X, dz = z - spawn.Z;
                    if (dx * dx + dz * dz <= SpawnVegetation.ClearRadius * SpawnVegetation.ClearRadius)
                        continue;

                    var feet = new BlockPosition(x, y + 1, z);
                    if (!world.Bounds.Contains(feet) || world.GetBlock(feet) != BlockRegistry.Air ||
                        !SpawnVegetation.Natural(world.GetBlock(new BlockPosition(x, y, z)))) continue;
                    if (biome == TerrainBiome.Dunes)
                    {
                        if (!NearOasis(world, feet)) continue;
                        trees.PlaceFanbranchTree(world, feet);
                    }
                    else trees.PlaceBiomeTree(world, feet, biome);

                    if (world.GetBlock(feet) != BlockRegistry.BranchwoodLog) continue;
                    counts[(int)biome]--;
                    remaining--;
                    Reserve(x, z, spacing);
                }
            }

            void Reserve(int x, int z, int spacing)
            {
                for (int j = Math.Max(z - MaxSpacing, 0); j <= Math.Min(z + MaxSpacing, depth - 1); j++)
                for (int i = Math.Max(x - MaxSpacing, 0); i <= Math.Min(x + MaxSpacing, width - 1); i++)
                {
                    int d = (i - x) * (i - x) + (j - z) * (j - z);
                    int k = i + j * width;
                    if (d < spacing * spacing) distances[k] = -1;
                    else if (distances[k] == 0 || d < distances[k]) distances[k] = (short)d;
                }
            }
        }

        // Generated lakes share one surface elevation. A shore can be higher than the water.
        static bool NearOasis(VoxelWorld world, BlockPosition feet)
        {
            const int level = WorldConstants.SeaLevel - 1;
            int dy = feet.Y - 1 - level;
            int limit = MaxSpacing * MaxSpacing - dy * dy;
            if (limit < 0) return false;
            for (int dx = -MaxSpacing; dx <= MaxSpacing; dx++)
            for (int dz = -MaxSpacing; dz <= MaxSpacing; dz++)
            {
                if (dx * dx + dz * dz > limit) continue;
                var p = new BlockPosition(feet.X + dx, level, feet.Z + dz);
                if (!world.Bounds.Contains(p)) continue;
                BlockId fluid = world.GetBlock(p);
                if (fluid == BlockRegistry.Freshwater || fluid == BlockRegistry.Brine) return true;
            }
            return false;
        }
    }
}
