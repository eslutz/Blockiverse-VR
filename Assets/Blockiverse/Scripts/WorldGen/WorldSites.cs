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
        internal const int InnBedX = 2, InnBedZ = 13; // Relative to the market square.
        public const string Inn = "copper_kettle_inn";
        public const string Landing = "mossroot_landing";
        public const string Dock = "glassway_dock";
        public const string LostPack = "trader_pack";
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
        // The seed determines which entrances belong to public buildings.
        // Rebuilding this index never writes doors over a player's edits.
        readonly HashSet<BlockPosition> entrances = new();
        internal void AddEntrance(BlockPosition threshold) => entrances.Add(threshold);
        public bool IsPublicEntrance(BlockPosition threshold) => entrances.Contains(threshold);

        readonly List<BlockPosition> pools = new();
        public IReadOnlyList<BlockPosition> Pools => pools;
        internal void RecordPool(BlockPosition surface) => pools.Add(surface);

        readonly List<BlockPosition> caveFloors = new();
        readonly List<BlockPosition[]> trails = new();
        readonly int[] heights;
        readonly int width;

        public IReadOnlyList<Site> Landmarks => landmarks;
        public IReadOnlyList<BlockPosition> CaveFloors => caveFloors;
        public IReadOnlyList<BlockPosition[]> Trails => trails;
        readonly HashSet<int> trailCells = new();

        internal bool OnTrail(int x, int z) => trailCells.Contains(x + z * width);

        internal void AddTrail(BlockPosition[] route)
        {
            trails.Add(route);
            foreach (var p in route) trailCells.Add(p.X + p.Z * width);
        }

        public WorldSites(int width, int[] surfaceHeights)
        {
            this.width = width;
            heights = surfaceHeights;
        }

        public int SurfaceY(int x, int z) => heights[x + z * width];

        public bool TryInnBed(out BlockPosition bed) => SettlementBuilding.GuestBed.Locate(this, out bed);

        // Use the same clearance test when renting the room and when respawning.
        public static bool UsableBed(VoxelWorld world, BlockPosition bed)
        {
            var feet = new BlockPosition(bed.X, bed.Y + 1, bed.Z);
            var head = new BlockPosition(bed.X, bed.Y + 2, bed.Z);
            return world.Bounds.Contains(bed) && world.Bounds.Contains(head) &&
                world.GetBlock(bed) == BlockRegistry.Bedroll && world.GetBlock(feet) == BlockRegistry.Air &&
                world.GetBlock(head) == BlockRegistry.Air;
        }

        public bool TryFind(string id, out BlockPosition feet)
        {
            // Interior stops inherit the containing square's level without
            // claiming another footprint during road generation.
            string parent = id switch
            {
                Inn or Dock or LostPack => Market, Landing => Village, _ => id
            };
            foreach (var site in landmarks)
            {
                if (site.Id != parent) continue;
                var p = site.Feet;
                feet = id switch
                {
                    Inn => new BlockPosition(p.X, p.Y, p.Z + 7),
                    Dock => new BlockPosition(p.X + 10, p.Y, p.Z - 4),
                    Landing => new BlockPosition(p.X + 6, p.Y, p.Z + 4),
                    LostPack => new BlockPosition(p.X - 12, p.Y, p.Z + 3),
                    _ => p
                };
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
