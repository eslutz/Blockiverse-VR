using System;
using Blockiverse.Survival;
using Blockiverse.WorldGen;

namespace Blockiverse.Npc
{
    // IDs on the wire index this catalog. Keep host and clients on the same protocol.
    public enum NpcFamily : byte { Resident, Worker, Land, Water, Air, Enemy }

    public enum NpcKind : byte
    {
        Nell, Bram, Iri, Della, Clara, Kate, Mara, Owen, Tess, Ben,
        Caretaker, Artisan, Salvager, Lamptender, Porter, Baker, Pondkeeper, Netmender, Mason, Archivist,
        Tuftback, Siftfoot, Chimehorn, MossbackHare, IroncrestIbex, Brambleback, Sunpelt, Frostpad, GloamSnail,
        Sailbill, Ribbonfin, GlassMinnow, SiltbackTerrapin, SaltfanShrimp, Duskfin, KelpbackRay,
        Windcrest, Reedwing, QuartzwingMoth, LanternSwift, Snowkite,
        Veilpaw, Reedcaller, Dunewheel, Hollowbell, Vaultback, Shadehorn, Rootlurker, SlateRattler, Siltmaw, RimeProwler, RiftSkimmer, Saltclaw
    }

    public enum NpcAction : byte
    {
        Idle, Walk, Talk, Work, Rest, Graze, Follow, Dig, Warn, Watch, Stalk,
        Telegraph, Strike, Recover, Hesitate, Recoil, Retreat, Cower, Guard, Guide, Celebrate, Sit, Sleep,
        Eat, Carry, Wave, Sweep, Fish, Play, Point, Read, Last = Read
    }

    public enum NpcRequest : byte
    {
        Talk, Trade, Quest, Together, Flirt, Friendly, Neutral, Invite, Dismiss,
        Feed, Collect, Follow, Stay, Home, Pair, Strike, EquipGuard, Mend, Restore,
        Gift, Appreciate, Insult, Apologize, Amends, Remember, OfferHelp, Promise, Deliver,
        Clarify, Reassure, Attraction, Date, Exclusive, Open, ProposeGroup, Consent, CancelGroup,
        Leave, Disclose, Outing, Confide, Table, RestAtInn, Rumor, MarkExit, Provisions, Supper, Meal,
        Walk, Garden, Celebrate, Excursion, GiveSpace, JoinVisit, CancelVisit, CheckOut, Everlight, Last = Everlight
    }

    public enum NpcQuest : byte { Sundown, Forge, Beneath, Home, Light, Rescue, EmptyTable, Windows, Waterline, Passage, Lanterns }


    public readonly struct NpcDefinition
    {
        public readonly NpcKind Kind;
        public readonly NpcFamily Family;
        public readonly string Id, Name, Description, Habitat;
        public readonly int Health, Damage;
        public readonly float Height;
        // Positive local Z distances from the pivot to the back and front
        // of a long body, rounded outwards across all three field model LODs.
        public readonly float Rear, Front;

        public NpcDefinition(NpcKind kind, NpcFamily family, string id, string name, float height, string habitat,
            string description, int hp = 0, int damage = 0, float rear = 0, float front = 0)
        {
            Kind = kind;
            Family = family;
            Id = id;
            Name = name;
            Height = height;
            Rear = rear;
            Front = front;
            Habitat = habitat;
            Description = description;
            Health = hp;
            Damage = damage;
        }
    }

    public static class NpcCatalog
    {
        public static int PeopleCount => Residents.Count;
        public static int SpeciesCount => Entries.Length;
        public static readonly int QuestCount = Enum.GetValues(typeof(NpcQuest)).Length;
        public static readonly int QuestMask = (1 << QuestCount) - 1;
        public static bool ValidDiscovery(ulong bits) => SpeciesCount == 64 || bits >> SpeciesCount == 0;
        public const int MaxHostiles = 8;
        public const int MaxPets = 8;
        public const int MaxActors = 64;

        // Saves store kinds, actions, quests, requests and deeds as ordinals. Any
        // change to those lists changes this value, so a load can say plainly that
        // the world was saved with a different cast instead of calling it corrupt.
        public static string Fingerprint { get; } = ComputeFingerprint();

