using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;
using static Blockiverse.Survival.GardenCatalog;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        void NewDay()
        {
            for (int i = actors.Count - 1; i >= 0; i--)
            {
                var a = actors[i];
                if (!a.kind.Domestic()) continue;
                if (a.young && day - a.birthDay >= 2) a.young = false;
                // Taming progress waits for an absent player. Keep a stale day stale,
                // so this never reads as "fed today".
                if (!a.Tamed && !string.IsNullOrEmpty(a.owner) && !Present(a.owner) && a.fedDay >= 0 && a.fedDay < day - 1)
                    a.fedDay++;
                if (!a.Tamed && day - a.fedDay > 3) { a.owner = null; a.feeds = 0; }
                if (!a.Tamed || a.dueDay < 0 || day < a.dueDay || CountPets(false) >= NpcCatalog.MaxPets) continue;
                var child = Add(a.kind, a.Home, 4, young: true);
                if (child == null) continue;
                child.birthDay = day;
                child.feeds = 2;
                child.owner = a.owner;
                child.Home = a.Home;
                a.dueDay = -1;
                if (a.kind == NpcKind.Tuftback && profiles.TryGetValue(a.owner, out var p))
                    p.Mark(NpcQuest.Home);
            }
            foreach (var p in profiles.Values)
            {
                bool away = !Present(p.key);
                for (int i = 0; i < p.relationships.Length; i++)
                {
                    var kind = NpcCatalog.Residents[i];
                    // A promise only runs while its player is in the world. Otherwise a
                    // dedicated server breaks it overnight with nobody connected.
                    if (away && p.relationships[i].promiseDue >= 0) p.relationships[i].promiseDue++;
                    p.relationships[i].AdvanceDay(kind, day);
                    Reconsider(p, kind);
                }
                ProfileChanged?.Invoke(p.key);
            }
        }

        const int PetLeash = 24;

        // A pet that has fallen behind rejoins its owner from out of sight, never
        // in front of anyone. If no such cell exists it waits where it is.
        void CatchUp(NpcActor pet, NpcPlayer owner)
        {
            if (pet.separatedSince < 0) pet.separatedSince = now;
            if (now - pet.separatedSince < 2 * WorldConstants.TicksPerSecond ||
                NearAny(pet.Feet, 4) || !OutsideEveryView(pet.Feet)) return;
            for (int i = 0; i < 12; i++)
            {
                uint roll = Roll(9301 + i, pet.id);
                var probe = Offset(owner.Feet, (int)(roll % 13) - 6, 0, (int)(roll / 13 % 13) - 6);
                if (!nav.FindConnectedFloor(probe, out var cell, occupied, pet) || !UnseenSpawn(cell, owner, 4) ||
                    !nav.Clear(cell, owner.Feet) ||
                    !nav.TryFace(cell, pet.kind, pet.facing, out pet.facing, occupied, pet.young, pet.Feet)) continue;
                occupied.Remove(pet.Feet);
                pet.Feet = cell;
                occupied.Add(cell);
                pet.stuck = 0;
                pet.separatedSince = -1;
                pet.action = NpcAction.Follow;
                return;
            }
            pet.action = NpcAction.Watch;
            pet.facing = (byte)Facing(pet.Feet, owner.Feet, pet.facing);
            pet.nextMove = now + 20;
        }

        bool Present(string key)
        {
            for (int i = 0; i < players.Count; i++)
                if (players[i].Key == key) return true;
            return false;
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
            // nextMove is the length of the current step. Idle poses use idleUntil
            // instead, so perception below still runs while an animal grazes.
            if (now < a.nextMove) return;
            if (a.Tamed && a.following && FindPlayer(a.owner, out var owner))
            {
                a.idleUntil = 0;
                if (Distance2(a.Feet, owner.Feet) > 4)
                {
                    var result = TryMove(a, owner.Feet, NpcAction.Follow, 8);
                    if (result is NpcNavigation.RouteResult.Deferred or NpcNavigation.RouteResult.Waiting) return;
                    if (Distance2(a.Feet, owner.Feet) > PetLeash * PetLeash || a.stuck > 3)
                        CatchUp(a, owner);
                    else a.separatedSince = -1;
                    return;
                }
            }
            a.separatedSince = -1;
            if (!near || a.stay)
            {
                a.action = NpcAction.Rest;
                return;
            }
            foreach (var other in actors)
            {
                if (!other.kind.Hostile() || other.fleeing || Distance2(a.Feet, other.Feet) > 100 ||
                    !nav.Clear(a.Feet, other.Feet)) continue;
                // A snail withdraws into its shell. It cannot outrun a predator
                // with the same three-cell dash used by grazing animals.
                if (a.kind == NpcKind.GloamSnail)
                {
                    a.action = NpcAction.Cower;
                    a.idleUntil = now + 36;
                    return;
                }
                if (a.kind == NpcKind.Chimehorn)
                {
                    a.facing = (byte)Facing(a.Feet, other.Feet);
                    a.idleUntil = 0; // A threat interrupts the rest timer.
                    // Ring once per sighting. Stay turned toward a lingering threat
                    // without repeating the audio cue every time the AI wakes.
                    a.action = a.action is NpcAction.Warn or NpcAction.Watch ? NpcAction.Watch : NpcAction.Warn;
                    a.nextMove = now + (a.action == NpcAction.Warn ? 24 : 12);
                    return;
                }
                if (a.kind == NpcKind.Sailbill && PaddleAway(a, other.Feet)) return;
                a.idleUntil = 0;
                if (!Move(a, Offset(a.Feet, 3 * Math.Sign(a.x - other.x), 0, 3 * Math.Sign(a.z - other.z)), NpcAction.Retreat, 8))
                {
                    // Cornered: face the threat instead of grazing beside it.
                    a.action = NpcAction.Watch;
                    a.facing = (byte)Facing(a.Feet, other.Feet, a.facing);
                }
                return;
            }
            if (StartledByNoise(a, out var sound))
            {
                a.facing = (byte)Facing(a.Feet, sound, a.facing);
                if (a.kind == NpcKind.GloamSnail) a.action = NpcAction.Cower;
                else if (a.kind == NpcKind.Chimehorn) a.action = NpcAction.Watch;
                else
                {
                    var away = Offset(a.Feet, 3 * Math.Sign(a.x - sound.X), 0, 3 * Math.Sign(a.z - sound.Z));
                    if (Move(a, away, NpcAction.Retreat, 12)) return;
                    a.action = NpcAction.Watch;
                }
                a.idleUntil = now + 24;
                return;
            }
            if (now < a.idleUntil && !(a.action == NpcAction.Rest && WorldConstants.IsDay(phase))) return;
            // Nocturnal danger takes precedence over bedding down. In
            // particular a Chimehorn is a useful lookout after sundown.
            if (WorldConstants.IsNight(phase) && a.kind != NpcKind.GloamSnail)
            {
                if (!a.following && SeekBedding(a)) return;
                a.action = NpcAction.Rest;
                return;
            }
            if (Forage(a)) return;
            if (a.kind == NpcKind.Siftfoot && Minerals(a.Feet, out var seam))
            {
                a.action = NpcAction.Dig;
                a.facing = (byte)Facing(a.Feet, seam);
                a.idleUntil = now + 60;
                return;
            }
            if (Distance2(a.Feet, a.Home) > 36 && !a.following)
            {
                Move(a, a.Home, NpcAction.Walk, 12);
                return;
            }
            if (a.kind is NpcKind.Tuftback or NpcKind.Chimehorn or NpcKind.Sailbill)
            {
                BrowsePatch(a);
                return;
            }
            uint roll = Roll(851, a.id);
            if (roll % 4 == 0 && Move(a, Offset(a.Feet, (int)(roll % 7) - 3, 0, (int)(roll / 7 % 7) - 3), NpcAction.Walk, 12)) return;
            a.action = NpcAction.Graze;
            a.nextMove = now + 24 + a.id % 20;
        }

        // Keep the night walk short. A blocked destination cannot keep an animal
        // pacing or consume the shared route budget every decision. Check danger
        // before this routine, even during a rest.
        bool SeekBedding(NpcActor a)
        {
            // Shorebirds return to a safe dry nest after paddling away from
            // a threat. Only displace the nest when the site has become unsafe.
            if (a.kind == NpcKind.Sailbill && a.Feet != a.Home && !occupied.Contains(a.Home) &&
                BedCost(a.Home, a.kind) <= 20 && Move(a, a.Home, NpcAction.Walk, 16)) return true;
            int here = BedCost(a.Feet, a.kind);
            if (here <= 8 || a.action == NpcAction.Rest && here <= 20)
            {
                a.intent = default;
                a.idleUntil = now + 64;
                return false;
            }
            // Retain a destination through the approach, but check the support
            // and illumination again after edits or a newly lit path lantern.
            var goal = a.intent;
            if (goal == default || a.memoryUntil <= now || occupied.Contains(goal) || BedCost(goal, a.kind) >= here)
            {
                goal = default;
                int best = here;
                for (int i = 0; i < 12; ++i)
                {
                    uint roll = Roll(9640 + i, a.id);
                    int dx = (int)(roll % 7) - 3, dz = (int)(roll / 7 % 7) - 3;
                    var p = Offset(a.Feet, dx, 0, dz);
                    int distance = dx * dx + dz * dz;
                    if (distance == 0 || distance >= best || Distance2(p, a.Home) > (a.pasture ? 16 : 36) ||
                        occupied.Contains(p) || NearAny(p, 1)) continue;
                    int cost = BedCost(p, a.kind);
                    if (cost == int.MaxValue || cost + distance >= best) continue;
                    best = cost + distance;
                    goal = p;
                }
                a.memoryUntil = now + 120;
            }
            a.intent = goal;
            if (goal != default && TryMove(a, goal, NpcAction.Walk, 20) is
                NpcNavigation.RouteResult.Step or NpcNavigation.RouteResult.Deferred) return true;
            a.intent = default;
            a.idleUntil = now + 60 + a.id % 20;
            return false;
        }

        int BedCost(BlockPosition p, NpcKind kind)
        {
            var floor = Up(p, -1);
            var block = At(world, floor);
            if (!BlockState.CanSurface(block) || !nav.Passable(p, NpcMotion.Walk) || !QuietSite(p))
                return int.MaxValue;
            int penalty = kind switch
            {
                NpcKind.Sailbill when block == BlockRegistry.RiverSilt || block == BlockRegistry.PaleSand => 0,
                NpcKind.IroncrestIbex when block == BlockRegistry.Graystone => 0,
                NpcKind.Frostpad when block == BlockRegistry.SnowcapTurf || block == BlockRegistry.Snowpack => 0,
                _ => block == BlockRegistry.MeadowTurf ? 0 : 4
            };
            bool cover = SolidBelow(Up(p, 3)) || SolidBelow(Up(p, 4)) || SolidBelow(Up(p, 5));
            // Evaluate fixed illumination without the observer's passing
            // handheld light. A visitor should wake a head, not displace a herd.
            return penalty + (cover ? 0 : 6) + 4 * environment.LightAt(p);
        }

        bool QuietSite(BlockPosition p)
        {
            var floor = Up(p, -1);
            var block = At(world, floor);
            if (sites.OnTrail(p.X, p.Z) || BlockState.IsStair(block) ||
                BlockState.CanSurface(block) && BlockState.Surface(world.GetBlockState(floor)) != PathSurface.None ||
                block == BlockRegistry.Campfire || LightSources.IsFixture(block)) return false;
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                var q = Offset(p, dx, 0, dz);
                if (!world.Contains(q)) return false;
                var id = world.GetBlock(q);
                if (Furniture.IsDoor(id) || id == BlockRegistry.Campfire || LightSources.IsFixture(id) ||
                    BlockState.IsStair(id) || BlockRegistry.Default.TryGet(id, out var b) && b.Category == BlockCategory.Station ||
                    LightSources.IsFixture(At(world, Up(q))) || LightSources.IsFixture(At(world, Up(q, 2)))) return false;
            }
            return true;
        }

        // React to the impact, not the miner's later position. Repeated
        // strikes leave a quiet interval for feeding, and pets keep orders.
        bool StartledByNoise(NpcActor a, out BlockPosition sound)
        {
            sound = default;
            if (a.Tamed || a.nextCall > now || noise.Count == 0) return false;
            int best = 37;
            for (int i = 0; i < players.Count; i++)
            {
                string key = players[i].Key;
                if (!noiseExpiry.TryGetValue(key, out long until) || until < now) continue;
                var strike = noise[key];
                int d = Distance2(a.Feet, strike);
                if (d >= best || d > 9 && !nav.Clear(a.Feet, strike)) continue;
                best = d;
                sound = strike;
            }
            if (best > 36) return false;
            a.nextCall = now + 100;
            return true;
        }

        bool PaddleAway(NpcActor bird, BlockPosition threat)
        {
            var best = bird.Feet;
            int distance = Distance2(best, threat);
            for (int direction = 0; direction < 4; direction++)
            {
                if (!nav.Neighbor(bird.Feet, direction, NpcMotion.Shorebird, out var q) ||
                    occupied.Contains(q) || world.GetBlock(q) != BlockRegistry.Freshwater ||
                    Distance2(q, threat) <= distance) continue;
                best = q;
                distance = Distance2(q, threat);
            }
            if (best == bird.Feet) return false;
            return StepTo(bird, best, NpcAction.Retreat, 8);
        }

        // Choose a clump of forage, walk all the way to it, then stay for
        // several bites. Attention and travel no longer alternate every cell.
        void BrowsePatch(NpcActor a)
        {
            int pace = a.kind == NpcKind.Tuftback ? 20 : a.kind == NpcKind.Sailbill ? 16 : 12;
            if (a.action == NpcAction.Walk && a.intent != default && a.intent != a.Feet &&
                a.memoryUntil > now && !occupied.Contains(a.intent) && nav.Passable(a.intent, a.kind.Motion()) &&
                Move(a, a.intent, NpcAction.Walk, pace)) return;

            uint roll = Roll(851, a.id);
            if (a.action == NpcAction.Graze && (roll & 3) != 0)
            {
                for (int i = 0; i < 6; i++)
                {
                    uint choice = Roll(856 + i, a.id);
                    var goal = Offset(a.Feet, (int)(choice % 7) - 3, 0, (int)(choice / 7 % 7) - 3);
                    if (Distance2(goal, a.Home) > (a.pasture ? 16 : 36) || Distance2(goal, a.Feet) < 4 ||
                        occupied.Contains(goal) || NearAny(goal, 1) || !nav.Passable(goal, a.kind.Motion())) continue;
                    if (a.kind == NpcKind.Sailbill && world.GetBlock(goal) != BlockRegistry.Freshwater &&
                        !nav.Shore(goal, BlockRegistry.Freshwater)) continue;
                    if (a.kind == NpcKind.Tuftback && world.GetBlock(Offset(goal, 0, -1, 0)) != BlockRegistry.MeadowTurf)
                        continue;
                    bool crowded = false;
                    foreach (var peer in actors)
                        if (a != peer && peer.kind == a.kind && Distance2(peer.Feet, goal) < 4)
                        { crowded = true; break; }
                    if (crowded) continue;
                    a.intent = goal;
                    a.memoryUntil = now + 6 * pace;
                    if (Move(a, goal, NpcAction.Walk, pace)) return;
                    break;
                }
            }
            a.intent = default;
            a.action = NpcAction.Graze;
            a.idleUntil = now + 58 + roll % 63;
        }

        bool Minerals(BlockPosition p, out BlockPosition at)
        {
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            for (int y = -4; y <= 0; y++)
            {
                at = Offset(p, x, y, z);
                if (!world.Contains(at)) continue;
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
                foreach (var watcher in actors)
                    if (watcher.kind == NpcKind.Della && Distance2(watcher.Feet, a.Feet) <= 100 &&
                        nav.Clear(Offset(watcher.Feet, 0, 1, 0), a.Feet))
                        profile.Feelings(NpcKind.Della).Apply(NpcKind.Della, Deed.Care, day);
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
