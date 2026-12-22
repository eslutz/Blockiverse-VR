using System;
using System.Collections.Generic;
using System.Text;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Tools close before a world action. Each trigger resolves from the pressing controller's
    // current target. Offline regions and host environment controls have separate authority.
    [UiToolkitScreen(MenuActions.CreativeToolsScreen, "Assets/Blockiverse/UI/Documents/CreativeToolsScreen.uxml",
        1140, 930, UiToolkitPlacementProfile.Menu)]
    public sealed class CreativeToolsScreenController : UiToolkitScreenController, IUiToolkitCreativeToolsScreen
    {
        const float DefaultCycleTimeScale = 1.0f;

        static class Keys
        {
            public const string Fill = "ui.generated.creative_tools.fill";
            public const string Replace = "ui.generated.creative_tools.replace";
            public const string Copy = "ui.generated.creative_tools.copy";
            public const string Paste = "ui.generated.creative_tools.paste";
            public const string Undo = "ui.generated.creative_tools.undo";
            public const string Redo = "ui.generated.creative_tools.redo";
            public const string CyclePaused = "ui.generated.creative_tools.cycle_paused";
            public const string CycleResumed = "ui.generated.creative_tools.cycle_resumed";
            public const string CommonDelete = "ui.generated.common.delete";
            public const string ConfirmAccept = "ui.action.confirm.accept";
            public const string ConfirmCancel = "ui.action.confirm.cancel";

            // Pending centrally (reported by this screen's migration task); UiText falls back to
            // the raw key until the entries land, and the section headings render from these.
            public const string RegionOperationsHeading = "ui.generated.creative_tools.region_operations";
            public const string EnvironmentHeading = "ui.generated.creative_tools.environment";

            public const string Weather = "ui.status.creative.weather";
            public const string Corners = "ui.status.creative.corners";
            public const string MissingCatalogBlock = "ui.status.creative.missing_catalog_block";
            public const string WeatherHostOnly = "ui.status.creative.weather_host_only";
            public const string TimeHostOnly = "ui.status.creative.time_host_only";
            public const string SetCornersFirst = "ui.status.creative.set_corners_first";
            public const string NoWorld = "ui.status.creative.no_world";
            public const string CreativeOnly = "ui.status.creative.creative_only";
            public const string LanUnavailable = "ui.status.creative.lan_unavailable";
            public const string OperationDone = "ui.status.creative.operation_done";
            public const string VolumeLimit = "ui.status.creative.volume_limit";
            public const string OutOfBounds = "ui.status.creative.out_of_bounds";
            public const string NoClipboard = "ui.status.creative.no_clipboard";
            public const string NothingToUndo = "ui.status.creative.nothing_to_undo";
            public const string NothingToRedo = "ui.status.creative.nothing_to_redo";
            public const string NothingToReplace = "ui.status.creative.nothing_to_replace";
            public const string OperationFailed = "ui.status.creative.operation_failed";

            public const string WeatherValueKeyPrefix = "ui.value.weather_state.";
            // Suffix for a rain state that is falling as snow where the player is standing.
            public const string WeatherFallingAsSnow = "ui.value.weather_state.falling_as_snow";
        }

        readonly WorldEditService previewEdits = new();
        WorldEditService editService => interactionController != null ? interactionController.Edits : previewEdits;
        readonly List<(Button button, EventCallback<ClickEvent> callback)> registeredClicks = new();

        CreativeInteractionController interactionController;
        CreativeWorldManager worldManager;
        CreativeHotbar hotbar;

        BlockPosition? cornerA;
        BlockPosition? cornerB;
        VoxelWorld trackedWorld;
        Func<bool> networkSessionActiveProvider, networkHostProvider;
        bool wasFlying, couldFly, wasOnline, wasGuest;
        bool? pendingUndo;
        // Survives tree rebuilds so a re-attach can re-render the last status; null means no
        // status was ever written and the attach seeds the uGUI panel's authored initial line.
        string statusMessage;

        Label cornersLabel;
        Label statusLabel;
        Label weatherLabel;
        Label regionHeadingLabel;
        Label environmentHeadingLabel;
        Button selectButton, flyButton;
        Label regionAccess, environmentAccess;
        Button pickButton;
        Button fillButton;
        Button replaceButton;
        Button deleteButton;
        Button copyButton;
        Button pasteButton;
        Button undoButton;
        Button redoButton;
        Button spawnTreeButton;
        Button spawnRuinButton;
        Button toggleCycleButton;
        Button cycleWeatherButton;
        Button closeButton;
        Slider timeOfDaySlider;
        Slider daySpeedSlider;

        EventCallback<ChangeEvent<float>> timeOfDayChangedCallback;
        EventCallback<ChangeEvent<float>> daySpeedChangedCallback;

        public override string ScreenId => MenuActions.CreativeToolsScreen;

        public int WorldEditUndoCount => editService.UndoCount;
        public bool HasWorldEditClipboard => editService.HasClipboard;

        public void ConfigureNetworkSessionActiveProvider(Func<bool> provider, Func<bool> host = null)
        {
            networkSessionActiveProvider = provider;
            networkHostProvider = host;
            RefreshAccess();
        }
        // Test seam mirroring the uGUI panel's Configure: injects the scene collaborators the
        // production panel resolves from the generated Boot scene.
        public void ConfigureCreativeTools(
            CreativeInteractionController controller,
            CreativeWorldManager manager,
            CreativeHotbar creativeHotbar)
        {
            interactionController = controller;
            worldManager = manager;
            hotbar = creativeHotbar;
            ResetWorldEditStateIfWorldChanged();
        }

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            cornersLabel = Require<Label>(root, "bv-corners", ref allFound);
            statusLabel = Require<Label>(root, "bv-status", ref allFound);
            weatherLabel = Require<Label>(root, "bv-weather", ref allFound);
            regionHeadingLabel = Require<Label>(root, "bv-region-heading", ref allFound);
            environmentHeadingLabel = Require<Label>(root, "bv-environment-heading", ref allFound);
            selectButton = Require<Button>(root, "bv-select-region", ref allFound);
            flyButton = Require<Button>(root, "bv-fly", ref allFound);
            regionAccess = Require<Label>(root, "bv-region-access", ref allFound);
            environmentAccess = Require<Label>(root, "bv-environment-access", ref allFound);
            pickButton = Require<Button>(root, "bv-pick", ref allFound);
            fillButton = Require<Button>(root, "bv-fill", ref allFound);
            replaceButton = Require<Button>(root, "bv-replace", ref allFound);
            deleteButton = Require<Button>(root, "bv-delete", ref allFound);
            copyButton = Require<Button>(root, "bv-copy", ref allFound);
            pasteButton = Require<Button>(root, "bv-paste", ref allFound);
            undoButton = Require<Button>(root, "bv-undo", ref allFound);
            redoButton = Require<Button>(root, "bv-redo", ref allFound);
            spawnTreeButton = Require<Button>(root, "bv-spawn-tree", ref allFound);
            spawnRuinButton = Require<Button>(root, "bv-spawn-ruin", ref allFound);
            toggleCycleButton = Require<Button>(root, "bv-toggle-cycle", ref allFound);
            cycleWeatherButton = Require<Button>(root, "bv-cycle-weather", ref allFound);
            closeButton = Require<Button>(root, "bv-close", ref allFound);
            timeOfDaySlider = Require<Slider>(root, "bv-time-of-day", ref allFound);
            daySpeedSlider = Require<Slider>(root, "bv-day-speed", ref allFound);

            RenderHeadings();
            ResolveReferences();
            ResetWorldEditStateIfWorldChanged();

            if (statusLabel != null)
                statusLabel.text = statusMessage ?? UiText.Get("ui.tools.change");
            RefreshCornersLabel();
            RefreshEnvironmentControls();

            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            EnableSliderFeedback();
            RegisterClick(selectButton, SelectRegion);
            RegisterClick(flyButton, ToggleFlight, BlockiverseAudioCue.UiSetting);
            // The hotbar plays UiSlot when a pick succeeds.
            RegisterClick(pickButton, PickBlock, cue: null);
            RegisterClick(fillButton, FillRegion);
            RegisterClick(replaceButton, ReplaceRegion);
            RegisterClick(deleteButton, DeleteRegion);
            RegisterClick(copyButton, CopyRegion);
            RegisterClick(pasteButton, PasteRegion);
            RegisterClick(undoButton, UndoEdit);
            RegisterClick(redoButton, RedoEdit);
            RegisterClick(spawnTreeButton, SpawnTree);
            RegisterClick(spawnRuinButton, SpawnRuin);
            RegisterClick(toggleCycleButton, ToggleDayNightCycle, BlockiverseAudioCue.UiSetting);
            RegisterClick(cycleWeatherButton, CycleWeather, BlockiverseAudioCue.UiSetting);
            RegisterClick(closeButton, SubmitClose, BlockiverseAudioCue.UiCancel);

            timeOfDayChangedCallback = evt => ApplyTimeOfDay(evt.newValue);
            daySpeedChangedCallback = evt => ApplyTimeScale(evt.newValue);
            timeOfDaySlider?.RegisterValueChangedCallback(timeOfDayChangedCallback);
            daySpeedSlider?.RegisterValueChangedCallback(daySpeedChangedCallback);

            // The corners/weather/heading lines are cached dynamic text (matrix §4: locale
            // change); the status keeps its last message — formatted statuses cannot be
            // re-derived, exactly like the uGUI panel's TMP label.
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            foreach ((Button button, EventCallback<ClickEvent> callback) in registeredClicks)
                button.UnregisterCallback(callback);
            registeredClicks.Clear();

            if (timeOfDayChangedCallback != null)
                timeOfDaySlider?.UnregisterValueChangedCallback(timeOfDayChangedCallback);
            if (daySpeedChangedCallback != null)
                daySpeedSlider?.UnregisterValueChangedCallback(daySpeedChangedCallback);
            timeOfDayChangedCallback = null;
            daySpeedChangedCallback = null;

            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            cornersLabel = null;
            statusLabel = null;
            weatherLabel = null;
            regionHeadingLabel = null;
            environmentHeadingLabel = null;
            selectButton = flyButton = null;
            regionAccess = environmentAccess = null;
            pickButton = null;
            fillButton = null;
            replaceButton = null;
            deleteButton = null;
            copyButton = null;
            pasteButton = null;
            undoButton = null;
            redoButton = null;
            spawnTreeButton = null;
            spawnRuinButton = null;
            toggleCycleButton = null;
            cycleWeatherButton = null;
            closeButton = null;
            timeOfDaySlider = null;
            daySpeedSlider = null;
        }

        protected override void OnShown()
        {
            ResolveReferences();
            ResetWorldEditStateIfWorldChanged();
            RefreshEnvironmentControls();
            RefreshCornersLabel();
            if (interactionController != null) interactionController.ShowRegion(cornerA, cornerB);
        }

        protected override void OnHidden()
        {
            if (interactionController != null) interactionController.ShowRegion(null, null);
        }

        void Update()
        {
            if (!IsVisible) return;
            ResetWorldEditStateIfWorldChanged();
            if (wasFlying != Flying || couldFly != CanFly ||
                wasOnline != NetworkSessionActive() || wasGuest != Guest) RefreshAccess();
            if (pendingUndo is bool undo && !editService.History.Waiting)
            {
                pendingUndo = null;
                ReportEdit(UiText.Get(undo ? Keys.Undo : Keys.Redo),
                    editService.History.LastReplayAccepted ? WorldEditResult.Success : WorldEditResult.Conflict);
            }
        }

        bool Flying => MenuController != null && MenuController.Flying;
        bool CanFly => MenuController != null && MenuController.Controls is { CanStartFlight: true };
        bool Guest => NetworkSessionActive() && !(networkHostProvider?.Invoke() ??
            (MenuController != null && MenuController.BoundNetwork != null
                ? MenuController.BoundNetwork.CurrentMode == NetworkSessionMode.Host
                : NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer));

        PlayerCapabilities Access => worldManager == null ? default :
            new PlayerCapabilities(worldManager.GameMode, worldManager.SurvivalSession != null
                ? worldManager.SurvivalSession.CurrentMode : PlayerModeState.Creative, NetworkSessionActive(), Guest);

        void ToggleFlight()
        {
            if (CanFly || Flying) MenuController.Controls.SetFlight(!Flying);
            RefreshAccess();
        }

        void RefreshAccess()
        {
            wasOnline = NetworkSessionActive();
            wasGuest = Guest;
            wasFlying = Flying;
            couldFly = CanFly;
            if (flyButton != null)
            {
                flyButton.text = UiText.Get(wasFlying ? "ui.tools.land" : "ui.tools.fly");
                flyButton.SetEnabled(wasFlying || couldFly);
                flyButton.EnableInClassList("hs-button--selected", wasFlying);
            }
            if (selectButton != null) selectButton.text = UiText.Get("ui.tools.select");
            if (regionAccess != null) regionAccess.text = wasOnline ? UiText.Get("ui.tools.offline") : string.Empty;
            if (environmentAccess != null) environmentAccess.text = wasGuest ? UiText.Get("ui.tools.host") : string.Empty;
            PlayerCapabilities access = Access;
            selectButton?.SetEnabled(access.CanEditRegions);
            bool selected = access.CanEditRegions && cornerA.HasValue && cornerB.HasValue;
            fillButton?.SetEnabled(selected);
            replaceButton?.SetEnabled(selected);
            deleteButton?.SetEnabled(selected);
            copyButton?.SetEnabled(selected);
            pasteButton?.SetEnabled(access.CanEditRegions && editService.HasClipboard);
            spawnTreeButton?.SetEnabled(access.CanEditRegions);
            spawnRuinButton?.SetEnabled(access.CanEditRegions);
            timeOfDaySlider?.SetEnabled(access.CanControlEnvironment);
            daySpeedSlider?.SetEnabled(access.CanControlEnvironment);
            toggleCycleButton?.SetEnabled(access.CanControlEnvironment);
            cycleWeatherButton?.SetEnabled(access.CanControlEnvironment);
            undoButton?.SetEnabled(access.CanReplayLocalEdits && !editService.History.Waiting && editService.UndoCount > 0);
            redoButton?.SetEnabled(access.CanReplayLocalEdits && !editService.History.Waiting && editService.RedoCount > 0);
        }

        // Cue rides the click, never the handler: the handlers are the seams tests drive
        // directly, and they must not need an audio rig.
        void RegisterClick(Button button, Action handler, BlockiverseAudioCue? cue = BlockiverseAudioCue.UiSelect)
        {
            if (button == null)
                return;

            EventCallback<ClickEvent> callback = _ =>
            {
                if (cue.HasValue)
                    PlayUiFeedback(cue.Value);
                handler();
            };
            button.RegisterCallback(callback);
            registeredClicks.Add((button, callback));
        }

        void ResolveReferences()
        {
            if (interactionController == null)
                interactionController = FindWorldComponent<CreativeInteractionController>();

            if (worldManager == null)
                worldManager = FindWorldComponent<CreativeWorldManager>();

            if (hotbar == null)
                hotbar = FindRigComponent<CreativeHotbar>();
        }

        void RenderHeadings()
        {
            if (regionHeadingLabel != null)
                regionHeadingLabel.text = UiText.Get(Keys.RegionOperationsHeading);
            if (environmentHeadingLabel != null)
                environmentHeadingLabel.text = UiText.Get(Keys.EnvironmentHeading);
        }

        // Pushes the live clock/weather values into the controls without re-firing listeners
        // (SetValueWithoutNotify — matrix §4: refreshing must never echo back into the clock).
        public void RefreshEnvironmentControls()
        {
            if (worldManager == null)
                worldManager = FindWorldComponent<CreativeWorldManager>();
            ResetWorldEditStateIfWorldChanged();
            RefreshAccess();

            WorldTimeClock clock = worldManager != null ? worldManager.WorldTimeClock : null;
            if (clock != null)
            {
                timeOfDaySlider?.SetValueWithoutNotify(clock.NormalizedTime);
                daySpeedSlider?.SetValueWithoutNotify(clock.TimeScale);
            }

            if (weatherLabel != null && worldManager != null)
            {
                WeatherState weather = worldManager.GetWeatherSyncState().State;
                weatherLabel.text = UiText.Format(
                    Keys.Weather,
                    WeatherDisplayName(weather, FallingAsSnowHere(weather)));
            }
        }

        public void SelectRegion() => Arm(CreativeTool.FirstCorner);
        public void PickBlock() => Arm(CreativeTool.Pick);
        public void PasteRegion() => Arm(CreativeTool.Paste);
        public void SpawnTree() => Arm(CreativeTool.SpawnTree);
        public void SpawnRuin() => Arm(CreativeTool.SpawnRuin);

        void Arm(CreativeTool tool)
        {
            ResolveReferences();
            if (!CanEdit(out var world, requireOffline: tool != CreativeTool.Pick) || interactionController == null)
                return;
            if (tool == CreativeTool.Paste && !editService.HasClipboard)
            {
                SetStatus(UiText.Get(Keys.NoClipboard));
                return;
            }
            interactionController.Arm(tool, point => Apply(tool, world, point));
            if (MenuController != null) MenuController.TargetWorld(interactionController);
        }

        bool Apply(CreativeTool tool, VoxelWorld expected, BlockPosition point)
        {
            if (!CanEdit(out var world, requireOffline: tool != CreativeTool.Pick) ||
                !ReferenceEquals(world, expected) || !world.Contains(point)) return false;

            if (tool == CreativeTool.FirstCorner)
            {
                interactionController.Arm(CreativeTool.SecondCorner, end => FinishRegion(world, point, end), point);
                return true;
            }
            if (tool == CreativeTool.Pick)
            {
                if (hotbar != null && hotbar.SelectBlock(world.GetBlock(point))) return true;
                SetStatus(UiText.Get(Keys.MissingCatalogBlock));
                Reopen();
                return false;
            }
            bool paste = tool == CreativeTool.Paste;
            bool tree = tool == CreativeTool.SpawnTree;
            WorldEditResult result = paste
                ? editService.Paste(world, point)
                : editService.Spawn(world, point + new BlockPosition(0, 1, 0), tree);
            ReportEdit(UiText.Get(paste ? Keys.Paste : tree
                ? "ui.generated.creative_tools.spawn_tree" : "ui.generated.creative_tools.spawn_ruin"), result);
            Reopen();
            return result == WorldEditResult.Success;
        }

        bool FinishRegion(VoxelWorld expected, BlockPosition first, BlockPosition last)
        {
            if (!CanEdit(out var world) || !ReferenceEquals(world, expected)) return false;
            if (!world.Contains(first) || !world.Contains(last))
            {
                SetStatus(UiText.Get("ui.tools.invalid"));
                Reopen();
                return false;
            }
            cornerA = first;
            cornerB = last;
            RefreshCornersLabel();
            SetStatus(UiText.Get("ui.tools.selection"));
            Reopen();
            return true;
        }

        void Reopen()
        {
            RefreshAccess();
            if (MenuController != null && MenuController.IsActiveScreen(MenuActions.GameplayHudScreen))
                MenuController.OpenPlayerPanel(MenuActions.CreativeToolsScreen);
        }

        void RefreshCornersLabel()
        {
            if (cornersLabel == null)
                return;

            string a = cornerA.HasValue ? cornerA.Value.ToString() : "—";
            string b = cornerB.HasValue ? cornerB.Value.ToString() : "—";
            cornersLabel.text = UiText.Format(Keys.Corners, a, b);
        }

        // ── Region operations (§12.1) ─────────────────────────────────────────

        public void FillRegion()
        {
            if (!CanEdit(out VoxelWorld world) || !TryGetRegion(out BlockPosition min, out BlockPosition max))
                return;

            if (hotbar == null) return;
            var selected = hotbar.SelectedBlockId;
            ConfirmThen(UiText.Get(Keys.Fill), () =>
                ReportEdit(UiText.Get(Keys.Fill), editService.Fill(world, min, max, selected)));
        }

        public void DeleteRegion()
        {
            if (!CanEdit(out VoxelWorld world) || !TryGetRegion(out BlockPosition min, out BlockPosition max))
                return;

            ConfirmThen(UiText.Get(Keys.CommonDelete), () =>
                ReportEdit(UiText.Get(Keys.CommonDelete), editService.Delete(world, min, max)));
        }

        public void ReplaceRegion()
        {
            if (!TryGetRegion(out var min, out var max) || !CanEdit(out var world) ||
                hotbar == null || !world.Contains(cornerA.Value)) return;
            BlockId source = world.GetBlock(cornerA.Value);
            BlockId replacement = hotbar.SelectedBlockId;
            var blocks = BlockRegistry.Default;
            ConfirmThen(UiText.Get("ui.tools.replacing_with", ("original", blocks.Get(source).Name),
                ("replacement", blocks.Get(replacement).Name)), () =>
                ReportEdit(UiText.Get(Keys.Replace), editService.Replace(world, min, max, source, replacement)));
        }

        public void CopyRegion()
        {
            if (!CanEdit(out VoxelWorld world) || !TryGetRegion(out BlockPosition min, out BlockPosition max))
                return;

            ReportEdit(UiText.Get(Keys.Copy), editService.Copy(world, min, max));
        }

        public void UndoEdit() => ReplayEdit(true);
        public void RedoEdit() => ReplayEdit(false);

        void ReplayEdit(bool undo)
        {
            if (worldManager == null || worldManager.World == null ||
                !Access.CanReplayLocalEdits) return;
            if (pendingUndo.HasValue) return;
            var result = interactionController != null
                ? interactionController.Replay(undo, fromTools: true, offline: !NetworkSessionActive())
                : undo ? editService.Undo(worldManager.World) : editService.Redo(worldManager.World);
            if (result == WorldEditResult.Pending) pendingUndo = undo;
            ReportEdit(UiText.Get(undo ? Keys.Undo : Keys.Redo), result);
        }

        // ── Environment controls ──────────────────────────────────────────────

        // Slider handler seams (also the registered value-changed targets). During a network
        // session time is host-owned: revert the control to the live clock FIRST, then report,
        // so the refused value is never left on screen (matrix §4 item 1).
        public void ApplyTimeOfDay(float value)
        {
            if (!Access.CanControlEnvironment)
            {
                RefreshEnvironmentControls();
                SetStatus(UiText.Get(Keys.TimeHostOnly));
                return;
            }

            WorldTimeClock clock = worldManager != null ? worldManager.WorldTimeClock : null;
            if (clock != null)
                clock.SetNormalizedTime(value);
        }

        public void ApplyTimeScale(float value)
        {
            if (!Access.CanControlEnvironment)
            {
                RefreshEnvironmentControls();
                SetStatus(UiText.Get(Keys.TimeHostOnly));
                return;
            }

            WorldTimeClock clock = worldManager != null ? worldManager.WorldTimeClock : null;
            if (clock != null)
                clock.SetTimeScale(value);
        }

        public void ToggleDayNightCycle()
        {
            WorldTimeClock clock = worldManager != null ? worldManager.WorldTimeClock : null;
            if (clock == null)
                return;

            if (!Access.CanControlEnvironment)
            {
                RefreshEnvironmentControls();
                SetStatus(UiText.Get(Keys.TimeHostOnly));
                return;
            }

            bool resume = Mathf.Approximately(clock.TimeScale, 0.0f);
            clock.SetTimeScale(resume ? DefaultCycleTimeScale : 0.0f);
            RefreshEnvironmentControls();
            SetStatus(UiText.Get(resume ? Keys.CycleResumed : Keys.CyclePaused));
        }

        // Steps the weather to the next state (wrapping through every WeatherState preset).
        public void CycleWeather()
        {
            if (worldManager == null)
                return;

            if (!Access.CanControlEnvironment)
            {
                SetStatus(UiText.Get(Keys.WeatherHostOnly));
                return;
            }

            var states = (WeatherState[])Enum.GetValues(typeof(WeatherState));
            WeatherState current = worldManager.GetWeatherSyncState().State;
            int next = (Array.IndexOf(states, current) + 1) % states.Length;
            worldManager.SetWeather(states[next]);
            RefreshEnvironmentControls();
        }

        public void SubmitClose()
        {
            DispatchAction(MenuActions.CreativeToolsClose);
        }

        // ── Shared gating/reporting ───────────────────────────────────────────

        void ConfirmThen(string operationTitle, Action onAccepted)
        {
            var expected = trackedWorld;
            BlockiverseMenuController controller = MenuController;
            if (controller != null)
            {
                controller.RequestConfirm(
                    operationTitle,
                    UiText.Get(Keys.ConfirmAccept),
                    UiText.Get(Keys.ConfirmCancel),
                    accepted =>
                    {
                        if (accepted && CanEdit(out var world) && ReferenceEquals(expected, world))
                            onAccepted();
                    });
            }
            else
            {
                onAccepted();
            }
        }

        bool TryGetRegion(out BlockPosition min, out BlockPosition max)
        {
            min = default;
            max = default;

            if (!cornerA.HasValue || !cornerB.HasValue)
            {
                SetStatus(UiText.Get(Keys.SetCornersFirst));
                return false;
            }

            BlockPosition a = cornerA.Value;
            BlockPosition b = cornerB.Value;
            min = new BlockPosition(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
            max = new BlockPosition(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
            return true;
        }

        // Region edits write directly to the world (no per-block authority round-trip), so they
        // are only legal in offline creative worlds (§12 permission gating).
        bool CanEdit(out VoxelWorld world, bool requireOffline = true)
        {
            ResetWorldEditStateIfWorldChanged();
            world = worldManager != null ? worldManager.World : null;

            if (world == null)
            {
                SetStatus(UiText.Get(Keys.NoWorld));
                return false;
            }

            if (!Access.CanEditBlocks)
            {
                SetStatus(UiText.Get(Keys.CreativeOnly));
                return false;
            }

            if (requireOffline && !Access.CanEditRegions)
            {
                SetStatus(UiText.Get(Keys.LanUnavailable));
                return false;
            }

            return true;
        }

        void ResetWorldEditStateIfWorldChanged()
        {
            VoxelWorld currentWorld = worldManager != null ? worldManager.World : null;
            if (ReferenceEquals(currentWorld, trackedWorld))
                return;

            trackedWorld = currentWorld;
            // The interaction controller owns the shared history for its world.
            // Opening Tools for the first time must preserve earlier Grip edits.
            previewEdits.Reset();
            cornerA = null;
            cornerB = null;
            pendingUndo = null;
            statusMessage = null;
            if (statusLabel != null) statusLabel.text = UiText.Get("ui.tools.change");
            if (interactionController != null) interactionController.ShowRegion(null, null);
            RefreshAccess();
            RefreshCornersLabel();
        }

        bool NetworkSessionActive()
        {
            if (networkSessionActiveProvider != null)
                return networkSessionActiveProvider();

            return MenuController != null && MenuController.InMultiplayerGameplay ||
                NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        }

        void ReportEdit(string operation, WorldEditResult result)
        {
            RefreshAccess();
            if (result == WorldEditResult.Success)
            {
                worldManager.Presentation?.RebuildDirty();
                SetStatus(UiText.Format(Keys.OperationDone, operation));
                return;
            }

            SetStatus(result switch
            {
                WorldEditResult.Occupied => UiText.Get("ui.tools.no_space"),
                WorldEditResult.IncompleteFixture => UiText.Get("ui.tools.whole"),
                WorldEditResult.Pending => UiText.Get("ui.tools.wait_host"),
                WorldEditResult.Conflict => UiText.Get("ui.tools.changed"),
                WorldEditResult.VolumeLimitExceeded => UiText.Format(Keys.VolumeLimit, operation),
                WorldEditResult.OutOfBounds => UiText.Format(Keys.OutOfBounds, operation),
                WorldEditResult.NoClipboard => UiText.Get(Keys.NoClipboard),
                WorldEditResult.NothingToUndo => UiText.Get(Keys.NothingToUndo),
                WorldEditResult.NothingToRedo => UiText.Get(Keys.NothingToRedo),
                WorldEditResult.NothingToReplace => UiText.Get(Keys.NothingToReplace),
                _ => UiText.Format(Keys.OperationFailed, operation)
            });
        }

        void SetStatus(string message)
        {
            statusMessage = message;
            if (statusLabel != null)
                statusLabel.text = message;
        }

        void OnSelectedLocaleChanged(Locale locale)
        {
            RenderHeadings();
            RefreshCornersLabel();
            RefreshEnvironmentControls();
        }

        // Weather display names resolve table-first from the same ui.value.weather_state.* keys
        // the uGUI shim's DisplayName uses, with the identical humanized fallback while those
        // entries are still pending centrally. Screen controllers must not call
        // BlockiverseLocalization, so the two tiny transforms are reproduced here; they match
        // NormalizeKey/HumanizeIdentifier byte-for-byte for this closed enum set (single-case
        // names, no digits, no consecutive capitals).
        static string WeatherDisplayName(WeatherState state, bool fallingAsSnow = false)
        {
            string enumName = state.ToString();
            string key = Keys.WeatherValueKeyPrefix + ToSnakeCase(enumName);
            string resolved = UiText.Get(key);
            string name = string.Equals(resolved, key, StringComparison.Ordinal) ? SplitWords(enumName) : resolved;

            if (!fallingAsSnow)
                return name;

            // A rain state below freezing falls -- and is heard -- as snow. Reading
            // "Thunderstorm" while snowflakes drift past is what made a correct conversion look
            // like a broken one from inside the headset.
            string suffixKey = Keys.WeatherFallingAsSnow;
            string suffix = UiText.Get(suffixKey);
            if (string.Equals(suffix, suffixKey, StringComparison.Ordinal))
                suffix = "falling as snow";

            return $"{name} ({suffix})";
        }

        // Whether the active weather is converting to snow at the player's own position. The
        // conversion is local -- a storm can be rain at the shoreline and snow on the ridge above
        // it -- so this asks about the head cell rather than a world-wide default.
        //
        // Delegates to the world manager because Blockiverse.UI does not reference
        // Blockiverse.WorldGen, where PrecipitationKind lives.
        bool FallingAsSnowHere(WeatherState state)
        {
            if (worldManager == null)
                return false;

            // Only rain states convert; "Blizzard (falling as snow)" would be nonsense.
            if (state != WeatherState.LightRain && state != WeatherState.HeavyRain &&
                state != WeatherState.Thunderstorm)
            {
                return false;
            }

            Camera head = BlockiverseWorldPresentation.ResolveLocalViewer(worldManager);
            return head != null && worldManager.IsPrecipitationSnowAt(head.transform.position);
        }

        static string ToSnakeCase(string enumName)
        {
            var builder = new StringBuilder(enumName.Length + 4);
            for (int i = 0; i < enumName.Length; i++)
            {
                char character = enumName[i];
                if (char.IsUpper(character) && i > 0)
                    builder.Append('_');
                builder.Append(char.ToLowerInvariant(character));
            }

            return builder.ToString();
        }

        static string SplitWords(string enumName)
        {
            var builder = new StringBuilder(enumName.Length + 4);
            for (int i = 0; i < enumName.Length; i++)
            {
                char character = enumName[i];
                if (char.IsUpper(character) && i > 0)
                    builder.Append(' ');
                builder.Append(character);
            }

            return builder.ToString();
        }
    }
}
