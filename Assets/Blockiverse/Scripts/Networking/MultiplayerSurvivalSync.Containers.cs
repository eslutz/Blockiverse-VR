using System;
using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        const string ContainerSnapshotMessage = "Blockiverse.Survival.ContainerSnapshot";

        // One view per player. An open request ID identifies that particular visit, even
        // when a crate is destroyed and another one is placed in the same cell.
        readonly struct StorageVisit<T> where T : class
        {
            public readonly BlockPosition Position;
            public readonly T Model;
            public readonly uint Visit;

            public StorageVisit(BlockPosition position, T model, uint visit)
            {
                Position = position;
                Model = model;
                Visit = visit;
            }

            public bool Matches(BlockPosition position, uint visit) =>
                Model != null && Position.Equals(position) && Visit == visit;
        }

        readonly Dictionary<ulong, StorageVisit<Inventory>> containerObservers = new();
        readonly List<ulong> staleObservers = new();
        StorageVisit<Inventory> localContainer;
        ulong hostContainerRevision, hostSharedRevision;

        public BlockId? OpenContainerBlock => localContainer.Model != null && HasContainerBlock(localContainer.Position)
            ? worldManager.World.GetBlock(localContainer.Position) : null;
        public bool ViewingToolRack => OpenContainerBlock == BlockRegistry.ToolRack;

        public event Action ContainerChanged;
        public event Action<BlockPosition> ContainerRemoved;

        public SurvivalCommandResult TrySubmitContainerDeposit(BlockPosition position, int slot, ItemStack expected, out bool sent) =>
            SubmitContainerCommand(SurvivalCommandKind.ContainerDeposit, position, slot, expected, out sent);

        public SurvivalCommandResult TrySubmitContainerWithdraw(BlockPosition position, int slot, ItemStack expected, out bool sent) =>
            SubmitContainerCommand(SurvivalCommandKind.ContainerWithdraw, position, slot, expected, out sent);

        public void CloseContainer(BlockPosition position)
        {
            if (localContainer.Model == null || !localContainer.Position.Equals(position))
                return;
            if (IsActiveClientOnly())
                SubmitContainerCommand(SurvivalCommandKind.ContainerClose, position, -1, default, out _);
            localContainer = default;
        }

        SurvivalCommandResult SubmitContainerCommand(
            SurvivalCommandKind kind, BlockPosition position, int slot, ItemStack expected, out bool sent)
        {
            sent = false;
            uint visit = kind == SurvivalCommandKind.ContainerOpen ? 0 : localContainer.Visit;
            if (!IsActiveClientOnly())
                return CompleteLocalCommand(
                    ProcessContainerCommand(ResolveLocalClientId(), 0, kind, position, visit, slot, expected, false), position);
            if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                return LastCommandResult = SurvivalCommandResult.Reject(kind, SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);

            ulong revision = hostContainerRevision;
            uint requestId = AllocateCommandRequestId();
            sent = SendCommandRequest(kind, requestId, (ref FastBufferWriter writer) =>
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe(visit);
                if (kind is SurvivalCommandKind.ContainerDeposit or SurvivalCommandKind.ContainerWithdraw)
                {
                    writer.WriteValueSafe(revision);
                    SurvivalSyncWireCodec.WriteExpectedSlot(ref writer, slot, expected);
                }
            }, position);
            return sent ? LastCommandResult = SurvivalCommandResult.RequestSent(kind, requestId)
                : RejectPendingCommandLimit(kind, requestId);
        }

        SurvivalCommandResult ProcessContainerCommand(
            ulong client, uint request, SurvivalCommandKind kind, BlockPosition position, uint visit,
            int slot, ItemStack expected, bool remote, ulong revision = 0, HandSelection selection = default)
        {
            if (TryRejectCommand(client, request, kind, remote, out var denied, position))
                return denied;
            if (kind == SurvivalCommandKind.ContainerClose)
            {
                if (containerObservers.TryGetValue(client, out StorageVisit<Inventory> open) && open.Matches(position, visit))
                    containerObservers.Remove(client);
                var closed = SurvivalCommandResult.Accept(kind, request);
                SendCommandResult(client, closed, remote);
                return closed;
            }

            SurvivalCommandResult Fail(SurvivalCommandFailureReason reason)
            {
                var rejection = SurvivalCommandResult.Reject(kind, reason, request);
                SendCommandFailure(client, rejection, remote);
                return rejection;
            }

            if (!HasContainerBlock(position))
                return Fail(SurvivalCommandFailureReason.InvalidTransfer);
            BlockId block = worldManager.World.GetBlock(position);
            if (kind == SurvivalCommandKind.ContainerOpen)
            {
                var view = new StorageVisit<Inventory>(position, worldManager.GetOrCreateContainerStore().GetOrCreate(position, block), request);
                if (remote)
                {
                    stationObservers.Remove(client);
                    containerObservers[client] = view;
                    // The snapshot itself acknowledges open. Never show a blank client crate
                    // while waiting on a different transport channel.
                    SendContainerView(client, view, opening: true);
                }
                else
                    localContainer = view;
                return SurvivalCommandResult.Accept(kind, request);
            }

            StorageVisit<Inventory> current = localContainer;
            if ((remote && !containerObservers.TryGetValue(client, out current)) ||
                !current.Matches(position, visit) || !IsCurrentContainer(current))
                return Fail(SurvivalCommandFailureReason.InvalidTransfer);

            bool deposit = kind == SurvivalCommandKind.ContainerDeposit;
            if (deposit && block == BlockRegistry.ToolRack &&
                (!ResolveItemRegistry().TryGet(expected.ItemId, out ItemDefinition item) || item.Kind != ItemKind.Tool))
                return Fail(SurvivalCommandFailureReason.InvalidTransfer);
            var failure = TransferStack(client, current.Model, deposit, slot, expected, remote, revision, selection);
            if (failure != SurvivalCommandFailureReason.None)
            {
                if (remote)
                {
                    SendInventorySnapshot(client);
                    SendContainerView(client, current);
                }
                return Fail(failure);
            }
            SendInventorySnapshot(client);
            RefreshContainerObservers(current.Model);
            if (ReferenceEquals(localContainer.Model, current.Model))
                ContainerChanged?.Invoke();

            var result = SurvivalCommandResult.Accept(kind, request, expected);
            SendCommandResult(client, result, remote);
            RefreshLocalInventoryReference();
            return result;
        }

        // Placed containers and Shared have different access rules but exactly the same
        // revision check, whole-stack mutation and paired equipment commit.
        SurvivalCommandFailureReason TransferStack(ulong client, Inventory storage, bool deposit, int slot,
            ItemStack expected, bool remote, ulong revision, in HandSelection selection)
        {
            var bag = GetInventory(client);
            if (remote && (storage.Revision != revision ||
                CheckEquipment(client, bag, selection) != SelectionState.Current))
                return SurvivalCommandFailureReason.InvalidTransfer;

            if (expected.ItemId == ItemId.EverlightLantern && population?.EverlightPerPlayer == true)
                return SurvivalCommandFailureReason.InvalidTransfer;
            var result = InventoryTransfer.Move(ResolveItemRegistry(), bag, storage, deposit, slot, expected,
                allowHeldBurn: remote && (slot == selection.Left || slot == selection.Right));
            if (result != SurvivalCommandFailureReason.None) return result;

            if (remote) CommitEquipment(client, bag, selection);
            if (deposit)
            {
                if (!remote && !bag.HasHandSelection) bag.Equip(focusLeft, selectedHotbarSlotIndex);
                bag.ReleaseEmptyHand(slot);
                population?.MoveWornGuard(PopulationKey(client), slot);
                if (!remote) RefreshHandSelection();
            }
            return SurvivalCommandFailureReason.None;
        }

        bool HasContainerBlock(BlockPosition position)
        {
            VoxelWorld world = ResolveWorldOrNull();
            return world != null && world.Contains(position) && ContainerInventoryStore.IsContainerBlock(world.GetBlock(position));
        }

        bool IsCurrentContainer(StorageVisit<Inventory> view) =>
            HasContainerBlock(view.Position) && ReferenceEquals(worldManager.ContainerStore?.GetOrNull(view.Position), view.Model);

        void ClearContainerViews()
        {
            containerObservers.Clear();
            InvalidateLocalContainer();
        }

        void InvalidateLocalContainer()
        {
            if (localContainer.Model == null)
                return;
            BlockPosition position = localContainer.Position;
            localContainer = default;
            ContainerRemoved?.Invoke(position);
        }

        bool WithinVisitReach(ulong client, BlockPosition position) =>
            TryResolveClientWorldPosition(client, out Vector3 at) && IsBlockWithinInteractionReach(at, position);

        bool LocalViewerLeft(BlockPosition position) =>
            localTrackedHead != null && !WithinVisitReach(ResolveLocalClientId(), position);

        void RefreshContainerObservers(Inventory changed = null)
        {
            if (localContainer.Model != null && !IsActiveClientOnly() &&
                (!IsCurrentContainer(localContainer) || LocalViewerLeft(localContainer.Position)))
                InvalidateLocalContainer();
            if (containerObservers.Count == 0)
                return;
            staleObservers.Clear();
            foreach (var pair in containerObservers)
            {
                StorageVisit<Inventory> view = pair.Value;
                if (!CanShareInventoryWith(pair.Key) || !IsCurrentContainer(view) ||
                    !WithinVisitReach(pair.Key, view.Position))
                {
                    staleObservers.Add(pair.Key);
                    SendContainerView(pair.Key, view, removed: true);
                }
                else if (ReferenceEquals(changed, view.Model))
                    SendContainerView(pair.Key, view);
            }
            foreach (ulong client in staleObservers)
                containerObservers.Remove(client);
        }

        void SendContainerView(ulong client, StorageVisit<Inventory> view, bool opening = false, bool removed = false)
        {
            if (!CanShareInventoryWith(client) || !CanProcessHostRequests())
                return;
            NetworkManager manager = ResolveNetworkManagerOrNull();
            int capacity = removed ? 32 : 32 + sizeof(ulong) + view.Model.SlotCount * SurvivalSyncWireCodec.MaxSlotBytes;
            var writer = new FastBufferWriter(capacity, Allocator.Temp);
            try
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, view.Position);
                writer.WriteValueSafe(view.Visit);
                writer.WriteValueSafe(opening);
                writer.WriteValueSafe(removed);
                if (!removed)
                {
                    writer.WriteValueSafe(view.Model.Revision);
                    SurvivalSyncWireCodec.WriteInventorySnapshot(ref writer, view.Model);
                }
                manager.CustomMessagingManager.SendNamedMessage(ContainerSnapshotMessage, client, writer, InventorySnapshotDelivery);
            }
            finally
            {
                writer.Dispose();
            }
        }

        void HandleContainerSnapshot(ulong sender, FastBufferReader reader)
        {
            if (!IsMessageFromHost(sender) || !reader.TryBeginRead(4 * sizeof(int) + 2 * sizeof(bool)))
                return;
            BlockPosition position = SurvivalSyncWireCodec.ReadBlockPosition(ref reader);
            reader.ReadValueSafe(out uint visit);
            reader.ReadValueSafe(out bool opening);
            reader.ReadValueSafe(out bool removed);
            if (!opening && !localContainer.Matches(position, visit))
                return;
            if (removed)
            {
                if (!opening && reader.Position == reader.Length)
                    InvalidateLocalContainer();
                return;
            }
            if (!reader.TryBeginRead(sizeof(ulong))) return;
            reader.ReadValueSafe(out ulong revision);
            if (opening)
            {
                if (!IsPendingOpen(visit, position, SurvivalCommandKind.ContainerOpen) ||
                    !SurvivalSyncWireCodec.TryReadContainer(ref reader, ResolveItemRegistry(), out Inventory items))
                    return;
                hostContainerRevision = revision;
                localContainer = new StorageVisit<Inventory>(position, items, visit);
                CompletePendingOpen(visit, position, SurvivalCommandKind.ContainerOpen);
            }
            else if (revision >= hostContainerRevision &&
                SurvivalSyncWireCodec.ApplyInventorySnapshot(localContainer.Model, ref reader))
            {
                hostContainerRevision = revision;
                ContainerChanged?.Invoke();
            }
        }

        bool IsPendingOpen(uint request, BlockPosition position, SurvivalCommandKind kind) =>
            pendingCommandRequests.TryGetValue(request, out var pending) && pending.kind == kind && pending.position.Equals(position);

        void CompletePendingOpen(uint request, BlockPosition position, SurvivalCommandKind kind)
        {
            if (TryCompletePendingCommandRequest(request, kind, out _))
                CompleteLocalCommand(SurvivalCommandResult.Accept(kind, request), position);
        }
    }
}
