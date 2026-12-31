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

namespace Blockiverse.Tests.EditMode
{
    public sealed class LamptenderRefuelVisualTests
    {
        // One uncut service visit per mount. Use the game's actual pose, mesh,
        // light sampling and glass shader. The camera stays locked across stages.
        static readonly byte[] Ticks = { 0, 13, 26, 35, NpcView.PourTick, 57 };
        static readonly BlockPosition Feet = new(7, 2, 7);

        [Test]
        public void RenderLanternRefuelingAcrossMountHeights()
        {
            string output = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_MESH_REVIEW");
            if (string.IsNullOrEmpty(output) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            bool motion = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_REFUEL_MOTION") == "1";
            var poses = motion ? Enumerable.Range(0, NpcView.RefuelTicks + 1).Select(i => (byte)i).ToArray() : Ticks;
            output = Path.Combine(output, "Refuel");
            Directory.CreateDirectory(output);
            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseChunkAtlas.mat");
            const string pack = BlockTextureSetIds.Grove;
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AtlasPathForTextureSet(pack));
            Assert.That(atlas, Is.Not.Null);
            var model = new NpcRigArt(NpcKind.Lamptender, 0, 0);
            var registry = BlockRegistry.Default;
            var scene = new PreviewRenderUtility();
            bool async = ShaderUtil.allowAsyncCompilation;
            var previous = RenderTexture.active;
            var mesh = new Mesh();
            var posed = new Mesh();
            var frame = new Texture2D(motion ? 714 : 1008, motion ? 680 : 960, TextureFormat.RGB24, false);
            var solid = BlockVisualAtlas.CreateMaterial(source, atlas, pack);
            var glass = BlockVisualAtlas.CreateGlassMaterial(source, atlas, pack);
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var room = new GameObject("Lamptender review");
                scene.AddSingleGO(room);
                room.AddComponent<MeshFilter>().sharedMesh = mesh;
                room.AddComponent<MeshRenderer>().sharedMaterials = new[] { solid, glass };
                var rig = new NpcRig(room.transform);
                rig.SetModel(model);
                // All samples render in one Editor frame. Force fresh skinning for
                // each pose instead of reusing the first GPU skinning buffer.
                rig.Skin.enabled = false;
                var body = new GameObject("Posed Lamptender");
                body.transform.SetParent(rig.Root, false);
                var surface = body.AddComponent<MeshRenderer>();
                surface.sharedMaterial = rig.Skin.sharedMaterial;
                var poolValues = new MaterialPropertyBlock();
                body.AddComponent<MeshFilter>().sharedMesh = posed;
                Transform wrist = rig.Skin.bones[(int)NpcRigArt.Joint.RightWrist];

                var camera = scene.camera;
                camera.orthographic = true;
                camera.nearClipPlane = .04f;
                camera.farClipPlane = 25;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.16f, .21f, .26f);
                var sky = LightingCycleEvaluator.Evaluate(.09f);
                scene.ambientColor = sky.AmbientColor;
                var sun = scene.lights[0];
                sun.type = LightType.Directional;
                sun.transform.rotation = sky.PrimaryRotation;
                sun.color = sky.PrimaryColor;
                sun.intensity = sky.PrimaryIntensity;
                scene.lights[1].intensity = 0;
                var holder = new GameObject("Lantern light");
                holder.transform.SetParent(room.transform, false);
                var point = holder.AddComponent<Light>();
                point.type = LightType.Point;
                point.renderMode = LightRenderMode.ForcePixel;
                var lantern = BlockRegistry.Lantern;
                point.range = GlowwickLightManager.GetLightRange(lantern);
                point.color = GlowwickLightManager.LightColorForBlock(lantern);
                point.intensity = GlowwickLightManager.GetLightIntensity(lantern);

                Visit("ground", 0);
                Visit("post-low", 1);
                Visit("hook", 1, post: true);
                Visit("post-high", 2);
                Visit("wall-high", 2, wall: true);
                Visit("hanging", 1, hanging: true);

