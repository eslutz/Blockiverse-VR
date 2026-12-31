using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    // Vegetation rules Â§20. Count the guaranteed bare-hand yield on foot from the pad.
    // A forest on the other side of a lake cannot supply the first building table.
    internal static class SpawnVegetation
    {
        const int Radius = 16;
        internal const int ClearRadius = 5;
        const int ShoreRadius = 7;
        const int Logs = 16;
        const int Fiber = 12;
        const int Food = 4;
        const int ColumnSalt = 5687;
        static readonly (int dx, int dz)[] Neighbours = { (1, 0), (0, 1), (-1, 0), (0, -1) };

        public static void Populate(VoxelWorld world, BlockPosition spawn, int[] heights, TerrainBiome[] biomes,
            Func<TerrainBiome, int, int, BlockId> spawnSurface, WorldSites landmarks)
        {
            int width = world.Bounds.Width;
            bool dunes = biomes[spawn.X + spawn.Z * width] == TerrainBiome.Dunes;
            var sites = new List<(uint rank, BlockPosition feet)>();
            int logs = 0, fiber = 0, food = 0;
            Survey();
            bool selected = world.CreationOptions.Biome != StartingBiome.Automatic;
            if (!selected && !dunes && logs >= Logs && fiber >= Fiber && food >= Food)
                return;

            // On deep-water seeds the whole island can be little more than the dry pad.
            // Build a connected bank from the bed up, leaving structures and dry ground alone.
            if (sites.Count < Logs / 4 + Fiber + Food + 8 && spawn.Y == WorldConstants.SeaLevel + 1)
            {
                ExtendShore(world, spawn, heights, biomes, spawnSurface);
                Survey();
            }

            // Stable integer ranking, including ties, keeps seeded worlds identical across runtimes.
            sites.Sort((a, b) =>
            {
                int order = a.rank.CompareTo(b.rank);
                if (order != 0) return order;
                order = a.feet.X.CompareTo(b.feet.X);
                return order != 0 ? order : a.feet.Z.CompareTo(b.feet.Z);
            });

            if (dunes || selected)
                EnsureWater(world, spawn, sites);

            var trees = new VegetationService();
            trees.Configure(biomeAt: null, seed: world.Seed);
            // Prefer dispersed trees. A small island may need a closer supply grove.
            for (int clearance = 4; clearance >= 2 && logs < Logs; clearance -= 2)
            foreach ((_, BlockPosition feet) in sites)
            {
                if (logs >= Logs) break;
                if (world.GetBlock(feet) != BlockRegistry.Air ||
                    VegetationService.HasNearbyLog(world, feet, clearance) || OverhangsTrail(feet)) continue;
                trees.PlaceBiomeTree(world, feet, biomes[feet.X + feet.Z * width], trackChange: true);
                if (world.GetBlock(feet) == BlockRegistry.BranchwoodLog)
                    logs += 4; // All variants have at least four harvestable logs.
            }
            foreach ((_, BlockPosition feet) in sites)
            {
                if (fiber >= Fiber && (dunes || food >= Food)) break;
                if (world.GetBlock(feet) != BlockRegistry.Air) continue;
                BlockId plant;
                if (fiber < Fiber)
                {
                    plant = biomes[feet.X + feet.Z * width] switch
                    {
                        TerrainBiome.Dunes or TerrainBiome.Drybrush => BlockRegistry.DrygrassTuft,
                        TerrainBiome.Wetland when ShorelineHabitat.ReedSite(world.Seed, feet.X, feet.Z) &&
                            ShorelineHabitat.Connected(world, new BlockPosition(feet.X, feet.Y - 1, feet.Z),
                                BlockRegistry.Freshwater) => BlockRegistry.Reedgrass,
                        TerrainBiome.Tundra => BlockRegistry.FrostFern,
                        TerrainBiome.Highlands => BlockRegistry.WindrootShrub,
                        _ => BlockRegistry.MeadowTuft
                    };
                    fiber++;
                }
                else
                {
                    plant = BlockRegistry.Berrybush_S1;
                    food++;
                }
                world.SetBlock(feet, plant);
            }

            // A gravel road can lie just inside the radius of the starter
            // grove. Keep trunks and low branches off the walking surface.
            bool OverhangsTrail(BlockPosition tree)
            {
                for (int dx = -2; dx <= 2; dx++)
                for (int dz = -2; dz <= 2; dz++)
                    if (landmarks.OnTrail(tree.X + dx, tree.Z + dz)) return true;
                return false;
            }

            void Survey()
            {
                logs = fiber = food = 0;
                sites.Clear();
                var pending = new Queue<BlockPosition>();
                var seen = new HashSet<int> { spawn.X + spawn.Z * width };
                pending.Enqueue(spawn);
                while (pending.Count != 0)
                {
                    BlockPosition from = pending.Dequeue();
                    foreach ((int dx, int dz) in Neighbours)
                    {
                        int x = from.X + dx, z = from.Z + dz;
                        int distance = (spawn.X - x) * (spawn.X - x) + (spawn.Z - z) * (spawn.Z - z);
                        if (distance > Radius * Radius || x < 0 || z < 0 || x >= width || z >= world.Bounds.Depth)
                            continue;
                        int index = x + z * width;
                        int y = heights[index] + 1;
                        if (Math.Abs(from.Y - y) > 1 || y + 1 >= world.Bounds.Height || !seen.Add(index))
                            continue;
                        var feet = new BlockPosition(x, y, z);
                        BlockId block = world.GetBlock(feet);
                        if (block == BlockRegistry.BranchwoodLog)
                        {
                            for (int i = 0; i < 4 && y + i < world.Bounds.Height; i++)
                            {
                                if (world.GetBlock(new BlockPosition(x, y + i, z)) != block) break;
                                logs++;
                            }
                            continue;
                        }
                        if (world.GetBlock(new BlockPosition(x, y + 1, z)) != BlockRegistry.Air)
                            continue;
                        if (IsFiber(block)) fiber++;
                        else if (BlockState.BerryCount(block) > 0) food += BlockState.BerryCount(block);
                        else if (block != BlockRegistry.Air) continue;
                        else if (distance > ClearRadius * ClearRadius && !landmarks.OnTrail(x, z) &&
                            Natural(world.GetBlock(new BlockPosition(x, y - 1, z))))
                        {
                            uint rank = DeterministicHash.Hash(world.Seed, x, y, z, ColumnSalt);
                            // Scatter the first few materials close by without arranging them in a ring.
                            if (distance <= 10 * 10) rank >>= 3;
                            sites.Add((rank, feet));
                        }
                        pending.Enqueue(feet);
                    }
                }
            }
        }

        internal static bool Natural(BlockId b) =>
            b == BlockRegistry.MeadowTurf || b == BlockRegistry.Rootsoil || b == BlockRegistry.DryTurf ||
            b == BlockRegistry.RiverSilt || b == BlockRegistry.Claybed || b == BlockRegistry.PaleSand ||
            b == BlockRegistry.SnowcapTurf || b == BlockRegistry.Snowpack || b == BlockRegistry.Graystone ||
            b == BlockRegistry.ShingleGravel;

        static bool IsFiber(BlockId b) =>
            b == BlockRegistry.MeadowTuft || b == BlockRegistry.DrygrassTuft || b == BlockRegistry.SaltReed ||
            b == BlockRegistry.Reedgrass || b == BlockRegistry.FrostFern || b == BlockRegistry.DuneSage ||
            b == BlockRegistry.WindrootShrub;

        static bool Water(BlockId b) => b == BlockRegistry.Freshwater || b == BlockRegistry.Brine;

        static void ExtendShore(VoxelWorld world, BlockPosition spawn, int[] heights, TerrainBiome[] biomes,
            Func<TerrainBiome, int, int, BlockId> spawnSurface)
        {
            const int top = WorldConstants.SeaLevel - 1;
            for (int dx = -ShoreRadius; dx <= ShoreRadius; dx++)
            for (int dz = -ShoreRadius; dz <= ShoreRadius; dz++)
            {
                int x = spawn.X + dx, z = spawn.Z + dz;
                if (dx * dx + dz * dz > ShoreRadius * ShoreRadius ||
                    !world.Contains(new BlockPosition(x, top, z))) continue;

                int index = x + z * world.Bounds.Width;
                int bed = heights[index];
                if (bed >= top || world.GetBlock(new BlockPosition(x, top + 1, z)) != BlockRegistry.Air) continue;
                int y = top;
                while (y > bed && Water(world.GetBlock(new BlockPosition(x, y, z)))) y--;
                if (y != bed) continue;

                // Raising an island converts the former bed into subsoil.
                var oldBed = new BlockPosition(x, bed, z);
                if (world.GetBlock(oldBed) == BlockRegistry.RiverSilt)
                    world.SetBlock(oldBed, BlockRegistry.Rootsoil);
                for (y = bed + 1; y < top; y++)
                    world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.LooseLoam);
                world.SetBlock(new BlockPosition(x, top, z), spawnSurface(biomes[index], x, z));
                heights[index] = top;
            }
        }

        static void EnsureWater(VoxelWorld world, BlockPosition spawn, List<(uint rank, BlockPosition feet)> sites)
        {
            // Dunes or a biome choice can leave the start dry. Prefer a freshwater lake. Otherwise recess
            // a spring into a flat patch with a solid bed and banks to contain it.
            const int range = 96;
            for (int dx = -range; dx <= range; dx++)
            for (int dz = -range; dz <= range; dz++)
            {
                if (dx * dx + dz * dz > range * range) continue;
                var p = new BlockPosition(spawn.X + dx, WorldConstants.SeaLevel - 1, spawn.Z + dz);
                if (world.Contains(p) && world.GetBlock(p) == BlockRegistry.Freshwater) return;
            }
            for (int index = 0; index < sites.Count; index++)
            {
                BlockPosition feet = sites[index].feet;
                int y = feet.Y - 1;
                bool enclosed = true;
                foreach ((int dx, int dz) in Neighbours)
                {
                    var bank = new BlockPosition(feet.X + dx, y, feet.Z + dz);
                    if (!world.Contains(bank) || !Natural(world.GetBlock(bank))) enclosed = false;
                }
                if (!enclosed) continue;
                world.SetBlock(new BlockPosition(feet.X, y, feet.Z), BlockRegistry.Freshwater);
                sites.RemoveAt(index);
                return;
            }
        }
    }
}
