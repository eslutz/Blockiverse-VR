"""Synthetic receipts only. Run with Python 3.10+ from any directory."""

import json
from pathlib import Path
import runpy
from tempfile import TemporaryDirectory
import unittest


ROUTE = runpy.run_path(str(Path(__file__).with_name("compare-quest-review-routes.py")))


class RouteComparisonTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)

    def receipt(self, build, run, ms=14, edit=None):
        stages = []
        for name in ROUTE["STAGES"]:
            leg = dict.fromkeys(ROUTE["COUNTERS"], 0)
            leg.update(name=name, weather="Clear", phase=.25, seconds=60, frames=4200, fps=70,
                       to=dict(x=180, y=324))
            leg["from"] = dict(x=180, y=216)
            for key in ROUTE["TIMINGS"]:
                leg[key] = dict(samples=4200, p50=ms, p95=ms+2, p99=ms+4, max=ms+5)
            stages.append(leg)
        record = dict(package="dev.ericslutz.blockiversevr.review", status="complete", seed=6401,
                      build=build, run=run, device="Quest 3", unity="6000.7", viewChunks=10,
                      eyeWidth=2000, eyeHeight=2000, hz=72, foveation=.5, legs=stages)
        if edit:
            edit(record)
        path = self.folder / f"{run}.json"
        path.write_text(json.dumps(record), encoding="utf-8-sig")
        return ROUTE["read_receipt"](path)

    def test_paired_changes_preserve_missing_counters_and_environment_caveats(self):
        def unavailable(record):
            uphill = record["legs"][2]
            uphill["thermalStatus"] = uphill["dropped"] = -1
            uphill.update(weather="Rain", phase=.29, gpuFrameMs={"samples": 0})
        baseline = [self.receipt("a", f"a{i}", value) for i, value in enumerate((10, 20, 30))]
        candidate = [self.receipt("b", f"b{i}", value, unavailable)
                     for i, value in enumerate((8, 29, 28))]
        result = ROUTE["compare"](baseline, candidate)
        self.assertEqual(len(result["stages"]), 11)
        leg = result["stages"][2]
        self.assertEqual(leg["name"], "uphill")
        self.assertEqual(len(leg["caveats"]), 9)
        self.assertEqual(leg["metrics"]["intervalMs.p95"],
                         dict(pairs=3, baseline=22, candidate=30, delta=-2))
        self.assertIsNone(leg["metrics"]["gpuFrameMs.p99"]["candidate"])
        self.assertEqual(leg["metrics"]["dropped"]["pairs"], 0)
        self.assertEqual(leg["metrics"]["xrGpuMs.p50"]["delta"], -2)
        self.assertEqual(leg["metrics"]["gcBytes.max"]["pairs"], 3)
        self.assertFalse(result["stages"][0]["caveats"])

    def test_incomplete_stale_and_mismatched_measurements_are_rejected(self):
        baseline = self.receipt("a", "first")
        for change in (
            lambda r: r.update(run="first"), lambda r: r.update(build="a"),
            lambda r: r.update(status="running"), lambda r: r.update(seed=42),
            lambda r: r.update(hz=90), lambda r: r.update(foveation=.1),
            lambda r: r.update(profileStages=True), lambda r: r.update(profileStages="false"),
            lambda r: r.update(presenceOverridden=True), lambda r: r.update(presenceOverridden="false"),
            lambda r: r["legs"].pop(), lambda r: r["legs"].reverse(),
            lambda r: r["legs"][0]["from"].update(x=5),
            lambda r: r["legs"][0].update(seconds=20, fps=210),
            lambda r: r["legs"][0]["intervalMs"].update(samples=1),
            lambda r: r["legs"][1]["gpuFrameMs"].update(p99=0),
            lambda r: r["legs"][2]["cpuFrameMs"].update(max=float("nan")),
        ):
            with self.subTest(change=change), self.assertRaises(ValueError):
                ROUTE["compare"]([baseline], [self.receipt("b", "second", edit=change)])

    def test_refresh_rate_allows_measurement_noise_but_not_another_rate(self):
        baseline = self.receipt("a", "first", edit=lambda r: r.update(hz=72.00070190429688))
        ROUTE["compare"]([baseline], [self.receipt("b", "near", edit=lambda r: r.update(hz=72.00066375732422))])
        for hz in (72.05, 71.9, 80):
            with self.subTest(hz=hz), self.assertRaises(ValueError):
                ROUTE["compare"]([baseline], [self.receipt("b", f"far{hz}", edit=lambda r: r.update(hz=hz))])

    def test_timing_gate_rejects_too_few_pairs_and_noninterleaved_or_unmatched_runs(self):
        def run(build, index):
            stamp = f"2026-12-24T{index:02d}:00:00.0000000Z"
            return self.receipt(build, f"{build}{index}", edit=lambda r: r.update(utc=stamp))

        def check(a, b):
            ROUTE["require_matched"](a, b, ROUTE["compare"](a, b))

        baseline = [run("a", i) for i in (0, 2, 4)]
        candidate = [run("b", i) for i in (1, 3, 5)]
        check(baseline, candidate)
        with self.assertRaises(ValueError):
            check(baseline[:2], candidate[:2])
        with self.assertRaises(ValueError):
            check(baseline, [run("b", i) for i in (6, 7, 8)])
        for key, value in (("weather", "Rain"), ("phase", .38), ("thermalStatus", -1)):
            previous = candidate[0]["legs"][0][key]
            candidate[0]["legs"][0][key] = value
            with self.assertRaises(ValueError):
                check(baseline, candidate)
            candidate[0]["legs"][0][key] = previous
        for run_data in baseline + candidate:
            run_data["profileStages"] = True
        with self.assertRaises(ValueError):
            check(baseline, candidate)

    def test_optional_stage_profiles_handle_missing_and_new_markers(self):
        def profile(record):
            record["profileStages"] = True
            leg = record["legs"][2]
            leg["stages"] = [dict(name="Build", cpuMs=leg["cpuFrameMs"]),
                             dict(name="Unobserved", cpuMs={"samples": 0})]
            if record["build"] == "b":
                leg["stages"].append(dict(name="Upload", cpuMs=leg["cpuFrameMs"]))
        baseline = self.receipt("a", "first", 15, profile)
        candidate = self.receipt("b", "second", 13, profile)
        report = ROUTE["compare"]([baseline], [candidate])
        self.assertIs(report["settings"]["profileStages"], True)
        uphill = report["stages"][2]
        self.assertEqual(uphill["metrics"]["stage.Build.cpuMs.p95"]["delta"], -2)
        self.assertEqual(uphill["metrics"]["stage.Unobserved.cpuMs.max"]["pairs"], 0)
        self.assertIsNone(uphill["metrics"]["stage.Upload.cpuMs.p99"]["delta"])
        self.assertEqual(uphill["metrics"]["stage.Upload.cpuMs.p99"]["candidate"], 17)
        self.assertIsNone(uphill["metrics"]["stage.Upload.cpuMs.p99"]["baseline"])
        self.assertIn("baseline markers unavailable: Unobserved, Upload", uphill["caveats"][0])
        self.assertEqual(report["stages"][0]["metrics"]["stage.Build.cpuMs.p50"]["pairs"], 0)


if __name__ == "__main__":
    unittest.main()
