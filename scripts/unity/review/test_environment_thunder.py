"""Test the listener overlap check with deliberately interrupted recordings."""

import unittest

from environment_thunder import contains_both_claps, reference


class TestThunderOverlap(unittest.TestCase):
    def test_only_a_continuous_mix_of_the_two_correct_claps_passes(self):
        rate, block = 48000, 1024
        near = reference(True, rate)
        far = reference(False, rate)
        for shift in (0, 2):
            a, b = (20 + shift) * block, (58 + shift) * block
            start = round(1.4 * rate)
            prefix = [0] * start
            n = [round(.47 * x) for x in near[start - a:2 * rate - a]]
            # Both references must contribute audible energy. Unity normalizes
            # them separately, so the quieter file can require the larger gain.
            f = [round(.57 * x) for x in far[start - b:2 * rate - b]]
            both = [x + y for x, y in zip(n, f)]
            self.assertTrue(contains_both_claps(rate, prefix + both, block))
            faint = [x + round(y * .04) for x, y in zip(n, f)]
            for cut in (n, f, faint, [0] * len(n), both[:1000], list(reversed(both))):
                self.assertFalse(contains_both_claps(rate, prefix + cut, block))

    def test_invalid_recording_settings_do_not_match(self):
        for rate, block in ((0, 1024), (48000, 0), (48000, 10000), (320000, 512)):
            self.assertFalse(contains_both_claps(rate, [1] * 100000, block))


if __name__ == "__main__":
    unittest.main()
