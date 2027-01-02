using System;
using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;
using Plan = Blockiverse.WorldGen.SettlementBuilding;

namespace Blockiverse.WorldGen
{
    // The same offsets drive the fresh-world supply pass and each trade's
    // daily destination. Never replace a player's missing or changed fixture.
    public static class SettlementFurnishings
    {
        public readonly struct Post
        {
            public readonly string Site;
            public readonly BlockId Block;
            readonly int x, z, y;
            readonly string templateId, markerId;
            readonly BlockId? templateBlock;

            public Post(string site, int x, int z, BlockId block, int y = 0,
                string templateId = null, string markerId = null, BlockId? templateBlock = null)
            {
                Site = site;
                this.x = x;
                this.z = z;
                this.y = y;
                Block = block;
                this.templateId = templateId;
                this.markerId = markerId;
                this.templateBlock = templateBlock;
            }

            internal BlockPosition At(BlockPosition origin) => origin + new BlockPosition(x, y, z);
            internal Post WithMarker(string template, string marker, BlockId? fixture = null) =>
                new(Site, x, z, Block, y, template, marker, fixture);

            public bool Locate(WorldSites sites, out BlockPosition position)
            {
                if (templateId != null && sites.TryTemplate(templateId, out var placement))
                {
                    if (!placement.TryMarker(markerId, out var marker)) { position = default; return false; }
                    position = marker.Position;
                    return true;
                }
                if (!sites.TryFind(Site, out var origin)) { position = default; return false; }
                position = At(origin);
                return true;
            }

            public bool TryApproach(WorldSites sites, out BlockPosition position)
            {
                if (templateId != null && sites.TryTemplate(templateId, out var placement) &&
                    placement.TryMarker(markerId, out var marker) && marker.Approach is { } approach)
                {
                    position = approach;
                    return true;
                }
                position = default;
                return false;
            }

            internal void ValidatePilotBinding(VoxelWorld world, WorldSites sites, BlockRegistry registry)
            {
                var fixture = templateBlock ?? Block;
                if (!TryApproach(sites, out _) || !Locate(sites, out var cell) || world.GetBlock(cell) != fixture)
                    throw new InvalidOperationException($"Structure pilot {templateId}: marker {markerId} " +
                        $"needs a {registry.Get(fixture).CanonicalId} with an approach.");
            }
        }

        const string Camp = WorldSites.Shelter, Village = WorldSites.Village;
        const string Market = WorldSites.Market, Yard = WorldSites.Kiln;

        // Some stations are part of the original settlement baseline. Keep
        // them in this list so a trade never depends on a second phantom one.
        public static readonly Post LodgeFire = Plan.Lodge.Post('F').WithMarker(SettlementTemplatePilot.Lodge, "hearth.lodge");
        public static readonly Post WickTable = Plan.Lodge.Post('W').WithMarker(SettlementTemplatePilot.Lodge, "work.nell");
        public static readonly Post CampLamp = new(Camp, 2, -3, B.LumenLamp, 2, SettlementTemplatePilot.Lodge, "light.path.01");
        public static readonly Post WickRack = Plan.Lodge.Post('R').WithMarker(SettlementTemplatePilot.Lodge, "storage.nell.tool_rack");
        public static readonly Post Workshop = Plan.Repair.Post('M');
        public static readonly Post Repairs = Plan.Repair.Post('R');
        public static readonly Post Furnace = Plan.Glass.Post('K');
        public static readonly Post CoolingShelf = Plan.Glass.Post('S');
        public static readonly Post Checkpoint = new(Market, 2, 5, B.LumenLamp, 2);
        public static readonly Post Kitchen = Plan.Inn.Post('w').WithMarker(SettlementTemplatePilot.Inn, "work.mara");
        public static readonly Post Hearth = Plan.Inn.Post('F').WithMarker(SettlementTemplatePilot.Inn, "work.owen");
        public static readonly Post Pantry = Plan.Inn.Post('J').WithMarker(SettlementTemplatePilot.Inn, "storage.pantry.01");
        public static readonly Post DockTable = new(Market, 9, -4, B.BuildTable);
        public static readonly Post Nets = new(Market, 9, -6, B.PrepBoard);
        public static readonly Post Joinery = Plan.Joinery.Post('W');
        public static readonly Post Freight = new(Market, -7, 1, B.StorageCrate);
        public static readonly Post LoadingTable = new(Market, 7, 1, B.Table);
        public static readonly Post Gardens = Plan.Garden.Post('w');
        public static readonly Post Nursery = Plan.Nursery.Post('w');
        public static readonly Post Oven = Plan.Bakery.Post('F').WithMarker(SettlementTemplatePilot.Bakery, "hearth.baker");
        public static readonly Post Mill = Plan.Bakery.Post('w').WithMarker(SettlementTemplatePilot.Bakery, "work.baker");
        // Measured from the pier, which sits beside Mossroot or in Reedwater Landing.
        public static readonly Post Landing = new(WorldSites.Landing, -2, -1, B.PrepBoard);
        public static readonly Post Fishery = new(WorldSites.Landing, 3, -1, B.BuildTable);
        public static readonly Post DrawingTable = new(Yard, -3, 4, B.BuildTable);
        public static readonly Post Quarry = new(Yard, -2, -2, B.BuildTable);
        public static readonly Post SortingTable = new(Yard, 2, -2, B.Table);
        public static readonly Post Archive = new(Yard, 3, 2, B.BuildTable);

