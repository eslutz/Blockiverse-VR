using System;
using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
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
        public IEnumerator BootSceneShowsBoundSurvivalHudScreens()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);
            yield return null;

            GameplayHudController hud = FindScreenIncludingInactive<GameplayHudController>();
            // The stats readout is a separate panel since the HUD split (action bar low, stats
            // top-right). It generates from its own [UiToolkitScreen] declaration, so a document
            // that failed to generate or bind would otherwise go unnoticed — the action bar would
            // still be there and the test would still pass.
            GameplayStatsController stats = FindScreenIncludingInactive<GameplayStatsController>();
            InventoryScreenController inventoryScreen = FindScreenIncludingInactive<InventoryScreenController>();
            CraftingScreenController craftingScreen = FindScreenIncludingInactive<CraftingScreenController>();

            Assert.That(hud, Is.Not.Null);
            Assert.That(stats, Is.Not.Null, "The gameplay stats panel was not generated into the Boot scene.");
            Assert.That(inventoryScreen, Is.Not.Null);
            Assert.That(craftingScreen, Is.Not.Null);

            Assert.That(hud.IsBound, Is.True, "The generated gameplay HUD did not find its elements.");
            Assert.That(stats.IsBound, Is.True, "The generated gameplay stats panel did not find its elements.");
            Assert.That(inventoryScreen.IsBound, Is.True, "The generated inventory screen did not find its elements.");
            Assert.That(craftingScreen.IsBound, Is.True, "The generated crafting screen did not find its elements.");

            Assert.That(hud.IsVisible, Is.False, "The gameplay HUD starts hidden while the title/menu route is active.");

            // The inventory screen binds at the routed-visibility boundary, not in Awake: screens
            // hide by collapsing their root rather than disabling the component, so OnEnable is
            // not an "opened" signal. It therefore holds nothing until it is shown.
            inventoryScreen.SetVisible(true, true);

            AssertScreenRendersText(inventoryScreen, "Hotbar 1 /");
            Assert.That(inventoryScreen.Root.Q<Label>("bv-slot-name").text, Is.Empty);
            Assert.That(inventoryScreen.Root.Q<Button>("bv-pack-slot-10"), Is.Not.Null);
            AssertScreenRendersText(craftingScreen, "Work Plank");
            AssertScreenRendersText(craftingScreen, "x6");
            Assert.That(craftingScreen.Root.Q<Button>("bv-pin-recipe").text, Is.EqualTo("Pin"));
            Assert.That(stats.Root.Q<Label>("bv-vital-health-value").text, Is.EqualTo("100"));
            Assert.That(stats.Root.Q("bv-vital-stamina-fill"), Is.Not.Null);
            Assert.That(FindScreenIncludingInactive<JournalPinController>().IsBound, Is.True);
            Assert.That(FindScreenIncludingInactive<JournalClockController>().IsBound, Is.True);
        }

        static T FindScreenIncludingInactive<T>() where T : UiToolkitScreenController =>
            UnityEngine.Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);

        [UnityTest]
        public IEnumerator BootSceneShowsDismissibleControllerMappingPopup()
        {
            string key = BlockiverseMenuController.ControllerMappingPopupSeenPrefKey;
            string comfortKey = BlockiverseMenuController.ComfortScreenSeenPrefKey;
            BlockiversePlayerStorage.DeleteKey(key);
            BlockiversePlayerStorage.DeleteKey(comfortKey);

            try
            {
                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);

                // The first-run prompt is the toolkit ControllerMappingScreen. This test carried
                // a uGUI half through the coexistence window (the fallback popup had to exist and
                // stay hidden); that half went with the uGUI menus.
                BlockiverseMenuController menuController =
                    UnityEngine.Object.FindAnyObjectByType<BlockiverseMenuController>(FindObjectsInactive.Include);
                Assert.That(menuController, Is.Not.Null);
                Assert.That(menuController.HasFrontend, Is.True,
                    "The generated Boot scene must register the UI Toolkit host as the menu frontend.");
                Assert.That(menuController.IsActiveScreen(MenuActions.ComfortSettingsScreen), Is.True,
                    "A clean profile must first offer comfort and hand settings.");
                menuController.CloseComfortSettingsScreen();
                yield return null;
                Assert.That(BlockiversePlayerStorage.GetInt(comfortKey, 0), Is.EqualTo(1));
                Assert.That(menuController.IsActiveScreen(MenuActions.ControllerMappingScreen), Is.True,
                    "First run must route to the controller-mapping screen.");

                UiToolkitScreenController mappingScreen = null;
                foreach (UiToolkitScreenController screen in UnityEngine.Object.FindObjectsByType<UiToolkitScreenController>(
                    FindObjectsInactive.Include))
                {
                    if (screen.ScreenId == MenuActions.ControllerMappingScreen)
                        mappingScreen = screen;
                }

                Assert.That(mappingScreen, Is.Not.Null, "The toolkit controller-mapping screen is missing from the scene.");
                Assert.That(mappingScreen.IsVisible, Is.True,
                    "The toolkit controller-mapping screen must be the visible first-run surface.");

                menuController.CloseControllerMappingScreen();
                yield return null;

                Assert.That(mappingScreen.IsVisible, Is.False);
                Assert.That(menuController.IsActiveScreen(MenuActions.TitleScreen), Is.True);
                Assert.That(BlockiversePlayerStorage.GetInt(key, 0), Is.EqualTo(1));
            }
            finally
            {
                BlockiversePlayerStorage.DeleteKey(key);
                BlockiversePlayerStorage.DeleteKey(comfortKey);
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
            string toolHandMap = inputRig.ActiveToolHand == BlockiverseControllerRole.Left
                ? BlockiverseInputActionNames.LeftHandMap : BlockiverseInputActionNames.RightHandMap;
            AssertUiActionReference(
                uiInputModule.leftClickAction,
                toolHandMap,
                BlockiverseInputActionNames.UiPress);
            AssertUiActionReference(
                uiInputModule.scrollWheelAction,
                toolHandMap,
                BlockiverseInputActionNames.UiScroll);
            // Submit and Navigate must stay unbound: the ray interactor already turns UI Press
            // into a pointer click, and routing the same action through Submit fired the
            // auto-selected button twice per trigger pull (selector arrows advanced two options).
            // Found on uGUI, but the rule outlived it — UI Toolkit's panel event handler
            // dispatches submit the same way, so a bound Submit still double-fires.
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
