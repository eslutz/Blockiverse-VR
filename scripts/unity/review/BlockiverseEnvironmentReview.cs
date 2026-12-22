#if UNITY_EDITOR
// Desktop XR Simulator fixture. Copy only into the isolated checkout's Assets/
// root, use the documented opt-in and remove it again before packaging.
using System;
using System.Collections;
using System.IO;
using System.Threading;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using Blockiverse.WorldGen;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UIElements;

[DefaultExecutionOrder(9900)]
public sealed partial class BlockiverseEnvironmentReview : MonoBehaviour
{
    enum Scenario
    {
        LeftHand, RightHand, DropBandage, NextTool, ThunderPair,
        CampRain, WristMenu, WristPack, CampLeave, CampConfirm, CampContinue, CampRestored,
        FocusTeleport, FocusLost, FocusAbsent, FocusReady, FocusWater,
        NewWorld, Meadow, Dawn, Noon, Dusk, Night, Clear, Overcast, Fog, Drizzle,
        Cave, HalfRoof, RampDusk, RampDawn, Gravel, Flurry,
        FreshPond, BrinePond,
        NewMoon, WaxingCrescent, FirstQuarter, WaxingGibbous,
        FullMoon, WaningGibbous, LastQuarter, WaningCrescent,
        Rain, Roof, Glass, Outside, Storm, Strike, Reduced, Restore, Snow, Blizzard,
        Fire, Torch, RemoveFire, Wade, Swim, Surface, Emberflow, ExitPool,
        Walk, Slow, Fast, Pause, Resume, Mute, Unmute, Hot, Cold, DisableWater,
        EnableWater, Music, QuietMusic, Ambience, QuietWorld, Menu, End,
        Molten, Quench, QuenchClear, LowHealth, Death, Respawn, Brine, Canopy,
        Eat, Drink, Bandage, Materials, MutedEdits, RestoredEdits, DisableAudio, EnableAudio, MuteAll, UnmuteAll, Duo, QuietCold, PartlyCloudy, MusicGap, Ranges
    }

