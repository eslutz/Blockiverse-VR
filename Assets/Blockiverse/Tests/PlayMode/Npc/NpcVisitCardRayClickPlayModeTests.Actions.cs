using System.Collections;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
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
        public IEnumerator BothHandsEatOnceOnDeliberateApproachAndNeverThroughTrackingLossOrPanels() =>
            WithTrackedHands(false, Role.Right, true, MouthGesture, platform: true);

        IEnumerator MouthGesture(CardVisit right, XRController other)
        {
            var left = OtherHand(right, other);
            var bridge = Find<BlockiverseCreativeInputBridge>();
            var vitals = right.Sync.GetComponent<SurvivalVitalsRuntime>().SurvivalVitals;
            var head = right.Rig.HeadPoseDriver;
            var originalTracking = head.trackingStateInput;
            // Keep the desktop head position fixed. Give the pose driver a
            // synthetic 6DoF validity channel independent of either controller.
            var hmd = InputSystem.AddDevice<XRHMD>();
            InputState.Change(hmd.deviceRotation, Quaternion.identity);
            InputState.Change(hmd.devicePosition, right.Head.localPosition);
            var tracking = new InputAction(type: InputActionType.PassThrough, binding: "<XRHMD>/trackingState");
            tracking.Enable();
            var previousRestore = restore;
            restore = () =>
            {
                head.trackingStateInput = originalTracking;
                tracking.Dispose();
                InputSystem.RemoveDevice(hmd);
                previousRestore();
            };
            head.trackingStateInput = new InputActionProperty(tracking);
            Press(hmd.isTracked);
            InputState.Change(hmd.trackingState, 3);
            foreach (var holding in new[] { left, right })
            {
                bool leftHand = holding.PressingHand == Role.Left;
                var supply = new Inventory(ItemRegistry.Default);
                supply.SetSlot(0, new ItemStack(ItemId.BerryCluster, 6));
                supply.SetSlot(1, new ItemStack(ItemId.WorkPlank, 3));
                supply.Equip(leftHand, 0);
                supply.Equip(!leftHand, 1);
                right.Sync.RestoreLocalInventory(supply, 1);
                vitals.RestoreFrom(1, vitals.Max, vitals.Max);
                int Count() => right.Sync.LocalInventory.GetSlot(0).Count;
                Vector3? Food() => bridge.ReadAim(holding.PressingHand).FoodContact;
                void Reach(bool near)
                {
                    var offset = near ? new Vector3(0, -.13f, .05f) : new Vector3(leftHand ? -.16f : .16f, -.2f, .45f);
                    SetGripPose(holding, right.Head.TransformPoint(offset), right.Head.rotation);
                }
                var freeHand = leftHand ? right : left;
                SetGripPose(freeHand, right.Head.TransformPoint(new Vector3(leftHand ? .35f : -.35f, -.45f, .2f)), right.Head.rotation);
                Reach(false);
                yield return Until(() => Food().HasValue, () => $"a tracked food contact on {holding.PressingHand}, " +
                    $"gate={right.Sync.CanEatHeldFood(leftHand)}, panel={right.Rig.PanelOwnsInput}, " +
                    $"belt={right.Rig.BeltAvailable}, slot={right.Sync.HandSlot(leftHand)}");
                yield return null;
                foreach (var doc in Object.FindObjectsByType<UIDocument>())
                    Assert.That(doc.rootVisualElement?.Q<Label>("bv-held-food"), Is.Null);
                Reach(true);
                yield return null;
                Reach(false);
                yield return null;
                yield return null;
                Assert.That(Count(), Is.EqualTo(6), "A brush is not a deliberate bite.");
                Reach(true);
                string State() => $"{holding.PressingHand}, contact={Food()}, count={Count()}, " +
                    $"gate={right.Sync.CanEatHeldFood(leftHand)}, panel={right.Rig.PanelOwnsInput}, " +
                    $"belt={right.Rig.BeltAvailable}, slot={right.Sync.HandSlot(leftHand)}, " +
                    $"hand={right.Head.InverseTransformPoint(holding.Hand.position)}, hunger={vitals.Hunger}";
                yield return Until(() => Count() == 5, () => $"one bite from {State()}");
                yield return new WaitForSecondsRealtime(.5f);
                Assert.That(Count(), Is.EqualTo(5), "Dwell must disarm until withdrawal.");
                Assert.That(vitals.Hunger, Is.GreaterThan(1));
                Assert.That(right.Rig.PointerHand, Is.EqualTo(Role.Right));

                Reach(false);
                yield return null;
                yield return null;
                yield return AcquirePointer(holding);
                Reach(true);
                Press(holding.Trigger);
                yield return null;
                Release(holding.Trigger);
                yield return new WaitForSecondsRealtime(.5f);
                Assert.That(Count(), Is.EqualTo(4), "Trigger takes priority over the gesture.");
                Reach(false);
                yield return null;
                yield return null;
                InputState.Change(holding.Device.trackingState, 2);
                Reach(true);
                yield return null;
                yield return null;
                InputState.Change(holding.Device.trackingState, 3);
                yield return new WaitForSecondsRealtime(.5f);
                Assert.That(Count(), Is.EqualTo(4), "Tracking recovery cannot arm at the mouth.");

                Reach(false);
                yield return null;
                yield return null;
                yield return AcquirePointer(right);
                right.Menu.OpenInventoryScreen();
                yield return Until(() => Find<InventoryScreenController>().AcceptsInput, () => "Pack to suppress a gesture");
                Reach(true);
                yield return new WaitForSecondsRealtime(.5f);
                Assert.That(Count(), Is.EqualTo(4));
                Assert.That(Food(), Is.Null);
                yield return PointAndClick(right, Find<InventoryScreenController>(), "bv-close");
                yield return Until(() => BlockiverseRuntimeState.AllowWorldInput, () => "gameplay after Pack");
                Reach(false);
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator EitherOffhandCanEatOnceOrTransferFocusWithoutActingThroughAMenu() =>
            WithTrackedHands(false, Role.Right, true, OffhandFood, platform: true);

        IEnumerator OffhandFood(CardVisit right, XRController other)
        {
            var left = OtherHand(right, other);
            var rig = right.Rig;
            var sync = right.Sync;
            var bridge = Find<BlockiverseCreativeInputBridge>();
            var vitals = right.Sync.GetComponent<SurvivalVitalsRuntime>().SurvivalVitals;
            var pack = Find<InventoryScreenController>();
            foreach (var holding in new[] { left, right })
            {
                bool leftHoldsFood = holding.PressingHand == Role.Left;
                var active = leftHoldsFood ? right : left;
                Assert.That(rig.PointerHand, Is.EqualTo(active.PressingHand));
                var supply = new Inventory(ItemRegistry.Default);
                supply.SetSlot(0, new ItemStack(ItemId.BerryCluster, 4));
                supply.SetSlot(1, new ItemStack(ItemId.WorkPlank, 3));
                supply.Equip(leftHoldsFood, 0);
                supply.Equip(!leftHoldsFood, 1);
                sync.RestoreLocalInventory(supply, 1);
                vitals.RestoreFrom(1, vitals.Max, vitals.Max);
                yield return null;
                Assert.That(sync.HoldsConsumable(leftHoldsFood), Is.True);

                Press(holding.Trigger);
                yield return null;
                yield return null;
                yield return null;
                Assert.That(sync.LocalInventory.GetSlot(0).Count, Is.EqualTo(4), "Handoff never eats.");
                Assert.That(rig.PointerHand, Is.EqualTo(holding.PressingHand));
                Release(holding.Trigger);
                yield return AcquirePointer(holding);
                Press(holding.Trigger);
                yield return null;
                yield return null;
                Release(holding.Trigger);
                yield return Until(() => sync.LocalInventory.GetSlot(0).Count == 3, () => "one active-hand bite");
                Assert.That(vitals.Hunger, Is.GreaterThan(1));
                yield return AcquirePointer(active);

                var grip = holding.Device.GetChildControl<ButtonControl>("gripPressed");
                Press(grip);
                yield return null;
                yield return null;
                Assert.That(rig.PointerHand, Is.EqualTo(holding.PressingHand));
                Assert.That(holding.Ray.isActiveAndEnabled || active.Ray.isActiveAndEnabled, Is.False);
                Assert.That(bridge.ReadAim(holding.PressingHand).HitPoint.HasValue, Is.False,
                    "The handoff cannot acquire a world target while Grip remains down.");
                Release(grip);
                yield return AcquirePointer(holding);
                yield return AcquirePointer(active);

                right.Menu.OpenInventoryScreen();
                yield return Until(() => pack.AcceptsInput, () => "Pack ready for a pointer handoff");
                yield return AcquirePointer(holding);
                Assert.That(pack.AcceptsInput, Is.True);
                yield return PointAndClick(holding, pack, "bv-close");
                yield return Until(() => BlockiverseRuntimeState.AllowWorldInput, () => "gameplay after Pack");
                Assert.That(sync.LocalInventory.GetSlot(0).Count, Is.EqualTo(3));
                Assert.That(sync.LocalInventory.GetSlot(1).Count, Is.EqualTo(3));
                Assert.That(sync.HandSlot(leftHoldsFood), Is.Zero);
                Assert.That(sync.HandSlot(!leftHoldsFood), Is.EqualTo(1));
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator PackDragMovesOneStackAndCancelsReleaseOutsideTheGrid() =>
            WithTrackedHands(false, Role.Right, true, PackDrag, platform: true);

        IEnumerator PackDrag(CardVisit right, XRController other)
        {
            var bag = Find<InventoryScreenController>();
            var supplies = new Inventory(ItemRegistry.Default);
            var stack = new ItemStack(ItemId.WorkPlank, 4);
            supplies.SetSlot(1, stack);
            supplies.Equip(false, 1);
            right.Sync.RestoreLocalInventory(supplies, 1);
            right.Menu.OpenInventoryScreen();
            yield return Until(() => bag.AcceptsInput, () => "Pack ready");
            var hand = OtherHand(right, other);
            IEnumerator Move(CardVisit user, string source, string target)
            {
                yield return PointAt(user, bag, bag.Root.Q(source));
                if (source == "bv-slot-2")
                {
                    int grabs = 0;
                    void OnPulse(BlockiverseHapticPattern pulse)
                    {
                        if (pulse.DurationSeconds == BlockiverseHapticPattern.UiClick.DurationSeconds) grabs++;
                    }
                    user.Rig.RightControllerHaptics.ImpulseRequested += OnPulse;
                    try
                    {
                        Press(user.Trigger);
                        yield return null;
                        yield return null;
                        Assert.That(grabs, Is.EqualTo(1), "Grab feedback must precede the first drag motion.");
                        var label = bag.Root.Q("bv-hotbar-label");
                        yield return Sweep(user, user.Ray.rayOriginTransform ?? user.Ray.transform, CentreInWorld(bag, label));
                        Assert.That(grabs, Is.EqualTo(1), "Crossing the drag threshold must not repeat the grab.");
                        Assert.That(Vector3.Distance(CentreInWorld(bag, bag.Root.Q("bv-dragged")), CentreInWorld(bag, label)),
                            Is.LessThan(.025f), "Drag preview must cross the non-interactive Belt label.");
                    }
                    finally { user.Rig.RightControllerHaptics.ImpulseRequested -= OnPulse; }
                }
                else
                {
                    Press(user.Trigger);
                    yield return null;
                    yield return null;
                }
                yield return Sweep(user, user.Ray.rayOriginTransform ?? user.Ray.transform, CentreInWorld(bag, bag.Root.Q(target)));
                Assert.That(bag.Root.Q("bv-dragged").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(bag.Root.Q("bv-confirm-transfer").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                Assert.That(right.Sync.LocalInventory.CountOf(ItemId.WorkPlank), Is.EqualTo(4));
                Release(user.Trigger);
                yield return null;
                yield return null;
                Assert.That(bag.Root.Q("bv-dragged").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            }

            yield return Move(right, "bv-slot-2", "bv-pack-slot-10");
            Assert.That(right.Sync.LocalInventory.GetSlot(1).IsEmpty, Is.True);
            Assert.That(right.Sync.LocalInventory.GetSlot(19), Is.EqualTo(stack));
            Assert.That(right.Sync.HandSlot(false), Is.EqualTo(-1));
            yield return Move(hand, "bv-pack-slot-10", "bv-close");
            Assert.That(bag.AcceptsInput, Is.True);
            Assert.That(right.Sync.LocalInventory.GetSlot(19), Is.EqualTo(stack));
            yield return Move(hand, "bv-pack-slot-10", "bv-slot-8");
            Assert.That(right.Sync.LocalInventory.GetSlot(19).IsEmpty, Is.True);
            Assert.That(right.Sync.LocalInventory.GetSlot(7), Is.EqualTo(stack));
            Assert.That(right.Sync.LocalInventory.CountOf(ItemId.WorkPlank), Is.EqualTo(4));

            // A perfectly valid destination must still cancel if the dragging
            // controller disappears before release and returns holding the trigger.
            yield return PointAt(hand, bag, bag.Root.Q("bv-slot-8"));
            Press(hand.Trigger);
            yield return null;
            yield return null;
            yield return Sweep(hand, hand.Ray.rayOriginTransform ?? hand.Ray.transform,
                CentreInWorld(bag, bag.Root.Q("bv-pack-slot-10")));
            Assert.That(bag.Root.Q("bv-dragged").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Release(other.isTracked);
            InputState.Change(other.trackingState, 0);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(bag.Root.Q("bv-dragged").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Press(other.isTracked);
            InputState.Change(other.trackingState, 3);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(right.Rig.CanUseHand(Role.Left), Is.False);
            Release(hand.Trigger);
            yield return Until(() => right.Rig.CanUseHand(Role.Left), () => "rearmed after a canceled drag");
            Assert.That(right.Sync.LocalInventory.GetSlot(7), Is.EqualTo(stack));
            Assert.That(right.Sync.LocalInventory.GetSlot(19).IsEmpty, Is.True);
            Assert.That(right.Sync.LocalInventory.CountOf(ItemId.WorkPlank), Is.EqualTo(4));
            yield return PointAndClick(right, bag, "bv-close");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator PackEquipStagesBothRaysAndCancelsWhenTheSpareLosesTracking() =>
            WithTrackedHands(false, Role.Right, true, EquipRays, platform: true);

        IEnumerator EquipRays(CardVisit right, XRController other)
        {
            var left = OtherHand(right, other);
            var rig = right.Rig;
            var bag = Find<InventoryScreenController>();
            var supplies = new Inventory(ItemRegistry.Default);
            for (int i = 0; i < 4; ++i) supplies.SetSlot(i, new ItemStack(ItemId.WorkPlank, i + 1));
            supplies.Equip(true, 0);
            supplies.Equip(false, 1);
            right.Sync.RestoreLocalInventory(supplies, 1);
            right.Menu.OpenInventoryScreen();
            yield return Until(() => bag.AcceptsInput, () => "Pack ready");
            var inventory = right.Sync.LocalInventory;
            ulong revision = inventory.Revision;
            (int, int) Hands() => (right.Sync.HandSlot(true), right.Sync.HandSlot(false));
            IEnumerator Tap(CardVisit hand, string target)
            {
                yield return PointAt(hand, bag, bag.Root.Q(target), dualEquip: true);
                Press(hand.Trigger);
                yield return null;
                yield return null;
                Release(hand.Trigger);
                for (int i = 0; i < 3; ++i) yield return null;
            }
            yield return PointAndClick(right, bag, "bv-equip");
            int leftTicks = 0, leftClicks = 0, rightClicks = 0;
            void LeftPulse(BlockiverseHapticPattern pulse)
            {
                if (pulse.DurationSeconds == BlockiverseHapticPattern.UiTick.DurationSeconds) leftTicks++;
                if (pulse.DurationSeconds == BlockiverseHapticPattern.UiClick.DurationSeconds) leftClicks++;
            }
            void RightPulse(BlockiverseHapticPattern pulse)
            {
                if (pulse.DurationSeconds == BlockiverseHapticPattern.UiClick.DurationSeconds) rightClicks++;
            }
            rig.LeftControllerHaptics.ImpulseRequested += LeftPulse;
            rig.RightControllerHaptics.ImpulseRequested += RightPulse;
            try
            {
                yield return Tap(left, "bv-slot-3");
                Assert.That(leftTicks, Is.Positive, "Hover follows the left Equip ray.");
                Assert.That((leftClicks, rightClicks), Is.EqualTo((1, 0)));
                yield return Tap(right, "bv-slot-4");
                Assert.That((leftClicks, rightClicks), Is.EqualTo((1, 1)));
            }
            finally
            {
                rig.LeftControllerHaptics.ImpulseRequested -= LeftPulse;
                rig.RightControllerHaptics.ImpulseRequested -= RightPulse;
            }
            Assert.That(Hands(), Is.EqualTo((2, 3)));
            Assert.That(rig.PointerHand, Is.EqualTo(Role.Right));
            yield return Tap(left, "bv-confirm-transfer");
            Assert.That(Hands(), Is.EqualTo((2, 3)), "Only the owner can click Done.");
            // Park the spare on its preview slot. Two overlaid identical
            // discs at Done cannot be separated by the per-eye pixel test.
            yield return PointAt(left, bag, bag.Root.Q("bv-slot-3"), dualEquip: true);
            yield return Tap(right, "bv-confirm-transfer");
            Assert.That(Hands(), Is.EqualTo((2, 3)));
            Assert.That(rig.CanPoint(Role.Left), Is.False);
            Assert.That(rig.CanPoint(Role.Right), Is.True);
            Assert.That(inventory.Revision, Is.EqualTo(revision));

            yield return PointAndClick(right, bag, "bv-equip");
            yield return Tap(left, "bv-slot-1");
            yield return PointAt(left, bag, bag.Root.Q("bv-slot-2"), dualEquip: true);
            Press(left.Trigger);
            yield return null;
            yield return null;
            Release(other.isTracked);
            InputState.Change(other.trackingState, 0);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(bag.Root.Q("bv-hand-choices").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(rig.CanPoint(Role.Right), Is.True, "A missing spare with a held trigger must not lock the owner.");
            Assert.That(rig.CanUseHand(Role.Left), Is.False);
            Press(other.isTracked);
            InputState.Change(other.trackingState, 3);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(rig.CanPoint(Role.Left), Is.False);
            Assert.That(rig.CanUseHand(Role.Left), Is.False, "A returning hand needs a tracked release.");
            Assert.That(rig.CanPoint(Role.Right), Is.True);
            Release(left.Trigger);
            yield return Until(() => rig.CanPoint(Role.Right) && rig.CanUseHand(Role.Left), () => "rearmed after release");
            Assert.That(rig.CanPoint(Role.Left), Is.False);
            Assert.That(Hands(), Is.EqualTo((0, 3)));
            yield return PointAndClick(right, bag, "bv-close");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator PackEquipRecoversWhenAReleaseNeverArrives() =>
            WithTrackedHands(false, Role.Right, true, LostEquipRelease, platform: true);

        IEnumerator LostEquipRelease(CardVisit right, XRController other)
        {
            var left = OtherHand(right, other);
            var bag = Find<InventoryScreenController>();
            var supplies = new Inventory(ItemRegistry.Default);
            for (int i = 0; i < 4; ++i) supplies.SetSlot(i, new ItemStack(ItemId.WorkPlank, i + 1));
            supplies.Equip(true, 0);
            supplies.Equip(false, 1);
            right.Sync.RestoreLocalInventory(supplies, 1);
            right.Menu.OpenInventoryScreen();
            yield return Until(() => bag.AcceptsInput, () => "Pack ready");
            (int, int) Hands() => (right.Sync.HandSlot(true), right.Sync.HandSlot(false));
            IEnumerator Tap(string target)
            {
                yield return PointAt(right, bag, bag.Root.Q(target), dualEquip: true);
                Press(right.Trigger);
                yield return null;
                yield return null;
                Release(right.Trigger);
                for (int i = 0; i < 4; ++i) yield return null;
            }
            yield return PointAndClick(right, bag, "bv-equip");
            var choices = bag.Root.Q("bv-hand-choices");
            Assert.That(choices.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            // Equip draws both pointers. Keep the spare on the panel, away from every target.
            yield return PointAt(left, bag, bag.Root.Q("bv-slot-1"), dualEquip: true);

            // Lose the release for the screen and for Toolkit's own button, which keeps
            // its capture. The physical trigger still reads as released. The panel saw the
            // event, so also drop the click it derives. A truly lost release has none.
            // A captured slot gets both without the tree seeing them, so filter there and rebind behind.
            var slot = bag.Root.Q<Button>("bv-slot-3");
            var tree = bag.Root.panel.visualTree;
            int lost = 0;
            EventCallback<PointerUpEvent> lose = e => { lost++; e.StopImmediatePropagation(); };
            EventCallback<ClickEvent> drop = e => e.StopImmediatePropagation();
            void Call(string method) => typeof(InventoryScreenController)
                .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(bag, null);
            Call("UnbindDirectInput");
            slot.RegisterCallback(lose, TrickleDown.TrickleDown);
            tree.RegisterCallback(lose, TrickleDown.TrickleDown);
            slot.RegisterCallback(drop, TrickleDown.TrickleDown);
            Call("BindDirectInput");
            try { yield return Tap("bv-slot-3"); }
            finally
            {
                slot.UnregisterCallback(lose, TrickleDown.TrickleDown);
                tree.UnregisterCallback(lose, TrickleDown.TrickleDown);
                slot.UnregisterCallback(drop, TrickleDown.TrickleDown);
            }
            Assert.That(lost, Is.EqualTo(1), "Setup: the panel must see one release that goes no further.");
            Assert.That(Hands(), Is.EqualTo((0, 1)), "A lost release must not choose a slot.");
            Assert.That(choices.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), "Equip stays open.");

            yield return Tap("bv-slot-4");
            Assert.That(Hands(), Is.EqualTo((0, 3)), "The next press must reach its own slot.");
            yield return Tap("bv-confirm-transfer");
            Assert.That(choices.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "Done must still work.");
            yield return PointAndClick(right, bag, "bv-close");
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator SurvivalActionCountsWithRealTriggerAndStickInput() =>
            WithTrackedHands(false, Role.Right, true, SurvivalActions, platform: true);

        [UnityTest, Timeout(300000)]
        public IEnumerator MirroredSurvivalActionsUseTheOtherHandAtEveryStation() =>
            WithTrackedHands(false, Role.Left, true, SurvivalActions, platform: true);

        // Start each count in the world with all panels closed. Setup and closing the panel
        // afterwards are outside the measurement. Keep the same hand throughout
        // a measured operation so no handoff press is hidden inside its count.
        IEnumerator SurvivalActions(CardVisit first, XRController other)
        {
            var second = OtherHand(first, other);
            var manager = Find<CreativeWorldManager>();
            var bridge = Find<BlockiverseCreativeInputBridge>();
            var wrist = Find<HotbarStripController>();
            var bag = Find<InventoryScreenController>();
            var craft = Find<CraftingScreenController>();
            var crate = Find<CrateScreenController>();
            var kiln = Find<StationScreenController>();
            var sync = first.Sync;
            var rig = first.Rig;
            var head = first.Head;
            var forward = Quaternion.Euler(0, head.eulerAngles.y, 0);
            var turn = first.PressingHand == Role.Left ? first.Device : other;
            var stick = turn.GetChildControl<ButtonControl>("menuButton");
            int steps = 0;
            void Begin()
            {
                Assert.That(BlockiverseRuntimeState.AllowWorldInput && !wrist.IsWristMenuOpen, Is.True);
                steps = 0;
            }
            void Count(string task, int expected)
            {
                Assert.That(steps, Is.EqualTo(expected), task);
                Debug.Log($"[Actions] {task} = {steps}");
            }
            void Supply(params (int slot, ItemId id, int count)[] contents)
            {
                var supply = new Inventory(ItemRegistry.Default);
                foreach (var (slot, id, count) in contents)
                    supply.SetSlot(slot, new ItemStack(id, count));
                sync.RestoreLocalInventory(supply, 0);
            }
            IEnumerator Click(CardVisit hand, UiToolkitScreenController panel, string control)
            {
                yield return Until(() => panel.AcceptsInput && panel.Root.Q(control) != null,
                    () => $"{control} on {panel.name}");
                Assert.That(rig.PointerHand, Is.EqualTo(hand.PressingHand), control);
                ++steps;
                yield return PointAndClick(hand, panel, panel.Root.Q(control));
            }
            IEnumerator Launch()
            {
                ++steps;
                Press(stick);
                yield return null;
                yield return null;
                Release(stick);
                yield return Until(() => wrist.IsWristMenuOpen, () => "launcher after menu click");
            }
            IEnumerator Close(CardVisit hand, UiToolkitScreenController panel, string control = "bv-close")
            {
                yield return PointAndClick(hand, panel, panel.Root.Q(control));
                yield return Until(() => BlockiverseRuntimeState.AllowWorldInput, () => "world after Close");
                yield return null;
            }
            IEnumerator Use(CardVisit hand, Vector3 direction, UseVerb expected)
            {
                var origin = head.position + forward * new Vector3(0, -.15f, .15f);
                Assert.That(rig.PointerHand, Is.EqualTo(hand.PressingHand), expected.ToString());
                yield return Aim(hand, origin, direction);
                var aim = bridge.ReadAim(hand.PressingHand);
                Assert.That(aim.Decision.Trigger, Is.EqualTo(expected),
                    $"{hand.PressingHand}, {aim.Decision.Hint}, {aim.Context.Block}, {aim.Context.Target}, " +
                    $"from {origin:F3} along {direction:F4}, hit {aim.HitPoint}");
                if (aim.HitPoint.HasValue)
                    PointerRendering.AssertVisible(head, hand.Cursor, aim.HitPoint.Value);
                ++steps;
                Press(hand.Trigger);
                yield return null;
                yield return null;
                Release(hand.Trigger);
                yield return null;
                yield return null;
            }

            var centre = head.position + forward * new Vector3(0, -.55f, 2.15f);
            var box = CreativeInteractionController.ToBlockPosition(centre - forward * Vector3.right);
            var station = CreativeInteractionController.ToBlockPosition(centre);
            var table = CreativeInteractionController.ToBlockPosition(centre + forward * Vector3.right);
            Vector3 Toward(BlockPosition cell, float height = .5f) =>
                (new Vector3(cell.X + .5f, cell.Y + height, cell.Z + .5f) -
                    (head.position + forward * new Vector3(0, -.15f, .15f))).normalized;
            manager.World.SetBlock(box, BlockRegistry.StorageCrate);
            manager.World.SetBlock(station, BlockRegistry.ClayKiln);
            manager.World.SetBlock(table, BlockRegistry.BuildTable);
            var storage = new Inventory(ItemRegistry.Default, ContainerInventoryStore.DefaultContainerSlotCount, 0);
            manager.GetOrCreateContainerStore().Set(box, storage);
            manager.Presentation.RebuildSpawnRegion(station);
            yield return null;
            Physics.SyncTransforms();

            Supply((43, ItemId.ClayLump, 3));
            Begin();
            yield return Launch();
            yield return Click(first, wrist, "bv-hotbar-slot-7");
            Assert.That(sync.SelectedHotbarSlotIndex, Is.EqualTo(7));
            Count("Select any belt slot", 2);
            Press(stick);
            yield return null;
            Release(stick);
            yield return null;
            yield return Until(() => !wrist.IsWristMenuOpen, () => "wrist to hide");

            Begin();
            yield return Launch();
            yield return Click(first, wrist, "bv-tile-0");
            yield return Click(first, bag, "bv-pack-slot-34");
            yield return Click(first, bag, "bv-equip");
            // Equip enables both rays, but a cursor only appears at a real hit.
            // Park the spare on a separate belt slot while the owner selects
            // the backpack stack and clicks Done. Aiming adds no trigger press.
            yield return PointAt(second, bag, bag.Root.Q("bv-slot-3"), dualEquip: true);
            Assert.That(rig.PointerHand, Is.EqualTo(first.PressingHand));
            IEnumerator DualTap(string name)
            {
                yield return PointAt(first, bag, bag.Root.Q(name), dualEquip: true);
                ++steps;
                Press(first.Trigger);
                yield return null;
                yield return null;
                Release(first.Trigger);
                for (int i = 0; i < 3; i++) yield return null;
            }
            yield return DualTap("bv-pack-slot-34");
            Assert.That(sync.EquippedItem, Is.EqualTo(new ItemStack(ItemId.ClayLump, 3)));
            Assert.That(sync.LocalInventory.GetSlot(43).IsEmpty, Is.True);
            Count("Hold backpack item", 5);
            yield return DualTap("bv-confirm-transfer");
            Assert.That(rig.CanPoint(first.PressingHand), Is.True, "Done must leave the owner active.");
            Assert.That(rig.CanPoint(second.PressingHand), Is.False, "Done must exit dual Equip mode.");
            yield return Close(second, bag);

            Supply((43, ItemId.ClayLump, 3));
            Begin();
            yield return Use(second, Toward(box), UseVerb.OpenContainer);
            yield return Until(() => crate.AcceptsInput, () => "open crate");
            yield return PointAt(second, crate, crate.Root.Q("bv-pack-slot-34"));
            yield return Click(second, crate, "bv-pack-slot-34");
            Assert.That(storage.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.ClayLump, 3)));
            Assert.That(sync.LocalInventory.GetSlot(43).IsEmpty, Is.True);
            Count("Backpack to crate", 2);
            yield return Close(first, crate);

            Supply((43, ItemId.ClayLump, 3), (10, ItemId.Embercoal, 2));
            Begin();
            yield return Use(first, Toward(station), UseVerb.OpenStation);
            yield return Click(first, kiln, "bv-pack-slot-34");
            yield return Click(first, kiln, "bv-pack-slot-1");
            Assert.That(sync.LocalInventory.GetSlot(43).IsEmpty, Is.True);
            Assert.That(sync.LocalInventory.GetSlot(10).IsEmpty, Is.True);
            Count("Load kiln with two full stacks", 3);
            yield return Close(first, kiln, "bv-station-close");

            var vitals = sync.GetComponent<SurvivalVitalsRuntime>().SurvivalVitals;
            vitals.RestoreFrom(1, vitals.Max, vitals.Max);
            Supply((43, ItemId.BerryCluster, 2), (0, ItemId.BerryCluster, 2));
            Begin();
            yield return Use(first, forward * Vector3.up, UseVerb.Eat);
            Assert.That(sync.EquippedItem.Count, Is.EqualTo(1));
            Assert.That(vitals.Hunger, Is.GreaterThan(1));
            Count("Eat held food", 1);
            vitals.RestoreFrom(1, vitals.Max, vitals.Max);
            Begin();
            yield return Launch();
            yield return Click(first, wrist, "bv-tile-0");
            yield return Click(first, bag, "bv-pack-slot-34");
            yield return Click(first, bag, "bv-consume");
            Assert.That(sync.LocalInventory.GetSlot(43).Count, Is.EqualTo(1));
            Assert.That(sync.EquippedItem.Count, Is.EqualTo(1));
            Assert.That(vitals.Hunger, Is.GreaterThan(1));
            Count("Eat from backpack", 4);
            yield return Close(first, bag);

            Supply((0, ItemId.WorkPlank, 1), (20, ItemId.StoutPole, 1), (43, ItemId.FiberCord, 1));
            Begin();
            // The tabletop spans 11 to 13.9 sixteenths. The centre of the cell is empty.
            yield return Use(first, Toward(table, .8f), UseVerb.OpenStation);
            yield return Click(first, craft, "bv-craft-" + ItemId.ReedwoodKnife.Value);
            Assert.That(sync.LocalInventory.CountOf(ItemId.ReedwoodKnife), Is.EqualTo(1));
            Count("Craft a knife at a bench", 2);
            yield return Close(first, craft, "bv-crafting-close");

            Supply((1, ItemId.FlintyShingle, 1), (10, ItemId.StoutPole, 1), (30, ItemId.FiberCord, 1));
            Begin();
            yield return Launch();
            yield return Click(first, wrist, "bv-tile-0");
            yield return Click(first, bag, "bv-tab-craft");
            yield return Click(first, craft, "bv-craft-" + ItemId.FlintKnife.Value);
            Assert.That(sync.LocalInventory.CountOf(ItemId.FlintKnife), Is.EqualTo(1));
            Count("Craft a knife by hand", 4);
            yield return Close(second, craft, "bv-crafting-close");

            Begin();
            yield return Launch();
            yield return Click(second, wrist, "bv-tile-0");
            yield return Click(second, bag, "bv-tab-craft");
            yield return Click(second, craft, "bv-ready-only");
            yield return Click(second, craft, "bv-category-5");
            Assert.That(craft.VisibleRecipes.Count, Is.GreaterThan(0));
            foreach (var recipe in craft.VisibleRecipes)
                Assert.That(recipe.RequiredStation, Is.EqualTo(CraftingStation.ClayKiln));
            Count("Find an unpinned recipe by category", 5);
            yield return Close(second, craft, "bv-crafting-close");

            // Reuse the same list cell between trigger down and up. A stale release must
            // not send the replacement command, including when both actions are available.
            Supply((1, ItemId.BranchwoodLog, 1));
            yield return Launch();
            yield return Click(second, wrist, "bv-tile-0");
            yield return Click(second, bag, "bv-tab-craft");
            string oldId = "bv-craft-" + ItemId.WorkPlank.Value;
            string nextId = "bv-craft-" + ItemId.StoneRubble.Value;
            yield return Until(() => craft.Root.Q(oldId) != null, () => "the first recipe");
            var reused = craft.Root.Q<Button>(oldId);
            yield return PointAt(second, craft, reused);
            Press(second.Trigger);
            yield return null;
            yield return null;
            Supply((1, ItemId.Graystone, 1));
            yield return Until(() => craft.Root.Q(nextId) != null, () => "the replacement recipe");
            Assert.That(craft.Root.Q<Button>(nextId), Is.SameAs(reused));
            Release(second.Trigger);
            yield return null;
            yield return null;
            Assert.That(sync.LocalInventory.CountOf(ItemId.Graystone), Is.EqualTo(1));
            Assert.That(sync.LocalInventory.CountOf(ItemId.StoneRubble), Is.Zero);
            yield return Click(second, craft, nextId);
            Assert.That(sync.LocalInventory.CountOf(ItemId.StoneRubble), Is.EqualTo(4));
            yield return Close(second, craft, "bv-crafting-close");
        }
    }
}
