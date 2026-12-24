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
    // The status band and the thirteen targets share one world-space document.
    public sealed partial class HotbarStripController
    {
        readonly WristLauncher launcher = new();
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
            vitalsBand = Require<VisualElement>(root, "bv-vitals", ref found);
            flight = Require<Label>(root, "bv-flight", ref found);
            clock = Require<Label>(root, "bv-day-time", ref found);
            sun = Require<JournalSymbol>(root, "bv-day-symbol", ref found);
            pin = Require<Label>(root, "bv-pin", ref found);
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
            Source?.SetWristPointer(null);
            launcher.Close();
            popup?.AddToClassList("hb-closed");
            RefreshInputCollider();
        }

        void LateUpdate()
        {
            if (!IsVisible || popup == null || head == null || MenuController == null) return;
            IWristInput input = Source;
            if (input == null || input.WristUnavailable || !AcceptsInput)
            {
                if (launcher.Open) Dismiss();
                return;
            }
            bool wasOpen = launcher.Open;
            var left = input.ReadWrist(Role.Left);
            var right = input.ReadWrist(Role.Right);
            bool summoned = launcher.Tick(Time.unscaledTime, new Pose(head.position, head.rotation),
                left, right, false, input.OneController,
                input.TurnHand, input.WristClick, comfort != null ? comfort.UiScale : 1);
            if (!launcher.Open)
            {
                if (wasOpen) Dismiss();
                return;
            }

            if (summoned)
            {
                ResetPointerEntry();
                popup.RemoveFromClassList("hb-closed");
                InteractionLearning.Complete(Lesson.Wrist);
                input.SetWristPointer(launcher.InFront ? null :
                    launcher.Summoner == Role.Left ? Role.Right : Role.Left);
                input.SignalWrist(launcher.Summoner);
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
                (pinRevision != survivalSync.StationRevision || Time.unscaledTime >= nextPinScan) &&
                CraftingRecipeBook.Default.TryGetByOutput(survivalSync.RecipePin.PinnedOutputId, out var pinned))
            {
                var context = survivalSync.RecipeContext(pinned);
                if (context != pinContext) WritePin(pinned, context);
                pinRevision = survivalSync.StationRevision;
                nextPinScan = Time.unscaledTime + CraftingScreenController.StationScanIntervalSeconds;
            }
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
            if (time == null || world.World == null) { clock.text = string.Empty; return; }
            var position = CreativeInteractionController.ToBlockPosition(head.position);
            int biome = world.BiomeIndexAt(position.X, position.Z);
            long day = time.TotalElapsedTicks / WorldConstants.TicksPerDay + 1;
            int minutes = WorldTimeClock.ClockMinutes(time.NormalizedTime);
            if (lastDay == day && lastMinute == minutes && lastBiome == biome) return;
            lastDay = day;
            lastMinute = minutes;
            lastBiome = biome;
            SetReading(time.TotalElapsedTicks, time.NormalizedTime,
                creative ? null : SurvivalBiomeResolver.CanonicalIdForBiomeIndex(biome));
        }

        public void SetReading(long elapsed, float normalized, string location)
        {
            long day = elapsed / WorldConstants.TicksPerDay + 1;
            int minutes = WorldTimeClock.ClockMinutes(normalized);
            string stamp = $"{minutes / 60:00}:{minutes % 60:00}";
            clock.text = string.IsNullOrEmpty(location)
                ? UiText.Get("ui.journal.day", ("day", day), ("time", stamp))
                : UiText.Get("ui.journal.day_biome", ("day", day), ("time", stamp),
                    ("biome", BlockiverseLocalization.DisplayNameForCanonicalId(location)));
            sun.Symbol = WorldTimeClock.IsDay(normalized) ? JournalSymbol.Mark.Sun : JournalSymbol.Mark.Moon;
        }

        void Meter(int index, int current, int maximum)
        {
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

        (CraftingStation Nearby, SmeltingStationModel Model, int Version) pinContext;
        int pinRevision;
        float nextPinScan;

        void RefreshPin()
        {
            if (pin == null || !launcher.Open) return;
            pin.text = string.Empty;
            if (Creative || inventory == null || survivalSync == null || !survivalSync.RecipePin.HasPin ||
                !CraftingRecipeBook.Default.TryGetByOutput(survivalSync.RecipePin.PinnedOutputId, out var recipe)) return;
            WritePin(recipe, survivalSync.RecipeContext(recipe));
            pinRevision = survivalSync.StationRevision;
            nextPinScan = Time.unscaledTime + CraftingScreenController.StationScanIntervalSeconds;
        }

        void WritePin(CraftingRecipe recipe, (CraftingStation Nearby, SmeltingStationModel Model, int Version) context)
        {
            pinContext = context;
            pin.text = PinSummary(inventory, recipe, itemRegistry, pinContext.Nearby, pinContext.Model);
        }

        public static string PinSummary(Inventory inventory, CraftingRecipe recipe, ItemRegistry itemRegistry,
            CraftingStation nearby = CraftingStation.None, SmeltingStationModel model = null) =>
            PinSummary(new RecipeReadiness(recipe, inventory, nearby, model), itemRegistry);

        internal static string PinSummary(RecipeReadiness ready, ItemRegistry itemRegistry)
        {
            var recipe = ready.Recipe;
            if (ready.OutputReady) return UiText.Get("ui.journal.output_ready");
            if (ready.Processing) return UiText.Get("ui.common.active");
            if (ready.OutputBlocked) return BlockiverseLocalization.DisplayName(CraftingFailureReason.OutputBlocked);
            int count = 0;
            string needed = "";
            foreach (var entry in recipe.AggregatedIngredients)
            {
                int missing = ready.Missing(entry);
                if (missing <= 0) continue;
                if (count < 2) needed += (count == 0 ? "" : ", ") + missing + " " + itemRegistry.Get(entry.ItemId).Name;
                count++;
            }
            if (count > 2) needed += $" +{count - 2}";
            if (count > 0) return UiText.Get("ui.wrist.needs", ("items", needed));
            string place = BlockiverseLocalization.DisplayName(recipe.RequiredStation);
            if (recipe.TimeTicks > 0)
                return $"{place} · {ready.FuelUnits} × {itemRegistry.Get(ready.Fuel).Name}";
            return ready.Instant.Succeeded ? UiText.Get("ui.wrist.ready") : place;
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
