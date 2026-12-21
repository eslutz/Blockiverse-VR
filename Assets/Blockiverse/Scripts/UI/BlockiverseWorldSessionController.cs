using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;
using Unity.Profiling;
using ProfilerMarker = Unity.Profiling.ProfilerMarker;

namespace Blockiverse.UI
{
    // Bridges the menu system to the world runtime: subscribes to BlockiverseMenuController's
    // action ids and implements the single-player session verbs — create a world from the
    // New World config, save/load directory-schema saves under persistentDataPath/Saves,
    // continue the most recent save, and keep the title menu's save-dependent entries and the
    // Load World list current (voxel_survival_menus §6.2–§6.4, §6.7).
    [DisallowMultipleComponent]
    public sealed class BlockiverseWorldSessionController : MonoBehaviour
    {
        [SerializeField] BlockiverseMenuController menuController;
        [SerializeField] CreativeWorldManager worldManager;
        [SerializeField] MultiplayerSurvivalSync survivalSync;
        [SerializeField] MultiplayerChunkAuthoritySync chunkAuthoritySync;
        [SerializeField] SurvivalVitalsRuntime vitalsRuntime;
        [SerializeField] MonoBehaviour serializedInputRig;
        IBlockiverseInputRig inputRig;

        SceneBinding<BlockiverseMenuController> menuBinding;
        SceneBinding<CreativeWorldManager> worldBinding;
        SceneBinding<MultiplayerSurvivalSync> syncBinding;
        SceneBinding<MultiplayerChunkAuthoritySync> authorityBinding;
        SceneBinding<SurvivalVitalsRuntime> vitalsBinding;
        WeakReference<VoxelWorld> saveWorld;
        MultiplayerSurvivalSync saveInventory;
        SurvivalVitalsRuntime saveVitals;

        string currentSavePath;
        string currentWorldName;
        string currentDifficulty = string.Empty;
        string currentWorldPreset = WorldPresetIds.SurvivalTerrain;
        // REQUESTED vs EFFECTIVE, and keeping them apart is the whole reason this is two fields.
        //
        // The requested token is what the player chose and is what round-trips to the save. The
        // effective token is what can actually be drawn right now. They differ exactly when a
        // world names a pack that is not installed.
        //
        // Collapsing them is a data-loss bug, not a tidiness issue: the fallback would be written
        // back by the very next autosave, so a pack the player had merely moved or not yet
        // reinstalled would be permanently forgotten -- and they would only find out after
        // reinstalling it and seeing the world ignore it.
        string requestedTextureToken = BlockTextureSetIds.Default;
        string effectiveTextureToken = BlockTextureSetIds.Default;

        // Set on load when a pack could not be honoured; consumed once gameplay is on screen,
        // because a toast raised before EnterGameplay would be shown behind the loading screen.
        BlockiverseTextureResolution? pendingTextureNotice;
        // Save list rows keyed back to their on-disk paths so Load resolves the exact slot even
        // when two saves share a display name (rebuilt by RefreshSaveList).
        readonly Dictionary<string, string> savePathsBySlot = new(StringComparer.Ordinal);
        float lastSaveTime;
        bool worldTransitionInProgress;
        Task autoSaveTask;
        string autoSaveWorldName;

        internal CreativeWorldManager BoundWorld => worldManager;
        Transform LocalRig => serializedInputRig != null ? serializedInputRig.transform : null;
        public string CurrentSavePath => currentSavePath;
        public string CurrentWorldName => currentWorldName;
        public bool HasActiveSession => !string.IsNullOrEmpty(currentSavePath);

        static string savesRoot = null;

        static string SavesRoot => savesRoot ?? Path.Combine(BlockiversePlayerStorage.Root, "Saves");

        static readonly ProfilerMarker SaveCurrentWorldMarker = new("Blockiverse.WorldSession.SaveCurrentWorld");
        static readonly ProfilerMarker StartAutoSaveMarker = new("Blockiverse.WorldSession.StartAutoSave");
        static readonly ProfilerMarker CompleteAutoSaveMarker = new("Blockiverse.WorldSession.CompleteAutoSave");
        static readonly ProfilerMarker EnterGeneratedWorldMarker = new("Blockiverse.WorldSession.EnterGeneratedWorld");
        static readonly ProfilerMarker LoadSaveMarker = new("Blockiverse.WorldSession.LoadSave");
        static readonly ProfilerMarker ApplyLoadedWorldMarker = new("Blockiverse.WorldSession.ApplyLoadedWorld");

        public void Configure(
            BlockiverseMenuController controller,
            CreativeWorldManager manager,
            MultiplayerSurvivalSync sync = null,
            MultiplayerChunkAuthoritySync authoritySync = null)
        {
            Unwire();
            menuBinding.Assign(ref menuController, controller);
            worldBinding.Assign(ref worldManager, manager);
            syncBinding.Assign(ref survivalSync, sync);
            authorityBinding.Assign(ref chunkAuthoritySync, authoritySync);
            Wire();
        }

        void Start()
        {
            ResolveReferences();
            Wire();
            RefreshSaveList();
            ApplyTitleMenuPose();
        }

