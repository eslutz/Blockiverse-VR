using System;
using System.IO;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using B = Blockiverse.Voxel.BlockRegistry;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.EditMode
{
    public sealed partial class HabitatTests
    {
        // The inspection light and camera stay fixed. The shoreline exercise
        // changes the *simulation* light so recovery remains visible in the images.
        static string CaptureFolder => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
            Environment.GetEnvironmentVariable("BLOCKIVERSE_MESH_REVIEW") is { Length: > 0 } folder
                ? Path.Combine(folder, "Actors") : null;

        [TestCase(NpcKind.Nell)]
        [TestCase(NpcKind.Lamptender)]
        public void CaptureResidentBedContactBreathingAndWake(NpcKind kind)
        {
            if (CaptureFolder == null) return;
            world.SetBlock(origin + new BlockPosition(1, 0, 0), B.WoodenBed);
            world.SetBlock(origin + new BlockPosition(1, 0, 1), B.WoodenBedFoot);
            using var shot = new ActorPictures(CaptureFolder);
            var actor = shot.SetUp(world, kind, new Vector3(21, 2.87f, 21), 1.33f, 22, -113);
            NpcView View(NpcAction action) => new(1, kind, origin, action, 2, 0, 10, 0,
                furniture: (byte)(action == NpcAction.Sleep ? 2 : 0));
            actor.UpdateView(View(NpcAction.Idle), 0, world, 0);
            actor.Animate(.5f, .5f);
            var awakeMesh = actor.Skin.sharedMesh;
            shot.Capture("01-awake");
            actor.UpdateView(View(NpcAction.Sleep), 1, world, 20);
            for (int i = 0; i <= 60; i++) actor.Animate(1 + i / 60f, 1 / 60f);
            Assert.That(actor.Skin.sharedMesh, Is.Not.SameAs(awakeMesh));
            Assert.That(Vector3.Dot(actor.Root.up, Vector3.back), Is.GreaterThan(.99f));
            shot.Capture("02-asleep");
            var chest = actor.Skin.bones[(int)Joint.Back];
            float rest = chest.position.y;
            actor.Animate(2.86f, .86f);
            Assert.That(Mathf.Abs(chest.position.y - rest), Is.GreaterThan(.0001f));
            shot.Capture("03-breath");
            actor.UpdateView(View(NpcAction.Idle), 3, world, 60);
            for (int i = 0; i <= 60; i++) actor.Animate(3 + i / 60f, 1 / 60f);
            Assert.That(actor.Skin.sharedMesh, Is.SameAs(awakeMesh));
            Assert.That(actor.Root.up.y, Is.GreaterThan(.99f));
            shot.Capture("04-awake");
        }

        [TestCase(NpcKind.Tuftback)]
        [TestCase(NpcKind.MossbackHare)]
        [TestCase(NpcKind.Sailbill)]
        [TestCase(NpcKind.Windcrest)]
        public void CaptureWildlifeSettling(NpcKind kind)
        {
            if (CaptureFolder == null) return;
            using var shot = new ActorPictures(CaptureFolder);
            var actor = shot.SetUp(world, kind, new Vector3(20.5f, 2.53f, 20.5f), 1.09f, 17, -118);
            actor.UpdateView(new NpcView(1, kind, origin, NpcAction.Walk, 0, 0, 8, 0), 0, world);
            actor.Animate(.5f, .5f);
            shot.Capture("01-awake");
            actor.UpdateView(new NpcView(1, kind, origin, NpcAction.Rest, 0, 0, 8, 0), 1, world);
            for (int i = 0; i <= 72; i++) actor.Animate(1 + i / 60f, 1 / 60f);
            shot.Capture("02-resting");
            if (kind != NpcKind.Tuftback) return;
            var eyes = actor.Skin.bones[(int)Joint.Eyes];
            var place = actor.Root.position;
            float rest = eyes.position.y;
            actor.ObserveWhileResting(place + new Vector3(1, 1, 1), .5f);
            actor.Animate(2.7f, .5f);
            Assert.That(eyes.position.y, Is.GreaterThan(rest + .04f));
            Assert.That(actor.Root.position, Is.EqualTo(place));
            shot.Capture("03-alert");
            actor.ObserveWhileResting(place + Vector3.forward * 8, 1);
            actor.Animate(3.7f, 1);
            Assert.That(eyes.localScale.y, Is.LessThan(.1f));
            shot.Capture("04-settled");
        }

        [Test]
        public void CaptureShorelineRetreatAndRecovery()
        {
            if (CaptureFolder == null) return;
            using var shot = new ActorPictures(CaptureFolder);
            NpcRig actor = null;
            bool retreated = false, held = false, pursued = false;
            using var log = new StreamWriter(Path.Combine(CaptureFolder, "Veilpaw.csv"));
            log.WriteLine("tick,action,x,y,z,fleeing,damage");
            ShorelineReversals(tick =>
            {
                actor ??= shot.SetUp(world, NpcKind.Veilpaw, new Vector3(21.25f, 2.44f, 21), 2.15f, 47, 163);
                // Two cells drain when shade becomes available. Use the same
                // changed bank as the live navigation solver, including water.
                if (tick == 60) shot.Rebuild(world);
                var view = new NpcView(creature, player.Key, 1, tick < 60 ? (byte)12 : (byte)0);
                float now = tick / (float)SimulationTime.TicksPerSecond;
                actor.UpdateView(view, now, world, tick);
                for (int sub = 1; sub <= NpcSimulation.Period; sub++)
                    actor.Animate(now + sub / (float)SimulationTime.TicksPerSecond, 1f / SimulationTime.TicksPerSecond);
                log.WriteLine(FormattableString.Invariant(
                    $"{tick},{view.Action},{view.Feet.X},{view.Feet.Y},{view.Feet.Z},{creature.fleeing},{total}"));
                retreated |= tick < 60 && view.Action == NpcAction.Retreat;
                held |= tick < 60 && view.Action == NpcAction.Cower;
                pursued |= tick >= 60 && !creature.fleeing && total > 0;
                if (!pursued || view.Action == NpcAction.Strike)
                    shot.Capture($"{tick:D3}-{view.Action}");
            });
            Assert.That(retreated && held && pursued, Is.True);
        }

        sealed class ActorPictures : IDisposable
        {
            readonly string folder;
            readonly PreviewRenderUtility scene = new();
            readonly RenderTexture previous = RenderTexture.active;
            readonly bool async = ShaderUtil.allowAsyncCompilation;
            readonly Mesh ground = new(), water = new(), posed = new();
            readonly Texture2D frame = new(960, 720, TextureFormat.RGB24, false);
            readonly MaterialPropertyBlock properties = new();
            Material terrain, fluid, depth;
            NpcRig actor;
            MeshRenderer body;
            NpcKind kind;
            bool checkedVisibility;

            public ActorPictures(string folder)
            {
                this.folder = folder;
                Directory.CreateDirectory(folder);
            }

            public NpcRig SetUp(VoxelWorld world, NpcKind kind, Vector3 target, float size, float pitch, float yaw)
            {
                this.kind = kind;
                ShaderUtil.allowAsyncCompilation = false;
                const string pack = BlockTextureSetIds.Grove;
                var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseChunkAtlas.mat");
                var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AtlasPathForTextureSet(pack));
                Assert.That(atlas, Is.Not.Null);
                terrain = BlockVisualAtlas.CreateMaterial(source, atlas, pack);
                var room = new GameObject("Field review");
                scene.AddSingleGO(room);
                room.AddComponent<MeshFilter>().sharedMesh = ground;
                room.AddComponent<MeshRenderer>().sharedMaterial = terrain;
                if (kind == NpcKind.Veilpaw)
                {
                    depth = BlockVisualAtlas.CreateFluidDepthPrimeMaterial(source, atlas, pack);
                    fluid = BlockVisualAtlas.CreateFluidMaterial(source, atlas, pack);
                    var pond = new GameObject("Water");
                    pond.transform.SetParent(room.transform, false);
                    pond.AddComponent<MeshFilter>().sharedMesh = water;
                    pond.AddComponent<MeshRenderer>().sharedMaterials = new[] { depth, fluid };
                }
                Rebuild(world);
                actor = new NpcRig(room.transform);
                actor.SetModel(new NpcRigArt(kind, 0, 0));
                actor.SetLight(1);
                // EditMode can reuse a skinning buffer within one render frame.
                // Bake the current pose on each sample, keeping the live grips.
                actor.Skin.enabled = false;
                var skin = new GameObject("Posed model");
                skin.transform.SetParent(actor.Root, false);
                skin.AddComponent<MeshFilter>().sharedMesh = posed;
                body = skin.AddComponent<MeshRenderer>();
                body.sharedMaterial = actor.Skin.sharedMaterial;
                var camera = scene.camera;
                camera.orthographic = true;
                camera.orthographicSize = size;
                camera.nearClipPlane = .04f;
                camera.farClipPlane = 24;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.16f, .21f, .26f);
                camera.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
                camera.transform.position = target - camera.transform.forward * 7;
                var sky = LightingCycleEvaluator.Evaluate(.16f);
                scene.ambientColor = sky.AmbientColor;
                var key = scene.lights[0];
                key.type = LightType.Directional;
                key.transform.rotation = sky.PrimaryRotation;
                key.color = sky.PrimaryColor;
                key.intensity = sky.PrimaryIntensity;
                scene.lights[1].intensity = 0;
                return actor;
            }

            public void Rebuild(VoxelWorld world)
            {
                var data = ChunkMeshBuilder.Build(world, B.Default, new ChunkCoordinate(1, 0, 1),
                    out var liquid, new VoxelSkyLightMap(world, B.Default));
                Fill(ground, data);
                if (kind == NpcKind.Veilpaw)
                {
                    Assert.That(liquid.TriangleCount, Is.Positive);
                    Fill(water, liquid);
                }

                static void Fill(Mesh mesh, ChunkMeshData data)
                {
                    mesh.Clear();
                    mesh.SetVertices(data.Vertices);
                    mesh.SetColors(data.Colors);
                    mesh.SetUVs(0, data.Uvs);
                    var medium = data.FluidVertexData ?? data.WaterContact;
                    if (medium is { Count: > 0 }) mesh.SetUVs(1, medium);
                    mesh.SetTriangles(data.Triangles, 0);
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                }
            }

            public void Capture(string name)
            {
                actor.Skin.BakeMesh(posed);
                actor.Skin.GetPropertyBlock(properties);
                body.SetPropertyBlock(properties);
                if (!checkedVisibility)
                {
                    body.enabled = false;
                    ReadFrame();
                    var background = frame.GetPixels32();
                    body.enabled = true;
                    ReadFrame();
                    var pixels = frame.GetPixels32();
                    int changed = 0;
                    for (int i = 0; i < pixels.Length; i++)
                        if (Math.Abs(pixels[i].g - background[i].g) > 8) changed++;
                    Assert.That(changed, Is.GreaterThan(500), "The field model must be visible over the terrain.");
                    checkedVisibility = true;
                }
                else ReadFrame();
                var center = scene.camera.WorldToViewportPoint(body.bounds.center);
                Assert.That(center.x, Is.InRange(.04f, .96f), name);
                Assert.That(center.y, Is.InRange(.04f, .96f), name);
                File.WriteAllBytes(Path.Combine(folder, $"{kind}-{name}.png"), frame.EncodeToPNG());
            }

            void ReadFrame()
            {
                var rect = new Rect(0, 0, frame.width, frame.height);
                scene.BeginPreview(rect, GUIStyle.none);
                scene.Render(allowScriptableRenderPipeline: true);
                var image = (RenderTexture)scene.EndPreview();
                RenderTexture.active = image;
                frame.ReadPixels(rect, 0, 0);
                if (!image.sRGB && QualitySettings.activeColorSpace == ColorSpace.Linear)
                    frame.SetPixels(frame.GetPixels().Select(c => c.gamma).ToArray());
                frame.Apply();
                RenderTexture.active = previous;
            }

            public void Dispose()
            {
                RenderTexture.active = previous;
                ShaderUtil.allowAsyncCompilation = async;
                scene.Cleanup();
                foreach (var asset in new Object[] { posed, ground, water, terrain, depth, fluid, frame })
                    if (asset != null) Object.DestroyImmediate(asset);
            }
        }
    }
}
