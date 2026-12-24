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
