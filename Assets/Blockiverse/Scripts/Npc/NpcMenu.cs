using System.Collections.Generic;
using Blockiverse.Survival;
using R = Blockiverse.Npc.NpcRequest;
using Group = Blockiverse.Npc.VisitSection;

namespace Blockiverse.Npc
{
    public enum VisitSection { Offers, Talk, More, Kindness, Help, Mend, Feelings, Plans }

    public readonly struct NpcMenuItem
    {
        public readonly VisitSection Section;
        public readonly NpcRequest Request;
        public readonly bool Confirm;

        public NpcMenuItem(VisitSection section, NpcRequest request, bool confirm = false)
        {
            Section = section;
            Request = request;
            Confirm = confirm;
        }
    }

    // The card and the reachability tests consume the same ordered projection of the
    // host's journal. The host still checks distance, stock, trust and timing on submit.
    public static class NpcMenu
    {
        public const int MaxOffers = 3;

        public static bool InVisit(NpcKind kind, NpcProfile p, bool adult) => adult && p.visit.Includes(kind);

        public static NpcRequest? HeldOffer(NpcKind kind, NpcProfile p, ItemId held)
        {
            if (held.IsNone || !kind.Named()) return null;
            if (held == ResidentProfile.For(kind).Gift) return R.Gift;
            if (held != NpcGoods.Supply(kind)) return null;
            return p.Feelings(kind).promiseDue >= 0 ? R.Deliver : R.OfferHelp;
        }

