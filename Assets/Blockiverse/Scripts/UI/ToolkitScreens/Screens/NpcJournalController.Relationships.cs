using System.Collections.Generic;
using System.Text;
using Blockiverse.Npc;
using Blockiverse.Survival;
using UnityEngine;
using Topic = Blockiverse.Npc.NpcMenuTopic;

namespace Blockiverse.UI
{
    public sealed partial class NpcJournalController
    {
        Topic topic;
        // NpcMenu decides which buttons exist. This file only words them and writes the page.
        readonly List<NpcMenuItem> menu = new();

        void Go(string title, Topic next)
        {
            Choice(options, title, () =>
            {
                CancelStory();
                topic = next;
                connections = false;
                notes.scrollOffset = Vector2.zero;
                line = null;
            });
        }

        // Adds the buttons NpcMenu chose, then empties the list for the next caller.
        void OfferMenu(NpcKind kind, int id)
        {
            foreach (var item in menu)
            {
                string title = MenuText(kind, item.Label);
                if (item.Navigates) Go(title, item.Opens);
                else Command(title, id, item.Request);
            }
            menu.Clear();
        }

        string MenuText(NpcKind kind, NpcMenuLabel label) => label switch
        {
            NpcMenuLabel.Rumors => "Rumors",
            NpcMenuLabel.InnBundle => NpcSimulation.InnBundle(kind, Record).Label,
            NpcMenuLabel.CheckOut => "Check out",
            NpcMenuLabel.StayAtInn => "Stay at inn",
            NpcMenuLabel.TurnIn => "Turn in",
            NpcMenuLabel.AcceptTask => "Accept task",
            NpcMenuLabel.Trade => NpcSimulation.Offer(kind, Record),
            NpcMenuLabel.Mend => "Mend held item",
            NpcMenuLabel.GardenWalk => "Garden walk",
            NpcMenuLabel.EndTrip => "End trip",
            NpcMenuLabel.InviteKate => "Invite Kate",
            NpcMenuLabel.VisitMoment => Record.visit.Moment,
            NpcMenuLabel.CancelVisit => "Cancel visit",
            NpcMenuLabel.ThankThem => "Thank them",
            NpcMenuLabel.Remember => "Remember",
            NpcMenuLabel.Confidence => "A confidence",
            NpcMenuLabel.Gift => "Give " + ItemRegistry.Default.Get(ResidentProfile.For(kind).Gift).Name,
            NpcMenuLabel.HelpToday => "Help today",
            NpcMenuLabel.Deliver => "Deliver " + ItemRegistry.Default.Get(NpcSimulation.Supply(kind)).Name,
            NpcMenuLabel.Promise => "Promise delivery",
            NpcMenuLabel.GiveSpace => "Give space",
            NpcMenuLabel.Apologize => "Apologize",
            NpcMenuLabel.Explain => "Explain",
            NpcMenuLabel.MakeAmends => "Make amends",
            NpcMenuLabel.Belittle => "Belittle their work",
            NpcMenuLabel.OpenToInterest => "Open to interest",
            NpcMenuLabel.ExpressInterest => "Express interest",
            NpcMenuLabel.Flirt => "Flirt",
            NpcMenuLabel.AskOnDate => "Ask on a date",
            NpcMenuLabel.SpecialOuting => "Special outing",
            NpcMenuLabel.Reassure => "Reassure",
            NpcMenuLabel.EndRelationship => "End relationship",
            NpcMenuLabel.JustFriends => "Just friends",
            NpcMenuLabel.Exclusive => "Exclusive",
            NpcMenuLabel.Open => "Open",
            NpcMenuLabel.ShareDates => "Share other dates",
            NpcMenuLabel.IncludeThem => "Include them",
            NpcMenuLabel.AskConsent => "Ask for consent",
            NpcMenuLabel.CancelProposal => "Cancel proposal",
            NpcMenuLabel.Meal => "Meal",
            NpcMenuLabel.Walk => "Walk",
            NpcMenuLabel.TendGarden => "Tend garden",
            NpcMenuLabel.Celebrate => "Celebrate",
            NpcMenuLabel.Excursion => "Excursion",
            NpcMenuLabel.Back => "Back",
            NpcMenuLabel.HelpAndGifts => "Help & gifts",
            NpcMenuLabel.Disagreements => "Disagreements",
            NpcMenuLabel.Feelings => "Feelings",
            NpcMenuLabel.Agreements => "Agreements",
            NpcMenuLabel.GroupPlans => "Group plans",
            NpcMenuLabel.Group => "Group…",
            NpcMenuLabel.BeUnkind => "Be unkind…",
            _ => label.ToString()
        };

