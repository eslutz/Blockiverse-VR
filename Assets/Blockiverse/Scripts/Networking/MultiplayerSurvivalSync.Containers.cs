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

            uint requestId = AllocateCommandRequestId();
            sent = SendCommandRequest(kind, requestId, (ref FastBufferWriter writer) =>
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe(visit);
                if (kind is SurvivalCommandKind.ContainerDeposit or SurvivalCommandKind.ContainerWithdraw)
                    SurvivalSyncWireCodec.WriteExpectedSlot(ref writer, slot, expected);
            }, position);
            return sent ? LastCommandResult = SurvivalCommandResult.RequestSent(kind, requestId)
                : RejectPendingCommandLimit(kind, requestId);
        }

        void ReadContainerCommand(ulong client, uint request, SurvivalCommandKind kind, ref FastBufferReader reader)
        {
            BlockPosition position = SurvivalSyncWireCodec.ReadBlockPosition(ref reader);
            reader.ReadValueSafe(out uint visit);
            int slot = -1;
            ItemStack expected = default;
            if (kind is SurvivalCommandKind.ContainerDeposit or SurvivalCommandKind.ContainerWithdraw &&
                !SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out slot, out expected))
                return;
            if (reader.Position == reader.Length)
                ProcessContainerCommand(client, request, kind, position, visit, slot, expected, true);
        }

        SurvivalCommandResult ProcessContainerCommand(
            ulong client, uint request, SurvivalCommandKind kind, BlockPosition position, uint visit,
            int slot, ItemStack expected, bool remote)
        {
            if (TryRejectDuplicate(client, request, kind, remote, out var duplicate))
                return duplicate;
            if (kind == SurvivalCommandKind.ContainerClose)
            {
                if (containerObservers.TryGetValue(client, out StorageVisit<Inventory> open) && open.Matches(position, visit))
                    containerObservers.Remove(client);
                var closed = SurvivalCommandResult.Accept(kind, request);
                SendCommandResult(client, closed, remote);
                return closed;
            }
            if (TryRejectSurvivalCommandForWorldMode(client, request, kind, remote, out var modeFailure))
                return modeFailure;
            if (TryRejectOutOfReach(client, request, kind, position, remote, out var tooFar))
                return tooFar;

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
            SurvivalCommandFailureReason failure = TransferStack(GetInventory(client), current.Model, deposit, slot, expected);
            if (failure != SurvivalCommandFailureReason.None)
            {
                if (remote)
                {
                    SendInventorySnapshot(client);
                    SendContainerView(client, current);
                }
                return Fail(failure);
            }
            if (deposit) population?.MoveWornGuard(PopulationKey(client), slot);
            SendInventorySnapshot(client);
            RefreshContainerObservers(current.Model);
            if (ReferenceEquals(localContainer.Model, current.Model))
                ContainerChanged?.Invoke();

            var result = SurvivalCommandResult.Accept(kind, request, expected);
            SendCommandResult(client, result, remote);
            RefreshLocalInventoryReference();
            return result;
        }

        SurvivalCommandFailureReason TransferStack(Inventory player, Inventory crate, bool deposit, int slot, ItemStack expected)
        {
            Inventory source = deposit ? player : crate;
            Inventory destination = deposit ? crate : player;
            if (slot < 0 || slot >= source.SlotCount || expected.IsEmpty || !IsValidTransferItem(expected.ItemId))
                return SurvivalCommandFailureReason.InvalidTransfer;
            ItemStack actual = source.GetSlot(slot);
            if (!actual.Equals(expected))
                return deposit ? SurvivalCommandFailureReason.InvalidTransfer : SurvivalCommandFailureReason.SharedCrateEmpty;
            if (!destination.TryAddAll(actual))
                return SurvivalCommandFailureReason.InventoryFull;
            source.SetSlot(slot, ItemStack.Empty);
            return SurvivalCommandFailureReason.None;
        }

        bool HasContainerBlock(BlockPosition position)
        {
            VoxelWorld world = worldManager?.World;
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
            int capacity = removed ? 32 : 32 + view.Model.SlotCount * SurvivalSyncWireCodec.MaxSlotBytes;
            var writer = new FastBufferWriter(capacity, Allocator.Temp);
            try
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, view.Position);
                writer.WriteValueSafe(view.Visit);
                writer.WriteValueSafe(opening);
                writer.WriteValueSafe(removed);
                if (!removed)
                    SurvivalSyncWireCodec.WriteInventorySnapshot(ref writer, view.Model);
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
            if (opening)
            {
                if (!IsPendingOpen(visit, position, SurvivalCommandKind.ContainerOpen) ||
                    !SurvivalSyncWireCodec.TryReadContainer(ref reader, ResolveItemRegistry(), out Inventory items))
                    return;
                localContainer = new StorageVisit<Inventory>(position, items, visit);
                CompletePendingOpen(visit, position, SurvivalCommandKind.ContainerOpen);
            }
            else if (SurvivalSyncWireCodec.ApplyInventorySnapshot(localContainer.Model, ref reader))
                ContainerChanged?.Invoke();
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
