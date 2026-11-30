"""OpenAI Images requests and a durable, local spending and candidate ledger."""

import base64
import hashlib
import json
import os
import re
import sqlite3
import time
import uuid
from datetime import datetime, timezone
from http.client import HTTPException
from io import BytesIO
from pathlib import Path
from urllib.error import HTTPError, URLError
from urllib.request import HTTPRedirectHandler, Request, build_opener


# Standard direct Images API prices in microdollars per token, verified 2026-11-30.
# https://developers.openai.com/api/docs/pricing
PRICES = {
    "gpt-image-2.6-flare": (5, 8, 30),
    "gpt-image-2.6-sunburst": (5, 8, 30),
    "gpt-image-2.5-flare": (5, 8, 30),
    "gpt-image-2.5-sunburst": (5, 8, 30),
    "gpt-image-2": (5, 8, 30),
}
QUALITIES = ("low", "medium", "high", "xhigh", "max")
SIZES = ("1024x1024", "1024x1536", "1536x1024")
# Conservative per-request reservations for the supported sizes. This is a local
# control against estimated token spend. The image endpoint has no dollar cap.
OUTPUT_RESERVE = dict(zip(QUALITIES, (250_000, 500_000, 1_000_000, 1_500_000, 2_000_000)))
PILOT_BUDGET = 10_000_000
OPENAI_IMAGES = "https://api.openai.com/v1/images/"
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
FORMATS = {"PNG": "image/png", "JPEG": "image/jpeg", "WEBP": "image/webp"}


def digest(data):
    return hashlib.sha256(data).hexdigest()


def json_text(value):
    return json.dumps(value, sort_keys=True, ensure_ascii=False, indent=2)


def timestamp():
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


def image_library():
    try:
        from PIL import Image
    except ImportError as error:
        raise ValueError("Image validation requires Pillow. See docs/art-direction/ai-asset-pipeline.md.") from error
    return Image


def read_reference(path, repository):
    path = path.resolve(strict=True)
    # Reject large files before reading or decoding them.
    if path.stat().st_size > 8 * 1024 * 1024:
        raise ValueError(f"Reference exceeds 8 MiB: {path.name}")
    data = path.read_bytes()
    library = image_library()
    try:
        with library.open(BytesIO(data)) as image:
            media_type = FORMATS.get(image.format)
            if not media_type or max(image.size) > 1536:
                raise ValueError(f"Use a PNG, JPEG, or WebP reference no larger than 1536 px per edge: {path.name}")
            image.verify()
    except library.DecompressionBombError as error:
        raise ValueError(f"Reference dimensions are too large: {path.name}") from error
    label = path.relative_to(repository).as_posix() if path.is_relative_to(repository) else path.name
    return {"path": label, "sha256": digest(data), "media_type": media_type}, data


def request_key(spec):
    return digest(json_text(spec).encode("utf-8"))


def reservation(spec):
    # Allow $0.025 for prompt tokens and $0.075 per bounded reference.
    return OUTPUT_RESERVE[spec["quality"]] + 25_000 + 75_000 * len(spec["references"])


def measured_cost(model, usage):
    """Convert reported tokens at uncached Standard prices, or retain the reserve."""
    if not isinstance(usage, dict):
        return None
    output = usage.get("output_tokens")
    total_input = usage.get("input_tokens")
    if not all(type(value) is int and value >= 0 for value in (total_input, output)) or output == 0:
        return None
    text_rate, image_rate, output_rate = PRICES[model]
    details = usage.get("input_tokens_details")
    if not isinstance(details, dict) or not all(
        type(details.get(field)) is int and details[field] >= 0 for field in ("text_tokens", "image_tokens")
    ):
        return total_input * max(text_rate, image_rate) + output * output_rate
    text = details["text_tokens"]
    image = details["image_tokens"]
    unclassified = max(0, total_input - text - image)
    return text * text_rate + (image + unclassified) * image_rate + output * output_rate


def load_key(repository):
    key = os.environ.get("OPENAI_API_KEY", "").strip()
    key_path = os.environ.get("BLOCKIVERSE_OPENAI_KEY_FILE")
    if not key and key_path:
        path = Path(key_path).expanduser()
        if not path.is_absolute() or path.resolve().is_relative_to(repository):
            raise ValueError("BLOCKIVERSE_OPENAI_KEY_FILE must point to an absolute path outside the repository.")
        key = path.read_text(encoding="utf-8-sig").strip()
        if key.startswith("OPENAI_API_KEY="):
            key = key.split("=", 1)[1].strip().strip("\"'")
    if not re.fullmatch(r"sk-[A-Za-z0-9_-]{16,}", key):
        raise ValueError("No usable OpenAI API key is configured for this process.")
    return key


