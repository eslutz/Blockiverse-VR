using Blockiverse.Gameplay;
using Blockiverse.UI.Toolkit;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Only the three Survival pages share navigation. A real container
    // replaces Shared and does not offer a route into another player's storage.
    public abstract class PackScreenController : UiToolkitScreenController
    {
        VisualElement tabs;
        Button items, craft, shared;
        protected virtual bool ShowTabs => true;

        protected override void OnRegisterCallbacks()
        {
            tabs = Root.Q("bv-pack-tabs");
            if (tabs == null) return;
            items = Tab("bv-tab-items", "ui.pack.items", MenuActions.InventoryScreen);
            craft = Tab("bv-tab-craft", "ui.pack.craft", MenuActions.CraftingScreen);
            shared = Tab("bv-tab-shared", "ui.pack.shared", MenuActions.StationCrateScreen);
            items.clicked += Items;
            craft.clicked += Craft;
            shared.clicked += Shared;
            RefreshTabs();
        }

        Button Tab(string id, string key, string page)
        {
            var button = new Button { name = id, text = UiText.Get(key) };
            button.AddToClassList("hs-button");
            button.AddToClassList("hs-pack-tab");
            button.EnableInClassList("hs-button--selected", ScreenId == page);
            tabs.Add(button);
            return button;
        }

        protected override void OnUnregisterCallbacks()
        {
            if (tabs == null) return;
            items.clicked -= Items;
            craft.clicked -= Craft;
            shared.clicked -= Shared;
            tabs.Clear();
            tabs = null;
            items = craft = shared = null;
        }

        protected void RefreshTabs()
        {
            if (tabs != null)
                tabs.style.display = ShowTabs ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void Items() => SwitchTab(MenuActions.InventoryScreen);
        void Craft() => SwitchTab(MenuActions.CraftingScreen);
        void Shared() => SwitchTab(MenuActions.StationCrateScreen);

        void SwitchTab(string page)
        {
            if (MenuController == null || !ShowTabs || !AcceptsInput || page == ScreenId ||
                !MenuController.IsActiveScreen(ScreenId)) return;
            if (page == MenuActions.CraftingScreen) PlayUiFeedback(BlockiverseAudioCue.UiPage);
            MenuController.OpenPlayerPanel(page);
        }
    }
}
