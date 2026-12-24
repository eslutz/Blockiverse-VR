using System.Collections.Generic;
using Blockiverse.Survival;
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

        void ReleaseDiscardedStacks()
        {
            if (ownDrops.Count == 0 || IsActiveClientOnly()) return;
            releasedDrops.Clear();
            foreach (var pair in ownDrops)
            {
                var item = groundItems?.Find(pair.Key);
                if (item == null || (TryResolveClientHead(pair.Value, out var pose) &&
                    item.DistanceSquaredTo(pose.position.x, pose.position.y, pose.position.z) > CollectionRadiusSquared))
                    releasedDrops.Add(pair.Key);
            }
            foreach (long id in releasedDrops) ownDrops.Remove(id);
        }

        readonly Dictionary<long, Vector3> outOfReach = new();
        readonly Dictionary<long, float> protectedDrops = new();
        ItemStack[] fullSlots;
        (int left, int right) fullHands;
        long collecting;
        uint collectionRequest;
        Vector3 collectionOrigin;
        float nextCollection;

        void ResetCollection()
        {
            nextCollection = 0;
            collectionRequest = 0;
            collecting = 0;
            outOfReach.Clear();
            protectedDrops.Clear();
            fullSlots = null;
        }

        bool StillFull()
        {
            if (fullSlots == null) return false;
            var inventory = LocalInventory;
            if ((HandSlot(true), HandSlot(false)) != fullHands || fullSlots.Length != inventory.SlotCount)
                return false;
            for (int i = 0; i < fullSlots.Length; ++i)
                if (!inventory.GetSlot(i).Equals(fullSlots[i])) return false;
            return true;
        }

        // Reserve one request at a time and leave most of the host budget for
        // deliberate actions. A failed pickup needs a changed condition.
        public void CollectNearbyDrops(Vector3 head, float now)
        {
            if (CurrentMode != PlayerModeState.Survival || !Finite(head) || collecting != 0 ||
                now < nextCollection || IsActiveClientOnly() && (!HasHostInventorySnapshotForSession ||
                    chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)) return;
            nextCollection = now + .1f;
            if (StillFull()) return;
            fullSlots = null;

            var items = VisibleGroundItems;
            ulong local = ResolveLocalClientId();
            float nearest = CollectionRadiusSquared;
            long target = 0;
            for (int i = 0; i < items.Count; ++i)
            {
                var item = items[i];
                float distance = (item.Position - head).sqrMagnitude;
                if (distance > nearest || ownDrops.TryGetValue(item.Id, out ulong owner) && owner == local ||
                    outOfReach.TryGetValue(item.Id, out var from) &&
                    (head - from).sqrMagnitude < MovementThresholdSquared) continue;
                if (protectedDrops.TryGetValue(item.Id, out float expires))
                {
                    if (now < expires) continue;
                    protectedDrops.Remove(item.Id);
                }
                nearest = distance;
                target = item.Id;
            }
            if (target == 0) return;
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
            outOfReach[collecting] = collectionOrigin;
        }

        bool FinishCollection(SurvivalCommandResult result)
        {
            if (collecting == 0 || result.RequestId != collectionRequest) return false;
            collectionRequest = 0;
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
                var inventory = LocalInventory;
                fullHands = (HandSlot(true), HandSlot(false));
                fullSlots = new ItemStack[inventory.SlotCount];
                for (int i = 0; i < fullSlots.Length; ++i) fullSlots[i] = inventory.GetSlot(i);
            }
            else BlockUntilMove();
            collecting = 0;
            return result.Accepted || fullSlots != null;
        }
    }
}
