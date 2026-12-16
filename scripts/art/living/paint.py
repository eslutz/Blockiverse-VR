"""UV paintings. All strokes are authored here against the control cages, in local UV space."""

from math import pi

import numpy as np
from PIL import Image, ImageDraw
from studio import OUT, bell, fade, mix, rgb


class Palette:
    def __init__(self, name, size, rects, draw):
        self.name = name
        self.size = size
        self.bounds = rects
        self.pad = 6
        self.image = Image.new("RGB", (size, size), "#744432") if draw else None
        self.rng = np.random.default_rng(36885)
        if draw:
            self.put("plain", lambda u, v: rgb("ffffff"))

    def put(self, key, fn, lines=None):
        if self.image is None:
            return
        x, y, w, h = self.bounds[key]
        d = self.pad
        w -= 2 * d
        h -= 2 * d
        u, v = np.meshgrid(
            np.linspace(0, 1, w, dtype="f"), np.linspace(1, 0, h, dtype="f")
        )
        pixels = np.broadcast_to(fn(u, v), (h, w, 3))
        art = Image.fromarray(np.rint(np.clip(pixels, 0, 1) * 255).astype("u1"))
        if lines:
            lines(Brush(art), self.rng)
        edge = np.pad(np.asarray(art), ((d, d), (d, d), (0, 0)), mode="edge")
        self.image.paste(Image.fromarray(edge), (x, y))

    def save(self, output=OUT):
        output.mkdir(parents=True, exist_ok=True)
        self.image.save(output / (self.name + ".png"), compress_level=5)


class Brush:
    def __init__(self, canvas):
        self.pen = ImageDraw.Draw(canvas, "RGBA")
        self.w, self.h = canvas.size

    def pts(self, points):
        return [
            (round(x * (self.w - 1)), round((1 - y) * (self.h - 1))) for x, y in points
        ]

    def line(self, points, color, width):
        self.pen.line(
            self.pts(points),
            fill="#" + color,
            width=max(1, round(width)),
            joint="curve",
        )

    def fill(self, points, color):
        self.pen.polygon(self.pts(points), fill="#" + color)

    def dot(self, x, y, r, color):
        i, j = self.pts([(x, y)])[0]
        self.pen.ellipse((i - r, j - r, i + r, j + r), fill="#" + color)

    def leaf(self, x, y, dx, dy, w, base="dd912c", light="ffe182"):
        n = np.hypot(dx * self.w, dy * self.h)
        nx, ny = -dy * self.h / n * w / self.w, dx * self.w / n * w / self.h
        outline = [
            (x + dx * t + nx * k, y + dy * t + ny * k)
            for t, k in [
                (0, 0),
                (0.17, 0.61),
                (0.4, 1),
                (0.67, 0.76),
                (1, 0),
                (0.49, -0.95),
                (0.22, -0.79),
            ]
        ]
        self.fill(outline, "562a19b8")
        self.fill([(a, b + 0.0015) for a, b in outline], base)
        self.fill([(x, y)] + outline[1:5] + [(x + dx * 0.6, y + dy * 0.5)], light)
        self.line([(x, y), (x + dx * 0.73, y + dy * 0.71)], "bb681ea0", 0.8)

    def fern(self, x, y, dx, dy, pairs, w):
        def stem(t):
            return x + dx * (0.5 * t + 0.5 * t * t), y + dy * t

        pts = [stem(i / 10) for i in range(11)]
        self.line(pts, "4e300f", w * 0.92)
        self.line(pts, "ffd67b", w * 0.52)
        for j in range(pairs):
            for s in (-1, 1):
                t = 0.12 + 0.65 * (j + (s + 1) * 0.14) / pairs
                a, b = stem(t)
                length = 0.16 + 0.07 * np.sin(t * pi)
                self.leaf(
                    a,
                    b,
                    dx * length * 0.8 + s * dy * self.h / self.w * 0.15,
                    dy * length - s * dx * self.w / self.h * 0.08,
                    w * (1 - 0.35 * t),
                )
        self.leaf(*stem(0.83), dx * 0.22, dy * 0.22, w * 0.76)

    def trim(self, y, dy, count):
        for lo, hi, c in [
            (0, 1, "62331f"),
            (0.05, 0.95, "ac5921"),
            (0.1, 0.9, "ffca5a"),
            (0.17, 0.83, "532d16"),
            (0.23, 0.77, "174844"),
        ]:
            self.fill(
                [
                    (0, y + dy * lo),
                    (1, y + dy * lo),
                    (1, y + dy * hi),
                    (0, y + dy * hi),
                ],
                c,
            )
        for k in range(count):
            a = k / count
            b = (k + 1) / count
            m = (a + b) * 0.5
            self.fill(
                [(a, y + 0.21 * dy), (m, y + 0.79 * dy), (b, y + 0.21 * dy)], "b5451d"
            )
            self.line(
                [(a, y + 0.2 * dy), (m, y + 0.8 * dy), (b, y + 0.2 * dy)],
                "ffbd49",
                max(2, dy * self.h * 0.088),
            )
            self.dot(m, y + 0.4 * dy, max(1, dy * self.h * 0.039), "ffe699")
            self.dot(a, y + 0.59 * dy, max(1, dy * self.h * 0.04), "ffdf6e")
            for j in range(4):
                for row in (0.08, 0.93):
                    self.dot(a + (j + 0.5) / count / 4, y + row * dy, 1, "ffe599")

    def braid(self, x, dx, count):
        for lo, hi, c in [
            (0, 1, "38281a"),
            (0.05, 0.95, "bb621c"),
            (0.1, 0.9, "ffd25e"),
            (0.17, 0.83, "643114"),
            (0.23, 0.77, "1d6658"),
        ]:
            self.fill(
                [
                    (x + dx * lo, 0),
                    (x + dx * lo, 1),
                    (x + dx * hi, 1),
                    (x + dx * hi, 0),
                ],
                c,
            )
        for k in range(count):
            a, b = k / count, (k + 1) / count
            m = (a + b) * 0.5
            self.fill(
                [(x + 0.2 * dx, a), (x + 0.8 * dx, m), (x + 0.2 * dx, b)], "b84615"
            )
            self.line(
                [(x + 0.21 * dx, a), (x + 0.79 * dx, m), (x + 0.21 * dx, b)],
                "ffb334",
                max(2, dx * self.w * 0.092),
            )
            self.dot(x + 0.43 * dx, m, max(1, dx * self.w * 0.04), "ffe880")
            self.dot(x + 0.61 * dx, a, max(1, dx * self.w * 0.04), "ffdf6e")