        static string ComputeFingerprint()
        {
            string text = string.Join("|", Enum.GetNames(typeof(NpcKind))) + "/" +
                string.Join("|", Enum.GetNames(typeof(NpcAction))) + "/" +
                string.Join("|", Enum.GetNames(typeof(NpcQuest))) + "/" +
                string.Join("|", Enum.GetNames(typeof(NpcRequest))) + "/" +
                string.Join("|", Enum.GetNames(typeof(Deed)));
            ulong hash = 14695981039346656037UL;
            foreach (char c in text)
            {
                hash ^= c;
                hash *= 1099511628211UL;
            }
            return hash.ToString("x16");
        }
        // Players see actors out to ViewRadius blocks (the presenter's cull).
        // Anything that moves an actor without walking it, or removes it, must
        // happen beyond UnseenRadius, which leaves a margin for relocation.
        public const int ViewRadius = 42;
        public const int UnseenRadius = 48;
        internal const int MaxLight = 15;
        public const int Dark = 4;
        public const int Repel = 6;
        public const int DarkRecovery = 2 * WorldConstants.TicksPerSecond;
        public const int AttackWarning = 16;
        public const float Reach = 3f;
        // The meeting card stays open to here, so a ray selection at the edge of Reach does not flicker.
        public const float PresenceRadius = 4f;

