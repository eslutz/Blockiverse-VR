using System;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;
using static Blockiverse.Npc.NpcQuestMarkers;

namespace Blockiverse.Npc
{
    // Only the local journal sees this invitation. The save holds completed
    // milestones, never an unfinished walk, an appointment or a reserved meal.
    public readonly struct NpcVisit
    {
        public readonly NpcKind Host;
        public readonly NpcRequest Activity;
        public readonly BlockPosition At;
        public readonly int Members;
        public readonly long Until;
        public bool Active => Members != 0;
        public bool Shared => Active && Activity != NpcRequest.Outing;
        public bool Includes(NpcKind kind) => Active && kind.Named() && (Members & (1 << kind.ProfileIndex())) != 0;

        internal NpcVisit(NpcKind host, NpcRequest activity, int members, BlockPosition at, long until)
        {
            Host = host; Activity = activity; Members = members; At = at; Until = until;
        }

        // Keep one bit per kind of shared experience. No repeatable rewards.
        public const int MilestoneMask = (1 << 7) - 1;
        internal int Milestone => Activity switch
        {
            NpcRequest.Meal => 2, NpcRequest.Walk => 4, NpcRequest.Garden => 8,
            NpcRequest.Celebrate => 16, NpcRequest.Excursion => 32,
            NpcRequest.Outing => Host == NpcKind.Della ? 64 : 1,
            _ => 0
        };

        public string Title => Activity switch
        {
            NpcRequest.Meal => "Share the bread", NpcRequest.Walk => "Walk together",
            NpcRequest.Garden => "Tend the garden", NpcRequest.Celebrate => "Raise a toast",
            NpcRequest.Excursion => "Explore together", _ => ResidentProfile.For(Host).Experience
        };

        public string Moment => Activity switch
        {
            NpcRequest.Meal => "Break bread", NpcRequest.Walk => "Look back",
            NpcRequest.Garden => "Make room for roots", NpcRequest.Celebrate => "Raise a toast",
            NpcRequest.Excursion => "Listen together", _ => Host switch
            {
                NpcKind.Nell => "Take her hand", NpcKind.Bram => "Hold the catch",
                NpcKind.Iri => "Mark the passage", NpcKind.Della => "Offer your palm",
                NpcKind.Clara => "Turn the pendant", NpcKind.Kate => "Take the watch",
                NpcKind.Mara => "Pull up a seat", NpcKind.Owen => "Pass the stew",
                NpcKind.Tess => "Set the cuttings", _ => "Watch the sunset"
            }
        };

        public static string Memories(NpcKind kind, int milestones)
        {
            if (milestones == 0) return "";
            var notes = new System.Text.StringBuilder("\n\nShared moments");
            if ((milestones & 1) != 0)
                notes.Append("\n• ").Append(ResidentProfile.For(kind == NpcKind.Della ? NpcKind.Clara : kind).Experience);
            if ((milestones & 64) != 0) notes.Append("\n• ").Append(ResidentProfile.For(NpcKind.Della).Experience);
            if ((milestones & 2) != 0) notes.Append("\n• A meal shared");
            if ((milestones & 4) != 0) notes.Append("\n• A walk together");
            if ((milestones & 8) != 0) notes.Append("\n• Time in the garden");
            if ((milestones & 16) != 0) notes.Append("\n• A celebration");
            if ((milestones & 32) != 0) notes.Append("\n• An excursion");
            return notes.ToString();
        }
    }

    public sealed partial class NpcSimulation
    {
        string visitor;

        NpcResult BeginVisit(NpcActor actor, NpcPlayer player, NpcProfile profile, NpcRequest activity,
            int members, string line)
        {
            if (profile.visit.Active) return WaitForVisit(actor);
            int present = 0;
            foreach (var guest in actors)
                if (guest.kind.Named() && !guest.following) present |= Mask(guest.kind);
            if ((members & present) != members) return WaitForVisit(actor);

            var destination = MeetAt(actor, activity);
            if (!nav.FindFloor(destination, 3, out var at)) return WaitForVisit(actor);
            var visit = new NpcVisit(actor.kind, activity, members, at, now + 4 * 60 * WorldConstants.TicksPerSecond);
            residentNav.StartMeeting(at);
            profile.visit = visit;
            visitor = player.Key;
            foreach (var guest in actors)
            {
                if (!visit.Includes(guest.kind)) continue;
                guest.activity = activity;
                guest.activityUntil = visit.Until;
                guest.activityPlayer = visitor;
                ChangeDuty(guest, DutyReason.Visit, visit.At);
            }
            return NpcResult.Yes(line, detail: visit.Title + "  " + visit.At);
        }

