using System.Collections.Generic;

namespace Blockiverse.Npc
{
    // The pages of a resident's card in the journal. Main is the biography page.
    public enum NpcMenuTopic : byte { Main, Friendship, Help, Repair, Heart, Agreement, Circle, Plans, ConfirmInsult }

    // Which words a button carries. The journal owns the text, so localisation can
    // replace it without touching the rules that decide which buttons exist.
    public enum NpcMenuLabel : byte
    {
        // Services on the biography page.
        Rumors, InnBundle, CheckOut, StayAtInn, TurnIn, AcceptTask, Trade, Mend, GardenWalk, EndTrip, InviteKate,
        // An invitation in progress.
        VisitMoment, CancelVisit,
        // Friendship, help and repair.
        ThankThem, Remember, Confidence, Gift, HelpToday, Deliver, Promise,
        GiveSpace, Apologize, Explain, MakeAmends, Belittle,
        // Feelings, agreements and group plans.
        OpenToInterest, ExpressInterest, Flirt, AskOnDate, SpecialOuting, Reassure, EndRelationship, JustFriends,
        Exclusive, Open, ShareDates, IncludeThem, AskConsent, CancelProposal,
        Meal, Walk, TendGarden, Celebrate, Excursion,
        // Buttons that only turn the page.
        Back, HelpAndGifts, Disagreements, Feelings, Agreements, GroupPlans, Group, BeUnkind
    }

    // One button: either a request for the host, or a page to turn to.
    public readonly struct NpcMenuItem
    {
        public readonly NpcMenuLabel Label;
        public readonly NpcRequest Request;
        public readonly NpcMenuTopic Opens;
        public readonly bool Navigates;

        NpcMenuItem(NpcMenuLabel label, NpcRequest request, NpcMenuTopic opens, bool navigates)
        {
            Label = label; Request = request; Opens = opens; Navigates = navigates;
        }

        public static NpcMenuItem Ask(NpcMenuLabel label, NpcRequest request) => new(label, request, default, false);
        public static NpcMenuItem Go(NpcMenuLabel label, NpcMenuTopic topic) => new(label, default, topic, true);
        public override string ToString() => Navigates ? Label + " → " + Opens : Label + " (" + Request + ")";
    }

    // Decides which buttons the journal offers from what the player's own profile
    // already says. The host still validates every request and answers in character;
    // this only keeps the journal from re-deriving those rules on its own.
    // Every request offered here must not be refused for a profile reason
    // (NpcMenuEditModeTests drives each one through NpcSimulation.Request).
    public static class NpcMenu
    {
        static int Mask(NpcKind resident) => 1 << resident.ProfileIndex();

        // The private pages need an eligible adult playing alone. Without one, a
        // private page falls back to Friendship.
        public static NpcMenuTopic Resolve(NpcMenuTopic topic, bool adult) =>
            !adult && topic is NpcMenuTopic.Heart or NpcMenuTopic.Agreement or NpcMenuTopic.Circle or NpcMenuTopic.Plans
                ? NpcMenuTopic.Friendship : topic;

        // Something to put right. Matches the host's apology rule.
        public static bool NeedsRepair(NpcRelationshipState s) => s.grievances > 0 || s.affection < 0 || s.jealousy > 0;

        // The resident is part of the player's current invitation.
        public static bool InVisit(NpcKind kind, NpcProfile p, bool adult) => adult && p.visit.Includes(kind);

        // The invitation's own buttons. Joining needs the resident in reach; canceling never does.
        public static void Visit(NpcKind kind, NpcProfile p, bool adult, bool present, List<NpcMenuItem> into)
        {
            if (!InVisit(kind, p, adult)) return;
            var visit = p.visit;
            if (present && (visit.Shared || visit.Host == kind))
                into.Add(NpcMenuItem.Ask(NpcMenuLabel.VisitMoment, NpcRequest.JoinVisit));
            into.Add(NpcMenuItem.Ask(NpcMenuLabel.CancelVisit, NpcRequest.CancelVisit));
        }

