using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.UI.Toolkit;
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
        public void WristKeepsStatusPassiveAndPinActionsSeparateFromLaunchersAtEveryScale(float scale)
        {
            var sheet = Screen<HotbarStripController>();
            var layout = Layout<HotbarStripController>();
            Assert.That(layout.PlacementProfile, Is.EqualTo(UiToolkitPlacementProfile.Wrist));
            Assert.That(layout.WidthPixels * scale / 1000f, Is.EqualTo(WristLauncher.Width * scale).Within(.001f));
            Assert.That(layout.HeightPixels * scale / 1000f, Is.EqualTo(WristLauncher.Height * scale).Within(.001f));
            var wrist = sheet.Root.Q("bv-wrist");
            var status = wrist.Q("bv-status-band");
            Assert.That(status.pickingMode, Is.EqualTo(PickingMode.Ignore));
            Assert.That(status.Query<Button>().ToList(), Is.EqualTo(new[] { status.Q<Button>("bv-temperature") }),
                "The unit selector is the only interactive control in the status band.");
            Assert.That(status.Q("bv-vitals").pickingMode, Is.EqualTo(PickingMode.Ignore));
            Assert.That(status.Q("bv-pin").pickingMode, Is.EqualTo(PickingMode.Ignore));
            var tiles = wrist.Q("bv-tiles");
            Assert.That(tiles.Query<Button>(className: "hb-tile").ToList().ConvertAll(b => b.name),
                Is.EquivalentTo(new[] { "bv-tile-0", "bv-tile-1", "bv-tile-2", "bv-pins-show" }));
            var details = tiles.Q("bv-pins-panel");
            Assert.That(details.Q<Button>("bv-pins-back"), Is.Not.Null);
            Assert.That(details.Q<ListView>("bv-pins-list").selectionType, Is.EqualTo(SelectionType.None));
            Assert.That(wrist.ClassListContains("hb-has-pins"), Is.False);
            Assert.That(wrist.ClassListContains("hb-pins-open"), Is.False);
            var slots = wrist.Q("bv-hotbar-strip").Query(className: "hb-slot").ToList();
            Assert.That(slots.Count, Is.EqualTo(10));
            for (int index = 0; index < slots.Count; index++)
            {
                Assert.That(slots[index].name, Is.EqualTo("bv-hotbar-slot-" + index));
                Assert.That(slots[index].pickingMode, Is.EqualTo(PickingMode.Position));
            }
            Assert.That(sheet.IsWristMenuOpen, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WristSeparatesDaylightFromLocalPrecipitationAndFog(bool dark)
        {
            var menu = Screen<HotbarStripController>();
            menu.Root.EnableInClassList("journal-dark", dark);
            var phase = menu.Root.Q<Label>("bv-day-phase");
            var weather = menu.Root.Q<Label>("bv-local-weather");
            var local = new EnvironmentState { Weather = WeatherState.LightRain, Precipitation = PrecipitationKind.Snow };
            menu.SetReading(9600, .25f, "meadow", local);
            Assert.That(phase.text, Is.EqualTo("Daytime"));
            Assert.That(weather.text, Is.EqualTo("Light Snow"));
            var temperature = menu.Root.Q<Button>("bv-temperature");
            local.Temperature = 30f;
            menu.SetReading(9600, .25f, "meadow", local);
            Assert.That(temperature.text, Does.EndWith("Hot"));
            local.Temperature = -10f;
            menu.SetReading(9600, .25f, "meadow", local);
            Assert.That(temperature.text, Does.EndWith("Cold"));
            local.Temperature = 20f;
            local.Precipitation = PrecipitationKind.Rain;
            menu.SetReading(9600, .25f, "meadow", local);
            Assert.That(phase.text, Is.EqualTo("Daytime"));
            Assert.That(weather.text, Is.EqualTo("Light Rain"));
            menu.SetReading(24000, .55f, "meadow", local);
            Assert.That(phase.text, Is.EqualTo("Night"));
            Assert.That(weather.text, Is.EqualTo("Light Rain"));
            menu.SetReading(24000, .55f, "meadow", new EnvironmentState { Weather = WeatherState.Fog });
            Assert.That(phase.text, Is.EqualTo("Night"));
            Assert.That(weather.text, Is.EqualTo("Fog"));
            Assert.That(menu.Root.ClassListContains("journal-dark"), Is.EqualTo(dark));
        }

        [Test]
        public void ClockUsesWorldTimeAndDoesNotChangeJournalMode()
        {
            var clock = Screen<HotbarStripController>();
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
        public void IndependentPinsTrackLocalStacksAcrossFailedAndSuccessfulCrafts()
        {
            MultiplayerSurvivalSync sync = Create<MultiplayerSurvivalSync>();
            sync.Configure(null, null, null);
            CraftingScreenController crafting = Screen<CraftingScreenController>();
            crafting.ConfigureSurvivalSync(sync);
            crafting.Bind(CraftingRecipeBook.Default, sync.LocalInventory);
            string Summary()
            {
                Assert.That(CraftingRecipeBook.Default.TryGetByOutput(sync.RecipePin.Outputs[0], out var recipe), Is.True);
                return HotbarStripController.PinSummary(sync.LocalInventory, recipe, ItemRegistry.Default);
            }

            Assert.That(sync.LocalInventory.CountOf(ItemId.WorkPlank), Is.Zero);
            crafting.TogglePin(ItemId.WorkPlank);
            Assert.That(Summary(), Does.Contain(ItemRegistry.Default.Get(ItemId.BranchwoodLog).Name));
            Assert.That(crafting.CanCraft(ItemId.WorkPlank), Is.False);
            Assert.That(crafting.TryCraftByOutput(ItemId.WorkPlank).Succeeded, Is.False);
            Assert.That(sync.RecipePin.HasPin, Is.True);

            crafting.TogglePin(ItemId.Glowwick);
            Assert.That(sync.RecipePin.Contains(ItemId.Glowwick), Is.True);
            Assert.That(Summary(), Is.Not.Empty);
            Assert.That(sync.RecipePin.Outputs.Count, Is.EqualTo(2));
            sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));
            crafting.Refresh();
            Assert.That(Summary(), Is.EqualTo(UiText.Get("ui.wrist.ready")));
            Assert.That(crafting.CanCraft(ItemId.WorkPlank), Is.True);
            Assert.That(crafting.TryCraftByOutput(ItemId.WorkPlank).Succeeded, Is.True);
            Assert.That(sync.LocalInventory.CountOf(ItemId.WorkPlank), Is.EqualTo(6));
            Assert.That(sync.RecipePin.Outputs, Is.EqualTo(new[] { ItemId.WorkPlank, ItemId.Glowwick }));
            crafting.TogglePin(ItemId.WorkPlank);
            Assert.That(sync.RecipePin.Outputs, Is.EqualTo(new[] { ItemId.Glowwick }));
        }

        [Test]
        public void CraftAndPinsExplainFuelBusyOutputAndStationWithoutProcessing()
        {
            var items = ItemRegistry.Default;
            var pack = new Inventory(items, 1, 1);
            var book = CraftingRecipeBook.Default;
            var kiln = new SmeltingStationModel(CraftingStation.ClayKiln, 2);
            string Summary(ItemId output)
                => HotbarStripController.PinSummary(pack, book.GetByOutput(output), items, CraftingStation.ClayKiln, kiln);
            pack.SetSlot(0, new ItemStack(ItemId.ClayLump, 2));
            Assert.That(HotbarStripController.PinSummary(pack, book.GetByOutput(ItemId.FiredBrick), items),
                Is.EqualTo(BlockiverseLocalization.DisplayName(CraftingStation.ClayKiln)));
            pack.SetSlot(0, ItemStack.Empty);
            kiln.SetInput(0, new ItemStack(ItemId.ClayLump, 2));
            Assert.That(Summary(ItemId.FiredBrick), Does.Contain(items.Get(ItemId.Embercoal).Name));
            kiln.SetFuel(new ItemStack(ItemId.Embercoal, 2));
            Assert.That(Summary(ItemId.FiredBrick), Is.EqualTo(UiText.Get("ui.craft.start")));
            Assert.That(kiln.IsActive, Is.False);
            Assert.That(kiln.TryChoose(ItemId.FiredBrick), Is.True);
            Assert.That(Summary(ItemId.FiredBrick), Is.EqualTo(UiText.Get("ui.common.active")));
            Assert.That(Summary(ItemId.GlassShard), Is.EqualTo(UiText.Get("ui.craft.processing")));
            kiln.Tick(book.GetByOutput(ItemId.FiredBrick).TimeTicks);
            Assert.That(Summary(ItemId.FiredBrick), Is.EqualTo(UiText.Get("ui.journal.output_ready")));
            Assert.That(Summary(ItemId.GlassShard), Is.EqualTo(UiText.Get("ui.craft.output")));
            Assert.That(kiln.Output.Count, Is.EqualTo(1));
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
            Assert.That(HotbarStripController.PinSummary(inventory, recipe, ItemRegistry.Default),
                Is.EqualTo(UiText.Get("ui.craft.output")));
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 2));
            Assert.That(CraftingService.Preview(inventory, recipe, CraftingStation.None).Succeeded, Is.True);
            Assert.That(inventory.GetSlot(0).ItemId, Is.EqualTo(ItemId.BranchwoodLog));
            Assert.That(CraftingService.TryCraft(inventory, recipe, CraftingStation.None).Succeeded, Is.True);
            Assert.That(inventory.GetSlot(0), Is.EqualTo(recipe.Output));
        }
    }
}
