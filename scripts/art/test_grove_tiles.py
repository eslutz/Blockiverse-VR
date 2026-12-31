"""Guard the shipped Grove atlas and all user-installable archive exports."""

import json
import runpy
import shutil
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import patch

from grove_tiles import GROVE_TILES

SCRIPTS = Path(__file__).resolve().parent
ROOT = SCRIPTS.parents[1]


class GroveTileTests(unittest.TestCase):
    def test_rebuild_uses_all_sources_and_matches_the_checked_in_atlas(self):
        art = runpy.run_path(str(SCRIPTS / "generate-art-assets.py"))
        sets = Path(art["BLOCK_TEXTURE_SET_ROOT"])
        grove = sets / "grove"
        enhanced = sets / "enhanced/Source"
        names = {row[0] for row in (*art["BLOCKS"], *art["BLOCK_SOURCE_ALIASES"])}
        self.assertEqual(len(names), 108)
        self.assertTrue({"lantern", "everlight_lantern", "lantern_post", "fireplace", "chimney"} <= names)
        self.assertEqual(len(GROVE_TILES), 20)
        self.assertEqual({file.stem for file in (ROOT / grove / "Source").glob("*.png")}, names)
        summary = json.loads((ROOT / sets / "texture-set-summary.json").read_text())
        self.assertCountEqual(summary["sets"], art["BLOCK_TEXTURE_SET_IDS"])
        self.assertEqual(summary["sets"]["grove"]["sourceCount"], len(names))

        with tempfile.TemporaryDirectory() as scratch:
            test_root = Path(scratch)
            shutil.copytree(ROOT / enhanced, test_root / enhanced)
            rebuild = art["write_grove"]
            with patch.dict(rebuild.__globals__, ROOT=str(test_root)):
                rebuild()
            distinct = {
                name
                for name in names
                if (ROOT / enhanced / f"{name}.png").read_bytes()
                != (test_root / grove / "Source" / f"{name}.png").read_bytes()
            }
            self.assertEqual(distinct, GROVE_TILES)
            generated = [
                *sorted((test_root / grove / "Source").glob("*.png")),
                test_root / art["texture_set_atlas_path"]("grove"),
            ]
            self.assertEqual(len(generated), len(names) + 1)
            for result in generated:
                actual = ROOT / result.relative_to(test_root)
                with self.subTest(image=result.name):
                    # Compare decoded pixels across platforms and different zlib versions.
                    read_pixels = art["read_rgba_png"]
                    self.assertTrue(read_pixels(result) == read_pixels(actual), result.name)
                    self.assertEqual(
                        actual.with_suffix(".png.meta").read_text(), result.with_suffix(".png.meta").read_text()
                    )

    def test_archive_exports_exactly_the_v1_slots_for_each_original_set(self):
        archive = runpy.run_path(str(SCRIPTS / "export-archived-packs.py"))
        art = runpy.run_path(str(SCRIPTS / "generate-art-assets.py"))
        slots = {row[0] for row in art["BLOCKS"]}
        self.assertEqual(len(slots), 105)
        with tempfile.TemporaryDirectory() as scratch:
            output = Path(scratch)
            archive["export"](output)
            sets = {"original", "ai", "ai_simplified", "enhanced"}
            self.assertCountEqual([p.name for p in output.iterdir()], [f"archive_{name}.zip" for name in sets])
            for name in sets:
                slug = f"archive_{name}"
                with self.subTest(pack=name), zipfile.ZipFile(output / f"{slug}.zip") as pack:
                    manifest = f"{slug}/blockiverse-pack.json"
                    paths = {f"{slug}/blocks/{key}.png": key for key in slots}
                    self.assertCountEqual(pack.namelist(), [manifest, *paths])
                    spec = json.loads(pack.read(manifest))
                    self.assertEqual((spec["packId"], spec["formatVersion"], spec["tilePixels"]), (slug, 1, 32))
                    for path, key in paths.items():
                        source = archive["ART"] / name / "Source" / f"{key}.png"
                        self.assertEqual(pack.read(path), source.read_bytes(), path)


if __name__ == "__main__":
    unittest.main()
