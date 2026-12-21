using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // One callback lifetime and one source for all availability-filtered menu lists.
    // Cache pushes made before a UIDocument exists or while its tree is rebuilding.
    public abstract class ActionListScreenController : UiToolkitScreenController, IUiToolkitActionMenuScreen
    {
        Label titleLabel;
        ScrollView actionsView;
        Label statusLabel;
        Label summary;
        VisualElement cover;
        string pendingTitle;
        readonly List<MenuAction> actions = new();
        string status;
        readonly List<(Button button, EventCallback<ClickEvent> callback)> buttons = new();

        protected virtual ItemId CoverItem => ItemId.None;

        public void SetActionMenu(string title, IReadOnlyList<MenuAction> entries)
        {
            if (entries == null)
                throw new ArgumentNullException(nameof(entries));

            pendingTitle = title ?? string.Empty;
            actions.Clear();
            for (int i = 0; i < entries.Count; i++)
                actions.Add(entries[i]);
            if (titleLabel != null)
                titleLabel.text = pendingTitle;
            RenderActions();
            if (IsVisible)
                RefreshCover();
        }

        public void SetStatus(string message)
        {
            status = message ?? string.Empty;
            RefreshStatus();
        }

        protected virtual string IdleStatus => string.Empty;

        protected void RefreshStatus()
        {
            if (statusLabel == null)
                return;
            // Loading, saving and actionable errors take priority over any
            // background service notice. Never replace their cached text.
            string visible = string.IsNullOrWhiteSpace(status) ? IdleStatus : status;
            statusLabel.text = visible;
            statusLabel.EnableInClassList("hs-status--empty", string.IsNullOrWhiteSpace(visible));
        }

        public void PressAction(string actionId)
        {
            if (string.IsNullOrEmpty(actionId))
                return;
            // The destination plays the opening cue, including when entered through a shortcut.
            if (actionId != MenuActions.MenuPack)
            {
                PlayUiFeedback(actionId switch
                {
                    MenuActions.TitleContinue or MenuActions.DeathRespawnBedroll
                        or MenuActions.DeathRespawnWorldSpawn => BlockiverseAudioCue.UiConfirm,
                    MenuActions.SettingsToggleDebugOverlay => BlockiverseAudioCue.UiSetting,
                    MenuActions.PauseResume or MenuActions.SettingsClose => BlockiverseAudioCue.UiCancel,
                    _ => BlockiverseAudioCue.UiSelect
                });
            }
            DispatchAction(actionId);
        }

        protected override bool OnAttach(VisualElement root)
        {
            bool found = true;
            titleLabel = Require<Label>(root, "bv-title", ref found);
            actionsView = Require<ScrollView>(root, "bv-actions", ref found);
            if (!CoverItem.IsNone)
            {
                statusLabel = Require<Label>(root, "bv-status", ref found);
                cover = Require<VisualElement>(root, "bv-cover-art", ref found);
                summary = Require<Label>(root, "bv-summary", ref found);
                SetStatus(status);
            }
            if (titleLabel != null && pendingTitle != null)
                titleLabel.text = pendingTitle;
            if (IsVisible)
                RefreshCover();
            return found;
        }

        protected override void OnShown() => RefreshCover();

        void RefreshCover()
        {
            if (cover == null || summary == null)
                return;
            var icons = FindRigComponent<BlockiverseItemIconLibrary>();
            Sprite art = null;
            bool hasIcon = icons != null && icons.TryGetIcon(CoverItem, out art) && art != null;
            cover.style.display = hasIcon ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasIcon)
                cover.style.backgroundImage = new StyleBackground(art);

            string worldName = null;
            string mode = null;
            long day = 0;
            if (ScreenId == MenuActions.TitleScreen)
            {
                if (MenuController != null && MenuController.LatestSave is WorldSaveSummary save)
                {
                    worldName = save.Name;
                    mode = save.GameMode;
                    day = save.DayCount;
                }
            }
            else
            {
                var manager = FindWorldComponent<CreativeWorldManager>();
                var sync = FindNetworkComponent<MultiplayerSurvivalSync>();
                if (manager != null && manager.WorldTimeClock != null && sync != null)
                {
                    var session = FindRigComponent<BlockiverseWorldSessionController>();
                    if (session != null)
                        worldName = session.CurrentWorldName;
                    mode = sync.CurrentMode == PlayerModeState.Creative ? "creative" : "survival";
                    day = manager.WorldTimeClock.TotalElapsedTicks / SimulationTime.TicksPerDay + 1;
                }
            }

            if (ScreenId == MenuActions.PauseScreen && day > 0)
            {
                var manager = FindWorldComponent<CreativeWorldManager>();
                int minutes = WorldTimeClock.ClockMinutes(manager.WorldTimeClock.NormalizedTime);
                string stamp = $"{minutes / 60:00}:{minutes % 60:00}";
                summary.text = UiText.Get("ui.menu.time", ("day", day), ("time", stamp));
                var vitals = FindNetworkComponent<SurvivalVitalsRuntime>();
                if (vitals != null && mode == "survival")
                    summary.text += "\n" + UiText.Get("ui.menu.vitals",
                        ("health", Mathf.CeilToInt(vitals.HealthView.CurrentHealth)),
                        ("food", Mathf.CeilToInt(vitals.SurvivalVitalsView.Hunger)),
                        ("water", Mathf.CeilToInt(vitals.SurvivalVitalsView.Thirst)));
                summary.style.display = DisplayStyle.Flex;
                return;
            }
            summary.style.display = day > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (day <= 0)
                return;
            string modeName = BlockiverseLocalization.DisplayNameForCanonicalId(mode);
            summary.text = string.IsNullOrEmpty(worldName)
                ? UiText.Get("ui.journal.mode_day", ("mode", modeName), ("day", day))
                : UiText.Get("ui.journal.world", ("name", worldName), ("mode", modeName), ("day", day));
        }

        protected override void OnRegisterCallbacks() => RenderActions();

        protected override void OnUnregisterCallbacks() => UnregisterButtons();

        protected override void OnDetach()
        {
            titleLabel = statusLabel = summary = null;
            cover = null;
            actionsView = null;
        }

        void UnregisterButtons()
        {
            foreach ((Button button, EventCallback<ClickEvent> callback) in buttons)
                button.UnregisterCallback(callback);
            buttons.Clear();
        }

        void RenderActions()
        {
            if (actionsView == null || pendingTitle == null)
                return;

            UnregisterButtons();
            actionsView.Clear();
            for (int i = 0; i < actions.Count; i++)
            {
                MenuAction action = actions[i];
                var button = new Button { name = $"bv-action-{i}", text = action.Label };
                button.AddToClassList("hs-button");
                if (i == 0 && !CoverItem.IsNone)
                    button.AddToClassList("hs-button--primary");
                string actionId = action.ActionId;
                EventCallback<ClickEvent> callback = _ => PressAction(actionId);
                button.RegisterCallback(callback);
                buttons.Add((button, callback));
                actionsView.Add(button);
            }
        }
    }
}
