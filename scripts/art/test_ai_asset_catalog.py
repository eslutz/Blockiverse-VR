"""Exercise the offline catalog against the shipping registries and missing assets."""

from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import ai_asset_catalog as catalog


ROOT = Path(__file__).resolve().parents[2]


class AssetCatalogTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        manifest = catalog.build_catalog(ROOT)
        cls.assets = {(asset["category"], asset["id"]): asset for asset in manifest["assets"]}

    def test_registry_tool_expansion_and_item_icon_share_canonical_id(self):
        asset = self.assets["tools", "starforged_tiller"]
        icon = self.assets["icons", "starforged_tiller"]
        self.assertEqual((asset["tool_class"], asset["tool_tier"]), ("Tiller", 7))
        self.assertTrue(icon["rig_sprite_bound"])
        self.assertNotIn(("icons", "worldroot"), self.assets)

    def test_environment_reports_ruleset_habitat_and_actual_scatter_separately(self):
        fern = self.assets["environment", "frost_fern"]
        self.assertEqual(fern["render_shape"], "Cross")
        self.assertIn("Tundra", fern["scatter_biomes"])
        self.assertIn("Highlands", fern["ruleset_habitat"])

    def test_opaque_icon_is_detected_as_a_quality_gap(self):
        item = {"id": "deepmantle", "name": "Deepmantle", "item_kind": "Resource", "block_id": None}
        target = catalog.ITEM_ART / "deepmantle.png"
        metadata = catalog.read(ROOT, target.with_suffix(".png.meta"))
        rig = {"deepmantle": next(line.split()[1] for line in metadata.splitlines() if line.startswith("guid: "))}
        asset = catalog.icon_entry(ROOT, item, {}, rig, "existing", lambda _: [[(255, 255, 255, 255)]])
        self.assertFalse(asset["missing"])
        self.assertEqual(asset["quality_flags"], ["opaque_background"])

    def test_missing_icon_data_is_detected_without_losing_canonical_id(self):
        known_png = catalog.png_available
        target = catalog.ITEM_ART / "raw_rosycopper.png"
        with patch.object(catalog, "png_available", side_effect=lambda root, path: path != target and known_png(root, path)):
            manifest = catalog.build_catalog(ROOT)
        icon = next(asset for asset in manifest["assets"] if asset["category"] == "icons" and asset["id"] == target.stem)
        self.assertTrue(icon["missing"])
        self.assertIn(target.as_posix(), icon["missing_art"])
        self.assertIn((catalog.BLOCK_SOURCE / "rosycopper_bloom.png").as_posix(), icon["references"])

    def test_pointer_is_not_importable_image_art(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            path = Path("source.png")
            (root / path).write_text("version https://git-lfs.github.com/spec/v1\n", encoding="utf-8")
            self.assertFalse(catalog.png_available(root, path))


if __name__ == "__main__":
    unittest.main()
