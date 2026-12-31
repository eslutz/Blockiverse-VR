using System;
using Blockiverse.Voxel;

namespace Blockiverse.Survival
{
    public enum InventoryMove { Refused, Move, Split, Merge, Swap }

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

        // Hand equipment references belt slots, never a second copy of an item.
        // Local mutation stamp. Host snapshots carry the authority's stamp separately.
        public ulong Revision { get; private set; }
        public bool HasHandSelection { get; private set; }
        public int LeftSlot { get; private set; } = -1;
        public int RightSlot { get; private set; } = -1;

        public void RestoreHands(int left, int right)
        {
            HasHandSelection = true;
            LeftSlot = left >= 0 && left < HotbarSlotCount ? left : -1;
            RightSlot = right >= 0 && right < HotbarSlotCount && right != LeftSlot ? right : -1;
        }

        public void Equip(bool left, int slot)
        {
            if (slot < -1 || slot >= HotbarSlotCount)
                throw new ArgumentOutOfRangeException(nameof(slot));
            if (left) RestoreHands(slot, RightSlot);
            else RestoreHands(LeftSlot == slot ? -1 : LeftSlot, slot);
        }

        void CopyHands(Inventory source)
        {
            RestoreHands(source.LeftSlot, source.RightSlot);
            HasHandSelection = HotbarSlotCount > 0 && source.HasHandSelection;
        }

        public int SlotCount => slots.Length;
        public int HotbarSlotCount { get; }

        public ItemStack GetSlot(int slotIndex)
        {
            ValidateSlotIndex(slotIndex);
            return slots[slotIndex];
        }

        // A burning lamp keeps the same identity. Invalidating every in-flight
        // slot operation at 20 Hz would make it impossible to put one away.
        // A refill is a real inventory transaction, and does advance Revision.
        public bool BurnLantern(int slot, int ticks, WorldDifficulty difficulty, int dayTicks, int daylight = 7)
        {
            if ((uint)slot >= HotbarSlotCount || slots[slot].ItemId != ItemId.Lantern) return false;
            int before = slots[slot].Durability;
            int next = LanternFuel.OperatingState(before, daylight);
            if (LanternFuel.Lit(next)) next = LanternFuel.Burn(next, ticks, difficulty, dayTicks);
            if (before == next) return false;
            slots[slot] = slots[slot].WithDurability(next);
            return LanternFuel.Lit(next) != LanternFuel.Lit(before) || LanternFuel.Percent(next) != LanternFuel.Percent(before);
        }

        public void SetSlot(int slotIndex, ItemStack stack)
        {
            ValidateSlotIndex(slotIndex);
            ValidateSlotStack(stack);
            Revision++;
            slots[slotIndex] = stack;
        }

        public void ClearSlot(int slotIndex)
        {
            ValidateSlotIndex(slotIndex);
            Revision++;
            slots[slotIndex] = ItemStack.Empty;
        }

        // The UI preview and the authority use the same all-or-nothing operation.
        // A partial stack may only be placed into an empty or compatible destination.
        public InventoryMove PreviewMove(int source, int destination, int count)
        {
            if ((uint)source >= slots.Length || (uint)destination >= slots.Length ||
                source == destination || count < 1 || slots[source].Count < count)
                return InventoryMove.Refused;
            var from = slots[source];
            var to = slots[destination];
            if (to.IsEmpty) return count == from.Count ? InventoryMove.Move : InventoryMove.Split;
            if (to.CanStackWith(from))
                return count <= registry.Get(from.ItemId).MaxStackSize - to.Count
                    ? InventoryMove.Merge : InventoryMove.Refused;
            return count == from.Count ? InventoryMove.Swap : InventoryMove.Refused;
        }

        public InventoryMove Move(int source, int destination, int count)
        {
            var action = PreviewMove(source, destination, count);
            if (action == InventoryMove.Refused) return action;
            if (action is InventoryMove.Move or InventoryMove.Swap)
            {
                SwapSlots(source, destination);
                return action;
            }

            var from = slots[source];
            slots[destination] = from.WithCount(slots[destination].Count + count);
            slots[source] = from.Count == count ? ItemStack.Empty : from.WithCount(from.Count - count);
            Revision++;
            if (slots[source].IsEmpty && HasHandSelection)
            {
                // A full merge follows the source unless the other hand
                // already holds the destination. Never duplicate a binding.
                RestoreHands(AfterMerge(LeftSlot, RightSlot), AfterMerge(RightSlot, LeftSlot));
                int AfterMerge(int slot, int other) => slot != source ? slot
                    : other == destination ? -1 : destination;
            }
            return action;
        }

        public void ReleaseEmptyHand(int slot)
        {
            if (HasHandSelection && GetSlot(slot).IsEmpty)
                RestoreHands(LeftSlot == slot ? -1 : LeftSlot, RightSlot == slot ? -1 : RightSlot);
        }

        public void SwapSlots(int firstSlotIndex, int secondSlotIndex)
        {
            ValidateSlotIndex(firstSlotIndex);
            ValidateSlotIndex(secondSlotIndex);

            if (firstSlotIndex == secondSlotIndex)
                return;

            Revision++;
            (slots[firstSlotIndex], slots[secondSlotIndex]) = (slots[secondSlotIndex], slots[firstSlotIndex]);
            if (HasHandSelection)
                RestoreHands(AfterSwap(LeftSlot), AfterSwap(RightSlot));
            int AfterSwap(int slot)
            {
                int next = slot == firstSlotIndex ? secondSlotIndex : slot == secondSlotIndex ? firstSlotIndex : slot;
                // An empty selected belt cell remains selected when filled from the backpack.
                return next >= HotbarSlotCount && slots[next].IsEmpty ? slot : next;
            }
        }

