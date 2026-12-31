using System;

namespace Blockiverse.Survival
{
    public readonly struct ItemId : IEquatable<ItemId>
    {
        readonly string value;

        public const int MaxCanonicalLength = 128;

        // A contents tag can describe fluid or loot without being an inventory item.
        public static bool IsValidContentId(string id) =>
            string.IsNullOrEmpty(id) || (id.Length <= MaxCanonicalLength && !string.IsNullOrWhiteSpace(id));

        public ItemId(string canonicalId)
        {
            if (string.IsNullOrWhiteSpace(canonicalId))
                throw new ArgumentException("Item canonical IDs must be non-empty.", nameof(canonicalId));

            value = MigrateToolId(canonicalId);
        }

        static string MigrateToolId(string id)
        {
            int separator = id.IndexOf('_');
            if (separator < 0)
                return id;

            string tier = id.Substring(0, separator);
            if (tier is not ("reedwood" or "flint" or "rosycopper" or "bronze" or "ironroot" or "deepsteel" or "starforged"))
                return id;

            return id.Substring(separator + 1) switch
            {
                "carver" => tier + "_knife",
                "delver" => tier + "_pickaxe",
                "feller" => tier + "_axe",
                _ => id
            };
        }

        public string Value => value ?? string.Empty;
        public bool IsNone => string.IsNullOrEmpty(value);

        public static readonly ItemId None = default;

        // ── Block items ──────────────────────────────────────────────────────
        public static readonly ItemId MeadowTurf          = new("meadow_turf");
        public static readonly ItemId DryTurf              = new("dry_turf");
        public static readonly ItemId SnowcapTurf          = new("snowcap_turf");
        public static readonly ItemId LooseLoam            = new("loose_loam");
        public static readonly ItemId Rootsoil             = new("rootsoil");
        public static readonly ItemId Claybed              = new("claybed");
        public static readonly ItemId RiverSilt            = new("river_silt");
        public static readonly ItemId PaleSand             = new("pale_sand");
        public static readonly ItemId ShingleGravel        = new("shingle_gravel");
        public static readonly ItemId Snowpack             = new("snowpack");
        public static readonly ItemId Frostglass           = new("frostglass");
        // Frost Fern's 5% drop (vegetation ruleset §4). No pre-existing equivalent, unlike
        // resin_blob -> resin_knot, so this is a genuine addition rather than a rename.
        public static readonly ItemId FrostShard           = new("frost_shard");
        public static readonly ItemId CharredLog           = new("charred_log");
        public static readonly ItemId SnowBlock            = new("snow_block");
        public static readonly ItemId Graystone            = new("graystone");
        public static readonly ItemId DarkSlate            = new("dark_slate");
        public static readonly ItemId WarmGranite          = new("warm_granite");
        public static readonly ItemId WhiteLimestone       = new("white_limestone");
        public static readonly ItemId BlackBasalt          = new("black_basalt");
        public static readonly ItemId Worldroot            = new("worldroot");
        public static readonly ItemId Deepmantle           = new("deepmantle");
        public static readonly ItemId BranchwoodLog        = new("branchwood_log");
        public static readonly ItemId SmoothBranchwood     = new("smooth_branchwood");
        public static readonly ItemId Leafmoss             = new("leafmoss");
        public static readonly ItemId Thornbrush           = new("thornbrush");
        public static readonly ItemId Sapling              = new("sapling");
        public static readonly ItemId WorkPlank            = new("work_plank");
        public static readonly ItemId CutstoneBlock        = new("cutstone_block");
        public static readonly ItemId GravelPath = new("gravel_path");
        public static readonly ItemId StonePath = new("stone_path");
        public static readonly ItemId WoodenStairs         = new("wooden_stairs");
        public static readonly ItemId CutstoneStairs       = new("cutstone_stairs");
        public static readonly ItemId FiredBrick           = new("fired_brick");
        public static readonly ItemId FiredBrickBlock      = new("fired_brick_block");
        public static readonly ItemId ClearpaneGlass       = new("clearpane_glass");
        public static readonly ItemId MirrorPane           = new("mirror_pane");
        public static readonly ItemId BuildTable           = new("build_table");
        public static readonly ItemId Glowwick             = new("glowwick");
        public static readonly ItemId Lantern = new("lantern");
        public static readonly ItemId EverlightLantern = new("everlight_lantern");
        public static readonly ItemId LanternOil = new("lantern_oil");
        public static readonly ItemId LumenLamp            = new("lumen_lamp");
        public static readonly ItemId SparkFlare           = new("spark_flare");
        public static readonly ItemId StorageCrate         = new("storage_crate");
        public static readonly ItemId ReedBasket           = new("reed_basket");
        public static readonly ItemId ToolRack             = new("tool_rack");
        public static readonly ItemId PantryJar            = new("pantry_jar");
        public static readonly ItemId DeepLocker           = new("deep_locker");
        public static readonly ItemId Bedroll              = new("bedroll");
        public static readonly ItemId Doorleaf             = new("doorleaf");
        public static readonly ItemId TrapHatch            = new("trap_hatch");
        public static readonly ItemId WoodenBed            = new("wooden_bed");
        public static readonly ItemId Stool                = new("stool");
        public static readonly ItemId Bench                = new("bench");
        public static readonly ItemId Table                = new("table");
        public static readonly ItemId Shelf                = new("shelf");
        public static readonly ItemId Campfire             = new("campfire");
        public static readonly ItemId Fireplace            = new("fireplace");
        public static readonly ItemId Chimney              = new("chimney");
        public static readonly ItemId ClayKiln             = new("clay_kiln");
        public static readonly ItemId BellowsForge         = new("bellows_forge");
        public static readonly ItemId PrepBoard            = new("prep_board");
        public static readonly ItemId MendBench            = new("mend_bench");

        // ── Raw resource drops (node block → raw item, voxel_survival_ruleset §3) ─
        public static readonly ItemId SurfacePebbles       = new("surface_pebbles");
        public static readonly ItemId FlintyShingle        = new("flinty_shingle");
        public static readonly ItemId Embercoal            = new("embercoal");
        public static readonly ItemId RawRosycopper        = new("raw_rosycopper");
        public static readonly ItemId RawPaletin           = new("raw_paletin");
        public static readonly ItemId RawRustcore          = new("raw_rustcore");
        public static readonly ItemId RawSunmetal          = new("raw_sunmetal");
        public static readonly ItemId LumenCrystal         = new("lumen_crystal");
        public static readonly ItemId SparkNiter           = new("spark_niter");
        public static readonly ItemId Brightsalt           = new("brightsalt");
        public static readonly ItemId Shellgrit            = new("shellgrit");
        public static readonly ItemId ResinKnot            = new("resin_knot");
        public static readonly ItemId RawUmbralite         = new("raw_umbralite");
        public static readonly ItemId StaropalShard        = new("staropal_shard");

        // ── Farming drops and seeds (§3, §11.2) ───────────────────────────────
        public static readonly ItemId GrainBundle          = new("grain_bundle");
        public static readonly ItemId BerryCluster         = new("berry_cluster");
        public static readonly ItemId RawMorsel            = new("raw_morsel");
        public static readonly ItemId MeadowSeed           = new("meadow_seed");
        public static readonly ItemId DrygrassSeed         = new("drygrass_seed");
        public static readonly ItemId ReedCutting          = new("reed_cutting");
        public static readonly ItemId BerrySeed            = new("berry_seed");
        public static readonly ItemId CleanWaterFlask      = new("clean_water_flask");

        // ── Fluid containers (§5.4, §9.3) ─────────────────────────────────────
        public static readonly ItemId WaterFlask           = new("water_flask");
        public static readonly ItemId EmptyBucket          = new("empty_bucket");
        public static readonly ItemId FreshwaterBucket     = new("freshwater_bucket");
        public static readonly ItemId BrineBucket          = new("brine_bucket");

        // ── Crafted intermediates (work parts, smelted bars, §9) ──────────────
        public static readonly ItemId StoutPole            = new("stout_pole");
        public static readonly ItemId FiberCord            = new("fiber_cord");
        public static readonly ItemId ReedFiber            = new("reed_fiber");
        public static readonly ItemId StoneRubble          = new("stone_rubble");
        public static readonly ItemId ClayLump             = new("clay_lump");
        public static readonly ItemId GlassShard           = new("glass_shard");
        public static readonly ItemId LumenDust            = new("lumen_dust");
        public static readonly ItemId EmbercoalBlock       = new("embercoal_block");
        public static readonly ItemId RosycopperBar        = new("rosycopper_bar");
        public static readonly ItemId PaletinBar           = new("paletin_bar");
        public static readonly ItemId BronzeBar            = new("bronze_bar");
        public static readonly ItemId IronrootBar          = new("ironroot_bar");
        public static readonly ItemId SunmetalBar          = new("sunmetal_bar");
        public static readonly ItemId DeepsteelBar         = new("deepsteel_bar");
        public static readonly ItemId StarforgedCore       = new("starforged_core");

        // ── Tier-1 (Reedwood) tools ──────────────────────────────────────────
        public static readonly ItemId BrookRibbon = new("brook_ribbon");
        public static readonly ItemId BrookRibbonReed = new("brook_ribbon_reed");
        public static readonly ItemId Pebblewort = new("pebblewort");
        public static readonly ItemId PebblewortLeaves = new("pebblewort_leaves");
        public static readonly ItemId BrineLace = new("brine_lace");
        public static readonly ItemId BrineLaceFrond = new("brine_lace_frond");
        public static readonly ItemId TideKelp = new("tide_kelp");
        public static readonly ItemId TideKelpBlade = new("tide_kelp_blade");
        public static readonly ItemId AnchorCress = new("anchor_cress");
        public static readonly ItemId AnchorCressClipping = new("anchor_cress_clipping");
        public static readonly ItemId ButtonLily = new("button_lily");
        public static readonly ItemId ButtonLilyBud = new("button_lily_bud");
        public static readonly ItemId BluewaterMoss = new("bluewater_moss");
        public static readonly ItemId BluewaterMossMat = new("bluewater_moss_mat");
        public static readonly ItemId GlassleafEelgrass = new("glassleaf_eelgrass");
        public static readonly ItemId GlassleafEelgrassLeaf = new("glassleaf_eelgrass_leaf");
        public static readonly ItemId SaltButtons = new("salt_buttons");
        public static readonly ItemId SaltButtonsBeads = new("salt_buttons_beads");
        public static readonly ItemId MirrorFan = new("mirror_fan");
        public static readonly ItemId MirrorFanFrond = new("mirror_fan_frond");
        public static readonly ItemId Pearlwort = new("pearlwort");
        public static readonly ItemId PearlwortTips = new("pearlwort_tips");
        public static readonly ItemId SiltFan = new("silt_fan");
        public static readonly ItemId SiltFanClipping = new("silt_fan_clipping");
        public static readonly ItemId ColdstreamTassel = new("coldstream_tassel");
        public static readonly ItemId ColdstreamTasselTrim = new("coldstream_tassel_trim");
        public static readonly ItemId Inkroot = new("inkroot");
        public static readonly ItemId InkrootStem = new("inkroot_stem");
        public static readonly ItemId CaveNeedle = new("cave_needle");
        public static readonly ItemId CaveNeedleStem = new("cave_needle_stem");
        public static readonly ItemId CrownBladderweed = new("crown_bladderweed");
        public static readonly ItemId CrownBladderweedPod = new("crown_bladderweed_pod");
        public static readonly ItemId CandleThread = new("candle_thread");
        public static readonly ItemId CandleThreadTrim = new("candle_thread_trim");
        public static readonly ItemId ScarletBrinebrush = new("scarlet_brinebrush");
        public static readonly ItemId ScarletBrinebrushBranch = new("scarlet_brinebrush_branch");
        public static readonly ItemId Copperroot = new("copperroot");
        public static readonly ItemId CopperrootSeed = new("copperroot_seed");
        public static readonly ItemId Brushbean = new("brushbean");
        public static readonly ItemId BrushbeanSeed = new("brushbean_seed");
        public static readonly ItemId GoldcapSquash = new("goldcap_squash");
        public static readonly ItemId GoldcapSeed = new("goldcap_seed");
        public static readonly ItemId Loomflax = new("loomflax");
        public static readonly ItemId LoomflaxSeed = new("loomflax_seed");
        public static readonly ItemId RimeTurnip = new("rime_turnip");
        public static readonly ItemId RimeTurnipSeed = new("rime_turnip_seed");
        public static readonly ItemId DeeplampCap = new("deeplamp_cap");
        public static readonly ItemId CapSporePatch = new("cap_spore_patch");
        public static readonly ItemId GardenCompost = new("garden_compost");
        public static readonly ItemId PottersOchre = new("potters_ochre");
        public static readonly ItemId RidgeMica = new("ridge_mica");
        public static readonly ItemId LakePearl = new("lake_pearl");
        public static readonly ItemId BrineGlaze = new("brine_glaze");
        public static readonly ItemId Windglass = new("windglass");
        public static readonly ItemId FrostDye = new("frost_dye");
        public static readonly ItemId LanternPost = new("lantern_post");
        public static readonly ItemId PlantingPeg = new("planting_peg");
        public static readonly ItemId SpringStew = new("spring_stew");
        public static readonly ItemId BerryCordial = new("berry_cordial");
        public static readonly ItemId RouteBoard = new("route_board");
        public static readonly ItemId PondBasket = new("pond_basket");
        public static readonly ItemId NetFloat = new("net_float");
        public static readonly ItemId RoastedCopperroot = new("roasted_copperroot");
        public static readonly ItemId BrushbeanPorridge = new("brushbean_porridge");
        public static readonly ItemId RoastedSquash = new("roasted_squash");
        public static readonly ItemId RoastedTurnip = new("roasted_turnip");
        public static readonly ItemId CookedCap = new("cooked_cap");
        public static readonly ItemId CookedPebblewort = new("cooked_pebblewort");
        public static readonly ItemId DriedKelp = new("dried_kelp");
        public static readonly ItemId DriedBrineLace = new("dried_brine_lace");
        public static readonly ItemId VioletInk = new("violet_ink");
        public static readonly ItemId ScarletDye = new("scarlet_dye");
        public static readonly ItemId CaveDye = new("cave_dye");
        public static readonly ItemId TasselTrim = new("tassel_trim");
        public static readonly ItemId CandleTrim = new("candle_trim");
        public static readonly ItemId PearlInlay = new("pearl_inlay");
        public static readonly ItemId PaintedTile = new("painted_tile");
        public static readonly ItemId GlazedTile = new("glazed_tile");
        public static readonly ItemId WindglassInlay = new("windglass_inlay");
        public static readonly ItemId DriedSaltButtons = new("dried_salt_buttons");
        public static readonly ItemId MirrorInlay = new("mirror_inlay");
        public static readonly ItemId GardenKit = new("garden_kit");

        public static readonly ItemId ReedwoodStriker = new("reedwood_striker");
        public static readonly ItemId BronzeStriker = new("bronze_striker");
        public static readonly ItemId DeepsteelStriker = new("deepsteel_striker");
        public static readonly ItemId ReedwoodGuard = new("reedwood_guard");
        public static readonly ItemId BronzeGuard = new("bronze_guard");
        public static readonly ItemId DeepsteelGuard = new("deepsteel_guard");

        public static readonly ItemId ReedwoodPickaxe       = new("reedwood_pickaxe");
        public static readonly ItemId ReedwoodSpade        = new("reedwood_spade");
        public static readonly ItemId ReedwoodAxe       = new("reedwood_axe");
        public static readonly ItemId ReedwoodSickle       = new("reedwood_sickle");
        public static readonly ItemId ReedwoodMallet       = new("reedwood_mallet");
        public static readonly ItemId ReedwoodKnife       = new("reedwood_knife");
        public static readonly ItemId ReedwoodTiller       = new("reedwood_tiller");

        // ── Tier-2 (Flint) tools ─────────────────────────────────────────────
        public static readonly ItemId FlintPickaxe          = new("flint_pickaxe");
        public static readonly ItemId FlintSpade           = new("flint_spade");
        public static readonly ItemId FlintAxe          = new("flint_axe");
        public static readonly ItemId FlintSickle          = new("flint_sickle");
        public static readonly ItemId FlintMallet          = new("flint_mallet");
        public static readonly ItemId FlintKnife          = new("flint_knife");
        public static readonly ItemId FlintTiller          = new("flint_tiller");

        // ── Consumables ───────────────────────────────────────────────────────
        public static readonly ItemId FieldBandage         = new("field_bandage");
        public static readonly ItemId BerryMash            = new("berry_mash");
        public static readonly ItemId Flatbread            = new("flatbread");
        public static readonly ItemId CookedMorsel         = new("cooked_morsel");
        public static readonly ItemId TrailRation          = new("trail_ration");

        public bool Equals(ItemId other)
        {
            return string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);
        }

        public override bool Equals(object obj)
        {
            return obj is ItemId other && Equals(other);
        }

        public override int GetHashCode()
        {
            return StringComparer.OrdinalIgnoreCase.GetHashCode(Value);
        }

        public override string ToString()
        {
            return IsNone ? "none" : Value;
        }

        public static bool operator ==(ItemId left, ItemId right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(ItemId left, ItemId right)
        {
            return !left.Equals(right);
        }
    }
}
