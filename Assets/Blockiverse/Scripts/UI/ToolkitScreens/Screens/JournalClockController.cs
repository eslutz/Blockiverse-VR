using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.GameplayHudScreen, "Assets/Blockiverse/UI/Documents/JournalClock.uxml",
        368, 80, UiToolkitPlacementProfile.Hud, Panel = Core.HudPanel.Clock,
        HudLocalX = -0.378f, HudLocalY = 0.374f, HudPitchDegrees = -19f, HudYawDegrees = -19f, NonInteractive = true)]
    public sealed class JournalClockController : UiToolkitScreenController
    {
        public override string ScreenId => MenuActions.GameplayHudScreen;

        CreativeWorldManager world;
        Transform head;
        VisualElement strip;
        JournalSymbol sun;
        Label readout;
        float nextRefresh;
        long lastDay = -1;
        int lastMinute;
        string lastBiome;
        bool lastDaylight;

        protected override bool OnAttach(VisualElement root)
        {
            bool found = true;
            strip = Require<VisualElement>(root, "bv-clock", ref found);
            readout = Require<Label>(root, "bv-day-time", ref found);
            sun = Require<JournalSymbol>(root, "bv-day-symbol", ref found);
            if (found && IsVisible)
                OnShown();
            else if (found)
                Refresh();
            return found;
        }

        protected override void OnShown()
        {
            world = FindWorldComponent<CreativeWorldManager>();
            Camera viewer = BlockiverseWorldPresentation.ResolveLocalViewer(world);
            head = viewer != null ? viewer.transform : null;
            lastDay = -1;
            Refresh();
        }

        protected override void OnRegisterCallbacks()
        {
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        }

        void OnLocaleChanged(Locale _)
        {
            lastDay = -1;
            if (IsVisible)
                Refresh();
        }

        protected override void OnDetach()
        {
            strip = null;
            sun = null;
            readout = null;
            lastDay = -1;
        }

        void Update()
        {
            if (IsVisible && Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.25f;
                Refresh();
            }
        }

        void Refresh()
        {
            if (strip == null)
                return;
            WorldTimeClock clock = world != null ? world.WorldTimeClock : null;
            if (clock == null || world.World == null)
            {
                strip.style.display = DisplayStyle.None;
                lastDay = -1;
                return;
            }

            string biome = null;
            if (head != null)
            {
                BlockPosition position = CreativeInteractionController.ToBlockPosition(head.position);
                biome = SurvivalBiomeResolver.CanonicalIdForBiomeIndex(world.BiomeIndexAt(position.X, position.Z));
            }
            SetReading(clock.TotalElapsedTicks, clock.NormalizedTime, biome);
        }

        public void SetReading(long elapsedTicks, float normalizedTime, string biome)
        {
            if (readout == null || sun == null)
                return;
            long day = elapsedTicks / WorldConstants.TicksPerDay + 1;
            int minutes = WorldTimeClock.ClockMinutes(normalizedTime);
            bool daylight = WorldTimeClock.IsDay(normalizedTime);
            if (day == lastDay && minutes == lastMinute && biome == lastBiome && daylight == lastDaylight)
                return;

            lastDay = day;
            lastMinute = minutes;
            lastBiome = biome;
            lastDaylight = daylight;
            string time = $"{minutes / 60:00}:{minutes % 60:00}";
            readout.text = string.IsNullOrEmpty(biome)
                ? UiText.Get("ui.journal.day", ("day", day), ("time", time))
                : UiText.Get("ui.journal.day_biome", ("day", day), ("time", time),
                    ("biome", BlockiverseLocalization.DisplayNameForCanonicalId(biome)));
            sun.Symbol = daylight ? JournalSymbol.Mark.Sun : JournalSymbol.Mark.Moon;
            strip.style.display = DisplayStyle.Flex;
        }
    }
}
