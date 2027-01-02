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
        public string SelectedTexture => worldManager != null && worldManager.World != null &&
            !BlockiverseRuntimeState.InTitleWorld ? worldManager.RequestedTextureSet : BlockiverseTexturePackPreferences.Token;

        // Set on load when a pack could not be honoured; consumed once gameplay is on screen,
        // because a toast raised before EnterGameplay would be shown behind the loading screen.
        BlockiverseTextureResolution? pendingTextureNotice;
        // Save list rows keyed back to their on-disk paths so Load resolves the exact slot even
        // when two saves share a display name (rebuilt by RefreshSaveList).
        readonly Dictionary<string, string> savePathsBySlot = new(StringComparer.Ordinal);
        float lastSaveTime;
        bool worldTransitionInProgress;
        readonly WorldTransitionCoordinator transition = new();
        readonly WorldTransitionCoordinator saveListing = new();
        Coroutine activeTransition;

        void CancelTransition()
        {
            saveListing.Cancel();
            if (!worldTransitionInProgress)
                return;
            transition.Cancel();
            if (activeTransition != null)
                StopCoroutine(activeTransition);
            activeTransition = null;
            // A cancelled landing never becomes the active gameplay session.
            // OnApplicationQuit can run after OnDisable.
            BindSaveTarget(null, null);
            worldTransitionInProgress = false;
            SetTransitionLocomotionBlocked(false);
            if (menuController != null && menuController.IsActiveScreen(MenuActions.WorldLoadingScreen))
                menuController.ShowTitleScreen();
        }

        void OnDisable() => CancelTransition();
        readonly WorldSaveWriter saveWriter = new();
        Task<DateTime> autoSaveTask;
        string autoSaveWorldName;

        internal CreativeWorldManager BoundWorld => worldManager;
        Transform LocalRig => serializedInputRig != null ? serializedInputRig.transform : null;
        public string CurrentSavePath => currentSavePath;
        public string CurrentWorldName => currentWorldName;
        public bool IsStructurePilot => worldManager != null &&
            worldManager.World?.TerrainRevision == TerrainRevision.StructurePilot;
        public bool HasActiveSession => !string.IsNullOrEmpty(currentSavePath) || IsStructurePilot;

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
            CancelTransition();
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
            if (menuController != null && menuController.IsActiveScreen(MenuActions.TitleScreen))
                SetTitleBackdropTime();
            ApplyTitleMenuPose();
        }

        // Set the title mini-world once. A pose refresh must never touch time.
        // ResetForWorld reinstates dawn, then an existing world's saved calendar
        // overrides that phase. Neither path inherits this temporary offset.
        void SetTitleBackdropTime()
        {
            if (worldManager == null || HasActiveSession || menuController == null ||
                menuController.IsMultiplayerSessionLive || worldManager.WorldTimeClock == null)
                return;

            const float noon = .25f;
            worldManager.WorldTimeClock.SetNormalizedTime(noon);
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

            if (!ShouldStartAutoSave(HasActiveSession && !IsStructurePilot, Time.unscaledTime, lastSaveTime))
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
                case MenuActions.LoadWorldRename:
                    RenameSelectedSave();
                    break;
                case MenuActions.LoadWorldDuplicate:
                    DuplicateSelectedSave();
                    break;
                case MenuActions.LoadWorldDeleteRequested:
                    // The menu controller already ran the delete confirmation modal.
                    DeleteSelectedSave();
                    break;
                case MenuActions.NewWorldCreate:
                    CreateNewWorld();
                    break;
            }
        }

        internal void UnloadActiveSessionToTitleWorld()
        {
            CancelTransition();
            if (survivalSync != null)
                survivalSync.LeaveWorld();
            inputRig?.RestoreCreativeFlight(false);
            BindSaveTarget(null, null);
            currentDifficulty = string.Empty;
            currentWorldPreset = WorldPresetIds.SurvivalTerrain;
            lastSaveTime = 0.0f;

            if (worldManager != null)
            {
                try
                {
                    worldManager.InitializeDefaultWorld();
                    SetTitleBackdropTime();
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
                menuController.ConfigurePauseMenuPermissions(canOpenCreativeTools: false);

            SetTransitionLocomotionBlocked(false);
            RefreshAfterSave();
            ApplyTitleMenuPose();
        }

        // ── Save ──────────────────────────────────────────────────────────────

        public bool TrySuspendActiveSessionForMultiplayer(out string failureReason)
        {
            failureReason = string.Empty;
            if (IsStructurePilot)
            {
                failureReason = "Leave the local structure pilot before joining multiplayer.";
                return false;
            }

            if (!HasActiveSession)
                return true;

            if (!SaveCurrentWorld())
            {
                failureReason = BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSuspendSinglePlayerFailed);
                return false;
            }
            ReleaseSavedSession();
            return true;
        }

        internal bool ReleaseSavedSession()
        {
            if (!OwnsSaveTarget())
                return false;
            if (survivalSync != null)
                survivalSync.LeaveWorld();
            inputRig?.RestoreCreativeFlight(false);
            BindSaveTarget(null, null);
            currentDifficulty = string.Empty;
            currentWorldPreset = WorldPresetIds.SurvivalTerrain;
            lastSaveTime = 0.0f;
            // The successful writer already schedules the picker refresh.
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

            // Drain a queued first save, but never capture the previous rig pose
            // while the spawn colliders and comfort relocation are still pending.
            if (worldTransitionInProgress || !OwnsSaveTarget())
                return false;

            // Stamp before the attempt so a persistent failure logs once per autosave interval,
            // not once per frame.
            lastSaveTime = Time.unscaledTime;

            string stage = "capture";
            try
            {
                WorldSaveService.WorldSaveSnapshot snapshot = CaptureCurrentWorldSaveSnapshot(respawnDeadPlayer);
                stage = "save";
                new WorldSaveService().Save(snapshot);

                stage = "refresh";
                RefreshSaveList();
                return true;
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to save world session name={currentWorldName} exception={exception.GetType().Name} " +
                    $"stage={WorldSaveService.FailureStage(exception) ?? stage} hresult=0x{exception.HResult:X8}",
                    context: this);
                return false;
            }
        }

        public Task<DateTime> RequestMenuSave()
        {
            if (worldTransitionInProgress || !OwnsSaveTarget()) return null;
            CompleteAutoSaveIfReady();
            return StartAutoSave(fromMenu: true);
        }

        Task<DateTime> StartAutoSave(bool fromMenu = false)
        {
            if ((!fromMenu && autoSaveTask != null) || worldTransitionInProgress || !OwnsSaveTarget())
                return null;

            using ProfilerMarker.AutoScope scope = StartAutoSaveMarker.Auto();

            // Stamp when the snapshot is captured so repeated background failures still wait for
            // the normal autosave cadence instead of retrying every frame.
            lastSaveTime = Time.unscaledTime;

            try
            {
                WorldSaveService.WorldSaveSnapshot snapshot = CaptureCurrentWorldSaveSnapshot();
                var completion = saveWriter.Enqueue(snapshot);
                autoSaveWorldName = currentWorldName;
                return autoSaveTask = completion;
            }
            catch (Exception exception)
            {
                ReportAutoSaveStatus(null);
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to start autosave world session name={currentWorldName} exception={exception.GetType().Name}",
                    context: this);
                return null;
            }
        }

        void CompleteAutoSaveIfReady()
        {
            if (autoSaveTask == null || !autoSaveTask.IsCompleted)
                return;

            using ProfilerMarker.AutoScope scope = CompleteAutoSaveMarker.Auto();

            try
            {
                DateTime written = autoSaveTask.GetAwaiter().GetResult();
                RefreshAfterSave();
                ReportAutoSaveStatus(written);
            }
            catch (Exception exception)
            {
                ReportAutoSaveStatus(null);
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

        void ReportAutoSaveStatus(DateTime? written)
        {
            if (menuController != null)
                menuController.ReportAutoSave(written);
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
                textureSet: worldManager.RequestedTextureSet,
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
                extras.ProfileScope = survivalSync.WorldProfileScope;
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
                activeTransition = StartCoroutine(CreateNewWorldRoutine(config));
                return;
            }

            CreateNewWorldSynchronously(config, deferRendererRebuild: false);
        }

        void CreateNewWorldSynchronously(NewWorldConfig config, bool deferRendererRebuild)
        {
            try
            {
                GeneratedCreativeWorld generated = GenerateNewWorld(
                    config.WorldPreset,
                    config.Seed,
                    config.WorldSize, config.Options, PilotDirectory(config));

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
            BeginWorldTransition();
            string name = config.Name.Trim();
            string gameMode = config.GameMode;
            string difficulty = config.Difficulty;
            string preset = config.WorldPreset;
            string textures = config.TextureSet;
            string size = config.WorldSize;
            ulong seed = config.Seed;
            var options = config.Options;
            string pilot = PilotDirectory(config);
            string root = SavesRoot;
            bool entered = false;
            yield return transition.Run(autoSaveTask, token =>
            {
                var generated = GenerateNewWorld(preset, seed, size, options, pilot);
                token.ThrowIfCancellationRequested();
                (string path, string worldName)? slot = pilot == null ? WorldSaveSlotService.AllocateSavePath(root, name) : null;
                return (generated, slot);
            }, prepared =>
            {
                EnterGeneratedNewWorld(name, gameMode, difficulty, preset, textures, prepared.generated,
                    deferRendererRebuild: true, prepared.slot);
                entered = true;
            }, error => FailTransition(error, BlockiverseLocalization.Keys.StatusCreateWorldFailed));

            yield return FinishWorldTransition(entered, isNew: true);
        }

        static string PilotDirectory(NewWorldConfig config)
        {
#if UNITY_EDITOR
            if (config.GameMode == "survival" && config.WorldPreset == WorldPresetIds.SurvivalTerrain &&
                Environment.GetEnvironmentVariable(WorldSaveGeneration.StructurePilotEnvironment) == "1")
                return Path.Combine(Application.dataPath, "Blockiverse", "Content", "Structures");
#endif
            return null;
        }

        static GeneratedCreativeWorld GenerateNewWorld(string preset, ulong seed, string size,
            WorldCreationOptions options, string pilot) => pilot == null
                ? WorldSaveGeneration.GenerateNewWorld(preset, seed, size, options)
                : WorldSaveGeneration.GenerateStructurePilot(seed, size, options,
                    StructurePilotCatalog.Load(pilot, BlockRegistry.Default));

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
            bool deferRendererRebuild,
            (string path, string worldName)? preparedSlot = null)
        {
            using ProfilerMarker.AutoScope scope = EnterGeneratedWorldMarker.Auto();

            ApplyTextureToken(textureSet);
            worldManager.InitializeGeneratedWorld(
                generated,
                chunkAuthoritySync,
                deferInitialRendererRebuild: deferRendererRebuild);
            worldManager.SetGameMode(CreativeWorldManager.ParseGameMode(gameMode));
            worldManager.WorldTimeClock?.SetNormalizedTime(generated.Settings.Options.InitialPhase);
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
            if (IsStructurePilot)
            {
                BindSaveTarget(null, worldName);
                if (!deferRendererRebuild) FinishWorldEntry(isNew: true, saved: true);
                return;
            }
            // The allocated slot may suffix the name ("Camp (2)") — the manifest world name
            // follows it so Load World rows stay unique and selectable.
            (string path, string displayName) = preparedSlot ?? WorldSaveSlotService.AllocateSavePath(SavesRoot, worldName);
            BindSaveTarget(path, displayName);

            if (!deferRendererRebuild)
                FinishWorldEntry(isNew: true);
        }

        // ── Load / continue ───────────────────────────────────────────────────

        void ContinueLatestSave()
        {
            string root = SavesRoot;
            StartLoadSave(() =>
            {
                WorldSaveService.WorldSaveInfo latest = null;
                foreach (var info in WorldSaveService.EnumerateSaves(root))
                {
                    if (!info.Compatible) continue;
                    if (latest == null || ParseUtc(info.Manifest.ModifiedAtUtc) > ParseUtc(latest.Manifest.ModifiedAtUtc))
                        latest = info;
                }
                return latest?.Path;
            });
        }

        void LoadSelectedSave()
        {
            WorldSaveSummary? selected = menuController != null ? menuController.PendingLoadSave : null;
            if (!selected.HasValue)
                return;
            var summary = selected.Value;
            string root = SavesRoot;
            string known = KnownPath(summary);
            StartLoadSave(() => TryResolveSavePath(summary, root, known, out string path) ? path : null);
        }

        static WorldSaveSummary Summarize(WorldSaveService.WorldSaveInfo info) =>
            new WorldSaveSummary(
                info.Manifest.WorldName,
                info.Manifest.Seed.ToString(CultureInfo.InvariantCulture),
                info.Manifest.GameMode,
                info.Manifest.Difficulty,
                dayCount: (int)Math.Min(int.MaxValue - 1L, info.WorldTimeTicks / SimulationTime.DayTicks(info.Calendar.Kind)) + 1,
                lastPlayedUtc: ParseUtc(info.Manifest.ModifiedAtUtc),
                createdUtc: ParseUtc(info.Manifest.CreatedAtUtc),
                slotId: Path.GetFileName(info.Path), requiresNewWorld: !info.Compatible);

        string KnownPath(WorldSaveSummary summary) =>
            !string.IsNullOrEmpty(summary.SlotId) && savePathsBySlot.TryGetValue(summary.SlotId, out string path)
                ? path : null;

        bool TryResolveSavePath(WorldSaveSummary summary, out string path) =>
            TryResolveSavePath(summary, SavesRoot, KnownPath(summary), out path);

        static bool TryResolveSavePath(WorldSaveSummary summary, string root, string knownPath, out string path)
        {
            path = null;
            if (!string.IsNullOrEmpty(summary.SlotId))
            {
                // A save may have been removed or replaced while its details were open.
                if (knownPath == null)
                    return false;
                var current = WorldSaveService.TryReadSaveInfo(knownPath);
                if (current == null || !current.Compatible || !summary.SameSlot(Summarize(current)))
                    return false;
                path = knownPath;
                return true;
            }

            // Older callers supply just the displayed metadata. Resolve it only if unique.
            foreach (var info in WorldSaveService.EnumerateSaves(root))
            {
                if (!info.Compatible || !summary.SameWorld(Summarize(info)))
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

        void RenameSelectedSave()
        {
            if (menuController == null)
                return;
            WorldSaveSummary? save = menuController.PendingLoadSave;
            string newName = menuController.PendingRenameText?.Trim();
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
                menuController.SelectSave(Summarize(renamed));
        }

        void DuplicateSelectedSave()
        {
            if (menuController == null)
                return;
            WorldSaveSummary? save = menuController.PendingLoadSave;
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

        void DeleteSelectedSave()
        {
            if (menuController == null)
                return;
            WorldSaveSummary? save = menuController.PendingLoadSave;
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
        }

        void StartLoadSave(Func<string> resolve)
        {
            if (worldTransitionInProgress)
                return;
            if (Application.isPlaying)
                activeTransition = StartCoroutine(LoadSaveRoutine(resolve));
            else if (resolve() is string path)
                LoadSave(path);
            else
                ReportLoadStatus(BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSaveNotFound), true);
        }

        void BeginWorldTransition()
        {
            worldTransitionInProgress = true;
            SetTransitionLocomotionBlocked(true);
            if (menuController != null)
                menuController.ShowWorldLoadingScreen();
        }

        void FailTransition(Exception error, string key)
        {
            bool pilotRejection = error is InvalidOperationException &&
                error.Message.StartsWith("Structure pilot ", StringComparison.Ordinal);
            BlockiverseLog.Error(BlockiverseLogCategory.Persistence,
                pilotRejection ? error.Message : $"World transition failed exception={error.GetType().Name}", context: this);
            BindSaveTarget(null, null);
            if (menuController != null)
                menuController.ShowTitleScreen();
            ReportLoadStatus(pilotRejection ? error.Message : BlockiverseLocalization.Text(key), true);
        }

        IEnumerator LoadSaveRoutine(Func<string> resolve)
        {
            BeginWorldTransition();
            bool entered = false;
            yield return transition.Run(autoSaveTask, token =>
            {
                string path = resolve();
                token.ThrowIfCancellationRequested();
                return path == null ? default : PreparedWorld.Load(path, token);
            }, ready =>
            {
                if (ready.Save == null || !ready.Save.Success)
                {
                    if (menuController != null && menuController.IsActiveScreen(MenuActions.WorldLoadingScreen))
                        menuController.Router.PopScreen();
                    ReportLoadStatus(ready.Save == null
                        ? BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSaveNotFound)
                        : BlockiverseLocalization.Format(BlockiverseLocalization.Keys.StatusLoadFailed, ready.Save.Error), true);
                    return;
                }
                entered = ApplyLoadedWorld(ready.Path, ready.Save, ready.Generated, deferRendererRebuild: true);
            }, error => FailTransition(error, BlockiverseLocalization.Keys.StatusLoadWorldFailed));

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

                if (IsStructurePilot)
                {
                    FinishWorldEntry(isNew, saved: true);
                    yield break;
                }
                if (worldManager == null || !OwnsSaveTarget())
                    yield break;
                if (isNew)
                {
                    Task<DateTime> write;
                    try
                    {
                        write = saveWriter.Enqueue(CaptureCurrentWorldSaveSnapshot());
                        autoSaveWorldName = currentWorldName;
                        autoSaveTask = write;
                    }
                    catch (Exception error)
                    {
                        FailTransition(error, BlockiverseLocalization.Keys.StatusSaveFailed);
                        yield break;
                    }
                    while (!write.IsCompleted)
                        yield return null;
                    if (!write.IsCompletedSuccessfully)
                    {
                        FailTransition(write.Exception?.GetBaseException() ?? new OperationCanceledException(),
                            BlockiverseLocalization.Keys.StatusSaveFailed);
                        yield break;
                    }
                }
                if (OwnsSaveTarget())
                    FinishWorldEntry(isNew, saved: true);
            }
            finally
            {
                SetTransitionLocomotionBlocked(false);
                worldTransitionInProgress = false;
                activeTransition = null;
            }
        }

        void FinishWorldEntry(bool isNew, bool saved = false)
        {
            if (isNew && !saved && !SaveCurrentWorld())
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
                if (isNew) menuController.ClearNewWorldDraft();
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
            worldManager.ReplayingRecordedChanges = true;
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
                worldManager.ReplayingRecordedChanges = false;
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

            survivalSync.RestoreWorldProfile(data.ProfileScope);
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

            survivalSync.AcceptWorldMode();

            // Without this the pause menu's Creative Tools entry can never appear: the permission
            // flag defaults to false and ConfigurePauseMenuPermissions had no caller anywhere in
            // the project, so the whole screen -- weather, time of day, region tools -- shipped
            // unreachable.
            if (menuController != null)
                menuController.ConfigurePauseMenuPermissions(canOpenCreativeTools: survivalSync.Capabilities.CanEditBlocks);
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

            pendingTextureNotice = resolution.FellBack ? resolution : null;

            worldManager.SetTextureSet(resolution.RequestedToken);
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

        void RefreshAfterSave()
        {
            if (!Application.isPlaying || !isActiveAndEnabled)
            {
                RefreshSaveList();
                return;
            }
            // Avoid a synchronous manifest scan on the first frame after an
            // autosave. A later explicit refresh always supersedes this scan.
            string root = SavesRoot;
            StartCoroutine(saveListing.Run(null, _ => WorldSaveService.EnumerateSaves(root),
                ApplySaveList, error => BlockiverseLog.Warning(BlockiverseLogCategory.Persistence,
                    $"Failed to refresh save list exception={error.GetType().Name}", this)));
        }

        public void RefreshSaveList()
        {
            saveListing.Cancel();
            ApplySaveList(WorldSaveService.EnumerateSaves(SavesRoot));
        }

        void ApplySaveList(IReadOnlyList<WorldSaveService.WorldSaveInfo> saves)
        {
            ResolveReferences();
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
            menuController.SetSaveAvailability(summaries.Exists(save => !save.RequiresNewWorld), summaries.Count > 0);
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
