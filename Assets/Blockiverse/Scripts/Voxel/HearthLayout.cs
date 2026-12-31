using System;
using System.Collections.Generic;

namespace Blockiverse.Voxel
{
    public enum HearthPiece { None, RaisedBase, Extension, Hood }

    public readonly struct HearthSection
    {
        public readonly HearthPiece Piece;
        public readonly BlockPosition Base, Stack;
        public readonly int Joins, Rise, WestSpan, EastSpan, SouthSpan, NorthSpan;

        internal HearthSection(HearthPiece piece, BlockPosition floor, BlockPosition stack, int joins,
            int minX, int maxX, int minZ, int maxZ)
        {
            Piece = piece;
            Base = floor;
            Stack = stack;
            Joins = joins;
            Rise = stack.Y - floor.Y;
            WestSpan = stack.X - minX;
            EastSpan = maxX - stack.X;
            SouthSpan = stack.Z - minZ;
            NorthSpan = maxZ - stack.Z;
        }
    }

    // Joins are derived from loaded blocks. Each half keeps its own fuel and
    // harvest state, so splitting a row never requires redistributing items.
    public static class HearthLayout
    {
        public const int West = 1, East = 2, South = 4, North = 8;

        public const int MaxSections = 64, MaxRise = 6;
        static readonly BlockPosition[] Steps =
        {
            new(-1, 0, 0), new(1, 0, 0), new(0, 0, -1), new(0, 0, 1)
        };

        [ThreadStatic] static List<BlockPosition> scratch;

        public static bool Collect(VoxelWorld world, BlockPosition start, BlockId id, List<BlockPosition> footprint,
            BlockPosition? ignore = null)
        {
            footprint.Clear();
            if (world == null || start == ignore || !Matches(world, start, id, false)) return false;
            footprint.Add(start);
            for (int i = 0; i < footprint.Count; ++i)
            foreach (var step in Steps)
            {
                var next = footprint[i] + step;
                if (next == ignore || !Matches(world, next, id, false) || footprint.Contains(next)) continue;
                if (footprint.Count == MaxSections) return false;
                footprint.Add(next);
            }
            return true;
        }

        // The opening rises only for complete rectangular courses. The first
        // incomplete course selects the outlet. A single-cell installation
        // always gets one raised hood and a conventional stack above that.
        public static HearthSection Describe(VoxelWorld world, BlockPosition cell)
        {
            if (world == null || !world.TryGetLoadedBlock(cell, out var id)) return default;
            var floor = cell;
            if (id == BlockRegistry.Chimney)
            {
                do
                {
                    if (cell.Y - floor.Y >= MaxRise) return default;
                    floor = new BlockPosition(floor.X, floor.Y - 1, floor.Z);
                    if (!world.TryGetLoadedBlock(floor, out id)) return default;
                } while (id == BlockRegistry.Chimney);
            }
            if (id != BlockRegistry.Fireplace || !Flue(world, floor, 1)) return default;

            var cells = scratch ??= new List<BlockPosition>(MaxSections);
            if (!Collect(world, floor, id, cells)) return default;
            int minX = floor.X, maxX = floor.X, minZ = floor.Z, maxZ = floor.Z;
            foreach (var p in cells)
            {
                minX = Math.Min(minX, p.X);
                maxX = Math.Max(maxX, p.X);
                minZ = Math.Min(minZ, p.Z);
                maxZ = Math.Max(maxZ, p.Z);
            }
            if (cells.Count != (maxX - minX + 1) * (maxZ - minZ + 1)) return default;

            int rise = 0;
            while (rise < (cells.Count == 1 ? 1 : MaxRise))
            {
                bool full = true;
                foreach (var p in cells)
                    if (!Flue(world, p, rise + 1)) { full = false; break; }
                if (!full) break;
                ++rise;
            }
            if (rise == 0 || cell.Y > floor.Y + rise) return default;

            // With no stack, the centred hood opening itself releases smoke.
            // Resolve ties by world coordinates so every chunk and client agrees.
            var stack = new BlockPosition(minX + (maxX - minX) / 2, floor.Y + rise, minZ + (maxZ - minZ) / 2);
            int best = int.MaxValue;
            foreach (var p in cells)
            {
                if (!Flue(world, p, rise + 1)) continue;
                int dx = p.X * 2 - minX - maxX, dz = p.Z * 2 - minZ - maxZ;
                int score = dx * dx + dz * dz;
                if (score > best || (score == best && (p.X > stack.X || (p.X == stack.X && p.Z >= stack.Z)))) continue;
                best = score;
                stack = new BlockPosition(p.X, floor.Y + rise, p.Z);
            }
            var piece = cell == floor ? HearthPiece.RaisedBase :
                cell.Y == stack.Y ? HearthPiece.Hood : HearthPiece.Extension;
            return new HearthSection(piece, floor, stack, Connections(world, floor, id), minX, maxX, minZ, maxZ);
        }

        static bool Flue(VoxelWorld world, BlockPosition p, int height) =>
            world.TryGetLoadedBlock(new BlockPosition(p.X, p.Y + height, p.Z), out var id) && id == BlockRegistry.Chimney;

        public static int Connections(VoxelWorld world, BlockPosition cell, BlockId id, bool burningOnly = false)
        {
            if (world == null || (id != BlockRegistry.Fireplace && id != BlockRegistry.Campfire) ||
                !Matches(world, cell, id, burningOnly)) return 0;
            int mask = 0;
            if (Matches(world, new BlockPosition(cell.X - 1, cell.Y, cell.Z), id, burningOnly)) mask |= West;
            if (Matches(world, new BlockPosition(cell.X + 1, cell.Y, cell.Z), id, burningOnly)) mask |= East;
            if (Matches(world, new BlockPosition(cell.X, cell.Y, cell.Z - 1), id, burningOnly)) mask |= South;
            if (Matches(world, new BlockPosition(cell.X, cell.Y, cell.Z + 1), id, burningOnly)) mask |= North;
            return mask;
        }

        static bool Matches(VoxelWorld world, BlockPosition p, BlockId id, bool burningOnly) =>
            world.TryGetLoadedBlock(p, out var block) && block == id &&
            (!burningOnly || id == BlockRegistry.Campfire || FireplaceFuel.Lit(world.GetBlockState(p)));

        // Height grows more slowly than area so a long fire stays under the lintel.
        public static float Scale(int mask) => (mask & 15) switch
        {
            0 => 1f,
            West or East or South or North => 1.18f,
            7 or 11 or 13 or 14 => 1.42f,
            15 => 1.50f,
            _ => 1.34f
        };
    }
}
