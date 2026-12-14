"""Offline contact and level matching for the mono, licensed footstep takes.

The four variations of each material come from the source rows in the manifest.
All timing is baked into 44.1 kHz PCM. The player only has to pick a clip at
heel contact. No random pitch, synthesis or filtering runs per stride in Unity.
"""
import array
import math
import random

from audio_asset_common import SAMPLE_RATE, read_mono, write_pcm


# Start of the useful contact in each trimmed recording, in milliseconds.
# Puddle and dry-grass takes in particular contain long, uneven approaches.
CUTS = {
    "gravelsand": (236, 37, 50, 46),
    "sand": (238, 23, 66, 32),
    "leaf": (30, 11, 88, 83),
    "water": (305, 128, 249, 15),
}
# Center frequency, decay in milliseconds and relative peak of the short
# contact resonance. Different profiles for solid timber, mineral and hollow
# surfaces keep them distinct without replaying a block placement sound.
MODES = {
    "wood": ((178, 61, .26), (392, 43, .23), (891, 21, .26), (1490, 12, .16)),
    "metal": ((235, 22, .21), (581, 35, .15), (1097, 29, .14),
              (1644, 52, .12), (2384, 66, .09), (3593, 32, .09), (5026, 18, .04)),
    "glass": ((486, 15, .21), (1631, 37, .14), (3290, 48, .11), (5181, 26, .07)),
    "stone": ((194, 32, .24), (578, 16, .13), (1150, 12, .07)),
}
# Low and high edges of the tread noise, heel decay in ms, toe gain.
PROFILES = {
    "wood": (360, 2350, 25, .36),
    "metal": (630, 4250, 24, .25),
    "glass": (590, 4300, 14, .2),
    "stone": (540, 2800, 31, .28),
    "earth": (160, 870, 34, .26),
    "soil": (510, 4800, 48, .36),
    "snow": (670, 9500, 65, .54),
    "sand": (220, 1860, 105, .36),
    "gravelsand": (1120, 6010, 47, .37),
}


def low_pass(samples, cutoff):
    weight = 1 - math.exp(-2 * math.pi * cutoff / SAMPLE_RATE)
    state = 0.0
    result = []
    for value in samples:
        state += weight * (value - state)
        result.append(state)
    return result


