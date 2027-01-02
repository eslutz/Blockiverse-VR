using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using static Blockiverse.Npc.NpcNavigation;
using static Blockiverse.Npc.NpcQuestMarkers;
using I = Blockiverse.Survival.ItemId;
using K = Blockiverse.Npc.NpcKind;
using S = Blockiverse.WorldGen.SettlementFurnishings;

namespace Blockiverse.Npc
{
    // Reasons published through DutyChanged. They are labels, not state:
    // control flow keeps its own fields so an interleaved duty cannot drop it.
    public static class DutyReason
    {
        public const string Conversation = "conversation";
        public const string Escort = "escort";
        public const string Visit = "visit";
        public const string Completed = "completed";
        public const string Cancelled = "cancelled";
        public const string Interrupted = "interrupted";
        public const string Suspended = "suspended";
        public const string Threat = "threat";
        public const string WeatherShelter = "weather_shelter";
        public const string Evening = "evening";
        public const string Routine = "routine";
        public const string GreetKate = "greet_kate";
        public const string CheckLights = "check_lights";
        public const string InspectPath = "inspect_path";
        public const string RouteBlocked = "route_blocked";
        public const string Planning = "route_planning";
        public const string Deferred = "route_deferred";
        public const string Obstructed = "route_obstructed";
        public const string WorkstationOccupied = "workstation_occupied";
        public const string FixtureMissing = "fixture_missing";
        public const string SuppliesMissing = "supplies_missing";
        public const string EntranceBlocked = "entrance_blocked";
        public const string AlternateRoute = "alternate_route";
        public const string ToStation = "to_station";
        public const string Work = "work";
        public const string Refuel = "refuel_lantern";
        public const string Sleep = "sleep";
        public const string Meal = "meal";
        public const string OutputFull = "output_full";
        public const string Greeting = "greeting";
    }

    public sealed partial class NpcSimulation
    {
        // Optional host observation only. No new network fields or player HUD.
        public event Action<long, K, string, BlockPosition> DutyChanged;

        void RecordDuty(NpcActor a, string reason, BlockPosition goal)
        {
            if (a.workbench.Duty == reason) return;
            a.workbench.Duty = reason;
            DutyChanged?.Invoke(now, a.kind, reason, goal);
        }

        bool GreetKate(NpcActor nell)
        {
            if (Storm || nell.workbench.GreetedKate || Distance2(camp, nell.Feet) > 64 ||
                !sites.TryFind(WorldGen.WorldSites.Shelter, out _)) return false;
            foreach (var kate in actors)
            {
                if (kate.kind != K.Kate || kate.following || kate.activityPlayer != null ||
                    kate.action is NpcAction.Talk or NpcAction.Recover or NpcAction.Warn ||
                    Distance2(nell.Feet, kate.Feet) > 9 ||
                    !nav.Clear(Offset(nell.Feet, 0, 1, 0), Offset(kate.Feet, 0, 1, 0))) continue;
                nell.workbench.GreetedKate = true;
                nell.facing = (byte)Facing(nell.Feet, kate.Feet);
                nell.action = NpcAction.Celebrate;
                nell.nextMove = now + 20;
                RecordDuty(nell, DutyReason.GreetKate, kate.Feet);
                return true;
            }
            return false;
        }

        // A daylight inspection, never a light placement or quest event. A
        // player may already have filled the marked cell, so look from beside it.
        bool CheckPath(NpcActor nell)
        {
            var mark = Marker(camp, NpcQuest.Sundown, 1);
            if (Distance2(nell.Feet, mark) <= 1 && nell.z <= mark.Z)
            {
                nell.workbench.CheckedPath = true;
                nell.facing = (byte)Facing(nell.Feet, mark, 4);
                nell.action = NpcAction.Guard;
                nell.nextMove = now + 32;
                RecordDuty(nell, DutyReason.CheckLights, mark);
                nell.workbench.CheckingLights = true;
                return true;
            }
            var stand = mark;
            if (!nav.Walkable(mark) || occupied.Contains(mark))
                stand = Offset(mark, -1, 0, 0);
            if (nav.Walkable(stand) && !occupied.Contains(stand))
            {
                if (Commute(nell, stand))
                {
                    if (nell.action == NpcAction.Walk) RecordDuty(nell, DutyReason.InspectPath, stand);
                    return true;
                }
            }
            // Do not let a demolished or unreachable path prevent indoor work.
            nell.workbench.SkipInspection = true;
            return PauseJob(nell, DutyReason.RouteBlocked, mark);
        }

