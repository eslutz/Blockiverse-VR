"""Deterministic offline finishing for the licensed ambient loops and bite."""
import array
import math
import random

from audio_asset_common import SAMPLE_RATE, read_mono, write_pcm


def low_pass_loop(samples, hz):
    """Warm up the filter on the loop's own tail so the seam stays continuous."""
    k = 1 - math.exp(-2 * math.pi * hz / SAMPLE_RATE)
    state = 0
    for s in samples[-SAMPLE_RATE // 10:]:
        state += k * (s - state)
    values = []
    for s in samples:
        state += k * (s - state)
        values.append(state)
    return values


def add_bubbles(mix, molten):
    """Short rising, damped resonances in irregular groups between breaths."""
    rng = random.Random(615 if molten else 165)
    start = .32
    while start < len(mix) / SAMPLE_RATE - .34:
        for _ in range(rng.randint(1, 3) if molten else rng.randint(3, 8)):
            frequency = rng.uniform(153, 328) if molten else rng.uniform(290, 1020)
            duration = rng.uniform(.15, .29) if molten else rng.uniform(.064, .15)
            level = rng.uniform(2.1, 5.7) if molten else rng.uniform(1.9, 4.15)
            level *= min(1, 610 / frequency)
            phase = 0
            first = round(start * SAMPLE_RATE)
            for j in range(round(duration * SAMPLE_RATE)):
                t = j / (duration * SAMPLE_RATE)
                phase += 2 * math.pi / SAMPLE_RATE * frequency * (1 + t * (.72 if molten else 1.04))
                decay = min(1, t * 16) * math.exp(-7 * t) * (1 - t)
                mix[(first + j) % len(mix)] += level * math.sin(phase) * decay
            start += rng.uniform(.068, .27) if molten else rng.uniform(.035, .145)
        start += rng.uniform(.45, 1.4) if molten else rng.uniform(.8, 2.1)


def fluid_mix(samples, molten):
    # Preserve the water recording's fluctuations below the splash band.
    # Emberflow keeps the fire crackles, with less bottom-end rumble.
    if not molten:
        samples = low_pass_loop(low_pass_loop(low_pass_loop(samples, 375), 520), 750)
    bottom = low_pass_loop(samples, 118 if molten else 105)
    mix = [x - y for x, y in zip(samples, bottom)]
    rms = math.sqrt(sum(s * s for s in mix) / len(mix))
    for i, value in enumerate(mix):
        phase = 2 * math.pi * i / len(mix)
        swell = .14 * math.sin(phase * 4) + .08 * math.sin(phase * 9)
        mix[i] = value / rms * (1 + swell)
    add_bubbles(mix, molten)
    # Preserve the bed's headroom and the player's relative mix controls.
    rms = math.sqrt(sum(s * s for s in mix) / len(mix))
    gain = min((990 if molten else 840) / rms, 26000 / max(map(abs, mix)))
    return array.array("h", (round(s * gain) for s in mix))


def bite_mix(samples):
    """A crisp initial bite and two quieter, slower mouth closures."""
    size = round(.63 * SAMPLE_RATE)
    mix = [0.] * size
    for delay, speed, gain in ((0, 1.0, 1.0), (.196, .84, .57), (.432, .91, .32)):
        start = round(SAMPLE_RATE * delay)
        mouth = 0.0
        for j in range(min(round(.187 * SAMPLE_RATE), len(mix) - start)):
            at = j * speed
            index = int(at)
            if index + 1 >= len(samples):
                break
            value = samples[index] + (samples[index + 1] - samples[index]) * (at - index)
            envelope = min(1, (.187 - j / SAMPLE_RATE) * 27)
            mouth += (.32 if delay else .89) * (value - mouth)
            mix[start + j] += gain * envelope * mouth
    return array.array("h", (round(x * min(1, (size - 1 - i) / 274)) for i, x in enumerate(mix)))


def master_field(cue, path):
    params, data = read_mono(path)
    mixed = bite_mix(data) if cue == "eat" else fluid_mix(data, cue == "emberflow_loop")
    write_pcm(path, params, mixed)