        static readonly NpcDefinition[] Entries =
        {
            new(NpcKind.Nell, NpcFamily.Resident, "nell_alder", "Nell Alder", 1.63f, "Wickkeeper camp", "Wickkeeper"),
            new(NpcKind.Bram, NpcFamily.Resident, "bram_holt", "Bram Holt", 1.88f, "Glassway Market", "Mender"),
            new(NpcKind.Iri, NpcFamily.Resident, "iri_calder", "Iri Calder", 1.8f, "Kiln Hollow", "Cartographer"),
            new(NpcKind.Della, NpcFamily.Resident, "della_fen", "Della Fen", 1.65f, "Mossroot Village", "Naturalist"),
            new(NpcKind.Clara, NpcFamily.Resident, "clara_vale", "Clara Vale", 1.7f, "Glassway Market", "Glasswright"),
            new(NpcKind.Kate, NpcFamily.Resident, "kate_rowan", "Kate Rowan", 1.8f, "The settlement road", "Warrior"),
            new(NpcKind.Mara, NpcFamily.Resident, "mara_finch", "Mara Finch", 1.58f, "Copper Kettle Inn", "Barmaid"),
            new(NpcKind.Owen, NpcFamily.Resident, "owen_brook", "Owen Brook", 1.72f, "Copper Kettle Inn", "Innkeeper"),
            new(NpcKind.Tess, NpcFamily.Resident, "tess_marsh", "Tess Marsh", 1.69f, "The landing pier", "Water gardener"),
            new(NpcKind.Ben, NpcFamily.Resident, "ben_tanner", "Ben Tanner", 1.78f, "The landing pier and Glassway dock", "Ferrywright"),
            new(NpcKind.Caretaker, NpcFamily.Worker, "caretaker", "Caretaker", 1.68f, "Mossroot Village", "Tends the gardens."),
            new(NpcKind.Artisan, NpcFamily.Worker, "artisan", "Artisan", 1.74f, "Glassway Market", "Works the stalls."),
            new(NpcKind.Salvager, NpcFamily.Worker, "salvager", "Salvager", 1.72f, "Kiln Hollow", "Surveys the ruins."),
            new(NpcKind.Lamptender, NpcFamily.Worker, "lamptender", "Lamptender", 1.7f, "Village and market lamps", "Checks the lit routes at dawn and dusk."),
            new(NpcKind.Porter, NpcFamily.Worker, "porter", "Porter", 1.76f, "Market bridges and loading yard", "Yields the path while carrying crates."),
            new(NpcKind.Baker, NpcFamily.Worker, "baker", "Baker", 1.68f, "Village ovens and food stalls", "Prepares the morning bread."),
            new(NpcKind.Pondkeeper, NpcFamily.Worker, "pondkeeper", "Pondkeeper", 1.69f, "Freshwater docks", "Tends the submerged beds from the bank."),
            new(NpcKind.Netmender, NpcFamily.Worker, "netmender", "Netmender", 1.71f, "Wetland piers and brine landings", "Mends nets by the fishing grounds."),
            new(NpcKind.Mason, NpcFamily.Worker, "mason", "Mason", 1.8f, "Kiln courtyard", "Measures old walls and stacks loose stone."),
            new(NpcKind.Archivist, NpcFamily.Worker, "archivist", "Archivist", 1.65f, "Ruin camps and market arcades", "Compares old inscriptions by lamplight."),
            new(NpcKind.Tuftback, NpcFamily.Land, "tuftback", "Tuftback", 1.08f, "Meadow and Pinewild", "Offer grain on two different days. A fed adult yields three reed fibers each day.", rear: 0.65f, front: 0.72f),
            new(NpcKind.Siftfoot, NpcFamily.Land, "siftfoot", "Siftfoot", 0.72f, "Dunes and Drybrush", "Watch where those long ears stop moving. Scratching marks a nearby mineral seam.", rear: 0.36f, front: 0.43f),
            new(NpcKind.Chimehorn, NpcFamily.Land, "chimehorn", "Chimehorn", 1.64f, "Highlands and Tundra", "A ringing call means something hostile is close. Look for shelter.", rear: 0.61f, front: 0.85f),
            new(NpcKind.MossbackHare, NpcFamily.Land, "mossback_hare", "Mossback Hare", 0.52f, "Morning forest edges", "Look for berries where it stops to feed."),
            new(NpcKind.IroncrestIbex, NpcFamily.Land, "ironcrest_ibex", "Ironcrest Ibex", 1.38f, "Highlands scree", "Its route can suggest a safe descent. Check your footing.", rear: 0.57f, front: 0.92f),
            new(NpcKind.Brambleback, NpcFamily.Land, "brambleback", "Brambleback", 0.79f, "Pinewild and Drybrush at dawn", "Look for clay where it digs.", rear: 0.51f, front: 0.69f),
            new(NpcKind.Sunpelt, NpcFamily.Land, "sunpelt", "Sunpelt", 0.56f, "Dune shade at dawn and dusk", "Watch its route between patches of shade.", rear: 0.72f, front: 0.47f),
            new(NpcKind.Frostpad, NpcFamily.Land, "frostpad", "Frostpad", 0.74f, "Sheltered snow breaks", "Follow the pair toward winter forage.", rear: 0.42f, front: 0.6f),
            new(NpcKind.GloamSnail, NpcFamily.Land, "gloam_snail", "Gloam Snail", 0.41f, "Damp cave mouths", "Its purple feelers disappear at a footfall."),
            new(NpcKind.Sailbill, NpcFamily.Water, "sailbill", "Sailbill", 0.82f, "Freshwater and wetland shores", "Befriend with berries on two different days. Look for a reed cutting in its nest."),
            new(NpcKind.Ribbonfin, NpcFamily.Water, "ribbonfin", "Ribbonfin", 0.29f, "Sunlit freshwater beds", "Striped schools gather near Brook Ribbon."),
            new(NpcKind.GlassMinnow, NpcFamily.Water, "glass_minnow", "Glass Minnow", 0.19f, "Clear, sandy shallows", "A ripple of silver marks a school escaping a shadow."),
            new(NpcKind.SiltbackTerrapin, NpcFamily.Water, "siltback_terrapin", "Siltback Terrapin", 0.53f, "Low freshwater banks", "Look for a gentle exit where it climbs out to bask."),
            new(NpcKind.SaltfanShrimp, NpcFamily.Water, "saltfan_shrimp", "Saltfan Shrimp", 0.23f, "Shallow brine", "Russet fans return to shell deposits."),
            new(NpcKind.Duskfin, NpcFamily.Water, "duskfin", "Duskfin", 0.38f, "Shaded pools and flooded caves", "A pale stripe traces submerged ledges."),
            new(NpcKind.KelpbackRay, NpcFamily.Water, "kelpback_ray", "Kelpback Ray", 0.49f, "Deep brine basins", "Its path marks clear channels above Tide Kelp."),
            new(NpcKind.Windcrest, NpcFamily.Air, "windcrest", "Windcrest", 0.52f, "Highlands on clear mornings", "A forked tail circles above exposed ridges."),
            new(NpcKind.Reedwing, NpcFamily.Air, "reedwing", "Reedwing", 0.18f, "Wetland pools", "Look beneath its flight for shallow plant beds."),
            new(NpcKind.QuartzwingMoth, NpcFamily.Air, "quartzwing_moth", "Quartzwing Moth", 0.22f, "Dim cave mouths at dusk", "Reflective wings flicker in quiet limestone alcoves."),
            new(NpcKind.LanternSwift, NpcFamily.Air, "lantern_swift", "Lantern Swift", 0.36f, "Towers and settlement lamps at dusk", "Warm throats catch the light before the flock roosts."),
            new(NpcKind.Snowkite, NpcFamily.Air, "snowkite", "Snowkite", 0.58f, "Cold bluffs", "A descending kite can signal shelter before heavy snow."),
            new(NpcKind.Veilpaw, NpcFamily.Enemy, "veilpaw", "Veilpaw", 0.97f, "Meadow and Pinewild nights", "Its ears fold before a pounce. Bring light into its path.", 18, 6),
            new(NpcKind.Reedcaller, NpcFamily.Enemy, "reedcaller", "Reedcaller", 1.09f, "Wetlands and ruins", "An opening frill calls nearby creatures. The call never creates more of them.", 18, 6),
            new(NpcKind.Dunewheel, NpcFamily.Enemy, "dunewheel", "Dunewheel", 1.18f, "Drybrush and Dunes", "When its shell locks, step out of the straight run.", 28, 10),
            new(NpcKind.Hollowbell, NpcFamily.Enemy, "hollowbell", "Hollowbell", 1.68f, "Natural caverns", "It hears movement and mining. Stand still or leave the pulse before the bell closes.", 24, 8),
            new(NpcKind.Vaultback, NpcFamily.Enemy, "vaultback", "Vaultback", 1.95f, "Buried chambers", "This mineral guardian stays near its chamber. Withdraw beyond the entrance.", 50, 16),
            new(NpcKind.Shadehorn, NpcFamily.Enemy, "shadehorn", "Shadehorn", 1.39f, "Highlands passes", "Ground scraping warns of a lunge. Move aside.", 26, 9),
            new(NpcKind.Rootlurker, NpcFamily.Enemy, "rootlurker", "Rootlurker", 0.8f, "Pinewild and dark ruins", "A raised head warns of a sweep. Back away.", 22, 7),
            new(NpcKind.SlateRattler, NpcFamily.Enemy, "slate_rattler", "Slate Rattler", 0.54f, "Dark Slate caves", "Listen for rising clicks. A lit bend stops its rush.", 20, 7),
            new(NpcKind.Siltmaw, NpcFamily.Enemy, "siltmaw", "Siltmaw", 0.75f, "Shaded freshwater shallows", "Step clear of the ripples and light the bank.", 30, 10),
            new(NpcKind.RimeProwler, NpcFamily.Enemy, "rime_prowler", "Rime Prowler", 1.1f, "Tundra dens", "Its crouch warns of a pounce. Place a light in the snow.", 30, 11),
            new(NpcKind.RiftSkimmer, NpcFamily.Enemy, "rift_skimmer", "Rift Skimmer", 0.62f, "Large cave voids", "Cross its glide path before it dives.", 20, 8),
            new(NpcKind.Saltclaw, NpcFamily.Enemy, "saltclaw", "Saltclaw", 0.9f, "Dark brine ledges", "It rakes the water before a sweep. Use a waterproof lamp.", 34, 11)
        };

