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

        [UnityTest]
        public IEnumerator TrackedLitMatchesUnityAsTheLastLampLeavesUnderwater()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;

            const int size = 48;
            var host = new GameObject("Last lamp fixture");
            host.transform.position = Vector3.up * 3000;
            var camera = host.AddComponent<Camera>();
            camera.enabled = false;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.farClipPlane = 8;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.allowHDR = false;
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.SetParent(host.transform, false);
            cube.transform.localPosition = Vector3.forward * 3;
            var face = cube.GetComponent<Renderer>();
            var lamp = new GameObject("Point").AddComponent<Light>();
            lamp.transform.SetParent(host.transform, false);
            lamp.transform.localPosition = Vector3.forward;
            lamp.type = LightType.Point;
            lamp.range = 5;
            lamp.intensity = 4;
            var unity = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var emitting = new Material(unity);
            var tracked = new Material(Shader.Find("Blockiverse/Tracked Lit"));
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var frame = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            camera.targetTexture = target;
            yield return null;
            var fog = (RenderSettings.fog, RenderSettings.fogMode, RenderSettings.fogColor,
                RenderSettings.fogDensity, RenderSettings.fogStartDistance, RenderSettings.fogEndDistance);
            try
            {
                foreach (var material in new[] { unity, emitting, tracked })
                {
                    material.SetColor("_BaseColor", new Color(.42f, .33f, .2f));
                    material.SetFloat("_Smoothness", 0);
                    material.SetColor("_EmissionColor", Color.black);
                }
                // Keep both stock reference programs fixed before submitting a
                // draw. Only the tracked material changes mode between renders.
                var materialLight = new Color(.08f, .01f, 0);
                emitting.SetColor("_EmissionColor", materialLight);
                emitting.EnableKeyword("_EMISSION");
                RenderSettings.fog = true;
                RenderSettings.fogColor = new Color(.08f, .3f, .6f);
                RenderSettings.fogDensity = .36f;
                RenderSettings.fogStartDistance = 0;
                RenderSettings.fogEndDistance = 30;
                // Draw the reference outside the SRP batcher. Reusing a single
                // renderer across stock Lit's keyword variants can give its
                // first emissive draw stale constants (saturated red). Bind
                // the default white map explicitly, leaving material emission
                // intact and the tracked draw on its normal runtime path.
                var reference = new MaterialPropertyBlock();
                reference.SetTexture("_EmissionMap", Texture2D.whiteTexture);
                MaterialPropertyBlock palm = null;
                Color Sample(Material material)
                {
                    face.sharedMaterial = material;
                    face.SetPropertyBlock(material == tracked ? palm : reference);
                    camera.Render();
                    RenderTexture.active = target;
                    frame.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    frame.Apply();
                    return frame.GetPixel(size / 2, size / 2);
                }

                Color plain = default;
                foreach (var source in new[] { "body", "material", "palm" })
                {
                    if (source == "material")
                    {
                        tracked.SetColor("_EmissionColor", materialLight);
                        tracked.EnableKeyword("_EMISSION");
                    }
                    else if (source == "palm")
                    {
                        // A tracked palm receives local radiance through a property block.
                        var localLight = new Color(.4f, .17f, 0);
                        palm = new MaterialPropertyBlock();
                        palm.SetColor("_EmissionColor", localLight);
                        reference.SetColor("_EmissionColor", localLight);
                    }
                    Color above = default;
                    foreach (var mode in new[] { FogMode.Linear, FogMode.ExponentialSquared })
                    {
                        RenderSettings.fogMode = mode;
                        Color lit = default;
                        foreach (bool visible in new[] { true, false })
                        {
                            lamp.enabled = visible;
                            var expected = Sample(source == "body" ? unity : emitting);
                            var actual = Sample(tracked);
                            var state = $"{mode} point={visible} source={source}";
                            TestContext.WriteLine($"{state} Unity {expected:F3} tracked {actual:F3}");
                            for (int channel = 0; channel < 3; channel++)
                                Assert.That(actual[channel], Is.EqualTo(expected[channel]).Within(3f / 255), state);
                            if (visible) lit = actual;
                            else Assert.That(lit.r, Is.GreaterThan(actual.r + .015f), state);
                        }
                        if (mode == FogMode.Linear)
                        {
                            above = lit;
                            if (source == "body") plain = lit;
                            else Assert.That(lit.r, Is.GreaterThan(plain.r + .04f), $"Local light contributes via {source}.");
                            if (source == "material")
                            {
                                // Check the known radiance independently as well:
                                // the cube's near face is 2.5 m from the camera.
                                var transmission = 1f - 2.5f / RenderSettings.fogEndDistance;
                                for (int channel = 0; channel < 3; channel++)
                                    Assert.That(lit[channel] - plain[channel],
                                        Is.EqualTo(materialLight[channel] * transmission).Within(3f / 255),
                                        "Material emission through linear fog");
                            }
                        }
                        else Assert.That(Mathf.Abs(above.b - lit.b), Is.GreaterThan(.01f), "The fog changed.");
                    }
                }
            }
            finally
            {
                (RenderSettings.fog, RenderSettings.fogMode, RenderSettings.fogColor,
                    RenderSettings.fogDensity, RenderSettings.fogStartDistance, RenderSettings.fogEndDistance) = fog;
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(frame);
                Object.Destroy(tracked);
                Object.Destroy(unity);
                Object.Destroy(emitting);
                Object.Destroy(host);
            }
        }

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
            var csv = new System.Text.StringBuilder("eye,offset,phase,angularWidth,angularHeight,litRatio,outerWidth,outerHeight,litFraction\n");
            var strip = save ? new Texture2D(128 * 8, 128, TextureFormat.RGBA32, false, true) : null;
            var previousHalo = Shader.GetGlobalVector("_BlockiverseMoonHalo");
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
                // Isolate the surface from the cloud halo. The production replay
                // below checks the two layers together with the actual controller.
                Shader.SetGlobalVector("_BlockiverseMoonHalo", Vector4.zero);
                float size = sky.GetFloat("_SunSize");
                float falloff = sky.GetFloat("_SunGlow");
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
                    // Sample towards the centre of the frustum even when the disc
                    // is off-axis. Five degrees sits just beyond the four-degree limb.
                    Color HaloAt(float degrees)
                    {
                        var direction = pole - axis * (eye * Mathf.Tan(degrees * Mathf.Deg2Rad));
                        var point = camera.WorldToScreenPoint(camera.transform.position + direction);
                        return frame.GetPixel((int)point.x, (int)point.y);
                    }
                    void CheckClearHalo(bool lunar)
                    {
                        string view = $"{(lunar ? "Moon" : "Sun")} eye {eye} offset {offset}";
                        var near = HaloAt(5);
                        Assert.That(near.maxColorComponent, Is.InRange(.02f, .10f), view);
                        Assert.That(lunar ? near.b - near.r : near.r - near.b, Is.GreaterThan(.006f), view);
                        Assert.That(HaloAt(10).maxColorComponent, Is.LessThan(.01f), view);
                    }
                    sky.SetVector("_SunDirection", new Vector4(pole.x, pole.y, pole.z, 0f));
                    camera.Render();
                    RenderTexture.active = target;
                    frame.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    frame.Apply();
                    CheckClearHalo(false);
                    sky.SetVector("_SunDirection", new Vector4(pole.x, pole.y, pole.z, 1f));
                    for (int phase = 0; phase < EnvironmentLightComputer.MoonPhaseCount; phase++)
                    {
                        var light = SkyGradientSolver.MoonLightVector(phase, axis);
                        sky.SetVector("_LunarLight", light);
                        camera.Render();
                        RenderTexture.active = target;
                        frame.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                        frame.Apply();
                        var pixels = frame.GetPixels32();
                        float left = 90, right = -90, low = 90, high = -90;
                        float limbLeft = 90, limbRight = -90, limbLow = 90, limbHigh = -90;
                        float lit = 0, total = 0;
                        for (int i = 0; i < pixels.Length; i++)
                        {
                            if (pixels[i].g < 12) continue;
                            Vector3 ray = inverse.MultiplyPoint(new Vector3(
                                2f * (i % width + .5f) / width - 1, 2f * (i / width + .5f) / height - 1, 0));
                            ray.z = -ray.z;
                            ray.Normalize();
                            float depth = Vector3.Dot(ray, pole);
                            // Subtract just the analytic atmospheric component.
                            // Half the 12% earthshine picks up even the dark rim.
                            float glow = .17f * .5f * (1f + light.w) * Mathf.Pow(Mathf.Clamp01(depth), falloff * 7);
                            float disc = pixels[i].g / (255f * .85f) - glow;
                            if (disc < .06f) continue;
                            float x = Mathf.Atan2(Vector3.Dot(ray, axis), depth) * Mathf.Rad2Deg;
                            float y = Mathf.Atan2(Vector3.Dot(ray, up), depth) * Mathf.Rad2Deg;
                            limbLeft = Mathf.Min(limbLeft, x);
                            limbRight = Mathf.Max(limbRight, x);
                            limbLow = Mathf.Min(limbLow, y);
                            limbHigh = Mathf.Max(limbHigh, y);
                            // Equal pixel area subtends less solid angle off axis.
                            float weight = ray.z * ray.z * ray.z;
                            total += weight;
                            if (disc < .8f) continue;
                            lit += weight;
                            left = Mathf.Min(left, x);
                            right = Mathf.Max(right, x);
                            low = Mathf.Min(low, y);
                            high = Mathf.Max(high, y);
                        }
                        float horizontal = Mathf.Max(0, right - left);
                        float vertical = Mathf.Max(0, high - low);
                        float outerWidth = limbRight - limbLeft;
                        float outerHeight = limbHigh - limbLow;
                        float litRatio = vertical > 0 ? horizontal / vertical : 0f;
                        string side = eye < 0 ? "Left" : "Right";
                        csv.AppendLine(System.FormattableString.Invariant(
                            $"{side},{offset},{phase},{horizontal:F4},{vertical:F4},{litRatio:F4},{outerWidth:F4},{outerHeight:F4},{lit / total:F4}"));
                        if (save)
                        {
                            System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,
                                $"Moon-{side}-{offset}-{phase}.png"), frame.EncodeToPNG());
                            if (eye < 0 && offset == 0)
                            {
                                var centre = camera.WorldToScreenPoint(camera.transform.position + pole);
                                strip.SetPixels(phase * 128, 0, 128, 128,
                                    frame.GetPixels((int)centre.x - 64, (int)centre.y - 64, 128, 128));
                            }
                        }
                        float pixel = 2f * Mathf.Rad2Deg / (height * projection.m11);
                        // Preserve the original apparent diameter target and
                        // two-pixel limit across all phases and eye offsets.
                        float diameter = 2f * Mathf.Asin(.984f * Mathf.Sqrt(1f - size * size)) * Mathf.Rad2Deg;
                        string view = $"{side} offset {offset} phase {phase}";
                        Assert.That(outerWidth, Is.EqualTo(diameter).Within(2 * pixel), view);
                        Assert.That(outerHeight, Is.EqualTo(diameter).Within(2 * pixel), view);
                        Assert.That(outerWidth, Is.EqualTo(outerHeight).Within(2 * pixel), view);
                        float fraction = .5f * (1f - Mathf.Cos(phase * Mathf.PI / 4f));
                        Assert.That(lit / total, Is.EqualTo(fraction).Within(.045f), view);
                        if (phase == 0)
                        {
                            Assert.That(lit, Is.Zero, "A new moon can show earthshine but no dayside.");
                            continue;
                        }
                        Assert.That(vertical, Is.InRange(4f, 9f), "Missing or clipped moon");
                        if (phase == 4)
                        {
                            Assert.That(horizontal, Is.EqualTo(vertical).Within(2 * pixel));
                            CheckClearHalo(true);
                        }
                        else
                        {
                            // Both gibbous phases illuminate (1 + cos(45°)) / 2
                            // of the equator. Their dark sides face opposite ways.
                            if (phase == 3 || phase == 5)
                                Assert.That(horizontal / vertical, Is.EqualTo(.85355f).Within(.045f));
                            Assert.That((right + left) * (4 - phase), Is.GreaterThan(pixel), view);
                        }
                    }
                }
                if (save)
                {
                    strip.Apply();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory, "MoonPhases.png"), strip.EncodeToPNG());
                }
            }
            finally
            {
                Shader.SetGlobalVector("_BlockiverseMoonHalo", previousHalo);
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(frame);
                if (strip != null) Object.Destroy(strip);
                Object.Destroy(host);
                Object.Destroy(sky);
                if (save) System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "Moon.csv"), csv.ToString());
            }
        }

        [UnityTest]
        public IEnumerator NightSkyKeepsTheMoonAndCloudGlowInTheSameDirectionAt0126()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;

            // Use the normal weather, clock, lighting, sky shader and seeded
            // geometry deck. No world save, title scene or running XR rig needed.
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            const int seed = 6401, size = 352;
            var root = new GameObject("Lunar replay");
            root.SetActive(false);
            var skyAsset = new Material(Shader.Find("Blockiverse/Sky"));
            var deckMaterial = new Material(Shader.Find("Blockiverse/Voxel Lit"));
            deckMaterial.EnableKeyword(BlockVisualAtlas.SkyShaderKeyword);
