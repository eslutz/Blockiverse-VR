using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        void SpawnWildlife(NpcPlayer player)
        {
            if (WorldConstants.IsNight(phase)) return;
            int count = 0, near = 0;
            foreach (var a in actors)
            {
                if (!a.kind.Animal() || a.Tamed) continue;
                count++;
                if (Distance2(a.Feet, player.Feet) < 24 * 24) near++;
            }
            if (count >= 16 || near >= 6) return;
            for (int i = 0; i < 14; i++)
            {
                int x = player.Feet.X - 23 + (int)(Roll(821, i) % 47);
                int z = player.Feet.Z - 23 + (int)(Roll(822, i) % 47);
                if (x < 1 || z < 1 || x >= world.Bounds.Width - 1 || z >= world.Bounds.Depth - 1) continue;
                var p = new BlockPosition(x, sites.SurfaceY(x, z) + 1, z);
                if (Distance2(player.Feet, p) > 28 * 28 || NearAny(p, 11) || sites.InSettlement(p) || !nav.Walkable(p)) continue;
                var biome = (TerrainBiome)biomes.BiomeIndexAt(x, z);
                bool bank = false;
                for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                    if (world.GetBlock(Offset(p, dx, -1, dz)) == BlockRegistry.Freshwater) bank = true;
                var kind = bank ? NpcKind.Sailbill : biome switch
                {
                    TerrainBiome.Drybrush or TerrainBiome.Dunes => NpcKind.Siftfoot,
                    TerrainBiome.Tundra or TerrainBiome.Highlands => NpcKind.Chimehorn,
                    TerrainBiome.Wetland => NpcKind.Sailbill,
                    _ => NpcKind.Tuftback
                };
                if (Add(kind, p, 0) != null) break;
            }
        }

        void NewDay()
        {
            for (int i = actors.Count - 1; i >= 0; i--)
            {
                var a = actors[i];
                if (!a.kind.Domestic()) continue;
                if (a.young && day - a.birthDay >= 2) a.young = false;
                if (!a.Tamed && day - a.fedDay > 3) { a.owner = null; a.feeds = 0; }
                if (!a.Tamed || a.dueDay < 0 || day < a.dueDay || CountPets(false) >= NpcCatalog.MaxPets) continue;
                var child = Add(a.kind, a.Home, 4);
                if (child == null) continue;
                child.young = true;
                child.birthDay = day;
                child.feeds = 2;
                child.owner = a.owner;
                child.Home = a.Home;
                a.dueDay = -1;
                if (a.kind == NpcKind.Tuftback && profiles.TryGetValue(a.owner, out var p))
                    p.Mark(NpcQuest.Home);
            }
            foreach (var p in profiles.Values) ProfileChanged?.Invoke(p.key);
        }

        int CountPets(bool includePending)
        {
            int n = 0;
            foreach (var a in actors)
                if (a.Tamed) n += includePending && a.dueDay >= 0 ? 2 : 1;
            return n;
        }

        void Tend(NpcActor a, bool near)
        {
            if (now < a.nextMove) return;
            if (a.Tamed && a.following && FindPlayer(a.owner, out var owner))
            {
                if (Distance2(a.Feet, owner.Feet) > 4)
                {
                    Move(a, owner.Feet, NpcAction.Follow, 8);
                    return;
                }
            }
            if (!near || a.stay)
            {
                a.action = NpcAction.Rest;
                return;
            }
            foreach (var other in actors)
            {
                if (!other.kind.Hostile() || other.fleeing || Distance2(a.Feet, other.Feet) > 100) continue;
                if (a.kind == NpcKind.Chimehorn)
                {
                    a.facing = (byte)Facing(a.Feet, other.Feet);
                    a.action = NpcAction.Warn;
                    a.nextMove = now + 40;
                    return;
                }
                Move(a, Offset(a.Feet, 3 * Math.Sign(a.x - other.x), 0, 3 * Math.Sign(a.z - other.z)), NpcAction.Retreat, 8);
                return;
            }
            // Nocturnal danger takes precedence over bedding down. In
            // particular a Chimehorn is a useful lookout after sundown.
            if (WorldConstants.IsNight(phase))
            {
                a.action = NpcAction.Rest;
                return;
            }
            if (a.kind == NpcKind.Siftfoot && Minerals(a.Feet, out var seam))
            {
                a.action = NpcAction.Dig;
                a.facing = (byte)Facing(a.Feet, seam);
                a.nextMove = now + 60;
                return;
            }
            if (Distance2(a.Feet, a.Home) > 36 && !a.following)
            {
                Move(a, a.Home, NpcAction.Walk, 12);
                return;
            }
            uint roll = Roll(851, a.id);
            if (roll % 4 == 0 && Move(a, Offset(a.Feet, (int)(roll % 7) - 3, 0, (int)(roll / 7 % 7) - 3), NpcAction.Walk, 12)) return;
            a.action = NpcAction.Graze;
            a.nextMove = now + 24 + a.id % 20;
        }

        bool Minerals(BlockPosition p, out BlockPosition at)
        {
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            for (int y = -4; y <= 0; y++)
            {
                at = Offset(p, x, y, z);
                if (!world.Bounds.Contains(at)) continue;
                var b = world.GetBlock(at);
                if (b == BlockRegistry.RosycopperBloom || b == BlockRegistry.RustcoreOre ||
                    b == BlockRegistry.NiterstonePocket || b == BlockRegistry.SunmetalFleck || b == BlockRegistry.BrightsaltCrust) return true;
            }
            at = default;
            return false;
        }

        NpcResult Care(NpcActor a, NpcPlayer player, NpcProfile profile, NpcRequest request)
        {
            if (!a.kind.Domestic()) return NpcResult.No("Watch quietly from a distance.");
            if (!string.IsNullOrEmpty(a.owner) && a.owner != player.Key) return NpcResult.No("Someone else is caring for this one.");
            if (request == NpcRequest.Feed)
            {
                if (a.fedDay == day) return NpcResult.No("Already fed. Come back after dawn.");
                if (!a.Tamed && CountPets(true) >= NpcCatalog.MaxPets) return NpcResult.No("All eight animal places are taken.");
                var food = NpcCatalog.Food(a.kind);
                if (!player.Bag.Remove(food, 1)) return NpcResult.No("Bring a " + ItemRegistry.Default.Get(food).Name + ".");
                a.fedDay = day;
                a.feeds = Math.Min(2, a.feeds + 1);
                a.owner = player.Key;
                a.action = NpcAction.Graze;
                a.nextMove = now + 20;
                return NpcResult.Yes(a.Tamed ? "Fed and happy." : "Come back on another day to earn its trust.", true);
            }
            if (!a.Tamed) return NpcResult.No("Feed on two different days first.");
            switch (request)
            {
                case NpcRequest.Home:
                    a.Home = a.Feet;
                    a.following = a.stay = false;
                    profile.homeX = a.x;
                    profile.homeY = a.y;
                    profile.homeZ = a.z;
                    return NpcResult.Yes("Home set. It will graze nearby.");
                case NpcRequest.Stay:
                    a.following = false;
                    a.stay = true;
                    return NpcResult.Yes("Staying here.");
                case NpcRequest.Follow:
                    a.following = true;
                    a.stay = false;
                    return NpcResult.Yes("Following you.");
                case NpcRequest.Collect:
                    if (a.young || a.fedDay != day || a.gatheredDay == day) return NpcResult.No("Feed an adult and collect once per day.");
                    var yield = a.kind == NpcKind.Tuftback ? new ItemStack(ItemId.ReedFiber, 3) : new ItemStack(ItemId.ReedCutting, 1);
                    if (!player.Bag.TryAddAll(yield)) return NpcResult.No("Make room in your pack.");
                    a.gatheredDay = day;
                    return NpcResult.Yes(a.kind == NpcKind.Tuftback ? "Collected three reed fibers." : "Collected a reed cutting.", true);
                case NpcRequest.Pair:
                    if (CountPets(true) >= NpcCatalog.MaxPets) return NpcResult.No("No room for another animal.");
                    if (Eligible(a))
                    {
                        foreach (var b in actors)
                        {
                            if (b == a || b.kind != a.kind || b.owner != a.owner || !Eligible(b) ||
                                Distance2(a.Feet, b.Feet) > 64 || Distance2(a.Home, b.Home) > 64) continue;
                            a.pairedDay = b.pairedDay = day;
                            a.dueDay = day + 1;
                            return NpcResult.Yes("Expect a new arrival at home at dawn.");
                        }
                    }
                    return NpcResult.No("Bring two fed adults of the same species home. Allow three days between births.");
                default:
                    return NpcResult.No("Choose a care action.");
            }
        }

        bool Eligible(NpcActor a) => a.Tamed && !a.young && day - a.pairedDay >= 3 && a.fedDay == day &&
            a.dueDay == -1 && Distance2(a.Feet, a.Home) <= 64;
    }
}
