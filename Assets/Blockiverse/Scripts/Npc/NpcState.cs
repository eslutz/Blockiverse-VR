using System;
using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;

namespace Blockiverse.Npc
{
    public interface INpcEnvironment
    {
        // 0..15 independent of the renderer's dynamic light budget.
        int LightAt(BlockPosition feet);

        // The same scale without lamps, fires or glowing blocks. Soil crops grow by this alone.
        int SunlightAt(BlockPosition feet) => LightAt(feet);
    }

    public readonly struct NpcPlayer
    {
        public readonly string Key;
        public readonly BlockPosition Feet, Light;
        public readonly int Emission, EquippedSlot;
        public readonly float ForwardX, ForwardZ;
        public readonly Inventory Bag;
        public readonly bool Moving, Adult;
        public readonly PlayerCapsule Capsule;

        public NpcPlayer(string key, BlockPosition feet, Inventory bag, int equippedSlot = -1,
            float forwardX = 0, float forwardZ = 1, BlockPosition light = default, int emission = 0, bool moving = false,
            bool adult = false, PlayerCapsule? capsule = null)
        {
            Key = key;
            Feet = feet;
            Bag = bag;
            EquippedSlot = equippedSlot;
            ForwardX = forwardX;
            ForwardZ = forwardZ;
            Light = light;
            Emission = Math.Clamp(emission, 0, LightSources.Maximum);
            Moving = moving;
            Adult = adult;
            Capsule = capsule ?? new PlayerCapsule(feet.X + .5f, feet.Y, feet.Z + .5f, PlayerCapsule.StandingHeight);
        }
    }

    [Serializable]
    public sealed class NpcProfile
    {
        public string key;
        public ulong seen;
        public int accepted, completed, objectives;
        public NpcRelationshipState[] relationships = CreateRelationships();
        public int group, proposed, consent;
        [NonSerialized] public NpcVisit visit;
        public int gardenProgress;
        public bool stayingAtInn;

        // Only the host's save carries the mount coordinates. A remote journal
        // needs the award state to offer the right conversation with Nell.
        public StoryAward award;
        public int lightX, lightY, lightZ;
        public BlockPosition EverlightMount => new(lightX, lightY, lightZ);
        public bool FinishedStory => (completed & StoryMask) == StoryMask;
        public bool AwardPending => award is StoryAward.Everlight or StoryAward.Lumen;
        // The release story is fixed even if a later update adds side quests.
        public const int StoryMask = (1 << ((int)NpcQuest.Lanterns + 1)) - 1;
        public static int ResidentMask => (1 << NpcCatalog.PeopleCount) - 1;

        static NpcRelationshipState[] CreateRelationships()
        {
            var result = new NpcRelationshipState[NpcCatalog.PeopleCount];
            for (int i = 0; i < result.Length; i++) result[i] = new NpcRelationshipState();
            return result;
        }

        public NpcRelationshipState Feelings(NpcKind resident) => relationships[resident.ProfileIndex()];

        public bool RelationshipsValid(int day)
        {
            if (relationships == null || relationships.Length != NpcCatalog.PeopleCount ||
                ((group | proposed) & ~ResidentMask) != 0 || (consent & ~proposed) != 0 ||
                (group != 0 && (group & (group - 1)) == 0)) return false;
            int exclusive = 0, partners = 0;
            int pair = (1 << NpcKind.Clara.ProfileIndex()) | (1 << NpcKind.Della.ProfileIndex());
            // A proposal always retains the current group until everyone has
            // voted on the new roster. The final vote commits it in one step.
            if (((group & pair) != 0 && (group & pair) != pair) ||
                ((proposed & pair) != 0 && (proposed & pair) != pair) ||
                (proposed != 0 && ((proposed & group) != group || consent == proposed))) return false;
            for (int i = 0; i < relationships.Length; i++)
            {
                var state = relationships[i];
                if (state == null || !state.IsValid(day) ||
                    (state.disclosed & (1 << i)) != 0 ||
                    ((group & (1 << i)) != 0) != (state.agreement == Agreement.Group)) return false;
                var preferences = ResidentProfile.For(NpcCatalog.Residents[i]);
                if ((proposed & (1 << i)) != 0 && (state.stage < Courtship.Dating ||
                    (preferences.Accepts & Arrangement.Group) == 0)) return false;
                if (state.agreement != Agreement.None &&
                    ((int)preferences.Accepts & (1 << ((int)state.agreement - 1))) == 0) return false;
                if (state.agreement == Agreement.Exclusive) exclusive++;
                if (state.stage == Courtship.Partnership) partners++;
            }
            var clara = Feelings(NpcKind.Clara);
            var della = Feelings(NpcKind.Della);
            if ((clara.stage >= Courtship.Dating) != (della.stage >= Courtship.Dating)) return false;
            return exclusive == 0 || partners == 1;
        }
        public int bodySlot = -1;
        public int expeditionDay = -1;
        public long safeUntil, nextStrike, rescuedAt;
        // The last tick this player was observed. Picks which disconnected
        // profile to evict at the cap. Optional in v1: older saves load it as 0.
        public long lastSeenTick;
        public int homeX, homeY, homeZ;
        public int trailProgress;

