using Blockiverse.Core;
using Blockiverse.UI;
using Blockiverse.VR;
using UnityEditor;
using UnityEngine;

namespace Blockiverse.Editor
{
    public static partial class BlockiverseProjectBootstrapper
    {
        // What is left of the routed-menu generator after the uGUI panels went. Everything this
        // used to build now lives in UI Toolkit (EnsureUiToolkitMenus), but the two components
        // below cannot move with it: UiToolkitMenuHost finds BlockiverseMenuController by scene
        // search rather than adding it, and nothing else in the editor tree mounts either of
        // these. Delete this method and the Toolkit host wires null at bootstrap — no compile
        // error, no failing test, just an inert menu frontend on device.
        static void EnsureXrRigGameMenus(GameObject rig, BlockiverseInputRig inputRig)
        {
            var origin = rig.GetComponent<Unity.XR.CoreUtils.XROrigin>();
            Transform cameraOffset = origin != null && origin.CameraFloorOffsetObject != null
                ? origin.CameraFloorOffsetObject.transform : null;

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
