using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    // Per-hostile combat parameters, one entry per hostile kind. Kept apart from
    // NpcDefinition so the struct read in inner loops does not grow. Every field
    // is a constructor argument, and a hostile kind with no entry fails at type
    // initialisation rather than falling through to a silent default.
    public readonly struct HostileProfile
    {
        public readonly NpcKind Kind;
        // Cells. A linear hostile rushes this far along an axis.
        public readonly int AttackRange;
        // Ticks between the telegraph and the hit.
        public readonly int WarningTicks;
        // Rushes in a straight line and needs the target on the same row or column.
        public readonly bool Linear;
        // A guardian releases anyone farther than this from its home. Zero roams freely.
        public readonly int Territory;
        public readonly ItemId Loot;

        // Guardians hold their post: they do not stalk a remembered position,
        // ignore a Reedcaller's call and pause after a traveller withdraws.
        public bool Guardian => Territory > 0;

        public HostileProfile(NpcKind kind, int attackRange, int warningTicks, bool linear, int territory, ItemId loot)
        {
            Kind = kind;
            AttackRange = attackRange;
            WarningTicks = warningTicks;
            Linear = linear;
            Territory = territory;
            Loot = loot;
        }

        static readonly HostileProfile[] table;
        static readonly bool[] present;

        public static HostileProfile For(NpcKind kind)
        {
            int i = (int)kind;
            if (i >= present.Length || !present[i])
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a hostile kind.");
            return table[i];
        }

        static HostileProfile()
        {
            const int Warn = NpcCatalog.AttackWarning;
            var entries = new[]
            {
                new HostileProfile(NpcKind.Veilpaw, 2, Warn, false, 0, ItemId.ReedFiber),
                new HostileProfile(NpcKind.Reedcaller, 2, Warn, false, 0, ItemId.ReedFiber),
                new HostileProfile(NpcKind.Dunewheel, 5, Warn, true, 0, ItemId.FlintyShingle),
                new HostileProfile(NpcKind.Hollowbell, 4, Warn, false, 0, ItemId.ReedFiber),
                new HostileProfile(NpcKind.Vaultback, 2, 24, false, 9, ItemId.LumenDust),
                new HostileProfile(NpcKind.Shadehorn, 3, 20, true, 0, ItemId.StoneRubble),
                new HostileProfile(NpcKind.Rootlurker, 2, Warn, false, 5, ItemId.ResinKnot),
                new HostileProfile(NpcKind.SlateRattler, 4, 20, true, 0, ItemId.StoneRubble),
                new HostileProfile(NpcKind.Siltmaw, 4, Warn, true, 0, ItemId.Shellgrit),
                new HostileProfile(NpcKind.RimeProwler, 4, 20, true, 0, ItemId.FrostShard),
                new HostileProfile(NpcKind.RiftSkimmer, 5, 24, false, 0, ItemId.LumenDust),
                new HostileProfile(NpcKind.Saltclaw, 2, 24, false, 0, ItemId.Brightsalt),
            };
            int count = Enum.GetValues(typeof(NpcKind)).Length;
            var rows = new HostileProfile[count];
            var seen = new bool[count];
            foreach (var entry in entries)
            {
                int i = (int)entry.Kind;
                if (i >= count || !entry.Kind.Hostile())
                    throw new InvalidOperationException($"HostileProfile lists {entry.Kind}, which is not a hostile kind.");
                if (seen[i]) throw new InvalidOperationException($"HostileProfile lists {entry.Kind} twice.");
                if (entry.AttackRange < 1 || entry.WarningTicks < 1 || entry.Territory < 0)
                    throw new InvalidOperationException($"HostileProfile for {entry.Kind} has an invalid range, warning or territory.");
                seen[i] = true;
                rows[i] = entry;
            }
            foreach (NpcKind kind in Enum.GetValues(typeof(NpcKind)))
                if (kind.Hostile() && !seen[(int)kind])
                    throw new InvalidOperationException($"Hostile kind {kind} has no HostileProfile entry.");
            table = rows;
            present = seen;
        }
    }

    public sealed partial class NpcSimulation
    {
        uint Roll(int salt, int index) => DeterministicHash.Hash(world.Seed, (int)(now / 40), index, day, salt);

        const int SpawnRadius = 32;
        const int SpawnRadiusSquared = SpawnRadius * SpawnRadius;

        void SpawnHostile(NpcPlayer player)
        {
            int count = 0, nearby = 0;
            foreach (var a in actors)
            {
                if (!a.kind.Hostile()) continue;
                count++;
                if (Distance2(a.Feet, player.Feet) <= SpawnRadiusSquared) nearby++;
            }
            if (actors.Count + CountPets(true) - CountPets(false) >= NpcCatalog.MaxActors ||
                count >= NpcCatalog.MaxHostiles || nearby >= 3 || Profile(player.Key)?.safeUntil > now) return;
            // Site lists span the entire world. Reject remote candidates before probing
            // lighting and connected volumes. Keep the same rolls, order and final range
            // test, including the possible displacement from a landmark or cave floor.
            for (int i = 0; i < 40; i++)
            {
                BlockPosition p;
                NpcKind kind;
                if (i % 5 == 2 && sites.Pools.Count > 0)
                {
                    var pool = sites.Pools[(int)(Roll(805, i) % sites.Pools.Count)];
                    p = Offset(pool, (int)(Roll(806, i) % 7) - 3, -1, (int)(Roll(807, i) % 7) - 3);
                    if (Distance2(p, player.Feet) > SpawnRadiusSquared || !world.Contains(p) ||
                        WorldConstants.IsDay(phase) && LightAt(p) > NpcCatalog.Dark) continue;
                    kind = world.GetBlock(p) == BlockRegistry.Brine ? NpcKind.Saltclaw : NpcKind.Siltmaw;
                    if (nav.Volume(p, kind.Motion(), 12) < 12) continue;
                }
                else if (i % 5 == 0 && sites.Landmarks.Count != 0)
                {
                    var site = sites.Landmarks[(int)(Roll(801, i) % sites.Landmarks.Count)];
                    // FindFloor can shift by three cells on each axis. The diagonal is under six.
                    const int reach = SpawnRadius + 6;
                    if (site.IsSettlement || Distance2(site.Feet, player.Feet) > reach * reach ||
                        !nav.FindFloor(site.Feet, 3, out p, occupied) || Distance2(p, player.Feet) > SpawnRadiusSquared) continue;
                    kind = site.Underground ? NpcKind.Vaultback :
                        Biome(p) == TerrainBiome.Pinewild ? NpcKind.Rootlurker :
                        Biome(p) == TerrainBiome.Tundra ? NpcKind.RimeProwler : NpcKind.Reedcaller;
                }
                else if (i % 5 == 1 && sites.CaveFloors.Count != 0)
                {
                    p = sites.CaveFloors[(int)(Roll(802, i) % sites.CaveFloors.Count)];
                    kind = NpcKind.Hollowbell;
                    var perch = Offset(p, 0, 3, 0);
                    const int rattlerReach = SpawnRadius + 2;
                    bool nearFloor = Distance2(p, player.Feet) <= rattlerReach * rattlerReach;
                    if (!nearFloor && Distance2(perch, player.Feet) > SpawnRadiusSquared) continue;
                    if (Roll(810, i) % 3 == 0 && nav.Volume(perch, NpcMotion.Glide, 32) >= 32 &&
                        nav.Clear(p, perch) && RoofNear(perch))
                    {
                        p = perch;
                        kind = NpcKind.RiftSkimmer;
                    }
                    else if (Roll(811, i) % 2 == 0 && nearFloor &&
                        SlateNearby(p) && nav.FindRattlerFloor(p, out var ledge) && SlateNearby(ledge))
                    {
                        p = ledge;
                        kind = NpcKind.SlateRattler;
                    }
                }
                else
                {
                    if (WorldConstants.IsDay(phase)) continue;
                    int x = player.Feet.X - 32 + (int)(Roll(803, i) % 65);
                    int z = player.Feet.Z - 32 + (int)(Roll(804, i) % 65);
                    if (x < 0 || x >= world.Bounds.Width || z < 0 || z >= world.Bounds.Depth) continue;
                    p = new BlockPosition(x, sites.SurfaceY(x, z) + 1, z);
                    if (Distance2(p, player.Feet) > SpawnRadiusSquared) continue;
                    kind = (TerrainBiome)biomes.BiomeIndexAt(x, z) switch
                    {
                        TerrainBiome.Dunes or TerrainBiome.Drybrush => NpcKind.Dunewheel,
                        TerrainBiome.Wetland => NpcKind.Reedcaller,
                        TerrainBiome.Highlands => NpcKind.Shadehorn,
                        TerrainBiome.Tundra => NpcKind.RimeProwler,
                        TerrainBiome.Pinewild when Roll(812, i) % 2 == 0 => NpcKind.Rootlurker,
                        _ => NpcKind.Veilpaw
                    };
                }
                if (Distance2(p, player.Feet) > SpawnRadiusSquared || !SpawnAllowed(p, kind)) continue;
                var actor = Add(kind, p, 0);
                if (actor != null) actor.restUntil = now + 20;
                return;
            }
        }

        bool RoofNear(BlockPosition p)
        {
            for (int h = 2; h <= 6; h++)
            {
                var roof = Offset(p, 0, h, 0);
                if (world.Contains(roof) && BlockRegistry.Default.Get(world.GetBlock(roof)).HasGroundCollider)
                    return true;
            }
            return false;
        }

        bool SlateNearby(BlockPosition p)
        {
            for (int dx = -2; dx <= 2; dx++)
            for (int dz = -2; dz <= 2; dz++)
            for (int dy = -1; dy <= 1; dy++)
                if (GardenCatalog.At(world, Offset(p, dx, dy, dz)) == BlockRegistry.DarkSlate) return true;
            return false;
        }

        bool SpawnAllowed(BlockPosition p, NpcKind kind)
        {
            if (occupied.Contains(p) || !nav.SpawnClearance(p, kind) || sites.InSettlement(p, 4) ||
                Distance2(p, spawn) < 16 * 16 || LightAt(p) > NpcCatalog.Dark) return false;
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                int distance = Distance2(player.Feet, p);
                if (distance < 12 * 12 || (kind == NpcKind.RiftSkimmer &&
                    Math.Abs(player.Feet.X - p.X) <= 2 && Math.Abs(player.Feet.Z - p.Z) <= 2)) return false;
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
            // The boundary applies in both directions. A creature leaving
            // bright light pauses here, with recovery still requiring darkness.
            if (light > NpcCatalog.Dark && light < NpcCatalog.Repel)
            {
                bool paused = a.action == NpcAction.Hesitate;
                a.target = null;
                a.warningEnd = 0;
                a.darkSince = -1;
                a.action = NpcAction.Hesitate;
                // A steady lamp can surround its entire pool with a ring of
                // level five. A paused creature may take one step, and only into
                // actual adjacent darkness, so the hold can never last forever.
                if (paused && now >= a.nextMove)
                {
                    var motion = a.kind.Motion();
                    var shade = a.Feet;
                    int best = -1;
                    for (int n = 0; n < (motion == NpcMotion.Walk ? 4 : 6); n++)
                    {
                        if (!nav.Neighbor(a.Feet, n, motion, out var cell) || occupied.Contains(cell) ||
                            LightAt(cell) > NpcCatalog.Dark) continue;
                        int distance = Distance2(cell, a.lastSeen);
                        if (distance <= best) continue;
                        best = distance;
                        shade = cell;
                    }
                    if (shade != a.Feet) StepTo(a, shade, NpcAction.Hesitate, Period);
                }
                return;
            }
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
                    a.refuge = default;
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
                    if (now >= a.nextMove && a.refuge != default && FollowRefuge(a)) return;
                    if (now >= a.nextMove && !Move(a, a.Home, NpcAction.Retreat, 4, true))
                    {
                        // In full daylight a local search may be entirely bright.
                        // Move toward a known opening rather than oscillating.
                        if (now < a.avoidUntil || !TryDistantRefuge(a)) a.action = NpcAction.Cower;
                    }
                    return;
                }
            }
            if (a.restUntil > now)
            {
                if (a.action != NpcAction.Strike || now >= a.restUntil - 24)
                {
                    if (a.action is NpcAction.Strike or NpcAction.Recover && now >= a.nextMove)
                        SeekCoverAfterStrike(a);
                    a.action = NpcAction.Recover;
                }
                return;
            }
            if (a.warningEnd > 0)
            {
                if (!found || !Vulnerable(a, player) || LightAt(player.Feet) > NpcCatalog.Dark ||
                    !CanSeeTarget(a, player))
                {
                    a.warningEnd = 0;
                    a.target = null;
                    if (!found || !Vulnerable(a, player) || HostileProfile.For(a.kind).Guardian)
                        a.memoryUntil = 0;
                    // Give a withdrawing traveller time to clear the edge.
                    // Stepping back over it cannot restart the same wind-up.
                    if (found && OutsideTerritory(a, player.Feet))
                    {
                        a.guardResumeTick = now + WorldConstants.TicksPerSecond;
                        a.facing = (byte)Facing(a.Feet, a.Home, a.facing);
                    }
                    a.action = NpcAction.Hesitate;
                }
                else if (now >= a.warningEnd) ResolveAttack(a, player);
                return;
            }
            if (!ChooseTarget(a, out player))
            {
                a.target = null;
                if (a.kind == NpcKind.Hollowbell) Listen(a);
                bool guard = HostileProfile.For(a.kind).Guardian;
                if (!guard && a.memoryUntil > now && Distance2(a.Feet, a.lastSeen) > 1)
                {
                    if (now >= a.nextMove && !Move(a, a.lastSeen, NpcAction.Stalk, 8)) a.action = NpcAction.Watch;
                }
                else if (Distance2(a.Feet, a.Home) > (guard || a.kind == NpcKind.Hollowbell ? 0 : 9) &&
                    LightAt(a.Home) <= NpcCatalog.Dark && !occupied.Contains(a.Home))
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
                    if (other == a || !other.kind.Hostile() || other.fleeing || other.target != null ||
                        HostileProfile.For(other.kind).Guardian ||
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
            int range = AttackRange(a.kind);
            if (a.kind == NpcKind.Rootlurker && d > 25)
            {
                a.action = NpcAction.Watch;
                return;
            }
            if (a.kind == NpcKind.RimeProwler && d > range * range && now >= a.nextCall)
            {
                a.nextCall = now + 72;
                a.restUntil = now + 12;
                a.action = NpcAction.Watch;
                return;
            }
            if (InAttackPosition(a, player) && !Reserved(player.Key, a))
            {
                a.action = NpcAction.Telegraph;
                a.warningEnd = now + WarningTicks(a.kind);
                a.intent = player.Feet;
            }
            else if (d > 2) Move(a, player.Feet, NpcAction.Stalk, a.kind == NpcKind.Veilpaw ? 6 : 10);
            else a.action = NpcAction.Watch;
        }

        static bool InAttackPosition(NpcActor actor, NpcPlayer player)
        {
            int range = AttackRange(actor.kind);
            return Distance2(actor.Feet, player.Feet) <= range * range &&
                (!Linear(actor.kind) || player.Feet.X == actor.x || player.Feet.Z == actor.z);
        }

        // Check after each authoritative decision. A stalking step can bring
        // a target in range before the next decision begins the telegraph.
        public bool SleepThreatened()
        {
            foreach (var actor in actors)
            {
                if (!actor.kind.Hostile() || actor.fleeing) continue;
                if (actor.warningEnd > 0) return true;
                if (actor.restUntil <= now && actor.target != null && FindPlayer(actor.target, out var player) &&
                    InAttackPosition(actor, player) && Vulnerable(actor, player) &&
                    LightAt(player.Feet) <= NpcCatalog.Dark && CanSeeTarget(actor, player)) return true;
            }
            return false;
        }

        // The caller can move, but the sound stays where the pick hit. A hidden miner
        // gives Hollowbell a place to investigate, never an attack through a wall.
        void Listen(NpcActor a)
        {
            int nearest = 16 * 16 + 1;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (!Vulnerable(a, p) || !noiseExpiry.TryGetValue(p.Key, out var expiry) || now > expiry ||
                    !noise.TryGetValue(p.Key, out var at) || sites.InSettlement(at)) continue;
                int d = Distance2(a.Feet, at);
                if (d >= nearest || LightAt(at) > NpcCatalog.Dark) continue;
                nearest = d;
                a.lastSeen = at;
                a.memoryUntil = expiry;
            }
        }

        void SeekCoverAfterStrike(NpcActor a)
        {
            bool dive = a.kind == NpcKind.RiftSkimmer;
            if (!dive && a.kind is not (NpcKind.Siltmaw or NpcKind.Saltclaw)) return;
            var water = a.kind == NpcKind.Saltclaw ? BlockRegistry.Brine : BlockRegistry.Freshwater;
            int bestScore = int.MinValue;
            var best = a.Feet;
            for (int i = 0; i < 6; i++)
            {
                if (!nav.Neighbor(a.Feet, i, a.kind.Motion(), out var q) || occupied.Contains(q) ||
                    sites.InSettlement(q) || LightAt(q) > NpcCatalog.Dark || (!dive && world.GetBlock(q) != water))
                    continue;
                int score = Distance2(q, a.intent) - Distance2(q, a.Home) + (dive ? 4 : -4) * (q.Y - a.y);
                if (score <= bestScore) continue;
                bestScore = score;
                best = q;
            }
            if (best != a.Feet) StepTo(a, best, NpcAction.Recover, 10);
        }

        bool CanSeeTarget(NpcActor a, NpcPlayer p) =>
            nav.Clear(Offset(a.Feet, 0, 1, 0), Offset(p.Feet, 0, 1, 0)) &&
            (a.y != p.Feet.Y || nav.Clear(a.Feet, p.Feet));

        bool TryDistantRefuge(NpcActor a)
        {
            // Sample nearby openings when a local search runs up against a wall.
            int count = sites.CaveFloors.Count;
            if (a.kind.Motion() != NpcMotion.Walk || count == 0 || a.stuck % 4 != 1) return false;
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
            a.refuge = target;
            return target != default && FollowRefuge(a);
        }

        bool FollowRefuge(NpcActor a)
        {
            var target = a.refuge;
            if (world.Contains(target) && nav.Walkable(target) && LightAt(target) <= NpcCatalog.Dark)
            {
                bool found = nav.Next(a.Feet, target, out var step, occupied,
                    avoidFirst: now < a.avoidUntil ? a.avoidStep : null);
                sample.LocalSearches++;
                sample.LocalNodes += nav.Expanded;
                if (found && StepTo(a, step, NpcAction.Retreat, 6)) return true;
            }
            a.refuge = default;
            return false;
        }

        // Acquisition and the full warning use the same territory and sanctuary
        // checks. A Vaultback must release anyone who has left its chamber.
        static bool OutsideTerritory(NpcActor actor, BlockPosition point)
        {
            int territory = HostileProfile.For(actor.kind).Territory;
            return territory > 0 && Distance2(point, actor.Home) > territory * territory;
        }

        bool Vulnerable(NpcActor actor, NpcPlayer player) =>
            profiles.TryGetValue(player.Key, out var p) && p.safeUntil <= now &&
            Distance2(player.Feet, spawn) >= 9 * 9 && !sites.InSettlement(player.Feet) &&
            !OutsideTerritory(actor, player.Feet) &&
            (!HostileProfile.For(actor.kind).Guardian || now >= actor.guardResumeTick);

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
                    (!noiseExpiry.TryGetValue(p.Key, out var expires) || expires < now ||
                    Distance2(noise[p.Key], a.Feet) > 16 * 16 || Distance2(noise[p.Key], p.Feet) > 9)) continue;
                // After recovering in cover, do not reacquire a player standing
                // in a pool of light. Another player in darkness is still fair game.
                if (LightAt(p.Feet) >= NpcCatalog.Repel || !CanSeeTarget(a, p)) continue;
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

        static int AttackRange(NpcKind kind) => HostileProfile.For(kind).AttackRange;

        static bool Linear(NpcKind kind) => HostileProfile.For(kind).Linear;

        static int WarningTicks(NpcKind kind) => HostileProfile.For(kind).WarningTicks;

        // Only hostiles drop loot; the fallback keeps the old answer for any other kind.
        public static ItemId Loot(NpcKind kind) => kind.Hostile() ? HostileProfile.For(kind).Loot : ItemId.ReedFiber;

        // A body can cross into the cell beside its feet. Contact there reaches the
        // player, unless another creature stands in the way.
        bool Overhangs(NpcPlayer p, BlockPosition cell) => p.Capsule.BlocksWalking(cell) && !ActorOccupies(cell);

        bool Rush(NpcActor a, NpcPlayer p)
        {
            int dx = Math.Sign(a.intent.X - a.x), dz = Math.Sign(a.intent.Z - a.z);
            if (Math.Abs(dx) + Math.Abs(dz) != 1) return false;
            int direction = dx == 1 ? 1 : dx == -1 ? 3 : dz == 1 ? 0 : 2;
            for (int i = 0; i < AttackRange(a.kind); i++)
            {
                if (!nav.Neighbor(a.Feet, direction, a.kind.Motion(), out var next) ||
                    LightAt(next) > NpcCatalog.Dark || sites.InSettlement(next) ||
                    (a.kind == NpcKind.Dunewheel && next.Y != a.y)) break;
                if (next == p.Feet) return true;
                // Stop before the player's body, but only strike along the warned line.
                if (occupied.Contains(next))
                    return i + 1 < AttackRange(a.kind) && Overhangs(p, next) &&
                        nav.Neighbor(next, direction, a.kind.Motion(), out var behind) && behind == p.Feet;
                if (!StepTo(a, next, NpcAction.Strike, 8)) break;
            }
            return false;
        }

        bool Glide(NpcActor a, NpcPlayer p)
        {
            var end = Offset(a.intent, 0, 1, 0);
            if (!nav.Clear(a.Feet, end)) return false;
            var from = a.Feet;
            var previous = from;
            int length = Math.Max(1, Math.Max(Math.Abs(end.Y - from.Y),
                Math.Max(Math.Abs(end.X - from.X), Math.Abs(end.Z - from.Z))));
            for (int t = 1; t <= length; t++)
            {
                var q = Offset(from, (end.X - from.X) * t / length, (end.Y - from.Y) * t / length,
                    (end.Z - from.Z) * t / length);
                if (!nav.Passable(q, NpcMotion.Glide) || LightAt(q) > NpcCatalog.Dark ||
                    sites.InSettlement(q)) return false;
                // The warned contact is the target's upper body. Stop one
                // cell short, as for a rush. A reservation there is expected,
                // but a different creature in the way still blocks the dive.
                if (q == end)
                {
                    if (occupied.Contains(q) && ActorOccupies(q)) return false;
                    break;
                }
                if (occupied.Contains(q))
                {
                    if (!Overhangs(p, q)) return false;
                    break;
                }
                previous = q;
            }
            // Keep an exit for the recovery climb. A roof placed during the dive
            // can close the last route back into the cavern.
            bool exit = false;
            for (int i = 0; i < 5; i++)
                if (nav.Neighbor(previous, i, NpcMotion.Glide, out var cell) &&
                    cell != end && (cell == from || !occupied.Contains(cell)) &&
                    LightAt(cell) <= NpcCatalog.Dark && !sites.InSettlement(cell))
                { exit = true; break; }
            if (!exit) return false;
            if (previous != from && !StepTo(a, previous, NpcAction.Strike, 10)) return false;
            return Distance2(a.intent, p.Feet) == 0;
        }

        void ResolveAttack(NpcActor a, NpcPlayer p)
        {
            a.warningEnd = 0;
            a.restUntil = now + 32;
            a.action = NpcAction.Strike;
            bool hit;
            if (Linear(a.kind))
                hit = Rush(a, p);
            else if (a.kind is NpcKind.Saltclaw or NpcKind.Rootlurker)
            {
                // A sweep is fixed to the side shown during the warning. Moving
                // behind the creature or beyond its original arc avoids it.
                int dot = (p.Feet.X - a.x) * (a.intent.X - a.x) + (p.Feet.Z - a.z) * (a.intent.Z - a.z);
                hit = dot > 0 && Distance2(p.Feet, a.Feet) <= 6 && Math.Abs(p.Feet.Y - a.y) <= 1;
            }
            else if (a.kind == NpcKind.RiftSkimmer)
                hit = Glide(a, p);
            else if (a.kind == NpcKind.Veilpaw)
            {
                // Commit to the warned cell. A dodge never redirects the pounce.
                hit = p.Feet == a.intent && Distance2(a.Feet, a.intent) <= 4;
                if (Distance2(a.Feet, a.intent) == 4 && a.y == a.intent.Y)
                {
                    int dx = Math.Sign(a.intent.X - a.x), dz = Math.Sign(a.intent.Z - a.z);
                    if (!nav.Step(a.Feet, dx, dz, out var next) ||
                        LightAt(next) > NpcCatalog.Dark || sites.InSettlement(next)) return;
                    if (!(hit && Overhangs(p, next)) && !StepTo(a, next, NpcAction.Strike, 8)) return;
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
            int slot = player.EquippedSlot;
            ItemStack gear = slot >= 0 && slot < player.Bag.HotbarSlotCount
                ? player.Bag.GetSlot(slot) : ItemStack.Empty;
            var refusal = StrikeRules.Check(a.kind.Hostile(), a.fleeing, a.action, LightAt(a.Feet),
                Distance2(a.Feet, player.Feet), now < p.nextStrike, gear);
            if (refusal == StrikeRefusal.Retreating) return NpcResult.No("Let it retreat.");
            if (refusal == StrikeRefusal.NeedsStriker) return NpcResult.No("Select a striker.");
            if (refusal != StrikeRefusal.None) return NpcResult.No("Out of reach.");
            int power = FieldGear.Power(gear.ItemId);
            p.nextStrike = now + StrikeRules.CooldownTicks;
            FieldGear.Wear(player.Bag, slot);
            a.hp -= power;
            if (a.hp > 0) return NpcResult.Yes("Hit", true);
            occupied.Remove(a.Feet);
            actors.Remove(a);
            var item = Loot(a.kind);
            foreach (var witness in actors)
                if (witness.kind is NpcKind.Kate or NpcKind.Iri && Distance2(witness.Feet, a.Feet) <= 100 &&
                    nav.Clear(Offset(witness.Feet, 0, 1, 0), a.Feet))
                    p.Feelings(witness.kind).Apply(witness.kind, Deed.Courage, day);
            ProfileChanged?.Invoke(p.key);
            Drop?.Invoke(player, new ItemStack(item, 1), a.Feet);
            return NpcResult.Yes("The path is clear.", true);
        }
    }
}
