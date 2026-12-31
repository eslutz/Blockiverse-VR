using System;
using System.Collections.Generic;

namespace Blockiverse.Voxel
{
    /// <summary>World-space upright body shared by previews, edit history and host validation.</summary>
    public readonly struct PlayerCapsule
    {
        public const float Radius = .3f;
        public const float StandingHeight = 1.8f;
        public const float CrouchHeight = .9f;
        public const float MaximumHeight = 2.4f;

        readonly float x, z, lower, upper;

        public PlayerCapsule(float x, float feet, float z, float height)
        {
            this.x = x;
            this.z = z;
            lower = feet + Radius;
            upper = Math.Max(lower, feet + height - Radius);
        }

        // Measure proximity to the upright body instead of a sphere around
        // the eyes. This keeps a stack on the floor near both standing and
        // crouched players without extending deliberate Grip reach.
        public float DistanceSquaredToAxis(float px, float py, float pz)
        {
            float dx = px - x, dy = py - Math.Clamp(py, lower, upper), dz = pz - z;
            return dx * dx + dy * dy + dz * dz;
        }

        public bool Intersects(in PlayerCapsule other)
        {
            float dx = other.x - x, dz = other.z - z;
            float gap = Math.Max(0f, Math.Max(other.lower - upper, lower - other.upper));
            return dx * dx + dz * dz + gap * gap < 4 * Radius * Radius - .000001f;
        }

        public bool Intersects(BlockPosition cell)
        {
            // Squared distance from the capsule axis segment to the unit box.
            // Touching a supporting face or grazing an edge is legal.
            float dx = Math.Max(0f, Math.Max(cell.X - x, x - (cell.X + 1)));
            float dz = Math.Max(0f, Math.Max(cell.Z - z, z - (cell.Z + 1)));
            float dy = Math.Max(0f, Math.Max(cell.Y - upper, lower - (cell.Y + 1)));
            return dx * dx + dy * dy + dz * dz < Radius * Radius - .000001f;
        }

        // Check the solid treads, leaving the space above the lower runs clear.
        public bool Intersects(BlockPosition cell, BlockId block, int state)
        {
            if (!Intersects(cell)) return false;
            if (!BlockState.IsStair(block)) return true;
            foreach (var part in FurnitureGeometry.Parts(block, BlockState.StairDirection(state)))
            {
                float x0 = cell.X + part.X / 16f, z0 = cell.Z + part.Z / 16f;
                float dx = Math.Max(0f, Math.Max(x0 - x, x - (x0 + part.Width / 16f)));
                float dz = Math.Max(0f, Math.Max(z0 - z, z - (z0 + part.Depth / 16f)));
                float dy = Math.Max(0f, Math.Max(cell.Y - upper, lower - (cell.Y + part.Height / 16f)));
                if (dx * dx + dy * dy + dz * dz < Radius * Radius - .000001f) return true;
            }
            return false;
        }

        // True for every cell that ReserveForWalking adds.
        public bool BlocksWalking(BlockPosition cell) =>
            Intersects(cell) || Intersects(new BlockPosition(cell.X, cell.Y + 1, cell.Z));

        // Navigation reserves the same occupied volume as placement. A walker
        // also needs the voxel above its feet, including when stepping uphill.
        public void ReserveForWalking(HashSet<BlockPosition> cells)
        {
            int min = (int)Math.Floor(lower - Radius), max = (int)Math.Floor(upper + Radius);
            for (int i = (int)Math.Floor(x - Radius); i <= (int)Math.Floor(x + Radius); i++)
            for (int j = (int)Math.Floor(z - Radius); j <= (int)Math.Floor(z + Radius); j++)
            for (int y = min; y <= max; y++)
            {
                var cell = new BlockPosition(i, y, j);
                if (!Intersects(cell)) continue;
                cells.Add(cell);
                cells.Add(new BlockPosition(i, y - 1, j));
            }
        }
    }
}