        public static void Resident(NpcKind kind, NpcProfile p, bool adult, bool escorting,
            ItemId held, List<NpcMenuItem> rows)
        {
            rows.Clear();
            if (!kind.Named()) return;
            var spec = ResidentProfile.For(kind);
            var s = p.Feelings(kind);
            int offers = 0;
            void Add(Group group, R request, bool confirm = false) =>
                rows.Add(new NpcMenuItem(group, request, confirm));
            void Offer(R request) => Add(offers++ < MaxOffers ? Group.Offers : Group.More, request);

            Add(Group.Talk, R.Talk);
            if (kind == NpcKind.Mara && s.Standing != Bond.Hostile) Add(Group.More, R.Rumor);
            if (!p.Done(spec.Quest)) Offer(R.Quest);
            if (kind == NpcKind.Nell && p.AwardPending) Offer(R.Everlight);
            if (InVisit(kind, p, adult))
            {
                if (!s.friendsOnly && s.Standing >= Bond.Friendly && (p.visit.Shared || p.visit.Host == kind))
                    Offer(R.JoinVisit);
                Add(Group.Plans, R.CancelVisit, true);
            }
            if (HeldOffer(kind, p, held) is R give) Offer(give);
            if (s.Standing != Bond.Hostile)
            {
                if (kind != NpcKind.Tess || (p.gardenProgress & 1) != 0) Offer(R.Trade);
                if (kind == NpcKind.Mara) Offer(R.Supper);
                if (kind == NpcKind.Owen) Offer(R.Provisions);
                if (kind == NpcKind.Bram) Offer(R.Mend);
            }
            if (kind == NpcKind.Owen && p.Done(NpcQuest.Windows) &&
                (p.stayingAtInn || s.Standing != Bond.Hostile))
                Offer(p.stayingAtInn ? R.CheckOut : R.RestAtInn);
            if (kind is NpcKind.Clara or NpcKind.Della && p.Done(NpcQuest.Home) &&
                p.Done(NpcQuest.Light) && !p.Done(NpcQuest.Lanterns)) Offer(R.Together);
            if (kind == NpcKind.Kate && (escorting || s.Standing >= Bond.Friendly))
                Offer(escorting ? R.Dismiss : R.Invite);

            Add(Group.Kindness, R.Appreciate);
            if (s.met && p.Started(spec.Quest)) Add(Group.Kindness, R.Remember);
            if (s.Standing >= Bond.Friendly) Add(Group.Kindness, R.Confide);
            Add(Group.Help, R.Gift);
            Add(Group.Help, R.OfferHelp);
            if (s.promiseDue >= 0) Add(Group.Help, R.Deliver);
            else if (!s.Experienced(Deed.PromiseKept, s.lastDay) && !s.Experienced(Deed.PromiseBroken, s.lastDay))
                Add(Group.Help, R.Promise);
            if (s.CanGiveSpace) Add(Group.Mend, R.GiveSpace);
            if (s.grievances > 0 || s.affection < 0 || s.jealousy > 0) Add(Group.Mend, R.Apologize);
            if (s.Experienced(Deed.Insult, s.lastDay)) Add(Group.Mend, R.Clarify);
            if (s.grievances > 0 && s.lastApology >= 0) Add(Group.Mend, R.Amends);
            Add(Group.Mend, R.Insult, true);

            if (!adult) return;
            if (p.proposed != 0 && (spec.Accepts & Arrangement.Group) != 0 &&
                (p.proposed & (1 << kind.ProfileIndex())) != 0) Add(Group.Plans, R.CancelGroup, true);
            if (s.friendsOnly)
            {
                Add(Group.Feelings, R.Neutral);
                return;
            }
            // Leave is the legacy relationship-ending request. Closing the card has
            // no request and must never call EndPath on the host.
            if (s.stage >= Courtship.Dating) Add(Group.Feelings, R.Leave, true);
            else Add(Group.Feelings, R.Friendly, true);
            if (s.jealousy > 0) Add(Group.Feelings, R.Reassure);
            if (s.Standing < Bond.Friendly) return;
            if (s.stage == Courtship.Friendship &&
                (kind is not (NpcKind.Clara or NpcKind.Della) || p.Done(NpcQuest.Lanterns)))
                Add(Group.Feelings, R.Attraction);
            if (s.stage == Courtship.Attraction) Add(Group.Feelings, R.Flirt);
            if (s.stage == Courtship.Flirting) Add(Group.Feelings, R.Date);
            if (s.stage < Courtship.Dating) return;
            if (!p.visit.Active && p.Done(spec.Quest)) Add(Group.Feelings, R.Outing);
            if (s.agreement != Agreement.Group && s.Standing >= Bond.CloseFriend && s.interest >= 45 && s.jealousy <= 10)
            {
                if ((spec.Accepts & Arrangement.Exclusive) != 0) Add(Group.Feelings, R.Exclusive, true);
                if ((spec.Accepts & Arrangement.Open) != 0) Add(Group.Feelings, R.Open, true);
            }
            Add(Group.Feelings, R.Disclose);
            if ((spec.Accepts & Arrangement.Group) == 0) return;
            int flag = 1 << kind.ProfileIndex();
            bool canJoin = NpcSimulation.CanJoin(kind, s);
            if (canJoin && (p.proposed & flag) == 0 && (p.group & flag) == 0)
                Add(Group.Plans, R.ProposeGroup);
            if (canJoin && (p.proposed & flag) != 0 && (p.proposed & ~flag) != 0 && (p.consent & flag) == 0)
                Add(Group.Plans, R.Consent, true);
            if (s.agreement != Agreement.Group || p.visit.Active) return;
            Add(Group.Plans, R.Meal);
            Add(Group.Plans, R.Walk);
            Add(Group.Plans, R.Garden);
            Add(Group.Plans, R.Celebrate);
            Add(Group.Plans, R.Excursion);
        }

        public static void Care(in NpcView pet, bool hasFood, List<NpcMenuItem> rows)
        {
            rows.Clear();
            if (!pet.Kind.Domestic() || pet.Tamed && !pet.Mine) return;
            if (hasFood && !pet.Fed) rows.Add(new NpcMenuItem(Group.Offers, R.Feed));
            if (!pet.Tamed) return;
            rows.Add(new NpcMenuItem(Group.Offers, R.Follow));
            rows.Add(new NpcMenuItem(Group.Offers, R.Stay));
            rows.Add(new NpcMenuItem(Group.More, R.Home));
            if (pet.Ready) rows.Add(new NpcMenuItem(Group.More, R.Collect));
            if (pet.Fed && !pet.Young) rows.Add(new NpcMenuItem(Group.More, R.Pair));
        }
    }
}
