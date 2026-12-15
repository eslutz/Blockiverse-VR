using System.Collections;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.UI;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class ControllerAccessPlayModeTests : InputTestFixture
    {
        [UnityTest]
        public IEnumerator LeftOnlyPlayerCanChooseControlsOnFirstLaunch() => FirstLaunch(Role.Left);

        [UnityTest]
        public IEnumerator RightOnlyPlayerCanChooseControlsOnFirstLaunch() => FirstLaunch(Role.Right);

        IEnumerator FirstLaunch(Role available)
        {
            string[] keys =
            {
                BlockiverseMenuController.ComfortScreenSeenPrefKey,
                BlockiverseMenuController.ControllerMappingPopupSeenPrefKey,
                BlockiverseSettingsPersistence.DominantHandPrefsKey,
                "Blockiverse.Settings.SingleController",
                "Blockiverse.Settings.SingleControllerHand"
            };
            var saved = keys.Select(key => BlockiversePlayerStorage.HasKey(key)
                ? (int?)BlockiversePlayerStorage.GetInt(key, 0) : null).ToArray();
            bool left = available == Role.Left;
            Role preferred = left ? Role.Right : Role.Left;
            var device = InputSystem.AddDevice<XRController>();
            InputSystem.SetDeviceUsage(device, left ? CommonUsages.LeftHand : CommonUsages.RightHand);
            try
            {
                foreach (string key in keys)
                    BlockiversePlayerStorage.DeleteKey(key);
                BlockiversePlayerStorage.SetInt(BlockiverseSettingsPersistence.DominantHandPrefsKey, (int)preferred);
                BlockiversePlayerStorage.SetInt("Blockiverse.Settings.SingleControllerHand", (int)preferred);
                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
                yield return null;

                var rig = Object.FindAnyObjectByType<BlockiverseInputRig>();
                var settings = rig.ComfortSettings;
                var menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
                var comfort = Object.FindAnyObjectByType<ComfortSettingsScreenController>(FindObjectsInactive.Include);
                var active = left ? rig.LeftInteractionRay : rig.RightInteractionRay;
                var absent = left ? rig.RightInteractionRay : rig.LeftInteractionRay;
                var driver = active.GetComponentInParent<TrackedPoseDriver>(true);
                var other = absent.GetComponentInParent<TrackedPoseDriver>(true);
                var original = driver.trackingStateInput;
                using InputAction tracking = original.action.Clone();
                var persistence = rig.GetComponent<BlockiverseSettingsPersistence>();
                bool enabled = persistence.enabled;
                bool otherEnabled = other.enabled;
                try
                {
                    persistence.enabled = false;
                    other.enabled = false;
                    driver.trackingStateInput = new InputActionProperty(tracking);
                    Press(device.isTracked);
                    InputSystem.Update();
                    InputState.Change(device.trackingState, 3);
                    yield return null;
                    Assert.That(menu.IsActiveScreen(MenuActions.ComfortSettingsScreen), Is.True);
                    Assert.That(settings.DominantHand, Is.EqualTo(preferred));
                    Assert.That(rig.ActiveUiHand, Is.EqualTo(available));
                    Assert.That(rig.CanUseToolHand, Is.False);
                    Assert.That(active.gameObject.activeInHierarchy, Is.True);
                    Assert.That(absent.gameObject.activeInHierarchy, Is.False);
                    Assert.That(active.uiPressInput.inputActionReferencePerformed.action.actionMap.name,
                        Is.EqualTo(left ? BlockiverseInputActionNames.LeftHandMap : BlockiverseInputActionNames.RightHandMap));

                    var panel = comfort.Root;
                    Assert.That(panel.Q<JournalChoice>("bv-comfort-left-hand").value, Is.EqualTo(!left));
                    var one = panel.Q<Toggle>("bv-comfort-single-controller");
                    var choice = panel.Q<JournalChoice>("bv-comfort-single-left");
                    Submit(one);
                    yield return null;
                    Assert.That(settings.SingleControllerEnabled, Is.True);
                    Assert.That(settings.SingleControllerHand, Is.EqualTo(preferred));
                    Assert.That(active.gameObject.activeInHierarchy, Is.True,
                        "Picking one controller must leave a usable ray to choose its side.");
                    Assert.That(choice.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                    Submit(choice.Q<Button>(left ? "first" : "second"));
                    yield return null;
                    Assert.That(rig.ActiveToolHand, Is.EqualTo(available));
                    Assert.That(rig.CanUseToolHand, Is.True);
                    Assert.That(settings.DominantHand, Is.EqualTo(preferred));
                    using (var click = ClickEvent.GetPooled())
                    {
                        var close = panel.Q<Button>("bv-comfort-close");
                        click.target = close;
                        close.SendEvent(click);
                    }
                    yield return null;
                    Assert.That(menu.IsActiveScreen(MenuActions.ControllerMappingScreen), Is.True);
                    menu.CloseControllerMappingScreen();
                    yield return null;
                    Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
                    Assert.That(active.gameObject.activeInHierarchy, Is.True);

                    menu.EnterGameplay();
                    yield return null;
                    Assert.That(rig.ActiveToolHand, Is.EqualTo(available));
                    settings.SingleControllerHand = preferred;
                    yield return null;
                    Assert.That(rig.ActiveUiHand, Is.EqualTo(preferred));
                    Assert.That(active.gameObject.activeInHierarchy, Is.False,
                        "The other tracked hand may borrow a menu ray, never the world editing ray.");
                    Assert.That(rig.CanUseToolHand, Is.False);
                }
                finally
                {
                    driver.trackingStateInput = original;
                    other.enabled = otherEnabled;
                    settings.SingleControllerEnabled = false;
                    persistence.enabled = enabled;
                }
            }
            finally
            {
                InputSystem.RemoveDevice(device);
                BlockiverseRuntimeState.Reset();
                for (int i = 0; i < keys.Length; i++)
                    if (saved[i].HasValue)
                        BlockiversePlayerStorage.SetInt(keys[i], saved[i].Value);
                    else
                        BlockiversePlayerStorage.DeleteKey(keys[i]);
            }
        }

        static void Submit(VisualElement target)
        {
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = target;
            target.SendEvent(evt);
        }

        [UnityTest]
        public IEnumerator ChangingHandsAndControllerCountReusesActionReferences()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var rig = Object.FindAnyObjectByType<BlockiverseInputRig>();
            var settings = rig.ComfortSettings;
            var persistence = rig.GetComponent<BlockiverseSettingsPersistence>();
            bool enabled = persistence.enabled;
            bool single = settings.SingleControllerEnabled;
            Role preferred = settings.DominantHand;
            Role one = settings.SingleControllerHand;
            InputActionReference[] before = References();
            try
            {
                persistence.enabled = false;
                Cycle();
                yield return null;
                int warm = References().Length;
                for (int i = 0; i < 8; i++)
                    Cycle();
                yield return null;
                Assert.That(References().Length, Is.EqualTo(warm), "Remapping a rig must reuse its InputActionReference objects.");
            }
            finally
            {
                settings.DominantHand = preferred;
                settings.SingleControllerHand = one;
                settings.SingleControllerEnabled = single;
                persistence.enabled = enabled;
            }

            // Only references allocated by the rig during these changes are owned
            // by it. Scene-authored references must survive teardown.
            var created = References().Except(before).ToArray();
            var authored = rig.LeftInteractionRay.uiPressInput.inputActionReferencePerformed;
            Object.Destroy(rig.gameObject);
            yield return null;
            yield return null;
            Assert.That(created.All(reference => reference == null), Is.True);
            Assert.That(authored != null && authored.action != null, Is.True);

            void Cycle()
            {
                for (int i = 0; i < 4; i++)
                {
                    settings.SingleControllerEnabled = i >= 2;
                    if (settings.SingleControllerEnabled)
                        settings.SingleControllerHand = i == 2 ? Role.Left : Role.Right;
                    else
                        settings.DominantHand = i == 0 ? Role.Left : Role.Right;
                    rig.RefreshLocomotionProviderState();
                }
            }

            InputActionReference[] References() => Resources.FindObjectsOfTypeAll<InputActionReference>()
                .Where(reference => reference.asset == rig.InputActions).ToArray();
        }

        [UnityTearDown]
        public IEnumerator CleanUpPoseDrivers() => BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
    }
}
