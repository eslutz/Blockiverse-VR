using Blockiverse.MetaAvatars;
using Blockiverse.Gameplay;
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
                root.transform.SetPositionAndRotation(new Vector3(8, 2, -3), Quaternion.Euler(0, 73, 0));
                root.transform.localScale = Vector3.one * 1.2f;
                foreach (float eye in new[] { 1.1f, 1.7f })
                foreach (var offset in new[] { new Vector3(.2f, -.22f, .78f), new Vector3(.07f, -.09f, .1f),
                    new Vector3(.22f, -.75f, .06f), new Vector3(.32f, -.4f, .31f) })
                {
                    head.localPosition = Vector3.up * eye;
                    gripL.localPosition = head.localPosition + Vector3.Reflect(offset, Vector3.right);
                    gripR.localPosition = head.localPosition + offset;
                    gripR.localRotation = Quaternion.Euler(39, -61, 92);
                    Assert.That(tracking.GetRawInputTrackingState(out pose), Is.True);
                    Assert.That(Vector3.Distance(pose.rightController.position, gripR.localPosition), Is.LessThan(.0001f));
                    Assert.That(Vector3.Distance(pose.leftController.position, gripL.localPosition), Is.LessThan(.0001f));
                    Assert.That(Quaternion.Angle(pose.rightController.orientation, gripR.localRotation), Is.LessThan(.1f));
                    // The SDK consumes the OVR controller anchor. Reapply Meta's published
                    // runtime-model offset to recover each original OpenXR grip exactly.
                    Assert.That(tracking.GetInputTrackingState(out var sdk), Is.True);
                    foreach (bool isLeft in new[] { false, true })
                    {
                        var source = isLeft ? gripL : gripR;
                        var anchor = isLeft ? sdk.leftController : sdk.rightController;
                        var orientation = (Quaternion)anchor.orientation;
                        var model = (Vector3)anchor.position + orientation * new Vector3(0f, -.03f, -.04f);
                        Assert.That(Vector3.Distance(model, source.localPosition), Is.LessThan(.0001f));
                        Assert.That(Quaternion.Angle(orientation * Quaternion.Euler(-60f, 0f, 0f),
                            source.localRotation), Is.LessThan(.1f));
                    }
                    Assert.That(Vector3.Distance(sdk.headset.position, head.localPosition), Is.LessThan(.0001f));
                }
                var equipped = new BlockiverseXriInputControlDelegate(manager);
                // Only cube grips apply a custom thumb pose. Switching to another
                // category must leave the SDK in control of the opposite thumb.
                foreach (var (item, curl, block) in new[] {
                    ("branchwood_log", .70f, true), ("flint_pickaxe", .84f, false),
                    ("berry_cluster", .61f, false), ("lumen_lamp", .90f, false),
                    ("lantern", .90f, false), ("everlight_lantern", .90f, false),
                    ("glowwick", .90f, false), ("", 0f, false) })
                foreach (bool isLeft in new[] { true, false })
                {
                    float grip = HeldItemGeometry.FingerCurl(item, out var cube);
                    Assert.That(cube, Is.EqualTo(block), item);
                    manager.SetHeldGrip(isLeft, grip);
                    Assert.That(equipped.GetInputControlState(out var state), Is.True);
                    Assert.That(state.leftControllerState.handTrigger, Is.EqualTo(isLeft ? curl : 0).Within(.001f), item);
                    Assert.That(state.rightControllerState.handTrigger, Is.EqualTo(isLeft ? 0 : curl).Within(.001f), item);
                    manager.SetHeldGrip(isLeft, 0);
                }
                manager.SetHeldGrip(true, .63f);
                Assert.That(equipped.GetInputControlState(out var held), Is.True);
                Assert.That(held.leftControllerState.handTrigger, Is.EqualTo(.63f).Within(.001f));
                Assert.That(held.rightControllerState.handTrigger, Is.Zero);
                manager.SetHeldGrip(true, 0);
                Assert.That(equipped.GetInputControlState(out held), Is.True);
                Assert.That(held.leftControllerState.handTrigger, Is.Zero);
                manager.SetHeldGrip(true, HeldItemGeometry.FingerCurl("branchwood_log"));
                InputState.Change(left.trackingState, 2); // Rotation alone is an incomplete grip.
                Assert.That(equipped.GetInputControlState(out var lost), Is.True);
                Assert.That(lost.leftControllerState.handTrigger, Is.Zero);
                manager.SetHeldGrip(true, 0);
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
