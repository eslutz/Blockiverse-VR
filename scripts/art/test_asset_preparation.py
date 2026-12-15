"""Offline checks for candidate reviews and Unity approval packages."""

import hashlib
import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from PIL import Image, ImageDraw

from asset_preparation import (
    PROJECT_ROOT,
    legacy_generator,
    make_contact_sheet,
    prepare_candidate,
    stage_candidate,
)


class AssetPreparationTests(unittest.TestCase):
    def setUp(self):
        (PROJECT_ROOT / "Temp").mkdir(exist_ok=True)
        temp = tempfile.TemporaryDirectory(dir=PROJECT_ROOT / "Temp")
        self.addCleanup(temp.cleanup)
        self.work = Path(temp.name)
        self.candidate = self.work / "candidate.png"
        image = Image.new("RGBA", (320, 192))
        ImageDraw.Draw(image).rectangle((20, 45, 200, 130), fill=(174, 107, 72, 255))
        image.save(self.candidate)

    def test_prepared_icon_is_centered_transparent_and_deterministic(self):
        first = prepare_candidate(self.candidate, self.work / "first.png", "inventory_icon")
        second = prepare_candidate(self.candidate, self.work / "second.png", "inventory_icon")
        self.assertEqual(first.read_bytes(), second.read_bytes())
        with Image.open(first) as image:
            self.assertEqual((image.mode, image.size), ("RGBA", (64, 64)))
            alpha = image.getchannel("A")
            left, top, right, bottom = alpha.getbbox()
            self.assertEqual((left, right), (6, 58))
            self.assertLessEqual(abs(64 - top - bottom), 1)
            self.assertEqual(alpha.getextrema(), (0, 255))

    def test_opaque_cutout_can_be_previewed_but_cannot_be_prepared(self):
        opaque = self.work / "opaque.png"
        Image.new("RGB", (96, 96), "white").save(opaque)
        with self.assertRaisesRegex(ValueError, "transparent"):
            prepare_candidate(opaque, self.work / "cutout.png", "environment_cutout")
        self.assertTrue(make_contact_sheet(
            [("wildflower_cluster v1", opaque, "environment_cutout")], self.work / "sheet.png"
        ).is_file())

    def test_staging_protects_production_and_records_exact_provenance(self):
        relative = Path("Assets/Blockiverse/Art/Textures/Items/reedwood_pickaxe.png")
        production = PROJECT_ROOT / relative
        original_bytes = production.read_bytes()
        original_meta = production.with_suffix(".png.meta").read_bytes()
        arguments = (self.candidate, self.work / "approved", relative.as_posix(),
                     "inventory_icon", "Reviewer", {"candidate_id": "job-01"})
        with self.assertRaisesRegex(ValueError, "differ from the provenance"):
            stage_candidate(*arguments, expected_source_sha256="0" * 64)
        source_sha256 = hashlib.sha256(self.candidate.read_bytes()).hexdigest()
        receipt = stage_candidate(*arguments, expected_source_sha256=source_sha256)
        staged = receipt.parent / relative
        record = json.loads(receipt.read_text(encoding="utf-8"))
        self.assertEqual(record["source_sha256"], source_sha256)
        self.assertEqual(record["asset_sha256"], hashlib.sha256(staged.read_bytes()).hexdigest())
        self.assertEqual(record["provenance"], {"candidate_id": "job-01"})
        self.assertTrue(record["production_path_exists"])
        self.assertEqual(staged.with_suffix(".png.meta").read_bytes(), original_meta)
        self.assertEqual(production.read_bytes(), original_bytes)
        with self.assertRaises(FileExistsError):
            stage_candidate(*arguments)

    def test_staging_rejects_terrain_and_active_unity_folder(self):
        with self.assertRaisesRegex(ValueError, "environment_cutout"):
            stage_candidate(self.candidate, self.work, "Assets/Blockiverse/Art/Textures/Blocks/Source/meadow_turf.png",
                            "environment_cutout", "Reviewer", {})
        with self.assertRaisesRegex(ValueError, "outside"):
            stage_candidate(self.candidate, PROJECT_ROOT / "Assets" / "unsafe",
                            "Assets/Blockiverse/Art/Textures/Items/reedwood_pickaxe.png",
                            "inventory_icon", "Reviewer", {})

    def test_new_cutout_package_has_matching_import_metadata(self):
        relative = Path("Assets/Blockiverse/Art/Textures/Environment/wildflower_cluster.png")
        with patch("asset_preparation.PROJECT_ROOT", self.work / "empty-unity-project"):
            receipt = stage_candidate(self.candidate, self.work, relative.as_posix(), "environment_cutout", "Reviewer", {})
        staged = receipt.parent / relative
        meta = staged.with_suffix(".png.meta").read_text(encoding="utf-8")
        self.assertIn("enableMipMap: 1", meta)
        self.assertIn("mipMapsPreserveCoverage: 1", meta)
        self.assertIn("alphaIsTransparency: 1", meta)
        self.assertIn("buildTarget: Android\n    maxTextureSize: 128", meta)
        self.assertTrue(staged.parent.with_suffix(".meta").is_file())

    def test_legacy_generator_keeps_reviewed_icon_and_import_settings(self):
        generator = legacy_generator()
        item_id = generator.ITEMS[0][0]
        manifest = self.work / "scripts/art/approved-item-icons.json"
        manifest.parent.mkdir(parents=True)
        manifest.write_text(json.dumps([item_id]), encoding="utf-8")
        icon = self.work / generator.ITEM_DIR / f"{item_id}.png"
        icon.parent.mkdir(parents=True)
        icon.write_bytes(b"reviewed icon")
        meta = icon.with_suffix(".png.meta")
        meta.write_bytes(b"reviewed metadata")

        with patch.multiple(generator, ROOT=self.work, BLOCKS=[], BLOCK_SOURCE_ALIASES=[], UI_SPRITES=[],
                            VFX_SPRITES=[], ITEMS=generator.ITEMS[:2]), patch.object(generator, "write_texture_set_atlas"), \
                patch.object(generator, "write_grove_sources"):
            generator.write_assets()
            self.assertTrue((icon.parent / f"{generator.ITEMS[1][0]}.png").is_file())
            self.assertEqual(icon.read_bytes(), b"reviewed icon")
            self.assertEqual(meta.read_bytes(), b"reviewed metadata")
            manifest.write_text('["../meadow_turf"]', encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "canonical item"):
                generator.write_assets()


if __name__ == "__main__":
    unittest.main()
