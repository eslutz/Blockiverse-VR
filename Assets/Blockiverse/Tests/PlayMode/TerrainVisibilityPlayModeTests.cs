#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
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
                        for (int i = 0; i < all.Length; i++) if (!Same(all[i], left[i])) different++;
                        Assert.That(different, Is.Zero, $"Eye {eye} yaw {yaw} side {side}");
                        compared++;
                    }
                }
                yield return null;
            }
            TestContext.WriteLine($"{compared} pictures, {hidden / (eyes.Count * 4)} chunks hidden on average");
            Assert.That(hidden / (eyes.Count * 4), Is.GreaterThan(100), "The test needs chunks to hide.");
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

        // Faces turned away are never drawn anyway, so leaving them out may not change one pixel.
        [UnityTest]
        [Timeout(240000)]
        public IEnumerator SkippingFacesTurnedAwayChangesNothing()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            using var view = new TerrainPictures(320, 512);
            yield return null;
            for (var look = view.Look(view.Standing(16, 16), Quaternion.Euler(0, 45, 0)); look.MoveNext();) yield return null;
            view.Render(0);
            do yield return null; while (ShaderUtil.anythingCompiling);
            int skipped = 0;
            // Corners, edges, high up, and both sides of a chunk border.
            foreach (var eye in new[] { view.Standing(16, 16), view.Standing(303, 20), view.Standing(20, 300), view.Standing(160, 160),
                new Vector3(300, 110, 290), new Vector3(159.98f, 90, 40.5f), new Vector3(160.02f, 90, 40.5f), new Vector3(40.5f, 90, 175.99f) })
            foreach (float yaw in new[] { 0f, 90, 180, 270 })
            {
                for (var look = view.Look(eye, Quaternion.Euler(8, yaw, 0)); look.MoveNext();) yield return null;
                var chosen = view.Render(0);
                Color32[] whole = null, wrong = null;
                skipped += view.WithLod(lod => lod / 9 * 9 + DistantChunkMesh.Whole, () => whole = view.Render(0));
                Assert.That(chosen.Where((c, i) => !Same(c, whole[i])).Count(), Is.Zero, $"{eye} {yaw}");
                // The opposite side, to see that the choice reaches the picture at all.
                view.WithLod(lod => lod / 9 * 9 + 8 - lod % 9, () => wrong = view.Render(0));
                if (yaw == 0 && eye.x < 20 && eye.z < 20) Assert.That(chosen.Where((c, i) => !Same(c, wrong[i])).Count(), Is.GreaterThan(1000), "Setup");
            }
            Assert.That(skipped, Is.GreaterThan(1000));
        }

        static bool Purple(Color32 a) => a.r > a.g + 25 && a.b > a.g + 25;
        static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b;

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

            public TerrainPictures(int side, int size)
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
                terrain.Configure(world, BlockRegistry.Default, material, -1, localViewer: head);
            }

            public int HiddenChunks => Chunks().Count(terrain.IsHidden);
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

            // Draws the far chunks with other Mesh LODs for one action.
            public int WithLod(Func<int, int> choose, Action action)
            {
                var far = root.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Distant" && !r.forceRenderingOff).ToArray();
                var were = far.Select(r => r.forceMeshLod).ToArray();
                int changed = 0;
                for (int i = 0; i < far.Length; i++)
                {
                    far[i].forceMeshLod = (short)choose(were[i]);
                    if (far[i].forceMeshLod != were[i]) changed++;
                }
                action();
                for (int i = 0; i < far.Length; i++) far[i].forceMeshLod = were[i];
                return changed;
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
