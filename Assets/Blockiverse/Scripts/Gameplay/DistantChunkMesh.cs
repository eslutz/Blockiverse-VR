using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Blockiverse.Voxel;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Gameplay
{
    /// <summary>
    /// A cheaper picture of one chunk for far away, made from the faces the chunk already has.
    /// Neighbouring faces with the same tile and light become one face that repeats its tile.
    /// Leaves turn solid, so nothing inside or behind a canopy is kept. Water turns solid too, so
    /// nothing below its surface is kept. Rendering only: collision keeps the full mesh.
    ///
    /// Like the full mesh it only names tiles, so changing the atlas needs no rebuild.
    /// </summary>
    public static class DistantChunkMesh
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Vertex
        {
            public Vector3 Position;
            // xyz = normal, w = fluid family, or -1 - family for the inside of a lake.
            public sbyte Nx, Ny, Nz, Family;
            public Color32 Light;
            // Position within the repeating tile, in tiles.
            public ushort U, V;
            // The tile's lower corner in the atlas.
            public ushort TileU, TileV;
        }

        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2),
            new(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm16, 2),
        };

        const int Size = 16, Cells = Size * Size * Size;
        // Faces that only share part of an edge can leave pinholes between them. This much overlap,
        // in blocks, is a third of a pixel at the nearest distance this mesh is used.
        const float Overlap = .02f;
        // Steps of sky light. Fewer steps join more faces.
        const int SkySteps = 16;
        static readonly ProfilerMarker Marker = new("Blockiverse.DistantChunkMesh.Build");

        static readonly List<Vertex> vertices = new();
        static readonly List<ushort> solid = new(), water = new();
        // One entry per face direction and cell. Zero is no face.
        static readonly ulong[] faces = new ulong[6 * Cells];
        // How many of them each layer of each direction holds.
        static readonly int[] layers = new int[6 * Size];

        public static IReadOnlyList<Vertex> Vertices => vertices;
        public static IReadOnlyList<ushort> SolidIndices => solid;
        public static IReadOnlyList<ushort> WaterIndices => water;

        /// <summary>
        /// Builds the picture from the lists of the last <see cref="ChunkMeshBuilder"/> call. Returns
        /// false if this chunk has to keep its full mesh. The result is valid until the next call.
        /// </summary>
        public static bool Build(VoxelWorld world, BlockRegistry registry, ChunkCoordinate chunk, ChunkMeshData terrain, ChunkMeshData fluid)
        {
            // Panes need blending and their own shader. Few chunks have any.
            if (world.ChunkSize != Size || terrain.GlassTriangleCount > 0) return false;
            using var scope = Marker.Auto();
            vertices.Clear();
            solid.Clear();
            water.Clear();
            var origin = new Vector3Int(chunk.X * Size, chunk.Y * Size, chunk.Z * Size);
            Collect(terrain, terrain.Triangles, solid);
            if (terrain.CutoutTriangles != null) Collect(terrain, terrain.CutoutTriangles, solid);
            Join(solid);
            Collect(fluid, fluid.Triangles, water);
            CloseLakes();
            Join(water);
            return vertices.Count <= ushort.MaxValue;

            void Collect(ChunkMeshData data, List<int> triangles, List<ushort> target)
            {
                bool wet = target == water;
                for (int i = 0; i + 5 < triangles.Count; i += 6)
                {
                    int v = triangles[i];
                    bool quad = triangles[i + 1] == v + 1 && triangles[i + 2] == v + 2 &&
                        triangles[i + 3] == v && triangles[i + 4] == v + 2 && triangles[i + 5] == v + 3;
                    int family = wet ? (int)data.FluidVertexData[v].y : 0;
                    if (quad && UnitFace(data.Vertices, v, out int face, out var cell))
                    {
                        if (!wet && Covered(cell, face)) continue;
                        Vector2 middle = (data.Uvs[v] + data.Uvs[v + 1] + data.Uvs[v + 2] + data.Uvs[v + 3]) / 4;
                        if (wet || WholeTile(data.Uvs, v))
                        {
                            var light = Quantize(data.Colors[v]);
                            int tile = Mathf.FloorToInt(middle.x * BlockVisualAtlas.Columns) +
                                Mathf.FloorToInt(middle.y * BlockVisualAtlas.Rows) * BlockVisualAtlas.Columns;
                            var at = cell - origin;
                            int depth = Normals[face].x != 0 ? at.x : Normals[face].y != 0 ? at.y : at.z;
                            layers[face * Size + depth]++;
                            faces[face * Cells + at.x + at.z * Size + at.y * Size * Size] = 1UL << 63 | (ulong)family << 48 |
                                (ulong)tile << 32 | (uint)(light.r | light.g << 8 | light.b << 16 | light.a << 24);
                            continue;
                        }
                    }
                    Copy(data, triangles, i, family, target);
                }
            }

            // Solid leaves and solid water hide what they touch.
            bool Covered(Vector3Int cell, int face)
            {
                var beside = cell + Normals[face];
                // The next column may be drawn in full, with gaps in its leaves and clear water.
                if (beside.x >> 4 != chunk.X || beside.z >> 4 != chunk.Z) return false;
                var position = new BlockPosition(beside.x, beside.y, beside.z);
                if (!world.Contains(position)) return false;
                var block = world.GetBlock(position);
                if (block == BlockRegistry.Air) return false;
                if (registry.Get(block).RenderShape == BlockRenderShape.CutoutCube) return true;
                if (!FluidBlocks.IsFluid(block)) return false;
                if (FluidBlocks.IsSource(block)) return true;
                // A shallow stream leaves the top of its bank bare.
                var above = new BlockPosition(position.X, position.Y + 1, position.Z);
                return world.Contains(above) && FluidBlocks.IsFluid(world.GetBlock(above));
            }

            // Nearer water is clear, and from there one can look under this surface where the bed is
            // missing. A plain wall in the colour of deep water closes the sides of the chunk.
            void CloseLakes()
            {
                for (int face = 0; face < 6; face++)
                {
                    var normal = Normals[face];
                    if (normal.y != 0) continue;
                    for (int y = 0; y < Size; y++)
                    for (int i = 0; i < Size; i++)
                    {
                        var at = normal.x != 0 ? new Vector3Int(normal.x > 0 ? Size - 1 : 0, y, i) : new Vector3Int(i, y, normal.z > 0 ? Size - 1 : 0);
                        var cell = origin + at;
                        var block = world.GetBlock(new BlockPosition(cell.x, cell.y, cell.z));
                        if (!FluidBlocks.IsSource(block) || !FluidBlocks.TryGetFamily(block, out var family) || !FluidBlocks.IsWater(family)) continue;
                        var beside = new BlockPosition(cell.x + normal.x, cell.y, cell.z + normal.z);
                        if (!world.Contains(beside) || !FluidBlocks.IsFluid(world.GetBlock(beside))) continue;
                        ref ulong slot = ref faces[face * Cells + at.x + at.z * Size + at.y * Size * Size];
                        if (slot != 0) continue;
                        slot = 1UL << 63 | (ulong)(Inside + (int)family) << 48;
                        layers[face * Size + (normal.x != 0 ? at.x : at.z)]++;
                    }
                }
            }

            void Join(List<ushort> target)
            {
                for (int face = 0; face < 6; face++)
                {
                    // Runs over each layer of the face the way the full mesh lays out its tile.
                    int inward = Stride(Normals[face]), across = Stride(Across[face]), up = Stride(Up[face]);
                    int first = face * Cells + (across < 0 ? -across * (Size - 1) : 0) + (up < 0 ? -up * (Size - 1) : 0);
                    inward = Math.Abs(inward);
                    for (int depth = 0; depth < Size; depth++)
                    {
                        int left = layers[face * Size + depth];
                        if (left == 0) continue;
                        layers[face * Size + depth] = 0;
                        for (int b = 0; b < Size && left > 0; b++)
                        for (int a = 0; a < Size; a++)
                        {
                            int at = first + depth * inward + b * up + a * across;
                            ulong key = faces[at];
                            if (key == 0) continue;
                            int width = 1, height = 1;
                            while (a + width < Size && faces[at + width * across] == key) width++;
                            for (; b + height < Size; height++)
                            {
                                int i = 0;
                                while (i < width && faces[at + height * up + i * across] == key) i++;
                                if (i < width) break;
                            }
                            for (int n = 0; n < height; n++)
                                for (int i = 0; i < width; i++) faces[at + n * up + i * across] = 0;
                            left -= width * height;
                            int cell = at - face * Cells;
                            Emit(face, new Vector3Int(cell & 15, cell >> 8, cell >> 4 & 15), width, height, key, target);
                        }
                    }
                }
            }

            void Emit(int face, Vector3Int cell, int width, int height, ulong key, List<ushort> target)
            {
                Vector3 along = Across[face], up = Up[face], normal = Normals[face];
                // The corner of the first cell where both run away from it.
                Vector3 corner = origin + cell + Vector3.one * .5f + (normal - along - up) * .5f;
                Vector3 a = along * Overlap, b = up * Overlap;
                var light = new Color32((byte)key, (byte)(key >> 8), (byte)(key >> 16), (byte)(key >> 24));
                int tile = (int)(key >> 32 & 0xffff), family = (int)(key >> 48 & 0xff);
                if (family >= Inside) family = Inside - 1 - family;
                var rect = TileRect(tile);
                int start = vertices.Count;
                Add(corner - a - b, 0, 0);
                Add(corner - a + up * height + b, 0, height);
                Add(corner + along * width + a + up * height + b, width, height);
                Add(corner + along * width + a - b, width, 0);
                target.Add((ushort)start);
                target.Add((ushort)(start + 1));
                target.Add((ushort)(start + 2));
                target.Add((ushort)start);
                target.Add((ushort)(start + 2));
                target.Add((ushort)(start + 3));

                void Add(Vector3 position, float u, float v)
                {
                    if (target == water)
                    {
                        // One pattern across the whole lake, as WaterSurfaceUv lays it out, wrapped
                        // to stay small far from the origin. It mirrors every two tiles.
                        u = position.x * .21f + position.z * .065f + .08f - 2 * Mathf.Floor((origin.x * .21f + origin.z * .065f) / 2);
                        v = position.z * .33f - position.x * .086f + .10f - 2 * Mathf.Floor((origin.z * .33f - origin.x * .086f) / 2);
                    }
                    vertices.Add(new Vertex
                    {
                        Position = position, Nx = (sbyte)(normal.x * 127), Ny = (sbyte)(normal.y * 127), Nz = (sbyte)(normal.z * 127),
                        Family = (sbyte)(family * FamilyScale), Light = light, U = Mathf.FloatToHalf(u), V = Mathf.FloatToHalf(v),
                        TileU = (ushort)Mathf.RoundToInt(rect.xMin * 65535), TileV = (ushort)Mathf.RoundToInt(rect.yMin * 65535),
                    });
                }
            }

            // Shaped parts such as lamps, crates and sloping streams stay as they are.
            void Copy(ChunkMeshData data, List<int> triangles, int first, int family, List<ushort> target)
            {
                for (int i = first; i < first + 6; i += 3)
                {
                    Vector3 p = data.Vertices[triangles[i]], q = data.Vertices[triangles[i + 1]], r = data.Vertices[triangles[i + 2]];
                    var normal = Vector3.Cross(q - p, r - p).normalized;
                    Vector2 middle = (data.Uvs[triangles[i]] + data.Uvs[triangles[i + 1]] + data.Uvs[triangles[i + 2]]) / 3;
                    var rect = TileRect(Mathf.FloorToInt(middle.x * BlockVisualAtlas.Columns) +
                        Mathf.FloorToInt(middle.y * BlockVisualAtlas.Rows) * BlockVisualAtlas.Columns);
                    for (int k = i; k < i + 3; k++)
                    {
                        Vector2 uv = data.Uvs[triangles[k]];
                        target.Add((ushort)vertices.Count);
                        vertices.Add(new Vertex
                        {
                            Position = data.Vertices[triangles[k]],
                            Nx = (sbyte)Mathf.RoundToInt(normal.x * 127), Ny = (sbyte)Mathf.RoundToInt(normal.y * 127), Nz = (sbyte)Mathf.RoundToInt(normal.z * 127),
                            Family = (sbyte)(family * FamilyScale), Light = data.Colors[triangles[k]],
                            U = Mathf.FloatToHalf((uv.x - rect.xMin) / rect.width), V = Mathf.FloatToHalf((uv.y - rect.yMin) / rect.height),
                            TileU = (ushort)Mathf.RoundToInt(rect.xMin * 65535), TileV = (ushort)Mathf.RoundToInt(rect.yMin * 65535),
                        });
                    }
                }
            }
        }

        /// <summary>Uploads the last result. The mesh keeps no copy in main memory.</summary>
        public static Mesh Upload(string name)
        {
            var mesh = new Mesh { name = name };
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
            mesh.SetVertexBufferParams(vertices.Count, Layout);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count, 0, quiet);
            mesh.SetIndexBufferParams(solid.Count + water.Count, IndexFormat.UInt16);
            mesh.SetIndexBufferData(solid, 0, 0, solid.Count, quiet);
            mesh.SetIndexBufferData(water, 0, solid.Count, water.Count, quiet);
            var bounds = new Bounds(vertices[0].Position, Vector3.zero);
            for (int i = 1; i < vertices.Count; i++) bounds.Encapsulate(vertices[i].Position);
            bool both = solid.Count > 0 && water.Count > 0;
            mesh.subMeshCount = both ? 2 : 1;
            int slot = 0;
            if (solid.Count > 0) mesh.SetSubMesh(slot++, new SubMeshDescriptor(0, solid.Count) { bounds = bounds, vertexCount = vertices.Count }, quiet);
            if (water.Count > 0) mesh.SetSubMesh(slot, new SubMeshDescriptor(solid.Count, water.Count) { bounds = bounds, vertexCount = vertices.Count }, quiet);
            mesh.bounds = bounds;
            mesh.UploadMeshData(markNoLongerReadable: true);
            return mesh;
        }

        // Family travels as a signed byte. The shader multiplies it back.
        const int FamilyScale = 32;
        const int Inside = 16;

        // Same order as ChunkMeshBuilder's faces. Across and Up are the edges from corner 0 to
        // corner 3 and from corner 0 to corner 1.
        static readonly Vector3Int[] Normals = { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };
        static readonly Vector3Int[] Across = { new(0, 0, 1), new(0, 0, -1), new(0, 0, -1), new(0, 0, 1), new(-1, 0, 0), new(1, 0, 0) };
        static readonly Vector3Int[] Up = { new(0, 1, 0), new(0, 1, 0), new(1, 0, 0), new(1, 0, 0), new(0, 1, 0), new(0, 1, 0) };

        static readonly Rect firstTile = BlockVisualAtlas.GetTileRect(BlockRegistry.Freshwater);

        static Rect TileRect(int tile)
        {
            const float width = 1f / BlockVisualAtlas.Columns, height = 1f / BlockVisualAtlas.Rows;
            // Every tile sits in the middle of its cell.
            return new Rect((tile % BlockVisualAtlas.Columns + .5f) * width - firstTile.width / 2,
                (tile / BlockVisualAtlas.Columns + .5f) * height - firstTile.height / 2, firstTile.width, firstTile.height);
        }

        // From one cell to the next along an axis.
        static int Stride(Vector3Int step) => step.x + step.z * Size + step.y * Size * Size;

        static bool WholeTile(List<Vector2> uvs, int v)
        {
            Vector2 diagonal = uvs[v + 2] - uvs[v];
            return Mathf.Abs(Mathf.Abs(diagonal.x) - firstTile.width) < 1e-4f && Mathf.Abs(Mathf.Abs(diagonal.y) - firstTile.height) < 1e-4f;
        }

        static Color32 Quantize(Color light)
        {
            Color32 exact = light;
            exact.r = (byte)(Mathf.RoundToInt(light.r * SkySteps) * 255 / SkySteps);
            return exact;
        }

        static bool UnitFace(List<Vector3> at, int v, out int face, out Vector3Int cell)
        {
            Vector3 p = at[v], up = at[v + 1] - p, across = at[v + 3] - p;
            cell = default;
            for (face = 0; face < 6; face++)
            {
                if (up != Up[face] || across != Across[face] || at[v + 2] != p + up + across) continue;
                Vector3 middle = p + (up + across - Normals[face]) * .5f;
                cell = Vector3Int.FloorToInt(middle);
                // On the grid, not a shifted or shrunken part.
                return (middle - cell - Vector3.one * .5f).sqrMagnitude < 1e-6f;
            }
            return false;
        }
    }
}
