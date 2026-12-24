using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Gameplay
{
    public static partial class ChunkMeshBuilder
    {
        readonly partial struct FixtureMesh
        {
            // Partition the original six planes instead of laying a second
            // mesh over the cube. The lid, timber frame and clasp are flush
            // with the original collision surface. The single-colour ghost
            // leaves negative space wherever a dark joint would be.
            public int DrawCrateFace(int side, bool preview = false)
            {
                int first = positions.Count;
                var fixture = this;
                var frame = B.BranchwoodLog;
                var panel = B.WorkPlank;
                var seam = B.CharredLog;
                void Panel(BlockId wood, float x, float y, float w, float h)
                {
                    if (preview && (wood == seam || wood == B.DarkSlate)) return;
                    var uv = Window(BlockVisualAtlas.GetTileRect(wood, 0), x / 16, y / 16, w / 16, h / 16);
                    if (side == TopFaceIndex || side == BottomFaceIndex)
                        fixture.BoxFace(new(x, 0, y), new(w, 16, h), side, uv, 0);
                    else if (side < 2)
                        fixture.BoxFace(new(0, y, x), new(16, h, w), side, uv, 0);
                    else
                        fixture.BoxFace(new(x, y, 0), new(w, h, 16), side, uv, 0);
                }

                Panel(frame, 0, 0, 16, 2);
                if (side == TopFaceIndex || side == BottomFaceIndex)
                {
                    Panel(frame, 0, 14, 16, 2);
                    Panel(frame, 0, 2, 2, 12);
                    Panel(frame, 14, 2, 2, 12);
                    Panel(panel, 2, 2, 12, 3.5f);
                    Panel(seam, 2, 5.5f, 12, .75f);
                    Panel(panel, 2, 6.25f, 12, 3.5f);
                    Panel(seam, 2, 9.75f, 12, .75f);
                    Panel(panel, 2, 10.5f, 12, 3.5f);
                }
                else
                {
                    Panel(frame, 0, 2, 2, 9);
                    Panel(frame, 14, 2, 2, 9);
                    if (preview)
                    {
                        Panel(panel, 2, 2, 12, 3);
                        Panel(panel, 2, 5.75f, 12, 2.25f);
                    }
                    else Panel(panel, 2, 2, 12, 6);
                    Panel(panel, 2, 8, 4, 3);
                    Panel(panel, 10, 8, 4, 3);
                    Panel(seam, 0, 11, 6, 1);
                    Panel(seam, 10, 11, 6, 1);
                    if (side >= 4)
                    {
                        Panel(frame, 0, 12, 6, 4);
                        Panel(frame, 10, 12, 6, 4);
                        Panel(frame, 6, 14, 4, 2);
                        Panel(B.DarkSlate, 6, 8, 4, 1);
                        Panel(B.PaleSand, 6, 9, 4, 2);
                        Panel(B.PaleSand, 6, 11, 1, 1);
                        Panel(B.PaleSand, 9, 11, 1, 1);
                        Panel(B.DarkSlate, 7, 11, 2, 1);
                        Panel(B.DarkSlate, 6, 12, 4, 2);
                    }
                    else
                    {
                        Panel(seam, 6, 8, 4, 4);
                        Panel(frame, 0, 12, 16, 4);
                    }
                }
                return (positions.Count - first) / 4;
            }

            // All coordinates in sixteenths. The mesh is also the physical collider,
            // so an open panel keeps a hittable edge without blocking the doorway.
            void DrawWoodwork(BlockId id, BlockPosition support)
            {
                if (Furniture.IsDoor(id))
                {
                    DrawPanel(id, support);
                    return;
                }

                // Default front is -Z. Rotate every plank, including the collider.
                var fixture = this;
                void Box(BlockId tile, float x, float y, float z, float w, float h, float d)
                {
                    if (id == B.Bench && support.X > 0)
                        fixture.Box(tile, 16 - z - d, y, x, d, h, w);
                    else if (id == B.Bench && support.X < 0)
                        fixture.Box(tile, z, y, 16 - x - w, d, h, w);
                    else if (id == B.Bench && support.Z > 0)
                        fixture.Box(tile, 16 - x - w, y, 16 - z - d, w, h, d);
                    else fixture.Box(tile, x, y, z, w, h, d);
                }

                var oak = B.BranchwoodLog;
                var dark = B.CharredLog;
                var board = B.WorkPlank;
                if (Furniture.IsBed(id))
                {
                    bool head = id == B.WoodenBed;
                    for (int x = 1; x <= 13; x += 12)
                        Box(oak, x, 0, head ? .5f : 13.5f, 2, head ? 12 : 8, 2);
                    // Butt the frame rails together. The mattress sits inside the
                    // posts so their long outer edges do not share a plane.
                    Box(dark, .75f, 4, 0, 14.5f, 1, 16);
                    Box(board, 1.5f, 5, 0, 13, 1.6f, 16);
                    Box(B.Bedroll, 1.25f, 6.6f, head ? 2 : 0, 13.5f, 2, head ? 14 : 15);
                    if (head)
                    {
                        Box(board, 3, 6, .75f, 10, 5.5f, 1.5f);
                        Box(B.PaleSand, 2, 8.6f, 2.25f, 12, 1.7f, 5);
                    }
                    else
                        Box(B.SmoothBranchwood, .9f, 8.55f, 10, 14.2f, .35f, 2.5f);
                }
                else if (id == B.Shelf)
                {
                    for (int x = 1; x <= 13; x += 12)
                        Box(oak, x, 0, 4, 2, 13.5f, 8);
                    Box(dark, 3, 1, 11, 10, 12, 1);
                    Box(board, 3, 1, 4, 10, 1, 7);
                    Box(board, 3, 7, 4, 10, 1, 7);
                    Box(board, .5f, 13.5f, 3.5f, 15, 1.5f, 9);
                }
                else
                {
                    bool table = id == B.Table;
                    float side = id == B.Stool ? 3 : .5f;
                    float end = table ? .5f : 3;
                    float top = table ? 12.5f : 7.7f;
                    for (int i = 0; i < 2; i++)
                    {
                        float x = i == 0 ? side + .5f : 13.5f - side;
                        Box(oak, x, 0, end + .5f, 2, top - 1.5f, 2);
                        Box(oak, x, 0, 13.5f - end, 2, top - 1.5f, 2);
                        Box(dark, x, 2, end + 2.5f, 2, 1, 11 - end * 2);
                    }
                    Box(dark, side + 1, top - 3, 6, 14 - side * 2, 1.5f, 4);
                    Box(board, side, top - 1.5f, end, 16 - side * 2, 1.5f, 16 - end * 2);
                    if (id == B.Bench)
                    {
                        Box(oak, 1, 7.7f, 11, 2, 6, 2);
                        Box(oak, 13, 7.7f, 11, 2, 6, 2);
                        Box(board, .75f, 11, 10, 14.5f, 3.25f, 1.5f);
                    }
                }
            }

            void DrawPanel(BlockId id, BlockPosition hinge)
            {
                bool open = Furniture.IsOpen(id);
                bool hatch = Furniture.IsHatch(id);
                bool upper = Furniture.IsUpper(id);
                bool acrossZ = (hinge.Z != 0) != open;
                bool high = !hatch && (hinge.X > 0 || hinge.Z > 0);
                var mesh = this;
                void Rail(BlockId tile, float x, float y, float inset, float width, float height, float depth)
                {
                    // Closed leaves mirror their handles. Once open the same
                    // hinge mirrors the panel thickness against the outer jamb.
                    if (high && open) inset = 16 - inset - depth;
                    else if (high) x = 16 - x - width;
                    if (hatch && !open)
                        mesh.Box(tile, x, 13 + inset, y, width, depth, height);
                    else if (acrossZ)
                        mesh.Box(tile, inset, y, x, depth, height, width);
                    else
                        mesh.Box(tile, x, y, inset, width, height, depth);
                }
                // Stiles, raised panels, forged straps and a double-sided handle.
                // Infill ends at the stiles and cross rails. Continuing through
                // them would draw two different grains at the same depth.
                Rail(B.WorkPlank, 1.75f, 0, 1, 12.5f, 2, 1.5f);
                Rail(B.WorkPlank, 1.75f, 3.5f, 1, 12.5f, 9, 1.5f);
                Rail(B.WorkPlank, 1.75f, 14, 1, 12.5f, 2, 1.5f);
                Rail(B.BranchwoodLog, 0, 0, .75f, 1.75f, 16, 2);
                Rail(B.BranchwoodLog, 14.25f, 0, .75f, 1.75f, 16, 2);
                Rail(B.SmoothBranchwood, 1.75f, 2, .75f, 12.5f, 1.5f, 2);
                Rail(B.SmoothBranchwood, 1.75f, 12.5f, .75f, 12.5f, 1.5f, 2);
                Rail(B.DarkSlate, .25f, upper ? 12.75f : 2.25f, .5f, 4.75f, 1, 2.5f);
                if (!upper)
                    Rail(B.CharredLog, 12, hatch ? 7 : 13.5f, .1f, 1.5f, 1.5f, hatch ? 2.85f : 3.3f);
            }
        }
    }
}