        // The services a resident in reach offers on their biography page.
        // escorting: Kate is currently on a trip with this player.
        public static void Services(NpcKind kind, NpcProfile p, bool escorting, List<NpcMenuItem> into)
        {
            if (kind == NpcKind.Mara) into.Add(NpcMenuItem.Ask(NpcMenuLabel.Rumors, NpcRequest.Rumor));
            if (kind is NpcKind.Mara or NpcKind.Owen)
                into.Add(NpcMenuItem.Ask(NpcMenuLabel.InnBundle, kind == NpcKind.Mara ? NpcRequest.Supper : NpcRequest.Provisions));
            if (kind == NpcKind.Owen && p.Done(NpcQuest.Windows))
                into.Add(p.stayingAtInn ? NpcMenuItem.Ask(NpcMenuLabel.CheckOut, NpcRequest.CheckOut)
                    : NpcMenuItem.Ask(NpcMenuLabel.StayAtInn, NpcRequest.RestAtInn));
            var story = ResidentProfile.For(kind).Quest;
            if (!p.Done(story))
                into.Add(NpcMenuItem.Ask(p.Started(story) ? NpcMenuLabel.TurnIn : NpcMenuLabel.AcceptTask, NpcRequest.Quest));
            into.Add(NpcMenuItem.Ask(NpcMenuLabel.Trade, NpcRequest.Trade));
            if (kind == NpcKind.Bram) into.Add(NpcMenuItem.Ask(NpcMenuLabel.Mend, NpcRequest.Mend));
            if (kind is NpcKind.Clara or NpcKind.Della && p.Done(NpcQuest.Home) && p.Done(NpcQuest.Light) &&
                !p.Done(NpcQuest.Lanterns))
                into.Add(NpcMenuItem.Ask(NpcMenuLabel.GardenWalk, NpcRequest.Together));
            // Kate goes out only with friends; below Friendly the host always says it is too soon.
            if (kind == NpcKind.Kate && (escorting || p.Feelings(kind).Standing >= Bond.Friendly))
                into.Add(escorting ? NpcMenuItem.Ask(NpcMenuLabel.EndTrip, NpcRequest.Dismiss)
                    : NpcMenuItem.Ask(NpcMenuLabel.InviteKate, NpcRequest.Invite));
        }