        bool PauseJob(NpcActor a, string reason, BlockPosition focus)
        {
            var job = a.workbench;
            job.LastWork = -1;
            if (a.kind.Worker())
            {
                job.RetryWork = now + 160;
                // Keep the secondary assignment running if nothing changed.
                if (reason == job.WorkerBlocker) return false;
                job.WorkerBlocker = reason;
            }
            else if (reason is DutyReason.RouteBlocked or DutyReason.SuppliesMissing or DutyReason.OutputFull) job.RetryWork = now + 160;
            bool first = job.Duty != reason;
            // Face the problem once, then look out over a safe approach.
            // Workers resume their secondary assignments during the cooldown.
            a.action = first ? NpcAction.Watch : NpcAction.Guard;
            a.facing = (byte)Facing(a.Feet, first ? focus : a.Home, a.facing);
            a.nextMove = now + 16;
            RecordDuty(a, reason, focus);
            return true;
        }

        bool ReachableMendBench(BlockPosition feet)
        {
            if (!nav.Walkable(feet)) return false;
            for (int side = 1; side <= 4; side++)
            {
                var p = RestPlace.At(feet, side);
                if (world.Contains(p) && world.GetBlock(p) == BlockRegistry.MendBench &&
                    nav.Clear(feet, p)) return true;
            }
            return false;
        }

        bool HasFixture(S.Post post) => post.Locate(sites, out var p) && world.Contains(p) &&
            world.GetBlock(p) == post.Block && !ResidentUsing(p);