                void Visit(string name, byte height, bool wall = false, bool hanging = false, bool post = false)
                {
                    var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
                    var cell = new BlockPosition(Feet.X, Feet.Y + height, Feet.Z + 1);
                    for (int x = 3; x < 13; ++x)
                    for (int z = 3; z < 13; ++z)
                    {
                        world.SetBlock(new BlockPosition(x, 1, z), BlockRegistry.Graystone, false);
                        if (x == 4 || wall && z == cell.Z + 1)
                            for (int y = 2; y <= 6; ++y)
                                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, false);
                    }
                    if (post)
                        world.SetBlock(cell + new BlockPosition(0, -1, 0), BlockRegistry.LanternPost, false, 4);
                    else if (hanging)
                        world.SetBlock(cell + new BlockPosition(0, 1, 0), BlockRegistry.Graystone, false);
                    else if (!wall)
                        for (int y = Feet.Y; y < cell.Y; ++y)
                            world.SetBlock(new BlockPosition(cell.X, y, cell.Z), BlockRegistry.Graystone, false);
                    // A low but burning fixture lets the worker and flame remain
                    // visible together, including the approach before the refill.
                    world.SetBlock(cell, lantern, false, LightSources.Generated | LanternFuel.StarterState);
                    var support = LightSources.Support(world, registry, cell);
                    Assert.That(support, Is.EqualTo(wall ? new BlockPosition(0, 0, 1) :
                        hanging ? new BlockPosition(0, 1, 0) : post ? new BlockPosition(0, -1, 0) : default));
                    var skyMap = new VoxelSkyLightMap(world, registry);
                    var emitters = new VoxelEmitterIndex(world, registry);
                    var data = ChunkMeshBuilder.Build(world, registry, default, out _, out _, skyMap, emitters);
                    Assert.That(data.GlassTriangleCount, Is.GreaterThan(0));
                    mesh.Clear();
                    mesh.SetVertices(data.Vertices);
                    mesh.SetUVs(0, data.Uvs);
                    mesh.SetColors(data.Colors);
                    mesh.subMeshCount = 2;
                    mesh.SetTriangles(data.Triangles, 0);
                    mesh.SetTriangles(data.GlassTriangles, 1);
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    var light = new Vector3(cell.X, cell.Y, cell.Z) +
                        VoxelLightSampler.EmitterOffset(world, registry, cell, lantern);
                    point.transform.position = light;
                    float exposure = VoxelLightSampler.SampleSkyExposure(world, registry, Feet, skyLight: skyMap);
                    VoxelLightSampler.SampleEmitterReach(world, registry, Feet, default, new[] { cell }, out float pool);
                    rig.SetLight(exposure, pool);
                    float size = wall ? 1.65f : height == 2 || hanging ? 1.41f : 1.15f;
                    var center = new Vector3(7.5f, Feet.Y + size - .18f, wall ? 8.1f : 7.97f);
                    byte last = 0;
                    foreach (byte tick in poses)
                    {
                        float time = tick / (float)SimulationTime.TicksPerSecond;
                        float delta = (tick - last) / (float)SimulationTime.TicksPerSecond;
                        var view = new NpcView(11, NpcKind.Lamptender, Feet, NpcAction.Work, 0, 0, 0, 64,
                            refuelHeight: height, refuelTicks: tick);
                        Assert.That(view.RefuelTarget, Is.EqualTo(cell));
                        rig.UpdateView(view, time, world, tick);
                        rig.Move(time, delta);
                        rig.PoseBody(time, delta);
                        rig.Skin.BakeMesh(posed);
                        rig.Skin.GetPropertyBlock(poolValues);
                        surface.SetPropertyBlock(poolValues);
                        if (height == 2 && !wall)
                        {
                            var flask = rig.Root.GetComponentsInChildren<MeshFilter>()
                                .Single(f => f.sharedMesh?.name == "Lantern Oil flask");
                            Assert.That(flask.GetComponent<MeshRenderer>().bounds.max.z, Is.LessThan(cell.Z),
                                $"The can entered the stone post at tick {tick}.");
                            var tube = rig.Root.Find("Lamptender brass pump");
                            if (tube && tube.GetComponent<MeshRenderer>().enabled)
                                foreach (var vertex in tube.GetComponent<MeshFilter>().sharedMesh.vertices)
                                {
                                    var p = tube.TransformPoint(vertex);
                                    Assert.That(p.z < cell.Z || p.y > cell.Y, Is.True,
                                        $"The pipe entered the post at tick {tick}, {p}.");
                                }
                        }
                        if (tick == NpcView.PourTick) Assert.That(LanternFuel.TopOff(world, cell), Is.True);
                        string stem = $"{name}-{tick:D2}";
                        Capture(stem, center, size, height == 0 ? 13 : 5);
                        if (tick == 35)
                        {
                            var stream = rig.Root.Find("Lamp oil stream");
                            Assert.That(stream, Is.Not.Null);
                            Assert.That(stream.GetComponent<MeshRenderer>().enabled, Is.True);
                            Assert.That(stream.GetComponent<MeshRenderer>().bounds.size.y, Is.GreaterThan(.02f));
                            if (hanging)
                            {
                                var pump = rig.Root.Find("Lamptender brass pump");
                                Assert.That(pump.GetComponent<MeshRenderer>().enabled, Is.True);
                                Assert.That(pump.GetComponent<MeshFilter>().sharedMesh.vertices.Max(v =>
                                    pump.TransformPoint(v).y), Is.LessThan(cell.Y + 1f));
                            }
                            var midpoint = (wrist.position + light) * .5f + Vector3.up * .08f;
                            Capture(stem + "-detail", midpoint, .32f + .55f * Vector3.Distance(wrist.position, light), 16);
                        }
                        last = tick;
                    }

                    void Capture(string file, Vector3 target, float halfHeight, float pitch)
                    {
                        camera.orthographicSize = halfHeight;
                        // Look up from below the canopy so it cannot hide the nozzle.
                        camera.transform.rotation = Quaternion.Euler(hanging ? -7 : pitch,
                            wall ? -78 : height == 2 ? -88 : -104, 0);
                        camera.transform.position = target - camera.transform.forward * 5;
                        var rect = new Rect(0, 0, frame.width, frame.height);
                        scene.BeginPreview(rect, GUIStyle.none);
                        scene.Render(allowScriptableRenderPipeline: true);
                        var image = (RenderTexture)scene.EndPreview();
                        foreach (var position in new[] { wrist.position, light })
                        {
                            var visible = camera.WorldToViewportPoint(position);
                            Assert.That(visible.x, Is.InRange(.03f, .97f), file);
                            Assert.That(visible.y, Is.InRange(.03f, .97f), file);
                        }
                        RenderTexture.active = image;
                        frame.ReadPixels(rect, 0, 0);
                        if (!image.sRGB && QualitySettings.activeColorSpace == ColorSpace.Linear)
                            frame.SetPixels(frame.GetPixels().Select(c => c.gamma).ToArray());
                        frame.Apply();
                        RenderTexture.active = previous;
                        File.WriteAllBytes(Path.Combine(output, file + ".png"), frame.EncodeToPNG());
                        Assert.That(frame.GetPixels32().Distinct().Take(64).Count(), Is.EqualTo(64), file);
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                ShaderUtil.allowAsyncCompilation = async;
                scene.Cleanup();
                foreach (var asset in new Object[] { posed, mesh, solid, glass, frame }) Object.DestroyImmediate(asset);
            }
        }
    }
}
