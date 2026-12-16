using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        uint Roll(int salt, int index) => DeterministicHash.Hash(world.Seed, (int)(now / 40), index, day, salt);

        void SpawnHostile(NpcPlayer player)
        {
            int count = 0, nearby = 0;
            foreach (var a in actors)
            {
                if (!a.kind.Hostile()) continue;
                count++;
                if (Distance2(a.Feet, player.Feet) <= 32 * 32) nearby++;
            }
            if (count >= NpcCatalog.MaxHostiles || nearby >= 3 || Profile(player.Key)?.safeUntil > now) return;
            // A bounded sample of seed sites, never an arbitrary empty cell.
            for (int i = 0; i < 40; i++)
            {
                BlockPosition p;
                NpcKind kind;
                if (i % 4 == 0 && sites.Landmarks.Count != 0)
                {
                    var site = sites.Landmarks[(int)(Roll(801, i) % sites.Landmarks.Count)];
                    if (site.IsSettlement || !nav.FindFloor(site.Feet, 3, out p, occupied)) continue;
                    kind = site.Underground ? NpcKind.Vaultback : NpcKind.Reedcaller;
                }
                else if (i % 4 == 1 && sites.CaveFloors.Count != 0)
                {
                    p = sites.CaveFloors[(int)(Roll(802, i) % sites.CaveFloors.Count)];
                    kind = NpcKind.Hollowbell;
                }
                else
                {
                    if (WorldConstants.IsDay(phase)) continue;
                    int x = player.Feet.X - 32 + (int)(Roll(803, i) % 65);
                    int z = player.Feet.Z - 32 + (int)(Roll(804, i) % 65);
                    if (x < 0 || x >= world.Bounds.Width || z < 0 || z >= world.Bounds.Depth) continue;
                    p = new BlockPosition(x, sites.SurfaceY(x, z) + 1, z);
                    kind = (TerrainBiome)biomes.BiomeIndexAt(x, z) switch
                    {
                        TerrainBiome.Dunes or TerrainBiome.Drybrush => NpcKind.Dunewheel,
                        TerrainBiome.Wetland => NpcKind.Reedcaller,
                        _ => NpcKind.Veilpaw
                    };
                }
                if (Distance2(p, player.Feet) > 32 * 32 || !SpawnAllowed(p)) continue;
                var actor = Add(kind, p, 0);
                if (actor != null) actor.restUntil = now + 20;
                return;
            }
        }

        bool SpawnAllowed(BlockPosition p)
        {
            if (occupied.Contains(p) || !nav.Walkable(p) || sites.InSettlement(p, 4) ||
                Distance2(p, spawn) < 16 * 16 || LightAt(p) > NpcCatalog.Dark) return false;
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                int distance = Distance2(player.Feet, p);
                if (distance < 12 * 12) return false;
                if (distance > 40 * 40) continue;
                if (distance <= 32 * 32)
                {
                    int cluster = 0;
                    foreach (var a in actors)
                        if (a.kind.Hostile() && Distance2(player.Feet, a.Feet) <= 32 * 32 && ++cluster >= 3)
                            return false;
                }
                float dot = (p.X - player.Feet.X) * player.ForwardX + (p.Z - player.Feet.Z) * player.ForwardZ;
                if (dot > 0.35f * Math.Sqrt(distance) && nav.Clear(Offset(player.Feet, 0, 1, 0), Offset(p, 0, 1, 0), true))
                    return false;
            }
            // Exclude newly dug floors, roofs and enclosed builds even if the
            // original surface/cave sample is still at exactly the same height.
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            for (int y = -1; y <= 3; y++)
                if (world.HasBlockChange(Offset(p, x, y, z))) return false;
            for (int y = p.Y + 1; y < world.Bounds.Height; y++)
            {
                var above = new BlockPosition(p.X, y, p.Z);
                if (world.HasBlockChange(above)) return false;
                if (world.GetBlock(above) != BlockRegistry.Air) break;
            }
            return true;
        }

        void Hunt(NpcActor a)
        {
            int light = LightAt(a.Feet);
            bool found = FindPlayer(a.target, out var player);
            bool illuminated = found && Distance2(player.Feet, a.Feet) <= 36 && LightAt(player.Feet) >= NpcCatalog.Repel &&
                nav.Clear(Offset(a.Feet, 0, 1, 0), Offset(player.Feet, 0, 1, 0), true);
            if (light >= NpcCatalog.Repel || illuminated)
            {
                a.target = null;
                a.warningEnd = a.memoryUntil = 0;
                a.darkSince = -1;
                if (!a.fleeing)
                {
                    a.fleeing = true;
                    a.action = NpcAction.Recoil;
                    a.nextMove = now + Period;
                    if (found) a.lastSeen = player.Feet;
                    else
                    {
                        int nearest = int.MaxValue;
                        for (int i = 0; i < players.Count; i++)
                        {
                            int distance = Distance2(a.Feet, players[i].Feet);
                            if (distance >= nearest) continue;
                            nearest = distance;
                            a.lastSeen = players[i].Feet;
                        }
                    }
                    return;
                }
            }
            if (a.fleeing)
            {
                if (light <= NpcCatalog.Dark)
                {
                    if (a.darkSince < 0) a.darkSince = now;
                    if (now - a.darkSince < NpcCatalog.DarkRecovery)
                    {
                        if (Distance2(a.Feet, a.lastSeen) <= 16)
                        {
                            var away = Offset(a.Feet, Math.Sign(a.x - a.lastSeen.X) * 3, 0, Math.Sign(a.z - a.lastSeen.Z) * 3);
                            if (Move(a, away, NpcAction.Retreat, 4)) return;
                        }
                        a.action = NpcAction.Cower;
                        return;
                    }
                    a.fleeing = false;
                    a.darkSince = -1;
                }
                else
                {
                    a.darkSince = -1;
                    if (now >= a.nextMove && !Move(a, a.Home, NpcAction.Retreat, 4, true))
                    {
                        // In full daylight a local search may be entirely bright.
                        // Move toward a known opening rather than oscillating.
                        if (!TryDistantRefuge(a)) a.action = NpcAction.Cower;
                    }
                    return;
                }
            }
            if (light > NpcCatalog.Dark)
            {
                a.warningEnd = 0;
                a.action = NpcAction.Hesitate;
                return;
            }
            if (a.restUntil > now)
            {
                if (a.action != NpcAction.Strike || now >= a.restUntil - 24) a.action = NpcAction.Recover;
                return;
            }
            if (a.warningEnd > 0)
            {
                if (!found || !Vulnerable(a, player) || LightAt(player.Feet) > NpcCatalog.Dark)
                {
                    a.warningEnd = 0;
                    a.action = NpcAction.Hesitate;
                }
                else if (now >= a.warningEnd) ResolveAttack(a, player);
                return;
            }
            if (!ChooseTarget(a, out player))
            {
                a.target = null;
                if (a.memoryUntil > now && Distance2(a.Feet, a.lastSeen) > 1) Move(a, a.lastSeen, NpcAction.Stalk, 8);
                else if (Distance2(a.Feet, a.Home) > 9 && LightAt(a.Home) <= NpcCatalog.Dark)
                    Move(a, a.Home, NpcAction.Walk, 12);
                else a.action = NpcAction.Watch;
                return;
            }
            a.target = player.Key;
            a.lastSeen = player.Feet;
            a.memoryUntil = now + 60;
            a.facing = (byte)Facing(a.Feet, player.Feet, a.facing);
            int d = Distance2(a.Feet, player.Feet);
            if (a.kind == NpcKind.Reedcaller && now >= a.nextCall)
            {
                a.action = NpcAction.Warn;
                a.nextCall = now + 240;
                a.restUntil = now + 12;
                foreach (var other in actors)
                {
                    if (other == a || !other.kind.Hostile() || other.fleeing || other.kind == NpcKind.Vaultback ||
                        Distance2(other.Feet, a.Feet) > 14 * 14) continue;
                    other.memoryUntil = now + 80;
                    other.lastSeen = player.Feet;
                }
                return;
            }
            if (LightAt(player.Feet) > NpcCatalog.Dark && d <= 36)
            {
                a.action = NpcAction.Hesitate;
                return;
            }
            int range = a.kind == NpcKind.Hollowbell ? 4 : a.kind == NpcKind.Dunewheel ? 5 : 2;
            bool linedUp = a.kind != NpcKind.Dunewheel || player.Feet.X == a.x || player.Feet.Z == a.z;
            if (d <= range * range && linedUp && !Reserved(player.Key, a))
            {
                a.action = NpcAction.Telegraph;
                a.warningEnd = now + (a.kind == NpcKind.Vaultback ? 24 : NpcCatalog.AttackWarning);
                a.intent = player.Feet;
            }
            else if (d > 2) Move(a, player.Feet, NpcAction.Stalk, a.kind == NpcKind.Veilpaw ? 6 : 10);
            else a.action = NpcAction.Watch;
        }

        bool TryDistantRefuge(NpcActor a)
        {
            // Sample nearby openings when a local search runs up against a wall.
            int count = sites.CaveFloors.Count;
            if (count == 0 || a.stuck % 4 != 1) return false;
            int best = 33 * 33;
            BlockPosition target = default;
            int start = (int)((now / 8 + a.id * 5L) % count);
            for (int i = 0; i < Math.Min(count, 96); i++)
            {
                var p = sites.CaveFloors[(i + start) % count];
                int d = Distance2(p, a.Feet);
                if (d >= best || Math.Abs(p.Y - a.y) > 5 || !nav.Walkable(p) || LightAt(p) > NpcCatalog.Dark) continue;
                best = d;
                target = p;
            }
            if (target == default || !nav.Next(a.Feet, target, out var step, occupied)) return false;
            StepTo(a, step, NpcAction.Retreat, 6);
            return true;
        }

        // Acquisition and the full warning use the same territory and sanctuary
        // checks. A Vaultback must release anyone who has left its chamber.
        bool Vulnerable(NpcActor actor, NpcPlayer player) =>
            profiles.TryGetValue(player.Key, out var p) && p.safeUntil <= now &&
            Distance2(player.Feet, spawn) >= 9 * 9 && !sites.InSettlement(player.Feet) &&
            (actor.kind != NpcKind.Vaultback || Distance2(player.Feet, actor.Home) <= 9 * 9);

        bool ChooseTarget(NpcActor a, out NpcPlayer best)
        {
            best = default;
            int distance = 18 * 18 + 1;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                int d = Distance2(p.Feet, a.Feet);
                if (d >= distance || !Vulnerable(a, p)) continue;
                if (a.kind == NpcKind.Hollowbell && !p.Moving && d > 4 &&
                    (!noiseExpiry.TryGetValue(p.Key, out var expires) || expires < now || Distance2(noise[p.Key], a.Feet) > 16 * 16)) continue;
                // After recovering in cover, do not reacquire a player standing
                // in a pool of light. Another player in darkness is still fair game.
                if (LightAt(p.Feet) >= NpcCatalog.Repel ||
                    !nav.Clear(Offset(a.Feet, 0, 1, 0), Offset(p.Feet, 0, 1, 0))) continue;
                int engaged = 0;
                foreach (var other in actors)
                    if (other != a && other.kind.Hostile() && other.target == p.Key) engaged++;
                if (engaged >= 3) continue;
                best = p;
                distance = d;
            }
            return best.Key != null;
        }

        bool Reserved(string key, NpcActor self)
        {
            foreach (var a in actors)
                if (self != a && a.target == key && a.warningEnd > 0) return true;
            return false;
        }

        void ResolveAttack(NpcActor a, NpcPlayer p)
        {
            a.warningEnd = 0;
            a.restUntil = now + 32;
            a.action = NpcAction.Strike;
            bool hit = false;
            if (a.kind == NpcKind.Dunewheel)
            {
                int dx = Math.Sign(a.intent.X - a.x), dz = Math.Sign(a.intent.Z - a.z);
                for (int i = 0; i < 5; i++)
                {
                    if (!nav.Step(a.Feet, dx, dz, out var next) || LightAt(next) > NpcCatalog.Dark) break;
                    if (next == p.Feet) { hit = true; break; }
                    if (occupied.Contains(next)) break;
                    StepTo(a, next, NpcAction.Strike, 8);
                }
            }
            else
            {
                hit = a.kind == NpcKind.Hollowbell ? Distance2(p.Feet, a.Feet) <= 16 :
                    Distance2(a.intent, p.Feet) <= 1 && Distance2(p.Feet, a.Feet) <= 4;
            }
            if (!hit || !nav.Clear(Offset(a.Feet, 0, 1, 0), Offset(p.Feet, 0, 1, 0))) return;
            var profile = profiles[p.Key];
            float damage = FieldGear.Absorb(p.Bag, profile.bodySlot, NpcCatalog.Get(a.kind).Damage);
            profile.safeUntil = now + 24;
            Damage?.Invoke(p, damage);
        }

        NpcResult Strike(NpcActor a, NpcPlayer player, NpcProfile p)
        {
            if (!a.kind.Hostile() || a.fleeing || a.action == NpcAction.Retreat || LightAt(a.Feet) >= NpcCatalog.Repel)
                return NpcResult.No("Let it retreat.");
            if (now < p.nextStrike || Distance2(a.Feet, player.Feet) > 6) return NpcResult.No("Out of reach.");
            int slot = player.EquippedSlot;
            if (slot < 0 || slot >= player.Bag.HotbarSlotCount) return NpcResult.No("Select a striker.");
            var gear = player.Bag.GetSlot(slot);
            int power = FieldGear.Power(gear.ItemId);
            if (power == 0 || gear.Durability < 1) return NpcResult.No("Select a striker.");
            p.nextStrike = now + 12;
            FieldGear.Wear(player.Bag, slot);
            a.hp -= power;
            if (a.hp > 0) return NpcResult.Yes("Hit", true);
            occupied.Remove(a.Feet);
            actors.Remove(a);
            var item = a.kind == NpcKind.Vaultback ? ItemId.LumenDust :
                a.kind == NpcKind.Dunewheel ? ItemId.FlintyShingle : ItemId.ReedFiber;
            Drop?.Invoke(player, new ItemStack(item, 1), a.Feet);
            return NpcResult.Yes("The path is clear.", true);
        }
    }
}
