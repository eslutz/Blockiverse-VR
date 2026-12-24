using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Gameplay
{
    public static partial class ChunkMeshBuilder
    {
        readonly partial struct FixtureMesh
        {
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