        // The buttons of one relationship page, in display order. Resolve the topic first.
        // The first item is always Back. Heart includes the invitation's buttons when
        // the resident is part of it, so the resident must be in reach (present).
        public static void Topic(NpcMenuTopic topic, NpcKind kind, NpcProfile p, bool adult, List<NpcMenuItem> into)
        {
            if (topic == NpcMenuTopic.Main) return;
            var spec = ResidentProfile.For(kind);
            var s = p.Feelings(kind);
            void Ask(NpcMenuLabel label, NpcRequest request) => into.Add(NpcMenuItem.Ask(label, request));
            void Go(NpcMenuLabel label, NpcMenuTopic next) => into.Add(NpcMenuItem.Go(label, next));
            Go(NpcMenuLabel.Back, topic == NpcMenuTopic.Friendship ? NpcMenuTopic.Main : NpcMenuTopic.Friendship);
            switch (topic)
            {
                case NpcMenuTopic.Friendship:
                    Ask(NpcMenuLabel.ThankThem, NpcRequest.Appreciate);
                    if (p.Started(spec.Quest)) Ask(NpcMenuLabel.Remember, NpcRequest.Remember);
                    if (s.Standing >= Bond.Friendly) Ask(NpcMenuLabel.Confidence, NpcRequest.Confide);
                    Go(NpcMenuLabel.HelpAndGifts, NpcMenuTopic.Help);
                    Go(NpcMenuLabel.Disagreements, NpcMenuTopic.Repair);
                    if (adult) Go(NpcMenuLabel.Feelings, NpcMenuTopic.Heart);
                    break;
                case NpcMenuTopic.Help:
                    Ask(NpcMenuLabel.Gift, NpcRequest.Gift);
                    Ask(NpcMenuLabel.HelpToday, NpcRequest.OfferHelp);
                    if (s.promiseDue >= 0) Ask(NpcMenuLabel.Deliver, NpcRequest.Deliver);
                    else Ask(NpcMenuLabel.Promise, NpcRequest.Promise);
                    break;
                case NpcMenuTopic.Repair:
                    if (s.CanGiveSpace) Ask(NpcMenuLabel.GiveSpace, NpcRequest.GiveSpace);
                    if (NeedsRepair(s)) Ask(NpcMenuLabel.Apologize, NpcRequest.Apologize);
                    if (s.Experienced(Deed.Insult, s.lastDay)) Ask(NpcMenuLabel.Explain, NpcRequest.Clarify);
                    if (s.grievances > 0 && s.lastApology >= 0) Ask(NpcMenuLabel.MakeAmends, NpcRequest.Amends);
                    Go(NpcMenuLabel.BeUnkind, NpcMenuTopic.ConfirmInsult);
                    break;
                case NpcMenuTopic.ConfirmInsult:
                    Ask(NpcMenuLabel.Belittle, NpcRequest.Insult);
                    break;
                case NpcMenuTopic.Heart:
                    if (s.friendsOnly)
                    {
                        Ask(NpcMenuLabel.OpenToInterest, NpcRequest.Neutral);
                        break;
                    }
                    // Clara and Della want the garden walk finished first; until then the host refuses.
                    if (s.stage == Courtship.Friendship &&
                        (kind is not (NpcKind.Clara or NpcKind.Della) || p.Done(NpcQuest.Lanterns)))
                        Ask(NpcMenuLabel.ExpressInterest, NpcRequest.Attraction);
                    if (s.stage == Courtship.Attraction) Ask(NpcMenuLabel.Flirt, NpcRequest.Flirt);
                    if (s.stage == Courtship.Flirting) Ask(NpcMenuLabel.AskOnDate, NpcRequest.Date);
                    if (s.stage >= Courtship.Dating)
                    {
                        if (p.visit.Includes(kind)) Visit(kind, p, adult, true, into);
                        else if (!p.visit.Active) Ask(NpcMenuLabel.SpecialOuting, NpcRequest.Outing);
                        Go(NpcMenuLabel.Agreements, NpcMenuTopic.Agreement);
                        if (s.agreement == Agreement.Group && !p.visit.Active) Go(NpcMenuLabel.GroupPlans, NpcMenuTopic.Plans);
                    }
                    if (s.jealousy > 0) Ask(NpcMenuLabel.Reassure, NpcRequest.Reassure);
                    Ask(s.stage >= Courtship.Dating ? NpcMenuLabel.EndRelationship : NpcMenuLabel.JustFriends, NpcRequest.Friendly);
                    break;
                case NpcMenuTopic.Agreement:
                    if ((spec.Accepts & Arrangement.Exclusive) != 0) Ask(NpcMenuLabel.Exclusive, NpcRequest.Exclusive);
                    if ((spec.Accepts & Arrangement.Open) != 0) Ask(NpcMenuLabel.Open, NpcRequest.Open);
                    if ((spec.Accepts & Arrangement.Group) != 0) Go(NpcMenuLabel.Group, NpcMenuTopic.Circle);
                    Ask(NpcMenuLabel.ShareDates, NpcRequest.Disclose);
                    break;
                case NpcMenuTopic.Circle:
                    if ((p.proposed & Mask(kind)) == 0) Ask(NpcMenuLabel.IncludeThem, NpcRequest.ProposeGroup);
                    else Ask(NpcMenuLabel.AskConsent, NpcRequest.Consent);
                    if (p.proposed != 0) Ask(NpcMenuLabel.CancelProposal, NpcRequest.CancelGroup);
                    break;
                case NpcMenuTopic.Plans:
                    Ask(NpcMenuLabel.Meal, NpcRequest.Meal);
                    Ask(NpcMenuLabel.Walk, NpcRequest.Walk);
                    Ask(NpcMenuLabel.TendGarden, NpcRequest.Garden);
                    Ask(NpcMenuLabel.Celebrate, NpcRequest.Celebrate);
                    Ask(NpcMenuLabel.Excursion, NpcRequest.Excursion);
                    break;
            }
        }
    }
}
