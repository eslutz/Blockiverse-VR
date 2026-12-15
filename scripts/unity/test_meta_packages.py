"""Exercise the Meta package gate without a Unity install or network access."""

import base64
import hashlib
import io
import runpy
import tarfile
import tempfile
import unittest
from pathlib import Path

gate = runpy.run_path(str(Path(__file__).with_name("verify-meta-packages.py")))


class PackageChecks(unittest.TestCase):
    def test_archive_is_verified_before_comparing_any_files(self):
        with tempfile.TemporaryDirectory() as tmp:
            archive = Path(tmp) / "p.tgz"
            data = b"package payload"
            with tarfile.open(archive, "w:gz") as stream:
                entry = tarfile.TarInfo("package/nested/file")
                entry.size = len(data)
                stream.addfile(entry, io.BytesIO(data))
            sri = "sha512-" + base64.b64encode(hashlib.sha512(archive.read_bytes()).digest()).decode()
            with self.assertRaisesRegex(ValueError, "Wrong SRI"):
                gate["archive_files"]("p", archive, sri + "x")
            expected = gate["archive_files"]("p", archive, sri)
            self.assertEqual(expected, {"nested/file": hashlib.sha256(data).digest()})
            digest = gate["fingerprint"](expected)
            gate["check_installed"]("p", dict(expected), digest, expected)
            with self.assertRaisesRegex(ValueError, "Supply --archives"):
                gate["check_installed"]("p", {}, digest)

    def test_diagnostics_do_not_hide_or_rewrite_an_importer_change(self):
        original = {"texture.png.meta": b"original", "missing.txt": b"removed", "same": b"same"}
        actual = {"texture.png.meta": b"private", "extra\nline.txt": b"private", "same": b"same"}
        with self.assertRaises(ValueError) as raised:
            gate["check_installed"]("p", actual, gate["fingerprint"](original), original)
        message = str(raised.exception)
        self.assertIn("1 changed: 'texture.png.meta'", message)
        self.assertIn("1 extra: 'extra\\nline.txt'", message)
        self.assertIn("1 missing: 'missing.txt'", message)
        self.assertNotIn("private", message)
        self.assertNotIn("same", message)
        self.assertEqual(actual["texture.png.meta"], b"private")

    def test_no_blanket_exemption_for_registry_newlines_or_binary_data(self):
        digest = gate["file_digest"]
        core = gate["CORE"]
        self.assertEqual(digest(core, b"text\r\n"), digest(core, b"text\n"))
        self.assertNotEqual(digest(core, b"\0\r\n"), digest(core, b"\0\n"))
        self.assertNotEqual(digest("other", b"text\r\n"), digest("other", b"text\n"))


if __name__ == "__main__":
    unittest.main()
