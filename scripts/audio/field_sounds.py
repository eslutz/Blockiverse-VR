"""Bake original one-shot field sounds. No oscillators or synthesis in the game.

Uses NumPy and SciPy. Preview is the default. See scripts/npc_dialogue/README.md
for the optional separate worker reactions. Unity recordings stay in a dedicated
folder, independent of the player-action bank and environmental music.
"""

import argparse
import hashlib
import io
import re
import wave
from pathlib import Path

import numpy as np
from scipy import signal

ROOT = Path(__file__).resolve().parents[2]
RATE = 24000
DEST = ROOT / "Assets/Blockiverse/Audio/Resources/FieldSounds"
STAGE = ROOT / ".tmp/field-sounds"
TAU = 2 * np.pi


def unit(x):
    return x / max(1e-9, np.sqrt(np.mean(x * x)))


def band(x, low, high):
    sos = signal.butter(2, (low, high), btype="bandpass", fs=RATE, output="sos")
    return signal.sosfilt(sos, x)


def curve(values, t):
    return np.interp(t, np.linspace(0, 1, len(values)), values)


class Sound:
    def __init__(self, name):
        self.rng = np.random.default_rng(
            int.from_bytes(hashlib.sha256(name.encode()).digest()[:8], "little")
        )
        self.mix = np.zeros(2 * RATE)

    def span(self, at, length):
        i = round(at * RATE)
        part = self.mix[i : i + round(length * RATE)]
        t = np.arange(len(part)) / RATE
        return part, t, t / length

    def rustle(self, at, length, low, high, gain=0.5, attack=0.08, grain=180):
        buf, t, x = self.span(at, length)
        n = self.rng.standard_normal(len(t))
        # Granular pressure on a rough surface, with a second finer texture.
        points = self.rng.uniform(0.03, 1, max(3, round(length * grain))) ** 1.9
        env = curve(points, x) * np.minimum(1, x / attack) * np.sqrt(1 - x)
        buf += gain * env * unit(band(n, low, high))

    def bell(self, at, length, hz, gain=0.45, ratios=(1, 2.67, 4.8), damp=5):
        buf, t, x = self.span(at, length)
        for i, ratio in enumerate(ratios):
            if hz * ratio >= 9800:
                break
            buf += (
                gain
                * np.sin(TAU * t * hz * ratio)
                * np.exp(-x * damp * (1 + 0.38 * i))
                / (1 + i) ** 1.15
            )
        self.rustle(at, min(0.049, length), 400, 7100, gain * 0.42, 0.012)

    def tap(self, at, hz, gain=0.45, hard=0.8):
        # A cluster of short material resonances and contact grit keep
        # impacts distinct from the sustained chimes.
        self.bell(at, 0.066 + hard * 0.089, hz, gain * 0.6, (1, 1.74, 2.68, 4.29), 6.9)
        self.rustle(at, 0.067, hz * 0.66, min(9700, hz * 4), gain * 0.86, 0.03, 490)
        self.rustle(at, 0.041, 120, 900 + hard * 5200, gain * 0.68, 0.016, 390)

    def scrape(self, at, length, hz, gain=0.35, rate=46):
        self.rustle(
            at, length, max(100, hz * 0.52), min(9700, hz * 2.9), gain, 0.09, rate * 2
        )
        for start in self.rng.uniform(0, length, int(rate * length)):
            self.tap(
                at + start,
                hz * self.rng.uniform(0.5, 1.65),
                gain * self.rng.uniform(0.09, 0.55),
                0.5,
            )

    def bird(self, at, length, pitch, gain=0.42, vibrato=22):
        buf, t, x = self.span(at, length)
        f = curve(pitch, x) * (1 + 0.017 * np.sin(t * TAU * vibrato))
        phase = np.cumsum(f) * TAU / RATE
        breath = unit(band(self.rng.standard_normal(len(t)), 600, 7100))
        env = np.sqrt(np.sin(np.pi * x)) * (0.81 + 0.19 * np.cos(14 * x))
        buf += gain * env * (np.sin(phase) + 0.16 * np.sin(phase * 2) + 0.075 * breath)

    def cry(
        self,
        at,
        length,
        pitch,
        formants,
        gain=0.33,
        rough=0.18,
        flutter=17,
        shape=(0, 1, 0.87, 0.73, 0),
    ):
        buf, t, x = self.span(at, length)
        # A breathy, irregular pulse train passed through a pair of resonances.
        wobble = curve(self.rng.standard_normal(max(3, round(length * 95))), x)
        beat = np.sin(TAU * (flutter * t + 1.2 * t * t))
        f = curve(pitch, x) * (1 + 0.025 * beat + rough * 0.11 * wobble)
        phase = np.cumsum(f) * TAU / RATE
        noise = self.rng.standard_normal(len(t))
        source = np.zeros_like(t)
        for partial in range(1, min(40, int(9900 / max(pitch))) + 1):
            source += np.sin(phase * partial + rough * 0.22 * partial * wobble) / (
                partial**0.68
            )
        throat = curve(self.rng.uniform(0.06, 1, max(4, round(length * 125))), x)
        growl = (
            unit(band(noise, 76, 680))
            * (0.38 + throat)
            * np.maximum(0.24, 1 - 0.74 * beat)
        )
        source = unit(source) * (1 + rough * 1.7 * beat) + noise * rough * 2.7
        source += growl * rough**2 * 17 + rough * 0.6 * np.sin(phase * 0.5)
        resonances = np.zeros_like(t)
        for i, formant in enumerate(formants):
            resonances += unit(band(source, formant * 0.68, formant * 1.32)) / (
                1 + 0.4 * i
            )
        env = curve(shape, x) * np.sqrt(np.minimum(1, (1 - x) * 8))
        buf += (
            gain
            * env
            * unit(
                0.13 * source
                + resonances
                + rough**2 * 5.75 * growl
                + rough * 0.42 * unit(band(noise, 240, 3600))
            )
        )

    def bubbles(self, at, length, hz, count, gain=0.34):
        self.rustle(at, length, 140, 1300, gain * 0.56, 0.17)
        for i in range(count):
            start = self.rng.uniform(at, at + length * 0.84)
            f = hz * self.rng.uniform(0.58, 1.9)
            buf, t, x = self.span(start, self.rng.uniform(0.022, 0.082))
            env = np.minimum(1, x * 11) * np.exp(-x * 5)
            buf += (
                gain
                * self.rng.uniform(0.4, 1.1)
                * env
                * np.sin(TAU * t * f * (1 + x * 0.26))
            )

    def beat(self, at, count, length, low, high, gain=0.39):
        for i in range(count):
            d = length * (0.92 + i * 0.045)
            self.rustle(
                at, d * 0.79, low, high, gain * (1 - 0.48 * i / count), 0.47, 100
            )
            self.rustle(at + 0.032, d * 0.54, high, high * 2, gain * 0.24, 0.46, 140)
            at += d

    def render(self):
        # A diffuse early response softens transients. Keep tails short so
        # the live spatial mixer can still locate the cue accurately.
        ir = self.rng.normal(size=round(0.24 * RATE)) * np.exp(
            -np.linspace(0, 6, round(0.24 * RATE))
        )
        ir[:144] = 0
        ir = band(ir, 165, 4630)
        ir /= np.linalg.norm(ir)
        y = self.mix.copy()
        y += 0.208 * signal.oaconvolve(self.mix, ir)[: len(y)]
        filtered = band(y, 78, 7900)
        extent = np.flatnonzero(abs(filtered) > 1e-4)
        if not extent.size:
            raise ValueError("Empty clip")
        x = filtered[: extent[-1] + 560]
        x[:36] *= np.linspace(0, 1, 36)
        x[-400:] *= np.linspace(1, 0, 400)
        loud = x[: len(x) // 480 * 480].reshape(-1, 480)
        rms = np.sqrt(np.mean(loud * loud, axis=1))
        gain = 0.098 / np.sqrt(np.mean(rms[rms > rms.max() * 0.1] ** 2))
        clip = 0.86 * np.tanh(x * gain / 0.86)
        return np.rint(32767 * clip).astype("<i2").tobytes()


def alternate(k, s, second):
    """Two other gestures per trade, with distinct timing and materials."""
    if k == "caretaker":
        s.rustle(.01, .39, 900, 6200, .38, .35)
        if second:
            s.bubbles(.32, .31, 1240, 7)
        else:
            s.rustle(.42, .25, 750, 4800)
    elif k == "artisan":
        for t in ([.01, .32] if second else [.01]):
            s.tap(t, 410)
            s.bell(t, .69, 735 if second else 982)
    elif k == "salvager":
        s.tap(.01, 470)
        s.scrape(.12, .48 if second else .22, 670, rate=32)
        if not second:
            s.bell(.35, .28, 1620, .19)
    elif k == "lamptender":
        s.rustle(.01, .56, 310, 2400, .42, .07)
        if second:
            s.bell(.44, .35, 1410, .17)
        else:
            s.tap(.02, 1180)
            s.tap(.13, 1040)
    elif k == "porter":
        s.scrape(.01, .33 if second else .51, 215, rate=23)
        s.tap(.34 if second else .53, 134, .84, .31)
        if second:
            s.tap(.48, 181, .36, .39)
    elif k == "baker":
        for t in ([.01, .38] if second else [.01]):
            s.tap(t, 98, .58, .13)
            s.rustle(t, .24, 85, 940, .74, .045)
        if not second:
            s.rustle(.19, .39, 1350, 6500, .19, .36)
    elif k == "pondkeeper":
        s.bubbles(.01, .78 if second else .31, 485, 16 if second else 8)
        if not second:
            s.bubbles(.44, .22, 810, 4)
    elif k == "netmender":
        s.scrape(.01, .36, 2030, .27, 93)
        if second:
            s.scrape(.41, .19, 1650, .23, 76)
        else:
            s.tap(.39, 815, .23, .45)
    elif k == "mason":
        for t in ([.01, .34] if second else [.01]):
            s.tap(t, 255, .76)
            s.scrape(t + .03, .16, 1270, .36, 115)
        if not second:
            s.rustle(.16, .33, 530, 3800, .23)
    elif k == "archivist":
        s.rustle(.01, .39, 940, 7600, .32, .53)
        if second:
            s.rustle(.31, .27, 430, 4500, .24, .41)
        else:
            s.tap(.35, 245, .24, .23)
    else:
        raise ValueError(k)


def villagers(k, s):
    if k == "caretaker":
        s.rustle(0.01, 0.43, 1440, 7000, 0.31, 0.33, 67)
        s.bubbles(0.22, 0.48, 960, 18, 0.29)
    elif k == "artisan":
        for i, t in enumerate([0, 0.14, 0.426]):
            s.bell(t, 0.47, 870 + i * 14, 0.42, (1, 2.19, 3.73, 4.8))
            s.tap(t + 0.01, 345, 0.35)
    elif k == "salvager":
        s.scrape(0.01, 0.31, 810)
        s.tap(0.34, 523, 0.8)
        s.tap(0.42, 715, 0.37)
        s.bell(0.43, 0.36, 1500, 0.21)
    elif k == "lamptender":
        s.tap(0.015, 1301, 0.45)
        s.rustle(0.069, 0.38, 320, 2800, 0.37, 0.14)
        s.bell(0.403, 0.49, 1160, 0.54, (1, 2.31, 2.41))
        s.bell(0.408, 0.4, 1227, 0.25)
    elif k == "porter":
        s.rustle(0.01, 0.24, 170, 1650, 0.25, 0.4)
        s.tap(0.21, 145, 0.92, 0.34)
        s.tap(0.235, 206, 0.56, 0.32)
        s.tap(0.27, 305, 0.25, 0.52)
    elif k == "baker":
        for t in [0.012, 0.245, 0.541]:
            s.rustle(t, 0.121, 95, 1160, 0.63, 0.037)
            s.tap(t, 118, 0.63, 0.15)
            s.rustle(t + 0.036, 0.12, 2050, 7500, 0.1, 0.3)
    elif k == "pondkeeper":
        s.bubbles(0.01, 0.6, 660, 25, 0.56)
        s.rustle(0.033, 0.54, 370, 3700, 0.23, 0.14)
        s.tap(0.521, 342, 0.29, 0.4)
    elif k == "netmender":
        s.scrape(0.01, 0.25, 1860, 0.29, 85)
        s.tap(0.286, 720, 0.28, 0.53)
        s.rustle(0.376, 0.26, 1200, 4000, 0.23, 0.43, 350)
        s.tap(0.560, 898, 0.39, 0.46)
    elif k == "mason":
        for i, t in enumerate([0.01, 0.198, 0.476]):
            s.bell(t, 0.29, 1178 + i * 19, 0.24, (1, 2.23, 4.115))
            s.tap(t + 0.008, 298 - i * 17, 0.55)
            s.scrape(t + 0.028, 0.084, 1420, 0.31, 120)
    elif k == "archivist":
        s.rustle(0.02, 0.267, 1100, 7180, 0.22, 0.45, 189)
        s.rustle(0.122, 0.119, 250, 1750, 0.28, 0.23, 113)
        for t in [0.338, 0.454, 0.613, 0.694]:
            s.rustle(t, 0.081, 2000, 8300, 0.14, 0.22, 290)
    else:
        raise ValueError(k)


def wildlife(k, s):
    if k == "tuftback":
        s.cry(
            0.015,
            0.6,
            [225, 291, 285, 267, 199, 154],
            [565, 1450, 2290],
            0.32,
            0.126,
            9,
        )
        s.rustle(0.435, 0.23, 400, 1850, 0.065, 0.34)
    elif k == "siftfoot":
        for i in range(3):
            s.scrape(0.02 + 0.143 * i, 0.102, 1720, 0.35, 96)
        s.bird(0.427, 0.109, [1420, 1750, 1520, 970], 0.19)
    elif k == "chimehorn":
        s.cry(0.01, 0.46, [251, 222, 185, 112], [455, 923], 0.4, 0.33, 9)
        s.bell(0.168, 0.56, 920, 0.12)
    elif k == "chimehorn_warn":
        for t, h in [(0.015, 719), (0.208, 962), (0.44, 1441)]:
            s.bell(t, 0.654, h, 0.43, (1, 2.018, 2.68, 4.44), 3)
    elif k == "mossback_hare":
        for t, h in [(0.018, 206), (0.135, 185)]:
            s.tap(t, h, 0.65, 0.05)
            s.rustle(t, 0.164, 1300, 4700, 0.24, 0.32)
        s.rustle(0.267, 0.128, 2570, 7590, 0.167, 0.35)
        s.rustle(0.389, 0.109, 2350, 6490, 0.14, 0.24)
    elif k == "ironcrest_ibex":
        s.tap(0.018, 566, 0.59)
        s.tap(0.104, 426, 0.42)
        s.cry(
            0.187, 0.39, [335, 420, 362, 259, 192], [919, 1344, 2180], 0.26, 0.181, 13
        )
    elif k == "brambleback":
        s.cry(0.01, 0.27, [147, 124, 89], [341, 703, 1451], 0.29, 0.41, 26)
        s.scrape(0.131, 0.225, 1030, 0.49)
        s.scrape(0.419, 0.251, 740, 0.4)
    elif k == "sunpelt":
        for t, p in [(0.016, 797), (0.214, 850)]:
            s.cry(
                t,
                0.156,
                [p * 0.65, p, p * 1.19, p * 0.6],
                [951, 1750, 2460],
                0.275,
                0.149,
                27,
            )
    elif k == "frostpad":
        s.cry(0.01, 0.578, [341, 527, 589, 548, 440, 270], [651, 1650], 0.25, 0.133, 14)
        s.rustle(0.456, 0.24, 740, 2900, 0.09, 0.26)
    elif k == "gloam_snail":
        s.rustle(0.01, 0.374, 450, 1681, 0.12, 0.26)
        s.bubbles(0.117, 0.37, 1520, 8, 0.29)
        s.tap(0.422, 517, 0.159, 0.04)
    elif k == "sailbill":
        for t, p in [(0.013, 433), (0.327, 383)]:
            s.cry(
                t,
                0.275,
                [p * 0.8, p * 1.53, p * 1.21, p * 0.63],
                [1100, 1630, 2750],
                0.35,
                0.24,
                25,
            )
    elif k == "ribbonfin":
        s.bubbles(0.019, 0.48, 1450, 8, 0.29)
        s.rustle(0.052, 0.29, 230, 980, 0.268, 0.46)
    elif k == "glass_minnow":
        for i in range(3):
            s.bubbles(0.02 + i * 0.062, 0.17, 2040, 6, 0.276)
            s.rustle(0.054 + i * 0.084, 0.18, 710, 2950, 0.132, 0.21)
    elif k == "siltback_terrapin":
        s.tap(0.025, 245, 0.412, 0.34)
        s.tap(0.137, 361, 0.33, 0.23)
        s.rustle(0.01, 0.487, 250, 1950, 0.19, 0.44)
        s.bubbles(0.307, 0.36, 765, 11)
    elif k == "saltfan_shrimp":
        for i, t in enumerate([0.017, 0.086, 0.231, 0.286, 0.317]):
            s.tap(t, 1880 + i * 109, 0.26, 0.574)
            s.bubbles(t, 0.09, 1450, 2, 0.29)
    elif k == "duskfin":
        s.bubbles(0.011, 0.31, 507, 10, 0.42)
        s.bubbles(0.362, 0.209, 389, 7, 0.33)
        s.rustle(0.097, 0.376, 160, 762, 0.24, 0.45)
    elif k == "kelpback_ray":
        s.beat(0.01, 2, 0.392, 109, 546, 0.31)
        s.bubbles(0.098, 0.677, 436, 16, 0.27)
    elif k == "windcrest":
        s.bird(0.011, 0.501, [1141, 2269, 2082, 1548, 1192, 776], 0.39, 27)
        s.beat(0.148, 2, 0.191, 320, 1630, 0.24)
    elif k == "reedwing":
        for t, h in [(0.012, 2040), (0.092, 2440), (0.253, 2090), (0.361, 2480)]:
            s.bird(t, 0.079, [h, h * 1.49, h * 0.89], 0.25, 46)
        s.beat(0.095, 4, 0.085, 470, 2450, 0.17)
    elif k == "quartzwing_moth":
        s.beat(0.015, 6, 0.068, 720, 3430, 0.192)
        s.bell(0.076, 0.29, 1986, 0.072, (1, 1.6, 3.27))
    elif k == "lantern_swift":
        s.bird(0.015, 0.129, [3230, 2757, 1844], 0.29)
        s.bird(0.172, 0.137, [1920, 3170, 2374], 0.32)
        s.bird(0.375, 0.215, [2017, 3048, 3620, 3280], 0.35)
    elif k == "snowkite":
        s.beat(0.048, 2, 0.226, 196, 1440, 0.237)
        s.bird(0.033, 0.673, [1930, 2060, 1800, 1340, 920, 728], 0.27, 34)
    else:
        raise ValueError(k)


def danger(k, s):
    if k == "veilpaw":
        s.cry(
            0.014,
            0.64,
            [116, 92, 121, 161, 188, 112],
            [380, 1031, 1790],
            0.426,
            0.37,
            32,
            (0, 0.8, 0.7, 0.8, 1, 0),
        )
        s.rustle(0.31, 0.324, 630, 2280, 0.228, 0.56)
    elif k == "reedcaller":
        for t, h in [(0.011, 293), (0.267, 371), (0.432, 465)]:
            s.cry(
                t,
                0.233,
                [h, h * 1.24, h * 1.03, h * 0.69],
                [694, 1341, 2610],
                0.32,
                0.217,
                38,
            )
        s.beat(0.046, 3, 0.187, 288, 1666, 0.194)
    elif k == "dunewheel":
        for i, t in enumerate([0.023, 0.17, 0.294, 0.39, 0.464, 0.52, 0.57, 0.618]):
            s.tap(t, 185 + i * 27, 0.57, 0.82)
            s.scrape(t, 0.067, 806, 0.22, 88)
        s.rustle(0.1, 0.611, 148, 760, 0.29, 0.77)
    elif k == "hollowbell":
        s.bell(0.014, 0.72, 326, 0.42, (1, 1.49, 2.78, 4.46), 2.86)
        s.bell(0.028, 0.628, 332, 0.279, (1, 1.46, 2.68, 4.35), 2.96)
        s.bell(0.338, 0.406, 163, 0.61, (1, 2.68, 3.73, 6.28))
        s.rustle(0.043, 0.606, 360, 780, 0.127, 0.673)
    elif k == "vaultback":
        s.bell(0.01, 0.824, 117, 0.63, (1, 2.73, 3.02, 5.47, 9.72))
        s.scrape(0.025, 0.454, 643, 0.59)
        s.scrape(0.52, 0.271, 1290, 0.48)
        s.bell(0.553, 0.462, 472, 0.6, (1, 1.6, 2.875, 4.391), 3.4)
    elif k == "shadehorn":
        s.scrape(0.02, 0.235, 1187, 0.595)
        s.scrape(0.308, 0.213, 1056, 0.54)
        s.tap(0.584, 176, 0.72, 0.38)
        s.cry(0.348, 0.437, [195, 125, 114, 82], [512, 890, 1520], 0.272, 0.53, 23)
    elif k == "rootlurker":
        for i, t in enumerate([0.017, 0.094, 0.201, 0.261, 0.376, 0.441, 0.465]):
            s.tap(t, 544 - i * 49, 0.37 + 0.06 * i, 0.63)
            s.rustle(t, 0.094, 623, 3300, 0.37, 0.06)
        s.cry(0.206, 0.432, [102, 123, 146, 98], [359, 717], 0.185, 0.49, 21)
    elif k == "slate_rattler":
        for i, t in enumerate(
            [
                0.011,
                0.151,
                0.269,
                0.38,
                0.467,
                0.538,
                0.596,
                0.648,
                0.693,
                0.734,
                0.771,
                0.805,
            ]
        ):
            s.tap(t, 782 + i * 87, 0.397 + 0.035 * i)
            s.tap(t + 0.013, 1092 + i * 66, 0.25)
        s.rustle(0.181, 0.691, 1600, 5200, 0.191, 0.71)
    elif k == "siltmaw":
        s.bubbles(0.01, 0.469, 518, 23, 0.68)
        s.cry(0.167, 0.414, [74, 85, 144, 113], [311, 578, 923], 0.21, 0.46, 28)
        s.rustle(0.386, 0.315, 220, 3140, 0.464, 0.37)
    elif k == "rime_prowler":
        s.scrape(0.02, 0.207, 1780, 0.392)
        s.cry(
            0.076,
            0.686,
            [79, 128, 209, 233, 132, 83],
            [589, 1280, 2147],
            0.347,
            0.331,
            19,
        )
        s.rustle(0.5, 0.336, 1894, 4890, 0.316, 0.143)
    elif k == "rift_skimmer":
        s.beat(0.018, 3, 0.199, 227, 1527, 0.413)
        s.bird(0.071, 0.711, [1766, 2488, 1675, 1084, 920, 698, 420], 0.178, 37)
        s.rustle(0.469, 0.434, 420, 2460, 0.516, 0.66)
    elif k == "saltclaw":
        for t, h in [(0.011, 588), (0.152, 707), (0.482, 642), (0.575, 942)]:
            s.tap(t, h, 0.695)
            s.tap(t + 0.028, h * 1.49, 0.47)
        s.bubbles(0.116, 0.654, 1004, 25, 0.48)
        s.scrape(0.56, 0.284, 1140, 0.53)
    else:
        raise ValueError(k)


def recoil(k, s):
    # The attack pattern stops abruptly when light reaches it. Each material
    # has a shorter, falling reply so a retreat never sounds like a new attack.
    if k in ("veilpaw", "rime_prowler", "shadehorn", "reedcaller"):
        h = {"veilpaw": 293, "rime_prowler": 407, "shadehorn": 174, "reedcaller": 603}[
            k
        ]
        s.cry(
            0.012,
            0.357,
            [h * 0.75, h, h * 0.51, h * 0.4],
            [h * 1.9, 1160, 2250],
            0.327,
            0.29,
            26,
        )
        s.rustle(0.157, 0.31, 430, 2890, 0.185, 0.26)
    elif k in ("siltmaw", "saltclaw"):
        s.bubbles(0.016, 0.325, 737 if k == "saltclaw" else 423, 21, 0.55)
        s.rustle(0.02, 0.354, 160, 2604, 0.422, 0.13)
    elif k in ("hollowbell", "vaultback"):
        h = 493 if k == "hollowbell" else 266
        s.bell(0.014, 0.397, h, 0.46, (1, 1.316, 2.48))
        s.bell(0.091, 0.448, h * 0.735, 0.37, (1, 2.775, 4.53))
        s.scrape(0.063, 0.181, 971, 0.259)
    elif k == "rift_skimmer":
        s.beat(0.012, 2, 0.174, 426, 1930, 0.56)
        s.bird(0.016, 0.224, [1401, 920, 512], 0.223)
    else:
        h = {"rootlurker": 639, "slate_rattler": 1276, "dunewheel": 366}[k]
        s.scrape(0.026, 0.291, h, 0.49)
        for i in range(3):
            s.tap(0.01 + i * 0.132, h * (1 - 0.23 * i), 0.51 - 0.14 * i)


def cues():
    catalog = (ROOT / "Assets/Blockiverse/Scripts/Npc/NpcCatalog.cs").read_text("utf-8")
    for family, key in re.findall(
        r'new\(NpcKind\.\w+, NpcFamily\.(\w+), "([a-z_]+)"', catalog
    ):
        if family == "Resident":
            continue
        sound = Sound(key)
        if family == "Worker":
            villagers(key, sound)
            for i in (1, 2):
                name = f"{key}_{i}"
                other = Sound(name)
                alternate(key, other, i == 2)
                yield name, other.render()
        elif family == "Enemy":
            danger(key, sound)
        else:
            wildlife(key, sound)
        yield key, sound.render()
        if family == "Enemy":
            sound = Sound(key + "_recoil")
            recoil(key, sound)
            yield key + "_recoil", sound.render()
    bell = Sound("chimehorn_warn")
    wildlife("chimehorn_warn", bell)
    yield "chimehorn_warn", bell.render()


def save(dest, key, data):
    dest.mkdir(parents=True, exist_ok=True)
    path = dest / (key + ".wav")
    with io.BytesIO() as buf:
        with wave.open(buf, "wb") as f:
            f.setparams((1, 2, RATE, 0, "NONE", ""))
            f.writeframes(data)
        if not path.is_file() or buf.getvalue() != path.read_bytes():
            path.write_bytes(buf.getvalue())
    if dest == DEST:
        meta = path.with_suffix(".wav.meta")
        if not meta.exists():
            guid = hashlib.sha256(("field-sound/" + key).encode()).hexdigest()[:32]
            meta.write_bytes(
                f"""fileFormatVersion: 2
guid: {guid}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 6
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 24000
    compressionFormat: 0
    quality: 1
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {{}}
  forceToMono: 1
  normalize: 0
  preloadAudioData: 1
  loadInBackground: 0
  ambisonic: 0
  3D: 1
  userData:
  assetBundleName:
  assetBundleVariant:
""".encode()
            )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--import-reviewed",
        action="store_true",
        help="Copy only takes matching a previous preview.",
    )
    parser.add_argument(
        "--with-workers",
        action="store_true",
        help="Include locally generated, separately auditioned worker reactions.",
    )
    opts = parser.parse_args()
    parts = dict(cues())
    if opts.with_workers:
        for i in range(6):
            key = f"startle_{i}"
            with wave.open(str(ROOT / ".tmp/voice-workshop" / (key + ".wav"))) as f:
                if f.getparams()[:3] != (1, 2, RATE):
                    raise ValueError(key)
                parts[key] = f.readframes(f.getnframes())
    for key, data in parts.items():
        if not 0.17 * RATE < len(data) // 2 < 1.4 * RATE:
            raise ValueError(key)
        if opts.import_reviewed:
            with wave.open(str(STAGE / (key + ".wav")), "rb") as f:
                if f.readframes(f.getnframes()) != data:
                    raise ValueError("Changed " + key)
        else:
            save(STAGE, key, data)
    if opts.import_reviewed:
        for key, data in parts.items():
            save(DEST, key, data)
    else:
        for start in range(0, len(parts), 9):
            group = list(parts)[start : start + 9]
            print(start, " ".join(group))
            save(
                STAGE, "Listen" + str(start), bytes(11040).join(parts[k] for k in group)
            )
    print(
        len(parts), "cues", round(sum(map(len, parts.values())) / 48000, 1), "seconds"
    )


if __name__ == "__main__":
    main()
