using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.WorldGen
{
    public sealed partial class WorldSites
    {
        public const int ServiceMargin = 8, ServiceTrailLength = 32, ServiceShoulder = 3;
        public const int SafeIllumination = 6;
        readonly List<BlockPosition> stakeFloors = new();
        public IReadOnlyList<BlockPosition> StakeFloors => stakeFloors;
        Dictionary<(int x, int z), Site> shoulders;

        public static BlockPosition KeeperPost(Site town) => town.Id switch
        {
            Shelter => SettlementFurnishings.CampLamp.At(town.Feet),
            Market => SettlementFurnishings.Checkpoint.At(town.Feet),
            Kiln => town.Feet + new BlockPosition(-4, 2, 2),
            // Keep the stronger town beacon on the far side of the
            // square from the pier's shade-loving nursery.
            _ => town.Feet + new BlockPosition(-2, 2, -2)
        };

        // One source of truth for both placement exclusion and quest markers.
        public static BlockPosition LightMarker(BlockPosition center, string siteId, int index) => center + (siteId switch
        {
            Inn => new BlockPosition(index == 0 ? -2 : 2, 0, index == 2 ? 8 : 0),
            Dock => new BlockPosition(0, 0, 3 * (index - 1)),
            Village => new BlockPosition(5 * (index - 1), 0, 3),
            Kiln => new BlockPosition(-4 + index * 4, 0, 4),
            _ => new BlockPosition(-4 + index * 4, 0, -3)
        });

        static int DistanceXZ(BlockPosition a, BlockPosition b) =>
            (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z);

        // Index once, including after loading a save. Trace actual road steps
        // beyond the boundary, so a hairpin cannot extend the service radius.
        void IndexShoulders()
        {
            shoulders = new Dictionary<(int, int), Site>();
            foreach (var town in Towns)
            foreach (var road in trails)
            for (int i = 0; i < road.Length; i++)
            {
                if (!town.Contains(road[i].X, road[i].Z)) continue;
                for (int sign = -1; sign <= 1; sign += 2)
                for (int d = 1; d <= ServiceTrailLength; d++)
                {
                    int step = i + sign * d;
                    if ((uint)step >= (uint)road.Length) break;
                    var at = road[step];
                    if (town.Contains(at.X, at.Z)) break;
                    for (int dx = -ServiceShoulder; dx <= ServiceShoulder; dx++)
                    for (int dz = -ServiceShoulder; dz <= ServiceShoulder; dz++)
                    {
                        if (dx * dx + dz * dz > ServiceShoulder * ServiceShoulder) continue;
                        var p = at + new BlockPosition(dx, 0, dz);
                        var key = (p.X, p.Z);
                        if (!shoulders.TryGetValue(key, out var other) ||
                            DistanceXZ(p, town.Feet) < DistanceXZ(p, other.Feet))
                            shoulders[key] = town;
                    }
                }
            }
        }

        // Overlapping districts have a single deterministic owner. The stable
        // landmark order breaks ties; no saved reservations or duplicate visits.
        public string ServiceTown(BlockPosition p)
        {
            if (shoulders == null) IndexShoulders();
            shoulders.TryGetValue((p.X, p.Z), out var owner);
            foreach (var town in landmarks)
            {
                if (!town.IsTown || !town.Contains(p.X, p.Z, ServiceMargin)) continue;
                if (owner.Id == null || DistanceXZ(p, town.Feet) < DistanceXZ(p, owner.Feet)) owner = town;
            }
            return owner.Id;
        }

        internal void PlaceLighting(VoxelWorld world)
        {
            var lights = new List<(BlockPosition at, LightSourceDefinition source)>();
            var reserved = new HashSet<(int, int)>();
            var shade = ShadedBeds.Collect(this, world, reserved);
            foreach (var id in new[] { Shelter, Inn, Dock, Village, Kiln })
                if (TryFind(id, out var center))
                    for (int i = 0; i < 3; i++)
                    {
                        var m = LightMarker(center, id, i);
                        reserved.Add((m.X, m.Z));
                    }

            foreach (var site in Towns)
            {
                var p = KeeperPost(site);
                // A purpose-built raised post, or the exterior mount at the lodge.
                world.SetBlock(p, B.LumenLamp, true, LightSources.Generated);
                lights.Add((p, LightSources.Lumen));
            }
            int initial = LightSources.Generated | LanternFuel.FullState(world.Difficulty);
            var lamps = world.Lanterns();
            while (lamps.MoveNext())
            {
                world.SetBlockState(lamps.Current, initial);
                lights.Add((lamps.Current, LightSources.Lantern));
            }

            // A staircase needs clearance above the high step even
            // at its low end. Reserve both travel directions at junctions.
            var overhead = new Dictionary<(int, int), int>();
            foreach (var road in trails)
            for (int i = 0; i < road.Length; i++)
            {
                var p = road[i];
                int top = p.Y;
                if (i > 0) top = Math.Max(top, road[i - 1].Y);
                if (i + 1 < road.Length) top = Math.Max(top, road[i + 1].Y);
                var key = (p.X, p.Z);
                overhead.TryGetValue(key, out int previous);
                overhead[key] = Math.Max(top + 2, previous);
            }

            // Doorways are evaluated separately, including those off the trunk.
            // Aim at the exterior approach even when the door itself is closed.
            var approaches = new List<BlockPosition>();
            foreach (var door in entrances)
            {
                approaches.Add(door);
                for (int side = -1; side <= 1; side += 2)
                {
                    // Both lanes of a double door need a clear turning space
                    // for passing residents and animals beyond the threshold.
                    reserved.Add((door.X, door.Z + 2 * side));
                    var a = door + new BlockPosition(0, 0, side);
                    // Preserve the extra block of headroom over a landing.
                    // Mount beside the door instead of in a rising travel lane.
                    overhead.TryGetValue((a.X, a.Z), out int previous);
                    overhead[(a.X, a.Z)] = Math.Max(previous, a.Y + 3);
                    if (world.Contains(a) && world.GetBlock(a) == B.Air) approaches.Add(a);
                }
            }
            foreach (var a in approaches) reserved.Add((a.X, a.Z));
            foreach (var a in approaches)
            {
                if (Covered(a)) continue;
                // Prefer the lintel or canopy to a lamp in the foot traffic.
                Mount(a);
                if (!Covered(a)) Supply(a, a);
            }

            foreach (var road in trails)
            for (int i = 0; i < road.Length; i++)
            {
                var p = road[i];
                if (ServiceTown(p) == null || Covered(p)) continue;
                // On a straight, level road, center the next pool of light half
                // a spacing ahead. Shorten on bends, rises and obstructed shores.
                bool overWater = world.GetBlock(p + new BlockPosition(0, -1, 0)) == B.WorkPlank;
                var source = overWater ? LightSources.Stake : LightSources.Lantern;
                int lead = (source.MinSpacing + source.MaxSpacing) / 4;
                for (int step = Math.Min(road.Length - 1, i + lead); step >= i; step--)
                    if (Supply(p, road[step])) break;
            }

            // A graded street or steep cutting may have no exposed natural
            // soil beside it. Test the final, furnished geometry again.
            foreach (var road in trails)
            foreach (var p in road)
                if (ServiceTown(p) != null && !Covered(p)) Mount(p);

            void Mount(BlockPosition p)
            {
                for (int radius = 0; radius <= ServiceShoulder; radius++)
                for (int x = -radius; x <= radius; x++)
                for (int z = -radius; z <= radius; z++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(z)) != radius) continue;
                    var at = p + new BlockPosition(x, 2, z);
                    if (overhead.TryGetValue((at.X, at.Z), out int minimum) && at.Y < minimum) continue;
                    if (!world.Contains(at) || world.GetBlock(at) != B.Air || ServiceTown(at) == null ||
                        !Reaches(p, at, LightSources.Lantern) || !PreservesShade(at, LightSources.Lantern)) continue;
                    if (!Anchor(at + new BlockPosition(0, 1, 0)) && !Anchor(at + new BlockPosition(1, 0, 0)) &&
                        !Anchor(at + new BlockPosition(-1, 0, 0)) && !Anchor(at + new BlockPosition(0, 0, 1)) &&
                        !Anchor(at + new BlockPosition(0, 0, -1))) continue;
                    world.SetBlock(at, B.Lantern, true, initial);
                    lights.Add((at, LightSources.Lantern));
                    return;
                }
            }

            bool Anchor(BlockPosition p)
            {
                if (!world.Contains(p)) return false;
                var id = world.GetBlock(p);
                var block = B.Default.Get(id);
                return block.IsSolid && block.HasGroundCollider && !block.DecaysWithoutSupport &&
                    !LightSources.IsFixture(id) && !Furniture.IsDoor(id) && !BlockState.IsStair(id);
            }

            bool PreservesShade(BlockPosition source, LightSourceDefinition light)
            {
                foreach (var (cell, max) in shade)
                {
                    int dy = source.Y - cell.Y;
                    int distance = DistanceXZ(cell, source) + dy * dy;
                    if (distance < light.Radius * light.Radius && light.Gameplay((float)Math.Sqrt(distance)) > max &&
                        LightSources.Clear(world, source, cell)) return false;
                }
                return true;
            }

            bool Reaches(BlockPosition cell, BlockPosition source, LightSourceDefinition light)
            {
                int dy = source.Y - cell.Y;
                float distance = (float)Math.Sqrt(DistanceXZ(cell, source) + dy * dy);
                return light.Gameplay(distance) >= SafeIllumination && LightSources.Clear(world, source, cell);
            }

            bool Covered(BlockPosition cell)
            {
                foreach (var lamp in lights)
                    if (Reaches(cell, lamp.at, lamp.source)) return true;
                return false;
            }

            bool Supply(BlockPosition target, BlockPosition center)
            {
                // Keep road lanes, door swings and the player's quest positions
                // clear. Dry lamps sit on solid ground. At crossings use a
                // waterproof stake on a timber mooring at deck height.
                for (int distance = 1; distance <= ServiceShoulder; distance++)
                for (int side = 0; side < 4; side++)
                {
                    int x = center.X + (side == 0 ? distance : side == 1 ? -distance : 0);
                    int z = center.Z + (side == 2 ? distance : side == 3 ? -distance : 0);
                    if (OnTrail(x, z) || reserved.Contains((x, z))) continue;
                    for (int i = 0; i < 3; i++)
                    {
                        var at = new BlockPosition(x, center.Y + (i == 0 ? 0 : i == 1 ? 1 : -1), z);
                        var floor = at + new BlockPosition(0, -1, 0);
                        if (!world.Contains(floor) || !world.Contains(at) ||
                            world.GetBlock(at) != B.Air || ServiceTown(at) == null) continue;
                        var ground = world.GetBlock(floor);
                        bool wet = ground == B.Brine || ground == B.Freshwater;
                        if (wet)
                        {
                            // A generated stake cannot count toward a player's light quest.
                            if (NearMarker(at) || !Reaches(target, at, LightSources.Stake) ||
                                !PreservesShade(at, LightSources.Stake)) continue;
                            world.SetBlock(floor, B.WorkPlank);
                            stakeFloors.Add(floor);
                            lights.Add((at, LightSources.Stake));
                        }
                        else
                        {
                            if (!BlockState.CanSurface(ground) || BlockState.Surface(world.GetBlockState(floor)) != PathSurface.None ||
                                !Reaches(target, at, LightSources.Lantern) || !PreservesShade(at, LightSources.Lantern)) continue;
                            world.SetBlock(at, B.Lantern, true, initial);
                            lights.Add((at, LightSources.Lantern));
                        }
                        reserved.Add((at.X, at.Z));
                        return true;
                    }
                }
                return false;
            }

            bool NearMarker(BlockPosition p)
            {
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                    if (reserved.Contains((p.X + dx, p.Z + dz))) return true;
                return false;
            }
        }
    }
}
