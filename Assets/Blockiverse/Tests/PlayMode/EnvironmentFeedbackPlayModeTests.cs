using System.Collections;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.WorldGen;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class EnvironmentAudioRigPlayModeTests : BootScenePlayModeFixture
    {
        [UnityTest]
        public IEnumerator BootUsesIndependentWindBedsAndRotatesStrokesOnOneWaterVoice()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var player = Object.FindAnyObjectByType<BlockiverseAudioCuePlayer>();
            var original = player.FeedbackSettings;
            var mix = new GameObject("Environmental audio test").AddComponent<BlockiverseFeedbackSettings>();
            mix.WorldVolume = 1f;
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

            mix.WorldVolume = 1f;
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
        public IEnumerator JoinedFlamesAndSmokeScaleAndSeparateAtAChunkBoundary()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 8, 6401);
            var first = new BlockPosition(7, 1, 5);
            var middle = new BlockPosition(8, 1, 5);
            var last = new BlockPosition(9, 1, 5);
            foreach (var cell in new[] { first, middle, last })
                world.SetBlock(cell, BlockRegistry.Campfire);
            var sky = new VoxelSkyLightMap(world, BlockRegistry.Default);
            var air = host.AddComponent<BlockiverseLocalAtmosphere>();
            var volume = new HearthSmokeVolume();
            var fires = new System.Collections.Generic.List<BlockPosition> { first, middle, last };
            viewer.transform.position = new Vector3(7.5f, 2.5f, 3.5f);
            volume.Step(world, sky, fires);
            Assert.That(volume.SameHearth(0, 2), Is.True);
            Assert.That(volume.FireScale(1), Is.GreaterThan(volume.FireScale(0)));
            var nearest = new Vector3(7.5f, 1.17f, 5.5f);
            air.SetSources(viewer.transform, material, nearest, null, ThermalEffect.None, 0, false);
            air.RenderSmoke(volume, material, false);
            int wide = air.SmokeParticles;
            for (int i = 0; i < 10; ++i) yield return null;
            var flames = host.GetComponentsInChildren<ParticleSystem>().Single(p => p.name == "Campfire plume");
            var particles = new ParticleSystem.Particle[flames.main.maxParticles];
            var count = flames.GetParticles(particles);
            foreach (var x in new[] { 7, 8, 9 })
                Assert.That(particles.Take(count).Any(p => Mathf.FloorToInt(p.position.x) == x), Is.True,
                    $"Missing animated flames in section {x}.");
            world.SetBlock(middle, BlockRegistry.Air);
            fires.Remove(middle);
            volume.Step(world, sky, fires);
            Assert.That(volume.SameHearth(0, 1), Is.False);
            Assert.That(volume.FireScale(0), Is.EqualTo(1f));
            air.StopImmediately();
            fires.Remove(last);
            world.SetBlock(last, BlockRegistry.Air);
            for (int i = 0; i < 30; ++i) volume.Step(world, sky, fires);
            air.SetSources(viewer.transform, material, nearest, null, ThermalEffect.None, 0, false);
            air.RenderSmoke(volume, material, false);
            Assert.That(air.SmokeParticles, Is.Positive.And.LessThan(wide));
        }

        [UnityTest]
        public IEnumerator FixtureSpritesFollowFuelAndReuseOneBatch()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 8, 6401);
            var lamp = new BlockPosition(4, 1, 4);
            world.SetBlock(lamp, BlockRegistry.Lantern);
            var manager = host.AddComponent<GlowwickLightManager>();
            manager.Configure(world, BlockRegistry.Default);
            var fx = host.AddComponent<FixtureFlames>();
            var eye = viewer.transform.position = new Vector3(4.5f, 1, 3);
            void Refresh(bool reduced)
            {
                fx.Configure(viewer.transform, material, reduced, manager);
                manager.FindHeatSources(eye, out _, out _, out _, sprites: fx);
                fx.Sample(.2f);
            }
            Refresh(false);
            var batch = host.GetComponent<ParticleSystem>();
            Assert.That(batch.particleCount, Is.EqualTo(3));
            LanternFuel.Advance(world, lamp, 1, daylight: 15);
            Refresh(false);
            Assert.That(batch.particleCount, Is.Zero);
            LanternFuel.Advance(world, lamp, 6 * world.DayTicks, daylight: 0);
            Assert.That(LanternFuel.IsEmpty(world.GetBlockState(lamp)), Is.True);
            Refresh(false);
            Assert.That(batch.particleCount, Is.Zero);
            Assert.That(LanternFuel.TopOff(world, lamp), Is.True);
            Refresh(true);
            Assert.That(batch.particleCount, Is.EqualTo(2));
            batch.Clear();
            Refresh(false);
            fx.AddHearth(new BlockPosition(5, 1, 4), HearthLayout.East, 1);
            fx.AddHearth(new BlockPosition(6, 1, 4), HearthLayout.West, 1);
            for (int tick = 1; tick <= 7; tick++)
            {
                fx.Sample(.2f + tick * .06f);
                batch.Simulate(.06f, false, false, false);
            }
            var particles = new ParticleSystem.Particle[128];
            int count = batch.GetParticles(particles);
            Assert.That(count, Is.GreaterThan(20));
            Assert.That(particles.Take(count).Any(p => p.position.y > 1.5f && p.velocity.y > 0), Is.True);
            Assert.That(batch.sizeOverLifetime.enabled && batch.colorOverLifetime.enabled, Is.True);
            yield return null;
            Assert.That(host.GetComponents<ParticleSystem>().Length, Is.EqualTo(1));
            fx.ResetSources();
            yield return null;
            Assert.That(batch.particleCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator FireplaceSmokeTracksFuelAlongsideOutdoorCampfires()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 8, 6401);
            var hearth = new BlockPosition(5, 1, 5);
            var camp = new BlockPosition(9, 1, 5);
            var stack = new BlockPosition(5, 2, 5);
            world.SetBlock(hearth, BlockRegistry.Fireplace, false, FireplaceFuel.EmptyState);
            world.SetBlock(stack, BlockRegistry.Chimney);
            world.SetBlock(camp, BlockRegistry.Campfire);
            var sky = new VoxelSkyLightMap(world, BlockRegistry.Default);
            var manager = host.AddComponent<GlowwickLightManager>();
            manager.Configure(world, BlockRegistry.Default);
            var air = host.AddComponent<BlockiverseLocalAtmosphere>();
            var volume = new HearthSmokeVolume();
            var fires = new System.Collections.Generic.List<BlockPosition>();
            var eye = viewer.transform.position = new Vector3(5.5f, 2.5f, 3.5f);
            manager.FindHeatSources(eye, out _, out _, out _, fires);
            Assert.That(fires, Is.EqualTo(new[] { camp }));
            world.SetBlock(hearth, BlockRegistry.Fireplace, true, FireplaceFuel.FullState);
            manager.FindHeatSources(eye, out var fire, out _, out _, fires);
            Assert.That(fires, Is.EqualTo(new[] { hearth, camp }));
            Assert.That(fire.Value.y, Is.EqualTo(1.29f).Within(.001f));
            volume.Step(world, sky, fires);
            Assert.That(volume.Outlet(0), Is.EqualTo(new BlockPosition(5, 3, 5)));
            air.SetSources(viewer.transform, material, fire, null, ThermalEffect.None, 0, false);
            air.RenderSmoke(volume, material, true);
            yield return null;
            Assert.That(air.SmokeParticles, Is.GreaterThan(0));
            var smoke = host.GetComponentsInChildren<ParticleSystem>().Single(p => p.name == "Hearth smoke");
            Assert.That(smoke.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
            var particles = new ParticleSystem.Particle[smoke.main.maxParticles];
            var count = smoke.GetParticles(particles);
            Assert.That(particles.Take(count).Any(p => p.position.y > 3 && p.position.x < 6), Is.True);
            world.SetBlock(hearth, BlockRegistry.Fireplace, true, FireplaceFuel.EmptyState);
            world.SetBlock(camp, BlockRegistry.Air);
            manager.FindHeatSources(eye, out fire, out _, out _, fires);
            Assert.That(fire, Is.Null);
            Assert.That(fires, Is.Empty);
            for (int i = 0; i < 32; ++i) volume.Step(world, sky, fires);
            Assert.That(volume.Count, Is.Zero);
            air.StopImmediately();
            Assert.That(air.SmokeParticles, Is.Zero);
        }

        [UnityTest]
        public IEnumerator RainAndSnowStayOutsideThroughRoofEditsAndListenerMovement()
        {
            var settings = new WorldGenerationSettings(16, 16, 16, 4, 6401, 1, new BlockPosition(4, 2, 4));
            var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
            var sky = new VoxelSkyLightMap(world, BlockRegistry.Default);
            world.BlockChanged += change => sky.ApplyChange(change, out _, out _);
            var roof = new BlockPosition(4, 6, 4);
            var volume = host.AddComponent<BlockiverseWeatherVolume>();
            volume.Configure(viewer.transform, material, null, null);
            volume.BindColumns(sky);
            var ps = volume.GetComponent<ParticleSystem>();
            var buffer = new ParticleSystem.Particle[BlockiverseWeatherVolume.MaxLiveParticles];
            foreach (var kind in new[] { PrecipitationKind.Rain, PrecipitationKind.Snow })
            {
                volume.SetPrecipitation(kind, 1f);
                yield return null;
                foreach (var cover in new[] { BlockRegistry.ClearpaneGlass, BlockRegistry.Air, BlockRegistry.WorkPlank })
                {
                    world.SetBlock(roof, cover);
                    foreach (int x in new[] { 4, 6 })
                    {
                        viewer.transform.position = new Vector3(x + .5f, 3f, 4.5f);
                        ps.Clear();
                        foreach (float at in new[] { 4.5f, 6.5f })
                            ps.Emit(new ParticleSystem.EmitParams { position = new Vector3(at, 3, 4.5f),
                                velocity = Vector3.zero, startLifetime = 2 }, 1);
                        yield return null;
                        int count = ps.GetParticles(buffer);
                        bool inside = false, outside = false;
                        for (int i = 0; i < count; i++)
                        {
                            if (buffer[i].position.y > 4 || buffer[i].remainingLifetime <= 0f) continue;
                            inside |= Mathf.FloorToInt(buffer[i].position.x) == 4;
                            outside |= Mathf.FloorToInt(buffer[i].position.x) == 6;
                        }
                        Assert.That(outside, Is.True, "The exterior stays visible even from under cover.");
                        Assert.That(inside, Is.EqualTo(cover == BlockRegistry.Air));
                    }
                }
            }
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
        public IEnumerator CascadeSprayNeedsFedOpenWaterAndStopsOnRemovalReductionAndDisable()
        {
            var air = host.AddComponent<BlockiverseLocalAtmosphere>();
            viewer.transform.position = new Vector3(8.5f, 3.4f, 5.5f);
            foreach (FluidFamily family in new[] { FluidFamily.Freshwater, FluidFamily.Brine, FluidFamily.Emberflow })
            {
                var world = new VoxelWorld(new WorldBounds(16, 12, 16), 8, 53);
                for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                {
                    world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.Graystone);
                    world.SetBlock(new BlockPosition(x, 1, z), FluidBlocks.SourceOf(family));
                }
                var service = new FluidFlowService();
                service.Configure(world, 53);
                world.BlockChanged += e => service.OnBlockChanged(world, e);
                var source = new BlockPosition(8, 5, 8);
                var field = new CascadeImpacts();
                bool hot = family == FluidFamily.Emberflow;
                var edges = hot ? field.Embers : field.Water;
                CascadeImpact? Hit()
                {
                    field.Sample(world, viewer.transform.position);
                    return edges.Nearest;
                }
                void Set(bool reduce)
                {
                    field.Sample(world, viewer.transform.position);
                    air.SetSources(viewer.transform, material, null, null, ThermalEffect.None, 0, reduce, cascade: field);
                }

                Assert.That(Hit().HasValue, Is.False, "A lake alone must not spray.");
                world.SetBlock(source, FluidBlocks.SourceOf(family));
                service.Tick(world, 48);
                var hit = Hit();
                Assert.That(hit.HasValue, Is.True);
                Assert.That(hit.Value.Family, Is.EqualTo(family));
                Assert.That(hit.Value.Point.y, Is.EqualTo(2).Within(.001f));
                Assert.That(hit.Value.Outward.z, Is.EqualTo(-1));
                Assert.That(edges.Count, Is.EqualTo(4));
                field.Sample(world, Vector3.zero);
                Assert.That(field.Any, Is.False);
                Set(false);
                yield return new WaitForSeconds(.34f);
                Assert.That(air.SprayParticles, Is.InRange(8, hot ? 96 : 128));
                var spray = host.GetComponentsInChildren<ParticleSystem>().Single(system =>
                    system.name == (hot ? "Cascade sparks" : "Cascade spray"));
                var samples = new ParticleSystem.Particle[128];
                int count = spray.GetParticles(samples);
                var center = new Vector3(8.5f, 2f, 8.5f);
                foreach (var dir in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    Assert.That(samples.Take(count).Any(p => Vector3.Dot(p.position - center, dir) > .55f),
                        Is.True, $"Missing {family} on {dir}");
                Assert.That(spray.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
                Assert.That(spray.main.gravityModifier.constant, Is.GreaterThan(0));
                var wake = host.transform.Find("Surface Ripples").GetComponent<ParticleSystem>();
                Assert.That(wake.particleCount > 0, Is.EqualTo(!hot));
                viewer.transform.position = new Vector3(11.5f, 3.4f, 8.5f);
                Set(false);
                Assert.That(air.SprayParticles, Is.Positive, "Walking round a column must not clear its other edges.");
                viewer.transform.position = new Vector3(8.5f, 3.4f, 5.5f);
                world.SetBlock(new BlockPosition(9, 2, 8), BlockRegistry.Graystone);
                Set(false);
                Assert.That(edges.Count, Is.EqualTo(3));
                yield return new WaitForSeconds(.28f);
                count = spray.GetParticles(samples);
                Assert.That(samples.Take(count).All(p => p.position.x < 9.05f), Is.True, "A wall blocked the east edge.");
                world.SetBlock(new BlockPosition(9, 2, 8), BlockRegistry.Air);
                Set(true);
                Assert.That(wake.particleCount, Is.Zero);
                Assert.That(air.SprayParticles, Is.Zero);
                Set(false);
                yield return null;
                Assert.That(air.SprayParticles, Is.Positive);
                world.SetBlock(source, BlockRegistry.Air);
                Assert.That(Hit().HasValue, Is.False, "Detached columns cannot keep churning until the next tick.");
                Set(false);
                Assert.That(air.SprayParticles, Is.Zero);
                world.SetBlock(source, FluidBlocks.SourceOf(family));
                Set(false);
                yield return null;
                Assert.That(air.SprayParticles, Is.Positive);
                air.enabled = false;
                Assert.That(air.SprayParticles, Is.Zero);
                air.enabled = true;
            }
        }

        [UnityTest]
        public IEnumerator FallingOntoStoneSpraysOnlyAtTheFloorAndAwayFromTheEyes()
        {
            var air = host.AddComponent<BlockiverseLocalAtmosphere>();
            var impacts = new CascadeImpacts();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 31);
            var lip = new BlockPosition(3, 2, 3);
            var baseCell = new BlockPosition(3, 1, 3);
            var levels = new System.Collections.Generic.Dictionary<BlockPosition, int>
            {
                [lip] = 2,
                [baseCell] = 2
            };
            world.BindFlowLevels(levels);
            foreach (var family in new[] { FluidFamily.Freshwater, FluidFamily.Emberflow })
            {
                var feed = FluidBlocks.FlowOf(family);
                var floor = new BlockPosition(3, 0, 3);
                var bank = new BlockPosition(4, 0, 3);
                world.SetBlock(lip, feed);
                world.SetBlock(baseCell, feed);
                viewer.transform.position = new Vector3(4.15f, 1.18f, 3.5f);
                void Sample()
                {
                    impacts.Sample(world, viewer.transform.position);
                    air.SetSources(viewer.transform, material, null, null, ThermalEffect.None, 0, false, cascade: impacts);
                }
                Sample();
                Assert.That(impacts.Any, Is.False);
                world.SetBlock(floor, BlockRegistry.Graystone);
                Sample();
                Assert.That(impacts.Any, Is.False, "No landing over an open drop");
                world.SetBlock(bank, BlockRegistry.Graystone);
                Sample();
                var group = family == FluidFamily.Emberflow ? impacts.Embers : impacts.Water;
                Assert.That(group.Count, Is.EqualTo(1));
                Assert.That(group[0].Point.y, Is.EqualTo(1));
                Assert.That(group[0].Wet, Is.False);
                air.EmitSparkBurst(group[0]);
                yield return new WaitForSeconds(.25f);
                Assert.That(air.SprayParticles, Is.Zero, "Suppress an impact beside the eyes");
                viewer.transform.position += Vector3.up * 2;
                Sample();
                yield return new WaitForSeconds(.25f);
                Assert.That(air.SprayParticles, Is.Positive);
                Assert.That(host.transform.Find("Surface Ripples").GetComponent<ParticleSystem>().particleCount, Is.Zero);
                Assert.That(host.transform.Find("Whitewater").GetComponent<ParticleSystem>().particleCount, Is.Zero);
                levels.Remove(baseCell);
                Sample();
                Assert.That(impacts.Any, Is.False, "Lost support");
                Assert.That(air.SprayParticles, Is.Zero);
                levels[baseCell] = 2;
                world.SetBlock(floor, BlockRegistry.Air);
                world.SetBlock(bank, BlockRegistry.Air);
            }
        }

        [UnityTest]
        public IEnumerator NeighboringFallsUseIndependentVoicesAndFades()
        {
            var audio = host.AddComponent<BlockiverseAudioCuePlayer>();
            var mix = host.AddComponent<BlockiverseFeedbackSettings>();
            audio.ConfigureFeedbackSettings(mix);
            clip = AudioClip.Create("Impact probe", 16000, 1, 8000, false);
            const BlockiverseAudioCue water = BlockiverseAudioCue.WaterfallLoop;
            const BlockiverseAudioCue hot = BlockiverseAudioCue.EmberfallLoop;
            const BlockiverseAudioCue shore = BlockiverseAudioCue.MoltenShore;
            foreach (var cue in new[] { water, hot, shore, BlockiverseAudioCue.EmberPop })
                audio.ConfigureClip(cue, clip);
            int pops = 0;
            audio.CuePlayed += (cue, _) => { if (cue == BlockiverseAudioCue.EmberPop) pops++; };
            var air = host.AddComponent<BlockiverseLocalAtmosphere>();
            var field = new CascadeFeedback();
            var world = new VoxelWorld(new WorldBounds(16, 8, 16), 8, 17);
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
            {
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(x, 1, z), x == 8 ? BlockRegistry.Graystone :
                    x < 8 ? BlockRegistry.Brine : BlockRegistry.Emberflow);
            }
            var flow = new FluidFlowService();
            flow.Configure(world, 17);
            world.BlockChanged += change => flow.OnBlockChanged(world, change);
            var a = new BlockPosition(6, 5, 7);
            var b = new BlockPosition(10, 5, 7);
            world.SetBlock(a, BlockRegistry.Brine);
            world.SetBlock(b, BlockRegistry.Emberflow);
            flow.Tick(world, 96);
            viewer.transform.position = new Vector3(8.5f, 3.6f, 4);
            Vector3 bank = new(9.5f, 2, 7.5f);
            void Apply(bool reduced = false)
            {
                field.Sample(world, viewer.transform.position, bank, audio);
                air.SetSources(viewer.transform, material, null, null, ThermalEffect.None,
                    0f, reduced, cascade: field.Impacts);
            }
            Apply();
            Assert.That(field.Impacts.Water.Count, Is.EqualTo(4));
            Assert.That(field.Impacts.Embers.Count, Is.EqualTo(4));
            Assert.That(audio.ActiveLoopCount, Is.EqualTo(2));
            Assert.That(audio.IsLoopActive(shore), Is.False);
            field.Tick(0f, audio, air);
            field.Tick(.1f, audio, air);
            Assert.That(pops, Is.EqualTo(1));
            var hit = field.Impacts.Embers[0].Point;
            var pop = Object.FindObjectsByType<AudioSource>().Single(a => a.clip == clip && !a.loop);
            Assert.That(pop.transform.position, Is.EqualTo(hit));
            var system = host.transform.Find("Cascade sparks").GetComponent<ParticleSystem>();
            var burst = new ParticleSystem.Particle[12];
            Assert.That(system.GetParticles(burst), Is.EqualTo(5));
            for (int i = 0; i < 5; i++)
                Assert.That(Vector3.Distance(burst[i].position, hit), Is.LessThan(.06f));
            yield return new WaitForSeconds(.5f);
            var voices = Object.FindObjectsByType<AudioSource>().Where(a => a.clip == clip && a.loop).ToArray();
            Assert.That(voices.Length, Is.EqualTo(2));
            foreach (var group in new[] { field.Impacts.Water, field.Impacts.Embers })
                Assert.That(voices.Any(v => v.spatialBlend == 1 && v.transform.position == group.Nearest.Value.Point &&
                    v.volume > 0f), Is.True);
            mix.WorldVolume = 0;
            yield return null;
            Assert.That(voices.All(v => v.mute), Is.True);
            int count = system.particleCount;
            field.Tick(1f, audio, air);
            Assert.That(system.particleCount, Is.EqualTo(count + 5), "Muted audio cannot suppress sparks");
            Assert.That(pops, Is.EqualTo(1));
            mix.WorldVolume = 1;
            Apply(reduced: true);
            field.Tick(2f, audio, air);
            Assert.That(pops, Is.EqualTo(2));
            Assert.That(air.SprayParticles, Is.Zero, "Reduced effects cannot suppress sound");
            Assert.That(host.transform.Find("Whitewater").GetComponent<ParticleSystem>().particleCount, Is.Zero);
            Assert.That(audio.ActiveLoopCount, Is.EqualTo(2));

            world.SetBlock(a, BlockRegistry.Air);
            Apply();
            Assert.That(field.Impacts.Water.Count, Is.Zero);
            yield return new WaitForSeconds(.15f);
            Assert.That(audio.IsLoopActive(water), Is.True, "The wash should fade");
            yield return new WaitForSeconds(.32f);
            Assert.That(audio.IsLoopActive(water), Is.False);
            Assert.That(audio.IsLoopActive(hot), Is.True);
            world.SetBlock(b, BlockRegistry.Air);
            Apply();
            Assert.That(air.SprayParticles, Is.Zero);
            yield return new WaitForSeconds(.48f);
            Assert.That(audio.IsLoopActive(hot), Is.False);
            Assert.That(audio.IsLoopActive(shore), Is.True);
            field.Tick(3f, audio, air);
            Assert.That(pop.transform.position, Is.EqualTo(bank));
            field.Stop(audio);
            field.Tick(9f, audio, air);
            Assert.That(pops, Is.EqualTo(3));
            Assert.That(audio.ActiveLoopCount, Is.Zero);
            Assert.That(pop.clip, Is.Null);
        }

        [UnityTest]
        public IEnumerator WideCurtainCoversTheEntirePerimeterAndLeavesTheInteriorDry()
        {
            var world = new VoxelWorld(new WorldBounds(16, 8, 16), 8, 21);
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
            {
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(x, 1, z), BlockRegistry.Freshwater);
            }
            var flow = new FluidFlowService();
            flow.Configure(world, 21);
            world.BlockChanged += change => flow.OnBlockChanged(world, change);
            for (int x = 5; x <= 10; x++)
                world.SetBlock(new BlockPosition(x, 4, 8), BlockRegistry.Freshwater);
            flow.Tick(world, 96);
            var air = host.AddComponent<BlockiverseLocalAtmosphere>();
            var field = new CascadeImpacts();
            viewer.transform.position = new Vector3(8, 3.5f, 6.5f);
            field.Sample(world, viewer.transform.position);
            Assert.That(field.Water.Count, Is.EqualTo(14), "Front, back and two ends");
            var seen = new bool[field.Water.Count];
            air.SetSources(viewer.transform, material, null, null, ThermalEffect.None, 0, false, cascade: field);
            var system = host.transform.Find("Cascade spray").GetComponent<ParticleSystem>();
            var samples = new ParticleSystem.Particle[128];
            for (int frame = 0; frame < 20; frame++)
            {
                yield return null;
                int n = system.GetParticles(samples);
                for (int i = 0; i < n; i++)
                {
                    var p = samples[i];
                    if (p.startLifetime - p.remainingLifetime > .04f) continue;
                    bool found = false;
                    for (int edge = 0; edge < seen.Length; edge++)
                    {
                        var hit = field.Water[edge];
                        if (Vector3.Dot(hit.Outward, p.velocity) < .3f ||
                            Vector3.Distance(p.position, hit.Point) > .5f) continue;
                        found = seen[edge] = true;
                    }
                    Assert.That(found, Is.True, "No spray on a shared face");
                }
            }
            Assert.That(seen, Is.All.True, "Bursts rotate through every edge beyond the frame budget");
            Assert.That(system.particleCount, Is.LessThanOrEqualTo(128));
            field.Sample(null, default);
            air.SetSources(viewer.transform, material, null, null, ThermalEffect.None, 0, false, cascade: field);
            foreach (var child in host.GetComponentsInChildren<ParticleSystem>())
                Assert.That(child.particleCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator TorchParticlesStopWhenTheSameLightTransfersToALanternBetweenWeatherPolls()
        {
            var air = host.AddComponent<BlockiverseLocalAtmosphere>();
            var manager = host.AddComponent<GlowwickLightManager>();
            var world = new VoxelWorld(new WorldBounds(16, 8, 16), 8, 4);
            manager.Configure(world, BlockRegistry.CreateDefault(), viewer.AddComponent<Camera>());
            viewer.transform.position = new Vector3(3, 4, 3);
            var torch = new GameObject("Carried wick").transform;
            torch.SetParent(host.transform);
            torch.position = new Vector3(4.5f, 4.2f, 3.5f);
            var lamp = new GameObject("Carried lamp").transform;
            lamp.SetParent(host.transform);
            lamp.position = new Vector3(3.5f, 4.1f, 3.5f);
            manager.Carry(lamp, BlockRegistry.Lantern, false);
            manager.Carry(torch, BlockRegistry.Glowwick, true);
            yield return null;
            Transform pooled = manager.MovingWick;
            Assert.That(pooled, Is.Not.Null);
            air.SetSources(viewer.transform, material, null, null, ThermalEffect.None, 0, false,
                movingWick: pooled);
            yield return null;
            Assert.That(air.FireParticles, Is.Positive);
            Vector3 previous = viewer.transform.position;
            viewer.transform.position = pooled.position + Vector3.right * .15f;
            yield return null;
            Assert.That(air.FireParticles, Is.Zero, "No tongues of fire at the eyes");
            viewer.transform.position = previous;
            yield return new WaitForSeconds(.15f);
            Assert.That(air.FireParticles, Is.Positive, "Moving away restores the flame");
            world.SetBlock(new BlockPosition(4, 4, 3), BlockRegistry.Freshwater);
            yield return null;
            Assert.That(manager.CarriedLight.transform, Is.SameAs(pooled));
            Assert.That(manager.CarriedBlock, Is.EqualTo(BlockRegistry.Lantern));
            Assert.That(air.FireParticles, Is.Zero);
            world.SetBlock(new BlockPosition(4, 4, 3), BlockRegistry.Air);
            yield return new WaitForSeconds(.07f);
            Assert.That(air.FireParticles, Is.Positive);
            manager.Configure(new VoxelWorld(world.Bounds, 8, 5), BlockRegistry.CreateDefault());
            yield return null;
            Assert.That(manager.CarriedLight, Is.Null, "A previous world's hand cannot light a new scene.");
            Assert.That(air.FireParticles, Is.Zero);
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

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator DigitalHearthMixStaysAudiblePastActorsAndFadesThroughAnOpening()
        {
            Time.captureDeltaTime = 0;
            if (Camera.main == null)
            {
                viewer.tag = "MainCamera";
                viewer.AddComponent<Camera>();
            }
            // Measure the frequency of our own signal in the digital listener mix.
            // Other active sounds cannot satisfy this through their total volume.
            var ear = Camera.main.transform;
            int rate = AudioSettings.outputSampleRate;
            const int size = 4096, cycles = 43;
            var data = new float[size];
            var cosine = new float[size];
            var sine = new float[size];
            for (int i = 0; i < size; i++)
            {
                float angle = 2 * Mathf.PI * cycles * i / size;
                cosine[i] = Mathf.Cos(angle);
                sine[i] = Mathf.Sin(angle);
                data[i] = sine[i] * .08f;
            }
            clip = AudioClip.Create("Hearth mixer reference", size, 1, rate, false);
            Assert.That(clip.SetData(data, 0), Is.True);
            var audio = host.AddComponent<BlockiverseAudioCuePlayer>();
            audio.ConfigureClip(BlockiverseAudioCue.CampfireLoop, clip);
            var target = ear.position + ear.forward * 3f;
            Assert.That(audio.StartLoopAt(BlockiverseAudioCue.CampfireLoop, target), Is.True);
            var measured = new float[4];
            var wall = host.AddComponent<BoxCollider>();
            wall.enabled = false;
            wall.gameObject.layer = BlockiverseProject.InteractionLayerIndex;
            wall.center = ear.position + ear.forward * 1.5f;
            wall.size = Vector3.one * 1.4f;
            var actor = NpcContactBody.Attach(host.transform).GetComponent<CapsuleCollider>();
            actor.radius = .45f;
            actor.height = 1.8f;
            actor.transform.position = ear.position + ear.forward * 2.5f;
            for (int step = 0; step < measured.Length; step++)
            {
                actor.enabled = step != 0;
                wall.enabled = step == 2;
                Physics.SyncTransforms();
                yield return new WaitForSecondsRealtime(.65f);
                // Prime listener history on cold starts. The first nonzero read may
                // contain only one DSP buffer of the 4096-sample analysis window.
                AudioListener.GetOutputData(data, 0);
                double fullWindow = AudioSettings.dspTime + (double)size / rate;
                float deadline = Time.realtimeSinceStartup + 2;
                while (AudioSettings.dspTime < fullWindow && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(AudioSettings.dspTime, Is.GreaterThanOrEqualTo(fullWindow),
                    $"The audio mixer stalled at step {step}.");
                do
                {
                    yield return null;
                    AudioListener.GetOutputData(data, 0);
                    float real = 0, imaginary = 0;
                    for (int i = 0; i < size; i++)
                    {
                        real += data[i] * cosine[i];
                        imaginary += data[i] * sine[i];
                    }
                    measured[step] = 2f * Mathf.Sqrt(real * real + imaginary * imaginary) / size;
                } while (measured[step] < .0001f && Time.realtimeSinceStartup < deadline);
                Assert.That(measured[step], Is.GreaterThan(.0001f), $"Silent listener at step {step}.");
            }
            TestContext.WriteLine("Hearth tone, clear / actor / wall / reopened: " + string.Join(", ", measured));
            Assert.That(measured[1] / measured[0], Is.InRange(.9f, 1.1f));
            Assert.That(measured[2] / measured[0], Is.InRange(.3f, .8f));
            Assert.That(measured[3] / measured[0], Is.InRange(.9f, 1.1f));
        }

        [UnityTest]
        public IEnumerator CampfireApproachAndReturnUseOneLinearRolloffAndNoSelfObstruction()
        {
            Time.captureDeltaTime = 0;
            if (Camera.main == null)
            {
                viewer.tag = "MainCamera";
                viewer.AddComponent<Camera>().enabled = true;
            }
            var ear = Camera.main.transform;
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 6401);
            var cell = new BlockPosition(3, 1, 3);
            world.SetBlock(cell, BlockRegistry.Campfire);
            var lights = host.AddComponent<GlowwickLightManager>();
            lights.Configure(world, BlockRegistry.Default);
            lights.FindHeatSources(new Vector3(3, 2, 3), out var fire, out _, out _);
            Assert.That(fire.HasValue);
            var mesh = new Mesh();
            var data = ChunkMeshBuilder.Build(world, BlockRegistry.Default, default);
            mesh.SetVertices(data.Vertices);
            mesh.SetTriangles(data.Triangles, 0);
            var stove = new GameObject("Campfire collision");
            stove.transform.SetParent(host.transform);
            stove.layer = BlockiverseProject.InteractionLayerIndex;
            stove.AddComponent<MeshCollider>().sharedMesh = mesh;
            try
            {
                // Use a steady signal so the output-level probe can distinguish
                // changes in the mixer from the natural gaps in a fire recording.
                clip = AudioClip.Create("Hearth reference", 8000, 1, 8000, false);
                var samples = new float[8000];
                for (int i = 0; i < samples.Length; i++) samples[i] = .02f * Mathf.Sin(i * Mathf.PI / 8);
                Assert.That(clip.SetData(samples, 0));
                var audio = host.AddComponent<BlockiverseAudioCuePlayer>();
                audio.ConfigureClip(BlockiverseAudioCue.CampfireLoop, clip);
                var buffer = new float[1024];
                float previous = 0;
                int starts = 0;
                AudioSource source = null;
                // Walk along the local X axis, across the upper logs. Keep the
                // real XR camera still and translate the source and mesh together.
                for (int i = 0; i <= 32; i++)
                {
                    float x = .6f + Mathf.Abs(16 - i) * .4f;
                    var origin = ear.position + new Vector3(x, -1.18f, 0);
                    stove.transform.position = origin - GlowwickLightManager.CampfireSoundPosition(fire.Value);
                    Physics.SyncTransforms();
                    Assert.That(Physics.Linecast(origin, ear.position, BlockiverseProject.VoxelGroundLayerMask,
                        QueryTriggerInteraction.Ignore), Is.False, $"Own log blocked at {x} m.");
                    if (audio.StartLoopAt(BlockiverseAudioCue.CampfireLoop, origin)) starts++;
                    if (i == 0)
                    {
                        source = Object.FindObjectsByType<AudioSource>().Single(s => s.clip == clip);
                        Assert.That(source.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
                        Assert.That(source.spatialBlend, Is.EqualTo(1));
                        Assert.That(source.minDistance, Is.EqualTo(1f));
                        Assert.That(source.maxDistance, Is.EqualTo(10f));
                        yield return new WaitForSecondsRealtime(.15f);
                    }
                    yield return null;
                    var channel = source.GetComponent<SpatialSoundObstruction>();
                    float distance = Vector3.Distance(ear.position, source.transform.position);
                    float rolloff = Mathf.InverseLerp(source.maxDistance, source.minDistance, distance);
                    float level = source.volume * rolloff;
                    Assert.That(channel.Obstruction, Is.Zero);
                    Assert.That(channel.DryGain, Is.GreaterThan(0));
                    Assert.That(source.volume, Is.EqualTo(channel.DryGain).Within(.0001f));
                    if (i != 0)
                    {
                        Assert.That(Mathf.Abs(level - previous), Is.LessThanOrEqualTo(channel.DryGain * .045f));
                        Assert.That((level - previous) * (i <= 16 ? 1 : -1), Is.GreaterThanOrEqualTo(-.0001f));
                    }
                    previous = level;
                    if (i % 4 != 0) continue;
                    source.GetOutputData(buffer, 0);
                    float rms = Mathf.Sqrt(buffer.Sum(v => v * v) / buffer.Length);
                    AudioListener.GetOutputData(buffer, 0);
                    float mixRms = Mathf.Sqrt(buffer.Sum(v => v * v) / buffer.Length);
                    string mixer = source.outputAudioMixerGroup ? source.outputAudioMixerGroup.name : "direct";
                    TestContext.WriteLine($"fire distance={distance:F2} dry={channel.DryGain:F3} rolloff={rolloff:F3} " +
                        $"obstruction={channel.Obstruction:F3} mixer={mixer} virtual={source.isVirtual} " +
                        $"sourceRms={rms:F6} listenerRms={mixRms:F6} simulatedGain={level:F3}");
                }
                Assert.That(starts, Is.EqualTo(1), "A distance change cannot restart the loop.");
            }
            finally
            {
                Object.Destroy(stove);
                Object.Destroy(mesh);
            }
        }
#endif

        [UnityTest]
        public IEnumerator WallMufflesSpatialLoopsAndShotsAndReopeningRestoresTheOriginalMix()
        {
            Time.captureDeltaTime = 0;
            if (Camera.main == null)
            {
                viewer.tag = "MainCamera";
                viewer.AddComponent<Camera>().enabled = true;
            }
            var ear = Camera.main.transform;
            var audio = host.AddComponent<BlockiverseAudioCuePlayer>();
            clip = AudioClip.Create("wall mix", 80000, 1, 8000, false);
            audio.ConfigureClip(BlockiverseAudioCue.CampfireLoop, clip);
            audio.ConfigureClip(BlockiverseAudioCue.ContainerOpen, clip);
            var origin = ear.position;
            var target = origin + Vector3.forward * 3f;
            audio.StartLoopAt(BlockiverseAudioCue.CampfireLoop, target);
            audio.PlayCueAt(BlockiverseAudioCue.ContainerOpen, target + Vector3.right * .2f);
            yield return new WaitForSecondsRealtime(.35f);
            var emitters = Object.FindObjectsByType<AudioSource>()
                .Where(s => s.clip == clip && s.spatialBlend == 1f).ToArray();
            Assert.That(emitters.Length, Is.EqualTo(2));
            var dry = emitters.Select(s => s.volume).ToArray();
            var contact = NpcContactBody.Attach(host.transform);
            var proxy = contact.GetComponent<CapsuleCollider>();
            proxy.radius = .45f;
            proxy.height = 1.8f;
            contact.transform.position = origin + Vector3.forward * 2.1f;
            Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(.55f);
            for (int i = 0; i < emitters.Length; ++i)
                Assert.That(emitters[i].volume, Is.EqualTo(dry[i]).Within(.001f), "Passersby must not muffle audio.");
            // Leave the actor between the source and the wall for the next assertion.
            var door = host.AddComponent<BoxCollider>();
            door.gameObject.layer = BlockiverseProject.InteractionLayerIndex;
            door.center = origin + Vector3.forward * 1.5f;
            door.size = new Vector3(2f, 2f, .25f);
            Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(.55f);
            for (int i = 0; i < emitters.Length; ++i)
            {
                var source = emitters[i];
                Assert.That(source.volume, Is.InRange(.45f * dry[i], .6f * dry[i]));
                Assert.That(source.volume, Is.GreaterThan(0f));
                Assert.That(source.GetComponent<AudioLowPassFilter>().cutoffFrequency, Is.LessThan(2500f));
                Assert.That(source.spatialBlend, Is.EqualTo(1f));
            }
            door.enabled = false;
            yield return new WaitForSecondsRealtime(.55f);
            for (int i = 0; i < emitters.Length; ++i)
            {
                Assert.That(emitters[i].volume, Is.EqualTo(dry[i]).Within(.001f));
                Assert.That(emitters[i].GetComponent<AudioLowPassFilter>().enabled, Is.False);
            }
            Assert.That(SpatialSoundObstruction.QueriesLastFrame, Is.LessThanOrEqualTo(SpatialSoundObstruction.MaxQueries));

            // Exercise the speech-priority path with a synthetic clip, alongside
            // the dry rain bed and the fire. The second source stays independent.
            var speech = emitters.Single(s => !s.loop);
            speech.priority = 24;
            float speechDry = speech.volume;
            var fire = emitters.Single(s => s.loop);
            float fireDry = fire.volume;
            audio.ConfigureClip(BlockiverseAudioCue.RainLightLoop, clip);
            Assert.That(audio.StartLoop(BlockiverseAudioCue.RainLightLoop));
            var rain = host.GetComponentsInChildren<AudioSource>().Single(s => s.clip == clip);
            float rainDry = rain.volume;
            door.enabled = true;
            Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That(fire.volume, Is.EqualTo(.52f * fireDry).Within(.001f));
            Assert.That(speech.volume, Is.EqualTo(.76f * speechDry).Within(.001f));
            Assert.That(speech.GetComponent<AudioLowPassFilter>().cutoffFrequency, Is.EqualTo(4200f).Within(1f));
            Assert.That(rain.volume, Is.EqualTo(rainDry).Within(.001f));
            Assert.That(rain.spatialBlend, Is.Zero);
        }

        [UnityTest]
        public IEnumerator RainAndFireKeepTheirSourcesWhenPanelsOwnInputUntilTheWorldCloses()
        {
            // Exercise the normal real-time fade outside fixed-rate recording.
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
            settings.WorldVolume = 0f;
            yield return null;
            Assert.That(drizzle.mute, Is.True);
            Assert.That(fireSource.mute, Is.True, "World includes fire and weather.");
            settings.WorldVolume = 1f;
            feedback.SendMessage("UpdatePrecipitationLoop", Rain(.3f));
            yield return new WaitForSeconds(.55f);
            Assert.That(audio.ActiveLoopCount, Is.EqualTo(2));
            Assert.That(audio.IsLoopActive(BlockiverseAudioCue.RainHeavyLoop), Is.False);
            Assert.That(drizzle.mute, Is.False);
            Assert.That(fireSource.mute, Is.False);
            // Pack, Craft, Journal, visits and wrist views own input, not the running world.
            for (int i = 0; i < 30; ++i)
            {
                BlockiverseRuntimeState.SetRouterState(false, i % 2 == 1);
                yield return null;
                Assert.That(fireSource.clip, Is.SameAs(clip), "A non-pausing panel released the spatial loop.");
                Assert.That(drizzle.clip, Is.SameAs(clip), "A non-pausing panel emptied the rain loop.");
                Assert.That(audio.ActiveLoopCount, Is.EqualTo(2));
            }
            Assert.That(fireSource.transform.position, Is.EqualTo(fire));
            feedback.SendMessage("UpdatePrecipitationLoop", Rain(.8f));
            feedback.QueueThunder(34f);
            Assert.That(audio.ActiveLoopCount, Is.EqualTo(3));
            BlockiverseRuntimeState.SetRouterState(true, false, inTitleWorld: true);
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
            yield return BlockiversePlayModeSceneTestUtility.AdvanceAudioMix(.55f);

            settings.WorldVolume = 0f;
            audio.BlendLoop(cue, .3f, 1450f);
            yield return BlockiversePlayModeSceneTestUtility.AdvanceAudioMix(.55f);
            var source = host.GetComponentsInChildren<AudioSource>().Single(a => a.clip == clip);
            var filter = source.GetComponent<AudioLowPassFilter>();
            Assert.That(source.mute, Is.True);
            Assert.That(filter.enabled, Is.True);
            Assert.That(filter.cutoffFrequency, Is.EqualTo(1450f).Within(1f));
            settings.WorldVolume = 1f;
            yield return null;
            Assert.That(source.volume, Is.EqualTo(.24f).Within(.005f));
            audio.BlendLoop(cue, 1f);
            yield return BlockiversePlayModeSceneTestUtility.AdvanceAudioMix(.55f);
            Assert.That(filter.enabled, Is.False);
            audio.BlendLoop(cue, 1f);
            Assert.That(filter.enabled, Is.False, "Polling must not reapply an obsolete low-pass.");
            settings.MasterVolume = 0f;
            audio.BlendLoop(cue, 0f);
            Assert.That(source.clip, Is.Null);
            settings.MasterVolume = 1f;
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
            settings.WorldVolume = 0f;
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
