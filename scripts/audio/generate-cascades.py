#!/usr/bin/env python3
"""Render original mono Foley for falls. Requires NumPy, no external recordings."""

import argparse
import io
import wave
from pathlib import Path

import numpy as np
from audio_asset_common import AUDIO_DIR, ROOT, audio_meta_text
from audio_asset_common import SAMPLE_RATE as SR


def rms(x):
    return np.sqrt(np.mean(x * x))


def noise(rng, count, low, high):
    # Periodic band-limited motion. A soft shoulder avoids ringing.
    f = np.fft.rfftfreq(count, 1 / SR)
    gain = (1 - np.exp(-((f / low) ** 4))) * np.exp(-((f / high) ** 3))
    signal = np.fft.irfft(np.fft.rfft(rng.standard_normal(count)) * gain, n=count)
    return signal / rms(signal)


def scatter(signal, start, burst):
    # Energy that straddles the loop follows through the first sample.
    index = round(start * SR) % len(signal)
    n = min(len(burst), len(signal) - index)
    signal[index : index + n] += burst[:n]
    signal[: len(burst) - n] += burst[n:]


def bubble(rng, hot):
    # The resonant cavity contracts as a bubble releases. Many short,
    # overlapping chirps give splashing water its uneven, aerated edge.
    pitch = rng.uniform(115, 370) if hot else np.exp(rng.uniform(np.log(280), np.log(3200)))
    decay = rng.uniform(7, 23) / pitch
    decay = min(0.044 if hot else 0.019, decay)
    t = np.arange(round(decay * SR * 5)) / SR
    env = np.exp(-t / decay) * (1 - np.exp(-t * 2400))
    phase = np.cumsum((2 * np.pi * pitch / SR) * (1 + rng.uniform(0.06, 0.43) * (1 - np.exp(-t / decay))))
    return (np.sin(phase) + 0.19 * np.sin(phase * 1.87)) * env


def snap(rng, duration, pitch):
    # Fracture, short cavity resonance, then a spray of finer grains.
    count = int(SR * duration)
    t = np.arange(count) / SR
    strike = noise(rng, count, 1100, 6800) * np.exp(-t * 360)
    body = noise(rng, count, 310, 2150) * np.exp(-t * 112)
    sizzle = noise(rng, count, 1900, 8400) * np.exp(-t * 34)
    resonance = np.sin(2 * np.pi * pitch * (t + 0.0008 * (1 - np.exp(-t * 540))))
    return (1 - np.exp(-t * 6800)) * (strike + 0.73 * body + 0.14 * sizzle + 0.75 * resonance * np.exp(-t * 126))


def wash(hot):
    rng = np.random.default_rng(65793 if hot else 8813)
    duration = 19 if hot else 21
    count = SR * duration

    def swell(hz):
        return 1 + 0.20 * np.tanh(noise(rng, count, 0.15, hz))

    # Low body under the fall, mid-band impacts, then the airborne mist.
    bed = noise(rng, count, 122, 365 if hot else 520) * swell(2.1) * (0.72 if hot else 0.57)
    bed += noise(rng, count, 355, 1550) * swell(3.8) * (0.26 if hot else 0.49)
    bed += noise(rng, count, 1290, 4320) * swell(4.8) * (0.12 if hot else 0.35)
    bed += noise(rng, count, 3840, 8700) * swell(2.6) * (0.058 if hot else 0.14)

    # Local surges and individual bubble trails. Slightly stagger all layers.
    for _ in range(duration * (5 if hot else 10)):
        at = rng.uniform(0, duration)
        t = np.arange(round(SR * rng.uniform(0.08, 0.39))) / SR
        env = np.exp(-t * rng.uniform(13, 38)) * (1 - np.exp(-t * 190))
        impact = noise(rng, len(t), 150 if hot else 630, 850 if hot else 3800)
        scatter(bed, at, impact * env * rng.uniform(0.48, 1.42))
        for _ in range(rng.integers(2, 6 if hot else 16)):
            scatter(bed, at + rng.exponential(0.065), bubble(rng, hot) * rng.uniform(0.38, 1.27))
    if hot:
        for _ in range(5 * duration):
            scatter(
                bed, rng.uniform(0, duration), snap(rng, 0.18, rng.uniform(370, 1250)) * rng.uniform(0.32, 1.68)
            )
    bed -= np.mean(bed)
    bed *= (0.050 if hot else 0.062) / rms(bed)
    return bed


def pcm(signal):
    if not np.isfinite(signal).all() or np.max(np.abs(signal)) >= 0.96:
        raise ValueError("Expected finite unclipped mono output")
    destination = io.BytesIO()
    with wave.open(destination, "wb") as file:
        file.setparams((1, 2, SR, 0, "NONE", ""))
        file.writeframes(np.rint(signal * 32767).astype("<i2").tobytes())
    return destination.getvalue()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--check", action="store_true", help="Validate the WAVs and import settings without writing."
    )
    check = parser.parse_args().check
    clips = {
        "waterfall_loop": wash(False),
        "emberfall_loop": wash(True),
    }
    for name, signal in clips.items():
        bed = name.endswith("_loop")
        relative = f"{AUDIO_DIR}/{name}.wav"
        wave_path = Path(ROOT) / relative
        meta = audio_meta_text(relative, streaming=bed, force_mono=not bed, normalize=False)
        for path, data in ((wave_path, pcm(signal)), (wave_path.with_suffix(".wav.meta"), meta.encode())):
            current = path.read_bytes() if path.exists() else b""
            if path.suffix == ".meta":
                current = current.replace(b"\r\n", b"\n")
                if current and current.splitlines()[1] != data.splitlines()[1]:
                    raise ValueError(f"Refusing to change the GUID of {path}")
            if data != current:
                if check:
                    raise ValueError(f"Rebuild {path.name}")
                path.write_bytes(data)
        print(
            f"{name}  {len(signal) / SR:.3f}s  RMS {20 * np.log10(rms(signal)):.1f} dBFS  "
            f"peak {20 * np.log10(np.max(np.abs(signal))):.1f} dBFS"
        )


if __name__ == "__main__":
    main()