def resonant_contact(signal, hz, decay_ms):
    """Excite a damped second-order resonator with the recording's attack."""
    radius = math.exp(-1000 / (SAMPLE_RATE * decay_ms))
    a = 2 * radius * math.cos(2 * math.pi * hz / SAMPLE_RATE)
    b = radius * radius
    v1 = v2 = 0.0
    result = []
    for i, value in enumerate(signal):
        output = a * v1 - b * v2 + (value if i < SAMPLE_RATE // 64 else 0.0)
        result.append(output)
        v2, v1 = v1, output
    return result


def roll_sole(samples, family, variant):
    """Restore the boot rolling forward after the very short heel transients."""
    low, high, decay, toe = PROFILES[family]
    rng = random.Random(7710 + variant)
    toe_ms = (61, 76, 54, 70)[variant]
    if family in ("sand", "snow", "gravelsand"):
        toe_ms += 25
    noise = [rng.uniform(-1, 1) for _ in samples]
    scrape = low_pass(noise, high)
    if family == "sand":
        scrape = low_pass(scrape, high)
    bottom = low_pass(scrape, low)
    peak = max(map(abs, samples))
    grit = []
    pressure = 0.0
    rise = 21 if family == "sand" else 16
    for i, (a, b) in enumerate(zip(scrape, bottom)):
        ms = 1000 * i / SAMPLE_RATE
        contact = min(1, ms / rise) * math.exp(-ms / decay)
        release = math.exp(-abs(ms - toe_ms) / 24)
        # Irregular grains prevent the long material tails sounding like hiss.
        if i % 97 == 0:
            pressure = rng.uniform(.26, 1)
        grit.append((a - b) * pressure * (contact + 1.93 * toe * release))
    gain = {"sand": .50, "wood": .31, "glass": .20, "snow": .40, "gravelsand": .35}.get(family, .28)
    level = peak * gain / max(map(abs, grit))
    offset = round(toe_ms * SAMPLE_RATE / 1000)
    return [s + f * level + (samples[(i - offset) * 4 // 5] * toe * .50 if i >= offset else 0)
            for i, (s, f) in enumerate(zip(samples, grit))]


def scatter_pebbles(mixed, signal, variant):
    """Let tiny stones settle with distinct, short grains from the heel contact."""
    rng = random.Random(1748 + variant)
    grain_max = min(len(signal), int(.040 * SAMPLE_RATE))
    for j in range(12):
        length = round(rng.uniform(.006, .019) * SAMPLE_RATE)
        if grain_max <= length:
            continue
        tap = rng.randrange(grain_max - length)
        at = round((.031 + rng.uniform(.007, .013) * j) * SAMPLE_RATE)
        level = rng.uniform(.56, .96) * (1 - j / 19)
        for i in range(min(length, len(mixed) - at)):
            mixed[at + i] += level * signal[tap + i] * math.sin(math.pi * i / length) ** 2


def contact_mix(samples, family, variant, spray=None):
    """Keep each take's own textures, pitch variation and decay."""
    if not samples or not any(samples) or spray is not None and not any(spray):
        raise ValueError(f"Missing or silent source for {family} take {variant + 1}")
    start = round(CUTS.get(family, (0, 0, 0, 0))[variant] * SAMPLE_RATE / 1000)
    pitch = {
        "sand": 0.71, "metal": 1.03, "earth": 0.85,
        "wood": 1.07, "glass": 1.17, "stone": .90, "soil": .91,
        "water": .96, "leaf": (1.0, 1.0, 1.12, .84)[variant]
    }.get(family, 1.0) * (1.0, 0.954, 1.053, 0.986)[variant]
    # Short resampling window, with interpolation and a rounded attack.
    signal = []
    for i in range(len(samples)):
        pos = start + i * pitch
        n = int(pos)
        if n + 1 >= len(samples):
            signal.append(0.0)
            continue
        value = samples[n] + (samples[n + 1] - samples[n]) * (pos - n)
        ms = i * 1000 / SAMPLE_RATE
        signal.append(value * min(1, ms / 1.6) * math.exp(-ms / 118))

    if not any(signal):
        raise ValueError(f"No contact at the chosen cut for {family} take {variant + 1}")

    # Remove capture thumps. Sand and packed dirt absorb more top end than
    # their source takes. The light sole sound on planks needs more midrange.
    rumble = low_pass(signal, 75 if family != "wood" else 125)
    signal = [s - r for s, r in zip(signal, rumble)]
    if family in ("sand", "earth"):
        signal = low_pass(signal, 780 if family == "sand" else 880)
    elif family in ("wood", "stone", "water", "metal", "gravelsand"):
        low = low_pass(signal, 670 if family in ("wood", "metal", "gravelsand") else 460)
        strength = {"wood": .87, "metal": .74, "gravelsand": .62}.get(family, .50)
        signal = [s - strength * r for s, r in zip(signal, low)]

    if family in PROFILES:
        signal = roll_sole(signal, family, variant)

    peak = max(abs(s) for s in signal)
    mixed = list(signal)
    for frequency, decay, gain in MODES.get(family, ()):
        ring = resonant_contact(signal, frequency * (1, 1.035, .958, 1.015)[variant], decay)
        level = peak * gain / max(abs(s) for s in ring)
        mixed = [s + level * r for s, r in zip(mixed, ring)]

    # A soft initial crunch gives way to grit or spray as the boot lifts.
    if family in ("gravelsand", "sand", "leaf", "water", "snow"):
        boost = {"gravelsand": 1.6, "sand": 1.85, "snow": 1.57}.get(family, 2.8)
        mixed = [s * (1.0 + boost * math.exp(-i / (SAMPLE_RATE * .025))) for i, s in enumerate(mixed)]

    if family == "gravelsand":
        scatter_pebbles(mixed, signal, variant)

    # Give dry leaves a little more room for a creak on the toe.
    if family == "leaf":
        for i in range(len(mixed)):
            mixed[i] *= 1.0 + .48 * min(1, i / (.094 * SAMPLE_RATE))

    # Two puddle takes end almost at contact. Give each a release from a
    # different passage of the same recording, under the original attack.
    if spray is not None:
        gain = max(map(abs, mixed)) / max(map(abs, spray)) * .61
        for i, value in enumerate(spray[:len(mixed)]):
            ms = i * 1000 / SAMPLE_RATE
            mixed[i] += value * gain * min(1, ms / 26) * math.exp(-ms / 190)

    # Compare total energy across the same 300 ms for every material.
    # Short hard contacts naturally have higher peaks than long rustles.
    target = {"leaf": -28.5, "sand": -28.0, "metal": -28, "glass": -28,
              "water": -25.0, "wood": -25.0, "snow": -26.0}.get(family, -27)
    rms = math.sqrt(sum(s * s for s in mixed) / (.3 * SAMPLE_RATE))
    level = 10 ** (target / 20) / rms
    # Tame very short contact peaks without hard clipping. The final fade
    # also covers variants whose pitch shift would otherwise truncate a tail.
    if max(map(abs, mixed)) * level > .76:
        mixed = [math.tanh(s * level / .82) for s in mixed]
        rms = math.sqrt(sum(s * s for s in mixed) / (.3 * SAMPLE_RATE))
        level = 10 ** (target / 20) / rms
    peak = max(map(abs, mixed))
    level = min(.82 / peak, max(.32 / peak, level))
    return array.array("h", (round(s * 32767 * level * min(1, (len(mixed) - 1 - i) / 440))
                             for i, s in enumerate(mixed)))


def master_footstep(cue, path, spray_path=None):
    _, family, number = cue.split("_")
    params, data = read_mono(path)
    spray = read_mono(spray_path)[1] if spray_path is not None else None
    mixed = contact_mix(data, family, int(number) - 1, spray)
    write_pcm(path, params, mixed)
