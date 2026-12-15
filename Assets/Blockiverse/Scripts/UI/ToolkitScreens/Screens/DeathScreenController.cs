namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.DeathScreen, "Assets/Blockiverse/UI/Documents/DeathScreen.uxml",
        670, 420, UiToolkitPlacementProfile.Menu)]
    public sealed class DeathScreenController : ActionListScreenController
    {
        public override string ScreenId => MenuActions.DeathScreen;
    }
}
