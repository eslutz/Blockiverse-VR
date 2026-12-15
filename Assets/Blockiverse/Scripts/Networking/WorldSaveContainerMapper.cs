using System;
using System.Collections.Generic;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;

namespace Blockiverse.Networking
{
    public static class WorldSaveContainerMapper
    {
        public static IReadOnlyList<SavedContainer> BuildSavedContainers(ContainerInventoryStore store)
        {
            if (store == null || store.Count == 0)
                return null;

            var result = new List<SavedContainer>(store.Count);
            foreach (BlockPosition position in store.Positions)
            {
                if (!store.TryGet(position, out Inventory inventory) || inventory == null)
                    continue;

                // v1 already supports empty slots. Preserve interior gaps, and keep
                // all slots of larger death caches so their capacity survives a save.
                int size = inventory.SlotCount;
                if (size <= ContainerInventoryStore.DefaultContainerSlotCount)
                    while (size > 0 && inventory.GetSlot(size - 1).IsEmpty)
                        size--;
                var slots = new SavedContainerSlot[size];
                for (int index = 0; index < slots.Length; index++)
                    slots[index] = WorldSaveStateMapper.ToSavedSlot(inventory.GetSlot(index));

                result.Add(new SavedContainer
                {
                    X = position.X,
                    Y = position.Y,
                    Z = position.Z,
                    Slots = slots
                });
            }

            return result.Count > 0 ? result : null;
        }

        public static IReadOnlyList<(BlockPosition Position, IEnumerable<ItemStack> Items)> BuildRestoredContainers(
            SavedContainer[] saved,
            Action<SavedContainer, SavedContainerSlot> invalidSlot = null)
        {
            if (saved == null || saved.Length == 0)
                return null;

            var restored = new List<(BlockPosition, IEnumerable<ItemStack>)>(saved.Length);
            foreach (SavedContainer container in saved)
            {
                if (container == null)
                    continue;
                SavedContainerSlot[] slots = container.Slots ?? Array.Empty<SavedContainerSlot>();
                var items = new List<ItemStack>(slots.Length);
                foreach (SavedContainerSlot slot in slots)
                {
                    ItemStack stack = WorldSaveStateMapper.FromSavedSlot(slot);
                    if (stack.IsEmpty)
                    {
                        if (slot != null && string.IsNullOrEmpty(slot.CanonicalId) && slot.Count == 0 &&
                            slot.Durability == 0 && string.IsNullOrEmpty(slot.ContentId))
                            items.Add(ItemStack.Empty);
                        else
                            invalidSlot?.Invoke(container, slot);
                        continue;
                    }

                    items.Add(stack);
                }

                restored.Add((new BlockPosition(container.X, container.Y, container.Z), items));
            }

            return restored;
        }
    }
}