using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
    public sealed partial class WaterRenderingPlayModeTests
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
            Assert.That(waterView.EyeDepthMeters, Is.EqualTo(2.5f).Within(.001f));
            Assert.That(RenderSettings.fogDensity, Is.EqualTo(.092f).Within(.001f));
            var medium = Shader.GetGlobalVector("_BlockiverseFreshwater");
            Assert.That(medium.w, Is.EqualTo(RenderSettings.fogDensity).Within(.001f));
            Assert.That(medium.z, Is.EqualTo(RenderSettings.fogColor.linear.b).Within(.001f));
            MoveEyeTo(new Vector3(1.5f, 1.5f, 1.5f));
            yield return null;
            Assert.That(waterView.EyeDepthMeters, Is.EqualTo(4.5f).Within(.001f));
            Assert.That(RenderSettings.fogDensity, Is.EqualTo(.092f).Within(.001f),
                "Approaching the bed cannot thicken the medium between viewer and bed.");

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
                Is.EqualTo(.092f).Within(0.001f),
                "The clockless path uses the same freshwater extinction.");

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
        public IEnumerator AmbientBubblesStayInWaterAndClearOfBothEyesAcrossTurnsAndMovement()
        {
            BlockiverseRuntimeState.SetRouterState(false, true);
            var view = CreateFixture(withLightingCycle: false);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            var samples = new ParticleSystem.Particle[96];
            Vector3 start = new(8.5f, 5.5f, 8.5f);

            foreach (var family in new[] { FluidFamily.Freshwater, FluidFamily.Brine })
            {
                for (int x = 0; x < 16; x++)
                for (int z = 0; z < 16; z++)
                for (int y = 1; y < 8; y++)
                    manager.World.SetBlock(new BlockPosition(x, y, z), FluidBlocks.SourceOf(family));
                MoveEyeTo(start);
                yield return BlendTo(view, 1f);
                yield return new WaitForSeconds(1.3f);
                var system = view.BubbleVolume.GetComponent<ParticleSystem>();
                Assert.That(system.emission.enabled, Is.False);
                Assert.That(system.main.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World));
                int count = system.GetParticles(samples);
                Assert.That(count, Is.InRange(4, samples.Length));
                bool middle = false, far = false;
                for (int i = 0; i < count; i++)
                {
                    Vector3 difference = Vector3.ProjectOnPlane(samples[i].position - start, Vector3.up);
                    middle |= difference.magnitude < 4f;
                    far |= difference.magnitude > 5f;
                }
                Assert.That(middle && far, Is.True, "Expect surrounding vents, including distant water.");
                Assert.That(count, Is.LessThanOrEqualTo(8), "At most two small clusters in the first burst.");
                for (int i = 0; i < count; i++)
                {
                    bool clustered = false;
                    for (int j = 0; j < count; j++)
                        if (i != j && Vector3.ProjectOnPlane(samples[i].position - samples[j].position,
                            Vector3.up).magnitude < .6f) clustered = true;
                    Assert.That(clustered, Is.True, "Ambient bubbles must rise in clusters from the bed.");
                }
                var original = samples[0];
                cameraObject.transform.Rotate(0f, 120f, 0f);
                yield return null;
                count = system.GetParticles(samples);
                int retained = System.Array.FindIndex(samples, 0, count, s => s.randomSeed == original.randomSeed);
                Assert.That(retained, Is.GreaterThanOrEqualTo(0));
                Assert.That(Vector3.Distance(samples[retained].position, original.position), Is.LessThan(.15f));
                MoveEyeTo(samples[retained].position);
                yield return null;
                yield return null;
                count = system.GetParticles(samples);
                Assert.That(count, Is.Positive);
                for (int i = 0; i < count; i++)
                {
                    var point = samples[i].position;
                    Assert.That(manager.TryGetFluidFamilyAt(point, out var sampled) && sampled == family, Is.True);
                    foreach (float offset in new[] { -.04f, .04f })
                        Assert.That(Vector3.Distance(point, cameraObject.transform.TransformPoint(offset, 0f, 0f)),
                            Is.GreaterThan(1.2f), "A bubble entered the stereo exclusion zone.");
                }
                MoveEyeTo(AirCellCentre());
                yield return BlendTo(view, 0f);
                Assert.That(view.BubbleVolume.LiveCount, Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator SeabedVentsRestBetweenBurstsWhileTheHeadIsStillUnderwater()
        {
            BlockiverseRuntimeState.SetRouterState(false, true);
            var view = CreateFixture(withLightingCycle: false);
            var world = managerObject.GetComponent<CreativeWorldManager>().World;
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
            for (int y = 1; y < 8; y++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Freshwater);
            MoveEyeTo(new Vector3(8.5f, 5.5f, 8.5f));
            yield return BlendTo(view, 1f);
            yield return new WaitForSeconds(1.3f);
            Assert.That(view.BubbleVolume.LiveCount, Is.InRange(4, 8));
            yield return new WaitForSeconds(4f);
            Assert.That(view.EyeUnderwater);
            Assert.That(view.BubbleVolume.LiveCount, Is.Zero, "Quiet water between bursts.");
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

            settings.ReduceEffects = true;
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
                var lamp = BlockRegistry.Lantern;
                Place(lamp, 5.85f);
                yield return null;
                Assert.That(view.RippleCount, Is.EqualTo(2), "Equipping underwater is not a crossing.");
                var portable = lights.CarriedLight;
                Assert.That(portable, Is.Not.Null);
                Place(lamp, 6.2f);
                yield return null;
                Assert.That(lights.CarriedLight, Is.SameAs(portable));
                Assert.That(view.RippleCount, Is.EqualTo(3));
                settings.ReduceEffects = true;
                Place(lamp, 5.75f);
                yield return null;
                Assert.That(lights.CarriedLight, Is.SameAs(portable));
                Assert.That(view.RippleCount, Is.Zero);
                settings.ReduceEffects = false;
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
        public IEnumerator BothRainStreamsShareNightLightingAndMeetTheActualFlowSurface()
        {
            BlockiverseRuntimeState.SetRouterState(false, true);
            var view = CreateFixture(withLightingCycle: true);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            var world = manager.World;
            var stream = new BlockPosition(7, 5, 7);
            var levels = new System.Collections.Generic.Dictionary<BlockPosition, int> { [stream] = 1 };
            world.SetBlock(stream, BlockRegistry.FreshwaterFlow);
            world.BindFlowLevels(levels);
            var cycle = lightingObject.GetComponent<BlockiverseLightingCycleController>();
            cycle.Clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, .75f, 0f);
            var material = new Material(Shader.Find("Sprites/Default"));
            try
            {
                cameraObject.AddComponent<BlockiverseVfxPool>().ConfigureParticleMaterial(material);
                worldlessObject = new GameObject("Rain at night");
                var volume = worldlessObject.AddComponent<BlockiverseWeatherVolume>();
                volume.Configure(cameraObject.transform, material, null, null);
                volume.BindColumns(manager.SkyLight, cycle);
                volume.SetPrecipitation(PrecipitationKind.Rain, 1f);
                var rain = worldlessObject.GetComponent<ParticleSystem>();
                var sampler = worldlessObject.transform.Find("Weather Splash Sampler").GetComponent<ParticleSystem>();
                var streams = new[] { rain, sampler };
                foreach (var system in streams)
                {
                    var emission = system.emission;
                    emission.enabled = false;
                }
                yield return null;
                yield return null;
                // In the upper, dry part of a flow cell, both visible drops
                // survive and receive the same open-sky night illumination.
                foreach (var system in streams)
                    system.Emit(new ParticleSystem.EmitParams
                    {
                        position = new Vector3(7.5f, 5.5f, 7.5f), velocity = Vector3.zero, startLifetime = 2f
                    }, 1);
                yield return null;
                yield return null;
                var live = new ParticleSystem.Particle[2];
                var expected = cycle.Medium.ParticleTint(rain.main.startColor.color, 1f, false);
                Assert.That(expected.b, Is.LessThan(180));
                foreach (var system in streams)
                {
                    Assert.That(system.GetParticles(live), Is.EqualTo(1));
                    Assert.That(live[0].startColor, Is.EqualTo(expected));
                }
                Assert.That(view.RippleCount, Is.Zero);

                // Raise the surface without replacing the block. Only the
                // collision sample should emit a ring and both drops expire.
                levels[stream] = FluidBlocks.FlowDistance(FluidFamily.Freshwater) - 1;
                world.NotifyFlowLevelChanged(stream);
                yield return null;
                yield return null;
                foreach (var system in streams) Assert.That(system.particleCount, Is.Zero);
                Assert.That(view.RippleCount, Is.EqualTo(1));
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
                var spray = sampler.transform.GetChild(0).GetComponent<ParticleSystem>();
                Assert.That(spray.particleCount, Is.GreaterThanOrEqualTo(2), "The exposed surface should throw spray.");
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
                settings.ReduceEffects = true;
                yield return null;
                view.EmitSurfaceContact(brine);
                Assert.That(view.RippleCount, Is.Zero);
                settings.ReduceEffects = false;
                view.EmitSurfaceContact(brine);
                Assert.That(view.RippleCount, Is.EqualTo(1));
                for (int i = 0; i < 24; i++)
                    Assert.That(view.EmitSurfaceContact(brine, rain: true), Is.True);
                Assert.That(view.RippleCount, Is.EqualTo(2), "The same patch accumulated too many rings.");
                Assert.That(rings.GetParticles(live), Is.EqualTo(2));
                Assert.That(Mathf.Abs(live[1].startColor.a - live[0].startColor.a), Is.GreaterThan(20));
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

        [UnityTest]
        public IEnumerator FixedLightDescentUsesTheSameMediumOnBothSidesOfTheWaterline()
        {
            var view = CreateFixture(withLightingCycle: true);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            var world = manager.World;
            // Two checkerboard beds at the same depth. The existing test columns are
            // outside the view. No clock existed when this fixture bound its world.
            for (int x = 1; x < 15; ++x)
            for (int z = 5; z < 11; ++z)
            {
                world.SetBlock(new BlockPosition(x, 0, z),
                    (x + z) % 2 == 0 ? BlockRegistry.Graystone : BlockRegistry.MeadowTurf);
                for (int y = 1; y <= 5; ++y)
                    world.SetBlock(new BlockPosition(x, y, z), x < 8 ? BlockRegistry.Freshwater : BlockRegistry.Brine);
            }
            var clock = lightingObject.GetComponent<WorldTimeClock>();
            clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, .25f, 0f);
            var camera = cameraObject.GetComponent<Camera>();
            camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
#if UNITY_EDITOR
            bool capture = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WATER_PREVIEWS") == "1" &&
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            var measurements = new System.Text.StringBuilder("pose,eye,meanLuma,checkerContrast\n");
            var regressions = new System.Text.StringBuilder();
            if (capture)
            {
                var renderer = BlockiversePlayModeSceneTestUtility.AddTestRenderer(managerObject);
                renderer.Configure(world, BlockRegistry.Default, null, -1);
            }
#endif
            foreach (var (phase, name) in new[] { (.25f, "Noon"), (.5f, "Dusk"), (.75f, "Midnight") })
            {
                clock.SetNormalizedTime(phase);
                foreach (var (x, family) in new[] { (4f, FluidFamily.Freshwater), (12f, FluidFamily.Brine) })
                {
#if UNITY_EDITOR
                    var distantContrast = Vector2.zero;
#endif
                    foreach (var (height, step) in new[] { (9f, "Above"), (5.9f, "Surface"), (3.5f, "Mid"), (2f, "Near") })
                    {
                        var head = new Vector3(x, height, 8f);
                        MoveEyeTo(head);
                        yield return null;
                        yield return BlendTo(view, height > 6f ? 0f : 1f);
                        var medium = Shader.GetGlobalVector(family == FluidFamily.Freshwater
                            ? "_BlockiverseFreshwater" : "_BlockiverseBrine");
                        Assert.That(medium.w, Is.EqualTo(BlockiverseWaterView.FogDensityFor(family)).Within(.001f));
                        Assert.That(view.EyeDepthMeters, Is.EqualTo(Mathf.Max(0f, 6f - height)).Within(.001f));
                        Vector4 eyeWater = Shader.GetGlobalVector("_BlockiverseEyeWater");
                        Assert.That(eyeWater.x, Is.EqualTo(Mathf.Max(0f, 6f - height)).Within(.001f));
                        Assert.That(eyeWater.y, Is.EqualTo(height < 6f ? medium.w : 0f).Within(.001f));
                        if (height < 6f)
                        {
                            Assert.That(view.SubmergedFamily, Is.EqualTo(family));
                            Assert.That(RenderSettings.fogDensity, Is.EqualTo(medium.w).Within(.001f));
                            Assert.That(camera.backgroundColor.linear.b, Is.EqualTo(medium.z).Within(.001f));
                        }
#if UNITY_EDITOR
                        if (capture)
                        {
                            var contrast = CaptureWaterPair(camera, head, $"{name}-{family}-{step}", measurements);
                            AssertWetFacesLookTheSameInEitherDrawOrder(camera, head, $"{name}-{family}-{step}");
                            if (step == "Above" || step == "Surface")
                                distantContrast = Vector2.Max(distantContrast, contrast);
                            if (step == "Near" && (contrast.x <= distantContrast.x || contrast.y <= distantContrast.y))
                                regressions.AppendLine($"{name}-{family} near contrast {contrast} must exceed " +
                                    $"above and surface contrast {distantContrast} in both eyes.");
                        }
#endif
                    }
                }
            }
#if UNITY_EDITOR
            if (capture)
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine("TestResults", "Unity", "Water", "Optics.csv"),
                    measurements.ToString());
                Assert.That(regressions.Length, Is.Zero, regressions.ToString());
            }
#endif
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator BridgeSupportsRemainDistinctPastTheFirstBlockBelowTheSurface()
        {
            var view = CreateFixture(withLightingCycle: true);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            LoadWaterFreeWorld(manager);
            var world = manager.World;
            // Two matched light/dark supports in each medium. Project the
            // same patches down the faces from above, just below and nearer.
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
            for (int y = 1; y <= 5; y++)
                world.SetBlock(new BlockPosition(x, y, z), x < 8 ? BlockRegistry.Freshwater : BlockRegistry.Brine);
            foreach (int x in new[] { 4, 12 })
            for (int y = 1; y <= 7; y++)
            {
                world.SetBlock(new BlockPosition(x - 1, y, 11), BlockRegistry.DarkSlate);
                world.SetBlock(new BlockPosition(x, y, 11), BlockRegistry.SnowBlock);
            }
            var clock = lightingObject.GetComponent<WorldTimeClock>();
            clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, .25f, 0f);
            var camera = cameraObject.GetComponent<Camera>();
            camera.transform.rotation = Quaternion.Euler(12f, 0f, 0f);
            camera.fieldOfView = 70;
            camera.aspect = 1;
            bool graphics = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            bool save = graphics && System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WATER_PREVIEWS") == "1";
            if (graphics)
                BlockiversePlayModeSceneTestUtility.AddTestRenderer(managerObject).Configure(world, BlockRegistry.Default, null, -1);
            var measurements = new System.Text.StringBuilder("pose,eye,depth,rgbSeparation\n");
            var misses = new System.Text.StringBuilder();
            foreach (var (phase, name) in new[] { (.25f, "Noon"), (.75f, "Midnight") })
            foreach (var (x, family) in new[] { (4, FluidFamily.Freshwater), (12, FluidFamily.Brine) })
            foreach (var (height, z, step) in new[] { (6.25f, 2f, "Above"), (5.8f, 2f, "JustBelow"), (5.8f, 7f, "Near") })
            {
                clock.SetNormalizedTime(phase);
                var head = new Vector3(x, height, z);
                MoveEyeTo(head);
                yield return null;
                yield return BlendTo(view, height > 6f ? 0f : 1f);
                Assert.That(view.IsSubmerged, Is.EqualTo(height < 6f));
                if (view.IsSubmerged) Assert.That(view.SubmergedFamily, Is.EqualTo(family));
                if (!graphics) continue;
                string pose = $"Pier-{name}-{family}-{step}";
                ReadStereoPair(camera, head, save ? pose : null, (eye, rgb, size) =>
                {
                    foreach (float depth in new[] { .5f, 1.5f, 2.5f })
                    {
                        Vector3 Patch(float offset)
                        {
                            var center = camera.WorldToViewportPoint(new Vector3(x + offset, 6f - depth, 11f));
                            int u = Mathf.FloorToInt(center.x * size), v = Mathf.FloorToInt(center.y * size);
                            var sum = Vector3.zero;
                            for (int j = -3; j <= 3; j++)
                            for (int i = -3; i <= 3; i++)
                            {
                                var c = rgb[(v + j) * size + u + i];
                                sum += new Vector3(c.r, c.g, c.b);
                            }
                            return sum / 49f;
                        }
                        float delta = Vector3.Distance(Patch(-.5f), Patch(.5f));
                        measurements.AppendLine(System.FormattableString.Invariant($"{pose},{eye},{depth:F1},{delta:F2}"));
                        // Reflection can conceal submerged objects when viewed from air.
                        // Once underwater a uniform fog colour must not replace both faces.
                        if (height < 6 && delta < 2f)
                            misses.AppendLine($"{pose} {eye}, depth {depth}: contrast {delta}.");
                    }
                });
            }
            if (save)
                System.IO.File.WriteAllText(System.IO.Path.Combine("TestResults", "Unity", "Water", "Pier.csv"),
                    measurements.ToString());
            Assert.That(misses.Length, Is.Zero, misses.ToString());
        }

        [UnityTest]
        public IEnumerator FixedLightShorelineKeepsTheGravelPathDistinctFromWaterAndTurf()
        {
            var view = CreateFixture(withLightingCycle: true);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            LoadWaterFreeWorld(manager);
            var world = manager.World;
            // Use the settlement's real gravel path, one unlit bank, and a level
            // freshwater edge. No lanterns, player lights or distant motion.
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
                world.SetBlock(new BlockPosition(x, 1, z), x < 7 ? BlockRegistry.Freshwater :
                    x < 9 ? BlockRegistry.ShingleGravel : BlockRegistry.MeadowTurf);
            var clock = lightingObject.GetComponent<WorldTimeClock>();
            clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, .25f, 0f);
            var camera = cameraObject.GetComponent<Camera>();
            var head = new Vector3(8, 3.65f, 4);
            MoveEyeTo(head);
            camera.transform.rotation = Quaternion.Euler(25f, 0f, 0f);
            camera.fieldOfView = 70;
            camera.aspect = 1;
            bool graphics = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            bool save = graphics && System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WATER_PREVIEWS") == "1";
            var measurements = new System.Text.StringBuilder("phase,eye,pathLuma,pathWaterRgbDistance,pathBankRgbDistance\n");
            var regressions = new System.Text.StringBuilder();
            var day = Vector2.zero;
            if (graphics)
            {
                var renderer = BlockiversePlayModeSceneTestUtility.AddTestRenderer(managerObject);
                renderer.Configure(world, BlockRegistry.Default, null, -1);
            }
            foreach (var (phase, name) in new[] { (.25f, "Noon"), (.5f, "Dusk"), (.75f, "Midnight") })
            {
                clock.SetNormalizedTime(phase);
                yield return null;
                Assert.That(view.IsSubmerged, Is.False);
                var floor = Shader.GetGlobalVector("_BlockiverseDiffuseFloor");
                if (phase == .25f) Assert.That(floor.y, Is.Zero.Within(.001f));
                else Assert.That(floor.y, Is.GreaterThan(.025f), "The darkest phase still needs open sky fill.");
                if (!graphics) continue;
                ReadStereoPair(camera, head, save ? "Shore-" + name : null, (eye, rgb, size) =>
                {
                    // Project patches on the actual surfaces. Pixel locations differ in each eye.
                    Vector3 Patch(float x)
                    {
                        Vector3 center = camera.WorldToViewportPoint(new Vector3(x, 2f, 7.5f));
                        int u = Mathf.FloorToInt(center.x * size), v = Mathf.FloorToInt(center.y * size);
                        var sum = Vector3.zero;
                        for (int j = -4; j <= 4; j++)
                        for (int i = -4; i <= 4; i++)
                        {
                            var pixel = rgb[(v + j) * size + u + i];
                            sum += new Vector3(pixel.r, pixel.g, pixel.b);
                        }
                        return sum / 81f;
                    }
                    var path = Patch(7.5f);
                    float luma = Vector3.Dot(path, new Vector3(.2126f, .7152f, .0722f));
                    float water = Vector3.Distance(path, Patch(6.5f));
                    float bank = Vector3.Distance(path, Patch(9.5f));
                    measurements.AppendLine(System.FormattableString.Invariant(
                        $"{name},{eye},{luma:F2},{water:F2},{bank:F2}"));
                    int index = eye == "Left" ? 0 : 1;
                    if (phase == .25f) day[index] = luma;
                    // Regression guards against black pixels, lost boundaries and
                    // a permanently bright day. These are image units, not nits.
                    if (luma < 8 || water < 3 || bank < 3 || phase != .25f && luma >= day[index] * .8f)
                        regressions.AppendLine($"{name} {eye}: path {luma:F2}, water {water:F2}, turf {bank:F2}.");
                });
            }
            if (save)
                System.IO.File.WriteAllText(System.IO.Path.Combine("TestResults", "Unity", "Water", "Shore.csv"),
                    measurements.ToString());
            Assert.That(regressions.Length, Is.Zero, regressions.ToString());
        }

        // Synthetic, parallel desktop cameras at a fixed separation. Optical checks on an
        // actual headset remain separate, including single-pass stereo and lens distortion.
        [UnityTest]
        public IEnumerator StereoSurfaceSequenceSeparatesLeafShadowsFromWoodGrainAndHeadMotion()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WATER_PREVIEWS") != "1")
                yield break;

            CreateFixture(withLightingCycle: true);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            LoadWaterFreeWorld(manager);
            var world = manager.World;
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
                world.SetBlock(new BlockPosition(x, 1, z), BlockRegistry.Graystone);
            for (int x = 5; x < 11; x++)
            {
                world.SetBlock(new BlockPosition(x, 6, 7), x < 8 ? BlockRegistry.Leafmoss : BlockRegistry.BranchwoodLog);
                world.SetBlock(new BlockPosition(x, 2, 10), BlockRegistry.WorkPlank);
            }
            world.SetBlock(new BlockPosition(7, 2, 9), BlockRegistry.Doorleaf);
            world.SetBlock(new BlockPosition(7, 3, 9), BlockRegistry.DoorleafUpper);
            var pillow = new BlockPosition(8, 2, 8);
            Assert.That(Furniture.TryPartner(pillow, BlockRegistry.WoodenBed, out var foot, out var second), Is.True);
            world.SetBlock(pillow, BlockRegistry.WoodenBed);
            world.SetBlock(foot, second);
            var clock = lightingObject.GetComponent<WorldTimeClock>();
            clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, .25f, 0f);
            var camera = cameraObject.GetComponent<Camera>();
            var head = new Vector3(8, 3.65f, 4);
            MoveEyeTo(head);
            camera.transform.rotation = Quaternion.Euler(16f, 0f, 0f);
            camera.fieldOfView = 70;
            camera.aspect = 1;
            var renderer = BlockiversePlayModeSceneTestUtility.AddTestRenderer(managerObject);
            renderer.Configure(world, BlockRegistry.Default, null, -1);
            yield return null;
            yield return null;
            var report = new System.Text.StringBuilder("trial,frame,eye,patch,meanAbsChange8bit,maxChange8bit,range8bit\n");
            foreach (var trial in new[] { "Still", "Sun", "View" })
            {
                var previous = new Color32[2][];
                for (int frame = 0; frame < 12; frame++)
                {
                    clock.SetNormalizedTime(.25f + (trial == "Sun" ? frame * .00008f : 0f));
                    camera.transform.rotation = Quaternion.Euler(16f, trial == "View" ? frame * .09f : 0f, 0);
                    yield return null;
                    ReadStereoPair(camera, head, $"Surface-{trial}-{frame:D2}", (eye, rgb, size) =>
                    {
                        int side = eye == "Left" ? 0 : 1;
                        foreach (var (patch, x0, y0) in new[] { ("Leaf", 48, 48), ("Trunk", 142, 48), ("Wood", 96, 116) })
                        {
                            int total = 0, peak = 0, low = 255, high = 0;
                            for (int y = y0; y < y0 + 48; y++)
                            for (int x = x0; x < x0 + 64; x++)
                            {
                                int index = y * size + x;
                                int value = rgb[index].g;
                                low = Mathf.Min(low, value);
                                high = Mathf.Max(high, value);
                                int difference = previous[side] == null ? 0 : Mathf.Abs(previous[side][index].g - value);
                                total += difference;
                                peak = Mathf.Max(peak, difference);
                            }
                            report.AppendLine(System.FormattableString.Invariant(
                                $"{trial},{frame},{eye},{patch},{total / 3072f:F4},{peak},{high - low}"));
                            if (trial == "Still" && frame > 1)
                                Assert.That(peak, Is.LessThanOrEqualTo(1), "Fixed exposure and eye pose must not oscillate.");
                            if (patch == "Wood") Assert.That(high - low, Is.GreaterThan(5), "Missing test geometry.");
                        }
                        previous[side] = rgb;
                    });
                }
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine("TestResults", "Unity", "Water", "Surface.csv"), report.ToString());
        }

        [UnityTest]
        public IEnumerator StereoWaterEffectsAtRoofEdgeAndSubmergedAcrossBothFluids()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WATER_PREVIEWS") != "1")
                yield break;
            BlockiverseRuntimeState.SetRouterState(false, true);
            var view = CreateFixture(withLightingCycle: true);
            var material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(BlockiverseProject.VfxParticleMaterialPath);
            Assert.That(material, Is.Not.Null);
            cameraObject.AddComponent<BlockiverseVfxPool>().ConfigureParticleMaterial(material);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            var world = manager.World;
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
            {
                for (int y = 1; y <= 5; y++)
                    world.SetBlock(new BlockPosition(x, y, z), x < 8 ? BlockRegistry.Freshwater : BlockRegistry.Brine);
                if (z == 8 && x % 8 == 2)
                    world.SetBlock(new BlockPosition(x, 9, z), BlockRegistry.Graystone);
            }
            BlockiversePlayModeSceneTestUtility.AddTestRenderer(managerObject).Configure(world, BlockRegistry.Default, null, -1);
            var clock = lightingObject.GetComponent<WorldTimeClock>();
            clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, .25f, 0f);
            var camera = cameraObject.GetComponent<Camera>();
            camera.fieldOfView = 75f;
            camera.aspect = 1f;
            // A ring's crest is about two centimetres wide. At the default 3.4 pixels
            // per degree it is thinner than a pixel, which hides both a missing ring
            // and an overly bright one. The headset resolves roughly 25 per degree.
            const int resolution = 1024;
            var report = new System.Text.StringBuilder("pose,eye,count,intrusions,changedPixels,maxRgbDelta\n");
            var regressions = new System.Text.StringBuilder();
            var particles = new ParticleSystem.Particle[96];
            foreach (var (time, phase) in new[] { (.25f, "Day"), (.75f, "Night") })
            foreach (var (x, name) in new[] { (4.5f, "Freshwater"), (12.5f, "Brine") })
            foreach (bool dive in new[] { false, true })
            {
                clock.SetNormalizedTime(time);
                var head = new Vector3(x, dive ? 4f : 8.5f, 4.5f);
                MoveEyeTo(head);
                camera.transform.rotation = Quaternion.Euler(dive ? 0 : 35, 0, 0);
                yield return null;
                yield return BlendTo(view, dive ? 1f : 0f);
                if (dive) yield return new WaitForSeconds(1.6f);
                else
                {
                    for (int i = -2; i <= 2; i++)
                        view.EmitSurfaceContact(new Vector3(x + i, 5.75f, 8.5f), rain: true);
                    Assert.That(view.RippleCount, Is.EqualTo(4), "One impact should be sheltered.");
                }
                var system = dive ? view.BubbleVolume.GetComponent<ParticleSystem>() :
                    camera.transform.Find("Surface Ripples").GetComponent<ParticleSystem>();
                var renderer = system.GetComponent<ParticleSystemRenderer>();
                var coverage = new int[2];
                for (int sample = 0; sample < 3; sample++)
                {
                    if (sample == 1) camera.transform.Rotate(0f, 12f, 0f, Space.World);
                    if (sample == 2) head.x += .35f;
                    MoveEyeTo(head);
                    for (int frame = 0; frame < 4; frame++) yield return null;
                    string pose = $"{phase}-{name}-{(dive ? "Dive" : "Roof")}-{sample}";
                    int count = system.GetParticles(particles);
                    Assert.That(count, Is.InRange(1, system.main.maxParticles));
                    var baseline = new Color32[2][];
                    renderer.enabled = false;
                    // Save the same-frame water control for the stationary rain
                    // view. Waves, shelter, light and camera are unchanged.
                    string controlName = !dive && sample == 0 ? pose + "-NoRings" : null;
                    ReadStereoPair(camera, head, controlName, (eye, rgb, _) => baseline[eye == "Left" ? 0 : 1] = rgb, resolution);
                    renderer.enabled = true;
                    ReadStereoPair(camera, head, pose, (eye, rgb, _) =>
                    {
                        int intrusions = 0, changed = 0, peak = 0;
                        var control = baseline[eye == "Left" ? 0 : 1];
                        for (int i = 0; i < count; i++)
                            if (Vector3.Distance(camera.transform.position, particles[i].position) < 1.2f) intrusions++;
                        // Pixel coverage is a fill proxy, separate from GPU time on device.
                        for (int i = 0; i < rgb.Length; i++)
                        {
                            int delta = Mathf.Max(Mathf.Abs(rgb[i].r - control[i].r),
                                Mathf.Max(Mathf.Abs(rgb[i].g - control[i].g), Mathf.Abs(rgb[i].b - control[i].b)));
                            if (delta >= 2) changed++;
                            peak = Mathf.Max(peak, delta);
                        }
                        coverage[eye == "Left" ? 0 : 1] += changed;
                        report.AppendLine($"{pose},{eye},{count},{intrusions},{changed},{peak}");
                        Assert.That(intrusions, Is.Zero, pose + eye);
                        // Every ring has to read against its own water, day and night,
                        // without turning into a bright circle on a dark pool.
                        if (!dive && (peak < 4 || changed < 24 || peak > 48))
                            regressions.AppendLine($"{pose} {eye}: ripple contrast {peak} over {changed} pixels.");
                    }, resolution);
                }
                if (Mathf.Min(coverage[0], coverage[1]) == 0)
                    regressions.AppendLine($"{phase} {name} dive={dive} requires visible particles in both eyes.");
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine("TestResults", "Unity", "Water", "Effects.csv"), report.ToString());
            Assert.That(regressions.Length, Is.Zero, regressions.ToString());
        }

        static void ReadStereoPair(Camera camera, Vector3 head, string saveName, System.Action<string, Color32[], int> read,
            int size = 256, string folder = "Water")
        {
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(size, size, 24);
            var pixels = new Texture2D(size, size, TextureFormat.RGB24, false);
            var originalTarget = camera.targetTexture;
            var stereo = camera.stereoTargetEye;
            try
            {
                var directory = System.IO.Path.Combine("TestResults", "Unity", folder);
                if (saveName != null) System.IO.Directory.CreateDirectory(directory);
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.targetTexture = target;
                foreach (var (offset, eye) in new[] { (-.032f, "Left"), (.032f, "Right") })
                {
                    camera.transform.position = head + camera.transform.right * offset;
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    pixels.Apply();
                    if (saveName != null)
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory, $"{saveName}-{eye}.png"),
                            pixels.EncodeToPNG());
                    read(eye, pixels.GetPixels32(), size);
                }
            }
            finally
            {
                camera.transform.position = head;
                camera.targetTexture = originalTarget;
                camera.stereoTargetEye = stereo;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }

        // Wet terrain draws after dry terrain only to save GPU time. The picture must not depend on it.
        // Both orders render within one frame, so the moving water is identical in each.
        static void AssertWetFacesLookTheSameInEitherDrawOrder(Camera camera, Vector3 head, string name)
        {
            var wet = Object.FindObjectsByType<MeshRenderer>().SelectMany(r => r.sharedMaterials)
                .Where(m => m != null && m.IsKeywordEnabled(BlockVisualAtlas.SubmergedShaderKeyword) &&
                    m.renderQueue <= (int)UnityEngine.Rendering.RenderQueue.GeometryLast).Distinct().ToArray();
            Assert.That(wet, Is.Not.Empty, "Setup: the scene needs submerged terrain.");
            var shipped = new Dictionary<string, Color32[]>();
            ReadStereoPair(camera, head, null, (eye, rgb, _) => shipped[eye] = rgb);
            foreach (var material in wet) material.renderQueue--;
            try
            {
                ReadStereoPair(camera, head, null, (eye, rgb, _) =>
                    Assert.That(rgb.SequenceEqual(shipped[eye]), Is.True, $"{name} {eye} changed with the draw order."));
            }
            finally
            {
                foreach (var material in wet) material.renderQueue++;
            }
        }

        static Vector2 CaptureWaterPair(Camera camera, Vector3 head, string name, System.Text.StringBuilder measurements)
        {
            var pair = Vector2.zero;
            ReadStereoPair(camera, head, name, (eye, rgb, size) =>
            {
                // Sample the same central four checker tiles at each distance. Report
                // image luma and the green-minus-blue separation between turf and stone,
                // both in 8-bit image units. These are not headset luminance readings.
                int half = size / 2;
                int radius = Mathf.RoundToInt(.3f * half / Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f)
                    / (head.y - 1f));
                int start = Mathf.Max(1, Mathf.RoundToInt(radius * .4f));
                double luma = 0, contrast = 0;
                int pairs = 0;
                for (int x = start; x <= radius; x++)
                for (int y = start; y <= radius; y++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int column = half + sign * x;
                    var a = rgb[(half + sign * y) * size + column];
                    var b = rgb[(half - sign * y) * size + column];
                    luma += .2126 * (a.r + b.r) + .7152 * (a.g + b.g) + .0722 * (a.b + b.b);
                    contrast += (a.g - a.b) - (b.g - b.b);
                    pairs++;
                }
                float separation = (float)System.Math.Abs(contrast / pairs);
                pair[eye == "Left" ? 0 : 1] = separation;
                measurements.AppendLine(System.FormattableString.Invariant(
                    $"{name},{eye},{luma / (2 * pairs):F2},{separation:F2}"));
            });
            return pair;
        }
#endif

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
