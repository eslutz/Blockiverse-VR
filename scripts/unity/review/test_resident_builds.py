"""Negative controls for the paired Quest recording and pilot checks."""

import tempfile
import unittest
import zipfile
from io import BytesIO
from pathlib import Path

import check_resident_builds as check


class ResidentBuildTests(unittest.TestCase):
    def test_a_stale_clip_with_the_same_count_fails(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for key in ("Speech/nell_alder/abc123", "FieldSounds/tuftback"):
                path = root / (key + ".wav")
                path.parent.mkdir(parents=True)
                path.touch()
            keys = check.audio_keys(root)
        blob = b"\0Speech/nell_alder/abc123\0FieldSounds/tuftback\0"
        check.check_index(blob, keys)
        for old, new in (
            (b"abc123", b"bc1234"),
            (b"tuftback", b"veilpaw"),
            (b"nell_alder", b"bram_holt"),
        ):
            with (
                self.subTest(key=old),
                self.assertRaisesRegex(ValueError, "Missing 1, stale 1"),
            ):
                check.check_index(blob.replace(old, new), keys)

    def test_a_stale_or_missing_mouth_track_bank_fails(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            key = b"People/speech_timing"
            bank = b"BVM1current"
            (root / "resources.assets").write_bytes(b"prefix" + bank + b"suffix")
            check.check_motion(root, key, bank)
            with self.assertRaisesRegex(ValueError, "reviewed timing"):
                check.check_motion(root, key, b"BVM1older")
            with self.assertRaisesRegex(ValueError, "Missing speech"):
                check.check_motion(root, b"other", bank)

    def test_private_code_is_complete_or_absent(self):
        for mask in range(8):
            with zipfile.ZipFile(BytesIO(), "w") as apk:
                apk.writestr(check.PAYLOAD, b"")
                apk.writestr(
                    "classes6.dex", check.VAULT.replace(b".", b"/") if mask & 1 else b""
                )
                metadata = b"NpcRelationshipState"
                if mask & 2:
                    metadata += b"NpcMemoryBook"
                if mask & 4:
                    metadata += check.VAULT
                apk.writestr(check.METADATA, metadata)
                for private in (False, True):
                    with self.subTest(mask=mask, private=private):
                        if mask == (7 if private else 0):
                            check.check_code(apk, private)
                        else:
                            with self.assertRaisesRegex(ValueError, "Mismatched"):
                                check.check_code(apk, private)
