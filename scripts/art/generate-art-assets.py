#!/usr/bin/env python3
import json
import math
import os
import shutil
import struct
import zlib
from pathlib import Path


ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
BLOCK_SOURCE_DIR = "Assets/Blockiverse/Art/Textures/Blocks/Source"
BLOCK_TEXTURE_SET_ROOT = "Assets/Blockiverse/Art/Textures/Blocks/TextureSets"
BLOCK_TEXTURE_SET_IDS = ("original", "enhanced", "ai_simplified", "ai", "grove")
ITEM_DIR = "Assets/Blockiverse/Art/Textures/Items"
UI_DIR = "Assets/Blockiverse/Art/Sprites/UI"
VFX_DIR = "Assets/Blockiverse/Art/Sprites/VFX"
ATLAS_COLUMNS = 16
# 16x10 = 160 slots for 105 source tiles and two dyed fabrics. Mirrored by BlockVisualAtlas in C#.
#
# COLUMNS IS 16 SO A TILE INDEX IS ITS OWN COORDINATE IN HEX: index = row << 4 | column, so
# 0x63 is row 6, column 3. That is why the indices below are written as hex -- in decimal the
# same tile is 99, which reads as nothing and hides a wrong row.
#
# GROW BY ROWS, NEVER COLUMNS. Appending rows leaves every existing index and every existing
# pixel exactly where it was; changing COLUMNS reflows the whole atlas. Width is fixed at
# 16*48 = 768, so height may reach the importer's 1024 ceiling at 21 rows = 336 slots.
ATLAS_ROWS = 10
TILE_PIXELS = 32
ATLAS_TILE_PADDING_PIXELS = 8
ATLAS_TILE_STRIDE_PIXELS = TILE_PIXELS + ATLAS_TILE_PADDING_PIXELS * 2


BLOCKS = [
    ("meadow_turf", 0x00, (57, 134, 68), (151, 211, 83), "mottled", 11),
    ("loose_loam", 0x01, (105, 69, 44), (166, 111, 67), "grain", 23),
    ("graystone", 0x02, (91, 100, 112), (157, 167, 178), "strata", 37),
    ("branchwood_log", 0x03, (139, 90, 43), (215, 151, 76), "rings", 41),
    ("leafmoss", 0x04, (48, 125, 57), (106, 199, 74), "leaves", 53),
    ("lumen_quartz_cluster", 0x05, (72, 176, 208), (203, 242, 250), "crystal", 67),
    ("embercoal_seam", 0x06, (29, 30, 34), (86, 87, 98), "ore_bands", 71),
    ("rosycopper_bloom", 0x07, (92, 83, 74), (234, 125, 62), "ore_diagonal", 83),
    ("rustcore_ore", 0x08, (82, 87, 90), (215, 203, 176), "ore_cross", 97),
    ("build_table", 0x09, (144, 94, 48), (231, 183, 101), "grid", 101),
    ("glowwick", 0x0A, (61, 82, 49), (255, 191, 51), "glow", 109),
    ("storage_crate", 0x0B, (116, 77, 41), (205, 144, 70), "crate", 127),
    ("worldroot", 0x0C, (32, 35, 42), (89, 94, 105), "deep", 131),
    ("deepmantle", 0x0D, (43, 43, 52), (118, 116, 130), "strata", 137),
    ("dark_slate", 0x0E, (50, 58, 72), (117, 129, 146), "strata", 139),
    ("warm_granite", 0x0F, (118, 91, 76), (194, 151, 122), "speckles", 149),
    ("white_limestone", 0x10, (169, 169, 143), (229, 228, 195), "sediment", 151),
    ("black_basalt", 0x11, (34, 35, 39), (92, 86, 83), "column", 157),
    ("dry_turf", 0x12, (136, 112, 47), (215, 174, 71), "mottled", 163),
    ("snowcap_turf", 0x13, (98, 134, 124), (231, 242, 240), "snow", 167),
    ("rootsoil", 0x14, (72, 53, 37), (138, 93, 54), "roots", 173),
    ("claybed", 0x15, (133, 87, 66), (198, 130, 94), "grain", 179),
    ("river_silt", 0x16, (94, 91, 68), (156, 153, 109), "grain", 181),
    ("pale_sand", 0x17, (185, 169, 113), (238, 221, 157), "grain", 191),
    ("shingle_gravel", 0x18, (91, 88, 84), (158, 154, 147), "pebbles", 193),
    ("snowpack", 0x19, (177, 211, 221), (246, 251, 255), "snow", 197),
    ("frostglass", 0x1A, (78, 154, 184), (183, 232, 246), "glass", 199),
    ("thornbrush", 0x1B, (91, 76, 42), (169, 112, 57), "thorn", 211),
    ("reedgrass", 0x1C, (84, 128, 64), (176, 190, 85), "reeds", 223),
    ("work_plank", 0x1D, (132, 82, 42), (212, 145, 70), "planks", 227),
    ("cutstone_block", 0x1E, (100, 106, 112), (175, 181, 187), "brick", 229),
    ("fired_brick_block", 0x1F, (128, 58, 43), (208, 102, 65), "brick", 233),
    ("clearpane_glass", 0x20, (105, 188, 214), (220, 250, 255), "glass", 239),
    ("mirror_pane", 0x4D, (150, 162, 174), (236, 244, 250), "glass", 761),
    ("surface_pebbles", 0x21, (92, 87, 78), (181, 174, 151), "pebbles", 241),
    ("flinty_shingle", 0x22, (60, 67, 73), (187, 192, 186), "chips", 251),
    ("paletin_thread", 0x23, (79, 84, 89), (213, 196, 155), "ore_threads", 257),
    ("sunmetal_fleck", 0x24, (127, 81, 43), (255, 196, 74), "sparkle", 263),
    ("niterstone_pocket", 0x25, (95, 90, 82), (220, 214, 184), "speckles", 269),
    ("brightsalt_crust", 0x26, (164, 174, 164), (246, 246, 225), "crust", 271),
    ("shellgrit_bed", 0x27, (156, 139, 110), (229, 205, 171), "chips", 277),
    ("resin_knot", 0x28, (110, 72, 39), (230, 143, 50), "rings", 281),
    ("berrybush", 0x29, (50, 112, 54), (203, 56, 91), "berries_cluster", 283),
    ("grain_stalk", 0x2A, (119, 135, 54), (228, 196, 81), "grain_heads", 293),
    ("umbralite_node", 0x2B, (37, 32, 59), (117, 81, 181), "crystal", 307),
    ("staropal_geode", 0x2C, (45, 42, 70), (227, 196, 255), "crystal", 311),
    ("campfire", 0x2D, (112, 68, 42), (255, 132, 43), "flame", 313),
    ("clay_kiln", 0x2E, (120, 73, 56), (218, 124, 78), "kiln", 317),
    ("bellows_forge", 0x2F, (66, 68, 72), (235, 116, 57), "forge", 331),
    ("prep_board", 0x30, (143, 92, 50), (227, 178, 102), "grid", 337),
    ("mend_bench", 0x31, (104, 74, 52), (196, 165, 94), "tools", 347),
    ("lumen_lamp", 0x32, (53, 73, 76), (245, 236, 146), "lamp", 349),
    ("spark_flare", 0x33, (83, 52, 38), (255, 231, 97), "flare", 351),
    ("tended_soil", 0x34, (86, 61, 41), (138, 102, 64), "tilled", 353),
    ("grain_stalk_s1", 0x35, (106, 125, 57), (207, 181, 73), "crop_sprout", 359),
    ("grain_stalk_s2", 0x36, (112, 133, 58), (219, 190, 78), "crop_mid", 367),
    ("berrybush_s1", 0x37, (45, 99, 49), (135, 178, 74), "bush_sprout", 373),
    ("berrybush_s2", 0x38, (48, 109, 52), (185, 54, 86), "bush_mid", 379),
    ("reedgrass_s1", 0x39, (74, 116, 62), (151, 174, 82), "reed_sprout", 383),
    ("sapling", 0x3A, (93, 72, 44), (102, 175, 78), "sapling", 389),
    ("sapling_s1", 0x3B, (95, 74, 45), (113, 184, 82), "sapling_mid", 397),
    ("sapling_s2", 0x3C, (98, 77, 47), (122, 194, 88), "sapling_tall", 401),
    ("grain_stalk_s3", 0x3D, (119, 138, 58), (232, 200, 82), "crop_full", 409),
    ("grain_stalk_s4", 0x3E, (126, 143, 59), (244, 210, 89), "grain_heads", 419),
    ("berrybush_s3", 0x3F, (51, 118, 56), (205, 56, 91), "berries_cluster", 421),
    ("berrybush_s4", 0x40, (52, 124, 58), (219, 63, 98), "berries_cluster", 431),
    ("berrybush_s5", 0x41, (54, 132, 60), (236, 70, 107), "berries_cluster", 433),
    ("reedgrass_s2", 0x42, (80, 126, 64), (168, 186, 86), "reeds", 439),
    ("reedgrass_s3", 0x43, (84, 132, 66), (184, 198, 92), "reeds", 443),
    ("smooth_branchwood", 0x44, (138, 88, 43), (214, 149, 75), "smooth_planks", 449),
    ("reed_basket", 0x45, (126, 93, 48), (214, 178, 93), "basket", 457),
    ("tool_rack", 0x46, (96, 69, 47), (207, 185, 123), "rack", 461),
    ("pantry_jar", 0x47, (119, 81, 62), (224, 169, 111), "jar", 463),
    ("deep_locker", 0x48, (38, 41, 49), (124, 132, 148), "locker", 467),
    ("freshwater", 0x49, (38, 126, 182), (133, 218, 248), "fluid_water", 479),
    ("brine", 0x4A, (34, 111, 151), (164, 226, 226), "fluid_brine", 487),
    ("emberflow", 0x4B, (91, 38, 28), (255, 116, 44), "fluid_ember", 491),
    ("bedroll", 0x4C, (70, 88, 98), (219, 92, 83), "bedroll", 499),
    # Foliage pass: 78 existing slots plus these 19 tiles fill 97 of a 10x10 atlas.
    ("drygrass_tuft", 0x4E, (132, 111, 59), (213, 181, 94), "drygrass", 523),
    ("meadow_tuft", 0x4F, (64, 135, 66), (142, 207, 84), "meadow_grass", 541),
    ("wildflower_cluster", 0x50, (54, 120, 62), (242, 121, 132), "wildflowers", 547),
    ("dune_sage", 0x51, (111, 119, 76), (184, 191, 119), "sage", 557),
    ("salt_reed", 0x52, (86, 137, 111), (184, 216, 177), "salt_reeds", 563),
    ("frost_fern", 0x53, (94, 143, 133), (194, 235, 226), "fern", 569),
    ("windroot_shrub", 0x54, (88, 100, 66), (160, 178, 98), "shrub", 571),
    ("hanging_reed", 0x55, (72, 126, 78), (159, 194, 103), "hanging_reeds", 577),
    ("moss_carpet", 0x56, (54, 114, 58), (122, 178, 79), "moss_carpet", 587),
    ("snow_lichen", 0x57, (154, 181, 164), (235, 246, 231), "snow_lichen", 593),
    ("fallen_leaves", 0x58, (116, 76, 42), (202, 133, 62), "fallen_leaves", 599),
    ("charred_log", 0x59, (45, 43, 42), (106, 82, 61), "charred_wood", 601),
    ("snow_block", 0x5A, (176, 210, 221), (247, 252, 255), "snow", 607),
    ("meadow_turf_side", 0x5B, (105, 70, 45), (122, 184, 72), "meadow_turf_side", 613),
    ("dry_turf_side", 0x5C, (121, 82, 42), (196, 157, 63), "dry_turf_side", 617),
    ("snowcap_turf_side", 0x5D, (82, 94, 86), (235, 247, 245), "snowcap_turf_side", 619),
    ("rootsoil_side", 0x5E, (70, 51, 35), (148, 94, 53), "roots", 631),
    ("branchwood_log_end", 0x5F, (143, 91, 45), (220, 161, 82), "rings", 641),
    ("smooth_branchwood_end", 0x60, (145, 94, 49), (218, 158, 81), "rings", 643),
    ("pond_basket", 0x61, (92, 63, 40), (249, 190, 98), "pond_weave", 647),
    ("wooden_stairs", 0x62, (132, 82, 42), (212, 145, 70), "wood_tread", 653),
    ("cutstone_stairs", 0x63, (100, 106, 112), (175, 181, 187), "stone_tread", 659),
    # 0x64 and 0x65 hold the dyed bed linens.
    ("lantern", 0x66, (151, 72, 36), (254, 193, 94), "copper_case", 661),
    ("everlight_lantern", 0x67, (30, 78, 98), (172, 232, 245), "everlight_case", 673),
    ("lantern_post", 0x68, (102, 60, 31), (215, 148, 75), "hewn_post", 677),
    ("fireplace", 0x69, (54, 51, 52), (143, 132, 113), "hearth_grate", 683),
    ("chimney", 0x6A, (91, 95, 100), (174, 174, 167), "flue_cap", 691),
]

