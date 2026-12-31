using System.Collections;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Networking;
using Blockiverse.Core;
using Blockiverse.UI;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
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
            var forward = Quaternion.Euler(0, head.eulerAngles.y, 0);
            var idle = head.position + forward * new Vector3(0f, -.38f, .19f);
            yield return Aim(player, idle, -head.up);
            Assert.That(wrist.IsWristMenuOpen, Is.False);
            Assert.That(wrist.GetComponent<Collider>().enabled, Is.False, "The hidden wrist cannot catch a world ray.");

            // Looking reveals only the wrist button. Use the other tracked
            // hand's real interactor to open the stationary panel.
            // Cover both an already active pointer and a consumed handoff.
            if (player.PressingHand == Role.Left) yield return AcquirePointer(OtherHand(player, other));
            var initialPointer = rig.PointerHand;
            float side = player.PressingHand == Role.Left ? 1 : -1;
            var glance = head.position + forward * new Vector3(.05f * side, -.08f, .51f);
            var rotation = Quaternion.LookRotation(glance - head.position) * Quaternion.Euler(-50, 0, 0);
            InputState.Change(other.devicePosition, space.InverseTransformPoint(glance));
            InputState.Change(other.deviceRotation, Quaternion.Inverse(space.rotation) * rotation);
            var launch = wrist.Root.Q<Button>("bv-wrist-launch");
            var wristBox = wrist.GetComponent<BoxCollider>();
            Assert.That(launch, Is.Not.Null);
            yield return Until(() => wristBox.enabled && launch.resolvedStyle.display == DisplayStyle.Flex &&
                launch.layout.width > 0f, () => "a clickable wrist button after a deliberate glance");
            Assert.That(wrist.IsWristMenuOpen, Is.False);
            Assert.That(rig.PointerHand, Is.EqualTo(initialPointer));
            Assert.That(wristBox.size.x, Is.EqualTo(.56f).Within(.02f));
            Assert.That(wristBox.size.y, Is.EqualTo(.56f).Within(.02f));
            yield return AcquirePointer(player);
            Assert.That(wristBox.enabled && !wrist.IsWristMenuOpen, Is.True,
                "Switching pointers must leave the button visible without activating it.");
            // Before selection the button follows the raised arm. An unpressed
            // controller continues pointing through its centre as it drifts.
            yield return PointAt(player, wrist, launch);
            var beforeDrift = wrist.transform.position;
            InputState.Change(other.devicePosition, space.InverseTransformPoint(glance + head.right * .01f));
            yield return null;
            yield return null;
            Assert.That(Vector3.Distance(wrist.transform.position, beforeDrift), Is.GreaterThan(.005f));
            Assert.That(wrist.IsWristMenuOpen, Is.False);
            var movingButton = BlockiverseRayDefaults.ReadHit(player.Ray);
            Assert.That(movingButton.OnPanel && movingButton.Contact.collider == wristBox, Is.True);
            PointerRendering.AssertWristDepth(head.GetComponent<Camera>(), player.Ray, wrist.transform,
                player.Cursor, "MovingButton");
            // Force a depth change after XRI's sample. Invoke the render phase
            // explicitly because a batch Editor need not submit an XR frame.
            var inputBridge = Find<BlockiverseCreativeInputBridge>();
            var buttonPosition = wrist.transform.position;
            try
            {
                wrist.transform.position += wrist.transform.forward * .012f;
                inputBridge.SendMessage("RefreshPanelPointers", SendMessageOptions.RequireReceiver);
                Assert.That(player.Cursor.activeInHierarchy, Is.True);
                PointerRendering.AssertWristDepth(head.GetComponent<Camera>(), player.Ray, wrist.transform,
                    player.Cursor, "LateButton");
                wrist.transform.position += wrist.transform.right * .12f;
                inputBridge.SendMessage("RefreshPanelPointers", SendMessageOptions.RequireReceiver);
                Assert.That(movingButton.TryPanelPoint(player.Ray, out _), Is.False);
                Assert.That(player.Cursor.activeSelf, Is.False, "A late miss must hide the old mark.");
                Assert.That(wrist.IsWristMenuOpen, Is.False);
            }
            finally
            {
                wrist.transform.position = buttonPosition;
                inputBridge.SendMessage("RefreshPanelPointers", SendMessageOptions.RequireReceiver);
            }
            InputState.Change(other.devicePosition, space.InverseTransformPoint(glance));
            yield return PointAndClick(player, wrist, launch, checkGrip: true);
            yield return Until(() => wrist.IsWristMenuOpen, () => "selection to open the wrist menu");
            Assert.That(launch.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            var still = wrist.transform.position;
            InputState.Change(other.devicePosition, space.InverseTransformPoint(idle));
            InputState.Change(other.deviceRotation, Quaternion.Euler(0, 180, 0));
            yield return null;
            yield return null;
            Assert.That(wrist.transform.position, Is.EqualTo(still));
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
            Assert.That(opposite.raycastMask.value, Is.EqualTo(BlockiverseProject.VoxelInteractionRaycastLayerMask));
            Assert.That(player.Ray.raycastMask.value & BlockiverseProject.PanelLayerMask, Is.Not.Zero);
            // The ray passes through the status band to the world, even though
            // the same controller can select the controls directly below it.
            var status = wrist.Root.Q("bv-status-band");
            var from = head.position + forward * new Vector3(-.09f * side, -.12f, .11f);
            yield return Aim(player, from, (CentreInWorld(wrist, status) - from).normalized);
            Assert.That(player.Ray.TryGetCurrent3DRaycastHit(out var top) && top.collider == wristBox, Is.False);
            Assert.That(wristBox.size.y, Is.EqualTo(2.7f).Within(.02f));
            Assert.That(wristBox.center.y, Is.EqualTo(-.7f).Within(.02f));
            var slotControl = wrist.Root.Q("bv-hotbar-slot-" + slot);
            yield return PointAt(player, wrist, slotControl);
            Assert.That(Vector3.Distance(still, head.position), Is.LessThan(.86f));
            Assert.That(BlockiverseRayDefaults.ReadHit(player.Ray).OnPanel, Is.True);
            var mask = player.Ray.raycastMask;
            player.Ray.raycastMask = BlockiverseProject.VoxelInteractionRaycastLayerMask;
            Assert.That(BlockiverseRayDefaults.ReadHit(player.Ray).Found, Is.False,
                "An XRI sample from the previous layer selection cannot outlive its mask.");
            player.Ray.raycastMask = mask;
            wristBox.enabled = false;
            Assert.That(BlockiverseRayDefaults.ReadHit(player.Ray).Found, Is.False,
                "A hidden target cannot keep an old dot until the next XRI update.");
            wristBox.enabled = true;
            // Keep the aiming hand still while the wrist that summoned the menu
            // moves. Check the real hit, both eye crops and the UI plane.
            for (int frame = 0; frame < 5; frame++)
            {
                var position = Vector3.Lerp(idle, glance, (frame + 1) / 5f);
                InputState.Change(other.devicePosition, space.InverseTransformPoint(position));
                yield return null;
                Assert.That(wrist.transform.position, Is.EqualTo(still));
                var hit = BlockiverseRayDefaults.ReadHit(player.Ray);
                Assert.That(hit.OnPanel && hit.Contact.collider == wristBox, Is.True);
                Assert.That(Vector3.Distance(hit.Contact.point, CentreInWorld(wrist, slotControl)),
                    Is.LessThan(.01f));
                PointerRendering.AssertVisible(head, player.Cursor, hit.Contact.point,
                    $"NearWristMotion-{frame}", wrist.transform);
                PointerRendering.AssertWristDepth(head.GetComponent<Camera>(), player.Ray, wrist.transform,
                    player.Cursor, $"NearWristMotion-{frame}");
            }
            InputState.Change(other.devicePosition, space.InverseTransformPoint(idle));
            yield return PointAndClick(player, wrist, slotControl, true);
            Assert.That(player.Sync.SelectedHotbarSlotIndex, Is.EqualTo(slot));
            Assert.That(wrist.IsWristMenuOpen, Is.True);
            yield return PointAndClick(player, wrist, wrist.Root.Q("bv-tile-0"));
            yield return Until(() => inventory.AcceptsInput, () => "Pack after Trigger on the first tile");
            Assert.That(wrist.IsWristMenuOpen, Is.False);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);
            Assert.That(player.Ray.raycastMask.value, Is.EqualTo(BlockiverseProject.PanelLayerMask));
            Assert.That(opposite.raycastMask.value, Is.EqualTo(BlockiverseProject.PanelLayerMask));
            yield return PointAndClick(player, inventory, inventory.Root.Q("bv-tab-craft"));
            yield return Until(() => craft.AcceptsInput, () => "Craft after Trigger on its tab");
            yield return PointAndClick(player, craft, craft.Root.Q("bv-ready-only"));
            var list = craft.Root.Q<ListView>("bv-recipes");
            yield return Until(() => list.itemsSource.Count > 10 && list.Q<ScrollView>().verticalScroller.highValue > 0f,
                () => "the full list of recipes to lay out");
            var recipe = craft.VisibleRecipes[0].Output.ItemId;
            yield return PointAndClick(player, craft, list.Q<Button>("bv-pin-" + recipe.Value));
            Assert.That(player.Sync.RecipePin.Contains(recipe), Is.True);
            Assert.That(craft.VisibleRecipes[0].Output.ItemId, Is.EqualTo(recipe));

            var turn = rig.ActiveTurnHand == player.PressingHand ? player.Device : other;
            var axis = turn.GetChildControl<StickControl>("thumbstick");
            var scroll = list.Q<ScrollView>();
            yield return DragGutter(player, craft, scroll);
            InputState.Change(axis, Vector2.down);
            yield return Until(() => scroll.scrollOffset.y > 30f, () => "the turn stick to scroll the list under either ray");
            InputState.Change(axis, Vector2.zero);
            Assert.That(rig.ScrollOwnsStick, Is.True);
            yield return PointAndClick(player, craft, craft.Root.Q("bv-tab-items"));
            yield return Until(() => inventory.AcceptsInput, () => "Items after Trigger on its tab");
            yield return PointAndClick(player, inventory, inventory.Root.Q("bv-close"));
            yield return Until(() => BlockiverseRuntimeState.AllowWorldInput, () => "world input after Close");
            Assert.That(rig.ActingHand, Is.EqualTo(originalHand), "Panel clicks must not transfer the held tool.");
            Assert.That(player.Sync.SelectedHotbarSlotIndex, Is.EqualTo(slot));
            Assert.That(player.Ray.raycastMask.value, Is.EqualTo(BlockiverseProject.VoxelInteractionRaycastLayerMask));

            // The pose-free shortcut uses the same panel, collider, actions and dot.
            yield return Aim(player, idle, Vector3.back);
            var stick = (player.PressingHand == Role.Left ? player.Device : other).GetChildControl<ButtonControl>("menuButton");
            Press(stick);
            yield return null;
            yield return null;
            Release(stick);
            yield return Until(() => wrist.IsWristMenuOpen, () => "the wrist menu from Menu");
            Assert.That(Vector3.Distance(head.position, wrist.transform.position), Is.EqualTo(1f).Within(.01f));
            var originalControl = wrist.Root.Q("bv-hotbar-slot-" + originalSlot);
            yield return PointAt(player, wrist, originalControl);
            // Residents can walk between a live controller and a visible
            // panel at camp. Guarantee the overlap without moving any actor.
            var foreground = new GameObject("Foreground contact") { layer = BlockiverseProject.InteractionLayerIndex };
            try
            {
                var pivot = player.Ray.rayOriginTransform;
                foreground.transform.position = pivot.position + pivot.forward * .12f;
                var contact = foreground.AddComponent<CapsuleCollider>();
                contact.radius = .05f;
                contact.height = .2f;
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                var farHit = BlockiverseRayDefaults.ReadHit(player.Ray);
                Assert.That(farHit.OnPanel && farHit.Contact.collider == wristBox, Is.True);
                Assert.That(contact.Raycast(new Ray(pivot.position, pivot.forward), out _, farHit.Contact.distance),
                    Is.True, "A nearer world body overlaps the button.");
                PointerRendering.AssertVisible(head, player.Cursor, farHit.Contact.point, "FarWrist", wrist.transform);
                PointerRendering.AssertWristDepth(head.GetComponent<Camera>(), player.Ray, wrist.transform,
                    player.Cursor, "FarWrist");
                yield return PointAndClick(player, wrist, originalControl);
                Assert.That(player.Sync.SelectedHotbarSlotIndex, Is.EqualTo(originalSlot));
                Press(stick);
                yield return null;
                Release(stick);
                yield return null;
                yield return null;
                Assert.That(wrist.IsWristMenuOpen, Is.False);
                Assert.That(wrist.GetComponent<Collider>().enabled, Is.False);
                Assert.That(player.Ray.raycastMask.value, Is.EqualTo(BlockiverseProject.VoxelInteractionRaycastLayerMask));
                var after = BlockiverseRayDefaults.ReadHit(player.Ray);
                Assert.That(after.Found && !after.OnPanel && after.Contact.distance < farHit.Contact.distance, Is.True,
                    "The same ray must reach a foreground world target after dismissal.");
            }
            finally { Object.DestroyImmediate(foreground); }

            // Return to a long Guide page through the wrist, then scroll its text with the turn stick.
            var journal = player.Journal;
            const string key = "Blockiverse.Journal.LastPage";
            bool hadBookmark = BlockiversePlayerStorage.HasKey(key);
            string saved = BlockiversePlayerStorage.GetString(key);
            try
            {
                BlockiversePlayerStorage.SetString(key, "Guide/crafting/stout_pole");
                Press(stick);
                yield return null;
                Release(stick);
                yield return Until(() => wrist.IsWristMenuOpen, () => "the launcher for the Journal");
                yield return PointAndClick(player, wrist, wrist.Root.Q("bv-tile-1"));
                yield return Until(() => journal.AcceptsInput, () => "the Journal after Trigger on its tile");
                Assert.That(journal.Root.Q<Label>("bv-npc-heading").text, Is.EqualTo("Stout Pole"));
                var notes = journal.Root.Q<ScrollView>("bv-npc-notes");
                yield return PointAt(player, journal, notes.contentViewport);
                yield return DragGutter(player, journal, notes);
                InputState.Change(axis, Vector2.down);
                yield return Until(() => notes.scrollOffset.y > 30f, () => "the bookmarked page to scroll");
                InputState.Change(axis, Vector2.up);
                yield return Until(() => notes.scrollOffset.y < 2f, () => "return to the start of the page");
                InputState.Change(axis, Vector2.zero);
                yield return PointAndClick(player, journal, journal.Root.Q("bv-close"));
                yield return Until(() => BlockiverseRuntimeState.AllowWorldInput, () => "world input after Journal");
            }
            finally
            {
                InputState.Change(axis, Vector2.zero);
                if (hadBookmark) BlockiversePlayerStorage.SetString(key, saved);
                else BlockiversePlayerStorage.DeleteKey(key);
            }
        }

        static CardVisit OtherHand(CardVisit player, XRController other)
        {
            var role = player.PressingHand == Role.Left ? Role.Right : Role.Left;
            var ray = role == Role.Left ? player.Rig.LeftInteractionRay : player.Rig.RightInteractionRay;
            return new CardVisit
            {
                PressingHand = role, Device = other, Head = player.Head,
                Hand = ray.GetComponentInParent<BlockiverseControllerAnchor>().transform,
                Trigger = other.GetChildControl<ButtonControl>("triggerPressed"),
                Ray = ray, Rig = player.Rig, Sync = player.Sync, PanelInput = player.PanelInput,
                Journal = player.Journal, Card = player.Card, Menu = player.Menu
            };
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator EitherHandCanTakeThePointerToTalkAndDismissBothKindsOfDialog() =>
            WithTrackedHands(false, Role.Left, true, VisitWithDialogs);

        [UnityTest, Timeout(300000)]
        public IEnumerator MirroredVisitRoutesConfirmationAndErrorToTheOppositeHand() =>
            WithTrackedHands(false, Role.Right, true, VisitWithDialogs);

        IEnumerator VisitWithDialogs(CardVisit first, XRController other)
        {
            var second = OtherHand(first, other);
            var bridge = Find<BlockiverseCreativeInputBridge>();
            var menu = first.Menu;
            var journal = first.Journal;
            var sync = first.Sync;
            var confirm = Find<ConfirmDialogController>();
            var error = Find<ErrorDialogController>();
            var head = first.Head;
            var origin = first.Rig.GetComponent<Unity.XR.CoreUtils.XROrigin>();
            // A network snapshot can precede the first Addressables completion and
            // its cell is the destination of a moving presenter. Aim at the live
            // resident that the player sees, after tracking has rearmed.
            var presenter = Find<NpcWorldPresenter>();
            NpcContactBody body = null;
            yield return Until(() =>
            {
                body = presenter.GetComponentsInChildren<NpcContactBody>()
                    .FirstOrDefault(n => n.View.Kind == NpcKind.Nell && n.View.Id != 0);
                return body != null && first.Rig.CanUseHand(first.PressingHand) && !first.Rig.LocomotionSuppressed;
            }, () => "Nell's rendered contact body at camp and a rearmed ray");
            var nell = body.View;
            first.Resident = second.Resident = nell;
            // The shelter marker can be occupied. Start the visual check on
            // nearby walkable ground facing the resident, as a visitor would.
            var manager = Find<CreativeWorldManager>();
            var nav = new NpcNavigation(manager.World, manager.Registry);
            var occupied = sync.VisibleNpcs.Select(n => n.Feet).ToHashSet();
            var feet = (from distance in new[] { 2, 1 }
                from direction in new[] { Vector3Int.back, Vector3Int.left, Vector3Int.right, Vector3Int.forward }
                let at = NpcNavigation.Offset(nell.InteractionCell, direction.x * distance, 0, direction.z * distance)
                where nav.Walkable(at) && !occupied.Contains(at) &&
                    NpcReach.CanInteract(manager.World, manager.Registry, at, nell.InteractionCell)
                select at).First();
            origin.MoveCameraToWorldLocation(new Vector3(feet.X + .5f, feet.Y + 1.6f, feet.Z + .5f));
            var toward = new Vector3(nell.InteractionCell.X - feet.X, 0, nell.InteractionCell.Z - feet.Z);
            origin.RotateAroundCameraUsingOriginUp(Vector3.SignedAngle(
                Vector3.ProjectOnPlane(head.forward, Vector3.up), toward, Vector3.up));
            BlockiverseRigPlacement.NotifyRelocation(first.Rig.transform);
            yield return Until(() => first.Rig.CanUseHand(first.PressingHand) && !first.Rig.LocomotionSuppressed,
                () => "tracking at the visit approach");
            Physics.SyncTransforms();
            var capsule = body.GetComponent<CapsuleCollider>();
            var location = capsule.bounds.center;
            var from = head.position - Vector3.up * .34f;
            yield return Aim(first, from, (location - from).normalized);
            var aim = bridge.ReadAim(first.PressingHand);
            first.Ray.TryGetCurrent3DRaycastHit(out var contact);
            Assert.That(aim.Decision.Trigger, Is.EqualTo(UseVerb.Visit),
                $"Target {aim.Context.Actor?.Kind} {aim.Decision.Hint}. Ray from {from} to {location}, " +
                $"current resident {capsule.bounds.center} ({body.View.InteractionCell}), physical hit {contact.collider} " +
                $"at {contact.point}, resolved {aim.HitPoint}, tracked {first.Rig.CanUseHand(first.PressingHand)}, " +
                $"suppressed {first.Rig.LocomotionSuppressed}, head {head.position}.");
            Assert.That(aim.Context.Actor?.Id, Is.EqualTo(nell.Id));
            first.Cursor = GameObject.Find(first.PressingHand + " pointer hit");
            Assert.That(aim.HitPoint.HasValue, Is.True);
            PointerRendering.AssertVisible(head, first.Cursor, aim.HitPoint.Value, "World-Visit");
            Press(first.Trigger);
            yield return Until(() => journal.IsVisible, () => "card after Trigger on Nell");
            Assert.That(journal.AcceptsInput, Is.False, "The opening press cannot press a card button.");
            Release(first.Trigger);
            yield return Until(() => journal.AcceptsInput, () => "a fresh click after release");
            Assert.That(first.Rig.ActingHand, Is.EqualTo(first.PressingHand));
            Assert.That(sync.Journal.Feelings(NpcKind.Nell).met, Is.True);
            var talk = journal.Root.Q<Button>("bv-section-Talk");
            // Leave is under the new pointer. Taking focus must not also
            // activate it, and the previous pointer must disappear.
            yield return PointAt(first, journal, talk);
            Assert.That(first.Ray.TryGetCurrent3DRaycastHit(out var talkHit), Is.True);
            PointerRendering.AssertVisible(head, first.Cursor, talkHit.point, first.PressingHand + "-Talk");
            yield return PointAt(second, journal, FindTarget(journal));
            Assert.That(journal.AcceptsInput, Is.True);
            Assert.That(first.Cursor.activeInHierarchy, Is.False);
            Assert.That(second.Ray.TryGetCurrent3DRaycastHit(out var leaveHit), Is.True);
            Assert.That(Vector3.Distance(talkHit.point, leaveHit.point), Is.GreaterThan(.01f));
            PointerRendering.AssertVisible(head, second.Cursor, leaveHit.point, second.PressingHand + "-Leave");
            yield return PointAt(second, journal, talk);
            Assert.That(Vector3.Distance(talkHit.point, second.Cursor.transform.position),
                Is.LessThan(.01f), "Each controller must resolve the same point on the same button.");
            var otherPoint = second.Cursor.transform.position;
            yield return PointAt(first, journal, FindTarget(journal));
            Assert.That(first.Cursor, Is.Not.SameAs(second.Cursor));
            Assert.That(Vector3.Distance(first.Cursor.transform.position, otherPoint), Is.GreaterThan(.01f));
            Assert.That(second.Cursor.activeInHierarchy, Is.False);
            // A miss cannot bring the previous pointer back.
            yield return Aim(first, from, -head.forward);
            Assert.That(first.Ray.TryGetCurrent3DRaycastHit(out _), Is.False);
            Assert.That(first.Cursor.activeInHierarchy, Is.False);
            Assert.That(second.Cursor.activeInHierarchy, Is.False);
            // A host snapshot can land between aiming and pressing. Unchanged actions keep their target.
            sync.RestoreLocalInventory(sync.LocalInventory, sync.SelectedHotbarSlotIndex);
            yield return null;
            yield return null;
            Assert.That(journal.Root.Q<Button>("bv-section-Talk"), Is.SameAs(talk));
            yield return PointAndClick(second, journal, talk);
            yield return PointAndClick(first, journal, "bv-offer-Talk");
            yield return PointAndClick(second, journal, "bv-section-Offers");
            yield return PointAndClick(first, journal, "bv-section-More");
            yield return PointAndClick(second, journal, "bv-section-Mend");
            var feelings = sync.Journal.Feelings(NpcKind.Nell);
            int affection = feelings.affection;
            yield return PointAndClick(first, journal, "bv-offer-Insult");
            Assert.That(confirm.AcceptsInput, Is.True);
            Assert.That(first.Card.enabled, Is.False);
            Assert.That(feelings.affection, Is.EqualTo(affection));
            var cancel = confirm.Root.Query<Button>().ToList().Single(x => x.text == "Cancel");
            yield return PointAt(first, confirm, cancel);
            yield return PointAndClick(second, confirm, cancel);
            Assert.That(feelings.affection, Is.EqualTo(affection));
            Assert.That(journal.AcceptsInput, Is.True);
            menu.ShowError("Visit dialog");
            yield return Until(() => error.AcceptsInput, () => "error over card");
            Assert.That(first.Card.enabled, Is.False);
            yield return PointAt(second, error, error.Root.Q<Button>());
            yield return PointAndClick(first, error, error.Root.Q<Button>());
            Assert.That(journal.AcceptsInput, Is.True);
            Assert.That(bridge.ReadAim(second.PressingHand).Decision.Trigger, Is.Not.EqualTo(UseVerb.Visit));
            Assert.That(sync.Journal.Feelings(NpcKind.Nell).friendsOnly, Is.False);

            // Distance and damage dismiss the owner and all of its modal input, atomically.
            bool accepted = false;
            menu.RequestConfirm("Still here?", "Yes", "Cancel", ok => accepted = ok);
            var start = head.position;
            origin.MoveCameraToWorldLocation(start + Vector3.right * 8);
            yield return Until(() => menu.Router.AllowWorldInput, () => "walking away from the visit");
            Assert.That(accepted, Is.False);
            Assert.That(confirm.IsVisible, Is.False);
            origin.MoveCameraToWorldLocation(start);
            yield return null;
            yield return OpenVisit(second);
            Assert.That(second.OpenFailure, Is.Null);
            menu.RequestConfirm("Still here?", "Yes", "Cancel", ok => accepted = ok);
            sync.GetComponent<SurvivalVitalsRuntime>().Vitals.ApplyDamage(1);
            yield return Until(() => menu.Router.AllowWorldInput, () => "visit dismissed by damage");
            Assert.That(accepted, Is.False);
            Assert.That(confirm.IsVisible, Is.False);
            Assert.That(sync.Journal.Feelings(NpcKind.Nell).friendsOnly, Is.False);
            Assert.That(Find<NpcWorldPresenter>().Speech.Text, Is.Null);

            // A momentary glance must not close the visit. Looking away for a full second must.
            yield return OpenVisit(first);
            Assert.That(first.OpenFailure, Is.Null);
            origin.RotateAroundCameraUsingOriginUp(100f);
            yield return null;
            Assert.That(journal.IsVisible, Is.True);
            origin.RotateAroundCameraUsingOriginUp(-100f);
            yield return null;
            Assert.That(journal.AcceptsInput, Is.True);
            origin.RotateAroundCameraUsingOriginUp(-115f);
            yield return Until(() => menu.Router.AllowWorldInput, () => "a visit dismissed when looking away");
            Assert.That(journal.IsVisible, Is.False);
            Assert.That(sync.Journal.Feelings(NpcKind.Nell).friendsOnly, Is.False);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator APressCannotTransferToAnotherBlockOrAnotherSave() =>
            WithTrackedHands(false, Role.Right, true, SwitchRows, creative: true);

        IEnumerator SwitchRows(CardVisit right, XRController other)
        {
            var left = OtherHand(right, other);
            var menu = right.Menu;
            var catalog = Find<CatalogScreenController>();
            var belt = Find<CreativeHotbar>();
            // Establish a distinct starting item regardless of what the
            // preceding test selected on the saved Creative Belt.
            belt.LoadRecent(string.Empty);
            menu.OpenCatalogScreen();
            yield return Until(() => catalog.AcceptsInput, () => "Creative catalog");
            var first = catalog.Root.Q<Button>("bv-entry-1");
            var before = belt.SelectedBlockId;
            yield return PointAt(left, catalog, first);
            string original = first.text;
            Press(left.Trigger);
            yield return null;
            yield return null;
            Press(right.Trigger);
            yield return null;
            yield return null;
            Assert.That(left.Rig.PointerHand, Is.EqualTo(Role.Left), "A held selection owns the pointer.");
            Assert.That(right.Ray.isActiveAndEnabled, Is.False);
            Release(right.Trigger);
            yield return null;
            Assert.That(first.text, Is.EqualTo(original));
            // Changing the visible content while a selection is held must
            // invalidate the press even when no other pointer can click.
            catalog.CycleCategory();
            yield return null;
            Assert.That(first.text, Is.Not.EqualTo(original));
            Assert.That(first, Is.SameAs(catalog.Root.Q<Button>("bv-entry-1")));
            Release(left.Trigger);
            yield return null;
            yield return null;
            Assert.That(belt.SelectedBlockId, Is.EqualTo(before), "A held trigger selected a new category's block.");
            Assert.That(first.ClassListContains("hs-button--selected"), Is.False);
            yield return PointAndClick(left, catalog, first);
            Assert.That(first.ClassListContains("hs-button--selected"), Is.True);
            Assert.That(belt.SelectedBlockId, Is.Not.EqualTo(before));
            yield return PointAndClick(right, catalog, "bv-close");

            var saved = Find<LoadWorldScreenController>();
            menu.DispatchAction(MenuActions.TitleLoadWorld);
            yield return Until(() => saved.AcceptsInput, () => "Saved worlds");
            var now = new System.DateTime(2026, 1, 1);
            var saves = new[]
            {
                new WorldSaveSummary("Bay", "16", "creative", "normal", 3, now, now, "a"),
                new WorldSaveSummary("Land", "17", "creative", "normal", 2, now.AddHours(-1), now, "b")
            };
            menu.SetSaveList(saves);
            Assert.That(menu.PendingLoadSave?.Name, Is.EqualTo("Bay"));
            yield return Until(() => saved.Root.Q<Button>("bv-save-2") != null, () => "virtualized list layout");
            menu.SetSaveList(saves);
            yield return Until(() => saved.Root.Q<Button>("bv-save-2") != null, () => "refreshed row");
            yield return PointAt(right, saved, saved.Root.Q<Button>("bv-delete"));
            Press(right.Trigger);
            yield return null;
            yield return null;
            Press(left.Trigger);
            yield return null;
            Assert.That(right.Rig.PointerHand, Is.EqualTo(Role.Right));
            Release(left.Trigger);
            yield return null;
            Assert.That(menu.PendingLoadSave?.Name, Is.EqualTo("Bay"));
            menu.SelectSave(saves[1]);
            yield return null;
            Assert.That(menu.PendingLoadSave?.Name, Is.EqualTo("Land"));
            Release(right.Trigger);
            yield return null;
            yield return null;
            Assert.That(menu.Router.HasModal, Is.False, "A press on Bay cannot request deletion of Land.");

            var list = saved.Root.Q<ListView>("bv-save-list");
            var many = saves.Concat(Enumerable.Range(2, 198).Select(i =>
                new WorldSaveSummary("Camp " + i, i.ToString(), "creative", "normal", 1,
                    now.AddHours(-i), now, i.ToString()))).ToArray();
            menu.SetSaveList(many);
            yield return Until(() => list.Q<Button>("bv-save-1") != null &&
                list.Q<ScrollView>().verticalScroller.highValue > 0f, () => "large picker layout");
            yield return PointAt(right, saved, list.Q<Button>("bv-save-1"));
            Press(right.Trigger);
            yield return null;
            yield return null;
            list.ScrollToItem(199);
            yield return Until(() => list.Q<Button>("bv-save-200") != null &&
                list.Q<Button>("bv-save-1") == null, () => "recycled save rows");
            Release(right.Trigger);
            yield return null;
            yield return null;
            Assert.That(menu.PendingLoadSave?.SlotId, Is.EqualTo("b"), "Scrolling under a held trigger cannot select another world.");
            yield return PointAndClick(left, saved, list.Q<Button>("bv-save-200"));
            Assert.That(menu.PendingLoadSave?.SlotId, Is.EqualTo("199"));
            yield return PointAndClick(right, saved, "bv-delete");
            Assert.That(menu.Router.HasModal, Is.True);
            menu.DispatchAction(MenuActions.ConfirmCancel);
            menu.DispatchAction(MenuActions.LoadWorldCancel);
            Assert.That(menu.Router.HasModal, Is.False);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator CreativeToolsUseEitherHandAndCancelWithoutEditing() =>
            WithTrackedHands(false, Role.Right, true, CreativeTools, creative: true);

        IEnumerator CreativeTools(CardVisit right, XRController other)
        {
            var rig = right.Rig;
            var menu = right.Menu;
            var tools = Find<CreativeToolsScreenController>();
            var manager = Find<CreativeWorldManager>();
            var blocks = manager.World;
            var interaction = Find<CreativeInteractionController>();
            var bridge = Find<BlockiverseCreativeInputBridge>();
            var head = right.Head;
            var left = OtherHand(right, other);
            // Two material samples in front of the player. Rebuild the actual chunk collider.
            var forward = Quaternion.Euler(0, head.eulerAngles.y, 0);
            var centre = head.position + forward * new Vector3(0, -.24f, 2.8f);
            var first = CreativeInteractionController.ToBlockPosition(centre - forward * Vector3.right * .75f);
            var last = CreativeInteractionController.ToBlockPosition(centre + forward * Vector3.right * .75f);
            blocks.SetBlock(first, BlockRegistry.Graystone);
            blocks.SetBlock(last, BlockRegistry.WorkPlank);
            manager.Presentation.RebuildSpawnRegion(first);
            yield return null;
            Physics.SyncTransforms();
            menu.OnMenuPressed();
            menu.DispatchAction(MenuActions.PauseCreativeTools);
            yield return Until(() => tools.AcceptsInput, () => "Creative Tools");
            Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.False);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);
            bool flying = rig.CreativeFlightLocomotionActive;
            yield return PointAndClick(left, tools, tools.Root.Q("bv-fly"));
            Assert.That(rig.CreativeFlightLocomotionActive, Is.EqualTo(!flying));
            yield return PointAndClick(right, tools, tools.Root.Q("bv-fly"));
            Assert.That(rig.CreativeFlightLocomotionActive, Is.EqualTo(flying));

            yield return PointAndClick(right, tools, tools.Root.Q("bv-select-region"));
            Assert.That(interaction.ArmedTool, Is.EqualTo(CreativeTool.FirstCorner));
            yield return Choose(left, first, CreativeTool.FirstCorner);
            Assert.That(interaction.FirstCorner, Is.EqualTo(first));
            Assert.That(rig.ActingHand, Is.EqualTo(Role.Left));
            yield return Choose(right, last, CreativeTool.SecondCorner);
            Assert.That(rig.ActingHand, Is.EqualTo(Role.Right));
            yield return Until(() => tools.AcceptsInput, () => "Tools reopening after the second corner");
            Assert.That(tools.Root.Q<Button>("bv-copy").enabledSelf, Is.True);
            Assert.That(GameObject.Find("Region bounds"), Is.Not.Null);
            yield return PointAndClick(right, tools, tools.Root.Q("bv-copy"));
            Assert.That(tools.HasWorldEditClipboard, Is.True);

            yield return PointAndClick(left, tools, tools.Root.Q("bv-paste"));
            Assert.That(interaction.ArmedTool, Is.EqualTo(CreativeTool.Paste));
            menu.OnMenuPressed();
            yield return null;
            Assert.That(interaction.ToolArmed, Is.False);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
            Assert.That(blocks.GetBlock(first), Is.EqualTo(BlockRegistry.Graystone));
            Assert.That(blocks.GetBlock(last), Is.EqualTo(BlockRegistry.WorkPlank));
            Assert.That(tools.WorldEditUndoCount, Is.Zero);

            menu.DispatchAction(MenuActions.PauseCreativeTools);
            yield return Until(() => tools.AcceptsInput, () => "Tools for Pick");
            yield return PointAndClick(right, tools, tools.Root.Q("bv-pick"));
            yield return Choose(left, last, CreativeTool.Pick);
            Assert.That(Find<CreativeHotbar>().SelectedBlockId, Is.EqualTo(BlockRegistry.WorkPlank));
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);

            IEnumerator Choose(CardVisit player, BlockPosition cell, CreativeTool tool)
            {
                var from = head.position + forward * new Vector3(0, -.2f, .12f);
                var target = new Vector3(cell.X + .5f, cell.Y + .5f, cell.Z + .5f);
                yield return Aim(player, from, (target - from).normalized);
                var aim = bridge.ReadAim(player.PressingHand);
                Assert.That(aim.Tool, Is.EqualTo(tool));
                Assert.That(aim.Outline, Is.EqualTo(cell));
                Assert.That(aim.HitPoint.HasValue, Is.True);
                PointerRendering.AssertVisible(head, player.Cursor, aim.HitPoint.Value, "World-" + tool);
                Press(player.Trigger);
                yield return null;
                yield return null;
                Release(player.Trigger);
                yield return null;
                yield return null;
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator BriefIdleLossDoesNotStealFocusButSustainedLossRecovers() =>
            WithTrackedHands(false, Role.Right, true, IdleTrackingRecovery, creative: true);

        IEnumerator IdleTrackingRecovery(CardVisit hand, XRController other)
        {
            yield return AcquirePointer(hand);
            Release(hand.Device.isTracked);
            InputState.Change(hand.Device.trackingState, 0);
            yield return null;
            Assert.That(hand.Rig.CanUseHand(hand.PressingHand), Is.False);
            Assert.That(hand.Rig.PointerHand, Is.EqualTo(hand.PressingHand));
            Press(hand.Device.isTracked);
            InputState.Change(hand.Device.trackingState, 3);
            yield return Until(() => hand.Rig.CanUseHand(hand.PressingHand), () => "neutral grip");
            Assert.That(hand.Rig.PointerHand, Is.EqualTo(hand.PressingHand));

            Release(hand.Device.isTracked);
            InputState.Change(hand.Device.trackingState, 0);
            yield return Until(() => hand.Rig.PointerHand != hand.PressingHand, () => "tracked spare");
            Press(hand.Device.isTracked);
            InputState.Change(hand.Device.trackingState, 3);
            yield return Until(() => hand.Rig.CanUseHand(hand.PressingHand), () => "neutral recovery");
            Assert.That(hand.Rig.PointerHand, Is.Not.EqualTo(hand.PressingHand));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ARightTriggerHeldThroughTrackingLossNeitherClicksNorBuilds() =>
            WithTrackedHands(false, Role.Right, false, HeldThroughTrackingLoss, creative: true);

        [UnityTest, Timeout(300000)]
        public IEnumerator ALeftTriggerHeldThroughTrackingLossNeitherClicksNorBuilds() =>
            WithTrackedHands(false, Role.Left, false, HeldThroughTrackingLoss, creative: true);

        [UnityTest, Timeout(300000)]
        public IEnumerator ATriggerHeldThroughTrackingLossWithBothControllersOnlyTakesThePointerBack() =>
            WithTrackedHands(false, Role.Right, true, HeldThroughTrackingLoss, creative: true);

        // With one controller, no pointer handoff can hide a press that outlives the tracking loss.
        // With both, the other hand takes the pointer and the next press only takes it back.
        IEnumerator HeldThroughTrackingLoss(CardVisit hand, XRController other)
        {
            var catalog = Find<CatalogScreenController>();
            var belt = Find<CreativeHotbar>();
            var manager = Find<CreativeWorldManager>();
            var bridge = Find<BlockiverseCreativeInputBridge>();
            // A menu button pressed before the loss, then one pressed while the hand is lost.
            belt.LoadRecent(string.Empty);
            hand.Menu.OpenCatalogScreen();
            yield return Until(() => catalog.AcceptsInput, () => "Creative catalog");
            var entry = catalog.Root.Q<Button>("bv-entry-2");
            Assert.That(entry.ClassListContains("hs-button--selected"), Is.False, "Setup: a click must be able to change the selection.");
            var before = belt.SelectedBlockId;
            foreach (bool early in new[] { true, false })
            {
                yield return PointAt(hand, catalog, entry);
                yield return LoseAndRecover(early);
                Assert.That(belt.SelectedBlockId, Is.EqualTo(before), $"{hand.PressingHand} clicked, pressed first: {early}");
            }
            yield return PointAndClick(hand, catalog, entry);
            Assert.That(belt.SelectedBlockId, Is.Not.EqualTo(before), "A fresh press must click.");
            yield return PointAndClick(hand, catalog, "bv-close");
            yield return Until(() => BlockiverseRuntimeState.AllowWorldInput, () => "world after the catalog");

            // The same hold aimed at a block. Only a fresh press may build, and only once.
            var forward = Quaternion.Euler(0, hand.Head.eulerAngles.y, 0);
            var cell = CreativeInteractionController.ToBlockPosition(hand.Head.position + forward * new Vector3(0, -.24f, 2.8f));
            manager.World.SetBlock(cell, BlockRegistry.Graystone);
            manager.Presentation.RebuildSpawnRegion(cell);
            yield return null;
            Physics.SyncTransforms();
            var from = hand.Head.position + forward * new Vector3(0, -.2f, .12f);
            yield return Aim(hand, from, (new Vector3(cell.X + .5f, cell.Y + .5f, cell.Z + .5f) - from).normalized);
            Assert.That(bridge.ReadAim(hand.PressingHand).Decision.Trigger, Is.EqualTo(UseVerb.Place));
            int Built()
            {
                int count = 0;
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                        for (int z = -1; z <= 1; z++)
                            if (manager.World.GetBlock(new BlockPosition(cell.X + x, cell.Y + y, cell.Z + z)) != BlockRegistry.Air) count++;
                return count;
            }
            int resting = Built();
            yield return LoseAndRecover(early: false);
            Assert.That(Built(), Is.EqualTo(resting), hand.PressingHand + " built with a trigger held through tracking loss.");
            if (other != null) Assert.That(hand.Rig.PointerHand, Is.Not.EqualTo(hand.PressingHand), "The tracked hand takes the pointer.");
            yield return AcquirePointer(hand);
            Assert.That(Built(), Is.EqualTo(resting), "Taking the pointer back must not build.");
            Press(hand.Trigger);
            yield return null;
            yield return null;
            Assert.That(Built(), Is.EqualTo(resting + 1), "A fresh press must build.");
            yield return LoseAndRecover(early: true);
            Assert.That(Built(), Is.EqualTo(resting + 1), "Recovery must not repeat a press that already built.");

            IEnumerator LoseAndRecover(bool early)
            {
                if (early && !hand.Trigger.isPressed)
                {
                    Press(hand.Trigger);
                    yield return null;
                    yield return null;
                }
                Release(hand.Device.isTracked);
                InputState.Change(hand.Device.trackingState, 0);
                yield return null;
                yield return null;
                Assert.That(hand.Rig.CanUseHand(hand.PressingHand), Is.False);
                if (!early) Press(hand.Trigger);
                yield return null;
                Press(hand.Device.isTracked);
                InputState.Change(hand.Device.trackingState, 3);
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(hand.Trigger.isPressed, Is.True, "The hold must span the recovery.");
                Assert.That(hand.Rig.CanUseHand(hand.PressingHand), Is.False, "A held trigger must keep the hand disarmed.");
                Release(hand.Trigger);
                yield return Until(() => hand.Rig.CanUseHand(hand.PressingHand), () => $"{hand.PressingHand} hand after release");
                yield return null;
                yield return null;
            }
        }

        IEnumerator PointAndClick(CardVisit player, UiToolkitScreenController panel, string name)
        {
            var target = panel.Root.Q<Button>(name);
            Assert.That(target, Is.Not.Null, $"{name} on {panel.name} ({panel.AcceptsInput}) among " +
                string.Join(", ", panel.Root.Query<Button>().ToList().Select(x => x.name + " " + x.text)));
            yield return PointAndClick(player, panel, target);
        }

        IEnumerator DragGutter(CardVisit player, Component panel, ScrollView scroll)
        {
            Scroller rail = scroll.verticalScroller;
            yield return Until(() => rail.highValue > 0 && rail.layout.height > 1,
                () => "a settled scroll range and visible thumb on " + panel.name);
            var thumb = rail.Q(className: Slider.draggerUssClassName);
            var track = rail.Q(className: Slider.dragContainerUssClassName);
            foreach (var bottom in new[] { true, false })
            {
                CheckGutter(scroll);
                yield return PointAt(player, panel, thumb);
                Press(player.Trigger);
                yield return null;
                yield return null;
                var ray = player.Ray.rayOriginTransform ?? player.Ray.transform;
                var local = new Vector3(track.layout.width * .5f, bottom ? track.layout.height - 2f : 2f, 0);
                var destination = panel.transform.TransformPoint(track.worldTransform.MultiplyPoint3x4(local));
                yield return Sweep(player, ray, destination);
                Release(player.Trigger);
                yield return null;
                yield return null;
                CheckGutter(scroll);
                Assert.That(rail.value, Is.EqualTo(bottom ? rail.highValue : rail.lowValue).Within(1.5f),
                    $"XR drag on {panel.name} from {player.PressingHand}, bottom={bottom}");
            }
        }

        // Turn the wrist smoothly with the trigger held. Aim snaps through an
        // uncalibrated pose, which can leave the panel and end the drag.
        IEnumerator Sweep(CardVisit player, Transform ray, Vector3 destination)
        {
            var toHand = Quaternion.Inverse(player.Hand.rotation);
            var turn = toHand * ray.rotation;
            var offset = toHand * (ray.position - player.Hand.position);
            var origin = ray.position;
            var from = ray.rotation;
            var to = Quaternion.LookRotation(destination - origin, Vector3.up);
            const int steps = 18;
            for (int i = 1; i <= steps; i++)
            {
                var grip = Quaternion.Slerp(from, to, i / (float)steps) * Quaternion.Inverse(turn);
                SetGripPose(player, origin - grip * offset, grip);
                yield return null;
            }
            yield return null;
            yield return null;
        }

        static void CheckGutter(ScrollView scroll)
        {
            var rail = scroll.verticalScroller;
            var thumb = rail.Q(className: Slider.draggerUssClassName);
            Assert.That(thumb, Is.Not.Null);
            var box = PanelLayout.In(scroll, thumb);
            Assert.That(box.width, Is.GreaterThanOrEqualTo(25f));
            Assert.That(rail.layout.width, Is.GreaterThanOrEqualTo(35f));
            for (var parent = thumb.parent; parent != null; parent = parent.parent)
            {
                if (parent != rail && parent.resolvedStyle.overflow == Overflow.Visible) continue;
                var extent = PanelLayout.In(scroll, parent);
                Assert.That(box.xMin, Is.GreaterThanOrEqualTo(extent.xMin - .5f), parent.name);
                Assert.That(box.xMax, Is.LessThanOrEqualTo(extent.xMax + .5f), parent.name);
                if (parent == scroll) break;
            }
            Debug.Log($"[PanelBounds] {scroll.name} thumb={box:F2} rail={PanelLayout.In(scroll, rail):F2}");
        }

        IEnumerator PointAt(CardVisit player, Component panel, VisualElement target, System.Action<Rect> beforeAim = null, bool dualEquip = false)
        {
            var head = player.Head;
            var forward = Quaternion.Euler(0, head.eulerAngles.y, 0);
            float side = player.PressingHand == Role.Left ? 1 : -1;
            Assert.That(target, Is.Not.Null);
            yield return null;
            yield return null;
            yield return Until(() => target.panel != null && target.layout.width > 0f && target.layout.height > 0f,
                () => target.name + " to have a layout");
            beforeAim?.Invoke(PanelLayout.In(panel.GetComponent<UIDocument>().rootVisualElement, target));
            Physics.SyncTransforms();
            Vector3 point = CentreInWorld(panel, target);
            var offset = player.PanelRayOffset;
            offset.x *= -side;
            var origin = head.position + forward * offset;
            var before = head.position;
            yield return Aim(player, origin, (point - origin).normalized, dualEquip);
            var pivot = player.Ray.rayOriginTransform != null ? player.Ray.rayOriginTransform : player.Ray.transform;
            var box = panel.GetComponent<Collider>();
            string context = $"{target.name} ({player.PressingHand}) aimed at {point:F4}, " +
                $"head {head.position:F4}, drift {head.position - before:F4}, " +
                $"button drift {CentreInWorld(panel, target) - point:F4}, " +
                $"expected ray {origin:F4} → {(point - origin).normalized:F4}, " +
                $"actual {pivot.position:F4} → {pivot.forward:F4}, " +
                $"panel {box.bounds}, mask {player.Ray.raycastMask.value}, " +
                $"flying {player.Rig.CreativeFlightLocomotionActive}, grounded {player.Rig.CharacterController.isGrounded}";
            Assert.That(player.Ray.TryGetCurrent3DRaycastHit(out var hit), Is.True, context);
            Assert.That(hit.collider, Is.SameAs(box), context);
            Assert.That(Vector3.Distance(hit.point, point), Is.LessThan(.01f), $"{context}, hit {hit.point:F4}.");
            var dot = GameObject.Find(player.PressingHand + " pointer hit");
            if (player.Cursor != null) Assert.That(dot, Is.SameAs(player.Cursor));
            player.Cursor = dot;
            PointerRendering.AssertVisible(head, dot, hit.point, panel.GetType().Name + "-" + target.name, panel.transform, dualEquip);
            if (panel is HotbarStripController)
                PointerRendering.AssertWristDepth(head.GetComponent<Camera>(), player.Ray, panel.transform, dot, target.name);
            Assert.That(player.PanelInput.interactionLayers.value, Is.EqualTo(BlockiverseProject.PanelLayerMask));
            var document = panel.GetComponent<UIDocument>().visualTreeAsset;
            RecordInput("ui", "hit",
                $"{{\"document\":\"{document.name}\",\"hand\":\"{player.PressingHand}\",\"x\":{hit.point.x},\"y\":{hit.point.y},\"z\":{hit.point.z},\"distance\":{Vector3.Distance(head.position, hit.point)}}}");
        }

        IEnumerator PointAndClick(CardVisit player, Component panel, VisualElement target, bool checkGrip = false)
        {
            var originalSlot = player.Sync.SelectedHotbarSlotIndex;
            Rect resting = default;
            yield return PointAt(player, panel, target, bounds => resting = bounds);
            string document = panel.GetComponent<UIDocument>().visualTreeAsset.name;
            string context = $"{target.name} on {panel.name} with {player.PressingHand}";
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
            var visualTree = target.panel?.visualTree;
            Assert.That(visualTree, Is.Not.Null, target.name + " was replaced while aiming");
            int clicks = 0;
            string path = "";
            int activations = 0;
            int downs = 0, ups = 0;
            void Sample(string phase)
            {
                bool hit = BlockiverseRayDefaults.ReadHit(player.Ray).OnPanel;
                bool held = player.Ray.uiPressInput.ReadIsPerformed();
                // A release can unmount a recycled cell. Keep its last valid bounds
                // distinct from the newly routed document and never serialize NaN.
                bool attached = target.panel != null;
                var box = attached ? PanelLayout.In(panel.GetComponent<UIDocument>().rootVisualElement, target) : resting;
                RecordInput("layout", phase,
                    $"{{\"document\":\"{document}\",\"hand\":\"{player.PressingHand}\",\"attached\":{(attached ? 1 : 0)},\"rest\":[{resting.x},{resting.y},{resting.width},{resting.height}],\"current\":[{box.x},{box.y},{box.width},{box.height}]}}");
                RecordInput("ui", phase,
                    $"{{\"document\":\"{document}\",\"hand\":\"{player.PressingHand}\",\"focus\":\"{player.Rig.PointerHand}\",\"held\":{(held ? 1 : 0)},\"onPanel\":{(hit ? 1 : 0)},\"down\":{downs},\"up\":{ups},\"click\":{clicks}}}");
            }
            void Activated()
            {
                ++activations;
                path += " activated";
            }
            var button = target as Button;
            if (button != null) button.clicked += Activated;
            void Down(PointerDownEvent evt)
            {
                downs++;
                path += " down " + Describe(evt.target as VisualElement);
            }
            void Up(PointerUpEvent evt)
            {
                ups++;
                path += " up " + Describe(evt.target as VisualElement);
            }
            void Click(ClickEvent evt)
            {
                var clicked = evt.target as VisualElement;
                path += " click " + Describe(clicked);
                if (target == clicked || clicked != null && target.Contains(clicked)) clicks++;
            }
            visualTree.RegisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
            visualTree.RegisterCallback<PointerUpEvent>(Up, TrickleDown.TrickleDown);
            visualTree.RegisterCallback<ClickEvent>(Click, TrickleDown.TrickleDown);
            Press(player.Trigger);
            // Wait for UI Toolkit to dispatch, independently of the Input
            // System update on which the synthetic device changed state.
            for (int frame = 0; frame < 8 && (frame < 2 || downs == 0); frame++)
            {
                yield return null;
                Sample("press");
            }
            Assert.That(player.Ray.uiPressInput.ReadIsPerformed(), Is.True, target.name);
            Release(player.Trigger);
            // A captured UI Toolkit control can receive PointerUp directly,
            // skipping the root callback. Its Click is observable at the root.
            for (int frame = 0; frame < 8 && (frame < 3 || clicks == 0); frame++)
            {
                yield return null;
                Sample("release");
            }
            visualTree.UnregisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
            visualTree.UnregisterCallback<PointerUpEvent>(Up, TrickleDown.TrickleDown);
            visualTree.UnregisterCallback<ClickEvent>(Click, TrickleDown.TrickleDown);
            if (button != null) button.clicked -= Activated;
            if (button != null)
                Assert.That(activations, Is.EqualTo(1), $"{context}, expected a single button activation. Saw{path}.");
            Assert.That(clicks, Is.EqualTo(1), $"{context}, expected one click on {target.name}. " +
                $"Saw{path}. Attached {target.panel != null}, enabled {target.enabledInHierarchy}, active {panel.gameObject.activeInHierarchy}.");
            RecordInput("ui", "click", $"{{\"document\":\"{document}\",\"hand\":\"{player.PressingHand}\",\"count\":{clicks}}}");
        }
    }
}