#if UNITY_EDITOR
            var compiling = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            Mesh obstruction = null;
            Material boards = null, leaves = null;
#endif
            var previous = RenderTexture.active;
            var oldSky = RenderSettings.skybox;
            var target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB);
            var frame = new Texture2D(size, size, TextureFormat.RGBA32, false);
            bool save = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WATER_PREVIEWS") == "1";
            string directory = System.IO.Path.Combine("TestResults", "Unity", "Sky");
            var csv = new System.Text.StringBuilder(
                "minutes,phase,weather,layer,altitude,azimuth,coverage,veil,quads,stars,halo,greenAtMoon,greenAt15Degrees\n");
            GameObject Child(string name)
            {
                var child = new GameObject(name);
                child.transform.SetParent(root.transform, false);
                return child;
            }
            try
            {
                if (save) System.IO.Directory.CreateDirectory(directory);
                var sun = Child("Moon light");
                var key = sun.AddComponent<Light>();
                var clock = sun.AddComponent<WorldTimeClock>();
                clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, .75f, 0);
                var controller = sun.AddComponent<BlockiverseLightingCycleController>();
                controller.ConfigureSky(skyAsset);
                var world = root.AddComponent<CreativeWorldManager>();
                world.InitializeDefaultWorldOnAwake = false;
                var camera = Child("Sky view").AddComponent<Camera>();
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.allowHDR = false;
                camera.fieldOfView = 52f;
                camera.aspect = 1f;
                camera.farClipPlane = 640f;
                camera.targetTexture = target;
                var deck = Child("Cloud geometry").AddComponent<BlockiverseCloudDeck>();
                deck.Configure(camera.transform, deckMaterial, new Rect(0, 0, 1, 1), seed);
                root.SetActive(true);
                world.InitializeGeneratedWorld(CreativeWorldManager.CreateDefaultGeneratedWorld(seed));
                Assert.That(world.WorldTimeClock, Is.SameAs(clock));
                controller.ConfigureCloudDeck(deck);
                controller.Configure(clock, key, world);
                var spawn = world.SpawnPosition;
                camera.transform.position = new Vector3(spawn.X + .5f, spawn.Y + 1.7f, spawn.Z + .5f);
                var sky = RenderSettings.skybox;
                Assert.That(sky, Is.Not.SameAs(skyAsset));
                Assert.That(sky.shader, Is.SameAs(skyAsset.shader));

                void SetNight(int minute, int phase, WeatherState weather)
                {
                    clock.RestoreElapsedTicks(phase * (long)SimulationTime.TicksPerDay);
                    clock.SetNormalizedTime(.75f + minute / 1440f);
                    world.SetWeather(weather);
                    controller.ApplyCurrentLighting();
                    deck.TickForTests();
                    Assert.That(WorldTimeClock.ClockMinutes(clock.NormalizedTime), Is.EqualTo(minute));
                    Assert.That(controller.MoonPhaseIndex, Is.EqualTo(phase));
                    Assert.That(controller.IsMoonPrimary, Is.True);
                    Assert.That(sky.GetVector("_SunDirection").w, Is.EqualTo(1f));
                    Assert.That(world.GetWeatherSyncState().State, Is.EqualTo(weather));
                    Vector3 direction = -key.transform.forward;
                    camera.transform.rotation = Quaternion.LookRotation(direction,
                        Vector3.Cross(direction, key.transform.right));
                    Vector3 haloDirection = Shader.GetGlobalVector("_BlockiverseMoonHalo");
                    Assert.That(Vector3.Dot(haloDirection, direction), Is.GreaterThan(.9999f));
                    if (minute == 86)
                        Assert.That(Mathf.Asin(direction.y) * Mathf.Rad2Deg, Is.EqualTo(68.5f).Within(.02f));
                }

                float Capture(string layer, bool showDeck)
                {
                    deck.GetComponent<MeshRenderer>().enabled = showDeck;
                    camera.Render();
                    RenderTexture.active = target;
                    frame.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    frame.Apply();
                    Vector3 pole = -key.transform.forward;
                    float GreenAt(Vector3 direction)
                    {
                        Vector3 xy = camera.WorldToScreenPoint(camera.transform.position + direction);
                        return frame.GetPixels((int)xy.x - 2, (int)xy.y - 2, 5, 5).Average(c => c.g);
                    }
                    float green = GreenAt(pole);
                    float nearby = GreenAt(Quaternion.AngleAxis(15, camera.transform.up) * pole);
                    int minute = WorldTimeClock.ClockMinutes(clock.NormalizedTime);
                    Assert.That(world.TryEvaluateEnvironment(WorldConstants.SeaLevel, out var environment));
                    // At the zenith a normalized vector can round just above 1.
                    // Azimuth is undefined there, so report a stable zero by convention.
                    float horizontal = new Vector2(pole.x, pole.z).magnitude;
                    float altitude = Mathf.Atan2(pole.y, horizontal) * Mathf.Rad2Deg;
                    float azimuth = horizontal < .00001f ? 0f : Mathf.Atan2(pole.x, pole.z) * Mathf.Rad2Deg;
                    if (minute == 0) Assert.That(altitude, Is.EqualTo(90f).Within(.001f));
                    csv.AppendLine(System.FormattableString.Invariant(
                        $"{minute},{controller.MoonPhaseIndex},{environment.Weather},{layer},{altitude:F3},{azimuth:F3},{environment.CloudCoverage:F3},{sky.GetFloat("_CloudCoverage"):F3},{(showDeck ? deck.BuiltQuadCount : 0)},{sky.GetFloat("_StarVisibility"):F3},{Shader.GetGlobalVector("_BlockiverseMoonHalo").w:F3},{green:F4},{nearby:F4}"));
                    if (save)
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,
                            $"Sky-{minute:D3}-{controller.MoonPhaseIndex}-{environment.Weather}-{layer}.png"), frame.EncodeToPNG());
                    return green;
                }

                // The original report has no phase or weather receipt. Keep the
                // same world and travel through a controlled set of alternatives.
                foreach (int minute in new[] { 0, 86, 330 })
                {
                    float stars = 1f;
                    foreach (var weather in new[] { WeatherState.Clear, WeatherState.PartlyCloudy,
                                 WeatherState.Overcast, WeatherState.HeavyRain })
                    {
                        SetNight(minute, 4, weather);
                        float visible = sky.GetFloat("_StarVisibility");
                        Assert.That(visible, Is.LessThanOrEqualTo(stars), "Additional cover exposed more stars.");
                        stars = visible;
                        float veil = Capture("veil", false);
                        float combined = Capture("combined", true);
                        if (minute == 86)
                        {
                            Assert.That(veil, Is.GreaterThan(.1f), $"Veil extinguished the halo at {weather}");
                            Assert.That(combined, Is.GreaterThan(.1f), $"Cloud deck extinguished the halo at {weather}");
                            if (weather == WeatherState.Clear)
                                Assert.That(visible, Is.GreaterThan(.95f));
                        }
                    }
                }

                float newMoon = 0, fullMoon = 0;
                for (int phase = 0; phase < EnvironmentLightComputer.MoonPhaseCount; ++phase)
                {
                    SetNight(86, phase, WeatherState.Clear);
                    float centre = Capture("clear", false);
                    if (phase == 0) newMoon = centre;
                    if (phase == 4) fullMoon = centre;
                }
                Assert.That(fullMoon, Is.GreaterThan(newMoon + .35f), "A new moon should not read as a full disc.");

                // Pair the 01:26 full moon with the sun twelve game hours later.
                // Keep the same seed, sky controller, frustum and physical cloud
                // deck. The half-minute offset keeps clock rounding inside 13:26.
                if (save)
                {
                    foreach (var weather in new[] { WeatherState.Clear, WeatherState.Overcast })
                    {
                        clock.RestoreElapsedTicks(4L * SimulationTime.TicksPerDay);
                        clock.SetNormalizedTime(.25f + 86.5f / 1440f);
                        world.SetWeather(weather);
                        controller.ApplyCurrentLighting();
                        deck.TickForTests();
                        Assert.That(WorldTimeClock.ClockMinutes(clock.NormalizedTime), Is.EqualTo(806));
                        Assert.That(world.GetWeatherSyncState().State, Is.EqualTo(weather));
                        Assert.That(controller.IsMoonPrimary, Is.False);
                        Assert.That(sky.GetVector("_SunDirection").w, Is.Zero);
                        Vector3 direction = -key.transform.forward;
                        camera.transform.rotation = Quaternion.LookRotation(direction,
                            Vector3.Cross(direction, key.transform.right));
                        Capture("veil", false);
                        Capture("combined", true);
                    }
                }

                SetNight(86, 4, WeatherState.Overcast);
                // Close every gap in the physical deck to guarantee occlusion
                // even if the seeded drift would leave a hole in this direction.
                var cloud = sky.GetColor("_CloudColor");
                deck.SetSky(1f, cloud, cloud, sky.GetColor("_HorizonColor"));
                deck.TickForTests();
                Assert.That(deck.BuiltQuadCount, Is.GreaterThan(0));
                float throughCloud = Capture("opaque-deck", true);
                Vector4 halo = Shader.GetGlobalVector("_BlockiverseMoonHalo");
                Shader.SetGlobalVector("_BlockiverseMoonHalo", Vector4.zero);
                float withoutHalo = Capture("opaque-control", true);
                Shader.SetGlobalVector("_BlockiverseMoonHalo", halo);
                Assert.That(throughCloud, Is.GreaterThan(withoutHalo + .08f), "A solid deck lost the diffuse glow.");
                Assert.That(throughCloud, Is.LessThan(fullMoon - .10f), "The opaque deck must hide the direct disc.");
                var centred = camera.transform.rotation;
                for (int angle = -8; angle <= 8; angle += 4)
                {
                    camera.transform.rotation = centred * Quaternion.Euler(0, angle, 0);
                    Assert.That(Capture($"pan{angle}", true), Is.EqualTo(throughCloud).Within(.04f),
                        "The halo jumped as the view moved.");
                }