        public bool Knows(NpcKind kind) => (seen & (1UL << (int)kind)) != 0;
        public bool Started(NpcQuest quest) => (accepted & (1 << (int)quest)) != 0;
        public bool Done(NpcQuest quest) => (completed & (1 << (int)quest)) != 0;
        public bool Achieved(NpcQuest quest) => (objectives & (1 << (int)quest)) != 0;
        public void Mark(NpcQuest quest) => objectives |= 1 << (int)quest;
        public BlockPosition Home => new(homeX, homeY, homeZ);

        // Cosmetic variation is local to the conversation, independent of the
        // saved daily trust gate and never part of another player's journal.
        [NonSerialized] byte[] replies;

        internal int NextReply(NpcKind kind)
        {
            replies ??= new byte[NpcCatalog.PeopleCount];
            int i = kind.ProfileIndex();
            int value = replies[i];
            replies[i] = (byte)((value + 1) % 4);
            return value;
        }

        // Only local presentation can receive transient invitations.
        public NpcProfile JournalCopy()
        {
            var local = Copy();
            local.visit = visit;
            return local;
        }

        public NpcProfile Copy()
        {
            var copy = (NpcProfile)MemberwiseClone();
            copy.relationships = Array.ConvertAll(relationships, state => state.Copy());
            copy.replies = null;
            copy.visit = default;
            return copy;
        }
    }

    [Serializable]
    public sealed class NpcActor
    {
        public int id, x, y, z, homeX, homeY, homeZ, hp;
        public NpcKind kind;
        public NpcAction action;
        public byte facing, variant;
        // Low nibble is the seat or pillow, high nibble is the prop surface.
        // Both are adjacent to the standing cell. Zero means no claim.
        public byte furniture;
        public NpcWorkshopState workshop;
        [NonSerialized] internal NpcWorkshop workbench;
        [NonSerialized] internal byte workVisual;
        [NonSerialized] internal BlockPosition failedPlace;
        [NonSerialized] internal long retryPlace;
        [NonSerialized] internal bool arrivedHome;
        public string owner;
        public bool following, fleeing, young, stay, pasture;
        public int fedDay = -1, gatheredDay = -1, birthDay = -1, pairedDay = -10, dueDay = -1;
        public int feeds;
        public long restUntil, endTrip;
        // A pending hit or target is never replayed after a save/reconnect.
        [NonSerialized] public long nextMove, nextDecision, warningEnd, darkSince = -1, memoryUntil, nextCall, lastMoved;
        [NonSerialized] public long guardResumeTick;
        // How long a Talk pose holds after a conversation. Separate from restUntil,
        // which is Kate's post-escort cooldown and is saved.
        [NonSerialized] public long talkUntil, talkStarted;
        [NonSerialized] public string talkingTo;
        // Day-plan activity, chosen once per slot. Never saved: a restored actor chooses again.
        [NonSerialized] public int pastime = -1, pastimeDay = -1, wavedDay = -1;
        [NonSerialized] public byte pastimeSlot = 255;
        [NonSerialized] public long pastimeUntil, idleUntil;
        [NonSerialized] public string target, activityPlayer;
        [NonSerialized] public long activityUntil;
        [NonSerialized] public NpcRequest activity;
        [NonSerialized] public BlockPosition intent, lastSeen;
        [NonSerialized] public int stuck;
        [NonSerialized] internal long separatedSince = -1;
        [NonSerialized] internal NpcNavigation.DaylightPath retreat;
        [NonSerialized] internal NpcNavigation.WalkRoute commute;
        [NonSerialized] internal BlockPosition lastCell, routeGoal;
        [NonSerialized] internal bool reversing;
        [NonSerialized] internal BlockPosition refuge, avoidStep;
        [NonSerialized] internal long avoidUntil;
        [NonSerialized] internal int reversals;

