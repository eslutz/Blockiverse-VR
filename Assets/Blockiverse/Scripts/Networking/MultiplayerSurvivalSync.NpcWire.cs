using System;
using System.Collections.Generic;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Unity.Collections;
using Unity.Netcode;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        const string ActorsMessage = "Blockiverse.Population";
        static readonly Unity.Profiling.ProfilerMarker SendNpcMarker = new("Blockiverse.Npc.SendSnapshot");
        static readonly Unity.Profiling.ProfilerMarker ReceiveNpcMarker = new("Blockiverse.Npc.ReceiveSnapshot");
        const string RequestMessage = "Blockiverse.Population.Request";
        const string ReplyMessage = "Blockiverse.Population.Reply";
        const string DamageMessage = "Blockiverse.Population.Damage";
        const int ViewBytes = 17;
        // Fixed fields plus five bytes of private social context per resident.
        static int HeaderBytes => 12 + 6 + 8 + 6 + 4 + 5 * NpcCatalog.PeopleCount + 1;
        readonly Dictionary<ulong, uint> npcSequences = new();
        readonly List<NpcView> npcBuffer = new(NpcCatalog.MaxActors);
        readonly HashSet<int> npcIds = new();
        readonly NpcProfile pendingJournal = new();
        uint nextNpcRequest, lastNpcReply;
        int lastRequestedActor;
        long lastNpcSnapshot = -1;

        void RegisterPopulationMessages(CustomMessagingManager messages)
        {
            messages.RegisterNamedMessageHandler(RestRequest, ReceiveRestRequest);
            messages.RegisterNamedMessageHandler(RestUpdate, ReceiveRestUpdate);
            messages.RegisterNamedMessageHandler(GardensMessage, ReceiveGardens);
            messages.RegisterNamedMessageHandler(ActorsMessage, ReceiveNpcSnapshot);
            messages.RegisterNamedMessageHandler(RequestMessage, ReceiveNpcRequest);
            messages.RegisterNamedMessageHandler(ReplyMessage, ReceiveNpcReply);
            messages.RegisterNamedMessageHandler(DamageMessage, ReceiveNpcDamage);
        }

        void UnregisterPopulationMessages(CustomMessagingManager messages)
        {
            messages.UnregisterNamedMessageHandler(RestRequest);
            messages.UnregisterNamedMessageHandler(RestUpdate);
            messages.UnregisterNamedMessageHandler(GardensMessage);
            messages.UnregisterNamedMessageHandler(ActorsMessage);
            messages.UnregisterNamedMessageHandler(RequestMessage);
            messages.UnregisterNamedMessageHandler(ReplyMessage);
            messages.UnregisterNamedMessageHandler(DamageMessage);
        }

        bool ReadyForNpcs => HasHostInventorySnapshotForSession &&
            (chunkAuthoritySync == null || chunkAuthoritySync.HasHostGenerationSnapshotForSession) &&
            worldManager != null && worldManager.GameMode == WorldGameMode.Survival && worldManager.World != null;

        // Shared by the reply writer and reader. Longer lines are cut on the host.
        // The reply carries NpcResult.Text, unchanged since before the Spoken/Detail split.
        const int MaxNpcLine = NpcResult.MaxText;

        void SendNpcSnapshot(ulong client, NpcPlayer player, bool empty = false)
        {
            using var sample = SendNpcMarker.Auto();
            if (!CanShareInventoryWith(client)) return;
            // A stale pose clears the last view, but must never allocate a journal
            // (and potentially evict another player) before the first observation.
            var p = population.ExistingProfile(player.Key);
            if (p == null) return;
            if (!empty && populationTick % 20 < NpcSimulation.Period) SendGardens(client, player);
            npcBuffer.Clear();
            if (!empty) CollectNearby(player, npcBuffer);
            // A complete single datagram view repairs a dropped datagram on the next tick.
            // Each recipient sees only their own progress and relative ownership flags.
            using var w = new FastBufferWriter(HeaderBytes + ViewBytes * npcBuffer.Count, Allocator.Temp);
            w.WriteValueSafe(populationWorld.Seed);
            w.WriteValueSafe(populationTick);
            w.WriteValueSafe((short)SurveyPoint.X);
            w.WriteValueSafe((short)SurveyPoint.Y);
            w.WriteValueSafe((short)SurveyPoint.Z);
            w.WriteValueSafe(p.seen);
            w.WriteValueSafe((ushort)p.accepted);
            w.WriteValueSafe((ushort)p.completed);
            w.WriteValueSafe((ushort)p.objectives);
            w.WriteByteSafe((byte)p.gardenProgress);
            w.WriteByteSafe((byte)(p.bodySlot + 1));
            w.WriteByteSafe((byte)p.trailProgress);
            w.WriteByteSafe((byte)(p.stayingAtInn ? 1 : 0));
            foreach (var state in p.relationships)
            {
                w.WriteByteSafe((byte)state.trust);
                w.WriteByteSafe((byte)(state.affection + 100));
                w.WriteByteSafe((byte)state.respect);
                w.WriteByteSafe((byte)state.mood);
                w.WriteByteSafe((byte)(state.grievances | (state.met ? 8 : 0) | (state.promiseDue >= 0 ? 16 : 0) |
                    (state.givingSpace ? 32 : 0) | (state.RespectedSpace ? 64 : 0)));
            }
            w.WriteByteSafe((byte)npcBuffer.Count);
            foreach (var a in npcBuffer)
            {
                w.WriteValueSafe(a.Id);
                w.WriteValueSafe((short)a.Feet.X);
                w.WriteValueSafe((short)a.Feet.Y);
                w.WriteValueSafe((short)a.Feet.Z);
                w.WriteByteSafe((byte)a.Kind);
                w.WriteByteSafe((byte)a.Action);
                // The same 0–15 sample that drives retreat also lights the model on
                // every peer, including held lights and occlusion from edited walls.
                w.WriteByteSafe((byte)((a.Light << 4) | a.Facing));
                w.WriteByteSafe(a.Variant);
                w.WriteByteSafe((byte)a.Hp);
                w.WriteByteSafe(a.Flags);
                w.WriteByteSafe(a.Furniture);
            }
            ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(ActorsMessage, client, w, NetworkDelivery.UnreliableSequenced);
        }

        void ReceiveNpcSnapshot(ulong sender, FastBufferReader r)
        {
            using var sample = ReceiveNpcMarker.Auto();
            if (!IsMessageFromHost(sender) || !ReadyForNpcs || !r.TryBeginRead(HeaderBytes)) return;
            var world = worldManager.World;
            if (world != populationWorld)
            {
                ResetGardens();
                populationWorld = world;
                population = null;
                lastNpcSnapshot = -1;
                journal = null;
                visibleNpcs.Clear();
            }
            r.ReadValueSafe(out int seed);
            r.ReadValueSafe(out long tick);
            if (seed != world.Seed || tick <= lastNpcSnapshot) return;
            r.ReadValueSafe(out short sx);
            r.ReadValueSafe(out short sy);
            r.ReadValueSafe(out short sz);
            var survey = new BlockPosition(sx, sy, sz);
            r.ReadValueSafe(out ulong seen);
            r.ReadValueSafe(out ushort accepted);
            r.ReadValueSafe(out ushort completed);
            r.ReadValueSafe(out ushort objectives);
            r.ReadByteSafe(out byte garden);
            r.ReadByteSafe(out byte body);
            r.ReadByteSafe(out byte trail);
            r.ReadByteSafe(out byte room);
            if (!world.Bounds.WithinLimit(survey) || !NpcCatalog.ValidDiscovery(seen) ||
                ((accepted | objectives) & ~NpcCatalog.QuestMask) != 0 || (completed & ~accepted) != 0 ||
                room > 1 || (room != 0 && (completed & (1 << (int)NpcQuest.Windows)) == 0) ||
                garden > 7 || body > Survival.Inventory.DefaultSlotCount || trail > 3)
            {
                RejectNpcSnapshot("journal header");
                return;
            }
            var p = pendingJournal;
            p.seen = seen;
            p.accepted = accepted;
            p.completed = completed;
            p.objectives = objectives;
            p.gardenProgress = garden;
            p.bodySlot = body - 1;
            p.trailProgress = trail;
            p.stayingAtInn = room != 0;
            bool dirty = journal == null || journal.seen != seen || journal.accepted != accepted || journal.completed != completed ||
                journal.objectives != objectives || journal.gardenProgress != garden ||
                journal.bodySlot != p.bodySlot || journal.trailProgress != trail || journal.stayingAtInn != p.stayingAtInn;
            for (int i = 0; i < p.relationships.Length; i++)
            {
                r.ReadByteSafe(out byte trust);
                r.ReadByteSafe(out byte affection);
                r.ReadByteSafe(out byte respect);
                r.ReadByteSafe(out byte mood);
                r.ReadByteSafe(out byte social);
                if (trust > 100 || affection > 200 || respect > 100 || mood > (byte)NpcMood.Playful ||
                    social > 127 || (social & 7) > 5 || (social & 96) == 96 || ((social & 32) != 0 && (social & 8) == 0))
                {
                    RejectNpcSnapshot("relationship " + i);
                    return;
                }
                var state = p.relationships[i];
                state.trust = trust;
                state.affection = affection - 100;
                state.respect = respect;
                state.mood = (NpcMood)mood;
                state.grievances = social & 7;
                state.met = (social & 8) != 0;
                state.promiseDue = (social & 16) != 0 ? 0 : -1;
                state.givingSpace = (social & 32) != 0;
                state.lastingEvents = (social & 64) != 0 ? 1 << (int)Deed.Boundary : 0;
                var old = journal?.relationships[i];
                dirty |= old == null || old.trust != trust || old.affection != state.affection ||
                    old.respect != respect || old.mood != state.mood || old.grievances != state.grievances ||
                    old.met != state.met || old.promiseDue != state.promiseDue ||
                    old.givingSpace != state.givingSpace || old.RespectedSpace != state.RespectedSpace;
            }
            r.ReadByteSafe(out byte count);
            if (count > NpcCatalog.MaxActors || r.Length - r.Position != ViewBytes * count)
            {
                RejectNpcSnapshot("actor count " + count);
                return;
            }
            npcBuffer.Clear();
            npcIds.Clear();
            for (int i = 0; i < count; i++)
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out short x);
                r.ReadValueSafe(out short y);
                r.ReadValueSafe(out short z);
                r.ReadByteSafe(out byte kind);
                r.ReadByteSafe(out byte action);
                r.ReadByteSafe(out byte pose);
                byte facing = (byte)(pose & 15), light = (byte)(pose >> 4);
                r.ReadByteSafe(out byte variant);
                r.ReadByteSafe(out byte hp);
                r.ReadByteSafe(out byte flags);
                r.ReadByteSafe(out byte furniture);
                var feet = new BlockPosition(x, y, z);
                if (id <= 0 || !npcIds.Add(id) || !world.Bounds.WithinLimit(feet) || kind >= NpcCatalog.SpeciesCount ||
                    action > (int)NpcAction.Last || !RestPlace.Valid(furniture, (NpcKind)kind) ||
                    facing > 7 || variant >= ((NpcKind)kind).AppearanceCount() || hp > NpcCatalog.Get((NpcKind)kind).Health ||
                    !NpcView.ValidWorkFlags((NpcKind)kind, (NpcAction)action, flags))
                {
                    RejectNpcSnapshot($"actor {id} kind {kind} action {action}");
                    return;
                }
                npcBuffer.Add(new NpcView(id, (NpcKind)kind, feet, (NpcAction)action, facing, variant, hp, flags, light, furniture));
            }
            lastNpcSnapshot = tick;
            SurveyPoint = survey;
            visibleNpcs.Clear();
            visibleNpcs.AddRange(npcBuffer);
            if (dirty)
            {
                journal = p.Copy();
                JournalChanged?.Invoke();
            }
        }

        bool SendNpcRequest(int id, NpcRequest request, bool? strikeLeft)
        {
            if (!ReadyForNpcs) return false;
            using var w = new FastBufferWriter(14, Allocator.Temp);
            if (++nextNpcRequest == 0) nextNpcRequest++;
            lastRequestedActor = ReplyActor(id, request);
            w.WriteValueSafe(nextNpcRequest);
            w.WriteValueSafe(worldManager.World.Seed);
            w.WriteValueSafe(id);
            w.WriteByteSafe((byte)request);
            w.WriteByteSafe((byte)(strikeLeft.HasValue ? strikeLeft.Value ? 1 : 2 : 0));
            ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, w);
            return true;
        }

        void ReceiveNpcRequest(ulong client, FastBufferReader r)
        {
            if (!CanProcessHostRequests() || client == ResolveLocalClientId() || !CanShareInventoryWith(client) ||
                r.Length - r.Position != 14 || populationWorld == null) return;
            if (!hostCommandRateLimiter.TryConsume(client, HostCommandTimeSeconds))
            {
                NoteViolation(client, "population command flood");
                return;
            }
            r.ReadValueSafe(out uint serial);
            r.ReadValueSafe(out int seed);
            r.ReadValueSafe(out int id);
            r.ReadByteSafe(out byte kind);
            r.ReadByteSafe(out byte hand);
            if (hand > 2 || (hand != 0 && kind != (byte)NpcRequest.Strike)) return;
            if (serial == 0 || seed != populationWorld.Seed || kind > (byte)NpcRequest.Last ||
                (npcSequences.TryGetValue(client, out uint last) && unchecked((int)(serial - last)) <= 0)) return;
            npcSequences[client] = serial;
            var result = ProcessNpcRequest(client, id, (NpcRequest)kind, hand == 0 ? (bool?)null : hand == 1);
            string line = result.Text ?? string.Empty;
            if (line.Length > MaxNpcLine) line = line.Substring(0, MaxNpcLine);
            using var w = new FastBufferWriter(16 + 4 * MaxNpcLine, Allocator.Temp);
            w.WriteValueSafe(serial);
            w.WriteByteSafe((byte)(result.Accepted ? 1 : 0));
            w.WriteValueSafe(line);
            ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(ReplyMessage, client, w);
        }

        bool npcRejectionLogged;

        // Every rejection keeps the previous view. Say so once per session, so a
        // guest whose residents stop moving leaves a trace in the log.
        void RejectNpcSnapshot(string stage)
        {
            if (npcRejectionLogged) return;
            npcRejectionLogged = true;
            Core.BlockiverseLog.Warning(Core.BlockiverseLogCategory.Networking,
                $"Ignored a population snapshot from the host: invalid {stage}.", this);
        }

        void ReceiveNpcReply(ulong sender, FastBufferReader r)
        {
            if (!IsMessageFromHost(sender) || !ReadyForNpcs || !r.TryBeginRead(5)) return;
            r.ReadValueSafe(out uint serial);
            r.ReadByteSafe(out byte accepted);
            if (accepted > 1 || unchecked((int)(serial - lastNpcReply)) <= 0 || unchecked((int)(nextNpcRequest - serial)) < 0 ||
                !SurvivalSyncWireCodec.TryReadBoundedNetworkString(ref r, MaxNpcLine, out string line) || r.Position != r.Length) return;
            lastNpcReply = serial;
            NpcRequestFinished?.Invoke(serial, accepted == 1, line);
            // Older replies cannot be attributed to the newest interlocutor.
            if (serial == nextNpcRequest)
                NpcFeedback?.Invoke(NpcResult.FromText(accepted == 1, line, lastRequestedActor));
        }

        void SendNpcDamage(ulong client, int amount)
        {
            if (!CanShareInventoryWith(client)) return;
            using var w = new FastBufferWriter(5, Allocator.Temp);
            w.WriteValueSafe(populationWorld.Seed);
            w.WriteByteSafe((byte)amount);
            ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(DamageMessage, client, w, NetworkDelivery.ReliableSequenced);
        }

        void ReceiveNpcDamage(ulong sender, FastBufferReader r)
        {
            if (!IsMessageFromHost(sender) || !ReadyForNpcs || r.Length - r.Position != 5) return;
            r.ReadValueSafe(out int seed);
            r.ReadByteSafe(out byte damage);
            if (seed == worldManager.World.Seed && damage > 0 && damage <= 16) EncounterDamage?.Invoke(damage);
        }
    }
}
