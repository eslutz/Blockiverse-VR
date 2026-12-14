"""Check every production UV strip and end cap in a clean checkout, without Pillow or private samples."""

import hashlib
import json
import unittest
from collections import Counter
from pathlib import Path

from equipped_tool_prototype import HEAD_PROFILES, build_tool, obj_source
from tool_surfaces import ATLAS_SIZE, CHARTS, FINISHES, sample

ROOT = Path(__file__).resolve().parents[2]


class EquippedSurfaces(unittest.TestCase):
    def test_disjoint_padded_charts(self):
        tiles = []
        for part, charts in CHARTS.items():
            self.assertEqual(len(charts), 3, part)
            for tile in charts:
                self.assertGreaterEqual(tile.pad, 7)
                self.assertGreater(tile.width, tile.pad * 2)
                self.assertGreater(tile.height, tile.pad * 2)
                self.assertGreaterEqual(min(tile.x, tile.y), 0)
                self.assertLessEqual(max(tile.x + tile.width, tile.y + tile.height), ATLAS_SIZE)
                for previous in tiles:
                    self.assertTrue(
                        tile.x >= previous.x + previous.width
                        or previous.x >= tile.x + tile.width
                        or tile.y >= previous.y + previous.height
                        or previous.y >= tile.y + tile.height,
                        (tile, previous),
                    )
                tiles.append(tile)
        # Non-overlapping rectangles inside the image must also cover it.
        self.assertEqual(sum(t.width * t.height for t in tiles), ATLAS_SIZE**2)

    def test_all_tools_use_separate_strips_and_end_grain(self):
        rows = json.loads((ROOT / "docs/art-direction/rollout-catalog.json").read_text())
        models = {r["id"]: r for r in rows if r["category"] == "tools"}
        icons = {r["id"]: r for r in rows if r["category"] == "icons"}
        families = ["pickaxe", *HEAD_PROFILES]
        self.assertEqual(len(families) * len(FINISHES), 49)
        self.assertEqual(len(models), 49)
        for family in families:
            vertices, triangles = build_tool(family)
            uses = Counter()
            for t in triangles:
                (u, v), (a, b), (c, d) = t.uv
                self.assertGreater(abs((u - c) * (b - d) - (v - d) * (a - c)), 1e-8, family)
                regions = []
                for part, charts in CHARTS.items():
                    for index, chart in enumerate(charts):
                        left, bottom = chart.uv(0, 0)
                        right, top = chart.uv(1, 1)
                        if all(left <= x <= right and bottom <= y <= top for x, y in t.uv):
                            regions.append((part, index))
                self.assertEqual(len(regions), 1, (family, t.uv))
                uses[regions[0]] += 1
            for part in CHARTS:
                if part in ("left", "right") and family != "tiller":
                    self.assertEqual(uses[part, 0], 0)
                    continue
                self.assertGreaterEqual(uses[part, 0], 16)
                self.assertEqual(uses[part, 1], 6)
                self.assertEqual(uses[part, 2], 6)
            for tier in FINISHES:
                key = f"{tier}_{family}"
                with self.subTest(key=key):
                    row = models[key]
                    folder = (ROOT / row["destination"]).parent
                    self.assertEqual(row["surface"], "scripts/art/tool_surfaces.py")
                    obj = folder / f"{key}.obj"
                    self.assertEqual(obj.read_text(), obj_source(vertices, triangles, key))
                    self.assertEqual(hashlib.sha256(obj.read_bytes()).hexdigest(), row["hashes"]["mesh_sha256"])
                    atlas = folder / f"{key}_albedo.png"
                    self.assertEqual(
                        hashlib.sha256(atlas.read_bytes()).hexdigest(), row["hashes"]["atlas_sha256"]
                    )
                    icon = icons[key]
                    self.assertEqual(ROOT / icon["model"], obj)
                    data = (ROOT / icon["destination"]).read_bytes()
                    self.assertEqual(hashlib.sha256(data).hexdigest(), icon["output_sha256"])
                    # The heel and toe have their own UVs even where they have the same finish.
                    swatches = [
                        [sample("head", end, tier, family, x / 8, y / 8) for x in range(9) for y in range(9)]
                        for end in range(3)
                    ]
                    self.assertNotIn(swatches[0], swatches[1:])


if __name__ == "__main__":
    unittest.main()
