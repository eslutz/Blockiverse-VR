"""Offline checks for review evidence. Run with python -B scripts/diagnostics/test_review_evidence.py."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from quest_gpu_legs import segments


class ReviewEvidence(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.path = Path(folder.name)
        self.log = self.path / "example.log"
        self.report = self.path / "example.json"
        self.receipt = {"utc": "2026-12-26", "status": "complete",
                        "legs": [{"name": key, "seconds": 5} for key in ("spawn", "camp")]}
        self.report.write_text(json.dumps(self.receipt))
        self.log.write_text(
            "12-26 12:00:01.000 [ReviewRoute] running: spawn (0 segments)\n"
            "12-26 12:00:03.000 VrApi : FPS=72/72,CPU4/GPU=1/3,Stale=0,Temp=38.0C,App=9.10ms\n"
            "12-26 12:00:10.000 VrApi : FPS=35/72,CPU4/GPU=1/4,Stale=5,Temp=38.0C,App=22ms\n"
            "12-26 12:00:20.000 [ReviewRoute] running: camp (1 segments)\n"
            "12-26 12:00:24.000 VrApi : FPS=72/72,CPU4/GPU=1/5,Stale=1,Temp=38.0C,App=8.20ms\n")

    def test_exclude_setup_between_legs_even_with_identical_fps(self):
        self.assertEqual([(leg["name"], [r[1] for r in rows]) for leg, rows in segments(self.path, "example")],
                         [("spawn", [9.1]), ("camp", [8.2])])

    def test_incomplete_and_reordered_runs_are_rejected(self):
        for status in ("failed", "complete"):
            self.receipt.update(status=status)
            self.receipt["legs"].sort(key=lambda leg: leg["name"])
            self.report.write_text(json.dumps(self.receipt))
            with self.assertRaises(ValueError):
                list(segments(self.path, "example"))

    def test_gate_rejects_ignored_or_disappearing_cases(self):
        def report(name, cases):
            path = self.path / name
            rows = "".join(f'<test-case fullname="{key}" result="{value}"/>' for key, value in cases.items())
            passed = list(cases.values()).count("Passed")
            path.write_text(f'<test-run result="Passed" total="{len(cases)}" passed="{passed}">{rows}</test-run>')
            return path

        old = report("original.xml", {"first": "Passed", "second": "Passed"})
        for replacement, expected in [(None, 1), ("Skipped", 1), ("Passed", 0)]:
            cases = {"first": "Passed", "new": "Passed"}
            if replacement:
                cases["second"] = replacement
            new = report("new.xml", cases)
            run = subprocess.run([sys.executable, "-B", str(Path(__file__).with_name("nunit_summary.py")),
                                  str(new), "--previous", str(old)], capture_output=True)
            self.assertEqual(run.returncode, expected, run.stderr)


if __name__ == "__main__":
    unittest.main()
