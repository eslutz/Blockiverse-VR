using System;
using Blockiverse.Survival;

namespace Blockiverse.Npc
{
    public enum NpcMood : byte { Calm, Grateful, Delighted, Reflective, Hurt, Angry, Uneasy, Playful }
    public enum Bond : byte { Hostile, Disliked, Neutral, Friendly, CloseFriend, Trusted }
    public enum Courtship : byte { Acquaintance, Friendship, Attraction, Flirting, Dating, Partnership }
    public enum Agreement : byte { None, Exclusive, Open, Group }
    [Flags] public enum Arrangement : byte { Exclusive = 1, Open = 2, Group = 4, Any = 7 }
    public enum Deed : byte
    {
        Quest, Lanterns, Help, Remember, Boundary, Gift, Kind, Thanks, Tease, Insult,
        PromiseKept, PromiseBroken, Apology, Amends, Courage, Care, Craft, Clarify, Reassure, Confidence
    }

    // These preferences describe how residents respond to the player. The authored
    // relationships between residents are immutable guide data, never save state.
    public readonly struct ResidentProfile
    {
        public readonly NpcQuest Quest;
        public readonly ItemId Gift;
        public readonly string Interest, Experience;
        public readonly Deed Favorite;
        public readonly Arrangement Accepts;
        public readonly int Jealousy, Initiative;

        public ResidentProfile(NpcQuest quest, ItemId gift, string interest, Deed favorite,
            string experience, Arrangement accepts, int jealousy, int initiative)
        {
            Quest = quest;
            Gift = gift;
            Interest = interest;
            Favorite = favorite;
            Experience = experience;
            Accepts = accepts;
            Jealousy = jealousy;
            Initiative = initiative;
        }

        public static ResidentProfile For(NpcKind kind) => kind switch
        {
            NpcKind.Nell => new(NpcQuest.Sundown, ItemId.ResinKnot, "the last light on the road", Deed.Kind,
                "Walk the lantern path", Arrangement.Any, 14, 54),
            NpcKind.Bram => new(NpcQuest.Forge, ItemId.BronzeBar, "repairing old things", Deed.Craft,
                "Restore a keepsake", Arrangement.Exclusive | Arrangement.Group, 23, 70),
            NpcKind.Iri => new(NpcQuest.Beneath, ItemId.SparkFlare, "unmapped chambers", Deed.Courage,
                "Explore the survey chamber", Arrangement.Any, 8, 46),
            NpcKind.Della => new(NpcQuest.Home, ItemId.GrainBundle, "caring for young animals", Deed.Care,
                "Feed the herd at dawn", Arrangement.Group, 12, 62),
            NpcKind.Clara => new(NpcQuest.Light, ItemId.LumenCrystal, "beacon glass", Deed.Remember,
                "Make a glass pendant", Arrangement.Group, 11, 56),
            NpcKind.Kate => new(NpcQuest.Rescue, ItemId.FieldBandage, "bringing the crew home", Deed.Courage,
                "Race to the night patrol", Arrangement.Any, 9, 38),
            NpcKind.Mara => new(NpcQuest.EmptyTable, ItemId.BerryCluster, "travelers’ stories", Deed.Remember,
                "Share stories after closing", Arrangement.Any, 8, 43),
            NpcKind.Owen => new(NpcQuest.Windows, ItemId.Flatbread, "a place for every traveler", Deed.Help,
                "Cook by the fire in a storm", Arrangement.Exclusive | Arrangement.Open, 20, 64),
            NpcKind.Tess => new(NpcQuest.Waterline, ItemId.ReedCutting, "keeping spare cuttings", Deed.PromiseKept,
                "Start a private garden", Arrangement.Any, 12, 60),
            NpcKind.Ben => new(NpcQuest.Passage, ItemId.StoutPole, "a safe landing", Deed.Confidence,
                "Watch the sunset at the landing", Arrangement.Any, 9, 48),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    [Serializable]
    public sealed class NpcRelationshipState
    {
        // Days a resident waits for a promised delivery. NpcLines.Promise says
        // "two days" aloud, and NpcLinesNumberTests holds the two together.
        public const int PromiseDays = 2;

        public int trust, affection, respect, interest, jealousy;
        public NpcMood mood;
        public Courtship stage;
        public Agreement agreement;
        public bool friendsOnly, met, favor, givingSpace;
        public bool RespectedSpace => (lastingEvents & (1 << (int)Deed.Boundary)) != 0;
        public bool CanGiveSpace => met && !givingSpace && !RespectedSpace && Standing <= Bond.Disliked;
        public int grievances, promiseDue = -1, lastDate = -1, lastAdvance = -1, experiences;
        public int lastDay = -1, lastMood = -1, lastApology = -1, initiativeDay = -1;
        public int dailyEvents, lastingEvents, warmthToday;
        public int disclosed, milestones;
        public Bond Standing => affection <= -45 || grievances >= 3 ? Bond.Hostile :
            affection < -10 || grievances > 0 ? Bond.Disliked :
            trust >= 75 && affection >= 55 && respect >= 45 ? Bond.Trusted :
            trust >= 50 && affection >= 35 && respect >= 25 ? Bond.CloseFriend :
            trust >= 20 && affection >= 12 ? Bond.Friendly : Bond.Neutral;
        public int Price => Standing <= Bond.Disliked ? -1 : Standing >= Bond.CloseFriend ? 1 : 0;
        public string Description => Standing switch
        {
            Bond.Hostile => "Won’t do favors", Bond.Disliked => "Wary",
            Bond.Friendly => "Friendly", Bond.CloseFriend => "Fond of you",
            Bond.Trusted => "Deeply trusts you", _ => met ? "Acquaintance" : "New acquaintance"
        };
        public NpcRelationshipState Copy() => (NpcRelationshipState)MemberwiseClone();
        public bool IsValid(int day) =>
            trust >= 0 && trust <= 100 && affection >= -100 && affection <= 100 &&
            respect >= 0 && respect <= 100 && interest >= 0 && interest <= 100 &&
            jealousy >= 0 && jealousy <= 100 && mood <= NpcMood.Playful &&
            stage <= Courtship.Partnership && agreement <= Agreement.Group &&
            ((agreement != Agreement.None) == (stage == Courtship.Partnership)) &&
            (!friendsOnly || stage <= Courtship.Friendship) &&
            (!givingSpace || met && !RespectedSpace) &&
            grievances >= 0 && grievances <= 5 && promiseDue >= -1 && promiseDue <= day + PromiseDays &&
            lastDate >= -1 && lastDate <= day && lastAdvance >= -1 && lastAdvance <= day &&
            lastDay >= -1 && lastDay <= day && lastMood >= -1 && lastMood <= day &&
            lastApology >= -1 && lastApology <= day && experiences >= 0 && experiences <= 10000 &&
            warmthToday >= 0 && warmthToday <= 20 && (dailyEvents & ~AllowedEvents) == 0 &&
            (milestones & ~NpcVisit.MilestoneMask) == 0 && (lastingEvents & ~Permanent) == 0 && (disclosed & ~NpcProfile.ResidentMask) == 0;

        const int Permanent = (1 << (int)Deed.Quest) | (1 << (int)Deed.Lanterns) | (1 << (int)Deed.Boundary);
        const int AllowedEvents = (1 << ((int)Deed.Confidence + 1)) - 1;

        internal void AdvanceDay(NpcKind resident, int day)
        {
            if (day <= lastDay) return;
            jealousy = Math.Max(0, jealousy - (day - lastDay) * 8);
            if (day > lastMood) mood = jealousy > 10 ? NpcMood.Uneasy : NpcMood.Calm;
            dailyEvents = warmthToday = 0;
            lastDay = day;
            // Credit actual follow-through once. An expired delivery takes
            // priority so space cannot be used to excuse a broken promise.
            bool waited = givingSpace;
            givingSpace = false;
            if (promiseDue >= 0 && day > promiseDue)
            {
                promiseDue = -1;
                Apply(resident, Deed.PromiseBroken, day);
            }
            else if (waited) Apply(resident, Deed.Boundary, day);
        }

        public bool Experienced(Deed action, int day) =>
            (((lastDay == day ? dailyEvents : 0) | lastingEvents) & (1 << (int)action)) != 0;

        // The unique key is the host's (profile, resident, day, event). One-time
        // story events survive day changes. Clients cannot supply scores or IDs.
        internal bool Apply(NpcKind resident, Deed action, int day)
        {
            if (!resident.Named() || action > Deed.Confidence || day < lastDay) return false;
            AdvanceDay(resident, day);
            int bit = 1 << (int)action;
            if (((dailyEvents | lastingEvents) & bit) != 0) return false;
            bool favorite = ResidentProfile.For(resident).Favorite == action;
            (int t, int a, int r, NpcMood feel) = action switch
            {
                Deed.Quest => (30, 20, 20, NpcMood.Delighted),
                Deed.Lanterns => (24, 20, 14, NpcMood.Delighted),
                Deed.Help or Deed.Craft or Deed.Care or Deed.Courage => (5, 4, 7, NpcMood.Grateful),
                Deed.Gift => (2, 9, 1, NpcMood.Delighted),
                Deed.Remember => (2, 5, 1, NpcMood.Reflective),
                Deed.Boundary => (6, 0, 2, NpcMood.Calm),
                Deed.Insult => (-6, -16, -12, NpcMood.Angry),
                Deed.PromiseBroken => (-24, -12, -9, NpcMood.Hurt),
                Deed.PromiseKept => (11, 5, 8, NpcMood.Grateful),
                Deed.Apology => (2, 3, 0, NpcMood.Reflective),
                Deed.Amends => (7, 10, 5, NpcMood.Grateful),
                Deed.Clarify => (2, 5, 3, NpcMood.Calm),
                Deed.Reassure => (1, 1, 0, NpcMood.Calm),
                Deed.Tease => resident is NpcKind.Kate or NpcKind.Mara or NpcKind.Iri ?
                    (1, 3, 1, NpcMood.Playful) : (0, 0, 0, NpcMood.Reflective),
                Deed.Confidence => (0, 1, 3, NpcMood.Playful),
                _ => (1, 2, 0, NpcMood.Grateful)
            };
            if (action == Deed.Apology && grievances == 0 && affection >= 0 && jealousy == 0) return false;
            if (action == Deed.Amends && (lastApology < 0 || day - lastApology > 2 || grievances == 0)) return false;
            if (action == Deed.Clarify && !Experienced(Deed.Insult, day)) return false;
            if (action == Deed.Reassure && jealousy == 0) return false;
            if (favorite) { a += 3; r += 3; }
            if (action is Deed.Kind or Deed.Thanks or Deed.Remember or Deed.Tease or Deed.Confidence)
            {
                int divisor = 1 + warmthToday;
                if (divisor > 3) return false;
                t /= divisor; a /= divisor; r /= divisor;
                warmthToday++;
            }
            if (action == Deed.Apology) lastApology = day;
            if (action == Deed.Amends) { grievances--; lastApology = -1; }
            if (action == Deed.Reassure) jealousy = Math.Max(0, jealousy - 24);
            if (action == Deed.PromiseBroken || action == Deed.Insult && affection < 0)
                grievances = Math.Min(5, grievances + 1);
            dailyEvents |= bit;
            lastingEvents |= bit & Permanent;
            trust = Math.Clamp(trust + t, 0, 100);
            affection = Math.Clamp(affection + a, -100, 100);
            respect = Math.Clamp(respect + r, 0, 100);
            SetMood(feel, day);
            if (stage <= Courtship.Friendship) stage = Standing >= Bond.Friendly ? Courtship.Friendship : Courtship.Acquaintance;
            return true;
        }

        internal void SetMood(NpcMood value, int day) { mood = value; lastMood = day; }

        // Breaking an exclusive agreement costs the same as a broken promise, even
        // on a day when an expired delivery has already used the daily deed bit.
        internal void BreakAgreement(NpcKind resident, int day)
        {
            if (!resident.Named() || day < lastDay) return;
            AdvanceDay(resident, day);
            trust = Math.Clamp(trust - 24, 0, 100);
            affection = Math.Clamp(affection - 12, -100, 100);
            respect = Math.Clamp(respect - 9, 0, 100);
            grievances = Math.Min(5, grievances + 1);
            SetMood(NpcMood.Hurt, day);
        }
    }
}
