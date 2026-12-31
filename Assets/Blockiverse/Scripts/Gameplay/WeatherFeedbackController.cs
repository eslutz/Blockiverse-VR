using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using Blockiverse.Networking;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // When thunder arrives, how loud, and which clip -- all from the strike's distance.
    //
    // Pure statics beside the controller, following BlockiverseMusicScheduling, so the three
    // decisions that make distance audible can be pinned in EditMode without an AudioSource.
    public static class BlockiverseThunderScheduling
    {
        // Deliberately ~10x slower than the real 343 m/s. Over a 96-block strike ring, honest
        // propagation peaks at 0.28 s, which no player perceives as a delay at all; at 34 the same
        // strike lands 2.8 s after the flash, which is the whole cue. voxel_world_environment_effects.md
        // section 10.5 is the source of this constant, and the reason it is not physical is
        // recorded there so it does not get "fixed" later.
        public const float SoundBlocksPerSecond = 34.0f;

        // Where thunder falls silent. The ruleset's original 256 was written for a world where
        // strikes could be that far away; against the 96-block ring it left the most distant
        // thunder still playing at 62%, flattening the exact distinction this is building. 128
        // puts the ring's outer edge at ~0.25.
        public const float SilenceDistanceBlocks = 128.0f;

        // Past this a strike gets the far clip. Roughly the middle of the ring.
        public const float NearThunderDistanceBlocks = 40.0f;

        public static float ResolveDelaySeconds(float distanceBlocks) =>
            Mathf.Max(distanceBlocks, 0.0f) / SoundBlocksPerSecond;

        public static float ResolveVolumeScale(float distanceBlocks) =>
            Mathf.Clamp01(1.0f - Mathf.Max(distanceBlocks, 0.0f) / SilenceDistanceBlocks);

        public static BlockiverseAudioCue SelectThunderCue(float distanceBlocks) =>
            distanceBlocks <= NearThunderDistanceBlocks
                ? BlockiverseAudioCue.ThunderNear
                : BlockiverseAudioCue.ThunderFar;
    }

    // Drives the authored weather/ambience audio loops and weather VFX from the live weather
    // simulation: rain/snow loops and particles chosen from what is falling at the player's own
    // cell (WeatherService.PrecipitationKind, so the same storm is rain in the valley and snow on
    // the peak), thunder one-shots + lightning flashes during storms, fog wisps, day/night/cave
    // ambience, and the campfire loop at the nearest lit campfire. Pure presentation on a coarse
    // poll — it reads the environment and never mutates it.
    [DisallowMultipleComponent]
    public sealed class WeatherFeedbackController : MonoBehaviour
    {
        const float PollIntervalSeconds = .2f;
        const float FogVfxIntervalSeconds = 2.5f;
        const int MaxPendingThunder = 8;
        // Midpoint between light and heavy precipitation.
        const float HeavyPrecipitationIntensity = 0.5f;
        // Distinct from every other DeterministicHash consumer, so a bolt's shape cannot correlate
        // with terrain or structure rolls at the same column.
        const int LightningBoltSalt = 0x6017;

        [SerializeField] CreativeWorldManager worldManager;
        SceneBinding<CreativeWorldManager> worldBinding;
        [SerializeField] BlockiverseAudioCuePlayer audioCuePlayer;
        SceneBinding<BlockiverseAudioCuePlayer> audioBinding;
        [SerializeField] BlockiverseVfxCuePlayer vfxCuePlayer;
        SceneBinding<BlockiverseVfxCuePlayer> vfxBinding;
        [SerializeField] EnvironmentDynamicsController environmentDynamics;
        SceneBinding<EnvironmentDynamicsController> dynamicsBinding;
        [SerializeField] Shader lightningShader;

        public Shader LightningShader => lightningShader;

        static readonly BlockiverseAudioCue[] EnvironmentLoops =
        {
            BlockiverseAudioCue.RainLightLoop, BlockiverseAudioCue.RainHeavyLoop, BlockiverseAudioCue.SnowWindLoop,
            BlockiverseAudioCue.DayAmbienceLoop, BlockiverseAudioCue.NightAmbienceLoop, BlockiverseAudioCue.CaveAmbienceLoop,
            BlockiverseAudioCue.WindLoop, BlockiverseAudioCue.CampfireLoop, BlockiverseAudioCue.TorchLoop
        };

        float nextPollTime;
        float nextFogVfxTime;
        float nextThunderTime;
        float nextVisualStrike;
        float nextQuench;
        WeatherState lastWeatherState;
        VoxelWorld activeWorld;
        Transform viewer;
        EnvironmentState local;
        WeatherExposure exposure;
        bool reduced;
        bool flashAllowed;
        bool wasInGameplay;
        bool paused;
        BlockiverseAudioCue? activePrecipitationLoop;
        BlockiverseAudioCue? activeAmbienceLoop;
        EnvironmentDynamicsController subscribedEnvironmentDynamics;
        [SerializeField] BlockiverseLightingCycleController lightingCycle;
        SceneBinding<BlockiverseLightingCycleController> lightingBinding;
        LightningBoltView boltView;
        BlockiverseWeatherVolume weatherVolume;
        BlockiverseLocalAtmosphere atmosphere;
        FixtureFlames sprites;
        readonly List<BlockPosition> smokeSources = new(HearthSmokeVolume.MaxSources);
        readonly HearthSmokeVolume smoke = new();
        readonly CascadeFeedback cascades = new();
        readonly List<PendingThunder> pendingThunder = new(MaxPendingThunder);
        static readonly Unity.Profiling.ProfilerMarker StrikeMarker = new("Blockiverse.Weather.LightningStrike");

        public WeatherExposure Exposure => exposure;

        bool HasVisuals => vfxCuePlayer != null && vfxCuePlayer.isActiveAndEnabled;
        bool HasAudio => audioCuePlayer != null && audioCuePlayer.isActiveAndEnabled;
        bool IsDay => worldManager == null || worldManager.WorldTimeClock == null ||
            WorldTimeClock.IsDay(worldManager.WorldTimeClock.NormalizedTime);

        // Explicit wiring, following the Configure methods on the other feedback components.
        // Scene lookup still fills in whatever is left null, but a caller that already knows its
        // dependencies should not have to hope BlockiverseSceneLookup returns the same instance --
        // with a Boot scene loaded alongside, it may not.
        public void Configure(
            BlockiverseAudioCuePlayer audio,
            BlockiverseVfxCuePlayer vfx = null,
            CreativeWorldManager manager = null,
            Shader boltShader = null)
        {
            if ((audio != null && audio != audioCuePlayer) || (vfx != null && vfx != vfxCuePlayer) ||
                (manager != null && manager != worldManager))
                StopLoops();
            if (audio != null)
                audioBinding.Assign(ref audioCuePlayer, audio);
            if (vfx != null)
                vfxBinding.Assign(ref vfxCuePlayer, vfx);
            if (manager != null)
                worldBinding.Assign(ref worldManager, manager);
            if (boltShader != null)
                lightningShader = boltShader;
        }

        void OnEnable()
        {
            nextPollTime = 0f;
            DiscoverDependencies();
        }

        void OnDisable()
        {
            UnsubscribeLightningStrikes();
            StopLoops();
        }

        void OnDestroy()
        {
            DestroyRuntimeChild(sprites != null ? sprites.gameObject : null);
            DestroyRuntimeChild(atmosphere != null ? atmosphere.gameObject : null);
            DestroyRuntimeChild(weatherVolume != null ? weatherVolume.gameObject : null);
            DestroyRuntimeChild(boltView != null ? boltView.gameObject : null);
            weatherVolume = null;
            boltView = null;
        }

        static void DestroyRuntimeChild(GameObject host)
        {
            if (host == null)
                return;

            if (Application.isPlaying)
                Destroy(host);
            else
                DestroyImmediate(host);
        }

        void Update()
        {
            if (BlockiverseRuntimeState.InTitleWorld)
            {
                // A clap can still be playing after the last queued arrival.
                if (wasInGameplay || activeWorld != null || pendingThunder.Count != 0 || flashAllowed)
                    StopLoops();
                wasInGameplay = false;
                nextPollTime = 0f;
                return;
            }
            wasInGameplay = true;

            if (activeWorld != null && (worldManager == null || activeWorld != worldManager.World ||
                viewer == null || !viewer.gameObject.activeInHierarchy))
                StopLoops();

            if (BlockiverseRuntimeState.IsGamePaused)
            {
                // Retain continuous sources and particle positions. A delayed
                // strike cannot play out of context after the player resumes.
                if (!paused) CancelTransients();
                paused = true;
                return;
            }
            paused = false;

            if (Time.time >= nextPollTime)
            {
                nextPollTime = Time.time + PollIntervalSeconds;
                Poll();
            }

            if (flashAllowed && (!HasVisuals || !vfxCuePlayer.AllowFlashEffects))
                CancelFlash();
            if (activeWorld != null && !exposure.IsSubmerged)
                cascades.Tick(Time.time, HasAudio ? audioCuePlayer : null, reduced || !HasVisuals ? null : atmosphere);
            TickPendingThunder();
        }

        void DiscoverDependencies()
        {
            if (!Application.isPlaying)
                return;

            worldBinding.Resolve(this, ref worldManager, FindObjectsInactive.Include);

            audioBinding.Resolve(this, ref audioCuePlayer);

            vfxBinding.Resolve(this, ref vfxCuePlayer);

            dynamicsBinding.Resolve(this, ref environmentDynamics, FindObjectsInactive.Include);

            lightingBinding.Resolve(this, ref lightingCycle, FindObjectsInactive.Include);

            SubscribeLightningStrikes();
        }

        void SubscribeLightningStrikes()
        {
            if (subscribedEnvironmentDynamics == environmentDynamics)
                return;

            UnsubscribeLightningStrikes();

            if (environmentDynamics == null)
                return;

            subscribedEnvironmentDynamics = environmentDynamics;
            subscribedEnvironmentDynamics.LightningStruck += OnLightningStruck;
        }

        void UnsubscribeLightningStrikes()
        {
            if (subscribedEnvironmentDynamics == null)
                return;

            subscribedEnvironmentDynamics.LightningStruck -= OnLightningStruck;
            subscribedEnvironmentDynamics = null;
        }

        void Poll()
        {
            DiscoverDependencies();
            if (worldManager == null || worldManager.World == null || !TryGetHeadTransform(out var head) ||
                !worldManager.TryEvaluateEnvironment(HeadCell(head.position), out var environment))
            {
                if (activeWorld != null)
                    StopLoops();
                return;
            }

            if (activeWorld != null && (activeWorld != worldManager.World || head != viewer))
                StopLoops();
            if (activeWorld == null)
            {
                activeWorld = worldManager.World;
                activeWorld.BlockChanged += OnBlockChanged;
            }
            if (viewer != head)
            {
                if (weatherVolume != null)
                    weatherVolume.SetViewer(head);
                if (boltView != null)
                    boltView.Configure(head);
            }
            viewer = head;
            local = environment;
            exposure = WeatherExposure.Sample(activeWorld, HeadCell(head.position), head.position);
            reduced = HasVisuals && vfxCuePlayer.ParticleIntensityScale < 1f;
            if (boltView == null && HasVisuals && vfxCuePlayer.AllowFlashEffects)
                EnsureBoltView().PrepareForViewer();
            if (lightingCycle != null)
                lightingCycle.SetLocalWeather(exposure.FogScale,
                    local.Precipitation == PrecipitationKind.Snow ? local.PrecipitationIntensity : 0f);

            UpdatePrecipitationLoop(local);
            UpdateAmbienceLoop();
            UpdateWeatherVolume();
            UpdateLocalAtmosphere();
            TickThunder(local.Weather);
            lastWeatherState = local.Weather;
        }

        BlockPosition HeadCell(Vector3 position) => HeadCell(worldManager.World, position);

        /// <summary>The cell weather is sampled at. Height is clamped to the world; X and Z are
        /// kept when that cell is loaded, so a player out in the frontier (ADR 0013) is sampled
        /// under their own roof, not at the nearest core edge. Otherwise they clamp to the core.</summary>
        public static BlockPosition HeadCell(VoxelWorld world, Vector3 position)
        {
            BlockPosition raw = CreativeInteractionController.ToBlockPosition(position);
            WorldBounds bounds = world.Bounds;
            var lifted = new BlockPosition(raw.X, Mathf.Clamp(raw.Y, 0, bounds.Height - 1), raw.Z);
            if (world.Contains(lifted)) return lifted;
            return new BlockPosition(
                Mathf.Clamp(raw.X, 0, bounds.Width - 1),
                lifted.Y,
                Mathf.Clamp(raw.Z, 0, bounds.Depth - 1));
        }

        // ── Precipitation cue selection (pure, EditMode-testable without a rig) ───────────

        // The audio loop for what is falling at the queried location, or null under a dry sky.
        // Driven by PrecipitationKind, not WeatherState: a rain state below freezing is heard as
        // snow, and all three snow states (plus any converted storm) collapse to the one snow
        // loop, exactly as the per-state mapping already did. Light vs. heavy stays a
        // weather-state distinction, expressed through the state-derived intensity, which
        // reproduces the old mapping bit-for-bit whenever no rain→snow conversion happens
        // (light rain 0.3 → light loop; heavy rain 0.7 and thunderstorm 1.0 → heavy loop).
        public static BlockiverseAudioCue? SelectPrecipitationLoop(EnvironmentState environment)
        {
            return environment.Precipitation switch
            {
                PrecipitationKind.Rain => environment.PrecipitationIntensity >= HeavyPrecipitationIntensity
                    ? BlockiverseAudioCue.RainHeavyLoop
                    : BlockiverseAudioCue.RainLightLoop,
                PrecipitationKind.Snow => BlockiverseAudioCue.SnowWindLoop,
                _ => null,
            };
        }

        // The scatter particle for what is falling at the queried location, or null when nothing
        // falls. Fog is deliberately absent here: fog is not precipitation, so fog wisps stay
        // keyed to WeatherState.Fog in TickPrecipitationVfx, exactly as before.
        public static BlockiverseVfxCue? SelectPrecipitationVfx(EnvironmentState environment)
        {
            return environment.Precipitation switch
            {
                PrecipitationKind.Rain => BlockiverseVfxCue.RainSplash,
                PrecipitationKind.Snow => BlockiverseVfxCue.SnowflakeDrift,
                _ => null,
            };
        }

        void UpdatePrecipitationLoop(EnvironmentState environment)
        {
            float level = Mathf.Lerp(.55f, 1f, environment.PrecipitationIntensity);
            var cue = SelectPrecipitationLoop(environment);
            float open = cue.HasValue && viewer != null
                ? exposure.AudibleOpening(activeWorld, HeadCell(viewer.position)) : 0f;
            float sheltered = exposure.Shelter == WeatherShelter.Roof ? .46f : exposure.OutdoorVolume;
            float cutoff = exposure.Shelter == WeatherShelter.Roof ? 2650f : exposure.OutdoorCutoffHz;
            SetLoop(ref activePrecipitationLoop, cue, Mathf.Lerp(sheltered, 1f, open) * level,
                Mathf.Lerp(cutoff, 22000f, open * open), weatherFront: true);
        }

        // Day birds and night insects belong in temperate vegetation.
        // Keep the drier or colder environments sparse, including in clear
        // weather when the ambient wind is the only remaining outdoor layer.
        public static float WildlifeLevel(TerrainBiome biome, float degreesC, bool daylight)
        {
            float habitat = biome switch
            {
                TerrainBiome.Wetland => 1f,
                TerrainBiome.Dunes => .14f,
                TerrainBiome.Tundra => .18f,
                TerrainBiome.Highlands => .40f,
                TerrainBiome.Drybrush => .46f,
                _ => .80f
            };
            float activity = daylight ? Mathf.Lerp(.3f, 1f, Mathf.InverseLerp(-3f, 12f, degreesC)) :
                Mathf.InverseLerp(2f, 13f, degreesC) * .72f;
            return habitat * activity;
        }

        void UpdateAmbienceLoop()
        {
            if (!HasAudio)
                return;

            bool cave = exposure.IsCave;
            bool audible = audioCuePlayer.FeedbackSettings != null &&
                audioCuePlayer.FeedbackSettings.WorldVolume > 0f && !exposure.IsSubmerged;
            BlockiverseAudioCue cue = cave ? BlockiverseAudioCue.CaveAmbienceLoop :
                IsDay ? BlockiverseAudioCue.DayAmbienceLoop : BlockiverseAudioCue.NightAmbienceLoop;
            float level = cave ? .80f : exposure.OutdoorVolume * (1f - .68f * local.PrecipitationIntensity);
            float cutoff = cave ? 22000f : Mathf.Min(exposure.OutdoorCutoffHz,
                Mathf.Lerp(22000f, 1900f, Mathf.Clamp01(local.FogDensity * 1.3f)));
            if (!cave && audible && level > 0f)
            {
                BlockPosition column = HeadCell(viewer.position);
                var biome = (TerrainBiome)worldManager.BiomeIndexAt(column.X, column.Z);
                level *= WildlifeLevel(biome, local.Temperature, IsDay);
                if (!IsDay)
                {
                    // The licensed insect bed is dense. Space its calls out.
                    level *= .76f + .16f * Mathf.Sin(Time.time * .78f) + .08f * Mathf.Sin(Time.time * 1.43f);
                    cutoff = Mathf.Min(cutoff, 8000f);
                }
            }
            SetLoop(ref activeAmbienceLoop, audible && level > 0f ? cue : null, level, cutoff);

            // The snow bed already carries wind. Never layer its source twice.
            float gust = 0f;
            if (audible && !cave && local.Precipitation != PrecipitationKind.Snow)
            {
                gust = Mathf.Max(Mathf.InverseLerp(.12f, 1f, local.CloudCoverage) * .36f, local.StormIntensity * .52f);
                ThermalEffect temperature = BlockiverseLocalAtmosphere.SelectTemperatureEffect(local, exposure, IsDay);
                if (temperature != ThermalEffect.None)
                    gust = Mathf.Max(gust, temperature == ThermalEffect.ColdBreath ? .38f : .22f);
                gust *= exposure.OutdoorVolume * (.84f + .16f * Mathf.Sin(Time.time * .63f));
            }
            audioCuePlayer.BlendLoop(BlockiverseAudioCue.WindLoop, gust, Mathf.Min(cutoff, 4200f));
        }

        void SetLoop(ref BlockiverseAudioCue? active, BlockiverseAudioCue? desired, float level, float cutoff,
            bool weatherFront = false)
        {
            if (!HasAudio)
                return;
            if (active.HasValue && active != desired)
                audioCuePlayer.BlendLoop(active.Value, 0f);
            if (desired.HasValue)
            {
                // A new front arrives gradually. A rain/snow change or a
                // return through a doorway instead follows the local crossfade.
                if (weatherFront && !active.HasValue && exposure.IsOpen)
                    audioCuePlayer.BlendLoop(desired.Value, level, cutoff, fadeInSeconds: 2.2f);
                else
                    audioCuePlayer.BlendLoop(desired.Value, level, cutoff);
            }
            active = desired;
        }

        void UpdateLocalAtmosphere()
        {
            smokeSources.Clear();
            Vector3? fire = null;
            Vector3? torch = null;
            Vector3? molten = null;
            Transform movingWick = null;
            if (sprites != null) sprites.ResetSources();
            if (worldManager.Presentation is BlockiverseWorldPresentation presentation &&
                presentation.Lights != null)
            {
                if (HasVisuals && vfxCuePlayer.Pool != null)
                {
                    if (sprites == null) sprites = new GameObject("Fixture flames").AddComponent<FixtureFlames>();
                    sprites.Configure(viewer, vfxCuePlayer.Pool.ParticleMaterial, reduced, presentation.Lights);
                }
                if (!exposure.IsSubmerged || (HasVisuals && sprites != null))
                    presentation.Lights.FindHeatSources(viewer.position, out fire, out torch, out molten,
                        HasVisuals && !exposure.IsSubmerged ? smokeSources : null, HasVisuals ? sprites : null);
                if (exposure.IsSubmerged) fire = torch = molten = null;
                else movingWick = presentation.Lights.MovingWick;
            }

            if (HasAudio)
            {
                audioCuePlayer.BlendLoop(BlockiverseAudioCue.CampfireLoop, fire.HasValue ? 1f : 0f,
                    worldPosition: fire.HasValue ? GlowwickLightManager.CampfireSoundPosition(fire.Value) : null);
                Vector3? audibleWick = torch;
                if (movingWick != null && (movingWick.position - viewer.position).sqrMagnitude <
                    (torch.HasValue ? (torch.Value - viewer.position).sqrMagnitude : 16f))
                    audibleWick = movingWick.position;
                audioCuePlayer.BlendLoop(BlockiverseAudioCue.TorchLoop, audibleWick.HasValue ? .7f : 0f, worldPosition: audibleWick);
            }

            if (exposure.IsSubmerged || !(HasAudio || (HasVisuals && !reduced)))
                cascades.Stop(audioCuePlayer);
            else
                cascades.Sample(activeWorld, viewer.position, molten, HasAudio ? audioCuePlayer : null);
            ThermalEffect temperature = BlockiverseLocalAtmosphere.SelectTemperatureEffect(local, exposure, IsDay);
            Vector3? steam = null;
            if (molten.HasValue && HasVisuals && !reduced && local.PrecipitationIntensity > 0f)
            {
                var cell = HeadCell(molten.Value);
                if (worldManager.TryEvaluateEnvironment(cell, out var hot) &&
                    hot.Precipitation == PrecipitationKind.Rain && WeatherExposure.Sample(activeWorld, cell).IsOpen)
                    steam = molten;
            }

            if (HasVisuals && (smokeSources.Count != 0 || smoke.Count != 0))
                smoke.Step(activeWorld, worldManager.SkyLight, smokeSources);
            if (sprites != null && HasVisuals && !exposure.IsSubmerged)
                for (int i = 0; i < smoke.FireCount; i++)
                    if (activeWorld.GetBlock(smoke.Fire(i)) == BlockRegistry.Fireplace)
                        sprites.AddHearth(smoke.Fire(i), HearthLayout.Connections(activeWorld, smoke.Fire(i),
                            BlockRegistry.Fireplace, true), smoke.FireRise(i));
            bool spray = !reduced && cascades.Impacts.Any;
            if (!HasVisuals || vfxCuePlayer.Pool == null || exposure.IsSubmerged ||
                (smoke.Count == 0 && !fire.HasValue && !torch.HasValue && movingWick == null && !steam.HasValue && !spray &&
                    (temperature == ThermalEffect.None || reduced) &&
                    (atmosphere == null || !atmosphere.Quenching || reduced)))
            {
                if (atmosphere != null && atmosphere.HasSources)
                    atmosphere.StopImmediately();
                return;
            }
            if (atmosphere == null)
                atmosphere = new GameObject("Local Atmosphere").AddComponent<BlockiverseLocalAtmosphere>();
            atmosphere.SetSources(viewer, vfxCuePlayer.Pool.ParticleMaterial, fire, torch, temperature,
                local.CloudCoverage * exposure.OutdoorVolume, reduced, steam, movingWick,
                torch.HasValue && activeWorld.GetBlock(HeadCell(torch.Value)) == BlockRegistry.SparkFlare,
                cascades.Impacts, worldManager.SkyLight, lightingCycle != null ? lightingCycle.Medium : null);
            bool enclosedFlame = fire.HasValue && activeWorld.GetBlock(HeadCell(fire.Value)) == BlockRegistry.Fireplace;
            atmosphere.RenderSmoke(smoke, vfxCuePlayer.Pool.ParticleMaterial, enclosedFlame);
        }

        // The simulation already converts an Emberflow source to Black Basalt.
        // Observe the same authoritative edit on the host and on replicas. The
        // event handler does no work for ordinary edits or unloaded worlds.
        void OnBlockChanged(BlockChange change)
        {
            if (change.NewBlock != change.PreviousBlock ||
                change.NewBlock == BlockRegistry.Fireplace &&
                FireplaceFuel.Lit(change.PreviousState) != FireplaceFuel.Lit(change.NewState))
                smoke.Invalidate();
            if (change.PreviousBlock != BlockRegistry.Emberflow || change.NewBlock != BlockRegistry.BlackBasalt ||
                viewer == null || activeWorld == null || worldManager == null || worldManager.World != activeWorld ||
                !BlockiverseRuntimeState.WorldRunning ||
                exposure.IsSubmerged || Time.time < nextQuench)
                return;
            var cell = change.Position;
            Vector3 point = new(cell.X + .5f, cell.Y + 1.02f, cell.Z + .5f);
            if ((viewer.position - point).sqrMagnitude >= 8f * 8f)
                return;
            // Bound simultaneous reactions in a spreading pool to one voice.
            nextQuench = Time.time + .75f;
            if (HasAudio)
                audioCuePlayer.PlayCueAt(BlockiverseAudioCue.Quench, point);
            if (!HasVisuals || vfxCuePlayer.ParticleIntensityScale < 1f || vfxCuePlayer.Pool == null)
                return;
            if (atmosphere == null)
                atmosphere = new GameObject("Local Atmosphere").AddComponent<BlockiverseLocalAtmosphere>();
            atmosphere.EmitQuench(point, vfxCuePlayer.Pool.ParticleMaterial);
        }

        void OnLightningStruck(BlockPosition strike)
        {
            using var marker = StrikeMarker.Auto();
            if (!BlockiverseRuntimeState.WorldRunning ||
                !TryGetHeadTransform(out Transform head))
                return;
            DiscoverDependencies();
            if (worldManager == null || worldManager.World == null)
                return;
            if (activeWorld != worldManager.World || viewer != head)
                Poll();

            Vector3 point = new(strike.X + .5f, strike.Y + 1f, strike.Z + .5f);
            float distance = Vector3.Distance(head.position, point);
            QueueThunder(distance);
            // Use the sky's cooldown for the emissive bolt and flash particles too.
            // Continue scheduling sound for each real strike, even during cooldown.
            if (!HasVisuals || !vfxCuePlayer.AllowFlashEffects || exposure.OutdoorVolume <= 0f ||
                Time.time < nextVisualStrike)
                return;
            nextVisualStrike = Time.time + BlockiverseLightingCycleController.MinimumFlashRetriggerSeconds;

            flashAllowed = true;
            if (lightingCycle != null)
                lightingCycle.PulseSkyFlash(LightningFlashSolver.DistanceStrength(distance) * exposure.OutdoorVolume);
            EnsureBoltView().Strike(point,
                seed: unchecked((int)DeterministicHash.Hash(0, strike.X, strike.Y, strike.Z, LightningBoltSalt)),
                distance, reducedParticles: vfxCuePlayer.ParticleIntensityScale < 1f);
            vfxCuePlayer.PlayCue(BlockiverseVfxCue.LightningFlash, point + Vector3.up * 6f);
            vfxCuePlayer.PlayCue(BlockiverseVfxCue.BlockChipBurst, point);
        }

        void CancelFlash()
        {
            flashAllowed = false;
            if (lightingCycle != null)
                lightingCycle.CancelSkyFlash();
            if (boltView != null)
                boltView.CancelStrike();
            if (vfxCuePlayer != null && vfxCuePlayer.Pool != null)
                vfxCuePlayer.Pool.StopEnvironment(flashOnly: true);
        }

        // Thunder is a global cue with distance-based delay. Apply shelter
        // when sound reaches the player, who may have moved since the flash.
        public void QueueThunder(float distance)
        {
            if (!float.IsFinite(distance) || distance >= BlockiverseThunderScheduling.SilenceDistanceBlocks ||
                !isActiveAndEnabled || !BlockiverseRuntimeState.WorldRunning)
                return;
            if (pendingThunder.Count >= MaxPendingThunder)
                pendingThunder.RemoveAt(0);
            nextThunderTime = Time.time + 9f;
            pendingThunder.Add(new PendingThunder(
                Time.time + BlockiverseThunderScheduling.ResolveDelaySeconds(distance),
                BlockiverseThunderScheduling.SelectThunderCue(distance),
                BlockiverseThunderScheduling.ResolveVolumeScale(distance)));
        }

        // How many thunder claps are still in flight. Exposed because "the clip never arrived" and
        // "the clip arrived instantly" look identical from outside otherwise.
        public int PendingThunderCount => pendingThunder.Count;

        void TickPendingThunder()
        {
            // Reverse iteration so removals cannot skip an entry, and every due cue fires on the
            // frame it comes due rather than one per frame.
            for (int i = pendingThunder.Count - 1; i >= 0; i--)
            {
                if (Time.time < pendingThunder[i].DueTime)
                    continue;

                if (HasAudio && exposure.OutdoorVolume > 0f)
                    audioCuePlayer.PlayCue(pendingThunder[i].Cue, pendingThunder[i].VolumeScale * exposure.OutdoorVolume);
                pendingThunder.RemoveAt(i);
            }
        }

        readonly struct PendingThunder
        {
            public readonly float DueTime;
            public readonly BlockiverseAudioCue Cue;
            public readonly float VolumeScale;

            public PendingThunder(float dueTime, BlockiverseAudioCue cue, float volumeScale)
            {
                DueTime = dueTime;
                Cue = cue;
                VolumeScale = volumeScale;
            }
        }

        void UpdateWeatherVolume()
        {
            if (!HasVisuals || exposure.IsSubmerged)
            {
                if (weatherVolume != null)
                    weatherVolume.StopImmediately();
                if (flashAllowed && exposure.OutdoorVolume <= 0f)
                    CancelFlash();
                return;
            }

            if (weatherVolume == null && local.Precipitation != PrecipitationKind.None)
            {
                weatherVolume = new GameObject("Weather Volume").AddComponent<BlockiverseWeatherVolume>();
                var pool = vfxCuePlayer.Pool;
                weatherVolume.Configure(viewer, pool != null ? pool.ParticleMaterial : null,
                    pool != null ? pool.RainSprite : null, pool != null ? pool.SnowSprite : null);
            }
            if (weatherVolume != null)
            {
                weatherVolume.BindColumns(worldManager.SkyLight, lightingCycle);
                weatherVolume.SetPrecipitation(local.Precipitation, local.PrecipitationIntensity, reduced,
                    .35f + 2.15f * local.StormIntensity);
            }

            if (exposure.IsOpen && local.Weather == WeatherState.Fog && !reduced && Time.time >= nextFogVfxTime)
            {
                nextFogVfxTime = Time.time + FogVfxIntervalSeconds;
                Vector3 point = viewer.position + new Vector3(Random.Range(-4f, 4f), Random.Range(.5f, 3f), Random.Range(-4f, 4f));
                vfxCuePlayer.PlayCue(BlockiverseVfxCue.FogWisp, point);
            }
        }

        bool TryGetHeadTransform(out Transform headTransform)
        {
            Camera head = BlockiverseWorldPresentation.ResolveLocalViewer(worldManager);
            headTransform = head != null && head.isActiveAndEnabled ? head.transform : null;
            return headTransform != null;
        }

        LightningBoltView EnsureBoltView()
        {
            if (boltView != null)
                return boltView;

            // Created at runtime, following CreativeWorldManager.CreatePlacementPreview. One
            // instance restarted per strike: the flash refuses to retrigger inside its own window
            // for comfort reasons, so two visible bolts never overlap and a pool would be
            // machinery with nothing to hold.
            var host = new GameObject("Lightning Bolt");
            boltView = host.AddComponent<LightningBoltView>();

            boltView.Configure(viewer, lightningShader);

            return boltView;
        }

        void TickThunder(WeatherState state)
        {
            if (state != WeatherState.Thunderstorm)
                return;
            if (lastWeatherState != state)
                nextThunderTime = Mathf.Max(nextThunderTime, Time.time + Random.Range(6f, 14f));
            if (Time.time < nextThunderTime || pendingThunder.Count > 0)
                return;
            nextThunderTime = Time.time + Random.Range(6f, 14f);
            if (HasAudio && exposure.OutdoorVolume > 0f)
                audioCuePlayer.PlayCue(BlockiverseAudioCue.ThunderFar, exposure.OutdoorVolume * .52f);
        }

        void CancelTransients()
        {
            CancelFlash();
            pendingThunder.Clear();
            if (audioCuePlayer == null) return;
            audioCuePlayer.StopThunder();
            audioCuePlayer.StopQuench();
        }

        void StopLoops()
        {
            smoke.Clear();
            paused = false;
            cascades.Stop(audioCuePlayer);
            if (weatherVolume != null)
            {
                weatherVolume.StopImmediately();
                weatherVolume.BindColumns(null);
            }
            if (sprites != null) sprites.ResetSources();
            if (atmosphere != null)
                atmosphere.StopImmediately();
            if (lightingCycle != null)
                lightingCycle.SetLocalWeather(1f, 0f);
            CancelTransients();
            if (vfxCuePlayer != null && vfxCuePlayer.Pool != null)
                vfxCuePlayer.Pool.StopEnvironment();

            if (audioCuePlayer != null)
            {
                // Include the outgoing voices of a crossfade.
                foreach (var cue in EnvironmentLoops)
                    audioCuePlayer.StopLoop(cue);
            }
            lastWeatherState = WeatherState.Clear;
            activePrecipitationLoop = activeAmbienceLoop = null;
            exposure = default;
            if (activeWorld != null)
                activeWorld.BlockChanged -= OnBlockChanged;
            activeWorld = null;
            nextQuench = 0f;
            viewer = null;
            nextVisualStrike = nextThunderTime = nextFogVfxTime = nextPollTime = 0f;
        }
    }
}
