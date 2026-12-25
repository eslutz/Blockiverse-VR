#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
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

namespace Blockiverse.Tests.PlayMode
{
    // Leaving out unreachable chunks must not change one pixel, in either eye, from above ground,
    // under it, under water or high in the air.
    public sealed class TerrainVisibilityPlayModeTests
    {
        const int Side = 192, Pixels = 384;

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator HiddenChunksNeverChangeThePicture()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) yield break;
            var registry = BlockRegistry.Default;
            var preset = new SurvivalTerrainPreset(registry, WorldGenerationSettings.CreateSurvivalTerrain(Side, 128, Side, 16, 6401));
            var world = preset.GenerateNewWorld();
            var root = new GameObject("Terrain");
            var cameraObject = new GameObject("Eye");
            var sunObject = new GameObject("Low sun");
            var material = new Material(Shader.Find("Blockiverse/Voxel Lit"));
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AtlasPathForTextureSet(BlockTextureSetIds.Default)));
            var target = new RenderTexture(Pixels, Pixels, 24);
            var pixels = new Texture2D(Pixels, Pixels, TextureFormat.RGB24, false);
            var active = RenderTexture.active;
            try
            {
                var sun = sunObject.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.shadows = LightShadows.Soft;
                sunObject.transform.rotation = Quaternion.Euler(18, 35, 0);
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.nearClipPlane = .05f;
                camera.farClipPlane = 500;
                camera.fieldOfView = 100;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.magenta;
                camera.targetTexture = target;
                // The head, not an eye: the renderer has to allow for the distance between them.
                var head = new GameObject("Head").transform;
                head.SetParent(root.transform, false);
                var terrain = root.AddComponent<VoxelWorldRenderer>();
                terrain.Configure(world, registry, material, -1, localViewer: head);

                var eyes = new List<Vector3>();
                foreach (var (x, z) in new[] { (96, 96), (40, 150), (160, 40), (150, 160), (32, 32) })
                    eyes.Add(new Vector3(x + .5f, Mathf.Max(preset.Sites.SurfaceY(x, z), WorldConstants.SeaLevel) + 2.6f, z + .5f));
                eyes.Add(new Vector3(96, 120, 96));
                // Exactly on a chunk corner, where the two eyes are in different chunks.
                eyes.Add(new Vector3(64, 80, 64));
                eyes.AddRange(Pockets(world, registry, preset));
                Assert.That(eyes.Count, Is.GreaterThanOrEqualTo(10), "Setup: the world needs caves and water.");
                yield return null;
                int hidden = 0, compared = 0;
                foreach (var eye in eyes)
                {
                    foreach (float yaw in new[] { 20f, 110f, 200f, 290f })
                    {
                        head.SetPositionAndRotation(eye, Quaternion.Euler(yaw > 180 ? 25 : -5, yaw, 0));
                        terrain.UpdateVisibility();
                        var chunks = root.GetComponentsInChildren<VoxelChunkTarget>();
                        hidden += chunks.Count(c => c.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && r.shadowCastingMode == ShadowCastingMode.ShadowsOnly));
                        var renderers = root.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
                        var modes = renderers.Select(r => (r.shadowCastingMode, r.forceRenderingOff)).ToArray();
                        foreach (float side in new[] { -.034f, .034f })
                        {
                            cameraObject.transform.SetPositionAndRotation(head.position + head.right * side, head.rotation);
                            // Both renders fall in one frame, so moving water is the same in each.
                            var left = Read();
                            foreach (var r in renderers)
                            {
                                if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) r.shadowCastingMode = ShadowCastingMode.On;
                                r.forceRenderingOff = false;
                            }
                            var all = Read();
                            for (int i = 0; i < renderers.Length; i++)
                                (renderers[i].shadowCastingMode, renderers[i].forceRenderingOff) = modes[i];
                            int different = 0;
                            for (int i = 0; i < all.Length; i++)
                                if (all[i].r != left[i].r || all[i].g != left[i].g || all[i].b != left[i].b) different++;
                            Assert.That(different, Is.Zero, $"Eye {eye} yaw {yaw} side {side}");
                            compared++;
                        }
                    }
                    yield return null;
                }
                TestContext.WriteLine($"{compared} pictures, {hidden / (eyes.Count * 4)} chunks hidden on average");
                Assert.That(hidden / (eyes.Count * 4), Is.GreaterThan(100), "The test needs chunks to hide.");

                Color32[] Read()
                {
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, Pixels, Pixels), 0, 0);
                    return pixels.GetPixels32();
                }
            }
            finally
            {
                RenderTexture.active = active;
                foreach (var made in new Object[] { root, cameraObject, sunObject, material, target, pixels }) Object.Destroy(made);
            }
        }

        // Air pockets well under the ground, and open water below the surface.
        static IEnumerable<Vector3> Pockets(VoxelWorld world, BlockRegistry registry, SurvivalTerrainPreset preset)
        {
            int caves = 0, water = 0;
            for (int z = 12; z < Side - 12; z += 5)
            for (int x = 12; x < Side - 12; x += 5)
            for (int y = 12; y < preset.Sites.SurfaceY(x, z) - 8 || y < WorldConstants.SeaLevel - 2; y += 3)
            {
                var block = world.GetBlock(new BlockPosition(x, y, z));
                bool cave = block == BlockRegistry.Air && y < preset.Sites.SurfaceY(x, z) - 8;
                bool pool = registry.Get(block).Category == BlockCategory.Fluid && y > preset.Sites.SurfaceY(x, z);
                if (cave && caves < 4 || pool && water < 2)
                {
                    if (cave) caves++; else water++;
                    yield return new Vector3(x + .5f, y + .5f, z + .5f);
                    x += 30;
                    break;
                }
            }
        }
    }
}
#endif
