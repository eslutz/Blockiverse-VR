using System.Collections;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class EnvironmentAudioRigPlayModeTests
    {
        [UnityTest]
        public IEnumerator BootUsesIndependentWindBedsAndRotatesStrokesOnOneWaterVoice()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var player = Object.FindAnyObjectByType<BlockiverseAudioCuePlayer>();
            var original = player.FeedbackSettings;
            var mix = new GameObject("Environmental audio test").AddComponent<BlockiverseFeedbackSettings>();
            mix.AmbienceVolume = 1f;
            player.ConfigureFeedbackSettings(mix);
            try
            {
                foreach (var (cue, name, seconds) in new[]
                {
                    (BlockiverseAudioCue.WindLoop, "wind_loop", 28),
                    (BlockiverseAudioCue.SnowWindLoop, "snow_wind_loop", 26),
                    (BlockiverseAudioCue.RainLightLoop, "rain_light_loop", 24),
                    (BlockiverseAudioCue.RainHeavyLoop, "rain_heavy_loop", 28),
                    (BlockiverseAudioCue.DayAmbienceLoop, "day_ambience_loop", 26),
                    (BlockiverseAudioCue.NightAmbienceLoop, "night_ambience_loop", 32),
                    (BlockiverseAudioCue.CaveAmbienceLoop, "cave_ambience_loop", 22),
                    (BlockiverseAudioCue.TorchLoop, "torch_loop", 18),
                    (BlockiverseAudioCue.CampfireLoop, "campfire_loop", 28),
                    (BlockiverseAudioCue.EmberflowLoop, "emberflow_loop", 22),
                    (BlockiverseAudioCue.MoltenShore, "emberflow_loop", 22),
                    (BlockiverseAudioCue.WaterfallLoop, "waterfall_loop", 21),
                    (BlockiverseAudioCue.EmberfallLoop, "emberfall_loop", 19),
                })
                {
                    Assert.That(player.StartLoop(cue), Is.True, name);
                    var voice = player.GetComponentsInChildren<AudioSource>()
                        .Single(s => s.clip != null && s.clip.name == name);
                    Assert.That(voice.pitch, Is.EqualTo(1f));
                    Assert.That(voice.clip.loadType, Is.EqualTo(AudioClipLoadType.Streaming));
                    Assert.That(voice.clip.length, Is.EqualTo(seconds).Within(.05f));
                    player.StopLoop(cue);
                }

                string latest = null;
                void Listen(BlockiverseAudioCue cue, AudioClip take)
                {
                    if (cue == BlockiverseAudioCue.EmberPop) latest = take.name;
                }
                player.CuePlayed += Listen;
                try
                {
                    foreach (var take in new[] { "01", "02", "03", "01" })
                    {
                        latest = null;
                        player.PlayCueAt(BlockiverseAudioCue.EmberPop, Vector3.one);
                        Assert.That(latest, Is.EqualTo("ember_pop_" + take));
                    }
                }
                finally
                {
                    player.CuePlayed -= Listen;
                    player.StopEmberPop();
                }

                mix.WeatherVolume = 0f;
                player.PlaySwimStroke(true);
                var motion = player.GetComponentsInChildren<AudioSource>()
                    .Single(s => s.clip != null && s.clip.name == "swim_stroke");
                var filter = motion.GetComponent<AudioLowPassFilter>();
                Assert.That(filter.cutoffFrequency, Is.EqualTo(1250).Within(1));
                player.PlaySwimStroke(false);
                Assert.That(motion.clip.name, Is.EqualTo("swim_stroke_02"));
                Assert.That(filter.enabled, Is.False);
                player.PlaySwimStroke(true);
                Assert.That(motion.clip.name, Is.EqualTo("swim_stroke_03"));
                Assert.That(filter.enabled, Is.True);
                player.PlaySwimStroke(false);
                Assert.That(motion.clip.name, Is.EqualTo("swim_stroke"));
                motion.Stop();
            }
            finally
            {
                player.StopAllLoops();
                player.ConfigureFeedbackSettings(original);
                Object.Destroy(mix.gameObject);
            }
        }
    }

    public sealed class EnvironmentFeedbackPlayModeTests
    {
        GameObject host;
        GameObject viewer;
        Material material;
        AudioClip clip;
        float priorFrameTime;

        [SetUp]
        public void SetUp()
        {
            priorFrameTime = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            BlockiverseRuntimeState.SetRouterState(false, true);
            host = new GameObject("Environment fixture");
            viewer = new GameObject("Viewer");
            if (Object.FindAnyObjectByType<AudioListener>() == null)
                viewer.AddComponent<AudioListener>();
            material = new Material(Shader.Find("Sprites/Default"));
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = priorFrameTime;
            BlockiverseRuntimeState.Reset();
            if (host != null)
                Object.Destroy(host);
            Object.Destroy(viewer);
            Object.Destroy(material);
            if (clip != null)
                Object.Destroy(clip);
            // Finish deferred destruction before the next fixture looks up a listener.
            yield return null;
        }

        [UnityTest]
        public IEnumerator WindDrivesBothRainSystemsAndSnowNeverEmitsRainCollisions()
        {
            var volume = host.AddComponent<BlockiverseWeatherVolume>();
            volume.Configure(viewer.transform, material, null, null);
            volume.SetPrecipitation(PrecipitationKind.Rain, .7f, rainWindMetersPerSecond: 2f);
            yield return new WaitForSeconds(.9f);

            var rain = host.GetComponent<ParticleSystem>();
            var sampler = host.GetComponentsInChildren<ParticleSystem>().Single(system => system.collision.enabled);
            foreach (var system in new[] { rain, sampler })
            {
                var drift = system.velocityOverLifetime;
                Assert.That(drift.enabled, Is.True);
                Assert.That(drift.space, Is.EqualTo(ParticleSystemSimulationSpace.World));
                Assert.That(drift.x.mode, Is.EqualTo(ParticleSystemCurveMode.TwoConstants));
                Assert.That(drift.y.mode, Is.EqualTo(drift.x.mode));
                Assert.That(drift.z.mode, Is.EqualTo(drift.x.mode));
                Assert.That(drift.x.constantMax, Is.EqualTo(2f));
                Assert.That(system.shape.position.x, Is.LessThan(0f));
                Assert.That(system.particleCount, Is.GreaterThan(0));
            }
            var properties = new MaterialPropertyBlock();
            rain.GetComponent<ParticleSystemRenderer>().GetPropertyBlock(properties);
            var mask = properties.GetTexture("_BaseMap");
            Assert.That(mask, Is.Not.Null.And.Not.SameAs(Texture2D.whiteTexture));
            Assert.That(mask.mipmapCount, Is.GreaterThan(1));
            sampler.GetComponent<ParticleSystemRenderer>().GetPropertyBlock(properties);
            Assert.That(properties.GetTexture("_BaseMap"), Is.SameAs(mask));

            var drops = new ParticleSystem.Particle[8];
            Assert.That(rain.GetParticles(drops), Is.GreaterThan(0));
            Assert.That(drops[0].totalVelocity.y, Is.LessThan(-7f));
            Assert.That(drops[0].totalVelocity.x, Is.GreaterThan(.5f));

            volume.SetPrecipitation(PrecipitationKind.Snow, 1f);
            yield return new WaitForSeconds(BlockiverseWeatherVolume.RampSeconds);
            Assert.That(volume.CurrentEmissionRate, Is.EqualTo(BlockiverseWeatherVolume.MaxSnowParticlesPerSecond).Within(.1f));
            Assert.That(rain.particleCount, Is.GreaterThan(0));
            Assert.That(sampler.isPlaying, Is.False);
            Assert.That(sampler.particleCount, Is.Zero);
            Assert.That(volume.SplashSamplerRate, Is.Zero);
            volume.SetPrecipitation(PrecipitationKind.Snow, 1f, reducedParticles: true);
            Assert.That(rain.particleCount, Is.Zero, "Do not leave a full blizzard alive for the old lifetime.");
            yield return new WaitForSeconds(1.3f);
            Assert.That(volume.CurrentEmissionRate, Is.EqualTo(BlockiverseWeatherVolume.MaxSnowParticlesPerSecond *
                BlockiverseWeatherVolume.ReducedDensity).Within(.1f));
            Assert.That(rain.particleCount, Is.GreaterThan(0));
            volume.SetPrecipitation(PrecipitationKind.None, 0f);
            yield return new WaitForSeconds(1.3f);
            foreach (var system in host.GetComponentsInChildren<ParticleSystem>())
                Assert.That(system.particleCount, Is.Zero);
            volume.SetPrecipitation(PrecipitationKind.Rain, 1f);
            yield return new WaitForSeconds(.55f);
            Assert.That(rain.particleCount, Is.GreaterThan(0));
            volume.enabled = false;
            Assert.That(volume.CurrentEmissionRate, Is.Zero);
            foreach (var system in host.GetComponentsInChildren<ParticleSystem>())
                Assert.That(system.particleCount, Is.Zero);
            Object.Destroy(host);
            yield return null;
            yield return null;
            Assert.That(mask == null, Is.True, "Weather mask leaked across worlds.");
        }

        [UnityTest]
        public IEnumerator ColdBreathBuildsInWispsAndClearsImmediatelyOnShelterOrReduction()
        {
            var air = host.AddComponent<BlockiverseLocalAtmosphere>();
            void Set(ThermalEffect effect, bool reduced = false) =>
                air.SetSources(viewer.transform, material, null, null, effect, .2f, reduced);

            Set(ThermalEffect.ColdBreath);
            yield return new WaitForSeconds(.04f);
            Assert.That(air.ThermalParticles, Is.InRange(1, 2), "Don't flash all eight particles at once.");
            var fog = host.transform.Find("Air temperature").GetComponent<ParticleSystem>();
            var renderer = fog.GetComponent<ParticleSystemRenderer>();
            Assert.That(renderer.maxParticleSize, Is.LessThanOrEqualTo(.10f));
            Assert.That(fog.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
            yield return new WaitForSeconds(.30f);
            var samples = new ParticleSystem.Particle[32];
            int count = fog.GetParticles(samples);
            Assert.That(count, Is.EqualTo(8));
            for (int i = 0; i < count; i++)
            {
                Assert.That(samples[i].startColor.a, Is.LessThanOrEqualTo(36));
                Assert.That(samples[i].position.z, Is.GreaterThan(.60f));
            }
            Set(ThermalEffect.None);
            Assert.That(air.ThermalParticles, Is.Zero);
            Set(ThermalEffect.ColdBreath);
            yield return new WaitForSeconds(.1f);
            Assert.That(air.ThermalParticles, Is.InRange(2, 4));
            Set(ThermalEffect.ColdBreath, true);
            yield return new WaitForSeconds(.4f);
            Assert.That(air.ThermalParticles, Is.Zero, "A scheduled puff must not survive reduced particles.");
            Set(ThermalEffect.ColdBreath);
            yield return new WaitForSeconds(.34f);
            Assert.That(air.ThermalParticles, Is.EqualTo(8));
            yield return new WaitForSeconds(1.1f);
            Assert.That(air.ThermalParticles, Is.Zero, "Leave a clear pause between breaths.");
        }

        [UnityTest]
        public IEnumerator FlameAndBreathCanOverlapAndStopIndependently()
        {
            var air = host.AddComponent<BlockiverseLocalAtmosphere>();
            var fire = new Vector3(3f, 1f, 4f);
            air.SetSources(viewer.transform, material, fire, null, ThermalEffect.ColdBreath, .5f, false);
            yield return new WaitForSeconds(.15f);
            Assert.That(air.FireParticles, Is.Positive);
            Assert.That(air.ThermalParticles, Is.Positive);
            var plume = host.transform.Find("Campfire plume").GetComponent<ParticleSystem>();
            Assert.That(plume.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
            viewer.transform.SetPositionAndRotation(Vector3.right * 7f, Quaternion.Euler(-90f, 70f, 0f));
            yield return null;
            var samples = new ParticleSystem.Particle[48];
            int count = plume.GetParticles(samples);
            Assert.That(count, Is.Positive);
            for (int i = 0; i < count; i++)
                Assert.That(Vector3.Distance(fire, samples[i].position), Is.LessThan(1f));
            air.SetSources(viewer.transform, material, null, null, ThermalEffect.WarmDust, .5f, false);
            yield return new WaitForSeconds(.2f);
            Assert.That(air.FireParticles, Is.Zero);
            Assert.That(air.ThermalParticles, Is.Positive);
            var temperature = host.transform.Find("Air temperature").GetComponent<ParticleSystem>();
            var properties = new MaterialPropertyBlock();
            temperature.GetComponent<ParticleSystemRenderer>().GetPropertyBlock(properties);
            var mask = properties.GetTexture("_BaseMap");
            Assert.That(mask, Is.Not.Null.And.Not.SameAs(Texture2D.whiteTexture));
            Assert.That(properties.GetTexture("_MainTex"), Is.SameAs(mask));
            Assert.That(temperature.main.maxParticles, Is.LessThanOrEqualTo(32));
            int motes = temperature.GetParticles(samples);
            foreach (var mote in samples.Take(motes))
            {
                Vector3 offset = Vector3.ProjectOnPlane(mote.position - viewer.transform.position, Vector3.up);
                Assert.That(offset.magnitude, Is.GreaterThan(1.9f), "Vertical gaze must not collapse the dust onto the player.");
            }
            Assert.That(samples.Take(motes).Any(p => p.startSize >= .14f), Is.True, "A visible dust wisp");
            Assert.That(samples.Take(motes).Any(p => p.startSize < .10f), Is.True, "Fine dust in the same gust");
            air.SetSources(viewer.transform, material, null, fire, ThermalEffect.WarmDust, .5f, true);
            yield return new WaitForSeconds(.16f);
            Assert.That(air.ThermalParticles, Is.Zero);
            Assert.That(air.FireParticles, Is.Positive);
            air.enabled = false;
            Assert.That(air.FireParticles, Is.Zero);
            Assert.That(air.TemperatureEffect, Is.EqualTo(ThermalEffect.None));
            Object.Destroy(host);
            yield return null;
            yield return null;
            Assert.That(mask == null, Is.True, "A destroyed atmosphere retained its mask.");
        }

        [UnityTest]
        public IEnumerator RainSteamAndCoolingPuffHaveIndependentLifetimes()
        {
            var air = host.AddComponent<BlockiverseLocalAtmosphere>();
            Vector3 point = new(2f, 1f, 3f);
            air.SetSources(viewer.transform, material, null, null, ThermalEffect.None, .6f, false, point);
            yield return new WaitForSeconds(.32f);
            Assert.That(air.SteamParticles, Is.InRange(1, 16));
            Assert.That(air.Quenching, Is.False);
            air.EmitQuench(point, material);
            air.SetSources(viewer.transform, material, null, null, ThermalEffect.None, .6f, false);
            yield return new WaitForSeconds(.08f);
            Assert.That(air.Quenching, Is.True);
            Assert.That(air.SteamParticles, Is.EqualTo(13));
            yield return new WaitForSeconds(1.04f);
            Assert.That(air.SteamParticles, Is.Zero);
            air.SetSources(viewer.transform, material, null, null, ThermalEffect.None, .6f, true, point);
            yield return new WaitForSeconds(.32f);
            Assert.That(air.SteamParticles, Is.Zero, "Reduced particles suppress wisps above hot rock.");
            air.EmitQuench(point, material);
            air.enabled = false;
            Assert.That(air.SteamParticles, Is.Zero);
        }

        [UnityTest]
        public IEnumerator UnderwaterFilterFollowsTheStrokeAndQuenchStaysOnTheBlock()
        {
            var audio = host.AddComponent<BlockiverseAudioCuePlayer>();
            clip = AudioClip.Create("touching fluids", 24000, 1, 8000, false);
            foreach (var cue in new[] { BlockiverseAudioCue.SwimStroke, BlockiverseAudioCue.WaterSplash,
                BlockiverseAudioCue.Quench })
                audio.ConfigureClip(cue, clip);
            audio.PlaySwimStroke(true);
            var filter = host.GetComponentInChildren<AudioLowPassFilter>();
            Assert.That(filter.isActiveAndEnabled, Is.True);
            Assert.That(filter.cutoffFrequency, Is.EqualTo(1250).Within(1));
            audio.PlaySwimStroke(false);
            Assert.That(filter.enabled, Is.False);
            audio.PlaySwimStroke(true);
            audio.PlayCue(BlockiverseAudioCue.WaterSplash);
            Assert.That(filter.enabled, Is.False);
            var point = new Vector3(2f, 1f, 3f);
            audio.PlayCueAt(BlockiverseAudioCue.Quench, point);
            host.transform.position = Vector3.forward * 6f;
            yield return null;
            var steam = Object.FindObjectsByType<AudioSource>().Single(s => s.clip == clip && s.spatialBlend == 1f);
            Assert.That(steam.transform.position, Is.EqualTo(point));
            Assert.That(steam.maxDistance, Is.EqualTo(8f));
            audio.enabled = false;
            Assert.That(steam.clip, Is.Null);
            audio.PlayCueAt(BlockiverseAudioCue.Quench, point);
            Assert.That(steam.clip, Is.Null, "Disabled players must not re-open a voice.");
        }

        [UnityTest]
        public IEnumerator RainCrossfadesAlongsideAnchoredFireAndMenuCancelsBothSides()
        {
            // Audio fades use real mixer time, independent of accelerated test frames.
            Time.captureDeltaTime = 0f;
            var settings = host.AddComponent<BlockiverseFeedbackSettings>();
            var audio = host.AddComponent<BlockiverseAudioCuePlayer>();
            audio.ConfigureFeedbackSettings(settings);
            var feedback = host.AddComponent<WeatherFeedbackController>();
            // The test supplies synthetic precipitation samples. A previously
            // loaded Boot scene may still have live weather and a MainCamera.
            // Pin the poller to our empty fixture so it cannot overwrite them.
            feedback.Configure(audio, manager: viewer.AddComponent<CreativeWorldManager>());
            clip = AudioClip.Create("environment fixture", 32000, 1, 8000, false);
            foreach (var cue in new[] { BlockiverseAudioCue.RainLightLoop, BlockiverseAudioCue.RainHeavyLoop,
                BlockiverseAudioCue.CampfireLoop, BlockiverseAudioCue.ThunderNear })
                audio.ConfigureClip(cue, clip);

            var fire = new Vector3(2f, 1f, 3f);
            audio.BlendLoop(BlockiverseAudioCue.CampfireLoop, .9f, worldPosition: fire);
            feedback.SendMessage("UpdatePrecipitationLoop", Rain(.3f));
            yield return new WaitForSeconds(.55f);
            var fireSource = Object.FindObjectsByType<AudioSource>().Single(source => source.clip == clip && source.spatialBlend == 1f);
            var drizzle = host.GetComponentsInChildren<AudioSource>().Single(source => source.clip == clip);
            Assert.That(drizzle.volume, Is.InRange(.05f, .30f));
            yield return new WaitForSecondsRealtime(1.9f);
            Assert.That(drizzle.volume, Is.GreaterThan(.48f));

            host.transform.position = Vector3.one * 5f;
            feedback.SendMessage("UpdatePrecipitationLoop", Rain(.8f));
            yield return new WaitForSeconds(.10f);
            Assert.That(audio.ActiveLoopCount, Is.EqualTo(3));
            Assert.That(fireSource.transform.position, Is.EqualTo(fire));
            Assert.That(drizzle.volume, Is.InRange(.01f, .5f));
            settings.WeatherVolume = 0f;
            yield return null;
            Assert.That(drizzle.mute, Is.True);
            Assert.That(fireSource.mute, Is.False);
            settings.WeatherVolume = 1f;
            feedback.SendMessage("UpdatePrecipitationLoop", Rain(.3f));
            yield return new WaitForSeconds(.55f);
            Assert.That(audio.ActiveLoopCount, Is.EqualTo(2));
            Assert.That(audio.IsLoopActive(BlockiverseAudioCue.RainHeavyLoop), Is.False);
            Assert.That(drizzle.mute, Is.False);
            feedback.SendMessage("UpdatePrecipitationLoop", Rain(.8f));
            feedback.QueueThunder(34f);
            Assert.That(audio.ActiveLoopCount, Is.EqualTo(3));
            BlockiverseRuntimeState.SetRouterState(true, false);
            yield return null;
            Assert.That(audio.ActiveLoopCount, Is.Zero);
            Assert.That(feedback.PendingThunderCount, Is.Zero);
            Assert.That(fireSource.clip, Is.Null);
            Object.Destroy(host);
            yield return null;
            yield return null;
            Assert.That(fireSource == null, Is.True, "Spatial sources must not outlive the rig.");
        }

        [UnityTest]
        public IEnumerator MutedRainFollowsShelterAndTheOpenSkyFilterStaysOff()
        {
            var settings = host.AddComponent<BlockiverseFeedbackSettings>();
            var audio = host.AddComponent<BlockiverseAudioCuePlayer>();
            var cue = BlockiverseAudioCue.RainHeavyLoop;
            clip = AudioClip.Create("rain cover", 32000, 1, 8000, false);
            audio.ConfigureClip(cue, clip);
            audio.BlendLoop(cue, 1f);
            yield return new WaitForSecondsRealtime(.55f);

            settings.WeatherVolume = 0f;
            audio.BlendLoop(cue, .3f, 1450f);
            yield return new WaitForSecondsRealtime(.55f);
            var source = host.GetComponentsInChildren<AudioSource>().Single(a => a.clip == clip);
            var filter = source.GetComponent<AudioLowPassFilter>();
            Assert.That(source.mute, Is.True);
            Assert.That(filter.enabled, Is.True);
            Assert.That(filter.cutoffFrequency, Is.EqualTo(1450f).Within(1f));
            settings.WeatherVolume = 1f;
            yield return null;
            Assert.That(source.volume, Is.EqualTo(.24f).Within(.005f));
            audio.BlendLoop(cue, 1f);
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That(filter.enabled, Is.False);
            audio.BlendLoop(cue, 1f);
            Assert.That(filter.enabled, Is.False, "Polling must not reapply an obsolete low-pass.");
            settings.MuteAll = true;
            audio.BlendLoop(cue, 0f);
            Assert.That(source.clip, Is.Null);
            settings.MuteAll = false;
            yield return null;
            Assert.That(audio.ActiveLoopCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SpatialBurstsAreBoundedAndRespectTheEffectsSlider()
        {
            var settings = host.AddComponent<BlockiverseFeedbackSettings>();
            var audio = host.AddComponent<BlockiverseAudioCuePlayer>();
            clip = AudioClip.Create("world burst", 32000, 1, 8000, false);
            audio.ConfigureClip(BlockiverseAudioCue.TorchIgnite, clip);
            for (int i = 0; i < 24; i++)
                audio.PlayCueAt(BlockiverseAudioCue.TorchIgnite, new Vector3(1, 1, i));
            var sources = Object.FindObjectsByType<AudioSource>().Where(a => a.clip == clip).ToArray();
            Assert.That(sources.Length, Is.InRange(1, 8));
            Assert.That(sources.Any(s => Mathf.Approximately(s.transform.position.z, 23f)), Is.True);
            settings.EffectsVolume = 0f;
            yield return null;
            foreach (var voice in sources)
                if (voice.isPlaying)
                    Assert.That(voice.mute, Is.True);
            audio.enabled = false;
            foreach (var voice in sources)
                Assert.That(voice.isPlaying, Is.False);
        }

        static EnvironmentState Rain(float intensity) => new()
        {
            Precipitation = PrecipitationKind.Rain,
            PrecipitationIntensity = intensity
        };
    }
}
