"""Validate the isolated Unity listener and gait trace from the desktop XR scenarios.

Usage: python scripts/unity/review/check-environment.py <TestResults/Unity>
The optional report writes only to the specified output folder. The WAV is the single in-game AudioListener downmix, never microphone
input. A passing timing check concerns engine frames and the mixer, not the DAC.
"""
import argparse
import array
import csv
from dataclasses import dataclass, field
import itertools
import json
import math
from pathlib import Path
from statistics import median
import sys
import wave

from environment_gait import check_pace, check_routes, contacts, mixer_alignment
from environment_thunder import contains_both_claps


@dataclass
class Stage:
    path: Path
    number: int
    name: str
    events: list = field(default_factory=list)
    buffer: int = 0
    next_take: 'Stage | None' = field(default=None, repr=False, compare=False)

    @property
    def label(self):
        return f"{self.number:02d}-{self.name}"

    def values(self, kind):
        return [v for _, _, event, v in self.events if event == kind]

    @property
    def states(self):
        return [dict(pair.split("=", 1) for pair in row.split() if "=" in pair)
                for row in self.values("state")]

    @property
    def end(self):
        return self.states[-1]

    def channels(self, seconds=.65):
        """Return individual voices in the settled tail, including muted ones."""
        cutoff = self.events[-1][0] - seconds
        return [v.split() for t, _, event, v in self.events if event == "playing" and t >= cutoff]

    def audible(self, cue):
        return any(row[0] == cue and float(row[1]) > 0 and (len(row) < 5 or row[4] == "False")
                   for row in self.channels())

    def cues(self):
        return [v.split()[0] for v in self.values("audio")]

    def recording(self):
        with wave.open(str(self.path / (self.label + ".wav")), "rb") as stream:
            if stream.getnchannels() != 1 or stream.getsampwidth() != 2 or stream.getnframes() == 0:
                raise ValueError(f"Bad audio format in {self.label}")
            data = array.array("h", stream.readframes(stream.getnframes()))
            if sys.byteorder != "little":
                data.byteswap()
            return stream.getframerate(), data

    def peak(self, seconds=1):
        rate, samples = self.recording()
        return max(map(abs, samples[-round(seconds * rate):]))

    def rms(self, seconds=2):
        rate, samples = self.recording()
        tail = samples[-round(seconds * rate):]
        return math.sqrt(sum(s * s for s in tail) / len(tail))


def read_stages(folder):
    stages = [Stage(folder, 0, "Boot")]
    with (folder / "events.tsv").open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream, delimiter="\t"):
            if row["event"] == "action":
                stages.append(Stage(folder, len(stages), row["stage"]))
            stages[-1].events.append((float(row["seconds"]), int(row["frame"]), row["event"], row["value"]))
    config = dict(p.split("=", 1) for p in stages[0].values("started")[0].split() if "=" in p)
    for stage in stages:
        stage.buffer = int(config["samples"])
    for previous, current in itertools.pairwise(stages):
        if previous.values('marker') and current.values('marker'):
            previous.next_take = current
    return stages


def find(stages, name, occurrence=1):
    matches = [stage for stage in stages if stage.name == name]
    if not 1 <= occurrence <= len(matches):
        raise ValueError(f"Missing scenario {name} occurrence {occurrence}")
    return matches[occurrence - 1]


# Independent expectations from the lane's block IDs, not from the runtime classifier.
def check_plan(stages, label):
    plan = json.loads((Path(__file__).parent / "environment-plan.json").read_text(encoding="utf-8"))
    expected = ["Boot", "NewWorld"]
    for group in plan["scenarioOrder"][label]:
        for command in plan["groups"][group]:
            if "action" not in command:
                continue
            expected.append(command["action"])
            for row in plan["motion"].get(command.get("motion"), []):
                if row[0] == "scenario":
                    expected.append(row[1])
    for i, (a, b) in enumerate(itertools.zip_longest(expected, (s.name for s in stages))):
        if a != b:
            raise ValueError(f"{label}, stage {i}: expected {a}, found {b}")


