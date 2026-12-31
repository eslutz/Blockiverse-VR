using System;
using System.Text;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Group = Blockiverse.Npc.VisitSection;
using R = Blockiverse.Npc.NpcRequest;

namespace Blockiverse.UI
{
    public sealed partial class NpcJournalController
    {
        static readonly Group[] VisitGroups =
            { Group.Kindness, Group.Help, Group.Mend, Group.Feelings, Group.Plans };

        static string SectionName(Group group) => group switch
        {
            Group.Help => "Help and gifts",
            Group.Mend => "Mend things",
            _ => group.ToString()
        };

        static string ItemName(ItemId item) => ItemRegistry.Default.Get(item).Name;

        string TaskOffer(NpcQuest quest)
        {
            string action = Record.Achieved(quest) ? "Turn in" : Record.Started(quest) ? "Task" : "Accept task";
            if (quest == NpcQuest.Lanterns) action += " · Garden walk";
            var item = NpcSimulation.Reward(quest);
            return $"{action} · {item.Count} × {ItemName(item.ItemId)}\n{NpcSimulation.Objective(quest)}";
        }

        string MendOffer()
        {
            var held = sync.EquippedItem;
            if (held.IsEmpty || !ItemRegistry.Default.TryGet(held.ItemId, out var item))
                return "Mend held item · select worn gear";
            var material = MendBenchRepair.RepairMaterialForTier(item.ToolTier);
            return material.IsNone ? "Mend held item · select worn gear" :
                $"Mend {item.Name} · 1 × {ItemName(material)}";
        }

        string ActionTitle(NpcKind kind, R request) => request switch
        {
            R.Quest => TaskOffer(ResidentProfile.For(kind).Quest),
            R.JoinVisit => "Join · " + Record.visit.Moment + (Record.visit.Activity == R.Meal ? " · 1 Flatbread" : ""),
            R.Gift => "Give 1 " + ItemName(ResidentProfile.For(kind).Gift) + " (gift)",
            R.Deliver => "Deliver 1 " + ItemName(NpcGoods.Supply(kind)) + " (promised)",
            R.OfferHelp => "Help today · 1 " + ItemName(NpcGoods.Supply(kind)),
            R.Trade => "Trade · " + NpcGoods.Offer(kind, Record),
            R.Supper => "Supper · " + NpcGoods.InnBundle(kind, Record).Label,
            R.Provisions => "Provisions · " + NpcGoods.InnBundle(kind, Record).Label,
            R.Mend => MendOffer(),
            R.RestAtInn => "Stay at inn · prefer this bed for respawn",
            R.CheckOut => "Check out",
            R.Together => TaskOffer(NpcQuest.Lanterns),
            R.Everlight => "Collect story reward",
            R.Dismiss => "End trip",
            R.Invite => "Invite Kate",
            R.Rumor => "Rumors",
            R.CancelVisit => "Cancel visit",
            R.Talk => "Chat",
            R.Appreciate => "Thank them",
            R.Remember => "Remember",
            R.Confide => "A confidence",
            R.Promise => "Promise 1 " + ItemName(NpcGoods.Supply(kind)) + " within two days",
            R.GiveSpace => "Give space",
            R.Apologize => "Apologize",
            R.Clarify => "Explain",
            R.Amends => "Make amends · 1 Reed Fiber",
            R.Insult => "Be unkind",
            R.Neutral => "Open to interest",
            R.Attraction => "Express interest",
            R.Flirt => "Flirt",
            R.Date => "Ask on a date",
            R.Outing => "Special outing",
            R.Reassure => "Reassure",
            R.Leave => "End relationship",
            R.Friendly => "Just friends",
            R.Exclusive => "Exclusive",
            R.Open => "Open",
            R.Disclose => "Share other dates",
            R.ProposeGroup => "Include them",
            R.Consent => "Ask for consent",
            R.CancelGroup => "Cancel proposal",
            R.Meal => "Meal · 1 Flatbread",
            R.Walk => "Walk",
            R.Garden => "Tend garden",
            R.Celebrate => "Celebrate",
            R.Excursion => "Excursion",
            R.Feed => "Feed 1 " + ItemName(NpcCatalog.Food(kind)),
            R.Follow => "Follow",
            R.Stay => "Stay",
            R.Home => "Set home",
            R.Collect => kind == NpcKind.Tuftback ? "Collect 3 Reed Fiber" : "Collect 1 Reed Cutting",
            R.Pair => "Pair",
            _ => throw new ArgumentOutOfRangeException(nameof(request))
        };

