using Blockiverse.Survival;

namespace Blockiverse.Networking
{
    // Sequence numbers are scoped to one peer and session. Zero is reserved for
    // local execution. A delayed packet may fill a gap once, never replay an
    // evicted request after a long session. Signed subtraction handles wrap.
    public sealed class ProcessedRequestWindow
    {
        const int Size = 1024;
        readonly uint[] seen = new uint[Size];
        uint newest;

        public bool Add(uint requestId)
        {
            if (requestId == 0)
                return false;
            int distance = unchecked((int)(requestId - newest));
            if (newest != 0 && distance <= -Size)
                return false;
            if (newest == 0 || distance > 0)
                newest = requestId;
            int index = (int)(requestId % Size);
            if (seen[index] == requestId)
                return false;
            seen[index] = requestId;
            return true;
        }
    }

    public static class InventoryTransfer
    {
        // Compare the full stack, including wear and contents. TryAddAll guarantees
        // an unchanged destination on failure, so the source can be cleared last.
        public static SurvivalCommandFailureReason Move(ItemRegistry items, Inventory player, Inventory crate,
            bool deposit, int slot, ItemStack expected, bool allowHeldBurn = false)
        {
            Inventory source = deposit ? player : crate;
            Inventory destination = deposit ? crate : player;
            if (source == destination || slot < 0 || slot >= source.SlotCount || expected.IsEmpty ||
                !items.TryGet(expected.ItemId, out _))
                return SurvivalCommandFailureReason.InvalidTransfer;
            ItemStack actual = source.GetSlot(slot);
            // Only the host, after checking the guest's equipment revision,
            // can opt in to burn drift on a deposit. Always transfer actual.
            if (!actual.Equals(expected) && !(deposit && allowHeldBurn && LanternSupplies.WithinBurnUpdate(actual, expected)))
                return deposit ? SurvivalCommandFailureReason.InvalidTransfer : SurvivalCommandFailureReason.SharedCrateEmpty;
            if (!destination.TryAddAll(actual))
                return SurvivalCommandFailureReason.InventoryFull;
            source.SetSlot(slot, ItemStack.Empty);
            return SurvivalCommandFailureReason.None;
        }
    }
}