        // The invitation's note heads the page whenever its buttons are offered.
        void VisitNote(NpcKind kind)
        {
            var visit = Record.visit;
            if (!NpcMenu.InVisit(kind, Record, LiveAdult())) return;
            string lead = NpcCatalog.Get(visit.Host).Name;
            body.text = visit.Title + "   •   " + Direction(visit.At) +
                "\nFollow the flower marker. Close the journal to let everyone walk there. " +
                (visit.Shared ? "Speak to anyone in the group once you’re together." : "Meet " + lead + " there.") +
                "\n\n" + body.text;
        }

        void VisitActions(NpcKind kind, int id)
        {
            VisitNote(kind);
            NpcMenu.Visit(kind, Record, LiveAdult(), id > 0, menu);
            OfferMenu(kind, id);
        }

        void Relationship(NpcKind kind, int id)
        {
            var spec = ResidentProfile.For(kind);
            var s = Record.Feelings(kind);
            bool adult = LiveAdult();
            topic = NpcMenu.Resolve(topic, adult);
            var gift = ItemRegistry.Default.Get(spec.Gift).Name;
            var need = ItemRegistry.Default.Get(NpcSimulation.Supply(kind)).Name;
            body.text = "Mood   " + s.mood + "\n\n";
            switch (topic)
            {
                case Topic.Friendship:
                    body.text += "Talk about " + spec.Interest + ". A favorite gift is " + gift + ".";
                    break;
                case Topic.Help:
                    body.text += "A little help today costs one " + need +
                        ". A promise means bringing another within two days. Missed promises hurt trust.";
                    break;
                case Topic.Repair:
                    body.text += "Apologize first. Bring one Reed Fiber to help with a repair.";
                    if (s.givingSpace) body.text += "\n\nLet them rest until morning. You can still finish quests and deliver supplies.";
                    if (!NpcMenu.NeedsRepair(s)) body.text += "\n\nThere is nothing to put right.";
                    break;
                case Topic.ConfirmInsult:
                    body.text += "Belittling their work can hurt your friendship.";
                    break;
                case Topic.Heart:
                    body.text += s.stage.ToString() + (s.agreement == Agreement.None ? "" : " · " + s.agreement);
                    if (kind is NpcKind.Clara or NpcKind.Della)
                        body.text += "\n\nClara and Della are life partners. Both must agree to welcome you after the garden walk.";
                    body.text += NpcVisit.Memories(kind, s.milestones);
                    if (!s.friendsOnly && s.stage >= Courtship.Dating)
                    {
                        body.text += "\n\nShared visits   " + s.experiences + "\n" + spec.Experience;
                        if (Record.visit.Includes(kind)) VisitNote(kind);
                    }
                    break;
                case Topic.Agreement:
                    body.text += "Discuss a commitment. Exclusive means no new dates with others. Open allows independent dates. " +
                        "A group requires everyone’s agreement. You may leave at any time.";
                    break;
                case Topic.Circle:
                    var roster = new StringBuilder("Invite each person, then visit each again for a decision. Changing the list clears earlier answers.\n");
                    foreach (var resident in NpcCatalog.Residents)
                    {
                        int flag = 1 << resident.ProfileIndex();
                        if ((Record.proposed & flag) == 0) continue;
                        roster.Append("\n").Append(NpcCatalog.Get(resident).Name)
                            .Append((Record.consent & flag) == 0 ? "  ·  Waiting" : "  ·  Yes");
                    }
                    body.text += roster.ToString();
                    break;
                case Topic.Plans:
                    body.text += "Invite the group to meet you. A meal uses one flatbread.";
                    break;
            }
            NpcMenu.Topic(topic, kind, Record, adult, menu);
            OfferMenu(kind, id);
        }
    }
}
