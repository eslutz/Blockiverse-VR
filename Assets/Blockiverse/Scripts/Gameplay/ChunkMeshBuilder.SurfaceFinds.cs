using Blockiverse.Voxel;
using UnityEngine;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Gameplay
{
    public static partial class ChunkMeshBuilder
    {
        static bool SurfaceFind(BlockId id) =>
            id == B.ResinKnot || id == B.SurfacePebbles || id == B.FlintyShingle ||
            id == B.BrightsaltCrust || id == B.ShellgritBed;

        static bool Furnishing(BlockId id) =>
            id == B.Bedroll || id == B.ToolRack || id == B.PrepBoard || id == B.BuildTable ||
            id == B.MendBench || id == B.BellowsForge || Furniture.IsWoodwork(id);

        readonly partial struct FixtureMesh
        {
            // All of these are real mesh faces inside a single logical cell.
            // The chunk collider, mining hit and held model share the same geometry.
            void DrawFind(BlockId id)
            {
                int quarter = ((int)origin.x * 13 + (int)origin.z * 7) & 3;
                if (id == B.ResinKnot)
                {
                    // Broken branch, bark spur, two attached beads of sap.
                    Chip(B.BranchwoodLog, 8, 0, 8, 12, 4.1f, 4.6f, .73f, .7f, quarter, .22f);
                    Chip(B.BranchwoodLog, 10, 2, 7, 3.3f, 4.3f, 3.5f, .6f, .8f, quarter, -.2f);
                    Chip(id, 6.2f, 2, 9.4f, 4.8f, 3.35f, 4, .50f, -.4f, quarter, .12f);
                    Chip(id, 8.8f, .2f, 10, 2.6f, 2.45f, 2.4f, .45f, -.18f, quarter);
                }
                else if (id == B.BrightsaltCrust)
                {
                    Chip(id, 8, 0, 8, 12, 1.1f, 9, .9f, 0, quarter, .14f);
                    Chip(B.WhiteLimestone, 5, .68f, 7, 4, 1.5f, 4, .68f, .4f, quarter);
                    Chip(id, 9.3f, .6f, 9, 4.2f, 2.4f, 4, .49f, -.7f, quarter);
                }
                else if (id == B.ShellgritBed)
                {
                    Chip(id, 8, 0, 8, 12, 1.3f, 10, .9f, 0, quarter, -.19f);
                    Chip(B.PaleSand, 5, .8f, 6, 3, 1.4f, 4.3f, .49f, .17f, quarter, .18f);
                    Chip(B.WhiteLimestone, 9, 1, 9, 4.3f, 1.3f, 3.6f, .49f, .3f, quarter, -.17f);
                }
                else if (id == B.FlintyShingle)
                {
                    Chip(B.DarkSlate, 8, 0, 8, 11, 1.7f, 7, .75f, .3f, quarter, .22f);
                    Chip(id, 6, 1, 7, 6, 2.4f, 3.5f, .35f, 1.6f, quarter, -.18f);
                    Chip(id, 11, 0, 11, 5, 1.75f, 3, .4f, -.75f, quarter);
                }
                else
                {
                    Chip(id, 6.1f, 0, 8.6f, 6, 2.4f, 5, .57f, .22f, quarter, -.1f);
                    Chip(B.Graystone, 10.5f, 0, 5, 4.7f, 1.85f, 3.7f, .6f, .12f, quarter);
                    Chip(id, 11.8f, 0, 11, 2.9f, 1.25f, 2.5f, .52f, -.17f, quarter);
                }
            }

            // A six-sided taper with a sloping crown. Local coordinates are
            // in sixteenths. Quarter turns avoid repeating a stamp on the ground.
            void Chip(BlockId id, float x, float y, float z, float w, float h, float d,
                float taper, float shift, int quarter, float skew = 0)
            {
                bool resin = id == B.ResinKnot;
                for (int side = 0; side < 6; side++)
                {
                    int first = positions.Count;
                    Rect uv = BlockVisualAtlas.GetTileRect(id, side);
                    if (resin) uv = Window(uv, .38f, .36f, .26f, .33f);
                    var tint = light;
                    if (resin) tint.b = .07f;
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 v = FaceVertices[side, k];
                        float span = v.y == 0 ? 1 : taper;
                        float a = x - 8 + (v.x - .5f) * w * span + v.y * shift;
                        float b = z - 8 + (v.z - .5f) * d * span + (v.x - .5f) * w * skew;
                        for (int j = 0; j < quarter; j++) (a, b) = (-b, a);
                        float lift = h * v.y * (.92f + (v.x - .5f) * .15f);
                        positions.Add(origin + new Vector3(8 + a, y + lift, 8 + b) / 16f);
                        texCoords.Add(TileCorner(uv, k));
                        colors.Add(tint);
                    }
                    Quad(first);
                }
            }

            void DrawFurniture(BlockId id)
            {
                var oak = B.BranchwoodLog;
                var plank = B.WorkPlank;
                var trim = B.CharredLog;
                if (id == B.Bedroll)
                {
                    Box(trim, 1, 0, .5f, 14, 1, 15);
                    Box(id, 1.5f, 1, 1, 13, 2, 14);
                    Box(B.PaleSand, 2, 3, 11, 12, 1.65f, 4);
                    Box(id, 1.25f, 2.9f, 7, 13.5f, .8f, 2.3f);
                }
                else if (id == B.ToolRack)
                {
                    for (int x = 1; x <= 13; x += 12)
                    {
                        Box(trim, x, 0, 3, 2, 2, 10);
                        Box(oak, x, 2, 7, 2, 13, 2);
                    }
                    Box(plank, .5f, 4, 7, 15, 2, 2);
                    Box(id, .5f, 11, 6.5f, 15, 3, 3);
                    for (int x = 4; x <= 10; x += 3)
                    {
                        Box(oak, x, 3, 5.5f, 1, 10, 1);
                        Box(B.DarkSlate, x - .7f, 12, 4.5f, 2.4f, 2, 1.4f);
                    }
                }
                else if (id == B.BellowsForge)
                {
                    Box(B.DarkSlate, .5f, 0, .5f, 15, 3, 15);
                    Box(id, 1, 3, 1, 14, 7, 14);
                    Box(B.CharredLog, 2, 10, 2, 12, 1, 12);
                    Box(B.FiredBrickBlock, .75f, 10, 1, 2, 4, 14);
                    Box(B.FiredBrickBlock, 13.25f, 10, 1, 2, 4, 14);
                    Box(B.FiredBrickBlock, 2.75f, 10, 13, 10.5f, 4, 2);
                    Box(B.EmbercoalSeam, 4, 11, 4, 8, 1, 7, .11f);
                }
                else
                {
                    for (int x = 1; x <= 12; x += 11)
                    for (int z = 2; z <= 11; z += 9)
                        Box(oak, x, 0, z, 3, 11, 3);
                    Box(trim, 2, 3, 5, 12, 1, 6);
                    Box(plank, .5f, 11, 1, 15, 1.4f, 14);
                    Box(id, .25f, 12.4f, 1, 15.5f, 1.5f, 14);
                    if (id == B.PrepBoard)
                        Box(B.SmoothBranchwood, 3, 13.9f, 4, 10, .8f, 7);
                    if (id == B.MendBench)
                    {
                        Box(B.DarkSlate, 1, 13.9f, 2, 3, 2, 5);
                        Box(trim, 1, 10, .5f, 3, 5, 1.5f);
                    }
                }
            }
        }
    }
}