        static string Confirmation(NpcKind kind, R request, string title) => request switch
        {
            R.Insult => "Belittle their work? This can hurt your friendship.",
            R.Leave or R.Friendly when kind == NpcKind.Clara || kind == NpcKind.Della =>
                "Stay friends only with both Clara and Della? This ends any relationship with them.",
            R.Leave => "End this relationship? You will stay friends only.",
            R.Friendly => "Stay friends only? This ends any romantic interest.",
            R.Consent => "Ask for a decision on the current group? Everyone must agree.",
            R.Exclusive => "Agree to date only each other?",
            R.Open => "Agree that both of you can date independently?",
            _ => title + "?"
        };

        string VisitStatus(in NpcView near)
        {
            if (near.Kind.Domestic())
            {
                if (near.Tamed && !near.Mine) return "Cared for by another player";
                string care = near.Following ? "Following" : near.Tamed ? "In your care" : "Getting to know you";
                return care + (near.Young ? " · Young" : "") + (near.Fed ? " · Fed today" : "");
            }
            var s = Record.Feelings(near.Kind);
            return s.Description + " · " + s.mood +
                (s.givingSpace ? " · Giving space until morning" : "") +
                (s.promiseDue >= 0 ? " · Promise due day " + s.promiseDue : "");
        }

        static string CareNotes(in NpcView near) => near.Tamed && !near.Mine
            ? "This animal already has a keeper."
            : near.Fed ? "Visit again after dawn." :
            "Bring " + ItemName(NpcCatalog.Food(near.Kind)) + ". Feed on two different days to earn trust.";

        string SectionNotes(NpcKind kind, Group group)
        {
            var spec = ResidentProfile.For(kind);
            var s = Record.Feelings(kind);
            switch (group)
            {
                case Group.Kindness:
                    return "Talk about " + spec.Interest + ". A favorite gift is " + ItemName(spec.Gift) + ".";
                case Group.Help:
                    return "A little help costs one " + ItemName(NpcGoods.Supply(kind)) +
                        ". Keep a promise within two days to avoid losing trust.";
                case Group.Mend:
                    return (s.grievances > 0 || s.affection < 0 || s.jealousy > 0
                        ? "Apologize first. Bring a Reed Fiber to make amends."
                        : "There is nothing to put right.") +
                        (s.givingSpace ? " Let them rest until morning. You can finish tasks and deliver supplies." : "");
                case Group.Feelings when LiveAdult():
                    return (s.friendsOnly ? "Friends only" : s.stage.ToString()) +
                        (s.agreement == Agreement.None ? "" : " · " + s.agreement) +
                        (kind is NpcKind.Clara or NpcKind.Della ?
                            "\nClara and Della are partners. Both must agree after the garden walk." : "") +
                        (s.stage < Courtship.Dating ? "" :
                            $"\nShared visits {s.experiences} · {spec.Experience}\nExclusive means no new dates with others. Open allows independent dates. You can leave at any time.") +
                        NpcVisit.Memories(kind, s.milestones);
                case Group.Plans when LiveAdult():
                    var roster = new StringBuilder();
                    if (Record.proposed != 0)
                        roster.Append("Include each person, then visit each for a decision. Changing the list clears earlier answers.");
                    else if (Record.group != 0)
                        roster.Append("Invite the group to meet you.");
                    else roster.Append("Include everyone you want to invite. Each person decides for themselves.");
                    foreach (var resident in NpcCatalog.Residents)
                    {
                        int flag = 1 << resident.ProfileIndex();
                        if (((Record.proposed | Record.group) & flag) == 0) continue;
                        roster.Append("\n").Append(NpcCatalog.Get(resident).Name).Append((Record.proposed & flag) == 0
                            ? " · Member" : (Record.consent & flag) == 0 ? " · Waiting" : " · Yes");
                    }
                    return roster.ToString();
                default:
                    return "";
            }
        }

        string RelationshipNotes(NpcKind kind)
        {
            var s = Record.Feelings(kind);
            var text = new StringBuilder("Mood · ").Append(s.mood);
            if (s.givingSpace) text.Append("\nGiving space until morning.");
            if (s.promiseDue >= 0)
                text.Append("\nPromise due day ").Append(s.promiseDue).Append(" · ").Append(ItemName(NpcGoods.Supply(kind)));
            text.Append("\n").Append(SectionNotes(kind, Group.Kindness));
            if (!LiveAdult()) return text.ToString();
            text.Append("\n\n").Append(SectionNotes(kind, Group.Feelings));
            if (Record.visit.Includes(kind))
                text.Append("\n\n").Append(Record.visit.Title).Append(" · ").Append(Direction(Record.visit.At))
                    .Append("\nFollow the flower marker. Join once everyone has arrived.");
            if (((Record.proposed | Record.group) & (1 << kind.ProfileIndex())) != 0)
                text.Append("\n\n").Append(SectionNotes(kind, Group.Plans));
            return text.ToString();
        }
    }
}
