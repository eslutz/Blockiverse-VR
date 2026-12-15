using Blockiverse.Survival;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.PauseScreen, "Assets/Blockiverse/UI/Documents/PauseScreen.uxml",
        900, 650, UiToolkitPlacementProfile.Menu)]
    public sealed class PauseScreenController : ActionListScreenController, IUiToolkitStatusScreen
    {
        public override string ScreenId => MenuActions.PauseScreen;
        protected override ItemId CoverItem => ItemId.Campfire;
    }
}