#if UNITY_EDITOR
                // Render an actual plank roof alongside a cutout canopy. Changing
                // the halo behind an opaque board must not change the board.
                camera.transform.rotation = centred;
                var fixture = new VoxelWorld(new WorldBounds(8, 8, 8), 8, seed);
                for (int x = 1; x <= 6; ++x)
                for (int z = 2; z <= 5; ++z)
                    fixture.SetBlock(new BlockPosition(x, 0, z),
                        x <= 2 ? BlockRegistry.Leafmoss : BlockRegistry.WorkPlank, false);
                var data = ChunkMeshBuilder.Build(fixture, BlockRegistry.Default, default);
                obstruction = new Mesh { subMeshCount = 2 };
                obstruction.SetVertices(data.Vertices);
                obstruction.SetTriangles(data.Triangles, 0);
                obstruction.SetTriangles(data.CutoutTriangles, 1);
                obstruction.SetUVs(0, data.Uvs);
                obstruction.SetColors(data.Colors);
                obstruction.RecalculateNormals();
                var canopy = Child("Roof beside leaves");
                canopy.transform.position = camera.transform.position + camera.transform.forward * 6f -
                    new Vector3(4f, 0f, 4f);
                canopy.AddComponent<MeshFilter>().sharedMesh = obstruction;
                string pack = Blockiverse.Core.BlockTextureSetIds.Default;
                var atlas = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AtlasPathForTextureSet(pack));
                boards = new Material(deckMaterial.shader);
                boards.SetTexture("_BaseMap", atlas);
                leaves = BlockVisualAtlas.CreateCutoutMaterial(boards, atlas, pack);
                canopy.AddComponent<MeshRenderer>().sharedMaterials = new[] { boards, leaves };
                float underRoof = Capture("roof", true);
                Shader.SetGlobalVector("_BlockiverseMoonHalo", Vector4.zero);
                Assert.That(Capture("roof-control", true), Is.EqualTo(underRoof).Within(.01f));
