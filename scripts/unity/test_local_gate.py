import tempfile
import time
import unittest
from pathlib import Path
from zipfile import ZipFile

from local_gate import check_source, diagnostics, fresh, package


class ArtifactTests(unittest.TestCase):
    def test_owned_diagnostics_fail_for_editor_and_android_only(self):
        with tempfile.TemporaryDirectory() as tmp:
            log = Path(tmp) / "build.log"
            header = "Initialize engine version: 6000.7\n"
            external = (
                "Packages/vendor/Thing.cs(3,7): warning CS0168: variable unused\n"
                "Library/PackageCache/plugin/Foo.cs(4,1): warning UAC0009: deprecated\n"
                "Assets/Blockiverse/Scripts/Generated/Asset.cs(12,1): warning CS0168: generated\n"
                "Assets/Blockiverse/Scripts/A.g.cs(6,3): warning CS0168: generated\n"
            )
            log.write_text(header + external + external)
            self.assertEqual(diagnostics(log, 0)["vendor_or_generated"], 4)
            for violation in (
                "Assets/Blockiverse/Scripts/UI/Thing.cs(18,9): warning CS8602: nullable dereference",
                r"C:\Project\Assets\Blockiverse\Scripts\VR\Thing.cs(6,2): warning UAC0009: deprecated",
                "/project/Assets/Blockiverse/Tests/Test.cs(98,10): error CS1002: syntax error",
            ):
                log.write_text(header + external + violation)
                with self.assertRaisesRegex(ValueError, "Project diagnostics"):
                    diagnostics(log, 0)

    def test_a_log_without_unity_initialization_fails(self):
        with tempfile.TemporaryDirectory() as tmp:
            log = Path(tmp) / "incomplete.log"
            log.write_text("Starting")
            with self.assertRaisesRegex(ValueError, "Missing Unity initialization"):
                diagnostics(log, 0)

    def test_source_policy_keeps_callbacks_and_excludes_generated_code(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            code = root / "Behaviour.cs"
            code.write_text("[SerializeField] bool active;\nvoid OnEnable() {}\n")
            (root / "Auto.g.cs").write_text("\tgenerated\n")
            self.assertEqual(check_source(root), 1)
            for violation in ("\tvoid Update() {}", "#if UNITY_EDITOR || DEVELOPMENT_BUILD"):
                code.write_text(violation)
                with self.assertRaises(ValueError):
                    check_source(root)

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