FOLIAGE_TILE_NAMES = frozenset(
    name for name, *_ in BLOCKS
    if name in {
        "leafmoss", "thornbrush", "reedgrass", "reedgrass_s1", "reedgrass_s2", "reedgrass_s3",
        "berrybush", "berrybush_s1", "berrybush_s2", "berrybush_s3", "berrybush_s4", "berrybush_s5",
        "grain_stalk", "grain_stalk_s1", "grain_stalk_s2", "grain_stalk_s3", "grain_stalk_s4",
        "sapling", "sapling_s1", "sapling_s2", "drygrass_tuft", "meadow_tuft", "wildflower_cluster",
        "dune_sage", "salt_reed", "frost_fern", "windroot_shrub", "hanging_reed", "moss_carpet",
        "snow_lichen", "fallen_leaves", "charred_log", "snow_block", "meadow_turf_side", "dry_turf_side",
        "snowcap_turf_side", "rootsoil_side", "branchwood_log_end", "smooth_branchwood_end",
    }
)


BLOCK_SOURCE_ALIASES = [
    ("freshwater_flow", "freshwater", (44, 144, 201), (154, 230, 255), "fluid_water", 503),
    ("brine_flow", "brine", (40, 128, 169), (184, 235, 232), "fluid_brine", 509),
    ("emberflow_flow", "emberflow", (110, 42, 29), (255, 142, 55), "fluid_ember", 521),
]


ITEMS = [
    # Vegetation additions (voxel_biome_vegetation_ruleset §4).
    ("frost_shard", (120, 176, 198), (226, 246, 252), "crystal"),
    ("charred_log", (38, 32, 29), (92, 74, 62), "block"),
    ("snow_block", (198, 214, 224), (245, 250, 253), "block"),
    ("meadow_turf", (57, 134, 68), (151, 211, 83), "block"),
    ("dry_turf", (136, 112, 47), (215, 174, 71), "block"),
    ("snowcap_turf", (98, 134, 124), (231, 242, 240), "block"),
    ("loose_loam", (105, 69, 44), (166, 111, 67), "block"),
    ("rootsoil", (72, 53, 37), (138, 93, 54), "block"),
    ("claybed", (133, 87, 66), (198, 130, 94), "block"),
    ("river_silt", (94, 91, 68), (156, 153, 109), "block"),
    ("pale_sand", (185, 169, 113), (238, 221, 157), "block"),
    ("shingle_gravel", (91, 88, 84), (158, 154, 147), "block"),
    ("graystone", (91, 100, 112), (157, 167, 178), "block"),
    ("dark_slate", (50, 58, 72), (117, 129, 146), "block"),
    ("warm_granite", (118, 91, 76), (194, 151, 122), "block"),
    ("white_limestone", (169, 169, 143), (229, 228, 195), "block"),
    ("black_basalt", (34, 35, 39), (92, 86, 83), "block"),
    ("branchwood_log", (139, 90, 43), (215, 151, 76), "log"),
    ("leafmoss", (48, 125, 57), (106, 199, 74), "leaf"),
    ("thornbrush", (91, 76, 42), (169, 112, 57), "plant"),
    ("work_plank", (132, 82, 42), (212, 145, 70), "block"),
    ("cutstone_block", (100, 106, 112), (175, 181, 187), "block"),
    ("fired_brick", (128, 58, 43), (208, 102, 65), "block"),
    ("clearpane_glass", (105, 188, 214), (220, 250, 255), "shard"),
    ("mirror_pane", (150, 162, 174), (236, 244, 250), "block"),
    ("build_table", (144, 94, 48), (231, 183, 101), "kit"),
    ("glowwick", (61, 82, 49), (255, 191, 51), "torch"),
    ("lantern", (144, 68, 35), (255, 210, 110), "field:lamp"),
    ("everlight_lantern", (22, 75, 100), (154, 243, 255), "field:lamp"),
    ("lantern_oil", (44, 110, 112), (251, 181, 52), "field:oil"),
    ("storage_crate", (116, 77, 41), (205, 144, 70), "kit"),
    ("campfire", (112, 68, 42), (255, 132, 43), "torch"),
    ("clay_kiln", (120, 73, 56), (218, 124, 78), "kit"),
    ("bellows_forge", (66, 68, 72), (235, 116, 57), "kit"),
    ("prep_board", (143, 92, 50), (227, 178, 102), "kit"),
    ("mend_bench", (104, 74, 52), (196, 165, 94), "kit"),
    ("bedroll", (70, 88, 98), (219, 92, 83), "kit"),
    ("surface_pebbles", (92, 87, 78), (181, 174, 151), "nugget"),
    ("flinty_shingle", (60, 67, 73), (187, 192, 186), "shard"),
    ("embercoal", (29, 30, 34), (86, 87, 98), "nugget"),
    ("raw_rosycopper", (118, 76, 48), (241, 135, 70), "nugget"),
    ("raw_paletin", (79, 84, 89), (213, 196, 155), "thread"),
    ("raw_rustcore", (89, 91, 94), (223, 216, 194), "nugget"),
    ("raw_sunmetal", (127, 81, 43), (255, 196, 74), "nugget"),
    ("lumen_crystal", (72, 176, 208), (203, 242, 250), "shard"),
    ("spark_niter", (95, 90, 82), (220, 214, 184), "nugget"),
    ("brightsalt", (164, 174, 164), (246, 246, 225), "nugget"),
    ("shellgrit", (156, 139, 110), (229, 205, 171), "nugget"),
    ("resin_knot", (110, 72, 39), (230, 143, 50), "drop"),
    ("berry_cluster", (50, 112, 54), (203, 56, 91), "berry"),
    ("grain_bundle", (119, 135, 54), (228, 196, 81), "grain"),
    ("reed_fiber", (84, 128, 64), (176, 190, 85), "thread"),
    ("raw_morsel", (126, 63, 58), (226, 129, 112), "drop"),
    ("berry_mash", (88, 42, 83), (210, 67, 129), "berry"),
    ("flatbread", (164, 122, 62), (238, 196, 117), "grain"),
    ("cooked_morsel", (99, 54, 40), (218, 126, 70), "drop"),
    ("trail_ration", (116, 83, 48), (228, 176, 94), "kit"),
    ("raw_umbralite", (37, 32, 59), (117, 81, 181), "shard"),
    ("staropal_shard", (45, 42, 70), (227, 196, 255), "shard"),
    ("reedwood_pickaxe", (113, 76, 48), (195, 217, 210), "pick"),
    ("reedwood_spade", (113, 76, 48), (195, 217, 210), "spade"),
    ("reedwood_axe", (113, 76, 48), (195, 217, 210), "axe"),
    ("reedwood_sickle", (113, 76, 48), (195, 217, 210), "sickle"),
    ("reedwood_mallet", (113, 76, 48), (195, 217, 210), "mallet"),
    ("reedwood_knife", (113, 76, 48), (195, 217, 210), "knife"),
    ("reedwood_tiller", (113, 76, 48), (195, 217, 210), "tiller"),
    ("flint_pickaxe", (70, 75, 80), (220, 221, 204), "pick"),
    ("flint_spade", (70, 75, 80), (220, 221, 204), "spade"),
    ("flint_axe", (70, 75, 80), (220, 221, 204), "axe"),
    ("flint_sickle", (70, 75, 80), (220, 221, 204), "sickle"),
    ("flint_mallet", (70, 75, 80), (220, 221, 204), "mallet"),
    ("flint_knife", (70, 75, 80), (220, 221, 204), "knife"),
    ("flint_tiller", (70, 75, 80), (220, 221, 204), "tiller"),
    ("field_bandage", (216, 205, 178), (236, 84, 91), "bandage"),
    ("reedwood_striker", (153, 89, 51), (239, 195, 107), "striker"),
    ("reedwood_guard", (153, 89, 51), (239, 195, 107), "guard"),
    ("bronze_striker", (177, 84, 45), (99, 225, 175), "striker"),
    ("bronze_guard", (177, 84, 45), (99, 225, 175), "guard"),
    ("deepsteel_striker", (77, 97, 152), (159, 236, 255), "striker"),
    ("deepsteel_guard", (77, 97, 152), (159, 236, 255), "guard"),
    ("garden_compost", (128, 84, 56), (181, 205, 90), "field:soil"),
    ("potters_ochre", (214, 107, 56), (255, 190, 103), "field:soil"),
    ("ridge_mica", (167, 224, 219), (226, 255, 255), "field:facets"),
    ("lake_pearl", (231, 212, 185), (255, 254, 218), "field:pearl"),
    ("brine_glaze", (59, 188, 165), (148, 230, 206), "field:flask"),
    ("windglass", (73, 155, 174), (137, 233, 214), "field:facets"),
    ("frost_dye", (145, 195, 238), (221, 251, 255), "field:flask"),
    ("lantern_post", (138, 80, 41), (235, 167, 79), "field:post"),
    ("fireplace", (123, 65, 47), (163, 165, 168), "block"),
    ("chimney", (91, 95, 100), (174, 174, 167), "block"),
    ("planting_peg", (135, 85, 52), (81, 209, 174), "field:peg"),
    ("spring_stew", (221, 148, 61), (135, 207, 71), "field:stew"),
    ("berry_cordial", (180, 60, 94), (241, 116, 161), "field:flask"),
    ("route_board", (138, 76, 43), (233, 177, 84), "field:board"),
    ("pond_basket", (189, 117, 58), (163, 223, 200), "field:basket"),
    ("net_float", (230, 101, 59), (252, 231, 182), "field:float"),
    ("roasted_copperroot", (188, 78, 39), (252, 166, 67), "field:roots"),
    ("brushbean_porridge", (211, 179, 128), (126, 172, 79), "field:stew"),
    ("roasted_squash", (221, 118, 33), (253, 215, 112), "field:squash"),
    ("roasted_turnip", (185, 110, 93), (255, 228, 173), "field:turnip"),
    ("cooked_cap", (175, 83, 44), (215, 149, 86), "field:mushroom"),
    ("cooked_pebblewort", (151, 103, 68), (211, 119, 54), "field:leaves"),
    ("dried_kelp", (89, 109, 60), (181, 167, 82), "field:ribbons"),
    ("dried_brine_lace", (194, 133, 72), (233, 196, 128), "field:fan"),
    ("violet_ink", (81, 50, 119), (165, 133, 217), "field:flask"),
    ("scarlet_dye", (185, 34, 47), (255, 138, 85), "field:flask"),
    ("cave_dye", (83, 98, 119), (184, 171, 196), "field:flask"),
    ("tassel_trim", (114, 175, 207), (229, 246, 252), "field:fringe"),
    ("candle_trim", (205, 131, 37), (249, 224, 116), "field:fringe"),
    ("pearl_inlay", (83, 141, 145), (255, 236, 207), "field:tile"),
    ("painted_tile", (181, 76, 44), (245, 188, 70), "field:tile"),
    ("glazed_tile", (19, 118, 139), (103, 213, 210), "field:tile"),
    ("windglass_inlay", (35, 89, 125), (132, 255, 229), "field:tile"),
    ("dried_salt_buttons", (216, 126, 76), (255, 187, 133), "field:beads"),
    ("mirror_inlay", (85, 73, 121), (214, 243, 255), "field:tile"),
    ("garden_kit", (153, 82, 49), (88, 171, 106), "field:kit"),
    ("copperroot_seed", (211, 104, 53), (226, 159, 128), "field:seed"),
    ("copperroot", (211, 104, 53), (226, 159, 128), "field:roots"),
    ("brushbean_seed", (106, 156, 67), (161, 192, 137), "field:seed"),
    ("brushbean", (106, 156, 67), (161, 192, 137), "field:beans"),
    ("goldcap_seed", (249, 173, 25), (249, 202, 110), "field:seed"),
    ("goldcap_squash", (249, 173, 25), (249, 202, 110), "field:squash"),
    ("loomflax_seed", (87, 124, 206), (149, 172, 223), "field:seed"),
    ("loomflax", (87, 124, 206), (149, 172, 223), "field:flower"),
    ("rime_turnip_seed", (198, 162, 231), (218, 195, 238), "field:seed"),
    ("rime_turnip", (198, 162, 231), (218, 195, 238), "field:turnip"),
    ("cap_spore_patch", (244, 146, 65), (246, 186, 135), "field:seed"),
    ("deeplamp_cap", (244, 146, 65), (246, 186, 135), "field:mushroom"),
    ("brook_ribbon", (64, 158, 102), (135, 193, 158), "field:cut_ribbons"),
    ("brook_ribbon_reed", (64, 158, 102), (135, 193, 158), "field:ribbons"),
    ("pebblewort", (201, 84, 70), (220, 147, 138), "field:cut_leaves"),
    ("pebblewort_leaves", (201, 84, 70), (220, 147, 138), "field:leaves"),
    ("brine_lace", (229, 165, 55), (237, 197, 129), "field:cut_fan"),
    ("brine_lace_frond", (229, 165, 55), (237, 197, 129), "field:fan"),
    ("tide_kelp", (115, 148, 71), (166, 187, 139), "field:cut_ribbons"),
    ("tide_kelp_blade", (115, 148, 71), (166, 187, 139), "field:ribbons"),
    ("anchor_cress", (172, 219, 83), (202, 231, 146), "field:cut_leaves"),
    ("anchor_cress_clipping", (172, 219, 83), (202, 231, 146), "field:leaves"),
    ("button_lily", (255, 195, 81), (253, 216, 145), "field:cut_lily"),
    ("button_lily_bud", (255, 195, 81), (253, 216, 145), "field:lily"),
    ("bluewater_moss", (44, 190, 166), (122, 213, 198), "field:cut_moss"),
    ("bluewater_moss_mat", (44, 190, 166), (122, 213, 198), "field:moss"),
    ("glassleaf_eelgrass", (134, 212, 205), (178, 226, 222), "field:cut_blades"),
    ("glassleaf_eelgrass_leaf", (134, 212, 205), (178, 226, 222), "field:blades"),
    ("salt_buttons", (255, 169, 121), (253, 200, 170), "field:cut_beads"),
    ("salt_buttons_beads", (255, 169, 121), (253, 200, 170), "field:beads"),
    ("mirror_fan", (177, 200, 217), (205, 219, 230), "field:cut_fan"),
    ("mirror_fan_frond", (177, 200, 217), (205, 219, 230), "field:fan"),
    ("pearlwort", (231, 218, 171), (238, 230, 201), "field:cut_leaves"),
    ("pearlwort_tips", (231, 218, 171), (238, 230, 201), "field:leaves"),
    ("silt_fan", (178, 131, 84), (205, 176, 147), "field:cut_fan"),
    ("silt_fan_clipping", (178, 131, 84), (205, 176, 147), "field:fan"),
    ("coldstream_tassel", (211, 237, 245), (226, 242, 247), "field:cut_fringe"),
    ("coldstream_tassel_trim", (211, 237, 245), (226, 242, 247), "field:fringe"),
    ("inkroot", (146, 68, 178), (186, 137, 205), "field:cut_roots"),
    ("inkroot_stem", (146, 68, 178), (186, 137, 205), "field:roots"),
    ("cave_needle", (61, 133, 91), (133, 177, 151), "field:cut_blades"),
    ("cave_needle_stem", (61, 133, 91), (133, 177, 151), "field:blades"),
    ("crown_bladderweed", (210, 156, 84), (225, 192, 147), "field:cut_pod"),
    ("crown_bladderweed_pod", (210, 156, 84), (225, 192, 147), "field:pod"),
    ("candle_thread", (229, 188, 68), (237, 212, 137), "field:cut_fringe"),
    ("candle_thread_trim", (229, 188, 68), (237, 212, 137), "field:fringe"),
    ("scarlet_brinebrush", (198, 56, 58), (218, 130, 131), "field:cut_spikes"),
    ("scarlet_brinebrush_branch", (198, 56, 58), (218, 130, 131), "field:spikes"),
]