    // Optional desktop input fixture in BlockiverseControllerReview.cs.
    partial void PrepareHand(Scenario scene);
    partial void ObserveHand();
    partial void ReleaseHandReview();
    partial void ForgetDestination();
    static bool ReviewingTools => destination is "BeforeGrip" or "AfterGrip";
    static bool ReviewingLanding => destination is "FocusCycle" or "WaterArrival";
    static bool ReviewingHands => ReviewingTools || ReviewingLanding || destination is "HandsSurvival" or "HandsCreative" or "CampReturn";
    static bool Creative => destination is "AfterExtra" or "HandsCreative";
    static string destination;
    static bool Enabled => !Application.isBatchMode &&
        (ReviewingHands || destination is "BeforeStorm" or "AfterStorm" or "Before" or "After" or "BeforeDunes" or "AfterDunes" or "AfterExtra" or "AfterMix" or "AfterPace");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Isolate()
    {
        destination = Environment.GetEnvironmentVariable("BLOCKIVERSE_ENVIRONMENT_REVIEW");
        if (!Enabled)
            return;
        BlockiversePlayerStorage.BeginTestRun();
        BlockiversePlayerStorage.SetInt(BlockiverseMenuController.MovementChosenPrefKey, 1);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Attach()
    {
        if (!Enabled || FindAnyObjectByType<BlockiverseEnvironmentReview>() != null)
            return;
        var listener = Camera.main != null ? Camera.main.GetComponent<AudioListener>() : FindAnyObjectByType<AudioListener>();
        if (listener != null)
            listener.gameObject.AddComponent<BlockiverseEnvironmentReview>();
        else
            Debug.LogError("[Environment review] No audio listener");
    }

    BlockiverseMenuController menu;
    CreativeWorldManager manager;
    readonly System.Collections.Generic.Dictionary<BlockPosition, BlockId> behindPlayer = new();
    BlockiverseInputRig rig;
    BlockiverseAudioCuePlayer cues;
    BlockiverseFeedbackSettings sound;
    BlockiverseGaitCycle gait;
    BlockiverseWaterView water;
    BlockiverseWeatherVolume weather;
    BlockiverseLightingCycleController lighting;
    WeatherFeedbackController weatherFeedback;
    BlockiverseLocalAtmosphere air;
    SurvivalVitalsRuntime vitals;
    BlockiverseMusicController music;
    readonly ParticleSystem.Particle[] weatherSample = new ParticleSystem.Particle[BlockiverseWeatherVolume.MaxLiveParticles];
    AudioSource[] sources = Array.Empty<AudioSource>();
    float nextSources;
    XROrigin origin;
    Transform head;
    int x, y, z;
    int serial, screenshot;
    float actionTime;
    bool ready, samplingLane;
    string captureFolder, commandPath, stage = "Boot";
    StreamWriter events;
    float nextPoll;
    Take active;

    void Start()
    {
        if (BlockiversePlayerStorage.Root == Application.persistentDataPath)
            throw new InvalidOperationException("Review requires a private player profile.");
        captureFolder = Path.GetFullPath(Path.Combine(Application.dataPath, "../TestResults/Unity/Environment" + destination));
        Directory.CreateDirectory(captureFolder);
        commandPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/BlockiverseEnvironmentReview.txt"));
        if (Directory.GetFileSystemEntries(captureFolder).Length != 0 || File.Exists(commandPath) ||
            File.Exists(Path.ChangeExtension(commandPath, ".part")))
        {
            enabled = false;
            throw new InvalidOperationException("Archive the previous review and clear pending commands before entering Play Mode.");
        }
        events = new StreamWriter(new FileStream(Path.Combine(captureFolder, "events.tsv"),
            FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        events.WriteLine("seconds\tframe\tstage\tevent\tvalue");
        menu = FindAnyObjectByType<BlockiverseMenuController>();
        manager = FindAnyObjectByType<CreativeWorldManager>();
        rig = FindAnyObjectByType<BlockiverseInputRig>();
        origin = rig.GetComponent<XROrigin>();
        head = origin.Camera.transform;
        sound = FindAnyObjectByType<BlockiverseFeedbackSettings>();
        cues = FindAnyObjectByType<BlockiverseAudioCuePlayer>();
        gait = rig.GetComponent<BlockiverseGaitCycle>();
        water = FindAnyObjectByType<BlockiverseWaterView>(FindObjectsInactive.Include);
        lighting = FindAnyObjectByType<BlockiverseLightingCycleController>(FindObjectsInactive.Include);
        weatherFeedback = FindAnyObjectByType<WeatherFeedbackController>();
        music = FindAnyObjectByType<BlockiverseMusicController>();
        vitals = FindAnyObjectByType<SurvivalVitalsRuntime>();
        cues.CuePlayed += Heard;
        gait.Footfall += Footfall;
        if (destination == "AfterMix")
        {
            music.TrackStarted += TrackBegan;
            sound.MusicVolume = .5f;
            sound.WorldVolume = 0f;
            RotateTake(32);
        }
        AudioSettings.GetDSPBufferSize(out int samples, out int buffers);
        var run = Guid.NewGuid().ToString("N");
        Debug.Log($"[Environment review] Recorder {run}");
        Note("started", $"rate={AudioSettings.outputSampleRate} samples={samples} buffers={buffers} private=true title={menu.IsActiveScreen(MenuActions.TitleScreen)} run={run}");
        events.Flush();
    }

    void OnDestroy()
    {
        ReleaseHandReview();
        ForgetDestination();
        if (cues != null)
            cues.CuePlayed -= Heard;
        if (gait != null)
            gait.Footfall -= Footfall;
        if (music != null)
            music.TrackStarted -= TrackBegan;
        RotateTake(0);
        events?.Dispose();
    }

    void Note(string kind, string value) =>
        events?.WriteLine(FormattableString.Invariant($"{Time.realtimeSinceStartup:F3}\t{Time.frameCount}\t{stage}\t{kind}\t{value}"));

    void Heard(BlockiverseAudioCue cue, AudioClip clip)
    {
        Note("audio", $"{cue} {clip.name}");
        if (ReviewingLanding && active != null &&
            cue is BlockiverseAudioCue.Footstep or BlockiverseAudioCue.WaterSplash)
            Note("arrivalSound", $"{clip.name} {Volatile.Read(ref active.Written)}");
    }
    void Footfall()
    {
        Note("step", GaitSample());
        Bounds bounds = rig.CharacterController.bounds;
        Vector3 foot = new(bounds.center.x, bounds.min.y, bounds.center.z);
        var above = CreativeInteractionController.ToBlockPosition(foot + Vector3.up * .1f);
        var cover = manager.World.Bounds.Contains(above) ? manager.World.GetBlock(above) : BlockRegistry.Air;
        Note("cover", BlockRegistry.Default.Get(cover).CanonicalId);
        var take = active;
        if (take != null)
            Note("marker", FormattableString.Invariant($"{Volatile.Read(ref take.Written)} {take.Rate} {AudioSettings.dspTime:F6}"));
    }
    string GaitSample()
    {
        Bounds bounds = rig.CharacterController.bounds;
        Vector3 foot = new(bounds.center.x, bounds.min.y, bounds.center.z);
        BlockPosition cell = CreativeInteractionController.ToBlockPosition(foot - Vector3.up * .2f);
        string material = manager.World.Bounds.Contains(cell)
            ? BlockRegistry.Default.Get(manager.World.GetBlock(cell)).CanonicalId : "void";
        return FormattableString.Invariant($"{foot.z:F3} {gait.Speed:F4} {gait.BobPhase01:F4} {origin.CameraFloorOffsetObject.transform.localPosition.y:F5} {material} {gait.IsStepping}");
    }

    // Keep the first fully formed nearby ring. The command runs for seconds
    // but a drop crossing the visible part of the water lasts a few frames.
    bool HasClearBreath()
    {
        // Ignore the last flakes and breath from the preceding snow squall.
        if (stage != nameof(Scenario.QuietCold) || Time.realtimeSinceStartup < actionTime + 1f ||
            air == null || air.ThermalParticles < 4 || weather == null || weather.ActiveKind != PrecipitationKind.None ||
            weather.CurrentEmissionRate > 0 || !weather.TryGetComponent(out ParticleSystem falling) || falling.particleCount != 0)
            return false;

        var thermal = air.transform.Find("Air temperature").GetComponent<ParticleSystem>();
        int count = thermal.GetParticles(weatherSample);
        int visible = 0;
        for (int i = 0; i < count; i++)
        {
            var puff = weatherSample[i];
            if (puff.startLifetime - puff.remainingLifetime < .17f)
                continue;
            Vector3 p = origin.Camera.WorldToViewportPoint(puff.position);
            if (p.z > 0f && p.x >= 0f && p.y >= 0f && p.x <= 1f && p.y <= 1f)
                visible++;
        }
        if (visible < 4)
            return false;

        Note("breath", FormattableString.Invariant($"{visible} {weather.CurrentEmissionRate:F1} {falling.particleCount}"));
        return true;
    }

    bool HasNearImpact()
    {
        if (destination != "AfterExtra" || water == null || water.RippleCount == 0 ||
            (stage != nameof(Scenario.Rain) && stage != nameof(Scenario.BrinePond)) ||
            Time.realtimeSinceStartup < actionTime + 1f)
            return false;
        var system = water.transform.Find("Surface Ripples").GetComponent<ParticleSystem>();
        int count = system.GetParticles(weatherSample);
        for (int i = 0; i < count; i++)
        {
            var drop = weatherSample[i];
            float fraction = drop.remainingLifetime / drop.startLifetime;
            if (fraction < .32f || fraction > .55f)
                continue;
            Vector3 p = origin.Camera.WorldToViewportPoint(drop.position);
            // The editor mirror crops the headset vertically. Target the water
            // at the centre of this view, away from the two HUD panels.
            float forward = drop.position.z - head.position.z;
            if (forward >= .85f && forward <= 1.58f && p.z > 0 &&
                p.x >= .22f && p.x <= .78f && p.y >= .32f && p.y <= .66f)
            {
                Note("impact", FormattableString.Invariant($"{drop.position.x:F2} {drop.position.y:F2} {drop.position.z:F2} {p.z:F2}"));
                return true;
            }
        }
        return false;
    }

    void LateUpdate()
    {
        if (ready && lighting != null && lighting.ActiveSkyFlashIntensity > 0.001f)
            Note("flash", FormattableString.Invariant($"{lighting.ActiveSkyFlashIntensity:F4}"));
        if (ready && serial != screenshot &&
            ((stage is (nameof(Scenario.Strike) or nameof(Scenario.ThunderPair)) && lighting != null && lighting.ActiveSkyFlashIntensity > .12f) ||
             (stage == nameof(Scenario.Quench) && air != null && air.Quenching && Time.realtimeSinceStartup > actionTime + .18f) ||
             HasClearBreath() || HasNearImpact()))
        {
            screenshot = serial;
            ScreenCapture.CaptureScreenshot(Path.Combine(captureFolder, $"{serial:00}-{stage}.png"));
        }
        if (ReviewingHands && ready && stage != nameof(Scenario.End))
            ObserveHand();
        if (samplingLane && ready)
            Note("gait", GaitSample());
        if (active != null && Volatile.Read(ref active.Written) >= active.Data.Length)
            RotateTake(0);
        if (Time.realtimeSinceStartup < nextPoll)
            return;
        if (events == null)
            return;
        events.Flush();
        nextPoll = Time.realtimeSinceStartup + .25f;
        if (destination == "AfterMix" && stage != nameof(Scenario.End))
            MeasureMusic();
        if (File.Exists(commandPath))
        {
            string line = File.ReadAllText(commandPath).Trim();
            if (line.Length == 0 || line.Length > 24 ||
                !Enum.TryParse(line, out Scenario scene) || !Enum.IsDefined(typeof(Scenario), scene) ||
                scene.ToString() != line)
                return;
            File.Delete(commandPath);
            if (!ready && scene != Scenario.NewWorld)
            {
                Note("wait", "waiting for gameplay");
                return;
            }
            Run(scene);
        }
        if (ready && stage != nameof(Scenario.End))
            RecordState();
    }

    int CaptureSeconds(Scenario scene)
    {
        if (destination == "CampReturn" && scene is Scenario.CampRain or Scenario.CampContinue or Scenario.CampRestored)
            return 12;
        if (ReviewingLanding && scene is Scenario.FocusReady or Scenario.FocusWater)
            return 15;
        if (scene == Scenario.End || ReviewingHands)
            return 0;
        if (scene == Scenario.NewWorld)
            return destination == "AfterMix" ? 60 : 0;
        if (scene == Scenario.MusicGap)
            return 185;
        if (scene == Scenario.Ranges)
            return 45;
        if (destination == "AfterMix")
            return 25;
        if (scene is Scenario.Walk or Scenario.Gravel)
            return 80;
        if (destination == "AfterExtra" && scene is (Scenario.Rain or Scenario.BrinePond))
            return 25;
        return scene is Scenario.Wade or Scenario.Swim or Scenario.Surface or Scenario.Slow or Scenario.Fast ? 30 : 12;
    }

    void Run(Scenario scene)
    {
        RotateTake(CaptureSeconds(scene));
        stage = scene.ToString();
        actionTime = Time.realtimeSinceStartup;
        ++serial;
        Note("action", stage);
        if (scene == Scenario.NewWorld)
        {
            if (!ready && menu.IsActiveScreen(MenuActions.TitleScreen))
                StartCoroutine(ThroughTitle());
            return;
        }

        if (ReviewingHands)
        {
            if (scene is Scenario.LeftHand or Scenario.RightHand or Scenario.DropBandage or Scenario.NextTool ||
                (destination == "CampReturn" && scene == Scenario.CampRain) ||
                (ReviewingLanding && scene is (Scenario.FocusTeleport or Scenario.FocusLost or
                    Scenario.FocusAbsent or Scenario.FocusReady or Scenario.FocusWater)))
                PrepareHand(scene);
            return;
        }
        nextSources = 0f;
        WorldSpace(scene);
    }

    IEnumerator ThroughTitle()
    {
        menu.DispatchAction(MenuActions.TitleNewWorld);
        yield return null;
        if (!menu.IsActiveScreen(MenuActions.NewWorldScreen) || menu.PendingNewWorldConfig == null)
            throw new InvalidOperationException("The New World menu did not open.");
        int expectedSeed = destination.EndsWith("Dunes", StringComparison.Ordinal) ? 40 : 101652131;
        // Opening the menu randomizes the UI. Its getter re-reads the live fields,
        // so set the actual controls and verify the value again after generation.
        foreach (var document in FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude))
        {
            var root = document.rootVisualElement;
            var field = root?.Q<TextField>("bv-seed-field");
            if (field == null)
                continue;
            root.Q<TextField>("bv-name-field").value = "Environment Review";
            if (Creative && !menu.PendingNewWorldConfig.IsCreativeMode)
            {
                using ClickEvent click = ClickEvent.GetPooled();
                var button = root.Q<Button>("bv-game-mode-next");
                click.target = button;
                button.SendEvent(click);
            }
            field.value = expectedSeed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            break;
        }
        if (menu.PendingNewWorldConfig.IsCreativeMode != Creative)
            throw new InvalidOperationException("The game mode selector did not match the requested fixture.");
        if (menu.PendingNewWorldConfig.Seed != (ulong)expectedSeed)
            throw new InvalidOperationException("The New World controls did not accept the requested seed.");
        menu.DispatchAction(MenuActions.NewWorldCreate);
        float start = Time.realtimeSinceStartup;
        while (!BlockiverseRuntimeState.AllowWorldInput || manager.Presentation == null ||
            !manager.Presentation.SpawnRegionReady || rig.LocomotionSuppressed)
        {
            if (Time.realtimeSinceStartup - start > 150f)
                throw new TimeoutException("The player controls or spawn region did not become ready.");
            yield return null;
        }

        if (manager.Settings.Seed != expectedSeed)
            throw new InvalidOperationException($"Generated a different seed ({manager.Settings.Seed}).");
        var bounds = manager.World.Bounds;
        x = Mathf.Clamp(manager.SpawnPosition.X, 24, bounds.Width - 25);
        // Allow for the input proxy's variable round trip during the pace run.
        int laneLength = destination == "AfterPace" ? 76 : 39;
        z = Mathf.Clamp(manager.SpawnPosition.Z, 24, bounds.Depth - laneLength - 11);
        y = Mathf.Clamp(manager.SpawnPosition.Y, 8, bounds.Height - 9);
        manager.WorldTimeClock.SetTimeScale(0f);
        manager.WorldTimeClock.SetNormalizedTime(.25f);
        manager.SetWeather(WeatherState.Clear);
        rig.ComfortSettings.LocomotionMode = BlockiverseLocomotionMode.Glide;
        sound.MusicVolume = destination == "AfterMix" ? .5f : 0f;
        sound.WorldVolume = destination == "AfterMix" ? 0f : 1f;

        // The spawn region is ready before the background mesh queue has
        // drained. Preserve normal per-frame budgets during initial loading.
        var renderer = ((BlockiverseWorldPresentation)manager.Presentation).Renderer;
        while (renderer.PendingVisualRebuildCount > 0 || renderer.PendingColliderRebuildCount > 0)
        {
            if (Time.realtimeSinceStartup - start > 150f)
                throw new TimeoutException("The background terrain queue did not drain.");
            yield return null;
        }
        for (int dz = -5; dz < laneLength; dz++)
        for (int dx = -5; dx <= 6; dx++)
        {
            // Keep the original comparison lane intact. The pace run repeats all seven
            // surfaces on short strips, so transitions coincide with changes in speed.
            var band = destination == "AfterPace" ? Mathf.Max(dz, 0) / 2 % 7 : dz / 5;
            var material = band switch
            {
                <= 0 => BlockRegistry.MeadowTurf,
                1 => BlockRegistry.Graystone,
                2 => BlockRegistry.ShingleGravel,
                3 => BlockRegistry.Snowpack,
                4 => BlockRegistry.WorkPlank,
                5 => BlockRegistry.Leafmoss,
                _ => BlockRegistry.WarmGranite
            };
            Block(dx, -1, dz, material);
            for (int dy = 0; dy <= 5; dy++)
                Block(dx, dy, dz, BlockRegistry.Air);
        }
        BakeFixture();
        Move(x, y + .04f, z);
        yield return new WaitForSecondsRealtime(1.0f);
        ready = true;
        Note("ready", $"seed={manager.Settings.Seed} spawn={x},{y},{z} mode={manager.GameMode}");
        Debug.Log($"[Environment review] Entered {manager.GameMode} through New World");
    }

    bool restoreWorldMix;

    void WorldSpace(Scenario action)
    {
        // Footsteps and ambience share the World slider. Isolate just the gait measurements
        // at the weather source, as for range measurements, so silence after stopping is real.
        bool measuringSteps = action is Scenario.Walk or Scenario.Gravel ||
            samplingLane && action is (Scenario.Slow or Scenario.Fast);
        if (weatherFeedback != null && (measuringSteps || samplingLane))
            weatherFeedback.enabled = !measuringSteps;
        if (restoreWorldMix)
        {
            sound.WorldVolume = 1f;
            restoreWorldMix = false;
        }
        if ((int)action >= (int)Scenario.NewMoon && (int)action <= (int)Scenario.WaningCrescent)
        {
            manager.SetWeather(WeatherState.Clear);
            long day = (int)action - (int)Scenario.NewMoon;
            manager.WorldTimeClock.RestoreElapsedTicks(day * WorldConstants.TicksPerDay);
            SetTime(.75f);
            return;
        }
        switch (action)
        {
            case Scenario.Meadow:
            case Scenario.ExitPool:
                Move(x, y + .04f, z);
                break;
            case Scenario.Cave:
                for (int dz = -5; dz <= 5; dz++)
                for (int dx = -5; dx <= 5; dx++)
                for (int dy = -11; dy <= -2; dy++)
                    Block(dx, dy, dz, dy == -11 || dy >= -6 || Math.Abs(dx) == 5 || Math.Abs(dz) == 5
                        ? BlockRegistry.Graystone : BlockRegistry.Air);
                BakeFixture();
                Move(x, y - 9.96f, z);
                break;
            case Scenario.RampDusk: StartCoroutine(AdvanceSky(.412f, .578f)); break;
            case Scenario.RampDawn: StartCoroutine(AdvanceSky(.916f, 1.086f)); break;
            case Scenario.Dawn: SetTime(.045f); break;
            case Scenario.Noon: SetTime(.25f); break;
            case Scenario.Dusk: SetTime(.53f); break;
            case Scenario.Night: SetTime(.75f); break;
            case Scenario.Clear: manager.SetWeather(WeatherState.Clear); break;
            case Scenario.PartlyCloudy: manager.SetWeather(WeatherState.PartlyCloudy); break;
            case Scenario.Overcast: manager.SetWeather(WeatherState.Overcast); break;
            case Scenario.Fog: manager.SetWeather(WeatherState.Fog); break;
            case Scenario.Drizzle: manager.SetWeather(WeatherState.LightRain); break;
            case Scenario.Rain: manager.SetWeather(WeatherState.HeavyRain); break;
            case Scenario.Storm: manager.SetWeather(WeatherState.Thunderstorm); break;
            case Scenario.ThunderPair:
            {
                var strikes = FindAnyObjectByType<EnvironmentDynamicsController>();
                var effects = FindAnyObjectByType<BlockiverseVfxCuePlayer>();
                void RecordFlash(BlockiverseVfxCue cue, Vector3 position)
                {
                    if (cue == BlockiverseVfxCue.LightningFlash)
                        Note("bolt", "flash");
                }
                effects.CuePlayed += RecordFlash;
                try
                {
                    // Both columns are outside the spawn exclusion. The claps
                    // reach the listener separately even on simultaneous strikes.
                    bool near = strikes.TryApplyLightningStrike(manager.World, x + 2, z + 14);
                    bool far = strikes.TryApplyLightningStrike(manager.World, x + 18, z + 38);
                    Note("pair", $"{near} {far}");
                }
                finally
                {
                    effects.CuePlayed -= RecordFlash;
                }
                break;
            }
            case Scenario.Strike:
                var dynamics = FindAnyObjectByType<EnvironmentDynamicsController>();
                bool struck = dynamics != null && dynamics.TryApplyLightningStrike(manager.World, x + 2, z + 14);
                Note("strike", struck.ToString());
                break;
            case Scenario.Flurry: manager.SetWeather(WeatherState.HeavySnow); break;
            case Scenario.Snow: manager.SetWeather(WeatherState.LightSnow); break;
            case Scenario.Blizzard: manager.SetWeather(WeatherState.Blizzard); break;
            case Scenario.HalfRoof:
                Move(x + 3, y + .04f, z);
                break;
            case Scenario.Canopy:
            case Scenario.Roof:
            case Scenario.Glass:
            case Scenario.Outside:
                for (int dz = -3; dz <= 3; dz++)
                for (int dx = -3; dx <= 3; dx++)
                    Block(dx, 4, dz, action == Scenario.Canopy ? BlockRegistry.Leafmoss :
                        action == Scenario.Glass ? BlockRegistry.ClearpaneGlass :
                        action == Scenario.Roof ? BlockRegistry.WorkPlank : BlockRegistry.Air);
                BakeFixture();
                break;
            case Scenario.Molten:
                // A one-cell basin, separate from the swimming pool. The
                // second source exercises the shared cooldown when quenched.
                for (int dz = 1; dz <= 5; dz++)
                for (int dx = -1; dx <= 2; dx++)
                    Block(dx, -2, dz, BlockRegistry.Graystone);
                Block(0, -1, 3, BlockRegistry.Emberflow);
                Block(1, -1, 4, BlockRegistry.Emberflow);
                BakeFixture();
                break;
            case Scenario.Quench:
                Block(1, -1, 3, BlockRegistry.Freshwater);
                manager.WorldTimeClock.SetTimeScale(1f);
                try
                {
                    // Advance the game's own fluid service through one
                    // freshwater tick. Do not fabricate a basalt edit.
                    manager.WorldTimeClock.AdvanceRuntime(.26f);
                }
                finally
                {
                    manager.WorldTimeClock.SetTimeScale(0f);
                }
                BakeFixture();
                break;
            case Scenario.QuenchClear:
                Block(0, -1, 3, BlockRegistry.MeadowTurf);
                Block(1, -1, 3, BlockRegistry.MeadowTurf);
                Block(1, -1, 4, BlockRegistry.MeadowTurf);
                BakeFixture();
                break;
            case Scenario.Eat: Consume(ItemId.BerryCluster); break;
            case Scenario.Drink: Consume(ItemId.CleanWaterFlask); break;
            case Scenario.Bandage: Consume(ItemId.FieldBandage); break;
            case Scenario.Materials:
            case Scenario.MutedEdits:
            case Scenario.RestoredEdits:
                if (destination != "AfterExtra" || manager.GameMode != WorldGameMode.Creative)
                    throw new InvalidOperationException("Block edit review requires a private Creative session.");
                sound.WorldVolume = action == Scenario.MutedEdits ? 0f : 1f;
                StartCoroutine(EditMaterials());
                break;
            case Scenario.LowHealth: vitals.Vitals.ApplyDamage(Math.Max(0, vitals.Vitals.CurrentHealth - 9)); break;
            case Scenario.Death: vitals.Vitals.ApplyDamage(vitals.Vitals.CurrentHealth); break;
            case Scenario.Respawn: menu.DispatchAction(MenuActions.DeathRespawnWorldSpawn); break;
            case Scenario.Duo:
            {
                // Saturate the light budget behind the camera while both
                // visible fires must still produce sound and particles.
                for (int dz = -2; dz < 0; dz++)
                    for (int dx = -2; dx <= 2; dx++)
                        for (int dy = 0; dy < 4; dy++)
                        {
                            var pos = new BlockPosition(x + dx, y + dy, z + dz);
                            behindPlayer.Add(pos, manager.World.GetBlock(pos));
                            manager.World.SetBlock(pos, BlockRegistry.LumenLamp);
                        }
                Block(0, 0, 3, BlockRegistry.Campfire);
                Block(-1, 0, 2, BlockRegistry.Glowwick);
                BakeFixture();
                var lights = ((BlockiverseWorldPresentation)manager.Presentation).Lights;
                bool hasSlot = lights.TryGetLight(new BlockPosition(x, y, z + 3), out _);
                Note("crowded", $"{lights.ActiveLightCount} {hasSlot} {behindPlayer.Count}");
                break;
            }
            case Scenario.Fire:
            case Scenario.Torch:
            case Scenario.RemoveFire:
                foreach (var entry in behindPlayer)
                    manager.World.SetBlock(entry.Key, entry.Value);
                behindPlayer.Clear();
                Block(-1, 0, 2, BlockRegistry.Air);
                Block(0, 0, 3, action == Scenario.Fire ? BlockRegistry.Campfire :
                    action == Scenario.Torch ? BlockRegistry.Glowwick : BlockRegistry.Air);
                BakeFixture();
                break;
            case Scenario.FreshPond:
            case Scenario.BrinePond:
            case Scenario.Brine:
            case Scenario.Wade:
            case Scenario.Swim:
            case Scenario.Emberflow:
                FillPool(action);
                break;
            case Scenario.Surface:
                Move(x + 10, y - .95f, z + 2);
                break;
            case Scenario.MuteAll: sound.MasterVolume = 0f; break;
            case Scenario.UnmuteAll: sound.MasterVolume = 1f; break;
            case Scenario.DisableAudio: cues.enabled = false; break;
            case Scenario.EnableAudio: cues.enabled = true; break;
            case Scenario.QuietCold: manager.SetWeather(WeatherState.Clear); break;
            case Scenario.DisableWater: water.enabled = false; break;
            case Scenario.EnableWater: water.enabled = true; break;
            case Scenario.Hot: FindTemperature(true); break;
            case Scenario.Cold: FindTemperature(false); break;
            case Scenario.Gravel:
                for (int dz = -3; dz < 39; dz++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    Block(dx, -1, dz, dz switch
                    {
                        < 5 => BlockRegistry.LooseLoam,
                        < 10 => BlockRegistry.PaleSand,
                        < 15 => BlockRegistry.ClearpaneGlass,
                        < 20 => BlockRegistry.RustcoreOre,
                        < 25 => BlockRegistry.CharredLog,
                        < 30 => BlockRegistry.SnowBlock,
                        _ => BlockRegistry.Graystone
                    });
                    Block(dx, 0, dz, dz >= 30 ? BlockRegistry.FallenLeaves : BlockRegistry.Air);
                }
                BakeFixture();
                Move(x, y + .04f, z);
                samplingLane = true;
                break;
            case Scenario.Walk:
                rig.ComfortSettings.Pace = MovePace.Normal;
                Move(x, y + .04f, z);
                samplingLane = true;
                break;
            case Scenario.Slow: rig.ComfortSettings.Pace = MovePace.Slow; break;
            case Scenario.Fast: rig.ComfortSettings.Pace = MovePace.Fast; break;
            case Scenario.Reduced: sound.ReduceEffects = true; break;
            case Scenario.Restore: sound.ReduceEffects = false; break;
            case Scenario.Pause: menu.OnMenuPressed(); break;
            case Scenario.Resume: menu.DispatchAction(MenuActions.PauseResume); break;
            case Scenario.Mute: sound.WorldVolume = 0; break;
            case Scenario.Unmute: sound.WorldVolume = 1; break;
            case Scenario.MusicGap: break;
            case Scenario.Ranges: StartCoroutine(MeasureRanges()); break;
            case Scenario.Music: sound.MusicVolume = .5f; break;
            case Scenario.QuietMusic: sound.MusicVolume = 0; break;
            case Scenario.Ambience:
            case Scenario.QuietWorld:
                restoreWorldMix = action == Scenario.QuietWorld;
                sound.WorldVolume = restoreWorldMix ? 0f : 1f;
                break;
            case Scenario.Menu:
                samplingLane = false;
                menu.OnMenuPressed();
                menu.DispatchAction(MenuActions.PauseReturnToTitle);
                menu.DispatchAction(MenuActions.ConfirmAccept);
                break;
            case Scenario.End: samplingLane = false; break;
        }
    }

    void TrackBegan(BlockiverseMusicContext context, AudioClip clip)
    {
        Note("track", FormattableString.Invariant($"{context} {clip.name} {clip.length:F3} {Time.time:F3}"));
    }

    void MeasureMusic()
    {
        if (music == null)
            return;
        Transform group = music.transform.Find("Music Audio Source");
        var source = group != null ? group.GetComponent<AudioSource>() : null;
        if (source != null && source.isPlaying && source.clip != null)
            Note("song", FormattableString.Invariant(
                $"{music.CurrentContext} {source.clip.name} {source.time:F3} {source.volume:F4} {Time.time:F3}"));
        else
            Note("gap", FormattableString.Invariant($"{music.CurrentContext} {Time.time:F3}"));
    }

    IEnumerator MeasureRanges()
    {
        // Keep the same listener and cue player. Isolate the five production
        // spatial paths so unrelated weather cannot mask a falloff error.
        weatherFeedback.enabled = false;
        yield return new WaitForSecondsRealtime(1f);
        foreach (var pair in new[]
        {
            (BlockiverseAudioCue.BlockBreak, 12f),
            (BlockiverseAudioCue.ContainerOpen, 8f),
            (BlockiverseAudioCue.Footstep, 8f),
            (BlockiverseAudioCue.CampfireLoop, 10f),
            (BlockiverseAudioCue.TorchLoop, 4f)
        })
        {
            var (cue, radius) = pair;
            foreach (float distance in new[] { 1f, .8f * radius, radius + .25f })
            {
                var take = active;
                if (take == null)
                    throw new InvalidOperationException("Listener stopped during attenuation measurement.");
                Note("range", FormattableString.Invariant(
                    $"{cue} {distance:F2} {Volatile.Read(ref take.Written)} {take.Rate}"));
                Vector3 position = head.position + head.forward * distance;
                if (cue == BlockiverseAudioCue.Footstep)
                    cues.PlayFootstepAt(BlockiverseSurfaceFamily.Soil, position);
                else
                    cues.PlayCueAt(cue, position);
                yield return new WaitForSecondsRealtime(1.7f);
                if (BlockiverseAudioCuePlayer.IsLoopCue(cue))
                    cues.StopLoop(cue);
                yield return new WaitForSecondsRealtime(.5f);
            }
        }
        weatherFeedback.enabled = true;
        Note("rangeEnd", "finished");
    }

    void Consume(ItemId item)
    {
        var sync = FindAnyObjectByType<MultiplayerSurvivalSync>(FindObjectsInactive.Include);
        // Make meal and drink use independent of elapsed simulation time.
        var meters = vitals.SurvivalVitals;
        if (item == ItemId.BerryCluster)
            meters.Restore(60, 60, meters.Stamina);
        int slot = item == ItemId.CleanWaterFlask ? 7 : 0;
        if (slot != 0)
            sync.LocalInventory.ClearSlot(0);
        sync.LocalInventory.SetSlot(slot, new ItemStack(item, 1));
        sync.SetSelectedHotbarSlot(slot);
        var result = sync.TrySubmitUseConsumable(out bool sent);
        if (item == ItemId.CleanWaterFlask)
            Note("vessel", $"{sync.SelectedHotbarSlotIndex} {sync.EquippedItem.ItemId.Value} {sync.LocalInventory.GetSlot(0).IsEmpty}");
        Note("use", $"{item.Value} {result.Accepted} {sent} {sync.LocalInventory.CountOf(item)} {sync.LocalInventory.CountOf(ItemId.WaterFlask)}");
    }

    IEnumerator EditMaterials()
    {
        var edit = cues.InteractionController;
        var cell = new BlockPosition(x, y, z + 2);
        foreach (var block in new[] { BlockRegistry.MeadowTurf, BlockRegistry.Graystone, BlockRegistry.ShingleGravel,
                     BlockRegistry.Snowpack, BlockRegistry.WorkPlank, BlockRegistry.Leafmoss, BlockRegistry.ClearpaneGlass,
                     BlockRegistry.LumenQuartzCluster, BlockRegistry.RustcoreOre })
        {
            // Break a physical target then undo the edit to exercise the
            // real removal and replacement events including spatial sound.
            manager.World.SetBlock(cell, block);
            BakeFixture();
            yield return new WaitForSecondsRealtime(.08f);
            bool removed = edit.TryBreakBlock(cell);
            yield return new WaitForSecondsRealtime(.51f);
            bool restored = removed && edit.UndoLast();
            Note("edit", $"{BlockRegistry.Default.Get(block).CanonicalId} {removed} {restored} {sound.WorldVolume == 0f}");
            yield return new WaitForSecondsRealtime(.53f);
        }
        manager.World.SetBlock(cell, BlockRegistry.Air);
        BakeFixture();
    }

    void Block(int dx, int dy, int dz, BlockId id) =>
        manager.World.SetBlock(new BlockPosition(x + dx, y + dy, z + dz), id);

    IEnumerator AdvanceSky(float start, float end)
    {
        float began = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - began < 4.5f)
        {
            SetTime(Mathf.Repeat(Mathf.Lerp(start, end, (Time.realtimeSinceStartup - began) / 4.5f), 1f));
            yield return null;
        }
        SetTime(Mathf.Repeat(end, 1f));
    }

    void SetTime(float day) => manager.WorldTimeClock.SetNormalizedTime(day);

    // Complex edits queue several solid, fluid and foliage meshes. Do not
    // place a capsule on a floor the physics scene has not received yet.
    void BakeFixture()
    {
        var renderer = ((BlockiverseWorldPresentation)manager.Presentation).Renderer;
        for (int pass = 0; pass < 48; pass++)
        {
            manager.Presentation.RebuildDirty();
            if (renderer.PendingVisualRebuildCount == 0)
                break;
        }
        renderer.ProcessPendingColliderRebuilds(int.MaxValue);
        if (renderer.PendingVisualRebuildCount != 0 || renderer.PendingColliderRebuildCount != 0)
            throw new InvalidOperationException($"Fixture pending {renderer.PendingVisualRebuildCount} meshes and {renderer.PendingColliderRebuildCount} colliders.");
        Physics.SyncTransforms();
    }

    void Move(int px, float py, int pz)
    {
        samplingLane = false;
        var controller = rig.CharacterController;
        bool previous = controller.enabled;
        controller.enabled = false;
        origin.MatchOriginUpCameraForward(Vector3.up, Vector3.forward);
        Vector3 underCamera = new(head.position.x, origin.transform.position.y, head.position.z);
        origin.transform.position += new Vector3(px + .5f, py, pz + .5f) - underCamera;
        controller.enabled = previous;
        Physics.SyncTransforms();
        BlockiverseRigPlacement.NotifyRelocation(origin.transform);
    }

    void FillPool(Scenario mode, bool enter = true)
    {
        BlockId fill = mode == Scenario.Emberflow ? BlockRegistry.Emberflow :
            mode is Scenario.Brine or Scenario.BrinePond ? BlockRegistry.Brine : BlockRegistry.Freshwater;
        bool shallow = mode is Scenario.Wade or Scenario.FreshPond or Scenario.BrinePond;
        int floor = shallow ? -2 : -7;
        for (int dz = -1; dz <= 9; dz++)
        for (int dx = 7; dx <= 13; dx++)
        for (int dy = -7; dy < 5; dy++)
        {
            bool wall = dx == 7 || dx == 13 || dz == -1 || dz == 9;
            Block(dx, dy, dz, dy >= 0 ? BlockRegistry.Air :
                wall || dy <= floor ? BlockRegistry.Graystone : fill);
        }
        BakeFixture();
        if (enter)
            Move(x + 10, y + (shallow ? -.96f : -3f), z + 2);
        else
            Move(x + 10, y + .04f, z - 1);
    }

    void FindTemperature(bool hot)
    {
        SetTime(hot ? .25f : .75f);
        manager.SetWeather(hot ? WeatherState.Clear : WeatherState.Blizzard);
        int px = x, pz = z, py = y;
        float best = float.NegativeInfinity;
        var world = manager.World;
        for (int ax = 8; ax < world.Bounds.Width - 8; ax += 8)
        for (int az = 8; az < world.Bounds.Depth - 8; az += 8)
        {
            int ay = hot ? EnvironmentDynamicsController.FindTopBlockY(world, ax, az) + 1 : world.Bounds.Height - 8;
            if (ay < 3 || ay > world.Bounds.Height - 7 ||
                !manager.TryEvaluateEnvironment(new BlockPosition(ax, ay + 1, az), out var local))
                continue;
            float score = hot ? local.Temperature : -local.Temperature;
            if (score <= best)
                continue;
            px = ax;
            pz = az;
            py = ay;
            best = score;
        }
        for (int dx = -2; dx <= 2; dx++)
        for (int dz = -2; dz <= 3; dz++)
            world.SetBlock(new BlockPosition(px + dx, py - 1, pz + dz), hot ? BlockRegistry.PaleSand : BlockRegistry.Snowpack);
        BakeFixture();
        Move(px, py + .04f, pz);
    }

    void RecordState()
    {
        if (manager == null || manager.World == null || rig == null || head == null)
        {
            Note("state", $"world=none active={BlockiverseRuntimeState.AllowWorldInput} loops={cues?.ActiveLoopCount} title={menu.IsActiveScreen(MenuActions.TitleScreen)} music={music?.CurrentContext} rate={weather?.CurrentEmissionRate} live={water?.BubbleVolume?.LiveCount} rings={water?.RippleCount} plume={air?.FireParticles} steam={air?.SteamParticles}");
            return;
        }
        if (weather == null)
            weather = FindAnyObjectByType<BlockiverseWeatherVolume>(FindObjectsInactive.Include);
        if (water == null)
            water = FindAnyObjectByType<BlockiverseWaterView>(FindObjectsInactive.Include);
        if (lighting == null)
            lighting = FindAnyObjectByType<BlockiverseLightingCycleController>(FindObjectsInactive.Include);
        var cell = CreativeInteractionController.ToBlockPosition(head.position);
        manager.TryEvaluateEnvironment(cell, out var local);
        var bubbles = water != null ? water.BubbleVolume : null;
        string state = FormattableString.Invariant($"head={head.position.x:F2},{head.position.y:F2},{head.position.z:F2} active={BlockiverseRuntimeState.AllowWorldInput} weather={local.Weather} temp={local.Temperature:F2} precip={local.Precipitation} fog={RenderSettings.fogDensity:F4} sky={RenderSettings.ambientIntensity:F3} sun={lighting?.SunLight?.intensity:F3} flash={lighting?.ActiveSkyFlashIntensity:F3} rate={weather?.CurrentEmissionRate:F1} rain={weather?.ActiveKind} swim={rig.SwimProvider?.State} fluid={rig.SwimProvider?.Family} blend={water?.SubmergedBlend:F3} bubbles={bubbles?.CurrentEmissionRate:F1} loops={cues.ActiveLoopCount} mute={AudioListener.pause}");
        var sky = RenderSettings.skybox;
        float stars = sky != null && sky.HasProperty("_StarVisibility") ? sky.GetFloat("_StarVisibility") : -1f;
        state += FormattableString.Invariant($" shelter={weatherFeedback.Exposure.Shelter} warmth={air?.TemperatureEffect} plume={air?.FireParticles} air={air?.ThermalParticles} live={bubbles?.LiveCount} stars={stars:F3} light={RenderSettings.ambientLight.grayscale:F4} hp={vitals?.Vitals.CurrentHealth} worldVolume={sound.WorldVolume:F2} reduced={sound.ReduceEffects} music={music?.CurrentContext}");
        var lunar = sky != null && sky.HasProperty("_LunarLight") ? sky.GetVector("_LunarLight") : Vector4.zero;
        state += FormattableString.Invariant($" lunar={lunar.x:F3},{lunar.y:F3},{lunar.z:F3},{lunar.w:F3}");
        state += $" moon={lighting?.MoonPhaseIndex} rings={water?.RippleCount} eye={water?.EyeUnderwater} steam={air?.SteamParticles ?? 0} title={menu.IsActiveScreen(MenuActions.TitleScreen)}";
        if (stage is nameof(Scenario.Molten) or nameof(Scenario.Quench))
        {
            var a = manager.World.GetBlock(new BlockPosition(x, y - 1, z + 3));
            var b = manager.World.GetBlock(new BlockPosition(x + 1, y - 1, z + 4));
            state += $" source={BlockRegistry.Default.Get(a).CanonicalId} adjacent={BlockRegistry.Default.Get(b).CanonicalId}";
        }
        Note("state", state);
        if (Time.realtimeSinceStartup >= nextSources)
        {
            nextSources = Time.realtimeSinceStartup + 1f;
            if (air == null)
                air = FindAnyObjectByType<BlockiverseLocalAtmosphere>();
            sources = FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude);
            if (weather != null && weather.TryGetComponent(out ParticleSystem drops))
            {
                int count = drops.GetParticles(weatherSample);
                Vector3 velocity = Vector3.zero;
                int visible = 0;
                var view = origin.Camera;
                for (int i = 0; i < count; i++)
                {
                    velocity += weatherSample[i].totalVelocity;
                    Vector3 p = view.WorldToViewportPoint(weatherSample[i].position);
                    if (p.z > 0 && p.x >= 0 && p.y >= 0 && p.x <= 1 && p.y <= 1)
                        visible++;
                }
                velocity /= Mathf.Max(1, count);
                Note("drift", FormattableString.Invariant($"{count} {visible} {velocity.x:F3} {velocity.y:F3} {velocity.z:F3}"));
            }
            foreach (var system in FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude))
                if (system.particleCount > 0)
                    Note("particles", $"{system.name} {system.particleCount}");
        }
        foreach (var source in sources)
        {
            if (source == null || !source.isPlaying || source.clip == null)
                continue;
            float distance = Vector3.Distance(head.position, source.transform.position);
            float cutoff = source.TryGetComponent(out AudioLowPassFilter filter) && filter.enabled ? filter.cutoffFrequency : 22000f;
            Note("playing", FormattableString.Invariant($"{source.clip.name} {source.volume:F3} {distance:F2} {source.loop} {source.mute} {cutoff:F0} {source.pitch:F2} {source.name}"));
        }
    }

    sealed class Take
    {
        public int Rate;
        public int Written;
        public float[] Data;
    }

    int mixerSequence;

    // Capture the game listener only. Never touch Unity objects or block on the mixer thread.
    void OnAudioFilterRead(float[] data, int channels)
    {
        if (channels < 1)
            return;
        Interlocked.Increment(ref mixerSequence);
        try
        {
            var take = Volatile.Read(ref active);
            if (take != null)
                AppendAudio(take, data, channels);
        }
        finally
        {
            Interlocked.Increment(ref mixerSequence);
        }
    }

    static void AppendAudio(Take take, float[] data, int channels)
    {
        int at = Volatile.Read(ref take.Written);
        for (int i = 0; i + channels <= data.Length && at < take.Data.Length; i += channels)
        {
            float sample = 0f;
            for (int c = 0; c < channels; c++)
                sample += data[i + c];
            take.Data[at++] = sample / channels;
        }
        Volatile.Write(ref take.Written, at);
    }

    void RotateTake(int seconds)
    {
        // Allocate first and switch directly. Writing the previous WAV can take longer
        // than one mixer block and a stride can cross from Slow into Fast mid-sound.
        int rate = AudioSettings.outputSampleRate;
        Take next = rate > 0 && seconds > 0 ? new Take { Rate = rate, Data = new float[rate * seconds] } : null;
        var take = Interlocked.Exchange(ref active, next);
        if (take == null)
            return;
        int sequence = Volatile.Read(ref mixerSequence);
        if ((sequence & 1) != 0 && !SpinWait.SpinUntil(() => Volatile.Read(ref mixerSequence) != sequence, 100))
            throw new TimeoutException("Mixer did not finish writing the previous audio block.");
        string recording = Path.Combine(captureFolder, $"{serial:D2}-{stage}.wav");
        int length = Volatile.Read(ref take.Written);
        Note("samples", $"{Path.GetFileName(recording)} {length}");
        if (length == 0)
            return;
        using var w = new BinaryWriter(File.Create(recording));
        w.Write(0x46464952);
        w.Write(36 + 2 * length);
        w.Write(0x45564157);
        w.Write(0x20746d66);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(take.Rate);
        w.Write(take.Rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write(0x61746164);
        w.Write(length * 2);
        for (int i = 0; i < length; i++)
            w.Write((short)Mathf.RoundToInt(Mathf.Clamp(take.Data[i], -1f, 1f) * 32767f));
    }
}
#endif