        public static readonly System.Collections.Generic.IReadOnlyList<NpcKind> Residents;
        static readonly int[] ProfileIndices = new int[Entries.Length];
        static readonly NpcKind?[] StoryOwners = new NpcKind?[QuestCount];

        static NpcCatalog()
        {
            if (Entries.Length != Enum.GetValues(typeof(NpcKind)).Length || Entries.Length > 64 || QuestCount > 16)
                throw new InvalidOperationException("Population or quest mask capacity exceeded.");
            var residents = new System.Collections.Generic.List<NpcKind>();
            for (int i = 0; i < Entries.Length; i++)
            {
                var def = Entries[i];
                if ((int)def.Kind != i) throw new InvalidOperationException("Mismatched catalog row " + def.Id);
                ProfileIndices[i] = def.Family == NpcFamily.Resident ? residents.Count : -1;
                if (def.Family != NpcFamily.Resident) continue;
                residents.Add(def.Kind);
                var story = ResidentProfile.For(def.Kind).Quest;
                if (story == NpcQuest.Lanterns || StoryOwners[(int)story].HasValue)
                    throw new InvalidOperationException("Duplicate personal story for " + def.Id);
                StoryOwners[(int)story] = def.Kind;
            }
            if (residents.Count + 1 != QuestCount)
                throw new InvalidOperationException("A personal story needs a resident.");
            Residents = residents.AsReadOnly();
        }

