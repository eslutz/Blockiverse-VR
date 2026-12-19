"""Use only existing authored clips and isolated, temporary review folders."""

import csv
import io
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase
from unittest.mock import patch

import align_cast
import author
import recordings as cast
from provider import decode


class StoryRecordingTests(TestCase):
    @classmethod
    def setUpClass(cls):
        # Use two original, recorded lines per resident as a miniature cast.
        # Reimport the second line through the external path without synthesis.
        bank = io.BytesIO(align_cast.ASSET.read_bytes())
        assert bank.read(4) == align_cast.MAGIC
        cls.root = author.OUTPUT
        cls.original, cls.incoming = {}, {}
        for r in author.stock():
            start = bank.tell()
            n = bank.read(1)[0]
            assert bank.read(n).decode() == r.file[:-4]
            bank.read(32)
            count = int.from_bytes(bank.read(4), "little")
            track = bank.read((count + 239) // 240)
            if r.scene != "Speak":
                continue
            if r.resident not in cls.original:
                if r.tone == "warm":
                    cls.original[r.resident] = r, bank.getvalue()[start:bank.tell()]
            else:
                cls.incoming.setdefault(r.resident, (r, track))

    def setUp(self):
        temp = Path(self.enterContext(TemporaryDirectory()))
        self.stage = temp / "review"
        for module, key, name in (
            (author, "OUTPUT", "speech"),
            (author, "STORIES", "stories.json"),
            (author, "CUES", "performances.txt"),
            (author, "APPROVALS", "approved.json"),
            (align_cast, "ASSET", "timing.bytes"),
            (cast, "MANIFEST", "script.json"),
        ):
            self.enterContext(patch.object(module, key, temp / name))
        self.stock = [r for r, _ in self.original.values()]
        self.enterContext(patch.object(author, "stock", side_effect=self.stock.copy))
        self.enterContext(patch("builtins.print"))
        self.initial = align_cast.MAGIC + b"".join(raw for _, raw in self.original.values())
        align_cast.ASSET.write_bytes(self.initial)
        author.CUES.write_text(author.cues(self.stock), encoding="utf-8")
        for r in self.stock:
            path = author.OUTPUT / r.file
            path.parent.mkdir(parents=True)
            path.write_bytes((self.root / r.file).read_bytes())
            author.unity_settings(path)
        lines = []
        for r, track in self.incoming.values():
            lines.append(dict(
                id=r.resident + ".day", text=r.text, resident=r.resident,
                scene="day", unlock="met", tone=r.tone, pronunciation="Natural", fact="light.retreat",
            ))
            path = self.stage / r.file
            path.parent.mkdir(parents=True)
            path.write_bytes((self.root / r.file).read_bytes())
            path.with_suffix(".poses").write_text("".join(str(v >> 4) for v in track))
        fact = dict(id="light.retreat", scope="common", resident="", truth="canon",
                    source="Test fixture", unlock="met", text="Bright light makes threats retreat.")
        self.story = {"version": 1, "facts": [fact], "lines": lines}
        author.STORIES.write_bytes(cast.encode(self.story))
        self.script = cast.manifest(self.stock)
        cast.MANIFEST.write_bytes(cast.encode(self.script))
        self.form = self.stage / "review.json"

    def run_tool(self, *args):
        with patch("sys.argv", ["recordings.py", *map(str, args)]), patch("sys.stderr", io.StringIO()):
            cast.main()

    def approve_fixture(self):
        self.run_tool("--review", self.stage)
        form = decode(self.form.read_bytes())
        for row in form["takes"]:
            self.assertIs(row["approved"], False)
            row["approved"] = True
        self.form.write_bytes(cast.encode(form))

    def test_release_requires_entire_manifest_and_retains_original_bank(self):
        self.run_tool()
        with self.assertRaises(SystemExit):
            self.run_tool("--release")
        self.approve_fixture()
        self.run_tool("--import-reviewed", self.stage)
        self.run_tool("--release")
        self.run_tool("--import-reviewed", self.stage)
        self.run_tool("--release")
        self.assertEqual(len(author.dialogue()), 20)
        data = align_cast.ASSET.read_bytes()
        self.assertTrue(data.startswith(self.initial))
        align_cast.verify([{"file": r.file} for r in author.dialogue()], data)
        # Even a well-formed change in one jaw level must invalidate the check.
        align_cast.ASSET.write_bytes(data[:-2] + bytes([data[-2] ^ 1]) + data[-1:])
        with self.assertRaises(SystemExit):
            self.run_tool("--release")
        align_cast.ASSET.write_bytes(data)
        self.run_tool("--release")
        self.story["lines"].pop()
        author.STORIES.write_bytes(cast.encode(self.story))
        with self.assertRaises(SystemExit):
            self.run_tool("--release")

    def test_invalid_stories_block_release_even_after_approval(self):
        self.approve_fixture()
        self.run_tool("--import-reviewed", self.stage)
        self.run_tool("--release")
        fact = self.story["facts"][0]
        resident = self.story["lines"][0]["resident"]
        # Only facts or the version change. Every take and subtitle remains approved.
        for invalid in (
            {"version": 1, "lines": self.story["lines"]},
            dict(self.story, version=True), dict(self.story, version=1.0),
            dict(self.story, facts=[]), dict(self.story, facts=None),
            dict(self.story, facts=[fact, fact]),
            *(dict(self.story, facts=[dict(fact, **update)]) for update in (
                {"id": "unknown"}, {"scope": "invalid"}, {"resident": resident},
                {"scope": "discovery"}, {"scope": "resident", "resident": resident},
                {"truth": "guess"}, {"unlock": "missing"}, {"unlock": "night"},
                {"source": ""}, {"text": False},
            )),
        ):
            with self.subTest(version=invalid["version"], facts=invalid.get("facts")):
                author.STORIES.write_bytes(cast.encode(invalid))
                with self.assertRaises(SystemExit):
                    self.run_tool("--release")

    def test_scoped_fact_links_must_be_owned_and_reachable(self):
        line = self.story["lines"][0]
        fact = dict(self.story["facts"][0], id=line["id"], resident=line["resident"], scope="discovery")
        self.story["facts"].append(fact)
        line["fact"] = fact["id"]
        author.STORIES.write_bytes(cast.encode(self.story))
        self.assertEqual(cast.manifest(self.stock)["lines"][0]["fact"], line["id"])
        for link in (None, "", "missing", True):
            line["fact"] = link
            author.STORIES.write_bytes(cast.encode(self.story))
            with self.assertRaises(ValueError):
                cast.manifest(self.stock)

    def test_one_missing_approval_or_changed_subtitle_prevents_all_writes(self):
        self.approve_fixture()
        original = decode(self.form.read_bytes())
        for key, value in (
            ("approved", False), ("approved", 1), ("text", "Changed."), ("wav_sha256", "0" * 64),
            ("timing_sha256", "0" * 64),
        ):
            with self.subTest(key=key):
                form = decode(cast.encode(original))
                form["takes"][-1][key] = value
                self.form.write_bytes(cast.encode(form))
                with self.assertRaises(ValueError):
                    cast.publish(self.script, self.stock, self.stage)
        self.assertFalse(author.APPROVALS.exists())
        self.assertEqual(align_cast.ASSET.read_bytes(), self.initial)
        self.assertEqual(len(list(author.OUTPUT.rglob("*.wav"))), len(self.stock))

    def test_stale_direction_and_duplicate_audio_are_rejected(self):
        self.approve_fixture()
        self.script["lines"][0]["unlock"] = "other"
        with self.assertRaisesRegex(ValueError, "changed direction"):
            cast.publish(self.script, self.stock, self.stage)
        self.script = cast.manifest(self.stock)
        first, second = (self.stage / r["file"] for r in self.script["lines"][:2])
        second.write_bytes(first.read_bytes())
        second.with_suffix(".poses").write_bytes(first.with_suffix(".poses").read_bytes())
        self.form.unlink()
        self.approve_fixture()
        with self.assertRaisesRegex(ValueError, "Duplicate recording"):
            cast.publish(self.script, self.stock, self.stage)
        self.assertFalse(author.APPROVALS.exists())

    def test_noncanonical_audio_and_bad_motion_are_rejected(self):
        path = self.stage / self.script["lines"][0]["file"]
        wav = path.read_bytes()
        poses = path.with_suffix(".poses").read_text()
        for sound in (b"bad", wav[:-1], wav[:24] + bytes(4) + wav[28:],
                      author.encode_wav(bytes(48000)), wav[:44] + b"\xff\x7f" + wav[46:]):
            with self.assertRaises(ValueError):
                cast.movement(sound, poses)
        for motion in (poses[1:], poses + "0", "0" * len(poses), "9" + poses[1:]):
            with self.assertRaises(ValueError):
                cast.movement(wav, motion)

    def test_wav_only_drafts_preserve_existing_cues_and_never_approve(self):
        first, second = (self.stage / r["file"] for r in self.script["lines"][:2])
        path = first.with_suffix(".poses")
        path.unlink()
        original = first.read_bytes()
        reviewed = second.with_suffix(".poses").read_bytes()
        self.run_tool("--draft-timing", self.stage)
        self.assertEqual(first.read_bytes(), original)
        self.assertEqual(second.with_suffix(".poses").read_bytes(), reviewed)
        poses = path.read_text("ascii").strip()
        self.assertGreater(len(set(poses)), 2)
        cast.movement(original, poses)
        self.assertFalse(self.form.exists())
        self.assertFalse(author.APPROVALS.exists())
        self.run_tool("--review", self.stage)
        with self.assertRaises(SystemExit):
            self.run_tool("--import-reviewed", self.stage)

    def test_reviewed_manifest_and_csv_cannot_silently_drop_a_line(self):
        path = self.stage / "script.csv"
        self.run_tool("--csv", path)
        with path.open(encoding="utf-8-sig", newline="") as source:
            rows = list(csv.DictReader(source))
        self.assertEqual([item["Exact subtitle"] for item in rows],
                         [item["text"] for item in self.script["lines"]])
        self.assertTrue(all((author.OUTPUT / item["Reference WAV"]).exists() for item in rows))
        self.script["lines"].pop()
        cast.MANIFEST.write_bytes(cast.encode(self.script))
        with self.assertRaises(SystemExit):
            self.run_tool("--csv", path)
        with self.assertRaises(SystemExit):
            self.run_tool("--release")
