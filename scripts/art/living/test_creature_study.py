"""Check the link between a photographed creature and its host encounter."""

import json
import unittest
from base64 import b64decode
from io import BytesIO
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import companion
import creatures
from bake import FAUNA
from creatures import ANGLES, observation
from PIL import Image


class CreatureStudy(unittest.TestCase):
    def test_every_species_has_two_different_views(self):
        self.assertEqual(set(FAUNA), set(ANGLES))
        for key, angles in ANGLES.items():
            self.assertEqual(len(angles), 2, key)
            self.assertNotEqual(*angles, msg=key)

    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name)
        (self.base / "6401.tsv").write_text(
            "id\tseed\ttick\tphase\tx\ty\tz\tlight\n"
            "veilpaw\t6401\t9020\t0.8\t50\t20\t31\t3\n",
            encoding="utf-8-sig",
        )
        self.capture = (
            "veilpaw\t6401\t9020\t0.8\t50\t20\t31\t3\t"
            "52\t20\t31\t7\tRetreat\tveilpaw_0_lod0\tPinewild\t2"
        )

    def sample(self, record):
        (self.base / "veilpaw.tsv").write_text(record, encoding="utf-8")
        return observation(self.base, "veilpaw")

    def test_photographed_light_can_change_after_spawning(self):
        record = self.sample(self.capture)
        self.assertEqual(record["spawnLight"], 3)
        self.assertEqual(record["light"], 7)
        self.assertEqual(record["at"], [52, 20, 31])

    def test_fieldbook_media_survives_copying_just_the_html(self):
        # Use a single synthetic encounter, independent of local Unity exports.
        (self.base / "veilpaw.tsv").write_text(self.capture, encoding="utf-8")
        for angle in ANGLES["veilpaw"]:
            Image.new("RGB", (1600, 900), (angle, 50, 127)).save(
                self.base / f"veilpaw-{angle}.png"
            )
        for mode, size in creatures.STUDIO.items():
            Image.new("RGB", size).save(self.base / f"veilpaw-{mode}.png")
        (self.base / "veilpaw.mp4").write_bytes(b"test clip")
        with (
            patch.object(creatures, "FAUNA", ["veilpaw"]),
            patch.object(creatures, "OUTPUT", self.base),
            patch.object(companion, "OUTPUT", self.base),
        ):
            creatures.publish(self.base)

        for page in ("Creature-photos", "Creatures"):
            alone = self.base / page
            alone.mkdir()
            file = (self.base / f"{page}.html").replace(alone / "index.html")
            text = file.read_text("utf-8").split("const data=", 1)[1]
            payload, _ = json.JSONDecoder().raw_decode(text)
            entry = payload["species"][0]
            self.assertEqual(len(entry["shots"]), 2)
            self.assertEqual(set(entry["studio"]), {"views", "actions", "lods"})
            for url in [*entry["shots"], *entry["studio"].values()]:
                prefix, body = url.split(",", 1)
                self.assertEqual(prefix, "data:image/webp;base64")
                with Image.open(BytesIO(b64decode(body, validate=True))) as image:
                    image.load()
                    self.assertGreaterEqual(image.width, 1600)
            self.assertTrue(entry["sound"].startswith("data:audio/wav;base64,"))
            if page == "Creatures":
                self.assertEqual(
                    payload["films"]["veilpaw"],
                    companion.data(b"test clip", "video/mp4"),
                )
            else:
                self.assertNotIn("films", payload)

    def test_wrong_mesh_or_unrelated_spawn_is_rejected(self):
        for old, new in (
            ("veilpaw_0_lod0", "shadehorn_0_lod0"),
            ("lod0", "lod2"),
            ("9020", "9021"),
            ("0.8", "0.2"),
            ("50", "51"),
            ("\t3\t", "\t4\t"),
        ):
            with self.subTest(change=old), self.assertRaises(ValueError):
                self.sample(self.capture.replace(old, new))
