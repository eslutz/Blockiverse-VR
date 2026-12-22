"""Exercise the desktop-only review gates without an XR session or a proxy."""
import importlib.util
import array
import json
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import Mock
import wave

import controller_scenarios
from environment_gait import attack, MIN_SIMILARITY


spec = importlib.util.spec_from_file_location("replay", Path(__file__).with_name("replay-environment.py"))
replay = importlib.util.module_from_spec(spec)
spec.loader.exec_module(replay)


class TestDesktopReplay(unittest.TestCase):
    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.project = Path(folder.name)
        self.log = self.project / "Review.log"
        self.lock = self.project / "Temp" / "UnityLockfile"
        self.script = self.project / "Assets" / "BlockiverseEnvironmentReview.cs"
        self.events = self.project / "TestResults" / "Unity" / "EnvironmentFocusCycle" / "events.tsv"
        for path in (self.lock, self.script, self.events):
            path.parent.mkdir(parents=True)
            path.touch()
        self.token = "af" * 16
        self.reset_events()
        self.original = (f"[Environment review] Recorder {self.token}\n"
                         "OpenXR runtime name: Meta XR Simulator, version 1\n"
                         "[MetaXROperator] MCP Server started successfully on port 8001\n")
        self.log.write_text(self.original, encoding="utf-8")

    def reset_events(self, profile="private=true title=True", stage="Boot"):
        self.events.write_text("seconds\tframe\tstage\tevent\tvalue\n"
                               f"1\t1\t{stage}\tstarted\t{profile} run={self.token}\n", encoding="utf-8")

    def open_replay(self):
        return replay.Replay(self.project, "FocusCycle", self.log)

    def test_only_complete_recorder_frames_become_visible(self):
        run = self.open_replay()
        header = self.events.read_bytes()
        frame = b"2\t2\tCampRain\tcamp\tscreen=Pause live=False marked=True\r\n"
        for length in (8, 39, 41, len(frame) - 1):
            with self.subTest(length=length):
                self.events.write_bytes(header + frame[:length])
                self.assertNotIn("camp", [row["event"] for row in run.rows()])
        self.events.write_bytes(header + frame)
        self.assertEqual(run.rows()[-1]["value"], "screen=Pause live=False marked=True")

    def test_one_private_simulator_and_fresh_title_are_required(self):
        self.assertEqual(self.open_replay().port, 8001)
        for extra in ("OpenXR runtime name: Unknown\n",
                      "[MetaXROperator] MCP Server started successfully on port 8002\n"):
            with self.subTest(extra=extra):
                self.log.write_text(self.original + extra, encoding="utf-8")
                with self.assertRaises(ValueError):
                    self.open_replay()
        for bad in ("1", "65536"):
            self.log.write_text(self.original.replace("8001", bad), encoding="utf-8")
            with self.assertRaises(ValueError):
                self.open_replay()
        self.log.write_text(self.original, encoding="utf-8")
        for profile, stage in (("private=false title=True", "Boot"), ("private=true title=False", "Boot"),
                               ("private=true title=True", "NewWorld")):
            self.reset_events(profile, stage)
            with self.assertRaises(ValueError):
                self.open_replay()

    def test_stop_before_contacting_the_proxy_if_the_editor_changes(self):
        run = self.open_replay()
        run.proxy = Mock()
        self.token = "04" * 16
        self.reset_events()
        with self.assertRaises(ValueError):
            self.open_replay()
        with self.assertRaises(RuntimeError):
            run.operator("set_head_pose")
        self.lock.unlink()
        with self.assertRaises(RuntimeError):
            run.operator("get_session_info")
        run.proxy.request.assert_not_called()

    def test_unfocused_or_different_app_receives_no_input(self):
        for focused in (True, False):
            run = self.open_replay()
            proxy = Mock()
            state = "XR_SESSION_STATE_FOCUSED" if focused else "XR_SESSION_STATE_VISIBLE"
            proxy.request.side_effect = [
                {"content": [{"type": "text", "text": json.dumps(item)}]} for item in
                ({"state": {"name": state}}, {"application": {"name": "Other app"}})]
            with self.assertRaises(RuntimeError):
                run.play(proxy)
            names = [call.kwargs["name"] for call in proxy.request.call_args_list]
            self.assertEqual(names, ["openxr_get_session_info"] + ["openxr_get_instance_info"] * focused)
            self.assertFalse(run.commands.exists())

    def test_hand_record_matches_the_controller_script(self):
        row = controller_scenarios.sample({
            "frame": "101", "seconds": "5.5",
            "value": "World Left Left Left Left 1 3 4 5 6 0 0 0 0 1 0 0 0 reedwood_mallet 1 0 0 0 0 65"})
        self.assertEqual(row.health, 65)
        self.assertEqual((row.actingHand, row.item, row.art, row.x, row.y, row.z),
                         ("Left", "reedwood_mallet", 1, 3, 4, 5))

    def test_landing_recordings_require_the_correct_material_and_entry_cue(self):
        rows = [{"event": "started", "value": "samples=1024"}]
        for index, clip in enumerate(("footstep_soil_01", "footstep_stone_01", "water_splash")):
            stage = "FocusWater" if index == 2 else "FocusReady"
            rows.append({"event": "arrivalSound", "stage": stage, "frame": str(index),
                         "value": f"{clip} 1024"})
            path = self.events.parent / f"{index:02d}-{stage}.wav"
            with wave.open(str(path), "wb") as stream:
                stream.setparams((1, 2, 48000, 0, "NONE", "PCM"))
                pcm = array.array("h", [0] * 2048 + [round(v * .25) for v in attack(clip, 48000)])
                if sys.byteorder != "little":
                    pcm.byteswap()
                stream.writeframes(pcm.tobytes())
        results = list(controller_scenarios.arrival_audio(self.events.parent, rows))
        self.assertEqual(len(results), 3)
        self.assertTrue(all(score >= MIN_SIMILARITY for *_, score in results))
        rows[3]["value"] = "footstep_water_01 1024"
        self.assertLess(list(controller_scenarios.arrival_audio(self.events.parent, rows))[2][-1], MIN_SIMILARITY)
        with self.assertRaises(ValueError):
            list(controller_scenarios.arrival_audio(self.events.parent, rows[:-1]))


if __name__ == "__main__":
    unittest.main()
