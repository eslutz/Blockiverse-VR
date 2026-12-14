using System.Collections;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.MetaAvatars;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class BlockiverseMirrorPlayModeTests
    {
        [UnityTest]
        public IEnumerator OfflineMirrorRendersTheTrackedBodyOnlyInTheStudio()
        {
            var owner = new GameObject("Local mirror rig");
            var studio = BlockiverseMirrorAvatarView.Create(BlockiverseProject.MirrorAvatarLayerIndex);
            var rig = owner.AddComponent<BlockiverseNetworkAvatarRig>();
            Texture2D pixels = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                rig.ConfigureFirstPersonFallbackVisuals(true);
                var pose = BlockiverseNetworkAvatarRig.AvatarPose.Default;
                rig.SetLocalRigPose(new Pose(pose.HeadLocalPosition, Quaternion.identity),
                    new Pose(new Vector3(-.47f, 1.48f, .26f), Quaternion.identity),
                    new Pose(pose.RightHandLocalPosition, Quaternion.identity));
                studio.SetMirrorActive(true);
                Vector3 root = new(0, -.90f, -2f);
                studio.TickMirror(root, Quaternion.identity, rig);
                Transform proxy = studio.transform.Find("Mirror Block Body");
                Assert.That(proxy, Is.Not.Null);
                Assert.That(proxy.gameObject.layer, Is.EqualTo(BlockiverseProject.MirrorAvatarLayerIndex));
                Assert.That(proxy.GetComponentInChildren<Collider>(), Is.Null);
                Mesh mesh = proxy.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.bounds.min.y, Is.EqualTo(0f).Within(.001f));
                Assert.That(mesh.bounds.max.y, Is.GreaterThan(1.72f));
                Assert.That(mesh.bounds.min.x, Is.LessThan(-.5f));
                Camera camera = studio.GetComponentInChildren<Camera>();
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    camera.Render();
                    RenderTexture.active = studio.Texture;
                    pixels = new Texture2D(studio.Texture.width, studio.Texture.height, TextureFormat.RGB24, false);
                    pixels.ReadPixels(new Rect(0, 0, pixels.width, pixels.height), 0, 0);
                    pixels.Apply();
                    RenderTexture.active = previous;
                    Color jacket = pixels.GetPixel(pixels.width / 2, pixels.height * 3 / 5);
                    Assert.That(jacket.g, Is.GreaterThan(jacket.r + .1f), "A blank reflection is not a fallback.");
                    if (System.Environment.GetEnvironmentVariable("BLOCKIVERSE_JOURNAL_PREVIEWS") == "1")
                    {
                        string folder = System.IO.Path.Combine(Application.dataPath, "..", "TestResults", "Unity");
                        System.IO.Directory.CreateDirectory(folder);
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "MirrorBody.png"), pixels.EncodeToPNG());
                    }
                }
                studio.TickMirror(root, Quaternion.identity, rig);
                Assert.That(proxy.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(mesh));
                studio.TickMirror(root, Quaternion.identity);
                Assert.That(proxy.gameObject.activeSelf, Is.False);
                Assert.That(camera.enabled, Is.True, "Clear the previous player's reflection immediately.");
                studio.SetMirrorActive(false);
                Assert.That(camera.enabled, Is.False);
            }
            finally
            {
                RenderTexture.active = previous;
                if (pixels != null) Object.Destroy(pixels);
                Object.Destroy(studio.gameObject);
                Object.Destroy(owner);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator ChunkColliderDoesNotOccludeItsOwnMirrorButAnInterveningBlockDoes()
        {
            var root = new GameObject("Mirror chunk");
            var viewer = new GameObject("Mirror viewer");
            var atlas = new Texture2D(BlockVisualAtlas.AtlasWidthPixels, BlockVisualAtlas.AtlasHeightPixels,
                TextureFormat.RGBA32, false) { name = BlockVisualAtlas.AuthoredAtlasName };
            var material = new Material(Shader.Find("Sprites/Default")) { mainTexture = atlas };
            try
            {
                Camera camera = viewer.AddComponent<Camera>();
                camera.enabled = false;
                camera.fieldOfView = 60f;
                camera.aspect = 1f;
                camera.transform.position = new Vector3(8.5f, 25.7f, 6.5f);
                Vector3 center = new(8.5f, 24.5f, 10.5f);
                camera.transform.LookAt(center);
                var world = new VoxelWorld(new WorldBounds(16, 32, 16), 16, 7);
                world.SetBlock(new BlockPosition(8, 24, 10), BlockRegistry.MirrorPane);
                VoxelWorldRenderer chunks = BlockiversePlayModeSceneTestUtility.AddTestRenderer(root);
                chunks.Configure(world, BlockRegistry.Default, material, BlockiverseProject.InteractionLayerIndex);
                var manager = root.AddComponent<BlockiverseMirrorSurfaceManager>();
                manager.Configure(world, BlockRegistry.Default);
                var select = (System.Action<Camera>)typeof(BlockiverseMirrorSurfaceManager)
                    .GetMethod("SelectMirror", BindingFlags.Instance | BindingFlags.NonPublic)
                    .CreateDelegate(typeof(System.Action<Camera>), manager);
                Physics.SyncTransforms();
                Assert.That(Physics.Linecast(camera.transform.position, center, BlockiverseProject.VoxelGroundLayerMask),
                    Is.True, "The mirror cube must be targetable for harvesting.");
                select(camera);
                Assert.That(manager.HasActiveMirror, Is.True, "Do not test visibility through the pane's own collider.");

                world.SetBlock(new BlockPosition(8, 25, 8), BlockRegistry.Graystone);
                chunks.RebuildAll();
                Physics.SyncTransforms();
                select(camera);
                Assert.That(manager.HasActiveMirror, Is.False, "A wall in the same chunk still blocks the mirror.");
            }
            finally
            {
                Object.Destroy(root);
                Object.Destroy(viewer);
                Object.Destroy(material);
                Object.Destroy(atlas);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator MirrorReusesOneStudioAndStopsRenderingWhenHiddenOrRemoved()
        {
            var owner = new GameObject("Mirror lifecycle test");
            var viewer = new GameObject("Mirror viewer");
            BlockiverseMirrorAvatarView studio = null;
            try
            {
                Camera camera = viewer.AddComponent<Camera>();
                camera.enabled = false;
                camera.fieldOfView = 60f;
                camera.aspect = 1f;
                camera.transform.position = new Vector3(8.5f, 24.5f, 5.5f);
                var world = new VoxelWorld(new WorldBounds(16, 32, 16), 16, 7);
                var onScreen = new BlockPosition(8, 24, 10);
                var nearerOffScreen = new BlockPosition(11, 24, 6);
                world.SetBlock(nearerOffScreen, BlockRegistry.MirrorPane);
                var manager = owner.AddComponent<BlockiverseMirrorSurfaceManager>();
                manager.Configure(world, BlockRegistry.Default);
                var select = (System.Action<Camera>)typeof(BlockiverseMirrorSurfaceManager)
                    .GetMethod("SelectMirror", BindingFlags.Instance | BindingFlags.NonPublic)
                    .CreateDelegate(typeof(System.Action<Camera>), manager);
                select(camera);
                Assert.That(manager.HasActiveMirror, Is.False, "A pane beside the viewer consumes no camera.");

                world.SetBlock(onScreen, BlockRegistry.MirrorPane);
                select(camera);
                Assert.That(manager.HasActiveMirror, Is.True);
                Assert.That(manager.MirrorCount, Is.EqualTo(2));
                Transform pane = owner.transform.Find("Mirror Surface");
                Assert.That(pane.position.x, Is.EqualTo(8.5f).Within(0.01f));
                studio = (BlockiverseMirrorAvatarView)typeof(BlockiverseMirrorSurfaceManager)
                    .GetField("view", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(manager);
                Camera mirror = studio.GetComponentInChildren<Camera>();
                Assert.That(mirror.targetTexture, Is.SameAs(studio.Texture));
                Assert.That(studio.Texture.width, Is.EqualTo(512));
                Assert.That(mirror.cullingMask, Is.EqualTo(BlockiverseProject.MirrorAvatarLayerMask));
                Assert.That(mirror.stereoTargetEye, Is.EqualTo(StereoTargetEyeMask.None));
                studio.TickMirror(Vector3.zero, Quaternion.identity);
                Assert.That(mirror.enabled, Is.True, "The first tick clears the backdrop.");
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    Assert.That(studio.Texture.Create(), Is.True);
                    studio.TickMirror(Vector3.zero, Quaternion.identity);
                    Assert.That(mirror.enabled, Is.False, "No fresh pose in the editor.");
                }

                manager.enabled = false;
                Assert.That(manager.HasActiveMirror, Is.False);
                Assert.That(pane.gameObject.activeSelf, Is.False);
                Assert.That(mirror.enabled, Is.False);
                manager.enabled = true;
                select(camera);
                studio.TickMirror(Vector3.zero, Quaternion.identity);
                Assert.That(mirror.enabled, Is.True);
                world.SetBlock(onScreen, BlockRegistry.Air);
                Assert.That(manager.MirrorCount, Is.EqualTo(1));
                Assert.That(mirror.enabled, Is.False);
                viewer.transform.LookAt(new Vector3(11.5f, 24.5f, 6.5f));
                select(camera);
                Assert.That(manager.HasActiveMirror, Is.True);
                Assert.That(owner.transform.childCount, Is.EqualTo(1));
                Assert.That(pane.GetComponent<Renderer>().sharedMaterial.mainTexture, Is.SameAs(studio.Texture));
                manager.Configure(null, null);
                Assert.That(manager.MirrorCount, Is.Zero);
                Assert.That(pane.gameObject.activeSelf, Is.False);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(viewer);
            }

            yield return null;
            yield return null;
            Assert.That(studio == null, Is.True, "The independent camera hierarchy must leave with the owner.");
        }
    }
}
