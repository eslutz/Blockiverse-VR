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

            void DrawPanel(BlockId id, BlockPosition hinge)
            {
                bool open = Furniture.IsOpen(id);
                bool hatch = Furniture.IsHatch(id);
                bool upper = Furniture.IsUpper(id);
                bool acrossZ = System.Math.Abs(Furniture.PanelAxis(id, hinge)) == 1;
                bool high = !hatch && (hinge.X > 0 || hinge.Z > 0);
                var mesh = this;
                void Rail(BlockId tile, float x, float y, float inset, float width, float height, float depth)
                {
                    // Closed leaves mirror their handles. Once open the same
                    // hinge mirrors the panel thickness against the outer jamb.
                    if (high && open) inset = 16 - inset - depth;
                    else if (high) x = 16 - x - width;
                    if (!hatch && hinge.Y > 0)
                    {
                        if (open) x = 16 - x - width;
                        else inset = 16 - inset - depth;
                    }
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
                Rail(B.BranchwoodLog, 0, 0, Furniture.DoorStileInset, 1.75f, 16, Furniture.DoorStileDepth);
                Rail(B.BranchwoodLog, 14.25f, 0, Furniture.DoorStileInset, 1.75f, 16, Furniture.DoorStileDepth);
                Rail(B.SmoothBranchwood, 1.75f, 2, .75f, 12.5f, 1.5f, 2);
                Rail(B.SmoothBranchwood, 1.75f, 12.5f, .75f, 12.5f, 1.5f, 2);
                Rail(B.DarkSlate, .25f, upper ? 12.75f : 2.25f, .5f, 4.75f, 1, 2.5f);
                if (!upper)
                    Rail(B.CharredLog, 12, hatch ? 7 : 13.5f, .1f, 1.5f, 1.5f, hatch ? 2.85f : 3.3f);
            }
        }
    }
}
