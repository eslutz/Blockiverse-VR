using System;
using Blockiverse.Survival;
using Blockiverse.WorldGen;

namespace Blockiverse.Npc
{
    // Wire and save values. Append only.
    public enum NpcKind : byte
    {
        Nell, Bram, Iri, Della, Clara, Kate,
        Caretaker, Artisan, Salvager,
        Tuftback, Sailbill, Siftfoot, Chimehorn,
        Veilpaw, Reedcaller, Dunewheel, Hollowbell, Vaultback
    }

    public enum NpcAction : byte
    {
        Idle, Walk, Talk, Work, Rest, Graze, Follow, Dig, Warn, Watch, Stalk,
        Telegraph, Strike, Recover, Hesitate, Recoil, Retreat, Cower, Guard, Guide, Celebrate
    }

    public enum NpcRequest : byte
    {
        Talk, Trade, Quest, Together, Flirt, Friendly, Neutral, Invite, Dismiss,
        Feed, Collect, Follow, Stay, Home, Pair, Strike, EquipGuard, Mend, Restore
    }

    public enum NpcQuest : byte { Sundown, Forge, Beneath, Home, Light, Rescue, Lanterns }
    public enum BanterChoice : byte { Neutral, Playful, Friendly }

    public readonly struct NpcDefinition
    {
        public readonly string Id, Name, Description, Habitat;
        public readonly int Health, Damage;
        public readonly float Height;

        public NpcDefinition(string id, string name, float height, string habitat, string description, int hp = 0, int damage = 0)
        {
            Id = id;
            Name = name;
            Height = height;
            Habitat = habitat;
            Description = description;
            Health = hp;
            Damage = damage;
        }
    }

    public static class NpcCatalog
    {
        public const int PeopleCount = 6;
        public const int SpeciesCount = 18;
        public const int MaxHostiles = 8;
        public const int MaxPets = 8;
        public const int MaxActors = 64;
        public const int Dark = 4;
        public const int Repel = 6;
        public const int DarkRecovery = 2 * WorldConstants.TicksPerSecond;
        public const int AttackWarning = 16;
        public const float Reach = 3f;

        static readonly NpcDefinition[] Entries =
        {
            new("nell_alder", "Nell Alder", 1.63f, "Wickkeeper camp", "Wickkeeper"),
            new("bram_holt", "Bram Holt", 1.88f, "Glassway Market", "Mender"),
            new("iri_calder", "Iri Calder", 1.8f, "Survey camp", "Cartographer"),
            new("della_fen", "Della Fen", 1.65f, "Mossroot Village", "Naturalist"),
            new("clara_vale", "Clara Vale", 1.7f, "Glassway Market", "Glasswright"),
            new("kate_rowan", "Kate Rowan", 1.8f, "The settlement road", "Warrior"),
            new("caretaker", "Caretaker", 1.68f, "Mossroot Village", "Tends the gardens."),
            new("artisan", "Artisan", 1.74f, "Glassway Market", "Works the stalls."),
            new("salvager", "Salvager", 1.72f, "Kiln ruins", "Surveys the ruins."),
            new("tuftback", "Tuftback", 1.08f, "Meadow and Pinewild", "Offer grain on two different days. A fed adult yields three reed fibers each day."),
            new("sailbill", "Sailbill", 0.82f, "Freshwater and wetland shores", "Befriend with berries on two different days. Look for a reed cutting in its nest."),
            new("siftfoot", "Siftfoot", 0.72f, "Dunes and Drybrush", "Watch where those long ears stop moving. Scratching marks a nearby mineral seam."),
            new("chimehorn", "Chimehorn", 1.64f, "Highlands and Tundra", "A ringing call means something hostile is close. Look for shelter."),
            new("veilpaw", "Veilpaw", 0.97f, "Meadow and Pinewild nights", "Its ears fold before a pounce. Bring light into its path.", 18, 6),
            new("reedcaller", "Reedcaller", 1.09f, "Wetlands and ruins", "An opening frill calls nearby creatures. The call never creates more of them.", 18, 6),
            new("dunewheel", "Dunewheel", 1.18f, "Drybrush and Dunes", "When its shell locks, step out of the straight run.", 28, 10),
            new("hollowbell", "Hollowbell", 1.68f, "Natural caverns", "It hears movement and mining. Stand still or leave the pulse before the bell closes.", 24, 8),
            new("vaultback", "Vaultback", 1.95f, "Buried chambers", "This mineral guardian stays near its chamber. Withdraw beyond the entrance.", 50, 16)
        };

        public static NpcDefinition Get(NpcKind kind) => Entries[(int)kind];
        public static bool Named(this NpcKind kind) => kind <= NpcKind.Kate;
        public static bool ChangesHair(this NpcKind kind) => kind is NpcKind.Clara or NpcKind.Della or NpcKind.Kate;
        public static int AppearanceCount(this NpcKind kind) => kind.ChangesHair() ? 4 : kind.Worker() ? 6 : 1;
        public static bool Worker(this NpcKind kind) => kind >= NpcKind.Caretaker && kind <= NpcKind.Salvager;
        public static bool Animal(this NpcKind kind) => kind >= NpcKind.Tuftback && kind <= NpcKind.Chimehorn;
        public static bool Domestic(this NpcKind kind) => kind == NpcKind.Tuftback || kind == NpcKind.Sailbill;
        public static bool Hostile(this NpcKind kind) => kind >= NpcKind.Veilpaw;
        public static ItemId Food(NpcKind kind) => kind == NpcKind.Tuftback ? ItemId.GrainBundle : ItemId.BerryCluster;
        public static string Trust(int level) => level switch
        {
            0 => "Stranger", 1 => "Acquaintance", 2 => "Friend", 3 => "Trusted Friend", _ => "Companion"
        };

        public static string QuestTitle(NpcQuest quest) => quest switch
        {
            NpcQuest.Sundown => "Before the Sun Goes Down",
            NpcQuest.Forge => "The Forge That Fell Silent",
            NpcQuest.Beneath => "Beneath the World",
            NpcQuest.Home => "A Place to Call Home",
            NpcQuest.Light => "The Light Between Us",
            NpcQuest.Rescue => "The Last One Home",
            _ => "Where the Lanterns Grow"
        };
    }
}