def ranges(stage):
    rate, pcm = stage.recording()
    for mark in stage.values("range"):
        cue, distance, start, actual_rate = mark.split()
        if rate != int(actual_rate):
            raise ValueError("Mixer rate changed inside an attenuation measurement")
        # Measure the attack for short cues, and a full second of each loop.
        first = int(start)
        chunk = pcm[first:first + round(1.5 * rate)]
        if len(chunk) != round(1.5 * rate):
            raise ValueError(f"Incomplete recording at {cue} {distance} m")
        yield cue, float(distance), first, math.sqrt(sum(s * s for s in chunk) / len(chunk))


def check_mix(stages, check):
    get = lambda name, occurrence=1: find(stages, name, occurrence)
    check("private=true title=True" in stages[0].values("started")[0], "music private profile")
    check("mode=Survival" in get("NewWorld").values("ready")[0], "music in a game world")
    check(stages[-1].name == "End", "music teardown")
    for stage in stages:
        check(not stage.values("error"), f"runtime error {stage.label}")
    for stage, expected in ((stages[0], "menu"), (get("Music"), "day"), (get("Night"), "night"),
                            (get("Cave"), "cave"), (get("Meadow"), "night"), (get("Menu"), "menu")):
        songs = stage.values("song")
        check(bool(songs) and songs[-1].split()[1] == "music_" + expected and float(songs[-1].split()[3]) > .1,
              f"{stage.label} settled music")
        check(stage.peak(2) > 0, f"{stage.label} game mix")
    for stage, old in ((get("Night"), "day"), (get("Cave"), "night"), (get("Meadow"), "cave")):
        prior = [float(song.split()[3]) for song in stage.values("song") if song.split()[1] == "music_" + old]
        check(len(prior) >= 2 and prior[-1] < prior[0], f"{stage.label} duck {old} track")
        starts = [(t, row) for t, _, event, row in stage.events if event == "track"]
        check(len(starts) == 1 and 7.8 < starts[0][0] - stage.events[0][0] < 12,
              f"{stage.label} short context delay")
    for stage in (get("MuteAll"), get("QuietMusic"), get("QuietMusic", 2)):
        check(stage.peak() == 0, f"{stage.label} no residual music")
    for stage in (get("UnmuteAll"), get("Music", 2)):
        check(stage.peak() > 0, f"{stage.label} restores music")
    rest = get("MusicGap")
    starts = [t for t, _, kind, _ in rest.events if kind == "track"]
    gaps = [t for t, _, kind, _ in rest.events if kind == "gap"]
    # The game polls state every 250 ms. Bound the measured interval to one
    # poll of the independently tested 50–130 s scheduling range.
    check(len(starts) == 1 and bool(gaps) and 49.7 <= starts[0] - gaps[0] <= 130.3, "real inter-track gap")
    check(rest.peak() > 0 and rest.values("song")[-1].split()[1] == "music_cave", "same-context music returns")
    hz, pcm = rest.recording()
    if gaps:
        centre = int((gaps[0] + 20 - rest.events[0][0]) * hz)
        check(max(map(abs, pcm[centre:centre + hz]), default=-1) == 0, "silence in the music gap")

    spatial = get("Ranges")
    check(spatial.values("rangeEnd") == ["finished"], "attenuation run complete")
    wanted = {"BlockBreak": 12, "ContainerOpen": 8, "Footstep": 8, "CampfireLoop": 10, "TorchLoop": 4}
    rows = list(ranges(spatial))
    check(len(rows) == len(wanted) * 3, "all spatial samples present")
    for cue, radius in wanted.items():
        measurements = [(d, rms) for c, d, _, rms in rows if c == cue]
        check([d for d, _ in measurements] == [1., round(radius * .8, 2), radius + .25], f"{cue} range")
        if len(measurements) == 3:
            full, distant, beyond = (rms for _, rms in measurements)
            check(0 < distant < full * .65, f"{cue} attenuates ({full:.1f}, {distant:.1f})")
            check(beyond == 0, f"{cue} silent past {radius} m ({beyond:.1f})")


