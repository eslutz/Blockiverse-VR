using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Blockiverse.VR
{
    public static class BlockiverseXrUiInputConfigurator
    {
        internal static void ConfigureForRig(BlockiverseInputRig rig)
        {
            foreach (var module in UnityEngine.Object.FindObjectsByType<XRUIInputModule>(
                UnityEngine.FindObjectsInactive.Include))
            {
                if (module.gameObject.scene == rig.gameObject.scene)
                    Configure(module);
            }
        }

        public static void Configure(XRUIInputModule inputModule)
        {
            if (inputModule == null) return;
            inputModule.enableXRInput = true;
            inputModule.enableMouseInput = false;
            inputModule.enableTouchInput = false;
            inputModule.enableGamepadInput = false;
            inputModule.enableJoystickInput = false;

            // Each tracked XRRayInteractor supplies its own click and pointer id.
            // Mouse actions pinned to one trigger would synthesize a second click.
            // The hovered list reads the turn stick, independent of the pointing arm.
            inputModule.leftClickAction = null;
            inputModule.scrollWheelAction = null;
            inputModule.navigateAction = null;
            inputModule.submitAction = null;
        }
    }
}
