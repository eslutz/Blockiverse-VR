using System.Collections;
using Blockiverse.Core;
using Blockiverse.UI;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Tests.PlayMode
{
    public sealed partial class NpcVisitCardRayClickPlayModeTests
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator LeftPointerFromRightWristAcrossThePackAndBack() =>
            WithTrackedHands(false, Role.Left, true, FollowPointer);

        [UnityTest, Timeout(300000)]
        public IEnumerator RightPointerFromLeftWristAcrossThePackAndBack() =>
            WithTrackedHands(false, Role.Right, true, FollowPointer);

        IEnumerator FollowPointer(CardVisit player, XRController other)
        {
            var head = player.Head;
            var rig = player.Rig;
            var wrist = Find<HotbarStripController>();
            var inventory = Find<InventoryScreenController>();
            var craft = Find<CraftingScreenController>();
            var opposite = player.PressingHand == Role.Left ? rig.RightInteractionRay : rig.LeftInteractionRay;
            var space = opposite.GetComponentInParent<BlockiverseControllerAnchor>().transform.parent;
            var originalHand = rig.ActingHand;
            var originalSlot = player.Sync.SelectedHotbarSlotIndex;
            int slot = (originalSlot + 4) % 10;
            GameObject cursor = null;
            var forward = Quaternion.Euler(0, head.eulerAngles.y, 0);
            var idle = head.position + forward * new Vector3(0f, -.38f, .19f);
            yield return Aim(player, idle, -head.up);
            Assert.That(wrist.IsWristMenuOpen, Is.False);
            Assert.That(wrist.GetComponent<Collider>().enabled, Is.False, "The hidden wrist cannot catch a world ray.");

            // Glance at the other wrist, then put it down. The surface must stay put.
            float side = player.PressingHand == Role.Left ? 1 : -1;
            var glance = head.position + forward * new Vector3(.05f * side, -.08f, .51f);
            var rotation = Quaternion.LookRotation(glance - head.position) * Quaternion.Euler(-50, 0, 0);
            InputState.Change(other.devicePosition, space.InverseTransformPoint(glance));
            InputState.Change(other.deviceRotation, Quaternion.Inverse(space.rotation) * rotation);
            yield return Until(() => wrist.IsWristMenuOpen, () => "the other wrist to open on a deliberate glance");
            var still = wrist.transform.position;
            InputState.Change(other.devicePosition, space.InverseTransformPoint(idle));
            InputState.Change(other.deviceRotation, Quaternion.Euler(0, 180, 0));
            yield return null;
            yield return null;
            Assert.That(wrist.transform.position, Is.EqualTo(still));
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
            Assert.That(opposite.raycastMask.value, Is.EqualTo(BlockiverseProject.VoxelInteractionRaycastLayerMask));
            Assert.That(player.Ray.raycastMask.value & BlockiverseProject.PanelLayerMask, Is.Not.Zero);
            yield return PointAndClick(wrist, wrist.Root.Q("bv-hotbar-slot-" + slot), true);
            Assert.That(player.Sync.SelectedHotbarSlotIndex, Is.EqualTo(slot));
            Assert.That(wrist.IsWristMenuOpen, Is.True);
            yield return PointAndClick(wrist, wrist.Root.Q("bv-tile-0"));
            yield return Until(() => inventory.AcceptsInput, () => "Pack after Trigger on the first tile");
            Assert.That(wrist.IsWristMenuOpen, Is.False);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);
            Assert.That(player.Ray.raycastMask.value, Is.EqualTo(BlockiverseProject.PanelLayerMask));
            Assert.That(opposite.raycastMask.value, Is.EqualTo(BlockiverseProject.PanelLayerMask));
            yield return PointAndClick(inventory, inventory.Root.Q("bv-tab-craft"));
            yield return Until(() => craft.AcceptsInput, () => "Craft after Trigger on its tab");
            yield return PointAndClick(craft, craft.Root.Q("bv-ready-only"));
            var list = craft.Root.Q<ListView>("bv-recipes");
            yield return Until(() => list.itemsSource.Count > 10 && list.Q<ScrollView>().verticalScroller.highValue > 0f,
                () => "the full list of recipes to lay out");
            var recipe = craft.VisibleRecipes[0].Output.ItemId;
            yield return PointAndClick(craft, list.Q<Button>("bv-pin-" + recipe.Value));
            Assert.That(player.Sync.RecipePin.PinnedOutputId, Is.EqualTo(recipe));
            Assert.That(craft.VisibleRecipes[0].Output.ItemId, Is.EqualTo(recipe));

            var turn = rig.ActiveTurnHand == player.PressingHand ? player.Device : other;
            var axis = turn.GetChildControl<StickControl>("thumbstick");
            var scroll = list.Q<ScrollView>();
            InputState.Change(axis, Vector2.down);
            yield return Until(() => scroll.scrollOffset.y > 30f, () => "the turn stick to scroll the list under either ray");
            InputState.Change(axis, Vector2.zero);
            Assert.That(rig.ScrollOwnsStick, Is.True);
            yield return PointAndClick(craft, craft.Root.Q("bv-tab-items"));
            yield return Until(() => inventory.AcceptsInput, () => "Items after Trigger on its tab");
            yield return PointAndClick(inventory, inventory.Root.Q("bv-close"));
            yield return Until(() => BlockiverseRuntimeState.AllowWorldInput, () => "world input after Close");
            Assert.That(rig.ActingHand, Is.EqualTo(originalHand), "Panel clicks must not transfer the held tool.");
            Assert.That(player.Sync.SelectedHotbarSlotIndex, Is.EqualTo(slot));
            Assert.That(player.Ray.raycastMask.value, Is.EqualTo(BlockiverseProject.VoxelInteractionRaycastLayerMask));

            // The pose-free shortcut uses the same panel, collider, actions and dot.
            yield return Aim(player, idle, Vector3.back);
            var stick = turn.GetChildControl<ButtonControl>("thumbstickClicked");
            Press(stick);
            yield return null;
            yield return null;
            Release(stick);
            yield return Until(() => wrist.IsWristMenuOpen, () => "the wrist menu from a turn-stick click");
            Assert.That(Vector3.Distance(head.position, wrist.transform.position), Is.EqualTo(1f).Within(.01f));
            yield return PointAndClick(wrist, wrist.Root.Q("bv-hotbar-slot-" + originalSlot));
            Assert.That(player.Sync.SelectedHotbarSlotIndex, Is.EqualTo(originalSlot));
            Press(stick);
            yield return null;
            Release(stick);
            yield return null;
            yield return null;
            Assert.That(wrist.IsWristMenuOpen, Is.False);
            Assert.That(wrist.GetComponent<Collider>().enabled, Is.False);

            IEnumerator PointAndClick(Component panel, VisualElement target, bool checkGrip = false)
            {
                Assert.That(target, Is.Not.Null);
                yield return null;
                yield return null;
                yield return Until(() => target.panel != null && target.layout.width > 0f && target.layout.height > 0f,
                    () => target.name + " to have a layout");
                Physics.SyncTransforms();
                Vector3 point = CentreInWorld(panel, target);
                var origin = head.position + forward * new Vector3(-.09f * side, -.12f, .11f);
                yield return Aim(player, origin, (point - origin).normalized);
                Assert.That(player.Ray.TryGetCurrent3DRaycastHit(out var hit), Is.True, target.name);
                Assert.That(hit.collider, Is.SameAs(panel.GetComponent<Collider>()), target.name);
                Assert.That(Vector3.Distance(hit.point, point), Is.LessThan(.01f), target.name);
                var dot = GameObject.Find(player.PressingHand + " pointer hit");
                if (cursor != null) Assert.That(dot, Is.SameAs(cursor));
                cursor = dot;
                PointerRendering.AssertVisible(head, dot, hit.point);
                Assert.That(player.PanelInput.interactionLayers.value, Is.EqualTo(BlockiverseProject.PanelLayerMask));
                if (checkGrip)
                {
                    var grip = player.Device.GetChildControl<ButtonControl>("gripPressed");
                    Press(grip);
                    yield return null;
                    yield return null;
                    Release(grip);
                    yield return null;
                    Assert.That(player.Sync.SelectedHotbarSlotIndex, Is.EqualTo(originalSlot), "Grip must not click UI.");
                }
                Press(player.Trigger);
                yield return null;
                yield return null;
                Assert.That(player.Ray.uiPressInput.ReadIsPerformed(), Is.True, target.name);
                Release(player.Trigger);
                yield return null;
                yield return null;
                yield return null;
            }
        }
    }
}
