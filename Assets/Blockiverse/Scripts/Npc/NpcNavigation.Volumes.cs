using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Npc
{
    // Dimensions in metres, before the common juvenile scale is applied.
    // A walking animal's capsule extends towards its muzzle on local +Z.
    public readonly struct NpcFootprint
    {
        public readonly float Height, Radius, Length, Forward;
        public bool Horizontal => Length > 0;

        public NpcFootprint(NpcKind kind, NpcAction stance)
        {
            bool person = kind.Named() || kind.Worker();
            var definition = NpcCatalog.Get(kind);
            Height = definition.Height - (stance == NpcAction.Sit ? .35f : 0);
            bool horizontal = definition.Front > 0 || !person && kind.Motion() == NpcMotion.Walk && Height >= .68f;
            Radius = person ? .276f : Math.Clamp(Height * (horizontal ? .36f : .44f), .105f, .43f);
            Length = definition.Front > 0 ? definition.Front + definition.Rear :
                horizontal ? Math.Clamp(Height * 1.04f, .72f, 1.47f) : 0;
            Forward = definition.Front > 0 ? (definition.Front - definition.Rear) * .5f :
                horizontal ? Math.Min(.12f, Length * .1f) : 0;
        }

        public bool Overhangs(bool rear, float scale) =>
            Horizontal && (Length * .5f + (rear ? -Forward : Forward)) * scale > .5f;

        public static void Heading(int facing, out int x, out int z)
        {
            x = facing is 0 or 4 ? 0 : facing < 4 ? 1 : -1;
            z = facing is 2 or 6 ? 0 : facing < 2 || facing > 6 ? 1 : -1;
        }

        public bool OverlapsNeighbor(int dx, int dz, byte facing, float scale)
        {
            if (!Horizontal || Math.Abs(dx) > 1 || Math.Abs(dz) > 1) return false;
            Heading(facing, out int x, out int z);
            return (Overhangs(false, scale) && (dx == 0 || dx == x) && (dz == 0 || dz == z)) ||
                (Overhangs(true, scale) && (dx == 0 || dx == -x) && (dz == 0 || dz == -z));
        }
    }

    public sealed partial class NpcNavigation
    {
        readonly BlockPosition[] connected = new BlockPosition[128];
        readonly HashSet<BlockPosition> flood = new();

        // A free foot cell is insufficient for a grazing animal. Check the
        // neighbouring slabs crossed by its longitudinal capsule. Prefer the
        // nearest clear heading to changing position. During a step from an
        // adjacent cell, the body may pass over a one-block edge on its way.
        public bool TryFace(BlockPosition at, NpcKind kind, byte requested, out byte result,
            HashSet<BlockPosition> occupied = null, bool young = false, BlockPosition? leaving = null,
            BlockPosition? from = null)
        {
            result = requested;
            var shape = new NpcFootprint(kind, NpcAction.Idle);
            float scale = young ? .62f : 1;
            bool front = shape.Overhangs(false, scale), rear = shape.Overhangs(true, scale);
            if (!front && !rear) return true;
            var hinge = HingeAt(at);
            bool Axis(int x, int z) => (x == 0 || Free(x, 0)) && (z == 0 || Free(0, z)) &&
                (x == 0 || z == 0 || Free(x, z));
            bool Free(int x, int z)
            {
                var p = Offset(at, x, 0, z);
                return (hinge.X != x || hinge.Z != z) &&
                    (leaving == p || occupied?.Contains(p) != true) && Open(p, out var foot) &&
                    (foot == BlockRegistry.Air || !BlocksEdge(p, foot, -x, -z)) &&
                    (shape.Height * scale <= 1 || Open(Offset(p, 0, 1, 0)));
            }
            bool OverEdge()
            {
                if (from is not { } last || Math.Abs(last.X - at.X) + Math.Abs(last.Z - at.Z) != 1) return false;
                NpcFootprint.Heading(requested, out int x, out int z);
                return at.X - last.X == x && at.Z - last.Z == z &&
                    (!front || Free(x, z) || Rises(x, z)) && (!rear || Free(-x, -z) || last.Y > at.Y && Rises(-x, -z));
            }
            bool Rises(int x, int z) => Step(at, x, z, out var up) && up.Y == at.Y + 1 &&
                (leaving == up || occupied?.Contains(up) != true);
            // On a slope, go head first instead of sidling over each edge.
            if (from is { } start && start.Y != at.Y && OverEdge()) return true;
            for (int trial = 0; trial < 8; trial++)
            {
                int facing = (requested + ((trial & 1) == 0 ? -trial / 2 : (trial + 1) / 2)) & 7;
                NpcFootprint.Heading(facing, out int dx, out int dz);
                if (front && !Axis(dx, dz) || rear && !Axis(-dx, -dz)) continue;
                result = (byte)facing;
                return true;
            }
            return OverEdge();
        }

        bool Liquid(BlockPosition cell, BlockId water) =>
            world.Contains(cell) && world.GetBlock(cell) == water;

        public bool Shore(BlockPosition cell, BlockId water)
        {
            if (!Walkable(cell)) return false;
            for (int i = 0; i < 4; i++)
            {
                var next = Offset(cell, Dx[i], 0, Dz[i]);
                if (Liquid(next, water) || Open(next) && Liquid(Offset(next, 0, -1, 0), water)) return true;
            }
            return false;
        }

        // A fluid family and a connected volume are separate conditions. A flow
        // pouring through a wall is not a passage. Large rays and gliders need
        // clearance on opposite sides, not merely one unoccupied voxel.
        public bool Passable(BlockPosition cell, NpcMotion motion)
        {
            if (motion == NpcMotion.Walk) return Walkable(cell);
            if (!world.Contains(cell)) return false;
            if (motion == NpcMotion.Shorebird)
                return Walkable(cell) || Liquid(cell, B.Freshwater) && Open(Offset(cell, 0, 1, 0));
            if (motion == NpcMotion.Fly) return Open(cell);
            if (motion == NpcMotion.Glide)
                return Open(cell) && Open(Offset(cell, 0, 1, 0)) && (Open(Offset(cell, 1, 0, 0)) &&
                    Open(Offset(cell, -1, 0, 0)) || Open(Offset(cell, 0, 0, 1)) && Open(Offset(cell, 0, 0, -1)));
            BlockId water = motion is NpcMotion.Brine or NpcMotion.BrineBank or NpcMotion.Ray ? B.Brine : B.Freshwater;
            if (!Liquid(cell, water))
                return motion is NpcMotion.FreshBank or NpcMotion.BrineBank && Shore(cell, water);
            if (motion != NpcMotion.Ray) return true;
            return (Liquid(Offset(cell, 0, 1, 0), water) || Liquid(Offset(cell, 0, -1, 0), water)) &&
                (Liquid(Offset(cell, -1, 0, 0), water) && Liquid(Offset(cell, 1, 0, 0), water) ||
                Liquid(Offset(cell, 0, 0, -1), water) && Liquid(Offset(cell, 0, 0, 1), water));
        }

        public bool Neighbor(BlockPosition p, int direction, NpcMotion motion, out BlockPosition at)
        {
            at = p;
            if ((uint)direction >= 6) return false;
            if (motion == NpcMotion.Walk)
                return direction < 4 && Step(p, Dx[direction], Dz[direction], out at);
            if (motion == NpcMotion.Shorebird)
            {
                // Paddling is confined to the connected surface. The feet can cross a
                // single bank but cannot dive below a roof, swim a flow or climb water.
                if (direction >= 4) return false;
                int dx = Dx[direction], dz = Dz[direction];
                var side = Offset(p, dx, 0, dz);
                if (Liquid(side, B.Freshwater))
                {
                    at = side;
                    return Passable(side, motion);
                }
                if (Open(side) && Liquid(Offset(side, 0, -1, 0), B.Freshwater))
                {
                    at = Offset(side, 0, -1, 0);
                    return true;
                }
                return Step(p, dx, dz, out at);
            }
            at = direction >= 4 ? Offset(p, 0, direction == 4 ? 1 : -1, 0) : Offset(p, Dx[direction], 0, Dz[direction]);
            if (Passable(at, motion)) return true;
            if (direction >= 4 || motion is not (NpcMotion.FreshBank or NpcMotion.BrineBank)) return false;
            // Move one step up out of a pool or down into it. No diagonal
            // shortcuts under a ceiling and no climbing away from the shoreline.
            var water = motion == NpcMotion.BrineBank ? B.Brine : B.Freshwater;
            if (Liquid(p, water) && Open(Offset(p, 0, 1, 0)) && Shore(Offset(at, 0, 1, 0), water))
            {
                at = Offset(at, 0, 1, 0);
                return true;
            }
            if (Open(p) && Open(at) && Liquid(Offset(at, 0, -1, 0), water))
            {
                at = Offset(at, 0, -1, 0);
                return true;
            }
            return false;
        }

        // Reuse a small flood queue at spawn. Never flood the entire ocean.
        public int Volume(BlockPosition start, NpcMotion motion, int limit)
        {
            if (limit <= 0 || !Passable(start, motion)) return 0;
            limit = Math.Min(limit, connected.Length);
            flood.Clear();
            flood.Add(start);
            connected[0] = start;
            int size = 1;
            for (int head = 0; head < size && size < limit; head++)
            for (int i = 0; i < 6 && size < limit; i++)
                if (Neighbor(connected[head], i, motion, out var next) && flood.Add(next))
                    connected[size++] = next;
            return size;
        }
    }
}
