using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.VR;
using Blockiverse.WorldGen;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class LightingCyclePlayModeTests
    {
        const string BootSceneName = "Boot";

        // Synthetic per-eye frusta exercise the real sky shader. A mirror crop
        // cannot establish the angular size of either source eye.
        [UnityTest]
        public IEnumerator LunarDiscHasEqualAngularDiametersAndOnlyThePhaseClipsOneSide()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;

            var shader = Shader.Find("Blockiverse/Sky");
            Assert.That(shader, Is.Not.Null);
            var host = new GameObject("Sky projection fixture");
            var sky = new Material(shader);
            var camera = host.AddComponent<Camera>();
            var previous = RenderTexture.active;
            const int width = 896, height = 768;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear);
            var frame = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            var save = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WATER_PREVIEWS") == "1";
            var directory = System.IO.Path.Combine("TestResults", "Unity", "Sky");
            var csv = new System.Text.StringBuilder("eye,offset,phase,angularWidth,angularHeight,litRatio\n");
            try
            {
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.cullingMask = 0;
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.allowHDR = false;
                camera.targetTexture = target;
                host.AddComponent<Skybox>().material = sky;
                foreach (string property in new[] { "_ZenithColor", "_GroundColor", "_HorizonColor" })
                    sky.SetColor(property, Color.black);
                sky.SetColor("_SunColor", Color.white);
                sky.SetFloat("_CloudCoverage", 0);
                sky.SetFloat("_StarVisibility", 0);
                if (save) System.IO.Directory.CreateDirectory(directory);
                yield return null;
                foreach (int eye in new[] { -1, 1 })
                foreach (int offset in new[] { 0, 30 })
                {
                    camera.transform.position = Vector3.right * (eye * .032f);
                    var projection = Matrix4x4.Perspective(70f, (float)width / height, .05f, 100f);
                    projection.m02 = .045f * eye;
                    camera.projectionMatrix = projection;
                    var inverse = projection.inverse;
                    var orientation = Quaternion.Euler(-12, offset * eye, 0);
                    Vector3 axis = orientation * Vector3.right;
                    Vector3 up = orientation * Vector3.up;
                    Vector3 pole = orientation * Vector3.forward;
                    sky.SetVector("_SunDirection", pole);
                    foreach (int phase in new[] { 4, 3, 5 })
                    {
                        sky.SetVector("_LunarLight", SkyGradientSolver.MoonLightVector(phase, axis));
                        camera.Render();
                        RenderTexture.active = target;
                        frame.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                        frame.Apply();
                        var pixels = frame.GetPixels32();
                        float left = 90, right = -90, low = 90, high = -90;
                        for (int i = 0; i < pixels.Length; i++)
                        {
                            // Ignore the broad atmospheric glow at the limb.
                            if (pixels[i].g < 204) continue;
                            Vector3 ray = inverse.MultiplyPoint(new Vector3(
                                2f * (i % width + .5f) / width - 1, 2f * (i / width + .5f) / height - 1, 0));
                            ray.z = -ray.z;
                            float depth = Vector3.Dot(ray, pole);
                            float x = Mathf.Atan2(Vector3.Dot(ray, axis), depth) * Mathf.Rad2Deg;
                            float y = Mathf.Atan2(Vector3.Dot(ray, up), depth) * Mathf.Rad2Deg;
                            left = Mathf.Min(left, x);
                            right = Mathf.Max(right, x);
                            low = Mathf.Min(low, y);
                            high = Mathf.Max(high, y);
                        }
                        float horizontal = right - left;
                        float vertical = high - low;
                        string side = eye < 0 ? "Left" : "Right";
                        csv.AppendLine(System.FormattableString.Invariant(
                            $"{side},{offset},{phase},{horizontal:F4},{vertical:F4},{horizontal / vertical:F4}"));
                        if (save)
                            System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,
                                $"Moon-{side}-{offset}-{phase}.png"), frame.EncodeToPNG());
                        float pixel = 2f * Mathf.Rad2Deg / (height * projection.m11);
                        Assert.That(vertical, Is.InRange(4f, 9f), "Missing or clipped moon");
                        if (phase == 4)
                            Assert.That(horizontal, Is.EqualTo(vertical).Within(2 * pixel));
                        else
                        {
                            // Both gibbous phases illuminate (1 + cos(45°)) / 2
                            // of the equator. Their dark sides face opposite ways.
                            Assert.That(horizontal / vertical, Is.EqualTo(.85355f).Within(.045f));
                            Assert.That((right + left) * (4 - phase), Is.GreaterThan(pixel));
                        }
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(frame);
                Object.Destroy(host);
                Object.Destroy(sky);
                if (save) System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "Moon.csv"), csv.ToString());
            }
        }

        [UnityTest]
        public IEnumerator DisabledOrReplacedWorldHasNoOldHeatSourcesOrLightSlots()
        {
            var host = new GameObject("Fire lifetime");
            try
            {
                var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 4, seed: 7);
                var manager = host.AddComponent<GlowwickLightManager>();
                var registry = BlockRegistry.CreateDefault();
                var camp = new BlockPosition(4, 2, 4);
                var torch = new BlockPosition(5, 2, 4);
                var eye = new Vector3(4.5f, 3f, 4.5f);
                manager.Configure(world, registry);
                world.SetBlock(camp, BlockRegistry.Campfire);
                Assert.That(manager.TryGetLight(camp, out var first), Is.True);
                manager.enabled = false;
                Assert.That(first.enabled, Is.False, "Disable light immediately even when Destroy is deferred.");
                world.SetBlock(torch, BlockRegistry.Glowwick);
                Assert.That(manager.ActiveLightCount, Is.Zero);
                manager.FindHeatSources(eye, out var fire, out var wick, out _);
                Assert.That(fire.HasValue || wick.HasValue, Is.False);
                yield return null;
                Assert.That(first == null, Is.True);
                manager.enabled = true;
                manager.FindHeatSources(eye, out fire, out wick, out _);
                Assert.That(fire.HasValue && wick.HasValue, Is.True);
                Assert.That(GlowwickLightManager.CampfireSoundPosition(fire.Value).y, Is.GreaterThan(camp.Y + 6f / 16f), "Acoustic origin must clear the crossed logs.");
                Assert.That(manager.ActiveLightCount, Is.EqualTo(2));

                manager.Configure(new VoxelWorld(world.Bounds, world.ChunkSize, 4), registry);
                world.SetBlock(new BlockPosition(3, 2, 4), BlockRegistry.Glowwick);
                manager.FindHeatSources(eye, out fire, out wick, out _);
                Assert.That(fire.HasValue || wick.HasValue, Is.False);
                Assert.That(manager.ActiveEmitterCount, Is.Zero);
                yield return null;
                Assert.That(host.GetComponentsInChildren<Light>(true), Is.Empty);
            }
            finally
            {
                Object.Destroy(host);
            }
        }

        [UnityTest]
        public IEnumerator MobileSourceUsesTheShadowSlotAndSurvivesSwapsWithoutLeakingLights()
        {
            var host = new GameObject("Moving source");
            var eye = new GameObject("Light observer");
            var local = new GameObject("Local torch");
            var remote = new GameObject("Remote lantern");
            try
            {
                var registry = BlockRegistry.CreateDefault();
                var world = new VoxelWorld(new WorldBounds(32, 8, 32), 8, 7);
                for (int x = 0; x < 30; x++)
                    world.SetBlock(new BlockPosition(x, 1, 2), BlockRegistry.Emberflow);
                var manager = host.AddComponent<GlowwickLightManager>();
                eye.transform.position = new Vector3(3, 4, 3);
                manager.Configure(world, registry, eye.AddComponent<Camera>());
                local.transform.position = new Vector3(4.5f, 4.2f, 3.5f);
                remote.transform.position = new Vector3(3.3f, 4.1f, 3.5f);
                manager.Carry(remote.transform, BlockRegistry.LumenLamp, false);
                manager.Carry(local.transform, BlockRegistry.Glowwick, true);
                yield return null;
                Assert.That(manager.CarriedBlock, Is.EqualTo(BlockRegistry.Glowwick));
                var mobile = manager.CarriedLight;
                Assert.That(mobile.range, Is.EqualTo(9));
                Assert.That(mobile.shadows, Is.EqualTo(LightShadows.Hard));
                Assert.That(manager.ActiveLightCount, Is.EqualTo(GlowwickLightManager.MaxRuntimePointLights));
                Assert.That(host.GetComponentsInChildren<Light>().Count(l => l.shadows != LightShadows.None), Is.EqualTo(1));
                local.transform.position += Vector3.right;
                yield return null;
                Assert.That(mobile.transform.position, Is.EqualTo(HeldItemGeometry.LightSocket(local.transform, BlockRegistry.Glowwick)));
                var water = new BlockPosition(5, 4, 3);
                world.SetBlock(water, BlockRegistry.Freshwater);
                yield return null;
                Assert.That(manager.CarriedBlock, Is.EqualTo(BlockRegistry.LumenLamp));
                Assert.That(manager.CarriedLight, Is.SameAs(mobile));
                Assert.That(mobile.range, Is.EqualTo(14));
                Assert.That(manager.MovingWick, Is.Null);
                remote.SetActive(false);
                yield return null;
                Assert.That(manager.CarriedLight, Is.Null);
                world.SetBlock(water, BlockRegistry.Air);
                yield return null;
                Assert.That(manager.CarriedBlock, Is.EqualTo(BlockRegistry.Glowwick));
                manager.PutAway(local.transform);
                yield return new WaitForSeconds(.65f);
                Assert.That(manager.CarriedLight, Is.Null);
                Assert.That(manager.ActiveLightCount, Is.EqualTo(GlowwickLightManager.MaxRuntimePointLights));
                Assert.That(host.GetComponentsInChildren<Light>().Count(l => l.shadows == LightShadows.Hard), Is.EqualTo(1));
            }
            finally
            {
                Object.Destroy(local);
                Object.Destroy(remote);
                Object.Destroy(eye);
                Object.Destroy(host);
            }
        }

        [UnityTest]
        public IEnumerator MovingTheBoundViewerReassignsExactlyTheNearestLightsAndOneShadow()
        {
            var host = new GameObject("Subterranean lights");
            var eye = new GameObject("Local viewer");
            try
            {
                Camera viewer = eye.AddComponent<Camera>();
                var registry = BlockRegistry.CreateDefault();
                var world = new VoxelWorld(new WorldBounds(32, 8, 32), chunkSize: 8, seed: 7);
                var positions = new List<BlockPosition>();
                for (int z = 0; z < 32; z++)
                    for (int x = 0; x < 32; x++)
                    {
                        var cell = new BlockPosition(x, 1, z);
                        positions.Add(cell);
                        world.SetBlock(cell, BlockRegistry.Emberflow, trackChange: false);
                    }

                var manager = host.AddComponent<GlowwickLightManager>();
                eye.transform.position = new Vector3(1.153f, 3f, 1.723f);
                manager.Configure(world, registry, viewer);
                AssertNearest();
                var original = host.GetComponentsInChildren<Light>(true);
                eye.transform.position = new Vector3(30.249f, 3f, 30.677f);
                yield return null;
                AssertNearest();
                var moved = host.GetComponentsInChildren<Light>(true);
                int reused = original.Intersect(moved).Count();
                Assert.That(reused, Is.EqualTo(GlowwickLightManager.MaxRuntimePointLights),
                    "Crossing a crowded cave should retarget existing lights without destroying and rebuilding them.");
                Assert.That(moved.Length, Is.EqualTo(reused));
                var nearest = positions[0];
                Assert.That(manager.TryGetLight(nearest, out Light current), Is.True);
                var orange = current.color;
                float intensity = current.intensity;
                world.SetBlock(nearest, BlockRegistry.LumenLamp);
                Assert.That(manager.TryGetLight(nearest, out var lamp), Is.True);
                Assert.That(lamp, Is.SameAs(current));
                Assert.That(lamp.shadows, Is.EqualTo(LightShadows.Hard));
                Assert.That(lamp.color, Is.Not.EqualTo(orange));
                Assert.That(lamp.intensity, Is.GreaterThan(intensity));

                void AssertNearest()
                {
                    float Distance(BlockPosition cell) =>
                        (GlowwickLightManager.GetLightPosition(cell) - eye.transform.position).sqrMagnitude;
                    positions.Sort((a, b) => Distance(a).CompareTo(Distance(b)));
                    Assert.That(manager.ActiveEmitterCount, Is.EqualTo(positions.Count));
                    Assert.That(manager.ActiveLightCount, Is.EqualTo(GlowwickLightManager.MaxRuntimePointLights));
                    for (int i = 0; i < manager.ActiveLightCount; i++)
                    {
                        Assert.That(manager.TryGetLight(positions[i], out var light), Is.True, $"Nearest slot {i}");
                        Assert.That(light.shadows, Is.EqualTo(i == 0 ? LightShadows.Hard : LightShadows.None));
                    }
                }
            }
            finally
            {
                Object.Destroy(host);
                Object.Destroy(eye);
            }
        }

        [UnityTest]
        public IEnumerator HandLightFollowsItsOwnAnchorRestoresPropertyBlocksAndLeavesTheOldCave()
        {
            var host = new GameObject("Hand Light Test");
            try
            {
                host.AddComponent<WorldTimeClock>();
                var manager = host.AddComponent<CreativeWorldManager>();
                var registry = BlockRegistry.CreateDefault();
                var settings = new WorldGenerationSettings(
                    width: 16, height: 32, depth: 16, chunkSize: 16, seed: 7, groundHeight: 4);
                var cave = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                for (int x = 0; x < 16; x++)
                for (int z = 0; z < 16; z++)
                for (int y = 0; y < 20; y++)
                    cave.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);
                cave.SetBlock(new BlockPosition(8, 8, 8), BlockRegistry.Air, trackChange: false);
                manager.InitializeGeneratedWorld(registry, settings, cave, CreativeWorldGenerationPreset.FlatCreative);

                var rig = host.AddComponent<BlockiverseNetworkAvatarRig>();
                rig.ConfigureFirstPersonFallbackVisuals(true);
                rig.SetMetaAvatarAvailable(false);
                rig.enabled = false; // Keep both test poses fixed.
                rig.LeftHandAnchor.position = new Vector3(8.5f, 8.5f, 8.5f);
                rig.RightHandAnchor.position = new Vector3(8.5f, 25f, 8.5f);
                Renderer hand = rig.LeftHandAnchor.GetComponentInChildren<Renderer>(true);
                Assert.That(hand, Is.Not.Null);
                var baseline = new MaterialPropertyBlock();
                baseline.SetFloat("_HandLightTest", 0.375f);
                hand.SetPropertyBlock(baseline);

                var held = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Renderer>();
                held.transform.SetParent(host.transform);
                held.SetPropertyBlock(baseline);
                // Held blocks and tools carry their own exposure (A56-11).
                Vector4 Held()
                {
                    var block = new MaterialPropertyBlock();
                    held.GetPropertyBlock(block);
                    return block.GetVector("_MovingLight");
                }
                var driver = host.AddComponent<BlockiverseHandLightDriver>();
                driver.Configure(rig, manager);
                driver.BindHeld(true, held);
                yield return new WaitForSecondsRealtime(0.65f);
                Assert.That(driver.LeftHandLight, Is.GreaterThanOrEqualTo(BlockiverseHandLightDriver.MinimumHandLight)
                    .And.LessThan(0.5f));
                Assert.That(driver.RightHandLight, Is.GreaterThan(driver.LeftHandLight));
                Assert.That(Held().x, Is.EqualTo(1f - driver.LeftHandLight).Within(.01f).And.GreaterThan(.5f), "Dark in the cave.");
                var props = new MaterialPropertyBlock();
                hand.GetPropertyBlock(props);
                Assert.That(props.GetColor("_BaseColor").a, Is.GreaterThan(0f));
                Assert.That(props.GetFloat("_HandLightTest"), Is.EqualTo(0.375f));
                driver.enabled = false;
                Assert.That(Held(), Is.EqualTo(Vector4.zero));
                held.GetPropertyBlock(props);
                Assert.That(props.GetFloat("_HandLightTest"), Is.EqualTo(0.375f));
                hand.GetPropertyBlock(props);
                Assert.That(props.GetColor("_BaseColor").a, Is.Zero);
                Assert.That(props.GetFloat("_HandLightTest"), Is.EqualTo(0.375f));

                driver.enabled = true;
                yield return new WaitForSecondsRealtime(0.4f);
                Assert.That(driver.LeftHandLight, Is.LessThan(0.5f));
                var outside = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                manager.InitializeGeneratedWorld(registry, settings, outside, CreativeWorldGenerationPreset.FlatCreative);
                yield return new WaitForSecondsRealtime(0.65f);
                Assert.That(driver.LeftHandLight, Is.EqualTo(driver.RightHandLight).Within(0.01f));
                Assert.That(driver.LeftHandLight, Is.GreaterThan(0.5f));
                Assert.That(Held().x, Is.LessThan(.5f), "Bright outside.");
                Assert.That(Held().y, Is.Zero.Within(.001f));

                // Off-axis emitters were invisible to the six-ray hand probe.
                // Compare both grips, and remove the light without changing worlds.
                var room = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                var lamp = new BlockPosition(10, 9, 10);
                room.SetBlock(lamp, BlockRegistry.LumenLamp, trackChange: false);
                manager.InitializeGeneratedWorld(registry, settings, room, CreativeWorldGenerationPreset.FlatCreative);
                rig.RightHandAnchor.position = new Vector3(8.5f, 8.5f, 8.5f);
                yield return new WaitForSecondsRealtime(.55f);
                Assert.That(Mathf.Abs(Held().y), Is.GreaterThan(.001f), "Lit by the lamp.");
                driver.BindHeld(true, null);
                Assert.That(Held(), Is.EqualTo(Vector4.zero), "Unequip restores the pooled renderer.");
                foreach (var anchor in new[] { rig.LeftHandAnchor, rig.RightHandAnchor })
                {
                    anchor.GetComponentInChildren<Renderer>(true).GetPropertyBlock(props);
                    Assert.That(props.GetColor("_EmissionColor").b, Is.GreaterThan(.001f));
                }
                manager.InitializeGeneratedWorld(registry, settings, outside, CreativeWorldGenerationPreset.FlatCreative);
                yield return new WaitForSecondsRealtime(.65f);
                hand.GetPropertyBlock(props);
                Assert.That(props.GetColor("_EmissionColor").b, Is.LessThan(.001f));
            }
            finally
            {
                Object.Destroy(host);
            }
        }

        // A56-10: plants share the light of the ground they stand on and follow an edit without being rebuilt.
        [Test]
        public void GardenPlantsDarkenUnderCoverAndBrightenWhenItIsRemoved()
        {
            var host = new GameObject("Garden light");
            var type = typeof(BlockVisualAtlas).Assembly.GetType("Blockiverse.Gameplay.GardenPresentation", true);
            System.IDisposable garden = null;
            try
            {
                host.AddComponent<WorldTimeClock>();
                var manager = host.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(width: 16, height: 32, depth: 16, chunkSize: 16, seed: 7, groundHeight: 4);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                for (int x = 0; x < 16; x++)
                for (int z = 0; z < 16; z++)
                for (int y = 0; y < 12; y++)
                    if (y < 4 || x < 8 && (y == 11 || x is 0 or 7 || z is 0 or 15))
                        world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);
                manager.InitializeGeneratedWorld(BlockRegistry.CreateDefault(), settings, world, CreativeWorldGenerationPreset.FlatCreative);
                var beds = new List<Blockiverse.Npc.GardenView>
                {
                    new(new BlockPosition(4, 3, 8), Blockiverse.Survival.GardenKind.Copperroot, 3, 0, 0, 0),
                    new(new BlockPosition(12, 3, 8), Blockiverse.Survival.GardenKind.Copperroot, 3, 0, 0, 0)
                };
                garden = (System.IDisposable)System.Activator.CreateInstance(type, host.transform, (Material)null);
                Vector2 Show(int bed)
                {
                    type.GetMethod("Refresh").Invoke(garden, new object[] { 1u, beds, null, manager });
                    var mesh = host.GetComponentInChildren<MeshFilter>(true).sharedMesh;
                    var shade = new List<Vector2>();
                    mesh.GetUVs(1, shade);
                    var at = mesh.vertices;
                    int first = System.Array.FindIndex(at, p => Mathf.Abs(p.x - beds[bed].Floor.X - .5f) < 1.5f);
                    Assert.That(first, Is.GreaterThanOrEqualTo(0));
                    return shade[first];
                }
                foreach (int bed in new[] { 0, 1 })
                {
                    var ground = manager.PresentationLight(new BlockPosition(beds[bed].Floor.X, 4, 8));
                    Assert.That(Show(bed), Is.EqualTo(new Vector2(1f - ground.x, ground.y)));
                }
                float covered = Show(0).x;
                Assert.That(covered, Is.GreaterThan(Show(1).x + .3f), "Under a roof against open sky.");
                for (int x = 0; x < 8; x++)
                for (int z = 0; z < 16; z++)
                    world.SetBlock(new BlockPosition(x, 11, z), BlockRegistry.Air);
                Assert.That(Show(0).x, Is.LessThan(covered - .3f), "The roof is gone.");
            }
            finally
            {
                garden?.Dispose();
                Object.DestroyImmediate(host);
            }
        }

        [UnityTest]
        public IEnumerator BootSceneCreatesLightingCycleAndShadowCastingSun()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);
            yield return null;

            BlockiverseLightingCycleController controller = Object.FindAnyObjectByType<BlockiverseLightingCycleController>();

            Assert.That(controller, Is.Not.Null);
            Assert.That(controller.Clock, Is.Not.Null);
            Assert.That(controller.SunLight, Is.Not.Null);
            Assert.That(controller.SunLight.type, Is.EqualTo(LightType.Directional));
            Assert.That(controller.SunLight.shadows, Is.Not.EqualTo(LightShadows.None));
            Assert.That(controller.SunLight.shadowStrength, Is.GreaterThan(0.0f));
            Assert.That(RenderSettings.ambientLight.grayscale, Is.LessThan(0.35f));

            // Exactly one directional light drives both bodies — URP only ever promotes one
            // directional to the main light, so a separate moon object would silently become a
            // costly additional light (and would leak past the by-name teardown in EditMode tests).
            Light[] directionals = Object.FindObjectsByType<Light>()
                .Where(light => light.type == LightType.Directional)
                .ToArray();
            Assert.That(directionals, Has.Length.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator BootSceneRendersMoonlitNightInsteadOfDarkness()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);
            yield return null;

            BlockiverseLightingCycleController controller = Object.FindAnyObjectByType<BlockiverseLightingCycleController>();
            Assert.That(controller, Is.Not.Null);

            controller.Clock.SetNormalizedTime(0.75f);
            controller.ApplyCurrentLighting();
            yield return null;

            Assert.That(controller.IsMoonPrimary, Is.True);
            Assert.That(controller.SunLight.intensity, Is.GreaterThan(0.0f),
                "Night must be lit by the moon, not left pitch black.");

            // Lighting the ground requires the light to come from above the horizon.
            Vector3 towardLight = -(controller.SunLight.transform.rotation * Vector3.forward);
            Assert.That(towardLight.y, Is.GreaterThan(0.9f));

            Assert.That(RenderSettings.ambientLight.grayscale, Is.GreaterThan(0.02f),
                "Night ambient must stay above the near-black floor that made the world unnavigable.");
        }

        [UnityTest]
        public IEnumerator SkyFlashRaisesAmbientAndReturnsToBaseline()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);
            yield return null;

            BlockiverseLightingCycleController controller = Object.FindAnyObjectByType<BlockiverseLightingCycleController>();
            Assert.That(controller, Is.Not.Null);

            controller.Clock.SetNormalizedTime(0.75f);
            controller.ApplyCurrentLighting();
            yield return null;

            float baseline = RenderSettings.ambientLight.grayscale;

            controller.PulseSkyFlash(1.0f);
            yield return null;

            Assert.That(RenderSettings.ambientLight.grayscale, Is.GreaterThan(baseline),
                "A full-strength flash has to visibly lift ambient.");
            Assert.That(controller.ActiveSkyFlashIntensity, Is.GreaterThan(0.0f));

            // Longer than FlashDurationSeconds at any plausible frame rate.
            float deadline = Time.time + 1.0f;
            while (Time.time < deadline)
                yield return null;

            Assert.That(controller.ActiveSkyFlashIntensity, Is.EqualTo(0.0f),
                "Any residual would bleed into ambient permanently -- the term is re-added every frame.");
            Assert.That(RenderSettings.ambientLight.grayscale, Is.EqualTo(baseline).Within(1e-4f));
        }

        [UnityTest]
        public IEnumerator SkyFlashNeverFlipsTheShadowPassAtNight()
        {
            // The most valuable assertion in this file. At night the sun sits below
            // MinimumShadowCastingIntensity; if the flash modulated the SUN rather than ambient it
            // would toggle the whole shadow pass on and off for two frames -- a full shadow-caster
            // sweep over every loaded chunk, with every shadow in the scene snapping in and out.
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);
            yield return null;

            BlockiverseLightingCycleController controller = Object.FindAnyObjectByType<BlockiverseLightingCycleController>();
            Assert.That(controller, Is.Not.Null);

            controller.Clock.SetNormalizedTime(0.75f);
            controller.ApplyCurrentLighting();
            yield return null;

            LightShadows shadowsBefore = controller.SunLight.shadows;
            float intensityBefore = controller.SunLight.intensity;

            controller.PulseSkyFlash(1.0f);

            float deadline = Time.time + 0.6f;
            while (Time.time < deadline)
            {
                Assert.That(controller.SunLight.shadows, Is.EqualTo(shadowsBefore),
                    "The flash must not touch the sun's shadow mode at any point in its life.");
                Assert.That(controller.SunLight.intensity, Is.EqualTo(intensityBefore).Within(1e-4f),
                    "The flash must modulate ambient only.");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator SkyFlashRefusesToStrobeOnCloselySpacedStrikes()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);
            yield return null;

            BlockiverseLightingCycleController controller = Object.FindAnyObjectByType<BlockiverseLightingCycleController>();
            Assert.That(controller, Is.Not.Null);

            controller.PulseSkyFlash(1.0f);

            // Let the flash get well past its peak but stay inside the retrigger window, so a
            // second pulse would visibly spike the intensity back up if it were allowed through.
            float settleDeadline =
                Time.time + BlockiverseLightingCycleController.MinimumFlashRetriggerSeconds * 0.6f;
            while (Time.time < settleDeadline)
                yield return null;

            float decayed = controller.ActiveSkyFlashIntensity;

            controller.PulseSkyFlash(1.0f);
            yield return null;

            Assert.That(controller.ActiveSkyFlashIntensity, Is.LessThanOrEqualTo(decayed),
                "A second strike inside the retrigger window restarted the flash -- two close " +
                "strikes would compound into a strobe.");
        }

        [UnityTest]
        public IEnumerator VoxelChunksCastAndReceiveShadows()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle(BootSceneName);
            yield return null;

            MeshRenderer chunkRenderer = Object.FindObjectsByType<MeshRenderer>()
                .FirstOrDefault(renderer => renderer.gameObject.name.StartsWith("Chunk "));

            Assert.That(chunkRenderer, Is.Not.Null, "The Boot scene should generate at least one chunk.");
            Assert.That(chunkRenderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
            Assert.That(chunkRenderer.receiveShadows, Is.True);
        }

        [UnityTest]
        public IEnumerator GlowwickLightManagerCreatesRealtimePointLightsForPlacedEmitters()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 8, seed: 1);
            var host = new GameObject("Glowwick Light Manager");

            try
            {
                GlowwickLightManager manager = host.AddComponent<GlowwickLightManager>();
                manager.Configure(world, registry);

                var torchPosition = new BlockPosition(3, 2, 3);
                world.SetBlock(torchPosition, BlockRegistry.Glowwick);
                yield return null;

                Assert.That(manager.ActiveLightCount, Is.EqualTo(1));
                Assert.That(manager.ActiveEmitterCount, Is.EqualTo(1));
                Assert.That(manager.IsTrackingEmitter(torchPosition), Is.True);
                Assert.That(manager.TryGetLight(torchPosition, out Light light), Is.True);
                Assert.That(light, Is.Not.Null);
                Assert.That(light.type, Is.EqualTo(LightType.Point));
                Assert.That(host.GetComponentsInChildren<Light>(includeInactive: true), Has.Length.EqualTo(1));

                world.SetBlock(torchPosition, BlockRegistry.Air);
                yield return null;

                Assert.That(manager.ActiveLightCount, Is.Zero);
                Assert.That(manager.ActiveEmitterCount, Is.Zero);
            }
            finally
            {
                Object.Destroy(host);
            }
        }
    }
}
