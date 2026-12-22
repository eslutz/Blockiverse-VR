"""Synthesize original Field Journal interactions without recorded samples.

The sound primitives use milliseconds. The integer seeds are derived from
cue names, so adding a cue leaves each existing variation unchanged.
"""

import hashlib
import wave

import numpy as np

RATE = 44100


def n(ms):
    return round(ms * RATE / 1000)


def timeline(ms):
    return np.arange(n(ms)) * 1000 / RATE


def db(x):
    return 10 ** (x / 20)


def rms(x):
    return np.sqrt(np.mean(np.square(x)) + 1e-18)


def peak(x):
    return np.max(abs(x))


def power(x):
    return 10 * np.log10((x @ x) / n(200) + 1e-15)


def smooth(t):
    a = np.clip(t, 0.0, 1.0)
    return a * a * (3 - 2 * a)


def fade(t, att, rel):
    return smooth(t / att) * smooth((t[-1] - t) / rel)


def note(m):
    return 440 * 2 ** ((m - 69) / 12.0)


def write(path, x):
    path.parent.mkdir(parents=True, exist_ok=True)
    if not np.all(np.isfinite(x)) or peak(x) >= 0.995:
        raise ValueError(f"Unusable signal for {path.name}")
    with wave.open(str(path), "wb") as w:
        w.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        w.writeframes(np.round(x * 32767).astype("<i2").tobytes())


def band(x, lo, hi, slope=3):
    # Zero-phase band limiting with guard samples, before applying a contact envelope.
    h = max(40, int(0.02 * RATE))
    size = 1 << (len(x) + 2 * h - 1).bit_length()
    f = np.fft.rfftfreq(size, 1 / RATE)
    filt = ((1 + (f / hi) ** (2 * slope)) * (1 + (lo / np.maximum(f, 1e-6)) ** (2 * slope))) ** (
        -0.5
    )
    return np.fft.irfft(np.fft.rfft(np.pad(x, (h, h)), n=size) * filt, n=size)[h : h + len(x)]


def mix(buf, offset, s):
    off = n(offset)
    size = min(len(s), len(buf) - off)
    if size > 0:
        buf[off : off + size] += s[:size]


# Fitted shapes for a short tap, a hollow box, a larger timber, glass, a muted tine and stone.
# Each tuple specifies a relative frequency, the excitation weight and relative sustain.
MODES = {
    "wood": [
        (1, 1, 1),
        (1.48, 0.58, 0.73),
        (2.68, 0.59, 0.63),
        (3.93, 0.42, 0.48),
        (5.54, 0.18, 0.37),
        (6.91, 0.09, 0.31),
        (8.75, 0.07, 0.29),
    ],
    "peg": [
        (1, 0.8, 0.82),
        (1.94, 0.44, 1),
        (2.33, 0.61, 0.55),
        (3.66, 0.38, 0.52),
        (4.93, 0.25, 0.4),
        (7.21, 0.13, 0.29),
        (8.7, 0.1, 0.21),
    ],
    "box": [
        (1, 1, 1),
        (1.37, 0.75, 0.79),
        (1.97, 0.48, 0.9),
        (2.89, 0.43, 0.65),
        (4.56, 0.24, 0.5),
        (6.04, 0.21, 0.44),
        (8.37, 0.11, 0.36),
    ],
    "bar": [(1, 1, 1), (2, 0.26, 0.6), (3.92, 0.39, 0.51), (5.73, 0.18, 0.36), (7.37, 0.09, 0.28)],
    "glass": [
        (1, 1, 1),
        (2.007, 0.34, 0.75),
        (2.69, 0.28, 0.57),
        (4.04, 0.1, 0.43),
        (5.38, 0.09, 0.31),
        (6.55, 0.045, 0.36),
    ],
    "tine": [
        (1, 1, 1),
        (2.002, 0.24, 0.76),
        (3.003, 0.12, 0.5),
        (5.02, 0.18, 0.49),
        (6.21, 0.11, 0.32),
        (8.98, 0.06, 0.32),
    ],
    "felt": [
        (1, 0.82, 1),
        (1.61, 0.36, 0.78),
        (2.12, 0.48, 0.75),
        (2.61, 0.32, 0.48),
        (4, 0.15, 0.34),
    ],
    "rock": [
        (1, 0.85, 0.65),
        (1.32, 1, 0.99),
        (1.83, 0.57, 0.64),
        (2.42, 0.69, 0.64),
        (3.81, 0.64, 0.76),
        (5.47, 0.42, 0.52),
        (6.37, 0.29, 0.71),
        (7.12, 0.18, 0.55),
        (8.51, 0.21, 0.47),
        (10.3, 0.1, 0.25),
    ],
    "metal": [
        (1, 1, 0.93),
        (1.013, 0.25, 0.84),
        (2.52, 0.41, 0.71),
        (3.76, 0.21, 0.63),
        (4.97, 0.14, 0.39),
        (6.11, 0.07, 0.27),
    ],
}


