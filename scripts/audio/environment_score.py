"""Offline environmental sound design. Each cue has an independent random seed.

Inputs are first-pass PCM masters, never previous outputs of this mix. The
periodic filters preserve loop boundaries. One-shots receive separate edge
fades after the last filter. NumPy is only required at render time.
"""

import hashlib
import wave

import numpy as np
from audio_asset_common import SAMPLE_RATE as R


def read(path):
    with wave.open(str(path), "rb") as stream:
        if stream.getsampwidth() != 2 or stream.getframerate() != R:
            raise ValueError(f"{path}: expected 44.1 kHz 16-bit PCM")
        frames = np.frombuffer(stream.readframes(stream.getnframes()), "<i2")
        return frames.reshape(-1, stream.getnchannels()).astype(float) / 32768


def save(path, x):
    if not np.isfinite(x).all() or peak(x) >= 0.99998:
        raise ValueError(f"{path}: invalid signal or insufficient headroom")
    with wave.open(str(path), "wb") as stream:
        stream.setparams((x.shape[1] if x.ndim == 2 else 1, 2, R, 0, "NONE", ""))
        stream.writeframes(np.rint(x * 32767).astype("<i2").tobytes())


def gain(a):
    return 10 ** (a / 20)


def peak(a):
    return np.max(abs(a))


def rms(a):
    return np.sqrt(np.mean(a * a))