        // Title-state menus are fixtures of the mini-world: pinned at a spawn-relative pose that
        // never derives from the headset. Recomputed whenever the title world is (re)initialized.
        //
        // Two things here were reported broken on device (Eric, 2026-08-24) and both are fixed by
        // this method rather than by the placement layer:
        //
        // 1. GEOMETRY. The fixture used its own distance and height (2.0 m out, 1.4 m up, upright)
        //    while every anchored panel is CONFIGURED for the menu profile (0.95 m out, 0.38 m
        //    below eye, pitched 10 degrees). Whichever formula a screen got depended purely on
        //    whether the fixture pose existed yet when that screen first became visible: the title
        //    shows first and recenters at the menu profile (the pose Eric likes), every screen
        //    after it applies the fixture — "further away and straight up and down". Deriving the
        //    fixture FROM the menu-profile constants makes the two formulas one.
        //
        // 2. HEADING. It used the rig's current yaw, so the menu's bearing from spawn moved with
        //    however the player happened to be turned, and returning to the title could leave the
        //    menu behind them. It is a fixed heading now, and the rig is oriented to face it.
        public void ApplyTitleMenuPose()
        {
            if (menuController == null || worldManager == null)
                return;

            BlockPosition spawn = worldManager.SpawnPosition;
            var spawnBase = new Vector3(spawn.X + 0.5f, spawn.Y, spawn.Z + 0.5f);

            Pose fixture = BlockiversePanelPlacement.SpawnRelativePose(
                spawnBase,
                BlockiversePanelPlacement.TitleMenuHeadingDegrees,
                WorldSpaceUiPlacementController.MenuDistanceMeters,
                BlockiverseComfortSettings.FixedStandingEyeHeight
                    + WorldSpaceUiPlacementController.MenuVerticalOffsetMeters);

            // SpawnRelativePose stays pitch-free on purpose (it is the generic spawn-relative
            // helper); the menu profile's tilt is composed on here so the fixture matches what a
            // recenter produces.
            menuController.SetTitleMenuPose(new Pose(
                fixture.position,
                fixture.rotation * Quaternion.Euler(WorldSpaceUiPlacementController.MenuPitchDegrees, 0.0f, 0.0f)));

            // Seat the player facing it. Both title entries — first load and returning from a
            // session — come through here, which is why the orientation lives with the pose it
            // has to agree with rather than at either call site. It runs behind the existing
            // fade; see BlockiverseRigPlacement.PositionAtSpawnFacing for why a forced yaw is
            // acceptable at this particular transition and would not be mid-session.
            BlockiverseRigPlacement.PositionAtSpawnFacing(
                spawn, BlockiversePanelPlacement.TitleMenuHeadingDegrees, LocalRig);
        }

        void OnDestroy()
        {
            Unwire();
        }

        void ResolveReferences()
        {
            menuBinding.Resolve(this, ref menuController, FindObjectsInactive.Include);
            worldBinding.Resolve(this, ref worldManager, FindObjectsInactive.Include);
            syncBinding.Resolve(this, ref survivalSync, FindObjectsInactive.Include);
            authorityBinding.Resolve(this, ref chunkAuthoritySync, FindObjectsInactive.Include);
            vitalsBinding.Resolve(this, ref vitalsRuntime, FindObjectsInactive.Include);

            if (inputRig == null || (inputRig is UnityEngine.Object owner && owner == null))
            {
                inputRig = serializedInputRig != null ? serializedInputRig as IBlockiverseInputRig : null;
                inputRig ??= GetComponentInParent<IBlockiverseInputRig>(includeInactive: true);
            }
        }

        // Autosave: while a session is active, save on the WorldSaveService cadence (§6.7).
        // Multiplayer-hosted worlds are autosaved by MultiplayerWorldPersistence instead.
        void Update()
        {
            CompleteAutoSaveIfReady();

            if (!ShouldStartAutoSave(HasActiveSession, Time.unscaledTime, lastSaveTime))
                return;

            StartAutoSave();
        }

        public static bool ShouldStartAutoSave(bool hasActiveSession, float currentUnscaledTime, float lastSaveTime) =>
            hasActiveSession && WorldSaveService.ShouldAutoSave(currentUnscaledTime - lastSaveTime);

        void OnApplicationPause(bool paused)
        {
            if (paused)
                SaveCurrentWorld();
        }

        void OnApplicationQuit()
        {
            SaveCurrentWorld();
        }

        void Wire()
        {
            if (menuController == null)
                return;

            menuController.ActionRequested -= HandleAction;
            menuController.ActionRequested += HandleAction;
        }

        void Unwire()
        {
            if (menuController != null)
                menuController.ActionRequested -= HandleAction;
        }

        void HandleAction(string actionId)
        {
            switch (actionId)
            {
                case MenuActions.TexturesSettingsSelect:
                    ApplySelectedTexturePreference();
                    break;
                case MenuActions.TitleContinue:
                    ContinueLatestSave();
                    break;
                case MenuActions.TitleLoadWorld:
                    RefreshSaveList();
                    break;
                case MenuActions.LoadWorldLoad:
                    LoadSelectedSave();
                    break;
                case MenuActions.WorldDetailsPlay:
                    PlayDetailsSave();
                    break;
                case MenuActions.WorldDetailsRename:
                    RenameDetailsSave();
                    break;
                case MenuActions.WorldDetailsDuplicate:
                    DuplicateDetailsSave();
                    break;
                case MenuActions.WorldDetailsDeleteRequested:
                    // The menu controller already ran the delete confirmation modal.
                    DeleteDetailsSave();
                    break;
                case MenuActions.NewWorldCreate:
                    CreateNewWorld();
                    break;
                case MenuActions.PauseSaveGame:
                    ReportManualSaveStatus(SaveCurrentWorld());
                    break;
            }
        }

