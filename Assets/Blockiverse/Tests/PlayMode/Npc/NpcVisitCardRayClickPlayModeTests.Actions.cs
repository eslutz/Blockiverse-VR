using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Tests.PlayMode
{
    public sealed partial class NpcVisitCardRayClickPlayModeTests
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator SurvivalActionCountsWithRealTriggerAndStickInput() =>
            WithTrackedHands(false, Role.Right, true, SurvivalActions, platform: true);

        // Start each count in the world with all panels closed. Setup and closing the panel
        // afterwards are outside the measurement. Every menu action below uses an XR trigger.
        IEnumerator SurvivalActions(CardVisit right, XRController other)
        {
            var left = OtherHand(right, other);
            var manager = Find<CreativeWorldManager>();
            var bridge = Find<BlockiverseCreativeInputBridge>();
            var wrist = Find<HotbarStripController>();
            var bag = Find<InventoryScreenController>();
            var craft = Find<CraftingScreenController>();
            var crate = Find<CrateScreenController>();
            var kiln = Find<StationScreenController>();
            var sync = right.Sync;
            var rig = right.Rig;
            var head = right.Head;
            var forward = Quaternion.Euler(0, head.eulerAngles.y, 0);
            var turn = rig.ActiveTurnHand == Role.Right ? right.Device : other;
            var stick = turn.GetChildControl<ButtonControl>("thumbstickClicked");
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
                yield return Until(() => wrist.IsWristMenuOpen, () => "launcher after turn-stick click");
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
            yield return Click(left, wrist, "bv-hotbar-slot-7");
            Assert.That(sync.SelectedHotbarSlotIndex, Is.EqualTo(7));
            Count("Select any belt slot", 2);
            Press(stick);
            yield return null;
            Release(stick);
            yield return null;
            yield return Until(() => !wrist.IsWristMenuOpen, () => "wrist to hide");

            Begin();
            yield return Launch();
            yield return Click(right, wrist, "bv-tile-0");
            yield return Click(left, bag, "bv-pack-slot-34");
            yield return Click(right, bag, "bv-pack-slot-34");
            Assert.That(sync.EquippedItem, Is.EqualTo(new ItemStack(ItemId.ClayLump, 3)));
            Assert.That(sync.LocalInventory.GetSlot(43).IsEmpty, Is.True);
            Count("Hold backpack item", 4);
            yield return Close(left, bag);

            Supply((43, ItemId.ClayLump, 3));
            Begin();
            yield return Use(left, Toward(box), UseVerb.OpenContainer);
            yield return Until(() => crate.AcceptsInput, () => "open crate");
            yield return PointAt(left, crate, crate.Root.Q("bv-pack-slot-34"));
            yield return Click(right, crate, "bv-pack-slot-34");
            Assert.That(storage.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.ClayLump, 3)));
            Assert.That(sync.LocalInventory.GetSlot(43).IsEmpty, Is.True);
            Count("Backpack to crate", 2);
            yield return Close(right, crate);

            Supply((43, ItemId.ClayLump, 3), (10, ItemId.Embercoal, 2));
            Begin();
            yield return Use(right, Toward(station), UseVerb.OpenStation);
            yield return Click(left, kiln, "bv-pack-slot-34");
            yield return Click(right, kiln, "bv-pack-slot-1");
            Assert.That(sync.LocalInventory.GetSlot(43).IsEmpty, Is.True);
            Assert.That(sync.LocalInventory.GetSlot(10).IsEmpty, Is.True);
            Count("Load kiln with two full stacks", 3);
            yield return Close(left, kiln, "bv-station-close");

            var vitals = Find<SurvivalVitalsRuntime>().SurvivalVitals;
            vitals.RestoreFrom(1, vitals.Max, vitals.Max);
            Supply((43, ItemId.BerryCluster, 2), (0, ItemId.BerryCluster, 2));
            Begin();
            yield return Use(right, forward * Vector3.up, UseVerb.Eat);
            Assert.That(sync.EquippedItem.Count, Is.EqualTo(1));
            Assert.That(vitals.Hunger, Is.GreaterThan(1));
            Count("Eat held food", 1);
            vitals.RestoreFrom(1, vitals.Max, vitals.Max);
            Begin();
            yield return Launch();
            yield return Click(right, wrist, "bv-tile-0");
            yield return Click(left, bag, "bv-pack-slot-34");
            yield return Click(right, bag, "bv-consume");
            Assert.That(sync.LocalInventory.GetSlot(43).Count, Is.EqualTo(1));
            Assert.That(sync.EquippedItem.Count, Is.EqualTo(1));
            Assert.That(vitals.Hunger, Is.GreaterThan(1));
            Count("Eat from backpack", 4);
            yield return Close(left, bag);

            Supply((0, ItemId.WorkPlank, 1), (20, ItemId.StoutPole, 1), (43, ItemId.FiberCord, 1));
            Begin();
            // The tabletop spans 11 to 13.9 sixteenths. The centre of the cell is empty.
            yield return Use(right, Toward(table, .8f), UseVerb.OpenStation);
            yield return Click(left, craft, "bv-craft-" + ItemId.ReedwoodKnife.Value);
            Assert.That(sync.LocalInventory.CountOf(ItemId.ReedwoodKnife), Is.EqualTo(1));
            Count("Craft a knife at a bench", 2);
            yield return Close(right, craft, "bv-crafting-close");

            Supply((1, ItemId.FlintyShingle, 1), (10, ItemId.StoutPole, 1), (30, ItemId.FiberCord, 1));
            Begin();
            yield return Launch();
            yield return Click(right, wrist, "bv-tile-0");
            yield return Click(left, bag, "bv-tab-craft");
            yield return Click(right, craft, "bv-craft-" + ItemId.FlintKnife.Value);
            Assert.That(sync.LocalInventory.CountOf(ItemId.FlintKnife), Is.EqualTo(1));
            Count("Craft a knife by hand", 4);
            yield return Close(left, craft, "bv-crafting-close");

            Begin();
            yield return Launch();
            yield return Click(left, wrist, "bv-tile-0");
            yield return Click(right, bag, "bv-tab-craft");
            yield return Click(left, craft, "bv-ready-only");
            yield return Click(right, craft, "bv-category-5");
            Assert.That(craft.VisibleRecipes.Count, Is.GreaterThan(0));
            foreach (var recipe in craft.VisibleRecipes)
                Assert.That(recipe.RequiredStation, Is.EqualTo(CraftingStation.ClayKiln));
            Count("Find an unpinned recipe by category", 5);
            yield return Close(left, craft, "bv-crafting-close");

            // Reuse the same list cell between trigger down and up. A stale release must
            // not send the replacement command, including when both actions are available.
            Supply((1, ItemId.BranchwoodLog, 1));
            yield return Launch();
            yield return Click(right, wrist, "bv-tile-0");
            yield return Click(left, bag, "bv-tab-craft");
            string oldId = "bv-craft-" + ItemId.WorkPlank.Value;
            string nextId = "bv-craft-" + ItemId.StoneRubble.Value;
            yield return Until(() => craft.Root.Q(oldId) != null, () => "the first recipe");
            var reused = craft.Root.Q<Button>(oldId);
            yield return PointAt(left, craft, reused);
            Press(left.Trigger);
            yield return null;
            yield return null;
            Supply((1, ItemId.Graystone, 1));
            yield return Until(() => craft.Root.Q(nextId) != null, () => "the replacement recipe");
            Assert.That(craft.Root.Q<Button>(nextId), Is.SameAs(reused));
            Release(left.Trigger);
            yield return null;
            yield return null;
            Assert.That(sync.LocalInventory.CountOf(ItemId.Graystone), Is.EqualTo(1));
            Assert.That(sync.LocalInventory.CountOf(ItemId.StoneRubble), Is.Zero);
            yield return Click(right, craft, nextId);
            Assert.That(sync.LocalInventory.CountOf(ItemId.StoneRubble), Is.EqualTo(4));
            yield return Close(left, craft, "bv-crafting-close");
        }
    }
}
