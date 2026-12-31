using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEditor;
using UnityEngine;

namespace Blockiverse.Editor
{
    // Batch entry point for the mesh viewer. Preserve world scale and triangle
    // winding so each growth stage can be viewed from the same camera.
    public static class GroveReviewExport
    {
        const string Output = "TestResults/Unity/GroveReview.json";

        [Serializable] sealed class Catalog
        {
            public List<Item> items = new();
        }

        [Serializable] sealed class Item
        {
            public string id, name, group;
            public List<Shape> stages = new();
        }

        [Serializable] sealed class Shape
        {
            public int stage;
            public float[] v;
            public int[] t, c;
        }

        public static void Export()
        {
            var catalog = new Catalog();
            var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false, linear: true);
            try
            {
                if (!atlas.LoadImage(File.ReadAllBytes(BlockVisualAtlas.AuthoredAtlasPath)))
                    throw new InvalidDataException("Could not decode the Grove atlas.");
                ExportFoliage(catalog, atlas);
            }
            finally { UnityEngine.Object.DestroyImmediate(atlas); }

            foreach (var definition in GardenCatalog.All)
            {
                if (definition.Decoration) continue;
                string label = ObjectNames.NicifyVariableName(definition.Kind.ToString());
                var item = new Item
                {
                    id = "garden_" + label.Replace(' ', '_').ToLowerInvariant(),
                    name = definition.Plant ? label : ItemRegistry.Default.Get(definition.Product).Name,
                    group = definition.Plant ? "Crops" : "Deposits"
                };
                int first = definition.Plant ? 0 : GardenCatalog.Mature;
                for (int stage = first; stage <= GardenCatalog.Mature; stage++)
                {
                    var mesh = GardenPresentation.GroveReviewMesh(definition.Kind, stage);
                    try
                    {
                        AddShape(item, stage, mesh.vertices, Vector3.zero, mesh.triangles, mesh.colors32);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(mesh); }
                }
                catalog.items.Add(item);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            File.WriteAllText(Output, JsonUtility.ToJson(catalog) + "\n");
            Debug.Log($"Exported {catalog.items.Count} Grove items and {catalog.items.Sum(x => x.stages.Count)} meshes to {Output}.");
        }

        static (string id, int stage) Family(string id)
        {
            int suffix = id.LastIndexOf("_s", StringComparison.Ordinal);
            if (suffix > 0 && int.TryParse(id.Substring(suffix + 2), out int stage))
                return (id.Substring(0, suffix), stage);
            return (id, 0);
        }

        static void ExportFoliage(Catalog catalog, Texture2D atlas)
        {
            var cell = new BlockPosition(6, 3, 5);
            var origin = new Vector3(cell.X + .5f, cell.Y, cell.Z + .5f);
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var families = BlockRegistry.Default.All
                .Where(b => b.RenderShape is BlockRenderShape.Cross or BlockRenderShape.Decal)
                .GroupBy(b => Family(b.CanonicalId).id);
            foreach (var family in families)
            {
                var root = family.Single(b => b.CanonicalId == family.Key);
                var item = new Item
                {
                    id = root.CanonicalId, name = root.Name,
                    group = root.RenderShape == BlockRenderShape.Decal ? "Ground finds" : "Wild plants"
                };
                foreach (var block in family.OrderBy(b => Family(b.CanonicalId).stage))
                {
                    world.SetBlock(cell, block.Id, trackChange: false);
                    ChunkMeshBuilder.Build(world, BlockRegistry.Default, default, out _, out var plants, grovePlants: true);
                    // Voxel vertex colors encode lighting. The actual paint is
                    // the sRGB texel selected by each vertex in the Grove atlas.
                    var paint = new Color32[plants.Uvs.Count];
                    for (int i = 0; i < paint.Length; i++)
                    {
                        Vector2 uv = plants.Uvs[i];
                        paint[i] = atlas.GetPixel((int)(uv.x * atlas.width), (int)(uv.y * atlas.height));
                    }
                    AddShape(item, Family(block.CanonicalId).stage, plants.Vertices, origin,
                        plants.Triangles.ToArray(), paint);
                }
                catalog.items.Add(item);
            }
        }

        static void AddShape(Item item, int stage, IReadOnlyList<Vector3> vertices,
            Vector3 origin, int[] triangles, Color32[] paint)
        {
            if (vertices.Count == 0 || vertices.Count != paint.Length || triangles.Length == 0 ||
                triangles.Length % 3 != 0 || triangles.Any(index => (uint)index >= vertices.Count))
                throw new InvalidDataException($"Invalid Grove geometry for {item.id} stage {stage}.");
            var points = new float[vertices.Count * 3];
            var colors = new int[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 p = vertices[i] - origin;
                for (int axis = 0; axis < 3; axis++)
                    points[3 * i + axis] = Mathf.Round(p[axis] * 10000f) / 10000f;
                Color32 color = paint[i];
                colors[i] = (color.r << 16) | (color.g << 8) | color.b;
            }
            item.stages.Add(new Shape { stage = stage, v = points, t = triangles, c = colors });
        }
    }
}
