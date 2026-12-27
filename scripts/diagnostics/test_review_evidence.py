"""Offline checks for review evidence. Run with python -B scripts/diagnostics/test_review_evidence.py."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from quest_gpu_legs import segments
from quest_delivery import delivery, peaks
from unity_allocations import summarize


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
                        saved.replace("222", "nan"), saved.replace("1.5,7", "inf,7"),
                        saved.replace("222", "123")):
            raw.write_text(invalid)
            with self.assertRaises(ValueError):
                list(delivery(self.path, "example"))

    def test_population_work_only_pairs_counts_with_active_timings(self):
        def row(ms, actors, decisions, nodes):
            return {"Blockiverse.Npc.Advance": str(ms), "interval": "14", "actors": str(actors),
                    "decisions": str(decisions), "localSearches": "2", "localNodes": str(nodes),
                    "deferredPaths": "0"}

        r = peaks([row(0, 64, 9, 3), row(.4, 23, 7, 18), row(.5, 28, 8, 31), row(.7, -1, -1, -1)])
        self.assertEqual((3, 2), (r["decisionSamples"], r["npcMatchedSamples"]))
        self.assertEqual((23, 28), (r["npcActorsMin"], r["npcActorsMax"]))
        self.assertEqual((15, 4, 49, 0), (r["npcDecisions"], r["npcSearches"], r["npcNodes"], r["npcDeferred"]))
        self.assertIsNone(peaks([row(.5, 28, 8, -1)])["npcNodes"])
        self.assertIsNone(peaks([])["npcMatchedSamples"])

    def test_preserve_receipt_budget_and_count_only_long_intervals_for_attribution(self):
        self.make_run(True)
        raw = self.path / "example.frames.csv"
        raw.write_text("leg,interval,elapsed,Blockiverse.Npc.Advance\n"
                       "spawn,13.889,0.01,0\nspawn,13.889,0.02,0.17\nspawn,222,0.24,0.53\n"
                       "camp,13.889,0.01,0\ncamp,13.889,0.02,0\ncamp,222,0.24,0\n")
        for leg in self.receipt["legs"]:
            leg["overBudget"] = 2
        self.report.write_text(json.dumps(self.receipt))
        first, last = delivery(self.path, "example")
        self.assertEqual((2, 1), (first["appOverBudget"], first["longIntervals"]))
        self.assertEqual((2, .53), (first["decisionSamples"], first["decisionActiveP95Ms"]))
        self.assertIsNone(last["decisionActiveP95Ms"])
        self.assertIsNone(first["npcMatchedSamples"])
        cmd = [sys.executable, "-B", str(Path(__file__).with_name("quest_stage_frames.py")), str(raw), "spawn"]
        output = subprocess.check_output(cmd, text=True)
        self.assertIn("over budget (receipt) 2, 1 long interval", output)
        self.assertIn("p95 0.530 ms across 2 nonzero samples", output)
        self.report.unlink()
        self.assertIn("over budget (receipt) unavailable", subprocess.check_output(cmd, text=True))

    def test_cadence_keeps_nominal_ticks_separate_from_strict_gate_and_runtime(self):
        raw = self.make_run(True)
        raw.write_text(raw.read_text().replace("spawn,14,", "spawn,13.889,"))
        self.receipt["legs"][0]["overBudget"] = 3
        self.report.write_text(json.dumps(self.receipt))
        first, _ = delivery(self.path, "example")
        self.assertEqual((100, False), (first["strictOverBudgetPct"], first["appPass"]))
        self.assertEqual(("csv", 1, 33.333, 15),
                         tuple(first[k] for k in ("cadenceSource", "multiPeriodIntervals", "multiPeriodPct", "estimatedExtraPeriods")))
        self.assertEqual(0, first["stalePerSample"])

    def test_timing_only_preserves_full_precision_cadence_and_missing_history(self):
        self.make_run(False)
        first = self.receipt["legs"][0]
        first.update(multiPeriodIntervals=2, estimatedExtraPeriods=3)
        self.report.write_text(json.dumps(self.receipt))
        new, old = delivery(self.path, "example")
        self.assertEqual(("receipt", 2, 3), (new["cadenceSource"], new["multiPeriodIntervals"], new["estimatedExtraPeriods"]))
        self.assertIsNone(old["multiPeriodPct"])
        first["estimatedExtraPeriods"] = 1
        self.report.write_text(json.dumps(self.receipt))
        with self.assertRaises(ValueError):
            list(delivery(self.path, "example"))

    def test_stage_tool_rejects_interleaved_legs_even_with_correct_counts(self):
        raw = self.make_run(True)
        rows = raw.read_text().splitlines()
        rows[2], rows[4] = rows[4], rows[2]
        raw.write_text("\n".join(rows))
        cmd = [sys.executable, "-B", str(Path(__file__).with_name("quest_stage_frames.py")), str(raw)]
        result = subprocess.run(cmd, text=True, capture_output=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("Noncontiguous", result.stderr)

    def test_frame_counts_and_active_percentiles_do_not_require_timing_only_data(self):
        self.make_run(False)
        first, _ = delivery(self.path, "example")
        self.assertEqual(0, first["appOverBudget"])
        self.assertIsNone(first["longIntervals"])
        self.assertIsNone(first["decisionSamples"])
        self.assertIsNone(first["decisionActiveP95Ms"])

    def test_native_lifetime_warnings_are_distinct_from_shutdown_and_managed_allocations(self):
        self.log.write_text("JobTempMemoryLeakValidation: True\nGC.Alloc 464\n"
                            "Internal: deleting an allocation that is older than its permitted lifetime of 4 frames (age = 7)\n"
                            "Batchmode quit successfully invoked - shutting down!\n"
                            "Leak Detected : Persistent allocates 4 individual allocations.\n")
        summary = summarize(self.log)
        self.assertTrue(summary["jobTempValidation"])
        self.assertFalse(summary["nativeStacksConfirmed"])
        self.assertEqual((1, "3/7"), (summary["oldTempWarnings"], summary["linesAndFrameAges"]))
        self.assertEqual(4, summary["shutdownLine"])
        self.assertEqual((1, "5/4"), (summary["persistentWarnings"], summary["linesAndAllocationCounts"]))

    def test_native_stack_capture_can_be_enabled_independently_of_job_validation(self):
        self.log.write_text("Native leak detection mode: EnabledWithStackTrace\n"
                            "Leak Detected : Persistent allocates 4 individual allocations.\n"
                            "Found 3 leak(s) from callstack:\n"
                            "Found 1 leak(s) from callstack:\n")
        summary = summarize(self.log)
        self.assertTrue(summary["nativeStacksConfirmed"])
        self.assertFalse(summary["jobTempValidation"])
        self.assertEqual("2/4", summary["linesAndAllocationCounts"])
        self.assertEqual("3/3 4/1", summary["stackLinesAndCounts"])

    def test_reload_exit_is_a_shutdown_boundary_and_does_not_hide_later_warnings(self):
        self.log.write_text("Post-build assembly reload completed.\n"
                            "Leak Detected : Persistent allocates 1 individual allocations.\n")
        summary = summarize(self.log)
        self.assertEqual(1, summary["shutdownLine"])
        self.assertEqual("2/1", summary["linesAndAllocationCounts"])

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
