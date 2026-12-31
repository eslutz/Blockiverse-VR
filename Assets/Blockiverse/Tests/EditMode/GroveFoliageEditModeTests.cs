using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Survival;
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
        public void EveryPlantAndGroundCoverHasAuthoredGeometryWithOpaqueGrovePaintAndOriginalPackArt()
        {
            var world = World();
            var catalog = B.Default.All.Where(d => d.RenderShape is BlockRenderShape.Cross or BlockRenderShape.Decal);
            var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false, linear: true);
            try
            {
                Assert.That(atlas.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(PlantModels.Palette))), Is.True);
                int count = 0;
                foreach (var def in catalog)
                {
                    count++;
                    var label = def.CanonicalId;
                    var plant = Plant(world, def.Id);
                    int vertices = plant.Vertices.Count;
                    var model = PlantModels.For(def.Id);
                    Assert.That(model, Is.Not.Null, label);
                    TestContext.WriteLine($"{label}    {vertices} vertices, {plant.PlantTriangleCount} triangles");
                    Assert.That(vertices, Is.EqualTo(model.Vertices.Length).And.GreaterThan(12), label);
                    Assert.That(plant.TriangleCount, Is.Zero, label);
                    Assert.That(plant.PlantTriangleCount, Is.EqualTo(model.Indices.Length / 3), label);
                    Assert.That(plant.Normals.Count, Is.EqualTo(vertices), label);
                    Assert.That(plant.Colors.Count, Is.EqualTo(vertices), label);
                    Assert.That(plant.Uvs.Count, Is.EqualTo(vertices), label);
                    Assert.That(plant.Normals.All(n => n.y > 0 && Mathf.Abs(n.magnitude - 1) < .001f), Is.True, label);
                    Assert.That(plant.Vertices.All(p => p.y >= Cell.Y && p.y <= Cell.Y + 1.001f), Is.True, label);
                    Assert.That(plant.Vertices.Max(p => p.y) - plant.Vertices.Min(p => p.y), Is.GreaterThan(.01f), label);
                    for (int i = 0; i < vertices; ++i)
                    {
                        var uv = plant.Uvs[i];
                        Color32 paint = atlas.GetPixel((int)(uv.x * atlas.width), (int)(uv.y * atlas.height));
                        if (paint.a != 255 || !paint.Equals(model.Colors[i]))
                            Assert.Fail($"{label} vertex {i} must use its packed opaque palette pigment.");
                    }
                    // Fine leaves can be individual sheets. Check the complete
                    // authored topology and reject any collapsed triangles.
                    var indices = plant.PlantTriangles.Concat(plant.PlantDetail).ToArray();
                    Assert.That(indices.SequenceEqual(model.Indices.Select(i => (int)i)), Is.True, label);
                    for (int t = 0; t < indices.Length; t += 3)
                    {
                        Vector3 a = plant.Vertices[indices[t]];
                        Vector3 b = plant.Vertices[indices[t + 1]];
                        Vector3 c = plant.Vertices[indices[t + 2]];
                        if (Vector3.Cross(b - a, c - a).sqrMagnitude <= 1e-14f)
                            Assert.Fail($"{label} triangle {t / 3} collapsed.");
                    }
                    var original = Plant(world, def.Id, false);
                    Assert.That(original.PlantTriangleCount, Is.Zero, label);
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
                uint hash = DeterministicHash.Hash(0, Cell.X, Cell.Y, Cell.Z, salt: 7717);
                float size = ((hash >> 10) & 255u) / 255f;
                float yaw = (hash & 1023u) / 1024f * 2f * Mathf.PI;
                float wide = Mathf.Lerp(.9f, 1f, size);
                var root = new Vector3(Cell.X + .5f + (((hash >> 18) & 63u) / 63f - .5f) * .24f,
                    Cell.Y, Cell.Z + .5f + (((hash >> 24) & 63u) / 63f - .5f) * .24f);
                foreach (var id in chain)
                {
                    var mesh = Plant(world, id);
                    float current = mesh.Vertices.Max(p => p.y);
                    Assert.That(current, Is.GreaterThan(previous), B.Default.Get(id).CanonicalId);
                    var model = PlantModels.For(id);
                    for (int i = 0; i < model.Vertices.Length; i++)
                    {
                        Vector3 q = model.Vertices[i];
                        var delta = new Vector3((q.x * Mathf.Cos(yaw) + q.z * Mathf.Sin(yaw)) * wide,
                            q.y * Mathf.Lerp(.8f, 1f, size), (q.z * Mathf.Cos(yaw) - q.x * Mathf.Sin(yaw)) * wide);
                        if (Vector3.Distance(mesh.Vertices[i] - delta, root) >= .00001f)
                            Assert.Fail($"{model.Id} vertex {i} moved away from the common root.");
                    }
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
                Assert.That(foliage.sharedMaterial.IsKeywordEnabled(BlockVisualAtlas.CutoutShaderKeyword), Is.False);
                Assert.That(foliage.sharedMaterial.GetTexture("_BaseMap"), Is.SameAs(PlantModels.Palette));
                var tuft = PlantModels.For(B.MeadowTuft);
                var mesh = filter.sharedMesh;
                Assert.That(mesh.lodCount, Is.EqualTo(2));
                Assert.That(mesh.GetLod(0, 0).indexCount, Is.EqualTo(tuft.Indices.Length));
                Assert.That(mesh.GetLod(0, 1).indexCount, Is.EqualTo(tuft.CoreCount));

                Swap(BlockTextureSetIds.Enhanced, 1, 12);
                Swap("pack:community", 0, 12);
                Swap(BlockTextureSetIds.Grove, 1, tuft.Vertices.Length);

                void Swap(string token, int queued, int vertices)
                {
                    var next = token == BlockTextureSetIds.Grove ? atlas : enhanced;
                    Assert.That(renderer.RebindAtlas(next, token), Is.True);
                    Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(includeLamp ? 2 * queued : queued), token);
                    renderer.RebuildDirty();
                    bool isGrove = token == BlockTextureSetIds.Grove;
                    Assert.That(foliage.sharedMaterial.GetTexture("_BaseMap"), Is.SameAs(isGrove ? PlantModels.Palette : next));
                    Assert.That(foliage.sharedMaterial.IsKeywordEnabled(BlockVisualAtlas.CutoutShaderKeyword), Is.EqualTo(!isGrove));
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
                Assert.That(colors.Length, Is.EqualTo(vertices.Length));
                for (int lod = 0; lod < 2; ++lod)
                {
                    var indices = mesh.GetIndices(0, lod, true);
                    Assert.That(indices.Length, Is.EqualTo(mesh.GetLod(0, lod).indexCount).And.GreaterThan(0));
                    for (int i = 0; i < centres.Length; ++i)
                    {
                        bool visible = indices.Any(index =>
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
        public void EveryGardenStageUsesItsOwnPigmentAndNormalsWhileDepositsKeepTheirModels()
        {
            foreach (var bed in GardenCatalog.All.Where(d => !d.Decoration))
            {
                int first = bed.Plant ? 0 : GardenCatalog.Mature;
                for (int stage = first; stage <= GardenCatalog.Mature; ++stage)
                {
                    var mesh = GardenPresentation.GroveReviewMesh(bed.Kind, stage);
                    try
                    {
                        var model = PlantModels.ForGarden(bed.Kind, stage);
                        if (!bed.Plant)
                        {
                            Assert.That(model, Is.Null);
                            Assert.That(mesh.vertexCount, Is.GreaterThan(40), bed.Kind.ToString());
                            Assert.That(mesh.colors32.Distinct().Count(), Is.GreaterThan(3), bed.Kind.ToString());
                            continue;
                        }
                        Assert.That(model, Is.Not.Null, bed.Kind.ToString());
                        Assert.That(mesh.vertexCount, Is.EqualTo(model.Vertices.Length), model.Id);
                        Assert.That(mesh.colors32.SequenceEqual(model.Colors), Is.True, model.Id);
                        Assert.That(mesh.normals.All(n => n.y > 0 && Mathf.Abs(n.magnitude - 1) < .001f),
                            Is.True, model.Id);
                        var indices = mesh.triangles;
                        Assert.That(indices.Length, Is.EqualTo(2 * model.Indices.Length), model.Id);
                        for (int i = 0; i < indices.Length; i += 6)
                            if (indices[i] != indices[i + 3] || indices[i + 1] != indices[i + 5] ||
                                indices[i + 2] != indices[i + 4]) Assert.Fail($"Missing back face on {model.Id}.");
                    }
                    finally { Object.DestroyImmediate(mesh); }
                }
            }
        }

        [Test]
        public void ATextureChangeRebuildsExistingGardensWithoutAdvancingGrowth()
        {
            var owner = new GameObject("Garden pack switch");
            Mesh mesh = null;
            try
            {
                var renderer = owner.AddComponent<VoxelWorldRenderer>();
                var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AuthoredAtlasPath);
                var enhanced = AssetDatabase.LoadAssetAtPath<Texture2D>(
                    BlockVisualAtlas.AtlasPathForTextureSet(BlockTextureSetIds.Enhanced));
                var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseChunkAtlas.mat");
                renderer.Configure(World(), B.Default, material, -1, atlas, BlockTextureSetIds.Grove);
                var garden = new GardenPresentation(owner.transform, material);
                mesh = owner.transform.Find("Shore gardens").GetComponent<MeshFilter>().sharedMesh;
                var beds = new[] { new GardenView(Cell, GardenKind.Loomflax, 2, 0, 0, 0) };
                garden.Refresh(7, beds, null);
                var original = mesh.vertices;
                var paint = mesh.colors32;
                Assert.That(paint.SequenceEqual(PlantModels.ForGarden(GardenKind.Loomflax, 2).Colors), Is.True);
                Assert.That(renderer.RebindAtlas(enhanced, BlockTextureSetIds.Enhanced), Is.True);
                garden.Refresh(7, beds, null);
                Assert.That(mesh.vertexCount, Is.GreaterThan(0).And.LessThan(original.Length));
                Assert.That(renderer.RebindAtlas(atlas, BlockTextureSetIds.Grove), Is.True);
                garden.Refresh(7, beds, null);
                Assert.That(mesh.vertices, Is.EqualTo(original));
                Assert.That(mesh.colors32, Is.EqualTo(paint));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(owner);
            }
        }

        [TestCase(GardenKind.ButtonLily)]
        [TestCase(GardenKind.TideKelp)]
        public void WaterDepthAndPassingWildlifeMoveGardenTipsWithoutLiftingRoots(GardenKind kind)
        {
            var owner = new GameObject("Submerged garden");
            Mesh mesh = null;
            try
            {
                var garden = new GardenPresentation(owner.transform, null);
                mesh = owner.GetComponentInChildren<MeshFilter>().sharedMesh;
                var d = GardenCatalog.Get(kind);
                void Refresh(uint revision, int depth, byte flags = 0) =>
                    garden.Refresh(revision, new[] { new GardenView(Cell, kind, GardenCatalog.Mature, (byte)depth, 0, flags) }, null);
                Refresh(1, d.MinDepth);
                float shallow = mesh.vertices.Max(v => v.y);
                Refresh(2, d.MaxDepth);
                var upright = mesh.vertices;
                var paint = mesh.colors32;
                float top = upright.Max(v => v.y);
                Assert.That(top, Is.GreaterThan(shallow + .5f));
                Assert.That(top, Is.LessThan(Cell.Y + 1 + d.MaxDepth + .1f));
                float rootHeight = upright.Min(v => v.y);
                Assert.That(rootHeight, Is.EqualTo(Cell.Y + 1.008f).Within(.00001f));
                int foot = System.Array.FindIndex(upright, p => p.y == rootHeight);
                Assert.That(foot, Is.GreaterThanOrEqualTo(0));
                owner.transform.position = new Vector3(Cell.X + .5f, Cell.Y + 1.3f, Cell.Z + .5f);
                garden.Pass(owner.transform, NpcKind.KelpbackRay, 1);
                garden.Sway(1);
                Assert.That(mesh.vertices[foot], Is.EqualTo(upright[foot]));
                Assert.That(mesh.vertices.Max(v => v.y), Is.LessThan(top));
                for (int i = 2; i < 10; ++i) garden.Sway(i);
                Assert.That(mesh.vertices, Is.EqualTo(upright));
                Refresh(3, d.MaxDepth, 8);
                Assert.That(mesh.vertices, Is.EqualTo(upright));
                Assert.That(mesh.colors32.SequenceEqual(paint), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(owner);
            }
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
                    Assert.That(work.Foliage.PlantTriangles, Is.EqualTo(live.PlantTriangles));
                    Assert.That(work.Foliage.PlantDetail, Is.EqualTo(live.PlantDetail));
                    Assert.That(work.Foliage.Colors, Is.EqualTo(live.Colors));
                    Assert.That(work.Foliage.Uvs, Is.EqualTo(live.Uvs));
                    Assert.That(work.Foliage.Normals, Is.EqualTo(live.Normals));
                    Assert.That(live.Colors.Select(v => v.r).Distinct().Count(), Is.EqualTo(1));
                    Assert.That(live.Colors[0].r, Is.LessThan(1f));
                    Assert.That(live.Vertices.Count, Is.EqualTo(grove ? PlantModels.For(B.WildflowerCluster).Vertices.Length : 12));
                }
                finally { work.Release(); }
            }
        }
    }
}
