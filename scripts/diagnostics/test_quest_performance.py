"""Offline policy boundary checks."""
import unittest
from quest_review import performance


def leg(**changes):
    fields = dict(seconds=51, secondsSampled=50, sampleGaps=0, fps=72,
                  beyondPrecisionPct=0, stale=0, staleBurstMaxFrames=0,
                  emptyColumnFrames=0, thermalStatus=0)
    return dict(fields, **changes)


def run(*legs, **changes):
    return dict(dict(legs=dict(enumerate(legs)), hz=72, skipped="", traceGraphics=False,
                     profileStages=False), **changes)


class Standards(unittest.TestCase):
    def test_boundaries(self):
        for key, values in dict(fps=(71.5, 70, 69.99), beyondPrecisionPct=(1, 2, 2.01),
                                staleBurstMaxFrames=(3, 6, 7), stale=(36, 72, 73)).items():
            for val, grade in zip(values, ("good", "monitor", "investigate")):
                item = leg(**{key: val})
                performance(run(item))
                self.assertEqual(item["grade"], grade, (key, val))

    def test_route_uses_sampled_seconds(self):
        for n, grade in [(18, "good"), (36, "monitor"), (37, "investigate")]:
            self.assertEqual(performance(run(leg(stale=n)))["repeatGrade"], grade)
        self.assertEqual(performance(run(leg(stale=18), leg(seconds=101, secondsSampled=100)))["repeatGrade"], "good")
        self.assertEqual(performance(run(leg(stale=24), leg(seconds=101, secondsSampled=100)))["repeatGrade"], "good")

    def test_other_signals(self):
        hot = leg(thermalStatus=1)
        self.assertEqual(performance(run(hot))["grade"], "monitor")
        self.assertEqual(performance(run(hot, leg(thermalStatus=1)))["grade"], "investigate")
        self.assertEqual(performance(run(leg(emptyColumnFrames=1)))["grade"], "investigate")
        for flag, grade in [("isolated", "monitor"), ("reproducible", "investigate")]:
            self.assertEqual(performance(run(leg()), flag)["grade"], grade)

    def test_incomplete_is_never_green(self):
        for data in (run(leg(sampleGaps=1)), run(leg(), traceGraphics=True), run(leg(), skipped="x"),
                     run(leg(beyondPrecisionPct=None)), run(leg(staleBurstMaxFrames=None)),
                     run(leg(thermalStatus=None)), run(leg(), hz=90)):
            self.assertEqual(performance(data)["grade"], "incomplete")
