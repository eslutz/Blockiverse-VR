using Blockiverse.Voxel;

namespace Blockiverse.Survival
{
    public static class LanternSupplies
    {
        public static int Charge(ItemId item) =>
            item == ItemId.WorkPlank ? LanternFuel.Wood :
            item == ItemId.Embercoal ? LanternFuel.Coal :
            item == ItemId.LanternOil ? LanternFuel.Oil : 0;

        // Inventory commands, transfers and world saves all carry the existing
        // per-stack integer. A lantern never spends that field as tool wear.
        public static bool Valid(ItemStack stack) => stack.ItemId != ItemId.Lantern ||
            stack.Count == 1 && stack.ContentId.IsNone && LanternFuel.IsValid(stack.Durability) &&
            (stack.Durability & LightSources.Generated) == 0;

        // A guest's last one-percent update can be behind the host while
        // burning. Never accept charge gain, changed identity or forged flags.
        public static bool WithinBurnUpdate(ItemStack actual, ItemStack expected) =>
            actual.ItemId == ItemId.Lantern && expected.ItemId == actual.ItemId &&
            Valid(actual) && Valid(expected) && actual.Durability >= expected.Durability &&
            actual.Durability - expected.Durability <= LanternFuel.Capacity / 100;

        public static bool TryRefuel(Inventory bag, int lampSlot, int fuelSlot, VoxelWorld world, BlockPosition cell)
        {
            if (bag == null || fuelSlot < 0 || fuelSlot >= bag.SlotCount ||
                lampSlot < -1 || lampSlot >= bag.SlotCount || lampSlot == fuelSlot)
                return false;
            bool placed = lampSlot == -1;
            if (placed && (fuelSlot >= bag.HotbarSlotCount || world == null ||
                !world.Contains(cell) || world.GetBlock(cell) != BlockRegistry.Lantern))
                return false;
            var lamp = placed ? ItemStack.Empty : bag.GetSlot(lampSlot);
            if (!placed && (lamp.ItemId != ItemId.Lantern || !Valid(lamp))) return false;
            var fuel = bag.GetSlot(fuelSlot);
            int state = placed ? world.GetBlockState(cell) : lamp.Durability;
            if (!LanternFuel.TryAdd(state, Charge(fuel.ItemId), out int next)) return false;
            bag.SetSlot(fuelSlot, fuel.WithCount(fuel.Count - 1));
            if (placed) world.SetBlock(cell, BlockRegistry.Lantern, true, next);
            else bag.SetSlot(lampSlot, lamp.WithDurability(next));
            return true;
        }
    }
}
