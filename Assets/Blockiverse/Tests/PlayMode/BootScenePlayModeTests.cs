using System;
using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.InputSystem;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class BootScenePlayModeTests
    {
        const string BootSceneName = "Boot";

        [UnityTest]
        public IEnumerator BootSceneLoadsWithXrRigAndCamera()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);

            GameObject rig = GameObject.Find(BlockiverseProject.XrRigRootName);
            Assert.That(rig, Is.Not.Null);
            Assert.That(Camera.main, Is.Not.Null);

            Type markerType = Type.GetType("Blockiverse.VR.BlockiverseXRRigMarker, Blockiverse.VR");
            Assert.That(markerType, Is.Not.Null);
            Assert.That(rig.GetComponent(markerType), Is.Not.Null);
        }

        // The only test anywhere that proves the GENERATED Boot scene's HUD family is bound and
        // rendering real values end to end. Every UI Toolkit test under Tests/EditMode/Toolkit
        // builds its VisualElement tree by hand, so a HUD that generates but never binds — which
        // presents as a perfectly healthy blank panel — would ship green without this. Retargeted
        // from the uGUI SurvivalInventoryPanel/SurvivalCraftingPanel/SurvivalHealthPanel version;
        // the six text oracles are its oracles, unchanged.
        [UnityTest]
        public IEnumerator BootSceneBindsWristAndPackWithTheWristClosed()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);
            yield return null;

            var hud = FindScreenIncludingInactive<HotbarStripController>();
            InventoryScreenController inventoryScreen = FindScreenIncludingInactive<InventoryScreenController>();
            CraftingScreenController craftingScreen = FindScreenIncludingInactive<CraftingScreenController>();

            Assert.That(hud, Is.Not.Null);
            Assert.That(inventoryScreen, Is.Not.Null);
            Assert.That(craftingScreen, Is.Not.Null);

            Assert.That(hud.IsBound, Is.True, "The generated gameplay HUD did not find its elements.");
            Assert.That(inventoryScreen.IsBound, Is.True, "The generated inventory screen did not find its elements.");
            Assert.That(craftingScreen.IsBound, Is.True, "The generated crafting screen did not find its elements.");

            Assert.That(hud.IsVisible, Is.False, "The gameplay HUD starts hidden while the title/menu route is active.");

            // The inventory screen binds at the routed-visibility boundary, not in Awake: screens
            // hide by collapsing their root rather than disabling the component, so OnEnable is
            // not an "opened" signal. It therefore holds nothing until it is shown.
            inventoryScreen.SetVisible(true, true);

            AssertScreenRendersText(inventoryScreen, "Belt 1 /");
            Assert.That(inventoryScreen.Root.Q<Label>("bv-slot-name").text, Is.Empty);
            Assert.That(inventoryScreen.Root.Q<Button>("bv-pack-slot-10"), Is.Not.Null);
            inventoryScreen.SetVisible(false, false);
            craftingScreen.SetVisible(true, true);
            craftingScreen.Filter(CraftingStation.None, false);
            for (int frame = 0; frame < 12 && craftingScreen.Root.Q("bv-pin-" + ItemId.WorkPlank.Value) == null; ++frame)
                yield return null;
            AssertScreenRendersText(craftingScreen, "Work Plank");
            AssertScreenRendersText(craftingScreen, "×6");
            Assert.That(craftingScreen.Root.Q<Button>("bv-pin-" + ItemId.WorkPlank.Value).text, Is.EqualTo("Pin"));
            craftingScreen.SetVisible(false, false);
            Assert.That(hud.Root.Q("bv-vitals"), Is.Not.Null);
            Assert.That(hud.Root.Q("bv-meter-3"), Is.Not.Null);
            Assert.That(hud.Root.Q("bv-pin"), Is.Not.Null);
            Assert.That(hud.Root.Q("bv-day-time"), Is.Not.Null);
            Assert.That(hud.IsWristMenuOpen, Is.False);
        }

        static T FindScreenIncludingInactive<T>() where T : UiToolkitScreenController =>
            UnityEngine.Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);

        [UnityTest]
        public IEnumerator FirstRunRequiresOneMovementChoiceAndRespectsReturningPlayers()
        {
            string key = BlockiverseMenuController.MovementChosenPrefKey;
            string legacy = BlockiverseMenuController.ComfortScreenSeenPrefKey;
            int? before = BlockiversePlayerStorage.HasKey(key) ? BlockiversePlayerStorage.GetInt(key) : null;
            int? seen = BlockiversePlayerStorage.HasKey(legacy) ? BlockiversePlayerStorage.GetInt(legacy) : null;
            try
            {
                BlockiversePlayerStorage.DeleteKey(key);
                BlockiversePlayerStorage.DeleteKey(legacy);
                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName, true);
                yield return null;
                var menu = UnityEngine.Object.FindAnyObjectByType<BlockiverseMenuController>();
                var rig = UnityEngine.Object.FindAnyObjectByType<BlockiverseInputRig>();
                Assert.That(menu.ChoosingMovement, Is.True);
                Assert.That(menu.Router.InputTarget, Is.EqualTo(MenuActions.ConfirmModal));
                Assert.That(rig.LocomotionSuppressed, Is.True);
                menu.OnMenuPressed();
                menu.DispatchAction(MenuActions.TitleNewWorld);
                Assert.That(menu.Router.InputTarget, Is.EqualTo(MenuActions.ConfirmModal));
                menu.DispatchAction(MenuActions.ChooseTeleport);
                yield return null;
                Assert.That(menu.Router.InputTarget, Is.EqualTo(MenuActions.TitleScreen));
                Assert.That(menu.ChoosingMovement || rig.LocomotionSuppressed, Is.False);
                Assert.That(rig.ComfortSettings.LocomotionMode, Is.EqualTo(BlockiverseLocomotionMode.Teleport));
                Assert.That(rig.ComfortSettings.Shading, Is.EqualTo(ComfortShading.Strong));
                Assert.That(rig.ComfortSettings.Pace, Is.EqualTo(MovePace.Slow));
                Assert.That(BlockiversePlayerStorage.GetInt(key), Is.EqualTo(1));
                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName, true);
                yield return null;
                Assert.That(UnityEngine.Object.FindAnyObjectByType<BlockiverseMenuController>().ChoosingMovement, Is.False);
                BlockiversePlayerStorage.DeleteKey(key);
                BlockiversePlayerStorage.SetInt(legacy, 1);
                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName, true);
                yield return null;
                Assert.That(UnityEngine.Object.FindAnyObjectByType<BlockiverseMenuController>().ChoosingMovement, Is.False);
            }
            finally
            {
                Restore(key, before);
                Restore(legacy, seen);
            }

            static void Restore(string name, int? value)
            {
                if (value.HasValue) BlockiversePlayerStorage.SetInt(name, value.Value);
                else BlockiversePlayerStorage.DeleteKey(name);
            }
        }

        [UnityTest]
        public IEnumerator BootSceneUsesNativeXrUiInteractionStack()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);

            yield return null;

            XRUIInputModule uiInputModule = UnityEngine.Object.FindAnyObjectByType<XRUIInputModule>();
            XRInteractionManager interactionManager = UnityEngine.Object.FindAnyObjectByType<XRInteractionManager>();

            Assert.That(uiInputModule, Is.Not.Null, "EventSystem should use XRUIInputModule for tracked-device UI.");
            Assert.That(interactionManager, Is.Not.Null, "Scene should contain an XRInteractionManager.");
            Assert.That(UnityEngine.Object.FindObjectsByType<EventSystem>(), Has.Length.EqualTo(1));
            var managers = UnityEngine.Object.FindObjectsByType<XRInteractionManager>();
            Assert.That(managers, Has.Length.EqualTo(1), string.Join(", ",
                System.Array.ConvertAll(managers, m => $"{m.name} [{m.gameObject.scene.name}]")));
            Assert.That(uiInputModule.GetComponent<EventSystem>(), Is.SameAs(EventSystem.current));
            Assert.That(uiInputModule.gameObject.scene.name, Is.EqualTo(BootSceneName));
            Assert.That(uiInputModule.enableXRInput, Is.True);
            Assert.That(uiInputModule.enableMouseInput, Is.False);
            Assert.That(uiInputModule.enableTouchInput, Is.False);
            var inputRig = UnityEngine.Object.FindAnyObjectByType<BlockiverseInputRig>();
            Assert.That(inputRig, Is.Not.Null);
            Assert.That(uiInputModule.leftClickAction, Is.Null);
            Assert.That(uiInputModule.scrollWheelAction, Is.Null);
            Assert.That(uiInputModule.submitAction, Is.Null,
                "UI Press must not also drive Submit or every click double-fires.");
            Assert.That(uiInputModule.navigateAction, Is.Null,
                "UI Scroll must not move focus-based selection under the ray.");
            EventSystem eventSystem = uiInputModule.GetComponent<EventSystem>();
            Assert.That(eventSystem, Is.Not.Null);
            Assert.That(eventSystem.sendNavigationEvents, Is.False,
                "Ray-driven UI must not dispatch navigation/submit events.");

            // Both controllers carry UI/block rays; the active dominant/tool hand owns visibility.
            GameObject rig = GameObject.Find(BlockiverseProject.XrRigRootName);
            foreach (string controllerName in new[] { "Left Controller", "Right Controller" })
            {
                Transform interactionRay = rig.transform.Find($"Camera Offset/{controllerName}/Interaction Ray");
                Assert.That(interactionRay, Is.Not.Null, controllerName);
                XRRayInteractor rayInteractor = interactionRay.GetComponent<XRRayInteractor>();
                Assert.That(rayInteractor, Is.Not.Null, controllerName);
                Assert.That(rayInteractor.enableUIInteraction, Is.True, controllerName);
                Assert.That(rayInteractor.blockUIOnInteractableSelection, Is.False, controllerName);
                AssertUiActionReference(rayInteractor.uiPressInput.inputActionReferencePerformed,
                    controllerName == "Left Controller" ? BlockiverseInputActionNames.LeftHandMap :
                    BlockiverseInputActionNames.RightHandMap, BlockiverseInputActionNames.UiPress);
            }

            CreativeWorldManager worldManager = UnityEngine.Object.FindAnyObjectByType<CreativeWorldManager>(FindObjectsInactive.Include);
            Assert.That(worldManager, Is.Not.Null);
            // Since the M8.5 menu gate, Boot deliberately generates the explorable
            // title mini-world (InitializeDefaultWorldOnAwake); the session itself
            // stays inactive with world input blocked until Create/Load/Join.
            Assert.That(worldManager.World, Is.Not.Null, "Boot generates the title mini-world at startup.");
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False,
                "World input stays blocked until a session grants it.");
        }

        static void AssertUiActionReference(InputActionReference reference, string expectedMap, string expectedAction)
        {
            Assert.That(reference, Is.Not.Null, $"{expectedAction} reference must be configured explicitly.");
            Assert.That(reference.action, Is.Not.Null);
            Assert.That(reference.action.actionMap?.name, Is.EqualTo(expectedMap));
            Assert.That(reference.action.name, Is.EqualTo(expectedAction));
        }

        // Walks the screen's live element tree rather than its controller state, so a screen whose
        // Refresh silently skipped a label cannot pass. Label and Button both derive from
        // TextElement, which is why the query is on the base type.
        static void AssertScreenRendersText(UiToolkitScreenController screen, string expectedText)
        {
            Assert.That(screen.Root, Is.Not.Null, $"{screen.GetType().Name} has no attached element tree.");

            bool found = false;
            foreach (TextElement element in screen.Root.Query<TextElement>().ToList())
            {
                if (element.text != null && element.text.Contains(expectedText))
                {
                    found = true;
                    break;
                }
            }

            Assert.That(found, Is.True,
                $"Expected {screen.GetType().Name} to render text '{expectedText}'.");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
        }
    }
}