def resample(x, n):
    # Band-limited periodic interpolation or decimation.
    m = len(x)
    if m == n:
        return x
    X = np.fft.rfft(x, axis=0)
    if n < m:
        X[n // 2] = 0
    return np.fft.irfft(X, n=n, axis=0) * (n / m)


def n(t):
    return round(R * t)


def clock(d):
    return np.arange(n(d)) / R


def envelope(t, attack, decay):
    return np.sin(np.pi * 0.5 * np.clip(t / attack, 0, 1)) ** 2 * np.exp(
        -np.maximum(0, t - attack) / decay
    )


def fades(x, attack=0.01, release=0.04):
    y = x.copy()
    for end, d in [(False, attack), (True, release)]:
        m = min(len(x) // 2, n(d))
        if m:
            a = np.sin(np.linspace(0, np.pi / 2, m)) ** 2
            if y.ndim == 2:
                a = a[:, None]
            if end:
                y[-m:] *= a[::-1]
            else:
                y[:m] *= a
    return y


def unit(x):
    return x / max(1e-12, rms(x))


def level(x, db):
    return unit(x) * gain(db)


def eq(x, lo=0, hi=21000, order=3, peaks=()):
    # Circular filtering for loops.
    f = np.fft.rfftfreq(len(x), 1 / R).clip(0.001)
    filt = (1 + (lo / f) ** (order * 2)) ** -0.5 * (1 + (f / hi) ** (order * 2)) ** -0.5
    for center, width, dbs in peaks:
        filt *= gain(dbs * np.exp(-0.5 * (np.log2(f / center) / width) ** 2))
    if x.ndim == 2:
        filt = filt[:, None]
    return np.fft.irfft(np.fft.rfft(x, axis=0) * filt, n=len(x), axis=0)


def stereo(a, b=None):
    if a.ndim == 2:
        return a
    return np.column_stack((a, a if b is None else b))


def add(y, x, when, vol=1, pan=0, wrap=False):
    i = n(when)
    if y.ndim == 2 and x.ndim == 1:
        x = stereo(x * np.sqrt(1 - pan), x * np.sqrt(1 + pan))
    if wrap:
        i %= len(y)
    m = min(len(x), len(y) - i)
    if m > 0:
        y[i : i + m] += vol * x[:m]
    if m < len(x) and wrap:
        y[: len(x) - m] += vol * x[m:]


def stretch(x, d, roll=0):
    return np.roll(resample(x, n(d)), n(roll), axis=0)


def lowcrest(x, knee=4.2):
    z = x / (knee * rms(x))
    return np.tanh(z) * knee * rms(x)


def master(x, vol, lo=65, hi=14500, ceiling=0.76, oneshot=False):
    y = eq(x, lo, hi, 4)
    if oneshot:
        y = fades(y, 0.0027, min(0.066, len(y) * 0.18 / R))
    y = level(y, vol)
    if peak(y) > ceiling:
        y = ceiling * np.tanh(y / ceiling)
    if oneshot and peak(y) < 0.313:
        y *= 0.32 / peak(y)
    return y


def plip(f, decay, bend=0.24, attack=0.001):
    # Damped water resonances excited by a tiny impact.
    t = clock(decay * 6)
    return envelope(t, attack, decay) * (
        np.sin(2 * np.pi * f * (t + bend * 0.65 * t**2 / decay))
        + 0.16 * np.sin(4 * np.pi * f * t)
    )


class EnvironmentMix:
    def __init__(self, cue, sources):
        self.cue = cue
        self.sources = sources
        self.used = set()
        seed = hashlib.sha256(("Field Journal \u2022 " + cue).encode()).digest()[:8]
        self.rng = np.random.default_rng(int.from_bytes(seed, "little"))

    def source(self, name, fold=True):
        self.used.add(name)
        x = read(self.sources[name])
        return x.mean(axis=1) if fold else x

    def pink(self, d, lo, hi, s=1, order=2):
        x = self.rng.standard_normal(n(d))
        f = np.fft.rfftfreq(len(x), 1 / R).clip(0.001)
        w = (
            f ** (-0.5 * s)
            * (1 + (lo / f) ** (2 * order)) ** (-0.5)
            * (1 + (f / hi) ** (2 * order)) ** (-0.5)
        )
        return unit(np.fft.irfft(np.fft.rfft(x) * w, n=len(x)))

    def air(self, d, lo, hi, s=1, width=0.76):
        # A coherent core surrounded by independent gusts.
        a = self.pink(d, lo, hi, s)
        b = self.pink(d, lo, hi, s)
        return unit(stereo(a + width * b, a - width * b))

    def undulate(self, d, parts=8):
        t = np.arange(n(d)) * (parts / n(d))
        vals = self.rng.random(parts)
        vals[0] = 0.0
        vals[-2] = 1
        j = t.astype(int)
        m = 0.5 - 0.5 * np.cos((t - j) * np.pi)
        return vals[j % parts] * (1 - m) + vals[(j + 1) % parts] * m

    def vary(self, x, d, low, high, parts):
        shape = low + (high - low) * self.undulate(d, parts)
        return x * (shape[:, None] if x.ndim == 2 else shape)

    def fleck(self, d, f, width=0.9):
        # Short windowed noise impulse with no fixed pitches.
        t = clock(d)
        # Preserve the reviewed grain sequence after retiring random decay times.
        self.rng.random()
        return fades(
            self.pink(d, f * 2 ** (-width), min(16200, f * 2**width), 0.75, 3)
            * np.exp(-t * 3.7 / d),
            min(d * 0.08, 0.0016),
            d * 0.22,
        )

    def grains(
        self,
        x,
        start,
        length,
        count,
        hz=(900, 4200),
        size=(0.008, 0.031),
        vol=0.28,
        wrap=True,
    ):
        taps = [
            self.fleck(self.rng.uniform(*size), np.exp(self.rng.uniform(*np.log(hz))))
            for _ in range(min(53, count))
        ]
        for _ in range(count):
            amp = vol * (0.16 + 0.84 * self.rng.random() ** 2)
            add(
                x,
                taps[self.rng.integers(len(taps))],
                start + length * self.rng.random(),
                amp,
                self.rng.uniform(-0.93, 0.93),
                wrap,
            )

    def wind_loop(self):
        d = 28
        a = (
            unit(eq(stretch(self.source("day_ambience_loop", False), d), 720, 2700, 3))
            * 0.19
        )
        # Breeze in the boughs. Add rustles on swells, no high whistle.
        a += self.vary(self.air(d, 120, 760, 1.5, 0.62), d, 0.46, 1.19, 12)
        a += self.vary(self.air(d, 450, 3200, 1.3), d, 0.14, 0.53, 21)
        a += self.vary(self.air(d, 1290, 6750, 1.05), d, 0.028, 0.19, 36)
        leaves = np.zeros_like(a)
        for t in (0.72, 3.6, 6.9, 12.1, 14.9, 19.5, 24.2, 26.6):
            span = self.rng.uniform(0.34, 1.65)
            self.grains(
                leaves,
                t,
                span,
                self.rng.integers(59, 152),
                (1200, 4600),
                (0.011, 0.07),
                0.42,
            )
            add(
                leaves,
                fades(self.pink(span, 740, 3400), span * 0.38, span * 0.62),
                t,
                0.29,
                self.rng.uniform(-0.84, 0.84),
                True,
            )
        a += 0.54 * leaves
        return master(a, -30.2, 98, 8600)

    def snow_wind_loop(self):
        d = 26
        swell = self.undulate(d, 10)
        a = self.air(d, 117, 534, 1, 0.5) * (0.58 + 1.05 * swell[:, None])
        a += self.vary(self.air(d, 358, 1550, 1.25), d, 0.18, 0.82, 15)
        a += self.air(d, 1240, 6390, 1.2) * (0.083 + 0.31 * swell[:, None])
        a += self.vary(self.air(d, 435, 537, 1.5, 0.38), d, 0.0, 0.15, 9)
        fine = np.zeros_like(a)
        self.grains(fine, 0, d, 3300, (1990, 7180), (0.006, 0.031), 0.23)
        # Snow crossing the listener in shallow arcs. Keep wind broad and slightly icy.
        for t in (0.2, 3.9, 8.1, 11.76, 18.05, 21.08):
            span = self.rng.uniform(1.35, 4.75)
            u = clock(span) / span
            v = self.pink(span, 370, 1020, 0.83, 3)
            band = fades(
                (v + 0.15 * self.pink(span, 970, 3500, 1.4)), 0.36 * span, 0.64 * span
            )
            pans = 0.68 * np.sin(np.pi * (u - 0.5)) * self.rng.choice([-1, 1])
            add(
                a,
                stereo(band * (1 - pans), band * (1 + pans)),
                t,
                self.rng.uniform(0.37, 0.88),
                wrap=True,
            )
        a += fine * (0.4 + swell[:, None])
        return master(a, -29.8, 93, 9700)

    def thunder_far(self):
        d = 3.9
        y = np.zeros((n(d), 2))
        # Smaller layers of the recorded storm, delayed and pitched for distance.
        near = self.source("thunder_near", False)
        far = self.source("thunder_far", False)
        for t, sd, a in [(0.012, 3.7, 0.65), (0.214, 2.92, 0.34), (0.83, 3.05, 0.27)]:
            x = unit(eq(stretch(near, sd), 93, 410, 2))
            add(y, fades(x, 0.11, 0.72), t, a)
        y += 0.37 * unit(eq(stretch(far, d), 75, 435, 2))
        bed = self.air(d, 85, 228, 1, 0.27)
        y += (
            0.87
            * bed
            * (
                envelope(clock(d), 0.34, 1.7)
                + 0.59 * envelope(clock(d) - 1.48, 0.25, 0.87)
            )[:, None]
        )
        y += (
            0.18 * self.air(d, 234, 840, 1.32) * envelope(clock(d), 0.23, 0.96)[:, None]
        )
        return master(fades(y, 0.065, 0.71), -25.1, 76, 1500, oneshot=True)

    def night_ambience_loop(self):
        d = 32
        y = self.vary(self.air(d, 127, 640, 1.42), d, 0.21, 0.62, 15)
        y += self.vary(self.air(d, 850, 4100, 1.23), d, 0.041, 0.14, 29)
        # Quiet stereo answer calls have slightly different pitches, phrases and gaps.
        old = unit(
            eq(stretch(self.source("night_ambience_loop", False), d, 7), 1850, 5500)
        )
        y += self.vary(old, d, 0.056, 0.18, 24)
        for f, pan, vol, start, spacing in [
            (3485, -0.54, 0.30, 0.38, 3.12),
            (2970, 0.62, 0.26, 2.02, 4.29),
            (4140, 0.15, 0.19, 1.3, 2.36),
        ]:
            while start < d:
                rep = self.rng.integers(2, 6)
                for j in range(rep):
                    at = start + j * self.rng.uniform(0.152, 0.18)
                    length = self.rng.uniform(0.068, 0.133)
                    t = clock(length)
                    q = t / length
                    v = (
                        0.51 + 0.49 * np.cos(2 * np.pi * self.rng.uniform(36, 59) * t)
                    ) ** 1.65
                    s = np.sin(
                        2
                        * np.pi
                        * f
                        * self.rng.uniform(0.997, 1.005)
                        * (1 + 0.008 * q)
                        * t
                    )
                    sound = fades(
                        (s + 0.36 * self.pink(length, f * 0.9, f * 1.12, 0.91, 7)) * v,
                        0.012,
                        0.025,
                    )
                    add(y, sound, at, vol * self.rng.uniform(0.52, 1), pan, True)
                start += self.rng.uniform(0.7, 1.8) * spacing
        # Distant night-bird call, short delay from the other side of the meadow.
        for start in (7.81, 24.52):
            for k in range(2):
                t = clock(0.49)
                q = t / 0.49
                freq = 483 - 19 * k + 42 * np.sin(np.pi * q) - 52 * q
                call = fades(np.sin(2 * np.pi * np.cumsum(freq) / R), 0.11, 0.33)
                add(y, call, start + 0.55 * k, 0.155, 0.31)
                add(y, call, start + 0.55 * k + 0.102, 0.056, -0.32)
        return master(y, -33.8, 119, 8200)

    def day_ambience_loop(self):
        d = 26
        x = self.source("day_ambience_loop", False)
        # Reduce the very close flyby. Preserve the recorded meadow birds and grass.
        x = stretch(x, d, 1.8)
        y = unit(
            eq(x, 149, 9400, 3, [(346, 0.46, -15), (644, 0.39, -7), (950, 0.31, -4)])
        )
        y += self.vary(self.air(d, 140, 1750, 1.36), d, 0.34, 0.74, 12)
        y += self.vary(self.air(d, 1820, 4900, 1.2), d, 0.08, 0.18, 29)
        return master(y, -31, 106, 12000)

    def cave_ambience_loop(self):
        x = self.source("cave_ambience_loop", False)
        y = eq(x, 97, 8400, 3, [(334, 0.8, 2), (1390, 0.82, 4.8)])
        return master(y, -32.6, 87, 8400)

    def torch_ignite(self):
        d = 0.53
        x = clock(d)
        old = unit(eq(self.source("torch_ignite"), 188, 5600))
        y = (
            self.pink(d, 215, 1500, 1.25) + 0.38 * self.pink(d, 1240, 5600)
        ) * envelope(x, 0.044, 0.072)
        y += 0.44 * self.pink(d, 638, 3160, 0.76) * envelope(x, 0.005, 0.012)
        add(y, fades(lowcrest(old, 4.4)[n(0.19) :], 0.016, 0.057), 0.062, 0.104)
        self.grains(y, 0.016, 0.12, 13, (1150, 5200), (0.008, 0.036), 0.44, False)
        return master(y, -23.8, 108, 10500, oneshot=True)

    def torch_loop(self):
        d = 18
        a = unit(eq(self.source("torch_loop"), 282, 5900, 2))
        b = unit(eq(self.source("campfire_loop"), 440, 7900, 2))
        # A steady, soft flame with intermittent spit, distinct from larger fire.
        y = self.vary(self.pink(d, 161, 735, 1.55), d, 0.49, 1.22, 32)
        y += self.vary(self.pink(d, 590, 2420, 1.28), d, 0.16, 0.48, 41)
        y += self.vary(self.pink(d, 1785, 6550), d, 0.074, 0.23, 67)
        y += 0.41 * np.tile(lowcrest(a, 5.4), 2)
        y += 0.37 * stretch(lowcrest(b, 6.8), d)
        self.grains(y, 0, d, 105, (1280, 4900), (0.004, 0.033), 1.13)
        return master(y, -31.6, 117, 10000)

    def emberflow_loop(self):
        d = 22
        # Slow, viscous swells. Suppress wood crackles and move the bubble motion up from sub-bass.
        base = self.source("emberflow_loop")
        y = unit(eq(stretch(base, d, 4.78), 84, 460, 3)) * 0.34
        y += self.vary(self.pink(d, 106, 320, 1.6), d, 0.39, 1.08, 17)
        y += self.vary(self.pink(d, 390, 1190), d, 0.06, 0.25, 31)
        y += self.vary(self.pink(d, 1600, 4930, 0.73), d, 0.021, 0.086, 51)
        y += unit(eq(stretch(base[::-1], d, 2.81), 450, 1390, 3)) * 0.10
        at = 0.17
        while at < d:
            weight = self.rng.uniform(0.92, 2.6)
            for i in range(self.rng.integers(1, 5)):
                f = self.rng.uniform(152, 306)
                dec = self.rng.uniform(0.024, 0.06)
                note = plip(f, dec, self.rng.uniform(0.11, 0.47), 0.008)
                add(y, note, at, weight, wrap=True)
                add(
                    y,
                    plip(f * 1.8, dec * 0.49, 0.36),
                    at + 0.032,
                    0.35 * weight,
                    wrap=True,
                )
                add(
                    y,
                    self.fleck(0.21, f * 0.84, 0.98),
                    at + 0.021,
                    weight * 0.58,
                    wrap=True,
                )
                add(y, self.fleck(0.13, 1430), at + 0.06, 0.18 * weight, wrap=True)
                at += self.rng.uniform(0.082, 0.316)
            at += self.rng.uniform(0.36, 1.42)
        return master(y, -30.5, 82, 6640)

    def quench(self):
        d = 0.91
        y = np.zeros(n(d))
        t = clock(d)
        a = eq(self.source("quench"), 210, 5800, 3, [(3290, 0.7, -6.5)])
        add(y, unit(fades(a, 0.012, 0.14)), 0.006, 0.5)
        y += self.pink(d, 320, 2000, 0.88) * envelope(t, 0.056, 0.155) * 1.6
        y += self.pink(d, 1450, 6300, 0.71) * envelope(t, 0.09, 0.248) * 0.88
        self.grains(y, 0, 0.31, 74, (730, 5100), (0.013, 0.05), 0.77, False)
        add(y, plip(336, 0.031), 0.005, 1.2)
        return master(y, -22.4, 152, 9750, oneshot=True)

    def water_scoop(self):
        # Preserve the real water but skip the quiet lead-in and soften the metal bowl edge.
        cut = self.source("water_scoop")[n(0.242) :]
        y = np.zeros(n(0.723))
        t = clock(0.723)
        add(
            y,
            unit(lowcrest(eq(cut, 318, 6900, 3, [(3680, 1, -3.5)]), 6.3)),
            0.007,
            0.36,
        )
        s = fades(self.source("swim_stroke")[n(0.11) : n(0.54)], 0.008, 0.12)
        add(y, unit(eq(s, 360, 4120)), 0, 0.42)
        y += self.pink(0.723, 530, 2490, 0.63) * envelope(t, 0.071, 0.137) * 0.53
        for z, f in [
            (0.013, 570),
            (0.055, 449),
            (0.127, 770),
            (0.272, 920),
            (0.521, 1320),
        ]:
            add(y, plip(f, 0.014), z, self.rng.uniform(0.3, 0.7))
        return master(y, -24, 169, 10300, oneshot=True)

    def water_splash(self):
        raw = self.source("water_splash")
        y = eq(raw, 103, 11300, 3, [(109, 0.43, -5.7), (640, 0.55, 1.5)])
        y = unit(y)
        self.grains(y, 0.012, 0.44, 89, (650, 4310), (0.015, 0.066), 0.62, False)
        return master(y, -18.9, 93, 14300, oneshot=True)

    def landing(self):
        fall = eq(self.source("landing"), 85, 560, 3)
        y = 0.63 * unit(fall)
        # A body landing is followed a little later by a short scuff.
        for at, asset, g in [
            (0, "footstep_earth_03", 0.77),
            (0.038, "footstep_wood_01", 0.66),
        ]:
            a = unit(eq(self.source(asset), 138, 3530))
            add(y, a, at, g)
        add(y, self.fleck(0.15, 239), 0.009, 1.4)
        return master(y, -19.7, 82, 7930, oneshot=True)

    def rain(self, heavy):
        d = 28 if heavy else 24
        rain = self.source("rain_light_loop", False)
        whole = eq(stretch(rain, d), 450, 8500, 3, [(1550, 0.72, -3)])
        a = unit(lowcrest(whole, 4.2 if heavy else 5.7))
        # Duck the isolated metallic taps, without drawing the background up between them.
        w = round(0.012 * R)
        env = np.sqrt(
            np.mean((a[: len(a) // w * w].reshape(-1, w, 2)) ** 2, axis=(1, 2))
        )
        smooth = np.maximum.reduce([np.roll(env, j) for j in range(-2, 3)])
        g = 1 / np.maximum(1, smooth / 1.42) ** 0.89
        a *= np.interp(
            np.arange(len(a)), np.arange(len(g)) * w + w / 2, g, period=len(a)
        )[:, None]
        # In a downpour use a second field layer under the drops. Attenuate the tent drumming.
        if heavy:
            roof = unit(
                lowcrest(
                    eq(
                        stretch(self.source("rain_heavy_loop", False), d, 8),
                        380,
                        7500,
                        3,
                    ),
                    3.6,
                )
            )
            a = 0.76 * a + 0.72 * roof
            a += self.vary(self.air(d, 120, 1520, 1.2), d, 0.59, 1.13, 12)
            a += 0.32 * self.air(d, 750, 9000, 1.34)
        else:
            a += self.vary(self.air(d, 160, 1020, 1.35), d, 0.31, 0.60, 11)
            a *= 0.83
        drops = np.zeros_like(a)
        self.grains(
            drops,
            0,
            d,
            round(d * (285 if heavy else 68)),
            (620, 6460),
            (0.009, 0.074),
            1.33 if heavy else 1.75,
        )
        for _ in range(int(d * (42 if heavy else 15))):
            t = self.rng.uniform(0, d)
            f = self.rng.uniform(430, 1900)
            pan = self.rng.uniform(-0.87, 0.87)
            amp = self.rng.uniform(0.12, 1.7)
            x = self.fleck(self.rng.uniform(0.011, 0.063), f * 1.62)
            add(drops, x, t, amp, pan, True)
            add(
                drops,
                plip(f, self.rng.uniform(0.003, 0.009), 0.12),
                t,
                0.44 * amp,
                pan,
                True,
            )
        a += drops * (0.29 if heavy else 0.24)
        a = self.vary(a, d, 0.76 if heavy else 0.63, 1.21, 11 if heavy else 17)
        return master(a, -28.8 if heavy else -31.8, 96, 13200)

    def swim(self, i):
        d = [0.696, 0.758, 0.722][i]
        x = clock(d)
        a = unit(eq(self.source("swim_stroke"), 250, 7300))
        b = self.source("water_splash")
        part = unit(eq(b[n([0.446, 0.35, 0.49][i]) :], 180, 9000))
        y = 0.31 * fades(stretch(a, d), 0.018, 0.16)
        add(y, fades(part, 0.061, 0.17), 0.016, 0.63)
        y += self.pink(d, 193, 1430, 1.24) * envelope(x, 0.088, 0.125) * 0.94
        self.grains(y, 0.024, 0.32, 48, (610, 4400), (0.016, 0.059), 0.49, False)
        return master(y, -23.2, 116, 11160, oneshot=True)

    def footstep(self, family, variant):
        raw = self.source(self.cue)
        d = len(raw) / R
        # Preserve the attack timing and material, take the sting out of the upper treble.
        hi = {"leaf": 7700, "soil": 6850, "gravelsand": 9900, "water": 8800}[family]
        y = eq(raw, 105, hi, 2, [(3650, 0.81, -3.3), (810, 0.76, 1.2)])
        y = unit(y)
        if family == "water":
            p = unit(
                eq(self.source("water_splash")[n(0.65) : n(0.65) + len(y)], 275, 6900)
            )
            y = 0.78 * y + fades(p, 0.027, 0.106) * 0.73
        else:
            step = unit(eq(self.source(f"footstep_earth_{variant:02d}"), 160, 1380))
            add(y, step, 0.001, 0.43 if family == "gravelsand" else 0.62)
        if family == "gravelsand" and variant in (1, 2):
            y += 0.31 * unit(eq(raw, 6270, 12800, 2))
        g = -27.1 if family != "water" else -26.4
        return master(y, g + 10 * np.log10(0.30 / d), 87, 16050, oneshot=True)

    def block_break(self, metal):
        a = self.source(self.cue)
        x = a[n(0.124 if metal else 0.065) :]
        # Reaction should follow the confirmed break, with no wait for a noisy lead-in.
        y = eq(x, 100, 11800, 2, [(4020, 1, -4 if metal else -1.5)])
        return master(y, -21.4, 87, 14400, oneshot=True)

    def block_place(self, material):
        base = unit(eq(self.source(self.cue), 90, 2200))
        y = np.zeros(n(0.21))
        add(y, base, 0, 0.8)
        add(y, unit(eq(self.source(f"footstep_{material}_02"), 180, 4500)), 0.005, 0.47)
        add(y, self.fleck(0.095, 316, 0.87), 0.006, 1.6)
        return master(y, -22.5, 84, 9500, oneshot=True)

    def render(self):
        cue = self.cue
        if cue.startswith("footstep_"):
            _, family, take = cue.split("_")
            return self.footstep(family, int(take))
        if cue.startswith("swim_stroke"):
            return self.swim(
                ("swim_stroke", "swim_stroke_02", "swim_stroke_03").index(cue)
            )
        if cue.startswith("rain_"):
            return self.rain(cue == "rain_heavy_loop")
        if cue.startswith("block_break_"):
            return self.block_break(cue == "block_break_oremetal")
        if cue.startswith("block_place_"):
            return self.block_place(cue.removeprefix("block_place_"))
        return getattr(self, cue)()


def render(cue, sources, dest):
    mix = EnvironmentMix(cue, sources)
    signal = mix.render()
    if mix.used != set(sources):
        raise ValueError(f"{cue}: unused inputs {set(sources) - mix.used}")
    save(dest, signal)
