"""Offline controls for what the listener actually played in a gait lane."""
import unittest
from unittest.mock import Mock

from environment_gait import FOOTSTEPS, MIN_SIMILARITY, attack, contacts, include_contiguous_tail, match_attack


class TestListenerMatch(unittest.TestCase):
    def test_only_the_correct_variant_matches_each_of_the_44_recordings(self):
        self.assertEqual(len(FOOTSTEPS), 44)
        for original in sorted(FOOTSTEPS):
            # Different gain, quantization, and one asynchronous mixer block.
            recording = [0] * 1024 + [round(x * .35) for x in attack(original, 48000)] + [0] * 8192
            for label in sorted(FOOTSTEPS):
                with self.subTest(original=original, label=label):
                    score = match_attack(label, 48000, recording, 0, 1024)
                    self.assertEqual(score >= MIN_SIMILARITY, label == original, score)

    def test_silence_stale_markers_and_unrecognized_clips_fail(self):
        clip = "footstep_leaf_01"
        sound = attack(clip, 48000)
        for label, pcm, stamp, quantum in [
            (clip, [0] * 16384, 0, 1024),
            (clip, sound, -1, 1024),
            (clip, sound, len(sound), 1024),
            (clip, sound, 0, 0),
            ("unknown", sound, 0, 1024),
            (clip, sound[:400], 0, 1024),
        ]:
            self.assertEqual(match_attack(label, 48000, pcm, stamp, quantum), 0.)

    def test_partial_attack_requires_a_sample_exact_split_across_stages(self):
        clip = "footstep_stone_03"
        rate, block = 48000, 1024
        intro = [0] * block
        after = attack(clip, rate) + [0] * 22000
        following = Mock(buffer=block)
        following.recording.return_value = (rate, after)
        stage = Mock(buffer=block, next_take=following)
        stage.values.return_value = ["0 48000 9.000000"]
        # First contact is one block before the cut, then another after 24 blocks.
        following.values.return_value = ["23552 48000 9.512000"]
        joined = include_contiguous_tail(stage, rate, intro)
        self.assertGreaterEqual(match_attack(clip, rate, joined, 0, block), MIN_SIMILARITY)
        self.assertEqual(len(joined), round(rate * .24))
        for marker in ("23551 48000 9.512000", "23553 48000 9.512000",
                       "23552 44100 9.512000", "23552 48000 9.490667", "23552 48000"):
            following.values.return_value = [marker]
            self.assertIs(include_contiguous_tail(stage, rate, intro), intro)
        following.values.return_value = ["23552 48000 9.512000"]
        for next_rate, audio in ((44100, after), (rate, after[:10000])):
            following.recording.return_value = (next_rate, audio)
            self.assertIs(include_contiguous_tail(stage, rate, intro), intro)
        stage.next_take = None
        self.assertIs(include_contiguous_tail(stage, rate, intro), intro)

    def test_transition_exactly_between_stamp_and_first_sample_needs_both_recordings(self):
        clip, rate, block = "footstep_stone_04", 48000, 1024
        audio = [0] * block + attack(clip, rate) + [0] * 20480
        following = Mock(buffer=block)
        following.recording.return_value = (rate, audio)
        following.values.return_value = ["20480 48000 226.794667"]
        stage = Mock(buffer=block, next_take=following)
        stage.recording.return_value = (rate, [0] * block)
        for stamp, expected in ((block, True), (block + 1, False), (block - 1, False)):
            marker = f"{stamp} 48000 226.368000"
            stage.values.return_value = [marker]
            stage.events = [(0, 1, "audio", f"Footstep {clip}"),
                            (0, 1, "step", "108.476 1.8 .92 0 warm_granite True"),
                            (0, 1, "cover", "air"), (0, 1, "marker", marker)]
            step = contacts(stage)[0][0]
            self.assertEqual(step.similarity >= MIN_SIMILARITY, expected)
            self.assertEqual(step.onset_ms is not None, expected)
        stage.next_take = None
        stage.events[-1] = (0, 1, "marker", f"{block} 48000 226.368000")
        self.assertEqual(contacts(stage)[0][0].similarity, 0.)

    def test_a_late_step_in_the_same_mix_cannot_stand_in_for_a_missing_one(self):
        clip = "footstep_snow_01"
        recording = [0] * 8192 + attack(clip, 48000)
        self.assertLess(match_attack(clip, 48000, recording, 0, 512), MIN_SIMILARITY)
        self.assertGreaterEqual(match_attack(clip, 48000, recording, 8192, 512), MIN_SIMILARITY)


if __name__ == "__main__":
    unittest.main()
