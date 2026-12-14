namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.GameplayScreensScreen, "Assets/Blockiverse/UI/Documents/GameplayScreensScreen.uxml",
        640, 574, UiToolkitPlacementProfile.Menu)]
    public sealed class GameplayScreensScreenController : ActionListScreenController
    {
        public override string ScreenId => MenuActions.GameplayScreensScreen;
    }
}