class Sound:
    def __init__(self, duration, seed):
        self.x = np.zeros(n(duration))
        self.r = np.random.default_rng(int(hashlib.sha256(seed.encode()).hexdigest()[:8], 16))
        self.duration = duration

    def noise(self, t, lo, hi):
        a = band(self.r.normal(size=len(t)), lo, hi)
        return a / rms(a)

    def tone(self, at, freq, amp, tau, kind="wood", attack=0.65, drop=0.025):
        t = timeline(min(max(7, tau * 6), max(1, self.duration - at)))
        y = 0.0
        for j, (rel, weight, life) in enumerate(MODES[kind]):
            if rel * freq > 11000:
                continue
            pitch = freq * rel * self.r.uniform(0.997, 1.003)
            angle = 2 * np.pi * pitch * 0.001 * (t + drop * 3.2 * (1 - np.exp(-t / 3.2)))
            phi = self.r.uniform(-1.15, 1.15)
            y += (
                weight
                * self.r.uniform(0.88, 1.12)
                * np.sin(angle + phi)
                * np.exp(-t / (life * tau))
            )
        env = smooth(t / attack)
        mix(self.x, at, amp * y * env)

    def tap(self, at, freq, amp, tau=11, kind="wood", edge=0.33):
        self.tone(at, freq, amp, tau, kind)
        self.grain(at, amp * edge, 850, 5100, 0.22, max(1.5, tau * 0.14))
        self.grain(at + 0.5, amp * 0.30, freq * 0.66, freq * 2.4, 0.5, max(2, tau * 0.54))

    def grain(self, at, amp, lo, hi, att, dec):
        t = timeline(att + dec * 6)
        env = smooth(t / att) * np.exp(-np.maximum(0, t - att) / dec)
        mix(self.x, at, amp * self.noise(t, lo, hi) * env)

    def brush(self, at, d, amp, lo, hi, crest=0.38, drag=0.55, reverse=False):
        # Grain changes both density and spectral centre across a moving edge.
        t = timeline(d)
        u = t / d
        p = np.sin(np.pi / 2 * np.minimum(1, np.minimum(u / crest, (1 - u) / (1 - crest)))) ** 1.4
        ramp = smooth(u if not reverse else 1 - u)
        hull = self.noise(t, lo, hi * 0.57) * (1 - 0.53 * ramp) + self.noise(t, lo * 1.7, hi) * (
            ramp * 0.84 + 0.16
        )
        jitter = np.interp(
            u,
            np.linspace(0, 1, max(6, int(d / 2.9))),
            self.r.uniform(1 - drag, 1 + drag, max(6, int(d / 2.9))),
        )
        mix(self.x, at, amp * p * jitter * hull)

    def flecks(self, at, d, amp, lo, hi, dec, count, late=0.0):
        # A scatter of small impacts with independent velocity, damping and brightness.
        for _ in range(count):
            u = self.r.random() ** (1.5 - late)
            g = amp * self.r.uniform(0.19, 1.15) * (1 - 0.65 * u)
            f = self.r.uniform(lo, hi)
            self.grain(
                at + u * d,
                g,
                f * 0.58,
                f * 1.35,
                self.r.uniform(0.08, 0.66),
                dec * self.r.uniform(0.4, 1.5),
            )

    def paper(self, at, d, amp, back=False):
        # Sheet friction, three flexes and sparse fibres catching on the binding.
        self.brush(at, d, amp * 0.31, 260, 1940, 0.60 if back else 0.34, 0.68, back)
        self.brush(at + d * 0.12, d * 0.78, amp * 0.38, 1060, 4700, 0.55, 0.73, not back)
        for u, size, g in ((0.03, 0.25, 0.5), (0.32, 0.38, 1), (0.58, 0.29, 0.66)):
            if back:
                u = 1 - u - size
            self.brush(at + d * u, d * size, amp * g * 0.88, 510, 3150, 0.32, 0.58, back)
        for _ in range(int(5 + d * 0.17)):
            u = self.r.uniform(0.06, 0.91)
            a = amp * self.r.uniform(0.12, 0.8) * np.sin(u * np.pi) ** 0.56
            self.grain(
                at + d * u,
                a,
                self.r.uniform(750, 1600),
                self.r.uniform(2800, 6300),
                self.r.uniform(0.12, 0.35),
                self.r.uniform(0.4, 1.7),
            )
        for u in [0.19, 0.43, 0.68]:
            self.tone(
                at + d * u, self.r.uniform(340, 710), amp * 0.65, self.r.uniform(2.4, 4.6), "peg"
            )
        self.flecks(at + d * 0.08, d * 0.82, amp * 0.75, 940, 4900, 1.6, int(6 + d * 0.1))
        self.grain(at + 0.2 * d, amp * 1.13, 385, 950, 0.67, d * 0.036)
        self.tone(at + 0.24 * d, 293, amp * 0.74, 6.9, "box", 0.5, 0.2)
        self.grain(at + 0.76 * d, amp * 0.83, 540, 1750, 0.51, d * 0.029)
        self.grain(at + 0.83 * d, amp * 0.76, 309, 806, 1.1, d * 0.052)

    def chime(self, at, midi, amp, life, kind="tine", soft=1.65):
        f = note(midi)
        self.tone(at, f, amp, life, kind, soft, 0.006)
        self.tone(at + 1, f * 1.007, amp * 0.19, life * 0.76, "bar", soft * 1.3, 0.002)
        self.grain(at, 0.13 * amp, 1300, 4850, 0.38, 2.7)
        self.tone(at, f * 0.5, amp * 0.44, life * 0.24, "felt", 0.84, 0.022)

    def render(self, level, world=False):
        # Modest early reflections, no long tails. Low cut and rounded top for small speakers.
        x = self.x
        y = x.copy()
        for delay, g in [
            (4.1, -0.063),
            (7.75, 0.075),
            (12.5, 0.049),
            (17.9, -0.033),
            (24.1, 0.025),
            (33.2, 0.016),
        ]:
            mix(y, delay, x * g * (1.5 if world else 0.9))
        # Short diffuse tail modelled as reflection clusters, with a darker top end.
        t = timeline(96)
        ir = self.noise(t, 280, 4270) * np.exp(-t / 18.0) * smooth(t / 5)
        ir *= (0.20 if world else 0.126) / np.linalg.norm(ir)
        size = 1 << (len(y) + len(ir) - 1).bit_length()
        y += np.fft.irfft(np.fft.rfft(x, n=size) * np.fft.rfft(ir, n=size), n=size)[: len(y)]
        y = band(y, 78 if world else 126, 8600 if world else 7200, 3)
        y = np.tanh(0.72 * y / peak(y))
        t = timeline(self.duration)
        y *= fade(t, 0.45, min(19, self.duration * 0.23))
        y *= db(level - power(y))
        # Retain transient definition at lower energy. A very short broadband contact
        # can supply headroom for the source-level one-shot validation floor.
        if peak(y) < 0.316:
            p = np.argmax(np.abs(y))
            z = np.arange(len(y)) - p
            y += (
                (0.323 - peak(y)) * np.sign(y[p]) * np.exp(-0.5 * (z / 4.9) ** 2) * np.cos(0.32 * z)
            )
        if peak(y) > 0.79:
            y = 0.79 * np.tanh(y / 0.79)
            y *= min(0.795 / peak(y), db(level - power(y)))
        return y


