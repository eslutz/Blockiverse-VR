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
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            var input = Object.FindFirstObjectByType<BlockiverseInputRig>();
            var sync = Object.FindFirstObjectByType<MultiplayerSurvivalSync>();
            var settings = input.GetComponent<BlockiverseComfortSettings>();
            var persistence = input.GetComponent<BlockiverseSettingsPersistence>();
            var hands = input.GetComponentsInChildren<BlockiverseControllerAnchor>(true);
            Transform left = hands.Single(hand => hand.Role == BlockiverseControllerRole.Left).transform;
            Transform right = hands.Single(hand => hand.Role == BlockiverseControllerRole.Right).transform;
            var rightDevice = InputSystem.AddDevice<XRController>();
            var leftDevice = InputSystem.AddDevice<XRController>();
            BlockiverseControllerRole originalHand = settings.DominantHand;
            bool persist = persistence != null && persistence.enabled;
            int originalSlot = sync.SelectedHotbarSlotIndex;
            Inventory inventory = sync.LocalInventory;
            ItemStack[] saved = { inventory.GetSlot(0), inventory.GetSlot(1), inventory.GetSlot(2) };
            string CurrentState() =>
                $"hand={input.ActiveToolHand}, left tracked={left.GetComponent<BlockiverseControllerAnchor>().IsTracked}, " +
                $"right tracked={right.GetComponent<BlockiverseControllerAnchor>().IsTracked}, " +
                $"published tracking={sync.LocalToolHandTracked}, slot={sync.SelectedHotbarSlotIndex}, " +
                $"tool={sync.LocalEquippedToolId}, keyboard={BlockiverseKeyboardHandVisibilityController.KeyboardVisible}.";
            try
            {
                if (persistence != null)
                    persistence.enabled = false;
                InputSystem.SetDeviceUsage(leftDevice, CommonUsages.LeftHand);
                InputSystem.SetDeviceUsage(rightDevice, CommonUsages.RightHand);
                Press(leftDevice.isTracked);
                Press(rightDevice.isTracked);
                Set(leftDevice.trackingState, 3);
                Set(rightDevice.trackingState, 3);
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

                Set(leftDevice.trackingState, 2); // Rotation alone leaves a stale grip position.
                yield return Until(() => left.Find("flint_sickle") == null, "hidden after partial tracking", CurrentState);
                Set(leftDevice.trackingState, 3);
                yield return Until(() => left.Find("flint_sickle") != null, "sickle after tracking recovered", CurrentState);
                inventory.SetSlot(2, new ItemStack(ItemId.BranchwoodLog, 1));
                yield return Until(() => left.Find("flint_sickle") == null, "cleared after selecting a block", CurrentState);
            }
            finally
            {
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

        static IEnumerator Until(Func<bool> ready, string expected, Func<string> currentState)
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!ready() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(ready(), Is.True, $"Expected {expected}. {currentState()}");
        }

        [UnityTearDown]
        public IEnumerator CleanUpPoseDrivers() => BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
    }
}
