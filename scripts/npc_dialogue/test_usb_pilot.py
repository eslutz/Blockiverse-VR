"""No physical device, network access or owner details required."""

import hashlib
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

import pilot
import pilot_probe
import provider


class AlphaAccessTests(unittest.TestCase):
    def test_lost_reverse_only_returns_for_exact_enrolled_owner_and_ticket(self):
        ticket = dict(invite="bv_" + "x" * 48)
        payload = b"test payload"
        digest = hashlib.sha256(payload).hexdigest()
        with tempfile.TemporaryDirectory() as root, patch.object(pilot, "adb_path", return_value="adb"), \
                patch.object(pilot, "android") as adb:
            marker = Path(root) / "alpha.active"
            def restore():
                pilot.restore_route(marker, ticket, 8746, ("sha256sum", pilot.ALPHA_INVITE))

            restore()
            marker.touch()
            restore()
            adb.assert_not_called()
            marker.write_text(pilot.route_binding(ticket, "own-quest", payload))
            self.assertNotIn("own-quest", marker.read_text())
            for replies in (["different-quest"], ["own-quest", "UsbFfs tcp:8746 tcp:9111"],
                            ["own-quest", "", "1"], ["own-quest", "", "0", "obsolete"]):
                adb.reset_mock()
                adb.side_effect = replies
                restore()
                self.assertNotIn("--no-rebind", str(adb.call_args_list))
            adb.side_effect = ["own-quest", "UsbFfs tcp:8747 tcp:8747", "0", digest + "  file", ""]
            restore()
            adb.assert_called_with("adb", "-s", "own-quest", "reverse", "--no-rebind",
                                   "tcp:8746", "tcp:8746", timeout=4)

    def test_status_distinguishes_pc_from_missing_quest_tunnel(self):
        from unittest.mock import Mock
        with patch.object(pilot, "load_ledger", return_value=(Mock(balance=lambda: 4970000), pilot.datetime(2026, 12, 28))), \
             patch.object(pilot, "config"), patch.object(pilot, "adb_path"), \
             patch.object(pilot, "check_pc", return_value=dict(state="ready", mode="local_audio")), \
             patch.object(pilot, "android") as adb, patch("builtins.print") as output:
            adb.return_value = "UsbFfs tcp:8746 tcp:9999"
            pilot.status(None)
            self.assertIn("tunnel missing", output.call_args.args[0])
            adb.return_value = "UsbFfs tcp:8746 tcp:8746"
            pilot.status(None)
            self.assertIn("tunnel mapped", output.call_args.args[0])


    def test_alpha_is_revocable_and_shares_the_owner_ledger(self):
        base = dict(invite="bv_" + "x" * 48, certificateSha256="a" * 64)
        ticket = pilot.alpha_ticket(base)
        self.assertNotEqual(base["invite"], ticket["invite"])
        with tempfile.TemporaryDirectory() as root:
            enabled = Path(root) / "alpha.active"
            gate = pilot.alpha_access(
                lambda env, _: env.get("HTTP_AUTHORIZATION") == "Bearer " + base["invite"],
                Path(root), base,
            )
            client = dict(HTTP_AUTHORIZATION="Bearer " + ticket["invite"])
            self.assertFalse(gate(client, None))
            enabled.touch()
            self.assertTrue(gate(client, None))
            self.assertFalse(gate({}, None))
            self.assertFalse(gate(dict(HTTP_AUTHORIZATION="Bearer bv_bad"), None))
            enabled.unlink()
            self.assertFalse(gate(client, None))


    def test_review_is_not_a_source_of_context_and_requires_owner_route(self):
        import pilot_review
        base = dict(invite="bv_" + "x" * 48, certificateSha256="a" * 64)
        ticket = pilot.alpha_ticket(base)
        with tempfile.TemporaryDirectory() as root:
            folder = Path(root)
            (folder / "alpha.active").touch()
            gate = pilot.alpha_access(lambda env, _: env, folder, base)
            env = dict(HTTP_AUTHORIZATION="Bearer " + ticket["invite"],
                       HTTP_X_BLOCKIVERSE_ROUTE="local_audio", PATH_INFO="/v1/talk")
            self.assertNotIn("blockiverse.review", gate(env, None))
            marker = folder / "review.enabled"
            marker.touch()
            for changes in (dict(HTTP_X_BLOCKIVERSE_ROUTE="turn"),
                            dict(HTTP_AUTHORIZATION="Bearer " + base["invite"])):
                self.assertNotIn("blockiverse.review", gate(dict(env, **changes), None))
            data = gate(env, None)
            data["blockiverse.history"].append(("example",))
            gate(dict(env, PATH_INFO="/v1/status"), None)
            self.assertEqual(data["blockiverse.history"], [])
            with patch.object(pilot_review, "protect", return_value=b"sealed"):
                data["blockiverse.review"]("nell_alder", "test", "hello", "none", [1, 2, 3])
                file, = list(pilot_review.recent(folder / "review"))
                self.assertEqual(file.read_bytes(), b"sealed")
                marker.unlink()
                data["blockiverse.review"]("nell_alder", "again", "hello", "none", [1, 2, 3])
                self.assertEqual(list(pilot_review.recent(file.parent)), [file])
                with patch.object(pilot_review.time, "time", return_value=file.stat().st_mtime + 604801):
                    self.assertEqual(list(pilot_review.recent(file.parent)), [])
                self.assertFalse(file.exists())


