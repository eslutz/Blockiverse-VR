using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    // The same relative coordinates drive the stocking pass and the generation
    // checks. New road lighting must leave a dark interval for shade crops.
    public static class ShadedBeds
    {
        public readonly struct Bed
        {
            public readonly int X, Z, MaxLight;
            public Bed(int x, int z, int maxLight) => (X, Z, MaxLight) = (x, z, maxLight);
        }

        public static readonly Bed PierCandleThread = new(0, 4, ShadeLimits.CandleThread);
        public static readonly Bed PierInkroot = new(3, 3, ShadeLimits.Inkroot);
        public static readonly Bed PierCaveNeedle = new(4, 4, ShadeLimits.CaveNeedle);
        public static readonly Bed PierBluewaterMoss = new(4, 3, ShadeLimits.BluewaterMoss);
        public static readonly Bed PierPearlwort = new(5, 2, ShadeLimits.Pearlwort);
        public static readonly Bed WharfScarletBrinebrush = new(1, 1, ShadeLimits.ScarletBrinebrush);
        public static readonly Bed WharfMirrorFan = new(2, 1, ShadeLimits.MirrorFan);
        public static readonly Bed WharfCrownBladderweed = new(3, 3, ShadeLimits.CrownBladderweed);
        public static readonly Bed PoolCandleThread = new(2, 3, ShadeLimits.CandleThread);
        public static readonly Bed PoolInkroot = new(-1, -2, ShadeLimits.Inkroot);
        public static readonly Bed PoolCaveNeedle = new(0, -2, ShadeLimits.CaveNeedle);
        public static readonly Bed PoolBluewaterMoss = new(-2, -2, ShadeLimits.BluewaterMoss);
        public static readonly Bed PoolPearlwort = new(-3, -2, ShadeLimits.Pearlwort);
        public static readonly Bed PoolScarletBrinebrush = new(-2, 2, ShadeLimits.ScarletBrinebrush);
        public static readonly Bed PoolMirrorFan = new(-2, -2, ShadeLimits.MirrorFan);
        public static readonly Bed PoolCrownBladderweed = new(1, 0, ShadeLimits.CrownBladderweed);

        static readonly Bed[] Pier = { PierCandleThread, PierInkroot, PierCaveNeedle, PierBluewaterMoss, PierPearlwort };
        static readonly Bed[] Wharf = { WharfScarletBrinebrush, WharfMirrorFan, WharfCrownBladderweed };
        static readonly Bed[] Fresh = { PoolCandleThread, PoolInkroot, PoolCaveNeedle, PoolBluewaterMoss, PoolPearlwort };
        static readonly Bed[] Salt = { PoolScarletBrinebrush, PoolMirrorFan, PoolCrownBladderweed };

        internal static List<(BlockPosition cell, int max)> Collect(WorldSites sites, VoxelWorld world,
            HashSet<(int, int)> reserved)
        {
            var limits = new List<(BlockPosition, int)>();
            if (sites.TryFind(WorldSites.Landing, out var pier))
                Basin(pier + new BlockPosition(-2, 0, 1), Pier, 6, 5);
            if (sites.TryFind(WorldSites.Dock, out var dock))
                Basin(dock + new BlockPosition(1, 0, -2), Wharf, 4, 4);
            foreach (var pool in sites.Pools)
            {
                bool salt = world.GetBlock(pool + new BlockPosition(0, -1, 0)) == BlockRegistry.Brine;
                Basin(pool, salt ? Salt : Fresh, 0, 0);
                if (!salt) limits.Add((pool + new BlockPosition(0, 0, -5), ShadeLimits.DeeplampCap));
            }
            return limits;

            void Basin(BlockPosition top, Bed[] beds, int width, int depth)
            {
                // Keep timber moorings out of the entire teaching pool.
                for (int x = 0; x < width; x++)
                for (int z = 0; z < depth; z++) reserved.Add((top.X + x, top.Z + z));
                foreach (var bed in beds)
                {
                    var cell = top + new BlockPosition(bed.X, 0, bed.Z);
                    var next = cell + new BlockPosition(0, -1, 0);
                    while (world.Contains(next) && FluidBlocks.IsFluid(world.GetBlock(next)))
                    {
                        cell = next;
                        next += new BlockPosition(0, -1, 0);
                    }
                    if (cell.Y < top.Y) limits.Add((cell, bed.MaxLight));
                }
            }
        }
    }
}
