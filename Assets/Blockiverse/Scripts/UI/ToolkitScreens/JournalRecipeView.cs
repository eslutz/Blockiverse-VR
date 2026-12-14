using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // The crafting detail and the one passive pin use the same rows. Grow the
    // small pool only when a recipe has more ingredients than we have shown.
    sealed class JournalRecipeView
    {
        sealed class IngredientRow
        {
            public readonly VisualElement Root = new() { pickingMode = PickingMode.Ignore };
            readonly VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            readonly Label name = new() { pickingMode = PickingMode.Ignore };
            readonly Label count = new() { pickingMode = PickingMode.Ignore };
            readonly JournalSymbol marker = new();

            public IngredientRow(int index)
            {
                Root.name = $"bv-ingredient-{index}";
                Root.AddToClassList("jr-ingredient");
                icon.AddToClassList("jr-ingredient-art");
                name.AddToClassList("jr-item");
                count.AddToClassList("jr-count");
                marker.AddToClassList("jr-marker");
                Root.Add(icon);
                Root.Add(name);
                Root.Add(count);
                Root.Add(marker);
            }

            public void Show(RecipePinRequirement line, ItemRegistry registry, BlockiverseItemIconLibrary library)
            {
                Root.style.display = DisplayStyle.Flex;
                SetIcon(icon, line.ItemId, library);
                name.text = registry.Get(line.ItemId).Name;
                count.text = UiText.Get("ui.journal.have_need", ("have", line.Have), ("need", line.Needed));
                Root.EnableInClassList("jr-ingredient--missing", !line.IsSatisfied);
                marker.Symbol = line.IsSatisfied ? JournalSymbol.Mark.Check : JournalSymbol.Mark.Missing;
            }
        }

        readonly List<IngredientRow> rows = new();
        readonly List<RecipePinRequirement> needs = new();
        readonly VisualElement art;
        readonly Label title;
        readonly Label quantity;
        readonly Label station;
        readonly VisualElement list;

        public JournalRecipeView(VisualElement root)
        {
            art = root.Q("bv-output-art");
            title = root.Q<Label>("bv-output-title");
            quantity = root.Q<Label>("bv-output-count");
            station = root.Q<Label>("bv-requires-station");
            list = root.Q("bv-materials");
        }

        public bool Bound => art != null && title != null && quantity != null && station != null && list != null;

        public void Display(CraftingRecipe recipe, Inventory inventory, ItemRegistry registry, BlockiverseItemIconLibrary library)
        {
            if (recipe == null || !Bound)
                return;
            title.text = registry.Get(recipe.Output.ItemId).Name;
            quantity.text = UiText.Format("ui.common.stack_count", recipe.Output.Count);
            SetIcon(art, recipe.Output.ItemId, library);

            bool requiresStation = recipe.RequiredStation != CraftingStation.None;
            station.style.display = requiresStation ? DisplayStyle.Flex : DisplayStyle.None;
            station.text = requiresStation
                ? UiText.Get("ui.journal.station", ("station", BlockiverseLocalization.DisplayName(recipe.RequiredStation)))
                : string.Empty;

            RecipePinState.GetRequirements(recipe, inventory, needs);
            while (rows.Count < needs.Count)
            {
                var row = new IngredientRow(rows.Count);
                rows.Add(row);
                list.Add(row.Root);
            }
            for (int i = 0; i < rows.Count; i++)
            {
                if (i < needs.Count)
                    rows[i].Show(needs[i], registry, library);
                else
                    rows[i].Root.style.display = DisplayStyle.None;
            }
        }

        static void SetIcon(VisualElement target, ItemId id, BlockiverseItemIconLibrary library)
        {
            JournalItemArt.Apply(target, JournalItemArt.Resolve(library, id));
        }
    }
}
