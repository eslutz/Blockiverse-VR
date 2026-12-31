using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.Networking;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;
using UnityEngine.UIElements;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.UI
{
    // The passive status band, launcher and pin details share one world-space document.
    public sealed partial class HotbarStripController
    {
        readonly WristLauncher launcher = new();
        Button launchButton;
        Role? pressedBy;
        bool selected;
        readonly Label[] values = new Label[4];
        readonly VisualElement[] bars = new VisualElement[4];
        readonly VisualElement[] meters = new VisualElement[4];
        readonly int[] readings = { -1, -1, -1, -1 };
        readonly Button[] tiles = new Button[3];
        readonly Label[] captions = new Label[3];
        readonly JournalSymbol[] marks = new JournalSymbol[3];
        Transform head;
        BlockiverseComfortSettings comfort;
        SurvivalVitalsRuntime vitals;
        CreativeWorldManager world;
        CreativeHotbar blocks;
        VisualElement popup, vitalsBand;
        Label clock, pin, flight;
        Label phase, weather;
        Button temperature;
        bool fahrenheit;
        int lastTemperature = int.MinValue, lastWarning;
        const string UnitPreference = "Blockiverse.Fahrenheit";
        void ToggleUnit()
        {
            fahrenheit = !fahrenheit;
            PlayerPrefs.SetInt(UnitPreference, fahrenheit ? 1 : 0);
            lastTemperature = int.MinValue;
            refreshAt = 0;
        }

        void ShowTemperature(float celsius, bool night, bool exposed)
        {
            int value = Mathf.RoundToInt(fahrenheit ? celsius * 1.8f + 32 : celsius);
            int warning = BlockiverseLocalAtmosphere.ExposureAdvisory(celsius, night, exposed);
            if (lastTemperature == value && lastWarning == warning) return;
            lastTemperature = value;
            lastWarning = warning;
            string advisory = warning < 0 ? " ↓ " + UiText.Get("ui.wrist.cold") :
                warning > 0 ? " ↑ " + UiText.Get("ui.wrist.hot") : string.Empty;
            temperature.text = $"{value}°{(fahrenheit ? "F" : "C")}{advisory}";
            temperature.EnableInClassList("hb-low", warning != 0);
        }

        WeatherState? lastWeather;
        bool? lastDaylight;
        int lastAirPercent = -1;
        JournalSymbol sun;
        float refreshAt;
        int lastMinute = -1, lastBiome = -1;
        long lastDay = -1;
        bool lastCreative;
        bool Creative => survivalSync != null && survivalSync.Capabilities.HasBlockCatalog;
        public bool IsWristMenuOpen => launcher.Open;

        IWristInput wristSource;
        IWristInput Source => wristSource ?? MenuController?.WristInput;

        public void ConfigureWrist(Transform viewer, BlockiverseComfortSettings settings, IWristInput source = null)
        {
            Dismiss();
            wristSource = source;
            head = viewer;
            comfort = settings;
            // The menu host owns our lifetime. Its normal follow driver must never move the launcher.
            if (TryGetComponent<WorldSpaceUiPlacementController>(out var placement))
                placement.enabled = false;
        }

        void BindWrist(VisualElement root, ref bool found)
        {
            popup = Require<VisualElement>(root, "bv-wrist", ref found);
            launchButton = Require<Button>(root, "bv-wrist-launch", ref found);
            vitalsBand = Require<VisualElement>(root, "bv-vitals", ref found);
            flight = Require<Label>(root, "bv-flight", ref found);
            clock = Require<Label>(root, "bv-day-time", ref found);
            phase = Require<Label>(root, "bv-day-phase", ref found);
            temperature = Require<Button>(root, "bv-temperature", ref found);
            bool metric = true;
            try { metric = System.Globalization.RegionInfo.CurrentRegion.IsMetric; }
            catch (System.ArgumentException) { }
            fahrenheit = PlayerPrefs.GetInt(UnitPreference, metric ? 0 : 1) != 0;
            lastTemperature = int.MinValue;
            weather = Require<Label>(root, "bv-local-weather", ref found);
            lastWeather = null;
            lastDaylight = null;
            sun = Require<JournalSymbol>(root, "bv-day-symbol", ref found);
            pin = Require<Label>(root, "bv-pin", ref found);
            showPins = Require<Button>(root, "bv-pins-show", ref found);
            backFromPins = Require<Button>(root, "bv-pins-back", ref found);
            pinList = Require<ListView>(root, "bv-pins-list", ref found);
            if (pinList != null)
            {
                pinList.selectionType = SelectionType.None;
                pinList.fixedItemHeight = 70;
                pinList.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
                pinList.makeItem = () => new PinLine(this);
                pinList.bindItem = (element, index) => ((PinLine)element).Bind(pinLines[index]);
                pinList.itemsSource = pinLines;
            }
            for (int i = 0; i < 4; i++)
            {
                values[i] = Require<Label>(root, $"bv-value-{i}", ref found);
                bars[i] = Require<VisualElement>(root, $"bv-fill-{i}", ref found);
                meters[i] = Require<VisualElement>(root, $"bv-meter-{i}", ref found);
            }
            for (int i = 0; i < 3; i++)
            {
                tiles[i] = Require<Button>(root, $"bv-tile-{i}", ref found);
                captions[i] = Require<Label>(root, $"bv-tile-text-{i}", ref found);
                marks[i] = Require<JournalSymbol>(root, $"bv-icon-{i}", ref found);
            }
            popup?.AddToClassList("hb-closed");
        }

        protected override void OnHidden() => Dismiss();

        void Dismiss()
        {
            pressedBy = null;
            selected = false;
            launchButton?.AddToClassList("hb-closed");
            ClosePins();
            Source?.SetWristPointer(null);
            launcher.Close();
            popup?.AddToClassList("hb-closed");
            RefreshInputCollider();
        }

        void ArmButton(PointerDownEvent evt)
        {
            pressedBy = launcher.ButtonVisible && Source is IEquipPointers p &&
                p.PointerHand == launcher.Opposite ? p.PointerHand : null;
        }

        void SelectButton()
        {
            selected = pressedBy == launcher.Opposite && launcher.ButtonVisible;
            pressedBy = null;
        }

        void LateUpdate()
        {
            if (!IsVisible || popup == null || head == null || MenuController == null) return;
            IWristInput input = Source;
            if (input == null || input.WristUnavailable || !AcceptsInput)
            {
                if (launcher.Visible) Dismiss();
                return;
            }
            bool wasVisible = launcher.Visible;
            var previous = launcher.Summoner;
            var left = input.ReadWrist(Role.Left);
            var right = input.ReadWrist(Role.Right);
            bool summoned = launcher.Tick(Time.unscaledTime, new Pose(head.position, head.rotation),
                left, right, false, input.OneController,
                input.TurnHand, input.WristClick, comfort != null ? comfort.UiScale : 1);
            if (selected && launcher.ButtonVisible && previous == launcher.Summoner &&
                input is IEquipPointers p && p.PointerHand == launcher.Opposite)
                summoned = launcher.SelectButton(p.PointerHand, new Pose(head.position, head.rotation),
                    left, right, comfort != null ? comfort.UiScale : 1);
            selected = false;
            if (!launcher.Visible)
            {
                if (wasVisible) Dismiss();
                return;
            }

            if (launcher.ButtonVisible)
            {
                if (previous != launcher.Summoner) pressedBy = null;
                transform.SetPositionAndRotation(launcher.Anchor.position, launcher.Anchor.rotation);
                transform.localScale = Vector3.one * (WorldSpaceUiPlacementController.BasePanelScale * launcher.Size);
                if (!wasVisible)
                {
                    launchButton.RemoveFromClassList("hb-closed");
                    RefreshInputCollider();
                }
                UpdateWorldPanelAccess(input, launcher.CanPoint(Role.Left, left), launcher.CanPoint(Role.Right, right));
                return;
            }
            if (summoned)
            {
                pressedBy = null;
                launchButton.AddToClassList("hb-closed");
                ResetPointerEntry();
                popup.RemoveFromClassList("hb-closed");
                InteractionLearning.Complete(Lesson.Wrist);
                input.SetWristPointer(launcher.InFront ? null :
                    launcher.Summoner == Role.Left ? Role.Right : Role.Left);
                if (launcher.InFront) input.SignalWrist(launcher.Summoner);
                PlayFeedback(BlockiverseAudioCue.WristOpen);
                Refresh();
                RefreshStatus(true);
                transform.SetPositionAndRotation(launcher.Anchor.position, launcher.Anchor.rotation);
                transform.localScale = Vector3.one * (WorldSpaceUiPlacementController.BasePanelScale * launcher.Size);
                RefreshInputCollider();
                Physics.SyncTransforms();
            }
            UpdateWorldPanelAccess(input, launcher.CanPoint(Role.Left, left), launcher.CanPoint(Role.Right, right));
            if (Time.unscaledTime >= refreshAt) RefreshStatus(false);
        }

        void RefreshWristLocale(UnityEngine.Localization.Locale _)
        {
            lastWeather = null;
            lastDaylight = null;
            if (IsVisible && head != null && launcher.Open && MenuController != null) RefreshStatus(true);
        }

        void RefreshStatus(bool first)
        {
            refreshAt = Time.unscaledTime + .25f;
            if (vitals == null) vitals = FindNetworkComponent<SurvivalVitalsRuntime>();
            if (world == null) world = FindWorldComponent<CreativeWorldManager>();
            bool creative = Creative;
            if (first || lastCreative != creative)
            {
                lastCreative = creative;
                lastMinute = -1;
                for (int i = 0; i < readings.Length; i++) readings[i] = -1;
                vitalsBand.style.display = creative ? DisplayStyle.None : DisplayStyle.Flex;
                flight.style.display = creative ? DisplayStyle.Flex : DisplayStyle.None;
                captions[0].text = UiText.Get(creative ? "ui.wrist.blocks" : "ui.wrist.pack");
                captions[1].text = UiText.Get(creative ? "ui.wrist.tools" : "ui.wrist.journal");
                captions[2].text = UiText.Get("ui.wrist.menu");
                marks[0].Symbol = creative ? JournalSymbol.Mark.Blocks : JournalSymbol.Mark.Pack;
                marks[1].Symbol = creative ? JournalSymbol.Mark.Tools : JournalSymbol.Mark.Journal;
                RefreshPin();
            }
            if (!creative && survivalSync != null && survivalSync.RecipePin.HasPin &&
                (pinRevision != survivalSync.StationRevision || Time.unscaledTime >= nextPinScan))
                UpdatePins(false);
            tiles[1].SetEnabled(creative ? MenuController.CanOpenTools : survivalSync != null && survivalSync.Journal != null);
            if (creative)
                flight.text = MenuController.Flying
                    ? UiText.Get("ui.wrist.air",
                        ("down", ControllerScheme.Face(Source?.TurnHand ?? Role.Right, ControllerScheme.Upper)))
                    : UiText.Get("ui.wrist.grounded");
            else if (vitals != null)
            {
                var health = vitals.HealthView;
                var needs = vitals.SurvivalVitalsView;
                Meter(0, health.CurrentHealth, health.MaxHealth);
                Meter(1, needs.Hunger, needs.Max);
                Meter(2, needs.Thirst, needs.Max);
                Meter(3, needs.Stamina, needs.Max);
            }
            WorldTimeClock time = world != null ? world.WorldTimeClock : null;
            if (time == null || world.World == null)
            {
                clock.text = phase.text = weather.text = temperature.text = string.Empty;
                lastTemperature = int.MinValue;
                lastDaylight = null;
                lastWeather = null;
                lastMinute = -1;
                return;
            }
            var position = CreativeInteractionController.ToBlockPosition(head.position);
            if (world.TryEvaluateEnvironment(position, out var local))
            {
                SetConditions(local);
                ShowTemperature(local.Temperature, !WorldTimeClock.IsDay(time.NormalizedTime),
                    WeatherExposure.Sample(world.World, position, head.position).IsOpen);
            }
            else
            {
                temperature.text = string.Empty;
                lastTemperature = int.MinValue;
                weather.text = string.Empty;
                lastWeather = null;
            }
            int biome = world.BiomeIndexAt(position.X, position.Z);
            long day = time.DayIndex + 1;
            int minutes = WorldTimeClock.ClockMinutes(time.NormalizedTime);
            var breath = creative || vitals == null ? null : vitals.SurvivalVitalsView;
            int air = breath != null && breath.AirTicks < breath.AirCapacity
                ? Mathf.CeilToInt(100f * breath.AirTicks / breath.AirCapacity) : -1;
            if (lastDay == day && lastMinute == minutes && lastBiome == biome && lastAirPercent == air) return;
            lastAirPercent = air;
            lastDay = day;
            lastMinute = minutes;
            lastBiome = biome;
            SetDayReading(day, time.NormalizedTime,
                creative ? null : SurvivalBiomeResolver.CanonicalIdForBiomeIndex(biome), air);
        }

        public void SetReading(long elapsed, float normalized, string location, EnvironmentState local = default)
        {
            SetConditions(local);
            ShowTemperature(local.Temperature, !WorldTimeClock.IsDay(normalized), true);
            SetDayReading(elapsed / WorldConstants.TicksPerDay + 1, normalized, location);
        }

        // WeatherService resolves rain or snow at this altitude and biome.
        // A frozen clock may still see a different weather state.
        void SetConditions(EnvironmentState local)
        {
            WeatherState state = local.Precipitation == PrecipitationKind.Snow ? local.Weather switch
            {
                WeatherState.LightRain => WeatherState.LightSnow,
                WeatherState.HeavyRain or WeatherState.Thunderstorm => WeatherState.HeavySnow,
                _ => local.Weather
            } : local.Weather;
            if (state == lastWeather) return;
            lastWeather = state;
            weather.text = UiText.WeatherName(state);
        }

        void SetDayReading(long day, float normalized, string location, int air = -1)
        {
            int minutes = WorldTimeClock.ClockMinutes(normalized);
            string stamp = $"{minutes / 60:00}:{minutes % 60:00}";
            clock.text = air < 0 && string.IsNullOrEmpty(location)
                ? UiText.Get("ui.journal.day", ("day", day), ("time", stamp))
                : UiText.Get("ui.journal.day_biome", ("day", day), ("time", stamp),
                    ("biome", air < 0 ? BlockiverseLocalization.DisplayNameForCanonicalId(location) :
                        UiText.Get("ui.wrist.breath", ("percent", air))));
            clock.EnableInClassList("hb-low", air >= 0 && air <= 25);
            bool daylight = WorldTimeClock.IsDay(normalized);
            if (lastDaylight == daylight) return;
            lastDaylight = daylight;
            phase.text = UiText.Get(daylight ? "ui.wrist.daytime" : "ui.wrist.night");
            sun.Symbol = daylight ? JournalSymbol.Mark.Sun : JournalSymbol.Mark.Moon;
        }

        void Meter(int index, int current, int maximum)
        {
            if ((index == 1 || index == 2) && vitals != null && !vitals.HungerAndThirstEnabled)
            {
                meters[index].style.display = DisplayStyle.None;
                readings[index] = -1;
                return;
            }
            if (readings[index] == current) return;
            readings[index] = current;
            float level = maximum > 0 ? Mathf.Clamp01((float)current / maximum) : 0;
            meters[index].style.display = index == 3 && current >= maximum ? DisplayStyle.None : DisplayStyle.Flex;
            bars[index].style.width = Length.Percent(100 * level);
            values[index].text = FormatVital(current, level <= .25f);
            values[index].EnableInClassList("hb-low", level <= .25f);
        }

        public static string FormatVital(int count, bool urgent) =>
            (urgent ? "!" : "") + UiText.Get("ui.journal.vital", ("count", count));

        Button showPins, backFromPins;
        ListView pinList;
        bool pinsOpen;
        readonly List<RecipePinRequirement> demand = new();
        readonly List<(ItemId Output, string Title, string Detail)> pinLines = new();
        readonly List<(CraftingStation Nearby, SmeltingStationModel Model, int Version)> pinContexts = new();
        int pinRevision;
        float nextPinScan;

        sealed class PinLine : VisualElement
        {
            readonly Label title = new(), detail = new();
            readonly Button unpin = new();
            readonly UiBoundAction<ItemId> action;
            ItemId output;

            internal PinLine(HotbarStripController owner)
            {
                AddToClassList("hb-pins-row");
                var copy = new VisualElement { pickingMode = PickingMode.Ignore };
                copy.AddToClassList("hb-pins-copy");
                title.AddToClassList("hs-semibold");
                detail.AddToClassList("hb-pins-detail");
                copy.Add(title);
                copy.Add(detail);
                Add(copy);
                unpin.AddToClassList("hs-button");
                unpin.AddToClassList("hb-pins-action");
                Add(unpin);
                action = new(unpin, () => owner.Unpin(output));
            }

            internal void Bind((ItemId Output, string Title, string Detail) line)
            {
                output = line.Output;
                action.Bind(output);
                title.text = line.Title;
                detail.text = line.Detail;
                unpin.name = "bv-unpin-" + output.Value;
                unpin.text = UiText.Get("ui.journal.unpin");
                unpin.style.display = output.IsNone ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        void Unpin(ItemId output)
        {
            if (launcher.Open && pinsOpen && survivalSync != null && survivalSync.RecipePin.Unpin(output))
                PlayFeedback(BlockiverseAudioCue.UiUnpin);
        }

        void OpenPins()
        {
            if (!launcher.Open || survivalSync == null || !survivalSync.RecipePin.HasPin) return;
            pinsOpen = true;
            popup.AddToClassList("hb-pins-open");
            RefreshPin();
            RefreshInputCollider();
        }

        void ClosePins()
        {
            if (!pinsOpen) return;
            pinsOpen = false;
            popup?.RemoveFromClassList("hb-pins-open");
            RefreshInputCollider();
        }

        void RefreshPin() => UpdatePins(true);

        void UpdatePins(bool force)
        {
            if (pin == null || !launcher.Open) return;
            if (Creative || inventory == null || survivalSync == null || !survivalSync.RecipePin.HasPin)
            {
                pin.text = string.Empty;
                popup.RemoveFromClassList("hb-has-pins");
                ClosePins();
                return;
            }
            var pins = survivalSync.RecipePin;
            var outputs = pins.Outputs;
            pinRevision = survivalSync.StationRevision;
            nextPinScan = Time.unscaledTime + CraftingScreenController.StationScanIntervalSeconds;
            if (pinContexts.Count != outputs.Count)
            {
                pinContexts.Clear();
                for (int i = 0; i < outputs.Count; i++) pinContexts.Add(default);
                force = true;
            }

            CraftingStationSet? nearby = null;
            if (world != null && world.World != null && survivalSync.RecipeOrigin is { } origin)
                nearby = StationProximity.ScanNearby(world.World, origin);
            for (int i = 0; i < outputs.Count; i++)
            {
                var context = survivalSync.RecipeContext(CraftingRecipeBook.Default.GetByOutput(outputs[i]), nearby);
                force |= pinContexts[i] != context;
                pinContexts[i] = context;
            }
            if (!force) return;

            popup.AddToClassList("hb-has-pins");
            showPins.text = UiText.Get("ui.pins.count", ("count", outputs.Count));
            backFromPins.text = UiText.Get("ui.pins.back");
            pins.GetRequirements(inventory, demand, pinContexts);
            string summary = string.Empty;
            pinLines.Clear();
            foreach (var entry in demand)
            {
                if (entry.IsSatisfied) continue;
                string line = $"{entry.Needed - entry.Have} {itemRegistry.Get(entry.ItemId).Name}";
                if (pinsOpen) pinLines.Add((ItemId.None, line, string.Empty));
                if (summary.Length < 20) summary += (summary.Length == 0 ? "" : ", ") + line;
            }
            if (pinLines.Count > 0) pinLines.Insert(0, (ItemId.None, UiText.Get("ui.pins.total"), string.Empty));
            string first = string.Empty;
            for (int i = 0; i < (pinsOpen ? outputs.Count : 1); i++)
            {
                var recipe = CraftingRecipeBook.Default.GetByOutput(outputs[i]);
                var context = pinContexts[i];
                var detail = PinSummary(inventory, recipe, itemRegistry, context.Nearby, context.Model);
                if (i == 0) first = detail;
                if (pinsOpen) pinLines.Add((outputs[i], itemRegistry.Get(outputs[i]).Name, detail));
            }
            pin.text = outputs.Count > 1 && summary.Length != 0 ? UiText.Get("ui.wrist.needs", ("items", summary)) : first;
            if (pinsOpen) pinList.RefreshItems();
        }

        public static string PinSummary(Inventory inventory, CraftingRecipe recipe, ItemRegistry itemRegistry,
            CraftingStation nearby = CraftingStation.None, SmeltingStationModel model = null) =>
            PinSummary(new RecipeReadiness(recipe, inventory, nearby, model), itemRegistry);

        internal static string PinSummary(RecipeReadiness ready, ItemRegistry itemRegistry,
            bool includeIngredients = false)
        {
            var recipe = ready.Recipe;
            if (ready.OutputReady) return UiText.Get("ui.journal.output_ready");
            if (ready.Processing) return UiText.Get("ui.common.active");
            if (ready.StationBusy) return UiText.Get("ui.craft.processing");
            if (ready.OutputBlocked) return UiText.Get("ui.craft.output");
            int count = 0;
            string needed = "";
            foreach (var entry in recipe.AggregatedIngredients)
            {
                int missing = ready.Missing(entry);
                if (missing <= 0) continue;
                if (includeIngredients || count < 2)
                    needed += (count == 0 ? "" : ", ") + missing + " × " + itemRegistry.Get(entry.ItemId).Name;
                count++;
            }
            if (!includeIngredients && count > 2) needed += $" +{count - 2}";
            if (count > 0) return UiText.Get(includeIngredients ? "ui.craft.short" : "ui.wrist.needs", ("items", needed));
            if (!ready.StationAvailable)
                return includeIngredients ? UiText.Get("ui.craft.station") :
                    BlockiverseLocalization.DisplayName(recipe.RequiredStation);
            if (recipe.TimeTicks > 0)
            {
                if (ready.MissingFuel > 0) return UiText.Get("ui.craft.fuel",
                    ("count", ready.MissingFuel), ("name", itemRegistry.Get(ready.Fuel).Name));
                return UiText.Get(ready.CanStart ? "ui.craft.start" : "ui.craft.load");
            }
            if (!includeIngredients) return UiText.Get("ui.wrist.ready");
            string supplies = "";
            foreach (var entry in recipe.AggregatedIngredients)
                supplies += (supplies.Length == 0 ? "" : ", ") + entry.Count + " × " + itemRegistry.Get(entry.ItemId).Name;
            return supplies;
        }

        void FirstTile()
        {
            if (!launcher.Open || !AcceptsInput || MenuController == null) return;
            Dismiss();
            if (Creative) MenuController.OpenCatalogScreen();
            else
            {
                InteractionLearning.Complete(Lesson.Pack);
                MenuController.OpenInventoryScreen();
            }
        }

        void SecondTile()
        {
            if (!launcher.Open || !AcceptsInput || MenuController == null || !tiles[1].enabledSelf) return;
            Dismiss();
            if (Creative) MenuController.DispatchAction(MenuActions.PauseCreativeTools);
            else MenuController.OpenFieldJournal();
        }

        void MenuTile()
        {
            if (!launcher.Open || !AcceptsInput || MenuController == null) return;
            Dismiss();
            MenuController.OnMenuPressed();
        }

        string RecentId(int index) => blocks != null && index < blocks.Recent.Count
            ? BlockRegistry.Default.Get(blocks.Recent[index]).CanonicalId : null;

        void RefreshBlocks()
        {
            if (blocks == null) return;
            int count = blocks.Recent.Count;
            for (int i = 0; i < SlotCount; i++)
            {
                slots[i].SetEnabled(i < count);
                slots[i].EnableInClassList(OccupiedClass, i < count);
                slotCounts[i].AddToClassList(CountHiddenClass);
                string id = RecentId(i);
                slotActions[i]?.Bind((id, default));
                var art = id != null && iconLibrary != null ? iconLibrary.ResolveArtwork(id) : default;
                JournalItemArt.Apply(slotIcons[i], art);
                lastValid[i] = false;
            }
            RefreshSelection();
        }
    }
}
