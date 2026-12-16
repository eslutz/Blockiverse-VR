using System;

namespace Blockiverse.Survival
{
    // Survival-only encounter gear. Body selection refers to a real inventory slot,
    // so crafting, transfer, repair, death and recovery share normal stack ownership.
    public static class FieldGear
    {
        static readonly (string name, int tier, int life, ItemId material, ItemId striker, ItemId guard)[] Sets =
        {
            ("Reedwood", 1, 48, ItemId.WorkPlank, ItemId.ReedwoodStriker, ItemId.ReedwoodGuard),
            ("Bronze", 4, 160, ItemId.BronzeBar, ItemId.BronzeStriker, ItemId.BronzeGuard),
            ("Deepsteel", 6, 480, ItemId.DeepsteelBar, ItemId.DeepsteelStriker, ItemId.DeepsteelGuard)
        };

        internal static void Register(ItemRegistry registry)
        {
            foreach (var set in Sets)
            {
                registry.Register(new ItemDefinition(set.striker, set.name + " Striker", ItemKind.FieldGear,
                    1, toolTier: set.tier, maxDurability: set.life));
                registry.Register(new ItemDefinition(set.guard, set.name + " Guard", ItemKind.FieldGear,
                    1, toolTier: set.tier, maxDurability: set.life));
            }
        }

        internal static void RegisterRecipes(CraftingRecipeBook book, ItemRegistry registry)
        {
            foreach (var set in Sets)
            {
                var station = set.tier == 1 ? CraftingStation.BuildTable : CraftingStation.BellowsForge;
                book.Register(new CraftingRecipe(registry.CreateItemStack(set.striker), station,
                    new ItemStack(set.material, 2), new ItemStack(ItemId.FiberCord, 1)));
                book.Register(new CraftingRecipe(registry.CreateItemStack(set.guard), station,
                    new ItemStack(set.material, 4), new ItemStack(ItemId.FiberCord, 2)));
            }
        }

        public static int Power(ItemId id) => id == ItemId.ReedwoodStriker ? 6 :
            id == ItemId.BronzeStriker ? 10 : id == ItemId.DeepsteelStriker ? 15 : 0;

        public static int GuardPercent(ItemId id) => id == ItemId.ReedwoodGuard ? 10 :
            id == ItemId.BronzeGuard ? 20 : id == ItemId.DeepsteelGuard ? 30 : 0;

        public static float Absorb(Inventory inventory, int bodySlot, int damage)
        {
            if (inventory == null || bodySlot < 0 || bodySlot >= inventory.SlotCount) return damage;
            var stack = inventory.GetSlot(bodySlot);
            int percent = GuardPercent(stack.ItemId);
            if (percent == 0 || stack.Durability <= 0) return damage;
            Wear(inventory, bodySlot);
            return damage * (100 - percent) / 100f;
        }

        public static void Wear(Inventory inventory, int slot)
        {
            var stack = inventory.GetSlot(slot);
            if (stack.Durability <= 0 || (Power(stack.ItemId) == 0 && GuardPercent(stack.ItemId) == 0)) return;
            inventory.SetSlot(slot, stack.Durability == 1 ? ItemStack.Empty : stack.WithDurability(stack.Durability - 1));
        }
    }
}