        internal void UnloadActiveSessionToTitleWorld()
        {
            if (survivalSync != null)
                survivalSync.RecipePin.Clear();
            inputRig?.RestoreCreativeFlight(false);
            BindSaveTarget(null, null);
            currentDifficulty = string.Empty;
            currentWorldPreset = WorldPresetIds.SurvivalTerrain;
            requestedTextureToken = BlockTextureSetIds.Default;
            effectiveTextureToken = BlockTextureSetIds.Default;
            lastSaveTime = 0.0f;

            if (worldManager != null)
            {
                try
                {
                    worldManager.InitializeDefaultWorld();
                }
                catch (Exception exception)
                {
                    BlockiverseLog.Error(
                        BlockiverseLogCategory.Persistence,
                        $"Failed to initialize title world during unload exception={exception.GetType().Name}",
                        context: this);
                }
            }

            // Cleared on the way back to the title, so a creative session cannot leave the
            // permission latched on for whatever world is loaded next.
            if (menuController != null)
                menuController.ConfigurePauseMenuPermissions(canToggleMode: false, canOpenCreativeTools: false);

            SetTransitionLocomotionBlocked(false);
            RefreshSaveList();
            ApplyTitleMenuPose();
        }

        // ── Save ──────────────────────────────────────────────────────────────

        public bool TrySuspendActiveSessionForMultiplayer(out string failureReason)
        {
            failureReason = string.Empty;

            if (!HasActiveSession)
                return true;

            if (!SaveCurrentWorld())
            {
                failureReason = BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSuspendSinglePlayerFailed);
                return false;
            }

            if (survivalSync != null)
                survivalSync.RecipePin.Clear();
            inputRig?.RestoreCreativeFlight(false);
            BindSaveTarget(null, null);
            currentDifficulty = string.Empty;
            currentWorldPreset = WorldPresetIds.SurvivalTerrain;
            requestedTextureToken = BlockTextureSetIds.Default;
            effectiveTextureToken = BlockTextureSetIds.Default;
            lastSaveTime = 0.0f;
            RefreshSaveList();
            return true;
        }

        // A manager can replace its terrain without being destroyed. Never write the new
        // terrain (or empty player data after teardown) into the previous world's folder.
        void BindSaveTarget(string path, string name)
        {
            currentSavePath = path;
            currentWorldName = name;
            saveWorld = path != null ? new WeakReference<VoxelWorld>(worldManager.World) : null;
            saveInventory = path != null && survivalSync != null ? survivalSync : null;
            saveVitals = path != null && vitalsRuntime != null ? vitalsRuntime : null;
        }

        bool OwnsSaveTarget() =>
            HasActiveSession && worldManager != null && saveWorld != null &&
            saveWorld.TryGetTarget(out VoxelWorld original) && ReferenceEquals(original, worldManager.World) &&
            MatchesSource(saveInventory, survivalSync) && MatchesSource(saveVitals, vitalsRuntime);

        static bool MatchesSource(UnityEngine.Object original, UnityEngine.Object current) =>
            ReferenceEquals(original, null) ? current == null : current != null && ReferenceEquals(current, original);

