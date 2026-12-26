using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using Unity.Profiling;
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

        // Explicit per-vertex normals. Only the foliage mesh supplies these: Mesh.RecalculateNormals
        // on intersecting vertical quads yields horizontal normals, which lights grass as a set
        // of vertical planes and reads near-black from above. Null on meshes that are happy to be
        // recalculated (cube faces are).
        public List<Vector3> Normals { get; }

        internal FoliageTargetGeometry FoliageTargets { get; set; }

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
            // Cutout indices share the terrain vertex buffer, so only the index list is pooled here.
            public readonly List<int> CutoutTriangles = new();
            public readonly List<int> GlassTriangles = new();
            // Cross-quad / decal foliage is its own mesh on its own GameObject, so it needs a full set.
            public readonly FoliageTargetGeometry FoliageTargets = new();
            public readonly List<Vector3> FoliageVertices = new();
            public readonly List<int> FoliageTriangles = new();
            public readonly List<Vector2> FoliageUvs = new();
            public readonly List<Color> FoliageColors = new();
            public readonly List<Vector3> FoliageNormals = new();
        }

        // For callers that bring none of their own.
        [ThreadStatic] static Buffers pooled;

        static readonly BlockPosition[] NeighborOffsets =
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

        // How far a ground decal floats above the cell floor: enough to beat depth precision at
        // Quest's far plane, little enough that it never reads as hovering.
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
            bool combineFixtureVisuals = false)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            if (registry == null)
                throw new ArgumentNullException(nameof(registry));

            Buffers buffers = pooled ??= new();
            buffers.Emitters.Clear();
            if (emitters != null) CollectEmitters(world, chunk, emitters, buffers.Emitters);
            var solid = Build(buffers, world, registry, chunk, out fluidMesh, out foliageMesh, skyLight,
                emitters == null ? null : buffers.Emitters, combineFixtureVisuals);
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
            const int reach = EmitterPadding;
            emitters.CollectInRange(
                new BlockPosition(startX - reach, startY - reach, startZ - reach),
                new BlockPosition(End(startX, size, world.Bounds.Width) - 1 + reach,
                    Math.Min(startY + size, world.Bounds.Height) - 1 + reach,
                    End(startZ, size, world.Bounds.Depth) - 1 + reach),
                results);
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
            bool combineFixtureVisuals = false)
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
            int foliageFaceCount = 0;

            int startX = chunk.X * world.ChunkSize;
            int startY = chunk.Y * world.ChunkSize;
            int startZ = chunk.Z * world.ChunkSize;
            int endX = End(startX, world.ChunkSize, world.Bounds.Width);
            int endY = Math.Min(startY + world.ChunkSize, world.Bounds.Height);
            int endZ = End(startZ, world.ChunkSize, world.Bounds.Depth);

            for (int y = Math.Max(0, startY); y < endY; y++)
            {
                for (int z = startZ; z < endZ; z++)
                {
                    for (int x = startX; x < endX; x++)
                    {
                        var position = new BlockPosition(x, y, z);
                        BlockDefinition definition = registry.Get(world.GetBlock(position));

                        if (!definition.IsRenderable)
                            continue;

                        bool isFluid = definition.Category == BlockCategory.Fluid;
                        float selfEmission = definition.EmissiveLight / (float)VoxelLightSampler.MaxEmissiveLevel;
                        BlockRenderShape shape = definition.RenderShape;

                        if (HasFixtureMesh(definition.Id))
                        {
                            if (VoxelEmitterIndex.WickUnderFluid(world, position, definition.Id))
                                selfEmission = 0f;
                            float sky = VoxelLightSampler.SampleSkyExposure(world, registry, position, skyLight: skyLight);
                            float fixturePool = 0f;
                            float reach = selfEmission > 0f ? 0f : nearbyEmitters == null ? 1f :
                                VoxelLightSampler.SampleEmitterReach(world, registry, position, default, nearbyEmitters, out fixturePool);
                            var fixture = new FixtureMesh(vertices, triangles, uvs, colors, position, sky, reach, fixturePool);
                            faceCount += fixture.Draw(definition.Id, selfEmission,
                                LightSupport(world, registry, position, definition.Id));
                            if (definition.Id == BlockRegistry.Campfire && selfEmission > 0f)
                            {
                                // Only the logs support players. Keep the always-visible flame in the
                                // depth-tested passable mesh, with no ray or teleport target. Held
                                // models and inventory art use a single render mesh without physics.
                                if (combineFixtureVisuals)
                                    faceCount += fixture.DrawFlame(selfEmission);
                                else
                                    foliageFaceCount += new FixtureMesh(foliageVertices, foliageTriangles,
                                        foliageUvs, foliageColors, position, sky, reach, fixturePool)
                                        .DrawFlame(selfEmission, foliageNormals);
                            }
                            continue;
                        }

                        // Cross blocks are not built out of faces at all: they emit fixed geometry
                        // once per cell and skip the six-face loop entirely. Their light is sampled
                        // from their OWN cell, because the per-face bake below samples the NEIGHBOUR
                        // across a face direction and these have no face direction.
                        int snow = BlockRegistry.SnowDepth(definition.Id);
                        if (shape == BlockRenderShape.Cross || shape == BlockRenderShape.Decal || snow != 0)
                        {
                            float ownSky = VoxelLightSampler.SampleSkyExposure(
                                world, registry, position, skyLight: skyLight);
                            // Omnidirectional, not a face sample. Passing a face normal here makes
                            // SampleEmitterReach reject every emitter at or below the plant before
                            // line-of-sight is even tested, so a torch on the ground beside a bush
                            // would leave it unlit.
                            float foliagePool = 0f;
                            float ownReach = nearbyEmitters == null
                                ? 1.0f
                                : VoxelLightSampler.SampleEmitterReach(
                                    world, registry, position, default, nearbyEmitters, out foliagePool);
                            Color foliageColor = VoxelLightSampler.ToVertexColor(ownSky, ownReach, selfEmission, foliagePool);

                            if (snow != 0)
                            {
                                // Put weather on the passable layer. A thin visual cap should
                                // never lift the headset or intercept a teleport landing.
                                targets.AddDecal(new Vector3(x + .5f, y + snow / 16f, z + .5f));
                                for (int side = 0; side < NeighborOffsets.Length; side++)
                                {
                                    if (!ShouldRenderFace(world, registry, definition, position + NeighborOffsets[side], side, out _))
                                        continue;
                                    AddFace(foliageVertices, foliageTriangles, foliageUvs, foliageColors, position, side, definition.Id, foliageColor);
                                    var offset = NeighborOffsets[side];
                                    var normal = new Vector3(offset.X, offset.Y, offset.Z);
                                    for (int k = 0; k < 4; k++) foliageNormals.Add(normal);
                                    foliageFaceCount++;
                                }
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
                            BlockPosition neighbor = position + NeighborOffsets[face];

                            if (!ShouldRenderFace(world, registry, definition, neighbor, face, out bool wet))
                                continue;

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
                            BlockPosition lightCell = ResolveLightSampleCell(
                                world, registry, neighbor, NeighborOffsets[face],
                                out int blockedSteps, out bool foundLitCell);
                            float depthFade = InteriorLightFalloff(blockedSteps);

                            // Deeply buried: no lit cell within the budget. Use the falloff itself
                            // as the exposure rather than multiplying it by a zero sample, so the
                            // face reads as dim interior rather than collapsing back to black.
                            float skyExposure = foundLitCell
                                ? depthFade * VoxelLightSampler.SampleSkyExposure(
                                    world, registry, lightCell, skyLight: skyLight)
                                : depthFade;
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
                                : foundLitCell
                                    ? depthFade * VoxelLightSampler.SampleEmitterReach(
                                        world, registry, lightCell, NeighborOffsets[face], nearbyEmitters, out pool)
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
                normals: foliageNormals) { FoliageTargets = targets };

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
            VoxelWorld world, BlockRegistry registry, BlockDefinition current, BlockPosition neighbor, int faceIndex,
            out bool wet)
        {
            wet = false;
            if (faceIndex == BottomFaceIndex && BlockRegistry.SnowDepth(current.Id) != 0)
                return false;
            if (!world.Contains(neighbor))
                return true;

            BlockDefinition neighborDefinition = registry.Get(world.GetBlock(neighbor));
            wet = neighborDefinition.Category == BlockCategory.Fluid;

            if (current.Id == BlockRegistry.ClearpaneGlass && neighborDefinition.Id == current.Id)
                return false;

            int layer = BlockRegistry.SnowDepth(current.Id);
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

            return !neighborDefinition.IsRenderable || !neighborDefinition.OccludesFaces;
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
            out bool foundLitCell)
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

                BlockDefinition definition = registry.Get(world.GetBlock(cell));
                if (VoxelLightSampler.IsLightPassable(definition))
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

        // Three fixed planes retain depth in stereo (vegetation ruleset §4a.2).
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
            var origin = new Vector3(position.X, position.Y, position.Z);

            // Every cross used to be the same two corner-to-corner quads at exactly 1.0 tall, so a
            // field of grass was one silhouette stamped on a lattice: uniform height and a visible
            // grid. Position-hashed so it is stable across remeshes and identical on every peer.
            uint h = DeterministicHash.Hash(0, position.X, position.Y, position.Z, salt: CrossVariantSalt);

            // Continuous yaw, not a 90-degree snap -- a snap still lines neighbours up.
            float yaw = (h & 1023u) / 1024.0f * Mathf.PI;
            float height = Mathf.Lerp(0.66f, 1.0f, ((h >> 10) & 255u) / 255.0f);
            float offsetX = ((((h >> 18) & 63u) / 63.0f) - 0.5f) * 0.24f;
            float offsetZ = ((((h >> 24) & 63u) / 63.0f) - 0.5f) * 0.24f;

            var centre = origin + new Vector3(0.5f + offsetX, 0.0f, 0.5f + offsetZ);

            targets.AddPlant(centre, height);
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

            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = FaceVertices[faceIndex, i];
                int layer = BlockRegistry.SnowDepth(blockId);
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

        // Chunks only the world itself changed: growth, falling leaves, flowing water. Nobody waits
        // for those, so they may take a few frames. An edit to such a chunk takes it out again.
        readonly HashSet<ChunkCoordinate> unhurried = new();
        /// <summary>Set while the world simulates a tick.</summary>
        internal bool Simulating { get; set; }
        internal bool IsUnhurried(ChunkCoordinate chunk) => unhurried.Contains(chunk);

        void Request(ChunkCoordinate chunk, bool initial)
        {
            if (Simulating)
            {
                if (!dirtyChunks.Contains(chunk)) unhurried.Add(chunk);
            }
            // In line with the rest of the edit, whose own chunk comes first.
            else if (unhurried.Remove(chunk)) dirtyChunks.Remove(chunk);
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
            unhurried.Remove(chunk);
            if (!dirtyChunks.Remove(chunk)) return false;
            State(chunk).Requested = 0;
            return true;
        }

        bool NeedsUpload(ChunkCoordinate chunk, long requested)
        {
            if (chunk.Y < 0 || !columns.TryGetValue((chunk.X, chunk.Z), out var column)) return false;
            var layer = column.layers[chunk.Y];
            return layer.Requested != 0 && layer.Visual < requested;
        }

        // Select exactly one upload. Keep the old mesh in service and the
        // dependent in its original FIFO position while its support is built.
        // A support uploaded since this request satisfies it even if a later
        // lighting edit immediately dirtied that support again.
        ChunkCoordinate SupportFirst(ChunkCoordinate chunk, long requested)
        {
            while (world.ChunkPaletteMatches(chunk, Vegetation))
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
        internal bool EditWaits(ChunkCoordinate? viewer, int direct, out ChunkCoordinate edited)
        {
            edited = default;
            return unhurried.Count > 0 && viewer is ChunkCoordinate eye && dirtyChunks.TryFirst(c => !unhurried.Contains(c) &&
                Math.Abs(c.X - eye.X) <= direct && Math.Abs(c.Z - eye.Z) <= direct, out edited);
        }

        internal ChunkCoordinate PeekNext(ChunkCoordinate? viewer, int direct = 0)
        {
            var next = dirtyChunks.Peek(viewer);
            // What the player did nearby never waits behind growth or water.
            bool edit = EditWaits(viewer, direct, out var edited);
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
            ChunkCoordinate changedChunk = world.GetChunkCoordinate(change.Position);
            MarkDirty(changedChunk);

            BlockPosition local = ChunkCoordinate.LocalPositionFromBlockPosition(change.Position, world.ChunkSize);
            MarkNeighborIfNeeded(local.X == 0, change.Position + new BlockPosition(-1, 0, 0));
            MarkNeighborIfNeeded(local.X == world.ChunkSize - 1, change.Position + new BlockPosition(1, 0, 0));
            MarkNeighborIfNeeded(local.Y == 0, change.Position + new BlockPosition(0, -1, 0));
            MarkNeighborIfNeeded(local.Y == world.ChunkSize - 1, change.Position + new BlockPosition(0, 1, 0));
            MarkNeighborIfNeeded(local.Z == 0, change.Position + new BlockPosition(0, 0, -1));
            MarkNeighborIfNeeded(local.Z == world.ChunkSize - 1, change.Position + new BlockPosition(0, 0, 1));

            BlockPosition p = change.Position;
            if (emitters != null && emitters.ApplyChange(change) &&
                VoxelEmitterIndex.ChangesWickBelow(world, change, out BlockPosition wick))
                MarkEmitterRange(wick);
            if (skyLight == null)
            {
                // Without the column cache, the edit can affect the full shaft.
                MarkBox(p, ProbePadding, 0, p.Y + FaceOffset, ProbePadding);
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
                MarkBox(p, FaceOffset, low - ProbePadding, p.Y + FaceOffset, FaceOffset);
                MarkBox(p, ProbePadding, low - FaceOffset, p.Y + FaceOffset, FaceOffset);
                MarkBox(p, FaceOffset, low - FaceOffset, p.Y + FaceOffset, ProbePadding);
            }
            else skyLight.ApplyPrecipitationChange(change);

            // Point lights cast diagonal shadows. A wall can change a ray even if
            // neither material emits, but only within reach of a nearby source.
            if (emitters != null && (before.EmissiveLight != after.EmissiveLight ||
                (passabilityChanged && HasNearbyEmitter(p))))
                MarkEmitterRange(p);
        }

        bool HasNearbyEmitter(BlockPosition p)
        {
            if (emitters.Count == 0)
                return false;

            const int r = ChunkMeshBuilder.EmitterPadding;
            nearbyEmitters.Clear();
            emitters.CollectInRange(new BlockPosition(p.X - r, p.Y - r, p.Z - r),
                new BlockPosition(p.X + r, p.Y + r, p.Z + r), nearbyEmitters);
            return nearbyEmitters.Count != 0;
        }

        void MarkEmitterRange(BlockPosition p)
        {
            const int r = ChunkMeshBuilder.EmitterPadding;
            MarkBox(p, r, p.Y - r, p.Y + r, r);
        }

        void MarkBox(BlockPosition p, int padX, int minY, int maxY, int padZ)
        {
            int size = world.ChunkSize;
            int firstY = Math.Max(0, minY) / size;
            int lastY = Math.Min(world.Bounds.Height - 1, maxY) / size;
            if (world.HasFrontier)
            {
                // Frontier columns can sit on any side of the core. Mark only chunks that exist.
                int fx = FloorDiv(p.X - padX, size), lx = FloorDiv(p.X + padX, size);
                int fz = FloorDiv(p.Z - padZ, size), lz = FloorDiv(p.Z + padZ, size);
                for (int z = fz; z <= lz; z++)
                for (int x = fx; x <= lx; x++)
                {
                    if (!world.Contains(new BlockPosition(x * size, 0, z * size))) continue;
                    for (int y = firstY; y <= lastY; y++)
                        MarkDirty(new ChunkCoordinate(x, y, z));
                }
                return;
            }
            int firstX = Math.Max(0, p.X - padX) / size;
            int lastX = Math.Min(world.Bounds.Width - 1, p.X + padX) / size;
            int firstZ = Math.Max(0, p.Z - padZ) / size;
            int lastZ = Math.Min(world.Bounds.Depth - 1, p.Z + padZ) / size;
            for (int y = firstY; y <= lastY; y++)
            for (int z = firstZ; z <= lastZ; z++)
            for (int x = firstX; x <= lastX; x++)
                MarkDirty(new ChunkCoordinate(x, y, z));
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
            if (emitters != null && emitters.Count != 0)
            {
                nearbyEmitters.Clear();
                emitters.CollectInRange(new BlockPosition(chunkX * size, 0, chunkZ * size),
                    new BlockPosition((chunkX + 1) * size - 1, world.Bounds.Height - 1, (chunkZ + 1) * size - 1),
                    nearbyEmitters);
                const int r = ChunkMeshBuilder.EmitterPadding;
                foreach (var p in nearbyEmitters)
                    for (int z = FloorDiv(p.Z - r, size); z <= FloorDiv(p.Z + r, size); z++)
                    for (int x = FloorDiv(p.X - r, size); x <= FloorDiv(p.X + r, size); x++)
                    for (int y = Math.Max(0, p.Y - r) / size; y <= Math.Min(world.Bounds.Height - 1, p.Y + r) / size; y++)
                        Reach(x, y, z);
            }
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int y = 0; y < layers; y++) Reach(chunkX + dx, y, chunkZ + dz);
            }

            void Reach(int x, int y, int z)
            {
                if (!world.Contains(new BlockPosition(x * size, 0, z * size))) return;
                reached.TryGetValue((x, z), out ulong mask);
                reached[(x, z)] = mask | 1ul << y;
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
