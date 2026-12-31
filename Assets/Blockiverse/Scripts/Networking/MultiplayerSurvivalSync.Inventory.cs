using System;
using System.Collections.Generic;
using System.Globalization;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    // Clients only need an opaque handle and presentation data. Contents, owner, expiry and
    // durability stay on the host. A pickup request never carries a client-supplied stack.
    public readonly struct GroundItemView
    {
        public GroundItemView(long id, string itemId, Vector3 position)
        {
            Id = id;
            ItemId = itemId;
            Position = position;
        }

        public long Id { get; }
        public string ItemId { get; }
        public Vector3 Position { get; }
    }

#if UNITY_EDITOR || (UNITY_ANDROID && DEBUG && BLOCKIVERSE_REVIEW_ROUTE)
    // UI and VR reference Networking independently. This narrow test seam
    // sends disposable views to the presenter, never to a host inventory.
    public interface IReviewGroundItemPresentation
    {
        IReadOnlyList<GroundItemView> ReviewDrops { get; set; }
        int AwakeDropBodies { get; }
        void Hide();
    }
#endif

    public sealed partial class MultiplayerSurvivalSync
    {
        public const int MaxGroundItems = GroundItemStore.MaxSavedItems;
        public const float PickupRadius = GroundItemStore.PickupRadiusBlocks;
        const int MaxGroundItemNameChars = 40;
        const int GroundSnapshotBytes = sizeof(int) + MaxGroundItems *
            (sizeof(long) + 3 * sizeof(float) + sizeof(int) + MaxGroundItemNameChars * sizeof(char));
        const string GroundSnapshotMessage = "Blockiverse.Survival.GroundItems";

        readonly List<GroundItemView> groundView = new();
        readonly List<GroundItemView> liveGroundView = new();
        readonly List<GroundItemView> incomingGroundView = new();
        readonly HashSet<long> incomingGroundIds = new();
        VoxelWorld groundWorld;
        int groundRevision = -1;
        bool groundSnapshotDirty;

        public IReadOnlyList<GroundItemView> VisibleGroundItems
        {
            get
            {
                RefreshHostGroundView();
                // Retain the full reliable snapshot across streaming changes.
                // Only offer targets backed by a locally loaded column.
                var world = ResolveWorldOrNull();
                liveGroundView.Clear();
                if (world != null)
                    foreach (var item in groundView)
                        if (world.Contains(ToBlockPosition(item.Position))) liveGroundView.Add(item);
                return liveGroundView;
            }
        }

        public SurvivalCommandResult TrySubmitSwapSlots(int first, int second, out bool sent, bool equipFromPack = false) =>
            TrySubmitMove(first, second, LocalStack(first).Count, out sent, equipFromPack ? focusLeft : (bool?)null);

        public SurvivalCommandResult TrySubmitMove(int source, int destination, int count, out bool sent,
            bool? equipLeft = null) =>
            SubmitInventoryCommand(SurvivalCommandKind.SwapSlots, source, destination, 0, out sent, equipLeft, count);

        public SurvivalCommandResult TrySubmitDropOne(int slot, out bool sent) => TrySubmitDrop(slot, 1, out sent);

        public SurvivalCommandResult TrySubmitDrop(int slot, int count, out bool sent) =>
            SubmitInventoryCommand(SurvivalCommandKind.DropItem, slot, 0, 0, out sent, count: count);

        public SurvivalCommandResult TrySubmitPickup(long id, out bool sent, bool? grabbingLeft = null) =>
            SubmitInventoryCommand(SurvivalCommandKind.PickupItem, -1, 0, id, out sent, grabbingLeft ?? focusLeft);

        SurvivalCommandResult SubmitInventoryCommand(SurvivalCommandKind kind, int slot, int other, long id, out bool sent,
            bool? equipLeft = null, int count = 0)
        {
            sent = false;
            // Save the origin before the host updates or removes the stack.
            // The accepted count always comes from the command result.
            BlockPosition origin = default;
            if (kind is SurvivalCommandKind.PickupItem or SurvivalCommandKind.CollectItem)
            {
                RefreshHostGroundView();
                foreach (var drop in groundView)
                    if (drop.Id == id) { origin = ToBlockPosition(drop.Position); break; }
            }
            if (!IsActiveClientOnly())
                return CompleteLocalCommand(ProcessInventoryCommand(ResolveLocalClientId(), 0, kind, slot, other,
                    id, false, equipLeft: equipLeft, count: count), origin);

            if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                return LastCommandResult = SurvivalCommandResult.Reject(kind, SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);

            var expected = LocalStack(slot);
            var destination = LocalStack(other);
            uint requestId = AllocateCommandRequestId();
            sent = SendCommandRequest(kind, requestId, (ref FastBufferWriter writer) =>
            {
                if (kind is SurvivalCommandKind.PickupItem or SurvivalCommandKind.CollectItem)
                    writer.WriteValueSafe(id);
                else
                {
                    SurvivalSyncWireCodec.WriteExpectedSlot(ref writer, slot, expected);
                    if (kind == SurvivalCommandKind.SwapSlots)
                        SurvivalSyncWireCodec.WriteExpectedSlot(ref writer, other, destination);
                    writer.WriteValueSafe(count);
                }
                if (kind != SurvivalCommandKind.DropItem)
                    writer.WriteByteSafe((byte)(!equipLeft.HasValue ? 0 : equipLeft.Value ? 1 : 2));
            }, origin);
            return sent ? LastCommandResult = SurvivalCommandResult.RequestSent(kind, requestId)
                : RejectPendingCommandLimit(kind, requestId);
        }

        ItemStack LocalStack(int slot) =>
            (uint)slot < LocalInventory.SlotCount ? LocalInventory.GetSlot(slot) : ItemStack.Empty;

        void WriteLocalSlot(ref FastBufferWriter writer, int slot)
        {
            SurvivalSyncWireCodec.WriteExpectedSlot(ref writer, slot, LocalStack(slot));
        }

        SurvivalCommandResult ProcessInventoryCommand(ulong clientId, uint requestId, SurvivalCommandKind kind,
            int slot, int other, long id, bool sendResponse, ItemStack expected = default, ItemStack expectedOther = default,
            bool? equipLeft = null, HandSelection selection = default, int count = 0)
        {
            if (TryRejectCommand(clientId, requestId, kind, sendResponse, out var denied))
                return denied;

            SurvivalCommandResult Reject(SurvivalCommandFailureReason reason)
            {
                var result = SurvivalCommandResult.Reject(kind, reason, requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            Inventory inventory = GetInventory(clientId);
            bool automatic = kind == SurvivalCommandKind.CollectItem;
            bool applySelection = false;
            if (sendResponse && CarriesHandSelection(kind))
            {
                var state = CheckEquipment(clientId, inventory, selection);
                // Pickups name a ground item, not a slot. A bag changed in flight can
                // still receive it, using the hands already committed on the host.
                bool usesSlots = kind is SurvivalCommandKind.DropItem or SurvivalCommandKind.SwapSlots;
                if (state == SelectionState.Invalid || usesSlots && state != SelectionState.Current)
                {
                    // CheckEquipment already sent the current bag for a stale selection.
                    if (state != SelectionState.Stale) SendInventorySnapshot(clientId);
                    return Reject(SurvivalCommandFailureReason.InvalidTransfer);
                }
                applySelection = state == SelectionState.Current;
            }
            if (!automatic && kind != SurvivalCommandKind.PickupItem && (slot < 0 || slot >= inventory.SlotCount ||
                (sendResponse && !MatchesSnapshot(clientId, inventory.GetSlot(slot), expected))))
                return Reject(SurvivalCommandFailureReason.InvalidTransfer);

            ItemStack moved;
            if (kind == SurvivalCommandKind.SwapSlots)
            {
                if (other < 0 || other >= inventory.SlotCount || slot == other ||
                    (sendResponse && !MatchesSnapshot(clientId, inventory.GetSlot(other), expectedOther)))
                    return Reject(SurvivalCommandFailureReason.InvalidTransfer);

                if (inventory.PreviewMove(slot, other, count) == InventoryMove.Refused)
                    return Reject(SurvivalCommandFailureReason.InvalidTransfer);
                moved = inventory.GetSlot(slot).WithCount(count);
                if (equipLeft.HasValue)
                {
                    int reserved = sendResponse
                        ? (equipLeft.Value ? selection.Right : selection.Left)
                        : HandSlot(!equipLeft.Value);
                    if ((sendResponse && !applySelection) || moved.IsEmpty || slot < inventory.HotbarSlotCount ||
                        other >= inventory.HotbarSlotCount || other == reserved || !inventory.GetSlot(other).IsEmpty ||
                        count != inventory.GetSlot(slot).Count)
                        return Reject(SurvivalCommandFailureReason.InvalidTransfer);
                }
                if (applySelection) CommitEquipment(clientId, inventory, selection);
                else if (!sendResponse && !inventory.HasHandSelection) inventory.Equip(focusLeft, selectedHotbarSlotIndex);
                var action = inventory.Move(slot, other, count);
                if (equipLeft.HasValue) inventory.Equip(equipLeft.Value, other);
                if (action is InventoryMove.Move or InventoryMove.Swap)
                    population?.MoveWornGuard(PopulationKey(clientId), slot, other);
                if (!sendResponse && inventory.HasHandSelection) RefreshHandSelection();
            }
            else
            {
                if (!TryResolveClientHead(clientId, out Pose head))
                    return Reject(SurvivalCommandFailureReason.OutOfReach);
                Vector3 origin = head.position;
                string owner = clientId.ToString(CultureInfo.InvariantCulture);
                long tick = ResolveWorldTick();
                GroundItems.RemoveExpired(tick);

                if (kind == SurvivalCommandKind.DropItem)
                {
                    if ((inventory.GetSlot(slot).ItemId == ItemId.EverlightLantern && population?.EverlightPerPlayer == true) ||
                        count < 1 || inventory.GetSlot(slot).Count < count)
                        return Reject(SurvivalCommandFailureReason.InvalidTransfer);

                    // Stay in reach for a seated player and never spawn on the far side of a wall.
                    Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                    Vector3 point = origin + forward * 0.55f - Vector3.up * 0.58f;
                    if (!ClearPickupPath(origin, point))
                        point = origin - Vector3.up * 0.38f;
                    if (!ClearPickupPath(origin, point))
                        return Reject(SurvivalCommandFailureReason.OutOfReach);

                    if (!GroundItems.TrySpawn(inventory.GetSlot(slot).WithCount(count),
                        point.x, point.y, point.z, tick, owner, out var dropped))
                        return Reject(SurvivalCommandFailureReason.InventoryFull);
                    if (applySelection) CommitEquipment(clientId, inventory, selection);
                    else if (!sendResponse && !inventory.HasHandSelection) inventory.Equip(focusLeft, selectedHotbarSlotIndex);
                    moved = inventory.SplitSlot(slot, count);
                    inventory.ReleaseEmptyHand(slot);
                    if (inventory.GetSlot(slot).IsEmpty)
                        population?.MoveWornGuard(PopulationKey(clientId), slot);
                    ownDrops[dropped.Id] = clientId;
                    discardOrigins[dropped.Id] = origin;
                    if (!sendResponse) RefreshHandSelection();
                }
                else if (kind == SurvivalCommandKind.PickupItem || automatic)
                {
                    GroundItem item = GroundItems.Find(id);
                    if (automatic && item != null && item.IsProtectedFrom(owner, tick))
                        return Reject(SurvivalCommandFailureReason.DropProtected);
                    if (item == null || item.IsProtectedFrom(owner, tick) ||
                        automatic && ownDrops.TryGetValue(id, out var droppedBy) && droppedBy == clientId)
                        return Reject(SurvivalCommandFailureReason.InvalidTransfer);
                    if (automatic && CollectionBody(clientId, origin).DistanceSquaredToAxis(item.X, item.Y, item.Z) > CollectionRadiusSquared ||
                        !ClearPickupPath(origin, new Vector3(item.X, item.Y, item.Z)))
                        return Reject(SurvivalCommandFailureReason.OutOfReach);
                    // A grab belongs to the hand that requested it. A late grab may add items but
                    // cannot supersede newer equipment. Automatic collection preserves both hands.
                    bool equip = equipLeft.HasValue && (!sendResponse || applySelection);
                    bool pickupLeft = equipLeft == true;
                    int left = applySelection ? selection.Left : sendResponse ? inventory.LeftSlot : HandSlot(true);
                    int right = applySelection ? selection.Right : sendResponse ? inventory.RightSlot : HandSlot(false);
                    int reserved = pickupLeft ? right : left;
                    int held = pickupLeft ? left : right;
                    // Grip must never displace an existing tool, even on a delayed guest request.
                    equip &= held < 0 || inventory.GetSlot(held).IsEmpty;
                    int preserve = equip ? -1 : held;
                    int release = inventory.PickupOverflowSlot(item.Stack, reserved, preserve);
                    if (!GroundItems.TryPickup(id, inventory, origin.x, origin.y, origin.z, tick, owner,
                            out moved, out int received, reserved == release ? -1 : reserved,
                            preserve == release ? -1 : preserve, equip))
                        return Reject(SurvivalCommandFailureReason.InventoryFull);
                    if (applySelection) CommitEquipment(clientId, inventory, selection);
                    if (release >= 0)
                    {
                        inventory.RestoreHands(left == release ? -1 : left, right == release ? -1 : right);
                        if (!sendResponse && !equip) RefreshHandSelection();
                    }
                    if (equip && received >= 0 && received < inventory.HotbarSlotCount)
                    {
                        if (sendResponse) inventory.Equip(pickupLeft, received);
                        else EquipHand(pickupLeft, received);
                    }
                    ownDrops.Remove(id);
                    discardOrigins.Remove(id);
                }
                else
                    return Reject(SurvivalCommandFailureReason.InvalidTransfer);
            }

            SendInventorySnapshot(clientId);
            var accepted = SurvivalCommandResult.Accept(kind, requestId, moved);
            SendCommandResult(clientId, accepted, sendResponse);
            return accepted;
        }

        static bool Finite(Vector3 point) =>
            float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z);

        // Only evaluated on a grab/drop, against authoritative voxels, including headless hosts.
        // At most four cells per axis can intersect a 2.5 m segment.
        bool ClearPickupPath(Vector3 origin, Vector3 target)
        {
            Vector3 delta = target - origin;
            if (!Finite(target) || delta.sqrMagnitude > PickupRadius * PickupRadius)
                return false;

            VoxelWorld world = ResolveWorldOrNull();
            if (world == null)
                return false;

            return ClearVoxelPath(world, origin, target, null);
        }

        static bool ClearVoxelPath(VoxelWorld world, Vector3 origin, Vector3 target, BlockPosition? contact)
        {
            Vector3 delta = target - origin;
            BlockPosition min = ToBlockPosition(Vector3.Min(origin, target));
            BlockPosition max = ToBlockPosition(Vector3.Max(origin, target));
            if (!world.Contains(min) || !world.Contains(max))
                return false;

            var ray = new Ray(origin, delta);
            float distance = delta.magnitude;
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            {
                var cell = new BlockPosition(x, y, z);
                if (contact == cell)
                    continue;
                BlockDefinition block = BlockRegistry.Default.Get(world.GetBlock(cell));
                if (!block.HasGroundCollider)
                    continue;

                if (FurnitureGeometry.HasParts(block.Id))
                {
                    foreach (var part in FurnitureGeometry.At(world, cell, block.Id))
                    {
                        var corner = new Vector3(x, y, z) + new Vector3(part.X, part.Y, part.Z) / 16f;
                        var size = new Vector3(part.Width, part.Height, part.Depth) / 16f;
                        if (Occludes(new Bounds(corner + size * .5f, size))) return false;
                    }
                }
                else if (Occludes(new Bounds(new Vector3(x + .5f, y + .5f, z + .5f), Vector3.one)))
                    return false;
            }
            return true;

            bool Occludes(Bounds box) => box.Contains(origin) || box.Contains(target) ||
                (box.IntersectRay(ray, out float hit) && hit < distance);
        }

        public VxlwGroundItem[] ExportGroundItems()
        {
            if (IsActiveClientOnly())
                return null;
            GroundItemStore store = GroundItems;
            long tick = ResolveWorldTick();
            store.RemoveExpired(tick);
            if (store.Count == 0)
                return null;

            string local = ResolveLocalClientId().ToString(CultureInfo.InvariantCulture);
            var saved = new VxlwGroundItem[store.Count];
            for (int i = 0; i < saved.Length; i++)
            {
                GroundItem item = store.Items[i];
                saved[i] = new VxlwGroundItem
                {
                    X = item.X, Y = item.Y, Z = item.Z,
                    Stack = WorldSaveStateMapper.ToSavedSlot(item.Stack),
                    RemainingTicks = item.Stack.ItemId == ItemId.EverlightLantern ? GroundItemStore.DespawnTicks :
                        (int)Math.Min(GroundItemStore.DespawnTicks, item.DespawnTick - tick),
                    ProtectionTicks = (int)Math.Clamp(item.ProtectedUntilTick - tick, 0L, GroundItemStore.RecentDropProtectionTicks),
                    LocalOwner = item.DroppedByPlayerId == local
                };
            }
            return saved;
        }

        public void RestoreGroundItems(VxlwGroundItem[] saved)
        {
            if (IsActiveClientOnly())
                return;

            GroundItemStore store = GroundItems;
            store.Clear();
            ResetGroundView();
            if (saved == null || saved.Length == 0)
                return;

            long tick = ResolveWorldTick();
            string local = ResolveLocalClientId().ToString(CultureInfo.InvariantCulture);
            foreach (VxlwGroundItem item in saved)
            {
                // A transport client ID can belong to a different visitor after a restart.
                // Keep a remote reservation closed for its remaining three seconds at most.
                string owner = item.LocalOwner ? local : item.ProtectionTicks > 0 ? "reserved" : string.Empty;
                store.RestoreStack(WorldSaveStateMapper.FromSavedSlot(item.Stack), item.X, item.Y, item.Z,
                    tick, item.RemainingTicks, item.ProtectionTicks, owner);
                // V1 persists local ownership but not the reason the stack was dropped.
                // Leave local stacks in place until their owner steps away or reaches with Grip.
                if (item.LocalOwner) ownDrops[store.Items[store.Count - 1].Id] = ResolveLocalClientId();
            }
        }

        void ResetGroundView()
        {
            ownDrops.Clear();
            discardOrigins.Clear();
            ResetCollection();
            groundWorld = ResolveWorldOrNull();
            groundRevision = -1;
            groundView.Clear();
            groundSnapshotDirty = true;
        }

        // A use or drop may arrive before the first Update after a world change.
        // Clear old items before accepting the new world's first item.
        void EnsureGroundWorld()
        {
            if (ReferenceEquals(groundWorld, ResolveWorldOrNull()))
                return;
            groundItems?.Clear();
            ResetGroundView();
        }

        void RefreshHostGroundView()
        {
            if (IsActiveClientOnly()) return;
            EnsureGroundWorld();
            groundItems?.RefreshSupport(groundWorld);
            if (groundItems == null || groundRevision == groundItems.Revision)
                return;

            groundRevision = groundItems.Revision;
            groundView.Clear();
            for (int i = 0; i < groundItems.Count && i < MaxGroundItems; i++)
            {
                GroundItem item = groundItems.Items[i];
                groundView.Add(new GroundItemView(item.Id, item.Stack.ItemId.Value, new Vector3(item.X, item.Y, item.Z)));
            }
            groundSnapshotDirty = true;
        }

        void RefreshGroundItems()
        {
            // World generation and fragmented inventory messages can complete in either order.
            // Only the host publishes a reset. A joining client must retain its received mirror
            // while its local world object is replaced by the generation snapshot.
            if (IsActiveClientOnly())
                return;

            RefreshHostGroundView();
            ReleaseDiscardedStacks();
            if (!groundSnapshotDirty)
                return;

            groundSnapshotDirty = false;
            NetworkManager manager = ResolveNetworkManagerOrNull();
            if (manager == null || !manager.IsListening || !manager.IsServer)
                return;

            foreach (ulong clientId in manager.ConnectedClientsIds)
                SendGroundSnapshot(clientId);
        }

        void SendGroundSnapshot(ulong clientId)
        {
            NetworkManager manager = ResolveNetworkManagerOrNull();
            if (manager == null || !manager.IsListening || !manager.IsServer || manager.LocalClientId == clientId ||
                !CanShareInventoryWith(clientId))
                return;

            RefreshHostGroundView();
            using var writer = new FastBufferWriter(GroundSnapshotBytes, Allocator.Temp);
            writer.WriteValueSafe(groundView.Count);
            foreach (GroundItemView item in groundView)
            {
                writer.WriteValueSafe(item.Id);
                writer.WriteValueSafe(item.Position);
                writer.WriteValueSafe(item.ItemId);
            }
            manager.CustomMessagingManager.SendNamedMessage(GroundSnapshotMessage, clientId, writer, InventorySnapshotDelivery);
        }

        void HandleGroundSnapshot(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsMessageFromHost(senderClientId) || !reader.TryBeginRead(sizeof(int)))
                return;

            reader.ReadValueSafe(out int count);
            if (count < 0 || count > MaxGroundItems)
                return;
            incomingGroundView.Clear();
            incomingGroundIds.Clear();
            for (int i = 0; i < count; i++)
            {
                if (!reader.TryBeginRead(sizeof(long) + sizeof(float) * 3))
                    return;
                reader.ReadValueSafe(out long id);
                reader.ReadValueSafe(out Vector3 point);
                if (id <= 0 || !incomingGroundIds.Add(id) || !Finite(point) ||
                    !SurvivalSyncWireCodec.TryReadBoundedNetworkString(ref reader, MaxGroundItemNameChars, out string itemId) ||
                    !itemRegistry.TryGetByCanonicalId(itemId, out ItemDefinition definition))
                    return;

                incomingGroundView.Add(new GroundItemView(id, definition.CanonicalId, point));
            }
            if (reader.Position != reader.Length)
                return;
            groundView.Clear();
            groundView.AddRange(incomingGroundView);
        }
    }
}
