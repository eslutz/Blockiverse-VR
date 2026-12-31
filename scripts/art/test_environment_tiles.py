import hashlib
from pathlib import Path
import runpy
import unittest

from PIL import Image

import environment_tiles as tiles


ROOT = Path(__file__).resolve().parents[2]


class EnhancedEnvironmentTests(unittest.TestCase):
    def test_approved_tiles_match_recipe_and_other_atlas_regions_match_pilot_baseline(self):
        generator = runpy.run_path(str(ROOT / "scripts/art/generate-art-assets.py"))
        atlas = Image.open(ROOT / generator["texture_set_atlas_path"]("enhanced")).convert("RGBA")
        untouched = hashlib.sha256()
        slots = {}
        for name, index, base, accent, _, seed in generator["BLOCKS"]:
            if not tiles.is_override(ROOT, name):
                continue
            if name in tiles.WOOD:
                image = tiles.wood_pixels(name, base, accent)
            elif name in tiles.GROUND:
                image = tiles.ground_pixels(name, base, accent, seed)
            else:
                image = tiles.plant(ROOT / tiles.CUTOUTS / (name + ".png"), name)
            self.assertEqual(image.tobytes(), Image.open(ROOT / tiles.ENHANCED / (name + ".png")).tobytes(), name)
            slots[index] = image
        self.assertEqual(len(slots), 41)  # 39 entries and the two end-grain faces
        additions = {"pond_basket": 0x61, "wooden_stairs": 0x62, "cutstone_stairs": 0x63,
                     "lantern": 0x66, "everlight_lantern": 0x67, "lantern_post": 0x68,
                     "fireplace": 0x69, "chimney": 0x6A}
        for name, index in additions.items():
            entry = next(row for row in generator["BLOCKS"] if row[0] == name)
            self.assertEqual(entry[1], index)
            slots[index] = Image.open(ROOT / tiles.ENHANCED / (name + ".png")).convert("RGBA")
            self.assertEqual(list(slots[index].get_flattened_data()),
                             [p for row in generator["make_block_tile"](entry) for p in row], name)
        dyes = {0x64: (13, 20, 19), 0x65: (22, 16, 11)}
        bedding = Image.open(ROOT / tiles.ENHANCED / "bedroll.png").convert("RGBA")
        for index, dye in dyes.items():
            self.assertNotIn(index, {entry[1] for entry in generator["BLOCKS"]})
            pixels = []
            for red, green, blue, alpha in bedding.get_flattened_data():
                level = (red + green * 2 + blue) // 4
                pixels.append((*[min(level * tint // 16, 255) for tint in dye], alpha))
            slots[index] = Image.new("RGBA", bedding.size)
            slots[index].putdata(pixels)
        for i in range(160):
            x, y = (i % 16) * 48, (i // 16) * 48
            region = atlas.crop((x, y, x + 48, y + 48))
            if i not in slots:
                untouched.update(region.tobytes())
                continue
            if i in additions.values() or i in dyes:
                # Keep the old unused-slot bytes for the historical digest.
                # Validate the newly occupied tile and its gutter separately below.
                untouched.update(bytes((58, 60, 65, 255)) * 48 * 48)
            src = slots[i].load()
            self.assertEqual(list(region.get_flattened_data()), [
                src[max(0, min(31, u-8)), max(0, min(31, v-8))]
                for v in range(48) for u in range(48)])
        # Computed from the pre-rollout Enhanced atlas at e8ed027, including unused slots.
        self.assertEqual(untouched.hexdigest(), "3e21981cb76749b7ff3d8e29394af72da4cbd8ad3a7b561d75def21b3d9a632b")