class RehearsalTests(unittest.TestCase):
    def test_probe_is_temporary_and_never_staged_in_the_main_or_open_project(self):
        with tempfile.TemporaryDirectory() as root:
            checkout = Path(root).resolve()
            script = checkout / "scripts/unity/run-tests.sh"
            script.parent.mkdir(parents=True)
            script.touch()
            path = (
                checkout
                / "Assets/Blockiverse/Tests/PlayMode/BlockiverseVoicePilotTests.cs"
            )
            path.parent.mkdir(parents=True)
            meta = path.with_suffix(".cs.meta")
            with (
                self.assertRaises(ValueError),
                pilot_probe.temporary_fixture(pilot.PROJECT),
            ):
                self.fail("Staged a test in the primary checkout.")
            with (
                self.assertRaisesRegex(RuntimeError, "Failed run"),
                pilot_probe.temporary_fixture(checkout),
            ):
                self.assertTrue(path.is_file())
                meta.touch()
                raise RuntimeError("Failed run")
            self.assertFalse(path.exists())
            self.assertFalse(meta.exists())
            lock = checkout / "Temp/UnityLockfile"
            lock.parent.mkdir()
            lock.touch()
            with self.assertRaises(ValueError), pilot_probe.temporary_fixture(checkout):
                self.fail("An editor already owns this copy.")
            lock.unlink()
            path.write_text("local edits", encoding="utf-8")
            with self.assertRaises(ValueError), pilot_probe.temporary_fixture(checkout):
                self.fail("Overwrote a local file.")
            self.assertEqual(path.read_text(encoding="utf-8"), "local edits")


