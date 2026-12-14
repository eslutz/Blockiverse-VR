"""Verify audible attacks against ground truth in the desktop XR recordings."""

import array
from dataclasses import dataclass
from functools import lru_cache
import itertools
from math import sqrt
from operator import mul
from pathlib import Path
from statistics import median
import sys
import wave


BANK = {
    "meadow_turf": "soil", "graystone": "stone", "shingle_gravel": "gravelsand",
    "snowpack": "snow", "work_plank": "wood", "leafmoss": "leaf", "warm_granite": "stone",
    "loose_loam": "earth", "pale_sand": "sand", "clearpane_glass": "glass", "rustcore_ore": "metal",
    "charred_log": "wood", "snow_block": "snow", "fallen_leaves": "leaf",
    "freshwater": "water", "freshwater_flow": "water", "brine": "water", "brine_flow": "water",
}


# Only open known, repository-owned assets. The recording supplies no paths.
FOOTSTEPS = frozenset(f"footstep_{bank}_{i:02d}" for bank in set(BANK.values()) for i in range(1, 5))
# All 44 variants are distinct at this threshold, including alternate wood strikes.
CONTACT_CLIPS = FOOTSTEPS | {"water_splash"}
MIN_SIMILARITY = .92
AUDIO_DIR = Path(__file__).resolve().parents[3] / "Assets/Blockiverse/Audio"


@lru_cache(maxsize=88)
def attack(clip, rate):
    """Reconstruct up to 105 ms of the source mono PCM at the mixer rate."""
    if clip not in CONTACT_CLIPS:
        raise ValueError("Unknown contact reference")
    with wave.open(str(AUDIO_DIR / (clip + ".wav")), "rb") as wav:
        if wav.getnchannels() != 1 or wav.getsampwidth() != 2:
            raise ValueError(f"Expected mono 16-bit reference {clip}")
        samples = array.array("h", wav.readframes(wav.getnframes()))
        if sys.byteorder != "little":
            samples.byteswap()
        ratio = wav.getframerate() / rate

    signal = []
    for j in range(min(round(rate * .105), int((len(samples) - 1) / ratio))):
        index = j * ratio
        left = int(index)
        fraction = index - left
        signal.append(samples[left] * (1. - fraction) + samples[left + 1] * fraction)
    if not any(signal):
        raise ValueError(f"Silent reference {clip}")
    return signal


def match_attack(clip, rate, samples, stamp, buffer):
    """Cosine similarity is independent of gain. Only try legal mixer boundaries."""
    if clip not in CONTACT_CLIPS or not 0 <= stamp < len(samples) or not 32 <= buffer <= rate:
        return 0.
    reference = attack(clip, rate)
    power = sum(map(mul, reference, reference))
    best = 0.
    for lag in range(0, round(rate * .09), buffer):
        span = samples[stamp + lag:stamp + lag + len(reference)]
        if len(span) != len(reference):
            break
        energy = sum(map(mul, span, span))
        if energy:
            best = max(best, sum(map(mul, reference, span)) / sqrt(power * energy))
    return best


@dataclass
class Contact:
    material: str
    clip: str
    speed: float
    time: float
    lead_ms: float | None
    onset_ms: float | None
    similarity: float

    @property
    def correct(self):
        return self.material in BANK and self.clip.startswith(f"footstep_{BANK[self.material]}_")


def include_contiguous_tail(stage, rate, data):
    """A moving stride may span two WAVs. Require an exact mixer timeline before joining."""
    following = stage.next_take
    if following is None or following.buffer != stage.buffer:
        return data
    last, first = stage.values("marker"), following.values("marker")
    if not last or not first:
        return data
    prior, after = last[-1].split(), first[0].split()
    if len(prior) != 3 or len(after) != 3 or int(prior[1]) != rate or int(after[1]) != rate:
        return data
    start, stop = int(prior[0]), int(after[0])
    window = round(rate * .24)
    # Written is the NEXT available sample. A take can rotate just after
    # the stamp, leaving the complete attack at the start of the next WAV.
    if not 0 <= start <= len(data) or len(data) - start >= window or stop <= 0:
        return data
    # Six decimal places in the DSP clock still resolve individual samples.
    elapsed = round((float(after[2]) - float(prior[2])) * rate)
    if elapsed != len(data) - start + stop:
        return data
    other_rate, tail = following.recording()
    if other_rate != rate or stop > len(tail):
        return data
    # Do not include the next scheduled footstep in this search.
    return data + tail[:min(window - (len(data) - start), stop)]


