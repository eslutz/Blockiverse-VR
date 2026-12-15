"""Offline controls for the editor-to-player boundary check."""
import io
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import check_player_boundary as check


class PlayerBoundaryTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.settings = self.root / "Assets/Resources/DevAgentSettings.asset"
        self.settings.parent.mkdir(parents=True)
        values = {**check.FIELDS, "enabled": 0, "useVoiceSdkForInput": 0}
        self.settings.write_text("".join(f"  {k}: {v}\n" for k, v in values.items()), "utf-8")
        self.log = self.root / "Build.log"
        self.log.write_text(" 0.1% Assets/Resources/DevAgentSettings.asset\nBuild Finished, Result: Success.\n", "utf-8")

    def test_each_encoding_and_boundary(self):
        with patch.object(check, "CHUNK", 80):
            for marker in check.MARKERS:
                for cut in range(len(marker) + 1):
                    with self.assertRaisesRegex(ValueError, "marker reached"):
                        check.check_stream(io.BytesIO(b"x" * (80 - cut) + marker + b"\0"))
            check.check_stream(io.BytesIO(b"x" * 400))

    def test_fixture_and_log_must_both_be_present(self):
        check.check_inputs(self.root, self.log)
        original = self.settings.read_text("utf-8")
        for line in ("enabled: 0", "accessToken: ", "useVoiceSdkForInput: 0"):
            self.settings.write_text(original.replace(line, "unrelated: "), "utf-8")
            with self.assertRaisesRegex(ValueError, "test fixture"):
                check.check_inputs(self.root, self.log)
        self.settings.write_text(original, "utf-8")
        for text in ("Build Finished, Result: Success.", "injected fallback server", "0% DevAgentSettings.asset"):
            self.log.write_text(text, "utf-8")
            with self.assertRaises(ValueError):
                check.check_inputs(self.root, self.log)

    def test_no_pass_without_unpacked_resources(self):
        with self.assertRaisesRegex(ValueError, "resources were missing"):
            check.check_tree(self.root / "missing")

    def test_scan_inside_packed_addressables_on_both_targets(self):
        apk = self.root / "Fixture.apk"
        server = self.root / "Server"
        server.mkdir()
        (server / "resources.assets").write_bytes(b"clean")
        (server / "tools.bundle").write_bytes(b"packed")
        with zipfile.ZipFile(apk, "w") as archive:
            archive.writestr(check.PAYLOAD, b"app")
            archive.writestr("assets/aa/Android/tools.bundle", b"packed")

        def extract(command, *, cwd, **kwargs):
            bundle = Path(command[-1])
            self.assertEqual(bundle.parent, cwd)
            self.assertFalse(cwd.is_relative_to(self.root))
            if bundle.read_bytes() == b"app":
                (cwd / "resources.assets").write_bytes(b"clean")
            elif payload is not None:
                (cwd / "CAB-example").write_bytes(payload)

        with patch.object(check.subprocess, "run", side_effect=extract):
            for payload, reason in [(None, "unpacked"), (check.MARKERS[1], "marker reached")]:
                with self.assertRaisesRegex(ValueError, reason):
                    check.check_apk(apk, apk)
                with self.assertRaisesRegex(ValueError, reason):
                    check.check_tree(server, apk)
            payload = b"clean"
            self.assertEqual(check.check_apk(apk, apk), (2, 4))
            self.assertEqual(check.check_tree(server, apk), 3)
        self.assertEqual(len(list(server.iterdir())), 2)

    def test_apk_checks_outer_and_inner_data(self):
        apk = self.root / "Fixture.apk"
        for marker_in in ("manifest", "embedded", "neither"):
            with zipfile.ZipFile(apk, "w", zipfile.ZIP_DEFLATED) as archive:
                archive.writestr(check.PAYLOAD, b"bundle")
                archive.writestr("AndroidManifest.xml", check.MARKERS[1] if marker_in == "manifest" else b"clean")

            def extract(command, *, cwd, **kwargs):
                self.assertEqual(Path(command[-1]).read_bytes(), b"bundle")
                (cwd / "resources.assets").write_bytes(check.MARKERS[0] if marker_in == "embedded" else b"clean")

            with patch.object(check.subprocess, "run", side_effect=extract) as tool:
                if marker_in == "neither":
                    self.assertEqual(check.check_apk(apk, apk), (2, 2))
                else:
                    with self.assertRaisesRegex(ValueError, "marker reached"):
                        check.check_apk(apk, apk)
                self.assertEqual(tool.called, marker_in != "manifest")


if __name__ == "__main__":
    unittest.main()
