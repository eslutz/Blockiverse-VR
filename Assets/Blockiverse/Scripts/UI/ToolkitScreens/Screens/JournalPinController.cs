using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.GameplayHudScreen, "Assets/Blockiverse/UI/Documents/JournalPin.uxml",
        364, 420, UiToolkitPlacementProfile.Hud, HudLocalX = 0.406f, HudLocalY = 0.158f,
        HudPitchDegrees = 0f, NonInteractive = true)]
    public sealed class JournalPinController : UiToolkitScreenController
    {
        MultiplayerSurvivalSync sync;
        BlockiverseItemIconLibrary library;
        JournalRecipeView view;
        VisualElement paper;

        public override string ScreenId => MenuActions.GameplayHudScreen;

        public void Bind(MultiplayerSurvivalSync target, BlockiverseItemIconLibrary icons = null)
        {
            Unsubscribe();
            sync = target;
            library = icons;
            if (sync != null)
            {
                sync.RecipePin.PinnedRecipeChanged += Refresh;
                sync.LocalInventoryChanged += Refresh;
            }
            Refresh();
        }

        protected override bool OnAttach(VisualElement root)
        {
            bool found = true;
            paper = Require<VisualElement>(root, "bv-pin", ref found);
            view = new JournalRecipeView(root);
            if (found && IsVisible)
                OnShown();
            else if (found)
                Refresh();
            return found && view.Bound;
        }

        protected override void OnRegisterCallbacks()
        {
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnLocale;
        }

        protected override void OnUnregisterCallbacks()
        {
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnLocale;
        }

        protected override void OnShown()
        {
            Bind(FindNetworkComponent<MultiplayerSurvivalSync>(),
                FindRigComponent<BlockiverseItemIconLibrary>());
        }

        protected override void OnHidden() => Unsubscribe();

        void OnLocale(Locale _) => Refresh();

        protected override void OnDetach()
        {
            Unsubscribe();
            paper = null;
            view = null;
        }

        void Unsubscribe()
        {
            if (sync != null)
            {
                sync.RecipePin.PinnedRecipeChanged -= Refresh;
                sync.LocalInventoryChanged -= Refresh;
            }
            sync = null;
            library = null;
        }

        void Refresh()
        {
            if (paper == null)
                return;
            if (sync == null || sync.CurrentMode != PlayerModeState.Survival ||
                !sync.RecipePin.HasPin || !CraftingRecipeBook.Default.TryGetByOutput(sync.RecipePin.PinnedOutputId, out CraftingRecipe recipe))
            {
                paper.style.display = DisplayStyle.None;
                return;
            }
            view.Display(recipe, sync.LocalInventory, ItemRegistry.Default, library);
            paper.style.display = DisplayStyle.Flex;
        }
    }
}
