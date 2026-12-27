using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;
using static Blockiverse.Survival.GardenCatalog;
using B = Blockiverse.Voxel.BlockRegistry;
using K = Blockiverse.Npc.NpcKind;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        bool Morning => phase >= .05f && phase <= .23f;
        bool Twilight => phase is >= .02f and <= .115f or >= .465f and <= .61f;
        bool Dusk => phase >= .45f && phase <= .64f;
        TerrainBiome Biome(BlockPosition p) => (TerrainBiome)biomes.BiomeIndexAt(p.X, p.Z);

        public const int WildlifeBaseCap = 12, WildlifePerExtraPlayer = 6, WildlifeMaxCap = 30;

        // The world-wide cap on roaming wild animals. One player keeps the original
        // 12; each further connected player adds 6, so a second player's bubble is
        // not starved by the first. It stops at 30 (four players): 20 residents,
        // the pasture pair, 8 hostiles and 8 pets still leave headroom under the
        // 64-actor limit, which SpawnWildlife also enforces separately.
        public static int WildlifeCap(int connectedPlayers) =>
            Math.Min(WildlifeMaxCap, WildlifeBaseCap + WildlifePerExtraPlayer * Math.Max(0, connectedPlayers - 1));

        // The pasture pair and animals someone is feeding stay active far from
        // every player, so they never count against the roaming cap.
        public static bool CountsTowardWildlifeCap(NpcActor a) =>
            a.kind.Animal() && !a.Tamed && !a.pasture && a.feeds == 0;

        // Reserve headroom for the first hostile and for pending births. Select
        // one habitat per opportunity, with a cap per family in a busy area.
        void SpawnWildlife(NpcPlayer player)
        {
            int count = 0, near = 0, ground = 0, water = 0, sky = 0;
            foreach (var a in actors)
            {
                if (!a.kind.Animal() || a.Tamed) continue;
                if (CountsTowardWildlifeCap(a)) count++;
                // The local caps still see every untamed animal near this player.
                if (Distance2(a.Feet, player.Feet) >= NpcCatalog.ViewRadius * NpcCatalog.ViewRadius) continue;
                near++;
                if (a.kind.Motion() is NpcMotion.Walk or NpcMotion.Shorebird) ground++;
                else if (a.kind.Motion() == NpcMotion.Fly) sky++;
                else water++;
            }
            int room = Math.Min(Math.Min(WildlifeCap(players.Count) - count, 6 - near), NpcCatalog.MaxActors - actors.Count -
                (CountPets(true) - CountPets(false)) - 2);
            if (room <= 0) return;
            int first = (int)(now / 40 % 3);
            for (int pass = 0; pass < 3; pass++)
            {
                switch ((first + pass) % 3)
                {
                    case 0: if (water < 3 && SpawnSchool(player, Math.Min(3 - water, room))) return; break;
                    case 1: if (sky < 2 && SpawnFlock(player, Math.Min(2 - sky, room))) return; break;
                    default: if (ground < 3 && SpawnForager(player, Math.Min(3 - ground, room))) return; break;
                }
            }
        }

        bool UnseenSpawn(BlockPosition at, NpcPlayer player, int minimum = 10)
        {
            if (!world.Contains(at) || occupied.Contains(at) || Distance2(at, player.Feet) > SpawnRadiusSquared ||
                NearAny(at, minimum)) return false;
            return OutsideEveryView(at);
        }

        bool OutsideEveryView(BlockPosition at)
        {
            for (int n = 0; n < players.Count; n++)
            {
                var p = players[n];
                // Head yaw is all that a remote observer publishes. Reserve the
                // entire forward hemisphere, with room for a head turn between
                // snapshots. Never assume that distant sky is hidden by terrain.
                int dx = at.X - p.Feet.X, dz = at.Z - p.Feet.Z;
                float dot = dx * p.ForwardX + dz * p.ForwardZ;
                if (Distance2(at, p.Feet) <= NpcCatalog.UnseenRadius * NpcCatalog.UnseenRadius &&
                    (dot >= 0 || dot * dot < .09f * (dx * dx + dz * dz)))
                    return false;
            }
            return true;
        }

        bool GroupAt(K kind, BlockPosition at, NpcPlayer player, int size)
        {
            var motion = kind.Motion();
            int distance = motion == NpcMotion.Fly ? 16 : 11;
            if (!UnseenSpawn(at, player, distance) || !nav.Passable(at, motion)) return false;
            // Leave space between foraging patches, even on the edge of
            // adjacent players' bubbles. Test once for the whole family.
            foreach (var a in actors)
            {
                if (!a.kind.Animal() || a.Tamed) continue;
                int spacing = a.kind == kind ? 30 : a.kind.Motion() == motion ? 12 : 6;
                if (Distance2(a.Home, at) < spacing * spacing || Distance2(a.Feet, at) < spacing * spacing)
                    return false;
            }
            if (motion is not (NpcMotion.Walk or NpcMotion.Shorebird) &&
                nav.Volume(at, motion, Math.Max(5, size * 3)) < Math.Max(5, size * 3)) return false;
            int turn = (int)(Roll(1820, at.X) % 4);
            // Frostpads arrive together. Find the second footprint before creating the first.
            if (kind == K.Frostpad)
            {
                if (size < 2 || actors.Count + 2 > NpcCatalog.MaxActors) return false;
                for (int i = 0; i < 4; i++)
                {
                    if (!nav.Neighbor(at, (i + turn) % 4, motion, out var mate) ||
                        !UnseenSpawn(mate, player, distance)) continue;
                    return Add(kind, at, 0) != null && Add(kind, mate, 0) != null;
                }
                return false;
            }
            if (Add(kind, at, 0) == null) return false;
            for (int i = 0; i < 4 && size > 1; i++)
            {
                if (!nav.Neighbor(at, (i + turn) % 4, motion, out var other) ||
                    !UnseenSpawn(other, player, distance) || Add(kind, other, 0) == null) continue;
                size--;
            }
            return true;
        }

        bool SpawnSchool(NpcPlayer player, int room)
        {
            int start = (int)(Roll(1821, player.Feet.X) % Math.Max(1, beds.Count));
            for (int pass = 0; pass < 2; pass++)
            {
                int n = 0;
                foreach (var bed in beds.Values)
                {
                    if (pass == 1 && n >= start) break;
                    if (n++ < start && pass == 0) continue;
                    if (!bed.wild || Distance2(player.Feet, bed.Floor) > 33 * 33 || !Get(bed.kind).Aquatic) continue;
                    var p = Up(bed.Floor);
                    K kind;
                    int size = 1;
                    switch (bed.kind)
                    {
                        case GardenKind.TideKelp:
                        case GardenKind.CrownBladderweed:
                            kind = K.KelpbackRay;
                            p = Up(p);
                            break;
                        case GardenKind.GlassleafEelgrass:
                        case GardenKind.BrineLace:
                        case GardenKind.SaltButtons:
                            kind = K.SaltfanShrimp;
                            size = 2;
                            break;
                        case GardenKind.SiltFan:
                        case GardenKind.ButtonLily:
                            kind = K.SiltbackTerrapin;
                            break;
                        case GardenKind.Pearlwort:
                        case GardenKind.Inkroot:
                        case GardenKind.CaveNeedle:
                            if (LightAt(p) > 8) continue;
                            kind = K.Duskfin;
                            break;
                        case GardenKind.Pebblewort:
                        case GardenKind.AnchorCress:
                            if (WorldConstants.IsNight(phase)) continue;
                            kind = K.GlassMinnow;
                            size = 3;
                            break;
                        case GardenKind.BrookRibbon:
                            if (LightAt(p) < 5) continue;
                            kind = K.Ribbonfin;
                            size = 3;
                            break;
                        default: continue;
                    }
                    if (GroupAt(kind, p, player, Math.Min(room, size))) return true;
                }
            }
            return false;
        }

        bool SpawnFlock(NpcPlayer player, int room)
        {
            if (Storm) return false;
            if (Dusk)
            {
                for (int index = 0; index < sites.Landmarks.Count; index++)
                {
                    var site = sites.Landmarks[index];
                    if (site.Underground || Distance2(site.Feet, player.Feet) > 38 * 38) continue;
                    if (GroupAt(K.LanternSwift, Offset(site.Feet, 2, 6, 0), player, Math.Min(2, room))) return true;
                }
                // Sample a few cave entrances without scanning the whole world.
                int count = sites.CaveFloors.Count;
                int start = (int)(Roll(1860, player.Feet.X) % Math.Max(1, count));
                for (int i = 0; i < Math.Min(count, 12); i++)
                {
                    var mouth = Up(sites.CaveFloors[(start + i) % count]);
                    if (!world.Contains(mouth) || Distance2(player.Feet, mouth) > 32 * 32 ||
                        LightAt(mouth) is < 2 or > 8) continue;
                    if (GroupAt(K.QuartzwingMoth, mouth, player, 1)) return true;
                }
            }
            for (int index = 0; index < sites.Pools.Count; index++)
            {
                var pool = sites.Pools[index];
                if (Distance2(pool, player.Feet) > 38 * 38 || At(world, Up(pool, -1)) != B.Freshwater) continue;
                if (Dusk && GroupAt(K.QuartzwingMoth, Offset(pool, -1, 1, -3), player, 1)) return true;
                if (WorldConstants.IsDay(phase) && GroupAt(K.Reedwing, Offset(pool, 2, 0, 2), player, 1)) return true;
            }
            if (!WorldConstants.IsDay(phase)) return false;
            for (int i = 0; i < 10; i++)
            {
                int x = player.Feet.X - 24 + (int)(Roll(1861, i) % 49);
                int z = player.Feet.Z - 24 + (int)(Roll(1862, i) % 49);
                if (x < 1 || z < 1 || x >= world.Bounds.Width - 1 || z >= world.Bounds.Depth - 1) continue;
                var perch = new BlockPosition(x, sites.SurfaceY(x, z) + 5, z);
                if (!world.Contains(perch) || sites.InSettlement(perch, 2)) continue;
                var biome = Biome(perch);
                if (biome == TerrainBiome.Highlands && Morning && !Wet && GroupAt(K.Windcrest, perch, player, 1)) return true;
                if (biome == TerrainBiome.Tundra && GroupAt(K.Snowkite, perch, player, 1)) return true;
            }
            return false;
        }

        bool SpawnForager(NpcPlayer player, int room)
        {
            if (Wet || Dusk)
            {
                for (int index = 0; index < sites.Pools.Count; index++)
                {
                    var pool = sites.Pools[index];
                    // The middle of the limestone outcrop is also the wild
                    // Deeplamp Cap bed. Never put a resting snail inside a crop.
                    for (int i = 0; i < 4; i++)
                    {
                        var cell = Offset(pool, i % 2 - 1, 0, -5 - i / 2);
                        var floor = Up(cell, -1);
                        if (Distance2(cell, player.Feet) > SpawnRadiusSquared ||
                            At(world, floor) != B.WhiteLimestone || HasBed(floor) ||
                            At(world, cell) != B.Air || LightAt(cell) > 8) continue;
                        if (GroupAt(K.GloamSnail, cell, player, 1)) return true;
                    }
                }
            }
            if (!WorldConstants.IsDay(phase) && !Twilight) return false;
            for (int i = 0; i < 18; i++)
            {
                int x = player.Feet.X - 24 + (int)(Roll(821, i) % 49);
                int z = player.Feet.Z - 24 + (int)(Roll(822, i) % 49);
                if (x < 1 || z < 1 || x >= world.Bounds.Width - 1 || z >= world.Bounds.Depth - 1) continue;
                var p = new BlockPosition(x, sites.SurfaceY(x, z) + 1, z);
                if (sites.InSettlement(p) || !nav.Walkable(p) || !UnseenSpawn(p, player)) continue;
                var biome = Biome(p);
                bool alternate = Roll(825, i) % 2 == 0;
                K kind = nav.Shore(p, B.Freshwater) ? K.Sailbill : biome switch
                {
                    TerrainBiome.Drybrush or TerrainBiome.Pinewild when Morning && alternate => K.Brambleback,
                    TerrainBiome.Drybrush or TerrainBiome.Dunes => Twilight ? K.Sunpelt : K.Siftfoot,
                    TerrainBiome.Highlands when alternate => K.IroncrestIbex,
                    TerrainBiome.Tundra when alternate => K.Frostpad,
                    TerrainBiome.Tundra or TerrainBiome.Highlands => K.Chimehorn,
                    TerrainBiome.Wetland => K.Sailbill,
                    _ => Morning && alternate ? K.MossbackHare : K.Tuftback
                };
                if (kind == K.Frostpad && room < 2) continue;
                int size = kind is K.Frostpad or K.Chimehorn or K.Tuftback ? 2 : 1;
                if (GroupAt(kind, p, player, Math.Min(size, room))) return true;
            }
            return false;
        }
    }
}
