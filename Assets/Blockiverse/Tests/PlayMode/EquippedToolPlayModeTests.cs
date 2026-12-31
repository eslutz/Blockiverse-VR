using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.UI;
using Blockiverse.Survival;
using Blockiverse.VR;
using Blockiverse.Voxel;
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
    public sealed class EquippedToolPlayModeTests : BlockiverseInputPlayModeFixture
    {
        [UnityTest]
        public IEnumerator DropsUseBoundedPhysicsThenRestAtTheHostPoint()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            var root = new GameObject("Pile observer");
            BlockiverseRuntimeState.SetRouterState(false, true);
            var view = Object.FindAnyObjectByType<BlockiverseInputRig>().GetComponent<BlockiverseGroundItemPresenter>();
            try
            {
                var at = Vector3.up * GroundItemStore.CenterHeight;
                root.transform.position = at + Vector3.back;
                var drops = new List<GroundItemView> { new(1, ItemId.Graystone.Value, at) };
                view.ShowNearby(drops, root.transform, 0);
                drops.Add(new GroundItemView(2, ItemId.WorkPlank.Value, at + Vector3.right * .334f));
                view.ShowNearby(drops, root.transform, 0);
                var body = System.Array.Find(Object.FindObjectsByType<Rigidbody>(),
                    b => b.name == "Drop contact" && !b.isKinematic);
                Assert.That(body, Is.Not.Null);
                Assert.That(body.angularVelocity.sqrMagnitude, Is.GreaterThan(0));
                Assert.That(1 << body.gameObject.layer & BlockiverseProject.PointerRaycastLayerMask, Is.Zero);
                yield return new WaitForSecondsRealtime(.9f);
                view.ShowNearby(drops, root.transform, 0);
                Assert.That(body.isKinematic, Is.True);
                Assert.That(body.position, Is.EqualTo(drops[1].Position));
                view.Hide();
                Assert.That(body.gameObject.activeSelf, Is.False);
            }
            finally { Object.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator DroppedModelsStayGroundedAndFixedWhileTheEyeCirclesAndFocusChanges()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            var rig = Object.FindAnyObjectByType<BlockiverseInputRig>();
            var items = rig.GetComponent<BlockiverseItemIconLibrary>();
            var view = rig.GetComponent<BlockiverseGroundItemPresenter>();
            var eye = new GameObject("Orbiting observer");
            var grip = new GameObject("Comparison hand");
            try
            {
                BlockiverseRuntimeState.SetRouterState(false, true);
                foreach (var item in new[] { ItemId.ResinKnot, ItemId.WorkPlank, ItemId.BerryCluster })
                {
                    view.Hide();
                    var at = new Vector3(2, 1 + GroundItemStore.CenterHeight, 3);
                    var visible = new[] { new GroundItemView(1, item.Value, at) };
                    eye.transform.position = at + Vector3.back;
                    view.ShowNearby(visible, eye.transform, 0);
                    var root = GameObject.Find("Dropped item");
                    Assert.That(root, Is.Not.Null, item.Value);
                    var art = root.GetComponentInChildren<MeshFilter>();
                    Assert.That(items.TryCreateHeldItem(item.Value, grip.transform, out var held), Is.True);
                    Assert.That(art.sharedMesh, Is.SameAs(held.GetComponent<MeshFilter>().sharedMesh));
                    Assert.That(root.GetComponentInChildren<Collider>(), Is.Null);
                    var pose = art.transform.localToWorldMatrix;
                    var before = art.transform.InverseTransformPoint(eye.transform.position);
                    var bounds = art.sharedMesh.bounds;
                    float bottom = float.PositiveInfinity;
                    for (int i = 0; i < 8; ++i)
                    {
                        var signs = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                        var corner = bounds.center + Vector3.Scale(signs, bounds.extents);
                        bottom = Mathf.Min(bottom, art.transform.TransformPoint(corner).y);
                    }
                    Assert.That(bottom, Is.EqualTo(1).Within(.001f), item.Value);
                    eye.transform.position = at + Vector3.forward;
                    view.ShowNearby(visible, eye.transform, 1);
                    Assert.That(art.transform.localToWorldMatrix, Is.EqualTo(pose), "No hover scaling or billboarding");
                    Assert.That(Vector3.Distance(before, art.transform.InverseTransformPoint(eye.transform.position)),
                        Is.GreaterThan(.5f));
                    var tint = new MaterialPropertyBlock();
                    art.GetComponent<Renderer>().GetPropertyBlock(tint);
                    Assert.That(tint.GetColor("_BaseColor"), Is.Not.EqualTo(Color.white));
                    view.ShowNearby(visible, eye.transform, 0);
                    art.GetComponent<Renderer>().GetPropertyBlock(tint);
                    Assert.That(tint.GetColor("_BaseColor"), Is.EqualTo(Color.white));
                    Assert.That(art.transform.localToWorldMatrix, Is.EqualTo(pose));

                    // Removing the floor moves the host point immediately.
                    // The ray and palm follow the presented model until it lands.
                    var lower = at - Vector3.up;
                    visible[0] = new GroundItemView(1, item.Value, lower);
                    view.ShowNearby(visible, eye.transform, 0);
                    Assert.That(root.transform.position, Is.EqualTo(at));
                    var hit = BlockiverseGroundItemPresenter.FindTarget(visible, eye.transform.position, at,
                        new Ray(eye.transform.position, Vector3.back), 2, true, view);
                    Assert.That(hit.Id, Is.EqualTo(1));
                    Assert.That(hit.Position, Is.EqualTo(root.transform.position));
                    view.Hide();
                    view.ShowNearby(visible, eye.transform, 0);
                    Assert.That(root.transform.position, Is.EqualTo(lower), "Reload at the settled host point.");
                    Object.Destroy(held);
                }

                // Contact is cosmetic. A newly arriving block starts over the
                // older one but the same snapshot must restore side by side.
                view.Hide();
                var center = new Vector3(4.5f, 128.09f, 5.5f);
                var beside = center + Vector3.right * .334f;
                eye.transform.position = center + Vector3.back;
                var first = new GroundItemView(7, ItemId.WorkPlank.Value, center);
                var pair = new[] { first, new GroundItemView(8, ItemId.Graystone.Value, beside) };
                view.ShowNearby(new[] { first }, eye.transform, 0);
                view.ShowNearby(pair, eye.transform, 0);
                var above = center + Vector3.up * .4f;
                GroundItemView Grab(Vector3 hand) => BlockiverseGroundItemPresenter.FindTarget(
                    pair, eye.transform.position, hand, default, 2, true, view);
                Assert.That(Grab(above).Id, Is.EqualTo(8));
                Assert.That(Grab(center).Id, Is.EqualTo(7));
                view.Hide();
                view.ShowNearby(pair, eye.transform, 0);
                Assert.That(Grab(beside).Id, Is.EqualTo(8));
                Assert.That(Grab(center).Id, Is.EqualTo(7));
            }
            finally
            {
                view.Hide();
                BlockiverseRuntimeState.Reset();
                Object.Destroy(eye);
                Object.Destroy(grip);
            }
        }

        [Test]
        public void BlockPresentationFitsInsideEitherPalmWithoutChangingDropOrToolGeometry()
        {
            foreach (bool left in new[] { false, true })
            foreach (float size in new[] { .14f, 1f })
            {
                var bounds = new Bounds(Vector3.up * .01f, Vector3.one * size);
                var grip = HeldItemGeometry.GripFor("branchwood_log", left, bounds, false, .14f / size);
                Assert.That(size * grip.Scale, Is.InRange(.06f, .07f));
                var center = grip.Local.position + grip.Local.rotation * (bounds.center * grip.Scale);
                Assert.That(center.magnitude, Is.LessThan(.01f));
                Assert.That(HeldItemGeometry.GripFor("flint_pickaxe", left, bounds, true).Scale, Is.EqualTo(1f));
            }
        }

        [Test]
        public void GripSocketsSurviveHandRotationAndMirrorWithoutMovingTheTrackedGrip()
        {
            var bounds = new Bounds(Vector3.zero, new Vector3(.14f, .14f, .03f));
            foreach (string item in new[] { "berry_cluster", "resin_knot", "branchwood_log", "glowwick", "lumen_lamp",
                         "flint_pickaxe", "lantern", "everlight_lantern" })
            foreach (bool left in new[] { false, true })
            foreach (var rotation in new[] { Quaternion.identity, Quaternion.Euler(20, 89, -58), Quaternion.Euler(145, -8, 123) })
            {
                var profile = HeldItemGeometry.GripFor(item, left, bounds, item == "flint_pickaxe");
                var contact = rotation * (profile.Local.position + profile.Local.rotation * (profile.Socket * profile.Scale));
                Assert.That(contact.magnitude, Is.LessThan(.035f), item);
                Assert.That(profile.Bite.HasValue, Is.EqualTo(item == "berry_cluster"), item);
                if (item is "lantern" or "everlight_lantern")
                {
                    var model = rotation * profile.Local.rotation;
                    Assert.That(Vector3.Dot(model * Vector3.forward, rotation * Vector3.right), Is.GreaterThan(.999f), item);
                    Assert.That(Vector3.Dot(model * Vector3.up, rotation * Vector3.up), Is.GreaterThan(.999f), item);
                    Assert.That(profile.Local.position.y, Is.EqualTo(-HeldItemGeometry.HandleOffset(true)).Within(.0001f), item);
                }
            }
        }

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
            var input = Object.FindAnyObjectByType<BlockiverseInputRig>();
            var sync = Object.FindAnyObjectByType<MultiplayerSurvivalSync>();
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
            bool wasSingle = settings.SingleControllerEnabled;
            bool persist = persistence != null && persistence.enabled;
            int originalSlot = sync.SelectedHotbarSlotIndex;
            Inventory inventory = sync.LocalInventory;
            ItemStack[] saved = { inventory.GetSlot(0), inventory.GetSlot(1), inventory.GetSlot(2) };
            string CurrentState() =>
                $"hand={input.ActingHand}, left tracked={left.GetComponent<BlockiverseControllerAnchor>().IsTracked}, " +
                $"right tracked={right.GetComponent<BlockiverseControllerAnchor>().IsTracked}, " +
                $"published tracking={sync.LocalToolHandTracked}, slot={sync.SelectedHotbarSlotIndex}, " +
                $"tool={sync.LocalEquippedToolId}, keyboard={BlockiverseKeyboardHandVisibilityController.KeyboardVisible}; " +
                $"left {TrackingDiagnostics(left, leftDevice)}; right {TrackingDiagnostics(right, rightDevice)}";
            try
            {
                BlockiverseRuntimeState.SetRouterState(false, true);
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
                settings.SingleControllerEnabled = false;
                input.SetPreviewHand(BlockiverseControllerRole.Right);
                inventory.SetSlot(0, ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe));
                inventory.SetSlot(1, ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodAxe));
                inventory.SetSlot(2, ItemRegistry.Default.CreateItemStack(ItemId.FlintSickle));
                sync.SetSelectedHotbarSlot(0);
                yield return Until(() => right.Find("flint_pickaxe") != null, "initial pickaxe in right hand", CurrentState);
                Transform pickaxe = right.Find("flint_pickaxe");
                Assert.That(pickaxe.localPosition, Is.EqualTo(Vector3.zero));
                Assert.That(Vector3.Dot(pickaxe.up, right.forward), Is.GreaterThan(.999f));
                Assert.That(pickaxe.localScale, Is.EqualTo(Vector3.one));

                input.SetPreviewHand(BlockiverseControllerRole.Left);
                yield return null;
                Assert.That(pickaxe.parent, Is.SameAs(right), "Focus cannot move the equipped item.");
                sync.SetHandFocus(true);
                sync.SetSelectedHotbarSlot(1);
                yield return null;
                sync.SetSelectedHotbarSlot(2);
                yield return Until(() => left.Find("flint_sickle") != null, "sickle after rapid slot switch", CurrentState);
                Assert.That(right.Find("flint_pickaxe"), Is.SameAs(pickaxe));
                Assert.That(left.Find("flint_pickaxe"), Is.Null);
                Assert.That(left.Find("reedwood_axe"), Is.Null);

                IEnumerator CycleVisibility(Transform artwork)
                {
                    for (int i = 0; i < 30; i++)
                    {
                        InputState.Change(leftDevice.trackingState, 2);
                        yield return null;
                        Assert.That(artwork.gameObject.activeInHierarchy, Is.False);
                        InputState.Change(leftDevice.trackingState, 3);
                        BlockiverseRuntimeState.SetRouterState(true, false);
                        yield return null;
                        Assert.That(artwork.gameObject.activeInHierarchy, Is.False);
                        BlockiverseRuntimeState.SetRouterState(false, true);
                        yield return null;
                        Assert.That(artwork.gameObject.activeInHierarchy, Is.True);
                        Assert.That(left.Find(artwork.name), Is.SameAs(artwork));
                    }
                }
                yield return CycleVisibility(left.Find("flint_sickle"));
                inventory.SetSlot(2, ItemRegistry.Default.CreateItemStack(ItemId.LumenLamp));
                yield return Until(() => left.Find("lumen_lamp") != null, "held lamp", CurrentState);
                yield return CycleVisibility(left.Find("lumen_lamp"));
                inventory.SetSlot(2, ItemRegistry.Default.CreateItemStack(ItemId.Lantern));
                yield return Until(() => left.Find("lantern") != null, "standard lantern in left hand", CurrentState);
                var heldLamp = left.Find("lantern");
                var originalPose = new Pose(left.localPosition, left.localRotation);
                try
                {
                    // Rotate the tracked parent in a single frame to avoid writing to
                    // the device. Keep the camera and the grip centre fixed.
                    // Synthetic tracked controllers otherwise start at the rig's feet.
                    // Lift the grip clear of both the floor and the other held tool.
                    left.position += Vector3.up * 1.25f + Vector3.left * .46f;
                    var cameraRotation = Quaternion.Euler(14, -32, 0);
                    var focus = left.position - Vector3.up * .14f + Vector3.right * .094f;
                    var observer = focus - cameraRotation * Vector3.forward * .42f;
                    foreach (int degrees in new[] { 0, 60 })
                    {
                        left.rotation = Quaternion.Euler(0, 0, degrees);
                        Assert.That(Vector3.Dot(heldLamp.up, left.up), Is.GreaterThan(.999f));
                        Assert.That(Vector3.Dot(heldLamp.forward, left.right), Is.GreaterThan(.999f));
                        Assert.That(Vector3.Distance(heldLamp.position + heldLamp.up * HeldItemGeometry.LanternHandleHeight,
                            left.position), Is.LessThan(.005f));
                        PlayModePreview.Held("Lantern-Tilt-" + degrees, observer, cameraRotation);
                    }
                }
                finally { left.SetLocalPositionAndRotation(originalPose.position, originalPose.rotation); }
                inventory.SetSlot(2, new ItemStack(ItemId.BranchwoodLog, 1));
                yield return Until(() => left.Find("flint_sickle") == null, "cleared after selecting a block", CurrentState);
                yield return Until(() => left.Find("branchwood_log") != null, "held block", CurrentState);
                var block = left.Find("branchwood_log").GetComponent<MeshFilter>();
                Assert.That(block, Is.Not.Null);
                Assert.That(block.sharedMesh.bounds.size.x, Is.InRange(0.1f, 0.2f));
                void CheckSocket(MeshFilter displayed, bool isLeft)
                {
                    var artwork = displayed.transform;
                    var socket = HeldItemGeometry.GripFor(artwork.name, isLeft, displayed.sharedMesh.bounds, false);
                    var fingers = artwork.TransformPoint(socket.Socket);
                    Assert.That(Vector3.Distance(artwork.parent.position, fingers), Is.LessThan(.035f),
                        "The model's grip point belongs inside the fingers.");
                    Assert.That(artwork.parent.Cast<Transform>().Count(child => child.name == artwork.name), Is.EqualTo(1));
                }
                CheckSocket(block, true);
                BlockiverseRuntimeState.SetRouterState(true, false);
                yield return null;
                Assert.That(block.gameObject.activeInHierarchy, Is.False);
                var pack = new BlockiverseRuntimeState.Publisher();
                pack.Publish(isGamePaused: true, allowWorldInput: false, inTitleWorld: false, inPack: true);
                yield return null;
                Assert.That(left.Find("branchwood_log"), Is.SameAs(block.transform));
                Assert.That(block.gameObject.activeInHierarchy, Is.True);
                inventory.SetSlot(2, new ItemStack(ItemId.FieldBandage, 1));
                yield return Until(() => left.Find("field_bandage") != null, "held consumable", CurrentState);
                var bandage = left.Find("field_bandage").GetComponent<MeshFilter>();
                Assert.That(bandage, Is.Not.Null);
                Assert.That(bandage.gameObject.activeInHierarchy, Is.True, "The new item must appear while Pack is open.");
                BlockiverseRuntimeState.SetRouterState(false, true);
                Assert.That(bandage.sharedMesh.bounds.size.z, Is.GreaterThan(0.01f));
                CheckSocket(bandage, true);
                Assert.That((bandage.transform.localRotation * Vector3.forward).x, Is.Negative);
                input.SetPreviewHand(BlockiverseControllerRole.Right);
                sync.EquipHand(false, 2);
                yield return Until(() => right.Find("field_bandage") != null && left.Find("field_bandage") == null,
                    "explicit bandage transfer", CurrentState);
                bandage = right.Find("field_bandage").GetComponent<MeshFilter>();
                Assert.That((bandage.transform.localRotation * Vector3.forward).x, Is.Positive);
                CheckSocket(bandage, false);
                BlockiverseRuntimeState.SetRouterState(true, false);
                yield return Until(() => !bandage.gameObject.activeInHierarchy, "hidden in menus", CurrentState);
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                leftDriver.trackingStateInput = originalLeftTracking;
                rightDriver.trackingStateInput = originalRightTracking;
                for (int i = 0; i < saved.Length; i++)
                    inventory.SetSlot(i, saved[i]);
                sync.SetSelectedHotbarSlot(originalSlot);
                settings.SingleControllerEnabled = wasSingle;
                if (persistence != null)
                    persistence.enabled = persist;
                InputSystem.RemoveDevice(leftDevice);
                InputSystem.RemoveDevice(rightDevice);
            }
        }

        [UnityTest]
        public IEnumerator GripPicksUpDroppedItemAndTriggerUsesItOnlyOnTheNextPress()
        {
#if UNITY_EDITOR
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
#endif
            InputSystem.RegisterLayout(@"{
                ""name"": ""BlockiverseTestController"", ""extend"": ""XRController"",
                ""controls"": [
                    {""name"":""gripPressed"", ""layout"":""Button""},
                    {""name"":""triggerPressed"", ""layout"":""Button""}
                ]
            }");
            var device = (XRController)InputSystem.AddDevice("BlockiverseTestController");
            InputSystem.SetDeviceUsage(device, CommonUsages.RightHand);
            var grip = device.GetChildControl<ButtonControl>("gripPressed");
            var trigger = device.GetChildControl<ButtonControl>("triggerPressed");
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;

            var input = Object.FindAnyObjectByType<BlockiverseInputRig>();
            var sync = Object.FindAnyObjectByType<MultiplayerSurvivalSync>();
            var menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
            var manager = Object.FindAnyObjectByType<CreativeWorldManager>();
            var persist = input.GetComponent<BlockiverseSettingsPersistence>();
            var settings = input.GetComponent<BlockiverseComfortSettings>();
            var hand = input.GetComponentsInChildren<BlockiverseControllerAnchor>(true)
                .Single(candidate => candidate.Role == BlockiverseControllerRole.Right);
            var driver = hand.GetComponent<TrackedPoseDriver>();
            var originalTracking = driver.trackingStateInput;
            var originalPosition = driver.positionInput;
            var originalActions = input.InputActions;
            var actions = InputActionAsset.FromJson(originalActions.ToJson());
            using InputAction tracking = originalTracking.action.Clone();
            using InputAction position = originalPosition.action.Clone();
            bool wasPersisting = persist != null && persist.enabled;
            bool single = settings.SingleControllerEnabled;
            var role = settings.SingleControllerHand;
            GameObject floor = null;
            string State() => $"tracked={hand.IsTracked}, allowed={BlockiverseRuntimeState.AllowWorldInput}, " +
                $"title={BlockiverseRuntimeState.InTitleWorld}, item={sync.LocalEquippedItemId}, " +
                $"slot={sync.SelectedHotbarSlotIndex}, result={sync.LastCommandResult.FailureReason}, " +
                $"role={input.ActingHand}, grip={grip.isPressed}, trigger={trigger.isPressed}, " +
                $"ray={input.TryGetInteractionRayPose(hand.Role, out _, out _)}, hand={hand.transform.position}, " +
                $"head={input.HeadPoseDriver.transform.position}, mode={sync.CurrentMode}, " +
                $"ground={sync.VisibleGroundItems.Count}/{sync.GroundItems.Count}, " +
                $"rig={input.isActiveAndEnabled}, bridge={input.GetComponent<BlockiverseCreativeInputBridge>()?.isActiveAndEnabled}, " +
                $"presenter={input.GetComponent<BlockiverseGroundItemPresenter>()?.isActiveAndEnabled}, " +
                $"syncCount={Object.FindObjectsByType<MultiplayerSurvivalSync>().Length}";
            try
            {
                if (persist != null)
                    persist.enabled = false;
                yield return BlockiversePlayModeSceneTestUtility.EnterNewWorld(menu, input, "Drop pickup", 6401);
                Assert.That(manager.GameMode, Is.EqualTo(WorldGameMode.Survival), State());
                settings.SingleControllerHand = BlockiverseControllerRole.Right;
                settings.SingleControllerEnabled = true;
                input.Configure(actions);
                driver.trackingStateInput = new InputActionProperty(tracking);
                driver.positionInput = new InputActionProperty(position);
                Press(device.isTracked);
                InputState.Change(device.trackingState, 3);
                yield return null;

                Transform head = input.HeadPoseDriver.transform;
                input.transform.position += new Vector3(5.5f, manager.World.Bounds.Height - 3.5f, 5.5f) - head.position;
                // The drop stays fixed while the renderer is cycled. Give the elevated rig
                // support so gravity cannot pull the tracked hand out of reach on slow frames.
                floor = new GameObject("Pickup test floor") { layer = BlockiverseProject.InteractionLayerIndex };
                var capsule = input.GetComponent<CharacterController>();
                var support = floor.AddComponent<BoxCollider>();
                support.size = new Vector3(4f, 1f, 4f);
                Physics.SyncTransforms();
                floor.transform.position = capsule.bounds.center - Vector3.up * (capsule.bounds.extents.y + 0.5f);
                Physics.SyncTransforms();
                yield return null;
                sync.ConfigureLocalTrackedHead(head);
                sync.RestoreLocalInventory(new Inventory(ItemRegistry.Default), 0);
                // The host uses live voxels for support, independent of the
                // temporary physics platform under the tracked test rig.
                int top = Mathf.RoundToInt(head.position.y - 1.5f);
                floor.transform.position = new Vector3(capsule.bounds.center.x, top - .5f, capsule.bounds.center.z);
                Physics.SyncTransforms();
                for (int x = 3; x <= 7; ++x)
                for (int z = 3; z <= 7; ++z)
                    manager.World.SetBlock(new BlockPosition(x, top - 1, z), BlockRegistry.WorkPlank);
                sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.FieldBandage, 1));
                Assert.That(sync.TrySubmitDropOne(0, out _).Accepted, Is.True, State());
                Assert.That(sync.EquippedItem.IsEmpty, Is.True);
                Assert.That(sync.LocalInventory.CountOf(ItemId.FieldBandage), Is.Zero);
                Assert.That(sync.VisibleGroundItems.Count, Is.EqualTo(1));
                Assert.That(sync.GroundItems.Items[0].Stack.Count, Is.EqualTo(1));
                Vector3 point = sync.VisibleGroundItems[0].Position;
                Assert.That(point.y, Is.EqualTo(top + GroundItemStore.CenterHeight).Within(.001f));
                yield return new WaitForSecondsRealtime(.5f);
                // The palm can grab a nearby stack while the pointer is looking past it.
                var palm = point + hand.transform.right * 0.15f;
                InputState.Change(device.devicePosition, hand.transform.parent.InverseTransformPoint(palm));
                yield return null;
                yield return null;
                Assert.That(Vector3.Distance(hand.transform.position, point), Is.LessThan(0.19f), State());
                Assert.That(sync.VisibleGroundItems.Count, Is.EqualTo(1), State());
                yield return Until(() => GameObject.Find("Dropped item") != null, "pooled drop model", State);
                var ground = GameObject.Find("Dropped item");
                Assert.That(ground.GetComponentInChildren<MeshFilter>().sharedMesh, Is.Not.Null);
                Assert.That(ground.GetComponentInChildren<Collider>(), Is.Null);
                var drops = input.GetComponent<BlockiverseGroundItemPresenter>();
                drops.enabled = false;
                yield return null;
                Assert.That(ground.activeSelf, Is.False, "The input bridge reactivated a disabled drop view.");
                Assert.That(sync.VisibleGroundItems.Count, Is.EqualTo(1));
                drops.enabled = true;
                yield return Until(() => ground.activeSelf, "drop restored after enabling", State);

                // A scene unload can destroy a root model while the rig persists.
                // Recreate just the lost view without changing the authoritative stack.
                UnityEngine.Object.Destroy(ground);
                yield return null;
                yield return null;
                ground = GameObject.Find("Dropped item");
                Assert.That(ground, Is.Not.Null, "The pool retained a destroyed renderer.");
                Assert.That(sync.VisibleGroundItems.Count, Is.EqualTo(1));
                Assert.That(sync.LocalInventory.CountOf(ItemId.FieldBandage), Is.Zero, "A stack changed before grip.");

                // Give the bandage a real use so the full-health guard cannot mask accidental consumption.
                var health = Object.FindAnyObjectByType<SurvivalVitalsRuntime>().Vitals;
                health.ApplyDamage(35);
                int beforePickup = health.CurrentHealth;

                // Press both in one input update. A successful grip must consume the
                // trigger edge so the just-equipped stack is not immediately spent.
                // Use a single state event. Two independently queued button changes on
                // the same device may overwrite the other's bit in the shared state.
                Assert.That(Vector3.Distance(hand.transform.position, sync.VisibleGroundItems[0].Position),
                    Is.LessThan(0.19f), "Hand left direct reach while cycling the drop view. " + State());
                using (StateEvent.From(device, out var state))
                {
                    grip.WriteValueIntoEvent(1f, state);
                    trigger.WriteValueIntoEvent(1f, state);
                    InputSystem.QueueEvent(state);
                }
                // Let the player's normal input update deliver both edges to the rig.
                yield return null;
                Assert.That(grip.isPressed && trigger.isPressed, Is.True, State());
                Assert.That(sync.VisibleGroundItems.Count, Is.Zero, State());
                var flight = drops.transform.Find("Collected item");
                Assert.That(flight != null && flight.gameObject.activeSelf, Is.True, State());
                Assert.That(Vector3.Distance(flight.position, point), Is.LessThan(.001f),
                    "A direct pickup must start at the stack, even when the pointer is aimed elsewhere.");
                Assert.That(sync.EquippedItem.ItemId, Is.EqualTo(ItemId.FieldBandage), State());
                Assert.That(sync.EquippedItem.Count, Is.EqualTo(1));
                Assert.That(health.CurrentHealth, Is.EqualTo(beforePickup), State());
                Release(trigger);
                yield return Until(() => hand.transform.Find("field_bandage") != null, "picked-up item in hand", State);
                yield return Until(() => !ground.activeSelf, "pickup reached the hand", State);
                Press(trigger);
                yield return null;
                Assert.That(sync.EquippedItem.IsEmpty, Is.True, State());
                Assert.That(health.CurrentHealth, Is.GreaterThan(beforePickup), State());
                yield return Until(() => hand.transform.Find("field_bandage") == null, "consumed item hidden", State);
                Release(trigger);
                yield return null;
                Release(grip);

                // Grip uses the same pickup verb across direct and pointed reach.
                yield return null;
                Assert.That(trigger.isPressed || grip.isPressed, Is.False, State());
                Assert.That(input.TryGetInteractionRayPose(hand.Role, out var origin, out var direction), Is.True);
                // Put the next drop beyond automatic collection but in front of the support.
                var bridge = input.GetComponent<BlockiverseCreativeInputBridge>();
                Vector3 onRay = head.position + Vector3.ProjectOnPlane(direction, Vector3.up).normalized * 1.7f;
                onRay.y = top + GroundItemStore.CenterHeight;
                var moved = hand.transform.position + (onRay - origin) - .55f * direction;
                InputState.Change(device.devicePosition, hand.transform.parent.InverseTransformPoint(moved));
                yield return null;
                yield return null;
                Vector3 aimed = onRay + Vector3.Cross(Vector3.up, direction).normalized * .07f;
                Assert.That(Vector3.Distance(head.position, aimed),
                    Is.InRange(MultiplayerSurvivalSync.CollectionRadius + .01f, MultiplayerSurvivalSync.PickupRadius));
                Assert.That(Vector3.Distance(hand.transform.position, aimed), Is.GreaterThan(0.2f));
                ItemStack tool = ItemRegistry.Default.CreateItemStack(ItemId.FlintAxe);
                sync.GroundItems.Spawn(tool, aimed.x, aimed.y, aimed.z,
                    manager.WorldTimeClock?.TotalElapsedTicks ?? 0);
                yield return new WaitForSecondsRealtime(.5f);
                yield return null;
                var aim = bridge.ReadAim(hand.Role);
                Assert.That(aim.Context.Drop, Is.EqualTo(sync.VisibleGroundItems.Single().Id), State());
                Assert.That(aim.HitPoint.HasValue, Is.True, State());
                Assert.That(Vector3.Distance(aim.HitPoint.Value, onRay), Is.LessThan(.002f),
                    "A volume hit must keep the dot on the pointer.");
                Press(grip);
                yield return null;
                Assert.That(sync.VisibleGroundItems.Count, Is.Zero, State());
                Assert.That(flight.gameObject.activeSelf, Is.True, State());
                Assert.That(Vector3.Distance(flight.position, aimed), Is.LessThan(.001f),
                    "The pickup must start at the stack, even for a glancing hit.");
                Assert.That(sync.EquippedItem, Is.EqualTo(tool), State());
                yield return Until(() => hand.transform.Find("flint_axe") != null, "aimed tool in hand", State);
                Release(grip);
            }
            finally
            {
                settings.SingleControllerEnabled = single;
                settings.SingleControllerHand = role;
                if (floor != null)
                    Object.Destroy(floor);
                driver.trackingStateInput = originalTracking;
                driver.positionInput = originalPosition;
                input.Configure(originalActions);
                actions.Disable();
                Object.Destroy(actions);
                InputSystem.RemoveDevice(device);
                menu.ShowTitleScreen();
                if (persist != null)
                    persist.enabled = wasPersisting;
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
