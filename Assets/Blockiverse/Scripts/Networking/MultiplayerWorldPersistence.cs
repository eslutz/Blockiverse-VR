using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Blockiverse.Core;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    [DisallowMultipleComponent]
    public sealed class MultiplayerWorldPersistence : MonoBehaviour
    {
        public const string DefaultSaveFileName = "multiplayer-world.vxlworld";

        // How a dedicated server's FIRST world is generated. Null in LAN play, where the menus own
        // world creation. Without this, world.seed / world.preset / world.gamemode parse, validate,
        // and then do nothing -- a config option that silently has no effect is worse than one that
        // does not exist, because the operator believes it worked.
        public sealed class FreshWorldSpec
        {
            public string Preset;
            public int? Seed;
            public WorldGameMode GameMode = WorldGameMode.Survival;
        }

        public FreshWorldSpec FreshWorldOverride { get; set; }
        public WorldCreationOptions NewWorldOptions { get; set; }
        public bool NewWorldPersonalEverlight { get; set; }
        const string DefaultWorldName = "Multiplayer World";
        const string DefaultWorldPreset = WorldPresetIds.SurvivalTerrain;

        [SerializeField] BlockiverseNetworkSession session;
        [SerializeField] MonoBehaviour worldManagerObject;
        [SerializeField] MultiplayerChunkAuthoritySync chunkAuthoritySync;
        [SerializeField] MultiplayerSurvivalSync survivalSync;
        [SerializeField] MonoBehaviour vitalsRuntimeObject;
        [SerializeField] string saveFileName = DefaultSaveFileName;
        [SerializeField] string worldName = DefaultWorldName;

        MultiplayerWorldReference worldReference;
        IMultiplayerWorldContext worldManager => worldReference.Resolve(worldManagerObject);
        ISurvivalVitalsContext vitalsRuntime => vitalsRuntimeObject != null
            ? vitalsRuntimeObject as ISurvivalVitalsContext : null;

        public IMultiplayerWorldContext WorldContext => worldManager;

        string configuredSavePath;
        bool useFreshLanSlot;
        public bool CanCreateFreshLanWorld { get; private set; }
        bool subscribed;
        float lastAutoSaveTime;
        readonly WorldSaveWriter saveWriter = new();
        Task<DateTime> autoSaveTask;
        string autoSavePath;

        // Mirrors the single-player defaults in BlockiverseWorldSessionController so fresh
        // multiplayer worlds save the same difficulty/preset metadata.
        string worldDifficulty = string.Empty;
        string worldPreset = DefaultWorldPreset;
        // The token from the host's own save. REQUESTED, not effective: it is written straight
        // back at save time, so if a fallback were stored here a host whose pack was temporarily
        // missing would have that pack erased from their world on the next autosave.
        //
        // Never replicated. A joining client resolves its own textures from its local preference
        // (see MultiplayerChunkAuthoritySync.FinalizeSnapshot), so host and client may legitimately
        // render differently and no pack bytes are ever sent between players.

        public bool LastHostLoadAttempted { get; private set; }
        public bool LastHostLoadSucceeded { get; private set; }
        public bool LastShutdownSaveAttempted { get; private set; }
        public bool LastShutdownSaveSucceeded { get; private set; }
        public bool LastApplicationPauseSaveAttempted { get; private set; }
        public bool LastApplicationPauseSaveSucceeded { get; private set; }
        public string LastFailureReason { get; private set; } = string.Empty;
        public string SavePath => ResolveSavePath();

        public void Configure(
            BlockiverseNetworkSession targetSession,
            IMultiplayerWorldContext targetWorldManager,
            string targetSavePath = null,
            string targetWorldName = null)
        {
            Unsubscribe();
            session = targetSession;
            CanCreateFreshLanWorld = useFreshLanSlot = false;
            worldReference.Bind(ref worldManagerObject, targetWorldManager);

            if (string.IsNullOrWhiteSpace(targetSavePath))
            {
                configuredSavePath = null;
            }
            else if (TryResolveTrustedSavePath(targetSavePath, out string trustedSavePath))
            {
                configuredSavePath = trustedSavePath;
            }
            else
            {
                // Keep the previous/default path so a bad configuration cannot redirect saves.
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Rejected untrusted multiplayer save path file={SanitizeSavePath(targetSavePath)} reason=path-outside-trusted-roots",
                    context: this);
            }

            if (!string.IsNullOrWhiteSpace(targetWorldName))
                worldName = targetWorldName;

            Subscribe();
        }

        void Awake()
        {
            ResolveReferences();
        }

        void OnEnable()
        {
            ResolveReferences();
            Subscribe();
        }

        void OnDisable()
        {
            Unsubscribe();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused)
                SaveWorldForApplicationPause();
        }

        void OnApplicationQuit()
        {
            SaveWorldForApplicationPause();
        }

        PreparedWorld? stagedHost;

        // UI hosts run the expensive stage before NGO starts listening. The same
        // HostStartPreparing callback still checks authority and adopts the world.
        // Dedicated startup and non-UI callers can run that callback synchronously.
        public IEnumerator StartLanHost(WorldTransitionCoordinator transition, Action<bool> completed)
        {
            string path = ResolveSavePath();
            var owner = session;
            var settings = FreshSettings();
            bool started = false;
            yield return transition.Run(autoSaveTask, token =>
            {
                if (WorldSaveService.HasSlotDataAfterRecovery(path))
                    return PreparedWorld.Load(path, token);
                return new PreparedWorld(path, GenerateFreshWorld(settings));
            }, ready =>
            {
                if (this == null || !isActiveAndEnabled || owner == null || owner != session ||
                    ready.Path != ResolveSavePath() || autoSaveTask?.IsCompleted == false)
                    return;
                stagedHost = ready;
                try
                {
                    started = owner.StartHost();
                }
                finally
                {
                    stagedHost = null;
                }
            }, error =>
            {
                if (this == null) return;
                LastFailureReason = "Unable to prepare the hosted world.";
                BlockiverseLog.Error(BlockiverseLogCategory.Persistence,
                    $"Failed to prepare LAN world exception={error.GetType().Name}", context: this);
            });
            completed(started);
        }

        bool RestoreSavedWorldBeforeHostStart(out string failureReason)
        {
            // A previous session may have detached during an asynchronous save.
            // Never load that slot until the last committed snapshot is available.
            WaitForAutoSave();
            lastAutoSaveTime = Time.unscaledTime;
            CanCreateFreshLanWorld = false;
            failureReason = string.Empty;
            LastHostLoadAttempted = false;
            LastHostLoadSucceeded = false;
            LastFailureReason = string.Empty;

            if (FreshWorldOverride != null &&
                !WorldPresetIds.Supports(FreshWorldOverride.Preset, FreshWorldOverride.GameMode.ToString()))
            {
                LastFailureReason = failureReason = "Unsupported multiplayer world mode and terrain preset.";
                return false;
            }

            string path = ResolveSavePath();

            if (stagedHost.HasValue ? stagedHost.Value.Save == null : !WorldSaveService.HasSlotDataAfterRecovery(path))
            {
                return InitializeFreshMultiplayerWorldBeforeHostStart(path, out failureReason);
            }

            LastHostLoadAttempted = true;

            if (!TryEnsureHostSaveAuthority(out failureReason, "load saved multiplayer world before hosting"))
            {
                LastFailureReason = failureReason;
                return false;
            }

            if (!TryResolveWorldManager(out failureReason, "load saved multiplayer world before hosting", requireWorld: false))
            {
                LastFailureReason = failureReason;
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to load multiplayer host world before start file={SanitizeSavePath(path)} reason=world-unavailable",
                    context: this);
                return false;
            }

            WorldLoadResult result = stagedHost?.Save ?? new WorldSaveService().Load(path);

            if (!result.Success)
            {
                bool incompatible = result.Error == WorldSaveService.IncompatibleMap;
                CanCreateFreshLanWorld = incompatible && DefaultLanSlot && path != FreshLanPath;
                failureReason = incompatible ? WorldSaveService.IncompatibleMap :
                    "Unable to load saved multiplayer world before hosting.";
                LastFailureReason = failureReason;
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to load multiplayer host world before start file={SanitizeSavePath(path)} reason=load-failed",
                    this);
                return false;
            }

            try
            {
                GeneratedCreativeWorld generated = stagedHost?.Generated ?? WorldSaveGeneration.Regenerate(result.Data);
                worldManager.SetTextureSet(result.Data.TextureSet);
                worldManager.InitializeGeneratedWorld(
                    generated.Registry,
                    generated.Settings,
                    generated.World,
                    generated.GenerationPreset,
                    generated.ContainerLoot, generated.Sites, deferInitialRendererRebuild: Application.isPlaying);
            }
            catch (Exception exception)
            {
                failureReason = "Unable to load saved multiplayer world because the save metadata could not regenerate the host world.";
                LastFailureReason = failureReason;
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to load multiplayer host world before start file={SanitizeSavePath(path)} reason=world-regeneration-failed exception={exception.GetType().Name}",
                    this);
                return false;
            }

            // Suppress container auto-loot while applying the save: loaded block deltas that remove
            // crates must not dump their (generated) loot into the player. The authoritative container
            // contents are restored explicitly below.
            worldManager.SuppressContainerAutoLoot = true;
            worldManager.ReplayingRecordedChanges = true;
            try
            {
                result.ApplyTo(worldManager.World, preserveLoadedBlockChanges: true);
                worldManager.RestoreSimulationState(result.Data);
                worldManager.RestoreWorldTimeTicks(result.Data.WorldTimeTicks);
                worldManager.SetGameMode(string.Equals(result.Data.GameMode, "creative", StringComparison.OrdinalIgnoreCase)
                    ? WorldGameMode.Creative
                    : WorldGameMode.Survival);
                RestoreContainers(result.Data.Containers);

                // Always restore (an empty list clears any prior session's station models), and
                // a save without player state resets vitals to a fresh spawn inside the restore.
                if (survivalSync != null)
                {
                    survivalSync.RestorePopulation(result.Data.Population);
                    survivalSync.RestoreWorldProfile(result.Data.ProfileScope);
                    survivalSync.RestoreGroundItems(result.Data.GroundItems);
                    survivalSync.RestoreStationStates(WorldSaveStateMapper.FromSavedStations(result.Data.Stations));
                    survivalSync.RestoreLocalInventory(
                        result.CreateInventory(),
                        result.Data.PlayerInventory != null ? result.Data.PlayerInventory.SelectedHotbarSlotIndex : 0);
                    survivalSync.RestoreSharedCrateInventory(result.Data.SharedCrateInventory);
                    survivalSync.RestorePersistedRemoteInventories(result.Data.MultiplayerPlayerInventories);
                    survivalSync.AcceptWorldMode();
                }

                // Remembered so a process with no vitals runtime round-trips it rather than
                // dropping it (see BuildSaveExtras).
                loadedPlayerState = result.Data.PlayerState;
                if (Application.isPlaying && worldManager.Renderer != null)
                {
                    BlockPosition landing = WorldSaveGeneration.ResumeRegion(
                        worldManager.Settings, vitalsRuntime != null ? loadedPlayerState : null);
                    worldManager.LoadFrontierAround(landing);
                    worldManager.Renderer.RebuildSpawnRegion(landing);
                }
                vitalsRuntime?.RestorePlayerSaveState(loadedPlayerState);
            }
            finally
            {
                worldManager.SuppressContainerAutoLoot = false;
                worldManager.ReplayingRecordedChanges = false;
            }
            worldDifficulty = result.Data.Difficulty ?? string.Empty;
            vitalsRuntime?.ConfigureDifficulty(worldDifficulty);
            worldPreset = string.IsNullOrWhiteSpace(result.Data.WorldPreset) ? DefaultWorldPreset : result.Data.WorldPreset;
            if (!Application.isPlaying)
                worldManager.Renderer?.RebuildAll();
            LastHostLoadSucceeded = true;
            BlockiverseLog.Info(
                BlockiverseLogCategory.Persistence,
                $"Loaded multiplayer host world before start file={SanitizeSavePath(path)}");
            return true;
        }

        // Hosted Survival uses the same core as the New World menu. The smaller
        // title world cannot fit Reedwater. Preserve saved sizes on the load path.
        (string preset, int seed, WorldCreationOptions options) FreshSettings()
        {
            FreshWorldSpec spec = FreshWorldOverride;
            string preset = WorldPresetIds.Normalize(spec?.Preset);
            // The default LAN seed is stable. Dedicated servers promise a random
            // seed on first creation unless the operator supplied world.seed.
            int seed = spec == null ? 6401 : spec.Seed ?? UnityEngine.Random.Range(int.MinValue, int.MaxValue);
            return (preset, seed, NewWorldOptions);
        }

        static GeneratedCreativeWorld GenerateFreshWorld((string preset, int seed, WorldCreationOptions options) settings)
        {
            var (preset, seed, options) = settings;
            bool flat = preset == WorldPresetIds.FlatBuilder;
            (int width, int depth) = WorldSaveGeneration.SizeFor(flat ? "medium" : WorldPresetIds.StreamedCoreSize);
            return WorldSaveGeneration.GenerateNewWorld(preset, seed, width, depth, options);
        }

        bool InitializeFreshMultiplayerWorldBeforeHostStart(string path, out string failureReason)
        {
            failureReason = string.Empty;

            if (!TryEnsureHostSaveAuthority(out failureReason, "initialize fresh multiplayer world before hosting"))
            {
                LastFailureReason = failureReason;
                return false;
            }

            if (!TryResolveWorldManager(out failureReason, "initialize fresh multiplayer world before hosting", requireWorld: false))
            {
                LastFailureReason = failureReason;
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to initialize fresh multiplayer host world before start file={SanitizeSavePath(path)} reason=world-unavailable",
                    context: this);
                return false;
            }

            try
            {
                GeneratedCreativeWorld generated = stagedHost?.Generated ?? GenerateFreshWorld(FreshSettings());
                worldManager.SetTextureSet(Application.isBatchMode ? BlockTextureSetIds.Default : BlockiverseTexturePackPreferences.Token);
                worldManager.InitializeGeneratedWorld(
                    generated.Registry,
                    generated.Settings,
                    generated.World,
                    generated.GenerationPreset,
                    generated.ContainerLoot, generated.Sites, deferInitialRendererRebuild: Application.isPlaying);
                worldManager.SetGameMode(FreshWorldOverride?.GameMode ?? WorldGameMode.Survival);
                worldManager.WorldTimeClock?.SetNormalizedTime(generated.Settings.Options.InitialPhase);
                if (survivalSync != null)
                {
                    survivalSync.ResetForNewWorld(NewWorldPersonalEverlight, localPlayer: FreshWorldOverride == null);
                    survivalSync.AcceptWorldMode();
                }
            }
            catch (Exception exception)
            {
                failureReason = "Unable to initialize a fresh multiplayer world before hosting.";
                LastFailureReason = failureReason;
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to initialize fresh multiplayer host world before start file={SanitizeSavePath(path)} reason=fresh-world-failed exception={exception.GetType().Name}",
                    this);
                return false;
            }

            worldDifficulty = string.Empty;
            vitalsRuntime?.ConfigureDifficulty(worldDifficulty);
            vitalsRuntime?.ResetVitalsToFull();
            worldPreset = WorldPresetIds.Normalize(FreshWorldOverride?.Preset);
            if (!Application.isPlaying)
                worldManager.Renderer?.RebuildAll();
            BlockiverseLog.Info(
                BlockiverseLogCategory.Persistence,
                $"Initialized fresh multiplayer host world before start file={SanitizeSavePath(path)}");
            return true;
        }

        bool SaveWorldBeforeHostShutdown(out string failureReason)
        {
            failureReason = string.Empty;
            LastShutdownSaveAttempted = true;
            LastShutdownSaveSucceeded = false;
            LastFailureReason = string.Empty;

            if (!TryEnsureHostSaveAuthority(out failureReason, "save multiplayer world before host shutdown"))
            {
                LastFailureReason = failureReason;
                return false;
            }

            if (!TryResolveWorldManager(out failureReason, "save multiplayer world before host shutdown"))
            {
                LastFailureReason = failureReason;
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to save multiplayer host world before shutdown file={SanitizeSavePath(ResolveSavePath())} reason=world-unavailable",
                    context: this);
                return false;
            }

            string path = ResolveSavePath();

            try
            {
                SaveCurrentMultiplayerWorld(path);
                LastShutdownSaveSucceeded = true;
                BlockiverseLog.Info(
                    BlockiverseLogCategory.Persistence,
                    $"Saved multiplayer host world before shutdown file={SanitizeSavePath(path)}");
                return true;
            }
            catch (Exception exception)
            {
                failureReason = "Unable to save multiplayer world before host shutdown.";
                LastFailureReason = failureReason;
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to save multiplayer host world before shutdown file={SanitizeSavePath(path)} exception={exception.GetType().Name}",
                    context: this);
                return false;
            }
        }

        void SaveWorldForApplicationPause()
        {
            LastApplicationPauseSaveAttempted = false;
            LastApplicationPauseSaveSucceeded = false;
            LastFailureReason = string.Empty;

            if (session == null ||
                session.NetworkManager == null ||
                !session.NetworkManager.IsListening)
            {
                return;
            }

            LastApplicationPauseSaveAttempted = true;

            if (!TryEnsureHostSaveAuthority(out string failureReason, "save multiplayer world on application pause"))
            {
                LastFailureReason = failureReason;
                return;
            }

            if (!TryResolveWorldManager(out failureReason, "save multiplayer world on application pause"))
            {
                LastFailureReason = failureReason;
                return;
            }

            try
            {
                SaveCurrentMultiplayerWorld(ResolveSavePath());
                LastApplicationPauseSaveSucceeded = true;
            }
            catch (Exception exception)
            {
                LastFailureReason = "Unable to save multiplayer world on application pause.";
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to save multiplayer host world on application pause file={SanitizeSavePath(ResolveSavePath())} exception={exception.GetType().Name}",
                    context: this);
            }
        }

        // World-sim state beyond blocks/containers: weather machine, vegetation/farming queues,
        // timed-station contents, and the hosting player's presence/vitals.
        WorldSaveExtras BuildSaveExtras()
        {
            var extras = new WorldSaveExtras();
            worldManager.FillSaveExtras(extras);

            if (worldManager.Settings != null)
            {
                extras.HasSpawnPosition = true;
                extras.SpawnPosition = worldManager.Settings.SpawnPosition;
            }

            if (survivalSync != null)
            {
                extras.ProfileScope = survivalSync.WorldProfileScope;
                extras.Population = survivalSync.ExportPopulation();
                extras.GroundItems = survivalSync.ExportGroundItems();
                extras.Stations = WorldSaveStateMapper.ToSavedStations(survivalSync.ExportStationStates());
                extras.SharedCrateInventory = survivalSync.BuildPersistedSharedCrateInventory();
            }

            // A dedicated server has no local player and therefore no vitals runtime, so it has
            // nothing of its own to write here. Writing null would DELETE the saved player state a
            // LAN host had recorded -- migrating a host world to a server would silently discard
            // that player's position and vitals on the first autosave. Carry the loaded value
            // through untouched instead.
            extras.PlayerState = vitalsRuntime != null
                ? vitalsRuntime.BuildPlayerSaveState()
                : loadedPlayerState;
            return extras;
        }

        // The player state read from the world on load. Only meaningful when this process has no
        // vitals runtime of its own to regenerate it.
        SavedPlayerState loadedPlayerState;

        // Host autosave: while hosting with save authority, persist the world on the save-service
        // cadence so a crash or battery death loses at most one interval.
        void Update()
        {
            CompleteAutoSaveIfReady();

            if (!ShouldStartHostAutoSave(session != null, subscribed, Time.unscaledTime, lastAutoSaveTime))
                return;

            if (session.NetworkManager == null || !session.NetworkManager.IsListening ||
                session.NetworkManager.ShutdownInProgress || !session.NetworkManager.IsServer)
                return;

            lastAutoSaveTime = Time.unscaledTime;

            if (!ResolveAuthorityBoundary().CanSaveMultiplayerWorld || worldManager == null || worldManager.World == null)
                return;

            StartAutoSave(ResolveSavePath());
        }

        public static bool ShouldStartHostAutoSave(
            bool hasSession,
            bool isSubscribed,
            float currentUnscaledTime,
            float lastAutoSaveTime) =>
            hasSession &&
            isSubscribed &&
            WorldSaveService.ShouldAutoSave(currentUnscaledTime - lastAutoSaveTime);

        Task<DateTime> StartAutoSave(string path, bool fromMenu = false)
        {
            if (!fromMenu && autoSaveTask != null)
                return null;

            try
            {
                WorldSaveService.WorldSaveSnapshot snapshot = CaptureCurrentMultiplayerWorldSnapshot(path);
                var completion = saveWriter.Enqueue(snapshot);
                autoSavePath = path;
                return autoSaveTask = completion;
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to start autosave multiplayer host world file={SanitizeSavePath(path)} exception={exception.GetType().Name}",
                    context: this);
                return null;
            }
        }

        // Reuse the normal writer so a menu can never race an autosave or grant a guest authority.
        public Task<DateTime> RequestMenuSave()
        {
            ResolveReferences();
            if (session == null || !BlockiverseNetworkSession.IsWorldOwningMode(session.CurrentMode) ||
                session.NetworkManager == null || !session.NetworkManager.IsServer || !session.NetworkManager.IsListening ||
                session.NetworkManager.ShutdownInProgress || !ResolveAuthorityBoundary().CanSaveMultiplayerWorld ||
                worldManager == null || worldManager.World == null) return null;
            CompleteAutoSaveIfReady();
            lastAutoSaveTime = Time.unscaledTime;
            return StartAutoSave(ResolveSavePath(), fromMenu: true);
        }

        // The admin console uses the same authority and save path.
        // A lost world cannot be replaced with newly generated data on a save request.
        public bool SaveCurrentMultiplayerWorld()
        {
            ResolveReferences();
            LastFailureReason = string.Empty;
            if (session == null || !BlockiverseNetworkSession.IsWorldOwningMode(session.CurrentMode) ||
                !session.NetworkManager.IsServer || !session.NetworkManager.IsListening ||
                session.NetworkManager.ShutdownInProgress || !ResolveAuthorityBoundary().CanSaveMultiplayerWorld)
            {
                LastFailureReason = "Only the active host can save the multiplayer world.";
                return false;
            }

            if (worldManager == null || worldManager.World == null)
            {
                LastFailureReason = "The multiplayer world is unavailable.";
                return false;
            }

            try
            {
                SaveCurrentMultiplayerWorld(ResolveSavePath());
                return true;
            }
            catch (Exception exception)
            {
                LastFailureReason = "Unable to save the multiplayer world.";
                BlockiverseLog.Error(BlockiverseLogCategory.Persistence,
                    $"Failed to save on request exception={exception.GetType().Name}", context: this);
                return false;
            }
        }

        void SaveCurrentMultiplayerWorld(string path)
        {
            ResolveReferences();
            WaitForAutoSave();

            new WorldSaveService().Save(CaptureCurrentMultiplayerWorldSnapshot(path));
            lastAutoSaveTime = Time.unscaledTime;
        }

        WorldSaveService.WorldSaveSnapshot CaptureCurrentMultiplayerWorldSnapshot(string path)
        {
            Inventory inventory = survivalSync != null
                ? survivalSync.BuildPersistedInventory()
                : new Inventory(ItemRegistry.Default);
            int selectedHotbarSlotIndex = survivalSync != null ? survivalSync.SelectedHotbarSlotIndex : 0;

            return new WorldSaveService().CaptureSnapshot(
                path,
                ResolveWorldName(),
                worldManager.World,
                inventory,
                selectedHotbarSlotIndex,
                weatherState: worldManager.CurrentWeatherState,
                gameMode: worldManager.GameModeString,
                worldTimeTicks: worldManager.WorldTimeClock?.TotalElapsedTicks ?? 0L,
                containers: WorldSaveContainerMapper.BuildSavedContainers(worldManager.ContainerStore),
                difficulty: worldDifficulty,
                worldPreset: worldPreset,
                textureSet: worldManager.RequestedTextureSet,
                extras: BuildSaveExtras(),
                additionalPlayerInventories: survivalSync?.BuildPersistedPlayerInventories());
        }

        void CompleteAutoSaveIfReady()
        {
            if (autoSaveTask == null || !autoSaveTask.IsCompleted)
                return;

            try
            {
                autoSaveTask.GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Persistence,
                    $"Failed to autosave multiplayer host world file={SanitizeSavePath(autoSavePath)} exception={exception.GetType().Name}",
                    context: this);
            }
            finally
            {
                autoSaveTask = null;
                autoSavePath = null;
            }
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
                    $"Failed to finish pending multiplayer autosave file={SanitizeSavePath(autoSavePath)} exception={exception.GetType().Name}",
                    context: this);
            }
            finally
            {
                autoSaveTask = null;
                autoSavePath = null;
            }
        }

        void RestoreContainers(SavedContainer[] saved)
        {
            worldManager.RestoreContainerStore(
                WorldSaveContainerMapper.BuildRestoredContainers(saved, LogInvalidContainerSlot));
        }

        void LogInvalidContainerSlot(SavedContainer container, SavedContainerSlot slot)
        {
            BlockiverseLog.Warning(
                BlockiverseLogCategory.Persistence,
                $"Skipped invalid saved container slot world={ResolveWorldName()} container=({container.X},{container.Y},{container.Z}) id={(slot == null || string.IsNullOrWhiteSpace(slot.CanonicalId) ? "(empty)" : slot.CanonicalId)} count={slot?.Count ?? 0}",
                this);
        }

        void ResolveReferences()
        {
            if (session == null)
                session = GetComponent<BlockiverseNetworkSession>();
            if (chunkAuthoritySync == null)
                chunkAuthoritySync = GetComponent<MultiplayerChunkAuthoritySync>();
            if (survivalSync == null)
                survivalSync = GetComponent<MultiplayerSurvivalSync>();
            if (vitalsRuntimeObject == null)
                vitalsRuntimeObject = GetComponent<ISurvivalVitalsContext>() as MonoBehaviour;
        }

        bool TryResolveWorldManager(out string failureReason, string operation, bool requireWorld = true)
        {
            ResolveReferences();
            // Loading will install the generated world. Pausing and shutting
            // down must never manufacture a default world to overwrite a save.
            if (worldManager == null || (requireWorld && worldManager.World == null))
            {
                failureReason = $"Unable to {operation} because the host world is unavailable.";
                return false;
            }

            failureReason = string.Empty;
            return true;
        }

        bool TryEnsureHostSaveAuthority(out string failureReason, string operation)
        {
            failureReason = string.Empty;
            ChunkAuthorityBoundary boundary = ResolveAuthorityBoundary();

            if (boundary.CanSaveMultiplayerWorld)
                return true;

            failureReason = $"Unable to {operation} because only the host owns multiplayer world save state.";
            BlockiverseLog.Error(
                BlockiverseLogCategory.Persistence,
                $"Rejected multiplayer world save operation role={boundary.Role} operation={operation}",
                context: this);
            return false;
        }

        ChunkAuthorityBoundary ResolveAuthorityBoundary()
        {
            ResolveReferences();

            if (chunkAuthoritySync != null)
                return chunkAuthoritySync.CurrentBoundary;

            if (session != null &&
                session.NetworkManager.IsListening &&
                session.CurrentMode == NetworkSessionMode.Client)
            {
                return ChunkAuthorityBoundary.ForClient(
                    session.NetworkManager.LocalClientId,
                    NetworkManager.ServerClientId);
            }

            ulong hostClientId = session != null ? session.NetworkManager.LocalClientId : 0;
            return ChunkAuthorityBoundary.ForHost(hostClientId);
        }

        void Subscribe()
        {
            if (subscribed || session == null)
                return;

            session.HostStartPreparing += RestoreSavedWorldBeforeHostStart;
            session.HostShutdownPreparing += SaveWorldBeforeHostShutdown;
            subscribed = true;
        }

        void Unsubscribe()
        {
            // Both Configure and OnDisable release the current save path. The writer
            // only touches immutable snapshots, so it can finish without another frame.
            WaitForAutoSave();
            if (!subscribed) return;
            subscribed = false;
            if (session == null) return;
            session.HostStartPreparing -= RestoreSavedWorldBeforeHostStart;
            session.HostShutdownPreparing -= SaveWorldBeforeHostShutdown;
        }

        static bool TryResolveTrustedSavePath(string candidate, out string fullPath)
        {
            fullPath = null;

            try
            {
                if (!Path.IsPathRooted(candidate))
                    return false;

                string resolved = Path.GetFullPath(candidate);

                // Roots come from BlockiverseSavePathPolicy so a dedicated server can declare an
                // operator-chosen world directory at startup. The guarantee is unchanged: the set
                // is sealed once a session is listening, so nothing at runtime can redirect saves.
                if (!BlockiverseSavePathPolicy.IsTrusted(resolved))
                    return false;

                fullPath = resolved;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Installed once so the policy knows the built-in roots without referencing UnityEngine.
        // Same two roots the hardcoded check always used.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InstallDefaultSaveRoots()
        {
            BlockiverseSavePathPolicy.DefaultRootProvider ??= static () => new[]
            {
                BlockiversePlayerStorage.Root,
                Path.GetTempPath(),
            };
        }

        // A LAN host normally has a single fixed slot. Only switch after the player
        // accepts the new world prompt. Keep it outside the solo name allocator.
        static string FreshLanPath => Path.Combine(BlockiversePlayerStorage.Root, "Saves", "Hosted", DefaultSaveFileName);
        bool DefaultLanSlot => configuredSavePath == null && FreshWorldOverride == null &&
            (string.IsNullOrWhiteSpace(saveFileName) || saveFileName == DefaultSaveFileName);

        public bool SelectFreshLanWorld()
        {
            if (!CanCreateFreshLanWorld || !DefaultLanSlot || session == null || session.CurrentMode != NetworkSessionMode.Offline ||
                Directory.Exists(FreshLanPath) || File.Exists(FreshLanPath)) return false;
            CanCreateFreshLanWorld = false;
            useFreshLanSlot = true;
            return true;
        }

        string ResolveSavePath()
        {
            if (!string.IsNullOrWhiteSpace(configuredSavePath))
                return configuredSavePath;

            // Once the replacement has been selected or resumed, never fall back to
            // the old path on autosave, even if the replacement was moved on disk.
            if (DefaultLanSlot && (useFreshLanSlot || Directory.Exists(FreshLanPath)))
            {
                useFreshLanSlot = true;
                return FreshLanPath;
            }

            string fileName = string.IsNullOrWhiteSpace(saveFileName) ? DefaultSaveFileName : Path.GetFileName(saveFileName);
            return Path.Combine(BlockiversePlayerStorage.Root, "Saves", fileName);
        }

        string ResolveWorldName()
        {
            return string.IsNullOrWhiteSpace(worldName) ? DefaultWorldName : worldName.Trim();
        }

        static string SanitizeSavePath(string path)
        {
            try
            {
                return string.IsNullOrWhiteSpace(path) ? "(empty)" : Path.GetFileName(path);
            }
            catch (ArgumentException)
            {
                return "(invalid)";
            }
        }

    }
}
