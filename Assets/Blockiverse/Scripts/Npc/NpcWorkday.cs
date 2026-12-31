using System;
using Blockiverse.Voxel;
using static Blockiverse.Npc.NpcNavigation;
using static Blockiverse.Npc.NpcWhereabouts;
using K = Blockiverse.Npc.NpcKind;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        // Prefer a different silhouette from the nearest neighbours. Keep
        // appearances stable across network snapshots, time of day and saves.
        byte LocalAppearance(NpcActor worker, byte first)
        {
            int count = worker.kind.AppearanceCount();
            int best = -1;
            byte choice = first;
            for (int i = 0; i < count; i++)
            {
                byte candidate = (byte)((first + i) % count);
                int distance = 32 * 32;
                foreach (var other in actors)
                    if (other != worker && other.kind.Worker() && other.variant == candidate)
                        distance = Math.Min(distance, Distance2(worker.Home, other.Home));
                if (distance <= best) continue;
                best = distance;
                choice = candidate;
                if (best == 32 * 32) break;
            }
            return choice;
        }

        readonly struct Duty
        {
            public readonly BlockPosition Station, Focus;
            public readonly NpcAction Action;
            public readonly K? Colleague;

            public Duty(BlockPosition station, BlockPosition focus, NpcAction action = NpcAction.Watch, K? colleague = null)
            {
                Station = station;
                Focus = focus;
                Action = action;
                Colleague = colleague;
            }
        }

        // Coordinates match SettlementLayout. Separate the place to stand
        // from the object to face, including when the latter is solid.
        Duty Assignment(NpcActor a)
        {
            bool night = SleepHours(a.kind, phase);
            BlockPosition V(int x, int z) => Offset(village, x, 0, z);
            BlockPosition M(int x, int z) => Offset(market, x, 0, z);
            BlockPosition Y(int x, int z) => Offset(yard, x, 0, z);
            // Pier work is measured from the pier; the harbour's lots mirror Mossroot's.
            BlockPosition L(int x, int z) => Offset(landing, x, 0, z);
            BlockPosition R(int x, int z) => Offset(reedwater, x, 0, z);
            if (Storm || night)
            {
                var bed = a.kind switch
                {
                    K.Lamptender => a.Home,
                    K.Caretaker => V(-5, 6), K.Baker => V(-6, -6), K.Pondkeeper => R(6, -6),
                    K.Porter => M(-10, -10), K.Netmender => M(9, 10), K.Artisan => M(11, 10),
                    K.Archivist => Y(1, 1), K.Mason => Y(-2, -2), _ => Y(-1, -2)
                };
                return new Duty(bed, Offset(bed, 0, 0, 1), NpcAction.Rest);
            }

            // Midday deliveries are coordinated between two roles. Neither
            // side gestures at an absent partner or speaks through a wall.
            if (phase is >= .255f and < .30f && !Wet)
            {
                switch (a.kind)
                {
                    case K.Caretaker: return new Duty(V(-4, -3), V(-6, -3), NpcAction.Watch, K.Baker);
                    case K.Baker: return new Duty(V(-6, -3), V(-4, -3), NpcAction.Watch, K.Caretaker);
                    case K.Porter: return new Duty(M(5, 0), M(7, 0), NpcAction.Watch, K.Artisan);
                    case K.Artisan: return new Duty(M(7, 0), M(5, 0), NpcAction.Watch, K.Porter);
                    case K.Salvager: return new Duty(Y(0, 1), Y(2, 1), NpcAction.Watch, K.Archivist);
                    case K.Archivist: return new Duty(Y(2, 1), Y(0, 1), NpcAction.Watch, K.Salvager);
                }
            }

            bool opening = phase < .144f, closing = phase > .454f;
            int round = (int)(phase * 48) + day;
            int side = (round & 1) == 0 ? -1 : 1;
            switch (a.kind)
            {
                case K.Caretaker:
                    if (opening || closing) return new Duty(V(6, -6), V(5, -6));
                    int crop = side * (4 + round / 2 % 5);
                    return new Duty(V(crop, 0), V(crop, -1));
                case K.Baker:
                    return opening || closing || Wet ? new Duty(V(-6, -6), V(-7, -6)) :
                        phase < .3f ? new Duty(V(-6, -3), V(-6, 0)) : new Duty(V(-5, 0), V(-5, -1));
                case K.Lamptender:
                    // Each tender stays in their own town between maintenance rounds.
                    return new Duty(a.Home, Offset(a.Home, -1, 0, side));
                case K.Artisan:
                    return opening || closing ? new Duty(M(10, 10), M(9, 10)) :
                        new Duty(M(7 + side, 0), M(7, 1));
                case K.Porter:
                    if (opening || closing) return new Duty(M(-10, -10), M(-11, -10));
                    return side < 0 ? new Duty(M(-7, 0), M(-7, 1)) : new Duty(M(-1, 11), M(-2, 10));
                case K.Pondkeeper:
                    int plank = opening ? 4 : closing ? 8 : 5 + round % 3;
                    return new Duty(L(plank - 6, 0), L(plank - 6, 1));
                case K.Netmender:
                    if (Wet || closing) return new Duty(M(7, 0), M(7, 1));
                    int line = opening ? -6 : -5 + round % 3;
                    return new Duty(M(10, line), M(11, line));
                case K.Mason:
                    return opening || closing ? new Duty(Y(-2, -1), Y(-3, -1)) :
                        new Duty(Y(side, -1), Y(side, -2));
                case K.Salvager:
                    return opening || closing ? new Duty(Y(2, -2), Y(1, -2)) :
                        new Duty(Y(3, side + 3), Y(4, side + 3));
                case K.Archivist:
                    return opening || closing ? new Duty(Y(2, 2), Y(2, 1)) :
                        new Duty(Y(-2, side + 1), Y(-3, side + 1));
                default: return new Duty(a.Home, a.Home, NpcAction.Idle);
            }
        }

        void WorkShift(NpcActor a, bool near, bool fleeing, BlockPosition refuge)
        {
            var task = fleeing ? new Duty(refuge, a.Feet, NpcAction.Warn) : Assignment(a);
            // Only a small, reachable work area counts. If the player has
            // blocked it, wait or try a clear neighbour instead of miming work.
            var goal = task.Station;
            int best = int.MaxValue;
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                var cell = Offset(task.Station, dx, 0, dz);
                if (reservations.ContainsKey(cell) || cell != a.Feet && occupied.Contains(cell) ||
                    !nav.Walkable(cell) || cell == task.Focus && !fleeing && cell != task.Station) continue;
                int score = 8 * (dx * dx + dz * dz) + Math.Min(7, Distance2(task.Focus, cell));
                if (cell == a.intent) score -= 3;
                if (a.stuck > 2 && cell == a.intent) score += 24;
                if (score >= best) continue;
                goal = cell;
                best = score;
            }
            if (best == int.MaxValue)
            {
                RecordDuty(a, DutyReason.WorkstationOccupied, task.Station);
                a.action = fleeing ? NpcAction.Warn : NpcAction.Idle;
                a.nextMove = now + 28;
                return;
            }
            reservations[goal] = a.id;
            a.intent = goal;
            if (!near && !NearAny(goal, NpcCatalog.UnseenRadius) && Distance2(a.Feet, goal) > 9)
                Relocate(a, goal, 0);

            if (a.Feet != goal)
            {
                if (!fleeing && (Distance2(a.Feet, goal) > 16 || a.stuck >= 2) && Commute(a, goal)) return;
                // Porters and bakers carry their goods between buildings in daylight.
                var gait = !fleeing && !Wet && a.kind is K.Porter or K.Baker && task.Action != NpcAction.Rest
                    ? NpcAction.Carry : NpcAction.Walk;
                var outcome = TryMove(a, goal, gait, fleeing ? 8 : 12);
                if (outcome == NpcNavigation.RouteResult.Deferred) return;
                if (outcome != NpcNavigation.RouteResult.Step)
                {
                    RecordDuty(a, DutyReason.Obstructed, goal);
                    a.action = fleeing ? NpcAction.Warn : NpcAction.Idle;
                    a.facing = (byte)Facing(a.Feet, goal, a.facing);
                    a.nextMove = Math.Max(a.nextMove, now + 8 + a.id % 5);
                }
                return;
            }

            a.action = task.Action;
            a.facing = (byte)Facing(a.Feet, task.Focus, a.facing);
            a.nextMove = now + 20 + a.id % 9;
            if (!task.Colleague.HasValue)
            {
                if (task.Action == NpcAction.Watch && !fleeing && !Pastime(a, goal))
                {
                    // Stagger short upkeep between shifts, without forging a
                    // production batch or taking a worker away from a real job.
                    if (!Wet && now - a.lastMoved >= 30 * SimulationTime.TicksPerSecond &&
                        (now / SimulationTime.TicksPerSecond + a.id * 13L) % 60 < 7 && !sites.IsPublicEntrance(a.Feet))
                    {
                        if (a.kind is K.Pondkeeper or K.Netmender && FindWater(a.Feet, out var pool))
                        {
                            a.action = NpcAction.Fish;
                            a.facing = (byte)Facing(a.Feet, pool, a.facing);
                        }
                        else a.action = a.kind is K.Archivist or K.Salvager or K.Porter ? NpcAction.Read : NpcAction.Sweep;
                        return;
                    }
                    // Between batches a worker may have neither a partner nor
                    // supplies. Keep the real idle interval distinct from a
                    // lookout or an active, ingredient-backed workshop task.
                    a.action = NpcAction.Idle;
                    var eye = Offset(a.Feet, 0, 1, 0);
                    for (int turn = 0; turn < 8; turn++)
                    {
                        byte facing = (byte)((a.facing + turn) % 8);
                        NpcFootprint.Heading(facing, out int x, out int z);
                        if (!nav.Clear(eye, Offset(eye, 2 * x, 0, 2 * z))) continue;
                        a.facing = facing;
                        break;
                    }
                }
                return;
            }
            foreach (var other in actors)
            {
                if (other.kind != task.Colleague || Distance2(other.Feet, a.Feet) > 9 ||
                    Distance2(other.Feet, task.Focus) > 2 || !nav.Clear(Offset(a.Feet, 0, 1, 0), Offset(other.Feet, 0, 1, 0))) continue;
                a.facing = (byte)Facing(a.Feet, other.Feet);
                DeliverSupplies(a, other);
                // The listener pauses and looks at the speaker. Alternate
                // every three seconds, with the same clock on both sides.
                bool speak = (now / 60 & 1) == 0;
                a.action = speak == (a.id < other.id) ? NpcAction.Talk : NpcAction.Watch;
                a.nextMove = now + Period;
                break;
            }
        }
    }
}
