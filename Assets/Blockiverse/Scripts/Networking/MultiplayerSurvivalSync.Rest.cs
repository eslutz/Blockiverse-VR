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
    // Rest notices stay free of UI text in the simulation and on the wire.
    public enum RestOutcome : byte
    {
        Available, TooFar, Occupied, Obstructed, Daytime, Unsafe, StandFirst, NotReady,
        Seated, Waiting, Sleeping, Awake, StandBlocked
    }

    public readonly struct RestNotice
    {
        public readonly RestOutcome Outcome;
        public readonly BlockPosition Target;
        public readonly int Sleepers, Active;
        public RestNotice(RestOutcome outcome, BlockPosition target, int sleepers = 0, int active = 0)
        {
            Outcome = outcome;
            Target = target;
            Sleepers = sleepers;
            Active = active;
        }
    }

    public sealed partial class MultiplayerSurvivalSync
    {
        const string RestRequest = "Blockiverse.Rest.Request";
        const string RestUpdate = "Blockiverse.Rest.State";
        const int SleepBatch = 96;
        enum RestOp : byte { Sit, Leave, Died, Ready, Ack, Stood, ExitFailed }
        const byte RestReply = 3, ExitOffered = 5, ExitBlocked = 6;

        readonly struct SeatExit
        {
            public readonly BlockPosition Feet;
            public readonly long Serial;
            readonly int clearance;
            public SeatExit(BlockPosition feet, int height, long serial)
            {
                Feet = feet;
                clearance = height;
                Serial = serial;
            }
            public bool Occupies(BlockPosition cell) => cell.X == Feet.X && cell.Z == Feet.Z &&
                cell.Y >= Feet.Y && cell.Y < Feet.Y + clearance;
        }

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
        readonly Dictionary<ulong, SeatExit> seatExits = new();
        readonly HashSet<ulong> blockedExits = new();
        long nextSeatExit;
        double nextExitOffer;
        bool standRequested;
        Func<int> standingClearance;
        Func<BlockPosition, bool> standOnFloor;
        readonly HashSet<ulong> readyToRest = new(), awaitingSleepAck = new(), respawning = new();
        readonly List<ulong> restScratch = new();
        readonly HashSet<ulong> threatenedSleepers = new();
        long sentThrough;
        bool restDirty, announcedReady;
        double ackDeadline, peerDeadline;
        int lastSleeping, lastActive;
        public bool LocalResting { get; private set; }
        public BlockPosition? LocalSeat { get; private set; }
        public BlockPosition? LocalBed { get; private set; }
        BlockPosition? LocalFurniture => LocalSeat ?? LocalBed;
        public event Action<RestNotice> RestFeedback;
        long nextRestRequest, pendingRestRequest;
        double pendingRestDeadline;
        BlockPosition pendingRestTarget;
        readonly Dictionary<ulong, long> latestRestRequests = new();
        public event Action<bool> RestRequestFinished;

        public void ConfigureLocalSeat(Func<int> clearance, Func<BlockPosition, bool> place)
        {
            standingClearance = clearance;
            standOnFloor = place;
        }

        bool PlayerUsing(BlockPosition p)
        {
            foreach (var claim in resting.Values)
                if (claim.Place == p) return true;
            return false;
        }

        void ForgetRest(ulong id)
        {
            if (resting.Remove(id) | readyToRest.Remove(id) | respawning.Remove(id)) restDirty = true;
            latestRestRequests.Remove(id);
            awaitingSleepAck.Remove(id);
            seatExits.Remove(id);
            blockedExits.Remove(id);
        }

        void ResetRest(bool leavingSession = false)
        {
            if (worldManager != null && worldManager.WorldTimeClock != null) worldManager.WorldTimeClock.Sleeping = false;
            // A network shutdown can leave the rig in a still-loaded world.
            // Recover using this world's geometry, never the next world's spawn.
            if (leavingSession && LocalFurniture is { } seat && worldManager != null &&
                worldManager.World != null && worldManager.World == populationWorld &&
                !BlockiverseRuntimeState.InTitleWorld)
            {
                ulong id = ResolveLocalClientId();
                if (RestPlace.TryStand(worldManager.World, worldManager.Registry, seat, seat, LocalClearance,
                    cell => SeatObstructed(id, cell), out var feet)) TryPlaceStanding(feet);
            }
            LocalSeat = LocalBed = null;
            latestRestRequests.Clear();
            pendingRestRequest = 0;
            seatExits.Clear();
            blockedExits.Clear();
            standRequested = false;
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
            if (!LocalResting || standRequested) return;
            standRequested = LocalFurniture.HasValue;
            if (!RestCommand(RestOp.Leave, LocalFurniture.GetValueOrDefault(), LocalClearance))
                standRequested = false;
        }

        int LocalClearance => standingClearance?.Invoke() ?? 2;

        bool SeatObstructed(ulong id, BlockPosition cell) =>
            population?.ActorOccupies(cell) == true || IsBlockOccupiedByPlayer(cell, id, false, id);

        bool TryPlaceStanding(BlockPosition feet)
        {
            // Re-read both height and terrain on delivery. A headset can move,
            // or a floor can disappear, while a reliable message is in flight.
            if (!LocalFurniture.HasValue || !RestPlace.StandClear(worldManager.World, worldManager.Registry,
                feet, LocalClearance, cell => SeatObstructed(ResolveLocalClientId(), cell))) return false;
            return standOnFloor == null || standOnFloor(feet);
        }

        bool RequestStand(ulong id, Claim claim, int clearance)
        {
            if (seatExits.ContainsKey(id)) return true;
            // A blocked or in-flight stand still reserves the furniture but
            // cannot cast a vote for sleep or receive another accelerated batch.
            if (claim.Sleeping)
            {
                resting[id] = new Claim(claim.Place, false, claim.Head);
                restDirty = true;
            }
            if (!RestPlace.TryStand(worldManager.World, worldManager.Registry, claim.Place, ToBlockPosition(claim.Head),
                clearance, cell => SeatObstructed(id, cell), out var feet))
                return FinishStand(id, false);

            var exit = new SeatExit(feet, clearance, ++nextSeatExit);
            seatExits.Add(id, exit);
            if (id == ResolveLocalClientId()) return FinishStand(id, TryPlaceStanding(feet));
            // Keep the claim and reserve the exit for the requesting peer until
            // the XR move succeeds. Only its matching reply can release them.
            SendRest(id, ExitOffered, feet, -1, exit.Serial);
            nextExitOffer = HostCommandTimeSeconds + 1;
            return true;
        }

        bool FinishStand(ulong id, bool moved)
        {
            seatExits.Remove(id);
            if (!moved)
            {
                blockedExits.Add(id);
                if (id == ResolveLocalClientId()) StandBlocked();
                else SendRest(id, ExitBlocked, default, -1, 0);
                return false;
            }
            blockedExits.Remove(id);
            resting.Remove(id);
            restDirty = true;
            if (id == ResolveLocalClientId()) PublishRest(id);
            return true;
        }

        void StandBlocked()
        {
            standRequested = false;
            RestFeedback?.Invoke(new RestNotice(RestOutcome.StandBlocked, LocalFurniture.GetValueOrDefault()));
        }

        public void SetAwaitingRespawn(bool dead) => RestCommand(dead ? RestOp.Died : RestOp.Ready);

        SurvivalCommandResult SubmitRest(BlockPosition target, out bool sent)
        {
            sent = IsActiveClientOnly();
            if (sent && pendingRestRequest != 0 && HostCommandTimeSeconds < pendingRestDeadline)
                return SurvivalCommandResult.Reject(SurvivalCommandKind.None, SurvivalCommandFailureReason.PendingRequestLimitReached, 0);
            pendingRestRequest = ++nextRestRequest;
            pendingRestTarget = target;
            pendingRestDeadline = HostCommandTimeSeconds + PendingCommandRequestTimeoutSeconds;
            bool accepted = RestCommand(RestOp.Sit, target, pendingRestRequest);
            if (!accepted && pendingRestRequest != 0) CompleteRestRequest(target, pendingRestRequest, RestOutcome.NotReady);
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
            if (seed != worldManager.World.Seed || op > (byte)RestOp.ExitFailed) return;
            if (op == (byte)RestOp.Sit)
            {
                if (tick <= 0 || latestRestRequests.TryGetValue(id, out var previous) && tick <= previous ||
                    !hostCommandRateLimiter.TryConsume(id, HostCommandTimeSeconds)) return;
                latestRestRequests[id] = tick;
            }
            ApplyRest(id, (RestOp)op, new BlockPosition(x, y, z), tick);
        }

        bool ApplyRest(ulong id, RestOp op, BlockPosition p, long tick)
        {
            if (op is RestOp.Stood or RestOp.ExitFailed)
            {
                if (!seatExits.TryGetValue(id, out var exit) || exit.Serial != tick || exit.Feet != p) return false;
                return FinishStand(id, op == RestOp.Stood);
            }
            if (op == RestOp.Leave)
            {
                if (!resting.TryGetValue(id, out var seat) || p != seat.Place || tick is < 2 or > 3) return false;
                return RequestStand(id, seat, (int)tick);
            }
            if (op == RestOp.Ack)
            {
                if (tick == sentThrough) awaitingSleepAck.Remove(id);
                return true;
            }
            if (op == RestOp.Sit)
            {
                var outcome = CheckRest(id, p, out var claim);
                if (id == ResolveLocalClientId()) CompleteRestRequest(p, tick, outcome);
                else SendRest(id, RestReply, p, -1, tick, outcome);
                if (outcome != RestOutcome.Available) return false;
                resting[id] = claim;
            }
            else
            {
                if (op == RestOp.Ready)
                {
                    if (!(readyToRest.Add(id) | respawning.Remove(id))) return true;
                }
                else
                {
                    seatExits.Remove(id);
                    blockedExits.Remove(id);
                    if (!(resting.Remove(id) | (op == RestOp.Died && respawning.Add(id)))) return true;
                }
            }
            restDirty = true;
            // The next coordinator step will publish the actual count.
            // A solo request must still place the body this frame.
            if (id == ResolveLocalClientId())
            {
                if (resting.TryGetValue(id, out var place) && place.Sleeping)
                    ApplyLocalRest(2, place.Place, 0, 0);
                else PublishRest(id);
            }
            return true;
        }

        // The local snapshot gives immediate feedback. The host always runs
        // the same checks against the current terrain and claims at commit.
        RestOutcome CheckRest(ulong id, BlockPosition p, out Claim claim)
        {
            claim = default;
            var world = worldManager.World;
            if (respawning.Contains(id)) return RestOutcome.NotReady;
            if (resting.ContainsKey(id) || id == ResolveLocalClientId() && LocalResting)
                return RestOutcome.StandFirst;
            if (!world.Contains(p) || !WithinStationReach(id, p) || !TryResolveClientWorldPosition(id, out var head))
                return RestOutcome.TooFar;
            var block = world.GetBlock(p);
            bool bed = Furniture.IsBed(block);
            if (!bed && !Furniture.IsSeat(block)) return RestOutcome.Obstructed;
            var place = Furniture.Anchor(p, block, world.GetBlockState(p));
            if (PlayerUsing(place) || population?.ResidentUsing(place) == true ||
                bed && population?.ReservedInnBed(place, PopulationKey(id)) == true)
                return RestOutcome.Occupied;
            if (!NpcNavigation.Clear(world, worldManager.Registry, ToBlockPosition(head), p) ||
                !RestPlace.Usable(world, place, bed)) return RestOutcome.Obstructed;
            if (bed)
            {
                int clearance = id == ResolveLocalClientId() ? LocalClearance : 2;
                // Reject an enclosed bed. Moving actors are rechecked when
                // standing. Never allocate an occupancy delegate on hover.
                if (!RestPlace.TryStand(world, worldManager.Registry, place, ToBlockPosition(head),
                    clearance, null, out _)) return RestOutcome.Obstructed;
                var clock = worldManager.WorldTimeClock;
                if (clock == null || clock.TimeScale <= 0) return RestOutcome.NotReady;
                if (WorldTimeClock.IsDay(clock.NormalizedTime)) return RestOutcome.Daytime;
                if (population?.SleepThreatened() == true) return RestOutcome.Unsafe;
            }
            claim = new Claim(place, bed, head);
            return RestOutcome.Available;
        }

        void CompleteRestRequest(BlockPosition target, long serial, RestOutcome outcome)
        {
            if (serial <= 0 || serial != pendingRestRequest || target != pendingRestTarget) return;
            pendingRestRequest = 0;
            RestRequestFinished?.Invoke(outcome == RestOutcome.Available);
            if (outcome != RestOutcome.Available) RestFeedback?.Invoke(new RestNotice(outcome, target));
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
            // Keep the bed reserved while the client receives its final tick
            // range and the host prepares a safe upright exit.
            foreach (var id in threatenedSleepers)
            {
                var claim = resting[id];
                resting[id] = new Claim(claim.Place, false, claim.Head);
            }
            lastSleeping = 0;
            restDirty = true;
        }

        // A guest replacing its world ignores rest updates. Repeat an unanswered
        // offer. The serial makes any duplicate reply harmless.
        void RepeatExitOffers()
        {
            if (seatExits.Count == 0 || HostCommandTimeSeconds < nextExitOffer || !CanProcessHostRequests()) return;
            nextExitOffer = HostCommandTimeSeconds + 1;
            foreach (var pair in seatExits)
                if (pair.Key != ResolveLocalClientId() && CanShareInventoryWith(pair.Key))
                    SendRest(pair.Key, ExitOffered, pair.Value.Feet, -1, pair.Value.Serial);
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
                if (pendingRestRequest != 0 && HostCommandTimeSeconds >= pendingRestDeadline)
                    CompleteRestRequest(pendingRestTarget, pendingRestRequest, RestOutcome.NotReady);
                if (!announcedReady && ReadyForNpcs) announcedReady = RestCommand(RestOp.Ready);
                if (clock.Sleeping && HostCommandTimeSeconds > peerDeadline) clock.Sleeping = false;
                return;
            }
            RepeatExitOffers();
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
                    !IsBlockWithinInteractionReach(head, c.Place) ||
                    (head - c.Head).sqrMagnitude > .64f &&
                    Vector3.ProjectOnPlane(head - new Vector3(c.Place.X + .5f, 0, c.Place.Z + .5f), Vector3.up).sqrMagnitude > .64f)
                    restScratch.Add(pair.Key);
                else if (c.Sleeping) sleeping++;
            }
            foreach (var id in restScratch)
            {
                var claim = resting[id];
                if (Active(id))
                {
                    if (!blockedExits.Contains(id))
                        RequestStand(id, claim, id == ResolveLocalClientId() ? LocalClearance : 2);
                    continue;
                }
                resting.Remove(id);
                seatExits.Remove(id);
                blockedExits.Remove(id);
                restDirty = true;
            }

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
                restScratch.Clear();
                foreach (var pair in resting)
                    if (pair.Value.Sleeping) restScratch.Add(pair.Key);
                foreach (var id in restScratch)
                    RequestStand(id, resting[id], id == ResolveLocalClientId() ? LocalClearance : 2);
                awaitingSleepAck.Clear();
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
            // Present entry and the agreed count before advancing, including
            // when one batch would otherwise carry the party past dawn.
            bool entered = consensus && !clock.Sleeping;
            if (entered) clock.Sleeping = true;
            bool batch = consensus && !entered && !BlockiverseRuntimeState.IsGamePaused && awaitingSleepAck.Count == 0;
            long first = clock.TotalElapsedTicks;
            if (batch)
            {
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

        void PublishRest(ulong id, long first = -1, bool threatened = false)
        {
            if (seatExits.ContainsKey(id)) return;
            bool used = resting.TryGetValue(id, out var c);
            byte state = (byte)(threatened ? 4 : !used ? 0 : c.Sleeping ? 2 : 1);
            if (id == ResolveLocalClientId())
            {
                ApplyLocalRest(state, c.Place, lastSleeping, lastActive);
                return;
            }
            SendRest(id, state, c.Place, first, sentThrough);
        }

        void SendRest(ulong id, byte state, BlockPosition place, long first, long end,
            RestOutcome outcome = RestOutcome.Available)
        {
            using var w = new FastBufferWriter(42, Allocator.Temp);
            w.WriteValueSafe(worldManager.World.Seed);
            w.WriteByteSafe(state);
            w.WriteValueSafe(place.X);
            w.WriteValueSafe(place.Y);
            w.WriteValueSafe(place.Z);
            w.WriteValueSafe(lastSleeping);
            w.WriteValueSafe(lastActive);
            w.WriteValueSafe(first);
            w.WriteValueSafe(end);
            w.WriteByteSafe((byte)outcome);
            ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(RestUpdate, id, w);
        }

        void ReceiveRestUpdate(ulong sender, FastBufferReader r)
        {
            if (!IsMessageFromHost(sender) || !ReadyForNpcs || r.Length - r.Position != 42) return;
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
            if (worldManager.World.Seed != seed || state > ExitBlocked || clock == null) return;
            r.ReadByteSafe(out byte outcome);
            if (state == RestReply)
            {
                if (outcome <= (byte)RestOutcome.NotReady)
                    CompleteRestRequest(new BlockPosition(x, y, z), end, (RestOutcome)outcome);
                return;
            }
            if (state == ExitBlocked)
            {
                clock.Sleeping = false;
                StandBlocked();
                return;
            }
            if (state == ExitOffered)
            {
                var feet = new BlockPosition(x, y, z);
                bool moved = TryPlaceStanding(feet);
                if (moved)
                {
                    clock.Sleeping = false;
                    ApplyLocalRest(0, default, count, active);
                }
                RestCommand(moved ? RestOp.Stood : RestOp.ExitFailed, feet, end);
                return;
            }
            ApplyLocalRest(state, new BlockPosition(x, y, z), count, active);
            if (first < 0)
            {
                clock.Sleeping = state == 2 && active > 0 && count == active;
                if (clock.Sleeping) peerDeadline = HostCommandTimeSeconds + 6;
                return;
            }
            if (end <= first || end - first > SleepBatch || first > clock.TotalElapsedTicks + SleepBatch) return;
            clock.Sleeping = true;
            peerDeadline = HostCommandTimeSeconds + 6;
            // A lagging peer can still owe ordinary daytime ticks. Charge those
            // before the discounted sleep interval, once per absolute tick.
            if (first > clock.TotalElapsedTicks)
                clock.FollowHostTicks((int)(first - clock.TotalElapsedTicks));
            clock.AdvanceSleep(SleepBatch, end);
            if (clock.TotalElapsedTicks >= end) RestCommand(RestOp.Ack, tick: end);
        }

        int shownSleep, shownActive;
        void ApplyLocalRest(byte state, BlockPosition p, int count, int active)
        {
            var previousBed = LocalBed;
            bool changed = LocalResting != (state > 0) || count != shownSleep || active != shownActive;
            LocalResting = state > 0;
            LocalSeat = state is 1 or 4 ? p : null;
            LocalBed = state == 2 ? p : null;
            if (!LocalResting) standRequested = false;
            shownSleep = count;
            shownActive = active;
            if (state == 4)
                RestFeedback?.Invoke(new RestNotice(RestOutcome.Unsafe, p));
            else if (previousBed.HasValue && !LocalBed.HasValue)
                RestFeedback?.Invoke(new RestNotice(RestOutcome.Awake, previousBed.Value));
            else if (changed && state == 1)
                RestFeedback?.Invoke(new RestNotice(RestOutcome.Seated, p));
            else if (changed && state == 2 && count > 0)
                RestFeedback?.Invoke(new RestNotice(count < active ? RestOutcome.Waiting : RestOutcome.Sleeping, p, count, active));
        }
    }
}
