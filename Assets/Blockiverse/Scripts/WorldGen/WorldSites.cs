using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    // Seed-owned, produced alongside the voxel baseline. Never infer a natural cave
    // or a settlement from blocks a player has placed or removed.
    public sealed class WorldSites
    {
        public const string Village = "mossroot_village";
        public const string Market = "glassway_market";
        public const string Shelter = "wickkeeper_camp";
        // The surveyed yard has a repairable hearth and a stairwell. Random
        // ruined_kiln_yard landmarks may already have a working station.
        public const string Kiln = "kiln_survey_camp";
        public const string SurveyCellar = "kiln_cellar";

        public readonly struct Site
        {
            public readonly string Id;
            public readonly BlockPosition Feet;
            public readonly int Radius;
            public readonly bool Underground;

            public Site(string id, BlockPosition feet, int radius, bool underground = false)
            {
                Id = id;
                Feet = feet;
                Radius = radius;
                Underground = underground;
            }

            public bool IsSettlement => Id == Village || Id == Market || Id == Shelter;
            public bool Contains(int x, int z, int margin = 0) =>
                Math.Abs(Feet.X - x) <= Radius + margin && Math.Abs(Feet.Z - z) <= Radius + margin;
        }

        readonly List<Site> landmarks = new();
        readonly List<BlockPosition> caveFloors = new();
        readonly List<BlockPosition[]> trails = new();
        readonly int[] heights;
        readonly int width;

        public IReadOnlyList<Site> Landmarks => landmarks;
        public IReadOnlyList<BlockPosition> CaveFloors => caveFloors;
        public IReadOnlyList<BlockPosition[]> Trails => trails;
        internal void AddTrail(BlockPosition[] route) => trails.Add(route);

        public WorldSites(int width, int[] surfaceHeights)
        {
            this.width = width;
            heights = surfaceHeights;
        }

        public int SurfaceY(int x, int z) => heights[x + z * width];

        public bool TryFind(string id, out BlockPosition feet)
        {
            foreach (var site in landmarks)
            {
                if (site.Id != id) continue;
                feet = site.Feet;
                return true;
            }
            feet = default;
            return false;
        }

        public bool InSettlement(BlockPosition p, int margin = 0)
        {
            foreach (var site in landmarks)
                if (site.IsSettlement && Math.Abs(site.Feet.Y - p.Y) <= 7 && site.Contains(p.X, p.Z, margin))
                    return true;
            return false;
        }

        internal void Add(string id, BlockPosition feet, int radius, bool underground = false)
        {
            landmarks.Add(new Site(id, feet, radius, underground));
        }

        internal void RecordCave(VoxelWorld world, int x, int y, int z)
        {
            for (; y > WorldConstants.BedrockTopY + 1; y--)
            {
                var cell = new BlockPosition(x, y, z);
                if (world.GetBlock(cell) != BlockRegistry.Air) break;
                if (world.GetBlock(new BlockPosition(x, y - 1, z)) == BlockRegistry.Air) continue;
                if (!FluidBlocks.IsFluid(world.GetBlock(new BlockPosition(x, y - 1, z))) &&
                    world.GetBlock(new BlockPosition(x, y + 1, z)) == BlockRegistry.Air)
                    caveFloors.Add(cell);
                break;
            }
        }
    }
}
