using System;

namespace Blockiverse.Voxel
{
    /// <summary>Shared surface for rendering, interaction and buoyancy. Coordinates
    /// are absolute grid corners, so adjacent chunks evaluate the same seam.</summary>
    public static class FluidSurface
    {
        // Each corner belongs to at most four cells. Sources and waterfalls
        // keep a full edge. A one-unit tail forms a shallow, visible lip.
        public static float Corner(VoxelWorld world, int x, int y, int z, FluidFamily family)
        {
            float best = 0;
            for (int dz = -1; dz <= 0; dz++)
            for (int dx = -1; dx <= 0; dx++)
            {
                var cell = new BlockPosition(x + dx, y, z + dz);
                if (!world.Contains(cell)) continue;
                var id = world.GetBlock(cell);
                if (!FluidBlocks.TryGetFamily(id, out var other)) continue;
                if (!FluidBlocks.SharesSurface(other, family) || FluidBlocks.IsSource(id)) return 1;
                int max = FluidBlocks.FlowDistance(other);
                int level = world.FlowLevel(cell);
                // An unsimulated preview retains its full block. In a live
                // field zero means a detached stream. Leave a shallow film
                // while its edges drain instead of refilling a full cube.
                if (!world.HasFlowField || level >= max) return 1;
                if (level == 0) level = 1;
                var above = new BlockPosition(cell.X, y + 1, cell.Z);
                if (world.Contains(above) && FluidBlocks.IsFluid(world.GetBlock(above))) return 1;
                // Different water families have different flow budgets.
                // Compare heights, so the shared rim is identical from both sides.
                best = Math.Max((level + .5f) / (max + .5f), best);
            }
            return best == 0 ? 1f : best;
        }

        // A covered cell has no top quad. At the boundary shared with it,
        // a displaced open surface would expose a slit under the solid.
        // This test also applies to the foot of a wall riding that surface.
        public static bool CoveredCorner(VoxelWorld world, BlockRegistry registry,
            int x, int y, int z, FluidFamily family)
        {
            if (y + 1 >= world.Bounds.Height) return false;
            for (int dz = -1; dz <= 0; dz++)
            for (int dx = -1; dx <= 0; dx++)
            {
                var above = new BlockPosition(x + dx, y + 1, z + dz);
                if (!world.Contains(above)) continue;
                var cap = world.GetBlock(above);
                if (cap == BlockRegistry.Air || !registry.Get(cap).OccludesFaces) continue;
                var cell = new BlockPosition(above.X, y, above.Z);
                if (FluidBlocks.TryGetFamily(world.GetBlock(cell), out var other) &&
                    FluidBlocks.SharesSurface(other, family)) return true;
            }
            return false;
        }

        public static float WorldY(VoxelWorld world, BlockPosition top, float x, float z)
        {
            float rim = top.Y + 1f;
            if (world == null || !world.Contains(top)) return rim;
            BlockId id = world.GetBlock(top);
            if (!FluidBlocks.IsFlow(id) || !world.HasFlowField ||
                !FluidBlocks.TryGetFamily(id, out FluidFamily family)) return rim;

            float u = Math.Clamp(x - top.X, 0f, 1f);
            float v = Math.Clamp(z - top.Z, 0f, 1f);
            // Match the two triangles in the +Y quad exactly, including
            // the diagonal between (0,1) and (1,0). Bilinear would not.
            float h10 = Corner(world, top.X + 1, top.Y, top.Z, family);
            float h01 = Corner(world, top.X, top.Y, top.Z + 1, family);
            if (u + v <= 1f)
                return top.Y + (1f - u - v) * Corner(world, top.X, top.Y, top.Z, family)
                    + u * h10 + v * h01;
            return top.Y + (u + v - 1f) * Corner(world, top.X + 1, top.Y, top.Z + 1, family)
                + (1f - u) * h01 + (1f - v) * h10;
        }

        public static bool TrySample(VoxelWorld world, BlockPosition cell, float x, float y, float z,
            out FluidFamily family)
        {
            family = default;
            if (world == null || !world.Contains(cell) ||
                !FluidBlocks.TryGetFamily(world.GetBlock(cell), out var candidate) ||
                !(y >= cell.Y && y < WorldY(world, cell, x, z))) return false;
            family = candidate;
            return true;
        }
    }
}