        BlockPosition MeetAt(NpcActor host, NpcRequest activity)
        {
            // A small, edited world may have no landmarks. Keep the meeting
            // near the host in that case. Never invent a route inside water.
            if (sites.Landmarks.Count == 0) return host.Feet;
            if (activity == NpcRequest.Meal) return Offset(inn, 0, 0, 3);
            if (activity == NpcRequest.Garden) return Offset(village, 0, 0, 3);
            if (activity == NpcRequest.Walk) return Marker(camp, NpcQuest.Sundown, 1);
            if (activity == NpcRequest.Celebrate) return market;
            if (activity == NpcRequest.Excursion) return landing;
            if (host.kind == NpcKind.Kate)
            {
                var stop = NearestSafe(host.Feet);
                return Offset(stop, 0, 0, Distance2(host.Feet, Offset(stop, 0, 0, 5)) > 16 ? 5 : -5);
            }
            return host.kind switch
            {
                NpcKind.Nell => Marker(camp, NpcQuest.Sundown, 2),
                NpcKind.Iri => cellar == default ? yard : cellar,
                NpcKind.Della => Offset(village, -5, 0, 0),
                NpcKind.Mara => Offset(inn, 1, 0, 3),
                NpcKind.Owen => Offset(inn, -1, 0, 5),
                NpcKind.Tess => landing, NpcKind.Ben => dock,
                _ => host.Home
            };
        }

        void EndVisit(NpcActor member, string reason)
        {
            member.activityUntil = 0;
            member.activityPlayer = null;
            member.activity = default;
            ChangeDuty(member, reason, member.Home);
        }

        void CancelVisit(NpcProfile profile, string reason = DutyReason.Cancelled)
        {
            if (!profile.visit.Active) return;
            foreach (var member in actors)
            {
                if (!profile.visit.Includes(member.kind) || member.activityPlayer != profile.key) continue;
                EndVisit(member, reason);
            }
            profile.visit = default;
            visitor = null;
        }

        bool VisitValid(NpcProfile p)
        {
            var v = p.visit;
            if (!v.Active || now >= v.Until || v.Shared && v.Members != p.group) return false;
            foreach (var person in actors)
            {
                if (!v.Includes(person.kind)) continue;
                var s = p.Feelings(person.kind);
                if (s.stage < Courtship.Dating || s.Standing < Bond.Friendly || s.lastDate == day ||
                    v.Shared && !CanJoin(person.kind, s)) return false;
            }
            return true;
        }

        void CheckVisit()
        {
            if (visitor == null) return;
            residentNav.MeetingBudget();
            var p = profiles[visitor];
            if (players.Count == 1 && players[0].Key == visitor && players[0].Adult && VisitValid(p)) return;
            CancelVisit(p, DutyReason.Interrupted);
            ProfileChanged?.Invoke(p.key);
        }

        bool VisitReady(NpcVisit visit, NpcPlayer player, NpcProfile profile)
        {
            if (!VisitValid(profile) || Distance2(visit.At, player.Feet) > 16) return false;
            int present = 0;
            foreach (var member in actors)
                if (visit.Includes(member.kind) && member.activityPlayer == player.Key &&
                    Distance2(member.Feet, visit.At) <= 25 &&
                    nav.Clear(Offset(member.Feet, 0, 1, 0), Offset(player.Feet, 0, 1, 0)))
                    present |= Mask(member.kind);
            return present == visit.Members;
        }

        static NpcAction MomentPose(NpcKind kind, NpcRequest activity) => activity switch
        {
            NpcRequest.Celebrate => NpcAction.Celebrate,
            NpcRequest.Garden or NpcRequest.Meal => NpcAction.Work,
            NpcRequest.Outing => kind switch
            {
                NpcKind.Nell or NpcKind.Iri => NpcAction.Guide,
                NpcKind.Bram or NpcKind.Clara or NpcKind.Della or NpcKind.Tess or NpcKind.Owen => NpcAction.Work,
                NpcKind.Kate => NpcAction.Celebrate, _ => NpcAction.Talk
            },
            _ => NpcAction.Talk
        };

        // On a one-block bridge, two schedules can otherwise wait on each
        // other forever. Passersby and free grazers step onto the verge
        // before backing up. Never displace a player, pet, young animal,
        // someone in conversation or anyone reacting to a threat.
        readonly BlockPosition[] yieldPath = new BlockPosition[7];

