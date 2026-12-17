"""Validate promoted assets on a clean checkout, without private candidates or API access."""
import hashlib
import json
from pathlib import Path
import re
import unittest

from PIL import Image

from ai_asset_catalog import build_catalog
from reconcile_catalog import generated_icon_recipes


ROOT = Path(__file__).resolve().parents[2]


class RolloutCatalogTests(unittest.TestCase):
    def test_catalog_hashes_sprite_bindings_and_protections(self):
        source = json.loads((ROOT / "docs/art-direction/rollout-catalog.json").read_text())
        catalog = {(r["category"], r["id"]): r for r in build_catalog(ROOT)["assets"]}
        recipes = generated_icon_recipes()
        self.assertEqual(len(source), 230 + len(recipes))
        self.assertCountEqual([(r["category"], r["id"]) for r in source], list(catalog))
        icons = set()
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
                if key in recipes:
                    for field, value in recipes.pop(key).items():
                        self.assertEqual(record[field], value, key)
                else:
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
        self.assertCountEqual(icons, protected)
