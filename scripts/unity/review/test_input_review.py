"""Negative controls for the movement evidence checker."""
import json
from pathlib import Path
import runpy
from tempfile import TemporaryDirectory
import unittest
from xml.etree import ElementTree as ET

review = runpy.run_path(str(Path(__file__).with_name("check-input-review.py")))


class InputEvidenceTests(unittest.TestCase):
    def test_require_both_checks_each_control_path_independently(self):
        actions = {"Inventory": {"hit": {"Left", "Right"}, "click": {"Left", "Right"}},
                   "Title": {"hit": {"Left", "Right"}, "click": {"Left", "Right"}}}
        review["check_hands"](actions, require_both=True)
        actions["Title"]["click"].remove("Right")
        review["check_hands"](actions)
        with self.assertRaisesRegex(ValueError, "Title requires a click from both hands"):
            review["check_hands"](actions, require_both=True)
        actions["Title"]["hit"].remove("Right")
        with self.assertRaisesRegex(ValueError, "Title requires a hit from both hands"):
            review["check_hands"](actions, require_both=True)

    def test_wraparound_turns_and_no_extra_motion_on_release(self):
        rows = []
        yaw = 359.
        for speed in (45, 60, 120):
            for walk in (0., 1.):
                for event in ["start_turn", *["turn"] * 4, "released"]:
                    if event == "turn":
                        yaw = (yaw + speed * .01) % 360
                    rows.append({"event": event, "payload": {"yaw": yaw, "dt": .01, "walkStick": walk,
                                                             "degreesPerSecond": speed}})
        self.assertEqual(review["check_turns"](rows), 0.)
        rows[-1]["payload"]["yaw"] += .1
        with self.assertRaisesRegex(ValueError, "turn deviation"):
            review["check_turns"](rows)
        with self.assertRaisesRegex(ValueError, "incomplete"):
            review["check_turns"](rows[:-1])

    def test_moving_then_returning_before_release_still_fails(self):
        rows = [{"event": e, "payload": {"origin": {"x": 0., "y": 1., "z": float(e == "landed")}}}
                for e in ("preview", "behind", "returned_held", "cancelled_release",
                          "outside_view", "headroom_lost", "landed")]
        self.assertEqual(review["check_teleport"](rows), 0.)
        rows[1]["payload"]["origin"]["z"] = .05
        with self.assertRaisesRegex(ValueError, "teleport motion"):
            review["check_teleport"](rows)

    def test_stale_receipt_is_not_part_of_a_new_playmode_report(self):
        with TemporaryDirectory() as temp:
            folder = Path(temp) / "Input"
            folder.mkdir()
            name = review["TURN"]
            (folder / f"{name}.jsonl").write_text(json.dumps({"event": "released"}))
            root = ET.Element("test-run")
            ET.SubElement(root, "test-case", {"result": "Passed", "methodname": name,
                                              "start-time": "2022-06-01 12:00:00Z",
                                              "end-time": "2022-06-01 12:00:05Z"})
            report = folder.parent / "tests.xml"
            ET.ElementTree(root).write(report)
            with self.assertRaisesRegex(ValueError, "stale sample"):
                review["read_samples"](report)

    def test_stereo_requires_both_eyes_for_each_hand_and_stage(self):
        with TemporaryDirectory() as temp:
            folder = Path(temp)
            header = b"\x89PNG\r\n\x1a\n" + bytes(8) + (96).to_bytes(4, "big") * 2
            (folder / "before.png").write_bytes(header)
            (folder / "after.png").write_bytes(header)
            rows = []
            for hand in ("Left", "Right"):
                for i in range(6):
                    stage = f"NearWristMotion-{i}" if i < 5 else "FarWrist"
                    for side in ("LeftEye", "RightEye"):
                        sample = {"pairId": i, "hand": hand, "sample": stage, "eye": side,
                                  "before": "before.png", "after": "after.png", "documentRenderPx": .5,
                                  "inputRenderMm": 0, "inputRenderPx": 0, "changedPixels": 101,
                                  "brightCentrePixels": 71, "darkRimPixels": 121}
                        rows.append(json.dumps({"sessionId": folder.name, "frame": i, "payload": sample}))
            path = folder / "samples.jsonl"
            path.write_text("\n".join(rows))
            self.assertEqual(review["check_stereo"](folder)["pairs"], 12)
            path.write_text("\n".join(rows[:-1]))
            with self.assertRaisesRegex(ValueError, "incomplete eye pair"):
                review["check_stereo"](folder)


if __name__ == "__main__":
    unittest.main()
