using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    [DefaultExecutionOrder(-9000)]
    public sealed partial class CreativeWorldManager : MonoBehaviour, IMultiplayerWorldContext
    {
        [SerializeField] string textureSet = BlockTextureSetIds.Default;
        [SerializeField] bool initializeDefaultWorldOnAwake;
        // The presentation half of the world root, when this process has one. Resolved from this
        // GameObject's components rather than serialized, so the generated scene carries no extra
        // field and there is no stale reference to keep in sync.
        //
        // Held as a MonoBehaviour as well as an interface because an interface-typed reference does
        // NOT get Unity's lifetime-aware `==` overload: a destroyed presentation compares non-null
        // through IWorldPresentation, so every guard would call into a dead object. Null-check the
        // MonoBehaviour, never the interface.
        MonoBehaviour presentationBehaviour;
        IWorldPresentation presentation;
        bool presentationResolved;
        MultiplayerChunkAuthoritySync authoritySync;
        WeatherService weatherService;
        VegetationService vegetationService;
        FarmingService farmingService;
        FluidFlowService fluidFlowService;
        // Biome lookups for this world, built from the same seed and world height the terrain was
        // generated with (so it reproduces the generated biomes exactly). Null for presets that
        // have no biomes (flat creative, void builder) and before the world is configured; every
        // read goes through BiomeIndexAt, which degrades to AnyBiomeIndex.
        SurvivalBiomeResolver biomeResolver;
        WorldTimeClock worldTimeClock;
        // The world instance whose BlockChanged event we are currently subscribed to. Tracked
        // separately from `World` so re-configuration unsubscribes from the right instance.
        VoxelWorld subscribedWorld;
        // Environment sync values received before the services existed (message-ordering safety net).
        WeatherSyncState? pendingWeatherSync;
        long? pendingWorldTimeTicks;
        CalendarState? pendingCalendar;
        // Per-block container contents (structure loot crates). Built from generation loot, then
        // overridden by any saved contents on load.
        ContainerInventoryStore containerStore;
        ItemRegistry containerItemRegistry;
        IReadOnlyList<StructureContainerLoot> pendingContainerLoot;
        // The inventory that receives container loot when a crate is broken (the active player's
        // survival inventory). When a save is being applied, auto-loot is suppressed so loaded block
        // deltas that remove crates don't dump loot into the player.
        Inventory activePlayerInventory;
        bool suppressContainerAutoLoot;

        public BlockRegistry Registry { get; private set; }
        public WorldGenerationSettings Settings { get; private set; }
        public CreativeWorldGenerationPreset GenerationPreset { get; private set; }
        public VoxelWorld World { get; private set; }
        public WorldSites Sites { get; private set; }
        // Sky occlusion for this world. Owned by the simulation, not the renderer, because crop
        // growth and cave detection read it and must work with no renderer in the process.
        public VoxelSkyLightMap SkyLight { get; private set; }

        // Null on a dedicated server, and null once the presentation object has been destroyed.
        // The Unity lifetime check lives here so callers can safely use `?.` on the result.
        public IWorldPresentation Presentation
        {
            get
            {
                if (!presentationResolved)
                    ResolvePresentation();

                return presentationBehaviour != null ? presentation : null;
            }
        }
        IVoxelWorldRenderer IMultiplayerWorldContext.Renderer => Presentation;
        public string RequestedTextureSet { get; private set; } = BlockTextureSetIds.Default;
        public string TextureSet => BlockiverseTextureSelection.NormalizeToken(textureSet);
        public BlockPosition SpawnPosition => Settings != null ? Settings.SpawnPosition : new BlockPosition(0, 64, 0);

        // The world's rules mode. Explicitly initialized sandbox worlds default to Creative; saves
        // and the new-world flow set it from their manifest/config (see SetGameMode/ParseGameMode).
        public WorldGameMode GameMode { get; private set; } = WorldGameMode.Creative;
        public bool InitializeDefaultWorldOnAwake
        {
            get => initializeDefaultWorldOnAwake;
            set => initializeDefaultWorldOnAwake = value;
        }

        public void SetGameMode(WorldGameMode mode) => GameMode = mode;
        // Takes a texture TOKEN: a built-in set id or `pack:<id>`. Local to this peer and never
        // transmitted -- see IMultiplayerWorldContext.SetTextureSet.
        //
        // Pushing straight to the presentation is what turns every existing caller -- the load
        // path, the host path, the new-world path, the settings screen -- into a live switch with
        // no further plumbing. Before this, SetTextureSet was a bare field write whose value was
        // only ever read by the next full world initialization, so changing textures meant
        // reloading the world.
        //
        // Presentation already does the Unity lifetime check internally, so `?.` is safe, and it
        // resolves to null on a dedicated server, where there is nothing to draw.
        public void SetTextureSet(string textureSetId)
        {
            var selection = BlockiverseTexturePackLibrary.Resolve(textureSetId);
            RequestedTextureSet = selection.RequestedToken;
            textureSet = selection.EffectiveToken;
            Presentation?.ApplyTextureSelection(textureSet);
        }

        public static WorldGameMode ParseGameMode(string gameMode) =>
            string.Equals(gameMode, "creative", StringComparison.OrdinalIgnoreCase)
                ? WorldGameMode.Creative
                : WorldGameMode.Survival;

        // The canonical manifest string for the current mode.
        public string GameModeString => GameMode == WorldGameMode.Creative ? "creative" : "survival";

        public string CurrentWeatherState => weatherService?.CurrentState.ToString();
        public int CurrentWeatherTicksInState => weatherService?.TicksInCurrentState ?? 0;
        public WorldTimeClock WorldTimeClock => worldTimeClock;

        // Evaluates the current environment (temperature, fog, precipitation kind and intensity,
        // storm, cloud coverage) at the given altitude but WITHOUT a horizontal position, so the
        // biome is unknown and temperature falls back to the temperate (Meadow) base. This is the
        // global sky query the lighting controller uses; anything tied to where the player actually
        // stands should use a position-aware overload instead. Returns false until the weather
        // service exists.
        public bool TryEvaluateEnvironment(int altitudeY, out EnvironmentState environment) =>
            TryEvaluateEnvironmentAt(altitudeY, SurvivalBiomeResolver.AnyBiomeIndex, out environment);

        // Position-aware evaluation: resolves the column's biome so the temperature — and therefore
        // the rain/snow decision derived from it — is correct where the player actually is.
        public bool TryEvaluateEnvironment(BlockPosition position, out EnvironmentState environment) =>
            TryEvaluateEnvironmentAt(position.Y, BiomeIndexAt(position.X, position.Z), out environment);

        /// <summary>Whether the active weather is reaching this world position as SNOW.
        ///
        /// Returns a bool rather than an EnvironmentState on purpose: the caller is the creative
        /// tools UI, and Blockiverse.UI does not reference Blockiverse.WorldGen. Handing back the
        /// state would drag PrecipitationKind and EnvironmentState across an assembly boundary the
        /// layering deliberately keeps closed.</summary>
        public bool IsPrecipitationSnowAt(Vector3 worldPosition)
        {
            var cell = new BlockPosition(
                Mathf.FloorToInt(worldPosition.x),
                Mathf.FloorToInt(worldPosition.y),
                Mathf.FloorToInt(worldPosition.z));

            if (!TryEvaluateEnvironment(cell, out EnvironmentState environment))
                return false;

            return environment.Precipitation == PrecipitationKind.Snow;
        }

        bool TryEvaluateEnvironmentAt(int altitudeY, int biomeIndex, out EnvironmentState environment)
        {
            if (weatherService == null)
            {
                environment = default;
                return false;
            }

            float normalizedTime = worldTimeClock != null ? worldTimeClock.NormalizedTime : 0.25f;
            environment = weatherService.Evaluate(normalizedTime, altitudeY, biomeIndex);
            return true;
        }

        // Biome index for a world column, or SurvivalBiomeResolver.AnyBiomeIndex when this world
        // has no biomes (flat creative / void builder presets) or is not configured yet. Pure seed
        // math, so host and clients resolve identical biomes without any extra sync traffic.
        // Public since 2026-08-25 for the gameplay debug readout, which reports the biome the
        // player is standing in. Safe to expose: it is pure seed math with no state, which is the
        // same property that lets host and clients resolve identical biomes with no sync traffic.
        public int BiomeIndexAt(int worldX, int worldZ) =>
            biomeResolver != null
                ? biomeResolver.BiomeIndexAt(worldX, worldZ)
                : SurvivalBiomeResolver.AnyBiomeIndex;

        // Whether a head/world position sits underground (no sky access above its cell), the O(1)
        // sky-map answer the ambience and music presentation layers share so they agree on when
        // the player is in a cave. False when there is no sky map or the cell is out of bounds.
        public bool IsHeadUnderground(Vector3 headWorldPosition)
        {
            if (SkyLight == null || World == null)
                return false;

            BlockPosition cell = VoxelWorldCoordinates.ToBlockPosition(headWorldPosition);
            return World.Contains(cell) && !SkyLight.HasSkyAccess(cell);
        }

        // Whether a world position sits inside a fluid cell, and which family. The shared answer
        // for every "is this point in water" consumer -- the underwater view, vitals, and anything
        // that follows -- so they cannot drift apart. False when there is no world yet or the cell
        // is out of bounds, both of which are real states (before the first world is generated,
        // and above WorldMaxY).
        public bool TryGetFluidFamilyAt(Vector3 worldPosition, out FluidFamily family)
        {
            family = default;

            // Read live, never cached: New World and Load replace the VoxelWorld instance whole.
            VoxelWorld world = World;
            if (world == null)
                return false;

            BlockPosition cell = VoxelWorldCoordinates.ToBlockPosition(worldPosition);
            return FluidSurface.TrySample(world, cell, worldPosition.x, worldPosition.y, worldPosition.z, out family);
        }

        // Returns the weather state, accumulated ticks, and RNG position for a network snapshot.
        // Returns a Clear default when the weather service is not yet initialized.
        public WeatherSyncState GetWeatherSyncState() =>
            weatherService != null
                ? new WeatherSyncState(weatherService.CurrentState, weatherService.TicksInCurrentState, weatherService.RngState)
                : new WeatherSyncState(WeatherState.Clear, 0, 1u);

        // Restores weather state (incl. RNG) received from a host snapshot, preserving lockstep.
        // If the service does not exist yet, or if a network caller knows the host world is about
        // to replace this world, the full state is buffered and applied at the end of
        // ConfigureEnvironmentServices — no ticks/RNG are lost across message ordering.
        public void RestoreWeatherSyncState(WeatherSyncState sync, bool preserveForNextWorldInitialization = false)
        {
            if (preserveForNextWorldInitialization)
                pendingWeatherSync = sync;

            if (weatherService == null)
            {
                pendingWeatherSync = sync;
                return;
            }

            weatherService.RestoreState(sync.State, sync.Ticks, sync.RngState);
        }

        // Creative env control: forces a weather state immediately (offline/host worlds — clients
        // mirror the host's weather via the environment sync, never set it locally). The RNG
        // position is preserved so the machine's future transitions stay on its timeline.
        public void SetWeather(WeatherState state)
        {
            if (weatherService == null)
                return;

            weatherService.RestoreState(state, ticks: 0, GetWeatherSyncState().RngState);
        }

        // Returns the highest solid surface Y at the given column, or a negative value if none.
        public int FindSurfaceY(VoxelWorld world, int x, int z)
        {
            return StructureService.FindSurfaceY(world, x, z);
        }

        // Restores the world-time clock from a host snapshot, buffering if the clock is not ready.
        public void RestoreWorldTimeTicks(long totalElapsedTicks)
        {
            if (worldTimeClock == null)
            {
                pendingWorldTimeTicks = totalElapsedTicks;
                return;
            }
            if (pendingCalendar is CalendarState calendar)
            {
                worldTimeClock.RestoreCalendar(calendar, totalElapsedTicks);
                pendingCalendar = null;
            }
            else worldTimeClock.RestoreElapsedTicks(totalElapsedTicks);

            // When the clock is restored AFTER the fluid sim was configured (save load applies
            // the world first, then restores time), resume the sim from the restored tick — the
            // loaded world is already the post-tick state, so the next Tick must not replay every
            // elapsed tick. (When the restore arrives first it is buffered into
            // pendingWorldTimeTicks and the sim is Configured at the restored tick directly.)
            fluidFlowService?.SyncToWorldTick(totalElapsedTicks);
        }

        // ── World-simulation persistence ─────────────────────────────────────

        // Fills the world-owned portion of the save extras: the full weather-machine position
        // plus the vegetation/farming simulation queues. Player state and stations belong to
        // other components and are appended by the caller.
        public void FillSaveExtras(WorldSaveExtras extras)
        {
            if (extras == null)
                throw new ArgumentNullException(nameof(extras));

            WeatherSyncState weather = GetWeatherSyncState();
            extras.Calendar = worldTimeClock != null ? worldTimeClock.CaptureCalendar() : new CalendarState
                { Kind = World?.Calendar ?? WorldCalendar.Dawn };
            extras.WeatherTicksInState = weather.Ticks;
            extras.WeatherRngState = weather.RngState;

            if (vegetationService != null)
            {
                IReadOnlyList<(BlockPosition position, int accumulatedTicks)> saplings =
                    vegetationService.ExportSaplingProgress();
                var saplingsOut = new VxlwSaplingProgress[saplings.Count];
                for (int i = 0; i < saplings.Count; i++)
                {
                    (BlockPosition position, int accumulatedTicks) = saplings[i];
                    saplingsOut[i] = new VxlwSaplingProgress
                    {
                        X = position.X, Y = position.Y, Z = position.Z,
                        AccumulatedTicks = accumulatedTicks
                    };
                }
                extras.Saplings = saplingsOut;

                IReadOnlyList<VegetationService.WildRegrowthMarker> wild = vegetationService.ExportWildRegrowth();
                var wildOut = new List<VxlwWildRegrowthMarker>(wild.Count);
                foreach (VegetationService.WildRegrowthMarker marker in wild)
                {
                    if (Registry == null || !Registry.TryGet(marker.BlockId, out BlockDefinition def))
                        continue;

                    wildOut.Add(new VxlwWildRegrowthMarker
                    {
                        CanonicalId = def.CanonicalId,
                        X = marker.Position.X, Y = marker.Position.Y, Z = marker.Position.Z,
                        RegrowAfterTick = marker.RegrowAfterTick,
                        AttemptsLeft = marker.AttemptsLeft
                    });
                }
                extras.WildRegrowth = wildOut.ToArray();
            }

            if (farmingService != null)
            {
                IReadOnlyList<(BlockPosition position, int accumulatedTicks)> regrowth =
                    farmingService.ExportBerrybushRegrowth();
                var regrowthOut = new VxlwBerrybushRegrowth[regrowth.Count];
                for (int i = 0; i < regrowth.Count; i++)
                {
                    (BlockPosition position, int accumulatedTicks) = regrowth[i];
                    regrowthOut[i] = new VxlwBerrybushRegrowth
                    {
                        X = position.X, Y = position.Y, Z = position.Z,
                        AccumulatedTicks = accumulatedTicks
                    };
                }
                extras.BerrybushRegrowth = regrowthOut;
            }
        }

        // Restores the world-owned simulation state from a loaded save: weather machine position
        // (state + ticks + RNG) and the vegetation/farming queues. Call after the world has been
        // initialized and saved block deltas applied — the queues validate against world blocks.
        public void RestoreSimulationState(WorldSaveData data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            if (!data.Calendar.IsValid) throw new ArgumentException("Invalid calendar.", nameof(data));
            pendingCalendar = data.Calendar;
            if (World != null)
            {
                World.Calendar = data.Calendar.Kind;
                World.Difficulty = Enum.TryParse(data.Difficulty, true, out WorldDifficulty difficulty) &&
                    Enum.IsDefined(typeof(WorldDifficulty), difficulty) ? difficulty : WorldDifficulty.Normal;
            }

            WeatherState weatherState = WeatherState.Clear;
            if (!string.IsNullOrEmpty(data.WeatherState))
                Enum.TryParse(data.WeatherState, ignoreCase: true, out weatherState);
            RestoreWeatherSyncState(new WeatherSyncState(weatherState, data.WeatherTicksInState, data.WeatherRngState));

            if (vegetationService != null)
            {
                if (data.Saplings != null)
                {
                    var saplings = new List<(BlockPosition, int)>(data.Saplings.Length);
                    foreach (VxlwSaplingProgress entry in data.Saplings)
                        saplings.Add((new BlockPosition(entry.X, entry.Y, entry.Z), entry.AccumulatedTicks));
                    vegetationService.RestoreSaplingProgress(saplings);
                }

                if (data.WildRegrowth != null)
                {
                    var markers = new List<VegetationService.WildRegrowthMarker>(data.WildRegrowth.Length);
                    foreach (VxlwWildRegrowthMarker entry in data.WildRegrowth)
                    {
                        // Markers whose canonical block no longer resolves are dropped (unreleased:
                        // no legacy fallbacks).
                        if (Registry == null || !Registry.TryGetByCanonicalId(entry.CanonicalId, out BlockDefinition def))
                            continue;

                        markers.Add(new VegetationService.WildRegrowthMarker(
                            def.Id,
                            new BlockPosition(entry.X, entry.Y, entry.Z),
                            entry.RegrowAfterTick,
                            entry.AttemptsLeft));
                    }
                    vegetationService.RestoreWildRegrowth(markers);
                }
            }

            if (farmingService != null && data.BerrybushRegrowth != null)
            {
                var regrowth = new List<(BlockPosition, int)>(data.BerrybushRegrowth.Length);
                foreach (VxlwBerrybushRegrowth entry in data.BerrybushRegrowth)
                    regrowth.Add((new BlockPosition(entry.X, entry.Y, entry.Z), entry.AccumulatedTicks));
                farmingService.RestoreBerrybushRegrowth(regrowth);
            }
        }

        public void InitializeDefaultWorld()
        {
            InitializeGeneratedWorld(CreateDefaultGeneratedWorld());
        }

        public void InitializeGeneratedWorld(
            BlockRegistry registry,
            WorldGenerationSettings settings,
            VoxelWorld world,
            CreativeWorldGenerationPreset generationPreset,
            IReadOnlyList<StructureContainerLoot> containerLoot = null, WorldSites sites = null,
            bool deferInitialRendererRebuild = false)
        {
            InitializeGeneratedWorld(new GeneratedCreativeWorld(registry, settings, world, generationPreset, containerLoot, sites),
                deferInitialRendererRebuild: deferInitialRendererRebuild);
        }

        public void InitializeGeneratedWorld(
            GeneratedCreativeWorld generatedWorld,
            MultiplayerChunkAuthoritySync authoritySyncOverride = null,
            bool deferInitialRendererRebuild = false)
        {
            if (generatedWorld.Registry == null)
                throw new ArgumentException("Generated world requires a block registry.", nameof(generatedWorld));
            if (generatedWorld.Settings == null)
                throw new ArgumentException("Generated world requires generation settings.", nameof(generatedWorld));
            if (generatedWorld.World == null)
                throw new ArgumentException("Generated world requires voxel data.", nameof(generatedWorld));

            Registry = generatedWorld.Registry;
            WorldGenerationSettings settings = generatedWorld.Settings;
            Settings = settings;
            GenerationPreset = generatedWorld.GenerationPreset;
            World = generatedWorld.World;
            Sites = generatedWorld.Sites;
            pendingContainerLoot = generatedWorld.ContainerLoot;
            ConfigureWorldRuntime(settings, authoritySyncOverride, deferInitialRendererRebuild);

            // ConfigureWorldRuntime queues the full world rebuild; eagerly bake the spawn
            // neighbourhood so the rig lands on visible, collidable ground before it is positioned.
            if (settings != null)
                Presentation?.RebuildSpawnRegion(settings.SpawnPosition);

            Presentation?.PositionRigAtSpawn(settings.SpawnPosition);
        }

        public void ConfigureAuthoritySync(MultiplayerChunkAuthoritySync sync)
        {
            if (authoritySync == sync)
                return;

            authoritySync = sync;

            if (World != null && Registry != null)
                Presentation?.ConfigureAuthority(sync);
        }

        void ConfigureWorldRuntime(
            WorldGenerationSettings settings,
            MultiplayerChunkAuthoritySync authoritySyncOverride = null,
            bool deferInitialRendererRebuild = false)
        {
            if (World == null)
                throw new InvalidOperationException("Creative world runtime requires voxel data.");

            // Built before the presentation is configured so the renderer shares this instance
            // rather than constructing a second map that could drift from the simulation's.
            SkyLight = new VoxelSkyLightMap(World, Registry);
            emitters = null;
            npcLightRays = null;
            ConfigureFrontier(settings);

            ResolvePresentation();

            if (authoritySyncOverride != null)
                authoritySync = authoritySyncOverride;

            // Presentation first: it ensures the scene sun, which is what currently owns the
            // WorldTimeClock that ConfigureEnvironmentServices looks for.
            Presentation?.ConfigureForWorld(
                World,
                Registry,
                SkyLight,
                settings,
                TextureSet,
                authoritySync,
                deferInitialRendererRebuild);

            ConfigureEnvironmentServices(settings);
        }

        // Finds the presentation component on this GameObject, if the build has one at all.
        // Always rescans: a world root built in code may gain its presentation after the manager.
        void ResolvePresentation()
        {
            presentationResolved = true;

            foreach (Component component in GetComponents<Component>())
            {
                if (component is not IWorldPresentation candidate)
                    continue;

                presentation = candidate;
                presentationBehaviour = component as MonoBehaviour;
                return;
            }

            presentation = null;
            presentationBehaviour = null;
        }

        void ConfigureEnvironmentServices(WorldGenerationSettings settings)
        {
            if (worldTimeClock != null)
                worldTimeClock.Ticked -= OnWorldTick;

            // The flow sim is bound to the world it was configured on; drop it now so a stale
            // instance never reacts to the replacement world's edits (it is recreated at the end
            // of this method once the clock is known).
            weatherService = null;
            vegetationService = null;
            farmingService = null;
            fluidFlowService = null;

            // Same reasoning, and cleared here rather than beside its rebuild below because the
            // rebuild sits under the `worldTimeClock == null` early return: reconfiguring into a
            // different world in a clock-less scene would otherwise keep answering biome queries
            // from the previous world's seed and height. SurvivalBiomeResolver.SurfaceHeight does
            // no bounds checking, so that failure is silently plausible rather than loud.
            biomeResolver = null;

            // Unsubscribe from the world we actually subscribed to — `World` may already point at a
            // replacement (e.g. a multiplayer regeneration), and unsubscribing from the new instance
            // would leak the old world's handler.
            if (subscribedWorld != null)
            {
                subscribedWorld.BlockChanged -= OnBlockChanged;
                subscribedWorld = null;
            }

            // Build container contents (structure loot crates) from generation loot. Done before the
            // WorldTimeClock check so containers exist even in scenes/tests without a clock.
            BuildContainerStore();

            // Subscribe block-change tracking before the clock gate: container auto-loot and
            // sapling/crop tracking must work even in scenes without a WorldTimeClock.
            if (World != null)
            {
                World.BlockChanged += OnBlockChanged;
                subscribedWorld = World;
            }

            worldTimeClock = Presentation?.LightingClock;
            if (worldTimeClock == null)
                worldTimeClock = GetComponent<WorldTimeClock>();
            if (worldTimeClock == null)
                worldTimeClock = BlockiverseSceneLookup.Find<WorldTimeClock>();
            if (worldTimeClock == null)
                return;

            uint seed = settings != null ? (uint)settings.Seed : 1u;
            weatherService    = new WeatherService(seed);
            vegetationService = new VegetationService();
            farmingService    = new FarmingService();

            // Crop growth rolls must be a pure function of synced state (world seed + world clock):
            // environmental mutations are never broadcast, so host and clients simulate in lockstep.
            farmingService.ConfigureDeterministicGrowth(settings != null ? settings.Seed : World.Seed);

            // Wire biome-aware sapling growth for survival terrain worlds, and keep the resolver for
            // biome-aware environment queries (§6.1 base temperatures). The resolver is a pure
            // function of (seed, worldHeight), so host and late-joining clients (which receive the
            // seed in the generation snapshot) resolve identical biomes and stay in growth lockstep.
            // Only the survival terrain preset has biomes; flat/void worlds keep the null resolver
            // cleared at the top of this method and fall back to the temperate default.
            if (settings != null && World != null && GenerationPreset != CreativeWorldGenerationPreset.FlatCreative)
            {
                biomeResolver = new SurvivalBiomeResolver(settings.Seed, World.Bounds.Height);
                // The seed rides along because Windbranch bends downwind and the wind is
                // seed-derived: a sapling maturing on a highland ridge has to bend the same way as
                // the wild trees generated around it.
                vegetationService.Configure(biomeResolver.BiomeIndexAt, settings.Seed);
            }

            vegetationService.ScanAndTrackSaplings(World);
            farmingService.ScanAndTrackCrops(World);
            worldTimeClock.Ticked += OnWorldTick;

            // Apply any environment state received before the services existed (message ordering).
            if (pendingWeatherSync.HasValue)
            {
                weatherService.RestoreState(pendingWeatherSync.Value.State, pendingWeatherSync.Value.Ticks, pendingWeatherSync.Value.RngState);
                pendingWeatherSync = null;
            }

            worldTimeClock.ResetForWorld(pendingWorldTimeTicks ?? 0L);
            if (pendingWorldTimeTicks.HasValue && pendingCalendar.HasValue)
                worldTimeClock.RestoreCalendar(pendingCalendar.Value, pendingWorldTimeTicks.Value);
            pendingCalendar = null;
            pendingWorldTimeTicks = null;
            World.Calendar = worldTimeClock.Calendar;

            fluidFlowService = new FluidFlowService();
            int flowCapacity = frontier == null ? 0 : FrontierStreamer.ViewColumns * World.ChunkSize;
            fluidFlowService.Configure(World, settings != null ? settings.Seed : World.Seed, CurrentWorldTick, flowCapacity);
        }

        void OnBlockChanged(BlockChange change)
        {
            if (Presentation == null) emitters?.ApplyChange(change);
            // The renderer's rebuild queue applies edits to the sky map whenever a presentation
            // exists. With none — a dedicated server — nothing else would, and crop growth reads
            // it. Applied ONLY in that case: a double apply would hand the rebuild queue a wrong
            // previousTop/newTop verdict and silently under-invalidate lighting.
            if (SkyLight != null && Presentation == null)
                SkyLight.ApplyChange(change, out _, out _);

            // ADR 0013: frontier columns are simulated by the host alone and replicated.
            // Unity's != null, not ?.: a sync destroyed with its session must not be called.
            if (!World.Bounds.Contains(change.Position) && authoritySync != null)
                authoritySync.BroadcastFrontierChange(change);
            else if (authoritySync != null && change.PreviousBlock == BlockRegistry.Lantern &&
                change.NewBlock == BlockRegistry.Lantern)
                authoritySync.BroadcastLanternState(change);

            BlockId b = change.NewBlock;

            // Fluid simulation reacts to every edit: placed/removed fluids and new openings
            // activate the affected cells (a no-op for changes far from any fluid).
            fluidFlowService?.OnBlockChanged(World, change);

            if (b == BlockRegistry.Sapling || b == BlockRegistry.Sapling_S1 || b == BlockRegistry.Sapling_S2)
                vegetationService?.TrackSapling(change.Position);
            // Only a crop NEWLY appearing at a position re-anchors growth (planting/replanting).
            // A crop→crop change is FarmingService's own stage advance; re-anchoring there would
            // reset the interval anchor and silently skip the next growth roll after each advance.
            if (FarmingService.IsCropBlock(b) && !FarmingService.IsCropBlock(change.PreviousBlock))
                farmingService?.TrackCrop(change.Position);

            // Keep the leaf-decay candidate set current: newly placed Leafmoss must be checked,
            // and removing a log may orphan the leaves around it.
            if (b == BlockRegistry.Leafmoss)
                vegetationService?.MarkLeafDecayCandidate(change.Position);
            if (VegetationService.IsLeafSupportBlock(change.PreviousBlock) && !VegetationService.IsLeafSupportBlock(b))
                vegetationService?.MarkLeafDecayCandidates(World, change.Position);

            // Harvesting a berrybush (cleared to air) queues it to regrow after two game days (§3).
            // Berrybush is owned by FarmingService (it replants a fresh stage-0 bush and tracks its
            // growth); the wild-regrowth queue below handles the other wild plants so the two paths
            // never both fire for the same block.
            if (b == BlockRegistry.Air && FarmingService.IsBerrybushStage(change.PreviousBlock))
                farmingService?.OnBlockHarvested(change.PreviousBlock, change.Position);
            else if (b == BlockRegistry.Air && IsWildRegrowthPlant(change.PreviousBlock))
                vegetationService?.MarkWildHarvest(change.PreviousBlock, change.Position, CurrentWorldTick, World.Calendar);

            // A container block that is removed (broken, or replaced by a loaded save delta): deposit
            // its contents into the active player inventory (best effort) then drop the store entry so
            // the store stays consistent with the world. Auto-loot is skipped while applying a save,
            // and only the world-owning peer (offline/host) may grant loot — on clients this handler
            // also fires for replicated deltas, where granting locally would duplicate items that the
            // host has already attributed to the breaking player (see ProcessHostHarvest).
            if (ContainerInventoryStore.IsContainerBlock(change.PreviousBlock) && change.PreviousBlock != b && containerStore != null)
            {
                bool ownsWorld = authoritySync == null || authoritySync.CurrentBoundary.CanCommitMutations;
                Inventory lootDestination = ActivePlayerInventory;
                if (ownsWorld && !suppressContainerAutoLoot && lootDestination != null)
                    TryLootContainerInto(change.Position, lootDestination);
                containerStore.Remove(change.Position);
            }
            if (b == BlockRegistry.Air && !suppressContainerAutoLoot && !FluidBlocks.IsFluid(change.PreviousBlock))
                SettleFinds(change.Position);
        }

        // Replay the same support edit on every base-world replica. Frontier
        // changes come from the host, including both endpoints of the fall.
        void SettleFinds(BlockPosition hole)
        {
            if (!World.Bounds.Contains(hole) && authoritySync != null && !authoritySync.CurrentBoundary.CanCommitMutations)
                return;
            var top = new BlockPosition(hole.X, hole.Y + 1, hole.Z);
            if (!World.Contains(top)) return;
            BlockId id = World.GetBlock(top);
            if (id != BlockRegistry.SurfacePebbles && id != BlockRegistry.FlintyShingle &&
                id != BlockRegistry.ResinKnot && id != BlockRegistry.BrightsaltCrust &&
                id != BlockRegistry.ShellgritBed) return;

            var landing = hole;
            while (landing.Y > 0)
            {
                var below = new BlockPosition(hole.X, landing.Y - 1, hole.Z);
                if (World.GetBlock(below) != BlockRegistry.Air) break;
                landing = below;
            }
            int state = World.GetBlockState(top);
            World.SetBlock(landing, id, true, state);
            World.SetBlock(top, BlockRegistry.Air);
        }

        // Wild (non-cultivated) plants that the vegetation service restores after a regrow delay.
        // Berrybush is intentionally excluded — FarmingService owns its regrowth.
        static bool IsWildRegrowthPlant(BlockId block) =>
            block == BlockRegistry.GrainStalk || block == BlockRegistry.Reedgrass || block == BlockRegistry.Thornbrush;

        // Blocks that carry per-position container contents.
        long CurrentWorldTick => worldTimeClock != null ? worldTimeClock.TotalElapsedTicks : 0L;

        // ── Container contents (structure loot crates) ───────────────────────

        ItemRegistry ContainerItemRegistry => containerItemRegistry ??= ItemRegistry.Default;

        void BuildContainerStore()
        {
            containerStore = new ContainerInventoryStore(ContainerItemRegistry);

            if (pendingContainerLoot != null)
            {
                foreach (StructureContainerLoot loot in pendingContainerLoot)
                {
                    if (loot?.Items == null)
                        continue;
                    var stacks = new List<(string, int)>(loot.Items.Count);
                    foreach (ContainerLootItem item in loot.Items)
                        stacks.Add((item.ItemId, item.Count));
                    containerStore.Populate(loot.Position, stacks);
                }
            }

            pendingContainerLoot = null;
        }

        // The container contents store (structure loot crates). May be null before a world is loaded.
        public ContainerInventoryStore ContainerStore => containerStore;
        public ContainerInventoryStore GetOrCreateContainerStore()
        {
            containerStore ??= new ContainerInventoryStore(ContainerItemRegistry);
            return containerStore;
        }

        // The survival session can replace LocalInventory when its client id changes.
        // Read that property at the moment of looting, only from this world's bound session.
        public Inventory ActivePlayerInventory =>
            activePlayerInventory ?? ResolveLocalSurvivalInventory();

        public void SetActivePlayerInventory(Inventory inventory) => activePlayerInventory = inventory;

        [SerializeField] MultiplayerSurvivalSync survivalSyncForLoot;
        // NGO can move the session into DontDestroyOnLoad. Actors must use
        // this world's binding, even when its owner is in a different scene.
        public MultiplayerSurvivalSync SurvivalSession => survivalSyncForLoot;

        Inventory ResolveLocalSurvivalInventory() =>
            survivalSyncForLoot != null ? survivalSyncForLoot.LocalInventory : null;

        void IMultiplayerWorldContext.BindLootRecipient(MultiplayerSurvivalSync sync) =>
            survivalSyncForLoot = sync;

        void IMultiplayerWorldContext.ReleaseLootRecipient(MultiplayerSurvivalSync sync)
        {
            if (ReferenceEquals(survivalSyncForLoot, sync))
                survivalSyncForLoot = null;
        }

        // Persistence sets this while applying a save so loaded crate-removal deltas don't dump loot
        // into the player; cleared once the saved container store has been restored.
        public bool SuppressContainerAutoLoot
        {
            get => suppressContainerAutoLoot;
            set => suppressContainerAutoLoot = value;
        }

        // Moves all contents from the container at a position into the target inventory. Returns true
        // when the container was fully emptied. Safe to call on a position with no container. Used by
        // the break-to-loot path. Open storage views use the host's ContainerStore.
        // Fires when a broken container's contents were granted to the active player (feedback
        // layers play the open/pickup cues from it).
        public event Action<BlockPosition> ContainerLooted;

        public bool TryLootContainerInto(BlockPosition position, Inventory target)
        {
            if (containerStore == null || target == null)
                return false;
            if (!containerStore.Contains(position))
                return false;

            bool looted = containerStore.TransferAllInto(position, target);
            if (looted)
                ContainerLooted?.Invoke(position);
            return looted;
        }

        public void NotifyContainerLooted(BlockPosition position)
        {
            ContainerLooted?.Invoke(position);
        }

        // Replaces the live container store with saved contents on load (saved state is authoritative
        // over regenerated loot, so emptied crates stay empty across reloads).
        public void RestoreContainerStore(IEnumerable<(BlockPosition position, IEnumerable<ItemStack> items)> savedContainers)
        {
            containerStore = new ContainerInventoryStore(ContainerItemRegistry);
            if (savedContainers == null)
                return;

            foreach ((BlockPosition position, IEnumerable<ItemStack> items) in savedContainers)
            {
                // Earlier saves stored compact lists. More than 24 entries identify
                // a death cache even if the old writer omitted its empty slots.
                var slots = items as IReadOnlyList<ItemStack> ??
                    (items != null ? new List<ItemStack>(items) : Array.Empty<ItemStack>());
                // ADR 0013: a frontier container's column is not loaded yet, but every frontier
                // container was placed by a player, so its block is in the recorded edits.
                BlockId block = World != null && World.TryGetKnownBlock(position, out BlockId known) ? known : BlockRegistry.Air;
                int capacity = ContainerInventoryStore.SlotCountFor(block);
                if (capacity == 0)
                    capacity = ContainerInventoryStore.DefaultContainerSlotCount;
                if (capacity == ContainerInventoryStore.DefaultContainerSlotCount && slots.Count > capacity)
                    capacity = Inventory.DefaultSlotCount;
                // Keep every existing slot when an older save used a larger storage layout.
                int size = Math.Max(slots.Count, capacity);
                var container = new Inventory(ContainerItemRegistry, size, hotbarSlotCount: 0);
                for (int i = 0; i < slots.Count; i++)
                    container.SetSlot(i, slots[i]);
                containerStore.Set(position, container);
            }
        }

        static readonly Unity.Profiling.ProfilerMarker TickMarker = new("Blockiverse.World.Tick");
        static readonly Unity.Profiling.ProfilerMarker CropGrowthMarker = new("Blockiverse.World.CropGrowth");
        static readonly Unity.Profiling.ProfilerMarker LeafDecayMarker = new("Blockiverse.World.LeafDecay");
        Func<BlockPosition, int> cropLightReader;

        void OnWorldTick(int ticks)
        {
            using var sample = TickMarker.Auto();
            weatherService?.Tick(ticks);
            if (World != null)
            {
                // A client mirrors the host's frontier instead of simulating it (ADR 0013).
                World.SimulatesFrontier = authoritySync == null || authoritySync.CurrentBoundary.CanCommitMutations;
                Presentation?.SetSimulating(true);
                try
                {
                    using (LeafDecayMarker.Auto()) vegetationService?.TickLeafDecay(World, ticks);
                    vegetationService?.TickSapling(World, ticks);
                    vegetationService?.TickWildRegrowth(World, CurrentWorldTick);
                    using (CropGrowthMarker.Auto())
                        farmingService?.TickGrowth(World, CurrentWorldTick, cropLightReader ??= ResolveCropLight);
                    farmingService?.TickRegrowth(World, ticks);
                    fluidFlowService?.Tick(World, CurrentWorldTick);
                }
                finally { Presentation?.SetSimulating(false); }
                // These changes only mark chunks. The renderer draws them from its own frame update.
            }
        }

        int ResolveCropLight(BlockPosition cropPosition)
        {
            BlockRegistry registry = Registry ?? BlockRegistry.Default;
            float sky = VoxelLightSampler.SampleSkyExposure(World, registry, cropPosition,
                skyLight: SkyLight, simulation: true);
            return WithLocalLight(cropPosition, Mathf.RoundToInt(Mathf.Clamp01(sky) * LightSources.GameplayMax), true);
        }

        void OnDestroy()
        {
            DisposeFrontier();
            if (worldTimeClock != null)
                worldTimeClock.Ticked -= OnWorldTick;
            if (subscribedWorld != null)
            {
                subscribedWorld.BlockChanged -= OnBlockChanged;
                subscribedWorld = null;
            }
        }

        public static GeneratedCreativeWorld CreateDefaultGeneratedWorld(int seed = 6401)
        {
            return WorldSaveGeneration.GenerateDefaultWorld(seed);
        }

        void Awake()
        {
            if (initializeDefaultWorldOnAwake && World == null)
                InitializeDefaultWorld();
        }
    }
}
