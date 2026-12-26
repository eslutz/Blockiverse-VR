using System;

namespace Blockiverse.Survival
{
    public enum CraftingFailureReason
    {
        None,
        MissingStation,
        MissingIngredient,
        OutputBlocked,
        // Timed (kiln/forge) recipes run on the fueled SmeltingStationModel, never as an
        // instant craft — rejecting here closes the fuel/time bypass for every caller.
        TimedRecipeRequiresStation,
        // A command can be refused before the recipe is evaluated. The
        // command result retains the specific authority or transport reason.
        CommandRejected
    }

    public readonly struct CraftingResult
    {
        CraftingResult(bool succeeded, CraftingFailureReason failureReason, ItemId failedItemId)
        {
            Succeeded = succeeded;
            FailureReason = failureReason;
            FailedItemId = failedItemId;
        }

        public bool Succeeded { get; }
        public CraftingFailureReason FailureReason { get; }
        public ItemId FailedItemId { get; }

        public static CraftingResult Success()
        {
            return new CraftingResult(true, CraftingFailureReason.None, ItemId.None);
        }

        public static CraftingResult Failure(CraftingFailureReason reason, ItemId failedItemId = default)
        {
            if (reason == CraftingFailureReason.None)
                throw new ArgumentException("Failure results must include a concrete reason.", nameof(reason));

            return new CraftingResult(false, reason, failedItemId);
        }
    }

    // A read-only view of one evaluation. Never grants authority to consume items.
    public readonly struct RecipeReadiness
    {
        public readonly CraftingRecipe Recipe;
        public readonly CraftingResult Instant;
        public readonly bool StationAvailable, Processing, OutputReady, OutputBlocked, CanStart;
        public readonly int FuelUnits, MissingFuel;
        public readonly bool StationBusy;
        public readonly ItemId Fuel;
        readonly Inventory inventory;
        readonly SmeltingStationModel station;

        public RecipeReadiness(CraftingRecipe recipe, Inventory inventory, CraftingStation nearby,
            SmeltingStationModel station = null)
        {
            Recipe = recipe;
            this.inventory = inventory;
            StationAvailable = recipe.RequiredStation == CraftingStation.None || nearby == recipe.RequiredStation;
            this.station = station = StationAvailable && station?.StationType == nearby ? station : null;
            Instant = inventory == null ? CraftingResult.Failure(CraftingFailureReason.MissingIngredient) :
                CraftingService.Preview(inventory, recipe, nearby);
            Processing = station?.ActiveRecipe?.Output.ItemId == recipe.Output.ItemId;
            OutputReady = station?.Output.ItemId == recipe.Output.ItemId;
            Fuel = station == null || station.Fuel.IsEmpty ? ItemId.Embercoal : station.Fuel.ItemId;
            FuelUnits = Processing ? 0 : SmeltingModel.FuelUnitsRequired(recipe.TimeTicks, Fuel, recipe.RequiredStation);
            MissingFuel = Math.Max(0, FuelUnits - (station?.Fuel.Count ?? 0));
            StationBusy = station?.IsActive == true && !Processing;
            OutputBlocked = Instant.FailureReason == CraftingFailureReason.OutputBlocked ||
                station != null && !station.CanReceiveOutput(recipe.Output);
            CanStart = station?.CanStart(recipe) == true;
        }

        public int Missing(ItemStack requirement) => Math.Max(0, requirement.Count -
            (inventory?.CountOf(requirement.ItemId) ?? 0) - (station?.CountInInputs(requirement.ItemId) ?? 0));
    }

    public static class CraftingService
    {
        public static CraftingResult TryCraft(Inventory inventory, CraftingRecipe recipe, CraftingStation availableStation) =>
            Evaluate(inventory, recipe, availableStation, commit: true);

        public static CraftingResult Preview(Inventory inventory, CraftingRecipe recipe, CraftingStation availableStation) =>
            Evaluate(inventory, recipe, availableStation, commit: false);

        static CraftingResult Evaluate(Inventory inventory, CraftingRecipe recipe, CraftingStation availableStation, bool commit)
        {
            if (inventory == null)
                throw new ArgumentNullException(nameof(inventory));

            if (recipe == null)
                throw new ArgumentNullException(nameof(recipe));

            // Timed recipes consume fuel and progress over ticks at their station model; crafting
            // them instantly here would bypass both (§8.2/§9.3/§9.4).
            if (recipe.TimeTicks > 0)
                return CraftingResult.Failure(CraftingFailureReason.TimedRecipeRequiresStation, recipe.Output.ItemId);

            if (recipe.RequiredStation != CraftingStation.None && recipe.RequiredStation != availableStation)
                return CraftingResult.Failure(CraftingFailureReason.MissingStation);

            // Count combined requirements once. Reserve output and byproduct space
            // after removing inputs, without exposing intermediate inventory changes.
            var ingredients = recipe.AggregatedIngredients;
            for (int i = 0; i < ingredients.Count; i++)
            {
                ItemStack ingredient = ingredients[i];
                if (inventory.CountOf(ingredient.ItemId) < ingredient.Count)
                    return CraftingResult.Failure(CraftingFailureReason.MissingIngredient, ingredient.ItemId);
            }

            // Consuming inputs can only increase capacity for a single output. Most readiness
            // checks can therefore finish without allocating a copy. A full bag may still
            // gain a slot, and byproducts compete for space, so simulate those as for a commit.
            if (!commit && recipe.Byproducts.Count == 0 &&
                inventory.GetAvailableCapacity(recipe.Output) >= recipe.Output.Count)
                return CraftingResult.Success();

            Inventory trial = inventory.Copy();
            for (int i = 0; i < ingredients.Count; i++)
            {
                ItemStack ingredient = ingredients[i];
                if (!trial.Remove(ingredient.ItemId, ingredient.Count))
                    return CraftingResult.Failure(CraftingFailureReason.MissingIngredient, ingredient.ItemId);
            }

            if (!trial.TryAddAll(recipe.Output))
                return CraftingResult.Failure(CraftingFailureReason.OutputBlocked, recipe.Output.ItemId);

            foreach (ItemStack byproduct in recipe.Byproducts)
            {
                if (!trial.TryAddAll(byproduct))
                    return CraftingResult.Failure(CraftingFailureReason.OutputBlocked, byproduct.ItemId);
            }

            if (commit)
                inventory.CommitFrom(trial);
            return CraftingResult.Success();
        }
    }
}