def mul(color, s):
    return rgb(color) * np.asarray(s)[..., None]


def lay(c, tint, strength):
    return mix(c, rgb(tint), np.clip(strength, 0, 1)[..., None])


def grain(u, v, seed=0):
    return np.random.default_rng(seed).normal(0, 1, u.shape).astype("f")


def mottling(u, v, scale=1):
    a, b = u * scale, v * scale
    return (
        0.39 * np.cos(36 * a + 26 * b + np.cos(56 * b))
        + 0.28 * np.sin(24 * a - 37 * b)
        + 0.21 * np.sin(67 * a + 98 * b + np.sin(182 * a))
        + 0.13 * np.cos(188 * a - 149 * b)
    )


def linen(u, v, base, fold=0):
    a = v * 690 + np.sin(u * 32) + mottling(u, v, 1)
    b = u * 908 + np.sin(v * 10) + mottling(u, v, 2)
    warp = (
        np.sin(a) * np.sin(b) * 0.045
        + 0.026 * np.cos(a * 0.42)
        + 0.023 * np.sin(b * 0.63)
    )
    f = u * 62.83 + np.sin(u * 25 + v * 4) * 0.73 + np.cos(21 * u - 5 * v) * 0.8
    pleat = (
        0.85 + 0.14 * np.cos(f) - 0.055 * np.sin(2 * f - 0.5) + 0.06 * np.cos(f * 2.24)
    )
    return mul(
        base,
        (1 + warp + 0.052 * grain(u, v) + 0.052 * mottling(u, v)) * mix(1, pleat, fold),
    )


def leather(u, v):
    raw = 0.91 + 0.05 * mottling(u, v) + 0.06 * mottling(u, v, 6) + 0.052 * grain(u, v)
    worn = (np.abs(v - 0.5) * 2) ** 4
    return lay(mul("b56032", raw), "f5ad62", worn * 0.39)


def fibres(u, v, fur=False):
    # Highlights follow the changing flow of each UV island.
    x = u + 0.008 * np.sin(6 * pi * u + 5 * v) + 0.009 * np.sin(26 * u - 12 * v)
    flow = 0.045 * np.cos(x * 2 * pi * 22) + 0.045 * np.sin(
        x * 2 * pi * 36 + np.cos(v * 7)
    )
    lines = 0.082 * np.sin(x * 2 * pi * 57 + np.cos(v * 6)) + 0.04 * np.sin(
        x * 2 * pi * 105 + v * 3
    )
    sweep = bell(v, 0.33 + 0.12 * np.cos(2 * pi * u), 0.08) + 0.7 * bell(
        v, 0.72 - 0.06 * np.sin(4 * pi * u), 0.08
    )
    shine = 0.14 * sweep + 0.047 * np.cos(x * 2 * pi * 10 + v * 4)
    f = 0.78 + flow + lines + shine + 0.02 * grain(u, v)
    if fur:
        f = (
            0.92
            + 0.05 * mottling(u, v)
            + 0.5 * lines
            + 0.25 * flow
            + 0.021 * grain(u, v)
        )
    return mul("fff8eb", f)


def eye(u, v, mode="clara"):
    x, y = (u - 0.5) * 2, (v - 0.5) * 2
    a = np.arctan2(y, x)
    r = np.hypot(x, y)
    veins = (
        np.sin(69 * a + 4 * np.sin(r * 8 + 9 * a))
        + 0.65 * np.cos(114 * a - r * 9)
        + 0.48 * np.sin(43 * a + r * 11)
    )
    if mode == "veilpaw":
        c = lay(mul("ffc254", 1.02 + 0.08 * veins), "fffac4", bell(r, 0.46, 0.24))
        c = lay(c, "ff650e", fade(r, 0.45, 1) * 0.93)
        pupil = np.hypot(x * 6, y * 1.14)
    else:
        center = "e4ac4b" if mode == "clara" else "ffb76d"
        ring = "68804b" if mode == "clara" else "a8632b"
        c = lay(mul(ring, 1.06 + 0.095 * veins), center, bell(r, 0.56, 0.16) * 0.72)
        c = lay(c, "172027", fade(r, 0.79, 0.97))
        c = lay(c, "221525", fade(y, -0.24, 0.81) * 0.86)
        c = lay(c, "ffe39c", bell(y, -0.5, 0.22) * bell(r, 0.72, 0.14) * 0.29)
        pupil = r * (1.77 if mode == "clara" else 1.44)
    c = lay(c, "120e20", fade(pupil, 1.03, 0.92))
    c = lay(c, "8bb6c5", bell(x, 0.1, 0.67) * bell(y, 0.47, 0.31) * 0.16)
    for xx, yy, s in [(-0.29, 0.35, 0.161), (0.32, -0.41, 0.06), (-0.064, 0.53, 0.048)]:
        c = lay(c, "fffff5", fade(np.hypot(x - xx, y - yy), s, s * 0.86))
    return c