# Retired with the uGUI menus (selected_slot, health_pip, inventory_panel, crafting_panel,
# multiplayer_status_badge). UI Toolkit styles those surfaces from USS tokens and borders rather
# than sprites, so regenerating them only re-created files nothing loaded. Removing them here is
# what stops the next art run from resurrecting them; the .png/.meta pairs were deleted with the
# panels. Re-add an entry here if a Toolkit screen ever wants a real bitmap for one of these.
UI_SPRITES = [
    ("hotbar_frame", 128, 24, (34, 39, 48, 168), (104, 191, 147, 235), "frame"),
    ("settings_panel", 96, 64, (37, 42, 51, 218), (112, 178, 220, 245), "panel"),
    ("feedback_toast", 96, 32, (32, 38, 43, 216), (255, 206, 83, 245), "badge"),
]


VFX_SPRITES = [
    ("block_dust_particle", (139, 121, 96), (222, 206, 170), "dust"),
    ("block_puff_particle", (165, 155, 136), (238, 231, 208), "puff"),
    ("resource_spark_particle", (75, 192, 214), (244, 254, 255), "spark"),
    ("craft_spark_particle", (245, 188, 74), (255, 241, 151), "spark"),
    ("rain_splash_particle", (91, 177, 220), (205, 239, 255), "splash"),
    ("snowflake_particle", (202, 231, 244), (255, 255, 255), "flake"),
    ("fog_wisp_particle", (169, 185, 190), (232, 241, 242), "wisp"),
    ("ember_particle", (238, 96, 39), (255, 216, 80), "ember"),
]


META_GUIDS = {
    # Preserve Unity sprite references across the tool filename migration.
    f"{ITEM_DIR}/bronze_axe.png": "a823859f9a7745f3b1f57f6720cbcafb",
    f"{ITEM_DIR}/bronze_knife.png": "281c16a2471e4fd8becfa90a56054662",
    f"{ITEM_DIR}/bronze_pickaxe.png": "856ba162adf3462ab2618fa71871bca7",
    f"{ITEM_DIR}/deepsteel_axe.png": "f25ec7bb987e43079c600ebbecbb059b",
    f"{ITEM_DIR}/deepsteel_knife.png": "3558b3e9517a4d7a91f5651e9c8151fc",
    f"{ITEM_DIR}/deepsteel_pickaxe.png": "09838f43e81940b9acd047eb1a0d41b7",
    f"{ITEM_DIR}/flint_axe.png": "e0140a15e0140a15e0140a15e0140a15",
    f"{ITEM_DIR}/flint_knife.png": "f14e70c4f14e70c4f14e70c4f14e70c4",
    f"{ITEM_DIR}/flint_pickaxe.png": "274f19a8274f19a8274f19a8274f19a8",
    f"{ITEM_DIR}/ironroot_axe.png": "4c29b42c88f24eb1888a5f73179f35a0",
    f"{ITEM_DIR}/ironroot_knife.png": "bb5c6093681f4b31899d4433a2681cda",
    f"{ITEM_DIR}/ironroot_pickaxe.png": "7dfa7e284ce84290a92b2f60d632ae97",
    f"{ITEM_DIR}/reedwood_axe.png": "b0c1ceafb0c1ceafb0c1ceafb0c1ceaf",
    f"{ITEM_DIR}/reedwood_knife.png": "a19bb47ea19bb47ea19bb47ea19bb47e",
    f"{ITEM_DIR}/reedwood_pickaxe.png": "779add12779add12779add12779add12",
    f"{ITEM_DIR}/rosycopper_axe.png": "2c9a863147f64cf59e922c4c7e247a55",
    f"{ITEM_DIR}/rosycopper_knife.png": "7532a2917b1740e3bf6a45254a41d638",
    f"{ITEM_DIR}/rosycopper_pickaxe.png": "e10214b5dbbe4b8db003fa760b16075f",
    f"{ITEM_DIR}/starforged_axe.png": "618e5b80bd054d338f22a185967d6b72",
    f"{ITEM_DIR}/starforged_knife.png": "412aeea4f4d2415e918fbe7a03a2d063",
    f"{ITEM_DIR}/starforged_pickaxe.png": "721cb92907ee4f2aaa2955b76b369f74",
    "Assets/Blockiverse/Art/Textures/Blocks": "f6658262dc8e4ddfb830252033f0a3c4",
    BLOCK_SOURCE_DIR: "5a7112ded78d4dcdb752cab899a42bd0",
    BLOCK_TEXTURE_SET_ROOT: "cc62f93e8c5d405b90b1a18f9bd0667e",
    ITEM_DIR: "5ffb1d25fb834582a8f9dfe90a1e8f9c",
    "Assets/Blockiverse/Art/Sprites": "6df33f05aaad4bd3842acb84f6e3b257",
    UI_DIR: "8d31bf8a0efa46d0a3f33813b3353db2",
    VFX_DIR: "56d6236dd85e435d97ad2210d6f1af10",
}


