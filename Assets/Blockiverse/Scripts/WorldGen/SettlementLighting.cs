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

        public BlockPosition KeeperPostFor(Site town) =>
            town.Id == Shelter && SettlementFurnishings.CampLamp.Locate(this, out var lamp)
                ? lamp : KeeperPost(town);

        // One source of truth for both placement exclusion and quest markers.
        public static BlockPosition LightMarker(BlockPosition center, string siteId, int index) => center + (siteId switch
        {
            Inn => new BlockPosition(index == 0 ? -2 : 2, 0, index == 2 ? 8 : 0),
            Dock => new BlockPosition(0, 0, 3 * (index - 1)),
            Village => new BlockPosition(5 * (index - 1), 0, 3),
            Kiln => new BlockPosition(-4 + index * 4, 0, 4),
            _ => new BlockPosition(-4 + index * 4, 0, -3)
        });

        public BlockPosition LightMarkerFor(BlockPosition center, string siteId, int index)
        {
            string template = siteId == Shelter ? SettlementTemplatePilot.Lodge :
                siteId == Inn ? SettlementTemplatePilot.Inn : null;
            if (template != null && index is >= 0 and < 3 && TryTemplate(template, out var placement))
            {
                string prefix = siteId == Inn ? "quest.window.0" : "quest.light.0";
                if (placement.TryMarker(prefix + (index + 1), out var marker)) return marker.Position;
            }
            return LightMarker(center, siteId, index);
        }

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
            // One grid covers all districts, both shoulders and every road junction.
            var lights = new Dictionary<(int, int), List<(BlockPosition at, LightSourceDefinition source)>>();
            var required = new HashSet<BlockPosition>();
            var added = new List<(BlockPosition at, BlockId water)>();
            const int bucket = 24;
            void Register(BlockPosition at, LightSourceDefinition light)
            {
                var key = (at.X / bucket, at.Z / bucket);
                if (!lights.TryGetValue(key, out var group)) lights.Add(key, group = new());
                group.Add((at, light));
            }
            var reserved = new HashSet<(int, int)>();
            ReserveTemplateColumns(reserved);
            var shade = ShadedBeds.Collect(this, world, reserved);
            foreach (var id in new[] { Shelter, Inn, Dock, Village, Kiln })
                if (TryFind(id, out var center))
                    for (int i = 0; i < 3; i++)
                    {
                        var m = LightMarkerFor(center, id, i);
                        reserved.Add((m.X, m.Z));
                    }

            foreach (var site in Towns)
            {
                var p = KeeperPostFor(site);
                // The four compact civic frames fit on the old reserved foundation.
                // The camp uses a wall arch, keeping its entrance clear.
                if (site.Id != Shelter)
                {
                    int style = site.Id switch { Village => 2, Kiln => 4, Reedwater => 6, _ => 0 };
                    world.SetBlock(p + new BlockPosition(0, -1, 0), B.LanternPost, true, LightSources.Generated | style);
                }
                world.SetBlock(p, B.LumenLamp, true, LightSources.Generated);
                Register(p, LightSources.Lumen);
            }
            // Cooking fires can burn out. Keep entrances and roads safe using
            // the maintained lanterns alone, even with every hearth cold.
            int initial = LightSources.Generated | LanternFuel.FullState(world.Difficulty);
            var lamps = world.Lanterns();
            while (lamps.MoveNext())
            {
                world.SetBlockState(lamps.Current, initial);
                Register(lamps.Current, LightSources.Lantern);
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
                required.Add(a);
                if (Covered(a)) continue;
                // Prefer the lintel or canopy to a lamp in the foot traffic.
                Mount(a);
                if (!Covered(a)) SupplyNearby(a);
            }

            foreach (var road in trails)
            for (int i = 0; i < road.Length; i++)
            {
                var p = road[i];
                if (ServiceTown(p) == null || !required.Add(p) || Covered(p)) continue;
                // On a straight, level road, center the next pool of light half
                // a spacing ahead. Shorten on bends, rises and obstructed shores.
                var source = LightSources.Lantern;
                int lead = (source.MinSpacing + source.MaxSpacing) / 4;
                for (int step = Math.Min(road.Length - 1, i + lead); step >= i; step--)
                    if (Supply(p, road[step], source.MinSpacing)) break;
                if (!Covered(p)) SupplyNearby(p);
            }

            // A graded street or steep cutting may have no exposed natural
            // soil beside it. Test the final, furnished geometry again.
            foreach (var road in trails)
            foreach (var p in road)
                if (ServiceTown(p) != null && !Covered(p) && !SupplyNearby(p)) Mount(p);

            // Walk the proposals in reverse so a later intersecting road cannot
            // leave two unnecessary fixtures. Keep the original bank material.
            for (int i = added.Count - 1; i >= 0; --i)
            {
                var (at, water) = added[i];
                bool needed = false;
                foreach (var cell in required)
                    if (Reaches(cell, at, LightSources.Lantern) && !Covered(cell, at))
                    {
                        needed = true;
                        break;
                    }
                if (needed) continue;
                var group = lights[(at.X / bucket, at.Z / bucket)];
                group.RemoveAll(light => light.at == at);
                world.SetBlock(at, B.Air);
                var post = at + new BlockPosition(0, -1, 0);
                if (world.GetBlock(post) != B.LanternPost) continue;
                world.SetBlock(post, B.Air);
                if (water != B.Air) world.SetBlock(post + new BlockPosition(0, -1, 0), water);
            }

            bool CrowdsRestPlace(BlockPosition at)
            {
                for (int depth = 1; depth <= 2; ++depth)
                {
                    var below = at + new BlockPosition(0, -depth, 0);
                    if (!world.Contains(below)) break;
                    var block = world.GetBlock(below);
                    if (Furniture.IsSeat(block) || Furniture.IsBed(block)) return true;
                }
                return false;
            }

            void Mount(BlockPosition p)
            {
                for (int radius = 0; radius <= ServiceShoulder; radius++)
                for (int x = -radius; x <= radius; x++)
                for (int z = -radius; z <= radius; z++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(z)) != radius) continue;
                    var at = p + new BlockPosition(x, 2, z);
                    if (TemplateReserves(at.X, at.Z) || CrowdsRestPlace(at) ||
                        overhead.TryGetValue((at.X, at.Z), out int minimum) && at.Y < minimum) continue;
                    if (!world.Contains(at) || world.GetBlock(at) != B.Air || ServiceTown(at) == null ||
                        !Reaches(p, at, LightSources.Lantern) || !PreservesShade(at, LightSources.Lantern)) continue;
                    if (!Anchor(at + new BlockPosition(0, 1, 0)) && !Anchor(at + new BlockPosition(1, 0, 0)) &&
                        !Anchor(at + new BlockPosition(-1, 0, 0)) && !Anchor(at + new BlockPosition(0, 0, 1)) &&
                        !Anchor(at + new BlockPosition(0, 0, -1))) continue;
                    world.SetBlock(at, B.Lantern, true, initial);
                    Register(at, LightSources.Lantern);
                    added.Add((at, B.Air));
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

            bool Covered(BlockPosition cell, BlockPosition except = default, int clearance = 0)
            {
                for (int x = cell.X / bucket - 1; x <= cell.X / bucket + 1; x++)
                for (int z = cell.Z / bucket - 1; z <= cell.Z / bucket + 1; z++)
                {
                    if (!lights.TryGetValue((x, z), out var group)) continue;
                    foreach (var lamp in group)
                        if (lamp.at != except && (clearance > 0
                            ? DistanceXZ(cell, lamp.at) < clearance * clearance
                            : Reaches(cell, lamp.at, lamp.source))) return true;
                }
                return false;
            }

            bool SupplyNearby(BlockPosition target)
            {
                // At a closed threshold or at the end of a service district,
                // the usable shoulder can be behind the current sample.
                for (int spacing = LightSources.Lantern.MinSpacing; spacing >= 0; spacing -= 2)
                for (int radius = 5; radius >= 0; radius--)
                for (int dx = -radius; dx <= radius; dx++)
                for (int dz = -radius; dz <= radius; dz++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != radius) continue;
                    var center = target + new BlockPosition(dx, 0, dz);
                    if (OnTrail(center.X, center.Z) && Supply(target, center, spacing)) return true;
                }
                return false;
            }

            bool Supply(BlockPosition target, BlockPosition center, int spacing)
            {
                // Adjacent means one cardinal step from an actual road cell,
                // regardless of the width of the lane or surface beneath it.
                for (int distance = 1; distance <= ServiceShoulder; distance++)
                for (int side = 0; side < 4; side++)
                {
                    var offset = BlockState.StairDirection(side * 2);
                    int x = center.X + offset.X * distance, z = center.Z + offset.Z * distance;
                    if (!OnTrail(x - offset.X, z - offset.Z) || OnTrail(x, z) || reserved.Contains((x, z))) continue;
                    for (int i = 0; i < 5; i++)
                    {
                        var post = new BlockPosition(x, center.Y + (i % 2 == 1 ? (i + 1) / 2 : -i / 2), z);
                        var floor = post + new BlockPosition(0, -1, 0);
                        var at = post + new BlockPosition(0, 1, 0);
                        if (!world.Contains(floor) || !world.Contains(at) || world.GetBlock(post) != B.Air ||
                            world.GetBlock(at) != B.Air || ServiceTown(at) == null ||
                            spacing > 0 && Covered(at, clearance: spacing)) continue;
                        var ground = world.GetBlock(floor);
                        bool wet = ground == B.Brine || ground == B.Freshwater;
                        if (!wet && ground != B.WorkPlank && !BlockState.CanSurface(ground) &&
                            ground != B.Claybed && ground != B.RiverSilt) continue;
                        if (!wet && BlockState.Surface(world.GetBlockState(floor)) != PathSurface.None ||
                            !Reaches(target, at, LightSources.Lantern) || !PreservesShade(at, LightSources.Lantern)) continue;
                        if (wet) world.SetBlock(floor, B.WorkPlank);
                        world.SetBlock(post, B.LanternPost, true, ((side + 2) % 4) * 2);
                        world.SetBlock(at, B.Lantern, true, initial);
                        Register(at, LightSources.Lantern);
                        added.Add((at, wet ? ground : B.Air));
                        reserved.Add((at.X, at.Z));
                        return true;
                    }
                }
                return false;
            }
        }
    }
}
