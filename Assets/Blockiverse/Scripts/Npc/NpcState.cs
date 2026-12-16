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
    }

    public readonly struct NpcPlayer
    {
        public readonly string Key;
        public readonly BlockPosition Feet, Light;
        public readonly int Emission, EquippedSlot;
        public readonly float ForwardX, ForwardZ;
        public readonly Inventory Bag;
        public readonly bool Moving, Adult;

        public NpcPlayer(string key, BlockPosition feet, Inventory bag, int equippedSlot = -1,
            float forwardX = 0, float forwardZ = 1, BlockPosition light = default, int emission = 0, bool moving = false, bool adult = false)
        {
            Key = key;
            Feet = feet;
            Bag = bag;
            EquippedSlot = equippedSlot;
            ForwardX = forwardX;
            ForwardZ = forwardZ;
            Light = light;
            Emission = emission;
            Moving = moving;
            Adult = adult;
        }
    }

    [Serializable]
    public sealed class NpcProfile
    {
        public string key;
        public int seen, accepted, completed, objectives;
        public int[] trust = new int[NpcCatalog.PeopleCount];
        public int[] conversationDay = { -1, -1, -1, -1, -1, -1 };
        public BanterChoice banter;
        public int bodySlot = -1;
        public int expeditionDay = -1;
        public long safeUntil, nextStrike, rescuedAt;
        public int homeX, homeY, homeZ;
        public int trailProgress;

        public bool Knows(NpcKind kind) => (seen & (1 << (int)kind)) != 0;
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
            int i = (int)kind;
            int value = replies[i];
            replies[i] = (byte)((value + 1) % 3);
            return value;
        }

        public NpcProfile Copy()
        {
            var copy = (NpcProfile)MemberwiseClone();
            copy.trust = (int[])trust.Clone();
            copy.conversationDay = (int[])conversationDay.Clone();
            copy.replies = null;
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
        public string owner;
        public bool following, fleeing, young, stay;
        public int fedDay = -1, gatheredDay = -1, birthDay = -1, pairedDay = -10, dueDay = -1;
        public int feeds;
        public long restUntil, endTrip;
        // A pending hit or target is never replayed after a save/reconnect.
        [NonSerialized] public long nextMove, nextDecision, warningEnd, darkSince = -1, memoryUntil, nextCall, lastMoved;
        [NonSerialized] public string target;
        [NonSerialized] public BlockPosition intent, lastSeen;
        [NonSerialized] public int stuck;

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

        public NpcActor Copy()
        {
            var actor = (NpcActor)MemberwiseClone();
            // In-memory snapshots must have the same boundaries as JSON. In
            // particular, loading never resumes a telegraphed hit or an old target.
            actor.target = null;
            actor.nextMove = actor.nextDecision = actor.warningEnd = actor.memoryUntil = 0;
            actor.nextCall = actor.lastMoved = actor.stuck = 0;
            actor.darkSince = -1;
            actor.intent = actor.lastSeen = default;
            return actor;
        }
    }

    [Serializable]
    public sealed class NpcSave
    {
        public NpcActor[] actors = Array.Empty<NpcActor>();
        public NpcProfile[] players = Array.Empty<NpcProfile>();
        public int nextId = 1, day;
        public float phase;
        public long nextSpawn;
        public bool populated;

        public NpcSave Copy()
        {
            var copy = (NpcSave)MemberwiseClone();
            copy.actors = Array.ConvertAll(actors, a => a.Copy());
            copy.players = Array.ConvertAll(players, p => p.Copy());
            return copy;
        }

        public bool IsValid(WorldBounds bounds)
        {
            if (actors == null || actors.Length > NpcCatalog.MaxActors || players == null || players.Length > 128 ||
                day < 0 || day > 10000000 || nextId <= 0 || nextId > int.MaxValue - NpcCatalog.MaxActors ||
                !(phase >= 0 && phase < 1) || nextSpawn < 0) return false;
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in players)
            {
                if (p == null || string.IsNullOrWhiteSpace(p.key) || p.key.Length > 128 || !keys.Add(p.key) ||
                    p.trust == null || p.trust.Length != NpcCatalog.PeopleCount ||
                    p.conversationDay == null || p.conversationDay.Length != NpcCatalog.PeopleCount ||
                    p.bodySlot < -1 || p.bodySlot >= Inventory.DefaultSlotCount || p.banter > BanterChoice.Friendly ||
                    (p.seen >> NpcCatalog.SpeciesCount) != 0 || (p.accepted >> 7) != 0 || (p.objectives >> 7) != 0 ||
                    (p.completed & ~p.accepted) != 0 || !bounds.Contains(p.Home) || p.expeditionDay < -1 || p.expeditionDay > day ||
                    p.safeUntil < 0 || p.nextStrike < 0 || p.rescuedAt < 0 || (p.trailProgress & ~1) != 0) return false;
                foreach (var level in p.trust) if (level < 0 || level > 4) return false;
                foreach (var date in p.conversationDay) if (date < -1 || date > day) return false;
            }
            var ids = new HashSet<int>();
            int cast = 0, hostiles = 0, pets = 0;
            foreach (var a in actors)
            {
                if (a == null || a.id < 1 || a.id >= nextId || !ids.Add(a.id) ||
                    (int)a.kind >= NpcCatalog.SpeciesCount || a.action > NpcAction.Celebrate ||
                    !bounds.Contains(a.Feet) || !bounds.Contains(a.Home) || a.facing > 7 || a.variant >= 6 ||
                    a.restUntil < 0 || a.endTrip < 0 || a.fedDay < -1 || a.fedDay > day || a.gatheredDay < -1 ||
                    a.gatheredDay > day || a.birthDay < -1 || a.birthDay > day || a.pairedDay > day ||
                    a.dueDay < -1 || a.dueDay > day + 1 || (a.dueDay != -1 && (!a.Tamed || a.young)) ||
                    (a.young && (!a.Tamed || a.birthDay < 0)) || (a.feeds != 0 && string.IsNullOrEmpty(a.owner)) ||
                    a.hp < 0 || a.hp > NpcCatalog.Get(a.kind).Health || a.feeds < 0 || a.feeds > 2 ||
                    (!string.IsNullOrEmpty(a.owner) && (!keys.Contains(a.owner) || (!a.kind.Domestic() && a.kind != NpcKind.Kate)))) return false;
                if (a.kind.Named())
                {
                    int bit = 1 << (int)a.kind;
                    if ((cast & bit) != 0) return false;
                    cast |= bit;
                }
                if (a.kind.Hostile() && (++hostiles > NpcCatalog.MaxHostiles || a.hp == 0)) return false;
                if (a.Tamed)
                {
                    pets += a.dueDay >= 0 ? 2 : 1;
                    if (pets > NpcCatalog.MaxPets) return false;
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
        public readonly byte Facing, Variant, Flags, Light;
        public bool Mine => (Flags & 1) != 0;
        public bool Tamed => (Flags & 2) != 0;
        public bool Young => (Flags & 4) != 0;
        public bool Following => (Flags & 8) != 0;
        public bool Fed => (Flags & 16) != 0;
        public bool Ready => (Flags & 32) != 0;

        // The host derives the look from the saved world day. No random roll on load or join.
        public NpcView(NpcActor a, string key, int day, byte light) : this(a.id, a.kind, a.Feet, a.action, a.facing,
            a.kind.ChangesHair() ? (byte)(day % a.kind.AppearanceCount()) : a.variant, a.hp,
            (byte)((!string.IsNullOrEmpty(key) && a.owner == key ? 1 : 0) | (a.Tamed ? 2 : 0) |
            (a.young ? 4 : 0) | (a.following ? 8 : 0) | (a.fedDay == day ? 16 : 0) |
            (a.Tamed && !a.young && a.fedDay == day && a.gatheredDay != day ? 32 : 0)), light) { }

        public NpcView(int id, NpcKind kind, BlockPosition feet, NpcAction action, byte facing, byte variant, int hp, byte flags,
            byte light = 15)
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
        }
    }

    public readonly struct NpcResult
    {
        public readonly bool Accepted, InventoryChanged;
        public readonly string Line;

        public NpcResult(bool accepted, string line, bool inventoryChanged = false)
        {
            Accepted = accepted;
            Line = line;
            InventoryChanged = inventoryChanged;
        }

        public static NpcResult No(string message) => new(false, message);
        public static NpcResult Yes(string message, bool bag = false) => new(true, message, bag);
    }
}