def contacts(stage):
    rate, original = stage.recording()
    data = include_contiguous_tail(stage, rate, original)
    ms = round(rate / 1000)
    energy = [sum(v * v for v in data[i:i + ms]) for i in range(0, len(data), ms)]
    marks, clips, cover = {}, {}, {}
    motion, events = [], []
    troughs = []
    phase = None
    for t, frame, kind, value in stage.events:
        fields = value.split()
        if kind == "audio" and fields[0] == "Footstep":
            clips[frame] = fields[1]
        elif kind == "cover":
            cover[frame] = value
        elif kind == "marker":
            stamp = int(fields[0])
            if int(fields[1]) == rate and 0 <= stamp <= len(original) and stamp < len(data):
                marks[frame] = stamp
        elif kind == "step":
            events.append((t, frame, fields[4], float(fields[1]), float(fields[2])))
        elif kind == "gait":
            new_phase = float(fields[2])
            if phase is not None and new_phase < phase - .6:
                troughs.append(t)
            phase = new_phase
            motion.append((t, float(fields[1]), float(fields[3]), fields[5] == "True"))
    result = []
    for t, frame, surface, speed, phase in events:
        top = cover.get(frame)
        if top in BANK:
            surface = top
        # Before recordings predate explicit cover logging. The second lane
        # has leaf litter on the final stretch. The wading pool has a stone bed.
        elif frame not in cover and stage.name == "Wade":
            surface = "freshwater"
        elif frame not in cover and stage.name == "Gravel" and surface == "graystone":
            surface = "fallen_leaves"
        stamp = marks.get(frame, len(data))
        marker = stamp // ms
        window = energy[marker:marker + 240]
        peak = max(window, default=0)
        onset = None
        if peak:
            onset = next(i for i, e in enumerate(window) if e >= peak * .02) * ms * 1000 / rate
        nearest = min(troughs, key=lambda tick: abs(tick - t), default=None)
        lead = (nearest - t) * 1000 if nearest is not None else None
        clip = clips.get(frame, "missing")
        similarity = match_attack(clip, rate, data, stamp, stage.buffer)
        result.append(Contact(surface, clip, speed, t, lead, onset, similarity))
    return result, motion


def visual_minima(gait):
    """Observed local lows on the actual camera offset, excluding stationary holds."""
    return [mid[0] for a, mid, b in zip(gait, gait[1:], gait[2:])
            if a[3] and mid[3] and b[3] and mid[2] < -.0005 and a[2] > mid[2] <= b[2]]


def mixer_alignment(steps, gait):
    """Relative offsets for completed strides. Do not infer camera motion from phase."""
    lows = visual_minima(gait)
    for step in steps:
        if step.onset_ms is None or not lows:
            continue
        minimum = min(lows, key=lambda t: abs(t - step.time))
        delay = (minimum - step.time) * 1000
        # Starting/stopping may leave an incomplete half cycle without a camera low.
        if abs(delay) < 220:
            yield step, delay, abs(delay - step.onset_ms)


SURFACES = {
        "Walk": ("meadow_turf", "graystone", "shingle_gravel", "snowpack", "work_plank", "leafmoss", "warm_granite"),
        "Gravel": ("loose_loam", "pale_sand", "clearpane_glass", "rustcore_ore", "charred_log", "snow_block", "fallen_leaves"),
        "Wade": ("freshwater",),
}


def check_step_trace(stage, check, *, settled):
    """A contact, the sample stamp, and the actual source must agree frame by frame."""
    steps, gait = contacts(stage)
    check(len(steps) > 1, f"real steps {stage.label}")
    frames = {key: [frame for _, frame, name, _ in stage.events if name == key]
              for key in ("step", "cover", "marker", "audio")}
    check(len(set(frames["step"])) == len(steps)
          and all(values == frames["step"] for values in frames.values()),
          f"{stage.label} one surface, mixer stamp and sound for every contact")
    if settled:
        check(stage.peak(.25) == 0, f"{stage.label} settled silence after stopping")
    for step in steps:
        check(step.correct, f"{step.material} heard {step.clip} at {step.time:.3f}")
        check(step.similarity >= MIN_SIMILARITY,
              f"{stage.label} {step.clip} at {step.time:.3f} waveform match {step.similarity:.3f}")
    check(all(b.time - a.time >= .145 for a, b in itertools.pairwise(steps)), f"{stage.label} duplicate events")
    check(all(step.onset_ms is not None for step in steps), f"{stage.label} missing audible attacks")
    check(all(step.onset_ms < 90 for step in steps if step.onset_ms is not None), f"{stage.label} delayed attack")
    if stage.name == "Wade":
        return steps, gait, 0.0
    moving_frames = {frame for _, frame, kind, data in stage.events
                     if kind == "gait" and data.endswith(" True")}
    check(set(frames["step"]) <= moving_frames, f"{stage.label} no stationary footfalls")
    height = max((abs(y) for _, _, y, _ in gait), default=0.)
    check(height <= .0181, f"{stage.label} height cap")
    for moving, frames in itertools.groupby(gait, key=lambda row: row[3]):
        segment = list(frames)
        if not moving and segment[-1][0] - segment[0][0] > .28:
            check(abs(segment[-1][2]) < .0001, f"{stage.label} no residual bob after a stop")
    return steps, gait, height


