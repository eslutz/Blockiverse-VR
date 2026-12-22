using System;

namespace Blockiverse.Survival
{
    public sealed class Inventory
    {
        public const int DefaultSlotCount = 44;
        public const int DefaultHotbarSlotCount = 10;
        public const int SharedCrateSlotCount = 12;
        public const int MaxSlotCount = 128;

        readonly ItemRegistry registry;
        readonly ItemStack[] slots;

        public Inventory(ItemRegistry registry = null, int slotCount = DefaultSlotCount, int hotbarSlotCount = DefaultHotbarSlotCount)
        {
            if (slotCount <= 0 || slotCount > MaxSlotCount)
                throw new ArgumentOutOfRangeException(nameof(slotCount), $"Inventory must have between 1 and {MaxSlotCount} slots.");

            if (hotbarSlotCount < 0 || hotbarSlotCount > slotCount)
                throw new ArgumentOutOfRangeException(nameof(hotbarSlotCount), "Hotbar slots must fit inside the inventory.");

            this.registry = registry ?? ItemRegistry.Default;
            slots = new ItemStack[slotCount];
            HotbarSlotCount = hotbarSlotCount;
        }

        public int SlotCount => slots.Length;
        public int HotbarSlotCount { get; }

        public ItemStack GetSlot(int slotIndex)
        {
            ValidateSlotIndex(slotIndex);
            return slots[slotIndex];
        }

        public void SetSlot(int slotIndex, ItemStack stack)
        {
            ValidateSlotIndex(slotIndex);
            ValidateSlotStack(stack);
            slots[slotIndex] = stack;
        }

        public void ClearSlot(int slotIndex)
        {
            ValidateSlotIndex(slotIndex);
            slots[slotIndex] = ItemStack.Empty;
        }

        public void SwapSlots(int firstSlotIndex, int secondSlotIndex)
        {
            ValidateSlotIndex(firstSlotIndex);
            ValidateSlotIndex(secondSlotIndex);

            if (firstSlotIndex == secondSlotIndex)
                return;

            (slots[firstSlotIndex], slots[secondSlotIndex]) = (slots[secondSlotIndex], slots[firstSlotIndex]);
        }

        public ItemStack Add(ItemStack stack) => Add(stack, -1);

        ItemStack Add(ItemStack stack, int reserveEmptySlot)
        {
            if (stack.IsEmpty)
                return ItemStack.Empty;

            ItemDefinition definition = registry.Get(stack.ItemId);
            int remaining = stack.Count;

            for (int i = 0; i < slots.Length && remaining > 0; i++)
            {
                ItemStack existing = slots[i];
                if (!existing.CanStackWith(stack))
                    continue;

                int available = definition.MaxStackSize - existing.Count;
                if (available <= 0)
                    continue;

                int moved = Math.Min(available, remaining);
                slots[i] = existing.WithCount(existing.Count + moved);
                remaining -= moved;
            }

            for (int i = 0; i < slots.Length && remaining > 0; i++)
            {
                if (i == reserveEmptySlot || !slots[i].IsEmpty)
                    continue;

                int moved = Math.Min(definition.MaxStackSize, remaining);
                slots[i] = stack.WithCount(moved);
                remaining -= moved;
            }

            return remaining > 0 ? stack.WithCount(remaining) : ItemStack.Empty;
        }

        // Existing stacks may grow. A reserved empty hand must stay empty.
        public bool TryAddAll(ItemStack stack, int reserveEmptySlot = -1)
        {
            if (stack.IsEmpty)
                return true;

            if (GetAvailableCapacity(stack, reserveEmptySlot) < stack.Count)
                return false;

            Add(stack, reserveEmptySlot);
            return true;
        }

        public ItemStack SplitSlot(int slotIndex, int count)
        {
            ValidateSlotIndex(slotIndex);
            ValidatePositiveCount(count, nameof(count));

            ItemStack existing = slots[slotIndex];
            if (existing.IsEmpty)
                throw new InvalidOperationException("Cannot split an empty inventory slot.");

            if (count > existing.Count)
                throw new InvalidOperationException("Cannot split more items than the slot contains.");

            var split = existing.WithCount(count);
            slots[slotIndex] = existing.Count == count ? ItemStack.Empty : existing.WithCount(existing.Count - count);
            return split;
        }

        public bool Remove(ItemId itemId, int count)
        {
            ValidatePositiveCount(count, nameof(count));
            ValidateNonEmptyKnownItem(itemId);

            if (CountOf(itemId) < count)
                return false;

            int remaining = count;
            for (int i = 0; i < slots.Length && remaining > 0; i++)
            {
                ItemStack existing = slots[i];
                if (existing.IsEmpty || existing.ItemId != itemId)
                    continue;

                int removed = Math.Min(existing.Count, remaining);
                slots[i] = existing.Count == removed ? ItemStack.Empty : existing.WithCount(existing.Count - removed);
                remaining -= removed;
            }

            return true;
        }

