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
    /// A second Mesh LOD holds a coarse picture for the greatest distances. It joins two blocks
    /// each way, keeps shaped solid blocks and lamps as they are and leaves out what is strewn on the
    /// ground, such as pebbles. It covers every block of the fine one, so there are no gaps between them.
    ///
    /// Like the full mesh it only names tiles, so changing the atlas needs no rebuild.
    /// </summary>
    public sealed class DistantChunkMesh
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

        // One set of lists per in-flight build. Only Upload touches a Unity mesh.
        readonly List<Vertex> vertices = new();
        readonly List<ushort> solid = new(), water = new();
        readonly List<ushort> coarseSolid = new(), coarseWater = new();
        // The fine faces of ground and water, kept for the coarse picture.
        readonly ulong[] groundFaces = new ulong[6 * Cells], waterFaces = new ulong[6 * Cells];
        // The coarse picture's blocks: whether any of the eight inside is one the far picture draws whole.
        const int Half = Size / 2;
        readonly bool[] filled = new bool[Half * Half * Half];
        readonly List<(int at, int layer, ulong key)> wetFaces = new();
        // For a coarse face with nothing to go by. It lies inside the ground.
        static readonly ulong hiddenLook = HiddenLook();
        static ulong HiddenLook()
        {
            var middle = BlockVisualAtlas.GetTileRect(BlockRegistry.Graystone).center;
            int tile = Mathf.FloorToInt(middle.x * BlockVisualAtlas.Columns) + Mathf.FloorToInt(middle.y * BlockVisualAtlas.Rows) * BlockVisualAtlas.Columns;
            return 1UL << 63 | (ulong)tile << 32 | 0xff0000ffu;
        }
        bool hasCoarse;
        // One entry per face direction and cell. Zero is no face.
        readonly ulong[] faces = new ulong[6 * Cells];
        // How many of them each layer of each direction holds.
        readonly int[] layers = new int[6 * Size];

        public IReadOnlyList<Vertex> Vertices => vertices;
        public IReadOnlyList<ushort> SolidIndices => solid;
        public IReadOnlyList<ushort> WaterIndices => water;
        public IReadOnlyList<ushort> CoarseSolidIndices => coarseSolid;
        public IReadOnlyList<ushort> CoarseWaterIndices => coarseWater;

        /// <summary>
        /// Builds the picture from the lists of the last <see cref="ChunkMeshBuilder"/> call. Returns
        /// false if this chunk has to keep its full mesh. The result is valid until the next call.
        /// </summary>
        public bool Build(VoxelWorld world, BlockRegistry registry, ChunkCoordinate chunk, ChunkMeshData terrain, ChunkMeshData fluid, bool coarse = false)
        {
            hasCoarse = false;
            // Panes need blending and their own shader. Few chunks have any.
            if (world.ChunkSize != Size || terrain.GlassTriangleCount > 0) return false;
            // The lake and coarse passes read a whole section. Keep the clipped full mesh on
            // partial edges. Contains also accepts complete sections in loaded frontier columns.
            var origin = new Vector3Int(chunk.X * Size, chunk.Y * Size, chunk.Z * Size);
            if (!world.Contains(new BlockPosition(origin.x, origin.y, origin.z)) ||
                !world.Contains(new BlockPosition(origin.x + Size - 1, origin.y + Size - 1, origin.z + Size - 1)))
                return false;
            using var scope = Marker.Auto();
            vertices.Clear();
            solid.Clear();
            water.Clear();
            coarseSolid.Clear();
            coarseWater.Clear();
            int limit = Size, scale = 1;
            Collect(terrain, terrain.Triangles, solid);
            if (terrain.CutoutTriangles != null) Collect(terrain, terrain.CutoutTriangles, solid);
            if (coarse) Array.Copy(faces, groundFaces, faces.Length);
            Join(solid);
            Collect(fluid, fluid.Triangles, water);
            if (coarse) Array.Copy(faces, waterFaces, faces.Length);
            CloseLakes();
            Join(water);
            int fine = vertices.Count;
            if (coarse && fine > 0 && fine <= ushort.MaxValue)
            {
                (limit, scale) = (Half, 2);
                Fill();
                Coarsen();
                Join(coarseSolid);
                foreach (var (at, layer, key) in wetFaces)
                {
                    faces[at] = key;
                    layers[layer]++;
                }
                Join(coarseWater);
                hasCoarse = vertices.Count <= ushort.MaxValue;
                if (!hasCoarse) vertices.RemoveRange(fine, vertices.Count - fine);
            }
            return vertices.Count <= ushort.MaxValue;

            // What the far picture draws as a full block.
            bool Full(BlockPosition at)
            {
                if (!world.Contains(at)) return false;
                var block = world.GetBlock(at);
                if (block == BlockRegistry.Air) return false;
                if (FluidBlocks.IsFluid(block)) return FluidBlocks.IsSource(block);
                var kind = registry.Get(block);
                return kind.OccludesFaces || kind.RenderShape == BlockRenderShape.CutoutCube;
            }

            void Fill()
            {
                Array.Clear(filled, 0, filled.Length);
                for (int y = 0; y < Size; y++)
                for (int z = 0; z < Size; z++)
                for (int x = 0; x < Size; x++)
                {
                    int cell = (x >> 1) + (z >> 1) * Half + (y >> 1) * Half * Half;
                    if (!filled[cell]) filled[cell] = Full(new BlockPosition(origin.x + x, origin.y + y, origin.z + z));
                }
            }

            // The next chunk may show its fine picture, so only blocks that cover the whole face hide it.
            bool ClosedBeside(Vector3Int cell, int face)
            {
                Vector3Int normal = Normals[face], first = origin + cell * 2;
                for (int i = 0; i < 4; i++)
                {
                    int a = i & 1, b = i >> 1;
                    var at = normal.x != 0 ? new Vector3Int(normal.x > 0 ? 2 : -1, a, b) : normal.y != 0 ? new Vector3Int(a, normal.y > 0 ? 2 : -1, b) : new Vector3Int(a, b, normal.z > 0 ? 2 : -1);
                    if (!Full(new BlockPosition(first.x + at.x, first.y + at.y, first.z + at.z))) return false;
                }
                return true;
            }

            // The faces of blocks two wide. Each looks like the fine face that shows most in its place.
            // Water waits in its own list until the ground is joined.
            void Coarsen()
            {
                wetFaces.Clear();
                for (int face = 0; face < 6; face++)
                {
                    var normal = Normals[face];
                    int step = normal.x + normal.z * Half + normal.y * Half * Half;
                    for (int y = 0, i = 0; y < Half; y++)
                    for (int z = 0; z < Half; z++)
                    for (int x = 0; x < Half; x++, i++)
                    {
                        if (!filled[i]) continue;
                        int depth = normal.x != 0 ? x : normal.y != 0 ? y : z, ahead = depth + normal.x + normal.y + normal.z;
                        if (ahead >= 0 && ahead < Half ? filled[i + step] : ClosedBeside(new Vector3Int(x, y, z), face)) continue;
                        ulong key = Look(x * 2 + z * 2 * Size + y * 2 * Size * Size, face, out bool wet);
                        int at = face * Cells + x + z * Size + y * Size * Size, layer = face * Size + depth;
                        if (wet) wetFaces.Add((at, layer, key));
                        else
                        {
                            faces[at] = key;
                            layers[layer]++;
                        }
                    }
                }
            }

            ulong Look(int first, int face, out bool wet)
            {
                Span<ulong> keys = stackalloc ulong[8];
                for (int turn = 0; turn < 6; turn++)
                {
                    // A face nothing fine lies behind takes the look of another side.
                    int from = (turn == 0 ? face : turn <= face ? turn - 1 : turn) * Cells + first, count = 0, water = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        int at = from + (i & 1) + (i >> 1 & 1) * Size + (i >> 2) * Size * Size;
                        if (groundFaces[at] != 0) keys[count++] = groundFaces[at];
                    }
                    for (int i = 0; i < 8; i++)
                    {
                        ulong key = waterFaces[from + (i & 1) + (i >> 1 & 1) * Size + (i >> 2) * Size * Size];
                        if (key == 0 || count == 8) continue;
                        keys[count++] = key;
                        water++;
                    }
                    int best = -1, most = 0;
                    for (int i = 0; i < count && most * 2 <= count; i++)
                    {
                        int same = 0;
                        for (int j = 0; j < count; j++) if (keys[j] >> 32 == keys[i] >> 32) same++;
                        if (same > most) (most, best) = (same, i);
                    }
                    wet = best >= count - water;
                    if (best >= 0) return keys[best];
                }
                wet = false;
                return hiddenLook;
            }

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
                    int first = face * Cells + (across < 0 ? -across * (limit - 1) : 0) + (up < 0 ? -up * (limit - 1) : 0);
                    inward = Math.Abs(inward);
                    for (int depth = 0; depth < limit; depth++)
                    {
                        int left = layers[face * Size + depth];
                        if (left == 0) continue;
                        layers[face * Size + depth] = 0;
                        for (int b = 0; b < limit && left > 0; b++)
                        for (int a = 0; a < limit; a++)
                        {
                            int at = first + depth * inward + b * up + a * across;
                            ulong key = faces[at];
                            if (key == 0) continue;
                            int width = 1, height = 1;
                            while (a + width < limit && faces[at + width * across] == key) width++;
                            for (; b + height < limit; height++)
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
                Vector3 corner = origin + ((Vector3)cell + Vector3.one * .5f + (normal - along - up) * .5f) * scale;
                (width, height) = (width * scale, height * scale);
                Vector3 a = along * Overlap, b = up * Overlap;
                var light = new Color32((byte)key, (byte)(key >> 8), (byte)(key >> 16), (byte)(key >> 24));
                int tile = (int)(key >> 32 & 0xffff), family = (int)(key >> 48 & 0xff);
                if (family >= Inside) family = Inside - 1 - family;
                var rect = TileRect(tile);
                int start = vertices.Count;
                bool wet = target == water || target == coarseWater;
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
                    if (wet)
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

            bool Stays(Vector3 inside)
            {
                var at = new BlockPosition(Mathf.FloorToInt(inside.x), Mathf.FloorToInt(inside.y), Mathf.FloorToInt(inside.z));
                if (!world.Contains(at)) return false;
                var kind = registry.Get(world.GetBlock(at));
                // The coarse grid already owns the entire top of a path
                // block. Carrying its narrow edge strips over draws twice.
                if (BlockState.CanSurface(kind.Id) && BlockState.Surface(world.GetBlockState(at)) != PathSurface.None)
                    return false;
                return kind.IsSolid || kind.EmissiveLight > 0;
            }

            // Shaped parts such as lamps, crates and sloping streams stay as they are.
            void Copy(ChunkMeshData data, List<int> triangles, int first, int family, List<ushort> target)
            {
                for (int i = first; i < first + 6; i += 3)
                {
                    Vector3 p = data.Vertices[triangles[i]], q = data.Vertices[triangles[i + 1]], r = data.Vertices[triangles[i + 2]];
                    var normal = Vector3.Cross(q - p, r - p).normalized;
                    var alsoCoarse = !coarse ? null : target == water ? coarseWater : Stays((p + q + r) / 3 - normal * .02f) ? coarseSolid : null;
                    Vector2 middle = (data.Uvs[triangles[i]] + data.Uvs[triangles[i + 1]] + data.Uvs[triangles[i + 2]]) / 3;
                    var rect = TileRect(Mathf.FloorToInt(middle.x * BlockVisualAtlas.Columns) +
                        Mathf.FloorToInt(middle.y * BlockVisualAtlas.Rows) * BlockVisualAtlas.Columns);
                    for (int k = i; k < i + 3; k++)
                    {
                        Vector2 uv = data.Uvs[triangles[k]];
                        target.Add((ushort)vertices.Count);
                        alsoCoarse?.Add((ushort)vertices.Count);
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

        /// <summary>The Mesh LODs: every block, or two drawn as one.</summary>
        public const int Fine = 0, Coarse = 1;

        /// <summary>Whether the last result has a coarse picture.</summary>
        public bool HasCoarse => hasCoarse;
        /// <summary>Whether the last upload has a submesh for ground and one for water, in this order.</summary>
        public bool HasGround { get; private set; }
        public bool HasWater { get; private set; }

        readonly List<ushort> laidOut = new();

        /// <summary>Uploads the last result. The mesh keeps no copy in main memory.</summary>
        public Mesh Upload(string name)
        {
            var mesh = new Mesh { name = name };
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
            mesh.SetVertexBufferParams(vertices.Count, Layout);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count, 0, quiet);
            // Each surface holds its fine triangles, then its coarse ones.
            laidOut.Clear();
            laidOut.AddRange(solid);
            if (hasCoarse) laidOut.AddRange(coarseSolid);
            int ground = laidOut.Count;
            laidOut.AddRange(water);
            if (hasCoarse) laidOut.AddRange(coarseWater);
            int wet = laidOut.Count - ground;
            mesh.SetIndexBufferParams(laidOut.Count, IndexFormat.UInt16);
            mesh.SetIndexBufferData(laidOut, 0, 0, laidOut.Count, quiet);
            var bounds = new Bounds(vertices[0].Position, Vector3.zero);
            for (int i = 1; i < vertices.Count; i++) bounds.Encapsulate(vertices[i].Position);
            (HasGround, HasWater) = (ground > 0, wet > 0);
            mesh.subMeshCount = HasGround && HasWater ? 2 : 1;
            int slot = 0;
            if (ground > 0) mesh.SetSubMesh(slot++, new SubMeshDescriptor(0, ground) { bounds = bounds, vertexCount = vertices.Count }, quiet);
            if (wet > 0) mesh.SetSubMesh(slot, new SubMeshDescriptor(ground, wet) { bounds = bounds, vertexCount = vertices.Count }, quiet);
            if (hasCoarse)
            {
                mesh.lodCount = 2;
                if (ground > 0) SetLods(0, solid.Count, ground);
                if (wet > 0) SetLods(slot, water.Count, wet);
            }
            mesh.bounds = bounds;
            mesh.UploadMeshData(markNoLongerReadable: true);
            return mesh;

            void SetLods(int part, int fine, int all)
            {
                mesh.SetLod(part, Fine, new MeshLodRange(0, (uint)fine), quiet);
                mesh.SetLod(part, Coarse, new MeshLodRange((uint)fine, (uint)(all - fine)), quiet);
            }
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
