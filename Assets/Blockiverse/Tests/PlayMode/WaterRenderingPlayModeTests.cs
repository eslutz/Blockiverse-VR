using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    // The underwater view: fog forced on while the eye is inside a fluid cell, the camera clear
    // swapped away from the skybox, and both restored on surfacing. These run on real frame timing
    // because the 0.25 s cross-fade and the clear-flag restore are frame-ordering behaviour that a
    // pure function test cannot reach.
    public sealed class WaterRenderingPlayModeTests
    {
        const int MaxBlendFrames = 60;

        GameObject managerObject;
        GameObject cameraObject;
        GameObject lightingObject;
        GameObject worldlessObject;
        bool fogWasEnabled;
        Color fogColorBefore;
        float fogDensityBefore;
        FogMode fogModeBefore;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Fog and camera state belong to the active scene. The title world deliberately
            // suppresses underwater feedback, so don't inherit it from a previous menu test.
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();

            // Batchmode starves wall-clock deltaTime, which would leave the blend frozen near zero
            // and make every assertion below a coin flip.
            Time.captureDeltaTime = 1.0f / 60.0f;

            fogWasEnabled = RenderSettings.fog;
            fogColorBefore = RenderSettings.fogColor;
            fogDensityBefore = RenderSettings.fogDensity;
            fogModeBefore = RenderSettings.fogMode;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0.0f;
            BlockiverseRuntimeState.Reset();

            if (managerObject != null)
                Object.Destroy(managerObject);
            if (cameraObject != null)
                Object.Destroy(cameraObject);
            if (lightingObject != null)
                Object.Destroy(lightingObject);
            if (worldlessObject != null)
                Object.Destroy(worldlessObject);

            yield return null;
            RenderSettings.fog = fogWasEnabled;
            RenderSettings.fogColor = fogColorBefore;
            RenderSettings.fogDensity = fogDensityBefore;
            RenderSettings.fogMode = fogModeBefore;
        }

        [UnityTest]
        public IEnumerator SubmergingTheHeadRaisesUnderwaterFogAndSurfacingRestoresIt()
        {
            BlockiverseWaterView waterView = CreateFixture(withLightingCycle: true);

            MoveEyeTo(WaterCellCentre());
            yield return BlendTo(waterView, 1.0f);

            Assert.That(waterView.SubmergedBlend, Is.EqualTo(1.0f).Within(0.001f),
                "The eye is inside a freshwater cell, so the blend must reach fully submerged.");
            Assert.That(waterView.SubmergedFamily, Is.EqualTo(FluidFamily.Freshwater));
            Assert.That(RenderSettings.fog, Is.True,
                "Fog must be forced on underwater even in clear weather -- clear weather is exactly when it would otherwise be off.");
            Assert.That(RenderSettings.fogMode, Is.EqualTo(FogMode.ExponentialSquared));
            // Absolute arithmetic from the public constants — full density scaled to the
            // fixture's known 2.5 m eye depth. This pins the whole chain: the probe finds the
            // surface, the ramp scales the density, and the lighting controller applies it.
            Assert.That(RenderSettings.fogDensity,
                Is.EqualTo(ExpectedFreshwaterDensityAtFixtureDepth()).Within(0.001f),
                "2.5 m under, the applied density must be the family constant scaled by the ramp.");
            Assert.That(ExpectedFreshwaterDensityAtFixtureDepth(),
                Is.LessThan(BlockiverseWaterView.FogDensityFor(FluidFamily.Freshwater)),
                "Fixture guard: this depth must genuinely sit inside the ramp, not past its floor.");

            MoveEyeTo(AirCellCentre());
            yield return BlendTo(waterView, 0.0f);

            Assert.That(waterView.SubmergedBlend, Is.EqualTo(0.0f).Within(0.001f));

            // The intent here is "surfacing hands fog back to the weather path", and it used to be
            // checked as fog == false. That only worked because clear weather disabled fog outright,
            // which was itself the bug: no aerial perspective at all on the three most common
            // weather states. Clear air now carries a deliberate floor, so absence-of-fog is no
            // longer the signal. Assert the handover directly instead — the underwater density must
            // be gone and the weather value restored.
            Assert.That(RenderSettings.fogDensity,
                Is.EqualTo(EnvironmentLightingSolver.ClearAirDensity).Within(0.0005f),
                "Surfacing must restore the weather path's clear-air density, not leave underwater fog applied.");
            Assert.That(RenderSettings.fogDensity,
                Is.LessThan(BlockiverseWaterView.FogDensityFor(FluidFamily.Freshwater) * 0.25f),
                "Whatever is applied after surfacing must be nowhere near underwater density.");
        }

        [UnityTest]
        public IEnumerator UnderwaterFogAppliesWithNoWorldTimeClockInTheScene()
        {
            // ApplyCurrentLighting returns early with no clock or sun, and that is a real runtime
            // state: CreativeWorldManager.ConfigureEnvironmentServices bails the same way. If the
            // underwater branch sat below that guard, water would be perfectly clear there.
            Color clear = RenderSettings.fogColor;
            BlockiverseWaterView waterView = CreateFixture(withLightingCycle: true, withClockAndSun: false);

            MoveEyeTo(WaterCellCentre());
            yield return BlendTo(waterView, 1.0f);

            Assert.That(RenderSettings.fog, Is.True,
                "Underwater fog must survive the clock/sun guard in BlockiverseLightingCycleController.");
            Assert.That(RenderSettings.fogDensity,
                Is.EqualTo(ExpectedFreshwaterDensityAtFixtureDepth()).Within(0.001f),
                "The clockless path must apply the same depth-ramped density as the normal one.");

            MoveEyeTo(AirCellCentre());
            yield return BlendTo(waterView, 0f);

            Assert.That(RenderSettings.fogMode, Is.EqualTo(FogMode.Exponential));
            Assert.That(RenderSettings.fogDensity, Is.EqualTo(EnvironmentLightingSolver.ClearAirDensity).Within(1e-6f));
            Assert.That(RenderSettings.fogColor, Is.EqualTo(clear));
        }

        [UnityTest]
        public IEnumerator EmberflowSubmersionIsDenserAndHotterThanFreshwater()
        {
            BlockiverseWaterView waterView = CreateFixture(withLightingCycle: true);

            MoveEyeTo(EmberflowCellCentre());
            yield return BlendTo(waterView, 1.0f);

            Assert.That(waterView.SubmergedFamily, Is.EqualTo(FluidFamily.Emberflow),
                "The sampled family comes from the cell the eye is in, not from whichever fluid was seen first.");
            // FULL density, exactly — emberflow is exempt from the depth ramp. Every lava pool
            // worldgen places is shallow, so ramping it made lava effectively transparent
            // everywhere it exists; molten rock is opaque at any depth.
            Assert.That(RenderSettings.fogDensity,
                Is.EqualTo(BlockiverseWaterView.FogDensityFor(FluidFamily.Emberflow)).Within(0.001f),
                "Being submerged in lava must be near-blinding at ANY depth — the ramp is a water model.");
            Assert.That(RenderSettings.fogColor.r, Is.GreaterThan(RenderSettings.fogColor.b));
        }

        [UnityTest]
        public IEnumerator LosingTheTrackedViewDoesNotApplyUnderwaterFogToASpectator()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            var water = CreateFixture(withLightingCycle: false);
            Camera tracked = cameraObject.GetComponent<Camera>();
            var spectator = new GameObject("Spectator");
            try
            {
                var camera = spectator.AddComponent<Camera>();
                spectator.transform.position = WaterCellCentre();
                spectator.tag = "MainCamera";
                camera.clearFlags = CameraClearFlags.Skybox;
                MoveEyeTo(WaterCellCentre());
                yield return BlendTo(water, 1f);
                tracked.enabled = false;
                yield return null;
                yield return null;
                Assert.That(tracked.clearFlags, Is.EqualTo(CameraClearFlags.Skybox));
                Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.Skybox));
                Assert.That(water.SubmergedBlend, Is.Zero);

                spectator.transform.position = AirCellCentre();
                tracked.enabled = true;
                yield return BlendTo(water, 1f);
                Assert.That(tracked.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
                Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.Skybox));
            }
            finally
            {
                Object.Destroy(spectator);
            }
        }

        [UnityTest]
        public IEnumerator CameraClearFlagsAndBackgroundAreRestoredAfterSurfacing()
        {
            BlockiverseWaterView waterView = CreateFixture(withLightingCycle: false);
            Camera camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            Color backgroundBefore = camera.backgroundColor;

            MoveEyeTo(WaterCellCentre());
            yield return BlendTo(waterView, 1.0f);

            Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor),
                "URP does not fog the skybox, so a skybox clear would leave a crisp horizon visible from the lake bed.");

            MoveEyeTo(AirCellCentre());
            yield return BlendTo(waterView, 0.0f);

            Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.Skybox),
                "The clear flags the rig shipped with must come back exactly, not be left on SolidColor.");
            Assert.That(camera.backgroundColor, Is.EqualTo(backgroundBefore),
                "The background colour is restored to the cached value, not to an approximation of it.");
        }

        [UnityTest]
        public IEnumerator LoadingANewWorldWhileSubmergedClearsTheView()
        {
            // Boot.unity never unloads, so New World and Load do not fire OnDisable or OnDestroy on
            // this component -- CreativeWorldManager swaps the VoxelWorld instance underneath it.
            // Nothing else would reset the camera clear if this path did not.
            BlockiverseWaterView waterView = CreateFixture(withLightingCycle: false);
            CreativeWorldManager manager = managerObject.GetComponent<CreativeWorldManager>();
            Camera camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;

            MoveEyeTo(WaterCellCentre());
            yield return BlendTo(waterView, 1.0f);

            LoadWaterFreeWorld(manager);
            yield return BlendTo(waterView, 0.0f);

            Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.Skybox),
                "Loading a world where the eye is no longer underwater must hand the camera clear back.");
        }

        [UnityTest]
        public IEnumerator LosingTheWorldClearsTheViewAndMusicUntilRebound()
        {
            BlockiverseWaterView view = CreateFixture(withLightingCycle: false);
            var music = cameraObject.AddComponent<BlockiverseMusicController>();
            MoveEyeTo(WaterCellCentre());
            yield return BlendTo(view, 1f);
            Assert.That(music.CurrentContext, Is.Not.EqualTo(BlockiverseMusicContext.Menu));

            worldlessObject = new GameObject("Other flooded world");
            CreativeWorldManager unrelated = CreateWorldWithFluidColumns(worldlessObject);
            Object.Destroy(managerObject);
            yield return null;
            cameraObject.SetActive(false);
            cameraObject.SetActive(true);
            yield return null;
            Assert.That(view.SubmergedBlend, Is.Zero, "A second world must not take over the water view.");
            Assert.That(view.EyeUnderwater, Is.False);
            Assert.That(cameraObject.GetComponent<Camera>().clearFlags, Is.EqualTo(CameraClearFlags.Skybox));
            Assert.That(music.CurrentContext, Is.EqualTo(BlockiverseMusicContext.Menu));

            view.Configure(unrelated, cameraObject.GetComponent<Camera>());
            yield return BlendTo(view, 1f);
            Assert.That(view.EyeUnderwater, Is.True);
        }

        [UnityTest]
        public IEnumerator AManagerWithNoWorldClearsTheViewInTheSameFrame()
        {
            // The pre-first-world state: a CreativeWorldManager exists but has generated nothing.
            // Fading out over a quarter second there would tint the title menu on the way in.
            BlockiverseWaterView waterView = CreateFixture(withLightingCycle: false);
            Camera camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;

            MoveEyeTo(WaterCellCentre());
            yield return BlendTo(waterView, 1.0f);

            // A manager that never initialized a world, handed over explicitly. Destroying the real
            // one instead would let the component re-resolve to whatever CreativeWorldManager some
            // earlier test left in the scene, which is what made an earlier version of this test
            // pass alone and fail inside the suite.
            worldlessObject = new GameObject("Worldless Manager");
            CreativeWorldManager worldless = worldlessObject.AddComponent<CreativeWorldManager>();

            Assert.That(worldless.World, Is.Null,
                "Fixture precondition: a bare CreativeWorldManager must not generate a world on Awake.");

            waterView.Configure(worldless, camera);
            yield return null;
            yield return null;

            Assert.That(waterView.SubmergedBlend, Is.EqualTo(0.0f).Within(0.001f),
                "With no world to sample, the blend snaps to zero rather than fading.");
            Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.Skybox),
                "The camera clear must be handed back as soon as there is no world behind the view.");
        }

        [UnityTest]
        public IEnumerator DuckingInOneBlockOfWaterProducesLiveBubblesAboveTheBed()
        {
            BlockiverseRuntimeState.SetRouterState(false, true);
            var view = CreateFixture(withLightingCycle: false);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            for (int x = 0; x <= 4; x++)
            for (int z = 0; z <= 4; z++)
            {
                manager.World.SetBlock(new BlockPosition(x, 4, z), BlockRegistry.Graystone);
                manager.World.SetBlock(new BlockPosition(x, 5, z), BlockRegistry.Freshwater);
            }

            MoveEyeTo(new Vector3(2.5f, 5.76f, 2.5f));
            yield return BlendTo(view, 1f);
            var bubbles = view.BubbleVolume;
            var system = bubbles.GetComponent<ParticleSystem>();
            system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            system.randomSeed = 421u;
            system.Play(false);
            yield return new WaitForSeconds(.85f);
            var samples = new ParticleSystem.Particle[system.main.maxParticles];
            int count = system.GetParticles(samples);
            Assert.That(view.EyeUnderwater, Is.True);
            Assert.That(bubbles.CurrentEmissionRate, Is.Positive);
            Assert.That(system.isPlaying, Is.True);
            Assert.That(count, Is.Positive, $"Empty at t={system.time} emitter={bubbles.transform.position}.");
            int surviving = 0;
            for (int i = 0; i < count; i++)
            {
                var bubble = samples[i];
                if (bubble.remainingLifetime <= 0f || bubble.position.y < 5f || bubble.position.y >= 6f)
                    continue;
                if (bubble.startLifetime - bubble.remainingLifetime > .12f)
                    surviving++;
            }
            Assert.That(surviving, Is.Positive, $"{count} emitted but none survived. First at {samples[0].position} age {samples[0].startLifetime - samples[0].remainingLifetime}s.");
            MoveEyeTo(new Vector3(2.5f, 6.3f, 2.5f));
            yield return null;
            yield return null;
            Assert.That(bubbles.LiveCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator EyeThresholdDoesNotChatterAndBubblesStopOnPauseDisableAndDryLand()
        {
            BlockiverseRuntimeState.SetRouterState(false, true);
            var view = CreateFixture(withLightingCycle: false);
            var settings = cameraObject.AddComponent<BlockiverseFeedbackSettings>();
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            // A wide basin lets a stroke release bubbles ahead of the camera.
            for (int x = 0; x <= 4; x++)
            for (int z = 0; z <= 4; z++)
            for (int y = 1; y < 6; y++)
                manager.World.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Freshwater);

            MoveEyeTo(new Vector3(1.5f, 5.98f, 1.5f));
            yield return null;
            Assert.That(view.EyeUnderwater, Is.False);
            MoveEyeTo(new Vector3(1.5f, 5.9f, 1.5f));
            yield return BlendTo(view, 1f);
            MoveEyeTo(new Vector3(1.5f, 6.02f, 1.5f));
            yield return null;
            Assert.That(view.EyeUnderwater, Is.True);
            MoveEyeTo(new Vector3(1.5f, 6.10f, 1.5f));
            yield return null;
            Assert.That(view.EyeUnderwater, Is.False);
            Assert.That(view.BubbleVolume.CurrentEmissionRate, Is.Zero);

            MoveEyeTo(WaterCellCentre());
            yield return BlendTo(view, 1f);
            yield return new WaitForSeconds(.75f);
            var bubbles = view.BubbleVolume;
            Assert.That(bubbles.CurrentEmissionRate, Is.EqualTo(BlockiverseBubbleVolume.MaxBubblesPerSecond).Within(.01f));
            var before = bubbles.LiveCount;
            view.EmitStroke();
            Assert.That(bubbles.LiveCount, Is.GreaterThan(before));
            Assert.That(bubbles.GetComponent<ParticleSystem>().main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));

            settings.ReducedParticles = true;
            yield return new WaitForSeconds(.4f);
            Assert.That(bubbles.CurrentEmissionRate, Is.InRange(.1f, BlockiverseBubbleVolume.MaxBubblesPerSecond * .30f));
            before = bubbles.LiveCount;
            view.EmitStroke();
            Assert.That(bubbles.LiveCount, Is.EqualTo(before));

            BlockiverseRuntimeState.SetRouterState(true, false);
            yield return null;
            Assert.That(bubbles.LiveCount, Is.Zero);
            Assert.That(bubbles.CurrentEmissionRate, Is.Zero);
            BlockiverseRuntimeState.SetRouterState(false, true);
            yield return new WaitForSeconds(.45f);
            Assert.That(bubbles.CurrentEmissionRate, Is.GreaterThan(0f));
            view.enabled = false;
            Assert.That(bubbles.CurrentEmissionRate, Is.Zero);
            Assert.That(bubbles.LiveCount, Is.Zero);
            Assert.That(view.EyeDepthMeters, Is.Zero);
            Assert.That(cameraObject.GetComponent<Camera>().clearFlags, Is.EqualTo(CameraClearFlags.Skybox));
            view.enabled = true;
            yield return BlendTo(view, 1f);
            Assert.That(bubbles.CurrentEmissionRate, Is.GreaterThan(0f));
            LoadWaterFreeWorld(manager);
            yield return null;
            Assert.That(bubbles.CurrentEmissionRate, Is.Zero);
            Assert.That(bubbles.LiveCount, Is.Zero);
            Assert.That(view.SubmergedBlend, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SoakedWicksChangeOnlyTheirOwnGripAndRestoreOnReleaseAndTeardown()
        {
            CreateFixture(withLightingCycle: false);
            var lights = managerObject.AddComponent<GlowwickLightManager>();
            lights.Configure(managerObject.GetComponent<CreativeWorldManager>().World,
                BlockRegistry.Default, cameraObject.GetComponent<Camera>());
            var torch = BlockRegistry.Glowwick;
            var dry = new Mesh();
            worldlessObject = new GameObject("Shared torch inventory");
            MeshFilter Hand(string name, float tip)
            {
                var hand = new GameObject(name).AddComponent<MeshFilter>();
                hand.transform.SetParent(worldlessObject.transform);
                hand.sharedMesh = dry;
                hand.transform.localScale = Vector3.one * HeldItemGeometry.GripScale(torch);
                hand.transform.position += new Vector3(1.5f, tip, 1.5f) - HeldItemGeometry.LightSocket(hand.transform, torch);
                return hand;
            }

            try
            {
                var peer = Hand("Peer", 5.92f);
                var local = Hand("Local", 6.25f);
                lights.Carry(peer.transform, torch, false);
                lights.Carry(local.transform, torch, true);
                yield return null;
                Mesh dark = peer.sharedMesh;
                Assert.That(dark, Is.Not.Null.And.Not.SameAs(dry));
                Assert.That(dark.vertexCount, Is.GreaterThan(0));
                Assert.That(local.sharedMesh, Is.SameAs(dry));
                Assert.That(lights.MovingWick, Is.Not.Null);

                local.transform.position = peer.transform.position;
                yield return null;
                Assert.That(local.sharedMesh, Is.SameAs(dark));
                Assert.That(lights.MovingWick, Is.Null);
                local.transform.position += Vector3.up * .10f;
                yield return null;
                Assert.That(local.sharedMesh, Is.SameAs(dark), "A damp wick lit in the jitter band.");
                local.transform.position += Vector3.up * .10f;
                yield return null;
                Assert.That(local.sharedMesh, Is.SameAs(dry));
                Assert.That(peer.sharedMesh, Is.SameAs(dark));
                lights.PutAway(peer.transform);
                Assert.That(peer.sharedMesh, Is.SameAs(dry));

                local.transform.position = peer.transform.position;
                yield return null;
                Assert.That(local.sharedMesh, Is.SameAs(dark));
                lights.enabled = false;
                Assert.That(local.sharedMesh, Is.SameAs(dry));
                yield return null;
                Assert.That(dark == null, Is.True, "World teardown leaked the wet mesh.");
            }
            finally
            {
                Object.Destroy(dry);
            }
        }

        [UnityTest]
        public IEnumerator CarriedLightsCrossWaterOncePerDipAndIgnoreTrackingJitter()
        {
            BlockiverseRuntimeState.SetRouterState(false, true);
            var view = CreateFixture(withLightingCycle: false);
            var world = managerObject.GetComponent<CreativeWorldManager>().World;
            var settings = cameraObject.AddComponent<BlockiverseFeedbackSettings>();
            var material = new Material(Shader.Find("Sprites/Default"));
            worldlessObject = new GameObject("Tracked light");
            var model = worldlessObject.transform;
            var lights = managerObject.AddComponent<GlowwickLightManager>();
            lights.Configure(world, BlockRegistry.Default, cameraObject.GetComponent<Camera>());
            void Place(BlockId id, float y, bool local = true)
            {
                model.localScale = Vector3.one * HeldItemGeometry.GripScale(id);
                model.position += new Vector3(1.5f, y, 1.5f) - HeldItemGeometry.LightSocket(model, id);
                lights.Carry(model, id, local);
            }
            try
            {
                cameraObject.AddComponent<BlockiverseVfxPool>().ConfigureParticleMaterial(material);
                var torch = BlockRegistry.Glowwick;
                Place(torch, 6.18f);
                yield return null;
                Assert.That(lights.MovingWick, Is.Not.Null);
                Place(torch, 5.97f);
                yield return null;
                Assert.That(lights.CarriedLight, Is.Null);
                for (int i = 0; i < 8; i++)
                {
                    Place(torch, i % 2 == 0 ? 6.013f : 5.986f);
                    yield return null;
                    Assert.That(lights.CarriedLight, Is.Null, "Hand jitter at the surface relit a wet wick.");
                }
                Assert.That(view.RippleCount, Is.EqualTo(1));
                Place(torch, 6.09f);
                yield return null;
                Assert.That(lights.MovingWick, Is.Not.Null);
                Assert.That(view.RippleCount, Is.EqualTo(2));

                lights.PutAway(model);
                var lamp = BlockRegistry.LumenLamp;
                Place(lamp, 5.85f);
                yield return null;
                Assert.That(view.RippleCount, Is.EqualTo(2), "Equipping underwater is not a crossing.");
                var portable = lights.CarriedLight;
                Assert.That(portable, Is.Not.Null);
                Place(lamp, 6.2f);
                yield return null;
                Assert.That(lights.CarriedLight, Is.SameAs(portable));
                Assert.That(view.RippleCount, Is.EqualTo(3));
                settings.ReducedParticles = true;
                Place(lamp, 5.75f);
                yield return null;
                Assert.That(lights.CarriedLight, Is.SameAs(portable));
                Assert.That(view.RippleCount, Is.Zero);
                settings.ReducedParticles = false;
                Place(lamp, 6.2f, false);
                yield return null;
                Place(lamp, 5.9f, false);
                yield return null;
                Assert.That(view.RippleCount, Is.Zero, "Remote hand interpolation generated a local contact.");

                Place(torch, 6.4f);
                yield return null;
                model.gameObject.SetActive(false);
                yield return null;
                Assert.That(lights.CarriedLight, Is.Null);
                Place(torch, 5.9f);
                model.gameObject.SetActive(true);
                yield return null;
                Assert.That(view.RippleCount, Is.Zero, "Restoring a tracked grip generated a contact.");
                Assert.That(lights.CarriedLight, Is.Null);
                Place(torch, 7.5f);
                yield return null;
                Assert.That(view.RippleCount, Is.Zero, "Teleporting generated a contact at the old location.");
                Assert.That(lights.MovingWick, Is.Not.Null);
                lights.PutAway(model);
                Assert.That(lights.CarriedLight, Is.Null);
            }
            finally
            {
                Object.Destroy(material);
            }
        }

        [UnityTest]
        public IEnumerator SampledRainAndWadingRingsRespectWaterShelterComfortAndWorldTeardown()
        {
            BlockiverseRuntimeState.SetRouterState(false, true);
            var view = CreateFixture(withLightingCycle: false);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            var world = manager.World;
            var fresh = new Vector3(1.5f, 5.75f, 1.5f);
            var brine = new Vector3(3.5f, 5.75f, 3.5f);
            world.SetBlock(new BlockPosition(3, 5, 3), BlockRegistry.Brine);
            var settings = cameraObject.AddComponent<BlockiverseFeedbackSettings>();
            var material = new Material(Shader.Find("Sprites/Default"));
            try
            {
                cameraObject.AddComponent<BlockiverseVfxPool>().ConfigureParticleMaterial(material);
                worldlessObject = new GameObject("Rain sensor");
                var volume = worldlessObject.AddComponent<BlockiverseWeatherVolume>();
                volume.Configure(cameraObject.transform, material, null, null);
                volume.SetPrecipitation(PrecipitationKind.Rain, 1f);
                yield return null;
                yield return null;
                var sampler = worldlessObject.transform.Find("Weather Splash Sampler").GetComponent<ParticleSystem>();
                var drop = new ParticleSystem.EmitParams
                {
                    position = fresh,
                    velocity = Vector3.zero,
                    startLifetime = 1f
                };
                sampler.Emit(drop, 1);
                yield return null;
                yield return null;
                Assert.That(view.RippleCount, Is.EqualTo(1), "A real sampled drop must land at the fluid surface.");
                Assert.That(sampler.particleCount, Is.Zero, "The drop must not splash again on the bed.");
                volume.StopImmediately();
                Assert.That(view.EmitSurfaceContact(brine, rain: true), Is.True);
                Assert.That(view.EmitSurfaceContact(EmberflowCellCentre(), rain: true), Is.True);
                Assert.That(view.EmitSurfaceContact(AirCellCentre(), rain: true), Is.False);
                Assert.That(view.RippleCount, Is.EqualTo(2));

                var rings = cameraObject.transform.Find("Surface Ripples").GetComponent<ParticleSystem>();
                var live = new ParticleSystem.Particle[24];
                Assert.That(rings.GetParticles(live), Is.EqualTo(2));
                foreach (var ring in new[] { live[0], live[1] })
                    Assert.That(ring.position.y, Is.InRange(5.95f, 6.025f));
                Assert.That(rings.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));

                world.SetBlock(new BlockPosition(1, 8, 1), BlockRegistry.Graystone);
                view.EmitSurfaceContact(fresh, rain: true);
                Assert.That(view.RippleCount, Is.EqualTo(2), "Rain reached a roofed pool.");
                view.EmitSurfaceContact(fresh);
                Assert.That(view.RippleCount, Is.EqualTo(3), "A step can still disturb water under a roof.");
                settings.ReducedParticles = true;
                yield return null;
                view.EmitSurfaceContact(brine);
                Assert.That(view.RippleCount, Is.Zero);
                settings.ReducedParticles = false;
                view.EmitSurfaceContact(brine);
                Assert.That(view.RippleCount, Is.EqualTo(1));
                yield return new WaitForSeconds(.6f);
                Assert.That(view.RippleCount, Is.Zero);
                view.EmitSurfaceContact(brine);
                LoadWaterFreeWorld(manager);
                yield return null;
                Assert.That(view.RippleCount, Is.Zero);
                var block = new MaterialPropertyBlock();
                rings.GetComponent<ParticleSystemRenderer>().GetPropertyBlock(block);
                var mask = block.GetTexture("_BaseMap");
                Assert.That(mask, Is.Not.Null);
                Object.Destroy(view);
                yield return null;
                yield return null;
                Assert.That(rings == null && mask == null, Is.True);
            }
            finally
            {
                Object.Destroy(material);
            }
        }

        BlockiverseWaterView CreateFixture(bool withLightingCycle, bool withClockAndSun = true)
        {
            managerObject = new GameObject("Water View World");
            CreativeWorldManager manager = CreateWorldWithFluidColumns(managerObject);

            cameraObject = new GameObject("Water View Camera");
            if (Object.FindAnyObjectByType<AudioListener>() == null)
                cameraObject.AddComponent<AudioListener>();
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            MoveEyeTo(AirCellCentre());

            BlockiverseWaterView waterView = cameraObject.AddComponent<BlockiverseWaterView>();
            waterView.Configure(manager, camera);

            if (!withLightingCycle)
                return waterView;

            lightingObject = new GameObject("Water View Lighting");
            WorldTimeClock clock = withClockAndSun ? lightingObject.AddComponent<WorldTimeClock>() : null;
            Light sun = withClockAndSun ? lightingObject.AddComponent<Light>() : null;

            if (sun != null)
                sun.type = LightType.Directional;

            BlockiverseLightingCycleController lighting = lightingObject.AddComponent<BlockiverseLightingCycleController>();
            lighting.Configure(clock, sun, manager, waterView);

            return waterView;
        }

        void MoveEyeTo(Vector3 position)
        {
            cameraObject.transform.position = position;
        }

        static IEnumerator BlendTo(BlockiverseWaterView waterView, float target)
        {
            for (int frame = 0; frame < MaxBlendFrames; frame++)
            {
                if (Mathf.Approximately(waterView.SubmergedBlend, target))
                {
                    // One more frame so the lighting controller's LateUpdate publishes the fog for
                    // the settled blend value.
                    yield return null;
                    yield break;
                }

                yield return null;
            }

            Assert.Fail(
                $"Submersion blend stalled at {waterView.SubmergedBlend} instead of reaching {target} within {MaxBlendFrames} frames.");
        }

        // Cell centres, so a hysteresis nudge in either direction cannot land the probe in a
        // neighbouring cell and make the test depend on the hysteresis constant.

        // The fixture's water column spans cells y = 1..5, so its surface (top face of cell 5)
        // is at world y = 6.0 and the eye at WaterCellCentre (y = 3.5) sits exactly 2.5 m under.
        // Computed from the PUBLIC ramp constants rather than read back from the view: an
        // assertion that compares the view against itself cannot fail, and a review caught
        // exactly that shape here once already.
        static float ExpectedFreshwaterDensityAtFixtureDepth()
        {
            const float fixtureEyeDepth = 2.5f;
            float rampScale = Mathf.Lerp(
                BlockiverseWaterView.MinimumDepthDensityScale,
                1.0f,
                fixtureEyeDepth / BlockiverseWaterView.FogDepthRampMeters);
            return BlockiverseWaterView.FogDensityFor(FluidFamily.Freshwater) * rampScale;
        }

        static Vector3 WaterCellCentre() => new(1.5f, 3.5f, 1.5f);

        static Vector3 EmberflowCellCentre() => new(14.5f, 3.5f, 14.5f);

        static Vector3 AirCellCentre() => new(8.5f, 8.5f, 8.5f);

        static void LoadWaterFreeWorld(CreativeWorldManager manager)
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(
                16, 12, 16, chunkSize: 4, seed: 72, groundHeight: 1, spawnPosition: new BlockPosition(8, 2, 8));
            var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);

            for (int z = 0; z < settings.Bounds.Depth; z++)
            for (int x = 0; x < settings.Bounds.Width; x++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, trackChange: false);

            manager.InitializeGeneratedWorld(
                new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
        }

        static CreativeWorldManager CreateWorldWithFluidColumns(GameObject managerObject)
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            // The two columns sit at opposite corners, further apart than freshwater's 8-cell
            // spread, so the live FluidFlowService this manager ticks can never let them meet and
            // rewrite the cell a test is sampling.
            var settings = new WorldGenerationSettings(
                16, 12, 16, chunkSize: 4, seed: 71, groundHeight: 1, spawnPosition: new BlockPosition(8, 2, 8));
            var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);

            for (int z = 0; z < settings.Bounds.Depth; z++)
            for (int x = 0; x < settings.Bounds.Width; x++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, trackChange: false);

            for (int y = 1; y <= 5; y++)
            {
                world.SetBlock(new BlockPosition(1, y, 1), BlockRegistry.Freshwater, trackChange: false);
                world.SetBlock(new BlockPosition(14, y, 14), BlockRegistry.Emberflow, trackChange: false);
            }

            CreativeWorldManager manager = managerObject.AddComponent<CreativeWorldManager>();
            manager.InitializeGeneratedWorld(
                new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
            return manager;
        }
    }
}
