#!/usr/bin/env python3
"""Regression checks for generated Blockiverse art assets."""
import importlib.util
import pathlib
import unittest


ROOT = pathlib.Path(__file__).resolve().parents[2]
GENERATOR_PATH = ROOT / "scripts" / "art" / "generate-art-assets.py"
MILESTONE_GENERATOR_PREFIX = "generate-" + "m"


def load_generator():
    spec = importlib.util.spec_from_file_location("generate_art_assets", GENERATOR_PATH)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class GeneratedArtAssetTests(unittest.TestCase):
    def setUp(self):
        self.generator = load_generator()

    def test_generator_uses_reusable_name(self):
        self.assertTrue(GENERATOR_PATH.exists())
        milestone_generators = [
            path.name
            for path in (ROOT / "scripts" / "art").glob("generate-*.py")
            if path.name.startswith(MILESTONE_GENERATOR_PREFIX)
            and len(path.name) > len(MILESTONE_GENERATOR_PREFIX)
            and path.name[len(MILESTONE_GENERATOR_PREFIX)].isdigit()
        ]
        self.assertEqual(milestone_generators, [])

    def test_phase_14_manifest_covers_canonical_asset_sets(self):
        block_names = [block[0] for block in self.generator.BLOCKS]
        item_names = [item[0] for item in self.generator.ITEMS]
        ui_names = [sprite[0] for sprite in self.generator.UI_SPRITES]
        vfx_names = [sprite[0] for sprite in self.generator.VFX_SPRITES]

        self.assertEqual(len(block_names), 105)
        self.assertIn("fireplace", block_names)
        self.assertIn("chimney", block_names)
        self.assertIn("wooden_stairs", block_names)
        self.assertIn("cutstone_stairs", block_names)
        self.assertEqual(len(set(block_names)), len(block_names))
        self.assertIn("worldroot", block_names)
        self.assertIn("mend_bench", block_names)
        self.assertIn("staropal_geode", block_names)
        self.assertIn("bedroll", block_names)
        self.assertIn("fired_brick_block", block_names)
        self.assertNotIn("fired_brick", block_names)

        self.assertGreaterEqual(len(item_names), 55)
        self.assertIn("fireplace", item_names)
        self.assertIn("chimney", item_names)
        self.assertIn("fired_brick", item_names)
        self.assertIn("reedwood_pickaxe", item_names)
        self.assertIn("field_bandage", item_names)
        self.assertIn("bedroll", item_names)
        self.assertIn("berry_cluster", item_names)
        self.assertIn("grain_bundle", item_names)
        self.assertIn("reed_fiber", item_names)
        self.assertIn("raw_paletin", item_names)
        self.assertIn("raw_sunmetal", item_names)
        self.assertIn("spark_niter", item_names)
        self.assertIn("raw_umbralite", item_names)
        self.assertIn("staropal_shard", item_names)
        self.assertIn("raw_morsel", item_names)
        self.assertIn("berry_mash", item_names)
        self.assertIn("flatbread", item_names)
        self.assertIn("cooked_morsel", item_names)
        self.assertIn("trail_ration", item_names)
        self.assertNotIn("berrybush", item_names)
        self.assertNotIn("grain_stalk", item_names)
        self.assertNotIn("reedgrass", item_names)
        self.assertNotIn("niterstone", item_names)
        self.assertNotIn("paletin_thread", item_names)
        self.assertNotIn("sunmetal_fleck", item_names)
        self.assertNotIn("umbralite_node", item_names)
        self.assertNotIn("staropal_geode", item_names)

        self.assertIn("settings_panel", ui_names)
        self.assertIn("feedback_toast", ui_names)

        self.assertEqual(
            set(vfx_names),
            {
                "block_dust_particle",
                "block_puff_particle",
                "resource_spark_particle",
                "craft_spark_particle",
                "rain_splash_particle",
                "snowflake_particle",
                "fog_wisp_particle",
                "ember_particle",
            },
        )

    def test_generated_image_dimensions_match_phase_14_policy(self):
        tile = self.generator.make_block_tile(self.generator.BLOCKS[0])
        icon = self.generator.make_item_icon(self.generator.ITEMS[0])
        vfx = self.generator.make_vfx_sprite(self.generator.VFX_SPRITES[0])

        self.assertEqual((len(tile[0]), len(tile)), (32, 32))
        self.assertEqual((len(icon[0]), len(icon)), (64, 64))
        self.assertEqual((len(vfx[0]), len(vfx)), (32, 32))

        # Pinned because they are policy: 32px tiles and 8px padding are the mip/bleed contract,
        # and changing either is a deliberate art decision, not a consequence of adding blocks.
        self.assertEqual(self.generator.TILE_PIXELS, 32)
        self.assertEqual(self.generator.ATLAS_TILE_PADDING_PIXELS, 8)

        # DERIVED, not pinned. An earlier version hardcoded 10 columns, 480px and a 512 max size,
        # which went red the moment the atlas legitimately grew — and a check that fails on correct
        # changes gets ignored rather than fixed, which is how this file ended up referenced by
        # nothing. Assert the relationships instead; they catch a real mistake (a tile index past
        # the end of the atlas) without objecting to a bigger atlas.
        stride = self.generator.ATLAS_TILE_STRIDE_PIXELS
        self.assertEqual(self.generator.atlas_width(), self.generator.ATLAS_COLUMNS * stride)
        self.assertEqual(self.generator.atlas_height(), self.generator.ATLAS_ROWS * stride)

        # The one that actually catches bugs: every block must have a slot inside the atlas.
        self.assertLess(
            max(block[1] for block in self.generator.BLOCKS),
            self.generator.ATLAS_COLUMNS * self.generator.ATLAS_ROWS,
        )

        # Tile indices must be unique, or two blocks silently share one tile.
        indices = [block[1] for block in self.generator.BLOCKS]
        self.assertEqual(len(indices), len(set(indices)), "Two blocks share an atlas tile index.")

        # The importer cap must still cover the atlas, or Unity downsamples it on import and every
        # tile bleeds into its neighbours on device while looking correct in the editor.
        self.assertGreaterEqual(
            self.generator.atlas_max_texture_size(),
            max(self.generator.atlas_width(), self.generator.atlas_height()),
        )

    def test_generated_block_atlases_use_crisp_sampling_importers(self):
        for texture_set in self.generator.BLOCK_TEXTURE_SET_IDS:
            with self.subTest(texture_set=texture_set):
                meta_path = (
                    ROOT
                    / "Assets"
                    / "Blockiverse"
                    / "Art"
                    / "Textures"
                    / "Blocks"
                    / "TextureSets"
                    / texture_set
                    / "blockiverse_block_atlas.png.meta"
                )
                self.assertTrue(meta_path.exists(), f"Missing block atlas meta for {texture_set}")
                meta = meta_path.read_text(encoding="utf-8")
                self.assertIn("  mipmaps:\n", meta)
                self.assertIn("    enableMipMap: 1\n", meta)
                self.assertIn("    mipMapsPreserveCoverage: 1\n", meta)
                # Guards the RGB half of cutout filtering; preserveCoverage only fixes alpha.
                self.assertIn("  alphaIsTransparency: 1\n", meta)
                self.assertIn("  filterMode: 2\n", meta)
                self.assertIn("  aniso: 2\n", meta)
                self.assertIn("    textureCompression: 0\n", meta)

    def test_resource_and_crop_blocks_use_shape_cues(self):
        patterns = {block[0]: block[4] for block in self.generator.BLOCKS}

        self.assertEqual(patterns["embercoal_seam"], "ore_bands")
        self.assertEqual(patterns["rosycopper_bloom"], "ore_diagonal")
        self.assertEqual(patterns["rustcore_ore"], "ore_cross")
        self.assertEqual(patterns["paletin_thread"], "ore_threads")
        self.assertEqual(patterns["berrybush"], "berries_cluster")
        self.assertEqual(patterns["grain_stalk"], "grain_heads")

    def test_grass_blades_are_clustered_with_varied_height(self):
        size = self.generator.TILE_PIXELS

        def mask(pattern, seed):
            return [[self.generator.foliage_mask(pattern, seed, x, y) for x in range(size)] for y in range(size)]

        def opaque_tops(tile):
            return {
                min(y for y in range(size) if tile[y][x])
                for x in range(size)
                if any(tile[y][x] for y in range(size))
            }

        for pattern, seed in (("meadow_grass", 541), ("drygrass", 523)):
            with self.subTest(pattern=pattern):
                # At least 8 distinct blade-tip heights means the blades are not one uniform row.
                self.assertGreaterEqual(len(opaque_tops(mask(pattern, seed))), 8)

    def test_generated_item_icon_importers_are_single_sprites(self):
        for name, *_ in self.generator.ITEMS:
            with self.subTest(name=name):
                meta_path = ROOT / "Assets" / "Blockiverse" / "Art" / "Textures" / "Items" / f"{name}.png.meta"
                self.assertTrue(meta_path.exists(), f"Missing item icon meta for {name}")
                meta = meta_path.read_text(encoding="utf-8")
                self.assertIn("  textureType: 8\n", meta)
                self.assertIn("  spriteMode: 1\n", meta)
                self.assertNotIn("  spriteMode: 2\n", meta)


if __name__ == "__main__":
    unittest.main()
