using System.Text;
using Blockiverse.Npc;
using Blockiverse.Survival;
using UnityEngine;

namespace Blockiverse.UI
{
    public sealed partial class NpcJournalController
    {
        enum Topic { Main, Friendship, Help, Repair, Heart, Agreement, Circle, Plans, ConfirmInsult }
        Topic topic;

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

        void VisitActions(NpcKind kind, int id)
        {
            var visit = Record.visit;
            if (!LiveAdult() || !visit.Includes(kind)) return;
            string lead = NpcCatalog.Get(visit.Host).Name;
            body.text = visit.Title + "   •   " + Direction(visit.At) +
                "\nFollow the flower marker. Close the journal to let everyone walk there. " +
                (visit.Shared ? "Speak to anyone in the group once you’re together." : "Meet " + lead + " there.") +
                "\n\n" + body.text;
            if (id > 0 && (visit.Shared || visit.Host == kind))
                Command(visit.Moment, id, NpcRequest.JoinVisit);
            Command("Cancel visit", id, NpcRequest.CancelVisit);
        }

        void Relationship(NpcKind kind, int id)
        {
            var spec = ResidentProfile.For(kind);
            var s = Record.Feelings(kind);
            bool adult = LiveAdult();
            if (!adult && topic is Topic.Heart or Topic.Agreement or Topic.Circle or Topic.Plans) topic = Topic.Friendship;
            var gift = ItemRegistry.Default.Get(spec.Gift).Name;
            var need = ItemRegistry.Default.Get(NpcSimulation.Supply(kind)).Name;
            void Ask(string label, NpcRequest option) => Command(label, id, option);
            Go("Back", topic == Topic.Friendship ? Topic.Main : Topic.Friendship);
            body.text = "Mood   " + s.mood + "\n\n";
            switch (topic)
            {
                case Topic.Friendship:
                    body.text += "Talk about " + spec.Interest + ". A favorite gift is " + gift + ".";
                    Ask("Thank them", NpcRequest.Appreciate);
                    if (Record.Started(spec.Quest)) Ask("Remember", NpcRequest.Remember);
                    if (s.Standing >= Bond.Friendly) Ask("A confidence", NpcRequest.Confide);
                    Go("Help & gifts", Topic.Help);
                    Go("Disagreements", Topic.Repair);
                    if (adult) Go("Feelings", Topic.Heart);
                    break;
                case Topic.Help:
                    body.text += "A little help today costs one " + need +
                        ". A promise means bringing another within two days. Missed promises hurt trust.";
                    Ask("Give " + gift, NpcRequest.Gift);
                    Ask("Help today", NpcRequest.OfferHelp);
                    if (s.promiseDue >= 0) Ask("Deliver " + need, NpcRequest.Deliver);
                    else Ask("Promise delivery", NpcRequest.Promise);
                    break;
                case Topic.Repair:
                    body.text += "Apologize first. Bring one Reed Fiber to help with a repair.";
                    if (s.CanGiveSpace) Ask("Give space", NpcRequest.GiveSpace);
                    if (s.givingSpace) body.text += "\n\nLet them rest until morning. You can still finish quests and deliver supplies.";
                    // Offer only the repairs the host would accept.
                    bool hurt = s.grievances > 0 || s.affection < 0 || s.jealousy > 0;
                    if (hurt) Ask("Apologize", NpcRequest.Apologize);
                    if (s.Experienced(Deed.Insult, s.lastDay)) Ask("Explain", NpcRequest.Clarify);
                    if (s.grievances > 0 && s.lastApology >= 0) Ask("Make amends", NpcRequest.Amends);
                    if (!hurt) body.text += "\n\nThere is nothing to put right.";
                    Go("Be unkind…", Topic.ConfirmInsult);
                    break;
                case Topic.ConfirmInsult:
                    body.text += "Belittling their work can hurt your friendship.";
                    Ask("Belittle their work", NpcRequest.Insult);
                    break;
                case Topic.Heart:
                    body.text += s.stage.ToString() + (s.agreement == Agreement.None ? "" : " · " + s.agreement);
                    if (kind is NpcKind.Clara or NpcKind.Della)
                        body.text += "\n\nClara and Della are life partners. Both must agree to welcome you after the garden walk.";
                    body.text += NpcVisit.Memories(kind, s.milestones);
                    if (s.friendsOnly) Ask("Open to interest", NpcRequest.Neutral);
                    else
                    {
                        if (s.stage == Courtship.Friendship) Ask("Express interest", NpcRequest.Attraction);
                        if (s.stage == Courtship.Attraction) Ask("Flirt", NpcRequest.Flirt);
                        if (s.stage == Courtship.Flirting) Ask("Ask on a date", NpcRequest.Date);
                        if (s.stage >= Courtship.Dating)
                        {
                            body.text += "\n\nShared visits   " + s.experiences + "\n" + spec.Experience;
                            if (Record.visit.Includes(kind)) VisitActions(kind, id);
                            else if (!Record.visit.Active) Ask("Special outing", NpcRequest.Outing);
                            Go("Agreements", Topic.Agreement);
                            if (s.agreement == Agreement.Group && !Record.visit.Active) Go("Group plans", Topic.Plans);
                        }
                        if (s.jealousy > 0) Ask("Reassure", NpcRequest.Reassure);
                        Ask(s.stage >= Courtship.Dating ? "End relationship" : "Just friends", NpcRequest.Friendly);
                    }
                    break;
                case Topic.Agreement:
                    body.text += "Discuss a commitment. Exclusive means no new dates with others. Open allows independent dates. " +
                        "A group requires everyone’s agreement. You may leave at any time.";
                    if ((spec.Accepts & Arrangement.Exclusive) != 0) Ask("Exclusive", NpcRequest.Exclusive);
                    if ((spec.Accepts & Arrangement.Open) != 0) Ask("Open", NpcRequest.Open);
                    if ((spec.Accepts & Arrangement.Group) != 0) Go("Group…", Topic.Circle);
                    Ask("Share other dates", NpcRequest.Disclose);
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
                    if ((Record.proposed & (1 << kind.ProfileIndex())) == 0) Ask("Include them", NpcRequest.ProposeGroup);
                    else Ask("Ask for consent", NpcRequest.Consent);
                    if (Record.proposed != 0) Ask("Cancel proposal", NpcRequest.CancelGroup);
                    break;
                case Topic.Plans:
                    body.text += "Invite the group to meet you. A meal uses one flatbread.";
                    Ask("Meal", NpcRequest.Meal);
                    Ask("Walk", NpcRequest.Walk);
                    Ask("Tend garden", NpcRequest.Garden);
                    Ask("Celebrate", NpcRequest.Celebrate);
                    Ask("Excursion", NpcRequest.Excursion);
                    break;
            }
        }
    }
}