class UsbTests(unittest.TestCase):
    def setUp(self):
        self.folder = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.package = self.declared = pilot.PACKAGE
        self.opts = SimpleNamespace(
            side_by_side=False,
            action="connect",
            adb=Path("fixture-adb"),
            install=False,
            mode="local_audio",
        )
        self.apk = self.folder / "fixture.apk"
        self.apk.write_bytes(b"mock private package")
        self.digest = hashlib.sha256(self.apk.read_bytes()).hexdigest()
        self.apk.with_suffix(".apk.sha256").write_text(
            self.digest + "  fixture.apk\n", encoding="ascii"
        )
        self.enterContext(patch.object(pilot, "APK", self.apk))
        self.invite = {
            "endpoint": "https://127.0.0.1:8746/v1/talk",
            "invite": "bv_" + "N" * 43,
            "certificateSha256": "b" * 64,
        }
        self.enterContext(patch.object(pilot, "config", return_value=self.invite))
        self.start = self.enterContext(
            patch.object(
                pilot, "start", return_value={"state": "ready", "mode": "local_audio"}
            )
        )
        self.commands = []
        self.targets = "TEST\tdevice"
        self.serial = "TEST"
        self.model = "Quest 3S"
        self.installed = None
        self.debug = True
        self.bindings = ""
        self.written = None
        self.bad_write = False
        self.enterContext(patch.object(pilot, "android", side_effect=self.mock_device))
        self.enterContext(patch("builtins.print"))

    def mock_device(self, tool, *args, data=None):
        if args[:2] == ("dump", "badging"):
            return f"package: name='{self.declared}' versionCode='1'\napplication-debuggable"
        self.assertNotIn(self.invite["invite"], " ".join(args))
        if args == ("devices",):
            return "List of devices attached\n" + self.targets
        if args == ("-d", "get-serialno"):
            return self.serial
        self.assertEqual(args[:2], ("-s", self.serial))
        cmd = args[2:]
        self.commands.append(cmd)
        if cmd == ("shell", "getprop", "ro.product.model"):
            return self.model
        if cmd == ("reverse", "--list"):
            return self.bindings
        if cmd == ("reverse", "--no-rebind", "tcp:8746", "tcp:8746"):
            self.bindings = "UsbFfs tcp:8746 tcp:8746"
            return ""
        if cmd == ("reverse", "--remove", "tcp:8746"):
            self.bindings = ""
            return ""
        if cmd == ("shell", "pm", "list", "packages", self.package):
            return "package:" + self.package if self.installed else ""
        if cmd == ("shell", "dumpsys", "package", self.package):
            return "flags=[ DEBUGGABLE ]" if self.debug else "flags=[ ]"
        if cmd == ("shell", "pm", "path", self.package):
            return "package:/data/app/~~example==/dev.ericslutz.blockiversevr-AB==/base.apk"
        if cmd[:2] == ("shell", "sha256sum"):
            return self.installed + "  base.apk"
        if cmd == ("install", "-r", str(self.apk)):
            self.installed = self.digest
            return "Success"
        if cmd[:2] == ("shell", "-T"):
            self.assertIn("run-as " + self.package + " sh", cmd[2])
            self.assertIn("umask 077", cmd[2])
            self.assertIn("no_backup/story-invite.json", cmd[2])
            self.assertNotIn("/sdcard", cmd[2])
            self.written = data
            return ""
        if cmd[:4] == ("shell", "run-as", self.package, "sha256sum"):
            return (
                "wrong" if self.bad_write else hashlib.sha256(self.written).hexdigest()
            ) + "  invite"
        if cmd == (
            "shell",
            "run-as",
            self.package,
            "rm",
            "-f",
            "no_backup/story-invite.json",
        ):
            self.written = None
            return ""
        self.fail("Unexpected device command.")

    def test_parallel_install_verifies_manifest_and_avoids_alpha(self):
        self.opts.side_by_side = self.opts.install = True
        self.package = pilot.SIDE_PACKAGE
        self.opts.adb = self.folder / "platform-tools/adb.exe"
        aapt = self.folder / "build-tools/36/aapt.exe"
        aapt.parent.mkdir(parents=True)
        aapt.touch()
        with patch.object(pilot, "SIDE_APK", self.apk):
            with self.assertRaisesRegex(pilot.PilotError, "separate"):
                pilot.device(self.folder, self.opts)
            self.assertFalse(any(cmd[0] == "install" for cmd in self.commands))
            self.assertIsNone(self.written)
            self.declared = pilot.SIDE_PACKAGE
            pilot.device(self.folder, self.opts)
            self.assertEqual(self.installed, self.digest)
            self.assertEqual(provider.decode(self.written), self.invite)
            self.opts.install = False
            pilot.device(self.folder, self.opts)
            self.assertEqual(sum(cmd[0] == "install" for cmd in self.commands), 1)
            self.opts.action = "disconnect"
            pilot.device(self.folder, self.opts)
            self.assertIsNone(self.written)
            self.assertFalse(self.bindings)
            self.assertFalse(any(pilot.PACKAGE in cmd for cmd in self.commands))

    def test_install_without_downgrade_reconnect_and_disconnect(self):
        self.opts.install = True
        pilot.device(self.folder, self.opts)
        self.assertEqual(self.installed, self.digest)
        self.assertEqual(provider.decode(self.written), self.invite)
        self.assertTrue(self.bindings)
        pilot.device(self.folder, self.opts)
        self.assertEqual(len([cmd for cmd in self.commands if cmd[0] == "install"]), 1)
        self.assertEqual(len([cmd for cmd in self.commands if "--no-rebind" in cmd]), 1)
        self.opts.action = "disconnect"
        self.opts.install = False
        pilot.device(self.folder, self.opts)
        self.assertFalse(self.bindings)
        self.assertIsNone(self.written)

    def test_no_unrequested_install_or_store_overwrite(self):
        with self.assertRaises(pilot.PilotError):
            pilot.device(self.folder, self.opts)
        self.opts.install = True
        self.installed = "retail"
        self.debug = False
        with self.assertRaises(pilot.PilotError):
            pilot.device(self.folder, self.opts)
        self.assertFalse(any(cmd[0] == "install" for cmd in self.commands))
        self.assertIsNone(self.written)

    def test_no_invite_sent_to_unapproved_target(self):
        for field, bad in (
            ("targets", "TEST\tunauthorized"),
            ("targets", "TEST\tdevice\nSECOND\tdevice"),
            ("serial", "NETWORK"),
            ("model", "Phone"),
            ("bindings", "UsbFfs tcp:8746 tcp:5555"),
        ):
            with (
                self.subTest(field=field),
                patch.object(self, field, bad),
                self.assertRaises(pilot.PilotError),
            ):
                pilot.device(self.folder, self.opts)
        self.assertIsNone(self.written)
        self.start.assert_not_called()

    def test_corrupted_download_or_bad_private_copy_prevents_forwarding(self):
        self.opts.install = True
        self.bad_write = True
        with self.assertRaises(pilot.PilotError):
            pilot.device(self.folder, self.opts)
        self.assertFalse(self.bindings)
        self.apk.write_bytes(b"different")
        with self.assertRaises(pilot.PilotError):
            pilot.device(self.folder, self.opts)
        self.assertFalse(self.bindings)

    def test_expired_allowance_prevents_provisioning(self):
        self.start.return_value["state"] = "spent"
        with self.assertRaises(pilot.PilotError):
            pilot.device(self.folder, self.opts)
        self.assertFalse(self.bindings)
        self.assertIsNone(self.written)
