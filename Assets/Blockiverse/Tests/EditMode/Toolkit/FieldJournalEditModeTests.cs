using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.EditMode.Toolkit
{
    public sealed class FieldJournalEditModeTests
    {
        readonly List<GameObject> objects = new();

        T Create<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name);
            objects.Add(go);
            return go.AddComponent<T>();
        }

        static UiToolkitScreenAttribute Layout<T>() =>
            (UiToolkitScreenAttribute)Attribute.GetCustomAttribute(typeof(T), typeof(UiToolkitScreenAttribute));

        T Screen<T>() where T : UiToolkitScreenController
        {
            T screen = Create<T>();
            VisualTreeAsset document = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Layout<T>().DocumentAssetPath);
            Assert.That(document, Is.Not.Null);
            screen.AttachForTest(document.CloneTree());
            Assert.That(screen.IsBound, Is.True);
            return screen;
        }

        [TearDown]
        public void Dispose()
        {
            foreach (GameObject go in objects)
                Object.DestroyImmediate(go);
            objects.Clear();
        }

        [TestCase(0.85f)]
        [TestCase(1f)]
        [TestCase(1.35f)]
        public void ClockIsInsetAndTheMetersNeverTouchTheHotbar(float scale)
        {
            var comfort = Create<BlockiverseComfortSettings>();
            comfort.UiScale = scale;
            Rect Bounds(UiToolkitScreenAttribute layout)
            {
                var panel = Create<WorldSpaceUiPlacementController>();
                panel.ConfigureComfortSettings(comfort);
                panel.SetHudPosition(new Vector3(layout.HudLocalX, layout.HudLocalY, layout.HudLocalZ));
                Assert.That(panel.transform.localPosition.z, Is.EqualTo(1.15f));
                Vector2 size = new Vector2(layout.WidthPixels, layout.HeightPixels) * (panel.transform.localScale.x / 100f);
                return new Rect((Vector2)panel.transform.localPosition - size * 0.5f, size);
            }

            Rect clock = Bounds(Layout<JournalClockController>());
            Rect meters = Bounds(Layout<GameplayStatsController>());
            Rect pin = Bounds(Layout<JournalPinController>());
            Rect belt = Bounds(Layout<HotbarStripController>());
            Assert.That(clock.xMin, Is.EqualTo(-.562f * scale).Within(0.0001f));
            Assert.That(pin.xMax, Is.EqualTo(.774f * scale).Within(0.0001f));
            Assert.That(clock.yMax, Is.EqualTo(pin.yMax - 0.10f * scale).Within(0.0001f));
            Assert.That(clock.xMax, Is.LessThan(Bounds(Layout<StatusToastController>()).xMin - .01f * scale));
            Assert.That(clock.yMin, Is.GreaterThan(0.3f * scale));
            Assert.That(meters.xMax, Is.LessThan(belt.xMin - 0.01f));
            Assert.That(meters.yMin + 0.038f * scale, Is.EqualTo(belt.center.y).Within(0.0001f));
            Assert.That(belt.center.x, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(belt.center.y, Is.EqualTo(-0.52f * scale).Within(0.0001f));
            Assert.That(Layout<JournalPinController>().NonInteractive && Layout<JournalClockController>().NonInteractive, Is.True);
        }

        [Test]
        public void ClockUsesWorldTimeAndDoesNotChangeJournalMode()
        {
            JournalClockController clock = Screen<JournalClockController>();
            clock.Root.AddToClassList("journal-dark");
            clock.SetReading(17L * WorldConstants.TicksPerDay, 0.25f, "meadow");
            Label label = clock.Root.Q<Label>("bv-day-time");
            Assert.That(label.text, Does.Contain("Day 18").And.Contain("12:00").And.Contain("Meadow"));
            Assert.That(clock.Root.Q<JournalSymbol>("bv-day-symbol").Symbol, Is.EqualTo(JournalSymbol.Mark.Sun));
            clock.SetReading(17L * WorldConstants.TicksPerDay, 0f, null);
            Assert.That(label.text, Does.Contain("06:00"));
            clock.SetReading(17L * WorldConstants.TicksPerDay, 0.5f, null);
            Assert.That(label.text, Does.Contain("18:00"));
            clock.SetReading(18L * WorldConstants.TicksPerDay, 0.75f, null);
            Assert.That(label.text, Does.Contain("Day 19").And.Contain("00:00").And.Not.Contain("Meadow"));
            Assert.That(clock.Root.Q<JournalSymbol>("bv-day-symbol").Symbol, Is.EqualTo(JournalSymbol.Mark.Moon));
            Assert.That(clock.Root.ClassListContains("journal-dark"), Is.True);
        }

        [Test]
        public void OnePassivePinTracksTheLocalStackAndOnlyClearsOnAcceptedCraft()
        {
            MultiplayerSurvivalSync sync = Create<MultiplayerSurvivalSync>();
            sync.Configure(null, null, null);
            CraftingScreenController crafting = Screen<CraftingScreenController>();
            crafting.ConfigureSurvivalSync(sync);
            crafting.Bind(CraftingRecipeBook.Default, sync.LocalInventory);
            JournalPinController tracker = Screen<JournalPinController>();
            tracker.Bind(sync);
            VisualElement note = tracker.Root.Q("bv-pin");
            Assert.That(note.Query<Button>().ToList(), Is.Empty);
            Assert.That(note.style.display.value, Is.EqualTo(DisplayStyle.None));

            crafting.SelectRecipe(0);
            Assert.That(sync.LocalInventory.CountOf(ItemId.WorkPlank), Is.Zero);
            crafting.TogglePin();
            Assert.That(note.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(note.Q<Label>("bv-output-title").text, Is.EqualTo("Work Plank"));
            Assert.That(note.Q("bv-ingredient-0").ClassListContains("jr-ingredient--missing"), Is.True);
            Assert.That(crafting.Root.Q<Button>("bv-craft").enabledSelf, Is.False);
            crafting.CraftSelected();
            Assert.That(sync.RecipePin.HasPin, Is.True);

            crafting.SelectRecipe(4);
            crafting.TogglePin();
            Assert.That(sync.RecipePin.PinnedOutputId, Is.EqualTo(ItemId.Glowwick));
            Assert.That(note.Q("bv-ingredient-2").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            crafting.SelectRecipe(0);
            crafting.TogglePin();
            Assert.That(note.Q("bv-ingredient-2").style.display.value, Is.EqualTo(DisplayStyle.None));
            sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));
            tracker.Bind(sync);
            crafting.Refresh();
            Assert.That(note.Q("bv-ingredient-0").ClassListContains("jr-ingredient--missing"), Is.False);
            Assert.That(crafting.Root.Q<Button>("bv-craft").enabledSelf, Is.True);
            crafting.CraftSelected();
            Assert.That(sync.LocalInventory.CountOf(ItemId.WorkPlank), Is.EqualTo(6));
            Assert.That(sync.RecipePin.HasPin, Is.False);
            Assert.That(note.style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        [Test]
        public void PreviewAndCraftUseTheSameCombinedInputsAndPostRemovalCapacity()
        {
            var inventory = new Inventory(ItemRegistry.Default, 1, 1);
            var recipe = new CraftingRecipe(new ItemStack(ItemId.WorkPlank, 6), CraftingStation.None,
                new ItemStack(ItemId.BranchwoodLog, 1), new ItemStack(ItemId.BranchwoodLog, 1));
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));
            Assert.That(CraftingService.Preview(inventory, recipe, CraftingStation.None).FailureReason,
                Is.EqualTo(CraftingFailureReason.MissingIngredient));
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 3));
            Assert.That(CraftingService.Preview(inventory, recipe, CraftingStation.None).FailureReason,
                Is.EqualTo(CraftingFailureReason.OutputBlocked));
            Assert.That(inventory.GetSlot(0).Count, Is.EqualTo(3));
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 2));
            Assert.That(CraftingService.Preview(inventory, recipe, CraftingStation.None).Succeeded, Is.True);
            Assert.That(inventory.GetSlot(0).ItemId, Is.EqualTo(ItemId.BranchwoodLog));
            Assert.That(CraftingService.TryCraft(inventory, recipe, CraftingStation.None).Succeeded, Is.True);
            Assert.That(inventory.GetSlot(0), Is.EqualTo(recipe.Output));
        }
    }
}