        public BlockPosition Feet
        {
            get => new(x, y, z);
            set { x = value.X; y = value.Y; z = value.Z; }
        }
        public BlockPosition Home
        {
            get => new(homeX, homeY, homeZ);
            set { homeX = value.X; homeY = value.Y; homeZ = value.Z; }
        }
        public bool Tamed => kind.Domestic() && feeds >= 2 && !string.IsNullOrEmpty(owner);
        public BlockPosition InteractionCell => RestPlace.At(Feet, furniture & 15);

        public NpcActor Copy()
        {
            var actor = (NpcActor)MemberwiseClone();
            actor.workshop = workbench == null ? workshop.Copy() : workbench.Save();
            actor.workbench = null;
            actor.workVisual = 0;
            // In-memory snapshots must have the same boundaries as JSON. In
            // particular, loading never resumes a telegraphed hit or an old target.
            actor.target = actor.activityPlayer = null;
            actor.activityUntil = 0;
            actor.activity = default;
            actor.nextMove = actor.nextDecision = actor.warningEnd = actor.memoryUntil = 0;
            actor.nextCall = actor.guardResumeTick = actor.lastMoved = actor.talkUntil = actor.talkStarted = actor.stuck = 0;
            actor.talkingTo = null;
            actor.darkSince = -1;
            actor.intent = actor.lastSeen = default;
            actor.failedPlace = default;
            actor.retryPlace = 0;
            actor.arrivedHome = false;
            actor.retreat = default;
            actor.commute = null;
            actor.lastCell = actor.routeGoal = default;
            actor.reversing = false;
            actor.refuge = actor.avoidStep = default;
            actor.avoidUntil = actor.reversals = 0;
            actor.separatedSince = -1;
            return actor;
        }
    }

    // Host-only obligation attached to a generated doorway. Keep the absolute
    // world tick so reloading cannot restart the grace period or skip it.
    [Serializable]
    public struct NpcDoorClose
    {
        public int x, y, z;
        public long due;
        public BlockPosition Position => new(x, y, z);

        public NpcDoorClose(BlockPosition lower, long due)
        {
            x = lower.X;
            y = lower.Y;
            z = lower.Z;
            this.due = due;
        }
    }

    [Serializable]
    public sealed class NpcSave
    {
        public NpcDoorClose[] pendingDoors = Array.Empty<NpcDoorClose>();
        public GardenPlot[] gardens = Array.Empty<GardenPlot>();
        public NpcActor[] actors = Array.Empty<NpcActor>();
        public NpcProfile[] players = Array.Empty<NpcProfile>();
        public int nextId = 1, day;
        public float phase;
        public long nextSpawn;
        public bool populated, everlightPerPlayer;

        public NpcSave Copy()
        {
            var copy = (NpcSave)MemberwiseClone();
            if (pendingDoors.Length != 0) copy.pendingDoors = (NpcDoorClose[])pendingDoors.Clone();
            copy.gardens = Array.ConvertAll(gardens, b => b.Copy());
            copy.actors = Array.ConvertAll(actors, a => a.Copy());
            copy.players = Array.ConvertAll(players, p => p.Copy());
            return copy;
        }

        public bool IsValid(WorldBounds bounds) => TryValidate(bounds, out _);

        static bool Fail(out string reason, string why)
        {
            reason = why;
            return false;
        }

