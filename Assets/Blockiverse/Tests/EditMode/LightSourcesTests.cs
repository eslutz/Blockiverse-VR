using System.IO;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Tests.EditMode
{
    public sealed class LightSourcesTests
    {
        static readonly (BlockId id, int level, int percent, int range)[] Matrix =
        {
            (BlockRegistry.StaropalGeode, 5, 15, 5), (BlockRegistry.LumenQuartzCluster, 7, 25, 7),
            (BlockRegistry.Glowwick, 8, 35, 8), (BlockRegistry.EmberflowFlow, 9, 40, 7),
            (BlockRegistry.Emberflow, 10, 50, 9), (BlockRegistry.Lantern, 12, 55, 12),
            (BlockRegistry.Campfire, 12, 65, 10), (BlockRegistry.Air, 14, 60, 14),
            (BlockRegistry.SparkFlare, 15, 95, 15), (BlockRegistry.LumenLamp, 18, 80, 20),
            (BlockRegistry.EverlightLantern, 20, 90, 24)
        };

        [Test]
        public void EverySourceHasIndependentCoverageAndReservesFutureLevels()
        {
            Assert.That(LightSources.Maximum, Is.EqualTo(30));
            Assert.That(BlockRegistry.Default.All.Where(x => x.EmissiveLight > 0).Select(x => x.Id),
                Is.EquivalentTo(Matrix.Where(x => x.id != BlockRegistry.Air).Select(x => x.id)));
            foreach (var (id, level, percent, range) in Matrix)
            {
                var p = id == BlockRegistry.Air ? LightSources.Stake : LightSources.Get(id);
                Assert.That((p.Level, p.Percent, p.Radius), Is.EqualTo((level, percent, range)));
                if (id != BlockRegistry.Air)
                    Assert.That(BlockRegistry.Default.Get(id).EmissiveLight, Is.EqualTo(level));
                for (int d = 0; d <= 30; d++)
                    Assert.That(p.Gameplay(d), Is.EqualTo(d >= range ? 0 : Mathf.Clamp(level - d, 0, 15)), $"{id} at {d} m");
            }
            var future = new LightSourceDefinition(30, 95, 24);
            Assert.That(future.Gameplay(15), Is.EqualTo(15));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new LightSourceDefinition(31, 95, 24));
        }

        [Test]
        public void LanternWorksUnderWaterAndOnlyLosesItsFlameAndLightAtEmpty()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 7);
            var lamp = new BlockPosition(7, 6, 7);
            world.SetBlock(lamp, BlockRegistry.Lantern);
            world.SetBlock(new BlockPosition(7, 7, 7), BlockRegistry.Freshwater);
            var index = new VoxelEmitterIndex(world, BlockRegistry.Default);
            world.BlockChanged += change => index.ApplyChange(change);
            foreach (int fuel in new[] { 0, LanternFuel.Capacity, LanternFuel.StarterState })
            {
                world.SetBlock(lamp, BlockRegistry.Lantern, true, fuel);
                bool lit = fuel != LanternFuel.Capacity;
                Assert.That(index.Contains(lamp), Is.EqualTo(lit));
                var mesh = ChunkMeshBuilder.Build(world, BlockRegistry.Default, default);
                Assert.That(mesh.GlassTriangleCount, Is.EqualTo(8));
                Assert.That(mesh.Colors.Any(c => c.b > .98f), Is.EqualTo(lit));
            }
        }

        [Test]
        public void FixedAndPortableLightsRespectGeometryAndMaterialOcclusion()
        {
            var registry = BlockRegistry.Default;
            var w = new VoxelWorld(new WorldBounds(32, 16, 32), 16, 7);
            var a = new BlockPosition(2, 2, 4);
            var b = new BlockPosition(7, 2, 4);
            var mid = new BlockPosition(5, 2, 4);
            var eye = new BlockPosition(9, 2, 4);
            w.SetBlock(a, BlockRegistry.EverlightLantern);
            w.SetBlock(b, BlockRegistry.Glowwick);
            VoxelLightSampler.SampleEmitterReach(w, registry, eye, default, new[] { a, b }, out var forward);
            VoxelLightSampler.SampleEmitterReach(w, registry, eye, default, new[] { b, a }, out var reversed);
            Assert.That(forward, Is.EqualTo(reversed));
            Assert.That(Mathf.Abs(forward), Is.InRange(.01f, 1f));
            w.SetBlock(mid, BlockRegistry.Graystone);
            Assert.That(LightSources.Clear(w, a, eye), Is.False);
            w.SetBlock(mid, BlockRegistry.ClearpaneGlass);
            Assert.That(LightSources.Clear(w, a, eye), Is.True);
            Assert.That(LightSources.Get(BlockRegistry.LumenLamp).Portable, Is.False);
            foreach (var id in new[] { BlockRegistry.Lantern, BlockRegistry.EverlightLantern })
            {
                Assert.That(LightSources.Get(id).Portable);
                var placed = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 1);
                placed.SetBlock(new BlockPosition(3, 1, 3), id);
                var model = ChunkMeshBuilder.Build(placed, registry, default);
                Assert.That(model.Vertices.Max(p => p.y) - model.Vertices.Min(p => p.y), Is.EqualTo(.32f).Within(.001f));
                Assert.That(.14f * HeldItemGeometry.GripScale(id), Is.EqualTo(.32f).Within(.001f));
            }
        }

        // Render a diffuse neutral card in URP. A white reference would clip in the
        // non-HDR player, so subtract the unlit card and compare in linear space.
        [Test]
        public void MeasureNoonAndRenderNightAndUndergroundComparisons()
        {
            var folder = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_MESH_REVIEW");
            if (string.IsNullOrEmpty(folder) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            folder = Path.Combine(folder, "Photometry");
            Directory.CreateDirectory(folder);
            var scene = new PreviewRenderUtility();
            bool async = ShaderUtil.allowAsyncCompilation;
            var previous = RenderTexture.active;
            var mesh = new Mesh();
            var card = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            card.SetPixel(0, 0, new Color(.24f, .24f, .24f)); card.Apply();
            var mat = BlockVisualAtlas.CreateMaterial(AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Blockiverse/Materials/BlockiverseChunkAtlas.mat"));
            mat.SetTexture("_BaseMap", card);
            var frame = new Texture2D(512, 320, TextureFormat.RGB24, false);
            var log = new System.Text.StringBuilder("source,level,radius,target,measured,night,underground\n");
            var errors = new System.Collections.Generic.List<string>();
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var room = new GameObject("Neutral reference chamber");
                scene.AddSingleGO(room);
                room.AddComponent<MeshFilter>().sharedMesh = mesh;
                room.AddComponent<MeshRenderer>().sharedMaterial = mat;
                var registry = BlockRegistry.Default;
                var world = new VoxelWorld(new WorldBounds(16,16,16), 16, 1);
                for (int x = 0; x < 16; ++x)
                for (int z = 0; z < 16; ++z)
                {
                    world.SetBlock(new BlockPosition(x, 1, z), BlockRegistry.Graystone, false);
                    if (z == 12 || x == 1 || x == 14 || z == 9 && (x == 5 || x == 10))
                        for (int y = 2; y < 6; ++y)
                            world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, false);
                }
                var data = ChunkMeshBuilder.Build(world, registry, default);
                mesh.SetVertices(data.Vertices);
                mesh.SetUVs(0, data.Uvs);
                mesh.SetTriangles(data.Triangles, 0);
                mesh.RecalculateNormals();
                var camera = scene.camera;
                camera.orthographic = true;
                camera.orthographicSize = 4.3f;
                camera.nearClipPlane = .05f;
                camera.farClipPlane = 40;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.transform.rotation = Quaternion.Euler(41, 0, 0);
                camera.transform.position = new Vector3(8, 2, 7) - camera.transform.forward * 11;
                var sun = scene.lights[0];
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(90, 0, 0);
                scene.lights[1].intensity = 0;
                var go = new GameObject("Measured point source");
                go.transform.SetParent(room.transform);
                var lamp = go.AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.renderMode = LightRenderMode.ForcePixel;
                lamp.transform.position = new Vector3(8, 3, 7);
                lamp.enabled = false;
                scene.ambientColor = Color.black;
                mesh.colors = Enumerable.Repeat(new Color(1,1,0,1), mesh.vertexCount).ToArray();
                sun.color = LightingCycleEvaluator.DaySunColor;
                sun.intensity = 0;
                float black = Render("dark");
                sun.intensity = LightingCycleEvaluator.DaySunIntensity;
                float noon = Render("noon") - black;
                Assert.That(noon, Is.GreaterThan(.01f));
                var night = LightingCycleEvaluator.Evaluate(.75f);
                sun.color = LightingCycleEvaluator.MoonColor;
                sun.intensity = night.MoonIntensity;
                scene.ambientColor = LightingCycleEvaluator.FullMoonAmbientColor;
                float baseNight = Render("night");
                lamp.enabled = true;
                var sky = mesh.colors;
                var dark = Enumerable.Repeat(new Color(0,1,0,1), mesh.vertexCount).ToArray();
                foreach (var (id, level, percent, range) in Matrix)
                {
                    var source = id == BlockRegistry.Air ? LightSources.Stake : LightSources.Get(id);
                    string name = id == BlockRegistry.Air ? "waterproof_stake_lamp" : registry.Get(id).CanonicalId;
                    lamp.range = range;
                    lamp.color = GlowwickLightManager.LightColorForBlock(id);
                    lamp.intensity = GlowwickLightManager.CalibratedIntensity(source, lamp.color);
                    mesh.colors = sky;
                    float outdoor = Render(name + "-night");
                    mesh.colors = dark;
                    float indoor = Render(name + "-underground");
                    float actual = 100f * indoor / noon;
                    log.AppendLine(System.FormattableString.Invariant($"{name},{level},{range},{percent},{actual:F2},{(outdoor-baseNight)*100/noon:F2},{indoor:F4}"));
                    if (Mathf.Abs(actual - percent) > 5 || Mathf.Abs(100f * (outdoor-baseNight)/noon - percent) > 5)
                        errors.Add($"{name} expected {percent}%, measured {actual:F1}% in darkness, {(outdoor-baseNight)*100/noon:F1}% at night");
                }
                File.WriteAllText(Path.Combine(folder, "comparison.csv"), log.ToString());
                Assert.That(errors, Is.Empty, string.Join("\n", errors));

                float Render(string file)
                {
                    var rect = new Rect(0, 0, frame.width, frame.height);
                    scene.BeginPreview(rect, GUIStyle.none);
                    scene.Render(allowScriptableRenderPipeline: true);
                    var rendered = (RenderTexture)scene.EndPreview();
                    RenderTexture.active = rendered;
                    frame.ReadPixels(rect, 0, 0);
                    if (!rendered.sRGB && QualitySettings.activeColorSpace == ColorSpace.Linear)
                        frame.SetPixels(frame.GetPixels().Select(c => c.gamma).ToArray());
                    frame.Apply();
                    RenderTexture.active = previous;
                    File.WriteAllBytes(Path.Combine(folder, file + ".png"), frame.EncodeToPNG());
                    return frame.GetPixels(frame.width/2-1, frame.height/2-1, 2, 2)
                        .Select(c => c.linear).Average(c => .2126f*c.r + .7152f*c.g + .0722f*c.b);
                }
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                RenderTexture.active = previous;
                scene.Cleanup();
                foreach (var obj in new Object[] { mat, mesh, frame, card }) Object.DestroyImmediate(obj);
            }
        }
    }
}
