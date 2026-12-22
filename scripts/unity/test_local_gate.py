import tempfile
import time
import unittest
from pathlib import Path
from zipfile import ZipFile

from local_gate import fresh, package


class ArtifactTests(unittest.TestCase):
    def test_rejects_empty_and_stale_reports(self):
        with tempfile.TemporaryDirectory() as tmp:
            report = Path(tmp) / "report.xml"
            report.touch()
            with self.assertRaises(ValueError):
                fresh(report, 0)
            report.write_text("<test-run />")
            with self.assertRaises(ValueError):
                fresh(report, time.time_ns() + 1000000000)

    def test_incomplete_apk_cannot_receive_a_receipt(self):
        with tempfile.TemporaryDirectory() as tmp:
            artifact = Path(tmp) / "incomplete.apk"
            with ZipFile(artifact, "w") as apk:
                apk.writestr("AndroidManifest.xml", "manifest")
            with self.assertRaises(KeyError):
                package(artifact, 0)


if __name__ == "__main__":
    unittest.main()
