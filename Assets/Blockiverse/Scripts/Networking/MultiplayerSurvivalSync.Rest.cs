using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        const string RestRequest = "Blockiverse.Rest.Request";
        const string RestUpdate = "Blockiverse.Rest.State";
        const int SleepBatch = 96;
        enum RestOp : byte { Sit, Leave, Died, Ready, Ack }

        readonly struct Claim
        {
            public readonly BlockPosition Place;
            public readonly bool Sleeping;
            public readonly Vector3 Head;
            public Claim(BlockPosition place, bool sleeping, Vector3 head)
            {
                Place = place;
                Sleeping = sleeping;
                Head = head;
            }
        }

        readonly Dictionary<ulong, Claim> resting = new();
        readonly HashSet<ulong> readyToRest = new(), awaitingSleepAck = new(), respawning = new();
        readonly List<ulong> restScratch = new();
        readonly HashSet<ulong> threatenedSleepers = new();
        long sentThrough;
        bool restDirty, announcedReady;
        double ackDeadline, peerDeadline;
        int lastSleeping, lastActive;
        public bool LocalResting { get; private set; }
        public BlockPosition? LocalSeat { get; private set; }
        public event Action<string> RestFeedback;
        public event Action<bool> RestRequestFinished;

        bool PlayerUsing(BlockPosition p)
        {
            foreach (var claim in resting.Values)
                if (claim.Place == p) return true;
            return false;
        }

        void ForgetRest(ulong id)
        {
            if (resting.Remove(id) | readyToRest.Remove(id) | respawning.Remove(id)) restDirty = true;
            awaitingSleepAck.Remove(id);
        }

        void ResetRest()
        {
            if (worldManager != null && worldManager.WorldTimeClock != null) worldManager.WorldTimeClock.Sleeping = false;
            LocalSeat = null;
            LocalResting = restDirty = announcedReady = false;
            lastActive = lastSleeping = 0;
            sentThrough = 0;
            resting.Clear();
            threatenedSleepers.Clear();
            readyToRest.Clear();
            awaitingSleepAck.Clear();
            respawning.Clear();
        }

        public void LeaveFurniture()
        {
            if (!LocalResting) return;
            LocalResting = false;
            LocalSeat = null;
            RestCommand(RestOp.Leave);
        }

        public void SetAwaitingRespawn(bool dead) => RestCommand(dead ? RestOp.Died : RestOp.Ready);

        SurvivalCommandResult SubmitRest(BlockPosition target, out bool sent)
        {
            sent = IsActiveClientOnly();
            bool accepted = RestCommand(RestOp.Sit, target);
            if (!accepted) return SurvivalCommandResult.Reject(SurvivalCommandKind.None, SurvivalCommandFailureReason.OutOfReach, 0);
            return sent ? SurvivalCommandResult.RequestSent(SurvivalCommandKind.None, 0) :
                SurvivalCommandResult.Accept(SurvivalCommandKind.None, requestId: 0);
        }

        bool RestCommand(RestOp op, BlockPosition p = default, long tick = 0)
        {
            if (worldManager == null || worldManager.World == null || worldManager.GameMode != WorldGameMode.Survival) return false;
            if (!IsActiveClientOnly()) return ApplyRest(ResolveLocalClientId(), op, p, tick);
            if (!ReadyForNpcs) return false;
            using var w = new FastBufferWriter(25, Allocator.Temp);
            w.WriteByteSafe((byte)op);
            w.WriteValueSafe(worldManager.World.Seed);
            w.WriteValueSafe(p.X);
            w.WriteValueSafe(p.Y);
            w.WriteValueSafe(p.Z);
            w.WriteValueSafe(tick);
            ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(RestRequest, NetworkManager.ServerClientId, w);
            return true;
        }

        void ReceiveRestRequest(ulong id, FastBufferReader r)
        {
            if (!CanProcessHostRequests() || !CanShareInventoryWith(id) || id == ResolveLocalClientId() ||
                r.Length - r.Position != 25 || worldManager == null || worldManager.World == null) return;
            r.ReadByteSafe(out byte op);
            r.ReadValueSafe(out int seed);
            r.ReadValueSafe(out int x);
            r.ReadValueSafe(out int y);
            r.ReadValueSafe(out int z);
            r.ReadValueSafe(out long tick);
            if (seed != worldManager.World.Seed || op > (byte)RestOp.Ack ||
                op == (byte)RestOp.Sit && !hostCommandRateLimiter.TryConsume(id, HostCommandTimeSeconds)) return;
            ApplyRest(id, (RestOp)op, new BlockPosition(x, y, z), tick);
        }

        bool ApplyRest(ulong id, RestOp op, BlockPosition p, long tick)
        {
            if (op == RestOp.Ack)
            {
                if (tick == sentThrough) awaitingSleepAck.Remove(id);
                return true;
            }
            if (op == RestOp.Sit)
            {
                if (!TryClaim(id, p, out var claim))
                {
                    PublishRest(id, rejected: true);
                    return false;
                }
                if (claim.Sleeping && population?.SleepThreatened() == true)
                {
                    PublishRest(id, threatened: true);
                    return false;
                }
                resting[id] = claim;
            }
            else
            {
                if (op == RestOp.Ready)
                {
                    if (!(readyToRest.Add(id) | respawning.Remove(id))) return true;
                }
                else if (!(resting.Remove(id) | (op == RestOp.Died && respawning.Add(id)))) return true;
            }
            restDirty = true;
            if (id == ResolveLocalClientId()) PublishRest(id);
            return true;
        }

        bool TryClaim(ulong id, BlockPosition p, out Claim claim)
        {
            claim = default;
            var world = worldManager.World;
            if (respawning.Contains(id) || resting.ContainsKey(id) || !world.Contains(p) ||
                !WithinStationReach(id, p) || !TryResolveClientWorldPosition(id, out var head) ||
                !NpcNavigation.Clear(world, worldManager.Registry, ToBlockPosition(head), p)) return false;
            var block = world.GetBlock(p);
            bool bed = Furniture.IsBed(block);
            if (bed && (worldManager.WorldTimeClock == null ||
                WorldTimeClock.IsDay(worldManager.WorldTimeClock.NormalizedTime))) return false;
            var place = Furniture.Anchor(p, block);
            if (PlayerUsing(place) || population?.ResidentUsing(place) == true || !RestPlace.Usable(world, place, bed) ||
                bed && population?.ReservedInnBed(place, PopulationKey(id)) == true) return false;
            claim = new Claim(place, bed, head);
            return true;
        }

        bool Active(ulong id) => !respawning.Contains(id) && CanShareInventoryWith(id) &&
            (id == ResolveLocalClientId() || readyToRest.Contains(id));

        Func<bool> continueSleep;
        bool SleepDecision(WorldTimeClock clock)
        {
            if (population == null || populationWorld != worldManager.World || populationTick < 0 ||
                clock.TotalElapsedTicks < populationTick + NpcSimulation.Period) return true;
            return !AdvancePopulation(clock) || !population.SleepThreatened();
        }

        bool StillSleeping()
        {
            if (restDirty || worldManager == null || worldManager.World == null) return false;
            foreach (var entry in resting.Values)
                if (entry.Sleeping && !RestPlace.Usable(worldManager.World, entry.Place, true))
                    return false;
            return SleepDecision(worldManager.WorldTimeClock);
        }

        void WakeForThreat()
        {
            foreach (var pair in resting)
                if (pair.Value.Sleeping) threatenedSleepers.Add(pair.Key);
            foreach (var id in threatenedSleepers) resting.Remove(id);
            lastSleeping = 0;
            restDirty = true;
        }

        void UpdateRest()
        {
            var clock = worldManager != null ? worldManager.WorldTimeClock : null;
            if (clock == null || worldManager.World == null || worldManager.GameMode != WorldGameMode.Survival ||
                BlockiverseRuntimeState.InTitleWorld)
            {
                if (LocalResting || resting.Count != 0 || announcedReady) ResetRest();
                return;
            }
            if (IsActiveClientOnly())
            {
                if (!announcedReady && ReadyForNpcs) announcedReady = RestCommand(RestOp.Ready);
                if (clock.Sleeping && HostCommandTimeSeconds > peerDeadline) clock.Sleeping = false;
                return;
            }
            if (!restDirty && resting.Count == 0 && !clock.Sleeping) return;
            // Never let an environment snapshot overtake the final range.
            // An awake or newly joined player will stop the next batch.
            if (awaitingSleepAck.Count > 0 && HostCommandTimeSeconds <= ackDeadline) return;
            var net = ResolveNetworkManagerOrNull();
            bool hosting = CanProcessHostRequests();
            bool day = WorldTimeClock.IsDay(clock.NormalizedTime);
            restScratch.Clear();
            threatenedSleepers.Clear();
            int sleeping = 0;
            foreach (var pair in resting)
            {
                var c = pair.Value;
                if (!Active(pair.Key) || c.Sleeping && (day || clock.TimeScale <= 0) ||
                    !RestPlace.Usable(worldManager.World, c.Place, c.Sleeping) ||
                    !TryResolveClientWorldPosition(pair.Key, out var head) ||
                    (c.Sleeping ? (head - c.Head).sqrMagnitude > 1.0f :
                        !IsBlockWithinInteractionReach(head, c.Place) ||
                        (head - c.Head).sqrMagnitude > .64f &&
                        Vector3.ProjectOnPlane(head - new Vector3(c.Place.X + .5f, 0, c.Place.Z + .5f), Vector3.up).sqrMagnitude > .64f))
                    restScratch.Add(pair.Key);
                else if (c.Sleeping) sleeping++;
            }
            foreach (var id in restScratch) { resting.Remove(id); restDirty = true; }

            int active = 0;
            if (hosting)
            {
                foreach (var id in net.ConnectedClientsIds)
                    if ((id != net.LocalClientId || net.IsHost) && Active(id)) active++;
            }
            else if (Active(ResolveLocalClientId())) active = 1;
            restDirty |= sleeping != lastSleeping || active != lastActive;
            lastSleeping = sleeping;
            lastActive = active;
            if (sleeping > 0 && population?.SleepThreatened() == true) WakeForThreat();
            bool consensus = lastSleeping > 0 && active == lastSleeping && clock.TimeScale > 0 && !day;
            if (awaitingSleepAck.Count > 0 && HostCommandTimeSeconds > ackDeadline)
            {
                resting.Clear();
                lastSleeping = 0;
                restDirty = true;
                consensus = false;
            }
            if (!consensus && clock.Sleeping)
            {
                clock.Sleeping = false;
                awaitingSleepAck.Clear();
                restDirty = true;
            }
            bool batch = consensus && !BlockiverseRuntimeState.IsGamePaused && awaitingSleepAck.Count == 0;
            long first = clock.TotalElapsedTicks;
            if (batch)
            {
                clock.Sleeping = true;
                restDirty = false;
                long sample = populationTick;
                clock.AdvanceSleep(SleepBatch, stillSleeping: continueSleep ??= StillSleeping);
                // The callback precedes a tick. Include a decision due on the
                // final tick too. The clock stays frozen through range ACKs,
                // so a fresh telegraph keeps its full normal-time duration.
                SleepDecision(clock);
                if (populationTick != sample)
                {
                    if (population.SleepThreatened()) WakeForThreat();
                    PublishPopulation();
                }
                sentThrough = clock.TotalElapsedTicks;
                ackDeadline = HostCommandTimeSeconds + 5;
            }
            if (!batch && !restDirty) return;
            if (!batch) restDirty = false;
            ulong local = ResolveLocalClientId();
            if (!hosting || net.IsHost) PublishRest(local, threatened: threatenedSleepers.Contains(local));
            if (!hosting) return;
            foreach (ulong id in net.ConnectedClientsIds)
            {
                if (id == net.LocalClientId || !CanShareInventoryWith(id) || !readyToRest.Contains(id)) continue;
                if (batch) awaitingSleepAck.Add(id);
                PublishRest(id, first: batch ? first : -1, threatened: threatenedSleepers.Contains(id));
            }
            if (!clock.Sleeping && sentThrough > 0)
            {
                if (chunkAuthoritySync != null) chunkAuthoritySync.BroadcastEnvironmentSnapshot();
                sentThrough = 0;
            }
        }

        void PublishRest(ulong id, bool rejected = false, long first = -1, bool threatened = false)
        {
            bool used = resting.TryGetValue(id, out var c);
            byte state = (byte)(threatened ? 4 : rejected ? 3 : !used ? 0 : c.Sleeping ? 2 : 1);
            if (id == ResolveLocalClientId())
            {
                ApplyLocalRest(state, c.Place, lastSleeping, lastActive);
                return;
            }
            using var w = new FastBufferWriter(41, Allocator.Temp);
            w.WriteValueSafe(worldManager.World.Seed);
            w.WriteByteSafe(state);
            w.WriteValueSafe(c.Place.X);
            w.WriteValueSafe(c.Place.Y);
            w.WriteValueSafe(c.Place.Z);
            w.WriteValueSafe(lastSleeping);
            w.WriteValueSafe(lastActive);
            w.WriteValueSafe(first);
            w.WriteValueSafe(sentThrough);
            ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(RestUpdate, id, w);
        }

        void ReceiveRestUpdate(ulong sender, FastBufferReader r)
        {
            if (!IsMessageFromHost(sender) || !ReadyForNpcs || r.Length - r.Position != 41) return;
            r.ReadValueSafe(out int seed);
            r.ReadByteSafe(out byte state);
            r.ReadValueSafe(out int x);
            r.ReadValueSafe(out int y);
            r.ReadValueSafe(out int z);
            r.ReadValueSafe(out int count);
            r.ReadValueSafe(out int active);
            r.ReadValueSafe(out long first);
            r.ReadValueSafe(out long end);
            var clock = worldManager.WorldTimeClock;
            if (worldManager.World.Seed != seed || state > 4 || clock == null) return;
            ApplyLocalRest(state, new BlockPosition(x, y, z), count, active);
            if (first < 0) { clock.Sleeping = false; return; }
            if (end <= first || end - first > SleepBatch || first > clock.TotalElapsedTicks + SleepBatch) return;
            clock.Sleeping = true;
            peerDeadline = HostCommandTimeSeconds + 6;
            clock.AdvanceSleep(2 * SleepBatch, end);
            if (clock.TotalElapsedTicks >= end) RestCommand(RestOp.Ack, tick: end);
        }

        int shownSleep, shownActive;
        void ApplyLocalRest(byte state, BlockPosition p, int count, int active)
        {
            if (state == 4)
            {
                RestRequestFinished?.Invoke(false);
                RestFeedback?.Invoke("A hostile is nearby. Find safety before sleeping.");
                state = 0;
            }
            if (state is 1 or 2 or 3) RestRequestFinished?.Invoke(state != 3);
            if (state == 3) { RestFeedback?.Invoke("Use a free seat or a clear bed at night within reach."); return; }
            bool changed = LocalResting != (state > 0) || count != shownSleep || active != shownActive;
            LocalResting = state > 0;
            LocalSeat = state == 1 ? p : null;
            shownSleep = count;
            shownActive = active;
            if (!changed || !LocalResting) return;
            if (state == 1) RestFeedback?.Invoke("Seated. Press Up to stand.");
            else if (count > 0) RestFeedback?.Invoke($"{count} of {active} sleeping. Press Up to wake.");
        }
    }
}
