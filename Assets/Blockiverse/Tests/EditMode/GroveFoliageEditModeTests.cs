using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed class GroveFoliageEditModeTests
    {
        static readonly BlockPosition Cell = new(6, 3, 5);

        static VoxelWorld World() => new(new WorldBounds(16, 16, 16), 16, 6401);

        static ChunkMeshData Plant(VoxelWorld world, BlockId id, bool grove = true)
        {
            world.SetBlock(Cell, id, trackChange: false);
            ChunkMeshBuilder.Build(world, B.Default, default, out _, out var plants, grovePlants: grove);
            return plants;
        }

        [Test]
        public void EveryPlantAndGroundCoverHasSolidGeometryWithOpaqueGrovePaintAndOriginalPackArt()
        {
            var world = World();
            var catalog = B.Default.All.Where(d => d.RenderShape is BlockRenderShape.Cross or BlockRenderShape.Decal);
            var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(atlas.LoadImage(File.ReadAllBytes(BlockVisualAtlas.AuthoredAtlasPath)), Is.True);
                int count = 0;
                foreach (var def in catalog)
                {
                    count++;
                    var label = def.CanonicalId;
                    var plant = Plant(world, def.Id);
                    int vertices = plant.Vertices.Count;
                    TestContext.WriteLine($"{label}    {vertices} vertices, {plant.TriangleCount} triangles");
                    Assert.That(vertices, Is.InRange(10, 96), label);
                    Assert.That(plant.TriangleCount, Is.InRange(12, 128), label);
                    Assert.That(plant.Normals.Count, Is.EqualTo(vertices), label);
                    Assert.That(plant.Colors.Count, Is.EqualTo(vertices), label);
                    Assert.That(plant.Uvs.Count, Is.EqualTo(vertices), label);
                    Assert.That(plant.Normals.All(n => n.y > 0 && Mathf.Abs(n.magnitude - 1) < .001f), Is.True, label);
                    Assert.That(plant.Vertices.All(p => p.y >= Cell.Y && p.y <= Cell.Y + 1.001f), Is.True, label);
                    Assert.That(plant.Vertices.Max(p => p.y) - plant.Vertices.Min(p => p.y), Is.GreaterThan(.01f), label);
                    foreach (var uv in plant.Uvs.Distinct())
                    {
                        var paint = atlas.GetPixel((int)(uv.x * atlas.width), (int)(uv.y * atlas.height));
                        Assert.That(paint.a, Is.GreaterThan(.9f), label);
                    }
                    // Every component encloses volume. A pair of crossed sheets fails this check.
                    double volume = 0;
                    var origin = new Vector3(Cell.X + .5f, Cell.Y, Cell.Z + .5f);
                    for (int t = 0; t < plant.Triangles.Count; t += 3)
                    {
                        Vector3 a = plant.Vertices[plant.Triangles[t]] - origin;
                        Vector3 b = plant.Vertices[plant.Triangles[t + 1]] - origin;
                        Vector3 c = plant.Vertices[plant.Triangles[t + 2]] - origin;
                        Assert.That(Vector3.Cross(b - a, c - a).sqrMagnitude, Is.GreaterThan(1e-14f), label);
                        volume += Vector3.Dot(a, Vector3.Cross(b, c)) / 6;
                    }
                    Assert.That(volume, Is.GreaterThan(1e-6), label);
                    var original = Plant(world, def.Id, false);
                    int faces = def.RenderShape == BlockRenderShape.Decal ? 1 : ChunkMeshBuilder.CrossQuadsPerBlock;
                    Assert.That(original.Vertices.Count, Is.EqualTo(faces * 4), label);
                    Assert.That(original.TriangleCount, Is.EqualTo(faces * 2), label);
                    Assert.That(original.Uvs.Distinct().Count(), Is.EqualTo(4), label);
                }
                Assert.That(count, Is.EqualTo(30));
            }
            finally { Object.DestroyImmediate(atlas); }
        }

        [Test]
        public void EveryGrowthStageAdvancesTheSilhouetteAtTheSameRoot()
        {
            var world = World();
            world.SetBlock(new BlockPosition(Cell.X, Cell.Y - 1, Cell.Z), B.TendedSoil);
            Check(B.GrainStalk, B.GrainStalk_S1, B.GrainStalk_S2, B.GrainStalk_S3, B.GrainStalk_S4);
            Check(B.Berrybush, B.Berrybush_S1, B.Berrybush_S2, B.Berrybush_S3, B.Berrybush_S4, B.Berrybush_S5);
            Check(B.Reedgrass, B.Reedgrass_S1, B.Reedgrass_S2, B.Reedgrass_S3);
            Check(B.Sapling, B.Sapling_S1, B.Sapling_S2);

            void Check(params BlockId[] chain)
            {
                float previous = Cell.Y;
                Vector3? root = null;
                foreach (var id in chain)
                {
                    var mesh = Plant(world, id);
                    float current = mesh.Vertices.Max(p => p.y);
                    Assert.That(current, Is.GreaterThan(previous), B.Default.Get(id).CanonicalId);
                    var foot = (mesh.Vertices[0] + mesh.Vertices[2] + mesh.Vertices[4]) / 3f;
                    if (root.HasValue) Assert.That(Vector3.Distance(root.Value, foot), Is.LessThan(.00001f));
                    root = foot;
                    previous = current;
                }
            }
        }

        [Test]
        public void PlantAndGroundCoverTargetsRemainIdenticalAcrossPacksAtEveryStage()
        {
            var world = World();
            int i = 0;
            foreach (var def in B.Default.All)
            {
                if (def.RenderShape is not (BlockRenderShape.Cross or BlockRenderShape.Decal)) continue;
                world.SetBlock(new BlockPosition(2 + i % 10, 3, 2 + i / 10), def.Id, trackChange: false);
                i++;
            }
            var root = new GameObject("Plant interaction envelopes");
            try
            {
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseChunkAtlas.mat");
                Mesh Targets(string pack)
                {
                    var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AtlasPathForTextureSet(pack));
                    renderer.Configure(world, B.Default, material, -1, atlas, pack);
                    return root.GetComponentsInChildren<MeshCollider>().Single(c => c.name == "Foliage").sharedMesh;
                }

                var enhanced = Targets(BlockTextureSetIds.Enhanced);
                var vertices = enhanced.vertices;
                var triangles = enhanced.triangles;
                Assert.That(vertices.Length, Is.EqualTo(27 * 8 + 3 * 4));
                var grove = Targets(BlockTextureSetIds.Grove);
                Assert.That(grove.vertices, Is.EqualTo(vertices));
                Assert.That(grove.triangles, Is.EqualTo(triangles));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ChangingPackKeepsTheWorldAndOnlyQueuesChunksWithFoliage() => VerifyPackSwitch(false);

        [Test]
        public void ChangingPackAlsoRebuildsLightFixturesInChunksWithoutFoliage() => VerifyPackSwitch(true);

        static void VerifyPackSwitch(bool includeLamp)
        {
            var world = new VoxelWorld(new WorldBounds(includeLamp ? 48 : 32, 16, 16), 16, 6401);
            if (includeLamp)
                world.SetBlock(new BlockPosition(38, 1, 3), B.LumenLamp, trackChange: false);
            world.SetBlock(Cell, B.MeadowTuft, trackChange: false);
            world.SetBlock(new BlockPosition(21, 1, 3), B.MeadowTurf, trackChange: false);
            var root = new GameObject("Grove pack switch");
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AuthoredAtlasPath);
            var enhanced = AssetDatabase.LoadAssetAtPath<Texture2D>(
                BlockVisualAtlas.AtlasPathForTextureSet(BlockTextureSetIds.Enhanced));
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseChunkAtlas.mat");
            try
            {
                Assert.That(material, Is.Not.Null);
                Assert.That(atlas, Is.Not.Null);
                Assert.That(enhanced, Is.Not.Null);
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, B.Default, material, -1, atlas, BlockTextureSetIds.Grove);
                var filter = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Foliage");
                var foliage = filter.GetComponent<MeshRenderer>();
                Assert.That(foliage.receiveShadows, Is.True);
                Assert.That(foliage.sharedMaterial.shader.name, Is.EqualTo(BlockVisualAtlas.VoxelLitShaderName));
                Assert.That(foliage.sharedMaterial.IsKeywordEnabled(BlockVisualAtlas.CutoutShaderKeyword), Is.True);
                Assert.That(foliage.sharedMaterial.GetTexture("_BaseMap"), Is.SameAs(atlas));
                var mesh = filter.sharedMesh;
                Assert.That(mesh.lodCount, Is.EqualTo(2));
                Assert.That(mesh.GetLod(0, 0).indexCount, Is.EqualTo(108u));
                Assert.That(mesh.GetLod(0, 1).indexCount, Is.EqualTo(48u));

                Swap(BlockTextureSetIds.Enhanced, 1, 12);
                Swap("pack:community", 0, 12);
                Swap(BlockTextureSetIds.Grove, 1, 36);

                void Swap(string token, int queued, int vertices)
                {
                    var next = token == BlockTextureSetIds.Grove ? atlas : enhanced;
                    Assert.That(renderer.RebindAtlas(next, token), Is.True);
                    Assert.That(foliage.sharedMaterial.GetTexture("_BaseMap"), Is.SameAs(next));
                    Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(includeLamp ? 2 * queued : queued), token);
                    renderer.RebuildDirty();
                    Assert.That(filter.sharedMesh, Is.SameAs(mesh), token);
                    Assert.That(mesh.vertexCount, Is.EqualTo(vertices), token);
                    Assert.That(mesh.lodCount, Is.EqualTo(token == BlockTextureSetIds.Grove ? 2 : 1), token);
                    Assert.That(world.GetBlock(Cell), Is.EqualTo(B.MeadowTuft));
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ReedsShareWarmAndCoolLightSamplesWithTheOtherPacks()
        {
            var world = World();
            var lamp = new BlockPosition(Cell.X + 1, Cell.Y, Cell.Z);
            world.SetBlock(Cell, B.SaltReed);
            foreach (var id in new[] { B.LumenLamp, B.Glowwick })
            {
                world.SetBlock(lamp, id);
                var emitters = new VoxelEmitterIndex(world, B.Default);
                ChunkMeshBuilder.Build(world, B.Default, default, out _, out var flat, emitters: emitters, grovePlants: false);
                var sample = flat.Colors[0];
                Assert.That(sample.g, Is.EqualTo(1f));
                Assert.That(sample.a, Is.InRange(.001f, .999f));
                Assert.That(sample.a < .5f, Is.EqualTo(id == B.LumenLamp));
                ChunkMeshBuilder.Build(world, B.Default, default, out _, out var solid, emitters: emitters);
                Assert.That(solid.Colors.All(c => c.Equals(sample)), Is.True);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EveryGroveStageAndGroundItemKeepsItsLightAtBothDetailLevels(bool cool)
        {
            var world = World();
            var catalog = B.Default.All.Where(d => d.RenderShape is BlockRenderShape.Cross or BlockRenderShape.Decal)
                .ToArray();
            Assert.That(catalog.Count(d => d.RenderShape == BlockRenderShape.Cross), Is.EqualTo(27));
            Assert.That(catalog.Count(d => d.RenderShape == BlockRenderShape.Decal), Is.EqualTo(3));
            // Space centres at least two cells apart so a rotated blade cannot be
            // mistaken for its neighbour. Every model has a lamp one cell east.
            var centres = new Vector2[catalog.Length];
            for (int i = 0; i < catalog.Length; ++i)
            {
                int x = 1 + i % 6 * 2, z = 1 + i / 6 * 3;
                centres[i] = new Vector2(x + .5f, z + .5f);
                world.SetBlock(new BlockPosition(x, 3, z), catalog[i].Id, trackChange: false);
                world.SetBlock(new BlockPosition(x + 1, 3, z), cool ? B.LumenLamp : B.Glowwick, trackChange: false);
            }

            var root = new GameObject("Grove illuminated catalogue");
            try
            {
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseChunkAtlas.mat");
                var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AuthoredAtlasPath);
                renderer.Configure(world, B.Default, material, -1, atlas, BlockTextureSetIds.Grove);
                var mesh = root.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Foliage").sharedMesh;
                Assert.That(mesh.lodCount, Is.EqualTo(2));
                var vertices = mesh.vertices;
                var colors = mesh.colors;
                var indices = mesh.GetIndices(0);
                Assert.That(colors.Length, Is.EqualTo(vertices.Length));
                for (int lod = 0; lod < 2; ++lod)
                {
                    // Both draw ranges begin at zero. The reduced range must
                    // retain a lit primary silhouette for every individual model.
                    int count = (int)mesh.GetLod(0, lod).indexCount;
                    Assert.That(count, Is.InRange(3, indices.Length));
                    for (int i = 0; i < centres.Length; ++i)
                    {
                        bool visible = indices.Take(count).Any(index =>
                        {
                            var p = vertices[index];
                            return (new Vector2(p.x, p.z) - centres[i]).sqrMagnitude < .75f * .75f;
                        });
                        Assert.That(visible, Is.True, $"{catalog[i].CanonicalId} missing at LOD {lod}");
                    }
                }
                Assert.That(colors.All(c => c.g == 1f && c.a > 0f && c.a < 1f && (c.a < .5f) == cool), Is.True,
                    "Every vertex must retain direct reach and the correct warm or cool light pool.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void WorkerSnapshotsPreserveLightAndGeometryAcrossPackChanges()
        {
            var world = World();
            world.SetBlock(Cell, B.WildflowerCluster);
            world.SetBlock(new BlockPosition(Cell.X, Cell.Y + 1, Cell.Z), B.BranchwoodLog);
            var sky = new VoxelSkyLightMap(world, B.Default);
            var lamps = new VoxelEmitterIndex(world, B.Default);
            var work = new ChunkMeshWork(world, B.Default, sky, lamps);
            foreach (bool grove in new[] { true, false, true })
            {
                ChunkMeshBuilder.Build(world, B.Default, default, out _, out var live, sky, lamps, grovePlants: grove);
                work.Take(default, grovePlants: grove);
                try
                {
                    Task.Run(work.Run).GetAwaiter().GetResult();
                    Assert.That(work.Foliage.Vertices, Is.EqualTo(live.Vertices));
                    Assert.That(work.Foliage.Triangles, Is.EqualTo(live.Triangles));
                    Assert.That(work.Foliage.Colors, Is.EqualTo(live.Colors));
                    Assert.That(work.Foliage.Uvs, Is.EqualTo(live.Uvs));
                    Assert.That(work.Foliage.Normals, Is.EqualTo(live.Normals));
                    Assert.That(live.Colors.Select(v => v.r).Distinct().Count(), Is.EqualTo(1));
                    Assert.That(live.Colors[0].r, Is.LessThan(1f));
                    Assert.That(live.Vertices.Count, Is.EqualTo(grove ? 96 : 12));
                }
                finally { work.Release(); }
            }
        }
    }
}
