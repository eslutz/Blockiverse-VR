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
    public static class BlockInventoryArt
    {
        const int Size = 64;
        const int Resolution = Size * 2;
        static readonly Vector3 Eye = new Vector3(1f, .77f, -1.25f).normalized;
        static readonly Vector3 Right = Vector3.Cross(Eye, Vector3.up).normalized;
        static readonly Vector3 Up = Vector3.Cross(Right, Eye);
        static readonly Vector3 Light = new Vector3(-.36f, .88f, -.52f).normalized;

        public static bool UsesBlockGeometry(ItemDefinition item) => HeldItemGeometry.UsesBlockGeometry(item);

        [MenuItem("Blockiverse/Art/Render block inventory icons")]
        public static void Rebuild() => Process(false);

        public static void Verify() => Process(true);

        static bool Furnishing(BlockId id) =>
            Furniture.IsWoodwork(id) || id == BlockRegistry.ToolRack || BlockState.IsStair(id);

        public static void RebuildFurniture()
        {
            Process(false, furnitureOnly: true);
            foreach (var item in ItemRegistry.Default.All.Where(UsesBlockGeometry))
            {
                if (!Furnishing(item.BlockId.Value)) continue;
                string path = $"Assets/Blockiverse/Art/Textures/Items/{item.CanonicalId}.png";
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 16;
                importer.mipmapEnabled = true;
                importer.alphaIsTransparency = true;
                importer.filterMode = FilterMode.Trilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = Size;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            BlockiverseProjectBootstrapper.Run();
        }

        static void Process(bool verify, bool furnitureOnly = false)
        {
            var atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!atlas.LoadImage(File.ReadAllBytes(BlockVisualAtlas.AuthoredAtlasPath)))
                    throw new InvalidDataException("Could not decode the default atlas.");
                Color32[] texels = atlas.GetPixels32();
                foreach (var item in ItemRegistry.Default.All.Where(UsesBlockGeometry))
                {
                    if (furnitureOnly && !Furnishing(item.BlockId.Value)) continue;
                    byte[] png = Render(item.BlockId.Value, texels, atlas.width, atlas.height);
                    string path = $"Assets/Blockiverse/Art/Textures/Items/{item.CanonicalId}.png";
                    if (File.Exists(path) && SamePicture(png, File.ReadAllBytes(path))) continue;
                    if (verify) throw new InvalidDataException($"Block render changed: {path}");
                    File.WriteAllBytes(path, png);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(atlas); }
            if (!verify) AssetDatabase.Refresh();
        }

        // Compares pixels, because PNG compression can differ between editor versions and platforms.
        // One step of rounding per channel is not a different picture.
        static bool SamePicture(byte[] first, byte[] second)
        {
            if (first.SequenceEqual(second)) return true;
            var a = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var b = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!a.LoadImage(first) || !b.LoadImage(second) || a.width != b.width || a.height != b.height) return false;
                return a.GetPixels32().Zip(b.GetPixels32(), (p, q) => p.a == 0 && q.a == 0 ||
                    Math.Abs(p.r - q.r) <= 1 && Math.Abs(p.g - q.g) <= 1 &&
                    Math.Abs(p.b - q.b) <= 1 && Math.Abs(p.a - q.a) <= 1).All(same => same);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(a);
                UnityEngine.Object.DestroyImmediate(b);
            }
        }

        const string PlantPalette = "Assets/Blockiverse/Art/Resources/Flora/flora_palette.png";

        static byte[] Render(BlockId id, Color32[] texels, int width, int height)
        {
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), 4, 1);
            world.ApplyPlayerEdit(new BlockChange(new BlockPosition(1, 1, 1), BlockRegistry.Air, id), false);
            var solid = ChunkMeshBuilder.Build(world, BlockRegistry.Default, default, out _, out var foliage,
                combineFixtureVisuals: true);
            var mesh = solid.Vertices.Count > 0 ? solid : foliage;
            if (mesh.PlantTriangleCount > 0)
            {
                // Plants are coloured by their own palette, not by the block atlas.
                var palette = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    if (!palette.LoadImage(File.ReadAllBytes(PlantPalette)))
                        throw new InvalidDataException("Could not decode the plant palette.");
                    (texels, width, height) = (palette.GetPixels32(), palette.width, palette.height);
                }
                finally { UnityEngine.Object.DestroyImmediate(palette); }
            }
            var projected = mesh.Vertices.Select(p =>
                new Vector3(Vector3.Dot(p, Right), Vector3.Dot(p, Up), Vector3.Dot(p, Eye))).ToArray();
            var bounds = new Bounds(projected[0], Vector3.zero);
            foreach (var p in projected) bounds.Encapsulate(p);
            float scale = Resolution * .88f / Mathf.Max(bounds.size.x, bounds.size.y);
            for (int i = 0; i < projected.Length; i++)
                projected[i] = (projected[i] - bounds.center) * scale + new Vector3(Resolution / 2, Resolution / 2, 0);

            var pixels = new Color32[Resolution * Resolution];
            var depth = Enumerable.Repeat(float.NegativeInfinity, pixels.Length).ToArray();
            void Draw(List<int> indices)
            {
                if (indices == null) return;
                for (int i = 0; i < indices.Count; i += 3)
                {
                    int a = indices[i], b = indices[i+1], c = indices[i+2];
                    Vector3 p = projected[a], e = projected[b] - p, f = projected[c] - p;
                    float det = e.x * f.y - e.y * f.x;
                    if (Mathf.Abs(det) < .001f) continue;
                    var normal = Vector3.Cross(mesh.Vertices[b] - mesh.Vertices[a], mesh.Vertices[c] - mesh.Vertices[a]).normalized;
                    if (Vector3.Dot(normal, Eye) < 0) normal = -normal;
                    float shade = .72f + .37f * Mathf.Max(0f, Vector3.Dot(normal, Light));
                    int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p.x, projected[b].x, projected[c].x)));
                    int maxX = Mathf.Min(Resolution-1, Mathf.CeilToInt(Mathf.Max(p.x, projected[b].x, projected[c].x)));
                    int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p.y, projected[b].y, projected[c].y)));
                    int maxY = Mathf.Min(Resolution-1, Mathf.CeilToInt(Mathf.Max(p.y, projected[b].y, projected[c].y)));
                    for (int y = minY; y <= maxY; y++)
                    for (int x = minX; x <= maxX; x++)
                    {
                        float dx = x + .5f - p.x, dy = y + .5f - p.y;
                        float u = (dx * f.y - dy * f.x) / det, v = (e.x * dy - e.y * dx) / det;
                        if (u < 0 || v < 0 || u + v > 1) continue;
                        int index = y * Resolution + x;
                        float z = p.z + e.z * u + f.z * v;
                        if (z < depth[index]) continue;
                        var uv = mesh.Uvs[a] * (1-u-v) + mesh.Uvs[b] * u + mesh.Uvs[c] * v;
                        Color32 color;
                        if (id == BlockRegistry.ClearpaneGlass)
                        {
                            // The glass shader draws the bevel directly in face coordinates.
                            // Sampling these as atlas coordinates can read beyond the last row.
                            float x0 = uv.x, y0 = uv.y;
                            float edge = Mathf.Min(Mathf.Min(x0, 1 - x0), Mathf.Min(y0, 1 - y0));
                            color = edge < .034f ? new Color32(116, 103, 73, 255) :
                                edge < .06f || Mathf.Abs(x0 + y0 - .7f) < .034f ? new Color32(227, 252, 255, 255) :
                                new Color32(157, 205, 212, 161);
                        }
                        else
                            color = texels[(int)(uv.y * height) * width + (int)(uv.x * width)];
                        if (color.a < 128) continue;
                        pixels[index] = (Color32)new Color(color.r * shade / 255, color.g * shade / 255, color.b * shade / 255,
                            id == BlockRegistry.ClearpaneGlass ? color.a / 255f : 1);
                        depth[index] = z;
                    }
                }
            }
            Draw(mesh.Triangles);
            Draw(mesh.CutoutTriangles);
            Draw(mesh.GlassTriangles);
            Draw(mesh.PlantTriangles);
            Draw(mesh.PlantDetail);
            // Frame the visible plant, including early growth stages with blank space above
            // them in the atlas. Its in-world scale remains part of the terrain tile.
            if (mesh == foliage)
                pixels = FrameCutout(pixels);
            var output = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                Color sum = Color.clear;
                for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                    sum += (Color)pixels[(2*y+dy)*Resolution + 2*x+dx];
                if (sum.a > 0) output[y*Size+x] = new Color(sum.r/sum.a, sum.g/sum.a, sum.b/sum.a, sum.a/4);
            }
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(output);
                texture.Apply();
                return texture.EncodeToPNG();
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        static Color32[] FrameCutout(Color32[] source)
        {
            var occupied = Enumerable.Range(0, source.Length).Where(i => source[i].a > 0).ToArray();
            if (occupied.Length == 0) throw new InvalidDataException("Block rendered with an empty silhouette.");
            int left = occupied.Min(i => i % Resolution), right = occupied.Max(i => i % Resolution);
            int bottom = occupied.Min(i => i / Resolution), top = occupied.Max(i => i / Resolution);
            float scale = Resolution * .88f / Mathf.Max(right-left+1, top-bottom+1);
            var result = new Color32[source.Length];
            for (int y = 0; y < Resolution; y++)
            for (int x = 0; x < Resolution; x++)
            {
                int sx = Mathf.RoundToInt((x-(Resolution-1)*.5f)/scale + (right+left)*.5f);
                int sy = Mathf.RoundToInt((y-(Resolution-1)*.5f)/scale + (top+bottom)*.5f);
                if (sx >= left && sx <= right && sy >= bottom && sy <= top)
                    result[y*Resolution+x] = source[sy*Resolution+sx];
            }
            return result;
        }
    }
}