# Timeline in ms, target energy in dB relative to a 200 ms window.
SPECS = {
    "ui_select": (86, 112, -26.8),
    "ui_confirm": (176, 222, -20.6),
    "ui_cancel": (139, 165, -23),
    "inventory_open": (227, 212, -21.7),
    "inventory_close": (184, 189, -21.9),
    "craft_success": (251, 286, -19.8),
    "craft_fail": (201, 221, -21.5),
    "multiplayer_join": (251, 262, -21.1),
    "multiplayer_leave": (251, 262, -21.4),
    "setting": (102, 114, -25.4),
    "page": (144, 152, -25.4),
    "slot": (76, 87, -27.1),
    "swap": (141, 159, -23.4),
    "pin": (143, 167, -23.3),
    "unpin": (129, 141, -24.6),
    "listen_start": (148, 148, -27.0),
    "listen_stop": (148, 148, -27.0),
    "wrist": (162, 162, -29.0),
    "half": (294, 294, -24.8),
    "quarter": (412, 412, -22.8),
}


def journal(key, v):
    a, b, level = SPECS[key]
    B = v == "B"
    s = Sound(b if B else a, v + "/" + key)
    hit, tone, grain, brush, paper, chime = s.tap, s.tone, s.grain, s.brush, s.paper, s.chime
    if key == "ui_select":
        if not B:
            # A fingertip rocks a little wooden tile on the page.
            hit(0, 735, 0.52, 4.8, "peg", 0.52)
            hit(7.4, 391, 0.92, 7, "wood", 0.39)
            tone(7.5, 237, 0.74, 10, "felt", 1.2)
            paper(1, 46, 0.19)
            grain(7, 0.41, 270, 1340, 0.19, 4.3)
            hit(21.3, 958, 0.20, 3.2, "bar", 0.39)
            grain(22, 0.12, 1750, 4800, 0.2, 1.2)
        else:
            hit(0, 395, 0.68, 8, "felt", 0.29)
            chime(2, 79, 0.72, 22, "glass", 1.1)
            tone(10, 522, 0.34, 13, "bar")
            brush(0, 24, 0.095, 900, 3900)
    elif key == "ui_confirm":
        if not B:
            hit(0, 314, 0.78, 11, "box", 0.27)
            paper(1, 70, 0.18)
            hit(35, 566, 0.71, 9, "peg", 0.34)
            chime(36, 76, 0.55, 26, "bar")
            tone(36, 330, 0.54, 26, "wood")
            hit(51, 1180, 0.21, 5, "peg")
            grain(37, 0.30, 480, 2110, 0.28, 5.6)
        else:
            hit(0, 359, 0.53, 13, "wood", 0.18)
            chime(1, 72, 0.75, 28, "tine")
            chime(53, 79, 0.94, 43, "glass")
            tone(54, 392, 0.47, 41, "bar", 2)
    elif key == "ui_cancel":
        if not B:
            paper(0, 84, 0.31, True)
            hit(1, 502, 0.63, 7, "peg", 0.16)
            hit(36, 261, 0.86, 14, "box", 0.19)
            tone(38, 173, 0.73, 20, "felt", 1.7)
        else:
            brush(0, 89, 0.18, 460, 2830, 0.3, 0.4, True)
            chime(0, 74, 0.52, 14, "bar")
            hit(34, 294, 0.77, 15, "felt", 0.21)
            chime(34.5, 67, 0.73, 24, "tine")
    elif key == "inventory_open":
        hit(1, 414, 0.42, 8, "peg", 0.29)
        if not B:
            brush(1, 146, 0.25, 132, 930, 0.47)
            paper(7, 173, 0.29)
            hit(20, 331, 0.49, 11, "wood", 0.26)
            hit(140, 305, 0.49, 11, "box", 0.19)
            hit(155, 610, 0.21, 7, "wood")
            grain(141, 0.16, 540, 2350, 2, 8)
            tone(146, 186, 0.39, 12, "box")
            paper(147, 51, 0.112)
        else:
            brush(4, 149, 0.26, 270, 1760, 0.41)
            paper(8, 95, 0.14)
            chime(13, 64, 0.57, 25, "bar")
            chime(54, 72, 0.72, 36, "glass")
            hit(74, 508, 0.28, 7, "peg")
            hit(97, 782, 0.18, 6, "wood")
    elif key == "inventory_close":
        paper(0, 99, 0.26 if not B else 0.14, True)
        brush(0, 105, 0.22, 190, 1420, 0.65, 0.4, True)
        if not B:
            hit(60, 298, 0.58, 11, "wood", 0.23)
            hit(68, 189, 1, 18, "box", 0.21)
            hit(87, 572, 0.37, 7, "peg", 0.24)
            grain(69, 0.29, 190, 760, 1, 13)
        else:
            chime(4, 72, 0.50, 19, "glass")
            chime(53, 64, 0.53, 28, "bar")
            hit(61, 216, 0.87, 19, "felt", 0.15)
            hit(75, 687, 0.33, 8, "wood", 0.24)
    elif key == "craft_success":
        # Two pieces meet on the workbench. A small bright overtone marks completion.
        hit(0, 257, 0.86, 17, "wood", 0.24)
        hit(13, 535, 0.32, 8, "peg")
        brush(9, 73, 0.155, 510, 2900)
        if not B:
            hit(67, 373, 0.86, 16, "box", 0.21)
            hit(74, 802, 0.31, 10, "peg", 0.28)
            chime(76, 76, 0.52, 36, "metal")
            chime(89, 81, 0.33, 33, "tine")
            tone(70, 220, 0.4, 24, "felt")
        else:
            chime(1, 69, 0.6, 31)
            chime(54, 76, 0.72, 32, "glass")
            hit(96, 420, 0.45, 11, "bar")
            chime(106, 84, 0.76, 52, "tine")
    elif key == "craft_fail":
        brush(2, 123, 0.14, 430, 2060, 0.5, 0.62, True)
        if not B:
            for at, f, amp in [(0, 310, 0.86), (71, 227, 1)]:
                hit(at, f, amp, 13, "box", 0.23)
                hit(at + 5, f * 1.74, amp * 0.38, 6, "peg", 0.19)
                tone(at + 1, 167, amp * 0.44, 18, "felt")
            paper(79, 61, 0.11, True)
        else:
            for at, m, g in [(0, 69, 0.72), (77, 64, 0.94)]:
                chime(at, m, g, 21, "bar")
                hit(at + 1, note(m - 12), g, 15, "felt", 0.22)
    elif key.startswith("multiplayer_"):
        join = key.endswith("join")
        for idx, m in enumerate([67, 76] if join else [76, 67]):
            at = idx * 91
            hit(at, note(m - 7), 0.4, 10, "wood", 0.17)
            chime(
                at + 1,
                m + (5 if B else 0),
                0.91 if join or not idx else 0.71,
                45 if B else 31,
                "glass" if B else "bar",
                2.7,
            )
            if B:
                chime(at + 3, m + 5 - 12, 0.33, 31, "tine")
            else:
                tone(at + 3, note(m - 12), 0.37, 24, "box", 1.65)
    elif key == "setting":
        hit(0, 412, 0.62, 7, "peg", 0.27)
        hit(24, 735, 0.83, 8, "peg", 0.22)
        if not B:
            tone(24, 336, 0.85, 13, "wood")
            brush(3, 28, 0.19, 640, 2960)
        else:
            chime(23, 76, 0.86, 17, "glass", 0.9)
    elif key == "page":
        paper(0, 119, 0.31)
        tone(5, 257, 0.33, 10, "wood")
        if B:
            chime(42, 74, 0.25, 19, "bar")
        else:
            hit(88, 394, 0.35, 6, "wood", 0.26)
    elif key == "slot":
        hit(0, 517, 0.86, 7, "peg", 0.23)
        tone(3, 312, 0.83, 8, "box")
        if B:
            chime(2, 76, 0.86, 14, "tine", 0.88)
        else:
            grain(4, 0.23, 1000, 3560, 0.65, 3.7)
            hit(13, 713, 0.28, 5, "wood")
    elif key == "swap":
        brush(0, 72, 0.21, 415, 2600, 0.41)
        hit(1, 532, 0.84, 8, "wood")
        hit(43, 284, 0.94, 12, "box", 0.23)
        hit(54, 395, 0.52, 7, "peg")
        if B:
            chime(47, 69, 0.66, 19, "glass")
        else:
            paper(32, 68, 0.13)
    elif key in ("listen_start", "listen_stop"):
        # A rising or falling fourth. Keep the onset brief and stop clear of speech.
        for at, pitch in zip((0, 48), (72, 77) if key == "listen_start" else (77, 72)):
            chime(at, pitch, 0.68, 17, "tine")
            hit(at, 584, 0.34, 6, "peg", 0.13)
    elif key == "wrist":
        # A small paper fan settling onto a wooden cuff.
        paper(0, 71, 0.22)
        hit(26, 517, 0.68, 8, "peg", 0.19)
        tone(37, 774, 0.35, 14, "felt")
    elif key == "half":
        hit(0, 413, 0.7, 16, "wood", 0.15)
        chime(20, 69, 0.55, 44, "tine")
    elif key == "quarter":
        # A lower pair, distinct from both a selection and the damage sound.
        for at, pitch in ((0, 67), (124, 62)):
            hit(at, 280, 0.78, 21, "wood", 0.2)
            chime(at + 12, pitch, 0.65, 41, "tine")
    elif key == "pin":
        paper(0, 62, 0.18)
        hit(2, 912, 0.42, 6, "peg")
        hit(20, 315, 1, 14, "wood", 0.27)
        tone(22, 1327, 0.37, 18, "metal")
        if B:
            chime(25, 81, 0.61, 26, "glass")
        else:
            hit(31, 721, 0.38, 8, "peg", 0.16)
    elif key == "unpin":
        hit(0, 634, 0.57, 7, "peg", 0.24)
        paper(0, 88, 0.24, True)
        tone(4, 1214, 0.22, 14, "metal")
        if B:
            chime(30, 74, 0.55, 18, "tine")
        else:
            hit(40, 420, 0.51, 9, "wood", 0.19)
    else:
        raise KeyError(key)
    return s.render(level)