        bool MakeRoom(BlockPosition from, BlockPosition at, NpcVisit visit, int depth)
        {
            if (depth == 0) yieldPath[0] = from;
            if (depth >= yieldPath.Length - 1 || (visit.Active && at == visit.At)) return false;
            if (reservedBodies.Contains(at)) return false;
            for (int i = 0; i <= depth; i++)
                if (yieldPath[i] == at) return false;
            yieldPath[depth + 1] = at;
            foreach (var actor in actors)
            {
                if (actor.Feet != at) continue;
                bool seated = actor.activityPlayer == visitor && visit.Includes(actor.kind) && AtTable(at, visit);
                bool grazing = actor.kind.Animal() &&
                    !actor.stay && !actor.young && !actor.fleeing && actor.feeds == 0 && string.IsNullOrEmpty(actor.owner) &&
                    actor.action != NpcAction.Retreat;
                if (!(actor.kind.Named() || actor.kind.Worker() || grazing) || actor.following ||
                    actor.activityPlayer != null && !seated || actor.lastMoved == now ||
                    actor.action is NpcAction.Warn or NpcAction.Recover || actor.furniture != 0 ||
                    (actor.action == NpcAction.Talk && actor.talkUntil > now)) return false;
                if (grazing && actor.kind.Motion() != NpcMotion.Walk)
                {
                    var motion = actor.kind.Motion();
                    if (motion is not (NpcMotion.Fly or NpcMotion.FreshBank or NpcMotion.BrineBank or NpcMotion.Shorebird)) return false;
                    // A roosting bird can lift off. Shore species step only
                    // into their connected water or onto another valid bank.
                    for (int i = 0; i < 6; i++)
                        if (nav.Neighbor(at, (i + 4) % 6, motion, out var to) && !occupied.Contains(to) &&
                            (!visit.Active || to != visit.At))
                        {
                            if (StepTo(actor, to, NpcAction.Walk, 12, yielding: true)) return true;
                        }
                    return false;
                }
                // Yielding follows the same door rules as walking. A guest in
                // one leaf of a paired entrance can open its neighbour to
                // let a group pass. Grazers still need an open route.
                var passage = grazing ? nav : residentNav;
                int dx = at.X - from.X, dz = at.Z - from.Z;
                // Prefer an empty verge. The second pass can ask the next
                // walker to yield, including around a bend on a narrow bridge.
                for (int pass = 0; pass < 2; pass++)
                for (int turn = 0; turn < 3; turn++)
                {
                    int x = turn == 0 ? -dz : turn == 1 ? dz : dx;
                    int z = turn == 0 ? dx : turn == 1 ? -dx : dz;
                    if (!passage.Step(at, x, z, out var side) || (visit.Active && side == visit.At)) continue;
                    // A guest who has arrived may shuffle along the table
                    // without losing sight of the host or leaving speech range.
                    if (seated && !AtTable(side, visit)) continue;
                    if (occupied.Contains(side) && (pass == 0 || !MakeRoom(at, side, visit, depth + 1))) continue;
                    if (StepTo(actor, side, NpcAction.Walk, 24, yielding: true)) return true;
                }
                return false;
            }
            return false;
        }

        bool AtTable(BlockPosition feet, NpcVisit visit) =>
            Distance2(feet, visit.At) <= (visit.Shared ? 9 : 4) &&
            nav.Clear(Offset(feet, 0, 1, 0), Offset(visit.At, 0, 1, 0));

        bool VisitRoutine(NpcActor member, bool near)
        {
            if (member.activityPlayer == null) return false;
            if (member.activityUntil <= now || !FindPlayer(member.activityPlayer, out var guest) ||
                !EligibleSolo(guest) || !profiles.TryGetValue(guest.Key, out var profile) ||
                profile.Feelings(member.kind).stage < Courtship.Dating)
            {
                EndVisit(member, member.activityUntil <= now ? DutyReason.Completed : DutyReason.Interrupted);
                return false;
            }
            if (now < member.nextMove) return true;
            // A threat interrupts the moment without cancelling the visit.
            if (Threatened(member))
            {
                RecordDuty(member, DutyReason.Suspended, member.Feet);
                member.action = NpcAction.Warn;
                member.nextMove = now + 8;
                return true;
            }
            var visit = profile.visit;
            if (visit.Includes(member.kind))
            {
                RecordDuty(member, DutyReason.Visit, visit.At);
                if (!near && !NearAny(visit.At, 48) && Distance2(member.Feet, visit.At) > 25)
                    Relocate(member, visit.At, 3);
                if (!AtTable(member.Feet, visit))
                {
                    int pace = member.kind == NpcKind.Kate ? 5 : 7;
                    bool open = residentNav.TowardMeeting(member.Feet, occupied, out var step, out var blocked);
                    if (!open && blocked != member.Feet && MakeRoom(member.Feet, blocked, visit, 0))
                    {
                        step = blocked;
                        open = true;
                    }
                    if (open && StepTo(member, step, NpcAction.Guide, pace)) return true;
                    if (Move(member, RoadWaypoint(member.Feet, visit.At), NpcAction.Guide, pace)) return true;
                }
                member.action = NpcAction.Watch;
            }
            else member.action = MomentPose(member.kind, member.activity);
            member.facing = (byte)Facing(member.Feet, guest.Feet, member.facing);
            member.nextMove = now + 8;
            return true;
        }
    }
}