#endif
            }
            finally
            {
#if UNITY_EDITOR
                UnityEditor.ShaderUtil.allowAsyncCompilation = compiling;
                if (obstruction != null) Object.Destroy(obstruction);
                if (boards != null) Object.Destroy(boards);
                if (leaves != null) Object.Destroy(leaves);
#endif
                RenderTexture.active = previous;
                RenderSettings.skybox = oldSky;
                root.SetActive(false);
                Object.Destroy(root);
                Object.Destroy(skyAsset);
                Object.Destroy(deckMaterial);
                Object.Destroy(frame);
                RenderTexture.ReleaseTemporary(target);
                if (save) System.IO.File.WriteAllText(System.IO.Path.Combine(directory, "NightSky.csv"), csv.ToString());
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
        public IEnumerator ActiveHandWinsWithoutChangingTheWickPositionAcrossPacks()
        {
            var root = new GameObject("Hand switch");
            try
            {
                var world = new VoxelWorld(new WorldBounds(16, 12, 16), 8, 5);
                var manager = root.AddComponent<GlowwickLightManager>();
                var eye = new GameObject("Eye").AddComponent<Camera>();
                eye.transform.SetParent(root.transform);
                eye.transform.position = new Vector3(3, 4, 3);
                manager.Configure(world, BlockRegistry.Default, eye);

                Transform torch = new GameObject("Glowwick").transform;
                Transform lamp = new GameObject("Everlight").transform;
                torch.SetParent(root.transform);
                lamp.SetParent(root.transform);
                lamp.localScale = Vector3.one * HeldItemGeometry.GripScale(BlockRegistry.EverlightLantern);
                lamp.position = eye.transform.position - Vector3.up * HeldItemGeometry.LanternHandleHeight;
                Vector3 grip = new(4.5f, 4.37f, 3.5f);
                var aim = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                manager.Carry(lamp, BlockRegistry.EverlightLantern, true, false);
                manager.Carry(torch, BlockRegistry.Glowwick, true, true);
                foreach (bool grove in new[] { false, true })
                {
                    var pose = HeldItemGeometry.GripFor("glowwick", false, default, false, grove: grove);
                    torch.localScale = Vector3.one * pose.Scale;
                    torch.SetPositionAndRotation(grip + aim * pose.Local.position, aim * pose.Local.rotation);
                    yield return null;
                    Assert.That(manager.CarriedBlock, Is.EqualTo(BlockRegistry.Glowwick));
                    var mobile = manager.CarriedLight;
                    Assert.That(Vector3.Distance(mobile.transform.position,
                        grip + (aim * Vector3.forward) * LightSources.GripOffset(BlockRegistry.Glowwick)), Is.LessThan(.0001f));
                    manager.Carry(lamp, BlockRegistry.EverlightLantern, true, true);
                    manager.Carry(torch, BlockRegistry.Glowwick, true, false);
                    yield return null;
                    Assert.That(manager.CarriedBlock, Is.EqualTo(BlockRegistry.EverlightLantern));
                    Assert.That(manager.CarriedLight, Is.SameAs(mobile));
                    Assert.That(mobile.range, Is.EqualTo(24f));
                    Assert.That(mobile.transform.position.y, Is.EqualTo(3.8f).Within(.0001f));
                    Assert.That(manager.ActiveLightCount, Is.EqualTo(1));
                    manager.Carry(lamp, BlockRegistry.EverlightLantern, true, false);
                    manager.Carry(torch, BlockRegistry.Glowwick, true, true);
                    world.SetBlock(new BlockPosition(4, 3, 3), BlockRegistry.Freshwater);
                    yield return null;
                    Assert.That(manager.CarriedBlock, Is.EqualTo(BlockRegistry.EverlightLantern),
                        "Dipped primary torch should give the slot to the other hand.");
                    world.SetBlock(new BlockPosition(4, 3, 3), BlockRegistry.Air);
                    yield return null;
                    Assert.That(manager.CarriedBlock, Is.EqualTo(BlockRegistry.Glowwick));
                    Assert.That(manager.CarriedLight, Is.SameAs(mobile));
                }
            }
            finally { Object.Destroy(root); }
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
                manager.Carry(remote.transform, BlockRegistry.Lantern, false);
                manager.Carry(local.transform, BlockRegistry.Glowwick, true);
                yield return null;
                Assert.That(manager.CarriedBlock, Is.EqualTo(BlockRegistry.Glowwick));
                var mobile = manager.CarriedLight;
                Assert.That(mobile.range, Is.EqualTo(8));
                Assert.That(mobile.shadows, Is.EqualTo(LightShadows.Hard));
                Assert.That(manager.ActiveLightCount, Is.EqualTo(GlowwickLightManager.MaxRuntimePointLights));
                Assert.That(host.GetComponentsInChildren<Light>().Count(l => l.shadows != LightShadows.None), Is.EqualTo(1));
                local.transform.position += Vector3.right;
                yield return null;
                Assert.That(mobile.transform.position, Is.EqualTo(HeldItemGeometry.LightSocket(local.transform, BlockRegistry.Glowwick)));
                var water = new BlockPosition(5, 4, 3);
                world.SetBlock(water, BlockRegistry.Freshwater);
                yield return null;
                Assert.That(manager.CarriedBlock, Is.EqualTo(BlockRegistry.Lantern));
                Assert.That(manager.CarriedLight, Is.SameAs(mobile));
                Assert.That(mobile.range, Is.EqualTo(12));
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
                // Orange needs more raw intensity than blue-white at equal luminance.
                // Verify the reassigned profile, including its higher calibrated target.
                Assert.That(intensity, Is.EqualTo(GlowwickLightManager.GetLightIntensity(BlockRegistry.Emberflow)));
                Assert.That(lamp.intensity, Is.EqualTo(GlowwickLightManager.GetLightIntensity(BlockRegistry.LumenLamp)));
                Assert.That(lamp.range, Is.EqualTo(20));
                Assert.That(LightSources.Lumen.Percent, Is.GreaterThan(LightSources.Ember.Percent));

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