        static readonly Post[] PilotBindings =
        {
            LodgeFire, WickTable, CampLamp, WickRack, Kitchen, Hearth, Pantry, Oven, Mill, Plan.GuestBed
        };

        internal static void ValidatePilotBindings(VoxelWorld world, WorldSites sites, BlockRegistry registry)
        {
            foreach (var post in PilotBindings) post.ValidatePilotBinding(world, sites, registry);
        }

        static readonly Post[] OutdoorFixtures =
        {
            CampLamp, Checkpoint, DockTable, Nets, Freight, LoadingTable, Landing, Fishery,
            DrawingTable, Quarry, SortingTable, Archive,
            new(Camp, -2, -3, B.Table), new(Camp, -3, -3, B.Stool),
            new(Village, 6, 3, B.Table), new(Village, 7, 3, B.Stool),
            new(Village, -4, 3, B.Table), new(Village, -3, 3, B.Bench),
            new(Market, -8, 1, B.MendBench), new(Market, 8, 1, B.Shelf),
            new(Market, 8, -4, B.Table),
            new(Market, 8, -6, B.ToolRack), new(Market, 8, -5, B.Stool),
            new(Market, 1, 5, B.Bench),
            new(Yard, -3, 6, B.Stool), new(Yard, 3, 3, B.Shelf), new(Yard, 3, 1, B.Stool),
            new(Yard, -4, -1, B.StorageCrate),
            new(WorldSites.Reedwater, -4, 3, B.Table), new(WorldSites.Reedwater, -3, 3, B.Bench)
        };

