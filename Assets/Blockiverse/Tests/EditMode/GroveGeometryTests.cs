using UnityEditor;
using System.IO;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class GroveGeometryTests
    {
        [Test]
        public void CrateUsesAFlushFramedLidAndClaspWithTheOriginalCollisionEnvelope()
        {
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 6401);
            var p = new BlockPosition(2, 2, 2);
            world.SetBlock(p, BlockRegistry.StorageCrate);
            var crate = ChunkMeshBuilder.Build(world, BlockRegistry.Default, default);
            Assert.That(crate.FaceCount, Is.GreaterThan(6), "Distinct planks, lid, frame and hardware");
            Assert.That(crate.Triangles.Count, Is.EqualTo(crate.FaceCount * 6));
            Assert.That(crate.Uvs.Any(BlockVisualAtlas.GetTileRect(BlockRegistry.PaleSand, 0).Contains), Is.True);
            var center = new Vector3(2.5f, 2.5f, 2.5f);
            var bounds = new Bounds(center, Vector3.one);
            var areas = new float[6];
            for (int i = 0; i < crate.Triangles.Count; i += 3)
            {
                var a = crate.Vertices[crate.Triangles[i]];
                var b = crate.Vertices[crate.Triangles[i + 1]];
                var c = crate.Vertices[crate.Triangles[i + 2]];
                Assert.That(bounds.Contains(a) && bounds.Contains(b) && bounds.Contains(c), Is.True);
                var cross = Vector3.Cross(b - a, c - a);
                int axis = cross.x != 0 ? 0 : cross.y != 0 ? 1 : 2;
                Assert.That(Mathf.Abs(a[axis] - center[axis]), Is.EqualTo(.5f));
                Assert.That(a[axis], Is.EqualTo(b[axis]));
                Assert.That(a[axis], Is.EqualTo(c[axis]));
                areas[2 * axis + (a[axis] < center[axis] ? 0 : 1)] += cross.magnitude * .5f;
            }
            foreach (float area in areas) Assert.That(area, Is.EqualTo(1f).Within(.0001f));

            world.SetBlock(new BlockPosition(3, 2, 2), BlockRegistry.Freshwater);
            var wet = ChunkMeshBuilder.Build(world, BlockRegistry.Default, default);
            Assert.That(wet.WaterContact.Count, Is.EqualTo(wet.Vertices.Count));
            Assert.That(wet.WaterContact.Any(sample => sample.y != 0), Is.True);
            for (int i = 0; i < wet.Vertices.Count; ++i)
                if (wet.Vertices[i].x < 3) Assert.That(wet.WaterContact[i], Is.EqualTo(Vector2.zero));
        }

        [TestCase(1, 0, 0)]
        [TestCase(-1, 0, 0)]
        [TestCase(0, 0, 1)]
        [TestCase(0, 0, -1)]
        [TestCase(0, 1, 0)]
        public void PlacedLightsMeetTheirSupportAcrossAChunkSeam(int dx, int dy, int dz)
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(12, 12, 12), chunkSize: 4, seed: 3);
            var light = new BlockPosition(dx > 0 ? 7 : 4, dy > 0 ? 7 : 4, dz > 0 ? 7 : 4);
            var support = light + new BlockPosition(dx, dy, dz);
            var floor = light + new BlockPosition(0, -1, 0);
            var chunk = new ChunkCoordinate(1, 1, 1);
            var direction = new Vector3(dx, dy, dz);
            var centre = new Vector3(light.X + .5f, light.Y + .5f, light.Z + .5f);
            foreach (var id in new[] { BlockRegistry.Glowwick, BlockRegistry.LumenLamp })
            {
                world.SetBlock(light, id);
                var free = ChunkMeshBuilder.Build(world, registry, chunk);
                world.SetBlock(support, BlockRegistry.WorkPlank);
                var mounted = ChunkMeshBuilder.Build(world, registry, chunk);
                Assert.That(mounted.FaceCount, Is.GreaterThan(free.FaceCount));
                Assert.That(mounted.Vertices.Max(v => Vector3.Dot(v - centre, direction)), Is.EqualTo(.5f));
                var bounds = new Bounds(centre, Vector3.one);
                Assert.That(mounted.Vertices.All(bounds.Contains), Is.True);

                if (dy == 0)
                {
                    world.SetBlock(floor, BlockRegistry.Graystone);
                    var grounded = ChunkMeshBuilder.Build(world, registry, chunk);
                    Assert.That(grounded.Vertices, Is.EqualTo(free.Vertices), "A resting light needs no bracket.");
                    world.SetBlock(floor, BlockRegistry.Air);
                }
                world.SetBlock(support, BlockRegistry.Air);
                var detached = ChunkMeshBuilder.Build(world, registry, chunk);
                Assert.That(detached.Vertices, Is.EqualTo(free.Vertices));
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void GlowwickHasFourContinuousPanelsASeparateCrownAndADarkBase(bool submerged, bool grove)
        {
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 8, seed: 3);
            world.SetBlock(new BlockPosition(3, 2, 3), BlockRegistry.Glowwick);
            if (submerged) world.SetBlock(new BlockPosition(3, 3, 3), BlockRegistry.Freshwater);
            var mesh = ChunkMeshBuilder.Build(world, BlockRegistry.Default, default, out _, out _, grovePlants: grove);
            float scale = grove ? .8f : 1f;
            var charcoal = BlockVisualAtlas.GetTileRect(BlockRegistry.CharredLog);
            var tile = submerged ? charcoal : BlockVisualAtlas.GetTileRect(BlockRegistry.Glowwick);
            int panels = 0, crowns = 0, bases = 0;
            int[] strips = new int[4];
            for (int i = 0; i < mesh.Vertices.Count; i += 4)
            {
                float low = (mesh.Vertices.Skip(i).Take(4).Min(v => v.y) - 2) * 16 / scale;
                float high = (mesh.Vertices.Skip(i).Take(4).Max(v => v.y) - 2) * 16 / scale;
                bool side = Mathf.Approximately(low, 8.5f) && Mathf.Abs(high - 11.6f) < .001f;
                bool cap = Mathf.Abs(low - 11.8f) < .001f && Mathf.Abs(high - low) < .001f;
                bool under = Mathf.Approximately(low, 8.5f) && Mathf.Approximately(high, low) &&
                    Mathf.Abs(Mathf.Abs(mesh.Vertices[i].x - 3.5f) - (grove ? .26f : 1f) * 2f / 16) < .0001f; // Exclude the narrower collar's upper face.
                if (!side && !cap && !under) continue;

                Rect chart = under ? charcoal : tile;
                Vector2 Local(int k) => (mesh.Uvs[i + k] - chart.position) / chart.size;
                for (int k = 0; k < 4; k++)
                {
                    Vector2 uv = Local(k);
                    Assert.That(uv.x, Is.InRange(-.001f, 1.001f));
                    Assert.That(uv.y, Is.InRange(-.001f, 1.001f));
                    if (cap) Assert.That(uv.y, Is.GreaterThan(.62f));
                    if (side) Assert.That(uv.y, Is.LessThan(.62f));
                    Assert.That(mesh.Colors[i + k].b > 0, Is.EqualTo(!under && !submerged));
                }
                if (side)
                {
                    Vector3 start = mesh.Vertices[i];
                    int strip = start.z < 3.5f ? (start.x < 3.5f ? 0 : 1) : (start.x > 3.5f ? 2 : 3);
                    Assert.That(Local(0).x, Is.EqualTo(strip * .25f).Within(.001f));
                    Assert.That(Local(3).x, Is.EqualTo((strip + 1) * .25f).Within(.001f));
                    Assert.That(Local(1).y, Is.GreaterThan(Local(0).y), "Upright binding");
                    strips[strip]++;
                    panels++;
                }
                if (cap) crowns++;
                if (under) bases++;
            }
            Assert.That(panels, Is.EqualTo(4));
            Assert.That(strips, Is.All.EqualTo(1));
            Assert.That(crowns, Is.EqualTo(1));
            Assert.That(bases, Is.EqualTo(1));
        }

        [TestCase(false, .75f, 1f)]
        [TestCase(true, .6f, .65f)]
        public void PlacedAndCarriedLightsUseTheSelectedPack(bool grove, float torch, float lantern)
        {
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 3);
            foreach (var id in new[] { BlockRegistry.Glowwick, BlockRegistry.LumenLamp })
            {
                world.SetBlock(new BlockPosition(3, 2, 3), id);
                var mesh = ChunkMeshBuilder.Build(world, BlockRegistry.Default, default, out _, out _, grovePlants: grove);
                var height = id == BlockRegistry.Glowwick ? torch : lantern;
                Assert.That(mesh.Vertices.Min(v => v.y), Is.EqualTo(2));
                Assert.That(mesh.Vertices.Max(v => v.y), Is.EqualTo(2 + height));
                Assert.That(mesh.Vertices.All(v => v.x >= 3 && v.x <= 4 && v.z >= 3 && v.z <= 4));
                float held = id == BlockRegistry.Glowwick ? (grove ? .6f : .42f) : .14f;
                Assert.That(.14f * HeldItemGeometry.GripScale(id, grove), Is.EqualTo(held).Within(.0001f));
                Assert.That(mesh.Uvs.Any(BlockVisualAtlas.GetTileRect(BlockRegistry.SunmetalFleck, 0).Contains),
                    Is.EqualTo(grove));
            }
        }

        [Test]
        public void WeatherAndFixtureHeightsAndOptionalReviewExport()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);
            var origin = new BlockPosition(5, 5, 5);
            string output = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_MESH_REVIEW");
            if (!string.IsNullOrEmpty(output))
                Directory.CreateDirectory(output);

            foreach (var block in registry.All.Where(d => d.IsRenderable))
            {
                world.SetBlock(origin, block.Id, trackChange: false);
                var solid = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0),
                    out var water, out var foliage);
                var mesh = new[] { solid, water, foliage }.First(m => m != null && m.Vertices.Count > 0);
                var depth = BlockRegistry.SnowDepth(block.Id);
                float height = mesh.Vertices.Max(p => p.y) - origin.Y;
                if (depth > 0)
                {
                    Assert.That(height, Is.EqualTo(depth / 16f));
                    Assert.That(block.IsSolid, Is.False);
                    Assert.That(block.OccludesFaces, Is.False);
                    Assert.That(solid.FaceCount, Is.Zero, "Weather must stay out of the locomotion collider.");
                    Assert.That(mesh, Is.SameAs(foliage));
                }
                if (block.Id == BlockRegistry.Campfire)
                {
                    Assert.That(height, Is.EqualTo(6f / 16), "Players stand on the logs, never on the flames.");
                    Assert.That(foliage.Vertices.Max(p => p.y) - origin.Y, Is.EqualTo(10f / 16),
                        "The passable flame must remain visible above the logs when particles are culled.");
                    Assert.That(foliage.Normals.Count, Is.EqualTo(foliage.Vertices.Count));
                    int count = solid.Vertices.Count + foliage.Vertices.Count;
                    // The OBJ exporter and inventory renderer need the entire fixture in one mesh.
                    mesh = ChunkMeshBuilder.Build(world, registry, default, out _, out _, combineFixtureVisuals: true);
                    Assert.That(mesh.Vertices.Count, Is.EqualTo(count));
                    Assert.That(mesh.Vertices.Max(p => p.y) - origin.Y, Is.EqualTo(10f / 16));
                }
                if (block.Id == BlockRegistry.Glowwick)
                    Assert.That(height, Is.EqualTo(.60f).Within(.0001f));
                if (block.Id == BlockRegistry.Snowpack || block.Id == BlockRegistry.SnowBlock)
                    Assert.That(height, Is.EqualTo(1f));
                Assert.That(mesh.Uvs.Count, Is.EqualTo(mesh.Vertices.Count));
                if (string.IsNullOrEmpty(output))
                    continue;
                using var writer = new StreamWriter(Path.Combine(output, block.CanonicalId + ".obj"));
                foreach (var p in mesh.Vertices)
                    writer.WriteLine(System.FormattableString.Invariant($"v {p.x-5} {p.y-5} {p.z-5}"));
                foreach (var uv in mesh.Uvs)
                    writer.WriteLine(System.FormattableString.Invariant($"vt {uv.x} {uv.y}"));
                var triangles = mesh.Triangles.Concat(mesh.CutoutTriangles ?? Enumerable.Empty<int>())
                    .Concat(mesh.PlantTriangles ?? Enumerable.Empty<int>()).Concat(mesh.PlantDetail ?? Enumerable.Empty<int>()).ToArray();
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int x = triangles[i]+1, y = triangles[i+1]+1, z = triangles[i+2]+1;
                    writer.WriteLine($"f {x}/{x} {y}/{y} {z}/{z}");
                }
            }
        }
        [Test]
        public void RenderGroveLightingAndSnowForReview()
        {
            string folder = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_MESH_REVIEW");
            if (string.IsNullOrEmpty(folder) || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                return;
            Directory.CreateDirectory(folder);

            var registry = BlockRegistry.CreateDefault();
            var scene = new PreviewRenderUtility();
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            var mesh = new Mesh();
            var caps = new Mesh();
            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseChunkAtlas.mat");
            var solid = BlockVisualAtlas.CreateMaterial(source);
            var glass = BlockVisualAtlas.CreateGlassMaterial(source, null, "grove");
            var leaves = BlockVisualAtlas.CreateCutoutMaterial(source, null, "grove");
            var previous = RenderTexture.active;
            var capture = new Texture2D(896, 560, TextureFormat.RGB24, false);
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var root = new GameObject("Weather and fixture study");
                scene.AddSingleGO(root);
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                root.AddComponent<MeshRenderer>().sharedMaterials = new[] { solid, leaves };
                var overlay = new GameObject("Passable layer");
                overlay.transform.SetParent(root.transform, false);
                overlay.AddComponent<MeshFilter>().sharedMesh = caps;
                overlay.AddComponent<MeshRenderer>().sharedMaterial = leaves;
                scene.camera.orthographic = true;
                scene.camera.nearClipPlane = .05f;
                scene.camera.farClipPlane = 40f;
                scene.camera.clearFlags = CameraClearFlags.SolidColor;
                scene.camera.backgroundColor = new Color(.18f, .28f, .33f);
                scene.camera.transform.rotation = Quaternion.Euler(23, -28, 0);
                scene.camera.transform.position = new Vector3(5.5f, 2.6f, 5.5f) - scene.camera.transform.forward * 10;
                scene.lights[0].transform.rotation = Quaternion.Euler(55, 28, 0);
                scene.lights[1].intensity = .22f;
                scene.ambientColor = Color.gray;
                var anchor = new BlockPosition(5, 2, 5);
                var lampObject = new GameObject("Light source");
                lampObject.transform.SetParent(root.transform);
                var lamp = lampObject.AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.transform.position = GlowwickLightManager.GetLightPosition(anchor);
                foreach (var id in new[] { BlockRegistry.Campfire, BlockRegistry.Glowwick, BlockRegistry.LumenLamp, BlockRegistry.Lantern, BlockRegistry.EverlightLantern,
                    BlockRegistry.SparkFlare, BlockRegistry.PantryJar, BlockRegistry.ReedBasket,
                    BlockRegistry.Berrybush, BlockRegistry.Berrybush_S1, BlockRegistry.Berrybush_S2,
                    BlockRegistry.Berrybush_S3, BlockRegistry.Berrybush_S4, BlockRegistry.Berrybush_S5,
                    BlockRegistry.WildflowerCluster, BlockRegistry.MeadowTuft, BlockRegistry.LanternPost,
                    BlockRegistry.Air, BlockRegistry.SnowDust, BlockRegistry.SnowCover, BlockRegistry.SnowDrift })
                // Compare the same foundation, exposure and camera. First render
                // a bare lantern, then a post and all the settlement mounts.
                for (int mount = id == BlockRegistry.LanternPost ? -1 : 0;
                    mount <= (id == BlockRegistry.LanternPost ? 5 : 0); mount++)
                {
                    string image = registry.Get(id).CanonicalId;
                    var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 1);
                    bool canopy = id == BlockRegistry.Air || BlockRegistry.SnowDepth(id) > 0;
                    bool portable = LightSources.Get(id).Portable;
                    scene.camera.orthographicSize = canopy ? 2.65f : id == BlockRegistry.Glowwick ? .40f :
                        id == BlockRegistry.LumenLamp ? .49f : portable ? .25f : 1.15f;
                    scene.camera.transform.rotation = Quaternion.Euler(canopy ? 22 : portable ? 16 : 33, -28, 0);
                    scene.camera.transform.position = new Vector3(5.5f, canopy ? 3f : LightSources.IsFixture(id) ? 2 + .5f * LightSources.Get(id).Height : 2.4f, 5.5f)
                        - scene.camera.transform.forward * 10;
                    for (int x = 2; x < 9; ++x)
                    for (int z = 2; z < 9; ++z)
                    {
                        world.SetBlock(new BlockPosition(x, 1, z), canopy ? BlockRegistry.MeadowTurf : BlockRegistry.WorkPlank, false);
                        if (canopy)
                        {
                            bool crown = x >= 4 && x <= 6 && z >= 5 && z <= 7;
                            if (crown)
                                world.SetBlock(new BlockPosition(x, 3, z), BlockRegistry.Leafmoss, false);
                            world.SetBlock(new BlockPosition(x, crown ? 4 : 2, z), id, false);
                        }
                    }
                    if (canopy)
                        world.SetBlock(new BlockPosition(5, 2, 6), BlockRegistry.BranchwoodLog, false);
                    else
                        world.SetBlock(anchor, id, false);

                    if (id == BlockRegistry.LanternPost)
                    {
                        var above = anchor + new BlockPosition(0, 1, 0);
                        if (mount == -1)
                        {
                            image = "reference_ground_lantern";
                            world.SetBlock(anchor, BlockRegistry.Lantern, false);
                        }
                        else if (mount == 0)
                            world.SetBlock(above, BlockRegistry.Lantern, false);
                        else
                        {
                            image = "lumen_" + new[] { "market", "village", "kiln", "dock", "lodge" }[mount - 1];
                            if (mount == 5)
                            {
                                world.SetBlock(anchor, BlockRegistry.Air, false);
                                for (int y = 0; y < 3; y++)
                                    world.SetBlock(anchor + new BlockPosition(0, y, 1), BlockRegistry.WorkPlank, false);
                            }
                            else
                                world.SetBlock(anchor, BlockRegistry.LanternPost, false,
                                    LightSources.Generated | ((mount - 1) * 2));
                            world.SetBlock(above, BlockRegistry.LumenLamp, false, LightSources.Generated);
                        }
                        scene.camera.orthographicSize = 1.65f;
                        scene.camera.transform.rotation = Quaternion.Euler(18, 64, 0);
                        scene.camera.transform.position = new Vector3(5.5f, 2.95f, 5.5f) - scene.camera.transform.forward * 10;
                    }
                    var data = ChunkMeshBuilder.Build(world, registry, default, out _, out var passable);
                    caps.Clear();
                    if (passable.FaceCount > 0)
                    {
                        caps.SetVertices(passable.Vertices);
                        caps.SetUVs(0, passable.Uvs);
                        caps.SetColors(passable.Colors);
                        caps.SetNormals(passable.Normals);
                        caps.SetTriangles(passable.Triangles, 0);
                    }
                    mesh.Clear();
                    mesh.SetVertices(data.Vertices);
                    mesh.SetUVs(0, data.Uvs);
                    mesh.SetColors(data.Colors);
                    mesh.subMeshCount = 2;
                    mesh.SetTriangles(data.Triangles, 0);
                    mesh.SetTriangles(data.GlassTriangleCount > 0 ? data.GlassTriangles : data.CutoutTriangles, 1);
                    root.GetComponent<MeshRenderer>().sharedMaterials = new[] { solid, data.GlassTriangleCount > 0 ? glass : leaves };
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    lamp.transform.position = new Vector3(5, 2, 5) + VoxelLightSampler.EmitterOffset(world, registry, anchor, id);
                    lamp.enabled = registry.Get(id).EmissiveLight > 0;
                    lamp.range = GlowwickLightManager.GetLightRange(id);
                    lamp.intensity = GlowwickLightManager.GetLightIntensity(id);
                    lamp.color = GlowwickLightManager.LightColorForBlock(id);
                    scene.lights[0].intensity = 1.0f;
                    scene.BeginPreview(new Rect(0, 0, capture.width, capture.height), GUIStyle.none);
                    scene.Render(allowScriptableRenderPipeline: true);
                    var rendered = (RenderTexture)scene.EndPreview();
                    RenderTexture.active = rendered;
                    capture.ReadPixels(new Rect(0, 0, capture.width, capture.height), 0, 0);
                    if (!rendered.sRGB && QualitySettings.activeColorSpace == ColorSpace.Linear)
                        capture.SetPixels(capture.GetPixels().Select(c => c.gamma).ToArray());
                    capture.Apply();
                    RenderTexture.active = previous;
                    File.WriteAllBytes(Path.Combine(folder, image + ".png"), capture.EncodeToPNG());
                    Assert.That(capture.GetPixels32().Distinct().Take(32).Count(), Is.EqualTo(32));
                }
            }
            finally
            {
                RenderTexture.active = previous;
                ShaderUtil.allowAsyncCompilation = asyncCompilation;
                scene.Cleanup();
                foreach (var asset in new UnityEngine.Object[] { mesh, caps, solid, glass, leaves, capture })
                    UnityEngine.Object.DestroyImmediate(asset);
            }
        }
    }
}
