namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.SettingsScreen, "Assets/Blockiverse/UI/Documents/SettingsHubScreen.uxml",
        670, 660, UiToolkitPlacementProfile.Menu)]
    public sealed class SettingsHubScreenController : ActionListScreenController
    {
        public override string ScreenId => MenuActions.SettingsScreen;
    }
}
