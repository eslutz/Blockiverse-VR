using System;
using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.WorldGen
{
    partial class SettlementBuilding
    {
        // The lot is graded clear to the sky. Read the roof actually built for
        // this variant, including the upper storey of the inn. A continuous
        // masonry flue seals both slabs against weather and water, with the
        // outlet one full block above the local roof.
        void BuildChimney(VoxelWorld world, BlockPosition hearth)
        {
            int roof = StructureService.FindSurfaceY(world, hearth.X, hearth.Z);
            if (roof < hearth.Y + (Upstairs ? 7 : 3) || roof + 2 >= world.Bounds.Height)
                throw Invalid($"no clear chimney outlet at {hearth}");
            for (int y = hearth.Y + 1; y <= roof + 1; y++)
                world.SetBlock(new BlockPosition(hearth.X, y, hearth.Z), B.Chimney);
        }

        // Each storey is four blocks high. The inn has two stacked
        // stair flights. A traveler can reach the cellar from the far
        // end of the same staircase, without crossing a sleeping space.
        void BuildLevels(VoxelWorld world, BlockPosition origin, int variant)
        {
            bool inn = Kind == Structure.Inn;
            int half = Width / 2, stair = inn ? 3 : 2;
            var front = origin + new BlockPosition(X + half, 0, Z);
            void Put(int x, int y, int z, BlockId id) =>
                world.SetBlock(front + new BlockPosition(x, y, z), id);

            for (int x = -half; x <= half; x++)
            for (int z = 0; z < Depth; z++)
            {
                bool edge = Math.Abs(x) == half || z == 0 || z == Depth - 1;
                bool post = Math.Abs(x) == half && (z == 0 || z == Depth - 1);
                if (inn)
                {
                    Put(x, -5, z, B.CutstoneBlock);
                    for (int y = -4; y < -1; y++)
                        Put(x, y, z, edge ? B.CutstoneBlock : B.Air);
                }

                Put(x, 3, z, edge ? B.SmoothBranchwood : B.WorkPlank);
                for (int y = 4; y <= 6; y++)
                {
                    bool window = y == 5 && (Math.Abs(x) == half ? z == 2 || z == 4 : Math.Abs(x) == half - 1);
                    Put(x, y, z, !edge ? B.Air : post ? B.BranchwoodLog : window ? B.ClearpaneGlass :
                        y == 6 ? B.SmoothBranchwood : variant == 1 ? B.WorkPlank : B.WhiteLimestone);
                }

                int ridge = variant == 0 ? Math.Abs(x) : variant == 1 ? Math.Abs(z - 3) :
                    Math.Max(Math.Abs(x), Math.Abs(z - 3));
                int roof = Math.Min(world.Bounds.Height - front.Y - 1, 7 + Math.Max(0, 2 - ridge / 2));
                for (int y = 7; y < roof; y++) Put(x, y, z, edge ? B.WorkPlank : B.Air);
                Put(x, roof, z, B.DarkSlate);
            }

            // The central partition has a two-cell opening into the landing.
            for (int z = 1; z <= 5; z++)
            for (int y = 4; y <= 6; y++)
                if (z <= 2 || z == 5 || y == 6)
                    Put(0, y, z, B.WorkPlank);
            // Keep the partition continuous. The lamp occupies the room on its west side.
            Put(-1, 6, 2, B.Lantern);
            Put(-half + 1, 4, 1, B.WoodenBed);
            Put(-half + 1, 4, 2, B.WoodenBedFoot);
            Put(-half + 1, 4, 5, B.Table);
            Put(-half + 2, 4, 5, B.Stool);
            // Mount one cell inside the rear wall, clear of the two-high doorway.
            Put(0, 2, Depth - 2, B.Lantern);
            if (inn)
            {
                Put(1, 4, 1, B.WoodenBed);
                Put(1, 4, 2, B.WoodenBedFoot);
                Put(-2, 4, 1, B.Shelf);
                // A serving counter faces the central aisle downstairs.
                Put(-3, 1, 4, B.PantryJar);
                Put(-4, -4, 1, B.StorageCrate);
                Put(-4, -4, 2, B.Shelf);
                Put(-4, -4, 3, B.Shelf);
                Put(-3, -4, 5, B.ReedBasket);
                Put(-2, -4, 5, B.PantryJar);
                Put(0, -2, 1, B.Lantern);
                Put(0, -2, Depth - 2, B.Lantern);
            }

            for (int step = 0; step <= 4; step++)
            {
                int z = step + 1;
                // Clear the reserved shaft through both slabs. In the inn the
                // underside of one flight is the ceiling over the next.
                for (int y = inn ? -4 : 0; y <= 6; y++) Put(stair, y, z, B.Air);
                if (!inn)
                    for (int y = 0; y < step - 1; y++) Put(stair, y, z, B.WorkPlank);
            }
            Flight(world, front + new BlockPosition(stair, 0, 1), 4, B.WoodenStairs, true);
            if (inn) Flight(world, front + new BlockPosition(stair, -4, 1), 4, B.CutstoneStairs, true);
        }

        // The first cell is the lower landing at foot height. Every storey
        // rises toward +Z, the zero-facing direction shared with placement.
        internal static void Flight(VoxelWorld world, BlockPosition start, int rise, BlockId stair, bool tracked)
        {
            for (int step = 0; step <= rise; step++)
            {
                var feet = start + new BlockPosition(0, step, step);
                world.SetBlock(feet + new BlockPosition(0, -1, 0), step > 0 ? stair :
                    stair == B.WoodenStairs ? B.WorkPlank : B.CutstoneBlock, tracked);
                for (int h = 0; h < 3; h++)
                    world.SetBlock(feet + new BlockPosition(0, h, 0), B.Air, tracked);
            }
        }

        // Only fresh worlds get the new shell as tracked edits. Old saves
        // still regenerate the original terrain and replay their own edits.
        void BuildShell(VoxelWorld world, BlockPosition origin, int variant, string[] plan)
        {
            int width = plan[0].Length;
            bool house = Kind == Structure.House, lodge = Kind == Structure.Lodge;
            int eaves = house ? 1 : 0;
            // The original workshop roof projects one cell past the front.
            // Keep the overhang and close the new sides under its ridge.
            bool facesPositiveZ = Workshop && HouseDoorOffset > 0;
            int first = Workshop && !facesPositiveZ ? -1 : -eaves;
            int last = facesPositiveZ ? Depth : Depth - 1 + eaves;
            int top = Kind == Structure.Inn ? 4 : 3;
            var corner = origin + new BlockPosition(X, 0, Z);
            uint detail = DeterministicHash.Hash(world.Seed, corner.X, corner.Y, corner.Z, 7634);
            var trim = (detail & 1) == 0 ? B.SmoothBranchwood : B.BranchwoodLog;
            var sill = (detail & 2) == 0 ? B.CutstoneBlock : B.FiredBrickBlock;
            var panel = ((detail >> 2) % 3) switch
            {
                0 => Wall,
                1 => B.WhiteLimestone,
                _ => B.WorkPlank
            };

            // The existing compact house roof spans seven cells in both
            // axes. Replace it in that same envelope even on wider lots.
            int east = house ? 5 : width - 1;
            for (int z = first; z <= last; z++)
            for (int x = -eaves; x <= east; x++)
            {
                int dx = Math.Abs(x - (house ? 2 : width / 2));
                int dz = Math.Abs(2 * z - (Depth - 1)) / 2;
                int rise = variant switch
                {
                    0 => lodge ? 0 : Math.Max(0, (4 - dx) / 2),
                    1 => Math.Max(0, (4 - dz) / 2),
                    _ => Math.Max(0, 3 - Math.Max(dx, dz))
                };
                int roof = Math.Min(5, top + rise);
                bool inside = x >= 0 && x < width && z >= 0 && z < Depth;
                bool end = z == 0 || z == Depth - 1;
                bool side = x == 0 || x == width - 1;
                bool wall = inside && (end || side);
                bool door = wall && plan[z][x] == '+';
                var p = corner + new BlockPosition(x, 0, z);
                void Put(int y, BlockId block) => world.SetBlock(p + new BlockPosition(0, y, 0), block);

                // Remove the original gable and close the new one right
                // up to its roof before mounting the lamps.
                for (int y = top; y <= 5; y++)
                {
                    if (y == roof) Put(y, lodge && variant == 0 ? B.WorkPlank : B.DarkSlate);
                    else if (wall && y < roof) Put(y, panel);
                    else Put(y, B.Air);
                }
                if (!inside) continue;
                Put(-1, B.WorkPlank);
                if (!wall)
                {
                    // Clear old walls under the eave and obsolete awning posts.
                    // Attach to the inner wall, clear of the furniture below and
                    // independent of the roof height. BuildLevels adds the inn lights.
                    bool lamp = (house && x == 2 || lodge && x == 4) && z == Depth - 2 ||
                        Kind == Structure.Workshop && x == width / 2 && z == (facesPositiveZ ? 1 : Depth - 2);
                    Put(2, lamp ? B.Lantern : B.Air);
                    if (Kind == Structure.Inn) Put(3, B.Air);
                    continue;
                }

                bool post = side && end;
                // Owen's light markers refer to the two front sills and the
                // rear guest window. Keep this glazing in every inn design.
                bool window = !post && (side ? dz == 0 || variant == 1 :
                    Kind == Structure.Inn ? dx == 2 :
                    dx == 1 + (int)((detail >> 4) & 1) || variant == 2 && dx == 0);
                for (int y = 0; y < top; y++)
                {
                    if (door && y < 2) continue;
                    if (post) Put(y, y == 0 && variant != 0 ? sill : trim);
                    else if ((y == 1 && window) || (y == 3 && door)) Put(y, B.ClearpaneGlass);
                    else if (y == 2 && (door || variant == 2)) Put(y, trim);
                    else Put(y, y == 0 && variant == 1 ? sill : panel);
                }
            }

            // The lamptender works outside. Never replace the lintel or put a
            // lamp above the dining seats. Use her actual job location.
            if (lodge)
                world.SetBlock(SettlementFurnishings.CampLamp.At(origin), B.LumenLamp);

            // Project a timber rain hood over the entry without a post in
            // the street. The wider lodge can cover its whole dining side.
            if (!house && variant != 0)
            {
                int span = variant == 1 ? 1 : width / 2 - 1;
                int center = width / 2;
                for (int i = -span; i <= span; i++)
                {
                    // A rear overhang can block a rising trail outside the graded square.
                    var beam = corner + new BlockPosition(center + i, 3, facesPositiveZ ? Depth : -1);
                    world.SetBlock(beam, Math.Abs(i) == span ? trim : B.WorkPlank);
                    if (Math.Abs(i) == span && !(lodge && i == 3))
                        world.SetBlock(beam + new BlockPosition(0, -1, facesPositiveZ ? -1 : 1), trim);
                }
            }
        }
    }
}
