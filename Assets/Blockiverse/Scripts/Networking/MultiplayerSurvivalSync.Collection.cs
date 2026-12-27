using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        public const float CollectionRadius = 1.5f;
        const float CollectionRadiusSquared = CollectionRadius * CollectionRadius;
        const float MovementThresholdSquared = .15f * .15f;

        // The authority owns drop ids, including merges into an older stack.
        // Grip is never blocked by this list. The normal three-second grace
        // period for other people is checked separately by GroundItemStore.
        readonly Dictionary<long, ulong> ownDrops = new();
        readonly List<long> releasedDrops = new();
        readonly Dictionary<long, Vector3> discardOrigins = new();

        // Guard against immediately undoing Drop. Crossing the actual footprint
        // is also deliberate, even on a small platform inside the pickup radius.
        bool WalkedOver(GroundItem item, Vector3 head, PlayerCapsule body)
        {
            if (!discardOrigins.TryGetValue(item.Id, out var start))
            {
                discardOrigins[item.Id] = head;
                return false;
            }
            float dx = head.x - start.x, dz = head.z - start.z;
            return dx * dx + dz * dz >= PlayerCapsule.Radius * PlayerCapsule.Radius &&
                body.DistanceSquaredToAxis(item.X, item.Y, item.Z) <= .4f * .4f;
        }

        PlayerCapsule CollectionBody(ulong id, Vector3 head)
        {
            if (id == ResolveLocalClientId())
                return BlockiverseNetworkAvatarRig.LocalCapsule(head, localBody, ResolveLocalCrouchActive());
            var manager = ResolveNetworkManagerOrNull();
            bool crouched = TryResolveKnownClientCrouch(id, out bool c) && c;
            if (manager != null && manager.ConnectedClients.TryGetValue(id, out var peer) &&
                peer.PlayerObject != null && peer.PlayerObject.TryGetComponent<BlockiverseNetworkAvatarRig>(out var rig) &&
                rig.RemoteCapsule(crouched) is { } body) return body;
            return BlockiverseNetworkAvatarRig.LocalCapsule(head, null, crouched);
        }

        void ReleaseDiscardedStacks()
        {
            if (ownDrops.Count == 0 || IsActiveClientOnly()) return;
            releasedDrops.Clear();
            foreach (var pair in ownDrops)
            {
                var item = groundItems?.Find(pair.Key);
                if (item == null) { releasedDrops.Add(pair.Key); continue; }
                if (!TryResolveClientHead(pair.Value, out var pose)) continue;
                var body = CollectionBody(pair.Value, pose.position);
                if (body.DistanceSquaredToAxis(item.X, item.Y, item.Z) > CollectionRadiusSquared ||
                    WalkedOver(item, pose.position, body)) releasedDrops.Add(pair.Key);
            }
            foreach (long id in releasedDrops)
            {
                ownDrops.Remove(id);
                discardOrigins.Remove(id);
            }
        }

        readonly Dictionary<long, (Vector3 head, Vector3 item)> outOfReach = new();
        readonly Dictionary<long, float> protectedDrops = new();
        // Capacity is specific to one drop. Even the same item can arrive in a
        // smaller stack or carry different metadata. Clients know the drop id,
        // while the authority alone knows the stack size and contents.
        readonly HashSet<long> overCapacity = new();
        // Collected stacks, tool wear and unrelated snapshots all change the
        // inventory without making room. Advance the epoch, and so retry and
        // warn again, only after something could free or enlarge a slot.
        ItemStack[] observedSlots = System.Array.Empty<ItemStack>();
        ulong observedRevision;
        uint capacityEpoch, attemptedEpoch;

        uint ObserveCapacity()
        {
            var bag = LocalInventory;
            if (observedSlots.Length == bag.SlotCount && bag.Revision == observedRevision) return capacityEpoch;
            // Every empty cell is available for overflow, regardless of hand selection.
            bool room = observedSlots.Length != bag.SlotCount;
            if (observedSlots.Length != bag.SlotCount) observedSlots = new ItemStack[bag.SlotCount];
            for (int i = 0; i < observedSlots.Length; ++i)
            {
                var before = observedSlots[i];
                var after = bag.GetSlot(i);
                room |= !before.IsEmpty && (after.IsEmpty || after.Count < before.Count ||
                    after.ItemId != before.ItemId || after.ContentId != before.ContentId);
                observedSlots[i] = after;
            }
            observedRevision = bag.Revision;
            if (room) capacityEpoch++;
            return capacityEpoch;
        }

        long collecting;
        uint collectionRequest;
        Vector3 collectionOrigin, collectionTarget;
        float nextCollection;

        void ResetCollection()
        {
            nextCollection = 0;
            collectionRequest = 0;
            collecting = 0;
            outOfReach.Clear();
            protectedDrops.Clear();
            overCapacity.Clear();
            observedSlots = System.Array.Empty<ItemStack>();
        }

        // Reserve one request at a time and leave most of the host budget for
        // deliberate actions. A failed pickup needs a changed condition.
        public void CollectNearbyDrops(Vector3 head, float now)
        {
            if (CurrentMode != PlayerModeState.Survival || !Finite(head) || collecting != 0 ||
                now < nextCollection || IsActiveClientOnly() && (!HasHostInventorySnapshotForSession ||
                    chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)) return;
            nextCollection = now + .1f;
            var items = VisibleGroundItems;
            if (items.Count == 0) return;
            uint capacity = ObserveCapacity();
            if (capacity != attemptedEpoch) overCapacity.Clear();
            ulong local = ResolveLocalClientId();
            float nearest = CollectionRadiusSquared;
            var body = CollectionBody(local, head);
            long target = 0;
            for (int i = 0; i < items.Count; ++i)
            {
                var item = items[i];
                var p = item.Position;
                float distance = body.DistanceSquaredToAxis(p.x, p.y, p.z);
                if (distance > nearest || overCapacity.Contains(item.Id) ||
                    ownDrops.TryGetValue(item.Id, out ulong owner) && owner == local ||
                    outOfReach.TryGetValue(item.Id, out var from) &&
                    (head - from.head).sqrMagnitude < MovementThresholdSquared &&
                    (p - from.item).sqrMagnitude < MovementThresholdSquared) continue;
                if (protectedDrops.TryGetValue(item.Id, out float expires))
                {
                    if (now < expires) continue;
                    protectedDrops.Remove(item.Id);
                }
                nearest = distance;
                target = item.Id;
                collectionTarget = p;
            }
            if (target == 0) return;
            attemptedEpoch = capacity;
            collecting = target;
            collectionOrigin = head;
            var result = SubmitInventoryCommand(SurvivalCommandKind.CollectItem, SelectedHotbarSlotIndex,
                0, target, out bool sent);
            if (sent) collectionRequest = result.RequestId;
            else if (collecting != 0) collecting = 0;
        }

        void ExpireCollection(uint request)
        {
            if (request != collectionRequest) return;
            BlockUntilMove();
            collectionRequest = 0;
            collecting = 0;
        }

        void BlockUntilMove()
        {
            if (outOfReach.Count >= MaxGroundItems) outOfReach.Clear();
            outOfReach[collecting] = (collectionOrigin, collectionTarget);
        }

        bool FinishCollection(SurvivalCommandResult result)
        {
            if (collecting == 0 || result.RequestId != collectionRequest) return false;
            collectionRequest = 0;
            bool notify = result.Accepted;
            if (result.Accepted)
                outOfReach.Remove(collecting);
            else if (result.FailureReason == SurvivalCommandFailureReason.DropProtected)
            {
                // A partner can receive a hand-off without moving after owner protection expires.
                if (protectedDrops.Count >= MaxGroundItems) protectedDrops.Clear();
                protectedDrops[collecting] = nextCollection + GroundItemStore.RecentDropProtectionSeconds;
            }
            else if (result.FailureReason == SurvivalCommandFailureReason.InventoryFull)
            {
                // A delayed rejection must not block a retry after another
                // action freed space. Give a single warning per capacity state.
                if (attemptedEpoch == ObserveCapacity())
                {
                    notify = overCapacity.Count == 0;
                    // Forget despawned drops, never a refusal that still applies.
                    if (overCapacity.Count >= MaxGroundItems)
                        overCapacity.RemoveWhere(id => !groundView.Exists(item => item.Id == id));
                    overCapacity.Add(collecting);
                }
            }
            else BlockUntilMove();
            collecting = 0;
            return notify;
        }
    }
}
