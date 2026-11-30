"""Regression checks for budget enforcement, retries, and candidate provenance."""

import argparse
import base64
import json
import tempfile
import unittest
from contextlib import redirect_stdout
from io import BytesIO, StringIO
from pathlib import Path
from unittest.mock import patch

import ai_asset_pipeline as pipeline
import ai_image_jobs as jobs


class ImageJobsTest(unittest.TestCase):
    def setUp(self):
        temporary_parent = pipeline.REPOSITORY / ".blockiverse-art"
        temporary_parent.mkdir(exist_ok=True)
        self.temporary = tempfile.TemporaryDirectory(dir=temporary_parent)
        self.addCleanup(self.temporary.cleanup)
        self.work = Path(self.temporary.name).resolve()
        self.ledger_path = self.work / "ledger.sqlite3"
        self.spec = {
            "category": "icons", "asset_id": "raw_rosycopper", "profile": "inventory_icon",
            "model": "gpt-image-2.6-flare", "quality": "low", "size": "1024x1024",
            "background": "transparent", "prompt": "Copper test fixture.", "references": [],
        }
        self.job = jobs.request_key(self.spec)
        self.png = self.figure()

    def figure(self):
        png = BytesIO()
        image = jobs.image_library().new("RGBA", (1024, 1024))
        image.paste((210, 107, 67, 255), (280, 210, 756, 710))
        image.save(png, format="PNG")
        return png.getvalue()

    def test_spend_reservation_is_visible_before_request(self):
        reserve = jobs.reservation(self.spec)
        new_spec = {**self.spec, "prompt": "Second request."}
        with jobs.Ledger(self.ledger_path) as submitter, jobs.Ledger(self.ledger_path) as other:
            submitter.reserve(self.job, self.spec, reserve, 1)
            with self.assertRaisesRegex(ValueError, "reserved"):
                other.reserve(self.job, self.spec, reserve, 1)
            with self.assertRaisesRegex(ValueError, "spending limit"):
                other.reserve(jobs.request_key(new_spec), new_spec, reserve, 1)

    def test_retry_budget_persists_after_restart(self):
        limited = jobs.ImageRequestError("Rate limit", "rate_limited", "mock-rate-limit", 0)
        with jobs.Ledger(self.ledger_path) as ledger, patch.object(jobs, "request_image", side_effect=limited) as send:
            with self.assertRaisesRegex(ValueError, "retry limit"):
                ledger.generate(self.job, self.spec, [], "test", jobs.PILOT_BUDGET, 1)
            self.assertEqual(send.call_count, 2)
            self.assertEqual(ledger.total(), 0)
        with jobs.Ledger(self.ledger_path) as ledger, patch.object(jobs, "request_image") as send:
            with self.assertRaisesRegex(ValueError, "retry limit"):
                ledger.generate(self.job, self.spec, [], "test", jobs.PILOT_BUDGET, 1)
            send.assert_not_called()

    def test_uncertain_request_retains_budget_and_is_not_resubmitted(self):
        timeout = jobs.ImageRequestError("Timeout", "uncertain", "mock-timeout")
        with jobs.Ledger(self.ledger_path) as ledger, patch.object(jobs, "request_image", side_effect=timeout) as send:
            with self.assertRaises(jobs.ImageRequestError):
                ledger.generate(self.job, self.spec, [], "test", jobs.PILOT_BUDGET, 2)
            with self.assertRaisesRegex(ValueError, "uncertain"):
                ledger.generate(self.job, self.spec, [], "test", jobs.PILOT_BUDGET, 2)
            self.assertEqual(send.call_count, 1)
            self.assertEqual(ledger.total(), jobs.reservation(self.spec))

    def test_cache_can_restore_candidate_and_preserves_disk_edits(self):
        usage = {"input_tokens": 11, "output_tokens": 100,
                 "input_tokens_details": {"text_tokens": 8, "image_tokens": 3}}
        with jobs.Ledger(self.ledger_path) as ledger, patch.object(
            jobs, "request_image", return_value=(self.png, usage, "mock-image", None),
        ) as send:
            ledger.generate(self.job, self.spec, [], "test", jobs.PILOT_BUDGET, 0)
            path, _ = pipeline.materialize(ledger, self.job, self.work)
            path.unlink()
            ledger.generate(self.job, self.spec, [], "test", jobs.PILOT_BUDGET, 0)
            pipeline.materialize(ledger, self.job, self.work)
            self.assertEqual(path.read_bytes(), self.png)
            self.assertEqual(ledger.total(), 3064)
            self.assertEqual(send.call_count, 1)
            path.write_bytes(b"user edit")
            with self.assertRaisesRegex(ValueError, "differs"):
                pipeline.materialize(ledger, self.job, self.work)
            self.assertEqual(path.read_bytes(), b"user edit")

    def test_refinement_uses_cached_parent_bytes_and_records_lineage(self):
        direction = pipeline.read_json(pipeline.DIRECTION)
        args = argparse.Namespace(
            quality="low", model=self.spec["model"], size=self.spec["size"], round="warmer",
            profile=None, reference=[], catalog_references=False, prompt="Make the metallic faces warmer.",
        )
        asset = {
            "category": "icons", "id": "raw_rosycopper", "name": "Raw Rosycopper",
            "profile": "inventory_icon",
        }
        parent = ({"job": self.job, "sha256": jobs.digest(self.png), "spec": self.spec}, self.png)
        spec, inputs = pipeline.spec_for(asset, {}, args, direction, 1, parent)
        self.assertEqual(spec["operation"], "edit")
        self.assertEqual(spec["parent_job"], self.job)
        self.assertEqual(spec["references"][0]["sha256"], jobs.digest(self.png))
        self.assertEqual(inputs, [self.png])

    def test_openai_generation_and_edit_requests(self):
        reference = {"media_type": "image/png", "sha256": jobs.digest(self.png)}
        for endpoint, refs, inputs in (
            ("generations", [], []), ("edits", [reference], [self.png]),
        ):
            with self.subTest(endpoint=endpoint), patch.object(jobs, "build_opener") as opener:
                response = opener.return_value.open.return_value.__enter__.return_value
                response.headers = {"x-request-id": "mock-http"}
                response.read.return_value = json.dumps({
                    "data": [{"b64_json": base64.b64encode(self.png).decode()}],
                }).encode()
                raw, _, request_id, _ = jobs.request_image({**self.spec, "references": refs}, inputs, "mock-key")
                request = opener.return_value.open.call_args.args[0]
                self.assertEqual(request.full_url, jobs.OPENAI_IMAGES + endpoint)
                self.assertEqual(request.get_method(), "POST")
                if refs:
                    self.assertIn(b'name="image[]"', request.data)
                    self.assertIn(self.png, request.data)
                else:
                    self.assertEqual(json.loads(request.data)["n"], 1)
                self.assertEqual(request_id, "mock-http")
                self.assertEqual(raw, self.png)

    def test_dry_run_and_mocked_cli_review_leave_production_unchanged(self):
        arguments = ["generate", "--asset", "icons:raw_rosycopper"]
        icon = pipeline.REPOSITORY / "Assets/Blockiverse/Art/Textures/Items/raw_rosycopper.png"
        original = jobs.digest(icon.read_bytes())
        stdout = StringIO()
        with patch.object(pipeline, "WORK", self.work), redirect_stdout(stdout), patch.object(
            jobs, "request_image", return_value=(self.png, None, "mock-review", None),
        ) as send, patch.object(pipeline, "load_key", return_value="mock-key"):
            self.assertEqual(pipeline.main(arguments + ["--dry-run"]), 0)
            job = json.loads(stdout.getvalue())["jobs"][0]["job"]
            self.assertFalse(self.ledger_path.exists())
            send.assert_not_called()
            self.assertEqual(pipeline.main(arguments + ["--execute"]), 0)
            self.assertEqual(pipeline.main(arguments + ["--execute"]), 0)
            self.assertEqual(pipeline.main(["preview", "--job", job]), 0)
            self.assertEqual(pipeline.main(["approve", job, "--reviewer", "Fixture reviewer"]), 0)
            self.assertEqual(send.call_count, 1)
        receipt = self.work / "approved/inventory_icon/raw_rosycopper/approval.json"
        record = json.loads(receipt.read_text(encoding="utf-8"))
        self.assertEqual(record["provenance"]["job"], job)
        self.assertEqual(record["source_sha256"], jobs.digest(self.png))
        self.assertEqual(jobs.digest(icon.read_bytes()), original)
        self.assertTrue((self.work / "review/contact-sheet.png").is_file())


if __name__ == "__main__":
    unittest.main()