def check_storm(storm, check):
    check("private=true title=True" in storm[0].values("started")[0], "storm private title")
    check("mode=Survival" in storm[1].values("ready")[0], "storm Survival world")
    for number in (3, 4, 7, 11):
        scene = storm[number]
        check(scene.values("pair") == ["True True"], f"{scene.label} accepted both strike columns")
        claps = [(t - scene.events[0][0], v.split()[0]) for t, _, e, v in scene.events
                 if e == "audio" and v.startswith("Thunder")]
        check([cue for _, cue in claps] == ["ThunderNear", "ThunderFar"],
              f"{scene.label} near clap then distant rumble")
        check(len(claps) == 2 and .34 <= claps[0][0] <= .7 and 1.14 <= claps[1][0] <= 1.7,
              f"{scene.label} separate sound propagation times")
        playing = {}
        for _, frame, event, note in scene.events:
            if event == "playing" and note.startswith("thunder_"):
                name, level, _, _, muted, *_ = note.split()
                if muted == "False" and float(level) > 0:
                    playing.setdefault(frame, {})[name] = float(level)
        overlap = [g for g in playing.values() if {"thunder_near", "thunder_far"} <= g.keys()]
        check(bool(overlap) and all(g["thunder_near"] > g["thunder_far"] for g in overlap),
              f"{scene.label} near and far clips playing together at different levels")
        check(contains_both_claps(*scene.recording(), scene.buffer),
              f"{scene.label} both claps present in the listener mix during overlap")
        check(0 < scene.peak(10) < 32767, f"{scene.label} audible without digital clipping")
        if number in (3, 11):
            check(scene.peak(.55) == 0, f"{scene.label} natural decay ends in silence")
        if number == 11:
            check(not scene.values("flash") and not scene.values("bolt"),
                  "reduced flash suppresses both flashes without cancelling sound")
        else:
            check(scene.values("bolt") == ["flash"] and bool(scene.values("flash")),
                  f"{scene.label} simultaneous strikes share a visual pulse")
    for number in (5, 6, 8, 9):
        scene = storm[number]
        check(not any(scene.audible(cue) for cue in ("thunder_near", "thunder_far")),
              f"{scene.label} no stray thunder")
        check(scene.peak(.65) == 0, f"{scene.label} silence after the transition")
    check(storm[12].end.get("title") == "True" and storm[12].end.get("loops") == "0",
          "storm returns to title without environmental loops")


