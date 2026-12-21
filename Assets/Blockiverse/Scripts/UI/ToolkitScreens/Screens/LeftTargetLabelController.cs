using Blockiverse.Core;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.GameplayHudScreen, "Assets/Blockiverse/UI/Documents/MiningProgress.uxml",
        420, 300, UiToolkitPlacementProfile.Target, InstanceName = "Left Target", NonInteractive = true)]
    public sealed class LeftTargetLabelController : MiningProgressController
    {
        public override BlockiverseControllerRole Hand => BlockiverseControllerRole.Left;
    }
}