class ImageRequestError(Exception):
    def __init__(self, message, status, request_id=None, delay=0):
        super().__init__(message)
        self.status = status
        self.request_id = request_id
        self.delay = delay


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def multipart(fields, references, inputs):
    boundary = uuid.uuid4().hex
    chunks = []
    for field, value in fields.items():
        chunks.append(f'--{boundary}\r\nContent-Disposition: form-data; name="{field}"\r\n\r\n{value}\r\n'.encode())
    for index, (reference, data) in enumerate(zip(references, inputs, strict=True)):
        kind = reference["media_type"]
        chunks.extend((
            (f'--{boundary}\r\nContent-Disposition: form-data; name="image[]"; '
             f'filename="reference-{index}.{kind.split("/")[1]}"\r\nContent-Type: {kind}\r\n\r\n').encode(),
            data, b"\r\n",
        ))
    chunks.append(f"--{boundary}--\r\n".encode())
    return f"multipart/form-data; boundary={boundary}", b"".join(chunks)


def routing_headers():
    headers = {}
    for variable, header in (("OPENAI_ORG_ID", "OpenAI-Organization"), ("OPENAI_PROJECT_ID", "OpenAI-Project")):
        value = os.environ.get(variable, "").strip()
        if value:
            if not re.fullmatch(r"[A-Za-z0-9_-]+", value):
                raise ValueError(f"Invalid {variable}.")
            headers[header] = value
    return headers


def request_image(spec, inputs, key):
    """Send exactly one request. A timeout or ambiguous response is never retried."""
    fields = {field: spec[field] for field in ("model", "quality", "size", "background", "prompt")}
    fields.update(n=1, output_format="png")
    endpoint = "generations"
    if inputs:
        endpoint = "edits"
        content_type, body = multipart(fields, spec["references"], inputs)
    else:
        content_type, body = "application/json", json.dumps(fields).encode("utf-8")
    headers = {**routing_headers(), "Authorization": f"Bearer {key}", "Content-Type": content_type}
    request = Request(OPENAI_IMAGES + endpoint, data=body, headers=headers)
    request_id = None
    library = image_library()
    try:
        with build_opener(NoRedirect()).open(request, timeout=240) as response:
            request_id = response.headers.get("x-request-id")
            reply = json.loads(response.read(32 * 1024 * 1024))
    except HTTPError as error:
        request_id = error.headers.get("x-request-id")
        delay = 2
        if error.code == 429:
            try:
                detail = json.loads(error.read(65536)).get("error", {})
                if detail.get("code") in {"insufficient_quota", "billing_hard_limit_reached", "credit_balance_exhausted"}:
                    raise ImageRequestError("OpenAI reported insufficient quota or a billing limit.", "rejected", request_id)
                wait = error.headers.get("Retry-After", "")
                if wait.isdecimal():
                    delay = int(wait)
            except (ValueError, AttributeError):
                pass
        if error.code == 429 and delay <= 30:
            raise ImageRequestError("OpenAI rate limit.", "rate_limited", request_id, delay) from None
        status = "rejected" if 400 <= error.code < 500 and error.code not in (408, 409) else "uncertain"
        raise ImageRequestError(f"OpenAI Images returned HTTP {error.code}.", status, request_id) from None
    except (URLError, OSError, ValueError, HTTPException) as error:
        raise ImageRequestError("OpenAI response could not be confirmed.", "uncertain", request_id) from error
    try:
        result, = reply["data"]
        raw = base64.b64decode(result["b64_json"], validate=True)
        width, height = (int(value) for value in spec["size"].split("x"))
        if not raw.startswith(PNG_SIGNATURE):
            raise ValueError("Expected PNG")
        with library.open(BytesIO(raw)) as image:
            if image.format != "PNG" or image.size != (width, height):
                raise ValueError("Unexpected image format or dimensions")
            image.verify()
    except (KeyError, ValueError, TypeError, OSError, library.DecompressionBombError) as error:
        raise ImageRequestError("OpenAI returned no valid PNG for the requested dimensions.", "uncertain", request_id) from error
    return raw, reply.get("usage"), request_id, result.get("revised_prompt")


