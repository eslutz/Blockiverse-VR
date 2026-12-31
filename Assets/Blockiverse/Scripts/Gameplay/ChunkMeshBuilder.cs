using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using Unity.Profiling;
using MeshEmitter = Blockiverse.Gameplay.VoxelLightSampler.MeshEmitter;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Views over ChunkMeshBuilder's pooled per-thread lists; the contents are valid only until
    // the next Build call on the same thread. Consumers must copy the data out (e.g. into a Mesh)
    // before triggering another rebuild.
    public sealed class ChunkMeshData
    {
        public ChunkMeshData(
            List<Vector3> vertices,
            List<int> triangles,
            List<Vector2> uvs,
            List<Color> colors,
            int faceCount,
            List<Vector2> fluidVertexData = null,
            List<int> cutoutTriangles = null,
            List<Vector3> normals = null,
            List<int> glassTriangles = null,
            List<Vector2> waterContact = null)
        {
            CutoutTriangles = cutoutTriangles;
            GlassTriangles = glassTriangles;
            Normals = normals;
            Vertices = vertices;
            Triangles = triangles;
            Uvs = uvs;
            Colors = colors;
            FaceCount = faceCount;
            FluidVertexData = fluidVertexData;
            WaterContact = waterContact;
        }

        public List<Vector3> Vertices { get; }
        public List<int> Triangles { get; }
        public List<Vector2> Uvs { get; }
        public List<Color> Colors { get; }
        public int FaceCount { get; }

        // Fluid-only second UV channel (x = surface mask, y = FluidFamily index), null on solid
        // meshes. Vertex COLOR cannot carry it: VoxelLightSampler.ToVertexColor already spends
        // R, G and B on sky exposure, emitter reach and self emission, and water needs all three
        // (a torch-lit pool, a glowing emberflow) exactly as much as stone does.
        public List<Vector2> FluidVertexData { get; }

        // On solid meshes touching water only. The same UV1 slot stores the
        // adjacent surface height and water type (0 dry, 1 fresh, 2 brine).
        public List<Vector2> WaterContact { get; }

        // Alpha-cutout indices (leaf canopies) into the SAME Vertices list, rendered as submesh 1
        // with the cutout material. Deliberately a second index list rather than a second mesh:
        // the chunk's MeshCollider is fed MeshFilter.sharedMesh verbatim, so keeping leaves in the
        // chunk mesh is what keeps them collidable — a canopy you can fall through is a worse bug
        // than a canopy that looks solid. Null when the chunk has no cutout blocks.
        public List<int> CutoutTriangles { get; }
        public List<int> GlassTriangles { get; }
        public int GlassTriangleCount => (GlassTriangles?.Count ?? 0) / 3;

        // Explicit per-vertex normals. Only the foliage mesh supplies these: recalculated normals
        // would light upright leaves as a set of walls that read near-black from above. Null on meshes that are happy to be
        // recalculated (cube faces are).
        public List<Vector3> Normals { get; }

        internal FoliageTargetGeometry FoliageTargets { get; set; }
        internal bool HasPackGeometry { get; set; }

        // Foliage meshes only: plant models, drawn with the plant palette instead of the atlas that
        // Triangles use for snow and flames. Detail holds the fine parts that distant chunks leave out.
        public List<int> PlantTriangles { get; internal set; }
        public List<int> PlantDetail { get; internal set; }
        public int PlantTriangleCount => ((PlantTriangles?.Count ?? 0) + (PlantDetail?.Count ?? 0)) / 3;

        public int TriangleCount => Triangles.Count / 3;
        public int CutoutTriangleCount => CutoutTriangles == null ? 0 : CutoutTriangles.Count / 3;
    }

    public static partial class ChunkMeshBuilder
    {
        static readonly ProfilerMarker BuildMarker = new("Blockiverse.ChunkMeshBuilder.Build");

        // Everything a build writes. Reused so chunk rebuilds do not allocate every call (GC hitches on
        // Quest). The returned ChunkMeshData aliases these lists, so a result must be consumed before
        // the next build with the same buffers clears them.
        internal sealed class Buffers
        {
            public readonly List<Vector3> Vertices = new();
            public readonly List<int> Triangles = new();
            public readonly List<Vector2> Uvs = new();
            public readonly List<Color> Colors = new();
            public readonly List<Vector3> FluidVertices = new();
            public readonly List<int> FluidTriangles = new();
            public readonly List<Vector2> FluidUvs = new();
            public readonly List<Color> FluidColors = new();
            public readonly List<Vector2> FluidVertexData = new();
            public readonly List<Vector2> WaterContact = new();
            public readonly List<BlockPosition> Emitters = new();
            public readonly LightTiles Lights = new();
            public readonly FaceWindow Faces = new();
            // Cutout indices share the terrain vertex buffer, so only the index list is pooled here.
            public readonly List<int> CutoutTriangles = new();
            public readonly List<int> GlassTriangles = new();
            // The primary forms of all plants come first, followed by near-only detail.
            public readonly FoliageTargetGeometry FoliageTargets = new();
            public readonly List<Vector3> FoliageVertices = new();
            public readonly List<int> FoliageTriangles = new();
            public readonly List<Vector2> FoliageUvs = new();
            public readonly List<Color> FoliageColors = new();
            public readonly List<Vector3> FoliageNormals = new();
            public readonly List<int> PlantTriangles = new(), PlantDetail = new();
        }

        // The emitter index also includes minerals buried several chunks away.
        // Partition the possible sample cells once per bake so that a face tests only
        // sources within reach of its tile. The original sampler still decides actual
        // reach, occlusion, colour and the indirect pool.
        internal sealed class LightTiles
        {
            // Six four-cell tiles span a standard 16-cell chunk and the light
            // probes on either side. Keep the tile count fixed for other chunk sizes.
            const int Across = 6;
            public readonly VoxelLightSampler.RayCells Rays = new();
            readonly List<MeshEmitter>[] tiles = new List<MeshEmitter>[Across * Across * Across];
            int x0, y0, z0, side;

            public void Prepare(VoxelWorld world, BlockRegistry registry, int x, int y, int z, List<BlockPosition> sources)
            {
                Rays.Begin();
                foreach (var tile in tiles) tile?.Clear();
                x0 = x - MaxInteriorLightSteps;
                y0 = y - MaxInteriorLightSteps;
                z0 = z - MaxInteriorLightSteps;
                side = (world.ChunkSize + 2 * MaxInteriorLightSteps + Across - 1) / Across;
                for (int i = 0; i < sources.Count; i++)
                {
                    var source = sources[i];
                    var lamp = registry.Get(world.GetBlock(source));
                    var profile = LightSources.Get(lamp.Id);
                    int reach = profile.Radius + 1;
                    // Both points lie inside their cells. An axis separation greater
                    // than the integer reach puts the sample outside the sphere.
                    int sx = source.X - x0, sy = source.Y - y0, sz = source.Z - z0;
                    int xMin = Math.Max(0, sx - reach) / side, xMax = Last(sx + reach);
                    int yMin = Math.Max(0, sy - reach) / side, yMax = Last(sy + reach);
                    int zMin = Math.Max(0, sz - reach) / side, zMax = Last(sz + reach);
                    if (xMin > xMax || yMin > yMax || zMin > zMax ||
                        Sealed(world, registry, source, lamp, reach)) continue;
                    var emitter = new MeshEmitter(source, VoxelLightSampler.EmitterOffset(world, registry, source, lamp.Id), profile);
                    for (int ty = yMin; ty <= yMax; ty++)
                    for (int tz = zMin; tz <= zMax; tz++)
                    for (int tx = xMin; tx <= xMax; tx++)
                    {
                        // The cube around the light contains tiles outside its sphere.
                        float dx = Gap(tx, x0, emitter.Point.x), dy = Gap(ty, y0, emitter.Point.y);
                        float dz = Gap(tz, z0, emitter.Point.z);
                        if (dx * dx + dy * dy + dz * dz >= emitter.RadiusSquared) continue;
                        (tiles[Index(tx, ty, tz)] ??= new List<MeshEmitter>()).Add(emitter);
                    }
                }
            }

            // Face samples are strictly inside the tile. Compare with the
            // mounted wick itself, keeping the wider halo for collecting blocks.
            float Gap(int tile, int origin, float point)
            {
                int min = origin + tile * side;
                return Mathf.Max(0, Mathf.Max(min - point, point - (min + side)));
            }

            // Every ray to a buried emitter must cross a neighbouring cell. Only
            // cull in continuous terrain: a ray that exits the loaded world sees sky.
            // Fixtures and plants can sample their own cell, even when opaque.
            internal static bool Sealed(VoxelWorld world, BlockRegistry registry, BlockPosition p, BlockDefinition lamp, int radius)
            {
                if (!FullBlock(lamp) || p.X < radius || p.Y < radius || p.Z < radius ||
                    p.X + radius >= world.Bounds.Width || p.Y + radius >= world.Bounds.Height ||
                    p.Z + radius >= world.Bounds.Depth) return false;

                Span<BlockId> neighbors = stackalloc BlockId[6];
                if (!world.TryGetSectionNeighbors(p, neighbors))
                    for (int i = 0; i < neighbors.Length; i++) neighbors[i] = world.GetBlock(p + NeighborOffsets[i]);
                foreach (var id in neighbors)
                    if (!FullBlock(registry.Get(id))) return false;
                return true;

                static bool FullBlock(BlockDefinition block) =>
                    block.RenderShape == BlockRenderShape.Cube && !VoxelLightSampler.IsLightPassable(block) &&
                    block.Id != BlockRegistry.Chimney && !HasFixtureMesh(block.Id) && BlockRegistry.SnowDepth(block.Id) == 0;
            }

            int Last(int high) => high < 0 ? -1 : Math.Min(Across - 1, high / side);
            static int Index(int x, int y, int z) => x + Across * (z + Across * y);

            public List<MeshEmitter> At(BlockPosition p) =>
                tiles[Index((p.X - x0) / side, (p.Y - y0) / side, (p.Z - z0) / side)];
        }

        // Store a one-cell border with the chunk. Most solid faces are hidden by
        // another solid, so they only need an adjacent array read. A missing column
        // stays outside the world, distinct from an air block inside it.
        internal sealed class FaceWindow
        {
            public BlockDefinition[] Cells = Array.Empty<BlockDefinition>();
            public readonly int[] Steps = new int[NeighborOffsets.Length];
            public int Row, Layer;
            uint[] opaque = Array.Empty<uint>();
            // Several wall faces may look into the same chimney cell. Cache its
            // derived shape for this read only, including the one-cell border.
            readonly Dictionary<int, HearthSection> chimneys = new();

            public HearthSection Chimney(VoxelWorld world, int index, BlockPosition cell)
            {
                if (!chimneys.TryGetValue(index, out var section))
                    chimneys[index] = section = HearthLayout.Describe(world, cell);
                return section;
            }

            // One bit per cell including the border. A cube can skip the whole face
            // loop when all six neighbours occlude. Wider rows use the ordinary loop.
            public uint Enclosed(int first)
            {
                if (Row > 32) return 0;
                int i = first / Row, stride = Layer / Row;
                uint here = opaque[i];
                return (here << 1) & (here >> 1) & opaque[i - 1] & opaque[i + 1] &
                    opaque[i - stride] & opaque[i + stride];
            }

            public void Read(VoxelWorld world, BlockRegistry registry, int x0, int y0, int z0, int x1, int y1, int z1)
            {
                chimneys.Clear();
                Row = x1 - x0 + 2;
                Layer = Row * (z1 - z0 + 2);
                int length = Layer * (y1 - y0 + 2);
                if (Cells.Length < length) Cells = new BlockDefinition[length];
                if (Row <= 32 && opaque.Length < length / Row) opaque = new uint[length / Row];
                for (int face = 0; face < Steps.Length; face++)
                {
                    var offset = NeighborOffsets[face];
                    Steps[face] = offset.X + Row * offset.Z + Layer * offset.Y;
                }

                int i = 0;
                for (int y = y0 - 1; y <= y1; y++)
                for (int z = z0 - 1; z <= z1; z++)
                {
                    world.ReadRow(new BlockPosition(x0 - 1, y, z), registry, Cells.AsSpan(i, Row));
                    if (Row <= 32)
                    {
                        uint mask = 0;
                        for (int x = 0; x < Row; x++)
                            if (Cells[i + x] is { IsRenderable: true, OccludesFaces: true } solid &&
                                (solid.Id != BlockRegistry.Chimney ||
                                 Chimney(world, i + x, new BlockPosition(x0 - 1 + x, y, z)).Piece == HearthPiece.None))
                                mask |= 1u << x;
                        opaque[i / Row] = mask;
                    }
                    i += Row;
                }
            }
        }

        // For callers that bring none of their own.
        [ThreadStatic] static Buffers pooled;

        internal static readonly BlockPosition[] NeighborOffsets =
        {
            new(1, 0, 0),
            new(-1, 0, 0),
            new(0, 1, 0),
            new(0, -1, 0),
            new(0, 0, 1),
            new(0, 0, -1)
        };

        // FaceVertices[2] is the all-ones-in-Y quad and NeighborOffsets[2] is (0, 1, 0): the top
        // face -- the only face the water shader displaces along its whole height.
        public const int TopFaceIndex = 2;

        // NeighborOffsets[3] is (0, -1, 0). Everything that is neither 2 nor 3 is a side wall.
        public const int BottomFaceIndex = 3;

        public const int CrossQuadsPerBlock = 3;

        // How far above the cell floor the interaction target of ground cover lies.
        public const float DecalGroundOffset = 0.02f;

        static readonly Vector3[,] FaceVertices =
        {
            { new(1, 0, 0), new(1, 1, 0), new(1, 1, 1), new(1, 0, 1) },
            { new(0, 0, 1), new(0, 1, 1), new(0, 1, 0), new(0, 0, 0) },
            { new(0, 1, 1), new(1, 1, 1), new(1, 1, 0), new(0, 1, 0) },
            { new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(0, 0, 1) },
            { new(1, 0, 1), new(1, 1, 1), new(0, 1, 1), new(0, 0, 1) },
            { new(0, 0, 0), new(0, 1, 0), new(1, 1, 0), new(1, 0, 0) }
        };

        public static ChunkMeshData Build(
            VoxelWorld world,
            BlockRegistry registry,
            ChunkCoordinate chunk,
            VoxelSkyLightMap skyLight = null,
            VoxelEmitterIndex emitters = null)
        {
            return Build(world, registry, chunk, out _, out _, skyLight, emitters);
        }

        // Kept so existing two-mesh callers compile unchanged; foliage is discarded.
        public static ChunkMeshData Build(
            VoxelWorld world,
            BlockRegistry registry,
            ChunkCoordinate chunk,
            out ChunkMeshData fluidMesh,
            VoxelSkyLightMap skyLight = null,
            VoxelEmitterIndex emitters = null)
        {
            return Build(world, registry, chunk, out fluidMesh, out _, skyLight, emitters);
        }

        // Builds the chunk's render geometry in one walk, split into two meshes: solid faces
        // (rendered and collidable) and fluid faces (rendered, ray-targetable, but excluded from
        // physics contacts so players wade through water instead of walking on it).
        // `emitters` drives the per-face line-of-sight bake that stops realtime point lights from
        // reaching through solids. Without one (isolated tests) no occlusion data exists, so faces
        // bake as fully reachable rather than silently killing every torch.
        public static ChunkMeshData Build(
            VoxelWorld world,
            BlockRegistry registry,
            ChunkCoordinate chunk,
            out ChunkMeshData fluidMesh,
            out ChunkMeshData foliageMesh,
            VoxelSkyLightMap skyLight = null,
            VoxelEmitterIndex emitters = null,
            bool combineFixtureVisuals = false,
            bool grovePlants = true, MeshLightReads reads = null)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            if (registry == null)
                throw new ArgumentNullException(nameof(registry));

            if (grovePlants) PlantModels.EnsureLoaded();
            Buffers buffers = pooled ??= new();
            buffers.Emitters.Clear();
            if (emitters != null) CollectEmitters(world, chunk, emitters, buffers.Emitters);
            var solid = Build(buffers, world, registry, chunk, out fluidMesh, out foliageMesh, skyLight,
                emitters == null ? null : buffers.Emitters, combineFixtureVisuals, grovePlants, reads);
            buffers.Emitters.Clear();
            return solid;
        }

        // A frontier chunk (ADR 0013) lies wholly outside the core and is never clipped.
        static int End(int start, int chunkSize, int limit) =>
            start >= 0 && start < limit ? Math.Min(start + chunkSize, limit) : start + chunkSize;

        /// <summary>The lights that can reach a chunk's faces.</summary>
        internal static void CollectEmitters(VoxelWorld world, ChunkCoordinate chunk, VoxelEmitterIndex emitters, List<BlockPosition> results)
        {
            int size = world.ChunkSize, startX = chunk.X * size, startY = chunk.Y * size, startZ = chunk.Z * size;
            const int reach = MaxInteriorLightSteps;
            var min = new BlockPosition(startX - reach, startY - reach, startZ - reach);
            var max = new BlockPosition(End(startX, size, world.Bounds.Width) - 1 + reach,
                Math.Min(startY + size, world.Bounds.Height) - 1 + reach,
                End(startZ, size, world.Bounds.Depth) - 1 + reach);
            emitters.CollectVisualSources(min, max, results);
        }

        // Runs on worker threads too, with a snapshot in place of the world and its light. It may only
        // look as far as EmitterPadding, ChunkRebuildQueue.ProbePadding and FluidPadding say.
        // Without lamps there is no light data, and faces count as reached.
        internal static ChunkMeshData Build(
            Buffers buffers,
            VoxelWorld world,
            BlockRegistry registry,
            ChunkCoordinate chunk,
            out ChunkMeshData fluidMesh,
            out ChunkMeshData foliageMesh,
            VoxelSkyLightMap skyLight,
            List<BlockPosition> nearbyEmitters,
            bool combineFixtureVisuals = false,
            bool grovePlants = true, MeshLightReads reads = null)
        {
            using ProfilerMarker.AutoScope buildScope = BuildMarker.Auto();

            List<Vector3> vertices = buffers.Vertices;
            List<int> triangles = buffers.Triangles;
            List<Vector2> uvs = buffers.Uvs;
            List<Color> colors = buffers.Colors;
            vertices.Clear();
            triangles.Clear();
            uvs.Clear();
            colors.Clear();
            int faceCount = 0;

            List<Vector3> fluidVertices = buffers.FluidVertices;
            List<int> fluidTriangles = buffers.FluidTriangles;
            List<Vector2> fluidUvs = buffers.FluidUvs;
            List<Color> fluidColors = buffers.FluidColors;
            List<Vector2> fluidVertexData = buffers.FluidVertexData;
            fluidVertices.Clear();
            fluidTriangles.Clear();
            fluidUvs.Clear();
            fluidColors.Clear();
            fluidVertexData.Clear();
            List<Vector2> waterContact = buffers.WaterContact;
            waterContact.Clear();
            int fluidFaceCount = 0;

            List<int> cutoutTriangles = buffers.CutoutTriangles;
            cutoutTriangles.Clear();
            int cutoutFaceCount = 0;
            List<int> glassTriangles = buffers.GlassTriangles;
            glassTriangles.Clear();

            List<Vector3> foliageVertices = buffers.FoliageVertices;
            List<int> foliageTriangles = buffers.FoliageTriangles;
            List<Vector2> foliageUvs = buffers.FoliageUvs;
            List<Color> foliageColors = buffers.FoliageColors;
            List<Vector3> foliageNormals = buffers.FoliageNormals;
            FoliageTargetGeometry targets = buffers.FoliageTargets;
            targets.Clear();
            foliageVertices.Clear();
            foliageTriangles.Clear();
            foliageUvs.Clear();
            foliageColors.Clear();
            foliageNormals.Clear();
            buffers.PlantTriangles.Clear();
            buffers.PlantDetail.Clear();
            bool packGeometry = false;
            int foliageFaceCount = 0;

            int startX = chunk.X * world.ChunkSize;
            int startY = chunk.Y * world.ChunkSize;
            int startZ = chunk.Z * world.ChunkSize;
            int endX = End(startX, world.ChunkSize, world.Bounds.Width);
            int endY = Math.Min(startY + world.ChunkSize, world.Bounds.Height);
            int endZ = End(startZ, world.ChunkSize, world.Bounds.Depth);

            var faces = buffers.Faces;
            faces.Read(world, registry, startX, startY, startZ, endX, endY, endZ);
            var lights = buffers.Lights;
            if (nearbyEmitters != null) lights.Prepare(world, registry, startX, startY, startZ, nearbyEmitters);

            for (int y = Math.Max(0, startY); y < endY; y++)
            {
                for (int z = startZ; z < endZ; z++)
                {
                    int index = (y - startY + 1) * faces.Layer + (z - startZ + 1) * faces.Row + 1;
                    uint enclosed = faces.Enclosed(index) >> 1;
                    for (int x = startX; x < endX; x++, index++, enclosed >>= 1)
                    {
                        BlockDefinition definition = faces.Cells[index];

                        if (definition == null || !definition.IsRenderable)
                            continue;

                        // Fixtures, crossed plants, decals and snow have independent geometry.
                        HearthSection section = definition.Id == BlockRegistry.Chimney
                            ? faces.Chimney(world, index, new BlockPosition(x, y, z)) : default;
                        bool fixtureBlock = HasFixtureMesh(definition.Id) || section.Piece != HearthPiece.None;
                        int snow = BlockRegistry.SnowDepth(definition.Id);
                        if ((enclosed & 1u) != 0 && !fixtureBlock && snow == 0 &&
                            definition.RenderShape is BlockRenderShape.Cube or BlockRenderShape.CutoutCube) continue;

                        var position = new BlockPosition(x, y, z);
                        bool isFluid = definition.Category == BlockCategory.Fluid;
                        float selfEmission = definition.EmissiveLight > 0 ? LightSources.Get(definition.Id).Brightness : 0f;
                        BlockRenderShape shape = definition.RenderShape;

                        if (fixtureBlock)
                        {
                            if (PortableLight(definition.Id)) packGeometry = true;
                            if (selfEmission > 0f && !VoxelEmitterIndex.Active(world, position, definition.Id, world.GetBlockState(position)))
                                selfEmission = 0f;
                            float sky = Furniture.IsDoor(definition.Id)
                                ? VoxelLightSampler.DoorSky(world, registry, position, definition.Id, skyLight, reads)
                                : VoxelLightSampler.SampleSkyExposure(world, registry, position, skyLight: skyLight, reads: reads);
                            // The solid hood shades the room. Its visible slope
                            // receives sky from outside the masonry, like a cube face.
                            if (section.Piece == HearthPiece.Hood)
                                foreach (var direction in NeighborOffsets)
                                {
                                    sky = Mathf.Max(sky, VoxelLightSampler.SampleSkyExposure(world, registry,
                                        position + direction, VoxelLightSampler.DefaultProbeDistance - 1, skyLight, reads));
                                    if (sky >= 1f) break;
                                }
                            float fixturePool = 0f;
                            float reach = selfEmission > 0f ? 0f : nearbyEmitters == null ? 1f :
                                VoxelLightSampler.SampleMeshEmitters(world, registry, position, default, lights.At(position), out fixturePool, reads, lights.Rays);
                            var support = LightSupport(world, registry, position, definition.Id);
                            int edgeSide = -1;
                            Color edgeLight = default;
                            if (nearbyEmitters != null && Furniture.IsDoor(definition.Id))
                            {
                                // The face nearest the cell boundary is on the opposite
                                // side of the door from the usual centre sample.
                                int panel = Furniture.PanelAxis(definition.Id, support);
                                edgeSide = (Mathf.Abs(panel) - 1) * 2 + (panel < 0 ? 1 : 0);
                                float edgeReach = VoxelLightSampler.SampleMeshEmitters(world, registry, position,
                                    default, lights.At(position), out var edgePool, reads, lights.Rays, panelEdge: true);
                                edgeLight = VoxelLightSampler.ToVertexColor(sky, edgeReach, 0f, edgePool);
                            }
                            var fixture = new FixtureMesh(vertices, triangles, uvs, colors, position, sky,
                                reach, fixturePool, glassTriangles, edgeSide, edgeLight);
                            bool hearth = definition.Id == BlockRegistry.Fireplace;
                            if (hearth) section = HearthLayout.Describe(world, position);
                            int joins = section.Piece != HearthPiece.None ? section.Joins :
                                hearth || definition.Id == BlockRegistry.Campfire
                                ? HearthLayout.Connections(world, position, definition.Id) : 0;
                            faceCount += fixture.Draw(definition.Id, selfEmission, support, world, grovePlants, joins, section);
                            if ((definition.Id == BlockRegistry.Campfire || hearth) && selfEmission > 0f)
                            {
                                int burning = hearth && joins != 0
                                    ? HearthLayout.Connections(world, position, definition.Id, burningOnly: true) : joins;
                                // Only the logs and masonry support players. Keep the flame in the
                                // depth-tested passable mesh, with no ray or teleport target. Held
                                // models and inventory art use a single render mesh without physics.
                                if (combineFixtureVisuals)
                                    faceCount += fixture.DrawFlame(selfEmission, hearth: hearth, joins: burning, rise: section.Rise);
                                else
                                    foliageFaceCount += new FixtureMesh(foliageVertices, foliageTriangles,
                                        foliageUvs, foliageColors, position, sky, reach, fixturePool)
                                        .DrawFlame(selfEmission, foliageNormals, hearth, burning, section.Rise);
                            }
                            continue;
                        }

                        // Cross blocks are not built out of faces at all: they emit fixed geometry
                        // once per cell and skip the six-face loop entirely. Their light is sampled
                        // from their OWN cell, because the per-face bake below samples the NEIGHBOUR
                        // across a face direction and these have no face direction.
                        if (shape == BlockRenderShape.Cross || shape == BlockRenderShape.Decal || snow != 0)
                        {
                            float ownSky = VoxelLightSampler.SampleSkyExposure(
                                world, registry, position, skyLight: skyLight, reads: reads);
                            // Omnidirectional, not a face sample. Passing a face normal here makes
                            // SampleEmitterReach reject every emitter at or below the plant before
                            // line-of-sight is even tested, so a torch on the ground beside a bush
                            // would leave it unlit.
                            float foliagePool = 0f;
                            float ownReach = nearbyEmitters == null
                                ? 1.0f
                                : VoxelLightSampler.SampleMeshEmitters(
                                    world, registry, position, default, lights.At(position), out foliagePool, reads, lights.Rays);
                            Color foliageColor = VoxelLightSampler.ToVertexColor(ownSky, ownReach, selfEmission, foliagePool);
                            if (snow == 0) packGeometry = true;

                            if (snow != 0)
                            {
                                // Put weather on the passable layer. A thin visual cap should
                                // never lift the headset or intercept a teleport landing.
                                targets.AddDecal(new Vector3(x + .5f, y + snow / 16f, z + .5f));
                                for (int side = 0; side < NeighborOffsets.Length; side++)
                                {
                                    if (!ShouldRenderFace(definition, faces.Cells[index + faces.Steps[side]], side, snow, out _))
                                        continue;
                                    AddFace(foliageVertices, foliageTriangles, foliageUvs, foliageColors, position, side, definition.Id, foliageColor);
                                    var offset = NeighborOffsets[side];
                                    var normal = new Vector3(offset.X, offset.Y, offset.Z);
                                    for (int k = 0; k < 4; k++) foliageNormals.Add(normal);
                                    foliageFaceCount++;
                                }
                            }
                            else if (grovePlants)
                            {
                                PlantModel model = PlantModels.For(definition.Id) ??
                                    throw new InvalidOperationException($"No plant model for {definition.CanonicalId}.");
                                AddPlant(buffers, model, position, shape, foliageColor);
                                foliageFaceCount++;
                            }
                            else if (shape == BlockRenderShape.Cross)
                            {
                                AddCrossQuads(targets,
                                    foliageVertices, foliageTriangles, foliageUvs, foliageColors, foliageNormals,
                                    position, definition.Id, foliageColor);
                                foliageFaceCount += CrossQuadsPerBlock;
                            }
                            else
                            {
                                AddGroundDecal(targets,
                                    foliageVertices, foliageTriangles, foliageUvs, foliageColors, foliageNormals,
                                    position, definition.Id, foliageColor);
                                foliageFaceCount++;
                            }

                            continue;
                        }

                        // Resolved on the first face this cell actually emits, not once per fluid
                        // cell: PlaceFluids fills entire submerged volumes whose interior cells
                        // emit nothing, and they would all pay the lookup on every RebuildAll.
                        FluidFamily fluidFamily = FluidFamily.Freshwater;
                        bool fluidFamilyResolved = false;

                        for (int face = 0; face < NeighborOffsets.Length; face++)
                        {
                            var adjacent = faces.Cells[index + faces.Steps[face]];
                            var occluder = adjacent;
                            if (adjacent != null && adjacent.Id == BlockRegistry.Chimney)
                            {
                                var cell = position + NeighborOffsets[face];
                                var fitting = faces.Chimney(world, index + faces.Steps[face], cell);
                                // A vertical stack rests flush on the full collar. Elsewhere
                                // expose the surrounding walls through the cavity and over the slope.
                                if (fitting.Piece != HearthPiece.None &&
                                    !(face == BottomFaceIndex && cell == fitting.Stack))
                                    occluder = null;
                            }
                            if (!ShouldRenderFace(definition, occluder, face, snow, out bool wet))
                            {
                                // A ceiling touches a full cell, but there is visible air
                                // between its underside and a stream sloping out from it.
                                if (face != TopFaceIndex || !isFluid || !world.HasFlowField ||
                                    !FluidBlocks.IsFlow(definition.Id) || adjacent == null ||
                                    !adjacent.OccludesFaces || !FluidBlocks.TryGetFamily(definition.Id, out var stream) ||
                                    !HasFreeSurface(world, position, stream)) continue;
                            }
                            BlockPosition neighbor = position + NeighborOffsets[face];

                            // The cell a face looks into is normally air, because a face was only
                            // ever emitted toward something that did not occlude. Cutout leaves
                            // broke that: they stopped occluding FACES but still block LIGHT, so
                            // an interior canopy face now looks into another leaf cell — and
                            // sampling there returns cave darkness, painting every interior leaf
                            // (and every trunk face inside a canopy) pure black.
                            //
                            // Walk outward along the face normal to the first cell that actually
                            // transmits light, and dim by how far we had to go, so interior leaves
                            // read darker than the canopy surface instead of black.
                            BlockPosition lightCell = neighbor;
                            int blockedSteps = 0;
                            bool foundLitCell = true;
                            bool door = adjacent != null && Furniture.IsDoor(adjacent.Id);
                            if (!door && adjacent != null && !VoxelLightSampler.IsLightPassable(world, neighbor, adjacent))
                                lightCell = ResolveLightSampleCell(world, registry, neighbor, NeighborOffsets[face],
                                    out blockedSteps, out foundLitCell, reads);
                            float depthFade = InteriorLightFalloff(blockedSteps);

                            // Deeply buried: no lit cell within the budget. Use the falloff itself
                            // as the exposure rather than multiplying it by a zero sample, so the
                            // face reads as dim interior rather than collapsing back to black.
                            float skyExposure = depthFade;
                            if (foundLitCell && adjacent != null)
                                skyExposure *= door ? VoxelLightSampler.DoorSky(world, registry, neighbor, adjacent.Id, skyLight, reads)
                                    : blockedSteps == 0
                                    ? VoxelLightSampler.SkyAtPassableCell(world, registry, lightCell, skyLight, reads)
                                    : VoxelLightSampler.SampleSkyExposure(world, registry, lightCell, skyLight: skyLight, reads: reads);
                            if (!isFluid && wet && FluidSubmersion.TryGetOpticalSurface(world, neighbor,
                                neighbor.X + .5f, neighbor.Z + .5f, out var medium, out float surface) &&
                                medium != FluidFamily.Emberflow)
                            {
                                // Only wet faces need a path length. Preserve vertex alignment for
                                // preceding dry faces and fixtures, which may have arbitrary topology.
                                while (waterContact.Count < vertices.Count) waterContact.Add(default);
                                var data = new Vector2(surface, medium == FluidFamily.Brine ? 2f : 1f);
                                for (int i = 0; i < 4; i++) waterContact.Add(data);
                                float faceY = position.Y + .5f + .5f * NeighborOffsets[face].Y;
                                skyExposure *= VoxelLightSampler.UnderwaterSkyTransmission(surface - faceY, medium);
                            }
                            float pool = 0f;
                            float emitterReach = nearbyEmitters == null
                                ? 1.0f
                                : foundLitCell && lights.At(lightCell) is { Count: > 0 } candidates
                                    ? depthFade * VoxelLightSampler.SampleMeshEmitters(
                                        world, registry, lightCell, NeighborOffsets[face], candidates, out pool, reads, lights.Rays)
                                    : 0.0f;
                            Color vertexColor = VoxelLightSampler.ToVertexColor(skyExposure, emitterReach, selfEmission, depthFade * pool);

                            if (isFluid)
                            {
                                if (!fluidFamilyResolved)
                                {
                                    FluidBlocks.TryGetFamily(definition.Id, out fluidFamily);
                                    fluidFamilyResolved = true;
                                }

                                // A side wall standing on a lower neighbour's surface has to ride
                                // that surface down, or the wave opens a slit beneath it at every
                                // step in flowing water.
                                bool wallFootFollowsSurface =
                                    face != TopFaceIndex &&
                                    face != BottomFaceIndex &&
                                    SharesSurfaceBelow(world, neighbor, fluidFamily) &&
                                    SharesSurfaceBelow(world, position, fluidFamily);

                                AddFluidFace(
                                    fluidVertices, fluidTriangles, fluidUvs, fluidColors, fluidVertexData,
                                    world, registry, position, face, definition.Id, vertexColor, fluidFamily, wallFootFollowsSurface);
                                fluidFaceCount++;
                            }
                            else if (definition.Id == BlockRegistry.ClearpaneGlass)
                            {
                                // Keep collision and mining in the solid mesh.
                                // The pane alone blends after the opaque pass.
                                AddFace(vertices, glassTriangles, uvs, colors, position, face, definition.Id, vertexColor);
                                faceCount++;
                            }
                            else if (shape == BlockRenderShape.CutoutCube)
                            {
                                // Identical geometry to a cube — only the index list differs, so
                                // these land in submesh 1 and are drawn by the cutout material.
                                // Sharing the vertex buffer is what keeps leaves inside the chunk
                                // mesh, and therefore inside the chunk's collider.
                                AddFace(vertices, cutoutTriangles, uvs, colors, position, face, definition.Id, vertexColor,
                                    varyTileOrientation: true);
                                cutoutFaceCount++;
                            }
                            else if (face == TopFaceIndex && BlockState.CanSurface(definition.Id) &&
                                BlockState.Surface(world.GetBlockState(position)) is var finish && finish != PathSurface.None)
                            {
                                bool submerged = waterContact.Count > vertices.Count;
                                faceCount += AddPathTop(world, position, finish, definition.Id, vertexColor,
                                    vertices, triangles, uvs, colors);
                                if (submerged)
                                {
                                    var contact = waterContact[waterContact.Count - 1];
                                    while (waterContact.Count < vertices.Count) waterContact.Add(contact);
                                }
                            }
                            else if (definition.Id == BlockRegistry.StorageCrate)
                            {
                                var crate = new FixtureMesh(vertices, triangles, uvs, colors, position,
                                    skyExposure, emitterReach, depthFade * pool);
                                bool submerged = waterContact.Count > vertices.Count;
                                faceCount += crate.DrawCrateFace(face);
                                if (submerged)
                                {
                                    var contact = waterContact[waterContact.Count - 1];
                                    while (waterContact.Count < vertices.Count) waterContact.Add(contact);
                                }
                            }
                            else
                            {
                                AddFace(vertices, triangles, uvs, colors, position, face, definition.Id, vertexColor);
                                faceCount++;
                            }
                        }
                    }
                }
            }

            fluidMesh = new ChunkMeshData(
                fluidVertices, fluidTriangles, fluidUvs, fluidColors, fluidFaceCount, fluidVertexData);
            foliageMesh = new ChunkMeshData(
                foliageVertices, foliageTriangles, foliageUvs, foliageColors, foliageFaceCount,
                normals: foliageNormals)
            {
                FoliageTargets = targets, HasPackGeometry = packGeometry,
                PlantTriangles = buffers.PlantTriangles, PlantDetail = buffers.PlantDetail
            };

            // FaceCount is the terrain face total and drives the renderer's "is this chunk empty"
            // check, so a chunk holding ONLY leaves must not report zero — it would be released and
            // the canopy would vanish.
            if (waterContact.Count > 0)
                while (waterContact.Count < vertices.Count) waterContact.Add(default);
            return new ChunkMeshData(
                vertices, triangles, uvs, colors, faceCount + cutoutFaceCount,
                cutoutTriangles: cutoutTriangles, glassTriangles: glassTriangles,
                waterContact: waterContact.Count == 0 ? null : waterContact);
        }

        // The wall foot follows the lower surface only over a continuous
        // volume. A waterfall lip standing on solid rock stays planted.
        static bool SharesSurfaceBelow(VoxelWorld world, BlockPosition neighbor, FluidFamily family)
        {
            BlockPosition below = neighbor + NeighborOffsets[BottomFaceIndex];

            if (!world.Contains(below))
                return false;

            return FluidBlocks.TryGetFamily(world.GetBlock(below), out FluidFamily belowFamily) &&
                   FluidBlocks.SharesSurface(belowFamily, family);
        }

        static bool ShouldRenderFace(
            BlockDefinition current, BlockDefinition neighborDefinition, int faceIndex, int layer, out bool wet)
        {
            wet = false;
            if (faceIndex == BottomFaceIndex && layer != 0)
                return false;
            if (neighborDefinition == null) return true;
            if (layer == 0 && neighborDefinition.IsRenderable && neighborDefinition.OccludesFaces) return false;
            wet = neighborDefinition.Category == BlockCategory.Fluid;

            if (current.Id == BlockRegistry.ClearpaneGlass && neighborDefinition.Id == current.Id)
                return false;

            if (layer > 0)
            {
                if (faceIndex == TopFaceIndex) return true;
                return layer > BlockRegistry.SnowDepth(neighborDefinition.Id) && !neighborDefinition.OccludesFaces;
            }

            // At a shared elevation both water cells sample the same rim.
            // Higher layers still emit their exposed faces above the step.
            if (current.Category == BlockCategory.Fluid &&
                FluidBlocks.TryGetFamily(current.Id, out FluidFamily currentFamily) &&
                FluidBlocks.TryGetFamily(neighborDefinition.Id, out FluidFamily neighborFamily) &&
                FluidBlocks.SharesSurface(currentFamily, neighborFamily))
            {
                return false;
            }

            // Same problem, different geometry: two adjacent non-occluding cells of the same block
            // (a canopy interior) each want to emit the face on their shared plane, producing two
            // COINCIDENT coplanar quads. Fluids merge them away entirely because a lake interior
            // should not be drawn at all; leaves must NOT merge — the interior is exactly what the
            // alpha gaps are meant to reveal — so emit the shared plane exactly ONCE instead.
            //
            // Left as a duplicate pair it is not merely wasted work: the two quads carry DIFFERENT
            // vertex colours (each bakes light by walking outward in the opposite direction), both
            // write depth, and the material is two-sided, so they z-fight at equal depth and
            // flicker per eye in VR. Halving the interior face count is the secondary benefit.
            //
            // Emitting only on the positive-axis faces (indices 0, 2, 4 = +X, +Y, +Z) is what makes
            // the choice deterministic and chunk-order independent: for any shared plane exactly
            // one of the two cells sees it as a positive-direction face.
            if (!current.OccludesFaces &&
                neighborDefinition.IsRenderable &&
                !neighborDefinition.OccludesFaces &&
                current.Id.Equals(neighborDefinition.Id))
            {
                return (faceIndex & 1) == 0;
            }

            return true;
        }

        static bool HasFreeSurface(VoxelWorld world, BlockPosition p, FluidFamily family)
        {
            for (int x = p.X; x <= p.X + 1; ++x)
            for (int z = p.Z; z <= p.Z + 1; ++z)
                if (FluidSurface.Corner(world, x, p.Y, z, family) < 1f) return true;
            return false;
        }

        // A distinct name, not an AddFace overload: ChunkRenderingEditModeTests reflects AddFace
        // up by name and a second overload would throw AmbiguousMatch.
        static void AddFluidFace(
            List<Vector3> vertices,
            List<int> triangles,
            List<Vector2> uvs,
            List<Color> colors,
            List<Vector2> fluidVertexData,
            VoxelWorld world,
            BlockRegistry registry,
            BlockPosition position,
            int faceIndex,
            BlockId blockId,
            Color vertexColor,
            FluidFamily family,
            bool wallFootFollowsSurface)
        {
            AddFace(vertices, triangles, uvs, colors, position, faceIndex, blockId, vertexColor);

            // The CPU owns stream depth. The shader adds a small surface wave
            // independently, gated by face identity rather than vertex height.
            bool topFace = faceIndex == TopFaceIndex;
            bool slope = FluidBlocks.IsFlow(blockId) && world.HasFlowField;

            for (int i = 0; i < 4; i++)
            {
                bool footVertex = FaceVertices[faceIndex, i].y == 0.0f;
                bool masked = topFace || (wallFootFollowsSurface && footVertex);
                int index = vertices.Count - 4 + i;
                var p = vertices[index];
                if (masked && FluidSurface.CoveredCorner(world, registry, (int)p.x,
                    topFace ? position.Y : position.Y - 1, (int)p.z, family))
                    masked = false;
                if (slope && !footVertex)
                {
                    p.y = position.Y + FluidSurface.Corner(world, (int)p.x, position.Y, (int)p.z, family);
                    vertices[index] = p;
                }

                fluidVertexData.Add(new Vector2(masked ? 1.0f : 0.0f, (int)family));
            }
        }

        // How far outward the light search will walk before giving up. A canopy is a few cells
        // thick; beyond that the fragment is genuinely buried and the floor below is the right
        // answer anyway. Bounded because this runs per emitted face.
        internal const int MaxInteriorLightSteps = 4;
        internal const int EmitterPadding = VoxelLightSampler.MaxEmitterReachDistance + MaxInteriorLightSteps;
        // The corners of the water beside a face belong to the cells one farther out.
        internal const int FluidPadding = 2;

        // Per-cell dimming for a face buried inside light-blocking geometry. Not physical
        // attenuation — just enough separation that an interior leaf reads dimmer than the canopy
        // surface rather than identical to it or black.
        const float InteriorLightStepFalloff = 0.65f;

        // Walks outward from `start` along `offset` until it finds a cell that transmits light,
        // returning that cell and how many blockers it passed through. Returns `start` unchanged
        // (with zero steps) in the overwhelmingly common case where `start` is already passable,
        // so ordinary terrain pays one predicate call and nothing else.
        static BlockPosition ResolveLightSampleCell(
            VoxelWorld world,
            BlockRegistry registry,
            BlockPosition start,
            BlockPosition offset,
            out int blockedSteps,
            out bool foundLitCell, MeshLightReads reads)
        {
            blockedSteps = 0;
            BlockPosition cell = start;

            for (int step = 0; step < MaxInteriorLightSteps; step++)
            {
                if (!world.Contains(cell))
                {
                    foundLitCell = true;
                    return cell;
                }

                reads?.Cell(cell);
                BlockDefinition definition = registry.Get(world.GetBlock(cell));
                if (VoxelLightSampler.IsLightPassable(world, cell, definition))
                {
                    foundLitCell = true;
                    return cell;
                }

                blockedSteps++;
                cell += offset;
            }

            // Budget exhausted while still inside light-blocking geometry. Sampling here would
            // return cave darkness and multiply the falloff by zero, putting the interior straight
            // back to pure black — the exact bug the walk exists to fix, just relocated to
            // canopies thicker than the budget. A radius-3 canopy is seven cells across and two
            // overlapping trees are thicker, so this is reachable in ordinary worlds even though a
            // small test fixture never reaches it.
            foundLitCell = false;
            return cell;
        }

        static float InteriorLightFalloff(int blockedSteps)
        {
            if (blockedSteps <= 0)
                return 1.0f;

            float falloff = 1.0f;
            for (int i = 0; i < blockedSteps; i++)
                falloff *= InteriorLightStepFalloff;

            return falloff;
        }

        // Original, Enhanced and user packs retain their atlas-based cards.
        static void AddCrossQuads(
            FoliageTargetGeometry targets,
            List<Vector3> vertices,
            List<int> triangles,
            List<Vector2> uvs,
            List<Color> colors,
            List<Vector3> normals,
            BlockPosition position,
            BlockId blockId,
            Color vertexColor)
        {
            Rect uvRect = BlockVisualAtlas.GetTileRect(blockId);
            uint variant = PlacePlantTarget(targets, position, false, out var centre, out float height);
            float yaw = (variant & 1023u) / 1024f * Mathf.PI;
            for (int plane = 0; plane < CrossQuadsPerBlock; plane++)
            {
                float angle = yaw + plane * (Mathf.PI / CrossQuadsPerBlock);
                var half = new Vector3(Mathf.Cos(angle), 0.0f, Mathf.Sin(angle)) * CrossHalfWidth;
                var top = new Vector3(0.0f, height, 0.0f);

                AddFoliageQuad(vertices, triangles, uvs, colors, normals, uvRect, vertexColor,
                    centre - half,
                    centre - half + top,
                    centre + half + top,
                    centre + half);
            }
        }

        // The ray target belongs to the voxel. A different art pack or a shorter
        // growth stage must never move its top across a player's ground ray.
        // Each model can scale its visible silhouette within this same envelope.
        static uint PlacePlantTarget(FoliageTargetGeometry targets, BlockPosition position, bool decal,
            out Vector3 centre, out float height)
        {
            uint h = DeterministicHash.Hash(0, position.X, position.Y, position.Z, salt: CrossVariantSalt);
            height = Mathf.Lerp(.66f, 1f, ((h >> 10) & 255u) / 255f);
            float dx = decal ? 0f : (((h >> 18) & 63u) / 63f - .5f) * .24f;
            float dz = decal ? 0f : (((h >> 24) & 63u) / 63f - .5f) * .24f;
            centre = new Vector3(position.X, position.Y, position.Z) + new Vector3(.5f + dx, 0f, .5f + dz);
            if (decal) targets.AddDecal(centre + Vector3.up * DecalGroundOffset);
            else targets.AddPlant(centre, height);
            return h;
        }

        // Distinct from the placement salts so orientation and placement cannot correlate.
        const int CrossVariantSalt = 7717;
        const float CrossHalfWidth = 0.5f;

        // A single quad just above the cell floor, for flat groundcover (moss, lichen, leaf
        // litter). Distinct name for the same reflection reason as AddCrossQuads.
        static void AddGroundDecal(
            FoliageTargetGeometry targets,
            List<Vector3> vertices,
            List<int> triangles,
            List<Vector2> uvs,
            List<Color> colors,
            List<Vector3> normals,
            BlockPosition position,
            BlockId blockId,
            Color vertexColor)
        {
            Rect uvRect = BlockVisualAtlas.GetTileRect(blockId);
            var origin = new Vector3(position.X, position.Y, position.Z);
            float y = DecalGroundOffset;
            targets.AddDecal(origin + new Vector3(0.5f, y, 0.5f));

            // Same winding as the cube top face so it faces up.
            AddFoliageQuad(vertices, triangles, uvs, colors, normals, uvRect, vertexColor,
                origin + new Vector3(0, y, 1),
                origin + new Vector3(1, y, 1),
                origin + new Vector3(1, y, 0),
                origin + new Vector3(0, y, 0));
        }

        // Shared quad emitter for the foliage stream. Writes an explicit UP normal for every
        // vertex instead of leaving it to Mesh.RecalculateNormals: recalculated normals on
        // intersecting vertical planes point sideways, so grass would light as a pair of walls and
        // read near-black from above. Shading foliage as though it faces the sky is both the
        // cheaper and the better-looking answer.
        static void AddFoliageQuad(
            List<Vector3> vertices,
            List<int> triangles,
            List<Vector2> uvs,
            List<Color> colors,
            List<Vector3> normals,
            Rect uvRect,
            Color vertexColor,
            Vector3 bottomLeft,
            Vector3 topLeft,
            Vector3 topRight,
            Vector3 bottomRight)
        {
            int vertexStart = vertices.Count;

            vertices.Add(bottomLeft);
            vertices.Add(topLeft);
            vertices.Add(topRight);
            vertices.Add(bottomRight);

            for (int i = 0; i < 4; i++)
            {
                colors.Add(vertexColor);
                normals.Add(Vector3.up);
            }

            uvs.Add(new Vector2(uvRect.xMin, uvRect.yMin));
            uvs.Add(new Vector2(uvRect.xMin, uvRect.yMax));
            uvs.Add(new Vector2(uvRect.xMax, uvRect.yMax));
            uvs.Add(new Vector2(uvRect.xMax, uvRect.yMin));

            triangles.Add(vertexStart + 0);
            triangles.Add(vertexStart + 1);
            triangles.Add(vertexStart + 2);
            triangles.Add(vertexStart + 0);
            triangles.Add(vertexStart + 2);
            triangles.Add(vertexStart + 3);
        }

        // Signature is changed in place rather than overloaded: ChunkRenderingEditModeTests looks
        // this method up by name via reflection, and a second overload would throw AmbiguousMatch.
        // Corner 0..3 of an atlas tile, counter-clockwise from bottom-left.
        // Partition just the original top face. Border strips sample the biome's tile at
        // its original scale. Shared edges run through to the next cell, including grades
        // and junctions across chunk boundaries. All vertices remain on the collision plane.
        internal static bool ConnectsPath(BlockId id, int state) =>
            id == BlockRegistry.WorkPlank || BlockState.IsStair(id) ||
            BlockState.CanSurface(id) && BlockState.Surface(state) != PathSurface.None;

        static int AddPathTop(VoxelWorld world, BlockPosition cell, PathSurface finish, BlockId ground,
            Color light, List<Vector3> vertices, List<int> triangles, List<Vector2> uvs, List<Color> colors)
        {
            var tile = finish == PathSurface.Stone ? BlockRegistry.CutstoneBlock :
                finish == PathSurface.Gravel ? BlockRegistry.ShingleGravel : BlockRegistry.LooseLoam;
            uint seed = DeterministicHash.Hash(0, cell.X, cell.Y, cell.Z, TileOrientationSalt);
            float west = Border(-1, 0, 0), east = 1 - Border(1, 0, 2);
            float south = Border(0, -1, 4), north = 1 - Border(0, 1, 6);
            int count = 0;
            Patch(west, south, east, north, tile);
            Patch(0, 0, west, 1, ground);
            Patch(east, 0, 1, 1, ground);
            Patch(west, 0, east, south, ground);
            Patch(west, north, east, 1, ground);
            return count;

            float Border(int dx, int dz, int bit)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    var p = cell + new BlockPosition(dx, dy, dz);
                    if (!world.Contains(p)) continue;
                    var id = world.GetBlock(p);
                    if (ConnectsPath(id, world.GetBlockState(p)))
                        return 0;
                }
                return finish == PathSurface.Stone ? .0625f : (2 + ((seed >> bit) & 3u)) / 32f;
            }

            void Patch(float x0, float z0, float x1, float z1, BlockId material)
            {
                if (x0 >= x1 || z0 >= z1) return;
                var rect = BlockVisualAtlas.GetTileRect(material, TopFaceIndex);
                int start = vertices.Count;
                for (int i = 0; i < 4; i++)
                {
                    float x = i == 1 || i == 2 ? x1 : x0;
                    float z = i < 2 ? z1 : z0;
                    vertices.Add(new Vector3(cell.X + x, cell.Y + 1, cell.Z + z));
                    uvs.Add(new Vector2(rect.xMin + (1 - z) * rect.width, rect.yMin + x * rect.height));
                    colors.Add(light);
                }
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
                count++;
            }
        }

        static Vector2 TileCorner(Rect uvRect, int corner)
        {
            return corner switch
            {
                0 => new Vector2(uvRect.xMin, uvRect.yMin),
                1 => new Vector2(uvRect.xMin, uvRect.yMax),
                2 => new Vector2(uvRect.xMax, uvRect.yMax),
                _ => new Vector2(uvRect.xMax, uvRect.yMin),
            };
        }

        const int TileOrientationSalt = 8821;
        const int WaterSurfaceSalt = 8831;

        // Map the lake as one surface. Rotate and stretch the atlas motif over several
        // blocks, with a small offset at each shared corner to break up straight rows.
        // Mirrored coordinates stay inside the authored tile even across chunk edges.
        // The shader animates this basis without CPU mesh updates or extra texture fetches.
        static Vector2 WaterSurfaceUv(Rect tile, Vector3 corner)
        {
            int x = (int)corner.x, z = (int)corner.z;
            uint jitter = DeterministicHash.Hash(0, x, 0, z, WaterSurfaceSalt);
            float u = x * 0.21f + z * 0.065f + (jitter & 255u) * (0.16f / 255f);
            float v = z * 0.33f - x * 0.086f + ((jitter >> 8) & 255u) * (0.20f / 255f);
            return new Vector2(tile.xMin + tile.width * Mathf.PingPong(u, 1f),
                tile.yMin + tile.height * Mathf.PingPong(v, 1f));
        }

        static void AddFace(
            List<Vector3> vertices,
            List<int> triangles,
            List<Vector2> uvs,
            List<Color> colors,
            BlockPosition position,
            int faceIndex,
            BlockId blockId,
            Color vertexColor,
            bool varyTileOrientation = false)
        {
            int vertexStart = vertices.Count;
            // Face-aware: a turf block samples grass on top, dirt on the sides, loam underneath.
            // Clearpane's procedural bevel and streaks use the whole face.
            // Preserve local coordinates through held-item scaling and batching.
            Rect uvRect = blockId == BlockRegistry.ClearpaneGlass
                ? new Rect(0, 0, 1, 1)
                : BlockVisualAtlas.GetTileRect(blockId, faceIndex);
            var origin = new Vector3(position.X, position.Y, position.Z);

            int layer = BlockRegistry.SnowDepth(blockId);
            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = FaceVertices[faceIndex, i];
                if (layer > 0)
                    corner.y *= layer / 16f;
                vertices.Add(origin + corner);
                colors.Add(vertexColor);
            }

            // Permuting the corner order rotates and mirrors the SAME tile: eight appearances for
            // zero atlas slots and zero extra samples, which is the cheapest answer to "every leaf
            // block looks identical". Opt-in, because it is only valid for tiles with no inherent
            // orientation -- leaves qualify, a log's rings or a turf's grass fringe do not.
            if (faceIndex == TopFaceIndex && FluidBlocks.IsFluid(blockId))
            {
                for (int i = 0; i < 4; i++)
                    uvs.Add(WaterSurfaceUv(uvRect, vertices[vertexStart + i]));
            }
            else if (varyTileOrientation)
            {
                uint v = DeterministicHash.Hash(0, position.X, position.Y, position.Z, salt: TileOrientationSalt);
                v ^= (uint)faceIndex * 2654435761u;   // six sides of one block must not shuffle alike

                int rotation = (int)(v & 3u);
                bool mirror = ((v >> 2) & 1u) != 0u;

                for (int i = 0; i < 4; i++)
                {
                    int corner = (i + rotation) & 3;
                    uvs.Add(TileCorner(uvRect, mirror ? 3 - corner : corner));
                }
            }
            else
            {
                for (int i = 0; i < 4; i++)
                    uvs.Add(TileCorner(uvRect, i));
            }

            triangles.Add(vertexStart + 0);
            triangles.Add(vertexStart + 1);
            triangles.Add(vertexStart + 2);
            triangles.Add(vertexStart + 0);
            triangles.Add(vertexStart + 2);
            triangles.Add(vertexStart + 3);
        }
    }

    public sealed class ChunkRebuildQueue
    {
        const int FaceOffset = ChunkMeshBuilder.MaxInteriorLightSteps;
        internal const int ProbePadding = VoxelLightSampler.DefaultProbeDistance + FaceOffset;
        readonly List<BlockPosition> nearbyEmitters = new();
        readonly VoxelWorld world;
        readonly VoxelSkyLightMap skyLight;
        readonly VoxelEmitterIndex emitters;
        readonly ChunkWorkQueue dirtyChunks = new();
        readonly List<ChunkCoordinate> drainSnapshot = new();
        // The same coordinate can leave and re-enter view many times. One
        // generation owns all layer revisions until that column is retired.
        struct Layer
        {
            public long Requested, Visual, Solid;
        }
        readonly Dictionary<(int x, int z), (long generation, Layer[] layers)> columns = new();
        // Nearby edits and relights collect reads. Cap retained masks at 512 KiB even
        // in a streaming world. A slot collision or a new mesh revision falls back
        // to the existing conservative ranges, including during worker publication.
        readonly (long revision, MeshLightReads reads)[] lightReads = new (long, MeshLightReads)[64];
        static int ReadSlot(ChunkCoordinate c) => (c.X & 3) | ((c.Z & 3) << 2) | ((c.Y & 3) << 4);

        internal MeshLightReads BeginRelight(ChunkCoordinate chunk, long read)
        {
            ref var slot = ref lightReads[ReadSlot(chunk)];
            slot.revision = read;
            slot.reads ??= new MeshLightReads();
            slot.reads.Reset(chunk.Y * world.ChunkSize - ChunkMeshBuilder.EmitterPadding);
            return slot.reads;
        }

        // The worker owns a separate mask until its mesh is accepted. Recycle the
        // displaced mask only after the main thread has swapped the revision too.
        internal MeshLightReads AdoptReads(ChunkCoordinate chunk, long read, MeshLightReads reads)
        {
            ref var slot = ref lightReads[ReadSlot(chunk)];
            var spare = slot.reads;
            slot = (read, reads);
            return spare;
        }

        long revision;
        static readonly Predicate<BlockId> Trunk = id => id == BlockRegistry.BranchwoodLog;
        static readonly Predicate<BlockId> Canopy = id => id == BlockRegistry.Leafmoss;
        static readonly Predicate<BlockId> Vegetation = id =>
            BlockRegistry.Default.TryGet(id, out var definition) && definition.Category == BlockCategory.Organic;

        public ChunkRebuildQueue(VoxelWorld world, VoxelSkyLightMap skyLight = null, VoxelEmitterIndex emitters = null)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.skyLight = skyLight;
            this.emitters = emitters;
            hearthOpenings = world.Openings;
            world.BlockChanged += OnBlockChanged;
            world.FlowLevelChanged += MarkFluidSurface;
        }

        public int Count => dirtyChunks.Count;

        // Unsubscribes from the world; call when the renderer is reconfigured onto a new world
        // so the stale queue does not keep marking chunks for it.
        public void Detach()
        {
            world.BlockChanged -= OnBlockChanged;
            world.FlowLevelChanged -= MarkFluidSurface;
        }

        // A live slope shares corners with the eight adjacent cells. A solid
        // face one cell farther away can therefore depend on the changed
        // height, even across a chunk boundary and down a submerged shaft.
        // Adding a cell can also turn the flow just below it into a full rim.
        void MarkFluidSurface(BlockPosition p)
        {
            int corners = world.HasFlowField ? 1 : 0;
            int radius = 1 + corners;
            int low = p.Y - 1;
            int limit = Math.Max(0, p.Y - FluidSubmersion.OpticalScanCells - radius);
            for (int z = p.Z - corners; z <= p.Z + corners && low > limit; z++)
            for (int x = p.X - corners; x <= p.X + corners && low > limit; x++)
            {
                for (int y = p.Y - 1; y > limit; y--)
                {
                    var cell = new BlockPosition(x, y, z);
                    if (!world.Contains(cell) || !FluidBlocks.IsFluid(world.GetBlock(cell))) break;
                    low = Math.Min(low, y - 1);
                }
            }
            MarkBox(p, radius, low, p.Y + 1, radius);
        }

        ref Layer State(ChunkCoordinate chunk)
        {
            var key = (chunk.X, chunk.Z);
            if (!columns.TryGetValue(key, out var column))
            {
                column = (++revision, new Layer[(world.Bounds.Height + world.ChunkSize - 1) / world.ChunkSize]);
                columns.Add(key, column);
            }
            return ref column.layers[chunk.Y];
        }

        public void MarkDirty(ChunkCoordinate chunk) => Request(chunk, false);
        internal void MarkInitial(ChunkCoordinate chunk) => Request(chunk, true);

        // Keep lighting separate for edit priority, support ordering and worker scheduling.
        readonly HashSet<ChunkCoordinate> unhurried = new();
        readonly HashSet<ChunkCoordinate> lightingOnly = new();
        /// <summary>Set while the world simulates a tick.</summary>
        internal bool Simulating { get; set; }
        internal bool IsUnhurried(ChunkCoordinate chunk) => unhurried.Contains(chunk);
        internal bool IsLightingOnly(ChunkCoordinate chunk) => lightingOnly.Contains(chunk);
        internal bool IsDirty(ChunkCoordinate chunk) => dirtyChunks.Contains(chunk);

        // Preparing one pending neighbour must leave its FIFO position, support
        // dependencies and original request revision intact until publication.
        internal ChunkCoordinate? Preparing { get; private set; }
        internal ChunkCoordinate PeekPending(ChunkCoordinate eye) => dirtyChunks.Peek(eye);
        internal void WatchPreparation(ChunkCoordinate chunk) => Preparing = chunk;

        void InvalidatePreparation(ChunkCoordinate chunk)
        {
            if (Preparing is ChunkCoordinate pending && pending.Equals(chunk)) Preparing = null;
        }

        void Request(ChunkCoordinate chunk, bool initial, bool lighting = false, BlockPosition? blocker = null,
            int? lowestAffectedY = null)
        {
            // Even a coalesced lighting change can invalidate a frozen snapshot.
            InvalidatePreparation(chunk);
            if (lighting)
            {
                // A later lighting notification cannot downgrade queued geometry.
                if (dirtyChunks.Contains(chunk)) return;
                if (blocker.HasValue)
                {
                    ref var slot = ref lightReads[ReadSlot(chunk)];
                    if (slot.reads != null && !slot.reads.Contains(blocker.Value, lowestAffectedY) &&
                        IsCurrentVisual(chunk, slot.revision)) return;
                }
                lightingOnly.Add(chunk);
            }
            else
            {
                // Promote in edit order. Illumination alone never supports a crown or a floor.
                if (lightingOnly.Remove(chunk)) dirtyChunks.Remove(chunk);
                if (Simulating)
                {
                    if (!dirtyChunks.Contains(chunk)) unhurried.Add(chunk);
                }
                else if (unhurried.Remove(chunk)) dirtyChunks.Remove(chunk);
            }
            if (dirtyChunks.Enqueue(chunk, initial)) State(chunk).Requested = ++revision;
        }

        internal void ForgetColumn(int x, int z) => columns.Remove((x, z));
        internal long NextRevision() => ++revision;

        // The revision is from when the blocks were read. A later request still needs its own upload.
        internal void Published(ChunkCoordinate chunk, bool awaitingCook, long read)
        {
            ref Layer layer = ref State(chunk);
            layer.Visual = read;
            if (!awaitingCook) layer.Solid = layer.Visual;
        }

        internal void Cooked(ChunkCoordinate chunk)
        {
            ref Layer layer = ref State(chunk);
            layer.Solid = layer.Visual;
        }

        internal (long generation, long visual, long solid) Revisions(ChunkCoordinate chunk)
        {
            if (!columns.TryGetValue((chunk.X, chunk.Z), out var column) ||
                (uint)chunk.Y >= column.layers.Length) return default;
            var layer = column.layers[chunk.Y];
            return (column.generation, layer.Visual, layer.Solid);
        }
        // A secondary picture is valid only for the still-current visible surface.
        internal bool IsCurrentVisual(ChunkCoordinate chunk, long read)
        {
            if (!columns.TryGetValue((chunk.X, chunk.Z), out var column) ||
                (uint)chunk.Y >= column.layers.Length) return false;
            var layer = column.layers[chunk.Y];
            return layer.Visual == read && layer.Requested <= read;
        }

        internal bool HasInitialMeshes => dirtyChunks.HasPriority;

        // Drops a single chunk from the dirty set without rebuilding it. The eager spawn-region
        // bake uses this to claim its chunks so the later incremental drain does not rebuild them
        // again. Returns true if the chunk was queued.
        public bool ClearDirty(ChunkCoordinate chunk)
        {
            InvalidatePreparation(chunk);
            unhurried.Remove(chunk);
            lightingOnly.Remove(chunk);
            if (!dirtyChunks.Remove(chunk)) return false;
            State(chunk).Requested = 0;
            return true;
        }

        bool NeedsUpload(ChunkCoordinate chunk, long requested)
        {
            if (chunk.Y < 0 || !columns.TryGetValue((chunk.X, chunk.Z), out var column)) return false;
            var layer = column.layers[chunk.Y];
            return layer.Requested != 0 && layer.Visual < requested && !IsLightingOnly(chunk);
        }

        internal bool NeedsSupport(ChunkCoordinate chunk) => world.ChunkPaletteMatches(chunk, Vegetation);

        // Select exactly one upload. Keep the old mesh in service and the
        // dependent in its original FIFO position while its support is built.
        // A support uploaded since this request satisfies it even if a later
        // lighting edit immediately dirtied that support again.
        ChunkCoordinate SupportFirst(ChunkCoordinate chunk, long requested)
        {
            while (NeedsSupport(chunk))
            {
                var below = new ChunkCoordinate(chunk.X, chunk.Y - 1, chunk.Z);
                if (NeedsUpload(below, requested))
                {
                    chunk = below;
                    continue;
                }
                if (!world.ChunkPaletteMatches(chunk, Canopy)) break;
                bool trunk = world.ChunkPaletteMatches(chunk, Trunk);
                var support = chunk;
                // A crown can cross either axis, including both at once.
                // Secure every neighbouring root layer before showing it.
                // Only crown-only chunks wait on a trunk at the same height,
                // so two trees with overlapping crowns cannot deadlock.
                for (int z = chunk.Z - 1; z <= chunk.Z + 1; z++)
                for (int x = chunk.X - 1; x <= chunk.X + 1; x++)
                {
                    if (x == chunk.X && z == chunk.Z) continue;
                    var next = new ChunkCoordinate(x, chunk.Y, z);
                    var ground = new ChunkCoordinate(x, chunk.Y - 1, z);
                    bool rootPending = NeedsUpload(ground, requested);
                    bool trunkPending = !trunk && NeedsUpload(next, requested);
                    if (!rootPending && !trunkPending) continue;
                    bool hasTrunk = world.ChunkPaletteMatches(next, Trunk);
                    if (rootPending && (hasTrunk || world.ChunkPaletteMatches(ground, Trunk)))
                        support = ground;
                    else if (trunkPending && hasTrunk && support.Y == chunk.Y)
                        support = next;
                }
                if (support.Equals(chunk)) break;
                chunk = support;
            }
            return chunk;
        }

        /// <summary>Whether something the player changed nearby waits among growth or water.</summary>
        internal bool EditWaits(ChunkCoordinate? viewer, int direct, out ChunkCoordinate edited,
            bool includeGeometry = false)
        {
            edited = default;
            return (includeGeometry || unhurried.Count + lightingOnly.Count > 0) &&
                dirtyChunks.Count > unhurried.Count + lightingOnly.Count && viewer is ChunkCoordinate eye &&
                dirtyChunks.TryFirstEdit(eye, direct, unhurried, lightingOnly, out edited);
        }

        internal ChunkCoordinate PeekNext(ChunkCoordinate? viewer, int direct = 0, bool includeGeometry = false)
        {
            var next = dirtyChunks.Peek(viewer);
            // What the player did nearby never waits behind growth or water.
            bool edit = EditWaits(viewer, direct, out var edited, includeGeometry);
            if (edit) next = edited;
            next = SupportFirst(next, State(next).Requested);
            // What an edit stands on is as urgent as the edit.
            if (edit) unhurried.Remove(next);
            return next;
        }

        internal ChunkCoordinate TakeNext(ChunkCoordinate? viewer)
        {
            var ready = PeekNext(viewer);
            ClearDirty(ready);
            return ready;
        }

        internal bool TakeSupport(ChunkCoordinate chunk, out ChunkCoordinate support)
        {
            support = SupportFirst(chunk, State(chunk).Requested);
            return !support.Equals(chunk) && ClearDirty(support);
        }

        public IReadOnlyCollection<ChunkCoordinate> DrainDirtyChunks()
        {
            return DrainDirtyChunks(int.MaxValue);
        }

        public IReadOnlyCollection<ChunkCoordinate> DrainDirtyChunks(int maxCount)
        {
            // The per-world-tick RebuildDirty pump drains this every tick even when nothing is
            // dirty; return the shared empty array in that case so a static world allocates no
            // garbage per tick.
            if (dirtyChunks.Count == 0 || maxCount <= 0)
                return Array.Empty<ChunkCoordinate>();

            DrainDirtyChunks(drainSnapshot, maxCount);
            return drainSnapshot;
        }

        public int DrainDirtyChunks(List<ChunkCoordinate> destination, int maxCount)
        {
            if (destination == null)
                throw new ArgumentNullException(nameof(destination));

            destination.Clear();

            if (dirtyChunks.Count == 0 || maxCount <= 0)
                return 0;

            while (destination.Count < maxCount && dirtyChunks.Count > 0)
                destination.Add(TakeNext(null));
            return destination.Count;
        }

        void OnBlockChanged(BlockChange change)
        {
            // Fuel percentages change while the same fire keeps burning.
            // Only ignition and burnout affect this cell or adjoining meshes.
            if (change.PreviousBlock == BlockRegistry.Fireplace && change.NewBlock == BlockRegistry.Fireplace &&
                FireplaceFuel.Lit(change.PreviousState) == FireplaceFuel.Lit(change.NewState)) return;

            ChunkCoordinate changedChunk = world.GetChunkCoordinate(change.Position);
            MarkDirty(changedChunk);

            BlockPosition local = ChunkCoordinate.LocalPositionFromBlockPosition(change.Position, world.ChunkSize);
            MarkNeighborIfNeeded(local.X == 0, change.Position + new BlockPosition(-1, 0, 0));
            MarkNeighborIfNeeded(local.X == world.ChunkSize - 1, change.Position + new BlockPosition(1, 0, 0));
            MarkNeighborIfNeeded(local.Y == 0, change.Position + new BlockPosition(0, -1, 0));
            MarkNeighborIfNeeded(local.Y == world.ChunkSize - 1, change.Position + new BlockPosition(0, 1, 0));
            MarkNeighborIfNeeded(local.Z == 0, change.Position + new BlockPosition(0, 0, -1));
            MarkNeighborIfNeeded(local.Z == world.ChunkSize - 1, change.Position + new BlockPosition(0, 0, 1));

            if (change.PreviousBlock != change.NewBlock &&
                (change.PreviousBlock == BlockRegistry.Fireplace || change.NewBlock == BlockRegistry.Fireplace ||
                 change.PreviousBlock == BlockRegistry.Chimney || change.NewBlock == BlockRegistry.Chimney))
                MarkHearthEdit(change);

            // A path reads all four neighbours one step above and below.
            // Where a horizontal and vertical seam meet, neither of the
            // usual face neighbours contains the other end of that step.
            int end = world.ChunkSize - 1;
            if ((local.Y == 0 || local.Y == end) &&
                ChunkMeshBuilder.ConnectsPath(change.PreviousBlock, change.PreviousState) !=
                ChunkMeshBuilder.ConnectsPath(change.NewBlock, change.NewState))
            {
                int dy = local.Y == 0 ? -1 : 1;
                MarkNeighborIfNeeded(local.X == 0, change.Position + new BlockPosition(-1, dy, 0));
                MarkNeighborIfNeeded(local.X == end, change.Position + new BlockPosition(1, dy, 0));
                MarkNeighborIfNeeded(local.Z == 0, change.Position + new BlockPosition(0, dy, -1));
                MarkNeighborIfNeeded(local.Z == end, change.Position + new BlockPosition(0, dy, 1));
            }

            BlockPosition p = change.Position;
            if (emitters != null && emitters.ApplyChange(change) &&
                VoxelEmitterIndex.ChangesWickBelow(world, change, out BlockPosition wick))
                MarkEmitterRange(wick, LightSources.Torch.Radius);
            if (skyLight == null)
            {
                // Without the column cache, the edit can affect the full shaft.
                MarkBox(p, ProbePadding, 0, p.Y + FaceOffset, ProbePadding, lighting: true);
                if (emitters != null)
                    MarkEmitterRange(p);
                return;
            }

            BlockDefinition before = skyLight.Registry.Get(change.PreviousBlock);
            BlockDefinition after = skyLight.Registry.Get(change.NewBlock);
            if (before.Category == BlockCategory.Fluid || after.Category == BlockCategory.Fluid)
                MarkFluidSurface(p);
            else if (before.OccludesFaces != after.OccludesFaces && p.Y > 0)
            {
                var below = new BlockPosition(p.X, p.Y - 1, p.Z);
                if (FluidBlocks.IsFluid(world.GetBlock(below)))
                    MarkBox(below, 1, below.Y, p.Y, 1);
            }

            bool passabilityChanged = VoxelLightSampler.IsLightPassable(before) != VoxelLightSampler.IsLightPassable(after);
            if (passabilityChanged || before.LightTransmission != after.LightTransmission)
            {
                int low = skyLight.ApplyChangeAndGetLowestAffectedY(change);
                // VoxelLightSampler probes up, +/- X and +/- Z, never diagonally.
                // A face can first walk through a few interior cells along its normal.
                MarkBox(p, FaceOffset, low - ProbePadding, p.Y + FaceOffset, FaceOffset, lighting: true, blocker: p, lowestAffectedY: low);
                MarkBox(p, ProbePadding, low - FaceOffset, p.Y + FaceOffset, FaceOffset, lighting: true, blocker: p, lowestAffectedY: low);
                MarkBox(p, FaceOffset, low - FaceOffset, p.Y + FaceOffset, ProbePadding, lighting: true, blocker: p, lowestAffectedY: low);
            }
            else skyLight.ApplyPrecipitationChange(change);

            // Point lights cast diagonal shadows. A wall can change a ray even if
            // neither material emits, but only within reach of a nearby source.
            if (emitters == null) return;
            // An edit beside a mounted lamp can move the wick itself. Rays
            // on the other side need updating even if none hit the support.
            if (emitters.Count != 0 && LightSources.CanSupport(before) != LightSources.CanSupport(after))
                foreach (var dir in ChunkMeshBuilder.NeighborOffsets)
                {
                    var neighbor = p + dir;
                    if (!world.TryGetLoadedBlock(neighbor, out var id) || !LightSources.IsFixture(id)) continue;
                    if (LightSources.Support(world, skyLight.Registry, neighbor, change) !=
                        LightSources.Support(world, skyLight.Registry, neighbor))
                        MarkEmitterRange(neighbor, LightSources.Get(id).Radius);
                }
            if (before.EmissiveLight != after.EmissiveLight ||
                before.EmissiveLight > 0 && (change.PreviousBlock != change.NewBlock ||
                    VoxelEmitterIndex.Active(world, p, before.Id, change.PreviousState) !=
                    VoxelEmitterIndex.Active(world, p, after.Id, change.NewState)))
                MarkEmitterRange(p, Math.Max(LightSources.Get(before.Id).Radius, LightSources.Get(after.Id).Radius));
            else if (passabilityChanged || Furniture.IsDoor(before.Id) || Furniture.IsDoor(after.Id))
                MarkOccludedLight(p);
        }

        // A change at one end can move the entire lintel, even when no light changed.
        // Only follow loaded masonry. Keep scratch storage local to this queue.
        List<BlockPosition> hearthFootprint;
        HashSet<ChunkCoordinate> hearthChunks;
        VoxelWorld.HearthOpenings hearthOpenings;

        void MarkHearthEdit(BlockChange change)
        {
            hearthChunks ??= new HashSet<ChunkCoordinate>();
            hearthChunks.Clear();
            var p = change.Position;
            if (change.PreviousBlock == BlockRegistry.Fireplace ||
                change.NewBlock == BlockRegistry.Fireplace && !CollectHearth(p, p))
            {
                // Removing a bridge splits the old footprint. Conversely an
                // oversized join disables shaping for both former assemblies.
                CollectHearthColumn(p, p);
                foreach (var d in ChunkMeshBuilder.NeighborOffsets)
                    if (d.Y == 0) CollectHearth(p + d, p, ignore: p);
            }
            if (change.PreviousBlock == BlockRegistry.Chimney || change.NewBlock == BlockRegistry.Chimney)
            {
                // The first row above the maximum opening can still select the stack.
                for (int dy = 1; dy <= HearthLayout.MaxRise + 1; ++dy)
                {
                    var below = new BlockPosition(p.X, p.Y - dy, p.Z);
                    if (!world.TryGetLoadedBlock(below, out var id)) break;
                    if (id == BlockRegistry.Fireplace) CollectHearth(below, p);
                    if (id != BlockRegistry.Chimney) break;
                }
            }
            foreach (var chunk in hearthChunks) MarkDirty(chunk);
            RelightHearthOpenings();
        }

        // One chimney edit can turn a remote opaque shoulder into open air.
        // Revisit only probes and light rays that could cross a changed cell.
        void RelightHearthOpenings()
        {
            var now = world.Openings;
            if (ReferenceEquals(now, hearthOpenings)) return;
            foreach (var p in hearthOpenings)
                if (!now.Contains(p)) RelightOpening(p);
            foreach (var p in now)
                if (!hearthOpenings.Contains(p)) RelightOpening(p);
            hearthOpenings = now;
        }

        void RelightOpening(BlockPosition p)
        {
            // Vertical sky still stops at the hood. Sideways sky probes may
            // now reach a different column through the opening.
            MarkBox(p, FaceOffset, p.Y - ProbePadding, p.Y + FaceOffset, FaceOffset, lighting: true, blocker: p);
            MarkBox(p, ProbePadding, p.Y - FaceOffset, p.Y + FaceOffset, FaceOffset, lighting: true, blocker: p);
            MarkBox(p, FaceOffset, p.Y - FaceOffset, p.Y + FaceOffset, ProbePadding, lighting: true, blocker: p);
            if (emitters == null) return;
            if (skyLight == null) MarkEmitterRange(p);
            else MarkOccludedLight(p);
        }

        bool CollectHearth(BlockPosition start, BlockPosition edit, BlockPosition? ignore = null)
        {
            hearthFootprint ??= new List<BlockPosition>(HearthLayout.MaxSections);
            if (!HearthLayout.Collect(world, start, BlockRegistry.Fireplace, hearthFootprint, ignore)) return false;
            foreach (var cell in hearthFootprint) CollectHearthColumn(cell, edit);
            return true;
        }

        void CollectHearthColumn(BlockPosition cell, BlockPosition edit)
        {
            hearthChunks.Add(world.GetChunkCoordinate(cell));
            for (int dy = 1; dy <= HearthLayout.MaxRise; ++dy)
            {
                var above = new BlockPosition(cell.X, cell.Y + dy, cell.Z);
                // Cross a newly removed chimney once to include its detached top.
                if (above != edit && (!world.TryGetLoadedBlock(above, out var id) || id != BlockRegistry.Chimney)) break;
                hearthChunks.Add(world.GetChunkCoordinate(above));
            }
        }

        // A streamed column does not raise BlockChanged. Follow only hearths
        // touching the seam, including a surviving half on the unloaded edge.
        void CollectHearthSeams(int x, int z, Dictionary<(int x, int z), ulong> reached)
        {
            RelightHearthOpenings();
            int size = world.ChunkSize;
            hearthChunks?.Clear();
            hearthFootprint?.Clear();
            var bases = world.Fireplaces();
            while (bases.MoveNext())
            {
                var cell = bases.Current;
                int dx = cell.X - x * size, dz = cell.Z - z * size;
                int ax = Mathf.Clamp(dx, 0, size - 1) - dx;
                int az = Mathf.Clamp(dz, 0, size - 1) - dz;
                if (Math.Abs(ax) + Math.Abs(az) != 1 || hearthFootprint?.Contains(cell) == true) continue;
                var other = cell + new BlockPosition(ax, 0, az);
                if (world.TryGetLoadedBlock(other, out var id) && id != BlockRegistry.Fireplace) continue;
                hearthChunks ??= new HashSet<ChunkCoordinate>();
                if (!CollectHearth(cell, cell)) CollectHearth(cell, cell, ignore: other);
            }
            if (hearthChunks == null) return;
            foreach (var chunk in hearthChunks)
            {
                var key = (chunk.X, chunk.Z);
                reached.TryGetValue(key, out ulong layers);
                reached[key] = layers | (1ul << chunk.Y);
            }
        }

        void MarkOccludedLight(BlockPosition p)
        {
            if (emitters.Count == 0) return;
            nearbyEmitters.Clear();
            var min = new BlockPosition(p.X - FaceOffset, p.Y - FaceOffset, p.Z - FaceOffset);
            var max = new BlockPosition(p.X + FaceOffset, p.Y + FaceOffset, p.Z + FaceOffset);
            emitters.CollectVisualSources(min, max, nearbyEmitters);
            for (int i = 0; i < nearbyEmitters.Count; i++)
            {
                var source = nearbyEmitters[i];
                // A departing column's emitters are indexed until seam collection ends.
                if (!world.Contains(source)) continue;
                // A ray through p has already spent at least the distance from the
                // emitter to this cell. The indirect ray may start half a cell
                // deeper. Use local differences so frontier coordinates stay exact.
                var lamp = skyLight.Registry.Get(world.GetBlock(source));
                var offset = new Vector3(source.X - p.X, source.Y - p.Y, source.Z - p.Z) +
                    (VoxelLightSampler.EmitterOffset(world, skyLight.Registry, source, lamp.Id));
                float dx = Mathf.Max(0f, Mathf.Abs(offset.x - .5f) - .5f);
                float dy = Mathf.Max(0f, Mathf.Abs(offset.y - .5f) - .5f);
                float dz = Mathf.Max(0f, Mathf.Abs(offset.z - .5f) - .5f);
                float reach = LightSources.Get(lamp.Id).Radius + 1.5f;
                float left = reach - Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                if (left < 0f) continue;
                // A change outside the six neighbours cannot open or close a
                // sealed source. An edit to its shell still needs both bakes.
                bool shell = Math.Abs(source.X - p.X) + Math.Abs(source.Y - p.Y) + Math.Abs(source.Z - p.Z) <= 1;
                if (!shell && ChunkMeshBuilder.LightTiles.Sealed(world, skyLight.Registry, source, lamp, LightSources.Get(lamp.Id).Radius + 1))
                    continue;

                // A straight voxel ray never doubles back along an axis. The
                // receiving face can still lie behind its sample by FaceOffset.
                int span = Math.Min(ChunkMeshBuilder.EmitterPadding, FaceOffset + Mathf.CeilToInt(left));
                MarkBounds(p.X - (source.X < p.X ? FaceOffset : span), p.X + (source.X > p.X ? FaceOffset : span),
                    p.Y - (source.Y < p.Y ? FaceOffset : span), p.Y + (source.Y > p.Y ? FaceOffset : span),
                    p.Z - (source.Z < p.Z ? FaceOffset : span), p.Z + (source.Z > p.Z ? FaceOffset : span),
                    true, shell ? null : p);
            }
        }

        internal void MarkEmitterRange(BlockPosition p, int radius = LightSources.MaxRadius) =>
            ReachEmitter(p, radius, null);

        // Edits request relighting immediately. Streaming batches the same
        // receivers with the other layers waiting for a column's neighbours.
        void ReachEmitter(BlockPosition p, int radius, Dictionary<(int x, int z), ulong> reached)
        {
            int size = world.ChunkSize;
            int r = radius + 1 + ChunkMeshBuilder.MaxInteriorLightSteps;
            // The light may be mounted anywhere in its voxel. Reject chunks by
            // the minimum distance between boxes, never by their centres. A
            // buried face can probe outwards along exactly one of the axes.
            static int Gap(int source, int start, int width) =>
                Math.Max(0, Math.Max(start - source - 1, source - (start + width)));

            for (int z = FloorDiv(p.Z - r, size); z <= FloorDiv(p.Z + r, size); z++)
            for (int x = FloorDiv(p.X - r, size); x <= FloorDiv(p.X + r, size); x++)
            {
                if (!world.Contains(new BlockPosition(x * size, 0, z * size))) continue;
                int dx = Gap(p.X, x * size, size), dz = Gap(p.Z, z * size, size);
                int lastY = Math.Min(world.Bounds.Height - 1, p.Y + r) / size;
                for (int y = Math.Max(0, p.Y - r) / size; y <= lastY; y++)
                {
                    int dy = Gap(p.Y, y * size, size);
                    int axis = Math.Max(dy, Math.Max(dx, dz));
                    int shorter = Math.Max(0, axis - ChunkMeshBuilder.MaxInteriorLightSteps);
                    int nearest2 = dx * dx + dy * dy + dz * dz - axis * axis + shorter * shorter;
                    if (nearest2 > radius * radius) continue;
                    if (reached == null) Request(new ChunkCoordinate(x, y, z), false, lighting: true);
                    else
                    {
                        reached.TryGetValue((x, z), out ulong mask);
                        reached[(x, z)] = mask | 1ul << y;
                    }
                }
            }
        }

        void MarkBox(BlockPosition p, int padX, int minY, int maxY, int padZ, bool lighting = false,
            BlockPosition? blocker = null, int? lowestAffectedY = null) =>
            MarkBounds(p.X - padX, p.X + padX, minY, maxY, p.Z - padZ, p.Z + padZ, lighting, blocker, lowestAffectedY);

        void MarkBounds(int minX, int maxX, int minY, int maxY, int minZ, int maxZ, bool lighting,
            BlockPosition? blocker = null, int? lowestAffectedY = null)
        {
            int size = world.ChunkSize;
            int firstY = Math.Max(0, minY) / size;
            int lastY = Math.Min(world.Bounds.Height - 1, maxY) / size;
            if (world.HasFrontier)
            {
                // Frontier columns can sit on any side of the core. Mark only chunks that exist.
                int fx = FloorDiv(minX, size), lx = FloorDiv(maxX, size);
                int fz = FloorDiv(minZ, size), lz = FloorDiv(maxZ, size);
                for (int z = fz; z <= lz; z++)
                for (int x = fx; x <= lx; x++)
                {
                    if (!world.Contains(new BlockPosition(x * size, 0, z * size))) continue;
                    for (int y = firstY; y <= lastY; y++)
                        Request(new ChunkCoordinate(x, y, z), false, lighting, blocker, lowestAffectedY);
                }
                return;
            }
            int firstX = Math.Max(0, minX) / size;
            int lastX = Math.Min(world.Bounds.Width - 1, maxX) / size;
            int firstZ = Math.Max(0, minZ) / size;
            int lastZ = Math.Min(world.Bounds.Depth - 1, maxZ) / size;
            for (int y = firstY; y <= lastY; y++)
            for (int z = firstZ; z <= lastZ; z++)
            for (int x = firstX; x <= lastX; x++)
                Request(new ChunkCoordinate(x, y, z), false, lighting, blocker, lowestAffectedY);
        }

        static int FloorDiv(int value, int size) => value >= 0 ? value / size : -((-value + size - 1) / size);

        /// <summary>Refreshes the seam and diagonal lighting probes. Call before removing the
        /// departed column's emitter index so lights with longer reach are invalidated too.</summary>
        public void MarkColumn(int chunkX, int chunkZ)
        {
            columnScratch.Clear();
            CollectColumn(chunkX, chunkZ, columnScratch);
            foreach (var pair in columnScratch)
                for (int y = 0; y < 64; y++)
                    if ((pair.Value >> y & 1) != 0) MarkDirty(new ChunkCoordinate(pair.Key.x, y, pair.Key.z));
        }

        readonly Dictionary<(int x, int z), ulong> columnScratch = new();

        /// <summary>The loaded columns whose meshes a column reaches, with the layers it reaches.</summary>
        internal void CollectColumn(int chunkX, int chunkZ, Dictionary<(int x, int z), ulong> reached)
        {
            int size = world.ChunkSize, layers = (world.Bounds.Height + size - 1) / size;
            // Geometry, fluid corners and sky probes all need the full seam.
            ulong all = layers >= 64 ? ulong.MaxValue : (1ul << layers) - 1;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = chunkX + dx, z = chunkZ + dz;
                if (world.Contains(new BlockPosition(x * size, 0, z * size))) reached[(x, z)] = all;
            }

            CollectHearthSeams(chunkX, chunkZ, reached);

            // Only lights that can cross an entire intervening chunk add any
            // receivers. Include the outward probe used on buried faces.
            if (emitters == null || emitters.Count == 0) return;
            for (int y = 0; y < layers; y++)
            {
                var sources = emitters.InChunk(new ChunkCoordinate(chunkX, y, chunkZ));
                for (int i = 0; i < sources.Count; i++)
                {
                    var (position, radius) = sources[i];
                    if (radius + FaceOffset >= size) ReachEmitter(position, radius, reached);
                }
            }
        }

        void MarkNeighborIfNeeded(bool condition, BlockPosition neighbor)
        {
            if (!condition || !world.Contains(neighbor))
                return;

            MarkDirty(world.GetChunkCoordinate(neighbor));
        }
    }

    public readonly struct VoxelRenderStats
    {
        public VoxelRenderStats(int chunkCount, int triangleCount, int queuedRebuildCount)
        {
            ChunkCount = chunkCount;
            TriangleCount = triangleCount;
            QueuedRebuildCount = queuedRebuildCount;
        }

        public int ChunkCount { get; }
        public int TriangleCount { get; }
        public int QueuedRebuildCount { get; }
    }
}
