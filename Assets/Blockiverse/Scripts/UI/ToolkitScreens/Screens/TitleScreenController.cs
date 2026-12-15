using Blockiverse.MetaPlatform;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.TitleScreen, "Assets/Blockiverse/UI/Documents/TitleScreen.uxml",
        900, 576, UiToolkitPlacementProfile.Menu)]
    public sealed class TitleScreenController : ActionListScreenController, IUiToolkitStatusScreen
    {
        public override string ScreenId => MenuActions.TitleScreen;
        protected override ItemId CoverItem => ItemId.MeadowTurf;
        protected override string IdleStatus => BlockiverseMetaPlatformRuntime.HasAccessError
            ? UiText.Get("ui.journal.access_unverified")
            : string.Empty;

        protected override void OnRegisterCallbacks()
        {
            base.OnRegisterCallbacks();
            BlockiverseMetaPlatformRuntime.AccessErrorChanged += RefreshStatus;
            RefreshStatus();
        }

        protected override void OnUnregisterCallbacks()
        {
            BlockiverseMetaPlatformRuntime.AccessErrorChanged -= RefreshStatus;
            base.OnUnregisterCallbacks();
        }
    }
}
