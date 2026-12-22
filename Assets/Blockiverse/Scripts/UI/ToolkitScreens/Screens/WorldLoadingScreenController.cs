using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // World creation and loading keep this read-only document visible until the router
    // leaves the transition. The timed startup splash is a separate surface.
    [UiToolkitScreen(MenuActions.WorldLoadingScreen, "Assets/Blockiverse/UI/Documents/WorldLoadingScreen.uxml",
        900, 500, UiToolkitPlacementProfile.Overlay, NonInteractive = true)]
    public sealed class WorldLoadingScreenController : UiToolkitScreenController
    {
        Label titleLabel;

        public override string ScreenId => MenuActions.WorldLoadingScreen;

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;
            // The title is static bound text; it is queried only so a missing or drifted
            // document fails IsBound loudly instead of presenting as a healthy blank panel.
            titleLabel = Require<Label>(root, "bv-loading-title", ref allFound);
            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
        }

        protected override void OnUnregisterCallbacks()
        {
        }

        protected override void OnDetach()
        {
            titleLabel = null;
        }
    }
}