WORLD = {
    "pickup_item": (163, -23.8),
    "tool_wrong": (179, -22.8),
    "container_open": (354, -20.1),
    "container_close": (257, -20.3),
    "tool_hit_soft": (144, -24.1),
    "block_break_soil": (302, -20.3),
    "block_place_soil": (176, -21.1),
    "tool_hit_stone": (168, -23.2),
    "block_break_stone": (354, -19.4),
    "block_place_stone": (217, -20.0),
    "block_break_wood": (329, -20.1),
    "block_place_wood": (200, -20.8),
}


def action(key, take=0):
    ms, energy = WORLD[key]
    s = Sound(ms, "world/" + key + "/" + str(take))
    hit, tone, grain, brush, chime, scatter = s.tap, s.tone, s.grain, s.brush, s.chime, s.flecks
    u = s.r.uniform
    scale = [1.0, 1.086, 0.946][take]

    def thud(at, f, g, d):
        grain(at, g * 0.67, 112, 455, 0.9, d * 0.54)
        tone(at + 0.8, f, g, d, "felt", 1.15, 0.21)
        tone(at + 2, f * 0.78, g * 0.64, d * 1.17, "box", 1.9, 0.16)

    def shards(at, d, count, g):
        for _ in range(count):
            p = u(0.03, 1.0) ** 1.55
            t = at + p * d
            f = u(360, 1580)
            size = g * (1.15 - 0.8 * p) * u(0.22, 0.85)
            hit(t, f, size, u(3.5, 10), "rock", 0.58)
            grain(t, size * 0.86, f * 0.65, f * 2.68, 0.26, 3.5)
            if p > 0.29:
                hit(t + u(11, 24), f * 1.1, 0.38 * size, 4.1, "rock", 0.41)

    if key == "pickup_item":
        brush(0, 82, 0.19, 560, 2200, 0.51)
        hit(1, 444, 0.57, 8, "peg", 0.23)
        hit(25, 669, 0.55, 8, "wood", 0.26)
        chime(26, 81, 0.38, 23, "bar")
        grain(33, 0.08, 500, 2110, 1.6, 7.8)
    elif key == "tool_wrong":
        hit(0, 387, 0.66, 11, "rock", 0.35)
        grain(0, 0.33, 640, 2040, 0.33, 8.2)
        brush(4, 95, 0.18, 780, 2750, 0.18, 0.73, True)
        hit(39, 213, 0.85, 15, "box", 0.15)
        scatter(37, 63, 0.14, 640, 2560, 2.6, 11)
        tone(4, 1290, 0.23, 15, "metal")
    elif key == "container_open":
        hit(0, 338, 0.7, 11, "wood", 0.35)
        hit(11, 689, 0.43, 9, "peg")
        tone(12, 1260, 0.19, 13, "metal")
        brush(16, 240, 0.22, 245, 1690, 0.46, 0.59)
        brush(38, 172, 0.096, 690, 2680, 0.36)
        for i in range(19):
            t = 18 + i * 6.4 + i * i * 0.243
            tone(t, 292 + i * 8 + u(-8, 5), 0.125 + np.sin(i / 19 * np.pi) * 0.13, 6.2, "box", 0.38)
            grain(t, 0.093, 240, 840, 0.45, 3)
        hit(222, 183, 0.82, 19, "box", 0.21)
        hit(234, 345, 0.28, 11, "wood")
        thud(222, 144, 0.58, 25)
        scatter(226, 69, 0.075, 580, 2510, 3, 7)
    elif key == "container_close":
        brush(0, 132, 0.24, 174, 1500, 0.61, 0.66, True)
        for i in range(10):
            tone(6 + i * 10.1 - i * i * 0.28, 404 - i * 13 + u(-10, 6), 0.19, 4.5, "wood")
        hit(94, 184, 1, 22, "box", 0.36)
        hit(102, 305, 0.49, 16, "wood")
        thud(95, 129, 1, 26)
        hit(130, 521, 0.46, 12, "peg")
        tone(134, 1250, 0.21, 17, "metal")
    elif key == "tool_hit_soft":
        thud(2, 192 * scale, 0.88, 16)
        grain(0, 0.38, 245, 1820, 0.33, 6.9)
        brush(3, 106, 0.25, 340, 2400, 0.16, 0.76)
        scatter(2, 71, 0.22, 324, 3570, 2.8, 24)
    elif key == "block_break_soil":
        thud(0, 156, 1, 32)
        grain(0.27, 0.38, 385, 1530, 0.25, 13.3)
        brush(0, 199, 0.32, 230, 1290, 0.21, 0.9)
        brush(27, 190, 0.13, 870, 4500, 0.39, 0.83)
        scatter(4, 205, 0.41, 225, 1510, 5.4, 59)
        scatter(14, 249, 0.19, 1350, 5250, 2.25, 74)
        for t in (87, 108, 138, 202):
            thud(t, u(152, 263), u(0.16, 0.38), u(8, 17))
    elif key == "block_place_soil":
        thud(1, 137, 1.24, 24)
        grain(1, 0.49, 250, 1500, 0.52, 9.8)
        scatter(0, 93, 0.29, 380, 2300, 3, 25)
        scatter(13, 115, 0.135, 1700, 4700, 2.3, 26)
        brush(6, 112, 0.19, 250, 1620, 0.2, 0.83)
    elif key == "tool_hit_stone":
        hit(0, 404 * scale, 0.79, 12, "rock", 0.46)
        tone(1, 1423 * scale, 0.32, 24, "metal")
        grain(0.35, 0.52, 1140, 4370, 0.21, 4.8)
        thud(1, 231 * scale, 0.62, 14)
        shards(11, 89, 6, 0.17)
        scatter(5, 72, 0.17, 880, 4190, 2.6, 12)
    elif key == "block_break_stone":
        thud(0.6, 131, 1.05, 32)
        hit(0, 253, 0.86, 18, "rock", 0.61)
        grain(1, 0.59, 225, 2020, 0.2, 14)
        hit(22, 374, 0.63, 15, "rock", 0.45)
        hit(33, 153, 0.75, 19, "rock", 0.36)
        brush(13, 186, 0.23, 320, 3130, 0.24, 0.74)
        scatter(18, 210, 0.21, 530, 4610, 3.1, 32)
        shards(28, 260, 23, 0.54)
        for t in [62, 106, 184]:
            thud(t, u(172, 264), u(0.34, 0.59), u(12, 20))
    elif key == "block_place_stone":
        hit(0, 265, 0.84, 13, "rock", 0.44)
        thud(1, 137, 1.26, 27)
        hit(8, 184, 0.67, 16, "rock", 0.19)
        grain(4, 0.57, 410, 1890, 0.35, 9.5)
        brush(10, 88, 0.23, 590, 2270, 0.26, 0.8)
        shards(23, 103, 8, 0.22)
    elif key == "block_break_wood":
        hit(0, 214, 0.91, 16, "wood", 0.26)
        thud(2, 156, 0.77, 24)
        brush(0, 109, 0.18, 760, 2810, 0.41, 0.79)
        for t, a in [
            (3, 0.96),
            (23, 0.53),
            (33, 0.67),
            (49, 1.08),
            (64, 0.51),
            (83, 0.48),
            (135, 0.34),
            (190, 0.17),
            (239, 0.12),
        ]:
            hit(t, u(231, 574), a, 9.1, "peg", 0.46)
            grain(t, 0.57 * a, 840, 5660, 0.17, 3.7)
            grain(t + 0.8, 0.46 * a, 234, 1110, 0.36, 7.8)
            scatter(t, 19, a * 0.32, 1270, 6500, 1.3, 7)
        scatter(49, 202, 0.16, 310, 2040, 3.4, 23)
        hit(129, 161, 0.6, 16, "box", 0.21)
    elif key == "block_place_wood":
        grain(0.23, 0.52, 370, 1680, 0.42, 7.6)
        hit(0, 245, 0.88, 13, "wood", 0.41)
        hit(9, 348, 0.55, 10, "peg", 0.29)
        thud(4, 154, 0.97, 24)
        hit(38, 435, 0.29, 9, "wood")
        scatter(1, 91, 0.12, 430, 3100, 2.4, 19)
    else:
        raise KeyError(key)
    return s.render(energy, world=True)
