using System;
using System.Text;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    // Pure serialization helpers for MultiplayerSurvivalSync's named-message protocol.
    // Keeping this out of the MonoBehaviour leaves the sync focused on authority/session logic.
    public static class SurvivalSyncWireCodec
    {
        public const int MaxNetworkItemIdChars = ItemId.MaxCanonicalLength;

        public static void WriteCommandResult(ref FastBufferWriter writer, SurvivalCommandResult result)
        {
            writer.WriteValueSafe(result.Accepted);
            writer.WriteValueSafe(result.PendingHostValidation);
            writer.WriteValueSafe(result.IsDuplicate);
            writer.WriteValueSafe((int)result.CommandKind);
            writer.WriteValueSafe((int)result.FailureReason);
            writer.WriteValueSafe(result.RequestId);
            WriteItemStack(ref writer, result.Item);
            writer.WriteValueSafe((int)result.HarvestFailureReason);
            writer.WriteValueSafe((int)result.CraftingFailureReason);
            writer.WriteValueSafe(BlockRegistry.Default.Get(result.AffectedBlock).CanonicalId);
        }

        public static SurvivalCommandResult ReadCommandResult(ref FastBufferReader reader)
        {
            return TryReadCommandResult(ref reader, out SurvivalCommandResult result) ? result : default;
        }

        public static bool TryReadCommandResult(ref FastBufferReader reader, out SurvivalCommandResult result)
        {
            result = default;
            if (!reader.TryBeginRead(sizeof(bool) * 3 + sizeof(int) * 3))
                return false;

            reader.ReadValueSafe(out bool accepted);
            reader.ReadValueSafe(out bool pendingHostValidation);
            reader.ReadValueSafe(out bool duplicate);
            reader.ReadValueSafe(out int commandKind);
            reader.ReadValueSafe(out int failureReason);
            reader.ReadValueSafe(out uint requestId);
            if (!TryReadItemStack(ref reader, out ItemStack item) || !reader.TryBeginRead(sizeof(int) * 2))
                return false;
            reader.ReadValueSafe(out int harvestFailureReason);
            reader.ReadValueSafe(out int craftingFailureReason);
            if (!TryReadBoundedNetworkString(ref reader, MaxNetworkItemIdChars, out string blockId) ||
                !BlockRegistry.Default.TryGetByCanonicalId(blockId, out BlockDefinition affectedBlock) ||
                !Enum.IsDefined(typeof(SurvivalCommandKind), commandKind) ||
                !Enum.IsDefined(typeof(SurvivalCommandFailureReason), failureReason) ||
                !Enum.IsDefined(typeof(BlockHarvestFailureReason), harvestFailureReason) ||
                !Enum.IsDefined(typeof(CraftingFailureReason), craftingFailureReason))
                return false;

            result = new SurvivalCommandResult(
                accepted,
                pendingHostValidation,
                duplicate,
                (SurvivalCommandKind)commandKind,
                (SurvivalCommandFailureReason)failureReason,
                requestId,
                item,
                (BlockHarvestFailureReason)harvestFailureReason,
                (CraftingFailureReason)craftingFailureReason,
                affectedBlock.Id);
            return true;
        }

        public static void WriteInventorySnapshot(ref FastBufferWriter writer, Inventory inventory)
        {
            writer.WriteValueSafe(inventory.SlotCount);
            writer.WriteValueSafe(inventory.HotbarSlotCount);

            for (int index = 0; index < inventory.SlotCount; index++)
                WriteItemStack(ref writer, inventory.GetSlot(index));
        }

        public static bool ApplyInventorySnapshot(Inventory inventory, ref FastBufferReader reader)
        {
            if (!reader.TryBeginRead(sizeof(int) * 2))
                return false;

            reader.ReadValueSafe(out int slotCount);
            reader.ReadValueSafe(out int hotbarSlotCount);

            if (inventory.SlotCount != slotCount || inventory.HotbarSlotCount != hotbarSlotCount)
            {
                // A malformed or version-mismatched snapshot must not crash the message pump;
                // drop it and keep the local mirror unchanged — the next accepted command's
                // snapshot resynchronizes the inventory.
                Debug.LogWarning(
                    $"Ignoring inventory snapshot with mismatched shape: got {slotCount}/{hotbarSlotCount} slots/hotbar, expected {inventory.SlotCount}/{inventory.HotbarSlotCount}.");
                return false;
            }

            return ApplySlots(inventory, ref reader);
        }

        public static bool TryReadContainer(ref FastBufferReader reader, ItemRegistry registry, out Inventory container)
        {
            container = null;
            if (!reader.TryBeginRead(2 * sizeof(int)))
                return false;
            reader.ReadValueSafe(out int size);
            reader.ReadValueSafe(out int hotbar);
            if (size < 1 || size > Inventory.MaxSlotCount || hotbar != 0)
                return false;
            var candidate = new Inventory(registry, size, 0);
            if (!ApplySlots(candidate, ref reader))
                return false;
            container = candidate;
            return true;
        }

        static bool ApplySlots(Inventory inventory, ref FastBufferReader reader)
        {
            int slotCount = inventory.SlotCount;
            // A late invalid slot must leave the entire prior mirror intact.
            var slots = new ItemStack[slotCount];
            for (int index = 0; index < slotCount; index++)
                if (!TryReadItemStack(ref reader, out slots[index]))
                    return false;

            return reader.Position == reader.Length && inventory.TryReplaceSlots(slots);
        }

        // Index, count, durability and two length-prefixed canonical IDs.
        public const int MaxSlotBytes = 5 * sizeof(int) + 2 * MaxNetworkItemIdChars * sizeof(char);

        public static void WriteExpectedSlot(ref FastBufferWriter writer, int index, ItemStack expected)
        {
            writer.WriteValueSafe(index);
            WriteItemStack(ref writer, expected);
        }

        public static bool TryReadExpectedSlot(ref FastBufferReader reader, out int index, out ItemStack expected)
        {
            index = -1;
            expected = ItemStack.Empty;
            if (!reader.TryBeginRead(sizeof(int)))
                return false;
            reader.ReadValueSafe(out index);
            return index >= 0 && TryReadItemStack(ref reader, out expected);
        }

        public static void WriteItemStack(ref FastBufferWriter writer, ItemStack stack)
        {
            writer.WriteValueSafe(stack.ItemId.Value);
            writer.WriteValueSafe(stack.Count);
            writer.WriteValueSafe(stack.Durability);
            writer.WriteValueSafe(stack.ContentId.Value);
        }

        public static ItemStack ReadItemStack(ref FastBufferReader reader)
        {
            return TryReadItemStack(ref reader, out ItemStack stack) ? stack : ItemStack.Empty;
        }

        public static bool TryReadItemStack(ref FastBufferReader reader, out ItemStack stack)
        {
            stack = ItemStack.Empty;
            if (!TryReadBoundedNetworkString(ref reader, MaxNetworkItemIdChars, out string itemId))
                return false;

            if (!reader.TryBeginRead(sizeof(int) * 2))
                return false;

            reader.ReadValueSafe(out int count);
            reader.ReadValueSafe(out int durability);
            if (!TryReadBoundedNetworkString(ref reader, MaxNetworkItemIdChars, out string contentId))
                return false;

            if (count == 0)
                return itemId.Length == 0 && durability == 0 && contentId.Length == 0;
            if (count < 0 || durability < 0 || string.IsNullOrWhiteSpace(itemId) ||
                !ItemId.IsValidContentId(contentId))
                return false;

            stack = new ItemStack(new ItemId(itemId), count,
                contentId.Length == 0 ? ItemId.None : new ItemId(contentId));
            if (durability > 0)
                stack = stack.WithDurability(durability);
            return LanternSupplies.Valid(stack);
        }

        public static void WriteBlockPosition(ref FastBufferWriter writer, BlockPosition position)
        {
            writer.WriteValueSafe(position.X);
            writer.WriteValueSafe(position.Y);
            writer.WriteValueSafe(position.Z);
        }

        public static BlockPosition ReadBlockPosition(ref FastBufferReader reader)
        {
            reader.ReadValueSafe(out int x);
            reader.ReadValueSafe(out int y);
            reader.ReadValueSafe(out int z);
            return new BlockPosition(x, y, z);
        }

        public static bool TryReadBoundedNetworkString(
            ref FastBufferReader reader,
            int maxChars,
            out string value)
        {
            value = string.Empty;

            if (maxChars < 0)
                throw new ArgumentOutOfRangeException(nameof(maxChars), "String bounds must be non-negative.");

            if (!reader.TryBeginRead(sizeof(int)))
                return false;

            reader.ReadValueSafe(out int length);
            if (length < 0 || length > maxChars || length > (reader.Length - reader.Position) / sizeof(char))
            {
                reader.Seek(reader.Length);
                return false;
            }

            int byteLength = length * sizeof(char);
            if (!reader.TryBeginRead(byteLength))
            {
                reader.Seek(reader.Length);
                return false;
            }

            if (byteLength == 0)
                return true;

            var bytes = new byte[byteLength];
            reader.ReadBytesSafe(ref bytes, byteLength);
            value = Encoding.Unicode.GetString(bytes);
            return true;
        }
    }
}
