using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class PlantModelEditModeTests
    {
        const string Sources = "Assets/Blockiverse/Art/Models/Flora";

        static IEnumerable<BlockDefinition> Plants => BlockRegistry.Default.All.Where(PlantModels.IsPlant);

        [Test]
        public void EveryWildPlantAndGardenStageHasItsOwnModelFile()
        {
            PlantModels.EnsureLoaded();
            var wanted = new HashSet<string>();
            foreach (var plant in Plants)
            {
                Assert.That(PlantModels.For(plant.Id), Is.Not.Null, plant.CanonicalId);
                wanted.Add(plant.CanonicalId);
            }
            foreach (GardenKind kind in Enum.GetValues(typeof(GardenKind)))
            {
                if (kind == GardenKind.None) continue;
                var bed = GardenCatalog.Get(kind);
                bool grows = bed.Group != GardenGroup.Deposit && !bed.Decoration;
                for (int stage = 0; stage < PlantModels.GardenStages; stage++)
                {
                    string id = PlantModels.GardenId(kind, stage);
                    Assert.That(PlantModels.ForGarden(kind, stage)?.Id, Is.EqualTo(grows ? id : null), id);
                    if (grows) wanted.Add(id);
                }
            }
            Assert.That(PlantModels.All.Select(m => m.Id), Is.EquivalentTo(wanted));
            var files = Directory.GetFiles(Sources, "*.obj", SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension);
            Assert.That(files, Is.EquivalentTo(wanted), "Run scripts/art/flora/build.py.");
        }

        [Test]
        public void ModelsStandOnTheGroundAndStayWithinTheirBlock()
        {
            foreach (var model in PlantModels.All)
            {
                bool garden = model.Id.StartsWith("garden_");
                Assert.That(model.Vertices.Min(p => p.y), Is.InRange(0f, .03f), model.Id);
                Assert.That(model.Height, Is.InRange(.03f, garden ? 2.7f : 1f), model.Id);
                Assert.That(model.Vertices.Max(p => new Vector2(p.x, p.z).magnitude), Is.LessThanOrEqualTo(.501f), model.Id);
                Assert.That(model.Normals.All(n => n.y > 0f && Mathf.Abs(n.magnitude - 1f) < .01f), Is.True,
                    model.Id + ": leaves lean to the sky, or they turn black under it.");
                Assert.That(model.CoreCount, Is.InRange(3, model.Indices.Length), model.Id);
            }
        }

        [Test]
        public void EveryStageOfGrowthLooksDifferentAndDoesNotShrink()
        {
            void Grows(params string[] ids)
            {
                var stages = ids.Select(id => PlantModels.All.Single(m => m.Id == id)).ToArray();
                for (int i = 1; i < stages.Length; i++)
                {
                    Assert.That(stages[i].Height, Is.GreaterThanOrEqualTo(stages[i - 1].Height), ids[i]);
                    Assert.That(stages[i].Indices.Length, Is.GreaterThan(stages[i - 1].Indices.Length), ids[i]);
                }
            }
            Grows("berrybush", "berrybush_s1", "berrybush_s2", "berrybush_s3", "berrybush_s4", "berrybush_s5");
            Grows("grain_stalk", "grain_stalk_s1", "grain_stalk_s2", "grain_stalk_s3", "grain_stalk_s4");
            Grows("reedgrass", "reedgrass_s1", "reedgrass_s2", "reedgrass_s3");
            Grows("sapling", "sapling_s1", "sapling_s2");
            foreach (var id in PlantModels.All.Select(m => m.Id).Where(id => id.StartsWith("garden_") && id.EndsWith("_s0")))
                Grows(Enumerable.Range(0, PlantModels.GardenStages).Select(s => id[..^1] + s).ToArray());
        }

        [Test]
        public void HarvestableBerriesRemainVisibleAtBothDetailLevels()
        {
            // The append-only palette in scripts/art/flora/kit.py assigns
            // row 13 of 64 to berries. UVs run upward from the bottom.
            const int berryRow = 13;
            for (int stage = 0; stage <= 5; stage++)
            {
                string id = stage == 0 ? "berrybush" : $"berrybush_s{stage}";
                var model = PlantModels.All.Single(m => m.Id == id);
                bool Berry(ushort index) => Mathf.FloorToInt((1f - model.Uvs[index].y) * 64f) == berryRow;
                Assert.That(model.Indices.Any(Berry), Is.EqualTo(stage > 0), $"{id} near");
                Assert.That(model.Indices.Take(model.CoreCount).Any(Berry), Is.EqualTo(stage > 0), $"{id} far");
            }
        }

        [Test]
        public void ChunksPlaceTheModelInItsCellAndLeaveOutFinePartsFromAfar()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);
            foreach (var plant in Plants)
            {
                var cell = new BlockPosition(5, 5, 5);
                world.SetBlock(cell, plant.Id, trackChange: false);
                ChunkMeshBuilder.Build(world, BlockRegistry.Default, default, out _, out ChunkMeshData data);
                var model = PlantModels.For(plant.Id);
                Assert.That(data.Vertices.Count, Is.EqualTo(model.Vertices.Length), plant.CanonicalId);
                Assert.That(data.Normals.Count, Is.EqualTo(data.Vertices.Count));
                Assert.That(data.Colors.Count, Is.EqualTo(data.Vertices.Count));
                Assert.That(data.Uvs, Is.EqualTo(model.Uvs));
                Assert.That(data.PlantTriangles.Count, Is.EqualTo(model.CoreCount));
                Assert.That(data.PlantDetail.Count, Is.EqualTo(model.Indices.Length - model.CoreCount));
                // VoxelWorldRenderer.Visibility allows for tips an eighth of a block into the next cell.
                foreach (var p in data.Vertices)
                {
                    Assert.That(p.x, Is.InRange(5 - .125f, 6 + .125f), plant.CanonicalId);
                    Assert.That(p.z, Is.InRange(5 - .125f, 6 + .125f), plant.CanonicalId);
                    Assert.That(p.y, Is.InRange(5f, 6f), plant.CanonicalId);
                }
            }
        }

        [Test]
        public void PlantsAndSnowShareOneMeshWithTwoLevelsOfDetail()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);
            world.SetBlock(new BlockPosition(3, 2, 3), BlockRegistry.MeadowTuft, trackChange: false);
            var root = new GameObject("Plant levels");
            Texture2D atlas = null;
            Material material = null;
            try
            {
                material = ChunkRenderingEditModeTests.CreateBlockAtlasMaterial(out atlas);
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, BlockRegistry.Default, material, -1);
                var plants = root.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Foliage");
                var mesh = plants.GetComponent<MeshFilter>().sharedMesh;
                var model = PlantModels.For(BlockRegistry.MeadowTuft);
                Assert.That(mesh.subMeshCount, Is.EqualTo(1));
                Assert.That(mesh.lodCount, Is.EqualTo(2));
                Assert.That(mesh.GetLod(0, 0).indexCount, Is.EqualTo(model.Indices.Length));
                Assert.That(mesh.GetLod(0, 1).indexCount, Is.EqualTo(model.CoreCount));
                Assert.That(plants.sharedMaterials.Select(m => m.name), Is.EqualTo(new[] { BlockVisualAtlas.PlantMaterialName }));
                Assert.That(plants.sharedMaterial.GetTexture("_BaseMap"), Is.SameAs(PlantModels.Palette));

                world.SetBlock(new BlockPosition(6, 2, 3), BlockRegistry.SnowCover);
                renderer.RebuildDirty();
                Assert.That(mesh.subMeshCount, Is.EqualTo(2));
                Assert.That(plants.sharedMaterials.Select(m => m.name),
                    Is.EqualTo(new[] { BlockVisualAtlas.CutoutMaterialName, BlockVisualAtlas.PlantMaterialName }));

                Assert.That(mesh.GetLod(0, 0).indexCount, Is.Positive);
                Assert.That(mesh.GetLod(0, 1).indexCount, Is.EqualTo(mesh.GetLod(0, 0).indexCount));
                Assert.That(mesh.GetLod(1, 0).indexCount, Is.EqualTo(model.Indices.Length));
                Assert.That(mesh.GetLod(1, 1).indexCount, Is.EqualTo(model.CoreCount));

                world.SetBlock(new BlockPosition(3, 2, 3), BlockRegistry.Air);
                renderer.RebuildDirty();
                Assert.That(mesh.subMeshCount, Is.EqualTo(1));
                Assert.That(plants.sharedMaterials.Select(m => m.name), Is.EqualTo(new[] { BlockVisualAtlas.CutoutMaterialName }));
                Assert.That(mesh.lodCount, Is.EqualTo(1));

                world.SetBlock(new BlockPosition(6, 2, 3), BlockRegistry.Air);
                world.SetBlock(new BlockPosition(3, 2, 3), BlockRegistry.MeadowTuft);
                renderer.RebuildDirty();
                Assert.That(mesh.lodCount, Is.EqualTo(2));
                Assert.That(mesh.bounds.size.y, Is.GreaterThan(.5f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(atlas);
            }
        }
    }
}