        // Says which part failed, so a rejected save or load can report it.
        public bool TryValidate(WorldBounds bounds, out string reason)
        {
            reason = null;
            if (!GardenPlot.Valid(gardens, bounds) || actors == null || actors.Length > NpcCatalog.MaxActors || players == null || players.Length > NpcSimulation.MaxProfiles ||
                day < 0 || day > 10000000 || nextId <= 0 || nextId > int.MaxValue - NpcCatalog.MaxActors ||
                !(phase >= 0 && phase < 1) || nextSpawn < 0) return Fail(out reason, "invalid header, caps or garden plots");
            if (pendingDoors == null || pendingDoors.Length > NpcCatalog.MaxActors * 2)
                return Fail(out reason, "invalid pending door count");
            if (pendingDoors.Length != 0)
            {
                var doors = new HashSet<BlockPosition>();
                foreach (var door in pendingDoors)
                    if (door.due < 0 || !bounds.Contains(door.Position) || door.y >= bounds.Height - 1 ||
                        !doors.Add(door.Position)) return Fail(out reason, "invalid pending door");
            }
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var mounts = new HashSet<BlockPosition>();
            bool reserved = false;
            foreach (var p in players)
            {
                if (p == null || string.IsNullOrWhiteSpace(p.key) || p.key.Length > 128 || !keys.Add(p.key) ||
                    (p.stayingAtInn && !p.Done(NpcQuest.Windows)) ||
                    !p.RelationshipsValid(day) || (p.gardenProgress & ~7) != 0 ||
                    p.bodySlot < -1 || p.bodySlot >= Inventory.DefaultSlotCount ||
                    !NpcCatalog.ValidDiscovery(p.seen) || ((p.accepted | p.objectives) & ~NpcCatalog.QuestMask) != 0 ||
                    (p.completed & ~p.accepted) != 0 || !bounds.WithinLimit(p.Home) || p.expeditionDay < -1 || p.expeditionDay > day ||
                    p.safeUntil < 0 || p.nextStrike < 0 || p.rescuedAt < 0 || p.lastSeenTick < 0 || (p.trailProgress & ~3) != 0) return Fail(out reason, $"invalid player profile {p?.key}");
                if (p.award == StoryAward.None) continue;
                bool consolation = p.award is StoryAward.Lumen or StoryAward.LumenClaimed;
                if (!p.FinishedStory || p.award > StoryAward.LumenClaimed ||
                    (consolation ? everlightPerPlayer : reserved && !everlightPerPlayer) ||
                    (p.award == StoryAward.Mounted && (!bounds.WithinLimit(p.EverlightMount) || !mounts.Add(p.EverlightMount))))
                    return Fail(out reason, "invalid story lantern entitlement");
                if (!consolation) reserved = true;
            }
            foreach (var bed in gardens)
            {
                bool recordsPlanter = !bed.wild && bed.kind == GardenKind.BrookRibbon;
                // A planted Brook Ribbon names a known planter, or none once
                // NpcSimulation.Forget has dropped that player's profile.
                if (recordsPlanter ? !string.IsNullOrEmpty(bed.plantedBy) && !keys.Contains(bed.plantedBy) : !string.IsNullOrEmpty(bed.plantedBy)) return Fail(out reason, "a garden records an unknown planter");
            }
            var ids = new HashSet<int>();
            int cast = 0, hostiles = 0, pets = 0, pasture = 0;
            foreach (var a in actors)
            {
                if (a == null || a.id < 1 || a.id >= nextId || !ids.Add(a.id) ||
                    (int)a.kind >= NpcCatalog.SpeciesCount || a.action > NpcAction.Last ||
                    !RestPlace.Valid(a.furniture, a.kind) ||
                    !a.workshop.Valid(a.kind, day) ||
                    !bounds.WithinLimit(a.Feet) || !bounds.WithinLimit(a.Home) || a.facing > 7 || a.variant >= a.kind.AppearanceCount() ||
                    a.restUntil < 0 || a.endTrip < 0 || a.fedDay < -1 || a.fedDay > day || a.gatheredDay < -1 ||
                    a.gatheredDay > day || a.birthDay < -1 || a.birthDay > day || a.pairedDay > day ||
                    a.dueDay < -1 || a.dueDay > day + 1 || (a.dueDay != -1 && (!a.Tamed || a.young)) ||
                    (a.young && (!a.Tamed || a.birthDay < 0)) || (a.feeds != 0 && string.IsNullOrEmpty(a.owner)) ||
                    a.hp < 0 || a.hp > NpcCatalog.Get(a.kind).Health || a.feeds < 0 || a.feeds > 2 ||
                    (!string.IsNullOrEmpty(a.owner) && (!keys.Contains(a.owner) || (!a.kind.Domestic() && a.kind != NpcKind.Kate)))) return Fail(out reason, $"invalid actor {a?.id} ({(a == null ? "null" : a.kind.ToString())})");
                if (a.kind.Named())
                {
                    int bit = 1 << a.kind.ProfileIndex();
                    if ((cast & bit) != 0) return Fail(out reason, $"two {a.kind} residents");
                    cast |= bit;
                }
                if (a.pasture && (a.kind != NpcKind.Tuftback || a.young || ++pasture > 2)) return Fail(out reason, "too many or invalid pasture animals");
                if (a.kind.Hostile() && (++hostiles > NpcCatalog.MaxHostiles || a.hp == 0)) return Fail(out reason, "too many or dead hostiles");
                if (a.Tamed)
                {
                    pets += a.dueDay >= 0 ? 2 : 1;
                    if (pets > NpcCatalog.MaxPets) return Fail(out reason, "too many pets");
                }
            }
            return true;
        }
    }

