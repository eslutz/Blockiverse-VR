using System;
using System.Collections.Generic;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Voxel
{
    // Share the same sixteenths between the chunk collider, rendered model,
    // dedicated server support and line of sight. Build once for all mesh workers.
    public static class FurnitureGeometry
    {
        // Shared rest surfaces, in the same sixteenths as the fixture parts.
        public const float MattressTop = 8.6f, RollTop = 3;
        public const float PillowCenter = 4.75f, RollPillowCenter = 13;
        public const float PillowRise = 1.7f, RollPillowRise = 1.65f;

        public readonly struct Part
        {
            public readonly BlockId Tile;
            public readonly float X, Y, Z, Width, Height, Depth, Emission;

            public Part(BlockId tile, float x, float y, float z, float width, float height, float depth, float emission)
            {
                Tile = tile;
                X = x;
                Y = y;
                Z = z;
                Width = width;
                Height = height;
                Depth = depth;
                Emission = emission;
            }
        }

        static readonly BlockPosition[] directions = { new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1) };
        static readonly Dictionary<BlockId, Part[]> parts = new();
        static readonly Dictionary<BlockPosition, Part[]> benches = new();
        static readonly Dictionary<(BlockId, BlockPosition), Part[]> directional = new();

        static FurnitureGeometry()
        {
            foreach (var id in new[] { B.Bedroll, B.WoodenBed, B.WoodenBedFoot, B.Stool, B.Bench, B.Table,
                B.Shelf, B.ToolRack, B.PrepBoard, B.BuildTable, B.MendBench, B.BellowsForge })
                parts.Add(id, Build(id, default));
            foreach (var direction in directions)
                benches.Add(direction, Build(B.Bench, direction));
            foreach (var id in new[] { B.WoodenStairs, B.CutstoneStairs, B.WoodenBed, B.WoodenBedFoot, B.Bedroll })
                foreach (var direction in directions)
                    directional.Add((id, direction), Build(id, direction));
        }

        // Composite furniture borrows the active pack's wood or bedding.
        // Stairs have their own surface so a pack can change just the treads.
        public static BlockId PrimaryTile(BlockId id)
        {
            if (!Furniture.IsWoodwork(id)) return id;
            return Furniture.IsBed(id) ? B.Bedroll : B.WorkPlank;
        }

        public static bool HasParts(BlockId id) => BlockState.IsStair(id) || parts.ContainsKey(id);

        public static ReadOnlySpan<Part> Parts(BlockId id, BlockPosition support) =>
            (BlockState.IsStair(id) || Furniture.IsBed(id))
                ? directional[(id, support == default ? BlockState.StairDirection(0) : support)] :
            id == B.Bench && benches.TryGetValue(support, out var bench) ? bench : parts[id];

        public static BlockPosition BenchFacing(VoxelWorld world, BlockPosition cell,
            BlockPosition? removed = null, BlockPosition? companion = null)
        {
            foreach (var direction in directions)
            {
                var neighbor = cell + direction;
                if (neighbor != removed && neighbor != companion && world.Contains(neighbor) &&
                    world.GetBlock(neighbor) == B.Table) return direction;
            }
            return default;
        }

        public static ReadOnlySpan<Part> At(VoxelWorld world, BlockPosition cell, BlockId id,
            BlockPosition? removed = null, BlockPosition? companion = null) =>
            Parts(id, BlockState.IsStair(id) || Furniture.IsBed(id) ? BlockState.StairDirection(world.GetBlockState(cell)) :
                id == B.Bench ? BenchFacing(world, cell, removed, companion) : default);

        static Part[] Build(BlockId id, BlockPosition support)
        {
            if (BlockState.IsStair(id))
            {
                var treads = new Part[4];
                var tile = PrimaryTile(id);
                for (int i = 0; i < treads.Length; i++)
                {
                    int start = (support.X + support.Z > 0 ? i : 3 - i) * 4;
                    treads[i] = support.X != 0 ? new Part(tile, start, 0, 0, 4, 4 + i * 4, 16, 0) :
                        new Part(tile, 0, 0, start, 16, 4 + i * 4, 4, 0);
                }
                return treads;
            }
            var boxes = new List<Part>(12);
            // Default front is -Z. Rotate every plank, including the collider.
            void Box(BlockId tile, float x, float y, float z, float w, float h, float d, float emission = 0f)
            {
                if (Furniture.IsBed(id) && support.X > 0)
                    boxes.Add(new Part(tile, z, y, 16 - x - w, d, h, w, emission));
                else if (Furniture.IsBed(id) && support.X < 0)
                    boxes.Add(new Part(tile, 16 - z - d, y, x, d, h, w, emission));
                else if (Furniture.IsBed(id) && support.Z < 0)
                    boxes.Add(new Part(tile, 16 - x - w, y, 16 - z - d, w, h, d, emission));
                else if (id == B.Bench && support.X > 0)
                    boxes.Add(new Part(tile, 16 - z - d, y, x, d, h, w, emission));
                else if (id == B.Bench && support.X < 0)
                    boxes.Add(new Part(tile, z, y, 16 - x - w, d, h, w, emission));
                else if (id == B.Bench && support.Z > 0)
                    boxes.Add(new Part(tile, 16 - x - w, y, 16 - z - d, w, h, d, emission));
                else boxes.Add(new Part(tile, x, y, z, w, h, d, emission));
            }

            if (Furniture.IsWoodwork(id))
            {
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
                    Box(B.Bedroll, 1.25f, MattressTop - 2, head ? 2 : 0, 13.5f, 2, head ? 14 : 15);
                    if (head)
                    {
                        Box(board, 3, 6, .75f, 10, 5.5f, 1.5f);
                        // Support envelope. The visible pillow rounds inward
                        // from its corners and compresses under the head.
                        Box(B.PaleSand, 2, MattressTop, PillowCenter - 2.5f, 12, PillowRise, 5);
                    }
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
            else
            {
                var oak = B.BranchwoodLog;
                var plank = B.WorkPlank;
                var trim = B.CharredLog;
                if (id == B.Bedroll)
                {
                    Box(trim, 1, 0, .5f, 14, 1, 15);
                    Box(id, 1.5f, RollTop - 2, 1, 13, 2, 14);
                    Box(B.PaleSand, 2, RollTop, RollPillowCenter - 2, 12, RollPillowRise, 4);
                    Box(id, 1.25f, 2.9f, 7, 13.5f, .8f, 2.3f);
                }
                else if (id == B.ToolRack)
                {
                    for (int x = 1; x <= 13; x += 12)
                    {
                        Box(trim, x, 0, 3, 2, 2, 10);
                        Box(oak, x, 2, 7, 2, 13, 2);
                    }
                    // Butt the cross rail into the uprights instead of drawing their
                    // front and rear faces on the very same planes.
                    Box(plank, 3, 4, 7, 10, 2, 2);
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
            return boxes.ToArray();
        }
    }
}
