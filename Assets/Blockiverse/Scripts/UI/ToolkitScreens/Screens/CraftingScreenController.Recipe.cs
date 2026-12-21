using System;
using System.Text;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    public sealed partial class CraftingScreenController
    {
        void CraftRow(ItemId output)
        {
            if (CanCraft(output)) TryCraftByOutput(output);
        }

        void BindRow(VisualElement element, int index)
        {
            var recipe = rows[index];
            ((RecipeRow)element).Bind(recipe, Preview(recipe).FailureReason,
                Pin?.PinnedOutputId == recipe.Output.ItemId, AwaitingHost, inventory, itemRegistry, iconLibrary);
        }

        CraftingResult Preview(CraftingRecipe recipe) =>
            inventory == null
                ? CraftingResult.Failure(CraftingFailureReason.MissingIngredient)
                : CraftingService.Preview(inventory, recipe, EffectiveStationFor(recipe));

        public void TogglePin(ItemId output)
        {
            if (recipeBook == null || Pin == null || !recipeBook.TryGetByOutput(output, out var recipe)) return;
            RecipePinSource source = recipe.RequiredStation switch
            {
                CraftingStation.Campfire => RecipePinSource.Campfire,
                CraftingStation.PrepBoard => RecipePinSource.PrepBoard,
                CraftingStation.ClayKiln or CraftingStation.BellowsForge => RecipePinSource.SmeltingStation,
                _ => RecipePinSource.Crafting,
            };
            Pin.Toggle(output, source);
            Refresh();
            if (Pin.HasPin) ScrollToTop();
            PlayFeedback(Pin.HasPin ? BlockiverseAudioCue.UiPin : BlockiverseAudioCue.UiUnpin);
        }

        // ListView owns a small pool of these rows. The actions use the bound recipe,
        // independent of its position after the host changes the inventory or a station.
        sealed class RecipeRow : VisualElement
        {
            readonly VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            readonly Label title = new() { pickingMode = PickingMode.Ignore };
            readonly Label needs = new() { pickingMode = PickingMode.Ignore };
            readonly Button craft = new();
            readonly Button pin = new();
            readonly Label location = new() { pickingMode = PickingMode.Ignore };
            readonly StringBuilder text = new();
            ItemId output;

            public RecipeRow(Action<ItemId> make, Action<ItemId> toggle)
            {
                AddToClassList("recipe");
                var description = new VisualElement { pickingMode = PickingMode.Ignore };
                description.AddToClassList("recipe-description");
                icon.AddToClassList("recipe-icon");
                title.AddToClassList("hs-semibold");
                title.AddToClassList("recipe-title");
                needs.AddToClassList("hs-caption");
                location.AddToClassList("hs-caption");
                location.AddToClassList("recipe-at");
                craft.AddToClassList("hs-button");
                craft.AddToClassList("hs-button--primary");
                craft.AddToClassList("recipe-craft");
                pin.AddToClassList("hs-button");
                pin.AddToClassList("recipe-pin");
                description.Add(title);
                description.Add(needs);
                Add(icon);
                Add(description);
                Add(location);
                Add(craft);
                Add(pin);
                craft.clicked += () => make(output);
                pin.clicked += () => toggle(output);
            }

            public void Bind(CraftingRecipe recipe, CraftingFailureReason reason, bool pinned, bool waiting,
                Inventory inventory, ItemRegistry items, BlockiverseItemIconLibrary art)
            {
                output = recipe.Output.ItemId;
                name = "bv-recipe-" + output.Value;
                pin.name = "bv-pin-" + output.Value;
                craft.name = "bv-craft-" + output.Value;
                string display = items.Get(output).Name;
                title.text = pinned ? UiText.Get("ui.journal.pinned_item", ("name", display)) : display;
                JournalItemArt.Apply(icon, JournalItemArt.Resolve(art, output));
                EnableInClassList("recipe--pinned", pinned);
                bool elsewhere = reason is CraftingFailureReason.MissingStation or CraftingFailureReason.TimedRecipeRequiresStation;
                EnableInClassList("recipe--away", elsewhere);
                location.style.display = elsewhere ? DisplayStyle.Flex : DisplayStyle.None;
                location.text = elsewhere ? UiText.Format("ui.craft.at", BlockiverseLocalization.DisplayName(recipe.RequiredStation)) : string.Empty;
                craft.style.display = elsewhere ? DisplayStyle.None : DisplayStyle.Flex;
                craft.text = UiText.Get("ui.journal.craft_count", ("count", recipe.Output.Count));
                craft.SetEnabled(!waiting && reason == CraftingFailureReason.None);
                pin.text = UiText.Get(pinned ? "ui.journal.unpin" : "ui.journal.pin");
                pin.EnableInClassList("hs-button--selected", pinned);

                text.Clear();
                foreach (var part in recipe.AggregatedIngredients)
                {
                    if (text.Length != 0) text.Append("   ·   ");
                    text.Append(items.Get(part.ItemId).Name).Append(' ')
                        .Append(inventory.CountOf(part.ItemId)).Append('/').Append(part.Count);
                }
                if (reason == CraftingFailureReason.OutputBlocked)
                    text.Append("   ·   ").Append(UiText.Get("ui.journal.output_blocked"));
                needs.text = text.ToString();
            }
        }
    }
}
