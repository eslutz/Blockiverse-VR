using System;
using System.Collections.Generic;

namespace Blockiverse.Survival
{
    public readonly struct RecipePinRequirement
    {
        public RecipePinRequirement(ItemId itemId, int have, int needed)
        {
            ItemId = itemId;
            Have = have;
            Needed = needed;
        }

        public readonly ItemId ItemId;
        public readonly int Have;
        public readonly int Needed;

        public bool IsSatisfied => Have >= Needed;
    }

    // Canonical outputs are unique in CraftingRecipeBook. Preserve the player's
    // insertion order for every surface and keep demand independent of order.
    public sealed class RecipePinState
    {
        readonly CraftingRecipeBook recipeBook;
        readonly List<ItemId> outputs = new();
        readonly HashSet<ItemId> membership = new();
        readonly Dictionary<ItemId, int> demand = new();
        readonly Dictionary<(SmeltingStationModel Station, ItemId Item), int> stationDemand = new();

        public RecipePinState(CraftingRecipeBook book)
        {
            recipeBook = book ?? throw new ArgumentNullException(nameof(book));
            Outputs = outputs.AsReadOnly();
        }

        public event Action PinnedRecipeChanged;
        public IReadOnlyList<ItemId> Outputs { get; }
        public bool HasPin => outputs.Count > 0;
        public bool Contains(ItemId output) => membership.Contains(output);

        public bool Pin(ItemId output)
        {
            if (output.IsNone || !recipeBook.TryGetByOutput(output, out _) || !membership.Add(output)) return false;
            outputs.Add(output);
            PinnedRecipeChanged?.Invoke();
            return true;
        }

        public bool Unpin(ItemId output)
        {
            if (!membership.Remove(output)) return false;
            outputs.Remove(output);
            PinnedRecipeChanged?.Invoke();
            return true;
        }

        public bool TryToggleRecipe(ItemId output) => Contains(output) ? Unpin(output) : Pin(output);

        public void Clear()
        {
            if (!HasPin) return;
            outputs.Clear();
            membership.Clear();
            PinnedRecipeChanged?.Invoke();
        }

        public string Capture() => string.Join(",", outputs);

        public void Restore(string saved)
        {
            outputs.Clear();
            membership.Clear();
            if (!string.IsNullOrEmpty(saved) && saved.Length <= recipeBook.All.Count * (ItemId.MaxCanonicalLength + 1))
            {
                foreach (string token in saved.Split(','))
                {
                    if (string.IsNullOrWhiteSpace(token) || !ItemId.IsValidContentId(token)) continue;
                    var id = new ItemId(token);
                    if (recipeBook.TryGetByOutput(id, out _) && membership.Add(id)) outputs.Add(id);
                }
            }
            PinnedRecipeChanged?.Invoke();
        }

        // Sum one batch per pinned recipe. A shared pile is counted once,
        // and the station required for crafting is never consumed.
        public int GetRequirements(Inventory inventory, List<RecipePinRequirement> into,
            IReadOnlyList<(CraftingStation Nearby, SmeltingStationModel Model, int Version)> contexts = null)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Clear();
            if (inventory == null) return 0;
            demand.Clear();
            stationDemand.Clear();
            for (int index = 0; index < outputs.Count; ++index)
            {
                var recipe = recipeBook.GetByOutput(outputs[index]);
                var costs = recipe.AggregatedIngredients;
                var station = contexts != null && index < contexts.Count &&
                    contexts[index].Nearby == recipe.RequiredStation ? contexts[index].Model : null;
                for (int i = 0; i < costs.Count; i++)
                {
                    var cost = costs[i];
                    demand.TryGetValue(cost.ItemId, out int total);
                    demand[cost.ItemId] = checked(total + cost.Count);
                    if (station == null || station.StationType != recipe.RequiredStation) continue;
                    var key = (station, cost.ItemId);
                    stationDemand.TryGetValue(key, out int requested);
                    stationDemand[key] = checked(requested + cost.Count);
                }
            }
            foreach (var entry in demand)
            {
                int have = inventory.CountOf(entry.Key);
                // Inputs already loaded in a nearby station can cover only the
                // recipes using that station, and cannot count twice.
                foreach (var batch in stationDemand)
                    if (batch.Key.Item == entry.Key)
                        have += Math.Min(batch.Value, batch.Key.Station.CountInInputs(entry.Key));
                into.Add(new RecipePinRequirement(entry.Key, have, entry.Value));
            }
            stationDemand.Clear();
            return into.Count;
        }

        public static int GetRequirements(CraftingRecipe recipe, Inventory inventory, List<RecipePinRequirement> into)
        {
            if (into == null)
                throw new ArgumentNullException(nameof(into));
            into.Clear();
            if (recipe == null || inventory == null)
                return 0;

            IReadOnlyList<ItemStack> ingredients = recipe.AggregatedIngredients;
            for (int i = 0; i < ingredients.Count; i++)
            {
                ItemStack ingredient = ingredients[i];
                into.Add(new RecipePinRequirement(
                    ingredient.ItemId,
                    inventory.CountOf(ingredient.ItemId),
                    ingredient.Count));
            }

            return into.Count;
        }
    }
}
