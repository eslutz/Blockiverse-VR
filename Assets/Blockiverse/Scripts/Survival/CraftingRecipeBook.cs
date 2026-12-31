using System;
using System.Collections.Generic;

namespace Blockiverse.Survival
{
    public sealed class CraftingRecipeBook
    {
        readonly ItemRegistry itemRegistry;
        readonly Dictionary<ItemId, CraftingRecipe> recipesByOutput = new();
        // Recipes in registration order, so callers (e.g. the crafting panel) present a stable,
        // deterministic list rather than the dictionary's hash-bucket order.
        readonly List<CraftingRecipe> orderedRecipes = new();

        public CraftingRecipeBook(ItemRegistry itemRegistry = null)
        {
            this.itemRegistry = itemRegistry ?? ItemRegistry.Default;
        }

        public IReadOnlyList<CraftingRecipe> All => orderedRecipes;
        public static CraftingRecipeBook Default => DefaultRecipeBook.Instance;

        // Seconds → ticks for timed (kiln/forge) recipes (§9.3/§9.4).
        static int Seconds(int seconds) => seconds * SmeltingModel.TicksPerSecond;

        public static CraftingRecipeBook CreateDefault(ItemRegistry itemRegistry = null)
        {
            itemRegistry ??= ItemRegistry.Default;
            var book = new CraftingRecipeBook(itemRegistry);

            // Where the ruleset names a resource the project tracks under a different id, the
            // existing id is used: flint_shard → flinty_shingle, resin_blob → resin_knot,
            // stone_pebble → surface_pebbles.

            // ── §9.1 Basic recipes (Handcraft, instant) ──────────────────────
            book.Register(new CraftingRecipe(new ItemStack(ItemId.WorkPlank, 6), CraftingStation.None,
                new ItemStack(ItemId.BranchwoodLog, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.StoutPole, 4), CraftingStation.None,
                new ItemStack(ItemId.WorkPlank, 2)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.FiberCord, 2), CraftingStation.None,
                new ItemStack(ItemId.ReedFiber, 3)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.StoneRubble, 4), CraftingStation.None,
                new ItemStack(ItemId.Graystone, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Glowwick, 4), CraftingStation.None,
                new ItemStack(ItemId.StoutPole, 1), new ItemStack(ItemId.Embercoal, 1), new ItemStack(ItemId.FiberCord, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Campfire, 1), CraftingStation.None,
                new ItemStack(ItemId.SurfacePebbles, 4), new ItemStack(ItemId.StoutPole, 3), new ItemStack(ItemId.ResinKnot, 1)));
            book.Register(new CraftingRecipe(itemRegistry.CreateItemStack(ItemId.FlintKnife), CraftingStation.None,
                new ItemStack(ItemId.FlintyShingle, 1), new ItemStack(ItemId.StoutPole, 1), new ItemStack(ItemId.FiberCord, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.BuildTable, 1), CraftingStation.None,
                new ItemStack(ItemId.WorkPlank, 8), new ItemStack(ItemId.FiberCord, 2)));

