#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class TerrainVisibilityPlayModeTests
    {
        // A preceding interaction test can leave Boot's local lights and
        // atmosphere active. This fixture supplies its own terrain and sun.
        [UnitySetUp]
        public IEnumerator SetUp() => BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();

        // Leaving out unreachable chunks must not change one pixel, in either eye, from above
        // ground, under it, under water or high in the air.
        [UnityTest]
        [Timeout(240000)]
        public IEnumerator HiddenChunksNeverChangeThePicture()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            using var view = new TerrainPictures(192, 384);
            var eyes = new List<Vector3>();
            foreach (var (x, z) in new[] { (96, 96), (40, 150), (160, 40), (150, 160), (32, 32) }) eyes.Add(view.Standing(x, z));
            eyes.Add(new Vector3(96, 120, 96));
            // Exactly on a chunk corner, where the two eyes are in different chunks.
            eyes.Add(new Vector3(64, 80, 64));
            eyes.AddRange(view.Pockets());
            Assert.That(eyes.Count, Is.GreaterThanOrEqualTo(10), "Setup: the world needs caves and water.");
            yield return null;
            // The Editor draws a new shader without its textures the first time after compiling it.
            for (var look = view.Look(eyes[0], Quaternion.identity); look.MoveNext();) yield return null;
            view.Render(0);
            view.With(_ => true, () => view.Render(0));
            do yield return null; while (ShaderUtil.anythingCompiling);
            int hidden = 0, compared = 0;
            foreach (var eye in eyes)
            {
                foreach (float yaw in new[] { 20f, 110f, 200f, 290f })
                {
                    for (var look = view.Look(eye, Quaternion.Euler(yaw > 180 ? 25 : -5, yaw, 0)); look.MoveNext();) yield return null;
                    hidden += view.HiddenChunks;
                    foreach (float side in new[] { -.034f, .034f })
                    {
                        // Both renders fall in one frame, so moving water is the same in each.
                        var left = view.Render(side);
                        Color32[] all = null;
                        // Near and far pictures stay as they are: only hiding is on trial here.
                        view.With(r => r.name == "Foliage" || view.IsDistant(r) == (r.name == "Distant"), () => all = view.Render(side));
                        int different = 0;
                        string first = null;
                        for (int i = 0; i < all.Length; i++)
                            if (!Same(all[i], left[i]) && different++ == 0) first = $"pixel {i}: {left[i]}, with everything drawn {all[i]}";
                        Assert.That(different, Is.Zero, $"Eye {eye} yaw {yaw} side {side}, {first}");
                        compared++;
                    }
                }
                yield return null;
            }
            TestContext.WriteLine($"{compared} pictures, {hidden / (eyes.Count * 4)} chunks hidden on average");
            Assert.That(hidden / (eyes.Count * 4), Is.GreaterThan(100), "The test needs chunks to hide.");
        }

        [UnityTest, Timeout(150000)]
        public IEnumerator StreamedHorizonFadesInBothEyesWithoutTintingNearbyBlocks()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            using var view = new TerrainPictures(192, 512, 10);
            var at = new Vector3(18, 100, 96);
            for (var look = view.Look(at, Quaternion.Euler(27, 90, 0)); look.MoveNext();) yield return null;
            Assert.That(view.DistantChunks, Is.Positive);
            view.Render(0);
            do yield return null; while (ShaderUtil.anythingCompiling);
            foreach (float eye in new[] { -.032f, .032f })
            {
                var faded = view.Render(eye);
                var original = view.WithoutFade(eye);
                int changed = 0, nearbyChanged = 0;
                for (int i = 0; i < faded.Length; i++)
                {
                    if (faded[i].Equals(original[i])) continue;
                    if (i < faded.Length / 4) nearbyChanged++;
                    changed++;
                }
                TestContext.WriteLine($"Eye {eye}, {changed} pixels faded, {nearbyChanged} near differences");
                Assert.That(changed, Is.GreaterThan(500));
                Assert.That(nearbyChanged, Is.Zero);
            }
        }

        // The far picture may be simpler. It may not have holes, and the land, the water and the
        // trees have to keep their colour. Set BLOCKIVERSE_WATER_PREVIEWS=1 to save the pictures.
        [UnityTest]
        [Timeout(240000)]
        public IEnumerator DistantTerrainHasNoHolesAndKeepsItsColour()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            using var view = new TerrainPictures(320, 1024);
            yield return null;
            bool save = Environment.GetEnvironmentVariable("BLOCKIVERSE_WATER_PREVIEWS") == "1";
            string folder = Path.Combine("TestResults", "Unity", "Distant");
            if (save) Directory.CreateDirectory(folder);
            // The Editor draws a new shader without its textures the first time after compiling it.
            for (var look = view.Look(view.Standing(16, 16), Quaternion.Euler(0, 45, 0)); look.MoveNext();) yield return null;
            view.Render(0);
            view.With(_ => true, () => view.Render(0));
            do yield return null; while (ShaderUtil.anythingCompiling);
            var problems = new List<string>();
            foreach (var (name, eye, yaw, pitch) in new[]
            {
                ("corner", view.Standing(16, 16), 45f, 0f), ("edge", view.Standing(300, 150), 270f, 0f),
                ("high", new Vector3(20, 118, 300), 135f, 18f), ("hill", new Vector3(300, 84, 290), 215f, 6f),
            })
            {
                for (var look = view.Look(eye, Quaternion.Euler(pitch, yaw, 0)); look.MoveNext();) yield return null;
                Assert.That(view.DistantChunks, Is.GreaterThan(40), name);
                var far = view.Render(0);
                if (save) view.Save(Path.Combine(folder, name + "-distant.png"));
                Color32[] full = null, planted = null;
                if (save) foreach (int from in new[] { 12, 15, 18 })
                {
                    view.CoarseFrom = from;
                    view.Render(0);
                    view.Save(Path.Combine(folder, $"{name}-coarse-{from * 16}.png"));
                }
                view.CoarseFrom = VoxelWorldRenderer.DefaultCoarseChunks;
                view.With(r => r.name == "Foliage" && view.IsCoarse(r) && !view.IsHidden(r), () => planted = view.Render(0));
                view.With(r => r.name != "Distant" && !view.IsHidden(r), () => full = view.Render(0), r => r.name == "Distant");
                if (save) view.Save(Path.Combine(folder, name + "-full.png"));
                int holes = 0, drawn = 0;
                // Plants and pebbles are left out far away on purpose, and one can stand against the sky. Even with
                // the plants back, a pebble is all that may be missing. DistantChunkMeshEditModeTests checks every block.
                Assert.That(full.Where((c, i) => !Purple(c) && Purple(planted[i])).Count(), Is.LessThan(5), name + ": holes in the land");
                double red = 0, green = 0, blue = 0;
                for (int i = 0; i < full.Length; i++)
                {
                    if (Same(full[i], TerrainPictures.Background)) continue;
                    // Also a hole behind clear water, which only tints the background.
                    if (Purple(far[i]) && !Purple(full[i])) { holes++; continue; }
                    if (Same(far[i], full[i])) continue;
                    drawn++;
                    red += far[i].r - full[i].r;
                    green += far[i].g - full[i].g;
                    blue += far[i].b - full[i].b;
                }
                TestContext.WriteLine(FormattableString.Invariant(
                    $"{name}: {view.DistantChunks} chunks, {view.CoarseChunks} coarse, {drawn} pixels differ, mean {red / drawn:F1} {green / drawn:F1} {blue / drawn:F1}, holes {holes}"));
                Assert.That(drawn, Is.GreaterThan(5000), $"Setup: {name} has to show far terrain.");
                // Plants and canopy edges leave single pixels. A missing face would leave far more.
                if (holes > full.Length / 20000) problems.Add($"{name}: {holes} holes");
                if (Math.Max(Math.Abs(red), Math.Max(Math.Abs(green), Math.Abs(blue))) / drawn > 12) problems.Add($"{name}: colour moved");
                yield return null;
            }
            Assert.That(problems, Is.Empty);
        }

        static bool Purple(Color32 a) => a.r > a.g + 25 && a.b > a.g + 25;
        // Two draws of the same water can round a channel differently (seen on Metal). A chunk that was
        // wrongly hidden shows the magenta background or other terrain, which is far more than one step.
        static bool Same(Color32 a, Color32 b) =>
            Math.Abs(a.r - b.r) <= 1 && Math.Abs(a.g - b.g) <= 1 && Math.Abs(a.b - b.b) <= 1;

        // Measure identical receivers with temporary URP copies. Never edit the
        // project asset, or let the trial bias or shadow range leak into a build.
        [UnityTest, Timeout(180000)]
        public IEnumerator CompareMovingShadowEdgesOnIdenticalReceivers()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
                Environment.GetEnvironmentVariable("BLOCKIVERSE_SHADOW_PREVIEWS") != "1") yield break;
            using var view = new TerrainPictures(192, 256);
            view.AddShadowReference();
            var sun = view.Directional;
            var hearth = view.WickkeeperFire();
            var original = QualitySettings.renderPipeline;
            var source = GraphicsSettings.currentRenderPipeline;
            var folder = Path.Combine("TestResults", "Unity", "FloorShadows");
            Directory.CreateDirectory(folder);
            using var report = new StreamWriter(Path.Combine(folder, "Motion.csv"));
            report.WriteLine("setting,receiver,condition,frame,meanDelta,peakDelta,pixelsOver8");
            foreach (var (label, quality, range, bias) in new[] {
                ("low", 1, 30f, 1.4f), ("medium", 2, 30f, 1.4f),
                ("near", 2, 22f, 1.4f), ("bias", 2, 30f, 1f) })
            {
                var copy = Object.Instantiate(source);
                try
                {
                    using (var serialized = new SerializedObject(copy))
                    {
                        serialized.FindProperty("m_SoftShadowQuality").intValue = quality;
                        serialized.FindProperty("m_ShadowDistance").floatValue = range;
                        serialized.FindProperty("m_ShadowDepthBias").floatValue = bias;
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                    }
                    QualitySettings.renderPipeline = copy;
                    yield return null;
                    foreach (var (name, eye) in view.Receivers())
                    {
                        yield return view.Look(eye, Quaternion.Euler(name == "lodge" ? 57 : name == "reference" ? 83 : 65, 0, 0));
                        RenderSettings.sun = sun;
                        sun.shadows = LightShadows.Soft;
                        foreach (string condition in new[] { "still", "moving", "head", "hearth" })
                        {
                            if (condition == "hearth" && name != "lodge") continue;
                            hearth.enabled = condition == "hearth";
                            Color32[] previous = null;
                            for (int i = 0; i <= 8; i++)
                            {
                                float time = .16f + (condition is "moving" or "hearth" ? i * .00008f : 0);
                                sun.transform.rotation = LightingCycleEvaluator.Evaluate(time).PrimaryRotation;
                                var frame = view.Render(-.034f + (condition == "head" ? i * .003f : 0));
                                if (i == 0 || i == 8)
                                    view.Save(Path.Combine(folder, $"{label}-{name}-{condition}-{i}.png"));
                                if (previous != null)
                                {
                                    int sum = 0, peak = 0, over = 0;
                                    for (int k = 0; k < frame.Length; k++)
                                    {
                                        int step = Math.Abs(frame[k].g - previous[k].g);
                                        sum += step;
                                        peak = Math.Max(peak, step);
                                        if (step > 8) over++;
                                    }
                                    report.WriteLine(FormattableString.Invariant(
                                        $"{label},{name},{condition},{i},{(double)sum/frame.Length:F6},{peak},{over}"));
                                    if (condition == "still") Assert.That(peak, Is.LessThanOrEqualTo(1));
                                }
                                previous = frame;
                            }
                            yield return null;
                        }
                    }
                }
                finally
                {
                    QualitySettings.renderPipeline = original;
                    Object.Destroy(copy);
                }
            }
        }

        // R32 / R40. Keep every A/B pair inside one rendered frame to hold shader
        // time constant as well as the world clock. No camera or shadow smoothing.
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator WickkeeperFloorAndOutdoorShadowsSeparateLightingFromCameraAndTexture()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            using var view = new TerrainPictures(192, 384);
            yield return null;
            bool save = Environment.GetEnvironmentVariable("BLOCKIVERSE_SHADOW_PREVIEWS") == "1";
            string folder = Path.Combine("TestResults", "Unity", "FloorShadows");
            if (save) Directory.CreateDirectory(folder);
            var sun = view.Directional;
            var pipeline = GraphicsSettings.currentRenderPipeline;
            Assert.That(pipeline, Is.Not.Null, "The receiver comparison needs the project URP asset.");
            using (var asset = new SerializedObject(pipeline))
            {
                var shadows = asset.FindProperty("m_MainLightShadowsSupported");
                var distance = asset.FindProperty("m_ShadowDistance");
                Assert.That(shadows != null && shadows.boolValue, pipeline.name + " must enable main-light shadows.");
                Assert.That(distance != null && distance.floatValue > 6f, "The reference receiver must be inside shadow range.");
                TestContext.WriteLine($"Pipeline {pipeline.name}, shadow range {distance.floatValue} m.");
            }
            view.AddShadowReference();
            var hearth = view.WickkeeperFire();
            foreach (var (name, eye) in view.Receivers())
            {
                bool lodge = name == "lodge";
                bool reference = name == "reference";
                for (var look = view.Look(eye, Quaternion.Euler(lodge ? 57 : reference ? 83 : 65, 0, 0)); look.MoveNext();) yield return null;
                foreach (float side in new[] { -.034f, .034f })
                {
                    // A loaded Boot scene can still own the main-light slot.
                    // Claim it after the camera settles and before each pair.
                    RenderSettings.sun = sun;
                    Assert.That(RenderSettings.sun, Is.SameAs(sun));
                    hearth.enabled = lodge;
                    sun.shadows = LightShadows.Hard;
                    sun.transform.rotation = LightingCycleEvaluator.Evaluate(.16f).PrimaryRotation;
                    view.Render(side); // Warm the hard-shadow shader before comparing.
                    var original = Picture("fixed");
                    int still = Changed(original, Picture("repeat"));
                    sun.transform.rotation = LightingCycleEvaluator.Evaluate(.161f).PrimaryRotation;
                    int moved = Changed(original, Picture("advanced"));
                    sun.transform.rotation = LightingCycleEvaluator.Evaluate(.30f).PrimaryRotation;
                    int afternoon = Changed(original, Picture("afternoon"));
                    sun.transform.rotation = LightingCycleEvaluator.Evaluate(.16f).PrimaryRotation;
                    int restored = Changed(original, Picture("restored"));
                    sun.shadows = LightShadows.None;
                    int directional = Changed(original, Picture("no-sun-shadows"));
                    sun.shadows = LightShadows.Hard;
                    int head = Changed(original, Picture("moved-head", .035f));
                    // Keep the original hard-shadow reference and its seam
                    // assertions. Compare native filtering with identical
                    // stereo poses and the production sun evaluator.
                    sun.shadows = LightShadows.Soft;
                    view.Render(side);
                    var soft = Picture("soft");
                    int filtered = Changed(original, soft);
                    Assert.That(Changed(soft, Picture("soft-repeat")), Is.Zero, name + " unstable filtered shadow.");
                    sun.transform.rotation = LightingCycleEvaluator.Evaluate(.161f).PrimaryRotation;
                    int softenedMotion = Changed(soft, Picture("soft-advanced"));
                    sun.transform.rotation = LightingCycleEvaluator.Evaluate(.25f).PrimaryRotation;
                    Picture("soft-noon");
                    sun.transform.rotation = LightingCycleEvaluator.Evaluate(.41f).PrimaryRotation;
                    Picture("soft-evening");
                    sun.transform.rotation = LightingCycleEvaluator.Evaluate(.16f).PrimaryRotation;
                    Assert.That(Changed(soft, Picture("soft-restored")), Is.Zero, name + " retained old soft shadows.");
                    TestContext.WriteLine($"{name} eye {side} filtered pixels {filtered}, advanced with filtering {softenedMotion}");
                    sun.shadows = LightShadows.Hard;
                    int fire = 0, atlas = 0;
                    if (lodge)
                    {
                        hearth.enabled = false;
                        fire = Changed(original, Picture("no-hearth"));
                        hearth.enabled = true;
                        var floor = view.FloorMaterial();
                        var originalTexture = floor.GetTexture("_BaseMap");
                        floor.SetTexture("_BaseMap", Texture2D.whiteTexture);
                        try
                        {
                            var plain = Picture("plain");
                            atlas = Changed(original, plain);
                            sun.shadows = LightShadows.None;
                            int sunDelta = Changed(plain, Picture("plain-no-sun-shadows"));
                            Assert.That(sunDelta, Is.GreaterThan(64), "Lodge floor must receive sun shadows.");
                            // Two flat strips under the lodge roof in the 384-square
                            // reference view. Compare across each strip, away from
                            // walls or openings. This catches light leaks even on
                            // a plain surface with a stationary sun.
                            int leaks = Spikes(112, 168, 124, 133, 10) + Spikes(64, 123, 215, 224, 12);
                            Assert.That(leaks, Is.Zero, "Bright pinholes under a closed roof.");

                            int Spikes(int x0, int x1, int y0, int y1, int offset)
                            {
                                int count = 0;
                                for (int y = y0; y < y1; y++)
                                for (int x = x0; x < x1; x++)
                                {
                                    int i = (383 - y) * 384 + x;
                                    if (plain[i].g > 25 + Mathf.Max(plain[i - offset * 384].g,
                                        plain[i + offset * 384].g)) count++;
                                }
                                return count;
                            }
                        }
                        finally
                        {
                            sun.shadows = LightShadows.Hard;
                            floor.SetTexture("_BaseMap", originalTexture);
                        }
                    }
                    TestContext.WriteLine($"{name} eye {side} changed pixels, fixed {still}, advanced {moved}, afternoon {afternoon}, " +
                        $"restored {restored}, directional {directional}, head {head}, hearth {fire}, atlas {atlas}");
                    if (reference)
                    {
                        Assert.That(directional, Is.GreaterThan(64), "The reference pillar must cast a visible shadow.");
                        Assert.That(afternoon, Is.GreaterThan(64), "The reference must respond to a large solar change.");
                        view.CheckWetReceiverAndActors(side);
                    }
                    Assert.That(still, Is.Zero, name + " moved at fixed time and head pose.");
                    Assert.That(restored, Is.Zero, name + " retained a stale shadow after the sun returned.");
                    Assert.That(head, Is.GreaterThan(0), name + " setup needs a visible receiver.");
                    if (lodge) Assert.That(atlas, Is.GreaterThan(0), "The control must replace the floor texture.");

                    Color32[] Picture(string label, float shift = 0)
                    {
                        var pixels = view.Render(side + shift);
                        if (save) view.Save(Path.Combine(folder, $"{name}-{(side < 0 ? "left" : "right")}-{label}.png"));
                        return pixels;
                    }
                }
                yield return null;
            }

            static int Changed(Color32[] a, Color32[] b)
            {
                int changed = 0;
                for (int i = 0; i < a.Length; i++)
                    if (Math.Abs(a[i].r - b[i].r) > 2 || Math.Abs(a[i].g - b[i].g) > 2 ||
                        Math.Abs(a[i].b - b[i].b) > 2) changed++;
                return changed;
            }
        }

        // Seed 6401 with a low sun, seen by a camera the test renders by hand.
        sealed class TerrainPictures : IDisposable
        {
            public static readonly Color32 Background = new(255, 0, 255, 255);
            readonly int side, size;
            readonly VoxelWorld world;
            readonly SurvivalTerrainPreset preset;
            readonly GameObject root = new("Terrain"), eye = new("Eye"), sun = new("Low sun");
            readonly Transform head;
            readonly Camera camera;
            readonly VoxelWorldRenderer terrain;
            readonly Material material;
            readonly RenderTexture target;
            readonly Texture2D pixels;
            readonly RenderTexture active = RenderTexture.active;
            readonly bool compiling = ShaderUtil.allowAsyncCompilation;
            readonly Light originalSun = RenderSettings.sun;
            Mesh referenceMesh;
            MeshRenderer referenceRenderer;

            public TerrainPictures(int side, int size, int viewChunks = 0)
            {
                ShaderUtil.allowAsyncCompilation = false;
                this.side = side;
                this.size = size;
                preset = new SurvivalTerrainPreset(BlockRegistry.Default, WorldGenerationSettings.CreateSurvivalTerrain(side, 128, side, 16, 6401));
                world = preset.GenerateNewWorld();
                material = new Material(Shader.Find("Blockiverse/Voxel Lit"));
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AtlasPathForTextureSet(BlockTextureSetIds.Default)));
                target = new RenderTexture(size, size, 24);
                pixels = new Texture2D(size, size, TextureFormat.RGB24, false);
                var light = sun.AddComponent<Light>();
                light.type = LightType.Directional;
                BlockiverseLightingRuntime.ApplySunShadowSettings(light);
                light.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(18, 35, 0);
                Shader.SetGlobalVector("_BlockiverseFreshwater", WorldMediumSample.Daylight.WaterParameters(FluidFamily.Freshwater));
                Shader.SetGlobalVector("_BlockiverseBrine", WorldMediumSample.Daylight.WaterParameters(FluidFamily.Brine));
                camera = eye.AddComponent<Camera>();
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.nearClipPlane = .05f;
                camera.farClipPlane = 500;
                camera.fieldOfView = size > 500 ? 60 : 100;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Background;
                camera.targetTexture = target;
                // The head, not an eye: the renderer has to allow for the distance between them.
                head = new GameObject("Head").transform;
                head.SetParent(root.transform, false);
                head.position = Standing(side / 2, side / 2);
                terrain = root.AddComponent<VoxelWorldRenderer>();
                terrain.Configure(world, BlockRegistry.Default, material, -1, localViewer: head, viewChunks: viewChunks);
            }

            public Color32[] WithoutFade(float offset)
            {
                var settings = root.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials)
                    .Where(m => m && m.HasProperty("_TerrainHorizon")).Distinct()
                    .ToDictionary(m => m, m => m.GetVector("_TerrainHorizon"));
                try
                {
                    foreach (var m in settings.Keys) m.SetVector("_TerrainHorizon", Vector4.zero);
                    return Render(offset);
                }
                finally
                {
                    foreach (var pair in settings) pair.Key.SetVector("_TerrainHorizon", pair.Value);
                }
            }

            public int HiddenChunks => Chunks().Count(terrain.IsHidden);
            public Light Directional => sun.GetComponent<Light>();

            // A bare voxel floor and a two-block post above the world, free of
            // roofs, foliage and nearby emitters. Both use the real terrain pass.
            static readonly Vector3 ReferenceOrigin = new(88, 144, 88);
            public void AddShadowReference()
            {
                var fixture = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 6401);
                for (int x = 0; x < 8; x++)
                for (int z = 0; z < 8; z++)
                    fixture.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.WorkPlank, false);
                for (int y = 1; y <= 2; y++)
                    fixture.SetBlock(new BlockPosition(4, y, 4), BlockRegistry.Graystone, false);
                var data = ChunkMeshBuilder.Build(fixture, BlockRegistry.Default, default);
                referenceMesh = new Mesh { name = "Shadow calibration" };
                referenceMesh.SetVertices(data.Vertices);
                referenceMesh.SetTriangles(data.Triangles, 0);
                referenceMesh.SetUVs(0, data.Uvs);
                referenceMesh.SetColors(data.Colors);
                referenceMesh.RecalculateNormals();
                var marker = new GameObject("Reference caster and receiver");
                marker.transform.SetParent(root.transform);
                marker.transform.position = ReferenceOrigin;
                marker.AddComponent<MeshFilter>().sharedMesh = referenceMesh;
                var renderer = marker.AddComponent<MeshRenderer>();
                referenceRenderer = renderer;
                renderer.sharedMaterial = FloorMaterial();
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }

            // The first natural pond can be completely unshadowed. Put the calibration
            // floor at a known water depth, then vary the sun with the camera fixed.
            public void CheckWetReceiverAndActors(float side)
            {
                var dry = referenceRenderer.sharedMaterial;
                var wet = BlockVisualAtlas.CreateSubmergedMaterial(dry);
                var light = Directional;
                var saved = light.transform.rotation;
                var style = light.shadows;
                var casters = new List<MeshRenderer>();
                try
                {
                    light.shadows = LightShadows.Soft;
                    var lit = Render(side);
                    light.shadows = LightShadows.None;
                    double dryContrast = Difference(lit, Render(side));
                    var contact = new Vector2(ReferenceOrigin.y + 3f, 1);
                    referenceMesh.SetUVs(1, Enumerable.Repeat(contact, referenceMesh.vertexCount).ToArray());
                    referenceRenderer.sharedMaterial = wet;
                    var noShadow = Render(side);
                    light.shadows = LightShadows.Soft;
                    var fixedSun = Render(side);
                    double wetContrast = Difference(noShadow, fixedSun);
                    Assert.That(wetContrast, Is.GreaterThan(64), "The submerged fixture must receive sunlight and cast a shadow.");
                    Assert.That(wetContrast, Is.LessThan(dryContrast), "Scattered skylight must lower submerged contrast.");
                    Assert.That(Difference(fixedSun, Render(side)), Is.Zero);
                    light.transform.rotation = LightingCycleEvaluator.Evaluate(.161f).PrimaryRotation;
                    double advance = Difference(fixedSun, Render(side));
                    light.shadows = LightShadows.Hard;
                    var hardAdvanced = Render(side);
                    light.transform.rotation = saved;
                    double hardAdvance = Difference(hardAdvanced, Render(side));
                    Assert.That(hardAdvance, Is.GreaterThan(64), "The post must cast a moving shadow on the submerged floor.");
                    Assert.That(advance, Is.Positive);
                    Assert.That(advance, Is.LessThan(hardAdvance), "Filtering should damp movement at the same submerged post.");
                    TestContext.WriteLine($"Eye {side}: dry shadow energy {dryContrast}, wet {wetContrast}, wet sun advance hard {hardAdvance}, filtered {advance}");
                    referenceRenderer.sharedMaterial = dry;
                    foreach (var kind in new[] { NpcKind.Nell, NpcKind.Tuftback })
                    {
                        var art = new NpcRigArt(kind, 0, 0);
                        var body = new GameObject(kind.ToString());
                        body.transform.SetParent(referenceRenderer.transform, false);
                        body.transform.localPosition = new Vector3(casters.Count == 0 ? 2f : 5.5f, 1 - art.Mesh.bounds.min.y, 3f);
                        body.AddComponent<MeshFilter>().sharedMesh = art.Mesh;
                        var caster = body.AddComponent<MeshRenderer>();
                        caster.sharedMaterial = art.Surface;
                        caster.shadowCastingMode = ShadowCastingMode.Off;
                        casters.Add(caster);
                    }
                    foreach (var mode in new[] { LightShadows.Hard, LightShadows.Soft })
                    {
                        light.shadows = mode;
                        var contactOnly = Render(side);
                        foreach (var caster in casters)
                        {
                            caster.shadowCastingMode = ShadowCastingMode.On;
                            double contribution = Difference(contactOnly, Render(side));
                            TestContext.WriteLine($"Eye {side}: {caster.name} {mode} directional shadow energy {contribution}");
                            Assert.That(contribution, Is.GreaterThan(64), $"{caster.name} did not cast in {mode} mode");
                            caster.shadowCastingMode = ShadowCastingMode.Off;
                        }
                    }
                }
                finally
                {
                    foreach (var caster in casters)
                    {
                        caster.enabled = false;
                        Object.Destroy(caster.gameObject);
                    }
                    referenceRenderer.sharedMaterial = dry;
                    light.transform.rotation = saved;
                    light.shadows = style;
                    Object.Destroy(wet);
                }

                static double Difference(Color32[] a, Color32[] b)
                {
                    double sum = 0;
                    for (int i = 0; i < a.Length; i++)
                    {
                        int r = a[i].r - b[i].r, g = a[i].g - b[i].g, blue = a[i].b - b[i].b;
                        sum += r * r + g * g + blue * blue;
                    }
                    return sum;
                }
            }

            public Material FloorMaterial() => root.GetComponentsInChildren<MeshRenderer>()
                .SelectMany(r => r.sharedMaterials).First(m => m && m.shader == material.shader &&
                    m.renderQueue == (int)RenderQueue.Geometry);

            public Light WickkeeperFire()
            {
                Assert.That(preset.Sites.TryFind(WorldSites.Shelter, out var camp));
                var fire = camp + new BlockPosition(-2, 0, -1);
                Assert.That(world.GetBlock(fire), Is.EqualTo(BlockRegistry.Fireplace));
                Assert.That(FireplaceFuel.Lit(world.GetBlockState(fire)), Is.True);
                Assert.That(BlockRegistry.Default.TryGet(BlockRegistry.Fireplace, out var block));
                var light = new GameObject("Static hearth").AddComponent<Light>();
                light.transform.SetParent(root.transform);
                light.transform.position = new Vector3(fire.X, fire.Y, fire.Z) +
                    VoxelLightSampler.EmitterOffset(world, BlockRegistry.Default, fire, block.Id);
                light.type = LightType.Point;
                light.shadowNearPlane = .6f;
                light.shadows = LightShadows.Hard;
                light.range = GlowwickLightManager.GetLightRange(block.Id);
                light.intensity = GlowwickLightManager.GetLightIntensity(block.Id);
                light.color = GlowwickLightManager.LightColorForBlock(block.Id);
                return light;
            }

            public IEnumerable<(string, Vector3)> Receivers()
            {
                yield return ("reference", ReferenceOrigin + new Vector3(4, 5, 4));
                Assert.That(preset.Sites.TryFind(WorldSites.Shelter, out var camp));
                yield return ("lodge", new Vector3(camp.X + .5f, camp.Y + 1.6f, camp.Z + .5f));
                yield return ("land", Standing(camp.X, camp.Z - 5));
                foreach (var point in Pockets())
                    if (FluidBlocks.IsFluid(world.GetBlock(new BlockPosition((int)point.x, (int)point.y, (int)point.z))))
                    {
                        yield return ("submerged", point);
                        yield break;
                    }
                Assert.Fail("Seed 6401 needs an underwater receiver.");
            }
            public int DistantChunks => Chunks().Count(c => terrain.IsDistant(c) && !terrain.IsHidden(c));

            public IEnumerator Look(Vector3 at, Quaternion facing)
            {
                head.SetPositionAndRotation(at, facing);
                terrain.UpdateVisibility();
                // Columns close to the last place have no far picture yet.
                while (terrain.PendingDistantCount > 0) yield return null;
                terrain.UpdateVisibility();
            }

            public Color32[] Render(float offset)
            {
                eye.transform.SetPositionAndRotation(head.position + head.right * offset, head.rotation);
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                return pixels.GetPixels32();
            }

            public void Save(string path) => File.WriteAllBytes(path, pixels.EncodeToPNG());

            // Shows some renderers in full, and turns others off, for one action.
            public void With(Func<MeshRenderer, bool> show, Action action, Func<MeshRenderer, bool> hide = null)
            {
                var renderers = root.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
                var states = renderers.Select(r => (r.shadowCastingMode, r.forceRenderingOff)).ToArray();
                foreach (var r in renderers)
                {
                    if (hide != null && hide(r)) r.forceRenderingOff = true;
                    if (!show(r)) continue;
                    if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) r.shadowCastingMode = ShadowCastingMode.On;
                    r.forceRenderingOff = false;
                }
                action();
                for (int i = 0; i < renderers.Length; i++) (renderers[i].shadowCastingMode, renderers[i].forceRenderingOff) = states[i];
            }

            public bool IsCoarse(MeshRenderer renderer) => terrain.IsCoarse(Of(renderer.GetComponentInParent<VoxelChunkTarget>()));
            public int CoarseFrom { set => terrain.CoarseChunks = value; }
            public int CoarseChunks => Chunks().Count(c => terrain.IsCoarse(c) && !terrain.IsHidden(c));

            public bool IsDistant(MeshRenderer renderer) => terrain.IsDistant(Of(renderer.GetComponentInParent<VoxelChunkTarget>()));
            public bool IsHidden(MeshRenderer renderer) => terrain.IsHidden(Of(renderer.GetComponentInParent<VoxelChunkTarget>()));

            public Vector3 Standing(int x, int z) =>
                new(x + .5f, Mathf.Max(preset.Sites.SurfaceY(x, z), WorldConstants.SeaLevel) + 2.6f, z + .5f);

            // Air pockets well under the ground, and open water below the surface.
            public IEnumerable<Vector3> Pockets()
            {
                int caves = 0, water = 0;
                for (int z = 12; z < side - 12; z += 5)
                for (int x = 12; x < side - 12; x += 5)
                for (int y = 12; y < preset.Sites.SurfaceY(x, z) - 8 || y < WorldConstants.SeaLevel - 2; y += 3)
                {
                    var block = world.GetBlock(new BlockPosition(x, y, z));
                    bool cave = block == BlockRegistry.Air && y < preset.Sites.SurfaceY(x, z) - 8;
                    bool pool = FluidBlocks.IsFluid(block) && y > preset.Sites.SurfaceY(x, z);
                    if (cave && caves < 4 || pool && water < 2)
                    {
                        if (cave) caves++; else water++;
                        yield return new Vector3(x + .5f, y + .5f, z + .5f);
                        x += 30;
                        break;
                    }
                }
            }

            IEnumerable<ChunkCoordinate> Chunks() => root.GetComponentsInChildren<VoxelChunkTarget>().Select(Of);

            static ChunkCoordinate Of(VoxelChunkTarget chunk)
            {
                var parts = chunk.name.Substring(6).Split(',');
                return new ChunkCoordinate(int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]));
            }

            public void Dispose()
            {
                if (referenceMesh != null)
                {
                    RenderSettings.sun = originalSun;
                    Object.Destroy(referenceMesh);
                }
                ShaderUtil.allowAsyncCompilation = compiling;
                RenderTexture.active = active;
                Shader.SetGlobalVector("_BlockiverseFreshwater", Vector4.zero);
                Shader.SetGlobalVector("_BlockiverseBrine", Vector4.zero);
                foreach (var made in new Object[] { root, eye, sun, material, target, pixels }) Object.Destroy(made);
            }
        }
    }
}
#endif
