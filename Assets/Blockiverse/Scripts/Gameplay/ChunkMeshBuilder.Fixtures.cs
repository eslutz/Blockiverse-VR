using System.Collections.Generic;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public static partial class ChunkMeshBuilder
    {
        internal const float CampfireTop = 6f / 16f;

        // Fixture geometry is keyed by canonical ID. Resolve it once instead
        // of probing the furniture map for every voxel in every mesh.
        static class FixtureIds
        {
            public static readonly bool[] Table = BuildTable();

            static bool[] BuildTable()
            {
                var result = new bool[BlockRegistry.Default.CachedDefinitions.Length];
                for (int i = 0; i < result.Length; i++) result[i] = IsFixture(new BlockId(i));
                return result;
            }
        }

        internal static bool HasFixtureMesh(BlockId id) =>
            id.Value < FixtureIds.Table.Length ? FixtureIds.Table[id.Value] : IsFixture(id);

        static bool IsFixture(BlockId id) =>
            SurfaceFind(id) || Furniture.IsDoor(id) || FurnitureGeometry.HasParts(id) ||
            LightSources.IsFixture(id) ||
            id == BlockRegistry.SparkFlare || id == BlockRegistry.Campfire ||
            id == BlockRegistry.PantryJar || id == BlockRegistry.ReedBasket || id == BlockRegistry.PondBasket;

        internal static bool HasShapedPreview(BlockId id) => HasFixtureMesh(id) || id == BlockRegistry.StorageCrate;

        internal static bool PortableLight(BlockId id) =>
            LightSources.IsFixture(id);

        internal const float WallLightOffset = LightSources.WallOffset;
        internal static float LightBottom(BlockId id, BlockPosition support) => LightSources.Bottom(id, support);

        // Derive the fitting from the adjacent blocks so saves and joining peers
        // agree. A grounded or handheld light needs no hardware. Never anchor
        // to another small fixture, a thin snow cap or an open patch of water.
        internal static BlockPosition LightSupport(VoxelWorld world, BlockRegistry registry, BlockPosition cell, BlockId light)
        {
            if (BlockState.IsStair(light)) return BlockState.StairDirection(world.GetBlockState(cell));
            if (light == BlockRegistry.Bench) return FurnitureGeometry.BenchFacing(world, cell);
            // Both panels take their alignment from the same pair of jambs.
            if (Furniture.IsDoor(light) && !Furniture.IsHatch(light))
                return Furniture.DoorHinge(world, registry, Furniture.Anchor(cell, light));
            return LightSources.IsFixture(light) ? LightSources.Support(world, registry, cell) : default;
        }

        // Use the world mesh recipe without scanning a temporary world. The
        // preview reuses its buffers while the ray crosses blocks and chunks.
        internal sealed class FixturePreview
        {
            readonly List<Vector3> vertices = new(256);
            readonly List<int> triangles = new(384);
            readonly List<Vector2> uvs = new(256);
            readonly List<Color> colors = new(256);
            BlockId lastId;
            BlockPosition lastSupport;
            bool lastGrove;
            internal Mesh Mesh { get; } = new() { name = "Blockiverse fixture preview" };

            internal void Update(BlockId id, BlockPosition support, bool grove = true)
            {
                if (id == lastId && support == lastSupport && lastGrove == grove) return;
                lastGrove = grove;
                vertices.Clear();
                triangles.Clear();
                uvs.Clear();
                colors.Clear();
                var fixture = new FixtureMesh(vertices, triangles, uvs, colors, default, 1f, 0f);
                if (id == BlockRegistry.StorageCrate)
                    for (int face = 0; face < 6; ++face) fixture.DrawCrateFace(face, preview: true);
                else fixture.Draw(id, 0f, support, grove: grove);
                if (Furniture.TryPartner(default, id, out var offset, out var partner))
                    new FixtureMesh(vertices, triangles, uvs, colors, offset, 1f, 0f).Draw(partner, 0f, support);
                for (int i = 0; i < vertices.Count; i++)
                    vertices[i] -= Vector3.one * .5f;
                Mesh.Clear();
                Mesh.SetVertices(vertices);
                Mesh.SetTriangles(triangles, 0);
                lastId = id;
                lastSupport = support;
            }
        }

        // Sixteenths of a cell, shared by the chunk, the held mesh and the icon baker.
        // All parts use the selected pack's existing atlas. No prefab, extra material
        // or separately cooked collider per fixture.
        readonly partial struct FixtureMesh
        {
            readonly List<Vector3> positions;
            readonly List<int> indices, glass;
            readonly List<Vector2> texCoords;
            readonly List<Color> colors;
            readonly Vector3 origin;
            readonly Color light;

            public FixtureMesh(List<Vector3> positions, List<int> indices, List<Vector2> texCoords,
                List<Color> colors, BlockPosition cell, float sky, float reach, float pool = 0f, List<int> glass = null)
            {
                this.positions = positions;
                this.indices = indices;
                this.glass = glass;
                this.texCoords = texCoords;
                this.colors = colors;
                origin = new Vector3(cell.X, cell.Y, cell.Z);
                light = VoxelLightSampler.ToVertexColor(sky, reach, 0, pool);
            }

            public int Draw(BlockId id, float emission, BlockPosition support, VoxelWorld world = null, bool grove = false)
            {
                int first = positions.Count;
                var oak = BlockRegistry.BranchwoodLog;
                var dark = BlockRegistry.CharredLog;
                if ((grove && LightSources.IsFixture(id)) || id == BlockRegistry.Lantern || id == BlockRegistry.EverlightLantern)
                    return FittedLight(id, emission, support);
                if (BlockState.IsStair(id)) return DrawStairs(id, support, world);
                if (support != default && !Furniture.IsWoodwork(id)) Mount(id, support, dark);
                if (Furniture.IsDoor(id)) DrawPanel(id, support);
                else if (SurfaceFind(id)) DrawFind(id);
                else if (FurnitureGeometry.HasParts(id))
                {
                    foreach (var box in FurnitureGeometry.Parts(id, support))
                    {
                        if (id == BlockRegistry.WoodenBed && box.Tile == BlockRegistry.PaleSand)
                            Pillow(box);
                        else if (box.Tile == BlockRegistry.Bedroll && id != BlockRegistry.Bedroll)
                            Mattress(id, box, world);
                        else Box(box.Tile, box.X, box.Y, box.Z, box.Width, box.Height, box.Depth, box.Emission);
                    }
                }
                else if (id == BlockRegistry.Campfire)
                {
                    Box(id, 1, 0, 1, 14, 2, 14, .38f);
                    Box(dark, 1, 2, 3, 14, 2, 2, .16f);
                    Box(dark, 1, 2, 11, 14, 2, 2, .16f);
                    Box(oak, 3, 4, 1, 2, CampfireTop * 16 - 4, 14, .16f);
                    Box(oak, 11, 4, 1, 2, CampfireTop * 16 - 4, 14, .16f);
                }
                else if (id == BlockRegistry.Glowwick)
                {
                    // Leave enough bare shaft to grip below the wrapped pitch.
                    Box(oak, 7, 0, 7, 2, 8, 2, emission > 0f ? .05f : 0f);
                    Box(dark, 6.5f, 7, 6.5f, 3, 1.5f, 3, emission > 0f ? .08f : 0f);
                    Wick(emission);
                }
                else if (id == BlockRegistry.LumenLamp)
                {
                    Box(dark, 3, 0, 3, 10, 1.5f, 10, .06f);
                    Box(id, 4, 1.5f, 4, 8, 8, 8, emission * .35f);
                    Box(dark, 3, 9.5f, 3, 10, 1, 10, .07f);
                    Box(dark, 4.5f, 10.5f, 4.5f, 7, 1, 7, .07f);
                    // An open bail, grasped at the crossbar.
                    Box(dark, 5, 11.5f, 7.5f, 1, 3.5f, 1, .08f);
                    Box(dark, 10, 11.5f, 7.5f, 1, 3.5f, 1, .08f);
                    Box(oak, 5, 15, 7.25f, 6, 1, 1.5f, .08f);
                }
                else if (id == BlockRegistry.SparkFlare)
                {
                    Box(dark, 5, 0, 5, 6, 1, 6, .05f);
                    Box(id, 6.5f, 1, 6.5f, 3, 9, 3, .18f);
                    Box(dark, 6, 10, 6, 4, 1, 4, .09f);
                    Box(id, 6.5f, 11, 6.5f, 3, 2, 3, .58f);
                }
                else if (id == BlockRegistry.PantryJar)
                {
                    // Thrown clay, a short neck, rolled lip and a stopper.
                    Cap(id, 0, 4.5f, false);
                    Band(id, 0, 4.5f, 2, 6, 0, .14f);
                    Band(id, 2, 6, 8.5f, 6.5f, .14f, .7f);
                    Band(id, 8.5f, 6.5f, 11, 4, .7f, .88f);
                    Band(id, 11, 4, 12, 4, .88f, .94f);
                    Band(id, 12, 4, 12.5f, 4.75f, .94f, 1);
                    Band(id, 12.5f, 4.75f, 13.5f, 4.75f, .04f, .13f);
                    Cap(id, 13.5f, 4.75f, true);
                    Box(oak, 5, 13.5f, 5, 6, 1.25f, 6);
                    Box(dark, 7, 14.75f, 7, 2, 1, 2);
                }
                else
                {
                    // A hollow flared basket. Reverse the inner band to face inward.
                    Cap(id, 0, 5, false);
                    Band(id, 0, 5, 8, 7, 0, .82f);
                    Band(id, 8, 7, 8.5f, 7.5f, .82f, .9f);
                    Band(id, 8.5f, 7.5f, 9.5f, 7.5f, .9f, 1);
                    Band(id, 9.5f, 7.5f, 9.5f, 6.25f, 1, .88f);
                    Band(id, 9.5f, 6.25f, 1, 4.25f, .88f, .03f);
                    Cap(id, 1, 4.25f, true);
                    if (id == BlockRegistry.PondBasket)
                    {
                        // Two raised rails and a weathered cord around the rim.
                        Band(BlockRegistry.SmoothBranchwood, 5, 6.5f, 6, 6.75f, .24f, .38f);
                        for (int rail = 2; rail <= 12; rail += 10)
                        {
                            Box(id, rail, 9.5f, 3, 1.5f, 2.5f, 1.5f);
                            Box(id, rail, 9.5f, 11.5f, 1.5f, 2.5f, 1.5f);
                            Box(BlockRegistry.SmoothBranchwood, rail, 12, 3, 1.5f, 1, 10);
                        }
                    }
                    else
                    {
                        Box(id,  .5f, 9.5f, 7, 1.5f, 3.5f, 2);
                        Box(id, 14, 9.5f, 7, 1.5f, 3.5f, 2);
                        Box(id, .5f, 13, 7, 3.5f, 1.5f, 2);
                        Box(id, 12, 13, 7, 3.5f, 1.5f, 2);
                        Box(id, 2.5f, 14.5f, 7, 11, 1.5f, 2);
                    }
                }
                return (positions.Count - first) / 4;
            }

            // A persistent core below the particle tips survives VFX culling.
            public int DrawFlame(float emission, List<Vector3> normals = null)
            {
                int first = positions.Count;
                var fire = BlockRegistry.SparkFlare;
                Box(fire, 5, 2, 5, 6, 4, 6, emission);
                Box(fire, 6, 6, 6.5f, 3, 2, 3, emission);
                Box(fire, 7, 8, 7, 2, 2, 2, emission * .8f);
                Box(fire, 9, 6, 5.5f, 1.5f, 1.5f, 2, emission * .8f);
                int faces = (positions.Count - first) / 4;
                // Passable geometry supplies explicit normals in Box face order.
                if (normals != null)
                    for (int i = 0; i < faces; i++)
                    {
                        var side = NeighborOffsets[i % 6];
                        var normal = new Vector3(side.X, side.Y, side.Z);
                        for (int k = 0; k < 4; k++) normals.Add(normal);
                    }
                return faces;
            }

            // All packs share the portable fittings. Only Grove replaces the two legacy models.
            int FittedLight(BlockId id, float emission, BlockPosition support)
            {
                int first = positions.Count;
                bool lamp = id != BlockRegistry.Glowwick;
                bool fixedLumen = id == BlockRegistry.LumenLamp;
                var iron = BlockRegistry.CharredLog;
                var brass = BlockRegistry.SunmetalFleck;
                if (!lamp)
                {
                    Draw(id, emission, default, grove: false);
                    Box(iron, 6.85f, .05f, 6.85f, 2.3f, .65f, 2.3f);
                    Box(brass, 6.8f, 6.25f, 6.8f, 2.4f, .65f, 2.4f);
                }
                else if (fixedLumen)
                {
                    // Tall faceted blue core on a broad plinth, with a sealed crown.
                    Box(iron, 3, 0, 3, 10, 1.3f, 10);
                    Box(brass, 3.3f, 1.3f, 3.3f, 9.4f, .7f, 9.4f);
                    Box(id, 4, 2, 4, 8, 10.5f, 8, emission * .75f);
                    for (int i = 0; i < 4; ++i)
                        Box(iron, (i & 1) == 0 ? 3.4f : 11.5f, 2, (i & 2) == 0 ? 3.4f : 11.5f, 1.1f, 10.5f, 1.1f);
                    Box(brass, 3.3f, 12.5f, 3.3f, 9.4f, .7f, 9.4f);
                    Box(iron, 3, 13.2f, 3, 10, 1, 10);
                    Box(id, 5, 14.2f, 5, 6, 1.8f, 6, emission * .5f);
                }
                else
                {
                    bool crystal = id == BlockRegistry.EverlightLantern;
                    Box(id, 4, 0, 4, 8, 1.6f, 8);
                    Box(brass, 4.25f, 1.6f, 4.25f, 7.5f, .55f, 7.5f);
                    for (int i = 0; i < 4; ++i)
                        Box(id, (i & 1) == 0 ? 4.4f : 10.9f, 2.15f, (i & 2) == 0 ? 4.4f : 10.9f, .7f, 7.35f, .7f);
                    if (crystal)
                    {
                        Box(BlockRegistry.LumenQuartzCluster, 6, 3.5f, 6, 4, 4.5f, 4, emission);
                        Box(BlockRegistry.LumenLamp, 7, 2.15f, 7, 2, 1.35f, 2, emission);
                        Box(BlockRegistry.LumenLamp, 7, 8, 7, 2, 1.5f, 2, emission);
                        Box(brass, 5.75f, 5.4f, 5.75f, 4.5f, .55f, 4.5f);
                    }
                    else
                    {
                        // Independent transparent panes use the existing glass submesh.
                        // Omit them from single-material holograms so the wick stays visible.
                        if (glass != null)
                            for (int side = 0; side < 6; ++side)
                                if (side != TopFaceIndex && side != BottomFaceIndex)
                                    BoxFace(new Vector3(4.8f, 2.15f, 4.8f), new Vector3(6.4f, 7.35f, 6.4f),
                                        side, new Rect(0, 0, 1, 1), 0, pane: true);
                        Box(iron, 6.5f, 2.15f, 6.5f, 3, 1.1f, 3);
                        if (emission > 0)
                        {
                            // The same four-sided taper as a wick crown, bending at the tip.
                            // Sample just the hot part of the tile, never a miniature torch image.
                            var fire = BlockVisualAtlas.GetTileRect(BlockRegistry.Glowwick);
                            Rim(.64f, 3.25f, 1.23f, 4.45f, Window(fire, .31f, .66f, .38f, .27f), .988f);
                            Rim(1.23f, 4.45f, .68f, 6.1f, Window(fire, .37f, .77f, .25f, .16f), .988f);
                            Rim(.68f, 6.1f, .04f, 8.23f, Window(fire, .33f, .61f, .31f, .14f), .988f, .52f);
                        }
                    }
                    Box(id, 4, 9.5f, 4, 8, 1, 8);
                    Box(id, 5.25f, 10.5f, 5.25f, 5.5f, 1, 5.5f);
                    Box(brass, 5, 11.5f, 7.5f, .75f, 3.5f, 1);
                    Box(brass, 10.25f, 11.5f, 7.5f, .75f, 3.5f, 1);
                    Box(id, 5, 15, 7.25f, 6, 1, 1.5f);
                }

                float scale = LightSources.Get(id).Height / (lamp ? 1f : .75f);
                bool ceiling = support.Y == 1;
                bool wall = support.X != 0 || support.Z != 0;
                float bottom = LightBottom(id, support);
                var axis = new Vector3(support.X, 0, support.Z);
                var anchor = origin + new Vector3(.5f, 0, .5f);
                var center = anchor + axis * WallLightOffset + Vector3.up * bottom;
                for (int i = first; i < positions.Count; i += 4)
                {
                    float across = fixedLumen ? .56f : lamp ? scale : .32f;
                    if (!lamp)
                    {
                        float minY = float.MaxValue;
                        for (int j = 0; j < 4; ++j) minY = Mathf.Min(minY, positions[i + j].y - origin.y);
                        if (minY >= 8.5f / 16f) across = .26f;
                    }
                    for (int k = i; k < i + 4; ++k)
                        positions[k] = center + Vector3.Scale(positions[k] - anchor, new Vector3(across, scale, across));
                }

                if (wall)
                {
                    // Backplate on the supporting face, arm to the bail or shaft.
                    float y = bottom * 16 + (lamp ? 15.5f : 3f) * scale;
                    if (support.X != 0)
                    {
                        Box(iron, support.X > 0 ? 15.5f : 0, y - 1.5f, 7, .5f, 3, 2);
                        Box(iron, support.X > 0 ? 13 : .5f, y - .25f, 7.75f, 2.5f, .5f, .5f);
                    }
                    else
                    {
                        Box(iron, 7, y - 1.5f, support.Z > 0 ? 15.5f : 0, 2, 3, .5f);
                        Box(iron, 7.75f, y - .25f, support.Z > 0 ? 13 : .5f, .5f, .5f, 2.5f);
                    }
                }
                else if (ceiling)
                {
                    if (lamp) Box(iron, 7.5f, 15.4f, 7.5f, 1, .6f, 1);
                    else
                    {
                        Box(iron, 7.5f, 7.5f, 10, 1, 8.5f, 1);
                        Box(iron, 7.6f, 7, 8, .8f, .75f, 3);
                    }
                }
                return (positions.Count - first) / 4;
            }

            void Mount(BlockId id, BlockPosition support, BlockId metal)
            {
                bool lantern = id == BlockRegistry.LumenLamp;
                if (support.Y == 1)
                {
                    // The lantern bail already reaches the ceiling. Keep an
                    // overhead torch support behind the wick, clear of the flame.
                    if (lantern) Box(metal, 6.5f, 14.75f, 6.5f, 3, 1, 3);
                    else
                    {
                        Box(metal, 6, 15, 11, 4, 1, 4);
                        Box(metal, 7.25f, 3.25f, 12.25f, 1.5f, 11.75f, 1.5f);
                        Box(metal, 7, 3, 8, 2, 1.5f, 5);
                    }
                }
                else
                {
                    // Upright backplate and a short arm at the shaft or bail.
                    float y = lantern ? 14 : 3;
                    float bottom = lantern ? 10 : 1;
                    if (support.X != 0)
                    {
                        Box(metal, support.X > 0 ? 15 : 0, bottom, 6, 1, 6, 4);
                        Box(metal, support.X > 0 ? 8 : 1, y, 7.25f, 7, 1.25f, 1.5f);
                    }
                    else
                    {
                        Box(metal, 6, bottom, support.Z > 0 ? 15 : 0, 4, 6, 1);
                        Box(metal, 7.25f, y, support.Z > 0 ? 8 : 1, 1.5f, 1.25f, 7);
                    }
                }
                if (!lantern) Box(metal, 6.5f, 2.75f, 6.5f, 3, 1.75f, 3);
            }

            // The pitch binding is one continuous strip around the four walls.
            // Close it with a raised charred rim and a recessed bed of hot coals.
            // Use existing pack tiles so custom packs still work without new slots.
            void Wick(float emission)
            {
                bool lit = emission > 0f;
                var dark = BlockVisualAtlas.GetTileRect(BlockRegistry.CharredLog);
                var wrap = lit ? BlockVisualAtlas.GetTileRect(BlockRegistry.Glowwick) : dark;
                for (int face = 0; face < 6; face++)
                {
                    if (face == TopFaceIndex) continue;
                    bool bottom = face == BottomFaceIndex;
                    int strip = face switch { 5 => 0, 0 => 1, 4 => 2, _ => 3 };
                    var uv = bottom ? dark : Window(wrap, strip * .25f, 0, .25f, .611f);
                    BoxFace(new Vector3(6, 8.5f, 6), new Vector3(4, 3.1f, 4), face, uv,
                        bottom ? 0 : emission * .50f);
                }

                Rim(2f, 11.6f, 1.66f, 12f, dark, emission * .14f);
                Rim(1.66f, 12f, 1.29f, 11.8f, lit ? Window(wrap, .12f, .38f, .76f, .19f) : dark,
                    emission * .36f);
                BoxFace(new Vector3(6.71f, 11.8f, 6.71f), new Vector3(2.58f, 0, 2.58f),
                    TopFaceIndex, Window(wrap, .32f, .635f, .36f, .355f), emission * .62f);
            }

            void Rim(float outer, float y0, float inner, float y1, Rect uv, float emission, float tip = 0)
            {
                var tint = light;
                tint.b = emission;
                for (int side = 0; side < 4; side++)
                {
                    int start = positions.Count;
                    Rect band = Window(uv, side * .25f, 0, .25f, 1);
                    for (int k = 0; k < 4; k++)
                    {
                        int corner = (side + (k == 1 || k == 2 ? 1 : 0)) & 3;
                        Vector3 p = FaceVertices[TopFaceIndex, corner] * 2 - Vector3.one;
                        float radius = k < 2 ? outer : inner;
                        positions.Add(origin + new Vector3(8 + p.x * radius + (k < 2 ? 0 : tip), k < 2 ? y0 : y1, 8 + p.z * radius) / 16f);
                        texCoords.Add(TileCorner(band, k == 1 ? 3 : k == 3 ? 1 : k));
                        colors.Add(tint);
                    }
                    Quad(start);
                }
            }

            int DrawStairs(BlockId id, BlockPosition uphill, VoxelWorld world)
            {
                if (uphill == default) uphill = BlockState.StairDirection(0);
                int high = uphill.X > 0 ? 0 : uphill.X < 0 ? 1 : uphill.Z > 0 ? 4 : 5;
                int hidden = 0;
                if (world != null)
                {
                    var cell = new BlockPosition((int)origin.x, (int)origin.y, (int)origin.z);
                    for (int side = 0; side < 6; side++)
                    {
                        var p = cell + NeighborOffsets[side];
                        if (!world.Contains(p)) continue;
                        var block = world.GetBlock(p);
                        bool parallel = side / 2 != high / 2 && side / 2 != 1 && BlockState.IsStair(block) &&
                            BlockState.StairDirection(world.GetBlockState(p)) == uphill;
                        if (parallel || BlockRegistry.Default.TryGet(block, out var other) && other.OccludesFaces)
                            hidden |= 1 << side;
                    }
                }

                // Emit only the exposed riser above the prior tread. Map every
                // face into its original fraction of the material tile.
                int count = 0;
                foreach (var part in FurnitureGeometry.Parts(id, uphill))
                {
                    for (int side = 0; side < 6; side++)
                    {
                        bool front = side == (high ^ 1);
                        if (side == high && part.Height != 16) continue;
                        bool boundary = front ? part.Height == 4 : side != TopFaceIndex || part.Height == 16;
                        if (boundary && (hidden & (1 << side)) != 0) continue;

                        var offset = new Vector3(part.X, front ? part.Height - 4 : 0, part.Z);
                        var size = new Vector3(part.Width, front ? 4 : part.Height, part.Depth);
                        Rect uv = BlockVisualAtlas.GetTileRect(part.Tile, side);
                        int start = positions.Count;
                        for (int k = 0; k < 4; k++)
                        {
                            var local = (offset + Vector3.Scale(FaceVertices[side, k], size)) / 16f;
                            positions.Add(origin + local);
                            float u = side / 2 == 0 ? local.z : local.x;
                            float v = side / 2 == 1 ? local.z : local.y;
                            texCoords.Add(new Vector2(uv.x + uv.width * u, uv.y + uv.height * v));
                            colors.Add(light);
                        }
                        Quad(start);
                        count++;
                    }
                }
                return count;
            }

            void Mattress(BlockId id, FurnitureGeometry.Part part, VoxelWorld world)
            {
                var cell = new BlockPosition((int)origin.x, (int)origin.y, (int)origin.z);
                var uv = world == null ? BlockVisualAtlas.GetTileRect(part.Tile)
                    : BlockVisualAtlas.BedFabric(world.Seed, cell, id);
                var offset = new Vector3(part.X, part.Y, part.Z);
                var size = new Vector3(part.Width, part.Height, part.Depth);
                for (int side = 0; side < 6; side++)
                {
                    // A thin side panel only consumes a narrow stripe of cloth.
                    // Use local block coordinates so both halves meet at the seam.
                    int start = positions.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 p = (offset + Vector3.Scale(FaceVertices[side, k], size)) / 16f;
                        positions.Add(origin + p);
                        float u = side / 2 == 0 ? p.z : p.x;
                        float v = side / 2 == 1 ? p.z : p.y;
                        texCoords.Add(new Vector2(uv.x + u * uv.width, uv.y + v * uv.height));
                        colors.Add(light);
                    }
                    Quad(start);
                }
            }

            // Bevel the corners of the support envelope. A slightly raised welt
            // slopes down to the same head support plane used by the sleeper.
            void Pillow(FurnitureGeometry.Part part)
            {
                Rect uv = BlockVisualAtlas.GetTileRect(part.Tile);
                for (int ring = 0; ring < 3; ring++)
                for (int k = 0; k < 8; k++)
                {
                    int start = positions.Count;
                    int next = (k + 1) & 7;
                    PillowPoint(part, uv, k, ring);
                    PillowPoint(part, uv, k, ring + 1);
                    PillowPoint(part, uv, next, ring + 1);
                    PillowPoint(part, uv, next, ring);
                    Quad(start);
                }
                for (int k = 0; k < 8; k += 2)
                {
                    int start = positions.Count;
                    PillowPoint(part, uv, k + 1, 3);
                    PillowPoint(part, uv, k, 3);
                    PillowPoint(part, uv, (k + 7) & 7, 3);
                    PillowPoint(part, uv, 8, 3);
                    Quad(start);
                }
            }

            static readonly Vector2[] PillowDip =
            {
                new(-1, -1), new(0, -1), new(1, -1), new(1, 0),
                new(1, 1), new(0, 1), new(-1, 1), new(-1, 0), Vector2.zero
            };

            void PillowPoint(FurnitureGeometry.Part part, Rect uv, int index, int ring)
            {
                float radius = ring switch { 0 => .43f, 1 => .5f, 2 => .39f, _ => .19f };
                float height = ring switch { 0 => 0, 1 => .58f, 2 => 1.18f, _ => 1 };
                var edge = (ring == 3 ? PillowDip : Octagon)[index] * radius;
                float x = part.X + (.5f + edge.x) * part.Width;
                float z = part.Z + (.5f + edge.y) * part.Depth;
                positions.Add(origin + new Vector3(x, part.Y + height * part.Height, z) / 16f);
                texCoords.Add(new Vector2(uv.x + uv.width * x / 16f, uv.y + uv.height * z / 16f));
                colors.Add(light);
            }

            static Rect Window(Rect tile, float x, float y, float w, float h) =>
                new(tile.x + x * tile.width, tile.y + y * tile.height, w * tile.width, h * tile.height);

            void Box(BlockId tile, float x, float y, float z, float width, float height,
                float depth, float emission = 0f)
            {
                var offset = new Vector3(x, y, z);
                var size = new Vector3(width, height, depth);
                bool timber = tile == BlockRegistry.BranchwoodLog || tile == BlockRegistry.CharredLog;
                // Oak end grain belongs on the sawn ends, including horizontal
                // campfire logs and the lantern's crossbar.
                int axis = !timber ? 1 : width > Mathf.Max(depth, height) ? 0 : depth > Mathf.Max(width, height) ? 2 : 1;
                for (int side = 0; side < 6; side++)
                {
                    bool cap = side / 2 == axis;
                    Rect uv = BlockVisualAtlas.GetTileRect(tile, cap ? TopFaceIndex : 0);
                    float glow = emission;
                    if (tile == BlockRegistry.Campfire && side != TopFaceIndex)
                    {
                        uv = cap ? BlockVisualAtlas.GetTileRect(BlockRegistry.CharredLog) : Window(uv, 0, .852f, 1, .14f);
                        glow = .04f;
                    }
                    else if (tile == BlockRegistry.SparkFlare && height <= 2)
                    {
                        uv = cap ? Window(uv, .42f, .42f, .16f, .16f) : Window(uv, .25f, .38f, .5f, .24f);
                    }
                    else if (tile == BlockRegistry.ReedBasket || tile == BlockRegistry.PondBasket)
                        uv = Window(uv, .05f, .14f, Mathf.Min(.9f, width / 12), height / 12);
                    BoxFace(offset, size, side, uv, glow, !cap && axis != 1 ? axis : -1);
                }
            }

            void BoxFace(Vector3 offset, Vector3 size, int side, Rect uv, float emission, int grain = -1, bool pane = false)
            {
                var tint = light;
                tint.b = emission;
                int start = positions.Count;
                for (int k = 0; k < 4; k++)
                {
                    Vector3 corner = FaceVertices[side, k];
                    positions.Add(origin + (offset + Vector3.Scale(corner, size)) / 16f);
                    if (grain >= 0)
                    {
                        float u = corner[3 - side / 2 - grain];
                        texCoords.Add(new Vector2(uv.xMin + u * uv.width, uv.yMin + corner[grain] * uv.height));
                    }
                    else texCoords.Add(TileCorner(uv, k));
                    colors.Add(tint);
                }
                Quad(start, pane ? glass : indices);
            }

            static readonly Vector2[] Octagon =
            {
                new(-.5f, -1), new(.5f, -1), new(1, -.5f), new(1, .5f),
                new(.5f, 1), new(-.5f, 1), new(-1, .5f), new(-1, -.5f)
            };

            void Band(BlockId tile, float y0, float r0, float y1, float r1, float v0, float v1)
            {
                Rect uv = BlockVisualAtlas.GetTileRect(tile);
                for (int k = 0; k < 8; k++)
                {
                    int next = (k + 1) & 7;
                    int start = positions.Count;
                    RingPoint(k, y0, r0, uv, 0, v0);
                    RingPoint(k, y1, r1, uv, 0, v1);
                    RingPoint(next, y1, r1, uv, 1, v1);
                    RingPoint(next, y0, r0, uv, 1, v0);
                    Quad(start);
                }
            }

            void Cap(BlockId tile, float y, float radius, bool up)
            {
                Rect uv = BlockVisualAtlas.GetTileRect(tile);
                // Keep painted medallions on the jar's belly and the braid on the basket's lip.
                if (tile == BlockRegistry.PantryJar)
                    uv = Window(uv, .1f, up ? .79f : .01f, .8f, .075f);
                else if (tile == BlockRegistry.ReedBasket || tile == BlockRegistry.PondBasket)
                    uv = Window(uv, .12f, .14f, .76f, .72f);
                // An octagon splits into three convex quads sharing the first corner.
                for (int start = 1; start <= 5; start += 2)
                {
                    int first = positions.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        int index = k == 0 ? 0 : up ? start + 3 - k : start + k - 1;
                        Vector2 point = Octagon[index];
                        RingPoint(index, y, radius, uv, .5f + point.x * .5f, .5f + point.y * .5f);
                    }
                    Quad(first);
                }
            }

            void RingPoint(int index, float y, float radius, Rect uv, float u, float v)
            {
                Vector2 p = Octagon[index] * radius;
                positions.Add(origin + new Vector3(8 + p.x, y, 8 + p.y) / 16f);
                texCoords.Add(new Vector2(uv.xMin + uv.width * u, uv.yMin + uv.height * v));
                colors.Add(light);
            }

            void Quad(int start, List<int> destination = null)
            {
                var indices = destination ?? this.indices;
                indices.Add(start);
                indices.Add(start + 1);
                indices.Add(start + 2);
                indices.Add(start);
                indices.Add(start + 2);
                indices.Add(start + 3);
            }
        }
    }
}
