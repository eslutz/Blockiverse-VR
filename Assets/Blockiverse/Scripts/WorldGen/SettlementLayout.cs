using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.WorldGen
{
    // One settlement pass on the normal terrain baseline. Offsets are also work
    // destinations, so every doorway opens onto a level, two-high walking route.
    static class SettlementLayout
    {
        public static void Place(VoxelWorld world, WorldGenerationSettings settings, WorldSites sites, TerrainBiome[] biomes)
        {
            // The small developer fixtures have no room outside the spawn supply circle.
            if (Math.Min(world.Bounds.Width, world.Bounds.Depth) < 128 || world.Bounds.Height < WorldConstants.SeaLevel + 10)
                return;

            var camp = PlaceSite(WorldSites.Shelter, 4, settings.SpawnPosition, 23);
            var village = PlaceSite(WorldSites.Village, 10, settings.SpawnPosition, 41);
            var market = PlaceSite(WorldSites.Market, 15, village, 39);
            var survey = PlaceSite(WorldSites.Kiln, 7, market, 46);

            // These three short walks are also the paths used in daily routines.
            // Only grade the strip outside the existing doorways and squares.
            var roads = new Dictionary<int, int>();
            Connect(market, village);
            Connect(village, camp);
            Connect(market, survey);

            void Connect(BlockPosition from, BlockPosition to)
            {
                if (from == to || from == settings.SpawnPosition || to == settings.SpawnPosition) return;
                var route = Trail(world, sites, settings.SpawnPosition, from, to, roads);
                if (route != null) sites.AddTrail(route);
            }

            BlockPosition PlaceSite(string name, int radius, BlockPosition near, int preferred)
            {
                int best = int.MaxValue;
                BlockPosition start = settings.SpawnPosition;
                var feet = start;
                int edge = radius + 4;
                int stride = radius == 4 ? 2 : 4;
                for (int x = edge; x < world.Bounds.Width - edge; x += stride)
                for (int z = edge; z < world.Bounds.Depth - edge; z += stride)
                {
                    int distance = Math.Max(Math.Abs(x - near.X), Math.Abs(z - near.Z));
                    if (Math.Max(Math.Abs(x - start.X), Math.Abs(z - start.Z)) < radius + 19 ||
                        distance > preferred + 55 || Overlaps(sites, x, z, radius + 5)) continue;
                    if (name == WorldSites.Shelter && distance > 28) continue;
                    int y = Math.Max(WorldConstants.SeaLevel, sites.SurfaceY(x, z));
                    if (y + 8 >= world.Bounds.Height) continue;

                    // Prefer a short walk across dry, even ground. A low island is still
                    // usable on wet seeds, with a stone footing down to the original bed.
                    int score = 4 * Math.Abs(distance - preferred) + 3 * Math.Abs(y + 1 - near.Y);
                    if (biomes[x + z * world.Bounds.Width] == TerrainBiome.Meadow) score -= 10;
                    score += (int)(DeterministicHash.Hash(settings.Seed, x, y, z, 6351) % 11);
                    if (score >= best) continue;
                    for (int dx = -radius; dx <= radius; dx += radius)
                    for (int dz = -radius; dz <= radius; dz += radius)
                        score += 2 * Math.Abs(y - sites.SurfaceY(x + dx, z + dz));
                    if (score >= best) continue;
                    best = score;
                    feet = new BlockPosition(x, y + 1, z);
                }
                if (best == int.MaxValue) return near;
                sites.Add(name, feet, radius);
                var stamp = new Stamp(world, feet);
                stamp.Ground(sites, radius, name == WorldSites.Market);
                if (name == WorldSites.Kiln)
                {
                    // A broken chimney, abandoned hearth, and survey cellar. Leave a gap
                    // in the hearth for the player's restoration. No extra loot rolls.
                    for (int i = -3; i <= 3; i++)
                    {
                        stamp.Put(i, 0, -3, B.FiredBrickBlock);
                        stamp.Put(-3, 0, i, B.CutstoneBlock);
                        if (i < 1) stamp.Put(i, 1, -3, B.FiredBrickBlock);
                    }
                    for (int h = 2; h < 5; h++) stamp.Put(-3, h, -3, B.FiredBrickBlock);
                    stamp.Put(1, 0, -2, B.FiredBrickBlock);
                    stamp.Put(-1, 0, -2, B.FiredBrickBlock);
                    stamp.Cellar();
                    sites.Add(WorldSites.SurveyCellar, new BlockPosition(feet.X + 2, feet.Y - 8, feet.Z + 1), 3, true);
                }
                else if (name == WorldSites.Shelter)
                {
                    stamp.Awning(0, 2, B.WorkPlank);
                    stamp.Put(-2, 0, -1, B.Campfire);
                    stamp.Put(2, 0, 2, B.BuildTable);
                    stamp.Post(3, -2);
                }
                else if (name == WorldSites.Village)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        stamp.House(side * 6, -6, B.WorkPlank, B.PrepBoard);
                        stamp.House(side * 6, 6, B.WhiteLimestone, B.Air);
                        stamp.Post(2 * side, -2 * side);
                        for (int x = 4; x <= 8; x++)
                        {
                            stamp.Put(x * side, -1, -1, B.Rootsoil);
                            stamp.Put(x * side, 0, -1, x % 2 == 0 ? B.GrainStalk : B.WildflowerCluster);
                            stamp.Put(x * side, 0, 2, B.BranchwoodLog);
                        }
                    }
                }
                else
                {
                    for (int column = -1; column <= 1; column++)
                    {
                        stamp.House(column * 10, 10, B.FiredBrickBlock, column == -1 ? B.MendBench : B.BuildTable);
                        stamp.House(column * 10, -10, B.WhiteLimestone, column == 1 ? B.ClayKiln : B.PrepBoard);
                        stamp.Post(column * 10 - 2, -5);
                        stamp.Post(column * 10 + 2, 5);
                    }
                    stamp.Awning(-7, 0, B.DarkSlate);
                    stamp.Awning(7, 0, B.FiredBrickBlock);
                }
                return feet;
            }
        }

        // A bounded, deterministic surface search. Keep existing structures, the spawn
        // supply area and riverbeds intact. A plank footbridge carries a path over water.
        static BlockPosition[] Trail(VoxelWorld world, WorldSites sites, BlockPosition spawn,
            BlockPosition from, BlockPosition to, Dictionary<int, int> roads)
        {
            int width = world.Bounds.Width;
            int start = from.Z * width + from.X, finish = to.Z * width + to.X;
            var frontier = new SortedSet<(int score, int cell)> { (0, start) };
            var tree = new Dictionary<int, (int parent, int cost, int y, bool preserve)>
            {
                [start] = (start, 0, from.Y, true)
            };
            int budget = 8192;
            while (frontier.Count > 0 && budget-- > 0)
            {
                var current = frontier.Min;
                frontier.Remove(current);
                int here = current.cell;
                if (here == finish) break;
                int x = here % width, z = here / width;
                Add(x + 1, z, here);
                Add(x - 1, z, here);
                Add(x, z + 1, here);
                Add(x, z - 1, here);
            }
            if (!tree.ContainsKey(finish)) return null;
            var path = new List<int>();
            for (int p = finish; p != start; p = tree[p].parent) path.Add(p);
            path.Add(start);
            path.Reverse();
            var steps = new BlockPosition[path.Count];
            int maxY = world.Bounds.Height - 4;
            for (int i = 0; i < steps.Length; i++)
            {
                int p = path[i];
                int y = Math.Min(maxY, tree[p].y);
                // Smooth forward, then back from each fixed doorway or crossing.
                if (!tree[p].preserve && i > 0) y = ClampStep(y, steps[i - 1].Y);
                steps[i] = new BlockPosition(p % width, y, p / width);
            }
            for (int i = steps.Length - 2; i >= 0; i--)
            {
                var p = steps[i];
                if (!tree[path[i]].preserve)
                    steps[i] = new BlockPosition(p.X, ClampStep(p.Y, steps[i + 1].Y), p.Z);
            }
            for (int i = 1; i < steps.Length; i++)
                if (Math.Abs(steps[i].Y - steps[i - 1].Y) > 1) return null;

            for (int i = 1; i < steps.Length - 1; i++)
            {
                if (tree[path[i]].preserve) continue;
                var feet = steps[i];
                int surface = sites.SurfaceY(feet.X, feet.Z);
                var stamp = new Stamp(world, feet);
                bool bridge = surface < WorldConstants.SeaLevel;
                if (!bridge || i % 5 == 0)
                    for (int y = surface; y < feet.Y - 1; y++) stamp.Put(0, y - feet.Y, 0, B.CutstoneBlock);
                stamp.Put(0, -1, 0, bridge ? B.WorkPlank : B.ShingleGravel);
                for (int y = 0; y < 3; y++) stamp.Put(0, y, 0, B.Air);
                roads[path[i]] = feet.Y;
            }
            return steps;

            static int ClampStep(int y, int previous) => Math.Max(previous - 1, Math.Min(previous + 1, y));

            void Add(int x, int z, int parent)
            {
                if (x < 2 || z < 2 || x >= width - 2 || z >= world.Bounds.Depth - 2 ||
                    Math.Max(Math.Abs(x - spawn.X), Math.Abs(z - spawn.Z)) < 15) return;
                int p = x + width * z;
                var prev = tree[parent];
                if (tree.TryGetValue(p, out var old) && old.cost <= prev.cost + 10) return;
                int y = Math.Max(WorldConstants.SeaLevel, sites.SurfaceY(x, z)) + 1;
                bool preserve = roads.TryGetValue(p, out var road);
                if (preserve) y = road;
                for (int i = 0; i < sites.Landmarks.Count; i++)
                {
                    var site = sites.Landmarks[i];
                    if (site.Underground || !site.Contains(x, z)) continue;
                    if (site.Feet != from && site.Feet != to) return;
                    int dx = x - site.Feet.X, dz = z - site.Feet.Z;
                    if (site.Id == WorldSites.Kiln ? Math.Abs(dx) > 2 || dz < 0 :
                        dz != 0 && (site.Id == WorldSites.Market ? Math.Abs(dx) != 4 : dx != 0)) return;
                    y = site.Feet.Y;
                    preserve = true;
                }
                if (y + 3 >= world.Bounds.Height) return;
                int rise = Math.Abs(y - prev.y);
                if (rise > 1 && prev.preserve && preserve) return;
                int cost = prev.cost + 10 + rise * 3;
                if (!preserve && world.GetBlock(new BlockPosition(x, y, z)) != B.Air) cost += 6;
                if (tree.ContainsKey(p) && old.cost <= cost) return;
                int estimate = 10 * (Math.Abs(to.X - x) + Math.Abs(to.Z - z));
                if (old.cost > 0) frontier.Remove((old.cost + estimate, p));
                tree[p] = (parent, cost, y, preserve);
                frontier.Add((cost + estimate, p));
            }
        }

        static bool Overlaps(WorldSites sites, int x, int z, int pad)
        {
            var all = sites.Landmarks;
            for (int i = 0; i < all.Count; i++)
                if (!all[i].Underground && all[i].Contains(x, z, pad)) return true;
            return false;
        }

        readonly struct Stamp
        {
            readonly VoxelWorld world;
            readonly BlockPosition origin;

            public Stamp(VoxelWorld world, BlockPosition origin)
            {
                this.world = world;
                this.origin = origin;
            }

            public void Put(int x, int y, int z, BlockId block) =>
                world.SetBlock(new BlockPosition(origin.X + x, origin.Y + y, origin.Z + z), block, trackChange: false);

            public void Ground(WorldSites sites, int radius, bool paved)
            {
                for (int x = -radius - 2; x <= radius + 2; x++)
                for (int z = -radius - 2; z <= radius + 2; z++)
                {
                    int natural = sites.SurfaceY(origin.X + x, origin.Z + z) - origin.Y;
                    int rim = Math.Max(0, Math.Max(Math.Abs(x), Math.Abs(z)) - radius);
                    int top = Math.Max(-1 - rim, Math.Min(-1 + rim, natural));
                    if (rim > 0 && natural == top) continue;
                    for (int y = Math.Min(natural, top - 2); y < top; y++) Put(x, y, z, B.CutstoneBlock);
                    for (int y = top + 1; y < world.Bounds.Height - origin.Y; y++) Put(x, y, z, B.Air);
                    bool path = Math.Abs(x) <= 1 || Math.Abs(z) <= 1;
                    Put(x, top, z, path ? (paved ? B.CutstoneBlock : B.ShingleGravel) : B.MeadowTurf);
                }
            }

            public void Cellar()
            {
                for (int x = -1; x <= 5; x++)
                for (int z = -2; z <= 4; z++)
                for (int y = -9; y <= -5; y++)
                {
                    bool shell = x == -1 || x == 5 || z == -2 || z == 4 || y == -9 || y == -5;
                    Put(x, y, z, shell ? B.CutstoneBlock : B.Air);
                }
                // A walkable stair, one block per step. Clear headroom on both
                // sides of each riser so a tall character can actually descend.
                for (int step = 0; step <= 8; step++)
                {
                    int z = 6 - step;
                    Put(4, -step - 1, z, B.CutstoneBlock);
                    for (int h = 0; h < 3; h++) Put(4, -step + h, z, B.Air);
                }
            }

            public void Post(int x, int z)
            {
                Put(x, 0, z, B.CutstoneBlock);
                Put(x, 1, z, B.BranchwoodLog);
                Put(x, 2, z, B.LumenLamp);
            }

            public void Awning(int x, int z, BlockId roof)
            {
                for (int i = -2; i <= 2; i++)
                {
                    for (int j = -1; j <= 1; j++) Put(x + i, 3, z + j, roof);
                    if (Math.Abs(i) != 2) continue;
                    for (int h = 0; h < 3; h++) Put(x + i, h, z + 1, B.BranchwoodLog);
                }
                Put(x, 2, z + 1, B.LumenLamp);
            }

            public void House(int x, int z, BlockId wall, BlockId station)
            {
                int door = z > 0 ? -2 : 2;
                for (int i = -2; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                {
                    Put(x + i, -1, z + j, B.WorkPlank);
                    if (Math.Abs(i) < 2 && Math.Abs(j) < 2) continue;
                    for (int h = 0; h <= 2; h++)
                    {
                        if (i == 0 && j == door && h < 2) continue;
                        bool beam = Math.Abs(i) == 2 && Math.Abs(j) == 2;
                        bool window = h == 1 && (i == 0 || j == 0);
                        Put(x + i, h, z + j, beam ? B.BranchwoodLog : window ? B.ClearpaneGlass : wall);
                    }
                }
                for (int i = -3; i <= 3; i++)
                for (int j = -3; j <= 3; j++)
                {
                    int rise = (3 - Math.Abs(i) + 1) / 2;
                    Put(x + i, 3 + rise, z + j, B.DarkSlate);
                    if (Math.Abs(j) == 2)
                        for (int h = 0; h < rise; h++) Put(x + i, 3 + h, z + j, wall);
                }
                Put(x, 3, z, B.LumenLamp);
                Put(x - 1, 0, z, station);
                Put(x + 1, 0, z - door / 2, B.WorkPlank);
            }
        }
    }
}
