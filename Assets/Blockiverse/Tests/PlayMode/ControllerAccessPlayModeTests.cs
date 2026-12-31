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
    public sealed class ControllerAccessPlayModeTests : BlockiverseInputPlayModeFixture
    {
        [UnityTest]
        public IEnumerator DynamicLabelsAndSubtitlesCanReadBeforePreloadCompletes()
        {
            const string key = "ui.status.survival.inventory_full";
            GameTextTable.Preload();
            Assert.That(BlockiverseLocalization.Text(key), Is.Not.Empty.And.Not.EqualTo(key));
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!GameTextTable.IsReady && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(GameTextTable.IsReady, Is.True);
            Assert.That(BlockiverseLocalization.Text(key), Is.Not.Empty.And.Not.EqualTo(key));
        }

        [UnityTest]
        public IEnumerator LeftOnlyPlayerCanChooseControlsOnFirstLaunch() => FirstLaunch(Role.Left);

        [UnityTest]
        public IEnumerator RightOnlyPlayerCanChooseControlsOnFirstLaunch() => FirstLaunch(Role.Right);

        IEnumerator FirstLaunch(Role available)
        {
            string[] keys =
            {
                BlockiverseMenuController.ComfortScreenSeenPrefKey,
                BlockiverseMenuController.MovementChosenPrefKey,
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
                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot", true);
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
                    Assert.That(menu.ChoosingMovement, Is.True);
                    Assert.That(rig.CanUseHand(available), Is.True);
                    Assert.That(rig.CanUseHand(preferred), Is.False);
                    Assert.That(rig.PointerHand, Is.EqualTo(available));
                    Assert.That(active.gameObject.activeInHierarchy, Is.True);
                    Assert.That(absent.gameObject.activeInHierarchy, Is.False);
                    Assert.That(active.uiPressInput.inputActionReferencePerformed.action.actionMap.name,
                        Is.EqualTo(left ? BlockiverseInputActionNames.LeftHandMap : BlockiverseInputActionNames.RightHandMap));

                    menu.DispatchAction(MenuActions.ChooseWalk);
                    yield return null;
                    Assert.That(settings.LocomotionMode, Is.EqualTo(BlockiverseLocomotionMode.Glide));
                    Assert.That(settings.Pace, Is.EqualTo(MovePace.Normal));
                    Assert.That(settings.Shading, Is.EqualTo(ComfortShading.Light));
                    menu.DispatchAction(MenuActions.TitleSettings);
                    yield return null;
                    var choice = comfort.Root.Q<Button>("bv-setting-controllers");
                    if (!settings.SingleControllerEnabled) Click(choice);
                    yield return null;
                    Assert.That(settings.SingleControllerEnabled, Is.True);
                    Assert.That(active.gameObject.activeInHierarchy, Is.True,
                        "Choosing a controller must leave the only available menu ray usable.");
                    for (int i = 0; settings.SingleControllerHand != available && i < 3; i++)
                    {
                        Click(choice);
                        yield return null;
                    }
                    Assert.That(settings.SingleControllerEnabled, Is.True);
                    Assert.That(settings.SingleControllerHand, Is.EqualTo(available));
                    Assert.That(rig.UiHand, Is.EqualTo(available));
                    Click(comfort.Root.Q<Button>("bv-setting-close"));
                    yield return null;
                    Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
                    Assert.That(active.gameObject.activeInHierarchy, Is.True);

                    menu.EnterGameplay();
                    yield return null;
                    Assert.That(rig.ActingHand, Is.EqualTo(available));
                    settings.SingleControllerHand = preferred;
                    yield return null;
                    Assert.That(rig.UiHand, Is.EqualTo(available), "Recovery starts before a menu owns input.");
                    Assert.That(((IWristInput)rig).TurnHand, Is.EqualTo(available));
                    Assert.That(rig.CanUseHand(available), Is.True);
                    Assert.That(active.gameObject.activeInHierarchy, Is.True);
                    Assert.That(rig.ActingHand, Is.EqualTo(preferred), "The spare must not acquire world actions.");
                    Assert.That(rig.AllowsTeleport(available), Is.False);
                    Assert.That(rig.MoveInput, Is.EqualTo(Vector2.zero));
                    Assert.That(rig.CanUseHand(preferred), Is.False);
                    menu.OnMenuPressed();
                    yield return null;
                    Assert.That(rig.CanUseHand(available), Is.True);
                    Assert.That(active.gameObject.activeInHierarchy, Is.True);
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

        static void Click(VisualElement target)
        {
            using var evt = ClickEvent.GetPooled();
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
            bool swapped = settings.SwapSticks;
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
                settings.SwapSticks = swapped;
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
                        settings.SwapSticks = i == 0;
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
