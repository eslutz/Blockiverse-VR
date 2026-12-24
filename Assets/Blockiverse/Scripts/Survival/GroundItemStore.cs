using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Survival
{
    public sealed class GroundItem
    {
        internal GroundItem(
            long id,
            ItemStack stack,
            float x,
            float y,
            float z,
            long spawnedTick,
            string droppedByPlayerId,
            long protectedUntilTick,
            long despawnTick)
        {
            Id = id;
            Stack = stack;
            X = x;
            Y = y;
            Z = z;
            SpawnedTick = spawnedTick;
            DroppedByPlayerId = droppedByPlayerId ?? string.Empty;
            ProtectedUntilTick = protectedUntilTick;
            DespawnTick = despawnTick;
        }

        public long Id { get; }
        public ItemStack Stack { get; }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public long SpawnedTick { get; }
        public string DroppedByPlayerId { get; }
        public long ProtectedUntilTick { get; }
        public long DespawnTick { get; }

        public bool IsExpired(long worldTick) => worldTick >= DespawnTick;

        public bool IsProtectedFrom(string playerId, long worldTick)
        {
            return worldTick < ProtectedUntilTick &&
                   !string.IsNullOrEmpty(DroppedByPlayerId) &&
                   !string.Equals(DroppedByPlayerId, playerId ?? string.Empty, StringComparison.Ordinal);
        }

        public float DistanceSquaredTo(float x, float y, float z)
        {
            float dx = X - x;
            float dy = Y - y;
            float dz = Z - z;
            return dx * dx + dy * dy + dz * dz;
        }
    }

    public sealed class GroundItemStore
    {
        public const int MaxSavedItems = 128;
        public const float PickupRadiusBlocks = 2.5f;
        public const float MergeRadiusBlocks = 1.25f;
        public const int RecentDropProtectionSeconds = 3;
        public const int DespawnSeconds = 10 * 60;
        public const int RecentDropProtectionTicks = RecentDropProtectionSeconds * SimulationTime.TicksPerSecond;
        public const int DespawnTicks = DespawnSeconds * SimulationTime.TicksPerSecond;

        readonly List<GroundItem> items = new();
        readonly ItemRegistry itemRegistry;
        long nextId = 1;

        public GroundItemStore(ItemRegistry itemRegistry = null)
        {
            this.itemRegistry = itemRegistry ?? ItemRegistry.Default;
        }

        public IReadOnlyList<GroundItem> Items => items;
        public int Count => items.Count;
        public int Revision { get; private set; }

        public GroundItem Find(long id)
        {
            for (int i = 0; i < items.Count; i++)
                if (items[i].Id == id)
                    return items[i];
            return null;
        }

        public void Clear()
        {
            if (items.Count == 0)
                return;

            // Never reuse an ID across a world change while a previous request is in flight.
            items.Clear();
            Revision++;
        }

        // Check the complete harvest before mutating the world. A partial stack can fill an
        // inventory slot and its remainder can merge on the ground, even at the save limit.
        public bool CanAcceptDrops(Inventory inventory, IReadOnlyList<ItemStack> drops,
            float x, float y, float z, long worldTick, string owner, bool allowOverflow = true)
        {
            if (drops.Count == 0 || (drops.Count == 1 &&
                (drops[0].IsEmpty || inventory.GetAvailableCapacity(drops[0]) >= drops[0].Count)))
                return true;

            Inventory trial = inventory.Copy();
            GroundItemStore overflow = null;
            for (int i = 0; i < drops.Count; i++)
            {
                ItemStack remainder = trial.Add(drops[i]);
                if (remainder.IsEmpty)
                    continue;

                if (!allowOverflow)
                    return false;
                if (overflow == null)
                {
                    // GroundItem is immutable. Trial merges replace references only in this copy.
                    overflow = new GroundItemStore(itemRegistry) { nextId = this.nextId };
                    overflow.items.AddRange(items);
                }
                if (!overflow.TrySpawn(remainder, x, y, z, worldTick, owner, out _))
                    return false;
            }
            return true;
        }

        public GroundItem Spawn(ItemStack stack, float x, float y, float z, long worldTick,
            string droppedByPlayerId = null)
        {
            if (worldTick < 0 || worldTick > long.MaxValue - DespawnTicks)
                throw new ArgumentOutOfRangeException(nameof(worldTick));
            if (!TrySpawn(stack, x, y, z, worldTick, droppedByPlayerId, out GroundItem item))
                throw new InvalidOperationException("No space for a new ground item.");
            return item;
        }

        public bool TrySpawn(
            ItemStack stack,
            float x,
            float y,
            float z,
            long worldTick,
            string droppedByPlayerId,
            out GroundItem item)
        {
            item = null;
            if (worldTick < 0 || worldTick > long.MaxValue - DespawnTicks)
                return false;
            if (stack.IsEmpty)
                throw new ArgumentException("Ground items require a non-empty stack.", nameof(stack));

            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
                throw new ArgumentOutOfRangeException(nameof(x), "Ground items require finite coordinates.");

            int maxStack = itemRegistry.Get(stack.ItemId).MaxStackSize;
            if (stack.Count > maxStack)
                throw new ArgumentOutOfRangeException(nameof(stack));

            RemoveExpired(worldTick);
            // A new protected drop must never give the dropper ownership of a neighbour's items.
            string owner = droppedByPlayerId ?? string.Empty;
            for (int i = 0; i < items.Count; i++)
            {
                GroundItem nearby = items[i];
                if (nearby.DroppedByPlayerId != owner || !nearby.Stack.CanStackWith(stack) ||
                    nearby.DistanceSquaredTo(x, y, z) > MergeRadiusBlocks * MergeRadiusBlocks ||
                    nearby.Stack.Count + stack.Count > maxStack)
                    continue;

                items[i] = new GroundItem(nearby.Id, nearby.Stack.WithCount(nearby.Stack.Count + stack.Count),
                    nearby.X, nearby.Y, nearby.Z, worldTick, owner,
                    owner.Length == 0 ? worldTick : worldTick + RecentDropProtectionTicks,
                    worldTick + DespawnTicks);
                Revision++;
                item = items[i];
                return true;
            }

            if (items.Count >= MaxSavedItems)
                return false;
            item = new GroundItem(
                nextId++,
                stack,
                x,
                y,
                z,
                worldTick,
                droppedByPlayerId,
                string.IsNullOrEmpty(droppedByPlayerId) ? worldTick : worldTick + RecentDropProtectionTicks,
                worldTick + DespawnTicks);
            items.Add(item);
            Revision++;
            return true;
        }

        // Reload each saved stack independently. Spawning would merge adjacent stacks and
        // restart both timers. Fresh monotonic IDs invalidate picks from the previous world.
        public void RestoreStack(ItemStack stack, float x, float y, float z, long worldTick,
            int remainingTicks, int protectionTicks, string owner)
        {
            if (stack.IsEmpty || stack.Count > itemRegistry.Get(stack.ItemId).MaxStackSize ||
                !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) ||
                remainingTicks <= 0 || remainingTicks > DespawnTicks || protectionTicks < 0 ||
                protectionTicks > RecentDropProtectionTicks || protectionTicks > remainingTicks ||
                items.Count >= MaxSavedItems || worldTick < 0 || worldTick > long.MaxValue - remainingTicks)
                throw new ArgumentException("Invalid stored ground item.");

            long expiry = worldTick + remainingTicks;
            items.Add(new GroundItem(nextId++, stack, x, y, z, expiry - DespawnTicks, owner,
                worldTick + protectionTicks, expiry));
            Revision++;
        }

        public int RemoveExpired(long worldTick)
        {
            int removed = 0;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (!items[i].IsExpired(worldTick))
                    continue;

                items.RemoveAt(i);
                removed++;
            }

            if (removed > 0)
                Revision++;
            return removed;
        }

        public bool TryPickupNearest(
            Inventory inventory,
            float x,
            float y,
            float z,
            long worldTick,
            string playerId,
            out ItemStack pickedUp)
        {
            if (inventory == null)
                throw new ArgumentNullException(nameof(inventory));

            pickedUp = ItemStack.Empty;
            RemoveExpired(worldTick);

            int bestIndex = -1;
            float bestDistanceSquared = PickupRadiusBlocks * PickupRadiusBlocks;
            for (int i = 0; i < items.Count; i++)
            {
                GroundItem item = items[i];
                if (item.IsProtectedFrom(playerId, worldTick))
                    continue;

                float distanceSquared = item.DistanceSquaredTo(x, y, z);
                if (!(distanceSquared <= bestDistanceSquared) || inventory.GetAvailableCapacity(item.Stack) < item.Stack.Count)
                    continue;

                bestDistanceSquared = distanceSquared;
                bestIndex = i;
            }

            if (bestIndex < 0)
                return false;

            return TryCollect(bestIndex, inventory, out pickedUp, out _, -1, -1);
        }

        public bool TryPickup(long id, Inventory inventory, float x, float y, float z, long worldTick,
            string playerId, out ItemStack pickedUp, int reserveEmptySlot = -1) =>
            TryPickup(id, inventory, x, y, z, worldTick, playerId, out pickedUp, out _, reserveEmptySlot, -1);

        public bool TryPickup(long id, Inventory inventory, float x, float y, float z, long worldTick,
            string playerId, out ItemStack pickedUp, out int receivedSlot, int reserveEmptySlot, int reserveOther)
        {
            pickedUp = ItemStack.Empty;
            receivedSlot = -1;
            for (int i = 0; i < items.Count; i++)
            {
                GroundItem item = items[i];
                if (item.Id == id && !item.IsExpired(worldTick) && !item.IsProtectedFrom(playerId, worldTick) &&
                    item.DistanceSquaredTo(x, y, z) <= PickupRadiusBlocks * PickupRadiusBlocks)
                    return TryCollect(i, inventory, out pickedUp, out receivedSlot, reserveEmptySlot, reserveOther);
            }
            return false;
        }

        bool TryCollect(int index, Inventory inventory, out ItemStack pickedUp, out int receivedSlot,
            int reserveEmptySlot, int reserveOther)
        {
            pickedUp = ItemStack.Empty;
            GroundItem pickup = items[index];
            if (!inventory.TryAddAll(pickup.Stack, out receivedSlot, reserveEmptySlot, reserveOther))
                return false;

            pickedUp = pickup.Stack;
            items.RemoveAt(index);
            Revision++;
            return true;
        }
    }
}