        internal static void Place(VoxelWorld world, WorldSites sites)
        {
            if (!sites.TryTemplate(SettlementTemplatePilot.Lodge, out _) && sites.TryFind(Camp, out var camp))
            {
                // Grade the outside landings without lowering a through road.
                for (int i = -1; i <= 1; i++)
                {
                    Landing(i, 5);
                    Landing(-5, i);
                    Landing(5, i);
                }
                void Landing(int x, int z)
                {
                    if (sites.OnTrail(camp.X + x, camp.Z + z)) return;
                    Put(camp, x, -1, z, B.WorkPlank);
                    for (int y = 0; y < 3; y++) Put(camp, x, y, z, B.Air);
                }
            }

            // Use a fresh deal for each settlement. The small open sleeping
            // porches go on last where they share a house's overhanging roof.
            int villageHouses = 0, marketHouses = 0, harbourHouses = 0;
            var variants = new int[Plan.All.Length];
            for (int i = 0; i < Plan.All.Length; i++)
            {
                var plan = Plan.All[i];
                if (!sites.TryFind(plan.Site, out var origin)) continue;
                int index = 0;
                if (plan.IsHouse)
                    index = plan.Site == Village ? villageHouses++ : plan.Site == WorldSites.Reedwater ? harbourHouses++ : marketHouses++;
                if (Converted(plan)) continue;
                variants[i] = plan.Variant(world, origin, index);
                plan.Furnish(world, origin, variants[i]);
            }

            foreach (var item in OutdoorFixtures)
                if (item.Locate(sites, out var pos) && !sites.TemplateReserves(pos.X, pos.Z) && Free(pos))
                    world.SetBlock(pos, item.Block);

            if (sites.TryFind(Village, out var village))
            {
                // Span the path with the roof, keeping its middle cell open.
                Bunks(village, -1, -10, 2);
                Bunks(village, -1, 8, 2);
            }
            if (sites.TryFind(Market, out var market))
            {
                uint canvas = DeterministicHash.Hash(world.Seed, market.X, market.Y, market.Z, 7635);
                Canopy(market, -7, canvas);
                Canopy(market, 7, canvas ^ 5u);
                Bunks(market, -14, 6, 2);
                Bunks(market, 7, 3, 2);
                // Visiting surveyors and the ferry crew also spend the
                // night here. Keep the through roads at +/-4 clear.
                Bunks(market, -1, -15, 2);
                Bunks(market, -14, -15, 2);
            }
            if (sites.TryFind(Yard, out var yard))
            {
                Bunks(yard, -6, -6, 2);
                Bunks(yard, -6, 1, 1);
                Bunks(yard, -6, 5, 2);
            }

            for (int i = 0; i < Plan.All.Length; i++)
            {
                var plan = Plan.All[i];
                if (!Converted(plan) && sites.TryFind(plan.Site, out var origin))
                    plan.CheckRoom(world, origin, variants[i]);
            }

            bool Converted(Plan plan) => SettlementTemplatePilot.DesignFor(plan) is { } id && sites.TryTemplate(id, out _);

            void Put(BlockPosition origin, int x, int y, int z, BlockId block)
            {
                var p = origin + new BlockPosition(x, y, z);
                if (!sites.TemplateReserves(p.X, p.Z)) world.SetBlock(p, block);
            }

            bool Free(BlockPosition p)
            {
                var above = p + new BlockPosition(0, 1, 0);
                return !sites.TemplateReserves(p.X, p.Z) && p.Y > 0 && world.Contains(above) && world.GetBlock(p) == B.Air &&
                    world.GetBlock(above) == B.Air &&
                    B.Default.Get(world.GetBlock(p + new BlockPosition(0, -1, 0))).HasGroundCollider;
            }

            void Bed(BlockPosition site, int x, int z)
            {
                var pillow = site + new BlockPosition(x, 0, z);
                var foot = pillow + new BlockPosition(0, 0, 1);
                if (!Free(pillow) || !Free(foot)) return;
                world.SetBlock(pillow, B.WoodenBed);
                world.SetBlock(foot, B.WoodenBedFoot);
            }

            // Build the market roofs strip by strip. The paired stalls have
            // contrasting ridges, without moving their lamps or work areas.
            void Canopy(BlockPosition site, int center, uint style)
            {
                var edge = (style & 1) == 0 ? B.WhiteLimestone : B.FiredBrickBlock;
                var stripe = (style & 2) == 0 ? B.WorkPlank : B.DarkSlate;
                for (int x = -2; x <= 2; x++)
                for (int z = -1; z <= 1; z++)
                {
                    bool ridge = (style & 4) == 0 ? z == 0 : x == 0;
                    Put(site, center + x, 3, z, x % 2 == 0 ? edge : stripe);
                    if (ridge) Put(site, center + x, 4, z, B.SmoothBranchwood);
                }
            }

            void Bunks(BlockPosition site, int x, int z, int count)
            {
                // Covered sleeping porches at the edge of the square.
                uint detail = DeterministicHash.Hash(world.Seed, site.X + x, site.Y, site.Z + z, 7636);
                var timber = (detail & 1) == 0 ? B.BranchwoodLog : B.SmoothBranchwood;
                var rim = (detail & 2) == 0 ? B.DarkSlate : B.WorkPlank;
                // Leave the foot and centre aisle accessible. Shelter the pillows
                // and replace bare grass/gravel beneath the bunks with a plank floor.
                for (int bed = 0; bed < count; bed++)
                {
                    int bx = x + 2 * bed;
                    Bed(site, bx, z);
                    var head = site + new BlockPosition(bx, 0, z);
                    if (!world.Contains(head) || world.GetBlock(head) != B.WoodenBed || sites.TemplateReserves(head.X, head.Z)) continue;
                    for (int dz = 0; dz <= 1; dz++)
                        world.SetBlock(head + new BlockPosition(0, -1, dz), B.WorkPlank);
                    if (sites.OnTrail(head.X, head.Z - 1)) continue;
                    for (int dy = 0; dy <= 3; dy++)
                    {
                        var back = head + new BlockPosition(0, dy, -1);
                        if (!sites.TemplateReserves(back.X, back.Z) && world.Contains(back) && world.GetBlock(back) == B.Air)
                            world.SetBlock(back, dy == 1 ? B.ClearpaneGlass : timber);
                    }
                }
                for (int i = -1; i < 2 * count; i++)
                for (int j = 0; j <= 1; j++)
                {
                    bool post = j == 0 && (i == -1 || i == 2 * count - 1);
                    for (int h = post ? 0 : 3; h <= 3; h++)
                    {
                        var p = site + new BlockPosition(x + i, h, z + j);
                        if (!sites.TemplateReserves(p.X, p.Z) && world.Contains(p) && world.GetBlock(p) == B.Air)
                            world.SetBlock(p, h < 3 ? timber : j == 1 ? rim : B.WorkPlank);
                    }
                }
            }
        }
    }
}
