"""No Quest required. Run with python -B scripts/diagnostics/test_quest_review.py."""
import contextlib
import io
import json
from pathlib import Path
import tempfile
import unittest

from quest_review import analyze, markdown


class QuestReviewTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.folder = Path(tmp.name)
        self.path = self.folder / "candidate.json"
        self.receipt = dict(status="complete", build="test-build", run="new", seed=6401, device="Quest",
                            hz=72, profileStages=False, automaticResolution=False,
                            utc="2026-12-28T01:00:00.1000000Z", legs=[])
        self.lines = ["12-27 20:00:00.100 I Unity : [ReviewRoute] initializing (0 segments)"]
        for index, name in enumerate(("camp-hard", "camp-soft", "shore-soft", "shore-hard")):
            point = dict(x=1 if name.startswith("camp") else 22, y=10)
            self.receipt["legs"].append(dict(
                name=name, frames=360, seconds=5, fps=72, weather="Clear",
                warmupSeconds=2, phase=.25, to=point, overBudget=3, overBudgetBeyondPrecision=1,
                longestMissStreak=2, multiPeriodIntervals=1, estimatedExtraPeriods=2, emptyColumnFrames=0,
                cpuFrameMs=dict(samples=360, p95=14, max=24), gcBytes=dict(samples=360, p95=64, max=2048),
                lowestViewportScale=1, viewportScale=dict(samples=360, p50=1, max=1),
                thermalStatus=0, gen0Collections=2, visibleLand=8, visibleAir=3, visibleWater=6,
                presentedActors=23, npcShadowCasters=4, **{"from": point}))
            base = index * 10 + 1
            self.lines.append(f"12-27 20:00:{base:02d}.000 [ReviewRoute] running: {name} ({index} segments)")
            # Discarding the first 1.25 s of measured time also excludes
            # a one-second window that partially overlaps setup.
            for i in range(1, 9):
                measured = 4 <= i < 7
                stale = int(i == 5 or i == 6) if measured else 71
                gpu = (10 if name.endswith("soft") else 9) if measured else 98
                self.lines.append(f"12-27 20:00:{base+i:02d}.000 I VrApi : FPS=72/72,Stale={stale},"
                                  f"Stale2/5/10/max=0/0/0/{stale},CPU4/GPU=3/4,1382/492MHz,Temp=38C,App={gpu}ms")
        self.lines.append("12-27 20:00:40.000 [ReviewRoute] complete (4 segments)")
        self.save()

    def save(self, path=None):
        path = path or self.path
        path.write_text(json.dumps(self.receipt), encoding="utf-8")
        path.with_suffix(".log").write_text("\n".join(self.lines), encoding="utf-8")

    def test_only_measured_windows_and_matching_shadow_costs(self):
        result = analyze(self.path)
        leg = result["current"]["legs"]["camp-hard"]
        self.assertEqual((3, 2, 1, 2), (leg["secondsSampled"], leg["stale"], leg["staleBurstMaxFrames"],
                                        leg["consecutiveSecondsWithStale"]))
        self.assertAlmostEqual(leg["strictPct"], 3 / 3.6)
        self.assertAlmostEqual(leg["beyondPrecisionPct"], 1 / 3.6)
        self.assertEqual((2, 2048, 2), (leg["estimatedExtraPeriods"], leg["allocPeak"], leg["gen0Collections"]))
        self.assertEqual((8, 3, 6, 23, 4), tuple(leg[k] for k in
                         ("visibleLand", "visibleAir", "visibleWater", "presentedActors", "npcShadowCasters")))
        self.assertEqual((14, 9, ["4"]), (leg["cpuP95"], leg["gpuP95"], leg["gpuLevel"]))
        for scene in ("camp", "shore"):
            self.assertEqual(result["shadows"][scene]["delta"]["gpuP50"], 1)
            self.assertEqual(result["shadows"][scene]["caveats"], [])
            self.assertEqual(result["shadows"][scene]["gpuMatched"], {
                "4/492": dict(beforeSamples=3, afterSamples=3, deltaP50=1)})
        with contextlib.redirect_stdout(io.StringIO()) as printed:
            markdown(result)
        self.assertIn("Soft minus hard", printed.getvalue())
        json.dumps(result, allow_nan=False)

    def test_do_not_compare_instrumented_graphics_with_an_ordinary_run(self):
        old = self.folder / "old.json"
        self.save(old)
        self.receipt.update(traceGraphics=True)
        self.save()
        with self.assertRaisesRegex(ValueError, "traceGraphics"):
            analyze(self.path, old)
        with contextlib.redirect_stdout(io.StringIO()) as printed:
            markdown(analyze(self.path))
        self.assertIn("diagnosis only", printed.getvalue())

    def test_prior_and_missing_historical_counters(self):
        old = self.folder / "old.json"
        leg = self.receipt["legs"][0]
        del leg["overBudgetBeyondPrecision"], leg["gen0Collections"], leg["visibleAir"]
        leg["fps"] = 71.25
        self.receipt.update(run="old", build="older")
        self.lines = [ln.replace("Stale2/5/10/max=", "unavailable=") for ln in self.lines]
        self.save(old)
        result = analyze(self.path, old)
        before = result["prior"]["legs"]["camp-hard"]
        self.assertIsNone(before["staleBurstMaxFrames"])
        self.assertEqual(before["consecutiveSecondsWithStale"], 2)
        self.assertIsNone(before["gen0Collections"])
        self.assertIsNone(before["visibleAir"])
        pair = result["comparisons"]["camp-hard"]
        self.assertAlmostEqual(pair["delta"]["fps"], .75)
        self.assertIsNone(pair["delta"]["beyondPrecisionPct"])

    def test_report_clock_resolution_and_thermal_changes_without_clean_attribution(self):
        self.receipt["legs"][1].update(lowestViewportScale=.8, thermalStatus=1)
        self.lines = [ln.replace("GPU=3/4", "GPU=3/5") if "App=10ms" in ln else ln for ln in self.lines]
        self.save()
        pair = analyze(self.path)["shadows"]["camp"]
        self.assertEqual(pair["delta"]["gpuP50"], 1)
        self.assertEqual(set(pair["caveats"]), {"gpuLevel", "minScale", "thermal change", "GPU MHz changed"})
        self.assertEqual(pair["gpuMatched"], {})

    def test_same_level_changed_clock_is_not_a_matched_frequency(self):
        self.lines = [ln.replace("492MHz", "528MHz") if "App=10ms" in ln else ln for ln in self.lines]
        self.save()
        pair = analyze(self.path)["shadows"]["camp"]
        self.assertEqual(pair["caveats"], ["GPU MHz changed"])
        self.assertFalse(pair["gpuMatched"])

    def test_missing_window_breaks_the_consecutive_seconds_streak(self):
        self.lines = [line.replace("Stale=0", "Stale=1") if "20:00:05." in line else line
                      for line in self.lines if "20:00:06." not in line]
        self.save()
        row = analyze(self.path)["current"]["legs"]["camp-hard"]
        self.assertEqual(row["sampleGaps"], 1)
        self.assertEqual(row["stale"], 2)
        self.assertEqual(row["consecutiveSecondsWithStale"], 1)

    def test_no_delta_for_different_position(self):
        self.receipt["legs"][2]["from"] = dict(x=2, y=5)
        self.save()
        pair = analyze(self.path)["shadows"]["shore"]
        self.assertIn("from", pair["mismatch"])
        self.assertFalse(pair["delta"])

    def test_reject_wrong_run_clock_and_truncated_log(self):
        lines = self.lines.copy()
        for wrong in ([lines[0].replace("20:00:00", "20:00:07"), *lines[1:]], lines[:10]):
            self.lines = wrong
            self.save()
            with self.assertRaises(ValueError):
                analyze(self.path)

    def test_separate_app_needs_an_explicit_matched_review_prior(self):
        old = self.folder / "review.json"
        self.receipt.update(package="dev.ericslutz.blockiversevr.review", run="original")
        self.save(old)
        self.receipt.update(package="dev.ericslutz.blockiversevr.comparison", run="new")
        self.save()
        with self.assertRaisesRegex(ValueError, "package"):
            analyze(self.path, old)
        with self.assertRaisesRegex(ValueError, "prior"):
            analyze(self.path, side_by_side=True)
        self.assertIn("camp-hard", analyze(self.path, old, side_by_side=True)["comparisons"])
        with self.assertRaisesRegex(ValueError, "package"):
            analyze(old, self.path, side_by_side=True)
        self.receipt.update(automaticResolution=True)
        self.save()
        with self.assertRaisesRegex(ValueError, "automaticResolution"):
            analyze(self.path, old, side_by_side=True)
        for package in ("dev.ericslutz.blockiversevr", "dev.ericslutz.blockiversevr.personaplexpilot"):
            self.receipt.update(automaticResolution=False, package=package)
            self.save()
            with self.assertRaisesRegex(ValueError, "package"):
                analyze(self.path, old, side_by_side=True)

    def test_reject_mismatched_prior_seed(self):
        self.receipt["seed"] = 2718
        old = self.folder / "other.json"
        self.save(old)
        with self.assertRaisesRegex(ValueError, "seed"):
            analyze(self.path, old)

    def test_optional_csv_integrity_draws_and_gc(self):
        self.receipt["profileStages"] = True
        csv = ["leg,elapsed,interval,drawCalls,triangles,GC.Collect"]
        for leg in self.receipt["legs"]:
            leg.update(frames=3, intervalMs=dict(max=15))
            for i in range(3):
                csv.append(f"{leg['name']},{(i+1)*.015},15,{i+3},{i+10},{i*.25}")
        self.save()
        self.assertFalse(analyze(self.path)["current"]["frameCsv"])
        raw = self.path.with_suffix(".frames.csv")
        raw.write_text("\n".join(csv))
        row = analyze(self.path)["current"]["legs"]["shore-soft"]
        self.assertEqual((5, 12, .5), (row["drawCallsP95"], row["trianglesP95"], row["gcMarkerPeakMs"]))
        raw.write_text("\n".join(csv + csv[-1:]))
        with self.assertRaisesRegex(ValueError, "unexpected extra rows"):
            analyze(self.path)

    def test_reject_missing_shadow_partner(self):
        self.receipt["legs"].pop()
        self.lines = [line.replace("complete (4 segments)", "complete (3 segments)") for line in self.lines
                      if "shore-hard" not in line]
        self.save()
        with self.assertRaisesRegex(ValueError, "missing shadow comparison leg"):
            analyze(self.path)

    def test_incomplete_receipt_is_rejected_before_any_metrics(self):
        self.receipt["status"] = "failed"
        self.save()
        with self.assertRaisesRegex(ValueError, "incomplete"):
            analyze(self.path)

    def test_invalid_precision_count(self):
        self.receipt["legs"][0]["overBudgetBeyondPrecision"] = 8
        self.save()
        with self.assertRaisesRegex(ValueError, "Invalid measured counts"):
            analyze(self.path)


if __name__ == "__main__":
    unittest.main()
