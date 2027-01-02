using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    // Seed-owned, produced alongside the voxel baseline. Never infer a natural cave
    // or a settlement from blocks a player has placed or removed.
    public sealed partial class WorldSites
    {
        public const string Village = "mossroot_village";
        public const string Market = "glassway_market";
        public const string Shelter = "wickkeeper_camp";
        // The surveyed yard has a repairable hearth and a stairwell. Random
        // ruined_kiln_yard landmarks may already have a working station.
        public const string Kiln = "kiln_survey_camp";
        internal const int InnBedX = 2, InnBedZ = 13; // Relative to the market square.
        public const string Inn = "copper_kettle_inn";
        // A wetland harbour town on medium and larger worlds. Smaller worlds
        // keep the pier beside Mossroot, so the landing follows whichever exists.
        public const string Reedwater = "reedwater_landing";
        public const string Landing = "landing_pier";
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

            public bool IsSettlement => Id == Village || Id == Market || Id == Shelter || Id == Reedwater;
            public bool IsTown => IsSettlement || Id == Kiln;
            public bool Contains(int x, int z, int margin = 0) =>
                Math.Abs(Feet.X - x) <= Radius + margin && Math.Abs(Feet.Z - z) <= Radius + margin;
        }

        // The towns of a world, in placement order. Sub-sites such as the inn,
        // dock and pier belong to the town whose square they are measured from.
        public static readonly string[] TownIds = { Shelter, Village, Market, Reedwater, Kiln };

        public static string TownName(string town) => town switch
        {
            Shelter => "Wickkeeper Camp",
            Village => "Mossroot Village",
            Market => "Glassway Market",
            Reedwater => "Reedwater Landing",
            Kiln => "Kiln Hollow",
            _ => town
        };

        public static string TownCharacter(string town) => town switch
        {
            Shelter => "starter camp",
            Village => "farming",
            Market => "market",
            Reedwater => "harbour",
            Kiln => "kiln and ruins",
            _ => ""
        };

        // Players read places by name, distance and compass direction (+Z is north).
        public static string DisplayName(string id)
        {
            string name = TownName(id);
            if (name != id) return name;
            var words = id.Split('_');
            for (int i = 0; i < words.Length; i++)
                if (words[i].Length > 0) words[i] = char.ToUpperInvariant(words[i][0]) + words[i].Substring(1);
            return string.Join(" ", words);
        }

        public static string Compass(BlockPosition from, BlockPosition to)
        {
            int dx = to.X - from.X, dz = to.Z - from.Z;
            if (dx == 0 && dz == 0) return "here";
            double angle = Math.Atan2(dx, dz) * 180 / Math.PI;
            string[] names = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
            return names[((int)Math.Round(angle / 45) + 8) % 8];
        }

        public static string Describe(string id, BlockPosition from, BlockPosition to)
        {
            int dx = to.X - from.X, dz = to.Z - from.Z;
            int distance = (int)Math.Round(Math.Sqrt((double)dx * dx + (double)dz * dz));
            return distance < 4 ? DisplayName(id) + ", right here" :
                $"{DisplayName(id)}, about {distance} blocks {Compass(from, to)}";
        }

        public bool HasTown(string town)
        {
            foreach (var site in landmarks)
                if (site.Id == town) return true;
            return false;
        }

        // The town a site id belongs to on this world.
        public string TownOf(string id) => id switch
        {
            Inn or Dock or LostPack => Market,
            Landing => HasTown(Reedwater) ? Reedwater : Village,
            SurveyCellar => Kiln,
            _ => id
        };

        public IEnumerable<Site> Towns
        {
            get
            {
                foreach (string id in TownIds)
                foreach (var site in landmarks)
                    if (site.Id == id) { yield return site; break; }
            }
        }

        // The closest town square, by horizontal distance, or null when the world has none.
        public string NearestTown(BlockPosition p)
        {
            string best = null;
            long closest = long.MaxValue;
            foreach (var site in Towns)
            {
                long dx = site.Feet.X - p.X, dz = site.Feet.Z - p.Z;
                long d = dx * dx + dz * dz;
                if (d >= closest) continue;
                closest = d;
                best = site.Id;
            }
            return best;
        }

        readonly List<Site> landmarks = new();
        readonly Dictionary<string, SettlementTemplatePlacement> templates = new(StringComparer.Ordinal);
        public IReadOnlyCollection<SettlementTemplatePlacement> Templates => templates.Values;
        public bool TryTemplate(string id, out SettlementTemplatePlacement placement) => templates.TryGetValue(id, out placement);
        internal void AddTemplate(SettlementTemplatePlacement placement) => templates.Add(placement.TemplateId, placement);

        internal bool TemplateReserves(int x, int z)
        {
            foreach (var placement in templates.Values)
                if (placement.ContainsColumn(x, z)) return true;
            return false;
        }

        internal void ReserveTemplateColumns(HashSet<(int x, int z)> reserved)
        {
            foreach (var placement in templates.Values)
                for (int z = placement.Anchor.Z; z < placement.Anchor.Z + placement.Design.Size.Z; z++)
                for (int x = placement.Anchor.X; x < placement.Anchor.X + placement.Design.Size.X; x++)
                    reserved.Add((x, z));
        }
        // The seed determines which entrances belong to public buildings.
        // Rebuilding this index never writes doors over a player's edits.
        readonly HashSet<BlockPosition> entrances = new();
        public IEnumerable<BlockPosition> Entrances => entrances;
        internal void AddEntrance(BlockPosition threshold) => entrances.Add(threshold);
        public bool IsPublicEntrance(BlockPosition threshold) => entrances.Contains(threshold);

        // Trails include public aisles inside timber buildings and only the centre
        // lane of a wide road. Record actual bridge deck cells on both lanes.
        readonly List<BlockPosition> crossingDecks = new();
        public IReadOnlyList<BlockPosition> CrossingDecks => crossingDecks;
        internal void RecordCrossing(BlockPosition deck) => crossingDecks.Add(deck);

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

        public bool OnTrail(int x, int z) => (uint)x < (uint)width && z >= 0 && trailCells.Contains(x + z * width);
        internal void ReserveTrail(int x, int z) => trailCells.Add(x + z * width);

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
        public bool PilotGuestBed(BlockPosition bed) => templates.ContainsKey(SettlementTemplatePilot.Inn) &&
            TryInnBed(out var guest) && guest == bed;

        // Check-in and respawn agree on the room and stand beside a framed bed.
        public bool TryInnSpawn(VoxelWorld world, out BlockPosition spawn)
        {
            spawn = default;
            var guest = SettlementBuilding.GuestBed;
            if (!guest.Locate(this, out var bed)) return false;
            var up = new BlockPosition(0, 1, 0);
            if (!templates.ContainsKey(SettlementTemplatePilot.Inn))
            {
                if (!UsableBed(world, bed)) return false;
                spawn = bed + up;
                return true;
            }

            if (!Furniture.TryUsableWoodenBed(world, bed, out var foot) ||
                !guest.TryApproach(this, out var beside) || !HasFloor(bed) || !HasFloor(foot) || !HasFloor(beside) ||
                !world.Contains(beside + up) || world.GetBlock(beside) != BlockRegistry.Air ||
                world.GetBlock(beside + up) != BlockRegistry.Air)
                return false;
            spawn = beside;
            return true;

            bool HasFloor(BlockPosition cell)
            {
                var floor = new BlockPosition(cell.X, cell.Y - 1, cell.Z);
                return world.Contains(floor) && Furniture.CanStandOn(BlockRegistry.Default.Get(world.GetBlock(floor)));
            }
        }

        // Portable bedrolls still use the space over the mat and the leg clearance.
        public static bool UsableBed(VoxelWorld world, BlockPosition bed)
        {
            var feet = new BlockPosition(bed.X, bed.Y + 1, bed.Z);
            var head = new BlockPosition(bed.X, bed.Y + 2, bed.Z);
            return world.Contains(bed) && world.Contains(head) &&
                world.GetBlock(bed) == BlockRegistry.Bedroll && world.GetBlock(feet) == BlockRegistry.Air &&
                world.GetBlock(head) == BlockRegistry.Air && Furniture.BedrollLegsClear(world, bed);
        }

        public bool TryFind(string id, out BlockPosition feet)
        {
            // Interior stops inherit the containing square's level without
            // claiming another footprint during road generation.
            string parent = id switch
            {
                Inn or Dock or LostPack or Landing => TownOf(id), _ => id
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
