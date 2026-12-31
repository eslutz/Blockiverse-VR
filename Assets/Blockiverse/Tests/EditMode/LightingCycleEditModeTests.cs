using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class LightingCycleEditModeTests
    {
        [TestCase(BlockiverseProject.BootScenePath)]
        [TestCase(BlockiverseProject.MultiplayerTestScenePath)]
        [TestCase(BlockiverseProject.ServerScenePath)]
        public void AuthoredWorldScenesStartWithTheSameCalendar(string path)
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var clocks = new List<WorldTimeClock>();
                foreach (var root in scene.GetRootGameObjects())
                    clocks.AddRange(root.GetComponentsInChildren<WorldTimeClock>(true));
                Assert.That(clocks.Count, Is.EqualTo(1), path);
                var clock = clocks[0];
                Assert.That(clock.DayLengthSeconds, Is.EqualTo(1920f), path);
                Assert.That(clock.NormalizedTime, Is.EqualTo(WorldTimeClock.DefaultStartNormalizedTime), path);
                clock.AdvanceRuntime(1200f);
                Assert.That(clock.NormalizedTime, Is.EqualTo(WorldTimeClock.NightStartNormalizedTime).Within(.0001f), path);
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void DawnCalendarRoundTripsEveryTickAndKeepsSleepOnTheSameTimeline()
        {
            for (int tick = 0; tick < SimulationTime.TicksPerDay; tick++)
            {
                float phase = SimulationTime.SolarPhase(tick);
                if (WorldConstants.IsDay(phase) != (tick < 24000) || SimulationTime.SolarTick(phase) != tick)
                    Assert.Fail($"Calendar mismatch at tick {tick}, phase {phase}.");
            }
            Assert.That(SimulationTime.SolarPhase(9600), Is.EqualTo(.25f));
            Assert.That(SimulationTime.SolarPhase(29760), Is.EqualTo(.75f));
            var owner = new GameObject("Dawn clock");
            try
            {
                var clock = owner.AddComponent<WorldTimeClock>();
                clock.ResetForWorld(0);
                Assert.That(clock.NormalizedTime, Is.EqualTo(.05f));
                Assert.That(clock.DayLengthSeconds, Is.EqualTo(1920f));
                clock.AdvanceRuntime(1200f);
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(24000));
                Assert.That(clock.NormalizedTime, Is.EqualTo(.55f));
                int charged = 0;
                clock.Ticked += ticks => { if (clock.AdvancingSleep) charged += ticks; };
                Assert.That(clock.AdvanceSleep(5000, stillSleeping: () => charged < 1234), Is.EqualTo(1234));
                Assert.That(clock.AdvancingSleep, Is.False);
                Assert.That(clock.AdvanceSleep(14400), Is.EqualTo(14400 - 1234));
                Assert.That(charged, Is.EqualTo(14400));
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(38400));
                Assert.That(clock.DayIndex, Is.EqualTo(1));
                Assert.That(clock.NormalizedTime, Is.EqualTo(.05f));
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void SolarJumpsFreezeAndLegacyCalendarRestoresPreserveElapsedProgress()
        {
            var owner = new GameObject("Saved clock");
            try
            {
                var clock = owner.AddComponent<WorldTimeClock>();
                clock.ResetForWorld(8L * SimulationTime.TicksPerDay + 23999);
                clock.AdvanceRuntime(.025f);
                Assert.That(clock.Fraction, Is.EqualTo(.5d).Within(.0001d));
                Assert.That(WorldTimeClock.IsDay(clock.NormalizedTime), Is.True);
                long savedTick = clock.TotalElapsedTicks;
                clock.SetNormalizedTime(.75f);
                clock.SetTimeScale(0);
                var saved = clock.CaptureCalendar();
                clock.ResetForWorld(0);
                clock.RestoreCalendar(saved, savedTick);
                clock.AdvanceRuntime(60);
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(savedTick));
                Assert.That(clock.NormalizedTime, Is.EqualTo(.75f));
                Assert.That(clock.Fraction, Is.EqualTo(.5d).Within(.0001d));
                clock.SetTimeScale(1f);
                clock.AdvanceRuntime(.025f);
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(savedTick + 1));
                Assert.That(clock.DayIndex, Is.EqualTo(8));
                clock.RestoreCalendar(default, 30000);
                Assert.That(clock.Calendar, Is.EqualTo(WorldCalendar.Legacy));
                Assert.That(clock.DayIndex, Is.EqualTo(1));
                Assert.That(clock.NormalizedTime, Is.EqualTo(.47f).Within(.00001f));
                clock.ResetForWorld(0);
                Assert.That(clock.Calendar, Is.EqualTo(WorldCalendar.Dawn));
                Assert.That(clock.NormalizedTime, Is.EqualTo(.05f));
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void WorldTimeClockWrapsNormalizedTime()
        {
            var host = new GameObject("World Time Clock");

            try
            {
                WorldTimeClock clock = host.AddComponent<WorldTimeClock>();
                clock.Configure(dayLengthSeconds: 10.0f, startNormalizedTime: 0.9f, timeScale: 1.0f);

                clock.Tick(2.5f);

                Assert.That(clock.NormalizedTime, Is.EqualTo(0.15f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void RuntimeAdvanceStopsWhileGameIsPaused()
        {
            var host = new GameObject("World Time Clock");

            try
            {
                WorldTimeClock clock = host.AddComponent<WorldTimeClock>();
                clock.Configure(dayLengthSeconds: 10.0f, startNormalizedTime: 0.25f, timeScale: 1.0f);

                BlockiverseRuntimeState.SetRouterState(isGamePaused: true, allowWorldInput: false);
                clock.AdvanceRuntime(1.0f);

                Assert.That(clock.NormalizedTime, Is.EqualTo(0.25f).Within(0.001f));
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(0));

                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
                clock.AdvanceRuntime(1.0f);

                Assert.That(clock.NormalizedTime, Is.EqualTo(0.35f).Within(0.001f));
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(WorldConstants.TicksPerSecond));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void WorldTimeClockRestoreElapsedTicksMatchesContinuousTickAcrossDayWraps()
        {
            const float dayLengthSeconds = 10.0f;
            const float startNormalizedTime = 0.9f;
            const long ticks = 730; // ticksPerDay = 200, so this spans three full day wraps.

            var restoredHost = new GameObject("Restored World Time Clock");
            var tickedHost = new GameObject("Ticked World Time Clock");

            try
            {
                WorldTimeClock restored = restoredHost.AddComponent<WorldTimeClock>();
                restored.Configure(dayLengthSeconds, startNormalizedTime, timeScale: 1.0f);
                restored.RestoreElapsedTicks(ticks);

                long ticksPerDay = (long)(dayLengthSeconds * WorldConstants.TicksPerSecond);
                float expected = (startNormalizedTime + (ticks % ticksPerDay) / (float)ticksPerDay) % 1.0f;

                Assert.That(restored.NormalizedTime, Is.EqualTo(expected).Within(0.001f));
                Assert.That(restored.TotalElapsedTicks, Is.EqualTo(ticks));

                WorldTimeClock ticked = tickedHost.AddComponent<WorldTimeClock>();
                ticked.Configure(dayLengthSeconds, startNormalizedTime, timeScale: 1.0f);
                ticked.Tick(ticks / (float)WorldConstants.TicksPerSecond);

                Assert.That(restored.NormalizedTime, Is.EqualTo(ticked.NormalizedTime).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(restoredHost);
                Object.DestroyImmediate(tickedHost);
            }
        }

        [TestCase(72)]
        [TestCase(90)]
        [TestCase(120)]
        public void FullDayAtDisplayRateStaysAlignedWithTheSavedClock(int frequency)
        {
            var host = new GameObject("Day Clock");
            try
            {
                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
                WorldTimeClock clock = host.AddComponent<WorldTimeClock>();
                const float start = 0.22f;
                clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, start, 1f);
                float frame = 1f / frequency;
                int frames = frequency * (int)WorldTimeClock.DefaultDayLengthSeconds;
                for (int i = 0; i < frames; i++)
                    clock.AdvanceRuntime(frame);

                float beforeSave = clock.NormalizedTime;
                Assert.That(beforeSave, Is.EqualTo(start).Within(0.000001f));
                clock.RestoreElapsedTicks(clock.TotalElapsedTicks);
                Assert.That(clock.NormalizedTime, Is.EqualTo(beforeSave).Within(1.01f / WorldConstants.TicksPerDay));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void RestoringAbsoluteTimeDiscardsPreviousPartialTick()
        {
            var host = new GameObject("Fractional Clock");
            try
            {
                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
                WorldTimeClock clock = host.AddComponent<WorldTimeClock>();
                clock.Configure(1200f, 0.25f, 1f);
                clock.AdvanceRuntime(0.04f);
                clock.RestoreElapsedTicks(9123);
                clock.AdvanceRuntime(0.025f);
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(9123));
                clock.AdvanceRuntime(0.025f);
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(9124));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void WorldTimeClockRestoreElapsedTicksZeroReturnsStartPhase()
        {
            var host = new GameObject("World Time Clock");

            try
            {
                WorldTimeClock clock = host.AddComponent<WorldTimeClock>();
                clock.Configure(dayLengthSeconds: 10.0f, startNormalizedTime: 0.9f, timeScale: 1.0f);

                clock.RestoreElapsedTicks(0);

                Assert.That(clock.NormalizedTime, Is.EqualTo(0.9f).Within(0.001f));
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void OnlyLightAndClearWeatherStatesUseTheGeometryDeck()
        {
            // Device feedback (Eric, 2026-08-25): under heavy precipitation the deck's near-total
            // coverage turns its dissolved rim into what reads on screen as a hard edge -- a
            // property of viewing a bounded disc edge-on, not something a wider world-space fade
            // band fixes. The deck's geometric depth is also invisible at that coverage anyway, so
            // heavy states drop it and rely on the skybox veil alone, which has no rim to see.
            //
            // Pinned exhaustively over every state rather than spot-checked, so adding a new
            // WeatherState forces a decision here instead of silently defaulting one way or another.
            var expectDeck = new System.Collections.Generic.Dictionary<WeatherState, bool>
            {
                [WeatherState.Clear] = true,
                [WeatherState.PartlyCloudy] = true,
                [WeatherState.Overcast] = true,
                [WeatherState.LightRain] = false,
                [WeatherState.HeavyRain] = false,
                [WeatherState.Thunderstorm] = false,
                [WeatherState.LightSnow] = false,
                [WeatherState.HeavySnow] = false,
                [WeatherState.Blizzard] = false,
                [WeatherState.Fog] = false,
            };

            foreach (WeatherState weather in System.Enum.GetValues(typeof(WeatherState)))
            {
                Assert.That(expectDeck, Does.ContainKey(weather),
                    $"{weather} has no expectation recorded here -- a new state must be a deliberate choice.");
                Assert.That(BlockiverseLightingCycleController.WeatherUsesCloudDeck(weather), Is.EqualTo(expectDeck[weather]),
                    $"{weather} deck usage does not match the recorded policy.");
            }
        }

        [Test]
        public void LightingCycleEvaluatorKeepsNightDimmerThanDay()
        {
            LightingCycleState day = LightingCycleEvaluator.Evaluate(0.25f);
            LightingCycleState night = LightingCycleEvaluator.Evaluate(0.75f);

            Assert.That(day.SunIntensity, Is.GreaterThan(0.9f));
            Assert.That(night.SunIntensity, Is.LessThan(0.1f));
            Assert.That(day.AmbientColor.grayscale, Is.LessThan(0.35f));
            Assert.That(night.AmbientColor.grayscale, Is.LessThan(day.AmbientColor.grayscale));
            Assert.That(day.SunRotation.eulerAngles, Is.Not.EqualTo(night.SunRotation.eulerAngles));
        }

        [Test]
        public void LightingCycleEvaluatorMovesSunAcrossOppositeHorizons()
        {
            Vector3 sunriseDirection = SunDirection(LightingCycleEvaluator.Evaluate(0.0f).SunRotation);
            Vector3 noonDirection = SunDirection(LightingCycleEvaluator.Evaluate(0.25f).SunRotation);
            Vector3 sunsetDirection = SunDirection(LightingCycleEvaluator.Evaluate(0.5f).SunRotation);
            Vector3 midnightDirection = SunDirection(LightingCycleEvaluator.Evaluate(0.75f).SunRotation);

            Assert.That(Mathf.Abs(sunriseDirection.y), Is.LessThan(0.35f));
            Assert.That(noonDirection.y, Is.GreaterThan(0.95f));
            Assert.That(Mathf.Abs(sunsetDirection.y), Is.LessThan(0.35f));
            Assert.That(midnightDirection.y, Is.LessThan(-0.95f));
            Assert.That(
                Vector3.Dot(HorizontalDirection(sunriseDirection), HorizontalDirection(sunsetDirection)),
                Is.LessThan(-0.95f));
        }

        static Vector3 SunDirection(Quaternion sunRotation)
        {
            return -(sunRotation * Vector3.forward);
        }

        static Vector3 HorizontalDirection(Vector3 direction)
        {
            direction.y = 0.0f;
            return direction.normalized;
        }

        [Test]
        public void LightingCycleAppliesShadowCastingSun()
        {
            var host = new GameObject("Lighting Cycle");

            try
            {
                WorldTimeClock clock = host.AddComponent<WorldTimeClock>();
                clock.Configure(dayLengthSeconds: 10.0f, startNormalizedTime: 0.25f, timeScale: 1.0f);
                Light light = host.AddComponent<Light>();
                BlockiverseLightingCycleController controller = host.AddComponent<BlockiverseLightingCycleController>();

                controller.Configure(clock, light);

                Assert.That(light.type, Is.EqualTo(LightType.Directional));
                Assert.That(light.shadows, Is.Not.EqualTo(LightShadows.None),
                    "The sun must cast shadows; the controller re-applies this every LateUpdate.");
                Assert.That(light.shadowStrength, Is.GreaterThan(0.0f));
                Assert.That(controller.IsMoonPrimary, Is.False, "Midday should be driven by the sun.");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void LightingCycleHandsTheDirectionalLightToTheMoonAtNight()
        {
            var host = new GameObject("Lighting Cycle");

            try
            {
                WorldTimeClock clock = host.AddComponent<WorldTimeClock>();
                clock.Configure(dayLengthSeconds: 10.0f, startNormalizedTime: 0.75f, timeScale: 1.0f);
                Light light = host.AddComponent<Light>();
                BlockiverseLightingCycleController controller = host.AddComponent<BlockiverseLightingCycleController>();

                controller.Configure(clock, light);

                Assert.That(controller.IsMoonPrimary, Is.True, "Midnight should be driven by the moon.");
                Assert.That(light.intensity, Is.GreaterThan(0.0f),
                    "A moonlit night must not be pitch black.");

                // The moon has to light the ground from ABOVE. The regression this guards is the
                // single light pitching a full 360 degrees, which put it under the terrain at
                // midnight so N dot L was zero on every upward face no matter its intensity.
                Vector3 towardLight = -(host.transform.rotation * Vector3.forward);
                Assert.That(towardLight.y, Is.GreaterThan(0.95f));

                // A fresh clock sits on day 0, i.e. a NEW moon -- the dimmest phase. It must still
                // LIGHT the world, or the darkest night is the unplayable one again.
                Assert.That(controller.MoonPhaseIndex, Is.EqualTo(0));
                Assert.That(light.intensity, Is.GreaterThan(0.0f));

                // It no longer casts, and that is deliberate. Once a full moon renders at 1/15 of
                // noon a new moon sits at a quarter of that, below the intensity where a shadow
                // pass buys anything visible -- so the whole shadow-caster sweep over every loaded
                // chunk is skipped. The brighter phases still cast; see the assertion below.
                Assert.That(light.intensity,
                    Is.LessThan(BlockiverseLightingCycleController.MinimumShadowCastingIntensity));
                Assert.That(light.shadows, Is.EqualTo(LightShadows.None));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void MoonlitNightIsNavigableAndScalesWithMoonPhase()
        {
            LightingCycleState day = LightingCycleEvaluator.Evaluate(0.25f);
            LightingCycleState fullMoon = LightingCycleEvaluator.Evaluate(0.75f, moonPhaseIndex: 4);
            LightingCycleState newMoon = LightingCycleEvaluator.Evaluate(0.75f, moonPhaseIndex: 0);

            // Asserted against the evaluator's own constant rather than a copy of the number, so
            // retuning the moon updates one place.
            //
            // The ratios MUST be taken in linear space -- the project renders in Linear colour
            // space, and doing this arithmetic on gamma components is the bug that once left night
            // at roughly half its intended radiance.
            //
            // Note this is deliberately NOT the gameplay sky-light ladder's 4/15. That ladder is a
            // 0-15 visibility/spawn/crop scale, and adopting it as a render target put a full-moon
            // night at ~55% of noon once displayed -- brighter than an overcast afternoon.
            // EnvironmentLightComputer still owns the gameplay ladder and is unchanged.
            float expected = LightingCycleEvaluator.FullMoonRadianceFraction;

            float directionalRatio = fullMoon.MoonIntensity * LinearLuminance(fullMoon.MoonColor) /
                                     (day.SunIntensity * LinearLuminance(day.SunColor));
            Assert.That(directionalRatio, Is.EqualTo(expected).Within(0.005f));

            float ambientRatio = LinearLuminance(fullMoon.AmbientColor) / LinearLuminance(day.AmbientColor);
            Assert.That(ambientRatio, Is.EqualTo(expected).Within(0.005f),
                "Ambient and directional must agree on how bright a full-moon night is.");

            Assert.That(expected, Is.LessThan(4.0f / 15.0f),
                "The render target is deliberately dimmer than the gameplay sky-light ladder.");

            Assert.That(fullMoon.IsMoonPrimary, Is.True);
            Assert.That(newMoon.MoonIntensity, Is.LessThan(fullMoon.MoonIntensity));
            Assert.That(newMoon.MoonIntensity, Is.GreaterThan(0.0f),
                "Even a new moon keeps a floor so night is never unplayable.");

            // The shadow-pass boundary now falls BETWEEN the phases, which is the intended
            // consequence of dimming the moon: a bright night still casts, the darkest one skips
            // the whole shadow-caster sweep over every loaded chunk.
            Assert.That(
                fullMoon.MoonIntensity,
                Is.GreaterThan(BlockiverseLightingCycleController.MinimumShadowCastingIntensity),
                "A full moon must still cast, or moonlit shadows are gone from the game entirely.");
            Assert.That(
                newMoon.MoonIntensity,
                Is.LessThan(BlockiverseLightingCycleController.MinimumShadowCastingIntensity));

            // Still unmistakably night, and phase still reads.
            Assert.That(ambientRatio, Is.LessThan(0.12f));
            Assert.That(fullMoon.AmbientColor.grayscale, Is.GreaterThan(newMoon.AmbientColor.grayscale));
        }

        [Test]
        public void TwilightIsNotDarkerThanMidnight()
        {
            // Regression: ambient used to be keyed off the same curve as the sun, so at the exact
            // horizon crossing neither body contributed AND ambient had already collapsed to the
            // night value — making dawn and dusk darker than midnight.
            LightingCycleState midnight = LightingCycleEvaluator.Evaluate(0.75f);
            LightingCycleState dusk = LightingCycleEvaluator.Evaluate(0.5f);
            LightingCycleState dawn = LightingCycleEvaluator.Evaluate(0.0f);

            Assert.That(
                LinearLuminance(dusk.AmbientColor),
                Is.GreaterThan(LinearLuminance(midnight.AmbientColor)));
            Assert.That(
                LinearLuminance(dawn.AmbientColor),
                Is.GreaterThan(LinearLuminance(midnight.AmbientColor)));
        }

        // Rec. 709 luminance of the colour as the renderer actually sees it.
        static float LinearLuminance(Color color)
        {
            Color linear = color.linear;
            return 0.2126f * linear.r + 0.7152f * linear.g + 0.0722f * linear.b;
        }

        [Test]
        public void MoonPhaseAdvancesOncePerGameDayOnAnEightDayCycle()
        {
            var host = new GameObject("World Time Clock");

            try
            {
                WorldTimeClock clock = host.AddComponent<WorldTimeClock>();
                clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, 0.75f, timeScale: 1.0f);

                clock.RestoreElapsedTicks(0);
                Assert.That(BlockiverseLightingCycleController.ResolveMoonPhaseIndex(clock), Is.EqualTo(0));

                clock.RestoreElapsedTicks(WorldConstants.TicksPerDay * 4L);
                Assert.That(BlockiverseLightingCycleController.ResolveMoonPhaseIndex(clock), Is.EqualTo(4));

                // Wraps every eight days, so day 8 is a new moon again.
                clock.RestoreElapsedTicks(WorldConstants.TicksPerDay * 8L);
                Assert.That(BlockiverseLightingCycleController.ResolveMoonPhaseIndex(clock), Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void EmitterRangeAndBrightnessAreIndependentOfSourceLevel()
        {
            Assert.That(GlowwickLightManager.GetLightRange(BlockRegistry.Glowwick), Is.EqualTo(8f));
            Assert.That(GlowwickLightManager.GetLightRange(BlockRegistry.LumenLamp), Is.EqualTo(20f));
            Assert.That(GlowwickLightManager.GetLightRange(BlockRegistry.Lantern), Is.EqualTo(12f));
            Assert.That(GlowwickLightManager.GetLightRange(BlockRegistry.Campfire), Is.EqualTo(10f));
            Assert.That(GlowwickLightManager.GetLightIntensity(BlockRegistry.SparkFlare),
                Is.GreaterThan(GlowwickLightManager.GetLightIntensity(BlockRegistry.Glowwick)));
            Assert.That(GlowwickLightManager.GetLightIntensity(BlockRegistry.Campfire),
                Is.GreaterThan(GlowwickLightManager.GetLightIntensity(BlockRegistry.Lantern)));
        }

        [Test]
        public void HangingLanternSharesThePunctualBudgetAndLeavesADarkPost()
        {
            var registry = BlockRegistry.Default;
            var world = new VoxelWorld(new WorldBounds(48, 32, 48), 16, 42);
            var cell = new BlockPosition(3, 3, 3);
            var floor = new BlockPosition(3, 2, 3);
            world.SetBlock(floor, BlockRegistry.LanternPost);
            world.SetBlock(cell, BlockRegistry.Lantern);
            for (int x = 0; x < 30; x++)
                world.SetBlock(new BlockPosition(x, 26, 42), BlockRegistry.Glowwick);
            var index = new VoxelEmitterIndex(world, registry);
            var host = new GameObject("Post lighting");
            try
            {
                var lights = host.AddComponent<GlowwickLightManager>();
                lights.Configure(world, registry, sharedEmitters: index);
                Assert.That(world.GetBlock(cell), Is.EqualTo(BlockRegistry.Lantern));
                Assert.That(lights.TryGetLight(cell, out var light));
                Assert.That(light.range, Is.EqualTo(LightSources.Lantern.Radius));
                Assert.That(light.intensity, Is.EqualTo(GlowwickLightManager.CalibratedIntensity(
                    LightSources.Lantern, GlowwickLightManager.LightColorForBlock(BlockRegistry.Lantern))).Within(.001f));
                Assert.That(lights.ActiveLightCount, Is.EqualTo(GlowwickLightManager.MaxRuntimePointLights));
                Assert.That(index.Count, Is.EqualTo(31));
                var scratch = new List<BlockPosition>();
                index.CollectVisualSources(cell, cell, scratch);
                CollectionAssert.AreEqual(new[] { cell }, scratch);
                var probe = new BlockPosition(5, 3, 3);
                Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, probe, default, scratch,
                    out float pool), Is.EqualTo(1f));
                Assert.That(pool, Is.Positive);
                world.SetBlock(cell, BlockRegistry.Air);
                Assert.That(lights.IsTrackingEmitter(cell), Is.False);
                Assert.That(world.GetBlock(floor), Is.EqualTo(BlockRegistry.LanternPost));
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void NearbyEmittersWinLightSlotsOverDistantOnes()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(64, 64, 64), chunkSize: 16, seed: 7);
            var host = new GameObject("Glowwick Light Manager");
            host.transform.position = Vector3.zero;

            try
            {
                // Fill every slot with emitters far from the viewer, the way world-generated
                // emberflow deep underground used to starve every torch the player placed.
                int placed = 0;
                for (int x = 0; x < 63 && placed < GlowwickLightManager.MaxRuntimePointLights; x += 2)
                {
                    world.SetBlock(new BlockPosition(x, 60, 60), BlockRegistry.Emberflow, trackChange: false);
                    placed++;
                }

                GlowwickLightManager manager = host.AddComponent<GlowwickLightManager>();
                manager.Configure(world, registry);

                Assert.That(manager.ActiveLightCount, Is.EqualTo(GlowwickLightManager.MaxRuntimePointLights));

                var nearPosition = new BlockPosition(1, 1, 1);
                world.SetBlock(nearPosition, BlockRegistry.Glowwick);

                Assert.That(manager.TryGetLight(nearPosition, out Light light), Is.True,
                    "A torch placed next to the player must take a light slot from a distant emitter.");
                Assert.That(light, Is.Not.Null);
                Assert.That(manager.ActiveLightCount, Is.EqualTo(GlowwickLightManager.MaxRuntimePointLights),
                    "The budget must stay capped.");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [TestCase(28, 28)]
        [TestCase(2, 1)]
        public void ExactlyOneEmitterOwnsTheShadowSlotSoTheShaderCanTrustTheSliceIndex(int x, int z)
        {
            // The voxel shader picks an occlusion term per light: a real shadow map for a light
            // that owns a shadow slice, the baked per-face emitterReach gate for one that does
            // not. That split is only correct because the shadow slot is rationed here -- if two
            // emitters cast at once, two of them would bypass the bake, and if none did, the
            // sub-block shadow the fix exists to show would never be drawn.
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(32, 32, 32), chunkSize: 16, seed: 31);
            var host = new GameObject("Glowwick Light Manager");
            host.transform.position = Vector3.zero;

            var nearPosition = new BlockPosition(1, 2, 2);
            var farPosition = new BlockPosition(x, 2, z);

            try
            {
                world.SetBlock(nearPosition, BlockRegistry.Glowwick, trackChange: false);
                world.SetBlock(farPosition, BlockRegistry.LumenLamp, trackChange: false);

                GlowwickLightManager manager = host.AddComponent<GlowwickLightManager>();
                manager.Configure(world, registry);

                Assert.That(manager.ActiveLightCount, Is.EqualTo(2),
                    "Both emitters are well inside the runtime light budget.");
                Assert.That(manager.TryGetLight(nearPosition, out Light nearLight), Is.True);
                Assert.That(manager.TryGetLight(farPosition, out Light farLight), Is.True);

                int casters = 0;
                if (nearLight.shadows != LightShadows.None)
                    casters++;
                if (farLight.shadows != LightShadows.None)
                    casters++;

                // Asserted as a count rather than naming which light wins: selection ranks by
                // distance to Camera.main when one exists, and EditMode gives no guarantee about
                // that. The count is the invariant the shader actually depends on.
                Assert.That(casters, Is.EqualTo(GlowwickLightManager.MaxShadowCastingLights),
                    "Exactly MaxShadowCastingLights emitters may cast. Any other number breaks the "
                    + "shader's assumption that a shadow slice identifies the one emitter whose "
                    + "occlusion is resolved by its cube map instead of the block-resolution bake.");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void VoxelLightSamplerDarkensTunnelWithDistanceFromOpening()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 8, seed: 1);

            for (int x = 0; x < world.Bounds.Width; x++)
            {
                for (int y = 0; y < world.Bounds.Height; y++)
                {
                    for (int z = 0; z < world.Bounds.Depth; z++)
                        world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);
                }
            }

            for (int x = 0; x < 6; x++)
                world.SetBlock(new BlockPosition(x, 3, 3), BlockRegistry.Air, trackChange: false);

            float entrance = VoxelLightSampler.SampleAirLight(world, registry, new BlockPosition(0, 3, 3));
            float interior = VoxelLightSampler.SampleAirLight(world, registry, new BlockPosition(5, 3, 3));

            Assert.That(entrance, Is.GreaterThan(interior));
            Assert.That(interior, Is.LessThan(0.55f));
        }

        [Test]
        public void VoxelLightSamplerGivesSealedRoomNoSkyLight()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 8, seed: 31);
            for (int y = 0; y < world.Bounds.Height; y++)
            for (int z = 0; z < world.Bounds.Depth; z++)
            for (int x = 0; x < world.Bounds.Width; x++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);

            var room = new BlockPosition(4, 4, 4);
            world.SetBlock(room, BlockRegistry.Air, trackChange: false);

            // "A room with no windows or light source should be dark."
            Assert.That(VoxelLightSampler.SampleSkyExposure(world, registry, room), Is.EqualTo(0.0f));
            Assert.That(VoxelLightSampler.SampleAirLight(world, registry, room), Is.EqualTo(0.0f));
        }

        [Test]
        public void VoxelLightSamplerTunnelFadesToNoLightBeyondProbeDistance()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(32, 8, 8), chunkSize: 8, seed: 32);
            for (int y = 0; y < world.Bounds.Height; y++)
            for (int z = 0; z < world.Bounds.Depth; z++)
            for (int x = 0; x < world.Bounds.Width; x++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);

            // A tunnel from the open x=0 edge running 24 blocks in.
            for (int x = 0; x < 24; x++)
                world.SetBlock(new BlockPosition(x, 3, 3), BlockRegistry.Air, trackChange: false);

            float mouth = VoxelLightSampler.SampleSkyExposure(world, registry, new BlockPosition(0, 3, 3));
            float mid = VoxelLightSampler.SampleSkyExposure(world, registry, new BlockPosition(6, 3, 3));
            float deep = VoxelLightSampler.SampleSkyExposure(world, registry, new BlockPosition(20, 3, 3));

            // "A cave or tunnel should get darker the deeper you go in until there is no light."
            Assert.That(mouth, Is.GreaterThan(mid));
            Assert.That(mid, Is.GreaterThan(deep));
            Assert.That(deep, Is.EqualTo(0.0f));
        }

        [Test]
        public void AFireSixtyFourMetresAwayKeepsItsCoreAndPoolWithoutARuntimeSlot()
        {
            var world = new VoxelWorld(new WorldBounds(80, 8, 8), 8, 110);
            var registry = BlockRegistry.CreateDefault();
            var fire = new BlockPosition(64, 1, 4);
            for (int i = 0; i < GlowwickLightManager.MaxRuntimePointLights; i++)
                world.SetBlock(new BlockPosition(i, 1, 0), BlockRegistry.Emberflow);
            world.SetBlock(fire, BlockRegistry.Campfire);
            world.SetBlock(new BlockPosition(65, 0, 4), BlockRegistry.Graystone);
            var host = new GameObject("Distant light");
            try
            {
                var manager = host.AddComponent<GlowwickLightManager>();
                manager.Configure(world, registry, host.AddComponent<Camera>());
                Assert.That(manager.ActiveLightCount, Is.EqualTo(GlowwickLightManager.MaxRuntimePointLights));
                Assert.That(manager.TryGetLight(fire, out _), Is.False);
                var mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(8, 0, 0), out _, out var passable,
                    emitters: new VoxelEmitterIndex(world, registry));
                bool core = false, pool = false;
                for (int i = 0; i < passable.Vertices.Count; i++)
                    core |= passable.Vertices[i].y == 1f + 4f / 16 && passable.Colors[i].b >= .6f;
                for (int i = 0; i < mesh.Vertices.Count; i++)
                {
                    Vector3 v = mesh.Vertices[i];
                    Color c = mesh.Colors[i];
                    pool |= v.y == 1f && v.x >= 65f && c.g == 1f && c.a > .5f && c.a < .95f;
                }
                Assert.That(core, Is.True);
                Assert.That(pool, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void RecessedLampLightsTheOpenCornerButNotASealedWall()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 108);
            var lamp = new BlockPosition(4, 2, 4);
            world.SetBlock(lamp, BlockRegistry.LumenLamp);
            world.SetBlock(new BlockPosition(4, 1, 4), BlockRegistry.Graystone);
            var sources = new List<BlockPosition> { lamp };
            var cell = new BlockPosition(5, 0, 4);
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, cell, default,
                sources, out float pool), Is.Zero, "The sill hides the lamp.");
            Assert.That(pool, Is.Negative, "Cool diffuse light reaches the open corner.");
            world.SetBlock(new BlockPosition(5, 2, 4), BlockRegistry.Graystone);
            VoxelLightSampler.SampleEmitterReach(world, registry, cell, default, sources, out pool);
            Assert.That(pool, Is.Zero, "The enclosed lamp cannot leak through the sill.");
        }

        [Test]
        public void BakedPoolFollowsVisibleSourcesAndDisappearsWhenTheWickIsFlooded()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 8, 8), 8, 108);
            var wick = new BlockPosition(6, 1, 2);
            var lamp = new BlockPosition(9, 1, 2);
            world.SetBlock(wick, BlockRegistry.Glowwick);
            var index = new VoxelEmitterIndex(world, registry);
            world.BlockChanged += change => index.ApplyChange(change);
            var sources = new List<BlockPosition>();
            float Sample(int x)
            {
                sources.Clear();
                index.CollectInRange(default, new BlockPosition(15, 7, 7), sources);
                VoxelLightSampler.SampleEmitterReach(world, registry, new BlockPosition(x, 1, 2),
                    new BlockPosition(0, 1, 0), sources, out float pool);
                return pool;
            }
            Assert.That(Sample(8), Is.GreaterThan(0f));
            Assert.That(Sample(7), Is.GreaterThan(Sample(8)));
            world.SetBlock(lamp, BlockRegistry.LumenLamp);
            Assert.That(Sample(8), Is.LessThan(0f), "A stronger, cool lamp wins regardless of chunk.");
            world.SetBlock(lamp, BlockRegistry.Air);
            world.SetBlock(new BlockPosition(7, 1, 2), BlockRegistry.Graystone);
            Assert.That(Sample(8), Is.Zero, "A wall blocks the light pool.");
            // West-facing wall just above the lip. The face ray grazes the
            // blocker, while the cell centre sees the top of the wick.
            var ledge = new BlockPosition(8, 2, 2);
            var normal = new BlockPosition(-1, 0, 0);
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, ledge, normal, sources,
                out float bounce), Is.Zero, "The lip blocks direct illumination.");
            Assert.That(bounce, Is.Positive, "The air above the lip still receives light.");
            world.SetBlock(new BlockPosition(7, 2, 2), BlockRegistry.Graystone);
            VoxelLightSampler.SampleEmitterReach(world, registry, ledge, normal, sources, out bounce);
            Assert.That(bounce, Is.Zero, "A full wall must stop indirect light too.");
            world.SetBlock(new BlockPosition(7, 2, 2), BlockRegistry.Air);
            world.SetBlock(new BlockPosition(6, 2, 2), BlockRegistry.Freshwater);
            Assert.That(Sample(5), Is.Zero);
            world.SetBlock(new BlockPosition(6, 2, 2), BlockRegistry.Air);
            Assert.That(Sample(5), Is.GreaterThan(0f));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void OnlyTheDoorFaceTowardTheSourceReceivesTheLightPool(bool highEdge, bool outside)
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var registry = BlockRegistry.Default;
            var sill = new BlockPosition(8, 1, 8);
            world.RegisterDoorFrame(sill, true, highEdge);
            world.SetBlock(sill, BlockRegistry.Doorleaf, false);
            world.SetBlock(new BlockPosition(8, 2, 8), BlockRegistry.DoorleafUpper, false);
            world.SetBlock(new BlockPosition(8, 1, outside ? 10 : 6), BlockRegistry.LumenLamp, false);
            var mesh = ChunkMeshBuilder.Build(world, registry, default, out _, out _,
                emitters: new VoxelEmitterIndex(world, registry));
            int lit = 0, unlit = 0;
            for (int i = 0; i < mesh.Triangles.Count; i += 3)
            {
                Vector3 a = mesh.Vertices[mesh.Triangles[i]];
                Vector3 b = mesh.Vertices[mesh.Triangles[i + 1]];
                Vector3 c = mesh.Vertices[mesh.Triangles[i + 2]];
                if (a.z < 8 || a.z > 9 || a.z != b.z || a.z != c.z) continue;
                bool facesSource = (Vector3.Cross(b - a, c - a).z > 0) == outside;
                if (facesSource) lit++;
                else unlit++;
                for (int n = 0; n < 3; n++)
                {
                    int j = mesh.Triangles[i + n];
                    Assert.That(mesh.Colors[j].g, Is.EqualTo(facesSource ? 1f : 0f));
                    Assert.That(mesh.Colors[j].a < .5f, Is.EqualTo(facesSource), "Cool light pool");
                }
            }
            Assert.That(lit, Is.Positive);
            Assert.That(unlit, Is.EqualTo(lit));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ClosedDoorSeparatesExteriorLumenFromInteriorCampfireAtAChunkSeam(bool positive)
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 32), 16, 6401);
            var registry = BlockRegistry.Default;
            var sill = new BlockPosition(8, 1, 16);
            var upper = new BlockPosition(8, 2, 16);
            var fire = new BlockPosition(9, 1, 14);
            var lumen = new BlockPosition(8, 1, 18);
            var floor = new BlockPosition(8, 1, 13);
            var normal = new BlockPosition(0, 1, 0);
            for (int x = 0; x < 16; x++)
            {
                for (int y = 1; y <= 3; y++)
                    world.SetBlock(new BlockPosition(x, y, 16),
                        x == 4 && y == 2 ? BlockRegistry.ClearpaneGlass : BlockRegistry.WorkPlank, false);
                for (int z = 12; z < 20; z++)
                {
                    world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.Graystone, false);
                    world.SetBlock(new BlockPosition(x, 4, z), BlockRegistry.WorkPlank, false);
                }
            }
            world.RegisterDoorFrame(sill, true, positive);
            world.SetBlock(sill, BlockRegistry.Doorleaf, false);
            world.SetBlock(upper, BlockRegistry.DoorleafUpper, false);
            world.SetBlock(lumen, BlockRegistry.LumenLamp, false);
            world.SetBlock(fire, BlockRegistry.Campfire, false);
            var sky = new VoxelSkyLightMap(world, registry);
            var index = new VoxelEmitterIndex(world, registry);
            var queue = new ChunkRebuildQueue(world, sky, index);
            var host = new GameObject("Door, window and opposing light sources");
            try
            {
                var camera = host.AddComponent<Camera>();
                camera.transform.position = new Vector3(8.5f, 2, 13.5f);
                var lights = host.AddComponent<GlowwickLightManager>();
                lights.Configure(world, registry, camera);
                Assert.That(lights.TryGetLight(fire, out var warm));
                Assert.That(lights.TryGetLight(lumen, out var cool));
                Assert.That(warm.shadows, Is.Not.EqualTo(LightShadows.None));
                Assert.That(cool.shadows, Is.EqualTo(LightShadows.None));

                float Direct(BlockPosition at, params BlockPosition[] sources) =>
                    VoxelLightSampler.SampleEmitterReach(world, registry, at, normal, sources);
                Assert.That(Direct(floor, lumen), Is.Zero);
                Assert.That(Direct(floor, fire), Is.EqualTo(1f));
                Assert.That(Direct(sill, lumen), Is.EqualTo(positive ? 0f : 1f));
                Assert.That(Direct(sill, fire), Is.EqualTo(positive ? 1f : 0f));
                Assert.That(VoxelLightSampler.DoorSky(world, registry, sill, BlockRegistry.Doorleaf, sky, null),
                    Is.Positive, "The doorway retains room-side ambient fill.");
                foreach (var pair in new[] { new[] { fire, lumen }, new[] { lumen, fire } })
                {
                    Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, floor, normal, pair, out var pool),
                        Is.Zero, "The fire cannot grant unshadowed direct light to the Lumen behind the door.");
                    Assert.That(pool, Is.Positive, "The visible warm source still lights the room.");
                }

                foreach (bool open in new[] { true, false })
                {
                    world.SetBlock(sill, open ? BlockRegistry.DoorleafOpen : BlockRegistry.Doorleaf);
                    world.SetBlock(upper, open ? BlockRegistry.DoorleafUpperOpen : BlockRegistry.DoorleafUpper);
                    var dirty = queue.DrainDirtyChunks();
                    Assert.That(dirty, Does.Contain(new ChunkCoordinate(0, 0, 0)));
                    Assert.That(dirty, Does.Contain(new ChunkCoordinate(0, 0, 1)));
                    Assert.That(Direct(floor, lumen), Is.EqualTo(open ? 1f : 0f));
                    Assert.That(Direct(floor, fire, lumen), Is.EqualTo(open ? 1f : 0f));
                }
            }
            finally
            {
                queue.Detach();
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void EmitterReachIsBlockedByASolidWall()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 8, 8), chunkSize: 16, seed: 33);

            // Floor at y=0, wall at x=8, glowwick on the floor at x=4.
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 8; z++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.Graystone, trackChange: false);
            for (int y = 1; y < 8; y++)
            for (int z = 0; z < 8; z++)
                world.SetBlock(new BlockPosition(8, y, z), BlockRegistry.Graystone, trackChange: false);
            world.SetBlock(new BlockPosition(4, 1, 4), BlockRegistry.Glowwick, trackChange: false);

            var emitters = new List<BlockPosition> { new(4, 1, 4) };
            var up = new BlockPosition(0, 1, 0);

            // Floor cell beside the torch (the face's air neighbour is the cell above the floor).
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, new BlockPosition(3, 1, 4), up, emitters),
                Is.EqualTo(1.0f));
            // Floor cell on the far side of the wall: in range (8 blocks of a 9-block torch) but occluded.
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, new BlockPosition(12, 1, 4), up, emitters),
                Is.EqualTo(0.0f), "Light must not pass through a solid wall.");
        }

        [Test]
        public void EmitterReachIsBlockedByTheGround()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 16, 8), chunkSize: 8, seed: 34);

            // Solid ground from y=0..7, a one-block cave at y=3, a torch on the surface at y=8.
            for (int x = 0; x < 8; x++)
            for (int y = 0; y < 8; y++)
            for (int z = 0; z < 8; z++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);
            world.SetBlock(new BlockPosition(4, 3, 4), BlockRegistry.Air, trackChange: false);
            world.SetBlock(new BlockPosition(4, 8, 4), BlockRegistry.Glowwick, trackChange: false);

            var emitters = new List<BlockPosition> { new(4, 8, 4) };

            // The cave's floor face (looking up into the cave cell) is 5 blocks below the torch —
            // well inside range — with solid rock in between.
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, new BlockPosition(4, 3, 4), new BlockPosition(0, 1, 0), emitters),
                Is.EqualTo(0.0f), "Light must not pass through the ground into a cave.");

            // Whereas the surface right next to the torch is lit.
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, new BlockPosition(3, 8, 4), new BlockPosition(0, 1, 0), emitters),
                Is.EqualTo(1.0f));
        }

        [Test]
        public void EmitterReachIgnoresEmittersBehindTheFace()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 8, seed: 35);
            world.SetBlock(new BlockPosition(4, 0, 4), BlockRegistry.Graystone, trackChange: false);
            world.SetBlock(new BlockPosition(4, 3, 4), BlockRegistry.Glowwick, trackChange: false);

            var emitters = new List<BlockPosition> { new(4, 3, 4) };

            // The stone's TOP face looks up toward the torch: reachable.
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, new BlockPosition(4, 1, 4), new BlockPosition(0, 1, 0), emitters),
                Is.EqualTo(1.0f));
            // Its BOTTOM face looks away from the torch: the realtime light's N·L is zero there,
            // so the bake must agree and not mark it reachable.
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, new BlockPosition(4, -1, 4), new BlockPosition(0, -1, 0), emitters),
                Is.EqualTo(0.0f));
        }

        [Test]
        public void EmitterReachRespectsEachEmittersOwnRange()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(32, 4, 4), chunkSize: 32, seed: 36);
            for (int x = 0; x < 32; x++)
                world.SetBlock(new BlockPosition(x, 0, 1), BlockRegistry.Graystone, trackChange: false);
            world.SetBlock(new BlockPosition(0, 1, 1), BlockRegistry.Glowwick, trackChange: false);

            var emitters = new List<BlockPosition> { new(0, 1, 1) };
            var up = new BlockPosition(0, 1, 0);

            // The face seven blocks along is inside the eight-block radius.
            // The one at eight is just outside, accounting for the height of the wick.
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, new BlockPosition(7, 1, 1), up, emitters), Is.EqualTo(1f));
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, new BlockPosition(8, 1, 1), up, emitters), Is.Zero);
            Assert.That(VoxelLightSampler.SampleEmitterReach(world, registry, new BlockPosition(20, 1, 1), up, emitters), Is.EqualTo(0.0f));
        }

        [Test]
        public void APlacedWickGoesDarkUnderLiquidAndRelightsOnDrainWhileTheLampKeepsWorking()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 8, 37);
            var wick = new BlockPosition(6, 7, 6);
            var cover = new BlockPosition(6, 8, 6);
            var beside = new BlockPosition(7, 7, 6);
            world.SetBlock(wick, BlockRegistry.Glowwick);
            world.SetBlock(cover, BlockRegistry.Freshwater);
            var host = new GameObject("Flooded lights");
            try
            {
                var manager = host.AddComponent<GlowwickLightManager>();
                manager.Configure(world, registry);
                var emitters = new VoxelEmitterIndex(world, registry);
                world.BlockChanged += change => emitters.ApplyChange(change);

                void Check(bool lit)
                {
                    Assert.That(manager.TryGetLight(wick, out _), Is.EqualTo(lit));
                    Assert.That(manager.IsTrackingEmitter(wick), Is.EqualTo(lit));
                    Assert.That(emitters.Contains(wick), Is.EqualTo(lit));
                    Assert.That(new VoxelEmitterIndex(world, registry).Contains(wick), Is.EqualTo(lit));
                    Assert.That(emitters.Count, Is.EqualTo(manager.ActiveEmitterCount));
                }

                Check(false);
                world.SetBlock(cover, BlockRegistry.BrineFlow);
                Check(false);
                world.SetBlock(wick, BlockRegistry.LumenLamp);
                Check(true);
                world.SetBlock(wick, BlockRegistry.Glowwick);
                Check(false);
                world.SetBlock(cover, BlockRegistry.Emberflow);
                Check(false);
                Assert.That(manager.TryGetLight(cover, out _), Is.True);
                world.SetBlock(cover, BlockRegistry.Air);
                Check(true);
                world.SetBlock(beside, BlockRegistry.Freshwater);
                Check(true);
                world.SetBlock(cover, BlockRegistry.FreshwaterFlow);
                Check(false);
                world.SetBlock(cover, BlockRegistry.Air);
                Check(true);
                Assert.That(manager.ActiveLightCount, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void VoxelEmitterIndexTracksPlacementRemovalAndRangeQueries()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(32, 32, 32), chunkSize: 16, seed: 37);
            world.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.Glowwick, trackChange: false);
            world.SetBlock(new BlockPosition(30, 30, 30), BlockRegistry.Campfire, trackChange: false);

            var index = new VoxelEmitterIndex(world, registry);
            Assert.That(index.Count, Is.EqualTo(2));
            Assert.That(index.Contains(new BlockPosition(2, 2, 2)), Is.True);

            var near = new List<BlockPosition>();
            index.CollectInRange(new BlockPosition(0, 0, 0), new BlockPosition(15, 15, 15), near);
            Assert.That(near, Is.EquivalentTo(new[] { new BlockPosition(2, 2, 2) }),
                "Range queries must not return emitters outside the box even when their chunk overlaps it.");

            // Live changes route through ApplyChange (as ChunkRebuildQueue does).
            world.BlockChanged += change => index.ApplyChange(change);
            world.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.Air);
            world.SetBlock(new BlockPosition(5, 5, 5), BlockRegistry.LumenLamp);

            Assert.That(index.Count, Is.EqualTo(2));
            Assert.That(index.Contains(new BlockPosition(2, 2, 2)), Is.False);
            Assert.That(index.Contains(new BlockPosition(5, 5, 5)), Is.True);
        }

        [Test]
        public void VoxelLightSamplerBrightensTunnelNearEmissiveBlocks()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 8, seed: 12);
            for (int y = 0; y < world.Bounds.Height; y++)
            for (int z = 0; z < world.Bounds.Depth; z++)
            for (int x = 0; x < world.Bounds.Width; x++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);

            var air = new BlockPosition(4, 4, 4);
            world.SetBlock(air, BlockRegistry.Air, trackChange: false);
            float unlit = VoxelLightSampler.SampleAirLight(world, registry, air);

            world.SetBlock(new BlockPosition(4, 4, 5), BlockRegistry.LumenLamp, trackChange: false);
            float lit = VoxelLightSampler.SampleAirLight(world, registry, air);

            Assert.That(lit, Is.GreaterThan(unlit));
            Assert.That(lit, Is.EqualTo(1f));

            var cover = new BlockPosition(4, 5, 5);
            world.SetBlock(cover, BlockRegistry.Freshwater);
            Assert.That(VoxelLightSampler.SampleAirLight(world, registry, air), Is.EqualTo(lit));
            world.SetBlock(new BlockPosition(4, 4, 5), BlockRegistry.Glowwick);
            Assert.That(VoxelLightSampler.SampleAirLight(world, registry, air), Is.EqualTo(unlit));
            world.SetBlock(cover, BlockRegistry.Air);
            Assert.That(VoxelLightSampler.SampleAirLight(world, registry, air), Is.EqualTo(8f / 15f));
        }

        [Test]
        public void GlowwickLightManagerIdentifiesEmissiveBlocksAndEffectPosition()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            Vector3 position = GlowwickLightManager.GetLightPosition(new BlockPosition(2, 4, 6));

            Assert.That(position.x, Is.EqualTo(2.5f).Within(0.001f));
            Assert.That(position.y, Is.GreaterThan(4.75f));
            Assert.That(position.z, Is.EqualTo(6.5f).Within(0.001f));
            Assert.That(GlowwickLightManager.IsLightEmitter(BlockRegistry.Glowwick,   registry), Is.True);
            Assert.That(GlowwickLightManager.IsLightEmitter(BlockRegistry.BuildTable, registry), Is.False);
        }

        [Test]
        public void BlockEmissiveLightValuesMatchCanonical()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();

            registry.TryGet(BlockRegistry.Glowwick,           out BlockDefinition glowwick);
            registry.TryGet(BlockRegistry.Campfire,           out BlockDefinition campfire);
            registry.TryGet(BlockRegistry.LumenLamp,          out BlockDefinition lumenLamp);
            registry.TryGet(BlockRegistry.SparkFlare,         out BlockDefinition sparkFlare);
            registry.TryGet(BlockRegistry.LumenQuartzCluster, out BlockDefinition lumenQuartz);
            registry.TryGet(BlockRegistry.StaropalGeode,      out BlockDefinition staropal);
            registry.TryGet(BlockRegistry.Graystone,          out BlockDefinition graystone);

            Assert.That(glowwick.EmissiveLight,   Is.EqualTo(8));
            Assert.That(campfire.EmissiveLight,   Is.EqualTo(12));
            Assert.That(lumenLamp.EmissiveLight,  Is.EqualTo(18));
            Assert.That(sparkFlare.EmissiveLight, Is.EqualTo(15));

            // Natural cave light (voxel_world_environment_effects.md §5.3). These shipped at 0 for a
            // long time, so caves stayed dark even though GlowwickLightManager already carried
            // bespoke colours for both.
            Assert.That(lumenQuartz.EmissiveLight, Is.EqualTo(7));
            Assert.That(staropal.EmissiveLight,    Is.EqualTo(5));

            Assert.That(graystone.EmissiveLight,  Is.EqualTo(0));
        }

        [Test]
        public void AllCanonicalEmissiveBlocksAreRecognizedAsLightEmitters()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();

            Assert.That(GlowwickLightManager.IsLightEmitter(BlockRegistry.Glowwick,           registry), Is.True);
            Assert.That(GlowwickLightManager.IsLightEmitter(BlockRegistry.Campfire,           registry), Is.True);
            Assert.That(GlowwickLightManager.IsLightEmitter(BlockRegistry.LumenLamp,          registry), Is.True);
            Assert.That(GlowwickLightManager.IsLightEmitter(BlockRegistry.SparkFlare,         registry), Is.True);
            Assert.That(GlowwickLightManager.IsLightEmitter(BlockRegistry.Emberflow,          registry), Is.True);
            Assert.That(GlowwickLightManager.IsLightEmitter(BlockRegistry.LumenQuartzCluster, registry), Is.True);
            Assert.That(GlowwickLightManager.IsLightEmitter(BlockRegistry.StaropalGeode,      registry), Is.True);
        }

        [Test]
        public void CaveCrystalsLightCropsEnoughForReedsAndBerriesButNotGrain()
        {
            // Adopting the canonical 7/5 is a deliberate GAMEPLAY change: ResolveCropLight
            // feeds SampleAirLight to FarmingService.TickGrowth, which gates on
            // MinLight (grain 8, berry 7, reed 5). This pins how far that reaches so it cannot drift
            // into "grain grows underground" unnoticed.
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 8, seed: 44);

            for (int y = 0; y < world.Bounds.Height; y++)
            for (int z = 0; z < world.Bounds.Depth; z++)
            for (int x = 0; x < world.Bounds.Width; x++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);

            var air = new BlockPosition(4, 4, 4);
            world.SetBlock(air, BlockRegistry.Air, trackChange: false);
            world.SetBlock(new BlockPosition(4, 4, 5), BlockRegistry.LumenQuartzCluster, trackChange: false);

            int quartzLight = Mathf.RoundToInt(
                Mathf.Clamp01(VoxelLightSampler.SampleAirLight(world, registry, air)) * 15.0f);
            Assert.That(quartzLight, Is.EqualTo(7),
                "Lumen quartz should light an adjacent cell to exactly its canonical level.");

            world.SetBlock(new BlockPosition(4, 4, 5), BlockRegistry.StaropalGeode, trackChange: false);
            int staropalLight = Mathf.RoundToInt(
                Mathf.Clamp01(VoxelLightSampler.SampleAirLight(world, registry, air)) * 15.0f);
            Assert.That(staropalLight, Is.EqualTo(5));

            // Berry MinLight 7 and reed MinLight 5 are reachable; grain MinLight 8 is not.
            Assert.That(quartzLight, Is.LessThan(8));
        }

        [Test]
        public void GlowwickLightManagerCreatesPointLightsForPlacedEmissiveBlocks()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 4, seed: 19);
            var host = new GameObject("Glowwick Light Manager");
            var lightPosition = new BlockPosition(1, 1, 1);

            try
            {
                world.SetBlock(lightPosition, BlockRegistry.LumenLamp, trackChange: false);

                GlowwickLightManager manager = host.AddComponent<GlowwickLightManager>();
                manager.Configure(world, registry);

                Assert.That(manager.ActiveEmitterCount, Is.EqualTo(1));
                Assert.That(manager.ActiveLightCount, Is.EqualTo(1));
                Assert.That(manager.TryGetLight(lightPosition, out Light light), Is.True);
                Assert.That(light, Is.Not.Null);
                Assert.That(light.type, Is.EqualTo(LightType.Point));
                Assert.That(light.intensity, Is.GreaterThan(0.0f));
                Assert.That(light.range, Is.GreaterThanOrEqualTo(4.0f));
                Assert.That(light.shadows, Is.EqualTo(LightShadows.Hard),
                    "The nearest emitter must own the shadow slot: the voxel shader routes exactly "
                    + "the lights that have a shadow slice past the baked per-face gate.");
                Assert.That(light.shadowStrength, Is.EqualTo(1.0f).Within(0.001f),
                    "The shadow map is this light's only occluder now, so its strength alone "
                    + "decides how dark an emitter shadow is. Anything below 1 leaks punctual "
                    + "light through walls.");

                world.SetBlock(lightPosition, BlockRegistry.Air);

                Assert.That(manager.ActiveEmitterCount, Is.EqualTo(0));
                Assert.That(manager.ActiveLightCount, Is.EqualTo(0));
                Assert.That(manager.TryGetLight(lightPosition, out _), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void AFrontierColumnsRestoredEmittersGetRuntimeLights()
        {
            // ADR 0013: saved edits reapply without BlockChanged, so the column hook indexes them.
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(32, 32, 32), chunkSize: 16, seed: 7);
            var host = new GameObject("Frontier Glowwick Light Manager");
            try
            {
                GlowwickLightManager manager = host.AddComponent<GlowwickLightManager>();
                manager.Configure(world, registry);
                var lamp = new BlockPosition(-8, 10, 8);
                world.RecordUnloadedChange(lamp, BlockRegistry.Glowwick);
                world.LoadFrontierColumn(-1, 0);
                world.ReapplyChanges(-1, 0);
                Assert.That(manager.IsTrackingEmitter(lamp), Is.False, "no event announced it");

                manager.LoadColumn(-1, 0);
                Assert.That(manager.IsTrackingEmitter(lamp), Is.True);

                manager.UnloadColumn(-1, 0);
                world.UnloadFrontierColumn(-1, 0);
                Assert.That(manager.IsTrackingEmitter(lamp), Is.False);
                Assert.That(manager.TryGetLight(lamp, out _), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