def clamp(value):
    return max(0, min(255, int(round(value))))


def hash_pixel(x, y, seed):
    value = seed
    value = (value * 397) ^ x
    value = (value * 397) ^ y
    value ^= value >> 13
    value = (value * 1274126177) & 0xFFFFFFFF
    return value


def mix(a, b, factor):
    return tuple(clamp(a[i] * (1.0 - factor) + b[i] * factor) for i in range(len(a)))


def shade(color, factor):
    return tuple(clamp(channel * factor) for channel in color)


def with_alpha(color, alpha=255):
    return color if len(color) == 4 else color + (alpha,)


def clamp01(value):
    return max(0.0, min(1.0, value))


def block_pixel(base, accent, pattern, seed, x, y):
    h = hash_pixel(x, y, seed)
    last = TILE_PIXELS - 1
    mid = last * 0.5
    nx = x / last
    ny = y / last
    dx = x - mid
    dy = y - mid
    center = math.sqrt(dx * dx + dy * dy)
    if pattern == "hearth_grate":
        # The logs and fire are separate geometry. The grate stays cold when empty.
        u, v = min(x, last - x), min(y, last - y)
        if u in (2, 3) and v in (2, 3):
            return with_alpha((183, 129, 76))
        if min(u, v) < 5:
            bevel = (0.54, 0.15, 0.08, 0.08, 0.0)[min(u, v)]
        else:
            bevel = (0.44, 0.17, 0.05, 0, 0, 0)[(x - 6) % 6]
            if (x - 6) % 6 >= 3:
                return with_alpha(shade(base, .32 + (h % 5) * .05))
        return with_alpha(mix(base, accent, bevel + (h % 7) * .018))
    if pattern == "flue_cap":
        # Opaque soot-black throat surrounded by fitted stones, with recessed
        # mortar joints and a worn bevel at the inner and outer edges.
        u, v = min(x, last - x), min(y, last - y)
        inset = min(u, v)
        if inset >= 8:
            return with_alpha(shade((59, 51, 49), max(.18, .85 - .19 * (inset - 8)) + (h % 4) * .02))
        if (v < 8 and u == 7) or (u < 8 and y in (10, 21)):
            return with_alpha(shade(base, .55))
        stone = hash_pixel(x // 8 if v < 8 else x // 16, y // 8, seed)
        bevel = (.69, .38, .28, .28, .24, .20, .36, .01)[inset]
        return with_alpha(mix(base, accent, bevel + (stone % 5) * .04 + (h % 9) * .017))
    if pattern in ("copper_case", "everlight_case"):
        # The mesh supplies the glazing and emissive core. Rims, hammer marks
        # and rivets stay on the metal, even when the lamp runs out of oil.
        if y in (0, 2, 28, 31):
            return with_alpha(shade(base, 0.60))
        if y in (1, 3, 29, 30):
            return with_alpha(mix(base, accent, 0.78 if y in (1, 29) else 0.38))
        if pattern == "everlight_case":
            if abs(dx) + abs(dy) in (8, 12) or min(abs(dx), abs(dy)) * 4 + max(abs(dx), abs(dy)) < 9:
                return with_alpha(accent)
        elif min(abs(x - 4), abs(x - 27)) + min(abs(y - 6), abs(y - 25)) < 2:
            return with_alpha(accent)
        gleam = max(0, 1 - abs(x + y // 4 - 13) / 8) ** 2
        return with_alpha(mix(base, accent, 0.06 + 0.35 * gleam + (h % 19) / 190))
    cell2 = hash_pixel(x // 2, y // 2, seed + 17)
    cell4 = hash_pixel(x // 4, y // 4, seed + 29)
    edge = 0.80 if x in (0, last) or y in (0, last) else 1.0
    top_light = 1.06 - ny * 0.11
    factor = 0.10 + (h & 31) / 310.0 + (cell4 & 7) / 120.0
    dark = False

    if pattern == "grain":
        factor += 0.28 if (x + (cell4 % 3)) % 7 <= 1 or h % 13 == 0 else 0.0
        dark = h % 17 == 0
    elif pattern == "strata":
        factor += 0.34 if (y + (cell4 % 3)) % 8 <= 1 or h % 19 == 0 else 0.0
        dark = (y + cell2) % 11 == 0
    elif pattern == "rings":
        factor += 0.34 if int(center / 2.0) % 4 <= 1 else 0.0
        dark = abs(center - 10.0) < 1.0 or h % 31 == 0
    elif pattern == "leaves":
        factor += 0.42 if h % 5 <= 1 or cell2 % 11 <= 2 else 0.0
        dark = h % 13 == 0
    elif pattern == "crystal":
        factor += 0.48 if abs(x - y) <= 1 or abs((last - x) - y) <= 1 or h % 17 == 0 else 0.0
        dark = h % 23 == 0
    elif pattern == "veins":
        factor += 0.50 if abs(math.sin((x + y + seed) * 0.25) * 7 + (x - mid)) < 1.7 or h % 29 == 0 else 0.0
    elif pattern == "ore_bands":
        factor += 0.42 if y % 9 in (2, 3, 4) or h % 37 == 0 else 0.0
        dark = h % 11 == 0
    elif pattern == "ore_diagonal":
        factor += 0.46 if (x + y + cell4 % 4) % 11 <= 2 or h % 31 == 0 else 0.0
    elif pattern == "ore_cross":
        factor += 0.48 if abs(x - y) <= 2 or abs((last - x) - y) <= 2 or h % 41 == 0 else 0.0
    elif pattern == "ore_threads":
        factor += 0.52 if abs(math.sin((x + y) * 0.33) * 7 + (x - mid)) < 1.8 or h % 43 == 0 else 0.0
    elif pattern == "grid":
        factor += 0.35 if x % 10 <= 1 or y % 10 <= 1 else 0.0
        dark = x % 10 == 0 or y % 10 == 0
    elif pattern == "glow":
        factor += 0.62 if center < TILE_PIXELS * 0.28 or h % 23 == 0 else 0.0
        top_light = 1.12
    elif pattern == "crate":
        factor += 0.38 if x < 4 or y < 4 or x > last - 4 or y > last - 4 or abs(x - y) <= 1 or abs(x + y - last) <= 1 else 0.0
        dark = x in (4, last - 4) or y in (4, last - 4)
    elif pattern == "deep":
        factor += 0.25 if y > TILE_PIXELS * 0.66 or h % 29 == 0 else 0.0
        dark = h % 7 == 0
    elif pattern == "speckles":
        factor += 0.38 if h % 6 == 0 or cell2 % 17 == 0 else 0.0
        dark = h % 10 == 0
    elif pattern == "sediment":
        factor += 0.30 if (y + cell4 % 4) % 9 <= 1 or h % 23 == 0 else 0.0
    elif pattern == "column":
        factor += 0.32 if x % 8 <= 1 or (y + h) % 31 == 0 else 0.0
        dark = x % 8 == 0
    elif pattern == "snow":
        factor += 0.55 if y < TILE_PIXELS * 0.30 or h % 11 <= 1 else 0.0
        dark = cell4 % 19 == 0
    elif pattern in ("meadow_turf_side", "dry_turf_side", "snowcap_turf_side"):
        fringe = {"meadow_turf_side": 6, "dry_turf_side": 4, "snowcap_turf_side": 9}[pattern]
        factor += 0.70 if y < fringe and (y < fringe - 2 or h % 4 != 0) else (0.22 if h % 9 == 0 else 0.0)
        dark = y == fringe or h % 13 == 0
    elif pattern == "moss_carpet":
        factor += 0.52 if (x // 4 + y // 3 + h) % 4 == 0 else 0.18
        dark = h % 17 == 0
    elif pattern == "snow_lichen":
        factor += 0.56 if h % 5 <= 1 or (x + y) % 9 <= 1 else 0.0
    elif pattern == "fallen_leaves":
        leaf = (x + 2 * y + h) % 13 <= 3 or (2 * x - y + h) % 17 <= 2
        factor += 0.58 if leaf else 0.12
        dark = leaf and h % 4 == 0
    elif pattern == "charred_wood":
        factor += 0.46 if y % 8 <= 1 or h % 11 == 0 else 0.0
        dark = y % 8 == 0 or h % 5 == 0
    elif pattern == "roots":
        factor += 0.42 if (x + y + h) % 13 <= 2 or abs(math.sin(y * 0.34 + seed) * 7 + dx) < 1.6 else 0.0
        dark = h % 9 == 0
    elif pattern == "pebbles":
        factor += 0.44 if (x // 4 + y // 3 + h) % 5 == 0 else 0.0
        dark = h % 8 == 0
    elif pattern == "glass":
        factor += 0.50 if abs(x - y) <= 1 or abs(x + y - last) <= 1 or x in (4, last - 4) or y in (4, last - 4) else 0.0
        edge = 0.92
    elif pattern == "thorn":
        factor += 0.40 if abs(math.sin(y * 0.42 + seed) * 9 + dx) < 1.7 or (x + y) % 13 <= 1 else 0.0
        dark = h % 6 == 0
    elif pattern == "reeds":
        factor += 0.42 if x % 6 <= 1 or abs(math.sin(y * 0.27 + x) * 5) < 1.1 else 0.0
        dark = x % 6 == 0
    elif pattern == "planks":
        factor += 0.32 if y % 10 <= 1 or h % 19 == 0 else 0.0
        dark = y % 10 == 0 or x % 15 == 0
    elif pattern == "hewn_post":
        # Long grain bends around a small knot in the upright. The iron bands
        # and stone foot are individual mesh parts and use their own tiles.
        knot = (x - 11) ** 2 * 4 + (y - 19) ** 2
        grain = x + (2 if knot < 36 else 1 if knot < 100 else 0)
        factor += (hash_pixel(grain, 0, seed) % 11) / 42.0
        if x in (1, last - 1) or 20 <= knot <= 36:
            factor += 0.28
        dark = x in (0, last) or knot < 12 or (grain % 7 == 0 and cell4 % 4 != 0)
    elif pattern == "wood_tread":
        # One board per quarter-block tread, with a worn edge and two inset pegs.
        factor += 0.42 if y % 8 == 1 else 0.12 if (x // 6 + y) % 3 == 0 else 0.0
        dark = y % 8 == 0 or (x in (3, 28) and y % 8 == 4)
    elif pattern == "stone_tread":
        joint = (x + (y // 8 % 2) * 16) % 32
        factor += 0.40 if y % 8 == 1 or joint == 1 else 0.12 if cell2 % 5 == 0 else 0.0
        dark = y % 8 == 0 or joint == 0
    elif pattern == "smooth_planks":
        factor += 0.26 if y % 12 <= 1 or h % 23 == 0 else 0.0
        dark = y % 12 == 0
    elif pattern == "brick":
        mortar = y % 10 <= 1 or (x % 16 <= 1 if (y // 10) % 2 == 0 else (x + 8) % 16 <= 1)
        factor += 0.35 if mortar or h % 29 == 0 else 0.0
        dark = mortar
    elif pattern == "chips":
        factor += 0.42 if abs(x - y) < 2 or h % 10 == 0 else 0.0
        dark = h % 12 == 0
    elif pattern == "sparkle":
        factor += 0.62 if abs(x - y) <= 1 or abs(x + y - last) <= 1 or h % 17 == 0 else 0.0
    elif pattern == "crust":
        factor += 0.50 if y < 6 or x < 4 or h % 13 <= 1 else 0.0
        dark = h % 17 == 0
    elif pattern == "berries":
        factor += 0.44 if h % 8 <= 2 else 0.0
    elif pattern == "berries_cluster":
        berry_centers = ((8, 9), (20, 8), (14, 18), (24, 23), (6, 24), (17, 26))
        factor += 0.58 if any((x - cx) * (x - cx) + (y - cy) * (y - cy) <= 8 for cx, cy in berry_centers) else (0.25 if h % 5 <= 1 else 0.0)
        dark = h % 12 == 0
    elif pattern == "grain_heads":
        factor += 0.58 if x % 7 in (2, 3) or ((x + y) % 7 == 0 and 5 <= y <= 22) else 0.0
    elif pattern in ("crop_sprout", "crop_mid", "crop_full"):
        growth = {"crop_sprout": 0.45, "crop_mid": 0.65, "crop_full": 0.85}[pattern]
        factor += 0.48 if y > TILE_PIXELS * (1.0 - growth) and (x % 7 <= 1 or h % 11 == 0) else 0.0
        dark = y > TILE_PIXELS * 0.82 and h % 9 == 0
    elif pattern in ("bush_sprout", "bush_mid"):
        factor += 0.46 if center < TILE_PIXELS * (0.22 if pattern == "bush_sprout" else 0.34) or h % 7 <= 1 else 0.0
        dark = h % 11 == 0
    elif pattern == "reed_sprout":
        factor += 0.42 if x % 9 <= 1 and y > TILE_PIXELS * 0.38 else 0.0
    elif pattern in ("sapling", "sapling_mid", "sapling_tall"):
        height = {"sapling": 0.55, "sapling_mid": 0.70, "sapling_tall": 0.86}[pattern]
        trunk = abs(dx) < 2.2 and y > TILE_PIXELS * (1.0 - height)
        leaves = center < TILE_PIXELS * (0.18 if pattern == "sapling" else 0.24) and y < TILE_PIXELS * 0.55
        factor += 0.52 if trunk or leaves or h % 17 == 0 else 0.0
        dark = trunk and h % 4 == 0
    elif pattern == "flame":
        flame = abs(dx) < (12.0 * (1.0 - ny)) + 2.0 and y < TILE_PIXELS * 0.82
        factor += 0.64 if flame or h % 23 == 0 else 0.0
        top_light = 1.15
        dark = y > TILE_PIXELS * 0.78
    elif pattern == "lamp":
        glass = center < TILE_PIXELS * 0.30 or (abs(dx) < 8 and abs(dy) < 12)
        factor += 0.66 if glass or h % 31 == 0 else 0.0
        top_light = 1.12
        dark = x < 4 or x > last - 4 or y < 4 or y > last - 4
    elif pattern == "flare":
        factor += 0.70 if abs(dx) < 4 or abs(dy) < 4 or abs(x - y) <= 2 or abs(x + y - last) <= 2 else 0.0
        top_light = 1.18
    elif pattern == "kiln":
        factor += 0.36 if y % 9 <= 1 or x in (4, last - 4) or center < 7 else 0.0
        dark = center < 5 or h % 13 == 0
    elif pattern == "forge":
        factor += 0.48 if center < 8 or x in (4, last - 4) or y in (6, last - 6) else 0.0
        dark = h % 7 == 0
    elif pattern == "tools":
        factor += 0.44 if abs(x - y) < 2 or abs((last - x) - y) < 2 or h % 29 == 0 else 0.0
        dark = h % 11 == 0
    elif pattern == "tilled":
        factor += 0.30 if x % 8 <= 2 or h % 17 == 0 else 0.0
        dark = x % 8 == 0 or h % 10 == 0
    elif pattern == "pond_weave":
        # Split willow over dark uprights with a lighter binding at the rim.
        braid = (x + (y // 5 % 2) * 4) % 8
        factor += .42 if braid in (1, 2, 3) or y < 3 or y > last - 4 else .18
        dark = (y % 5 == 0 and braid not in (0, 1)) or braid == 7
    elif pattern == "basket":
        factor += 0.38 if (x + y) % 8 <= 2 or (x - y) % 8 <= 2 else 0.0
        dark = x % 8 == 0 or y % 8 == 0
    elif pattern == "rack":
        factor += 0.42 if x in (5, 6, last - 6, last - 5) or y in (8, last - 8) or abs(x - y) <= 1 else 0.0
        dark = h % 8 == 0
    elif pattern == "jar":
        jar = (dx * dx) / 130.0 + (dy * dy) / 180.0 < 1.0
        factor += 0.50 if jar or abs(dx) < 2 else 0.0
        dark = jar and (x < mid or y > mid) and h % 5 == 0
    elif pattern == "locker":
        factor += 0.38 if x < 4 or x > last - 4 or y < 4 or y > last - 4 or x == int(mid) or h % 23 == 0 else 0.0
        dark = x in (4, int(mid), last - 4) or y in (4, last - 4)
    elif pattern == "fluid_water":
        wave = abs(math.sin((x + seed) * 0.34) * 4 + math.sin(y * 0.29) * 3) < 1.6
        factor += 0.52 if wave or h % 17 == 0 else 0.0
        edge = 0.94
    elif pattern == "fluid_brine":
        wave = abs(math.sin((x + y + seed) * 0.24) * 5) < 1.3
        factor += 0.48 if wave or h % 19 == 0 else 0.0
        dark = h % 9 == 0
        edge = 0.94
    elif pattern == "fluid_ember":
        vein = abs(math.sin((x + seed) * 0.30) * 8 + math.cos(y * 0.37) * 5) < 2.0
        factor += 0.68 if vein or h % 11 == 0 else 0.0
        dark = not vein and h % 4 == 0
        top_light = 1.20
    elif pattern == "bedroll":
        factor += 0.40 if x % 9 <= 1 or y % 12 <= 1 or h % 19 == 0 else 0.0
        dark = x < 5 or x > last - 5 or y < 5 or y > last - 5
    else:
        factor += 0.28 if h % 7 <= 1 else 0.0

    color = mix(base, accent, clamp01(factor))
    if dark:
        color = shade(color, 0.76)
    if h % 47 == 0:
        color = mix(color, accent, 0.35)
    return with_alpha(shade(color, edge * top_light), 255)


ALPHA_FOLIAGE_PATTERNS = {
    "leaves", "thorn", "reeds", "berries_cluster", "grain_heads", "crop_sprout",
    "crop_mid", "crop_full", "bush_sprout", "bush_mid", "reed_sprout", "sapling",
    "sapling_mid", "sapling_tall", "drygrass", "meadow_grass", "wildflowers", "sage",
    "salt_reeds", "fern", "shrub", "hanging_reeds",
}


def grass_blade_mask(pattern, seed, x, y):
    """Clustered hard-edge blades; y grows down from the pointed tips to the root."""
    if pattern == "meadow_grass":
        # Pairs and short gaps make clumps rather than an evenly spaced picket fence.
        bases = (1, 3, 6, 7, 12, 14, 15, 20, 21, 25, 28, 30)
        minimum_height, height_range = 12, 13
    else:
        # Dry tufts are visibly sparser and lower, with a few stubborn tall blades.
        bases = (2, 5, 6, 11, 15, 19, 20, 25, 29)
        minimum_height, height_range = 9, 14

    for index, base_x in enumerate(bases):
        value = hash_pixel(index, seed, 701 + len(pattern))
        height = minimum_height + value % height_range
        rise = TILE_PIXELS - 1 - y
        if rise < 0 or rise > height:
            continue

        lean = (value // 7) % 5 - 2
        centre = base_x + round(lean * rise / float(height))
        # Broad lower blades taper to a one-pixel irregular tip.
        width = 1 if rise < height * 0.38 and value % 3 == 0 else 0
        if rise >= height - 2:
            width = 0
        if abs(x - centre) <= width:
            return True
    return False


def foliage_mask(pattern, seed, x, y):
    """Returns hard alpha coverage for cutout/cross foliage (never partial alpha)."""
    dx = x - 15.5
    h = hash_pixel(x, y, seed)
    if pattern == "leaves":
        # Leafmoss is a CutoutCube: this tile is a BLOCK FACE, not a billboard silhouette, so it
        # must cover its whole square. The previous form was an ellipse inscribed in the tile
        # (dx*dx/240 + (y-15)^2/205 < 1), which made all four corners fully transparent — on a
        # six-faced block that reads as sky showing through the corner of every face.
        #
        # Lacy comes from INTERIOR holes, never from an outline. Holes are punched per 2x2 cell
        # rather than per pixel: single-pixel holes average away into a grey fringe at the first
        # mip and stop reading as holes at distance.
        cell = hash_pixel(x // 2, y // 2, seed + 17)
        # Denser along the tile border so neighbouring leaf blocks read as one canopy mass
        # instead of a visible grid of separate tiles.
        border = x < 3 or x > TILE_PIXELS - 4 or y < 3 or y > TILE_PIXELS - 4
        return cell % 8 > (0 if border else 1)
    if pattern in ("berries_cluster", "bush_sprout", "bush_mid", "shrub"):
        # Base-heavy and ragged. The previous form was a literal circle centred at (15.5, 17),
        # which read as a drawn ball rather than foliage — the same "why is it round" the leaf
        # ellipse caused, just on a cross-quad instead of a block face.
        top = {"bush_sprout": 17, "bush_mid": 11, "shrub": 7}.get(pattern, 8)
        if y < top:
            return False
        half = min(4.0 + (y - top) * 0.62, 14.0)
        ragged = (hash_pixel(x // 3, y // 3, seed + 5) % 5) - 1
        return abs(dx) <= half + ragged and h % 9 > 1
    if pattern in ("sapling", "sapling_mid", "sapling_tall"):
        height = {"sapling": 16, "sapling_mid": 21, "sapling_tall": 27}[pattern]
        trunk = abs(dx) <= 1 and y >= 31 - height
        canopy = y < 21 and abs(dx) < (8 - y * 0.18) and y >= 5 and h % 5 > 0
        return trunk or canopy
    if pattern == "fern":
        # Fronds that arch UP and OUTWARD from a base, each carrying leaflets.
        #
        # The previous mask was a vertical stem plus two straight diagonals spreading downward,
        # which on a cross-quad reads as a four-legged spider rather than a plant -- a player
        # looking at a frost fern in the headset asked what it was supposed to be.
        if y < 3:
            return False
        base_y = 31
        # (direction, lean, height) per frond: a tall centre, a tall pair, a short outer pair.
        for k, (side, lean, height) in enumerate(
                ((0, 0.0, 27), (-1, 1.0, 23), (1, 0.95, 22), (-1, 1.9, 16), (1, 1.85, 15))):
            span = base_y - y
            if span < 0 or span > height:
                continue
            t = span / float(height)                      # 0 at the base, 1 at the tip
            rachis_x = 15.5 + side * lean * (t ** 1.3) * 11.0
            d = abs(x - rachis_x)
            if d <= 0.9:
                return True                                # the frond's spine
            # Leaflets: perpendicular ticks, longest low on the frond and tapering to the tip.
            leaflet = (1.0 - t) * 4.2 + 0.8
            if d <= leaflet and (span + k * 2) % 3 == 0:
                return True
        return False

    if pattern == "wildflowers":
        stem = abs(dx) <= 1 and y >= 13
        frond = y >= 8 and abs(abs(dx) - (y - 8) * 0.34) <= 1.2
        flower = y < 14 and ((x - 9) ** 2 + (y - 10) ** 2 < 8 or (x - 22) ** 2 + (y - 8) ** 2 < 8)
        return stem or frond or flower
    if pattern == "hanging_reeds":
        return y <= 25 and (abs(dx + 6 - math.sin(y * .35) * 2) <= 1 or abs(dx - 4 - math.sin(y * .31) * 2) <= 1)
    if pattern == "sage":
        return y >= 9 and (abs(dx + (y - 20) * .22) <= 1 or abs(dx - (y - 20) * .18) <= 1 or (y > 18 and abs(dx) < 10 and h % 5 == 0))
    if pattern == "thorn":
        return y >= 5 and (abs(dx + math.sin(y * .6) * 5) <= 1 or abs(dx - math.sin(y * .5) * 4) <= 1)
    if pattern in ("drygrass", "meadow_grass"):
        return grass_blade_mask(pattern, seed, x, y)
    if pattern in ("grain_heads", "crop_sprout", "crop_mid", "crop_full", "reed_sprout", "reeds", "salt_reeds"):
        density = 6
        start = {"crop_sprout": 20, "crop_mid": 13, "crop_full": 6, "reed_sprout": 18}.get(pattern, 4)
        blade = (x + seed) % density <= 1 and y >= start - (x % 3)
        head = pattern in ("grain_heads", "crop_full") and y < 13 and x % 7 in (2, 3)
        return blade or head
    return False


def make_block_tile(block):
    _, _, base, accent, pattern, seed = block
    tile = [[block_pixel(base, accent, pattern, seed, x, y) for x in range(TILE_PIXELS)] for y in range(TILE_PIXELS)]
    if pattern in ALPHA_FOLIAGE_PATTERNS:
        for y in range(TILE_PIXELS):
            for x in range(TILE_PIXELS):
                if not foliage_mask(pattern, seed, x, y):
                    tile[y][x] = (0, 0, 0, 0)
    return tile


def atlas_width():
    return ATLAS_COLUMNS * ATLAS_TILE_STRIDE_PIXELS


def atlas_height():
    return ATLAS_ROWS * ATLAS_TILE_STRIDE_PIXELS


def empty_image(width, height, color=(0, 0, 0, 0)):
    return [[color for _ in range(width)] for _ in range(height)]


def field_gear_icon(base, accent, shape):
    # A gem-set gauntlet and a short mantle. Work on a half-resolution pixel grid
    # to keep the facets legible on the hotbar and in the held silhouette.
    image = empty_image(64, 64)
    ink = (35, 31, 40)
    shadow = tuple(int(v * 0.58) for v in base)
    highlight = tuple((v + 232) // 2 for v in base)
    glint = (255, 244, 205)

    def pixel(x, y, color):
        for j in (2 * y, 2 * y + 1):
            for i in (2 * x, 2 * x + 1):
                image[j][i] = with_alpha(color, 255)

    def shape_at(x, y):
        if shape == "guard":
            side = min(x, 31 - x)
            if 4 <= y <= 12 and max(3, 10 - y) <= side <= 11 + (y - 4) // 2:
                return True
            return 10 <= y <= 26 and side >= min(7, y - 6) and y <= 24 + (side - 7) // 3
        if 5 <= y <= 12 and 9 <= x <= 24:
            return y >= (6, 4, 5, 7)[(x - 9) // 4]
        return ((12 <= y <= 21 and 9 <= x <= 24 - (y - 12) // 3)
                or (12 <= y <= 19 and 5 + (y - 12) // 2 <= x <= 11)
                or (21 <= y <= 26 and 9 <= x <= 22))

    for y in range(2, 30):
        for x in range(2, 30):
            if not shape_at(x, y):
                if any(shape_at(x + i, y + j) for i, j in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                    pixel(x, y, ink)
                continue
            color = base if x <= 16 else shadow
            if shape == "guard":
                side = min(x, 31 - x)
                if y < 13:
                    color = highlight if x <= 16 else base
                if y == 11 + side // 4 or y == 23 + (side - 7) // 3:
                    color = accent
                elif y in (19, 20) or (y < 10 and side == 11 + (y - 4) // 2):
                    color = shadow
            else:
                if y <= 11:
                    color = shadow if x % 4 == 0 else highlight if y < 8 or x % 4 == 1 else base
                if y in (11, 22, 25):
                    color = accent
                if x < 10 and y <= 18:
                    color = highlight
            if not shape_at(x, y - 1) or not shape_at(x - 1, y):
                color = highlight
            distance = abs(x - 16) + abs(y - 15)
            if distance == 4:
                color = ink
            elif distance < 4:
                color = glint if x + y <= 29 else accent
            pixel(x, y, color)
    return image


def make_item_icon(item):
    _, base, accent, shape = item
    if shape.startswith("field:"):
        from living_icons import draw
        return draw(item[0], base, accent, shape[6:])
    if shape in ("guard", "striker"):
        return field_gear_icon(base, accent, shape)
    image = empty_image(64, 64)
    for y in range(64):
        for x in range(64):
            dx = x - 31.5
            dy = y - 31.5
            h = hash_pixel(x, y, len(shape) * 31)
            color = None

            if shape == "log":
                if 12 <= x <= 51 and 20 <= y <= 43:
                    color = accent if x % 9 in (0, 1) or h % 17 == 0 else base
            elif shape == "shard":
                if abs(dx * 0.6 + dy * 0.95) < 22 and 12 < y < 53 and 13 < x < 51:
                    color = accent if x == y or h % 11 == 0 else base
            elif shape == "nugget":
                if (dx * dx) / 380 + (dy * dy) / 260 < 1:
                    color = accent if h % 7 <= 2 else base
            elif shape == "kit":
                if 15 <= x <= 49 and 16 <= y <= 48:
                    color = accent if x in range(15, 20) or y in range(16, 21) or h % 23 == 0 else base
            elif shape == "block":
                if 14 <= x <= 49 and 14 <= y <= 49:
                    edge = x in (14, 15, 48, 49) or y in (14, 15, 48, 49)
                    color = accent if edge or h % 11 == 0 else base
            elif shape == "leaf":
                if (dx * dx) / 520 + (dy * dy) / 360 < 1:
                    color = accent if h % 5 <= 1 else base
            elif shape == "plant":
                if abs(dx) < 5 and 13 < y < 53:
                    color = base
                elif abs(dx + dy * 0.3) < 4 and 18 < y < 54:
                    color = accent
                elif abs(dx - dy * 0.3) < 4 and 18 < y < 54:
                    color = accent
            elif shape == "torch":
                if 28 <= x <= 36 and 23 < y < 55:
                    color = base
                elif (dx * dx) / 115 + ((y - 20) * (y - 20)) / 180 < 1:
                    color = accent
            elif shape == "thread":
                if abs(math.sin((x + y) * 0.18) * 12 + dx) < 4 and 14 < y < 52:
                    color = accent
            elif shape == "drop":
                if (dx * dx) / 260 + ((y - 35) * (y - 35)) / 380 < 1 and y > 13:
                    color = accent if h % 4 else base
            elif shape == "berry":
                if (dx * dx + dy * dy) < 290 or ((x - 22) ** 2 + (y - 24) ** 2) < 90 or ((x - 42) ** 2 + (y - 40) ** 2) < 100:
                    color = accent if h % 3 else base
            elif shape == "grain":
                if 29 <= x <= 34 and 14 < y < 55:
                    color = base
                elif abs(dx) < 12 and 12 < y < 38 and h % 3 == 0:
                    color = accent
            elif shape == "tool":
                if abs(dx + dy * 0.45) < 5 and -20 < dy < 18:
                    color = accent
                elif abs(dx - 12) < 4 and 12 < y < 50:
                    color = base
            elif shape == "pick":
                if 13 <= y <= 21 and 10 <= x <= 53 and abs(y - 17) + abs(x - 32) < 30:
                    color = accent
                elif abs(dx) < 4 and 18 < y < 52:
                    color = base
            elif shape == "spade":
                if (dx * dx) / 100 + ((y - 22) * (y - 22)) / 120 < 1:
                    color = accent
                elif abs(dx) < 4 and 28 < y < 54:
                    color = base
            elif shape == "axe":
                if 15 <= y <= 28 and 18 <= x <= 47 and abs(x - 29) + abs(y - 21) < 23:
                    color = accent
                elif abs(dx - 6) < 4 and 20 < y < 54:
                    color = base
            elif shape == "sickle":
                if 13 < y < 43 and 12 < x < 50 and abs(math.sqrt((x - 34) ** 2 + (y - 28) ** 2) - 17) < 4:
                    color = accent
                elif abs(dx - 7) < 4 and 30 < y < 55:
                    color = base
            elif shape == "mallet":
                if 14 <= y <= 27 and 12 <= x <= 51:
                    color = accent
                elif abs(dx) < 4 and 26 < y < 55:
                    color = base
            elif shape == "knife":
                if abs(dx + dy * 0.25) < 4 and 12 < y < 49:
                    color = accent
                elif 35 <= x <= 42 and 37 <= y <= 55:
                    color = base
            elif shape == "tiller":
                if abs(dx) < 4 and 14 < y < 55:
                    color = base
                elif y in range(16, 23) and 14 <= x <= 50 and x % 9 < 5:
                    color = accent
            elif shape == "bandage":
                if 14 <= x <= 50 and 24 <= y <= 40:
                    color = base
                if 28 <= x <= 36 and 18 <= y <= 46:
                    color = accent

            if color is not None:
                image[y][x] = with_alpha(color, 255)
    return image


def make_vfx_sprite(sprite):
    _, base, accent, shape = sprite
    image = empty_image(32, 32)
    for y in range(32):
        for x in range(32):
            dx = x - 15.5
            dy = y - 15.5
            distance = math.sqrt(dx * dx + dy * dy)
            h = hash_pixel(x, y, len(shape) * 43)
            color = None
            alpha = 0

            if shape == "dust" and distance < 12 and h % 4 <= 1:
                color = base if h % 3 else accent
                alpha = 180
            elif shape == "puff" and distance < 13:
                color = mix(base, accent, max(0.0, 1.0 - distance / 13.0))
                alpha = clamp(150 * (1.0 - distance / 13.0))
            elif shape == "spark" and (abs(dx) < 2 or abs(dy) < 2 or abs(dx - dy) < 2 or abs(dx + dy) < 2) and distance < 13:
                color = accent if distance < 5 else base
                alpha = 220
            elif shape == "splash" and (abs(dy + 5) < 2 or abs(dx) < 3 or h % 13 == 0) and distance < 13:
                color = accent
                alpha = 170
            elif shape == "flake" and (abs(dx) < 1.5 or abs(dy) < 1.5 or abs(dx - dy) < 1.5 or abs(dx + dy) < 1.5) and distance < 11:
                color = accent
                alpha = 210
            elif shape == "wisp" and abs(math.sin(x * 0.26) * 8 + dy) < 4 and 3 < x < 29:
                color = mix(base, accent, x / 31.0)
                alpha = 95
            elif shape == "ember" and distance < 8:
                color = accent if distance < 3 else base
                alpha = clamp(230 * (1.0 - distance / 8.0))

            if color is not None:
                image[y][x] = with_alpha(color, alpha)
    return image


def make_ui_sprite(sprite):
    _, width, height, fill, accent, shape = sprite
    image = empty_image(width, height)
    for y in range(height):
        for x in range(width):
            border = x in (0, width - 1) or y in (0, height - 1)
            inner_border = x in (1, width - 2) or y in (1, height - 2)

            if shape == "pip":
                dx = (x - width / 2) / (width / 2)
                dy = (y - height / 2) / (height / 2)
                if dx * dx + dy * dy < 0.72:
                    image[y][x] = accent if y < height * 0.7 else shade(accent[:3], 0.75) + (accent[3],)
            elif border or inner_border:
                image[y][x] = accent
            elif 2 <= x <= width - 3 and 2 <= y <= height - 3:
                image[y][x] = fill

            if shape == "selected" and 4 <= x <= width - 5 and 4 <= y <= height - 5:
                image[y][x] = (255, 222, 119, 80)
            elif shape == "badge" and 7 <= x <= 15 and 6 <= y <= 13:
                image[y][x] = accent
    return image


def png_bytes(image):
    height = len(image)
    width = len(image[0])
    raw = bytearray()

    for row in image:
        raw.append(0)
        for pixel in row:
            raw.extend(pixel)

    def chunk(kind, data):
        payload = kind + data
        return struct.pack(">I", len(data)) + payload + struct.pack(">I", zlib.crc32(payload) & 0xFFFFFFFF)

    signature = b"\x89PNG\r\n\x1a\n"
    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    return signature + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b"")


def paeth(a, b, c):
    p = a + b - c
    pa = abs(p - a)
    pb = abs(p - b)
    pc = abs(p - c)
    if pa <= pb and pa <= pc:
        return a
    if pb <= pc:
        return b
    return c


def read_rgba_png(relative_path):
    path = os.path.join(ROOT, relative_path)
    data = Path(path).read_bytes()
    if not data.startswith(b"\x89PNG\r\n\x1a\n"):
        raise ValueError(f"Not a PNG: {relative_path}")

    offset = 8
    width = height = bit_depth = color_type = None
    idat = bytearray()
    while offset < len(data):
        length = int.from_bytes(data[offset : offset + 4], "big")
        tag = data[offset + 4 : offset + 8]
        payload = data[offset + 8 : offset + 8 + length]
        offset += 12 + length

        if tag == b"IHDR":
            width = int.from_bytes(payload[0:4], "big")
            height = int.from_bytes(payload[4:8], "big")
            bit_depth = payload[8]
            color_type = payload[9]
            if payload[12] != 0:
                raise ValueError(f"Interlaced PNG is not supported: {relative_path}")
        elif tag == b"IDAT":
            idat.extend(payload)
        elif tag == b"IEND":
            break

    if width is None or height is None or bit_depth != 8 or color_type not in (2, 6):
        raise ValueError(f"Unsupported PNG format: {relative_path}")

    channels = 4 if color_type == 6 else 3
    stride = width * channels
    raw = zlib.decompress(bytes(idat))
    rows = []
    cursor = 0
    previous = bytearray(stride)

    for _ in range(height):
        filter_type = raw[cursor]
        cursor += 1
        row = bytearray(raw[cursor : cursor + stride])
        cursor += stride

        for i in range(stride):
            left = row[i - channels] if i >= channels else 0
            up = previous[i]
            up_left = previous[i - channels] if i >= channels else 0

            if filter_type == 1:
                row[i] = (row[i] + left) & 0xFF
            elif filter_type == 2:
                row[i] = (row[i] + up) & 0xFF
            elif filter_type == 3:
                row[i] = (row[i] + ((left + up) >> 1)) & 0xFF
            elif filter_type == 4:
                row[i] = (row[i] + paeth(left, up, up_left)) & 0xFF
            elif filter_type != 0:
                raise ValueError(f"Unsupported PNG filter {filter_type}: {relative_path}")

        rows.append(bytes(row))
        previous = row

    pixels = []
    for row in rows:
        out_row = []
        for x in range(width):
            base = x * channels
            r = row[base]
            g = row[base + 1]
            b = row[base + 2]
            a = row[base + 3] if channels == 4 else 255
            out_row.append((r, g, b, a))
        pixels.append(out_row)
    return pixels


def write_png(relative_path, image):
    path = os.path.join(ROOT, relative_path)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as handle:
        handle.write(png_bytes(image))


def guid_for(path):
    if path not in META_GUIDS:
        META_GUIDS[path] = f"{zlib.crc32(path.encode('utf-8')) & 0xFFFFFFFF:08x}" * 4
    return META_GUIDS[path][:32]


def write_folder_meta(relative_path, *, output_root=None):
    path = os.path.join(ROOT if output_root is None else output_root, f"{relative_path}.meta")
    if os.path.exists(path):
        return
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(
            f"fileFormatVersion: 2\n"
            f"guid: {guid_for(relative_path)}\n"
            "folderAsset: yes\n"
            "DefaultImporter:\n"
            "  externalObjects: {}\n"
            "  userData:\n"
            "  assetBundleName:\n"
            "  assetBundleVariant:\n"
        )


def sampling_policy(relative_path):
    # Texture pack imports and Unity's runtime compositor must agree. The
    # sprite paths include both procedural and reviewed illustrations.
    path = Path(relative_path)
    if path.name == "blockiverse_block_atlas.png":
        return {"enableMipMap": 1, "filterMode": 2, "aniso": 2}
    if path.parent.as_posix() in (ITEM_DIR, UI_DIR):
        return {"enableMipMap": 1, "filterMode": 2}
    return {}


def refresh_sampling():
    """Regenerate sampling fields only, preserving GUIDs and per-artwork overrides."""
    import re
    root = Path(ROOT)
    sources = [*(root / ITEM_DIR).glob("*.png"), *(root / UI_DIR).glob("*.png"),
               *(root / BLOCK_TEXTURE_SET_ROOT).glob("*/blockiverse_block_atlas.png")]
    for source in sorted(sources):
        path = source.with_suffix(".png.meta")
        original = path.read_bytes()
        meta = original.decode("utf-8")
        for key, value in sampling_policy(source.relative_to(root)).items():
            meta, count = re.subn(rf"(?m)^( +{key}: )-?\d+", rf"\g<1>{value}", meta)
            if count != 1:
                raise ValueError(f"Expected one {key} in {path}")
        if meta.encode() != original:
            path.write_bytes(meta.encode())


def write_texture_meta(
    relative_path,
    sprite=False,
    max_size=64,
    enable_mipmaps=False,
    filter_mode=0,
    aniso=1,
    android_texture_compression=0,
    preserve_alpha_coverage=False,
    *,
    output_root=None,
):
    path = os.path.join(ROOT if output_root is None else output_root, f"{relative_path}.meta")
    policy = sampling_policy(relative_path)
    enable_mipmaps = policy.get("enableMipMap", enable_mipmaps)
    filter_mode = policy.get("filterMode", filter_mode)
    aniso = policy.get("aniso", aniso)
    texture_type = 8 if sprite else 0
    sprite_mode = 1 if sprite else 0
    # Colour dilation. Unity only bleeds the nearest opaque RGB into fully-transparent texels when
    # this is set; without it those texels keep their authored colour, which for the block atlas is
    # pure black. Mip generation then averages plant-green with black and every blade grows a dark
    # fringe that worsens with distance. mipMapsPreserveCoverage fixes the ALPHA at each mip, not
    # the RGB, so it does not cover this.
    #
    # Tied to preserve_alpha_coverage rather than to `sprite`: that flag is what marks a texture as
    # carrying a real alpha cutout, which is exactly when dilation matters.
    alpha_transparency = 1 if (sprite or preserve_alpha_coverage) else 0
    pixels_per_unit = 16 if sprite else 100
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(
            "fileFormatVersion: 2\n"
            f"guid: {guid_for(relative_path)}\n"
            "TextureImporter:\n"
            "  internalIDToNameTable: []\n"
            "  externalObjects: {}\n"
            "  serializedVersion: 13\n"
            "  mipmaps:\n"
            "    mipMapMode: 0\n"
            f"    enableMipMap: {1 if enable_mipmaps else 0}\n"
            "    sRGBTexture: 1\n"
            "    linearTexture: 0\n"
            "    fadeOut: 0\n"
            "    borderMipMap: 0\n"
            f"    mipMapsPreserveCoverage: {1 if preserve_alpha_coverage else 0}\n"
            "    alphaTestReferenceValue: 0.5\n"
            "    mipMapFadeDistanceStart: 1\n"
            "    mipMapFadeDistanceEnd: 3\n"
            "  bumpmap:\n"
            "    convertToNormalMap: 0\n"
            "    externalNormalMap: 0\n"
            "    heightScale: 0.25\n"
            "    normalMapFilter: 0\n"
            "  isReadable: 0\n"
            "  streamingMipmaps: 0\n"
            "  streamingMipmapsPriority: 0\n"
            "  vTOnly: 0\n"
            "  ignoreMipmapLimit: 0\n"
            "  grayScaleToAlpha: 0\n"
            "  generateCubemap: 6\n"
            "  cubemapConvolution: 0\n"
            "  seamlessCubemap: 0\n"
            "  textureFormat: 1\n"
            f"  maxTextureSize: {max_size}\n"
            "  textureSettings:\n"
            "    serializedVersion: 2\n"
            f"    filterMode: {filter_mode}\n"
            f"    aniso: {aniso}\n"
            "    mipBias: 0\n"
            "    wrapU: 1\n"
            "    wrapV: 1\n"
            "    wrapW: 1\n"
            "  nPOTScale: 0\n"
            "  lightmap: 0\n"
            "  compressionQuality: 50\n"
            f"  spriteMode: {sprite_mode}\n"
            "  spriteExtrude: 1\n"
            "  spriteMeshType: 1\n"
            "  alignment: 0\n"
            "  spritePivot: {x: 0.5, y: 0.5}\n"
            f"  spritePixelsToUnits: {pixels_per_unit}\n"
            "  spriteBorder: {x: 0, y: 0, z: 0, w: 0}\n"
            "  spriteGenerateFallbackPhysicsShape: 1\n"
            "  alphaUsage: 1\n"
            f"  alphaIsTransparency: {alpha_transparency}\n"
            "  spriteTessellationDetail: -1\n"
            f"  textureType: {texture_type}\n"
            "  textureShape: 1\n"
            "  singleChannelComponent: 0\n"
            "  flipbookRows: 1\n"
            "  flipbookColumns: 1\n"
            "  maxTextureSizeSet: 0\n"
            "  compressionQualitySet: 0\n"
            "  textureFormatSet: 0\n"
            "  ignorePngGamma: 0\n"
            "  applyGammaDecoding: 0\n"
            "  swizzle: 50462976\n"
            "  cookieLightType: 0\n"
            "  platformSettings:\n"
            "  - serializedVersion: 3\n"
            "    buildTarget: DefaultTexturePlatform\n"
            f"    maxTextureSize: {max_size}\n"
            "    resizeAlgorithm: 0\n"
            "    textureFormat: -1\n"
            "    textureCompression: 0\n"
            "    compressionQuality: 50\n"
            "    crunchedCompression: 0\n"
            "    allowsAlphaSplitting: 0\n"
            "    overridden: 0\n"
            "    androidETC2FallbackOverride: 0\n"
            "    forceMaximumCompressionQuality_BC6H_BC7: 0\n"
            "  - serializedVersion: 3\n"
            "    buildTarget: Android\n"
            f"    maxTextureSize: {max_size}\n"
            "    resizeAlgorithm: 0\n"
            "    textureFormat: -1\n"
            f"    textureCompression: {android_texture_compression}\n"
            "    compressionQuality: 50\n"
            "    crunchedCompression: 0\n"
            "    allowsAlphaSplitting: 0\n"
            "    overridden: 1\n"
            "    androidETC2FallbackOverride: 0\n"
            "    forceMaximumCompressionQuality_BC6H_BC7: 0\n"
            "  spriteSheet:\n"
            "    serializedVersion: 2\n"
            "    sprites: []\n"
            "    outline: []\n"
            "    physicsShape: []\n"
            "    bones: []\n"
            "    spriteID: 5e97eb03825dee720800000000000000\n"
            "    internalID: 0\n"
            "    vertices: []\n"
            "    indices:\n"
            "    edges: []\n"
            "    weights: []\n"
            "    secondaryTextures: []\n"
            "    nameFileIdTable: {}\n"
            "  mipmapLimitGroupName:\n"
            "  pSDRemoveMatte: 0\n"
            "  userData:\n"
            "  assetBundleName:\n"
            "  assetBundleVariant:\n"
        )


def next_power_of_two(value):
    return 1 << (value - 1).bit_length()


def atlas_max_texture_size():
    return next_power_of_two(max(atlas_width(), atlas_height()))


def blit_padded_tile(atlas, tile, origin_x, origin_y):
    for y in range(-ATLAS_TILE_PADDING_PIXELS, TILE_PIXELS + ATLAS_TILE_PADDING_PIXELS):
        source_y = max(0, min(TILE_PIXELS - 1, y))
        for x in range(-ATLAS_TILE_PADDING_PIXELS, TILE_PIXELS + ATLAS_TILE_PADDING_PIXELS):
            source_x = max(0, min(TILE_PIXELS - 1, x))
            atlas[origin_y + y][origin_x + x] = tile[source_y][source_x]


def texture_set_atlas_path(set_id):
    return f"{BLOCK_TEXTURE_SET_ROOT}/{set_id}/blockiverse_block_atlas.png"


def write_texture_set_atlas(set_id):
    source_dir = f"{BLOCK_TEXTURE_SET_ROOT}/{set_id}/Source"
    atlas = empty_image(atlas_width(), atlas_height(), (58, 60, 65, 255))

    for name, tile_index, *_ in BLOCKS:
        tile_path = f"{source_dir}/{name}.png"
        tile = read_rgba_png(tile_path)
        if len(tile) != TILE_PIXELS or len(tile[0]) != TILE_PIXELS:
            raise ValueError(f"{tile_path} must be {TILE_PIXELS}x{TILE_PIXELS}")

        tile_x = tile_index % ATLAS_COLUMNS
        tile_y = tile_index // ATLAS_COLUMNS
        origin_x = tile_x * ATLAS_TILE_STRIDE_PIXELS + ATLAS_TILE_PADDING_PIXELS
        origin_y = tile_y * ATLAS_TILE_STRIDE_PIXELS + ATLAS_TILE_PADDING_PIXELS
        blit_padded_tile(atlas, tile, origin_x, origin_y)
        if name == "bedroll":
            # Preserve each pack's own woven pattern. The two dyed tiles are
            # internal material variants, never separate items or block IDs.
            for i, dye in enumerate(((13, 20, 19), (22, 16, 11))):
                def dyed(pixel):
                    r, g, b, a = pixel
                    light = (r + 2 * g + b) // 4
                    return tuple(min(255, light * channel // 16) for channel in dye) + (a,)
                cloth = [[dyed(pixel) for pixel in row] for row in tile]
                index = 0x64 + i
                x = index % ATLAS_COLUMNS * ATLAS_TILE_STRIDE_PIXELS + ATLAS_TILE_PADDING_PIXELS
                y = index // ATLAS_COLUMNS * ATLAS_TILE_STRIDE_PIXELS + ATLAS_TILE_PADDING_PIXELS
                blit_padded_tile(atlas, cloth, x, y)

    atlas_path = texture_set_atlas_path(set_id)
    write_png(atlas_path, atlas)
    write_texture_meta(
        atlas_path,
        sprite=False,
        max_size=atlas_max_texture_size(),
        enable_mipmaps=True,
        android_texture_compression=0,
        preserve_alpha_coverage=True,
    )


def approved_item_icons(canonical_ids=None, *, check_files=True):
    manifest = Path(ROOT) / "scripts/art/approved-item-icons.json"
    if not manifest.exists():
        return frozenset()

    approved = json.loads(manifest.read_text(encoding="utf-8"))
    if canonical_ids is None:
        from ai_asset_catalog import read_blocks, read_items

        source_root = Path(__file__).resolve().parents[2]
        canonical_ids = {item["id"] for item in read_items(source_root, read_blocks(source_root))}
    if not isinstance(approved, list) or any(
        not isinstance(item_id, str) or item_id not in canonical_ids for item_id in approved
    ):
        raise ValueError(f"{manifest.name} must list canonical item IDs")
    if len(approved) != len(set(approved)):
        raise ValueError(f"{manifest.name} contains duplicate item IDs")
    if check_files:
        for item_id in approved:
            icon = Path(ROOT) / ITEM_DIR / f"{item_id}.png"
            if not icon.is_file() or not icon.with_suffix(".png.meta").is_file():
                raise ValueError(f"Reviewed item icon {item_id} requires its PNG and Unity metadata")
    return frozenset(approved)


def write_grove_sources():
    """Refresh the derived set after Enhanced changes, preserving its approved overrides."""
    from grove_tiles import GROVE_TILES, paint

    names = {row[0] for row in (*BLOCKS, *BLOCK_SOURCE_ALIASES)}
    enhanced = Path(ROOT) / BLOCK_TEXTURE_SET_ROOT / "enhanced/Source"
    if names != {p.stem for p in enhanced.glob("*.png")} or not GROVE_TILES <= names:
        raise ValueError("Grove and Enhanced sources must match the block catalog")
    folder = f"{BLOCK_TEXTURE_SET_ROOT}/grove"
    source = f"{folder}/Source"
    (Path(ROOT) / source).mkdir(parents=True, exist_ok=True)
    write_folder_meta(folder)
    write_folder_meta(source)
    for name in sorted(names):
        dest = f"{source}/{name}.png"
        if name in GROVE_TILES:
            write_png(dest, [[paint(name, x, y) for x in range(TILE_PIXELS)] for y in range(TILE_PIXELS)])
        else:
            shutil.copyfile(enhanced / f"{name}.png", Path(ROOT) / dest)
        write_texture_meta(dest, max_size=TILE_PIXELS)


def write_grove():
    write_grove_sources()
    write_texture_set_atlas("grove")


def write_assets():
    from environment_tiles import is_override
    reviewed_icons = approved_item_icons()
    for folder in [
        "Assets/Blockiverse/Art/Textures",
        "Assets/Blockiverse/Art/Textures/Blocks",
        BLOCK_SOURCE_DIR,
        BLOCK_TEXTURE_SET_ROOT,
        *[f"{BLOCK_TEXTURE_SET_ROOT}/{set_id}" for set_id in BLOCK_TEXTURE_SET_IDS],
        ITEM_DIR,
        "Assets/Blockiverse/Art/Sprites",
        UI_DIR,
        VFX_DIR,
    ]:
        os.makedirs(os.path.join(ROOT, folder), exist_ok=True)
        write_folder_meta(folder)

    for block in BLOCKS:
        name, tile_index, *_ = block
        tile = make_block_tile(block)
        write_png(f"{BLOCK_SOURCE_DIR}/{name}.png", tile)
        write_texture_meta(f"{BLOCK_SOURCE_DIR}/{name}.png", sprite=False, max_size=TILE_PIXELS)
        if is_override(ROOT, name):
            continue
        write_png(f"{BLOCK_TEXTURE_SET_ROOT}/enhanced/Source/{name}.png", tile)
        write_texture_meta(f"{BLOCK_TEXTURE_SET_ROOT}/enhanced/Source/{name}.png", sprite=False, max_size=TILE_PIXELS)

    for name, _, base, accent, pattern, seed in BLOCK_SOURCE_ALIASES:
        tile = make_block_tile((name, -1, base, accent, pattern, seed))
        write_png(f"{BLOCK_SOURCE_DIR}/{name}.png", tile)
        write_texture_meta(f"{BLOCK_SOURCE_DIR}/{name}.png", sprite=False, max_size=TILE_PIXELS)
        write_png(f"{BLOCK_TEXTURE_SET_ROOT}/enhanced/Source/{name}.png", tile)
        write_texture_meta(f"{BLOCK_TEXTURE_SET_ROOT}/enhanced/Source/{name}.png", sprite=False, max_size=TILE_PIXELS)

    # Enhanced is the canonical procedural set. Original/AI sets are prepared separately because
    # their provenance-specific fallbacks must be resolved before their atlas write.
    write_texture_set_atlas("enhanced")
    write_grove()

    for item in ITEMS:
        name = item[0]
        if name in reviewed_icons:
            continue
        write_png(f"{ITEM_DIR}/{name}.png", make_item_icon(item))
        write_texture_meta(f"{ITEM_DIR}/{name}.png", sprite=True, max_size=64)

    for sprite in UI_SPRITES:
        name = sprite[0]
        write_png(f"{UI_DIR}/{name}.png", make_ui_sprite(sprite))
        write_texture_meta(f"{UI_DIR}/{name}.png", sprite=True, max_size=128)

    for sprite in VFX_SPRITES:
        name = sprite[0]
        write_png(f"{VFX_DIR}/{name}.png", make_vfx_sprite(sprite))
        # A flake can cover less than one pixel at the far side of the
        # weather volume. Filter it to avoid bright single-frame sparkles.
        flake = name == "snowflake_particle"
        write_texture_meta(f"{VFX_DIR}/{name}.png", sprite=True, max_size=32,
                           enable_mipmaps=flake, filter_mode=1 if flake else 0)


if __name__ == "__main__":
    import sys

    if sys.argv[1:2] == ["ai"]:
        from ai_asset_pipeline import main

        sys.exit(main(sys.argv[2:]))
    if sys.argv[1:] == ["--refresh-sampling"]:
        refresh_sampling()
        sys.exit(0)
    if sys.argv[1:] == ["--grove-only"]:
        write_grove()
        sys.exit(0)
    if len(sys.argv) != 1:
        sys.exit("Usage: generate-art-assets.py [--refresh-sampling | --grove-only | ai ...]")
    write_assets()