    // The only actor data visible to guests. Ownership is relative to the recipient.
    public readonly struct NpcView
    {
        public readonly int Id, Hp;
        public readonly NpcKind Kind;
        public readonly NpcAction Action;
        public readonly BlockPosition Feet;
        public readonly byte Facing, Variant, Flags, Light, Furniture;
        public bool Mine => (Flags & 1) != 0;
        public bool Tamed => (Flags & 2) != 0;
        public bool Young => (Flags & 4) != 0;
        public bool Following => (Flags & 8) != 0;
        public bool Fed => (Flags & 16) != 0;
        public bool Ready => (Flags & 32) != 0;
        public bool AtWorkshop => (Flags & 64) != 0 && Kind != NpcKind.Lamptender;
        public const int RefuelTicks = 3 * SimulationTime.TicksPerSecond;
        public const int PourTick = 44;
        // A working tender always faces a cardinally adjacent fixture. The two
        // high bits select its height and the other six carry actual host ticks.
        // Furniture and refueling are mutually exclusive in an actor snapshot.
        public readonly byte ActionDetail;
        public bool Refueling => IsRefuel(Kind, Action, Flags);
        public float RefuelProgress => Refueling ? (ActionDetail & 63) / (float)RefuelTicks : 0;
        public BlockPosition RefuelTarget => Refueling ?
            RestPlace.At(NpcNavigation.Offset(Feet, 0, ActionDetail >> 6, 0), Facing / 2 + 1) : default;
        static bool IsRefuel(NpcKind kind, NpcAction action, byte flags) =>
            kind == NpcKind.Lamptender && action == NpcAction.Work && (flags & 64) != 0;
        public BlockPosition InteractionCell => RestPlace.At(Feet, Furniture & 15);
        public bool FinishedBatch => (Flags & 128) != 0;

        public static bool ValidWorkFlags(NpcKind kind, NpcAction action, byte flags) =>
            flags < 64 || action == NpcAction.Work && (flags & 64) != 0 &&
                (kind is NpcKind.Clara or NpcKind.Bram || kind == NpcKind.Lamptender && (flags & 128) == 0);

        // The host derives the look from the saved world day. No random roll on load or join.
        public NpcView(NpcActor a, string key, int day, byte light) : this(a.id, a.kind, a.Feet, a.action, a.facing,
            a.kind.ChangesHair() ? (byte)(day % a.kind.AppearanceCount()) : a.variant, a.hp,
            (byte)((!string.IsNullOrEmpty(key) && a.owner == key ? 1 : 0) | (a.Tamed ? 2 : 0) |
            (a.young ? 4 : 0) | (a.following ? 8 : 0) | (a.fedDay == day ? 16 : 0) |
            (a.Tamed && !a.young && a.fedDay == day && a.gatheredDay != day ? 32 : 0) |
            (a.action == NpcAction.Work && a.activityPlayer == null ? a.workVisual : 0)), light, a.furniture,
            a.workVisual != 0 && a.workbench?.Lamp is BlockPosition lamp ? (byte)(lamp.Y - a.y) : (byte)0,
            a.workbench?.RefuelElapsed ?? 0) { }

        public NpcView(int id, NpcKind kind, BlockPosition feet, NpcAction action, byte facing, byte variant, int hp, byte flags,
            byte light = 15, byte furniture = 0, byte refuelHeight = 0, byte refuelTicks = 0)
        {
            Id = id;
            Kind = kind;
            Feet = feet;
            Action = action;
            Facing = facing;
            Variant = variant;
            Hp = hp;
            Flags = flags;
            Light = light;
            bool refueling = IsRefuel(kind, action, flags);
            Furniture = refueling ? (byte)0 : furniture;
            ActionDetail = refueling ? (byte)((refuelHeight << 6) | refuelTicks) : furniture;
        }

        public static bool TryFromWire(WorldBounds bounds, int id, NpcKind kind, BlockPosition feet, NpcAction action,
            byte facing, byte variant, byte hp, byte flags, byte light, byte detail, out NpcView view)
        {
            view = default;
            if (id <= 0 || !bounds.WithinLimit(feet) || (int)kind >= NpcCatalog.SpeciesCount ||
                action > NpcAction.Last || facing > 7 || variant >= kind.AppearanceCount() ||
                hp > NpcCatalog.Get(kind).Health || light > NpcCatalog.MaxLight || !ValidWorkFlags(kind, action, flags)) return false;
            bool refueling = IsRefuel(kind, action, flags);
            byte height = (byte)(detail >> 6), ticks = (byte)(detail & 63);
            if (refueling ? (facing & 1) != 0 || height > 2 || ticks > RefuelTicks : !RestPlace.Valid(detail, kind))
                return false;
            var candidate = new NpcView(id, kind, feet, action, facing, variant, hp, flags, light, detail, height, ticks);
            if (refueling && !bounds.WithinLimit(candidate.RefuelTarget)) return false;
            view = candidate;
            return true;
        }
    }