        public static NpcDefinition Get(NpcKind kind) => Entries[(int)kind];
        public static int ProfileIndex(this NpcKind kind) => ProfileIndices[(int)kind];
        public static bool Named(this NpcKind kind) => Get(kind).Family == NpcFamily.Resident;
        public static bool ChangesHair(this NpcKind kind) => kind is NpcKind.Clara or NpcKind.Della or NpcKind.Kate;
        public static int AppearanceCount(this NpcKind kind) => kind.ChangesHair() ? 4 : kind.Worker() ? 6 : 1;
        public static bool Worker(this NpcKind kind) => Get(kind).Family == NpcFamily.Worker;
        public static NpcMotion Motion(this NpcKind kind) => kind switch
        {
            NpcKind.Siltmaw or NpcKind.SiltbackTerrapin => NpcMotion.FreshBank,
            NpcKind.Saltclaw => NpcMotion.BrineBank,
            NpcKind.KelpbackRay => NpcMotion.Ray,
            NpcKind.SaltfanShrimp => NpcMotion.Brine,
            NpcKind.RiftSkimmer => NpcMotion.Glide,
            NpcKind.Sailbill => NpcMotion.Shorebird,
            _ => Get(kind).Family switch
            {
                NpcFamily.Water => NpcMotion.Fresh,
                NpcFamily.Air => NpcMotion.Fly,
                _ => NpcMotion.Walk
            }
        };
        public static bool Animal(this NpcKind kind) => Get(kind).Family is NpcFamily.Land or NpcFamily.Water or NpcFamily.Air;
        public static bool Domestic(this NpcKind kind) => kind == NpcKind.Tuftback || kind == NpcKind.Sailbill;
        public static bool Hostile(this NpcKind kind) => Get(kind).Family == NpcFamily.Enemy;
        public static ItemId Food(NpcKind kind) => kind == NpcKind.Tuftback ? ItemId.GrainBundle : ItemId.BerryCluster;
        public static string Trust(int level) => level switch
        {
            0 => "Stranger", 1 => "Acquaintance", 2 => "Friend", 3 => "Trusted Friend", _ => "Companion"
        };

        // A joint quest has no single owner. Wire kind, biography slot and
        // story identifier have independent orderings.
        public static NpcKind? StoryOwner(NpcQuest story) => StoryOwners[(int)story];

        public static string QuestTitle(NpcQuest quest) => quest switch
        {
            NpcQuest.Sundown => "Before the Sun Goes Down",
            NpcQuest.Forge => "The Forge That Fell Silent",
            NpcQuest.Beneath => "Beneath the World",
            NpcQuest.Home => "A Place to Call Home",
            NpcQuest.Light => "The Light Between Us",
            NpcQuest.Rescue => "The Last One Home",
            NpcQuest.EmptyTable => "The Empty Table",
            NpcQuest.Windows => "A Light in Every Window",
            NpcQuest.Waterline => "Below the Waterline",
            NpcQuest.Passage => "Safe Passage",
            NpcQuest.Lanterns => "Where the Lanterns Grow",
            _ => throw new ArgumentOutOfRangeException(nameof(quest))
        };
    }
}
