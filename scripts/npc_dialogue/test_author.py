"""Offline checks of Unity coverage, takes and billing. Never contacts a provider."""

from collections import defaultdict
from hashlib import sha256
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase
from unittest.mock import Mock

import author
import preview
import provider
import screening
import spending
import stories


class TestReadings(TestCase):
    def test_catalog_and_unity_are_in_sync(self):
        readings = author.dialogue()
        cast = defaultdict(set)
        paths = set()
        for reading in readings:
            self.assertNotIn(reading.file, paths)
            paths.add(reading.file)
            cast[reading.resident].add(reading.scene)
            self.assertTrue(reading.actor["voice"] in provider.VOICES)
            # Also validate candidate sizes, text vocabulary and voice request without any network.
            self.assertEqual(len(reading.revision), 64)
            self.assertNotIn("\n", reading.text)
            self.assertNotIn("×", reading.text)
            self.assertLessEqual(len(reading.text), 152)
        self.assertEqual(set(cast), set(author.PEOPLE))
        for actor, scenes in cast.items():
            self.assertFalse(
                {
                    "Quest",
                    "Thanks",
                    "Barter",
                    "Gift",
                    "Speak",
                    "Confidence",
                    "Date",
                    "Initiative",
                    "Flirt",
                    "Attraction",
                    "Apology",
                    "SpecialOuting",
                }
                - scenes,
                actor,
            )
        self.assertEqual(
            author.cues(readings),
            author.CUES.read_text("utf-8-sig"),
            "Use author.py --sync after reviewing a dialogue change.",
        )
        # The catalog is offline. A single remote recording must fit the shared budget.
        self.assertEqual(len(paths), len(readings))
        self.assertTrue(0 < spending.COST["authored"] <= spending.CEILING)

    def test_both_sides_select_the_correct_recordings_once_for_every_pair(self):
        readings = author.dialogue()
        clips = {reading.file: reading for reading in readings}
        pairs = stories.connections(readings)
        cast = set(author.PEOPLE)
        self.assertEqual(len(pairs), len(cast) * (len(cast) - 1) // 2)
        self.assertEqual(len({pair["id"] for pair in pairs}), len(pairs))
        used = set()
        for pair in pairs:
            a, b = (clips[path] for path in pair["files"])
            self.assertNotEqual(a.resident, b.resident)
            self.assertEqual(pair["id"], f"bond-{a.resident}-{b.resident}")
            for speaker, neighbor in ((a, b), (b, a)):
                with self.subTest(pair=pair["label"], speaker=speaker.resident):
                    self.assertNotIn((speaker.resident, neighbor.resident), used)
                    used.add((speaker.resident, neighbor.resident))
                    self.assertEqual(
                        speaker.scene, "About" + neighbor.actor["name"].split()[0]
                    )
                    self.assertEqual(
                        (speaker.text, speaker.tone),
                        author.ACCOUNTS[speaker.resident][neighbor.resident],
                    )
        self.assertEqual(used, {(a, b) for a in cast for b in cast if a != b})

    def test_story_chapters_match_the_audio_and_unity_inputs(self):
        script = author.dialogue()
        pairs = stories.connections(script)
        items = list(stories.readings_for_film(script))
        self.assertEqual(len(items), 2 * len(pairs))
        self.assertEqual(len({item["key"] for item in items}), len(items))
        cast = {p["name"] for p in author.PEOPLE.values()}
        opening = [item["actor"] for item in items[: len(cast)]]
        self.assertEqual(set(opening), cast)
        with TemporaryDirectory() as tmp:
            stage = Path(tmp)
            stories.staged(items, stage, True)
            stories.staged(items, stage, False)
            spans = stories.join(items, stage, stage / "test.wav")
            # The final span includes trailing silence. Measure each original
            # PCM16 take separately to catch a cut into either speaker's line.
            lengths = [(stage / (t["key"] + ".pcm")).stat().st_size // 2 for t in items]
            with self.assertRaises(ValueError):
                stories.staged(items[:-2], stage, False)
            (stage / (items[0]["key"] + ".pcm")).write_bytes(b"bad")
            with self.assertRaises(ValueError):
                stories.staged(items, stage, False)
        overlay, meta, cuts = stories.layout(items, spans)
        chapters = stories.chapters(items, spans)
        self.assertEqual(meta.count("[CHAPTER]"), len(pairs))
        self.assertEqual(set(chapters), {pair["id"] for pair in pairs})
        self.assertEqual(cuts[0], 0)
        self.assertEqual(len(cuts), len(items) + 1)
        for i, take in enumerate(items):
            self.assertRegex(take["key"], "^[a-z_]+$")
            self.assertIn(take["title"], overlay)
            self.assertIn(take["actor"], overlay)
            self.assertIn("title=" + take["label"] + "\n", meta)
            first, last = chapters[take["id"]]
            self.assertLessEqual(first, spans[i][0] / screening.RATE)
            self.assertGreaterEqual(last + 0.001, spans[i][1] / screening.RATE)
            # Watch pair stops 280 ms early so a delayed browser update
            # cannot leave the next chapter's title on screen.
            spoken_end = (spans[i][0] + lengths[i]) / screening.RATE
            self.assertGreaterEqual(last - spoken_end, 0.30, take["label"])
        with self.assertRaises(ValueError):
            stories.layout(items[:-1], spans[:-1])
        with self.assertRaises(ValueError):
            stories.layout(items[1:3], spans[1:3])

    def test_personal_responses_cover_every_role_and_each_group_activity(self):
        readings = author.dialogue()
        for scene in (
            "Remember",
            "Help",
            "Amends",
            "Promise",
            "KeptPromise",
            "Favor",
            "Reassure",
            "Disclose",
            "SharedMeal",
            "SharedWalk",
            "SharedGarden",
            "Celebration",
            "SharedExcursion",
            "DoneAlready",
            "RewardSpace",
            "TradeCost",
            "PackFull",
            "Enough",
            "AlreadyHelped",
            "MissingItem",
            "TalkFirst",
            "TakeSpace",
            "AskWork",
            "AcceptClarification",
            "OnePromise",
            "NothingDue",
            "TooSoon",
            "SetAside",
            "DeclineGroup",
            "Unavailable",
            "OpenToMore",
            "AtEase",
            "PreferFriends",
            "TakeTime",
            "NoGroup",
            "AnotherDay",
            "FinishFirst",
            "WaitForVisit",
        ):
            with self.subTest(scene=scene):
                choices = [r for r in readings if r.scene == scene]
                self.assertEqual(len(choices), len(author.PEOPLE))
                self.assertEqual({r.resident for r in choices}, set(author.PEOPLE))
                self.assertEqual(len({r.text for r in choices}), len(choices))
                if scene == "Promise":
                    for line in choices:
                        self.assertIn("two days", line.text.lower())

    def test_choices_match_each_participant_and_preserve_the_couple(self):
        lines = defaultdict(set)
        grouped = defaultdict(set)
        for reading in author.dialogue():
            person = reading.actor["name"].split()[0]
            lines[reading.scene].add(person)
            grouped[reading.text].add(person)
        for caption, names in grouped.items():
            if len(names) > 1:
                self.assertEqual(names, set(author.PAIR), caption)
        everyone = set(author.ROLES)
        for cue in (
            "AskEveryone",
            "ChoosePartners",
            "PriorAgreement",
            "RespectChoice",
            "AgreeToGroup",
            "WelcomeGroup",
            "GroupTomorrow",
            "BringBread",
            "Gather",
        ):
            self.assertEqual(lines[cue], everyone - {"Owen"}, cue)
        couples = everyone - set(author.PAIR)
        for cue in (
            "ExclusivePartners",
            "DeclineArrangement",
            "PromiseLater",
            "HonorPromises",
        ):
            self.assertEqual(lines[cue], couples, cue)
        self.assertEqual(lines["OpenPartners"], couples - {"Bram"})

    def test_preview_covers_cast_and_handles_the_partners_shared_line(self):
        takes = list(preview.samples())
        self.assertEqual(len(takes), len({s["key"] for s in takes}))
        self.assertEqual(len(takes), len({s["text"] for s in takes}))
        self.assertEqual({s["kind"] for s in takes}, set(author.ROLES))
        for kind in author.ROLES:
            pair = [s for s in takes if s["kind"] == kind]
            self.assertEqual(len(pair), 2)
            self.assertNotEqual(pair[0]["tone"], pair[1]["tone"])
        first, second = takes[:2]
        shared = next(s for s in takes if s["key"] == "garden")
        self.assertEqual((first["mood"], second["mood"]), ("Delighted", "Hurt"))
        garden = {
            r.actor["name"] for r in author.dialogue() if r.text == shared["text"]
        }
        self.assertEqual(garden, {"Clara Vale", "Della Fen"})
        self.assertTrue(shared["file"].startswith("clara_vale/"))
        for r in author.dialogue():
            if r.actor["name"].split()[0] in author.PAIR:
                self.assertNotIn("Just the two of us", r.text)

    def test_cast_reel_keeps_captions_and_shot_changes_on_the_sample_clock(self):
        takes = list(preview.samples())
        spans = []
        cursor = 0
        for i in range(len(takes)):
            end = cursor + 109507 + i * 27
            spans.append((cursor, end))
            cursor = end + (12000 if i % 2 == 0 else 26400)
        overlay, chapters, cuts = screening.layout(takes, spans)
        self.assertEqual(chapters.count("[CHAPTER]"), len(author.PEOPLE))
        self.assertEqual(len(cuts), len(takes) + 1)
        self.assertEqual(cuts[0], 0)
        step = screening.PER_FRAME
        self.assertIn(cuts[-1] * step - end, range(step))
        for i, take in enumerate(takes):
            self.assertIn(take["title"].upper(), overlay)
            self.assertIn(f"title={take['actor']}\n", chapters)
            self.assertLessEqual(cuts[i] * step, spans[i][0])
            self.assertGreaterEqual(cuts[i + 1] * step, spans[i][1])
        with self.assertRaises(ValueError):
            screening.layout(takes, [spans[0], *spans[:-1]])
        with self.assertRaises(ValueError):
            screening.layout(takes[:-1], spans)

    def test_approved_recording_can_be_imported_once_verified_and_unchanged(self):
        reading = author.dialogue()[0]
        ledger = Mock()
        provider_stub = Mock()
        ledger.reserve.return_value = 60
        provider_stub.speak.return_value = reading.text, b"\x94\x07" * 12000
        with TemporaryDirectory() as tmp:
            directory = Path(tmp)
            work, dest = directory / "work", directory / "output"
            self.assertTrue(author.audition(reading, work, ledger, provider_stub))
            self.assertFalse(author.audition(reading, work, ledger, provider_stub))
            self.assertFalse(dest.exists())
            ledger.reserve.assert_called_once_with("authored")
            provider_stub.speak.assert_called_once_with(
                reading.actor["voice"], reading.delivery, reading.text, 60
            )
            staged = work / reading.revision / reading.file
            sha = sha256(staged.read_bytes()).hexdigest()
            with self.assertRaises(ValueError):
                author.import_reviewed(reading, work, dest, "0" * 64)
            author.import_reviewed(reading, work, dest, sha)
            self.assertEqual((dest / reading.file).read_bytes(), staged.read_bytes())
            staged.write_bytes(b"corrupt")
            with self.assertRaises(ValueError):
                author.import_reviewed(reading, work, dest, sha)

    def test_unfunded_attempt_or_different_words_cannot_produce_an_asset(self):
        reading = author.dialogue()[0]
        ledger = Mock()
        provider_stub = Mock()
        with TemporaryDirectory() as tmp:
            work = Path(tmp)
            ledger.reserve.side_effect = spending.Unfunded()
            with self.assertRaises(spending.Unfunded):
                author.audition(reading, work, ledger, provider_stub)
            provider_stub.speak.assert_not_called()
            ledger.reserve.side_effect = None
            provider_stub.speak.return_value = (
                "I have granted a reward.",
                b"\x00\x02" * 12000,
            )
            with self.assertRaises(ValueError):
                author.audition(reading, work, ledger, provider_stub)
            self.assertEqual(list(work.rglob("*.wav")), [])