        public int FindFirstSlot(ItemId itemId)
        {
            ValidateNonEmptyKnownItem(itemId);
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].ItemId == itemId)
                    return i;
            return -1;
        }

        public int CountOf(ItemId itemId)
        {
            ValidateNonEmptyKnownItem(itemId);

            int count = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                ItemStack stack = slots[i];
                if (!stack.IsEmpty && stack.ItemId == itemId)
                    count += stack.Count;
            }

            return count;
        }

        public int GetAvailableCapacity(ItemId itemId) => GetAvailableCapacity(new ItemStack(itemId, 1));

        public int GetAvailableCapacity(ItemStack incoming) => GetAvailableCapacity(incoming, -1);

        int GetAvailableCapacity(ItemStack incoming, int reserveEmptySlot)
        {
            ItemDefinition definition = ValidateNonEmptyKnownItem(incoming.ItemId);
            int capacity = 0;

            for (int i = 0; i < slots.Length; i++)
            {
                ItemStack stack = slots[i];
                if (stack.IsEmpty)
                {
                    if (i != reserveEmptySlot) capacity += definition.MaxStackSize;
                }
                else if (stack.CanStackWith(incoming) && stack.Count < definition.MaxStackSize)
                {
                    capacity += definition.MaxStackSize - stack.Count;
                }
            }

            return capacity;
        }

        // Reserve slots for the entire batch on a copy. Counting each item independently
        // would promise the same last empty slot to several different drops.
        public int CountOverflowStacks(System.Collections.Generic.IEnumerable<ItemStack> incoming)
        {
            Inventory trial = Copy();
            int overflow = 0;
            foreach (ItemStack stack in incoming)
                if (!trial.Add(stack).IsEmpty)
                    overflow++;
            return overflow;
        }

        public Inventory Copy(int? hotbarSlotCount = null)
        {
            var copy = new Inventory(registry, SlotCount, hotbarSlotCount ?? HotbarSlotCount);
            Array.Copy(slots, copy.slots, slots.Length);
            return copy;
        }

        public void Clear() => Array.Clear(slots, 0, slots.Length);

        /// <summary>Restore into the existing instance so HUD and equipment bindings stay valid.
        /// A save with fewer slots clears the tail. Reject occupied overflow before changing any slot.</summary>
        public void RestoreFrom(Inventory source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (ReferenceEquals(this, source))
                return;

            int count = Math.Min(source.SlotCount, SlotCount);
            for (int i = count; i < source.SlotCount; i++)
                if (!source.slots[i].IsEmpty)
                    throw new InvalidOperationException("The saved inventory contains an item outside the available slots.");
            for (int i = 0; i < count; i++)
                ValidateSlotStack(source.slots[i]);

            Array.Copy(source.slots, slots, count);
            Array.Clear(slots, count, SlotCount - count);
        }

        internal void CommitFrom(Inventory copy)
        {
            if (!ReferenceEquals(registry, copy.registry) || copy.SlotCount != SlotCount ||
                copy.HotbarSlotCount != HotbarSlotCount)
                throw new ArgumentException("Expected a matching inventory.", nameof(copy));
            Array.Copy(copy.slots, slots, slots.Length);
        }

        public bool TryReplaceSlots(ItemStack[] snapshot)
        {
            if (snapshot == null || snapshot.Length != slots.Length)
                return false;

            foreach (ItemStack stack in snapshot)
                if (!stack.IsEmpty && (!registry.TryGet(stack.ItemId, out ItemDefinition definition) ||
                    stack.Count > definition.MaxStackSize || stack.Durability < 0 ||
                    !ItemId.IsValidContentId(stack.ContentId.Value)))
                    return false;

            Array.Copy(snapshot, slots, slots.Length);
            return true;
        }

        void ValidateSlotIndex(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= slots.Length)
                throw new ArgumentOutOfRangeException(nameof(slotIndex), "Inventory slot index is out of range.");
        }

        void ValidateSlotStack(ItemStack stack)
        {
            if (stack.IsEmpty)
                return;

            ItemDefinition definition = registry.Get(stack.ItemId);
            if (stack.Count > definition.MaxStackSize)
                throw new InvalidOperationException($"Slot stack count {stack.Count} exceeds max stack size {definition.MaxStackSize} for {stack.ItemId}.");
        }

        ItemDefinition ValidateNonEmptyKnownItem(ItemId itemId)
        {
            if (itemId.IsNone)
                throw new ArgumentException("Empty item IDs are not valid inventory items.", nameof(itemId));

            return registry.Get(itemId);
        }

        static void ValidatePositiveCount(int count, string parameterName)
        {
            if (count <= 0)
                throw new ArgumentOutOfRangeException(parameterName, "Count must be positive.");
        }
    }
}