def check_routes(wet, dry, check):
    all_banks = set()
    for stage in (wet("Walk"), dry("Gravel"), wet("Wade"), wet("Walk", 2), wet("Smooth"), wet("Bob")):
        settled = stage is not wet("Walk", 2) and stage is not wet("Smooth")
        steps, gait, height = check_step_trace(stage, check, settled=settled)
        all_banks.update(BANK.get(step.material) for step in steps)
        if stage.name in SURFACES and stage is not wet("Walk", 2):
            actual = tuple(k for k, _ in itertools.groupby(steps, key=lambda item: item.material))
            check(actual == SURFACES[stage.name], f"{stage.label} route changed: {actual}")
        if stage.name == "Wade":
            continue
        if stage is wet("Walk", 2) or stage is wet("Bob"):
            measured = list(mixer_alignment(steps, gait))
            check(height > .005 and len(measured) >= len(steps) - 1
                  and all(error < 100 for _, _, error in measured), f"{stage.label} active bob follows steps")
            continue
        if stage.name in ("Smooth", "Gravel"):
            # The command is dispatched in LateUpdate, after the first sample.
            check(all(abs(y) <= .0001 for _, _, y, _ in gait[1:]), "smooth walking never bobs")
        if stage.name == "Walk":
            check(height > .005 and any(s.speed > 3.2 for s in steps) and any(s.speed < 1 for s in steps), "pace changes with active bob")
            # Discard incomplete strides stopped mid-cycle from the trough comparison.
            paired = [s for s in steps if s.lead_ms is not None and abs(s.lead_ms) < 250 and s.onset_ms is not None]
            check(len(paired) >= 25, "enough completed walk contacts")
            if paired:
                check(max(s.lead_ms for s in paired) < 90, "slow pace does not schedule far ahead")
                check(median(abs(s.onset_ms - s.lead_ms) for s in paired) < 60, "median mixer onset within 60 ms of phase wrap")
            relative = list(mixer_alignment(steps, gait))
            check(len(relative) >= len(steps) - 4, "measured camera lows for completed strides")
            if relative:
                check(median(x[2] for x in relative) < 60, "median measured camera/mixer separation")
                check(max(x[2] for x in relative) < 100, "no distant contact in a complete stride")
            for speed, moving in [("slow", lambda v: v < 1), ("walk", lambda v: 1.5 <= v < 2.5),
                                  ("sprint", lambda v: v > 3.2)]:
                group = [delta for step, _, delta in relative if moving(step.speed)]
                check(group and median(group) < 65, f"measured mixer and camera alignment {speed}")
            starts = sum(int(key) for key, _ in itertools.groupby(gait, key=lambda x: x[3]))
            check(starts >= 3, "stop, restart and resume")
    check(all_banks == set(BANK.values()), f"missing surface banks: {set(BANK.values()) - all_banks}")


def check_pace(stages, check):
    """A faster-changing lane stresses restarts, acceleration and the no-bob preference."""
    check("private=true title=True" in stages[0].values("started")[0], "private title entry for pace")
    ready = stages[1].values("ready")[0]
    check("seed=101652131 " in ready and "mode=Survival" in ready, "pace lane seed and game mode")
    check(stages[-2].end["title"] == "True", "left the pace lane for the title")
    for index, stage in enumerate(stages[2:9]):
        steps, gait, height = check_step_trace(stage, check, settled=index in (0, 1, 2, 6))
        label = "Pace " + stage.label
        check(len(gait) > 90 and stage.end["loops"] == "0", f"{label} isolated footsteps")
        if index < 3:
            actual = tuple(k for k, _ in itertools.groupby(steps, key=lambda step: step.material))
            route = itertools.cycle(SURFACES["Walk"])
            check(len(actual) >= 9 and actual == tuple(itertools.islice(route, len(actual))), f"{label} material changes {actual}")
        if stage.name == "Smooth":
            check(all(abs(y) <= .0001 for _, _, y, _ in gait[1:]), f"{label} disabled bob stays off")
            continue
        starts = sum(int(key) for key, _ in itertools.groupby(gait, key=lambda x: x[3]))
        offsets = [error for _, _, error in mixer_alignment(steps, gait)]
        check(height > .001 and len(offsets) >= len(steps) - max(starts, 1), f"{label} complete strides")
        check(offsets and median(offsets) < 60 and max(offsets) < 100, f"{label} audiovisual alignment")
        if index == 0:
            check(starts == 3 and len(offsets) >= 18 and all(step.speed < .65 for step in steps),
                  f"{label} long slow walking sample and two restarts")
        if index == 1:
            bands = [0 if step.speed < .65 else 1 if step.speed < 1.35 else 2 for step in steps]
            check(starts == 1 and [k for k, _ in itertools.groupby(bands)] == [0, 2, 1, 2, 0, 1, 2],
                  f"{label} pace transitions without stopping")
        if index == 2:
            fast = [step.speed > 3.2 for step in steps]
            check(sum(fast) >= 12 and [k for k, _ in itertools.groupby(fast)] == [False, True, False, True, False],
                  f"{label} two distinct sprints")
