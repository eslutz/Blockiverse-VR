using System;
using System.Collections;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class EquippedToolPlayModeTests : InputTestFixture
    {
        [UnityTest]
        public IEnumerator SelectedMeshFollowsTheTrackedToolHandAcrossRapidSlotChanges()
        {
            // Install both synthetic controllers before the scene enables its referenced actions.
            // InputTestFixture owns a separate input runtime for the duration of this test.
            var rightDevice = InputSystem.AddDevice<XRController>();
            var leftDevice = InputSystem.AddDevice<XRController>();
            InputSystem.SetDeviceUsage(leftDevice, CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(rightDevice, CommonUsages.RightHand);
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null; // Let the rig and settings persistence complete Start before editing either.
            var input = Object.FindFirstObjectByType<BlockiverseInputRig>();
            var sync = Object.FindFirstObjectByType<MultiplayerSurvivalSync>();
            var settings = input.GetComponent<BlockiverseComfortSettings>();
            var persistence = input.GetComponent<BlockiverseSettingsPersistence>();
            var hands = input.GetComponentsInChildren<BlockiverseControllerAnchor>(true);
            Transform left = hands.Single(hand => hand.Role == BlockiverseControllerRole.Left).transform;
            Transform right = hands.Single(hand => hand.Role == BlockiverseControllerRole.Right).transform;
            var leftDriver = left.GetComponent<TrackedPoseDriver>();
            var rightDriver = right.GetComponent<TrackedPoseDriver>();
            InputActionProperty originalLeftTracking = leftDriver.trackingStateInput;
            InputActionProperty originalRightTracking = rightDriver.trackingStateInput;
            // The shared Boot asset can retain controls resolved by an earlier InputSystem.
            // Clone its authored bindings into this fixture's input runtime. The real pose
            // drivers, tracking-state check, tool-hand selection and asset loader still run.
            using InputAction leftTracking = originalLeftTracking.action.Clone();
            using InputAction rightTracking = originalRightTracking.action.Clone();
            BlockiverseControllerRole originalHand = settings.DominantHand;
            bool persist = persistence != null && persistence.enabled;
            int originalSlot = sync.SelectedHotbarSlotIndex;
            Inventory inventory = sync.LocalInventory;
            ItemStack[] saved = { inventory.GetSlot(0), inventory.GetSlot(1), inventory.GetSlot(2) };
            string CurrentState() =>
                $"hand={input.ActiveToolHand}, left tracked={left.GetComponent<BlockiverseControllerAnchor>().IsTracked}, " +
                $"right tracked={right.GetComponent<BlockiverseControllerAnchor>().IsTracked}, " +
                $"published tracking={sync.LocalToolHandTracked}, slot={sync.SelectedHotbarSlotIndex}, " +
                $"tool={sync.LocalEquippedToolId}, keyboard={BlockiverseKeyboardHandVisibilityController.KeyboardVisible}; " +
                $"left {TrackingDiagnostics(left, leftDevice)}; right {TrackingDiagnostics(right, rightDevice)}";
            try
            {
                if (persistence != null)
                    persistence.enabled = false;
                leftDriver.trackingStateInput = new InputActionProperty(leftTracking);
                rightDriver.trackingStateInput = new InputActionProperty(rightTracking);
                Assert.That(leftTracking.controls, Does.Contain(leftDevice.trackingState),
                    "The authored left-hand tracking binding did not resolve against the fixture controller.");
                Assert.That(rightTracking.controls, Does.Contain(rightDevice.trackingState),
                    "The authored right-hand tracking binding did not resolve against the fixture controller.");
                Press(leftDevice.isTracked);
                Press(rightDevice.isTracked);
                InputSystem.Update();
                InputState.Change(leftDevice.trackingState, 3);
                InputState.Change(rightDevice.trackingState, 3);
                settings.DominantHand = BlockiverseControllerRole.Right;
                inventory.SetSlot(0, ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe));
                inventory.SetSlot(1, ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodAxe));
                inventory.SetSlot(2, ItemRegistry.Default.CreateItemStack(ItemId.FlintSickle));
                sync.SetSelectedHotbarSlot(0);
                yield return Until(() => right.Find("flint_pickaxe") != null, "initial pickaxe in right hand", CurrentState);
                Transform pickaxe = right.Find("flint_pickaxe");
                Assert.That(pickaxe.localPosition, Is.EqualTo(Vector3.zero));
                Assert.That(pickaxe.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(pickaxe.localScale, Is.EqualTo(Vector3.one));

                settings.DominantHand = BlockiverseControllerRole.Left;
                yield return Until(() => pickaxe.parent == left, "existing pickaxe moved to left hand", CurrentState);
                sync.SetSelectedHotbarSlot(1);
                yield return null;
                sync.SetSelectedHotbarSlot(2);
                yield return Until(() => left.Find("flint_sickle") != null, "sickle after rapid slot switch", CurrentState);
                Assert.That(right.Find("flint_pickaxe"), Is.Null);
                Assert.That(left.Find("flint_pickaxe"), Is.Null);
                Assert.That(left.Find("reedwood_axe"), Is.Null);

                InputState.Change(leftDevice.trackingState, 2); // Rotation alone leaves a stale grip position.
                yield return Until(() => left.Find("flint_sickle") == null, "hidden after partial tracking", CurrentState);
                InputState.Change(leftDevice.trackingState, 3);
                yield return Until(() => left.Find("flint_sickle") != null, "sickle after tracking recovered", CurrentState);
                inventory.SetSlot(2, new ItemStack(ItemId.BranchwoodLog, 1));
                yield return Until(() => left.Find("flint_sickle") == null, "cleared after selecting a block", CurrentState);
            }
            finally
            {
                leftDriver.trackingStateInput = originalLeftTracking;
                rightDriver.trackingStateInput = originalRightTracking;
                for (int i = 0; i < saved.Length; i++)
                    inventory.SetSlot(i, saved[i]);
                sync.SetSelectedHotbarSlot(originalSlot);
                settings.DominantHand = originalHand;
                if (persistence != null)
                    persistence.enabled = persist;
                InputSystem.RemoveDevice(leftDevice);
                InputSystem.RemoveDevice(rightDevice);
            }
        }

        static string TrackingDiagnostics(Transform hand, XRController device)
        {
            var driver = hand.GetComponent<TrackedPoseDriver>();
            InputAction action = driver.trackingStateInput.action;
            string controls = string.Join(", ", action.controls.Select(c =>
                $"{c.path}({c.device.deviceId})={((IntegerControl)c).ReadValue()} enabled={c.device.enabled}"));
            return $"driver={driver.isActiveAndEnabled}, action={action.name}/{action.type} enabled={action.enabled}, " +
                   $"bindings=[{string.Join(", ", action.bindings.Select(b => b.effectivePath))}], controls=[{controls}], " +
                   $"injected={device.deviceId}/{device.trackingState.ReadValue()}";
        }

        static IEnumerator Until(Func<bool> ready, string expected, Func<string> currentState)
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!ready() && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (!ready())
                Assert.Fail($"Expected {expected}. {currentState()}");
        }

        [UnityTearDown]
        public IEnumerator CleanUpPoseDrivers() => BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
    }
}
