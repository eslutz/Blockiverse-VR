using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Survival
{
    public sealed class ItemRegistry
    {
        readonly Dictionary<ItemId, ItemDefinition> definitionsById = new();
        readonly Dictionary<BlockId, ItemDefinition> definitionsByBlock = new();
        readonly Dictionary<string, ItemDefinition> definitionsByCanonicalId = new(StringComparer.OrdinalIgnoreCase);

        public const int BlockStackSize = 99;
        public const int OreStackSize = 50;
        public const int CrystalStackSize = 30;
        public const int FoodStackSize = 20;
        public const int ToolStackSize = 1;
        public const int StationStackSize = 10;
        public const int StorageContainerStackSize = 10;
        public const int ConsumableStackSize = 20;
        public const int FieldBandageStackSize = 20;
        public const int FluidContainerStackSize = 1; // Buckets and fluid containers stack to 1 (§14 stack table).

        // Canonical tool classes with their durability multipliers (§7.2).
        static readonly (HarvestToolKind kind, string idSuffix, string nameSuffix, float durabilityMultiplier)[] ToolClasses =
        {
            (HarvestToolKind.Pickaxe, "pickaxe", "Pickaxe", 1.00f),
            (HarvestToolKind.Spade,  "spade",  "Spade",  0.80f),
            (HarvestToolKind.Axe, "axe", "Axe", 0.90f),
            (HarvestToolKind.Sickle, "sickle", "Sickle", 0.70f),
            (HarvestToolKind.Mallet, "mallet", "Mallet", 1.20f),
            (HarvestToolKind.Knife, "knife", "Knife", 0.60f),
            (HarvestToolKind.Tiller, "tiller", "Tiller", 0.80f),
        };

        public IReadOnlyCollection<ItemDefinition> All => definitionsById.Values;
        public static ItemRegistry Default { get; } = CreateDefault();

        public static ItemRegistry CreateDefault()
        {
            var registry = new ItemRegistry();
            registry.Register(new ItemDefinition(ItemId.None, "None", ItemKind.None, maxStackSize: 0));

            // ── Block items (terrain) ─────────────────────────────────────────
            registry.Register(new ItemDefinition(ItemId.MeadowTurf, "Meadow Turf", ItemKind.Resource, BlockStackSize, BlockRegistry.MeadowTurf));
            registry.Register(new ItemDefinition(ItemId.DryTurf, "Dry Turf", ItemKind.Resource, BlockStackSize, BlockRegistry.DryTurf));
            registry.Register(new ItemDefinition(ItemId.SnowcapTurf, "Snowcap Turf", ItemKind.Resource, BlockStackSize, BlockRegistry.SnowcapTurf));
            registry.Register(new ItemDefinition(ItemId.LooseLoam, "Loose Loam", ItemKind.Resource, BlockStackSize, BlockRegistry.LooseLoam));
            registry.Register(new ItemDefinition(ItemId.Rootsoil, "Rootsoil", ItemKind.Resource, BlockStackSize, BlockRegistry.Rootsoil));
            registry.Register(new ItemDefinition(ItemId.Claybed, "Claybed", ItemKind.Resource, BlockStackSize, BlockRegistry.Claybed));
            registry.Register(new ItemDefinition(ItemId.RiverSilt, "River Silt", ItemKind.Resource, BlockStackSize, BlockRegistry.RiverSilt));
            registry.Register(new ItemDefinition(ItemId.PaleSand, "Pale Sand", ItemKind.Resource, BlockStackSize, BlockRegistry.PaleSand));
            registry.Register(new ItemDefinition(ItemId.ShingleGravel, "Shingle Gravel", ItemKind.Resource, BlockStackSize, BlockRegistry.ShingleGravel));
            registry.Register(new ItemDefinition(ItemId.Graystone, "Graystone", ItemKind.Resource, BlockStackSize, BlockRegistry.Graystone));
            registry.Register(new ItemDefinition(ItemId.DarkSlate, "Dark Slate", ItemKind.Resource, BlockStackSize, BlockRegistry.DarkSlate));
            registry.Register(new ItemDefinition(ItemId.WarmGranite, "Warm Granite", ItemKind.Resource, BlockStackSize, BlockRegistry.WarmGranite));
            registry.Register(new ItemDefinition(ItemId.WhiteLimestone, "White Limestone", ItemKind.Resource, BlockStackSize, BlockRegistry.WhiteLimestone));
            registry.Register(new ItemDefinition(ItemId.BlackBasalt, "Black Basalt", ItemKind.Resource, BlockStackSize, BlockRegistry.BlackBasalt));
            registry.Register(new ItemDefinition(ItemId.Deepmantle, "Deepmantle", ItemKind.Resource, BlockStackSize, BlockRegistry.Deepmantle));
            registry.Register(new ItemDefinition(ItemId.Snowpack, "Snowpack", ItemKind.Resource, BlockStackSize, BlockRegistry.Snowpack));
            registry.Register(new ItemDefinition(ItemId.Frostglass, "Frostglass", ItemKind.Resource, BlockStackSize, BlockRegistry.Frostglass));
            registry.Register(new ItemDefinition(ItemId.FrostShard, "Frost Shard", ItemKind.Resource, OreStackSize));
            // Block items: the 2-arg RegisterForBlock overload resolves a block's drop through the
            // item that carries its BlockId, so these are required by the harvest rules, not optional.
            registry.Register(new ItemDefinition(ItemId.CharredLog, "Charred Log", ItemKind.Resource, BlockStackSize, BlockRegistry.CharredLog));
            registry.Register(new ItemDefinition(ItemId.SnowBlock, "Snow Block", ItemKind.Resource, BlockStackSize, BlockRegistry.SnowBlock));
            // Tended soil reverts to loam when dug up (§11.1) — alias instead of a new item.
            registry.RegisterDropAlias(BlockRegistry.TendedSoil, ItemId.LooseLoam);

            // ── Block items (vegetation) ──────────────────────────────────────
            registry.Register(new ItemDefinition(ItemId.BranchwoodLog, "Branchwood Log", ItemKind.Resource, BlockStackSize, BlockRegistry.BranchwoodLog));
            registry.Register(new ItemDefinition(ItemId.SmoothBranchwood, "Smooth Branchwood", ItemKind.Resource, BlockStackSize, BlockRegistry.SmoothBranchwood));
            registry.Register(new ItemDefinition(ItemId.Leafmoss, "Leafmoss", ItemKind.Resource, BlockStackSize, BlockRegistry.Leafmoss));
            registry.Register(new ItemDefinition(ItemId.Thornbrush, "Thornbrush", ItemKind.Resource, BlockStackSize, BlockRegistry.Thornbrush));
            registry.Register(new ItemDefinition(ItemId.Sapling, "Sapling", ItemKind.Placeable, BlockStackSize, BlockRegistry.Sapling));
            // Sapling growth stages drop the placeable sapling item; reedgrass and crop
            // drops are aliased below.
            registry.RegisterDropAlias(BlockRegistry.Sapling_S1, ItemId.Sapling);
            registry.RegisterDropAlias(BlockRegistry.Sapling_S2, ItemId.Sapling);

            // ── Block items (crafted) ─────────────────────────────────────────
            registry.Register(new ItemDefinition(ItemId.WorkPlank, "Work Plank", ItemKind.Resource, BlockStackSize, BlockRegistry.WorkPlank));
            registry.Register(new ItemDefinition(ItemId.CutstoneBlock, "Cutstone Block", ItemKind.Resource, BlockStackSize, BlockRegistry.CutstoneBlock));
            registry.Register(new ItemDefinition(ItemId.GravelPath, "Gravel Path", ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.StonePath, "Stone Path", ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.WoodenStairs, "Wooden Stairs", ItemKind.Placeable, BlockStackSize, BlockRegistry.WoodenStairs));
            registry.Register(new ItemDefinition(ItemId.CutstoneStairs, "Cutstone Stairs", ItemKind.Placeable, BlockStackSize, BlockRegistry.CutstoneStairs));
            // Fired Brick is a kiln-smelted intermediate item (not placeable); the placeable
            // building block is Fired Brick Block, crafted from fired bricks at the Build Table (§9.2/§9.3).
            registry.Register(new ItemDefinition(ItemId.FiredBrick, "Fired Brick", ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.FiredBrickBlock, "Fired Brick Block", ItemKind.Resource, BlockStackSize, BlockRegistry.FiredBrickBlock));
            registry.Register(new ItemDefinition(ItemId.ClearpaneGlass, "Clearpane Glass", ItemKind.Resource, BlockStackSize, BlockRegistry.ClearpaneGlass));
            registry.Register(new ItemDefinition(ItemId.MirrorPane, "Mirror Pane", ItemKind.Placeable, BlockStackSize, BlockRegistry.MirrorPane));

            // ── Block items (placeable stations/lights) ───────────────────────
            registry.Register(new ItemDefinition(ItemId.BuildTable, "Build Table", ItemKind.Placeable, StationStackSize, BlockRegistry.BuildTable));
            registry.Register(new ItemDefinition(ItemId.Glowwick, "Glowwick", ItemKind.Placeable, BlockStackSize, BlockRegistry.Glowwick));
            registry.Register(new ItemDefinition(ItemId.Lantern, "Lantern", ItemKind.Placeable, 1, BlockRegistry.Lantern));
            registry.Register(new ItemDefinition(ItemId.EverlightLantern, "Everlight Lantern", ItemKind.Placeable, 1, BlockRegistry.EverlightLantern));
            registry.Register(new ItemDefinition(ItemId.LanternOil, "Lantern Oil", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.LumenLamp, "Lumen Lantern", ItemKind.Placeable, BlockStackSize, BlockRegistry.LumenLamp));
            registry.Register(new ItemDefinition(ItemId.SparkFlare, "Spark Flare", ItemKind.Placeable, BlockStackSize, BlockRegistry.SparkFlare));
            registry.Register(new ItemDefinition(ItemId.StorageCrate, "Storage Crate", ItemKind.Placeable, StorageContainerStackSize, BlockRegistry.StorageCrate));
            registry.Register(new ItemDefinition(ItemId.ReedBasket, "Reed Basket", ItemKind.Placeable, StorageContainerStackSize, BlockRegistry.ReedBasket));
            registry.Register(new ItemDefinition(ItemId.ToolRack, "Tool Rack", ItemKind.Placeable, StorageContainerStackSize, BlockRegistry.ToolRack));
            registry.Register(new ItemDefinition(ItemId.PantryJar, "Pantry Jar", ItemKind.Placeable, StorageContainerStackSize, BlockRegistry.PantryJar));
            registry.Register(new ItemDefinition(ItemId.DeepLocker, "Deep Locker", ItemKind.Placeable, StorageContainerStackSize, BlockRegistry.DeepLocker));
            registry.Register(new ItemDefinition(ItemId.Bedroll, "Bedroll", ItemKind.Placeable, BlockStackSize, BlockRegistry.Bedroll));
            registry.Register(new ItemDefinition(ItemId.Doorleaf, "Doorleaf", ItemKind.Placeable, BlockStackSize, BlockRegistry.Doorleaf));
            registry.Register(new ItemDefinition(ItemId.TrapHatch, "Trap Hatch", ItemKind.Placeable, BlockStackSize, BlockRegistry.TrapHatch));
            registry.Register(new ItemDefinition(ItemId.WoodenBed, "Wooden Bed", ItemKind.Placeable, BlockStackSize, BlockRegistry.WoodenBed));
            registry.Register(new ItemDefinition(ItemId.Stool, "Stool", ItemKind.Placeable, BlockStackSize, BlockRegistry.Stool));
            registry.Register(new ItemDefinition(ItemId.Bench, "Bench", ItemKind.Placeable, BlockStackSize, BlockRegistry.Bench));
            registry.Register(new ItemDefinition(ItemId.Table, "Table", ItemKind.Placeable, BlockStackSize, BlockRegistry.Table));
            registry.Register(new ItemDefinition(ItemId.Shelf, "Shelf", ItemKind.Placeable, BlockStackSize, BlockRegistry.Shelf));
            registry.RegisterDropAlias(BlockRegistry.WoodenBedFoot, ItemId.WoodenBed);
            registry.RegisterDropAlias(BlockRegistry.DoorleafUpper, ItemId.Doorleaf);
            registry.RegisterDropAlias(BlockRegistry.DoorleafOpen, ItemId.Doorleaf);
            registry.RegisterDropAlias(BlockRegistry.DoorleafUpperOpen, ItemId.Doorleaf);
            registry.RegisterDropAlias(BlockRegistry.TrapHatchOpen, ItemId.TrapHatch);
            registry.Register(new ItemDefinition(ItemId.Campfire, "Campfire", ItemKind.Placeable, StationStackSize, BlockRegistry.Campfire));
            registry.Register(new ItemDefinition(ItemId.Fireplace, "Fireplace", ItemKind.Placeable, StationStackSize, BlockRegistry.Fireplace));
            registry.Register(new ItemDefinition(ItemId.Chimney, "Chimney", ItemKind.Placeable, BlockStackSize, BlockRegistry.Chimney));
            registry.Register(new ItemDefinition(ItemId.ClayKiln, "Clay Kiln", ItemKind.Placeable, StationStackSize, BlockRegistry.ClayKiln));
            registry.Register(new ItemDefinition(ItemId.BellowsForge, "Bellows Forge", ItemKind.Placeable, StationStackSize, BlockRegistry.BellowsForge));
            registry.Register(new ItemDefinition(ItemId.PrepBoard, "Prep Board", ItemKind.Placeable, StationStackSize, BlockRegistry.PrepBoard));
            registry.Register(new ItemDefinition(ItemId.MendBench, "Mend Bench", ItemKind.Placeable, StationStackSize, BlockRegistry.MendBench));

            // ── Raw resource items (block mapping used for harvest drop lookup until M6 drop tables) ──
            registry.Register(new ItemDefinition(ItemId.SurfacePebbles, "Surface Pebbles", ItemKind.Resource, BlockStackSize,  BlockRegistry.SurfacePebbles));
            registry.Register(new ItemDefinition(ItemId.FlintyShingle,  "Flinty Shingle",  ItemKind.Resource, BlockStackSize,  BlockRegistry.FlintyShingle));
            registry.Register(new ItemDefinition(ItemId.Embercoal,      "Embercoal",        ItemKind.Resource, OreStackSize,    BlockRegistry.EmbercoalSeam));
            registry.Register(new ItemDefinition(ItemId.RawRosycopper,  "Raw Rosycopper",   ItemKind.Resource, OreStackSize,    BlockRegistry.RosycopperBloom));
            registry.Register(new ItemDefinition(ItemId.RawPaletin,     "Raw Paletin",      ItemKind.Resource, OreStackSize,    BlockRegistry.PaletinThread));
            registry.Register(new ItemDefinition(ItemId.RawRustcore,    "Raw Rustcore",     ItemKind.Resource, OreStackSize,    BlockRegistry.RustcoreOre));
            registry.Register(new ItemDefinition(ItemId.RawSunmetal,    "Raw Sunmetal",     ItemKind.Resource, OreStackSize,    BlockRegistry.SunmetalFleck));
            registry.Register(new ItemDefinition(ItemId.LumenCrystal,   "Lumen Crystal",    ItemKind.Resource, CrystalStackSize, BlockRegistry.LumenQuartzCluster));
            registry.Register(new ItemDefinition(ItemId.SparkNiter,     "Spark Niter",      ItemKind.Resource, OreStackSize,    BlockRegistry.NiterstonePocket));
            registry.Register(new ItemDefinition(ItemId.Brightsalt,     "Brightsalt",       ItemKind.Resource, OreStackSize,    BlockRegistry.BrightsaltCrust));
            registry.Register(new ItemDefinition(ItemId.Shellgrit,      "Shellgrit",        ItemKind.Resource, OreStackSize,    BlockRegistry.ShellgritBed));
            registry.Register(new ItemDefinition(ItemId.ResinKnot,      "Resin Knot",       ItemKind.Resource, BlockStackSize,  BlockRegistry.ResinKnot));
            registry.Register(new ItemDefinition(ItemId.RawUmbralite,   "Raw Umbralite",    ItemKind.Resource, CrystalStackSize, BlockRegistry.UmbraliteNode));
            registry.Register(new ItemDefinition(ItemId.StaropalShard,  "Staropal Shard",   ItemKind.Resource, CrystalStackSize, BlockRegistry.StaropalGeode));

            // ── Crafted intermediates: work parts, smelted bars/dust (§9) ─────
            registry.Register(new ItemDefinition(ItemId.StoutPole,      "Stout Pole",       ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.FiberCord,      "Fiber Cord",       ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.ReedFiber,      "Reed Fiber",       ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.StoneRubble,    "Stone Rubble",     ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.ClayLump,       "Clay Lump",        ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.GlassShard,     "Glass Shard",      ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.LumenDust,      "Lumen Dust",       ItemKind.Resource, CrystalStackSize));
            registry.Register(new ItemDefinition(ItemId.EmbercoalBlock, "Embercoal Block",  ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.RosycopperBar,  "Rosycopper Bar",   ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.PaletinBar,     "Paletin Bar",      ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.BronzeBar,      "Bronze Bar",       ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.IronrootBar,    "Ironroot Bar",     ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.SunmetalBar,    "Sunmetal Bar",     ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.DeepsteelBar,   "Deepsteel Bar",    ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.StarforgedCore, "Starforged Core",  ItemKind.Resource, CrystalStackSize));

            // ── Tier-1 (Reedwood) tools — base 48, scaled by class multiplier ─
            registry.Register(new ItemDefinition(ItemId.ReedwoodPickaxe, "Reedwood Pickaxe", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Pickaxe, toolTier: 1, maxDurability: 48));
            registry.Register(new ItemDefinition(ItemId.ReedwoodSpade,  "Reedwood Spade",  ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Spade,  toolTier: 1, maxDurability: 38));
            registry.Register(new ItemDefinition(ItemId.ReedwoodAxe, "Reedwood Axe", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Axe, toolTier: 1, maxDurability: 43));
            registry.Register(new ItemDefinition(ItemId.ReedwoodSickle, "Reedwood Sickle", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Sickle, toolTier: 1, maxDurability: 34));
            registry.Register(new ItemDefinition(ItemId.ReedwoodMallet, "Reedwood Mallet", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Mallet, toolTier: 1, maxDurability: 58));
            registry.Register(new ItemDefinition(ItemId.ReedwoodKnife, "Reedwood Knife", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Knife, toolTier: 1, maxDurability: 29));
            registry.Register(new ItemDefinition(ItemId.ReedwoodTiller, "Reedwood Tiller", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Tiller, toolTier: 1, maxDurability: 38));

            // ── Tier-2 (Flint) tools — base 90, scaled by class multiplier ────
            registry.Register(new ItemDefinition(ItemId.FlintPickaxe, "Flint Pickaxe", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Pickaxe, toolTier: 2, maxDurability: 90));
            registry.Register(new ItemDefinition(ItemId.FlintSpade,  "Flint Spade",  ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Spade,  toolTier: 2, maxDurability: 72));
            registry.Register(new ItemDefinition(ItemId.FlintAxe, "Flint Axe", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Axe, toolTier: 2, maxDurability: 81));
            registry.Register(new ItemDefinition(ItemId.FlintSickle, "Flint Sickle", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Sickle, toolTier: 2, maxDurability: 63));
            registry.Register(new ItemDefinition(ItemId.FlintMallet, "Flint Mallet", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Mallet, toolTier: 2, maxDurability: 108));
            registry.Register(new ItemDefinition(ItemId.FlintKnife, "Flint Knife", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Knife, toolTier: 2, maxDurability: 54));
            registry.Register(new ItemDefinition(ItemId.FlintTiller, "Flint Tiller", ItemKind.Tool, ToolStackSize, toolClass: HarvestToolKind.Tiller, toolTier: 2, maxDurability: 72));

            // ── Tier-3..7 metal tools (§7.1/§7.2): durability = material base × class multiplier ─
            RegisterToolTier(registry, "rosycopper", "Rosycopper", tier: 3, baseDurability: 160);
            RegisterToolTier(registry, "bronze",     "Bronze",     tier: 4, baseDurability: 300);
            RegisterToolTier(registry, "ironroot",   "Ironroot",   tier: 5, baseDurability: 550);
            RegisterToolTier(registry, "deepsteel",  "Deepsteel",  tier: 6, baseDurability: 1000);
            RegisterToolTier(registry, "starforged", "Starforged", tier: 7, baseDurability: 1800);

            // ── Farming: canonical crop drops, seeds, and stage aliases (§3, §11.2) ─
            // Crop foods are consumables (§13): eating them is the hunger-restore loop.
            registry.Register(new ItemDefinition(ItemId.GrainBundle, "Grain Bundle",  ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.BerryCluster, "Berry Cluster", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.RawMorsel,    "Raw Morsel",    ItemKind.Resource,   FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.MeadowSeed,   "Meadow Seed",   ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.DrygrassSeed, "Drygrass Seed", ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.ReedCutting,  "Reed Cutting",  ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.BerrySeed,    "Berry Seed",    ItemKind.Resource, BlockStackSize));
            registry.Register(new ItemDefinition(ItemId.CleanWaterFlask, "Clean Water Flask", ItemKind.Consumable, FluidContainerStackSize));

            // ── Fluid containers (§5.4, §9.3): flasks and buckets, stack 1 ────
            registry.Register(new ItemDefinition(ItemId.WaterFlask,       "Water Flask",       ItemKind.Resource, FluidContainerStackSize));
            registry.Register(new ItemDefinition(ItemId.EmptyBucket,      "Empty Bucket",      ItemKind.Resource, FluidContainerStackSize));
            registry.Register(new ItemDefinition(ItemId.FreshwaterBucket, "Freshwater Bucket", ItemKind.Resource, FluidContainerStackSize));
            registry.Register(new ItemDefinition(ItemId.BrineBucket,      "Brine Bucket",      ItemKind.Resource, FluidContainerStackSize));

            // Every grain/berry/reed stage (base + grown) drops the canonical crop resource.
            registry.RegisterDropAlias(BlockRegistry.GrainStalk,    ItemId.GrainBundle);
            registry.RegisterDropAlias(BlockRegistry.GrainStalk_S1, ItemId.GrainBundle);
            registry.RegisterDropAlias(BlockRegistry.GrainStalk_S2, ItemId.GrainBundle);
            registry.RegisterDropAlias(BlockRegistry.GrainStalk_S3, ItemId.GrainBundle);
            registry.RegisterDropAlias(BlockRegistry.GrainStalk_S4, ItemId.GrainBundle);
            registry.RegisterDropAlias(BlockRegistry.Berrybush,     ItemId.BerrySeed);
            registry.RegisterDropAlias(BlockRegistry.Berrybush_S1,  ItemId.BerryCluster);
            registry.RegisterDropAlias(BlockRegistry.Berrybush_S2,  ItemId.BerryCluster);
            registry.RegisterDropAlias(BlockRegistry.Berrybush_S3,  ItemId.BerryCluster);
            registry.RegisterDropAlias(BlockRegistry.Berrybush_S4,  ItemId.BerryCluster);
            registry.RegisterDropAlias(BlockRegistry.Berrybush_S5,  ItemId.BerryCluster);
            registry.RegisterDropAlias(BlockRegistry.Reedgrass,     ItemId.ReedFiber);
            registry.RegisterDropAlias(BlockRegistry.Reedgrass_S1,  ItemId.ReedFiber);
            registry.RegisterDropAlias(BlockRegistry.Reedgrass_S2,  ItemId.ReedFiber);
            registry.RegisterDropAlias(BlockRegistry.Reedgrass_S3,  ItemId.ReedFiber);

            // ── Consumables ───────────────────────────────────────────────────
            registry.Register(new ItemDefinition(ItemId.FieldBandage, "Field Bandage", ItemKind.Consumable, FieldBandageStackSize));
            registry.Register(new ItemDefinition(ItemId.BerryMash, "Berry Mash", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.Flatbread, "Flatbread", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.CookedMorsel, "Cooked Morsel", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.TrailRation, "Trail Ration", ItemKind.Consumable, FoodStackSize));

            registry.Register(new ItemDefinition(ItemId.BrookRibbon, "Brook Ribbon Cutting", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.BrookRibbonReed, "Brook Ribbon Reed", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.Pebblewort, "Pebblewort Sprig", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.PebblewortLeaves, "Pebblewort Leaves", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.BrineLace, "Brine Lace Fragment", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.BrineLaceFrond, "Brine Lace Frond", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.TideKelp, "Tide Kelp Cutting", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.TideKelpBlade, "Tide Kelp Blade", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.AnchorCress, "Anchor Cress Sprig", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.AnchorCressClipping, "Anchor Cress Clipping", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.ButtonLily, "Button Lily Rhizome", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.ButtonLilyBud, "Button Lily Bud", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.BluewaterMoss, "Bluewater Moss Fragment", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.BluewaterMossMat, "Bluewater Moss Mat", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.GlassleafEelgrass, "Glassleaf Eelgrass Shoot", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.GlassleafEelgrassLeaf, "Glassleaf Eelgrass Leaf", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.SaltButtons, "Salt Buttons Cutting", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.SaltButtonsBeads, "Salt Buttons Beads", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.MirrorFan, "Mirror Fan Fragment", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.MirrorFanFrond, "Mirror Fan Frond", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.Pearlwort, "Pearlwort Fragment", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.PearlwortTips, "Pearlwort Tips", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.SiltFan, "Silt Fan Sprig", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.SiltFanClipping, "Silt Fan Clipping", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.ColdstreamTassel, "Coldstream Tassel Cutting", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.ColdstreamTasselTrim, "Coldstream Tassel Trim", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.Inkroot, "Inkroot Rhizome", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.InkrootStem, "Inkroot Stem", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.CaveNeedle, "Cave Needle Fragment", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.CaveNeedleStem, "Cave Needle Stem", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.CrownBladderweed, "Crown Bladderweed Cutting", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.CrownBladderweedPod, "Crown Bladderweed Pod", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.CandleThread, "Candle Thread Fragment", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.CandleThreadTrim, "Candle Thread Trim", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.ScarletBrinebrush, "Scarlet Brinebrush Cutting", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.ScarletBrinebrushBranch, "Scarlet Brinebrush Branch", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.Copperroot, "Copperroot", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.CopperrootSeed, "Copperroot Seed", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.Brushbean, "Brushbean", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.BrushbeanSeed, "Brushbean Seed", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.GoldcapSquash, "Goldcap Squash", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.GoldcapSeed, "Goldcap Seed", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.Loomflax, "Loomflax", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.LoomflaxSeed, "Loomflax Seed", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.RimeTurnip, "Rime Turnip", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.RimeTurnipSeed, "Rime Turnip Seed", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.DeeplampCap, "Deeplamp Cap", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.CapSporePatch, "Cap Spore Patch", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.GardenCompost, "Garden Compost", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.PottersOchre, "Potter’s Ochre", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.RidgeMica, "Ridge Mica", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.LakePearl, "Lake Pearl", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.BrineGlaze, "Brine Glaze", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.Windglass, "Windglass", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.FrostDye, "Frost Dye", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.LanternPost, "Lantern Post", ItemKind.Placeable, BlockStackSize, BlockRegistry.LanternPost));
            registry.Register(new ItemDefinition(ItemId.PlantingPeg, "Planting Peg", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.SpringStew, "Spring Stew", ItemKind.Consumable, FluidContainerStackSize));
            registry.Register(new ItemDefinition(ItemId.BerryCordial, "Berry Cordial", ItemKind.Consumable, FluidContainerStackSize));
            registry.Register(new ItemDefinition(ItemId.RouteBoard, "Route Board", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.PondBasket, "Pond Basket", ItemKind.Placeable, StorageContainerStackSize, BlockRegistry.PondBasket));
            registry.Register(new ItemDefinition(ItemId.NetFloat, "Net Float", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.RoastedCopperroot, "Roasted Copperroot", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.BrushbeanPorridge, "Brushbean Porridge", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.RoastedSquash, "Roasted Squash", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.RoastedTurnip, "Roasted Turnip", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.CookedCap, "Cooked Cap", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.CookedPebblewort, "Cooked Pebblewort", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.DriedKelp, "Dried Kelp", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.DriedBrineLace, "Dried Brine Lace", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.VioletInk, "Violet Ink", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.ScarletDye, "Scarlet Dye", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.CaveDye, "Cave Dye", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.TasselTrim, "Tassel Trim", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.CandleTrim, "Candle Trim", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.PearlInlay, "Pearl Inlay", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.PaintedTile, "Painted Tile", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.GlazedTile, "Glazed Tile", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.WindglassInlay, "Windglass Inlay", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.DriedSaltButtons, "Dried Salt Buttons", ItemKind.Consumable, FoodStackSize));
            registry.Register(new ItemDefinition(ItemId.MirrorInlay, "Mirror Inlay", ItemKind.Resource, OreStackSize));
            registry.Register(new ItemDefinition(ItemId.GardenKit, "Garden Kit", ItemKind.Resource, OreStackSize));

            FieldGear.Register(registry);
            return registry;
        }

        // Registers all seven tool classes for one material tier.
        static void RegisterToolTier(ItemRegistry registry, string materialId, string materialName, int tier, int baseDurability)
        {
            foreach ((HarvestToolKind kind, string idSuffix, string nameSuffix, float durabilityMultiplier) in ToolClasses)
            {
                registry.Register(new ItemDefinition(
                    new ItemId($"{materialId}_{idSuffix}"),
                    $"{materialName} {nameSuffix}",
                    ItemKind.Tool,
                    ToolStackSize,
                    toolClass: kind,
                    toolTier: tier,
                    maxDurability: (int)Math.Round(baseDurability * durabilityMultiplier)));
            }
        }

        // Maps an additional block (e.g. a grown crop stage) to an already-registered item's drop,
        // without creating a new ItemDefinition or ItemId.
        public void RegisterDropAlias(BlockId blockId, ItemId itemId)
        {
            if (!definitionsById.TryGetValue(itemId, out ItemDefinition definition))
                throw new KeyNotFoundException($"Item ID is not registered: {itemId}");
            if (definitionsByBlock.ContainsKey(blockId))
                throw new InvalidOperationException($"Block ID already has an item mapping: {blockId}");
            definitionsByBlock.Add(blockId, definition);
        }

        public void Register(ItemDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));

            if (definitionsById.ContainsKey(definition.Id))
                throw new InvalidOperationException($"Item ID is already registered: {definition.Id}");

            if (definitionsByCanonicalId.ContainsKey(definition.CanonicalId))
                throw new InvalidOperationException($"Item canonical ID is already registered: {definition.CanonicalId}");

            if (definition.BlockId.HasValue && definitionsByBlock.ContainsKey(definition.BlockId.Value))
                throw new InvalidOperationException($"Block ID already has an item mapping: {definition.BlockId.Value}");

            definitionsById.Add(definition.Id, definition);
            definitionsByCanonicalId.Add(definition.CanonicalId, definition);

            if (definition.BlockId.HasValue)
                definitionsByBlock.Add(definition.BlockId.Value, definition);
        }

        public ItemDefinition Get(ItemId id)
        {
            if (!definitionsById.TryGetValue(id, out ItemDefinition definition))
                throw new KeyNotFoundException($"Item ID is not registered: {id}");

            return definition;
        }

        public bool TryGet(ItemId id, out ItemDefinition definition)
        {
            return definitionsById.TryGetValue(id, out definition);
        }

        public bool TryGetByCanonicalId(string canonicalId, out ItemDefinition definition)
        {
            if (string.IsNullOrWhiteSpace(canonicalId))
            {
                definition = null;
                return false;
            }

            return definitionsByCanonicalId.TryGetValue(canonicalId, out definition);
        }

        public bool TryGetItemForBlock(BlockId blockId, out ItemDefinition definition)
        {
            return definitionsByBlock.TryGetValue(blockId, out definition);
        }

        public ItemStack CreateDropForBlock(BlockId blockId, int count = 1)
        {
            if (count <= 0)
                throw new ArgumentOutOfRangeException(nameof(count), "Drop count must be positive.");

            return TryGetItemForBlock(blockId, out ItemDefinition definition)
                ? new ItemStack(definition.Id, count)
                : ItemStack.Empty;
        }

        public ItemStack CreateItemStack(ItemId id, int count = 1)
        {
            ItemDefinition def = Get(id);
            ItemStack stack = new ItemStack(id, count);
            return def.MaxDurability > 0 ? stack.WithDurability(def.MaxDurability) : stack;
        }
    }
}
