"""Fabricated timings only. Never load an actual pilot session or provider."""

import io
import json
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import scorecard


def synthetic(route):
    run = scorecard.template(route)
    run.update(sha="a" * 40, base_sha="a" * 40, evidence_sha256="1" * 64,
               build_sha256="2" * 64, frame_ms=[12, 11, 10])
    run["checks"] = dict.fromkeys(run["checks"], "pass")
    for i, row in enumerate(run["turns"]):
        row["outcome"] = "pass"
        if route == "alpha":
            row.update(choice_ms=60, phase_ms={"playback": 12})
        else:
            row.update(reply_ms=1000 + 10 * i, phase_ms={
                "endpoint": 500, "asr": 70, "model": 90, "tts": 150, "buffer": 40, "playback": 8
            })
    run["turns"][-1]["stop_ms"] = 190
    return run


class ScorecardTests(unittest.TestCase):
    def test_streamed_survival_fixture_excludes_pre_streaming_runs(self):
        run = synthetic("alpha")
        self.assertEqual((run["version"], run["seed"]), (2, 6401))
        self.assertEqual(scorecard.FIXTURE["core_size"], 384)
        self.assertIn("384-block core", scorecard.report([run]))
        old = "1bcf3fdbe88aecbb99ec05fae556c8b9f435097ee4a4ccdbae7f29951f2e934d"
        for stale in (dict(run, version=1), dict(run, fixture_sha256=old)):
            with self.assertRaises(ValueError):
                scorecard.summarize(stale)

    def test_runtime_evidence_requires_frames_and_a_shared_build_within_a_pilot(self):
        run = synthetic("openai_text")
        self.assertIn("3 frames, frame time 11 / 12 ms", scorecard.report([run]))
        self.assertEqual(scorecard.summarize(dict(run, frame_ms=[]))["status"], "Not run")
        other = synthetic("openai_realtime")
        with self.assertRaises(ValueError):
            scorecard.report([run, dict(other, build_sha256="3" * 64)])
        for frames in ([0], [True], [-1], [float("inf")]):
            with self.assertRaises(ValueError):
                scorecard.summarize(dict(run, frame_ms=frames))

    def test_signed_receipt_versions_follow_the_actual_contract(self):
        self.assertIn(scorecard.FIXTURE_ID, scorecard.versions())
        for key, value in (("canon", 999), ("contract", 999), ("version", True)):
            with self.subTest(key=key), patch.dict(scorecard.FIXTURE, {key: value}):
                with self.assertRaises(ValueError):
                    scorecard.versions()

    def test_all_routes_share_the_fixture_and_keep_authored_timings_distinct(self):
        self.assertEqual(scorecard.report([]).count("Not run (no evidence)"), 5)
        table = scorecard.report(synthetic(route) for route in scorecard.ROUTES)
        self.assertEqual(table.count("| Passed |"), 5)
        self.assertIn("| 60 / 60 | - |", table)
        self.assertIn("| - | 1125 / 1230 | 190 / 190 | 1/1 |", table)
        self.assertIn("endpoint 500 / 500", table)
        self.assertIn("local stretch insufficient sample", table)
        self.assertNotIn("What happens", table)

    def test_failed_missed_and_skipped_turns_remain_visible(self):
        run = synthetic("openai_text")
        for i, outcome in enumerate(("miss", "fail", "no_device")):
            turn = run["turns"][i]
            turn.pop("reply_ms")
            turn.pop("phase_ms")
            turn.update(outcome=outcome)
        run["false_triggers"] = 2
        run["checks"]["canon"] = "fail"
        table = scorecard.report([run])
        self.assertIn("| Failed | 23 | 1 | 1 | 1 | 2 |", table)
        self.assertIn("canon fail", table)
        self.assertIn("no_device", table)
        self.assertIn("1140 / 1230", table)

    def test_no_partial_pass_or_unmeasured_stretch_claim(self):
        run = synthetic("personaplex")
        run["turns"].pop()
        self.assertEqual(scorecard.summarize(run)["status"], "Not run")
        run = synthetic("personaplex")
        run["turns"] += run["turns"][:4]
        for i, row in enumerate(run["turns"]):
            row["reply_ms"] = 500
            if 4 <= i < 13:
                row["stop_ms"] = 480
        self.assertIn("local stretch met", scorecard.report([run]))
        run["turns"][4]["stop_ms"] = 800
        run["turns"][5]["stop_ms"] = 800
        self.assertIn("local stretch missed", scorecard.report([run]))

    def test_rejects_mixed_sources_duplicate_routes_and_bad_timing(self):
        alpha, other = synthetic("alpha"), synthetic("openai_realtime")
        other["base_sha"] = "b" * 40
        for runs in (
            [alpha, other], [alpha, alpha], [dict(alpha, seed=4)], [dict(alpha, app=other["app"])],
            [dict(alpha, fixture_sha256="e" * 64)],
            [alpha, dict(synthetic("personaplex"), hardware="quest3")],
        ):
            with self.assertRaises(ValueError):
                scorecard.report(runs)
        for update in ({"choice_ms": -1}, {"reply_ms": 5}, {"stop_ms": True},
                       {"choice_ms": float("nan")}, {"phase_ms": {"asr": 100}}):
            run = synthetic("alpha")
            run["turns"][0].update(update)
            with self.assertRaises(ValueError):
                scorecard.report([run])

    def test_unknown_or_personal_fields_are_rejected_without_echo(self):
        root = Path(self.enterContext(TemporaryDirectory()))
        path = root / "fake.json"
        for location in (lambda r: r, lambda r: r["turns"][0],
                         lambda r: r["turns"][0]["phase_ms"], lambda r: r["checks"]):
            run = synthetic("openai_text")
            location(run)["transcript"] = "never print this"
            path.write_text(json.dumps(run), encoding="utf-8")
            output = io.StringIO()
            with (
                patch("sys.argv", ["scorecard", str(path)]),
                patch("sys.stderr", output), patch("sys.stdout", output),
                self.assertRaises(SystemExit) as error,
            ):
                scorecard.main()
            self.assertEqual(error.exception.code, 2)
            self.assertNotIn("never print this", output.getvalue())