        public bool SaveCurrentWorld(bool respawnDeadPlayer = false)
        {
            using ProfilerMarker.AutoScope scope = SaveCurrentWorldMarker.Auto();

            ResolveReferences();
            WaitForAutoSave();

            if (!OwnsSaveTarget())
                return false;

            // Stamp before the attempt so a persistent failure logs once per autosave interval,
            // not once per frame.
            lastSaveTime = Time.unscaledTime;

            try
            {
                WorldSaveService.WorldSaveSnapshot snapshot = CaptureCurrentWorldSaveSnapshot(respawnDeadPlayer);
                new WorldSaveService().Save(snapshot);

                RefreshSaveList();
                return true;
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to save world session name={currentWorldName} exception={exception.GetType().Name}",
                    context: this);
                return false;
            }
        }

        void StartAutoSave()
        {
            if (autoSaveTask != null || worldTransitionInProgress || !OwnsSaveTarget())
                return;

            using ProfilerMarker.AutoScope scope = StartAutoSaveMarker.Auto();

            // Stamp when the snapshot is captured so repeated background failures still wait for
            // the normal autosave cadence instead of retrying every frame.
            lastSaveTime = Time.unscaledTime;

            try
            {
                WorldSaveService.WorldSaveSnapshot snapshot = CaptureCurrentWorldSaveSnapshot();
                autoSaveWorldName = currentWorldName;
                autoSaveTask = Task.Run(() => new WorldSaveService().Save(snapshot));
            }
            catch (Exception exception)
            {
                ReportAutoSaveStatus(success: false);
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to start autosave world session name={currentWorldName} exception={exception.GetType().Name}",
                    context: this);
            }
        }

        void CompleteAutoSaveIfReady()
        {
            if (autoSaveTask == null || !autoSaveTask.IsCompleted)
                return;

            using ProfilerMarker.AutoScope scope = CompleteAutoSaveMarker.Auto();

            try
            {
                autoSaveTask.GetAwaiter().GetResult();
                RefreshSaveList();
                ReportAutoSaveStatus(success: true);
            }
            catch (Exception exception)
            {
                ReportAutoSaveStatus(success: false);
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to autosave world session name={autoSaveWorldName} exception={exception.GetType().Name}",
                    context: this);
            }
            finally
            {
                autoSaveTask = null;
                autoSaveWorldName = null;
            }
        }

        void ReportManualSaveStatus(bool success)
        {
            if (menuController != null)
                menuController.SetPauseStatus(BlockiverseLocalization.Text(success
                    ? BlockiverseLocalization.Keys.StatusSaveSucceeded
                    : BlockiverseLocalization.Keys.StatusSaveFailed));
        }

        void ReportAutoSaveStatus(bool success)
        {
            if (menuController != null)
                menuController.SetPauseStatus(BlockiverseLocalization.Text(success
                    ? BlockiverseLocalization.Keys.StatusAutosaveSucceeded
                    : BlockiverseLocalization.Keys.StatusAutosaveFailed));
        }

        void WaitForAutoSave()
        {
            if (autoSaveTask == null)
                return;

            try
            {
                autoSaveTask.GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to finish pending autosave world session name={autoSaveWorldName} exception={exception.GetType().Name}",
                    context: this);
            }
            finally
            {
                autoSaveTask = null;
                autoSaveWorldName = null;
            }
        }

        WorldSaveService.WorldSaveSnapshot CaptureCurrentWorldSaveSnapshot(bool respawnDeadPlayer = false)
        {
            Inventory inventory = survivalSync != null
                ? survivalSync.BuildPersistedInventory()
                : new Inventory(ItemRegistry.Default);
            int selectedHotbarSlot = survivalSync != null ? survivalSync.SelectedHotbarSlotIndex : 0;

            return new WorldSaveService().CaptureSnapshot(
                currentSavePath,
                currentWorldName,
                worldManager.World,
                inventory,
                selectedHotbarSlot,
                weatherState: worldManager.CurrentWeatherState,
                gameMode: worldManager.GameModeString,
                worldTimeTicks: worldManager.WorldTimeClock != null ? worldManager.WorldTimeClock.TotalElapsedTicks : 0L,
                containers: WorldSaveContainerMapper.BuildSavedContainers(worldManager.ContainerStore),
                difficulty: currentDifficulty,
                worldPreset: currentWorldPreset,
                // The requested token, never the effective one -- see the field comments.
                textureSet: requestedTextureToken,
                extras: BuildSaveExtras(respawnDeadPlayer));
        }

        // World-sim state beyond blocks/inventory: weather machine, vegetation/farming queues
        // (world manager), timed-station contents (survival sync), and player presence/vitals.
        WorldSaveExtras BuildSaveExtras(bool respawnDeadPlayer = false)
        {
            var extras = new WorldSaveExtras();
            worldManager.FillSaveExtras(extras);

            if (worldManager.SpawnPosition.Y > 0)
            {
                extras.HasSpawnPosition = true;
                extras.SpawnPosition = worldManager.SpawnPosition;
            }

            if (survivalSync != null)
            {
                extras.Population = survivalSync.ExportPopulation();
                extras.GroundItems = survivalSync.ExportGroundItems();
                extras.Stations = WorldSaveStateMapper.ToSavedStations(survivalSync.ExportStationStates());
                extras.SharedCrateInventory = survivalSync.BuildPersistedSharedCrateInventory();
            }

            extras.PlayerState = vitalsRuntime != null
                ? respawnDeadPlayer
                    ? vitalsRuntime.BuildRespawnedPlayerSaveState()
                    : vitalsRuntime.BuildPlayerSaveState()
                : null;
            if (extras.PlayerState != null && worldManager.GameMode == WorldGameMode.Creative)
                extras.PlayerState.CreativeFlight = inputRig?.CreativeFlightLocomotionActive == true;
            return extras;
        }

        // ── New world ─────────────────────────────────────────────────────────

        void CreateNewWorld()
        {
            ResolveReferences();
            NewWorldConfig config = menuController != null ? menuController.PendingNewWorldConfig : null;

            if (worldTransitionInProgress || worldManager == null || config == null || !config.IsValid(out _))
                return;

            if (Application.isPlaying)
            {
                StartCoroutine(CreateNewWorldRoutine(config));
                return;
            }

            CreateNewWorldSynchronously(config, deferRendererRebuild: false);
        }

        void CreateNewWorldSynchronously(NewWorldConfig config, bool deferRendererRebuild)
        {
            try
            {
                GeneratedCreativeWorld generated = WorldSaveGeneration.GenerateNewWorld(
                    config.WorldPreset,
                    config.Seed,
                    config.WorldSize);

                EnterGeneratedNewWorld(config, generated, deferRendererRebuild);
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to create new world name={config.Name} exception={exception.GetType().Name}",
                    context: this);
                if (menuController != null)
                    menuController.SetTitleStatus(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusCreateWorldFailed));
            }
        }

        IEnumerator CreateNewWorldRoutine(NewWorldConfig config)
        {
            worldTransitionInProgress = true;
            SetTransitionLocomotionBlocked(true);
            if (menuController != null)
                menuController.ShowWorldLoadingScreen();
            yield return null;

            if (menuController != null)
                menuController.SetTitleStatus(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusCreatingWorld));

            string name = config.Name.Trim();
            string gameMode = config.GameMode;
            string difficulty = config.Difficulty;
            string worldPreset = config.WorldPreset;
            string textureSet = config.TextureSet;
            string worldSize = config.WorldSize;
            ulong seed = config.Seed;
            Task<GeneratedCreativeWorld> generationTask = Task.Run(
                () => WorldSaveGeneration.GenerateNewWorld(worldPreset, seed, worldSize));

            while (!generationTask.IsCompleted)
                yield return null;

            bool entered = false;
            try
            {
                if (generationTask.IsFaulted)
                    throw generationTask.Exception?.GetBaseException() ?? new InvalidOperationException("World generation failed.");

                // Play Mode has a per-frame pump, so defer the giant synchronous RebuildAll and let
                // the world fill in incrementally; the spawn region is eager-baked inside
                // InitializeGeneratedWorld so the player still lands on solid ground.
                EnterGeneratedNewWorld(
                    name,
                    gameMode,
                    difficulty,
                    worldPreset,
                    textureSet,
                    generationTask.Result,
                    deferRendererRebuild: true);
                entered = true;
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to create new world name={name} exception={exception.GetType().Name}",
                    context: this);
                if (menuController != null)
                {
                    menuController.ShowTitleScreen();
                    menuController.SetTitleStatus(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusCreateWorldFailed));
                }
            }

            yield return FinishWorldTransition(entered, isNew: true);
        }

        void EnterGeneratedNewWorld(NewWorldConfig config, GeneratedCreativeWorld generated, bool deferRendererRebuild)
        {
            EnterGeneratedNewWorld(
                config.Name.Trim(),
                config.GameMode,
                config.Difficulty,
                config.WorldPreset,
                config.TextureSet,
                generated,
                deferRendererRebuild);
        }

        void EnterGeneratedNewWorld(
            string worldName,
            string gameMode,
            string difficulty,
            string worldPreset,
            string textureSet,
            GeneratedCreativeWorld generated,
            bool deferRendererRebuild)
        {
            using ProfilerMarker.AutoScope scope = EnterGeneratedWorldMarker.Auto();

            ApplyTextureToken(textureSet);
            worldManager.InitializeGeneratedWorld(
                generated,
                chunkAuthoritySync,
                deferInitialRendererRebuild: deferRendererRebuild);
            worldManager.SetGameMode(CreativeWorldManager.ParseGameMode(gameMode));
            if (survivalSync != null)
                survivalSync.ResetForNewWorld();
            if (vitalsRuntime != null)
                vitalsRuntime.ResetVitalsToFull();
            ApplyPlayerMode();
            inputRig?.RestoreCreativeFlight(false);

            currentDifficulty = difficulty;
            if (vitalsRuntime != null)
                vitalsRuntime.ConfigureDifficulty(currentDifficulty);
            currentWorldPreset = worldPreset;
            // The allocated slot may suffix the name ("Camp (2)") — the manifest world name
            // follows it so Load World rows stay unique and selectable.
            (string path, string displayName) = WorldSaveSlotService.AllocateSavePath(SavesRoot, worldName);
            BindSaveTarget(path, displayName);

            if (!deferRendererRebuild)
                FinishWorldEntry(isNew: true);
        }

        // ── Load / continue ───────────────────────────────────────────────────

        void ContinueLatestSave()
        {
            WorldSaveService.WorldSaveInfo latest = null;
            foreach (WorldSaveService.WorldSaveInfo info in WorldSaveService.EnumerateSaves(SavesRoot))
            {
                if (latest == null ||
                    ParseUtc(info.Manifest.ModifiedAtUtc) > ParseUtc(latest.Manifest.ModifiedAtUtc))
                {
                    latest = info;
                }
            }

            if (latest != null)
                StartLoadSave(latest.Path);
        }

        void LoadSelectedSave()
        {
            WorldSaveSummary? selected = menuController != null ? menuController.PendingLoadSave : null;
            if (!selected.HasValue)
                return;

            if (TryResolveSavePath(selected.Value, out string path))
            {
                StartLoadSave(path);
                return;
            }

            ReportLoadStatus(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSaveNotFound), isFailure: true);
        }

        static WorldSaveSummary Summarize(WorldSaveService.WorldSaveInfo info) =>
            new WorldSaveSummary(
                info.Manifest.WorldName,
                info.Manifest.Seed.ToString(CultureInfo.InvariantCulture),
                info.Manifest.GameMode,
                info.Manifest.Difficulty,
                dayCount: (int)Math.Min(int.MaxValue - 1L, info.WorldTimeTicks / SimulationTime.TicksPerDay) + 1,
                lastPlayedUtc: ParseUtc(info.Manifest.ModifiedAtUtc),
                createdUtc: ParseUtc(info.Manifest.CreatedAtUtc),
                slotId: Path.GetFileName(info.Path));

        bool TryResolveSavePath(WorldSaveSummary summary, out string path)
        {
            path = null;
            if (!string.IsNullOrEmpty(summary.SlotId))
            {
                // A save may have been removed or replaced while its details were open.
                if (!savePathsBySlot.TryGetValue(summary.SlotId, out string knownPath))
                    return false;
                var current = WorldSaveService.TryReadSaveInfo(knownPath);
                if (current == null || !summary.SameSlot(Summarize(current)))
                    return false;
                path = knownPath;
                return true;
            }

            // Older callers supply just the displayed metadata. Resolve it only if unique.
            foreach (var info in WorldSaveService.EnumerateSaves(SavesRoot))
            {
                if (!summary.SameWorld(Summarize(info)))
                    continue;
                if (path != null)
                {
                    path = null;
                    return false;
                }
                path = info.Path;
            }
            return path != null;
        }

        // ── World Details management (§6.5): play/rename/duplicate/delete ─────

        void PlayDetailsSave()
        {
            if (menuController == null)
                return;
            WorldSaveSummary? save = menuController.PendingDetailsSave;
            if (!save.HasValue)
                return;

            if (TryResolveSavePath(save.Value, out string path))
                StartLoadSave(path);
            else
                menuController.ShowError(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSaveNotFound));
        }

        void RenameDetailsSave()
        {
            if (menuController == null)
                return;
            WorldSaveSummary? save = menuController.PendingDetailsSave;
            string newName = menuController.PendingDetailsRenameText?.Trim();
            if (!save.HasValue || string.IsNullOrEmpty(newName))
            {
                menuController.ShowError(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusEnterWorldNameFirst));
                return;
            }

            if (string.Equals(newName, save.Value.Name, StringComparison.Ordinal))
                return; // unchanged

            if (!TryResolveSavePath(save.Value, out string path))
            {
                menuController.ShowError(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSaveNotFound));
                return;
            }

            (string destinationPath, string uniqueName) = WorldSaveSlotService.AllocateSavePath(SavesRoot, newName);
            WaitForAutoSave();
            if (!WorldSaveService.TryRenameSave(path, destinationPath, uniqueName))
            {
                menuController.ShowError(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusRenameFailed));
                return;
            }

            // The renamed save may be the active session — keep saving to the new location.
            if (string.Equals(currentSavePath, path, StringComparison.Ordinal))
            {
                currentSavePath = destinationPath;
                currentWorldName = uniqueName;
            }

            RefreshSaveList();
            var renamed = WorldSaveService.TryReadSaveInfo(destinationPath);
            if (renamed != null && menuController != null)
                menuController.ShowWorldDetails(Summarize(renamed));
        }

        void DuplicateDetailsSave()
        {
            if (menuController == null)
                return;
            WorldSaveSummary? save = menuController.PendingDetailsSave;
            if (!save.HasValue)
                return;

            if (!TryResolveSavePath(save.Value, out string path))
            {
                menuController.ShowError(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSaveNotFound));
                return;
            }

            (string destinationPath, string uniqueName) = WorldSaveSlotService.AllocateSavePath(SavesRoot, save.Value.Name + " Copy");
            WaitForAutoSave();
            if (!WorldSaveService.TryDuplicateSave(path, destinationPath, uniqueName))
            {
                menuController.ShowError(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusDuplicateFailed));
                return;
            }

            RefreshSaveList();
        }

        void DeleteDetailsSave()
        {
            if (menuController == null)
                return;
            WorldSaveSummary? save = menuController.PendingDetailsSave;
            if (!save.HasValue)
                return;

            if (!TryResolveSavePath(save.Value, out string path))
            {
                menuController.ShowError(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSaveNotFound));
                return;
            }

            WaitForAutoSave();
            if (!WorldSaveService.TryDeleteSave(path))
            {
                menuController.ShowError(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusDeleteFailed));
                return;
            }

            // Deleting the active session's save ends its autosave target.
            if (string.Equals(currentSavePath, path, StringComparison.Ordinal))
            {
                BindSaveTarget(null, null);
            }

            RefreshSaveList();
            if (menuController != null)
                menuController.CloseWorldDetails();
        }

        void StartLoadSave(string path)
        {
            if (worldTransitionInProgress)
                return;

            if (Application.isPlaying)
                StartCoroutine(LoadSaveRoutine(path));
            else
                LoadSave(path);
        }

        IEnumerator LoadSaveRoutine(string path)
        {
            worldTransitionInProgress = true;
            SetTransitionLocomotionBlocked(true);
            ReportLoadStatus(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusLoadingWorld), isFailure: false);

            WaitForAutoSave();
            WorldLoadResult result = new WorldSaveService().Load(path);
            if (!result.Success)
            {
                RefreshSaveList();
                ReportLoadStatus(
                    BlockiverseLocalization.Format(BlockiverseLocalization.Keys.StatusLoadFailed, result.Error),
                    isFailure: true);
                SetTransitionLocomotionBlocked(false);
                worldTransitionInProgress = false;
                yield break;
            }

            if (menuController != null)
                menuController.ShowWorldLoadingScreen();
            yield return null;

            Task<GeneratedCreativeWorld> regenerationTask = Task.Run(() => WorldSaveGeneration.Regenerate(result.Data));
            while (!regenerationTask.IsCompleted)
                yield return null;

            bool entered = false;
            try
            {
                if (regenerationTask.IsFaulted)
                    throw regenerationTask.Exception?.GetBaseException() ?? new InvalidOperationException("World regeneration failed.");

                // ApplyLoadedWorld bakes the saved landing area after restoring edits.
                ApplyLoadedWorld(path, result, regenerationTask.Result, deferRendererRebuild: true);
                entered = true;
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to enter loaded world file={Path.GetFileName(path)} exception={exception.GetType().Name}",
                    context: this);
                if (menuController != null)
                    menuController.ShowTitleScreen();
                ReportLoadStatus(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusLoadWorldFailed), isFailure: true);
            }

            yield return FinishWorldTransition(entered, isNew: false);
        }

        IEnumerator FinishWorldTransition(bool entered, bool isNew)
        {
            try
            {
                if (!entered)
                    yield break;

                // PositionAt moves the rig at the midpoint of an unscaled comfort fade.
                // Keep input blocked until the pose, spawn colliders and initial meshes
                // are ready. Saving early records the title world's location.
                var transition = LocalRig != null ? LocalRig.GetComponent<BlockiverseComfortTransition>() : null;
                while (Application.isPlaying && worldManager != null &&
                       ((worldManager.Presentation != null && !worldManager.Presentation.InitialViewReady) ||
                        (transition != null && transition.IsTransitioning)))
                    yield return null;

                if (worldManager != null && OwnsSaveTarget())
                    FinishWorldEntry(isNew);
            }
            finally
            {
                SetTransitionLocomotionBlocked(false);
                worldTransitionInProgress = false;
            }
        }

        void FinishWorldEntry(bool isNew)
        {
            if (isNew && !SaveCurrentWorld())
            {
                BindSaveTarget(null, null);
                if (menuController != null)
                {
                    menuController.ShowTitleScreen();
                    menuController.SetTitleStatus(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSaveFailed));
                }
                return;
            }

            if (menuController != null)
            {
                menuController.SetTitleStatus(string.Empty);
                menuController.EnterGameplay();
            }
            ShowPendingTextureNotice();
        }

        void SetTransitionLocomotionBlocked(bool blocked)
        {
            ResolveReferences();
            if (inputRig != null)
                inputRig.LocomotionSuppressed = blocked;
        }

        public bool LoadSave(string path)
        {
            using ProfilerMarker.AutoScope scope = LoadSaveMarker.Auto();

            ResolveReferences();

            if (worldManager == null)
                return false;

            WaitForAutoSave();
            WorldLoadResult result = new WorldSaveService().Load(path);
            if (!result.Success)
            {
                RefreshSaveList();
                ReportLoadStatus(
                    BlockiverseLocalization.Format(BlockiverseLocalization.Keys.StatusLoadFailed, result.Error),
                    isFailure: true);
                return false;
            }

            try
            {
                return ApplyLoadedWorld(
                    path,
                    result,
                    RegenerateBaseWorld(result.Data),
                    deferRendererRebuild: false);
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to enter loaded world file={Path.GetFileName(path)} exception={exception.GetType().Name}",
                    context: this);
                ReportLoadStatus(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusLoadWorldFailed), isFailure: true);
                return false;
            }
        }

        void ReportLoadStatus(string message, bool isFailure)
        {
            if (menuController == null)
                return;

            if (menuController.IsActiveScreen(MenuActions.LoadWorldScreen))
            {
                menuController.SetLoadWorldStatus(message);
                return;
            }

            if (isFailure && menuController.IsActiveScreen(MenuActions.WorldDetailsScreen))
            {
                menuController.ShowError(message);
                return;
            }

            menuController.SetTitleStatus(message);
        }

        bool ApplyLoadedWorld(
            string path,
            WorldLoadResult result,
            GeneratedCreativeWorld generated,
            bool deferRendererRebuild)
        {
            using ProfilerMarker.AutoScope scope = ApplyLoadedWorldMarker.Auto();

            WorldSaveData data = result.Data;
            ApplyTextureToken(data.TextureSet);
            worldManager.InitializeGeneratedWorld(
                generated,
                chunkAuthoritySync,
                deferInitialRendererRebuild: deferRendererRebuild);

            // Saved state is authoritative over the regenerated baseline: block deltas,
            // weather + simulation queues, world time, game mode, container contents,
            // station contents, then the inventory.
            worldManager.SuppressContainerAutoLoot = true;
            try
            {
                result.ApplyTo(worldManager.World, preserveLoadedBlockChanges: true);
                worldManager.RestoreSimulationState(data);
                worldManager.RestoreWorldTimeTicks(data.WorldTimeTicks);
                worldManager.SetGameMode(CreativeWorldManager.ParseGameMode(data.GameMode));
                RestoreContainers(data.Containers);
                if (survivalSync != null)
                {
                    // Even an old save with no entries must clear the previous world's state.
                    survivalSync.RestorePopulation(data.Population);
                    survivalSync.RestoreGroundItems(data.GroundItems);
                    survivalSync.RestoreStationStates(WorldSaveStateMapper.FromSavedStations(data.Stations));
                }
            }
            finally
            {
                worldManager.SuppressContainerAutoLoot = false;
            }

            if (!deferRendererRebuild)
            {
                worldManager.Presentation?.RebuildAll();
            }
            else
            {
                // The initial spawn bake covered only the unedited baseline. Keep the
                // remaining world deferred, including when resuming far from spawn.
                BlockPosition landing = WorldSaveGeneration.ResumeRegion(
                    generated.Settings, vitalsRuntime != null ? data.PlayerState : null);
                worldManager.LoadFrontierAround(landing);
                worldManager.Presentation?.RebuildSpawnRegion(landing);
            }

            RestoreInventory(result, data);
            ApplyPlayerMode();
            RestorePlayer(data.PlayerState);
            inputRig?.RestoreCreativeFlight(worldManager.GameMode == WorldGameMode.Creative &&
                data.PlayerState?.CreativeFlight == true);

            BindSaveTarget(path, data.WorldName);
            currentDifficulty = data.Difficulty ?? string.Empty;
            if (vitalsRuntime != null)
                vitalsRuntime.ConfigureDifficulty(currentDifficulty);
            currentWorldPreset = data.WorldPreset;
            lastSaveTime = Time.unscaledTime;
            if (!deferRendererRebuild)
                FinishWorldEntry(isNew: false);
            return true;
        }

        GeneratedCreativeWorld RegenerateBaseWorld(WorldSaveData data)
        {
            return WorldSaveGeneration.Regenerate(data);
        }

        void RestoreContainers(SavedContainer[] saved)
        {
            worldManager.RestoreContainerStore(WorldSaveContainerMapper.BuildRestoredContainers(saved));
        }

        void RestoreInventory(WorldLoadResult result, WorldSaveData data)
        {
            if (survivalSync == null)
                return;

            Inventory loaded = result.CreateInventory();
            int selectedHotbarSlot = data.PlayerInventory != null ? data.PlayerInventory.SelectedHotbarSlotIndex : 0;
            survivalSync.RestoreLocalInventory(loaded, selectedHotbarSlot);
            survivalSync.RestoreSharedCrateInventory(data.SharedCrateInventory);
        }

        // Places the rig at the saved position/heading and restores vitals; without saved player
        // state the player starts at the world spawn with full vitals (the reset keeps a previous
        // session's hunger/damage from leaking into the loaded world).
        void RestorePlayer(SavedPlayerState state)
        {
            if (state == null || vitalsRuntime == null)
            {
                BlockiverseRigPlacement.PositionAtSpawn(ResolveSpawnPosition(), LocalRig);
                if (vitalsRuntime != null)
                    vitalsRuntime.ResetVitalsToFull();
                return;
            }

            vitalsRuntime.RestorePlayerSaveState(state);
        }

        // Aligns the player's interaction mode with the world's rules mode (creative worlds
        // stash the freshly restored survival inventory, exactly like a manual switch), and tells
        // the pause menu which entries this world is allowed to show.
        void ApplyPlayerMode()
        {
            if (survivalSync == null || worldManager == null)
                return;

            bool creative = worldManager.GameMode == WorldGameMode.Creative;

            survivalSync.SetMode(creative ? PlayerModeState.Creative : PlayerModeState.Survival);

            // Without this the pause menu's Creative Tools entry can never appear: the permission
            // flags default to false and ConfigurePauseMenuPermissions had no caller anywhere in
            // the project, so the whole screen -- weather, time of day, region tools -- shipped
            // unreachable.
            //
            // canToggleMode stays false deliberately. MenuActions.PauseToggleMode is not handled
            // by this controller's HandleAction switch, so enabling it would ship a visible button
            // that does nothing.
            if (menuController != null)
                menuController.ConfigurePauseMenuPermissions(
                    canToggleMode: false,
                    canOpenCreativeTools: creative);
        }

        /// <summary>
        /// Resolves a token against the installed packs, sets both halves of the split, and
        /// remembers anything the player needs to be told.
        ///
        /// Every path that chooses textures goes through here -- new world, load, and the settings
        /// screen -- so the requested/effective distinction cannot be forgotten at one call site.
        /// </summary>
        void ApplyTextureToken(string token)
        {
            BlockiverseTextureResolution resolution = BlockiverseTexturePackLibrary.Resolve(token);

            requestedTextureToken = resolution.RequestedToken;
            effectiveTextureToken = resolution.EffectiveToken;
            pendingTextureNotice = resolution.FellBack ? resolution : null;

            worldManager.SetTextureSet(effectiveTextureToken);
        }

        /// <summary>
        /// Tells the player their pack could not be used, once gameplay is actually on screen.
        ///
        /// A toast rather than an error dialog: the world loaded and is fully playable, and the
        /// fallback is cosmetic. Every ShowError call site in this file follows an operation that
        /// FAILED; this one did not, so a modal the player must dismiss before they can move would
        /// be out of proportion. Refused severity holds it on screen for five seconds, which is
        /// hard to miss without blocking anything.
        /// </summary>
        void ShowPendingTextureNotice()
        {
            if (pendingTextureNotice is not { } resolution)
                return;

            pendingTextureNotice = null;

            var toast = BlockiverseSceneLookup.Find<StatusToastController>(FindObjectsInactive.Include);
            if (toast == null)
                return;

            string key = resolution.Status == BlockiverseTextureSelectionStatus.PackInvalid
                ? BlockiverseLocalization.Keys.StatusTexturePackInvalid
                : BlockiverseLocalization.Keys.StatusTexturePackMissing;

            // Pack ids are constrained to [a-z0-9_], so interpolating one is safe.
            string message = string.Format(
                BlockiverseLocalization.Text(key),
                resolution.RequestedPackId,
                resolution.EffectiveToken);

            toast.ShowTimedStatus(message, StatusToastController.StatusSeverity.Refused);
        }

        /// <summary>
        /// Applies the texture the player just picked in Settings to the world already loaded.
        ///
        /// Reads the token back from the preference rather than taking it as a payload, because the
        /// preference is already what a new world and a multiplayer join consult -- routing the
        /// choice through one place stops the screen and the session disagreeing about it.
        ///
        /// SetTextureSet pushes straight to the presentation, so this repaints the live world with
        /// no reload and no chunk re-mesh. The new token is also the one that will be written on
        /// the next save, which is what makes the choice stick to this world.
        /// </summary>
        void ApplySelectedTexturePreference()
        {
            if (worldManager == null)
                return;

            ApplyTextureToken(BlockiverseTexturePackPreferences.Token);
            ShowPendingTextureNotice();
        }

        BlockPosition ResolveSpawnPosition()
        {
            BlockPosition spawn = worldManager.SpawnPosition;
            if (spawn.Y > 0)
                return spawn;

            VoxelWorld world = worldManager.World;
            int x = world.Bounds.Width / 2;
            int z = world.Bounds.Depth / 2;
            int surfaceY = worldManager.FindSurfaceY(world, x, z);
            return new BlockPosition(x, surfaceY >= 0 ? surfaceY + 1 : 1, z);
        }

        // ── Save list / title state ───────────────────────────────────────────

        public void RefreshSaveList()
        {
            ResolveReferences();

            IReadOnlyList<WorldSaveService.WorldSaveInfo> saves = WorldSaveService.EnumerateSaves(SavesRoot);
            var summaries = new List<WorldSaveSummary>(saves.Count);
            savePathsBySlot.Clear();

            foreach (WorldSaveService.WorldSaveInfo info in saves)
            {
                var summary = Summarize(info);
                summaries.Add(summary);
                savePathsBySlot[summary.SlotId] = info.Path;
            }

            if (menuController == null)
                return;
            menuController.SetSaveList(summaries);
            // Continue and Load World share one gate: Continue opens the most recent save, so
            // "latest exists" and "any exists" are the same predicate today.
            menuController.SetSaveAvailability(summaries.Count > 0, summaries.Count > 0);
        }

        static DateTime ParseUtc(string isoTimestamp)
        {
            return DateTime.TryParse(
                isoTimestamp,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out DateTime parsed)
                ? parsed
                : DateTime.MinValue;
        }

    }
}
