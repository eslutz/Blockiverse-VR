"""Offline checks for review evidence. Run with python -B scripts/diagnostics/test_review_evidence.py."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from quest_gpu_legs import segments
from quest_delivery import delivery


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

    def make_run(self, profiled):
        self.receipt.update(profileStages=profiled, seed=6401, build="different-build")
        for leg in self.receipt["legs"]:
            leg.update(warmupSeconds=.2, frames=3, intervalMs={"max": 222},
                       fps=71.9, overBudget=0, dropped=-1)
        self.report.write_text(json.dumps(self.receipt))
        self.log.write_text(self.log.read_text().replace("Stale=1,", "Stale=1,Stale2/5/10/max=0/0/0/12,"))
        raw = self.path / "example.frames.csv"
        if profiled:
            raw.write_text("leg,interval,elapsed,PlayerLoop,render,drawCalls\n"
                           "spawn,14,0.65,5,0,4\nspawn,222,1.5,7,0,42\nspawn,14,2.1,220,0,1\n"
                           "camp,14,2.7,2,0,5\ncamp,222,3.1,220,0,6\ncamp,14,4,7,0,7\n")
        return raw

    def test_runtime_and_interval_clocks_do_not_imply_one_to_one_frame_matches(self):
        self.make_run(True)
        rows = list(delivery(self.path, "example", windows=True))
        self.assertEqual([r["endSec"] for r in rows], [1.8, 3.8])
        self.assertEqual(rows[0]["loopMaxMs"], 7)
        self.assertEqual(rows[0]["drawCallsMax"], 42)
        self.assertEqual(rows[0]["intervalMaxMs"], 222)
        self.assertIsNone(rows[0]["renderMaxMs"])
        self.assertIsNone(rows[0]["xrDrops"])
        self.assertEqual(rows[1]["longestStale"], 12)
        self.assertEqual((rows[1]["cpuLevel"], rows[1]["gpuLevel"]), ("1", "5"))

    def test_timing_without_profiler_data_still_reports_stale_frames(self):
        self.make_run(False)
        _, camp = delivery(self.path, "example")
        self.assertTrue(camp["appPass"])
        self.assertEqual(camp["stalePerSample"], 1)
        self.assertIsNone(camp["intervalMaxMs"])

    def test_rejects_extra_missing_or_wrong_peak_samples(self):
        raw = self.make_run(True)
        saved = raw.read_text()
        for invalid in (saved + "camp,14,4.1,8,0,2\n", saved.rsplit("camp,", 1)[0],
                        saved.replace("222", "123")):
            raw.write_text(invalid)
            with self.assertRaises(ValueError):
                list(delivery(self.path, "example"))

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