    // A reply keeps what the resident says apart from the system text the journal adds (#37).
    public readonly struct NpcResult
    {
        // The shared bound for a reply on the wire, and so for every authored line.
        public const int MaxText = 300;

        public readonly bool Accepted, InventoryChanged;
        public readonly int Actor;
        // Said aloud: the caption, and the key of the recorded clip. Never holds a line break.
        public readonly string Spoken;
        // Journal-only text such as an objective, a price, a route or a received item.
        // Never captioned or voiced. Null when the reply has none.
        public readonly string Detail;

        // The journal page: the spoken line, then any detail on the next line.
        public string Text => Detail == null ? Spoken : Spoken + "\n" + Detail;

        public NpcResult(bool accepted, string spoken, bool inventoryChanged = false, int actor = 0, string detail = null)
        {
            Actor = actor;
            Accepted = accepted;
            Spoken = spoken;
            Detail = detail;
            InventoryChanged = inventoryChanged;
        }

        public static NpcResult No(string spoken, string detail = null) => new(false, spoken, detail: detail);
        public static NpcResult Yes(string spoken, bool bag = false, string detail = null) => new(true, spoken, bag, detail: detail);

        // The reply message carries Text. Spoken never holds a line break,
        // so the first one is where the detail starts.
        public static NpcResult FromText(bool accepted, string text, int actor)
        {
            int split = text?.IndexOf('\n') ?? -1;
            return split < 0 ? new NpcResult(accepted, text, actor: actor)
                : new NpcResult(accepted, text.Substring(0, split), actor: actor, detail: text.Substring(split + 1));
        }
    }
}
