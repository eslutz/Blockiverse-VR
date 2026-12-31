using Blockiverse.Voxel;

namespace Blockiverse.Survival
{
    public static class LanternSupplies
    {
        // Negative target slots identify the fixture seen by the player. The
        // server must never redirect a delayed refill to a replacement type.
        public const int PlacedLantern = -1;
        public const int PlacedFireplace = -2;

        public static int Charge(ItemId item) =>
            item == ItemId.WorkPlank ? LanternFuel.Wood :
            item == ItemId.Embercoal ? LanternFuel.Coal :
            item == ItemId.LanternOil ? LanternFuel.Oil : 0;

        public static int FireplaceCharge(ItemId item) =>
            item == ItemId.WorkPlank ? FireplaceFuel.Wood :
            item == ItemId.Embercoal ? FireplaceFuel.Coal : 0;

        // Inventory commands, transfers and world saves all carry the existing
        // per-stack integer. A lantern never spends that field as tool wear.
        public static bool Valid(ItemStack stack)
        {
            if (stack.ItemId == ItemId.Fireplace || stack.ItemId == ItemId.Chimney)
                return stack.Durability == 0 && stack.ContentId.IsNone;
            return stack.ItemId != ItemId.Lantern ||
                stack.Count == 1 && stack.ContentId.IsNone && LanternFuel.IsValid(stack.Durability) &&
                (stack.Durability & LightSources.Generated) == 0;
        }

        // A guest's last one-percent update can be behind the host while
        // burning. Never accept charge gain, changed identity or forged flags.
        public static bool WithinBurnUpdate(ItemStack actual, ItemStack expected) =>
            actual.ItemId == ItemId.Lantern && expected.ItemId == actual.ItemId &&
            Valid(actual) && Valid(expected) && (uint)(LanternFuel.PortableState(actual.Durability) -
                LanternFuel.PortableState(expected.Durability)) <= LanternFuel.Capacity / 100;

        public static bool TryRefuel(Inventory bag, int lampSlot, int fuelSlot, VoxelWorld world, BlockPosition cell)
        {
            if (bag == null || fuelSlot < 0 || fuelSlot >= bag.SlotCount ||
                lampSlot < PlacedFireplace || lampSlot >= bag.SlotCount || lampSlot == fuelSlot)
                return false;
            bool placed = lampSlot < 0;
            var target = lampSlot == PlacedFireplace ? BlockRegistry.Fireplace : BlockRegistry.Lantern;
            if (placed && (fuelSlot >= bag.HotbarSlotCount || world == null ||
                !world.Contains(cell) || world.GetBlock(cell) != target))
                return false;
            var lamp = placed ? ItemStack.Empty : bag.GetSlot(lampSlot);
            if (!placed && (lamp.ItemId != ItemId.Lantern || !Valid(lamp))) return false;
            var fuel = bag.GetSlot(fuelSlot);
            int state = placed ? world.GetBlockState(cell) : lamp.Durability;
            int next;
            bool accepted = target == BlockRegistry.Fireplace
                ? FireplaceFuel.TryAdd(state, FireplaceCharge(fuel.ItemId), out next)
                : LanternFuel.TryAdd(state, Charge(fuel.ItemId), out next);
            if (!accepted) return false;
            bag.SetSlot(fuelSlot, fuel.WithCount(fuel.Count - 1));
            if (placed) world.SetBlock(cell, target, true, next);
            else bag.SetSlot(lampSlot, lamp.WithDurability(next));
            return true;
        }
    }
}