        bool WorkshopShift(NpcActor a, bool rest, bool evening)
        {
            var job = a.workbench;
            if (job != null && a.kind == K.Lamptender)
            {
                if (rest || Storm) StopRefueling(a);
                else if (ServiceLantern(a)) return true;
            }
            if (job == null || Storm || a.kind == K.Kate || job.Completed >= 2 ||
                a.kind == K.Porter && job.Completed == 1 ||
                rest ||
                evening && Partners(a.kind) || a.kind == K.Ben && phase < .31f ||
                a.kind == K.Owen && phase is >= .1f and < .21f ||
                a.kind.Worker() && phase is >= .255f and < .30f ||
                job.Completed == 1 && phase < (a.kind == K.Lamptender ? .48f : .34f))
                return false;
            var post = job.Job.Post;
            if (!post.Locate(sites, out var target) || !world.Contains(target)) return false;
            if (a.kind == K.Lamptender && job.District.Id != null)
                target = sites.KeeperPostFor(job.District);
            if (now < job.RetryWork)
            {
                if (a.kind.Worker()) return false;
                a.action = NpcAction.Guard;
                a.facing = (byte)Facing(a.Feet, a.Home, a.facing);
                a.nextMove = Math.Min(job.RetryWork, now + 16);
                return true;
            }
            if (a.kind == K.Nell && job.Completed == 0 && !job.CheckedPath && !job.SkipInspection && phase < .18f)
                return CheckPath(a);
            bool activeStation = StationProximity.TryGetActiveStation(world, target, out var station);
            string blocker = StationInUse?.Invoke(target) == true || ResidentUsing(target) ? DutyReason.WorkstationOccupied :
                world.GetBlock(target) != post.Block ||
                a.kind == K.Clara && !HasFixture(S.CoolingShelf) ||
                a.kind == K.Bram && !HasFixture(S.Repairs) ||
                a.kind is K.Mara or K.Owen && !HasFixture(S.Pantry) ||
                a.kind == K.Baker && !HasFixture(S.Mill) ||
                a.kind == K.Porter && !HasFixture(S.LoadingTable) ||
                a.kind == K.Nell && !HasFixture(S.WickRack) ? DutyReason.FixtureMissing :
                post.Block == BlockRegistry.Fireplace && !activeStation ? DutyReason.SuppliesMissing :
                !job.Equipped() ? DutyReason.SuppliesMissing : null;
            // Workers fall back to their rounds at once. A named resident walks to
            // the station first, so the wait reads clearly beside it.
            if (blocker != null && a.kind.Worker()) return PauseJob(a, blocker, target);

            // Approach from a walkable side without ever teleporting into
            // a walled-off workshop, even if nobody is watching.
            var baseCell = a.kind == K.Lamptender ? Offset(target, 0, -2, 0) : target;
            var best = int.MaxValue;
            var goal = a.Feet;
            int approach = 0;
            bool hasAuthoredApproach = post.TryApproach(sites, out var authoredApproach);
            for (int side = 1; side <= 4; side++)
            {
                var p = RestPlace.At(baseCell, side);
                if (!nav.Walkable(p) || p != a.Feet && occupied.Contains(p) ||
                    reservations.TryGetValue(p, out int owner) && owner != a.id ||
                    !nav.Clear(p, baseCell)) continue;
                int score = hasAuthoredApproach && p == authoredApproach ? -1 : Distance2(a.Feet, p);
                // A walkable floor behind a partition may be unreachable. Try
                // another side on the next round before circling back here.
                if (side == job.FailedSide && p != a.Feet) score = int.MaxValue - 1;
                if (score >= best) continue;
                best = score;
                goal = p;
                approach = side;
            }
            if (best == int.MaxValue) return PauseJob(a, DutyReason.WorkstationOccupied, target);
            if (job.WorkerBlocker is DutyReason.FixtureMissing or DutyReason.WorkstationOccupied) job.WorkerBlocker = null;
            if (a.Feet != goal)
            {
                if (a.kind == K.Nell && job.CheckingLights &&
                    sites.IsPublicEntrance(Offset(a.Feet, 0, 0, 1)) &&
                    !residentNav.Step(a.Feet, 0, 1, out _))
                {
                    // One look at the front door per morning, then the alternate route.
                    job.CheckingLights = false;
                    job.Detouring = true;
                    return PauseJob(a, DutyReason.EntranceBlocked, Offset(a.Feet, 0, 0, 1));
                }
                string route = job.Detouring ? DutyReason.AlternateRoute : DutyReason.ToStation;
                if (Commute(a, goal))
                {
                    if (a.action == NpcAction.Walk) RecordDuty(a, route, goal);
                    else if (a.action == NpcAction.Idle)
                    {
                        if (blocker == null) sample.IdleWorkers++;
                        // A sealed building can take several host ticks to
                        // exhaust the search budget. Keep watch while it runs.
                        a.action = NpcAction.Guard;
                        a.facing = (byte)Facing(a.Feet, goal, a.facing);
                    }
                    return true;
                }
                bool blocked = a.commute?.retry > now;
                if (!blocked && Move(a, goal, NpcAction.Walk, 10))
                {
                    RecordDuty(a, route, goal);
                    return true;
                }
                if (blocked || a.stuck >= 3)
                {
                    if (blocker == null) sample.IdleWorkers++;
                    job.FailedSide = approach;
                    return PauseJob(a, DutyReason.RouteBlocked, goal);
                }
                a.action = NpcAction.Watch;
                return true;
            }

            if (blocker != null) return PauseJob(a, blocker, target);
            int elapsed = a.action == NpcAction.Work && job.LastWork >= 0
                ? (int)Math.Min(64L, now - job.LastWork) : 0;
            int before = job.Completed;
            var outcome = job.Work(station, elapsed);
            if (outcome != NpcWorkshop.WorkOutcome.Working)
                return PauseJob(a, outcome == NpcWorkshop.WorkOutcome.OutputFull
                    ? DutyReason.OutputFull : DutyReason.SuppliesMissing, target);
            job.FailedSide = 0;
            sample.Batches += job.Completed - before;
            job.Detouring = job.CheckingLights = false;
            job.WorkerBlocker = null;
            if (a.kind is K.Bram or K.Clara)
                a.workVisual = (byte)(job.Completed > before ? 192 : 64);
            job.LastWork = now;
            a.action = NpcAction.Work;
            a.facing = (byte)Facing(a.Feet, target);
            a.nextMove = now + (job.Completed == before ? Period : 48);
            RecordDuty(a, DutyReason.Work, target);
            return true;
        }

        // The delivery conversations are already gated on proximity and line
        // of sight. Transfer once on the host, even if the two take many turns.
        void DeliverSupplies(NpcActor sender, NpcActor recipient)
        {
            var job = sender.workbench;
            if (job.HandedOff || job.Completed == 0) return;
            switch (sender.kind, recipient.kind)
            {
                case (K.Caretaker, K.Baker): job.Deliver(recipient.workbench, I.GrainBundle, 2); break;
                case (K.Porter, K.Artisan): job.Deliver(recipient.workbench, I.WorkPlank, 8); break;
                case (K.Salvager, K.Archivist): job.Deliver(recipient.workbench, I.InkrootStem, 1); break;
            }
            if (job.HandedOff) sample.Handoffs++;
        }
    }
}