            // ── §9.2 Build Table recipes (instant) ───────────────────────────
            book.Register(new CraftingRecipe(new ItemStack(ItemId.StorageCrate, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 12), new ItemStack(ItemId.StoutPole, 2)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.ReedBasket, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.ReedFiber, 10), new ItemStack(ItemId.FiberCord, 2)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.ToolRack, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 8), new ItemStack(ItemId.StoutPole, 4), new ItemStack(ItemId.FiberCord, 2)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.PantryJar, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.ClayLump, 6), new ItemStack(ItemId.GlassShard, 2), new ItemStack(ItemId.ResinKnot, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.DeepLocker, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.CutstoneBlock, 4), new ItemStack(ItemId.IronrootBar, 2), new ItemStack(ItemId.FiberCord, 2)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Fireplace, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.CutstoneBlock, 4), new ItemStack(ItemId.Campfire, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Chimney, 2), CraftingStation.BuildTable,
                new ItemStack(ItemId.CutstoneBlock, 2)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.ClayKiln, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.ClayLump, 12), new ItemStack(ItemId.StoneRubble, 8), new ItemStack(ItemId.Embercoal, 2)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.PrepBoard, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 4), new ItemStack(ItemId.FlintyShingle, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.MendBench, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 10), new ItemStack(ItemId.StoneRubble, 6), new ItemStack(ItemId.ResinKnot, 2)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.GravelPath, 4), CraftingStation.BuildTable,
                new ItemStack(ItemId.ShingleGravel, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.StonePath, 4), CraftingStation.BuildTable,
                new ItemStack(ItemId.CutstoneBlock, 1)));
            // Four stairs contain 2.5 blocks of material. The remaining half is offcut.
            book.Register(new CraftingRecipe(new ItemStack(ItemId.WoodenStairs, 4), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 3)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.CutstoneStairs, 4), CraftingStation.BuildTable,
                new ItemStack(ItemId.CutstoneBlock, 3)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.CutstoneBlock, 4), CraftingStation.BuildTable,
                new ItemStack(ItemId.StoneRubble, 8)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.FiredBrickBlock, 4), CraftingStation.BuildTable,
                new ItemStack(ItemId.FiredBrick, 8)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.EmbercoalBlock, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.Embercoal, 9)));
            // Buckets are only crafted empty (§9.6); filled buckets come from the fill action at
            // a fluid source, never from a recipe.
            book.Register(new CraftingRecipe(new ItemStack(ItemId.EmptyBucket, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.RosycopperBar, 3)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Bedroll, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.Leafmoss, 6), new ItemStack(ItemId.ReedFiber, 8), new ItemStack(ItemId.FiberCord, 4)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Doorleaf, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 6), new ItemStack(ItemId.FiberCord, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.TrapHatch, 2), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 6), new ItemStack(ItemId.ResinKnot, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.WoodenBed, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 4), new ItemStack(ItemId.Bedroll, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Stool, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 3)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Bench, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 5)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Table, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 6)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Shelf, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 4)));

            // ── §9.3 Clay Kiln recipes (timed) ───────────────────────────────
            book.Register(new CraftingRecipe(new ItemStack(ItemId.FiredBrick, 1), CraftingStation.ClayKiln, Seconds(8),
                new[] { new ItemStack(ItemId.ClayLump, 2) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.GlassShard, 2), CraftingStation.ClayKiln, Seconds(8),
                new[] { new ItemStack(ItemId.PaleSand, 2) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.ClearpaneGlass, 1), CraftingStation.ClayKiln, Seconds(10),
                new[] { new ItemStack(ItemId.GlassShard, 4), new ItemStack(ItemId.Shellgrit, 1) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.MirrorPane, 1), CraftingStation.ClayKiln, Seconds(12),
                new[] { new ItemStack(ItemId.ClearpaneGlass, 1), new ItemStack(ItemId.PaletinBar, 1) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.RosycopperBar, 1), CraftingStation.ClayKiln, Seconds(12),
                new[] { new ItemStack(ItemId.RawRosycopper, 2) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.PaletinBar, 1), CraftingStation.ClayKiln, Seconds(12),
                new[] { new ItemStack(ItemId.RawPaletin, 2) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.LumenDust, 2), CraftingStation.ClayKiln, Seconds(6),
                new[] { new ItemStack(ItemId.LumenCrystal, 1) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.WaterFlask, 1), CraftingStation.ClayKiln, Seconds(8),
                new[] { new ItemStack(ItemId.GlassShard, 3), new ItemStack(ItemId.ResinKnot, 1) }));

            // ── §9.6 Campfire fluid recipes (instant; consumed buckets return empty, §731).
            // Boiling runs here rather than on a timed station: timed stations grant only their
            // primary output, and these crafts must hand the emptied bucket back.
            book.Register(new CraftingRecipe(new ItemStack(ItemId.CleanWaterFlask, 1), CraftingStation.Campfire, 0,
                new[] { new ItemStack(ItemId.WaterFlask, 1), new ItemStack(ItemId.FreshwaterBucket, 1) },
                new[] { new ItemStack(ItemId.EmptyBucket, 1) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Brightsalt, 3), CraftingStation.Campfire, 0,
                new[] { new ItemStack(ItemId.BrineBucket, 1) },
                new[] { new ItemStack(ItemId.EmptyBucket, 1) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Flatbread, 1), CraftingStation.Campfire,
                new ItemStack(ItemId.GrainBundle, 2)));
            // Owen's provisions are optional even for a player he won't serve.
            book.Register(new CraftingRecipe(new ItemStack(ItemId.RawMorsel, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.Brushbean, 1), new ItemStack(ItemId.Copperroot, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.CookedMorsel, 1), CraftingStation.Campfire,
                new ItemStack(ItemId.RawMorsel, 1)));

            // ── §9.4 Bellows Forge recipes ───────────────────────────────────
            book.Register(new CraftingRecipe(new ItemStack(ItemId.BellowsForge, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.FiredBrick, 16), new ItemStack(ItemId.RosycopperBar, 4),
                new ItemStack(ItemId.FiberCord, 4), new ItemStack(ItemId.WorkPlank, 4)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.BronzeBar, 4), CraftingStation.BellowsForge, Seconds(16),
                new[] { new ItemStack(ItemId.RosycopperBar, 3), new ItemStack(ItemId.PaletinBar, 1) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.IronrootBar, 1), CraftingStation.BellowsForge, Seconds(16),
                new[] { new ItemStack(ItemId.RawRustcore, 2), new ItemStack(ItemId.Embercoal, 1) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.SunmetalBar, 1), CraftingStation.BellowsForge, Seconds(18),
                new[] { new ItemStack(ItemId.RawSunmetal, 2), new ItemStack(ItemId.Embercoal, 1) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.DeepsteelBar, 1), CraftingStation.BellowsForge, Seconds(24),
                new[] { new ItemStack(ItemId.RawUmbralite, 2), new ItemStack(ItemId.IronrootBar, 1), new ItemStack(ItemId.LumenDust, 1) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.StarforgedCore, 1), CraftingStation.BellowsForge, Seconds(30),
                new[] { new ItemStack(ItemId.StaropalShard, 4), new ItemStack(ItemId.DeepsteelBar, 2), new ItemStack(ItemId.LumenCrystal, 2) }));

            // ── §9.5 Tool recipes ────────────────────────────────────────────
            RegisterToolRecipes(book, itemRegistry);
            FieldGear.RegisterRecipes(book, itemRegistry);

            // ── §9.6 Utility and survival items (registered outputs only) ─────
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Lantern, 1).WithDurability(Blockiverse.Voxel.LanternFuel.StarterState), CraftingStation.BuildTable,
                new ItemStack(ItemId.RosycopperBar, 1), new ItemStack(ItemId.GlassShard, 2), new ItemStack(ItemId.Glowwick, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.LanternOil, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.LoomflaxSeed, 2), new ItemStack(ItemId.ResinKnot, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.LumenLamp, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.LumenCrystal, 3), new ItemStack(ItemId.ClearpaneGlass, 2),
                new ItemStack(ItemId.SunmetalBar, 2), new ItemStack(ItemId.StaropalShard, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.SparkFlare, 3), CraftingStation.BuildTable,
                new ItemStack(ItemId.SparkNiter, 1), new ItemStack(ItemId.ReedFiber, 1), new ItemStack(ItemId.Embercoal, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.FieldBandage, 2), CraftingStation.PrepBoard,
                new ItemStack(ItemId.ReedFiber, 4), new ItemStack(ItemId.ResinKnot, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.TrailRation, 2), CraftingStation.PrepBoard,
                new ItemStack(ItemId.GrainBundle, 2), new ItemStack(ItemId.BerryCluster, 2), new ItemStack(ItemId.Brightsalt, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.BerryMash, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.BerryCluster, 3)));

            // Wetland and hillside harvests. A filled flask returns on consumption, never twice.
            book.Register(new CraftingRecipe(new ItemStack(ItemId.SnowBlock, 1), CraftingStation.None,
                new ItemStack(ItemId.Snowpack, 4)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.LanternPost, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.StoutPole, 2), new ItemStack(ItemId.WorkPlank, 2), new ItemStack(ItemId.FiberCord, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.PlantingPeg, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 1), new ItemStack(ItemId.FiberCord, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.SpringStew, 1), CraftingStation.Campfire,
                new ItemStack(ItemId.AnchorCressClipping, 1), new ItemStack(ItemId.GrainBundle, 1), new ItemStack(ItemId.CleanWaterFlask, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.BerryCordial, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.BerryCluster, 2), new ItemStack(ItemId.CleanWaterFlask, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.RouteBoard, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.WorkPlank, 2), new ItemStack(ItemId.InkrootStem, 1), new ItemStack(ItemId.FiberCord, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.PondBasket, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.ReedBasket, 1), new ItemStack(ItemId.StoutPole, 2), new ItemStack(ItemId.FiberCord, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.NetFloat, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.CrownBladderweedPod, 1), new ItemStack(ItemId.FiberCord, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.GardenCompost, 2), CraftingStation.PrepBoard,
                new ItemStack(ItemId.GrainBundle, 1), new ItemStack(ItemId.ReedFiber, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.GardenKit, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.CopperrootSeed, 1), new ItemStack(ItemId.BrushbeanSeed, 1), new ItemStack(ItemId.LoomflaxSeed, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.ReedFiber, 3), CraftingStation.PrepBoard,
                new ItemStack(ItemId.Loomflax, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.BrookRibbon, 1), CraftingStation.PrepBoard, 0,
                new[] { new ItemStack(ItemId.BrookRibbonReed, 2) }, new[] { new ItemStack(ItemId.ReedFiber, 2) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.SiltFan, 1), CraftingStation.PrepBoard, 0,
                new[] { new ItemStack(ItemId.SiltFanClipping, 2) }, new[] { new ItemStack(ItemId.GardenCompost, 2) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.Leafmoss, 2), CraftingStation.PrepBoard,
                new ItemStack(ItemId.BluewaterMossMat, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.RoastedCopperroot, 1), CraftingStation.Campfire,
                new ItemStack(ItemId.Copperroot, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.BrushbeanPorridge, 1), CraftingStation.Campfire,
                new ItemStack(ItemId.Brushbean, 1), new ItemStack(ItemId.GrainBundle, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.RoastedSquash, 2), CraftingStation.Campfire,
                new ItemStack(ItemId.GoldcapSquash, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.RoastedTurnip, 1), CraftingStation.Campfire,
                new ItemStack(ItemId.RimeTurnip, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.CookedCap, 1), CraftingStation.Campfire,
                new ItemStack(ItemId.DeeplampCap, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.CookedPebblewort, 1), CraftingStation.Campfire,
                new ItemStack(ItemId.PebblewortLeaves, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.DriedKelp, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.TideKelpBlade, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.DriedSaltButtons, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.SaltButtonsBeads, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.DriedBrineLace, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.BrineLaceFrond, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.BrineGlaze, 1), CraftingStation.ClayKiln, Seconds(8),
                new[] { new ItemStack(ItemId.Brightsalt, 1), new ItemStack(ItemId.DriedBrineLace, 1) }));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.FrostDye, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.PearlwortTips, 1), new ItemStack(ItemId.ReedFiber, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.VioletInk, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.InkrootStem, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.ScarletDye, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.ScarletBrinebrushBranch, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.CaveDye, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.CaveNeedleStem, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.TasselTrim, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.ColdstreamTasselTrim, 1), new ItemStack(ItemId.FiberCord, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.CandleTrim, 1), CraftingStation.PrepBoard,
                new ItemStack(ItemId.CandleThreadTrim, 1), new ItemStack(ItemId.FiberCord, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.PearlInlay, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.LakePearl, 1), new ItemStack(ItemId.ButtonLilyBud, 1), new ItemStack(ItemId.CutstoneBlock, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.MirrorInlay, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.MirrorFanFrond, 1), new ItemStack(ItemId.GlassleafEelgrassLeaf, 1), new ItemStack(ItemId.ClearpaneGlass, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.WindglassInlay, 1), CraftingStation.BuildTable,
                new ItemStack(ItemId.Windglass, 1), new ItemStack(ItemId.VioletInk, 1), new ItemStack(ItemId.ClearpaneGlass, 1)));
            book.Register(new CraftingRecipe(new ItemStack(ItemId.PaintedTile, 2), CraftingStation.ClayKiln, Seconds(8),
                new[] { new ItemStack(ItemId.ClayLump, 4), new ItemStack(ItemId.PottersOchre, 1) }));
            // Both the tile and its glaze have been fired. Set the mica inlay at the table.
            book.Register(new CraftingRecipe(new ItemStack(ItemId.GlazedTile, 2), CraftingStation.BuildTable,
                new ItemStack(ItemId.PaintedTile, 2), new ItemStack(ItemId.BrineGlaze, 1), new ItemStack(ItemId.RidgeMica, 1)));

            return book;
        }

        // §9.5 generic tool recipes. Wood/flint tools at the Build Table; metal and starforged
        // tools at the Bellows Forge.
        static void RegisterToolRecipes(CraftingRecipeBook book, ItemRegistry itemRegistry)
        {
            // Reedwood (work_plank head) and Flint (flinty_shingle head): early field tools.
            book.RegisterTool("reedwood_pickaxe", CraftingStation.BuildTable, new ItemStack(ItemId.WorkPlank, 3), new ItemStack(ItemId.StoutPole, 2));
            book.RegisterTool("reedwood_spade",  CraftingStation.BuildTable, new ItemStack(ItemId.WorkPlank, 1), new ItemStack(ItemId.StoutPole, 2));
            book.RegisterTool("reedwood_axe", CraftingStation.BuildTable, new ItemStack(ItemId.WorkPlank, 3), new ItemStack(ItemId.StoutPole, 2));
            book.RegisterTool("reedwood_sickle", CraftingStation.BuildTable, new ItemStack(ItemId.WorkPlank, 2), new ItemStack(ItemId.StoutPole, 1), new ItemStack(ItemId.FiberCord, 1));
            book.RegisterTool("reedwood_mallet", CraftingStation.BuildTable, new ItemStack(ItemId.WorkPlank, 4), new ItemStack(ItemId.StoutPole, 2));
            book.RegisterTool("reedwood_knife", CraftingStation.BuildTable, new ItemStack(ItemId.WorkPlank, 1), new ItemStack(ItemId.StoutPole, 1), new ItemStack(ItemId.FiberCord, 1));
            book.RegisterTool("reedwood_tiller", CraftingStation.BuildTable, new ItemStack(ItemId.WorkPlank, 2), new ItemStack(ItemId.StoutPole, 2));
            book.RegisterTool("flint_pickaxe", CraftingStation.BuildTable, new ItemStack(ItemId.FlintyShingle, 3), new ItemStack(ItemId.StoutPole, 2), new ItemStack(ItemId.FiberCord, 1));
            book.RegisterTool("flint_spade",  CraftingStation.BuildTable, new ItemStack(ItemId.FlintyShingle, 1), new ItemStack(ItemId.StoutPole, 2), new ItemStack(ItemId.FiberCord, 1));
            book.RegisterTool("flint_axe", CraftingStation.BuildTable, new ItemStack(ItemId.FlintyShingle, 3), new ItemStack(ItemId.StoutPole, 2), new ItemStack(ItemId.FiberCord, 1));
            book.RegisterTool("flint_sickle", CraftingStation.BuildTable, new ItemStack(ItemId.FlintyShingle, 2), new ItemStack(ItemId.StoutPole, 1), new ItemStack(ItemId.FiberCord, 1));
            book.RegisterTool("flint_mallet", CraftingStation.BuildTable, new ItemStack(ItemId.FlintyShingle, 4), new ItemStack(ItemId.StoutPole, 2));
            book.RegisterTool("flint_tiller", CraftingStation.BuildTable, new ItemStack(ItemId.FlintyShingle, 2), new ItemStack(ItemId.StoutPole, 2), new ItemStack(ItemId.FiberCord, 1));

            // Metal tools: bar count per class (§9.5), at the Bellows Forge.
            foreach ((string material, ItemId bar) in MetalToolMaterials)
            {
                foreach ((string toolClass, ItemStack[] extras, int barCount) in MetalToolClassParts)
                {
                    var ingredients = new List<ItemStack>(extras.Length + 1) { new ItemStack(bar, barCount) };
                    ingredients.AddRange(extras);
                    book.RegisterTool($"{material}_{toolClass}", CraftingStation.BellowsForge, ingredients.ToArray());
                }
            }

            // Starforged tools: a single recipe shape for every class (§9.5).
            foreach (string toolClass in ToolClassSuffixes)
            {
                book.RegisterTool($"starforged_{toolClass}", CraftingStation.BellowsForge,
                    new ItemStack(ItemId.StarforgedCore, 1), new ItemStack(ItemId.DeepsteelBar, 2), new ItemStack(ItemId.StoutPole, 2));
            }
        }

        static readonly (string material, ItemId bar)[] MetalToolMaterials =
        {
            ("rosycopper", ItemId.RosycopperBar),
            ("bronze",     ItemId.BronzeBar),
            ("ironroot",   ItemId.IronrootBar),
            ("deepsteel",  ItemId.DeepsteelBar),
        };

        // Per §9.5: bar count and non-bar extras for each tool class.
        static readonly (string toolClass, ItemStack[] extras, int barCount)[] MetalToolClassParts =
        {
            ("pickaxe", new[] { new ItemStack(ItemId.StoutPole, 2) }, 3),
            ("spade",  new[] { new ItemStack(ItemId.StoutPole, 2) }, 1),
            ("axe", new[] { new ItemStack(ItemId.StoutPole, 2) }, 3),
            ("sickle", new[] { new ItemStack(ItemId.StoutPole, 1), new ItemStack(ItemId.FiberCord, 1) }, 2),
            ("mallet", new[] { new ItemStack(ItemId.StoutPole, 2) }, 4),
            ("tiller", new[] { new ItemStack(ItemId.StoutPole, 2) }, 2),
            ("knife", new[] { new ItemStack(ItemId.StoutPole, 1), new ItemStack(ItemId.FiberCord, 1) }, 1),
        };

        static readonly string[] ToolClassSuffixes =
        {
            "pickaxe", "spade", "axe", "sickle", "mallet", "tiller", "knife",
        };

        static class DefaultRecipeBook
        {
            internal static readonly CraftingRecipeBook Instance = CreateDefault(ItemRegistry.Default);
        }

        void RegisterTool(string toolId, CraftingStation station, params ItemStack[] ingredients)
        {
            Register(new CraftingRecipe(itemRegistry.CreateItemStack(new ItemId(toolId)), station, 0, ingredients));
        }

        public void Register(CraftingRecipe recipe)
        {
            if (recipe == null)
                throw new ArgumentNullException(nameof(recipe));

            itemRegistry.Get(recipe.Output.ItemId);
            foreach (ItemStack ingredient in recipe.Ingredients)
                itemRegistry.Get(ingredient.ItemId);
            foreach (ItemStack byproduct in recipe.Byproducts)
                itemRegistry.Get(byproduct.ItemId);

            if (recipesByOutput.ContainsKey(recipe.Output.ItemId))
                throw new InvalidOperationException($"A recipe is already registered for output item: {recipe.Output.ItemId}");

            recipesByOutput.Add(recipe.Output.ItemId, recipe);
            orderedRecipes.Add(recipe);
        }

        public CraftingRecipe GetByOutput(ItemId outputItemId)
        {
            if (!recipesByOutput.TryGetValue(outputItemId, out CraftingRecipe recipe))
                throw new KeyNotFoundException($"No crafting recipe is registered for output item: {outputItemId}");

            return recipe;
        }

        public bool TryGetByOutput(ItemId outputItemId, out CraftingRecipe recipe)
        {
            return recipesByOutput.TryGetValue(outputItemId, out recipe);
        }
    }
}
