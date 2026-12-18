using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using static Blockiverse.Npc.NpcNavigation;
using I = Blockiverse.Survival.ItemId;
using K = Blockiverse.Npc.NpcKind;
using S = Blockiverse.WorldGen.SettlementFurnishings;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        // Player station slots have priority. An interrupted NPC batch keeps
        // its own reserved ingredients until the same post is usable again.
        public Func<BlockPosition, bool> StationInUse { get; set; }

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
                RecordDuty(nell, "greet_kate", kate.Feet);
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
                RecordDuty(nell, "check_lights", mark);
                return true;
            }
            var stand = mark;
            if (!nav.Walkable(mark) || occupied.Contains(mark))
                stand = Offset(mark, -1, 0, 0);
            if (nav.Walkable(stand) && !occupied.Contains(stand))
            {
                if (Commute(nell, stand))
                {
                    if (nell.action == NpcAction.Walk) RecordDuty(nell, "inspect_path", stand);
                    return true;
                }
                if (roads.RouteBusy)
                {
                    nell.action = NpcAction.Watch;
                    return true;
                }
            }
            // Do not let a demolished or unreachable path prevent indoor work.
            nell.workbench.SkipInspection = true;
            return PauseJob(nell, "route_blocked", mark);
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
            else if (reason is "route_blocked" or "supplies_missing") job.RetryWork = now + 160;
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
                if (world.Bounds.Contains(p) && world.GetBlock(p) == BlockRegistry.MendBench &&
                    nav.Clear(feet, p)) return true;
            }
            return false;
        }

        bool HasFixture(S.Post post) => post.Locate(sites, out var p) && world.Bounds.Contains(p) &&
            world.GetBlock(p) == post.Block && !ResidentUsing(p);

        bool WorkshopShift(NpcActor a, bool rest, bool evening)
        {
            var job = a.workbench;
            if (job == null || Storm || a.kind == K.Kate || job.Completed >= 2 ||
                a.kind == K.Porter && job.Completed == 1 ||
                (a.kind == K.Lamptender ? phase is >= .69f and < .96f : rest) ||
                evening && Partners(a.kind) || a.kind == K.Ben && phase < .31f ||
                a.kind == K.Owen && phase is >= .1f and < .21f ||
                a.kind.Worker() && phase is >= .255f and < .30f ||
                job.Completed == 1 && phase < (a.kind == K.Lamptender ? .48f : .34f))
                return false;
            var post = job.Trade.Post;
            if (!post.Locate(sites, out var target) || !world.Bounds.Contains(target)) return false;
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
            if (StationInUse?.Invoke(target) == true || ResidentUsing(target))
                return PauseJob(a, "workstation_occupied", target);
            if (world.GetBlock(target) != post.Block ||
                a.kind == K.Clara && !HasFixture(S.CoolingShelf) ||
                a.kind == K.Bram && !HasFixture(S.Repairs) ||
                a.kind is K.Mara or K.Owen && !HasFixture(S.Pantry) ||
                a.kind == K.Baker && !HasFixture(S.Mill) ||
                a.kind == K.Porter && !HasFixture(S.LoadingTable) ||
                a.kind == K.Nell && !HasFixture(S.WickRack))
                return PauseJob(a, "fixture_missing", target);
            if (!job.Equipped()) return PauseJob(a, "supplies_missing", target);

            // Approach from a walkable side without ever teleporting into
            // a walled-off workshop, even if nobody is watching.
            var baseCell = a.kind == K.Lamptender ? Offset(target, 0, -2, 0) : target;
            var best = int.MaxValue;
            var goal = a.Feet;
            int approach = 0;
            for (int side = 1; side <= 4; side++)
            {
                var p = RestPlace.At(baseCell, side);
                if (!nav.Walkable(p) || p != a.Feet && occupied.Contains(p) ||
                    reservations.TryGetValue(p, out int owner) && owner != a.id ||
                    !nav.Clear(p, baseCell)) continue;
                int score = Distance2(a.Feet, p);
                // A walkable floor behind a partition may be unreachable. Try
                // another side on the next round before circling back here.
                if (side == job.FailedSide && p != a.Feet) score = int.MaxValue - 1;
                if (score >= best) continue;
                best = score;
                goal = p;
                approach = side;
            }
            if (best == int.MaxValue) return PauseJob(a, "workstation_occupied", target);
            if (job.WorkerBlocker is "fixture_missing" or "workstation_occupied") job.WorkerBlocker = null;
            if (a.Feet != goal)
            {
                if (a.kind == K.Nell && job.Duty == "check_lights" &&
                    sites.IsPublicEntrance(Offset(a.Feet, 0, 0, 1)) &&
                    !residentNav.Step(a.Feet, 0, 1, out _))
                    return PauseJob(a, "entrance_blocked", Offset(a.Feet, 0, 0, 1));
                string route = job.Duty is "entrance_blocked" or "alternate_route" ? "alternate_route" : "to_station";
                if (Commute(a, goal))
                {
                    if (a.action == NpcAction.Walk) RecordDuty(a, route, goal);
                    else if (a.action == NpcAction.Idle)
                    {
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
                    job.FailedSide = approach;
                    return PauseJob(a, "route_blocked", goal);
                }
                a.action = NpcAction.Watch;
                return true;
            }

            StationProximity.TryGetStationForBlock(post.Block, out var station);
            int elapsed = a.action == NpcAction.Work && job.LastWork >= 0
                ? (int)Math.Min(64L, now - job.LastWork) : 0;
            int before = job.Completed;
            bool working = job.Work(station, elapsed);
            if (!working) return PauseJob(a, "supplies_missing", target);
            job.FailedSide = 0;
            job.WorkerBlocker = null;
            if (a.kind is K.Bram or K.Clara)
                a.workVisual = (byte)(job.Completed > before ? 192 : 64);
            job.LastWork = now;
            a.action = NpcAction.Work;
            a.facing = (byte)Facing(a.Feet, target);
            a.nextMove = now + (job.Completed == before ? Period : 48);
            RecordDuty(a, "work", target);
            return true;
        }

        // The delivery conversations are already gated on proximity and line
        // of sight. Transfer once on the host, even if the two take many turns.
        static void DeliverSupplies(NpcActor sender, NpcActor recipient)
        {
            var job = sender.workbench;
            if (job.HandedOff || job.Completed == 0) return;
            switch (sender.kind, recipient.kind)
            {
                case (K.Caretaker, K.Baker): job.Deliver(recipient.workbench, I.GrainBundle, 2); break;
                case (K.Porter, K.Artisan): job.Deliver(recipient.workbench, I.WorkPlank, 8); break;
                case (K.Salvager, K.Archivist): job.Deliver(recipient.workbench, I.InkrootStem, 1); break;
            }
        }
    }
}