def validate(first, dunes, creative=None, mix=None, pace=None, storm=None):
    problems = []
    tested = 0

    def check(condition, text):
        nonlocal tested
        tested += 1
        if not condition:
            problems.append(text)

    def wet(name, number=1):
        return find(first, name, number)

    def dry(name, number=1):
        return find(dunes, name, number)

    for stages, seed in [(first, 101652131), (dunes, 40)]:
        check("private=true title=True" in stages[0].values("started")[0], "private title entry")
        check(f"seed={seed} " in find(stages, "NewWorld").values("ready")[0], "expected world seed")
        check(stages[-1].name == "End", "run finished")
        for stage in stages:
            check(not stage.values("error"), f"runtime error {stage.label}")

    clear, drizzle, rain, downpour = (wet(n) for n in ("Meadow", "Drizzle", "Rain", "Storm"))
    check(clear.peak() == 0 and clear.end["loops"] == "0", "initial clear mix silent")
    check(drizzle.audible("rain_light_loop") and rain.audible("rain_heavy_loop"), "both rain recordings")
    check(0 < float(drizzle.end["rate"]) < float(rain.end["rate"]) < float(downpour.end["rate"]), "rain rate tracks intensity")
    check(float(wet("Fog").end["fog"]) > float(wet("Overcast").end["fog"]) > 0, "outdoor fog density")
    check(float(wet("Night").end["stars"]) > .9 and float(wet("Noon").end["stars"]) == 0,
          "clear night stars and daylight suppression")
    check(float(wet("Night").end["sun"]) < float(wet("Noon").end["sun"]), "night/day intensity")
    for name in ("RampDawn", "RampDusk"):
        states = dry(name).states
        day = [float(s["stars"]) for s in states]
        check(max(day) > .9 and min(day) < .01 and any(.01 < v < .99 for v in day), f"gradual stars {name}")

    for name, shelter, cutoff in (("Roof", "Roof", 1450), ("Glass", "Canopy", 3200)):
        stage = wet(name)
        check(stage.end["shelter"] == shelter, f"sampled cover {name}")
        check(stage.end["rate"] == "0.0" and stage.end["rain"] == "None", f"no falling rain {name}")
        levels = [s for s in stage.channels() if s[0] == "rain_heavy_loop"]
        check(levels and abs(float(levels[-1][5]) - cutoff) < 10, f"listener filter {name}")
        check(0 < stage.rms() < rain.rms(), f"attenuated mix {name}")
    check(wet("Outside").end["rain"] == "Rain" and wet("Outside").audible("rain_heavy_loop"), "rain resumes outside")
    check(dry("Cave").end["shelter"] == "Underground" and not dry("Cave").audible("rain_heavy_loop"),
          "cave suppresses surface rain")
    check(dry("Cave").audible("cave_ambience_loop") and dry("QuietAmbient").peak() == 0, "cave ambience and mute")

    for number in (1, 2):
        strike = wet("Strike", number)
        check("True" in strike.values("strike"), f"strike {number} reached the world")
        hit = next(t for t, _, kind, _ in strike.events if kind == "strike")
        claps = [t - hit for t, _, kind, cue in strike.events if kind == "audio" and cue.startswith("ThunderNear")]
        check(len(claps) == 1 and .37 < claps[0] < .52, f"single delayed clap {number} at ~14 blocks")
        check(bool(strike.values("flash")) == (number == 1), f"visual flash policy strike {number}")

    snow, blizzard = wet("Snow"), wet("Blizzard")
    check(snow.end["rain"] == blizzard.end["rain"] == "Snow" and 0 < float(snow.end["rate"]) < float(blizzard.end["rate"]), "snow intensities")
    check(blizzard.audible("snow_wind_loop") and not blizzard.audible("rain_heavy_loop"), "precipitation loop switch")
    for stage in (downpour, blizzard):
        x, y, _ = map(float, stage.values("drift")[-1].split()[2:])
        check(x > 1 and y < -2, f"lateral and falling velocity {stage.name}")
    check(0 < float(wet("Reduced", 2).end["rate"]) < float(blizzard.end["rate"]) * .4, "reduced snow")
    check(wet("Mute").peak() == 0 and wet("Unmute").peak() > 0, "weather mute and restore")
    for name in ("Pause", "Menu"):
        for stage in (s for s in first if s.name == name):
            end = stage.end
            check(end["active"] == "False" and end["loops"] == "0", f"{stage.label} cancels loops")
            check(not any(float(end.get(k) or "0") for k in ("rate", "bubbles", "live", "plume", "air")), f"{stage.label} clears particles")
    check(wet("Resume").audible("snow_wind_loop"), "resume restores snowfall")
    check(wet("Clear").end["loops"] == "0" and wet("Clear").peak() == 0, "dry after snow")
    check(wet("Fire").audible("campfire_loop") and int(wet("Fire").end["plume"]) > 0, "hot fire")
    check(wet("Rain", 2).audible("campfire_loop") and wet("Rain", 2).audible("rain_heavy_loop"), "rain alongside fire")
    check(wet("Torch").audible("torch_loop") and not wet("Torch").audible("campfire_loop"), "torch replaces campfire")
    check(wet("RemoveFire").peak() == 0 and int(wet("RemoveFire").end["plume"]) == 0, "fire removal")
    check(float(dry("Noon").end["temp"]) >= 30 and dry("Noon").end["warmth"] == "WarmDust", "hot sunny air")
    check(int(dry("Noon").end["air"]) > 0 and dry("Reduced").end["air"] == "0", "reduced hot particles")
    check(wet("Cold").end["warmth"] == "ColdBreath" and any(int(s["air"] or 0) > 0 for s in wet("Cold").states), "cold exhalation")

    check("SwimStroke" in wet("Swim").cues() and "WaterSplash" in wet("Swim").cues(), "splash and moving stroke")
    check(wet("Swim").audible("submerged_loop") and int(wet("Swim").end["live"]) > 0, "underwater mix and bubbles")
    check(wet("DisableWater").end["live"] == "0" and wet("EnableWater").end["bubbles"] != "0.0", "view lifecycle")
    check(wet("Surface").end["live"] == "0" and not wet("Surface").audible("submerged_loop"), "surfacing")
    check(not wet("Swim", 2).audible("rain_heavy_loop") and wet("Swim", 2).audible("submerged_loop"), "storm underwater")
    check(wet("Resume", 2).audible("submerged_loop") and "WaterSplash" not in wet("Resume", 2).cues(), "resume without re-entry")
    check(0 < float(wet("Reduced", 3).end["bubbles"]) < 5, "reduced bubbles")
    ember = wet("Emberflow")
    check(ember.audible("emberflow_loop") and not ember.audible("submerged_loop"), "molten fluid sound")
    check(not {"TorchIgnite", "SwimStroke", "WaterSplash"}.intersection(ember.cues()), "no water or ignition sound in molten fluid")
    check(wet("ExitPool", 2).audible("rain_heavy_loop") and wet("ExitPool", 2).end["live"] == "0", "pool exit restores rain only")

    check(any("Weather Splash " in row and "Sampler" not in row for row in downpour.values("particles")),
          "storm drops produce real impacts")
    for quiet in [wet("Roof"), wet("Glass"), wet("Pause"), wet("Pause", 2), wet("Clear")]:
        cutoff = quiet.events[-1][0] - 1.5
        check(not any(v.startswith(("Weather Volume", "Weather Splash", "Bubble Volume")) for t, _, kind, v
                      in quiet.events if kind == "particles" and t >= cutoff), f"no stray particles {quiet.label}")
    for stage in (downpour, blizzard):
        counts = [list(map(int, row.split()[:2])) for row in stage.values("drift")]
        check(bool(counts) and max(p[0] for p in counts) <= 1536, f"{stage.label} particle allocation cap")
        check(all(int(row.rsplit(" ", 1)[1]) <= 30 for row in stage.values("particles")
                  if row.startswith("Weather Splash ") and "Sampler" not in row), f"{stage.label} splash cap")
        check(median(r[1] for r in counts[-4:]) > 12, f"{stage.label} reaching viewing frustum")
    full = [int(x.split()[0]) for x in blizzard.values("drift")][-4:]
    sparse = [int(x.split()[0]) for x in wet("Reduced", 2).values("drift")][-4:]
    check(median(sparse) < median(full) * .45, "reduced blizzard live count")
    for stage in (snow, blizzard):
        check(not any(r.startswith("Weather Splash") for r in stage.values("particles")[-3:]),
              f"{stage.label} no rain emissions")
    check(any(0 < float(s["rate"]) < float(rain.end["rate"]) for s in drizzle.states if s["rate"]), "rain ramps in")
    check(float(wet("Roof").end["fog"]) < float(rain.end["fog"]), "local shelter attenuates fog")
    check(float(dry("Cave").end["fog"]) < float(dry("Rain").end["fog"]), "cave fog fades")
    check(0 < float(wet("Swim").end["fog"]) < float(wet("Emberflow").end["fog"]), "murk changes with fluid family")

    check(wet("Music").audible("music_night") and wet("Music").peak() > 0, "night music enabled")
    check(wet("Ambience").audible("night_ambience_loop") and wet("Noon", 2).audible("day_ambience_loop"),
          "day and night wildlife respond independently of music")
    check(wet("QuietMusic").audible("day_ambience_loop") and not wet("QuietMusic").audible("music_day"),
          "ambient after music slider goes to zero")
    check(wet("QuietAmbient").peak() == 0, "wildlife off")
    check(wet("Roof").end["music"] == wet("Glass").end["music"] == "Day", "shed keeps surface context")
    check(dry("Cave").end["music"] == "Cave" and dry("Meadow").end["music"] == "Day", "cave entry and exit")
    check(wet("Menu").end["title"] == "True" and wet("Menu").end["music"] == "Menu", "return to title and menu music")
    check(dry("Ambience").audible("wind_loop") and not dry("Ambience").audible("snow_wind_loop"),
          "warm-day wind follows ambience without snowfall")
    check(dry("Meadow").audible("rain_heavy_loop"), "leaving the cave restores outside rain")

    # Reject audio or particles hanging around after a command has completed.
    for stage in first + dunes:
        if not stage.states or stage.name == "NewWorld":
            continue
        last = stage.end
        if last.get("rate") and last.get("active") == "False":
            check(float(last["rate"]) == 0, f"{stage.label} menu precipitation")
        if not last.get("loops"):
            continue
        playing = {voice[7] for voice in stage.channels()
                   if len(voice) > 7 and voice[3] == "True" and float(voice[1]) > 0}
        check(len(playing) <= int(last["loops"]), f"voice accounting {stage.label}")

    def between(stage, name, step=1):
        result = first[stage.number + step]
        if result.name != name:
            raise ValueError(f"Expected {name} at stage {result.number}, found {result.name}")
        return result

    def both_fires(s):
        return s.audible("campfire_loop") and s.audible("torch_loop") and int(s.end["plume"]) > 0

    duo = wet("Duo")
    check(duo.values("crowded") == ["24 False 40"], "campfire outside the saturated realtime light budget")
    check(both_fires(duo), "overlapping flame sources")
    downpour = between(duo, "Rain")
    check(both_fires(downpour) and downpour.audible("rain_heavy_loop"), "overlapping wet fire voices")
    check(both_fires(between(duo, "UnmuteAll", 3)), "fire audible after mute")
    check(both_fires(between(duo, "Resume", 5)), "fire resumes after game pause")
    extinguished = between(duo, "RemoveFire", 6)
    check(extinguished.audible("rain_heavy_loop") and extinguished.end["loops"] == "1" and
          extinguished.end["plume"] == "0", "fire removal preserves rain")
    for stage in (s for s in first if s.name == "MuteAll"):
        check(stage.peak() == 0, f"{stage.label} true master silence")
        check(between(stage, "UnmuteAll").peak() > 0, f"{stage.label} restores audio")

    shore = wet("Molten")
    check(shore.end["source"] == "emberflow" and shore.audible("emberflow_loop"), "molten shore audible")
    check(shore.end["steam"] == "0", "no steam in dry air")
    check(int(between(shore, "Rain").end["steam"]) > 0, "rain over exposed lava")
    check(between(shore, "Roof", 2).end["steam"] == "0", "no steam under cover")
    check(int(between(shore, "Outside", 3).end["steam"]) > 0, "steam resumes in open air")
    check(between(shore, "Reduced", 4).end["steam"] == "0", "reduced precipitation steam")
    reaction = wet("Quench")
    check(reaction.end["source"] == reaction.end["adjacent"] == "black_basalt", "two sources cooled by fluid tick")
    check(reaction.cues().count("Quench") == 1, "one hiss per reaction cluster")
    check(any(int(x["steam"]) > 0 for x in reaction.states) and reaction.end["steam"] == "0", "short cooling puff")
    check(not reaction.audible("emberflow_loop") and reaction.audible("rain_heavy_loop"),
          "freshwater stops molten voice, preserves rain")
    check(wet("Canopy").end["shelter"] == "Canopy" and wet("Canopy").end["rain"] == "None", "leaf canopy")

    cold = wet("QuietCold")
    check(cold.end["warmth"] == "ColdBreath" and cold.end["rain"] == "None", "clear cold air")
    breaths = [row.split() for row in cold.values("breath")]
    check(any(len(row) == 3 and int(row[0]) >= 4 and float(row[1]) == int(row[2]) == 0 for row in breaths)
          and (cold.path / (cold.label + ".png")).is_file(), "breath in view after the last flake disappears")
    wind = between(cold, "Ambience")
    check(wind.audible("wind_loop") and not wind.audible("night_ambience_loop"),
          "wind and no night insects in freezing air")
    reduced = between(cold, "Reduced", 2)
    check(reduced.end["air"] == "0" and reduced.audible("wind_loop"), "reduced particles leave wind audible")
    check(wet("DisableAudio").end["loops"] == "0" and wet("DisableAudio").peak() == 0, "disable underwater audio")
    check(wet("EnableAudio").audible("submerged_loop") and "WaterSplash" not in wet("EnableAudio").cues(),
          "re-enable underwater audio without a new entry")
    check(wet("Brine").end["fluid"] == "Brine" and wet("Brine").audible("submerged_loop")
          and int(wet("Brine").end["live"]) > 0, "saltwater audio and bubbles")
    check("WaterSplash" not in wet("Wade").cues(), "shallow water produces no entry impact")
    check(wet("Swim").cues().count("WaterSplash") == 1, "exactly one entry splash")
    check("SwimStroke" in wet("Surface").cues(), "moving at the surface")
    for name, under in [("Swim", True), ("Surface", False)]:
        strokes = [float(row.split()[5]) for row in wet(name).values("playing")
                   if row.split()[0] in {"swim_stroke", "swim_stroke_02", "swim_stroke_03"}]
        check(bool(strokes) and all((f < 2000) == under for f in strokes), f"stroke filter {name}")
    duck = wet("Wade", 2)
    check(any(state["swim"] == "Wading" and state["eye"] == "True" and int(state["live"] or 0) > 0
              for state in duck.states), "head goes under in shallow water without swimming")
    check("SubmergedLoop" in duck.cues() and "WaterSplash" not in duck.cues() and duck.end["loops"] == "0"
          and duck.end["eye"] == "False", "ducking starts and releases submersion only")
    check(ember.end["fluid"] == "Emberflow" and int(ember.end["hp"]) < int(wet("Swim", 2).end["hp"]),
          "actual molten fluid damage")
    check("PlayerHurt" in wet("LowHealth").cues() and "LowHealth" in wet("LowHealth").cues(), "low health cue")
    check("PlayerDeath" in wet("Death").cues() and int(wet("Death").end["hp"]) == 0, "death audio")
    check(wet("Respawn").end["active"] == "True" and int(wet("Respawn").end["hp"]) == 100,
          "respawn through death menu")
    for action in ("Eat", "Drink", "Bandage"):
        stage = wet(action)
        record = stage.values("use")[0].split()
        check(record[1:4] == ["True", "False", "0"], f"{action} accepted and removed")
        check([c for c in stage.cues() if c in ("Eat", "Drink", "Bandage")] == [action], f"{action} sound")
        check(stage.peak(10) > 0, f"{action} audible")
    check(int(wet("Drink").values("use")[0].split()[-1]) == 1, "empty flask retained")
    check(wet("Drink").values("vessel") == ["7 water_flask True"], "empty flask stayed in the selected hand")
    check(int(wet("Bandage").end["hp"]) > int(wet("Drink").end["hp"]), "bandage heals")

    check_routes(wet, dry, check)
    if pace is not None:
        check_pace(pace, check)
    if mix is not None:
        check_mix(mix, check)

    if storm is not None:
        check_storm(storm, check)
    if creative is None:
        return tested, problems
    check("private=true title=True" in creative[0].values("started")[0], "Creative private profile")
    check("mode=Creative" in find(creative, "NewWorld").values("ready")[0], "Creative mode")
    phases = ("NewMoon", "WaxingCrescent", "FirstQuarter", "WaxingGibbous",
              "FullMoon", "WaningGibbous", "LastQuarter", "WaningCrescent")
    light = []
    for phase, name in enumerate(phases):
        state = find(creative, name).end
        check(int(state["moon"]) == phase, f"{name} restored world day")
        x, y, z, w = map(float, state["lunar"].split(","))
        light.append((float(state["sun"]), x, z))
        check(abs(w + math.cos(math.tau * phase / 8)) < .002, f"{name} phase sent to sky")
        check(abs(x*x + y*y + z*z + w*w - 1) < .003, f"{name} unit illumination")
        check(float(state["stars"]) > .95, f"{name} clear midnight stars")
    check(light[0][0] < light[1][0] < light[2][0] < light[4][0], "directional moon brightness")
    for i in (1, 2, 3):
        a, x1, z1 = light[i]
        b, x2, z2 = light[-i]
        check(abs(a - b) <= .001 and abs(x1 + x2) <= .002 and abs(z1 + z2) <= .002,
              f"matching opposite moon phases {i} and {8-i}")
    for action in ("Rain", "BrinePond", "Restore"):
        rings = [int(s["rings"]) for s in find(creative, action).states]
        check(0 < max(rings) <= 24, f"sampled water impacts {action}")
    for action in ("Rain", "BrinePond"):
        pond = find(creative, action)
        check(len(pond.values("impact")) == 1 and (pond.path / (pond.label + ".png")).is_file(),
              f"nearby impact frame {action}")
    for action in ("FreshPond", "Reduced", "Clear"):
        rings = [int(s["rings"]) for s in find(creative, action).states]
        check(not any(rings[-3:]), f"no stray rings {action}")
    names = ["soil", "stone", "gravelsand", "snow", "wood", "leaf", "glass", "crystal", "oremetal"]
    for name in ("Materials", "Classic", "Modern"):
        edits = find(creative, name)
        check(len(edits.values("edit")) == 9, f"all material edits {name}")
        classic = name == "Classic"
        for row in edits.values("edit"):
            block, removed, restored, enabled = row.split()
            check(removed == restored == "True" and enabled == str(classic), f"{name} {block}")
        expected = [(f"classic_block_{action}" if classic else f"block_{action}_{bank}")
                    for bank in names for action in ("break", "place")]
        clips = [row.split()[1] for row in edits.values("audio")
                 if row.startswith(("BlockBreak ", "BlockPlace "))]
        check(clips == expected, f"{name} break/restore clips: {clips}")
        check(edits.peak(15) > 0, f"{name} captured game sound")
    return tested, problems


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("--report", type=Path, help="Write the local HTML, frame and game mix comparison here.")
    args = parser.parse_args()
    first = read_stages(args.root / "EnvironmentAfter")
    dunes = read_stages(args.root / "EnvironmentAfterDunes")
    creative = read_stages(args.root / "EnvironmentAfterExtra")
    mix = read_stages(args.root / "EnvironmentAfterMix")
    pace = read_stages(args.root / "EnvironmentAfterPace")
    storm = read_stages(args.root / "EnvironmentAfterStorm")
    for label, stages in (("After", first), ("AfterDunes", dunes), ("AfterExtra", creative), ("AfterMix", mix),
                          ("AfterPace", pace), ("AfterStorm", storm)):
        check_plan(stages, label)
    count, failures = validate(first, dunes, creative, mix, pace, storm)
    for problem in failures:
        print("FAIL", problem)
    print(f"{count - len(failures)} of {count} desktop environment checks passed")
    if args.report and not failures:
        from environment_report import export
        export(args.report, first, dunes, creative, mix, pace, storm, read_stages, contacts, mixer_alignment, ranges, count)
    return int(bool(failures))


if __name__ == "__main__":
    raise SystemExit(main())