class Ledger:
    def __init__(self, path, read_only=False):
        self.connection = sqlite3.connect(
            path.resolve().as_uri() + "?mode=ro" if read_only else path,
            uri=read_only,
        )
        self.connection.row_factory = sqlite3.Row
        if not read_only:
            self.connection.executescript("""
                CREATE TABLE IF NOT EXISTS attempts (
                    id INTEGER PRIMARY KEY, job TEXT NOT NULL, spec TEXT NOT NULL,
                    status TEXT NOT NULL, reserved INTEGER NOT NULL, debit INTEGER NOT NULL,
                    started_at TEXT NOT NULL, finished_at TEXT, request_id TEXT, usage TEXT,
                    revised_prompt TEXT, error TEXT, png BLOB, sha256 TEXT
                );
                CREATE INDEX IF NOT EXISTS attempt_job ON attempts(job, id);
            """)

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        self.connection.close()

    def total(self):
        return self.connection.execute("SELECT COALESCE(SUM(debit), 0) FROM attempts").fetchone()[0]

    def latest(self, job):
        return self.connection.execute(
            """SELECT id, status, (SELECT COUNT(*) FROM attempts WHERE job = ?) AS attempt_count
               FROM attempts WHERE job = ? ORDER BY id DESC LIMIT 1""", (job, job),
        ).fetchone()

    def reserve(self, job, spec, budget, retries):
        amount = reservation(spec)
        with self.connection:
            self.connection.execute("BEGIN IMMEDIATE")
            history = self.connection.execute(
                "SELECT status FROM attempts WHERE job = ? ORDER BY id DESC", (job,),
            ).fetchall()
            if history and history[0]["status"] == "complete":
                return None
            if history and history[0]["status"] != "rate_limited":
                raise ValueError(f"{job}: previous request is {history[0]['status']}. Inspect usage before creating a new round.")
            if len(history) > retries:
                raise ValueError(f"{job}: retry limit reached.")
            if self.total() + amount > budget:
                raise ValueError(f"{job}: request reservation would exceed the spending limit.")
            return self.connection.execute(
                "INSERT INTO attempts (job, spec, status, reserved, debit, started_at) VALUES (?, ?, ?, ?, ?, ?)",
                (job, json_text(spec), "reserved", amount, amount, timestamp()),
            ).lastrowid

    def fail(self, attempt, error):
        with self.connection:
            self.connection.execute("""
                UPDATE attempts SET status = ?, debit = CASE WHEN ? IN ('rate_limited', 'rejected') THEN 0 ELSE reserved END,
                    finished_at = ?, request_id = ?, error = ? WHERE id = ?
            """, (error.status, error.status, timestamp(), error.request_id, str(error), attempt))

    def complete(self, attempt, raw, usage, request_id, revised_prompt, model):
        with self.connection:
            self.connection.execute("""
                UPDATE attempts SET status = 'complete', debit = COALESCE(?, reserved), finished_at = ?,
                    request_id = ?, usage = ?, revised_prompt = ?, png = ?, sha256 = ? WHERE id = ?
            """, (measured_cost(model, usage), timestamp(), request_id, json_text(usage), revised_prompt,
                  raw, digest(raw), attempt))

    def generate(self, job, spec, inputs, key, budget, retries):
        routing_headers()
        while True:
            attempt = self.reserve(job, spec, budget, retries)
            if attempt is None:
                return
            try:
                raw, usage, request_id, revised_prompt = request_image(spec, inputs, key)
            except ImageRequestError as error:
                self.fail(attempt, error)
                if error.status != "rate_limited":
                    raise
                if self.latest(job)["attempt_count"] <= retries:
                    time.sleep(error.delay)
            else:
                self.complete(attempt, raw, usage, request_id, revised_prompt, spec["model"])
                if self.total() > budget:
                    raise ValueError("Reported usage exceeded the local reservation. Candidate was saved. Generation stopped.")
                return

    def candidate(self, job):
        row = self.connection.execute(
            "SELECT * FROM attempts WHERE job = ? AND status = 'complete'", (job,),
        ).fetchone()
        if row is None:
            raise ValueError(f"No completed candidate for {job}.")
        record = {key: row[key] for key in (
            "job", "started_at", "finished_at", "request_id", "revised_prompt", "sha256",
        )}
        record.update(spec=json.loads(row["spec"]), usage=json.loads(row["usage"]), cost_microusd=row["debit"])
        return record, row["png"]

    def completed_jobs(self):
        return self.connection.execute("SELECT job FROM attempts WHERE status = 'complete' ORDER BY id").fetchall()

    def history(self):
        return [dict(row) for row in self.connection.execute("""
            SELECT job, status, started_at, finished_at, request_id, reserved, debit, error FROM attempts ORDER BY id
        """)]
