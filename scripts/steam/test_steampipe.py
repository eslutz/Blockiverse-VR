"""Offline Steam distribution contract. Never log in or use Steam identifiers."""

import hashlib
import os
from pathlib import Path
import re
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

import runner
import steampipe as steam
import verify_install


class SteamTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        self.out = self.root / "build"
        self.files = dict.fromkeys(steam.REQUIRED, b"player")
        self.files["Blockiverse.exe"] = (b"MZ".ljust(60, b"\0") + (64).to_bytes(4, "little")
                                         + b"PE\0\0\x64\x86UnityMain2\0UnityPlayer.dll\0")
        self.files["Blockiverse_Data/boot.config"] = b"player-connection-ip=private\nkeep=1\n"
        self.files["Blockiverse_Data/Managed/debug.pdb"] = b"symbols"
        self.revision = hashlib.sha1(b"fixture").hexdigest()
        self.files["BuildInfo.txt"] = (
            f"Source revision: {self.revision}\nWorking tree inputs modified: no\n"
            f"Staged inputs SHA-256: {hashlib.sha256(b'inputs').hexdigest()}\n"
            "Executable: Blockiverse.exe\nBuild command: private\n").encode()
        self.enterContext(patch.dict(os.environ, {
            "BRANCH": "alpha", "MODE": "dry-run", "GITHUB_SHA": self.revision,
            "STEAM_WINDOWS_INBOX": str(self.root), "RUNNER_TEMP": str(self.root),
        }, clear=True))
        self.enterContext(patch.object(runner.subprocess, "run", side_effect=AssertionError("unexpected process")))
        self.git = self.enterContext(patch.object(steam.subprocess, "check_output", side_effect=self.committed))
        self.enterContext(patch("builtins.print"))

    def committed(self, args, **kwargs):
        return {"rev-parse": self.revision, "ls-tree": "\n".join((*steam.PACKAGER, steam.EDITOR)),
                "show": "public static void BuildWindowsClient()"}[args[1]]

    def inspect(self, archive, branch="alpha"):
        destination = self.root / ("inspect-" + branch)
        steam.stage(archive, destination, branch)
        return hashlib.sha256((destination / "payload.sha256").read_bytes()).hexdigest()

    def archive(self):
        path = self.root / "player.zip"
        with ZipFile(path, "w") as bundle:
            for name, data in self.files.items():
                bundle.writestr(name, data)
        digest = hashlib.sha256(path.read_bytes()).hexdigest()
        os.environ["ZIP_SHA256"] = digest
        return path.replace(self.root / (digest + ".zip"))

    def test_stage_without_ids_keeps_only_player_and_redacted_receipt(self):
        archive = self.archive()
        steam.stage(archive, self.out, "alpha")
        self.assertFalse(list(self.out.glob("*.vdf")))
        content = self.out / "content"
        files = {p.relative_to(content).as_posix() for p in content.rglob("*") if p.is_file()}
        self.assertEqual(files, steam.REQUIRED | {"SteamBuild.txt"})
        self.assertEqual((content / "Blockiverse_Data/boot.config").read_bytes(), b"keep=1\n")
        receipt = (content / "SteamBuild.txt").read_text()
        self.assertIn(archive.stem, receipt)
        self.assertNotIn("private", receipt)
        with self.assertRaises(FileExistsError):
            steam.stage(archive, self.out, "alpha")

    def test_vdf_scope(self):
        archive = self.archive()
        # Keep the template tokens symbolic throughout offline rendering.
        with patch.object(steam, "steam_ids", return_value=("$app", "$windows")):
            for branch in steam.BRANCHES:
                payload = self.inspect(archive, branch)
                for preview in (True, False):
                    out = self.root / f"{branch}-{preview}"
                    os.environ["STEAM_APP_ID"] = "$app"
                    steam.stage(archive, out, branch, expected_digest=archive.stem, candidate=True,
                                expected_payload=payload,
                                upload_revision=None if preview else self.revision)
                    app = (out / "app_build.vdf").read_text()
                    depot = (out / "depot_windows.vdf").read_text()
                    self.assertNotIn("setlive", (app + depot).lower())
                    self.assertIn(f'"Preview" "{int(preview)}"', " ".join(app.split()))
                    self.assertEqual(app.split('"Depots"')[1].split(),
                                     ["{", '"$windows"', '"depot_windows.vdf"', "}", "}"])
                    self.assertIn('"DepotID" "$windows"', depot)
                    self.assertIn('"ContentRoot" "content"', " ".join(app.split()))

    def test_unsafe_or_unrelated_files(self):
        extras = ("../escaped", "C:/path", "D3D12/../path", "D3D12/NUL.txt",
                  "Linux/client", "Blockiverse_Data/secret.vdf", "Blockiverse_Data/.env",
                  "Blockiverse_Data/DoNotShip/data", "Blockiverse_Data/log.txt:secret",
                  "Unityplayer.dll", "MonoBleedingEdge/steam_appid.txt", "Setup.exe",
                  "Blockiverse_Data/installer.msi", "D3D12/setup.msix")
        for index, extra in enumerate(extras):
            with self.subTest(extra=extra), self.assertRaises(ValueError):
                self.files[extra] = b"x"
                steam.stage(self.archive(), self.root / f"case-{index}", "alpha")
            del self.files[extra]
        self.assertFalse((self.root / "escaped").exists())

    def test_incomplete_zip(self):
        del self.files["UnityPlayer.dll"]
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            steam.stage(self.archive(), self.out, "alpha")

    def test_missing_receipt(self):
        del self.files["BuildInfo.txt"]
        with self.assertRaisesRegex(ValueError, "receipt"):
            steam.stage(self.archive(), self.out, "alpha")

    def test_reject_installer_or_wrong_architecture(self):
        for exe in (b"MZInstaller", self.files["Blockiverse.exe"].replace(b"\x64\x86", b"\x4c\x01")):
            self.files["Blockiverse.exe"] = exe
            archive = self.archive()
            with self.assertRaisesRegex(ValueError, "Unity launcher"):
                steam.stage(archive, self.root / archive.stem, "alpha")

    def test_identical_staging_and_changed_install(self):
        archive = self.archive()
        digest = self.inspect(archive)
        steam.stage(archive, self.out, "alpha", candidate=True, expected_digest=archive.stem,
                    expected_payload=digest)
        content = self.out / "content"
        self.assertEqual((self.out / "payload.sha256").read_bytes(), steam.payload_manifest(content))
        verify_install.verify(content, digest)
        (content / "UnityPlayer.dll").write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "differ"):
            verify_install.verify(content, digest)

    def test_local_inspection_cannot_prepare_steam_or_require_git(self):
        with patch.dict(os.environ, STEAM_APP_ID="$app"):
            self.inspect(self.archive())
        self.git.assert_not_called()
        self.assertFalse(list(self.root.rglob("*.vdf")))

    def test_candidate_requires_integrated_packager_at_receipt_commit(self):
        self.archive()
        for results in ([""], [self.revision, steam.EDITOR],
                        [self.revision, "\n".join((*steam.PACKAGER, steam.EDITOR)), ""]):
            self.git.side_effect = results
            with self.assertRaisesRegex(ValueError, "checked out commit|Windows packager"):
                runner.main()

    def test_upload_cannot_change_payload_or_skip_its_review(self):
        archive = self.archive()
        os.environ["MODE"] = "upload"
        for digest in ("", self.inspect(archive, "beta")):
            with patch.dict(os.environ, PAYLOAD_SHA256=digest), self.assertRaisesRegex(ValueError, "payload"):
                runner.main()

    def test_long_addressables_path(self):
        self.files["Blockiverse_Data/StreamingAssets/aa/StandaloneWindows64/" + "a" * 210 + ".bundle"] = b"x"
        with self.assertRaisesRegex(ValueError, "path too long"):
            steam.stage(self.archive(), self.out, "alpha")

    def test_manual_dispatch_contract(self):
        workflow = (steam.ROOT / ".github/workflows/steam-private.yml").read_text(encoding="utf-8")
        triggers = workflow.split("\non:\n")[1].split("\npermissions:")[0]
        self.assertEqual(re.findall(r"^  (\S+):", triggers, re.M), ["workflow_dispatch"])
        self.assertIn("default: dry-run", triggers)
        self.assertIn("github.ref == 'refs/heads/main' && github.ref_protected", workflow)
        self.assertIn("environment: steam-private", workflow)
        self.assertIn("blockiverse-steam-ephemeral", workflow)
        self.assertLess(workflow.index("Start with an empty runner"), workflow.index("secrets.STEAM_BUILD_ACCOUNT"))
        self.assertIn("permissions:\n  contents: read\n", workflow)
        self.assertNotIn("write", workflow)
        self.assertNotIn("setlive", workflow.lower())
        self.assertNotIn("META_", workflow)

    def test_invalid_ids(self):
        for value in ("", "0", "-1", "$app", 'x"\n"SetLive" "default'):
            with patch.dict(os.environ, STEAM_APP_ID=value), self.assertRaises(ValueError):
                steam.steam_ids()

    def test_runner_refuses_invalid_input_before_upload(self):
        archive = self.archive()
        os.environ["PAYLOAD_SHA256"] = self.inspect(archive)
        runner.main()
        os.environ["MODE"] = "upload"
        for key, value in (("MODE", "publish"), ("BRANCH", "default"), ("BRANCH", "ALPHA"),
                           ("BRANCH", "alpha\n"), ("ZIP_SHA256", "../path"), ("GITHUB_SHA", "")):
            with self.subTest(key=key), patch.dict(os.environ, {key: value}), self.assertRaises(ValueError):
                runner.main()
        with self.assertRaisesRegex(ValueError, "assigned"):
            runner.main()
        self.files["BuildInfo.txt"] = self.files["BuildInfo.txt"].replace(b": no", b": yes")
        self.archive()
        with self.assertRaisesRegex(ValueError, "clean"):
            runner.main()

    def test_wrong_hash(self):
        archive = self.archive()
        with archive.open("ab") as stream:
            stream.write(b"changed")
        with self.assertRaisesRegex(ValueError, "mismatch"):
            runner.main()

    def test_upload_needs_digest_and_account(self):
        with self.assertRaisesRegex(ValueError, "verified ZIP"):
            steam.stage(self.archive(), self.out, "alpha", upload_revision=self.revision)
        with self.assertRaisesRegex(ValueError, "account"):
            runner.upload(self.out)

    def test_upload_calls_only_the_unassigned_build(self):
        os.environ["PAYLOAD_SHA256"] = self.inspect(self.archive())
        os.environ["MODE"] = "upload"
        with patch.object(steam, "steam_ids", return_value=("$app", "$windows")), \
                patch.object(runner, "upload") as upload:
            runner.main()
            upload.assert_called_once()
            self.assertFalse(upload.call_args.args[0].exists())


if __name__ == "__main__":
    unittest.main()
