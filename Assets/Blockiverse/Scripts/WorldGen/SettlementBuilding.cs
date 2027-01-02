using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.WorldGen
{
    // Rows run west to east, then toward +Z. The lot origin is the first
    // square in the first row, relative to the settlement's level square.
    // A plan owns its clear aisles as well as its fixtures. It runs only on
    // new worlds. Regeneration needs just the shell and public thresholds.
    sealed partial class SettlementBuilding
    {
        internal enum Structure { House, Lodge, Inn, Workshop, Maisonette }
        const string Village = WorldSites.Village, Market = WorldSites.Market, Reedwater = WorldSites.Reedwater;
        public readonly string Site;
        public readonly Structure Kind;
        public readonly int X, Z;
        public readonly BlockId Wall, OriginalStation;
        readonly string[][] layouts;
        string[] Primary => layouts[0];
        int Width { get; }
        int Depth => Primary.Length;
        public bool IsHouse => Kind == Structure.House || Workshop;
        bool Upstairs => Kind == Structure.Maisonette || Kind == Structure.Inn;
        bool Workshop => Kind == Structure.Workshop || Kind == Structure.Maisonette;
        public int HouseX => X + (Workshop ? 3 : 2);
        public int HouseZ => Z + (Workshop ? Primary[0][3] == '+' ? 2 : 4 : 2);
        public int HouseDoorOffset => HouseZ > 0 ? -2 : 2;

        // A through aisle connects the three front lamp markers to the village
        // trail on the opposite wall. Side approaches stay outside the lodge.
        public static readonly SettlementBuilding Lodge = new(WorldSites.Shelter, -4, -2, Structure.Lodge,
            B.WorkPlank, B.Air,
            new[] { "###++####", "#.F..bTs#", "#.......#", "#.......#", "#P.....P#", "#f...RWf#", "###++####" },
            new[] { "###++####", "#.F...Ts#", "#.......#", "#P......#", "#f.....P#", "#Tb..RWf#", "###++####" },
            new[] { "###++####", "#.F...sT#", "#.......#", "#P.....P#", "#f.....f#", "#Ts..RWS#", "###++####" });

        // Two through walks at +/-4 flank a common room with a central
        // double door. Keep Owen's guest bed and kitchen against their old walls.
        public static readonly SettlementBuilding Inn = new(Market, -5, 8, Structure.Inn,
            B.FiredBrickBlock, B.Air,
            new[] { "#+###++##+#", "#.sTb.....#", "#......T..#", "#..J...s..#", "#.Sw......#", "#..F...G..#", "#+#######+#" },
            new[] { "#+###++##+#", "#.........#", "#.bTs..b..#", "#..J...T..#", "#.Sw......#", "#..F...G..#", "#+#######+#" },
            new[] { "#+###++##+#", "#.bTs.....#", "#......T..#", "#..J...s..#", "#.Sw......#", "#..F...G..#", "#+#######+#" });

        // A single-room home uses a compact plan or one extra cell under
        // the eastern overhang. These lots have no public job counter.
        static SettlementBuilding Cottage(int x) => new(Market, x - 2, -12, Structure.House,
            B.WhiteLimestone, B.PrepBoard,
            new[] { "#####", "#SsT#", "#w.P#", "#..f#", "##+##" },
            new[] { "######", "#S.bT#", "#w..P#", "#...f#", "##+###" },
            new[] { "######", "#S..P#", "#w..f#", "#..sT#", "##+###" });

        // Production lots extend away from the street. The workbench is
        // offset from a two-wide customer aisle. Beds and dining occupy
        // the back two rows, clear of customers and the worker's station.
        static SettlementBuilding Shop(string site, int x, int z, BlockId wall, char station,
            char storage, char entry = '.', bool originalStation = true, bool upstairs = false)
        {
            BlockId original = originalStation ? Fixture(station) : B.Air;
            // The oven occupies the front of the west aisle. Keep its back
            // open by putting the baker's jar against the opposite wall.
            string supplies = entry == 'F' ? $"#....{storage}#" : $"#.{storage}...#";
            string[] Layout(string back, string next) => z < 0
                ? new[] { "#######", back, next, supplies, $"#.{station}...#", $"#.{entry}...#", "###++##" }
                : new[] { "###++##", $"#.{entry}...#", $"#.{station}...#", supplies, next, back, "#######" };
            if (upstairs)
            {
                // Leave the east flight open to the private rooms.
                return new SettlementBuilding(site, x - 3, z - 2, Structure.Maisonette, wall, original,
                    Layout("#Ts...#", "#.....#"),
                    Layout("#.bT..#", "#.....#"),
                    Layout("#T....#", "#s....#"));
            }
            char end = z < 0 ? 'P' : 'f', start = z < 0 ? 'f' : 'P';
            return new SettlementBuilding(site, x - 3, z - (z < 0 ? 4 : 2), Structure.Workshop, wall, original,
                Layout($"#Ts..{end}#", $"#....{start}#"),
                Layout($"#{end}..bT#", $"#{start}....#"),
                Layout($"#{end}...T#", $"#{start}...s#"));
        }

        public static readonly SettlementBuilding Bakery = Shop(Village, -6, -6, B.WorkPlank, 'w', 'J', 'F');
        public static readonly SettlementBuilding Nursery = Shop(Village, 6, -6, B.WorkPlank, 'w', 'c');
        public static readonly SettlementBuilding Garden = Shop(Village, -6, 6, B.WhiteLimestone, 'w', 'c', originalStation: false, upstairs: true);
        public static readonly SettlementBuilding Repair = Shop(Market, -10, 10, B.FiredBrickBlock, 'M', 'R');
        public static readonly SettlementBuilding Joinery = Shop(Market, 10, 10, B.FiredBrickBlock, 'W', 'R', upstairs: true);
        public static readonly SettlementBuilding Glass = Shop(Market, 10, -10, B.WhiteLimestone, 'K', 'S');

        // Reedwater Landing mirrors Mossroot's lots, so its pier and the
        // Pondkeeper's bed keep the same offsets from whichever square holds them.
        public static readonly SettlementBuilding NetLoft = Shop(Reedwater, -6, -6, B.WorkPlank, 'w', 'c', originalStation: false);
        public static readonly SettlementBuilding PondHouse = Shop(Reedwater, 6, -6, B.WorkPlank, 'w', 'c', originalStation: false);
        public static readonly SettlementBuilding ReedCottage = Shop(Reedwater, -6, 6, B.WhiteLimestone, 'w', 'c', originalStation: false);

        public static readonly SettlementBuilding[] All =
        {
            Lodge, Bakery, Nursery, Garden, Inn,
            // Deal the center and then the opposite row from east to west.
            // Houses across the square also get different designs.
            Repair, Joinery, Cottage(0),
            Glass, Cottage(-10),
            NetLoft, PondHouse, ReedCottage
        };

        public static readonly SettlementFurnishings.Post GuestBed =
            Inn.Post('G').WithMarker(SettlementTemplatePilot.Inn, "bed.guest.owen", B.WoodenBed);

        SettlementBuilding(string site, int x, int z, Structure kind, BlockId wall, BlockId original, params string[][] plans)
        {
            Site = site;
            X = x;
            Z = z;
            Kind = kind;
            Wall = wall;
            OriginalStation = original;
            layouts = plans;
            foreach (var plan in layouts)
            {
                if (plan.Length != Depth) throw Invalid("inconsistent lot depth");
                Width = Math.Max(Width, plan[0].Length);
                ValidatePlan(plan);
                for (int row = 0; row < Depth; row++)
                for (int column = 0; column < plan[row].Length; column++)
                    if ((plan[row][column] == '+') != (column < Primary[row].Length && Primary[row][column] == '+'))
                        throw Invalid("public entrance moved between layouts");
            }
        }

        static BlockId Fixture(char key) => key switch
        {
            '.' => B.Air, '+' => B.Doorleaf,
            'T' => B.Table, 'b' => B.Bench, 's' => B.Stool,
            'P' => B.WoodenBed, 'f' => B.WoodenBedFoot, 'G' => B.Bedroll,
            'W' => B.BuildTable, 'w' => B.PrepBoard, 'M' => B.MendBench,
            'K' => B.ClayKiln, 'F' => B.Fireplace,
            'J' => B.PantryJar, 'c' => B.ReedBasket, 'R' => B.ToolRack, 'S' => B.Shelf,
            _ => throw new ArgumentException($"Unknown building symbol '{key}'")
        };

        public SettlementFurnishings.Post Post(char key)
        {
            for (int z = 0; z < Depth; z++)
            {
                int x = Primary[z].IndexOf(key);
                if (x < 0) continue;
                foreach (var layout in layouts)
                    if (layout[z][x] != key) throw Invalid($"job fixture {key} moved between layouts");
                return new SettlementFurnishings.Post(Site, X + x, Z + z, Fixture(key));
            }
            throw Invalid($"missing job fixture {key}");
        }

        public void Register(WorldSites sites, BlockPosition origin, int radius, VoxelWorld world)
        {
            // The site search guarantees a level, clear square. No seed
            // can clip an interior once its lot fits inside that square.
            if (X < -radius || Z < -radius || X + Width - 1 > radius || Z + Depth - 1 > radius)
                throw Invalid("lot extends beyond graded ground");
            foreach (var other in All)
            {
                if (other == this || other.Site != Site) continue;
                if (X < other.X + other.Width && X + Width > other.X &&
                    Z < other.Z + other.Depth && Z + Depth > other.Z)
                    throw Invalid($"overlaps lot ({other.X}, {other.Z})");
            }
            for (int z = 0; z < Depth; z++)
            for (int x = 0; x < Primary[z].Length; x++)
            {
                if (Primary[z][x] != '+') continue;
                var p = origin + new BlockPosition(X + x, 0, Z + z);
                sites.AddEntrance(p);
                // Both long walls face outwards. A pair opens against its outer jambs.
                bool right = x > 0 && Primary[z][x - 1] == '+';
                world.RegisterDoorFrame(p, right, z == Depth - 1);
            }
            // Pre-grade worlds replay their own tracked furnishings, including
            // the former east/west public doors. Never refurnish a loaded slot.
            if (Kind == Structure.Lodge && world.TerrainRevision != TerrainRevision.GradedSettlements)
            {
                sites.AddEntrance(origin + new BlockPosition(X, 0, 0));
                sites.AddEntrance(origin + new BlockPosition(X + Width - 1, 0, 0));
            }
        }

        public int Variant(VoxelWorld world, BlockPosition origin, int houseIndex)
        {
            // Pick a starting point and direction per settlement. Deal each
            // house design once before repeating it along the street.
            uint roll = DeterministicHash.Hash(world.Seed, origin.X, origin.Y, origin.Z, 7630 + (int)(IsHouse ? Structure.House : Kind));
            int step = (roll & 8) == 0 ? 1 : -1;
            return ((int)(roll % (uint)layouts.Length) + step * (houseIndex % layouts.Length)
                + layouts.Length) % layouts.Length;
        }

        public void Furnish(VoxelWorld world, BlockPosition origin, int variant)
        {
            var rows = layouts[variant];
            BuildShell(world, origin, variant, rows);
            BlockPosition? hearth = null;
            for (int z = 0; z < Depth; z++)
            for (int x = 0; x < rows[z].Length; x++)
            {
                char key = rows[z][x];
                if (key == '#') continue;
                var p = origin + new BlockPosition(X + x, 0, Z + z);
                // The plot has been leveled. Enforce the full two-block
                // clearance even if an earlier decoration pass used this cell.
                if (key == 'F') hearth = p;
                world.SetBlock(p, Fixture(key), true, key == 'F' ? FireplaceFuel.FullState : 0);
                world.SetBlock(p + new BlockPosition(0, 1, 0), key == '+' ? B.DoorleafUpper : B.Air);
            }
            if (Upstairs) BuildLevels(world, origin, variant);
            if (hearth.HasValue) BuildChimney(world, hearth.Value);
        }

        // Fresh worlds only. Verify after the last outdoor addition so a
        // later stamp cannot silently remove half a bed or fill a stairwell.
        public void CheckRoom(VoxelWorld world, BlockPosition origin, int variant)
        {
            var rows = layouts[variant];
            for (int z = 0; z < Depth; z++)
            for (int x = 0; x < rows[z].Length; x++)
            {
                char key = rows[z][x];
                if (key == '#' || key == '.') continue;
                var p = origin + new BlockPosition(X + x, 0, Z + z);
                Require(p, Fixture(key));
                if (key == '+') Require(p + new BlockPosition(0, 1, 0), B.DoorleafUpper);
                if (key == 'P' || key == 'f' || key == 'G') Require(p + new BlockPosition(0, 1, 0), B.Air);
                if (key == 'G')
                    for (int h = 0; h < 2; h++) Require(p + new BlockPosition(0, h, -1), B.Air);
            }
            if (!Upstairs) return;
            bool inn = Kind == Structure.Inn;
            var front = origin + new BlockPosition(X + Width / 2, 0, Z);
            CheckBed(-Width / 2 + 1);
            if (inn) CheckBed(1);
            for (int y = inn ? -4 : 0; y <= 0; y += 4)
            for (int i = 0; i <= 4; i++)
            {
                var feet = front + new BlockPosition(inn ? 3 : 2, y + i, 1 + i);
                if (i > 0) Require(feet + new BlockPosition(0, -1, 0), y == 0 ? B.WoodenStairs : B.CutstoneStairs);
                for (int h = 0; h < 3; h++) Require(feet + new BlockPosition(0, h, 0), B.Air);
            }

            void CheckBed(int x)
            {
                Require(front + new BlockPosition(x, 4, 1), B.WoodenBed);
                Require(front + new BlockPosition(x, 4, 2), B.WoodenBedFoot);
            }
            void Require(BlockPosition p, BlockId expected)
            {
                if (world.GetBlock(p) != expected) throw Invalid($"expected {expected} at {p} after furnishing");
            }
        }

        InvalidOperationException Invalid(string reason) =>
            new($"Invalid {Site} building at ({X}, {Z}) — {reason}");

        // A bad plan is an authoring error, independent of terrain. Check it
        // once when the catalog loads, before stamping any seed or save.
        void ValidatePlan(string[] rows)
        {
            int width = rows[0].Length;
            var open = new HashSet<(int x, int z)>();
            var queue = new Queue<(int x, int z)>();
            for (int z = 0; z < Depth; z++)
            {
                if (rows[z].Length != width) throw Invalid("inconsistent row width");
                for (int x = 0; x < width; x++)
                {
                    char key = rows[z][x];
                    bool edge = x == 0 || z == 0 || x == width - 1 || z == Depth - 1;
                    if (edge != (key == '#' || key == '+')) throw Invalid("broken perimeter");
                    // Bedrolls have a pillow at +Z. The sleeper's feet extend
                    // into the previous row even though the mat owns one cell.
                    if (key == 'G' && rows[z - 1][x] != '.') throw Invalid("blocked bedroll feet");
                    if (Kind == Structure.Inn && z >= 1 && z <= 3 && (x == 5 || x == 6) && key != '.')
                        throw Invalid("blocked double-door aisle");
                    if (Upstairs && x == width / 2 + (Kind == Structure.Inn ? 3 : 2) &&
                        z >= 1 && z <= 5 && key != '.') throw Invalid("furnished stairwell");
                    if (key == '+' && queue.Count == 0) queue.Enqueue((x, z));
                    if (key != '#') Fixture(key);
                }
            }
            while (queue.Count > 0)
            {
                var (x, z) = queue.Dequeue();
                if (x < 0 || z < 0 || x >= width || z >= Depth ||
                    (rows[z][x] != '.' && rows[z][x] != '+') || !open.Add((x, z))) continue;
                queue.Enqueue((x + 1, z));
                queue.Enqueue((x - 1, z));
                queue.Enqueue((x, z + 1));
                queue.Enqueue((x, z - 1));
            }
            bool bed = false, seat = false;
            for (int z = 0; z < Depth; z++)
            for (int x = 0; x < width; x++)
            {
                char key = rows[z][x];
                if (key == '#') continue;
                if (key == '+' || key == '.')
                {
                    if (!open.Contains((x, z))) throw Invalid("disconnected aisle or entrance");
                    continue;
                }
                if (key == 'f' && rows[z - 1][x] != 'P' || key == 'P' && rows[z + 1][x] != 'f')
                    throw Invalid("incomplete bed");
                if (key == 'P') bed = true;
                if (key == 'b' || key == 's')
                {
                    seat = true;
                    if (rows[z][x - 1] != 'T' && rows[z][x + 1] != 'T' &&
                        rows[z - 1][x] != 'T' && rows[z + 1][x] != 'T') throw Invalid("seat without table");
                }
                if ("PbsGMwWKF".IndexOf(key) >= 0 &&
                    !Aisle(x + 1, z) && !Aisle(x - 1, z) && !Aisle(x, z + 1) && !Aisle(x, z - 1))
                    throw Invalid($"no approach to {key} at ({x}, {z})");
            }
            if ((!bed && !Upstairs) || !seat) throw Invalid("missing bed or dining seat");
            bool Aisle(int x, int z) => open.Contains((x, z)) && rows[z][x] == '.';
        }
    }
}
