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
        public static void Place(VoxelWorld world, WorldGenerationSettings settings, WorldSites sites, TerrainBiome[] biomes,
            SettlementTemplatePilot pilot = null)
        {
            // The small developer fixtures have no room outside the spawn supply circle.
            if (Math.Min(world.Bounds.Width, world.Bounds.Depth) < 128 || world.Bounds.Height < WorldConstants.SeaLevel + 10)
                return;

            // Large worlds spread the towns further apart. Medium and larger
            // worlds add Reedwater Landing, which takes over Mossroot's pier.
            int size = Math.Min(world.Bounds.Width, world.Bounds.Depth);
            int spread = size >= 384 ? 2 : 1;
            bool harbour = size >= 256;
            PlaceSite(WorldSites.Shelter, pilot == null ? 4 : 8, settings.SpawnPosition, 23);
            var village = PlaceSite(WorldSites.Village, pilot == null ? 10 : 11, settings.SpawnPosition, 41 * spread);
            var market = PlaceSite(WorldSites.Market, pilot == null ? 15 : 19, village, 39 * spread);
            PlaceSite(WorldSites.Kiln, 7, market, 46 * spread);
            if (harbour) PlaceSite(WorldSites.Reedwater, 10, village, 44 * spread);
            // Without a harbour town the pier stays on Mossroot's east side.
            if (!sites.HasTown(WorldSites.Reedwater) && sites.TryFind(WorldSites.Village, out var square))
                new Stamp(world, square).Landing();

            // Primary towns form a tree of the lowest-cost feasible links. Branches can join
            // any connected town. Placement order breaks ties consistently across machines.
            int width = world.Bounds.Width;
            int budget = 8192 * spread * spread;
            var roads = new Dictionary<int, int>();
            var main = new List<BlockPosition>();
            var branches = new List<BlockPosition>();
            foreach (var landmark in sites.Landmarks)
            {
                if (!landmark.IsTown) continue;
                if (landmark.Id == WorldSites.Shelter || landmark.Id == WorldSites.Kiln)
                    branches.Add(landmark.Feet);
                else main.Add(landmark.Feet);
            }
            if (main.Count == 0) return;
            var connected = new List<BlockPosition> { main[0] };
            main.RemoveAt(0);
            while (main.Count > 0 && Attach(main, true)) { }
            int trunks = sites.Trails.Count;
            while (branches.Count > 0 && Attach(branches, false)) { }
            // A protected ruin may make the only remaining connector run through
            // an outpost. Try that connector before reporting an isolated site.
            if (main.Count + branches.Count > 0)
            {
                for (int i = trunks; i < sites.Trails.Count; i++) connected.Add(sites.Trails[i][^1]);
                main.AddRange(branches);
                while (main.Count > 0 && Attach(main, true)) { }
            }

            // JoinGrades reserves landings at turns and junctions. Every remaining
            // rise has a single downhill approach, including shared stretches.
            PathSurface Finish(int trail) => trail < trunks ? PathSurface.Gravel : PathSurface.Dirt;
            BlockId Stair(PathSurface finish) => finish == PathSurface.Dirt ? B.WoodenStairs : B.CutstoneStairs;
            var stairs = new Dictionary<BlockPosition, (int facing, PathSurface finish)>();
            for (int trail = 0; trail < sites.Trails.Count; trail++)
            for (int i = 1; i < sites.Trails[trail].Length; i++)
            {
                var walk = sites.Trails[trail];
                var a = walk[i - 1];
                var b = walk[i];
                if (a.Y == b.Y) continue;
                if (a.Y > b.Y) (a, b) = (b, a);
                int facing = BlockState.StairFacing(b.X - a.X, b.Z - a.Z, 0);
                // Main routes come first and own shared approaches.
                stairs.TryAdd(b, (facing, Finish(trail)));
            }

            // Build crossings once. Give a shared junction the main route's finish.
            // The outer lane may narrow at a protected entrance or a steep bank.
            for (int trail = 0; trail < sites.Trails.Count; trail++)
            {
                var street = sites.Trails[trail];
                bool trunk = trail < trunks;
                for (int i = 1; i < street.Length - 1; i++)
                {
                    var feet = street[i];
                    if (!roads.Remove(feet.X + feet.Z * width)) continue;
                    var previous = street[i - 1];
                    var material = Finish(trail);
                    Build(feet, feet, material, i);
                    if (!trunk) continue;
                    int x = feet.X + (feet.Z - previous.Z);
                    int z = feet.Z - (feet.X - previous.X);
                    if (sites.OnTrail(x, z) || Math.Max(Math.Abs(x - settings.SpawnPosition.X),
                        Math.Abs(z - settings.SpawnPosition.Z)) < 15) continue;
                    bool blocked = false;
                    foreach (var place in sites.Landmarks)
                        if (!place.Underground && place.Contains(x, z, 1)) { blocked = true; break; }
                    int natural = sites.SurfaceY(x, z);
                    if (blocked || Math.Abs(Math.Max(natural + 1, WorldConstants.SeaLevel) - feet.Y) > 1 ||
                        natural + 1 < WorldConstants.SeaLevel && feet.Y != WorldConstants.SeaLevel) continue;
                    Build(new BlockPosition(x, feet.Y, z), feet, material, i);
                    sites.ReserveTrail(x, z);
                }
            }

            // A protected square's rim sometimes carries the high end of the transition.
            foreach (var step in stairs)
            {
                var feet = step.Key;
                var floor = new BlockPosition(feet.X, feet.Y - 1, feet.Z);
                // Approaches to the offset market walks and the kiln can end
                // on plain turf outside the central stone cross.
                if (sites.TemplateReserves(floor.X, floor.Z) || !BlockState.CanSurface(world.GetBlock(floor))) continue;
                world.SetBlock(floor, Stair(step.Value.finish), false, step.Value.facing);
            }

            void Build(BlockPosition feet, BlockPosition center, PathSurface material, int step)
            {
                int surface = sites.SurfaceY(feet.X, feet.Z);
                var stamp = new Stamp(world, feet);
                // The last blocks against a high town wall are a graded abutment.
                // Wood only spans open water at the surface itself.
                bool bridge = surface + 1 < WorldConstants.SeaLevel && feet.Y == WorldConstants.SeaLevel;
                if (!bridge || step % 5 == 0)
                    for (int y = surface; y < feet.Y - 1; y++) stamp.Put(0, y - feet.Y, 0, B.CutstoneBlock);
                if (stairs.TryGetValue(center, out var rise))
                    world.SetBlock(new BlockPosition(feet.X, feet.Y - 1, feet.Z),
                        Stair(material), false, rise.facing);
                else if (bridge)
                {
                    stamp.Put(0, -1, 0, B.WorkPlank);
                    sites.RecordCrossing(new BlockPosition(feet.X, feet.Y - 1, feet.Z));
                }
                else
                {
                    var ground = SurvivalTerrainPreset.SurfaceBlock(settings.Seed, biomes[feet.X + feet.Z * width], feet.X, feet.Z);
                    world.SetBlock(new BlockPosition(feet.X, feet.Y - 1, feet.Z),
                        BlockState.CanSurface(ground) ? ground : B.SnowcapTurf, false, BlockState.PathState(material));
                }
                for (int y = 0; y < 3; y++) stamp.Put(0, y, 0, B.Air);
            }

            bool Attach(List<BlockPosition> pending, bool extend)
            {
                var options = new List<(int cost, int order, BlockPosition[] route, Dictionary<int, int> added)>();
                foreach (var source in connected)
                foreach (var target in pending)
                {
                    var added = new Dictionary<int, int>(roads);
                    var route = Trail(world, sites, settings.SpawnPosition, source, target, added, budget);
                    if (route == null && roads.Count > 0)
                    {
                        // A shared road at the wrong grade may need to be fitted again.
                        added.Clear();
                        route = Trail(world, sites, settings.SpawnPosition, source, target, added, budget);
                    }
                    if (route == null) continue;
                    int cost = 0;
                    for (int i = 1; i < route.Length; i++)
                    {
                        var p = route[i];
                        cost += (roads.ContainsKey(p.X + width * p.Z) ? 3 : 10) +
                            3 * Math.Abs(p.Y - route[i - 1].Y) +
                            (sites.SurfaceY(p.X, p.Z) + 1 < WorldConstants.SeaLevel ? 5 : 0);
                    }
                    options.Add((cost, options.Count, route, added));
                }
                options.Sort((a, b) => a.cost != b.cost ? a.cost.CompareTo(b.cost) : a.order.CompareTo(b.order));
                foreach (var option in options)
                {
                    if (!JoinGrades(sites, option.route, roads, option.added, width)) continue;
                    sites.AddTrail(option.route);
                    var end = option.route[^1];
                    pending.Remove(end);
                    if (extend) connected.Add(end);
                    return true;
                }
                return false;
            }

            BlockPosition PlaceSite(string name, int radius, BlockPosition near, int preferred)
            {
                int best = int.MaxValue;
                BlockPosition start = settings.SpawnPosition;
                var feet = start;
                int edge = radius + 4;
                // The two-storey inn needs its roof, a projecting chimney and
                // clear air above its outlet. Other hearths have one storey.
                int headroom = pilot == null ? name == WorldSites.Market ? 12 : 8 : name == WorldSites.Market ? 16 : 12;
                // On compact maps, old ruins can leave a buildable strip narrower
                // than the sample spacing. Check every cell before giving up. Both
                // two-block grading rims and the spawn supply circle stay clear.
                Search(radius == 4 ? 2 : 4, 19, 5);
                if (best == int.MaxValue) Search(1, 19, 5);
                if (best == int.MaxValue) Search(1, 17, 2);
                // Use the inherited pad fallback only after checking natural grades.
                // Four blocks are enough to clear the authored cellar depth.
                if (pilot != null && name == WorldSites.Market)
                    for (int lift = 1; lift <= 4 && best == int.MaxValue; lift++)
                        Search(1, 17, 2, lift);

                void Search(int stride, int clearance, int margin, int lift = 0)
                {
                    for (int x = edge; x < world.Bounds.Width - edge; x += stride)
                    for (int z = edge; z < world.Bounds.Depth - edge; z += stride)
                    {
                        int distance = Math.Max(Math.Abs(x - near.X), Math.Abs(z - near.Z));
                        if (Math.Max(Math.Abs(x - start.X), Math.Abs(z - start.Z)) < radius + clearance ||
                            distance > preferred + 55 || name == WorldSites.Shelter && distance > 28) continue;
                        int y = Math.Max(WorldConstants.SeaLevel, sites.SurfaceY(x, z)) + lift;
                        if (y + headroom >= world.Bounds.Height || !Fits(sites, x, y + 1, z, radius, margin)) continue;

                        // Prefer a short walk across dry, even ground. A low island is still
                        // usable on wet seeds, with a stone footing down to the original bed.
                        int score = 4 * Math.Abs(distance - preferred) + 3 * Math.Abs(y + 1 - near.Y);
                        if (biomes[x + z * world.Bounds.Width] == TerrainBiome.Meadow) score -= 10;
                        if (name == WorldSites.Reedwater && NearWater(x, z)) score -= 40;
                        score += (int)(DeterministicHash.Hash(settings.Seed, x, y, z, 6351) % 11);
                        if (score >= best) continue;
                        for (int dx = -radius; dx <= radius; dx += radius)
                        for (int dz = -radius; dz <= radius; dz += radius)
                            score += 2 * Math.Abs(y - sites.SurfaceY(x + dx, z + dz));
                        if (score >= best) continue;
                        var candidate = new BlockPosition(x, y + 1, z);
                        if (pilot != null && name == WorldSites.Market && !pilot.CanExcavateMarket(world, sites, candidate))
                            continue;
                        best = score;
                        feet = candidate;
                    }
                }
                if (best == int.MaxValue) return near;
                sites.Add(name, feet, radius);
                var stamp = new Stamp(world, feet);
                stamp.Ground(sites, radius, biomes, GradeLanding(world, name));
                foreach (var plan in SettlementBuilding.All)
                {
                    if (plan.Site != name) continue;
                    if (pilot != null && SettlementTemplatePilot.DesignFor(plan) is { } design)
                    {
                        pilot.Place(design, world, sites, name, feet);
                        continue;
                    }
                    plan.Register(sites, feet, radius, world);
                    if (plan.IsHouse) stamp.House(plan);
                    if (plan.Kind == SettlementBuilding.Structure.Inn) stamp.Inn();
                }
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
                    stamp.Post(-4, 2);
                    sites.Add(WorldSites.SurveyCellar, new BlockPosition(feet.X + 2, feet.Y - 8, feet.Z + 1), 3, true);
                }
                else if (name == WorldSites.Shelter)
                {
                    if (pilot == null)
                    {
                        stamp.Awning(0, 2, B.WorkPlank);
                        stamp.Put(2, 0, 2, B.BuildTable);
                    }
                }
                else if (name == WorldSites.Reedwater)
                {
                    stamp.Landing();
                    stamp.Post(-2, -2);
                    for (int x = -8; x <= -4; x++)
                        stamp.Put(x, 0, 2, x % 2 == 0 ? B.WildflowerCluster : B.BranchwoodLog);
                }
                else if (name == WorldSites.Village)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (side == -1) stamp.Post(-2, -2);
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
                    stamp.Post(2, 5);
                    stamp.Awning(-7, 0, B.DarkSlate);
                    stamp.Awning(7, 0, B.FiredBrickBlock);
                    stamp.Basin(11, -6, 4, 4, true);
                }
                return feet;
            }

            // A harbour town wants open water a short walk from its square.
            bool NearWater(int x, int z)
            {
                for (int dx = -14; dx <= 14; dx += 7)
                for (int dz = -14; dz <= 14; dz += 7)
                {
                    if (Math.Abs(dx) != 14 && Math.Abs(dz) != 14) continue;
                    int sx = x + dx, sz = z + dz;
                    if (sx < 0 || sz < 0 || sx >= world.Bounds.Width || sz >= world.Bounds.Depth) continue;
                    if (sites.SurfaceY(sx, sz) < WorldConstants.SeaLevel) return true;
                }
                return false;
            }
        }

        static bool GradeLanding(VoxelWorld world, string site) =>
            site == WorldSites.Shelter && world.TerrainRevision is TerrainRevision.GradedSettlements or TerrainRevision.StructurePilot;

        internal static int FoundationY(int naturalSurfaceY, int padTopY) => Math.Min(naturalSurfaceY, padTopY - 2);

        // A bounded, deterministic surface search. Keep existing structures, the spawn
        // supply area and riverbeds intact. A plank footbridge carries a path over water.
        static BlockPosition[] Trail(VoxelWorld world, WorldSites sites, BlockPosition spawn,
            BlockPosition from, BlockPosition to, Dictionary<int, int> roads, int budget)
        {
            int width = world.Bounds.Width;
            int start = from.Z * width + from.X, finish = to.Z * width + to.X;
            var frontier = new SortedSet<(int score, int cell)> { (0, start) };
            var tree = new Dictionary<int, (int parent, int cost, int y, bool preserve)>
            {
                [start] = (start, 0, from.Y, true)
            };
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
                if (!tree[path[i]].preserve) roads[path[i]] = steps[i].Y;
            return steps;

            static int ClampStep(int y, int previous) => Math.Max(previous - 1, Math.Min(previous + 1, y));

            void Add(int x, int z, int parent)
            {
                if (x < 2 || z < 2 || x >= width - 2 || z >= world.Bounds.Depth - 2 ||
                    Math.Max(Math.Abs(x - spawn.X), Math.Abs(z - spawn.Z)) < 15) return;
                int p = x + width * z;
                var prev = tree[parent];
                if (tree.TryGetValue(p, out var old) && old.cost <= prev.cost + 10) return;
                int y = Math.Max(WorldConstants.SeaLevel, sites.SurfaceY(x, z) + 1);
                bool preserve = roads.TryGetValue(p, out var road);
                if (preserve) y = road;
                for (int i = 0; i < sites.Landmarks.Count; i++)
                {
                    var site = sites.Landmarks[i];
                    bool graded = GradeLanding(world, site.Id);
                    if (site.Underground || !site.Contains(x, z, graded ? 1 : 0)) continue;
                    if (site.Feet != from && site.Feet != to) return;
                    int dx = x - site.Feet.X, dz = z - site.Feet.Z;
                    // Reserve the level perimeter walk. The front doors serve
                    // the lamp walk and the opposite pair meets the town trail.
                    if (graded ? Math.Max(Math.Abs(dx), Math.Abs(dz)) <= site.Radius && (dx != 0 || dz < 0) :
                        site.Id == WorldSites.Kiln ? Math.Abs(dx) > 2 || dz < 0 :
                        dz != 0 && (site.Id == WorldSites.Market ? Math.Abs(dx) != 4 : dx != 0)) return;
                    y = site.Feet.Y;
                    preserve = true;
                }
                if (y + 3 >= world.Bounds.Height) return;
                int rise = Math.Abs(y - prev.y);
                if (rise > 1 && prev.preserve && preserve) return;
                int cost = prev.cost + 10 + rise * 3;
                if (!preserve && sites.SurfaceY(x, z) + 1 < WorldConstants.SeaLevel) cost += 5;
                if (!preserve && world.GetBlock(new BlockPosition(x, y, z)) != B.Air) cost += 6;
                if (tree.ContainsKey(p) && old.cost <= cost) return;
                int estimate = 10 * (Math.Abs(to.X - x) + Math.Abs(to.Z - z));
                if (old.cost > 0) frontier.Remove((old.cost + estimate, p));
                tree[p] = (parent, cost, y, preserve);
                frontier.Add((cost + estimate, p));
            }
        }

        static bool JoinGrades(WorldSites sites, BlockPosition[] extra, Dictionary<int, int> roads,
            Dictionary<int, int> added, int width)
        {
            // Propagate the minimum heights that still reach each fixed square
            // at one block per step. Restore the requested terrain heights above
            // that floor, then lower crests until the same bound holds downhill.
            var walks = new List<BlockPosition[]>(sites.Trails) { extra };
            var heights = new Dictionary<int, int>();
            // A stair spans its whole cell. Entering or leaving midway across
            // its side would demand a half-block step from the player. A bend
            // or branch can be a bottom landing, never the stair above one.
            var alongX = new HashSet<int>();
            var alongZ = new HashSet<int>();
            foreach (var walk in walks)
            for (int i = 0; i < walk.Length; i++)
            {
                var p = walk[i];
                heights[Key(p)] = Fixed(Key(p)) ? p.Y : 0;
                if (i == 0) continue;
                var axis = p.X == walk[i - 1].X ? alongZ : alongX;
                axis.Add(Key(p));
                axis.Add(Key(walk[i - 1]));
            }
            alongX.IntersectWith(alongZ);
            var landings = alongX;
            if (!Relax(1)) return false;
            var minimum = new Dictionary<int, int>(heights);
            foreach (var walk in walks)
            foreach (var p in walk)
            {
                int target = !Fixed(Key(p)) && sites.SurfaceY(p.X, p.Z) + 1 < WorldConstants.SeaLevel
                    ? WorldConstants.SeaLevel : p.Y;
                heights[Key(p)] = Math.Max(heights[Key(p)], target);
            }
            if (!Relax(-1)) return false;
            // Flatten isolated crests until each stair has exactly one low end.
            // Lowering a crest can expose a new one on the adjoining stretch.
            var downhill = new Dictionary<int, int>();
            bool lowered;
            do
            {
                lowered = false;
                downhill.Clear();
                foreach (var walk in walks)
                for (int i = 1; i < walk.Length; i++)
                {
                    int a = Key(walk[i - 1]), b = Key(walk[i]);
                    if (heights[a] == heights[b]) continue;
                    if (heights[a] < heights[b]) (a, b) = (b, a);
                    if (downhill.TryGetValue(a, out int prior) && prior != b)
                    {
                        if (heights[a] <= minimum[a]) return false;
                        heights[a]--;
                        lowered = true;
                    }
                    else downhill[a] = b;
                }
                if (lowered && !Relax(-1)) return false;
            } while (lowered);
            foreach (var walk in walks)
            for (int i = 0; i < walk.Length; i++)
            {
                var p = walk[i];
                int key = Key(p);
                if (Fixed(key)) continue;
                roads[key] = heights[key];
                walk[i] = new BlockPosition(p.X, heights[key], p.Z);
            }
            return true;

            int Key(BlockPosition p) => p.X + p.Z * width;
            bool Fixed(int key) => !roads.ContainsKey(key) && !added.ContainsKey(key);

            bool Relax(int direction)
            {
                bool changed;
                do
                {
                    changed = false;
                    foreach (var walk in walks)
                    for (int i = 1; i < walk.Length; i++)
                    {
                        int a = Key(walk[i - 1]), b = Key(walk[i]);
                        int rise = landings.Contains(heights[a] > heights[b] ? a : b) ? 0 : 1;
                        if (Math.Abs(heights[a] - heights[b]) <= rise) continue;
                        if (direction * (heights[a] - heights[b]) < 0) (a, b) = (b, a);
                        if (Fixed(b)) return false;
                        heights[b] = heights[a] - direction * rise;
                        changed = true;
                    }
                } while (changed);
                return true;
            }
        }

        static bool Fits(WorldSites sites, int x, int y, int z, int radius, int margin)
        {
            var all = sites.Landmarks;
            for (int i = 0; i < all.Count; i++)
            {
                var site = all[i];
                if (site.Underground) continue;
                // Settlements have two graded rims to protect. Older ruins
                // only need space for the new site's two-block rim.
                int spacing = site.IsSettlement ? Math.Max(4, margin) : margin;
                if (site.Contains(x, z, radius + spacing)) return false;
                if (!site.IsSettlement) continue;
                // Count only the gap between level squares. The road must
                // have enough steps to climb from one plateau to the next.
                int reach = radius + site.Radius;
                int run = Math.Max(0, Math.Abs(site.Feet.X - x) - reach) +
                    Math.Max(0, Math.Abs(site.Feet.Z - z) - reach);
                if (run < Math.Abs(site.Feet.Y - y)) return false;
            }
            return true;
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

            public void Ground(WorldSites sites, int radius, TerrainBiome[] biomes, bool levelLanding)
            {
                for (int x = -radius - 2; x <= radius + 2; x++)
                for (int z = -radius - 2; z <= radius + 2; z++)
                {
                    int natural = sites.SurfaceY(origin.X + x, origin.Z + z) - origin.Y;
                    int rim = Math.Max(0, Math.Max(Math.Abs(x), Math.Abs(z)) - radius - (levelLanding ? 1 : 0));
                    int top = Math.Max(-1 - rim, Math.Min(-1 + rim, natural));
                    if (rim > 0 && natural == top) continue;
                    for (int y = FoundationY(natural, top); y < top; y++) Put(x, y, z, B.CutstoneBlock);
                    // Preserve the sea above a graded, submerged bank. Clearing
                    // from top + 1 carved a dry moat around the outer ring.
                    int clearFrom = top + 1;
                    bool submerged = false;
                    if (origin.Y + clearFrom < WorldConstants.SeaLevel)
                    {
                        var sea = new BlockPosition(origin.X + x, WorldConstants.SeaLevel - 1, origin.Z + z);
                        var water = world.GetBlock(sea);
                        submerged = water == B.Freshwater || water == B.Brine;
                        if (submerged)
                        {
                            while (origin.Y + clearFrom < WorldConstants.SeaLevel)
                                Put(x, clearFrom++, z, water);
                        }
                    }
                    for (int y = clearFrom; y < world.Bounds.Height - origin.Y; y++) Put(x, y, z, B.Air);
                    bool path = Math.Abs(x) <= 1 || Math.Abs(z) <= 1;
                    if (!path || submerged) Put(x, top, z, submerged ? B.ShingleGravel : B.MeadowTurf);
                    else
                    {
                        var p = new BlockPosition(origin.X + x, origin.Y + top, origin.Z + z);
                        var biome = biomes[p.X + p.Z * world.Bounds.Width];
                        var ground = SurvivalTerrainPreset.SurfaceBlock(world.Seed, biome, p.X, p.Z);
                        world.SetBlock(p, BlockState.CanSurface(ground) ? ground : B.SnowcapTurf,
                            false, BlockState.PathState(PathSurface.Stone));
                    }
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
                // The bottom landing occupies the back wall. Leave a level
                // turn into the room instead of forcing a step off the side.
                for (int y = -8; y <= -6; y++)
                {
                    Put(3, y, -2, B.Air);
                    Put(3, y, -3, B.CutstoneBlock);
                    Put(4, y, -3, B.CutstoneBlock);
                }
                SettlementBuilding.Flight(world, origin + new BlockPosition(4, -8, -2), 8, B.CutstoneStairs, false);
            }

            public void Post(int x, int z)
            {
                Put(x, 0, z, B.CutstoneBlock);
                Put(x, 1, z, B.BranchwoodLog);
                Put(x, 2, z, B.Lantern);
            }

            public void Awning(int x, int z, BlockId roof)
            {
                for (int i = -2; i <= 2; i++)
                {
                    for (int j = -1; j <= 1; j++) Put(x + i, 3, z + j, roof);
                    if (Math.Abs(i) != 2) continue;
                    for (int h = 0; h < 3; h++) Put(x + i, h, z + 1, B.BranchwoodLog);
                }
                Put(x, 2, z + 1, B.Lantern);
            }

            public void Inn()
            {
                // Leave the two north/south market walks at x = ±4 open.
                for (int x = -3; x <= 3; x++)
                for (int z = 8; z <= 14; z++)
                {
                    Put(x, -1, z, B.WorkPlank);
                    int ridge = 4 + (3 - Math.Abs(x)) / 2;
                    Put(x, ridge, z, B.DarkSlate);
                    if (Math.Abs(x) != 3 && z != 8 && z != 14) continue;
                    for (int h = 0; h < ridge; h++)
                    {
                        if (z == 8 && x == 0 && h < 3) continue;
                        bool post = Math.Abs(x) == 3 && (z == 8 || z == 14);
                        bool glass = h == 1 && (Math.Abs(x) == 2 || z == 11) || z == 8 && x == 0 && h == 3;
                        Put(x, h, z, post ? h == 0 ? B.CutstoneBlock : B.SmoothBranchwood : glass ? B.ClearpaneGlass : h == 0 ? B.FiredBrickBlock : B.WorkPlank);
                    }
                }
                Put(-2, 0, 12, B.PrepBoard);
                Put(WorldSites.InnBedX, 0, WorldSites.InnBedZ, B.Bedroll);
                Put(2, 0, 10, B.WorkPlank);
                Put(-2, 0, 10, B.WorkPlank);
                Put(0, 3, 11, B.Lantern);
            }

            public void Landing()
            {
                Basin(4, 5, 6, 5, false);
                for (int x = 4; x <= 8; x++)
                {
                    Put(x, -1, 4, B.WorkPlank);
                    Put(x, 3, 4, B.WorkPlank);
                }
                Put(3, 0, 4, B.CutstoneBlock);
                Put(9, 0, 4, B.CutstoneBlock);
                for (int h = 1; h <= 3; h++)
                {
                    Put(3, h, 4, B.BranchwoodLog);
                    Put(9, h, 4, B.BranchwoodLog);
                }
            }

            public void Basin(int startX, int startZ, int width, int length, bool brine)
            {
                for (int i = -1; i <= width; i++)
                for (int j = -1; j <= length; j++)
                {
                    int x = startX + i, z = startZ + j;
                    if (i < 0 || j < 0 || i == width || j == length)
                    {
                        for (int h = -5; h <= -2; h++) Put(x, h, z, B.CutstoneBlock);
                        continue;
                    }
                    int depth = brine ? i == 0 ? 1 : i + 1 : j == 0 ? 1 : 2;
                    BlockId bed = brine ? j == 0 ? B.ShingleGravel : B.PaleSand :
                        i == 0 ? B.ShingleGravel : i == 5 ? B.WhiteLimestone : B.RiverSilt;
                    if (brine && i == 2 && j == 1) bed = B.WhiteLimestone;
                    if (brine && i == 1 && j == 1) bed = B.Claybed;
                    if (!brine && j == 4 && i == 4) bed = B.DarkSlate;
                    if (!brine && j == 3 && i == 4) bed = B.Graystone;
                    Put(x, -1 - depth, z, bed);
                    for (int h = -depth; h < 0; h++) Put(x, h, z, brine ? B.Brine : B.Freshwater);
                }
            }

            public void House(SettlementBuilding plan)
            {
                int x = plan.HouseX, z = plan.HouseZ;
                int door = plan.HouseDoorOffset;
                BlockId wall = plan.Wall;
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
                Put(x, 3, z, B.Lantern);
                Put(x - 1, 0, z, plan.OriginalStation);
                Put(x + 1, 0, z - door / 2, B.WorkPlank);
            }
        }
    }
}
