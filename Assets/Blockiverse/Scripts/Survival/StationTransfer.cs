using System;
using System.Collections.Generic;

namespace Blockiverse.Survival
{
    [Flags]
    public enum StationWell { None = 0, Input = 1, Fuel = 2, Either = Input | Fuel }

    // Only timed recipes go into the wells. The same item may be an ingredient
    // at one station, a fuel at both, and merely a carried item elsewhere.
    public static class StationTransfer
    {
        static readonly HashSet<(CraftingStation, ItemId)> Ingredients = BuildIngredients();

        static HashSet<(CraftingStation, ItemId)> BuildIngredients()
        {
            var table = new HashSet<(CraftingStation, ItemId)>();
            foreach (var recipe in CraftingRecipeBook.Default.All)
            {
                if (recipe.TimeTicks <= 0) continue;
                foreach (var stack in recipe.AggregatedIngredients)
                    table.Add((recipe.RequiredStation, stack.ItemId));
            }
            return table;
        }

        public static StationWell Destinations(CraftingStation station, ItemId item)
        {
            if (!SmeltingStationModel.IsTimedStation(station) || item.IsNone) return StationWell.None;
            StationWell wells = SmeltingModel.IsFuel(item) ? StationWell.Fuel : StationWell.None;
            if (Ingredients.Contains((station, item))) wells |= StationWell.Input;
            return wells;
        }
    }
}
