"""Offline release checks. Only the standard library and materialized game files are needed."""

import array
import base64
import hashlib
import io
import json
import re
import sys
import wave
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase
from unittest.mock import patch

import align_cast
import auditor
import author
import local_cast
import preview
import prosody
import readthrough
import workshop
from cast_scenes import SCENES


class WorkshopTests(TestCase):
    def test_recorded_timing_matches_every_approved_wav_without_resynthesis(self):
        takes = list(workshop.script())
        bank = align_cast.ASSET.read_bytes()
        align_cast.verify(takes, bank)
        for bad in (bank[:-1], bank + b"x", b"bad!" + bank[4:]):
            with self.assertRaises(ValueError):
                align_cast.verify(takes, bad)
        first_hash = 5 + bank[4]
        changed = bytearray(bank)
        changed[first_hash] ^= 1
        with self.assertRaisesRegex(ValueError, "recording has changed"):
            align_cast.verify(takes, changed)
        changed = bytearray(bank)
        changed[first_hash + 36] = 0xFF
        with self.assertRaisesRegex(ValueError, "Invalid movement"):
            align_cast.verify(takes, changed)

    def test_mouth_track_respects_closures_pauses_and_final_sample_count(self):
        marks = [(i * 240, (i + 1) * 240, c) for i, c in enumerate(" bpmfvtiæuɹlː.")]
        n = 240 * len(marks)
        self.assertEqual(local_cast.mouth_track(marks, n + 1), "011122345678800")
        self.assertEqual(local_cast.mouth_track([(240, 1200, "W")], 1440), "055660")
        self.assertEqual(
            local_cast.mouth_track([(0, 240, "ˈ"), (240, 720, "i")], 720), "444"
        )
        for bad in ((-1, 120, "m"), (120, 100, "s"), (0, 721, "k")):
            with self.assertRaises(ValueError):
                local_cast.mouth_track([bad], 720)

    def test_blind_listening_preserves_words_and_separates_rehearsals_from_game_audio(
        self,
    ):
        recorded = {r.file for r in author.dialogue()}
        levels = readthrough.envelope([0] * 40 + [1024] * 40, bins=4)
        self.assertEqual(levels, [2, 2, 46, 46])
        for person in author.PEOPLE.values():
            takes = [readthrough.take(person, mood) for mood in readthrough.TONES]
            self.assertEqual({t["text"] for t in takes}, {readthrough.WORDS})
            self.assertEqual(len({workshop.direction(t) for t in takes}), 3)
            self.assertFalse(recorded.intersection(t["file"] for t in takes))
            for take in takes:
                self.assertIsNone(workshop.first_beat(take))

    def test_voice_match_accepts_only_the_fixed_script_and_matching_performers(self):
        folder = Path(self.enterContext(TemporaryDirectory()))
        readings = author.dialogue()
        actor = "nell_alder"
        for mode, (tone, text) in zip(("share", "off"), SCENES[actor], strict=True):
            path = folder / f"{actor}-{mode}-reply.json"
            reply = {
                "character": actor,
                "emotion": tone,
                "line": text,
                "transcript": text,
                "memoryValue": "never include in review",
                "audio": base64.b64encode(b"\x80\x01" * 24000).decode(),
            }
            path.write_text(json.dumps(reply))
        pairs = readthrough.matches(folder, actor, readings)
        self.assertEqual(len(pairs), 4)
        for game, test in zip(pairs[::2], pairs[1::2], strict=True):
            self.assertEqual(game["source"], "In game")
            self.assertEqual(test["source"], "Rehearsal")
            self.assertEqual(game["tone"], test["tone"])
            self.assertNotEqual(game["words"], test["words"])
            self.assertIn(
                game["words"], [r.text for r in readings if r.resident == actor]
            )
        self.assertNotIn("never include", json.dumps(pairs))
        for invalid in (
            {"transcript": "A different line."},
            {"character": "bram_holt"},
            {"line": "A different line.", "transcript": "A different line."},
        ):
            path.write_text(json.dumps(reply | invalid))
            with self.assertRaises(ValueError):
                readthrough.matches(folder, actor, readings)

    def test_pc_cast_rejects_unknown_voices_and_stops_on_expiry(self):
        cast = local_cast.LocalCast.__new__(local_cast.LocalCast)
        cast.roles = {"nell_alder": "Nell"}
        cast.voice = cast.model = object()
        with (
            patch("local_cast.time.time") as clock,
            patch("workshop.pcm") as perform,
            patch("local_cast.samples"),
            patch("local_cast.listen") as hear,
        ):
            for key, emotion, text in (
                ("other", "warm", "Hello."),
                ("nell_alder", "missing", "Hello."),
                ("nell_alder", "warm", "Quest completed."),
            ):
                with self.assertRaises(ValueError):
                    cast(key, emotion, text, 50)
            perform.assert_not_called()
            for times in ([50], [30, 51], [30, 40, 50]):
                clock.side_effect = times
                with self.assertRaises(TimeoutError):
                    cast("nell_alder", "warm", "Hello.", 50)
            self.assertEqual(perform.call_count, 2)
            hear.assert_called_once()
            clock.side_effect = [30, 40, 49]
            hear.return_value = "Wrong words."
            actual, _, _ = cast("nell_alder", "warm", "Hello.", 50)
            self.assertEqual(
                actual,
                "Wrong words.",
                "Always pass the independent transcript to the check.",
            )

    def test_cast_and_directions(self):
        script = list(workshop.script())
        self.assertEqual(set(workshop.CAST), set(author.ROLES))
        self.assertEqual(set(prosody.DELIVERY), set(author.TONE))
        self.assertEqual(set(workshop.DIRECTION), set(author.TONE))
        self.assertEqual(len(set(workshop.CAST.values())), len(author.ROLES))
        for name in author.ROLES:
            takes = [t for t in script if t["kind"] == name]
            self.assertTrue(set(author.TONE) <= {t["tone"] for t in takes}, name)
            for t in takes:
                self.assertTrue(t["file"].startswith(author.ROLES[name] + "/"))
                revision = workshop.direction(t)
                self.assertNotEqual(revision, workshop.direction({**t, "speed": 0.075}))
        self.assertEqual(workshop.pronounce("Dunewheel"), "dune wheel")
        self.assertEqual(
            workshop.pronounce("I’d read the whole thing"), "I'd red the whole thing"
        )
        for take in script:
            beat = workshop.first_beat(take)
            if beat:
                self.assertTrue(
                    workshop.pronounce(take["text"]).startswith(beat[0] + " "), take
                )
                self.assertGreater(beat[1], 0)

    def test_performance_cues_respect_the_script(self):
        take = {"key": "sample", "kind": "Clara", "tone": "hurt"}
        cue, _ = workshop.delivery(take, "I heard. How did that happen?")
        self.assertEqual(cue, ("I heard.", 0.44))
        for words in (
            "Stay.",
            "Please wait...",
            "No! See for yourself.",
            "No stopping before dawn.",
        ):
            self.assertIsNone(workshop.delivery(take, words)[0])
        take.update(kind="Tess", scene="Date", tone="delighted")
        self.assertIsNone(
            workshop.delivery(take, "Meet me by the water. Leave your tools at home.")[
                0
            ]
        )
        take.update(kind="Iri", scene="Gift", key="flare", tone="delighted")
        self.assertEqual(
            workshop.delivery(take, "A flare! I needed one.")[0], ("A flare!", 0.15)
        )
        take.update(key="sample", tone="warm")
        self.assertIsNone(workshop.delivery(take, "I heard. What now?")[0])

    def test_delivery_uses_only_the_first_sentence_boundary(self):
        take = {"key": "sample", "kind": "Clara", "tone": "hurt"}
        for mark in ".?!…":
            first = "Wait" + mark
            self.assertEqual(
                workshop.delivery(take, first + " Hello! Again.")[0], (first, 0.44)
            )
        for words in (
            "Too! Longer sentence. Another.",
            "Ready? Wait",
            "Ready?\nAnother line.",
            "Ready? " * 10000 + "End.\nNext.",
        ):
            self.assertIsNone(workshop.delivery(take, words)[0])

    def test_unity_recordings_cover_every_line_once(self):
        recordings = {r.file for r in author.dialogue()}
        root = author.OUTPUT
        self.assertSetEqual(
            {p.relative_to(root).as_posix() for p in root.rglob("*.wav")}, recordings
        )
        hashes = set()
        guids = set()
        for key in sorted(recordings):
            with self.subTest(file=key):
                path = root / key
                data = path.read_bytes()
                self.assertEqual(
                    data[:4], b"RIFF", "Materialize the WAV files with git lfs pull."
                )
                signature = hashlib.sha256(data).digest()
                self.assertNotIn(signature, hashes)
                hashes.add(signature)
                with wave.open(io.BytesIO(data), "rb") as track:
                    self.assertEqual(
                        (
                            track.getnchannels(),
                            track.getsampwidth(),
                            track.getframerate(),
                        ),
                        (1, 2, 24000),
                    )
                    frames = track.getnframes()
                    self.assertTrue(16800 < frames < 432000)
                    pcm = array.array("h", track.readframes(frames))
                    self.assertEqual(len(pcm), frames)
                    if sys.byteorder != "little":
                        pcm.byteswap()
                    self.assertTrue(1350 < max(max(pcm), -min(pcm)) < 31130)
                    self.assertTrue(max(map(abs, pcm[:1200] + pcm[-1200:])) < 165)
                meta = path.with_suffix(".wav.meta").read_text("utf-8")
                guid = re.search(r"^guid: ([0-9a-f]{32})$", meta, re.MULTILINE)[1]
                self.assertNotIn(guid, guids)
                guids.add(guid)
                for setting in ("loadType: 0", "forceToMono: 1", "preloadAudioData: 0", "loadInBackground: 1"):
                    self.assertIn(setting, meta)
                self.assertNotIn("preloadAudioData: 1", meta)

    def test_checked_audio_must_match_the_reviewed_line_and_delivery(self):
        take = next(workshop.script())
        with TemporaryDirectory() as tmp:
            stage = Path(tmp)
            audio = stage / take["file"]
            audio.parent.mkdir(parents=True)
            audio.write_bytes(b"fixture")
            digest = hashlib.sha256(audio.read_bytes()).hexdigest()
            audio.with_suffix(".json").write_text(
                json.dumps({"revision": workshop.direction(take), "sha256": digest})
            )
            with (
                patch.object(workshop, "RECORDINGS", stage),
                patch.object(auditor, "REPORTS", stage / "reports"),
            ):
                report = auditor.report_file(take)
                report.parent.mkdir(parents=True)
                mismatch = {
                    "text": take["text"],
                    "heard": "a different line",
                    "match": False,
                    "sha256": digest,
                }
                report.write_text(json.dumps(mismatch), "utf-8")
                with self.assertRaisesRegex(ValueError, "Listen"):
                    list(auditor.reviewed([take], {take["file"]: "0" * 64}))
                self.assertIsNone(auditor.report({**take, "tone": "hurt"}, audio))
                audio.write_bytes(b"changed")
                with self.assertRaisesRegex(ValueError, "Missing current check"):
                    list(auditor.reviewed([take], {take["file"]: digest}))

    def test_sample_cache_has_same_pcm_as_the_game(self):
        with (
            TemporaryDirectory() as tmp,
            patch.object(preview, "WORK", Path(tmp) / "cache"),
        ):
            samples = list(preview.samples())
            preview.copy_bundled(samples)
            stage = Path(tmp) / "stage"
            preview.prepare(samples, stage, True)
            for item in samples:
                with wave.open(str(author.OUTPUT / item["file"])) as track:
                    self.assertEqual(
                        (stage / (item["key"] + ".pcm")).read_bytes(),
                        track.readframes(track.getnframes()),
                    )