        public ItemStack Add(ItemStack stack) => Add(stack, -1, -1, out _);

        ItemStack Add(ItemStack stack, int reserveEmptySlot, int reserveOther, out int receivedSlot)
        {
            receivedSlot = -1;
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
                if (receivedSlot == -1 && i != reserveEmptySlot && i != reserveOther) receivedSlot = i;
                Revision++;
                slots[i] = existing.WithCount(existing.Count + moved);
                remaining -= moved;
            }

            for (int i = 0; i < slots.Length && remaining > 0; i++)
            {
                if (i == reserveEmptySlot || i == reserveOther || !slots[i].IsEmpty)
                    continue;

                int moved = Math.Min(definition.MaxStackSize, remaining);
                if (receivedSlot == -1) receivedSlot = i;
                Revision++;
                slots[i] = stack.WithCount(moved);
                remaining -= moved;
            }

            return remaining > 0 ? stack.WithCount(remaining) : ItemStack.Empty;
        }

        // Existing stacks may grow. A reserved empty hand must stay empty.
        public bool TryAddAll(ItemStack stack, int reserveEmptySlot = -1) =>
            TryAddAll(stack, out _, reserveEmptySlot, -1);

        // A deliberate grab should equip the actual receiving stack, even if the same item
        // already fills a different belt slot. Merging into a reserved stack leaves it in place.
        internal bool TryAddAll(ItemStack stack, out int receivedSlot, int reserveEmptySlot, int reserveOther,
            bool preferBelt = false)
        {
            receivedSlot = -1;
            if (stack.IsEmpty)
                return true;

            if (GetAvailableCapacity(stack, reserveEmptySlot, reserveOther) < stack.Count)
                return false;

            // An explicit empty-hand grab should reach a usable belt slot even
            // if a backpack stack (or the other hand) could absorb the item.
            if (preferBelt)
            {
                int empty = -1;
                int limit = registry.Get(stack.ItemId).MaxStackSize;
                for (int i = 0; i < HotbarSlotCount; i++)
                {
                    if (i == reserveEmptySlot || i == reserveOther) continue;
                    if (slots[i].IsEmpty && empty < 0) empty = i;
                    if (!slots[i].CanStackWith(stack) || slots[i].Count + stack.Count > limit) continue;
                    slots[i] = slots[i].WithCount(slots[i].Count + stack.Count);
                    receivedSlot = i;
                    Revision++;
                    return true;
                }
                if (empty >= 0 && stack.Count <= limit)
                {
                    slots[empty] = stack;
                    receivedSlot = empty;
                    Revision++;
                    return true;
                }
            }
            Add(stack, reserveEmptySlot, reserveOther, out receivedSlot);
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
            Revision++;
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
                Revision++;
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

        public int GetAvailableCapacity(ItemStack incoming) => GetAvailableCapacity(incoming, -1, -1);

        // Prefer leaving an empty hand bound to its selected belt cell. A ground
        // stack fits in one cell, so at most one such binding needs to be released.
        // This is only a preview. Change the hand after the transfer succeeds.
        public int PickupOverflowSlot(ItemStack incoming, int first, int second)
        {
            int empty = first >= 0 && slots[first].IsEmpty ? first
                : second >= 0 && slots[second].IsEmpty ? second : -1;
            return empty >= 0 && GetAvailableCapacity(incoming, first, second) < incoming.Count ? empty : -1;
        }

        int GetAvailableCapacity(ItemStack incoming, int reserveEmptySlot, int reserveOther)
        {
            ItemDefinition definition = ValidateNonEmptyKnownItem(incoming.ItemId);
            int capacity = 0;

            for (int i = 0; i < slots.Length; i++)
            {
                ItemStack stack = slots[i];
                if (stack.IsEmpty)
                {
                    if (i != reserveEmptySlot && i != reserveOther) capacity += definition.MaxStackSize;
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
            copy.CopyHands(this);
            return copy;
        }

        // Transferring every stack empties both grips without changing the player's
        // belt references. Leaving a world or session clears those references too.
        public void ClearContents()
        {
            Revision++;
            Array.Clear(slots, 0, slots.Length);
        }

        public void Clear()
        {
            ClearContents();
            LeftSlot = RightSlot = -1;
            HasHandSelection = false;
        }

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

            Revision++;
            Array.Copy(source.slots, slots, count);
            CopyHands(source);
            Array.Clear(slots, count, SlotCount - count);
        }

        internal void CommitFrom(Inventory copy)
        {
            if (!ReferenceEquals(registry, copy.registry) || copy.SlotCount != SlotCount ||
                copy.HotbarSlotCount != HotbarSlotCount)
                throw new ArgumentException("Expected a matching inventory.", nameof(copy));
            Revision++;
            Array.Copy(copy.slots, slots, slots.Length);
            CopyHands(copy);
        }

        public bool TryReplaceSlots(ItemStack[] snapshot)
        {
            if (snapshot == null || snapshot.Length != slots.Length)
                return false;

            foreach (ItemStack stack in snapshot)
                if (!stack.IsEmpty && (!registry.TryGet(stack.ItemId, out ItemDefinition definition) ||
                    stack.Count > definition.MaxStackSize || stack.Durability < 0 || !LanternSupplies.Valid(stack) ||
                    !ItemId.IsValidContentId(stack.ContentId.Value)))
                    return false;

            Revision++;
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
