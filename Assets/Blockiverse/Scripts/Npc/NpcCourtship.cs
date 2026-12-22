using System;
using Blockiverse.Survival;
using static Blockiverse.Npc.NpcNavigation;
using static Blockiverse.Npc.NpcWhereabouts;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        static int Mask(NpcKind resident) => 1 << resident.ProfileIndex();
        static bool Partners(NpcKind kind) => kind is NpcKind.Clara or NpcKind.Della;

        // The latest platform decision and the actual simulation audience both
        // have to agree. Never resume private content from a save or a stale key.
        bool EligibleSolo(NpcPlayer player) => player.Adult && players.Count == 1 &&
            players[0].Adult && players[0].Key == player.Key;

        static bool PairReady(NpcProfile p) =>
            p.Done(NpcQuest.Lanterns) && !p.Feelings(NpcKind.Clara).friendsOnly &&
            !p.Feelings(NpcKind.Della).friendsOnly;

        void EndPath(NpcProfile p, NpcKind resident)
        {
            int leaving = Mask(resident);
            if (Partners(resident)) leaving |= Mask(NpcKind.Clara) | Mask(NpcKind.Della);
            if ((p.visit.Members & leaving) != 0) CancelVisit(p);
            if ((p.proposed & leaving) != 0) p.proposed = p.consent = 0;
            p.group &= ~leaving;
            if ((p.group & (p.group - 1)) == 0) p.group = 0;
            foreach (var kind in NpcCatalog.Residents)
            {
                var state = p.Feelings(kind);
                if ((leaving & Mask(kind)) != 0)
                {
                    state.stage = state.Standing >= Bond.Friendly ? Courtship.Friendship : Courtship.Acquaintance;
                    state.agreement = Agreement.None;
                    state.jealousy = state.interest = 0;
                    state.friendsOnly = true;
                    state.disclosed = 0;
                }
                else if (state.agreement == Agreement.Group && p.group == 0)
                {
                    state.stage = Courtship.Dating;
                    state.agreement = Agreement.None;
                }
                state.disclosed &= ~leaving;
            }
            foreach (var actor in actors)
                if (actor.activityPlayer == p.key && actor.kind.Named() &&
                    ((leaving & Mask(actor.kind)) != 0 || (actor.activity != NpcRequest.Outing && p.group == 0)))
                {
                    actor.activityUntil = 0;
                    actor.activityPlayer = null;
                }
        }

        // A resident can withdraw their own vote or end a relationship.
        // They do not have to wait for the player to ask. No additional score
        // penalty is applied, and neither path edits the resident pair stories.
        void Reconsider(NpcProfile profile, NpcKind kind)
        {
            var state = profile.Feelings(kind);
            if (state.stage >= Courtship.Attraction && state.Standing == Bond.Hostile)
                EndPath(profile, kind);
            else if ((profile.consent & Mask(kind)) != 0 && !CanJoin(kind, state))
                profile.consent &= ~Mask(kind);
        }

        internal static bool CanJoin(NpcKind kind, NpcRelationshipState state) =>
            state.stage >= Courtship.Dating && state.Standing >= Bond.CloseFriend &&
            !state.friendsOnly && state.interest >= 45 && state.jealousy < 20 &&
            (ResidentProfile.For(kind).Accepts & Arrangement.Group) != 0;

        NpcResult GroupProposal(NpcKind kind, NpcProfile p, NpcRequest request)
        {
            if (request == NpcRequest.CancelGroup)
            {
                p.proposed = p.consent = 0;
                return NpcResult.Yes(NpcLines.SetAside(kind));
            }
            var applicant = p.Feelings(kind);
            if (!CanJoin(kind, applicant)) return NpcResult.No(NpcLines.DeclineGroup(kind));
            if (request == NpcRequest.ProposeGroup)
            {
                // Changing the roster invalidates every vote, including existing members'.
                p.proposed |= p.group | Mask(kind);
                if (Partners(kind)) p.proposed |= Mask(NpcKind.Clara) | Mask(NpcKind.Della);
                p.consent = 0;
                return NpcResult.Yes(NpcLines.AskEveryone(kind));
            }
            if ((p.proposed & Mask(kind)) == 0 || (p.proposed & (p.proposed - 1)) == 0)
                return NpcResult.No(NpcLines.ChoosePartners(kind));
            foreach (var member in NpcCatalog.Residents)
            {
                var other = p.Feelings(member);
                if (other.agreement == Agreement.Exclusive && member != kind && (p.proposed & Mask(member)) == 0)
                    return NpcResult.No(NpcLines.PriorAgreement(kind));
                if ((p.proposed & Mask(member)) != 0 && !CanJoin(member, other))
                {
                    p.consent = 0;
                    return NpcResult.No(NpcLines.RespectChoice(kind));
                }
            }
            p.consent |= Mask(kind);
            if (p.consent != p.proposed) return NpcResult.Yes(NpcLines.AgreeToGroup(kind));
            if (p.visit.Shared) CancelVisit(p);
            p.group = p.proposed;
            p.proposed = p.consent = 0;
            foreach (var member in NpcCatalog.Residents)
            {
                if ((p.group & Mask(member)) == 0) continue;
                var s = p.Feelings(member);
                s.agreement = Agreement.Group;
                s.stage = Courtship.Partnership;
                s.disclosed |= p.group & ~Mask(member);
                s.SetMood(NpcMood.Delighted, day);
            }
            return NpcResult.Yes(NpcLines.WelcomeGroup(kind));
        }

        NpcResult Romance(NpcActor actor, NpcPlayer player, NpcProfile p, NpcRequest request)
        {
            if (!EligibleSolo(player)) return NpcResult.No(NpcLines.Unavailable(actor.kind));
            var kind = actor.kind;
            var s = p.Feelings(kind);
            var spec = ResidentProfile.For(kind);
            if (request is NpcRequest.Friendly or NpcRequest.Leave)
            {
                EndPath(p, kind);
                return NpcResult.Yes(NpcLines.Friends(kind));
            }
            if (request == NpcRequest.Neutral)
            {
                s.friendsOnly = false;
                return NpcResult.Yes(NpcLines.OpenToMore(kind));
            }
            if (request == NpcRequest.Reassure)
                return s.Apply(kind, Deed.Reassure, day) ? NpcResult.Yes(NpcLines.Reassure(kind)) :
                    NpcResult.No(NpcLines.AtEase(kind));
            if (request == NpcRequest.Disclose)
            {
                foreach (var other in NpcCatalog.Residents)
                    if (kind != other && p.Feelings(other).stage >= Courtship.Dating)
                        LearnAbout(p, kind, other);
                return NpcResult.Yes(NpcLines.Disclose(kind));
            }
            if (request == NpcRequest.CancelGroup) return GroupProposal(kind, p, request);
            if (request == NpcRequest.CancelVisit && p.visit.Includes(kind))
            {
                CancelVisit(p);
                return NpcResult.Yes(NpcLines.SetAside(kind));
            }
            if (s.friendsOnly || s.Standing < Bond.Friendly) return NpcResult.No(NpcLines.PreferFriends(kind));
            if (request == NpcRequest.ProposeGroup || request == NpcRequest.Consent)
                return GroupProposal(kind, p, request);
            if (request == NpcRequest.JoinVisit) return FinishVisit(actor, player, p);
            if (request >= NpcRequest.Meal && request <= NpcRequest.Excursion)
                return SharedActivity(actor, player, p, request);
            if (request == NpcRequest.Outing && s.stage >= Courtship.Dating)
                return SpecialOuting(actor, player, p);
            if (request is NpcRequest.Open or NpcRequest.Exclusive)
            {
                var choice = request == NpcRequest.Open ? Agreement.Open : Agreement.Exclusive;
                var preference = request == NpcRequest.Open ? Arrangement.Open : Arrangement.Exclusive;
                if ((spec.Accepts & preference) == 0)
                    return NpcResult.No(Partners(kind) ? "We make that choice together, the two of us and you." :
                        NpcLines.DeclineArrangement(kind));
                if (s.stage < Courtship.Dating || s.Standing < Bond.CloseFriend || s.interest < 45 ||
                    s.agreement == Agreement.Group || s.jealousy > 10)
                    return NpcResult.No(NpcLines.PromiseLater(kind));
                foreach (var other in p.relationships)
                    if (other != s && (other.agreement == Agreement.Exclusive ||
                        choice == Agreement.Exclusive && other.stage >= Courtship.Dating))
                        return NpcResult.No(NpcLines.HonorPromises(kind));
                s.stage = Courtship.Partnership;
                s.agreement = choice;
                p.consent = p.proposed = 0;
                return NpcResult.Yes(choice == Agreement.Open ? NpcLines.OpenPartners(kind) :
                    NpcLines.ExclusivePartners(kind));
            }
            if (s.lastAdvance == day) return NpcResult.No(NpcLines.TakeTime(kind));
            string line;
            if (request == NpcRequest.Attraction && s.stage == Courtship.Friendship)
            {
                if (Partners(kind) && !p.Done(NpcQuest.Lanterns))
                    return NpcResult.No("Let’s finish our garden walk together first.");
                if (Partners(kind) && !PairReady(p))
                    return NpcResult.No(NpcLines.AllThreeReady);
                s.stage = Courtship.Attraction;
                line = NpcLines.Attraction(kind);
            }
            else if (request == NpcRequest.Flirt && s.stage == Courtship.Attraction)
            {
                s.stage = Courtship.Flirting;
                line = NpcLines.Flirt(kind);
            }
            else if (request == NpcRequest.Date && s.stage == Courtship.Flirting)
            {
                if (Partners(kind))
                {
                    var other = p.Feelings(kind == NpcKind.Clara ? NpcKind.Della : NpcKind.Clara);
                    if (!PairReady(p) || other.stage != Courtship.Flirting || other.Standing < Bond.Friendly ||
                        other.lastAdvance == day) return NpcResult.No(NpcLines.AllThreeReady);
                    other.stage = Courtship.Dating;
                    other.interest = Math.Min(100, other.interest + 15);
                    other.lastAdvance = day;
                }
                s.stage = Courtship.Dating;
                line = NpcLines.Date(kind);
                Witnessed(actor, p);
            }
            else return NpcResult.No(NpcLines.Unavailable(actor.kind));
            s.lastAdvance = day;
            s.interest = Math.Min(100, s.interest + 15);
            s.SetMood(NpcMood.Playful, day);
            return NpcResult.Yes(line);
        }

        void Witnessed(NpcActor actor, NpcProfile p)
        {
            foreach (var observer in actors)
            {
                if (!observer.kind.Named() || observer == actor || Distance2(observer.Feet, actor.Feet) > 36 ||
                    !nav.Clear(Offset(observer.Feet, 0, 1, 0), Offset(actor.Feet, 0, 1, 0))) continue;
                LearnAbout(p, observer.kind, actor.kind);
            }
        }

        void LearnAbout(NpcProfile p, NpcKind observer, NpcKind other)
        {
            var s = p.Feelings(observer);
            if (s.stage < Courtship.Dating) return;
            // A single joint date is one disclosure, even if both partners
            // later discuss it. It cannot cause two jealousy events.
            if (Partners(observer) && Partners(other)) return;
            int news = Partners(other) ? Mask(NpcKind.Clara) | Mask(NpcKind.Della) : Mask(other);
            if ((s.disclosed & news) != 0) return;
            s.disclosed |= news;
            if (s.agreement == Agreement.Open ||
                s.agreement == Agreement.Group && (p.group & Mask(other)) != 0) return;
            s.jealousy = Math.Min(100, s.jealousy + ResidentProfile.For(observer).Jealousy);
            if ((p.proposed & Mask(observer)) != 0) p.consent = 0;
            s.SetMood(NpcMood.Uneasy, day);
            if (s.agreement == Agreement.Exclusive)
            {
                s.BreakAgreement(observer, day);
                s.agreement = Agreement.None;
                s.stage = Courtship.Dating;
            }
            Reconsider(p, observer);
        }

        NpcResult SharedActivity(NpcActor actor, NpcPlayer player, NpcProfile p, NpcRequest request)
        {
            if ((p.group & Mask(actor.kind)) == 0) return NpcResult.No(NpcLines.NoGroup(actor.kind));
            foreach (var member in NpcCatalog.Residents)
                if ((p.group & Mask(member)) != 0 &&
                    (!CanJoin(member, p.Feelings(member)) || p.Feelings(member).lastDate == day))
                    return NpcResult.No(NpcLines.GroupTomorrow(actor.kind));
            if (request == NpcRequest.Meal && player.Bag.CountOf(ItemId.Flatbread) == 0)
                return NpcResult.No(NpcLines.BringBread(actor.kind));
            return BeginVisit(actor, player, p, request, p.group, NpcLines.Gather(actor.kind));
        }

        NpcResult SpecialOuting(NpcActor actor, NpcPlayer player, NpcProfile p)
        {
            var s = p.Feelings(actor.kind);
            if (s.lastDate == day) return NpcResult.No(NpcLines.AnotherDay(actor.kind));
            if (!p.Done(ResidentProfile.For(actor.kind).Quest)) return NpcResult.No(NpcLines.FinishFirst(actor.kind));
            string invitation = actor.kind switch
            {
                NpcKind.Nell when !GardenHours(phase) => "Meet me by the lanterns at dusk.",
                NpcKind.Della when phase >= .3f => "Come help with the morning feed.",
                NpcKind.Kate when !WorldGen.WorldConstants.IsNight(phase) => "Come back for the night patrol.",
                NpcKind.Owen when !Storm => "Come by when the rain or snow gets heavy. I’ll light the fire.",
                NpcKind.Mara when phase < .75f => "Let’s talk after the last guests leave.",
                NpcKind.Ben when !GardenHours(phase) => "Let’s watch the sunset at the landing.",
                _ => null
            };
            if (invitation != null) return NpcResult.No(invitation);
            int members = Mask(actor.kind);
            if (Partners(actor.kind))
            {
                var other = p.Feelings(actor.kind == NpcKind.Clara ? NpcKind.Della : NpcKind.Clara);
                if (!PairReady(p) || other.stage < Courtship.Dating || other.Standing < Bond.Friendly || other.lastDate == day)
                    return NpcResult.No(NpcLines.AllThreeReady);
                members = Mask(NpcKind.Clara) | Mask(NpcKind.Della);
            }
            return BeginVisit(actor, player, p, NpcRequest.Outing, members, NpcLines.MeetFor(actor.kind));
        }

        static NpcResult SpecialOuting(NpcActor actor)
        {
            return NpcResult.Yes(actor.kind switch
            {
                NpcKind.Nell => "Take my hand. I want to show you the path from the other end.",
                NpcKind.Bram => "Hold the catch while I fit the pin. There. That little box opens again.",
                NpcKind.Iri => "A new passage! You get to name it this time.",
                NpcKind.Della => "Hold out your palm. The little one trusts you now.",
                NpcKind.Clara => "Turn the pendant. I caught the color of our garden in there.",
                NpcKind.Kate => "Race you to the watch post. Winner gets to pick tomorrow’s route.",
                NpcKind.Mara => "There’s one story I’ve never told at a crowded table.",
                NpcKind.Owen => "The fire’s good and hot. Pass the stew, will you?",
                NpcKind.Tess => "Two cuttings for a quiet little garden of our own.",
                _ => "Look at that sky. I think the landing can wait until morning."
            });
        }
        static NpcResult WaitForVisit(NpcActor actor) => NpcResult.No(NpcLines.WaitForVisit(actor.kind));

        NpcResult FinishVisit(NpcActor actor, NpcPlayer player, NpcProfile profile)
        {
            var visit = profile.visit;
            if (!visit.Includes(actor.kind) || (!visit.Shared && actor.kind != visit.Host) || !VisitReady(visit, player, profile))
                return WaitForVisit(actor);
            if (visit.Activity == NpcRequest.Meal && !player.Bag.Remove(ItemId.Flatbread, 1))
                return NpcResult.No(NpcLines.BringBread(actor.kind));
            profile.visit = default;
            visitor = null;
            foreach (var member in actors)
            {
                if (!visit.Includes(member.kind)) continue;
                var state = profile.Feelings(member.kind);
                state.lastDate = day;
                state.experiences = Math.Min(10000, state.experiences + 1);
                state.milestones |= visit.Milestone;
                if (!visit.Shared) state.interest = Math.Min(100, state.interest + 8);
                state.SetMood(NpcMood.Delighted, day);
                ChangeDuty(member, DutyReason.Completed, visit.At);
                member.activityUntil = now + 240;
                member.action = MomentPose(member.kind, visit.Activity);
                member.facing = (byte)Facing(member.Feet, player.Feet);
                member.nextMove = now + 20;
                member.restUntil = 0;
            }
            if (!visit.Shared) Witnessed(actor, profile);
            if (visit.Shared) return NpcResult.Yes(NpcLines.GroupMoment(actor.kind, visit.Activity), visit.Activity == NpcRequest.Meal);
            return SpecialOuting(actor);
        }
    }
}
