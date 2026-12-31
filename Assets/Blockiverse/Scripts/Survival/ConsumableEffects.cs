namespace Blockiverse.Survival
{
    // Maps consumable items to their vitals effects (voxel_survival_ruleset §13: field_bandage
    // heals, clean_water_flask restores thirst and stamina). Lives in Survival next to the item
    // data so the effect table isn't buried in a runtime MonoBehaviour; amounts are tunable
    // balance constants (canon fixes the items, not the numbers).
    public static class ConsumableEffects
    {
        public const int CleanWaterThirstRestore = 40;
        public const int CleanWaterStaminaRestore = 20;
        // Crop foods (§13): berries are a light snack with some juice; grain is the staple meal.
        public const int BerryClusterHungerRestore = 12;
        public const int BerryClusterThirstRestore = 4;
        public const int GrainBundleHungerRestore = 25;
        public const int BerryMashHungerRestore = 20;
        public const int BerryMashThirstRestore = 8;
        public const int FlatbreadHungerRestore = 40;
        public const int CookedMorselHungerRestore = 35;
        public const int TrailRationHungerRestore = 55;
        public const int TrailRationStaminaRestore = 10;

        // Preview and apply share the same restore values. A drink or a prepared
        // meal can still help when just one of its affected meters is depleted.
        public static bool ReturnsFlask(ItemId item) => item == ItemId.CleanWaterFlask ||
            item == ItemId.SpringStew || item == ItemId.BerryCordial;

        public static bool IsFood(ItemId item) => !item.IsNone && Restores(item).hunger > 0;

        static (int hunger, int thirst, int stamina) Restores(ItemId item)
        {
            if (item == ItemId.CleanWaterFlask) return (0, CleanWaterThirstRestore, CleanWaterStaminaRestore);
            if (item == ItemId.BerryCluster) return (BerryClusterHungerRestore, BerryClusterThirstRestore, 0);
            if (item == ItemId.GrainBundle) return (GrainBundleHungerRestore, 0, 0);
            if (item == ItemId.BerryMash) return (BerryMashHungerRestore, BerryMashThirstRestore, 0);
            if (item == ItemId.Flatbread) return (FlatbreadHungerRestore, 0, 0);
            if (item == ItemId.CookedMorsel) return (CookedMorselHungerRestore, 0, 0);
            if (item == ItemId.TrailRation) return (TrailRationHungerRestore, 0, TrailRationStaminaRestore);
            if (item == ItemId.SpringStew) return (45, 25, 5);
            if (item == ItemId.BerryCordial) return (5, 38, 15);
            if (item == ItemId.BrushbeanPorridge) return (42, 5, 0);
            if (item == ItemId.RoastedCopperroot || item == ItemId.RoastedTurnip) return (25, 0, 0);
            if (item == ItemId.CookedCap || item == ItemId.CookedPebblewort) return (18, 0, 0);
            if (item == ItemId.RoastedSquash) return (19, 3, 0);
            if (item == ItemId.DriedKelp || item == ItemId.DriedSaltButtons) return (10, 0, 4);
            return default;
        }

        public static bool WouldBenefit(ItemId itemId, PlayerVitals health, SurvivalVitals vitals, bool hungerAndThirstEnabled = true)
        {
            if (health.IsDead)
                return false;
            if (itemId == ItemId.FieldBandage)
                return health.CurrentHealth < health.MaxHealth;

            var effect = Restores(itemId);
            if (!hungerAndThirstEnabled && (effect.hunger > 0 || effect.thirst > 0)) return true;
            return (effect.hunger > 0 && vitals.Hunger < vitals.Max) ||
                   (effect.thirst > 0 && vitals.Thirst < vitals.Max) ||
                   (effect.stamina > 0 && vitals.Stamina < vitals.Max);
        }

        // Applies the consumable's effect; returns false when the item has no known effect.
        public static bool TryApply(ItemId itemId, PlayerVitals vitals, SurvivalVitals survivalVitals)
        {
            if (itemId == ItemId.FieldBandage)
            {
                RecoveryWrap.ApplyTo(vitals);
                return true;
            }

            var effect = Restores(itemId);
            if (effect.hunger > 0) survivalVitals.Eat(effect.hunger);
            if (effect.thirst > 0) survivalVitals.Drink(effect.thirst);
            if (effect.stamina > 0) survivalVitals.RecoverStamina(effect.stamina);
            return effect != default;
        }
    }
}
