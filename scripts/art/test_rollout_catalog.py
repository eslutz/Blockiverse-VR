"""Validate promoted assets on a clean checkout, without private candidates or API access."""
import hashlib
import json
from collections import Counter
from pathlib import Path
import re
import runpy
import unittest

from PIL import Image

from ai_asset_catalog import build_catalog, rig_sprite_guids
from reconcile_catalog import (
    PALETIN_CORRECTION, PALETIN_DIGEST, PATH_ICON_DIGESTS, committed_icon_recipe, generated_icon_recipes,
)


ROOT = Path(__file__).resolve().parents[2]
# These block items postdate the 142 protected IDs. Their Unity renders ship
# without making any new claims about the original standalone art approvals.
NEW_BLOCK_ICONS = {
    "bench", "chimney", "cutstone_stairs", "doorleaf", "everlight_lantern", "fireplace", "lantern", "lantern_post",
    "shelf", "stool", "table", "trap_hatch", "wooden_bed", "wooden_stairs",
}


class RolloutCatalogTests(unittest.TestCase):
    def test_catalog_hashes_sprite_bindings_and_protections(self):
        source = json.loads((ROOT / "docs/art-direction/rollout-catalog.json").read_text())
        catalog = {(r["category"], r["id"]): r for r in build_catalog(ROOT)["assets"]}
        recipes = generated_icon_recipes(catalog.values())
        self.assertEqual(Counter(r["category"] for r in source),
                         {"environment": 39, "icons": 245, "tools": 49})
        self.assertCountEqual([(r["category"], r["id"]) for r in source], list(catalog))
        self.assertEqual(rig_sprite_guids(ROOT),
                         {r["id"]: r["sprite_guid"] for r in source if r["category"] == "icons"})
        generator = runpy.run_path(str(ROOT / "scripts/art/generate-art-assets.py"))
        items = {item[0]: item for item in generator["ITEMS"]}
        icons, blocks, committed = set(), set(), set()
        for record in source:
            category, key = record["category"], record["id"]
            asset = catalog[category, key]
            self.assertFalse(asset["missing"], (category, key, asset["missing_art"]))
            dest = ROOT / record["destination"]
            data = dest.read_bytes()
            if dest.suffix == ".prefab":
                data = data.replace(b"\r\n", b"\n")
            self.assertEqual(hashlib.sha256(data).hexdigest(), record["output_sha256"], key)
            if category == "icons":
                self.assertEqual(record["destination"], asset["target"], key)
                self.assertEqual(record["validation"], "file verified", key)
                if key in recipes:
                    self.assertNotIn("receipt", record, key)
                    for field, value in recipes.pop(key).items():
                        self.assertEqual(record[field], value, key)
                    self.assertTrue((ROOT / record["source"]).is_file(), key)
                    if asset["render_from_block"]:
                        self.assertEqual(record["recipe"], "block geometry render", key)
                        self.assertTrue((ROOT / record["mesher"]).is_file(), key)
                        self.assertTrue((ROOT / record["texture"]).is_file(), key)
                        blocks.add(key)
                    else:
                        self.assertEqual(record["recipe"], "generated inventory icon", key)
                        pixels = generator["make_item_icon"](items[key])
                        expected = bytes(c for row in pixels for pixel in row for c in pixel)
                        with Image.open(dest) as image:
                            self.assertEqual(image.convert("RGBA").tobytes(), expected, key)
                elif key in PATH_ICON_DIGESTS:
                    self.assertNotIn("receipt", record, key)
                    for field, value in committed_icon_recipe(asset).items():
                        self.assertEqual(record[field], value, key)
                    committed.add(key)
                else:
                    if asset["item_kind"] == "Tool":
                        self.assertEqual(record["recipe"], "equipped mesh render", key)
                    elif key == "paletin_bar":
                        self.assertNotIn("receipt", record, key)
                        self.assertEqual(record["output_sha256"], PALETIN_DIGEST)
                        for field, value in PALETIN_CORRECTION.items():
                            self.assertEqual(record[field], value, key)
                    else:
                        self.assertIn("receipt", record, key)
                        self.assertEqual(record["output_sha256"], record["staged_sha256"], key)
                    icons.add(key)
                self.assertTrue(asset["rig_sprite_bound"], key)
                meta = dest.with_suffix(".png.meta").read_text()
                self.assertEqual(re.search(r"(?m)^guid: ([0-9a-f]{32})$", meta)[1], record["sprite_guid"])
                with Image.open(dest) as image:
                    self.assertEqual(image.size, (64, 64))
                    self.assertEqual(image.convert("RGBA").getchannel("A").getextrema(), (0, 255), key)
            elif category == "environment" and "receipt" in record:
                source = ROOT / asset["target"]
                self.assertEqual(hashlib.sha256(source.read_bytes()).hexdigest(), record["staged_sha256"], key)
            elif category == "tools":
                stem = dest.parent / key
                self.assertEqual(hashlib.sha256(stem.with_suffix(".obj").read_bytes()).hexdigest(), record["hashes"]["mesh_sha256"])
                atlas = dest.with_name(key + "_albedo.png")
                self.assertEqual(hashlib.sha256(atlas.read_bytes()).hexdigest(), record["hashes"]["atlas_sha256"])
        protected = json.loads((ROOT / "scripts/art/approved-item-icons.json").read_text())
        self.assertFalse(recipes)
        self.assertEqual(committed, set(PATH_ICON_DIGESTS))
        self.assertEqual(len(blocks), 59)
        self.assertTrue(NEW_BLOCK_ICONS.issubset(blocks))
        self.assertEqual(len(protected), 142)
        self.assertCountEqual(icons | (blocks - NEW_BLOCK_ICONS), protected)
