using Blockiverse.MetaAvatars;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class MetaAvatarTrackingPlayModeTests : InputTestFixture
    {
        [Test]
        public void LostTrackingInvalidatesStalePosesAndControlsThenReconnects()
        {
            var hmd = InputSystem.AddDevice<XRHMD>();
            var left = InputSystem.AddDevice<XRController>();
            var right = InputSystem.AddDevice<XRController>();
            InputSystem.SetDeviceUsage(left, CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(right, CommonUsages.RightHand);
            var root = new GameObject("Avatar tracking test");
            try
            {
                var head = Child("Head");
                var gripL = Child("Left grip");
                var gripR = Child("Right grip");
                var manager = root.AddComponent<BlockiverseXriAvatarInputManager>();
                manager.ConfigureSources(root.transform, head, gripL, gripR);
                var tracking = new BlockiverseXriInputTrackingDelegate(root.transform, head, gripL, gripR);
                var controls = new BlockiverseXriInputControlDelegate();
                Assert.That(manager.HasUsableTracking, Is.False);
                Assert.That(tracking.GetRawInputTrackingState(out _), Is.False);
                foreach (TrackedDevice device in new TrackedDevice[] { hmd, left, right })
                {
                    Press(device.isTracked);
                    InputState.Change(device.trackingState, 3);
                }

                Assert.That(manager.HasUsableTracking, Is.True);
                Assert.That(tracking.GetRawInputTrackingState(out var pose), Is.True);
                Assert.That(pose.leftControllerActive && pose.rightControllerActive, Is.True);
                InputState.Change(left.trackingState, 2); // Rotation alone is an incomplete grip.
                Assert.That(tracking.GetRawInputTrackingState(out pose), Is.True);
                Assert.That(pose.leftControllerActive || pose.leftControllerVisible, Is.False);
                Assert.That(pose.rightControllerActive, Is.True);
                Assert.That(controls.GetInputControlState(out var buttons), Is.True);
                Assert.That(buttons.leftControllerState.isActive, Is.False);
                Assert.That(buttons.rightControllerState.isActive, Is.True);
                Assert.That(manager.HasUsableTracking, Is.True, "Single-controller play remains available.");

                InputSystem.RemoveDevice(right);
                Assert.That(manager.HasUsableTracking, Is.False);
                Assert.That(controls.GetInputControlState(out _), Is.False);
                InputState.Change(left.trackingState, 3);
                Assert.That(manager.HasUsableTracking, Is.True);
                gripL.gameObject.SetActive(false);
                Assert.That(manager.HasUsableTracking, Is.False);
                gripL.gameObject.SetActive(true);
                Release(hmd.isTracked);
                Assert.That(tracking.GetRawInputTrackingState(out _), Is.False);
                Press(hmd.isTracked);
                Assert.That(manager.HasUsableTracking, Is.True);

                Transform Child(string name)
                {
                    var transform = new GameObject(name).transform;
                    transform.SetParent(root.transform, false);
                    return transform;
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
