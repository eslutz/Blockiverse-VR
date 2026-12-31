using Blockiverse.Gameplay;
using Blockiverse.UI.Toolkit;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Only the three Survival pages share navigation. A real container
    // replaces Shared and does not offer a route into another player's storage.
    public abstract class PackScreenController : UiToolkitScreenController
    {
        public const int Width = 1000, Height = 1000;
        ToggleButtonGroup tabs;
        Button items, craft, shared;
        protected virtual bool ShowTabs => true;
        protected virtual ScrollView TabScroll => null;
        protected bool ReturningToTab { get; private set; }
        bool visited;
        float scrollY;

        // One Pack contains three routed documents. Retain view state only for
        // that open Pack. A placed crate, a world change or Close ends the set.
        internal void PrepareRoute(string destination)
        {
            if (!ShowTabs || destination is not (MenuActions.InventoryScreen or
                MenuActions.CraftingScreen or MenuActions.StationCrateScreen))
            {
                visited = ReturningToTab = false;
                scrollY = 0;
                return;
            }
            if (IsVisible && destination != ScreenId)
                scrollY = TabScroll?.verticalScroller.value ?? 0;
            if (IsVisible || destination != ScreenId) return;
            ReturningToTab = visited;
            visited = true;
            if (tabs != null) tabs.schedule.Execute(RestoreTab);
        }

        void RestoreTab()
        {
            if (!IsVisible || !ShowTabs || tabs == null) return;
            if (ReturningToTab && TabScroll is { } scroll) scroll.verticalScroller.value = scrollY;
            if (AcceptsInput)
                (ScreenId == MenuActions.InventoryScreen ? items :
                    ScreenId == MenuActions.CraftingScreen ? craft : shared)?.Focus();
        }

        protected override void OnRegisterCallbacks()
        {
            tabs = Root.Q<ToggleButtonGroup>("bv-pack-tabs");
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
            if (tabs == null) return;
            tabs.style.display = ShowTabs ? DisplayStyle.Flex : DisplayStyle.None;
            if (ShowTabs)
                tabs.SetValueWithoutNotify(new ToggleButtonGroupState(
                    ScreenId == MenuActions.InventoryScreen ? 1UL : ScreenId == MenuActions.CraftingScreen ? 2UL : 4UL, 3));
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
