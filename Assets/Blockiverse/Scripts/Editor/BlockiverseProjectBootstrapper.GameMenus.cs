using Blockiverse.UI;
using Blockiverse.VR;
using UnityEditor;
using UnityEngine;

namespace Blockiverse.Editor
{
    public static partial class BlockiverseProjectBootstrapper
    {
        // Shared by both controls screens via BlockiverseUiToolkitTableBackfill.
        internal const string ControllerMappingText =
            "Dominant trigger: UI / Creative break / Trigger mining\n" +
            "Survival: strike blocks or switch to Trigger in Comfort\n" +
            "Grip: pick up nearby. Grip + trigger: use / place\n" +
            "Support grip: Screens. Menu: pause / back\n" +
            "Support A/X, B/Y: previous, next hotbar slot\n" +
            "Dominant stick: turn\n" +
            "Dominant stick click: toggle block editing\n" +
            "Dominant primary button: jump / swim up / fly up\n" +
            "Dominant secondary button: crouch / swim down / fly down\n" +
            "Support stick: move. Click to sprint\n" +
            "Double-tap jump: toggle creative flight\n" +
            "Either stick hold up: teleport aim, release to land";

        internal const string SingleControllerMappingText =
            "Trigger: UI / Creative break / Trigger mining\n" +
            "Survival: strike blocks or switch to Trigger in Comfort\n" +
            "Grip: pick up nearby. Grip + trigger: use / place\n" +
            "Stick: move. Click to sprint\n" +
            "Teleport: push stick up, release to land\n" +
            "A / X: jump or rise. Double-tap for creative flight\n" +
            "B / Y: crouch or descend\n" +
            "Grip + stick left / right: turn\n" +
            "Grip + stick up / down: cycle hotbar\n" +
            "Grip + stick click: pause / back\n" +
            "Grip + A / X: toggle block editing\n" +
            "Grip + B / Y: screens / blocks / inventory";

        // What is left of the routed-menu generator after the uGUI panels went. Everything this
        // used to build now lives in UI Toolkit (EnsureUiToolkitMenus), but the two components
        // below cannot move with it: UiToolkitMenuHost finds BlockiverseMenuController by scene
        // search rather than adding it, and nothing else in the editor tree mounts either of
        // these. Delete this method and the Toolkit host wires null at bootstrap — no compile
        // error, no failing test, just an inert menu frontend on device.
        static void EnsureXrRigGameMenus(GameObject rig, BlockiverseInputRig inputRig)
        {
            Transform cameraOffset = rig.transform.Find("Camera Offset");

            if (cameraOffset == null)
                return;

            BlockiverseMenuController controller = EnsureComponent<BlockiverseMenuController>(rig);
            var session = EnsureComponent<BlockiverseWorldSessionController>(rig);
            SetSerializedReference(session, "menuController", controller);

            // Hardware Menu is routed by the controller at runtime (it adds the listener itself in
            // ResolveRuntimeReferences). A previously generated rig may have serialized a
            // persistent listener for the same handler, which would fire it twice per press.
            if (inputRig != null)
            {
                SetSerializedReference(controller, "serializedInputRig", inputRig);
                SetSerializedReference(session, "serializedInputRig", inputRig);
                RemovePersistentListeners(inputRig.MenuPressed, controller, nameof(BlockiverseMenuController.OnMenuPressed));
                EditorUtility.SetDirty(inputRig);
            }

            // Not menu content: this strips stale pointer-projection children and puts the
            // controller visuals back on the main camera layer. It lives in the composition-layer
            // partial and this is still its only call site.
            EnsureGeneratedVrUiPanels(cameraOffset);

            EditorUtility.SetDirty(controller);
            EditorUtility.SetDirty(rig);
        }
    }
}
