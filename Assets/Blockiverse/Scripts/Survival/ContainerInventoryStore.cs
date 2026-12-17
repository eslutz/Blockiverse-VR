using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Survival
{
    // Per-block container contents (e.g. the StorageCrate placed inside a structure ruin).
    //
    // Keyed by world block position. The store is the runtime home for "block entity" style data
    // that the flat voxel grid cannot hold. Worldgen rolls loot deterministically and the manager
    // populates this store; harvesting/opening a container reads and mutates its inventory here.
    public sealed class ContainerInventoryStore
    {
        public const int DefaultContainerSlotCount = 24;

        public static bool IsContainerBlock(BlockId block) => SlotCountFor(block) != 0;

        public static int SlotCountFor(BlockId block)
        {
            if (block == BlockRegistry.StorageCrate) return DefaultContainerSlotCount;
            if (block == BlockRegistry.PondBasket) return 12;
            if (block == BlockRegistry.ReedBasket) return 8;
            if (block == BlockRegistry.ToolRack) return 6;
            if (block == BlockRegistry.PantryJar) return 12;
            if (block == BlockRegistry.DeepLocker) return 48;
            return 0;
        }

        readonly Dictionary<BlockPosition, Inventory> containers = new();
        readonly ItemRegistry itemRegistry;
        readonly int slotCount;

        public ContainerInventoryStore(ItemRegistry itemRegistry = null, int slotCount = DefaultContainerSlotCount)
        {
            this.itemRegistry = itemRegistry ?? ItemRegistry.Default;
            this.slotCount = slotCount > 0 ? slotCount : DefaultContainerSlotCount;
        }

        public int Count => containers.Count;
        public IEnumerable<BlockPosition> Positions => containers.Keys;

        public bool Contains(BlockPosition position) => containers.ContainsKey(position);

        public bool TryGet(BlockPosition position, out Inventory inventory) =>
            containers.TryGetValue(position, out inventory);

        public Inventory GetOrNull(BlockPosition position) =>
            containers.TryGetValue(position, out Inventory inv) ? inv : null;

        // Returns the container at a position, creating an empty one if absent.
        public Inventory GetOrCreate(BlockPosition position) => GetOrCreate(position, slotCount);

        public Inventory GetOrCreate(BlockPosition position, BlockId block)
        {
            int size = SlotCountFor(block);
            if (size == 0)
                throw new ArgumentException("A storage block is required.", nameof(block));
            return GetOrCreate(position, size);
        }

        Inventory GetOrCreate(BlockPosition position, int size)
        {
            if (!containers.TryGetValue(position, out Inventory inv))
            {
                inv = new Inventory(itemRegistry, size, hotbarSlotCount: 0);
                containers[position] = inv;
            }
            return inv;
        }

        public void Set(BlockPosition position, Inventory inventory)
        {
            if (inventory == null) throw new ArgumentNullException(nameof(inventory));
            containers[position] = inventory;
        }

        public bool Remove(BlockPosition position) => containers.Remove(position);

        public void Clear() => containers.Clear();

        // Creates (or replaces) a container at a position and fills it with the given stacks.
        // Unknown item ids and non-positive counts are skipped; overflow beyond capacity is dropped.
        public Inventory Populate(BlockPosition position, IEnumerable<(string itemId, int count)> items)
        {
            var inventory = new Inventory(itemRegistry, slotCount, hotbarSlotCount: 0);
            if (items != null)
            {
                foreach ((string itemId, int count) in items)
                    TryPopulateStack(inventory, itemId, count, durability: 0);
            }
            containers[position] = inventory;
            return inventory;
        }

        public Inventory Populate(BlockPosition position, IEnumerable<(string itemId, int count, int durability)> items)
        {
            var inventory = new Inventory(itemRegistry, slotCount, hotbarSlotCount: 0);
            if (items != null)
            {
                foreach ((string itemId, int count, int durability) in items)
                    TryPopulateStack(inventory, itemId, count, durability);
            }
            containers[position] = inventory;
            return inventory;
        }

        void TryPopulateStack(Inventory inventory, string itemId, int count, int durability)
        {
            if (string.IsNullOrEmpty(itemId) || count <= 0)
                return;

            var id = new ItemId(itemId);
            if (!itemRegistry.TryGet(id, out _))
                return;

            ItemStack stack = new ItemStack(id, count);
            if (durability > 0)
                stack = stack.WithDurability(durability);
            inventory.TryAddAll(stack);
        }

        // Moves every stack from the container at a position into the target inventory. Returns true if
        // the container was fully emptied (and removed); false if some items remained for lack of room.
        public bool TransferAllInto(BlockPosition position, Inventory target)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (!containers.TryGetValue(position, out Inventory source))
                return true; // nothing to transfer

            if (ReferenceEquals(source, target))
                return false;

            bool fullyEmptied = true;
            for (int i = 0; i < source.SlotCount; i++)
            {
                ItemStack stack = source.GetSlot(i);
                if (stack.IsEmpty)
                    continue;

                ItemStack remainder = target.Add(stack);
                source.SetSlot(i, remainder);
                fullyEmptied &= remainder.IsEmpty;
            }

            if (fullyEmptied)
                containers.Remove(position);

            return fullyEmptied;
        }
    }
}
