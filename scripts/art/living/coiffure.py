"""Flowing locks, woven braids and tied styles for the settlement cast."""

import numpy as np
from anatomy import pebble
from studio import HAIR, METAL, angles, bell, curve, fade, mix, pi, rgb, vec
from wardrobe import BRAM, DELLA, DYES, GARDEN, IRI, KATE, NELL, dyes

STYLES = {
    DELLA: ("braid", "pony", "chignon", "crown"),
    KATE: ("pony", "crown", "braid", "chignon"),
}


def cap(m, color, close):
    u, v = angles(
        m.select(30, 20, 13) if not close else m.select(18, 12, 8), m.select(12, 8, 5)
    )
    a = 2 * pi * (u - 0.5)
    edge = (
        0.998
        + 0.082 * np.cos(a * 6) * bell(a, 0, 0.68)
        + 0.69 * fade(abs(a), 0.31, 1.24)
        + 0.901 * fade(abs(a), 1.55, 2.72)
        + 0.253 * bell(abs(a), 1.239, 0.169)
    )
    if m.name == BRAM:
        edge -= 0.46 * bell(abs(a), 1.23, 0.45)
    if m.name == KATE:
        edge -= 0.083 * bell(a, 0, 0.73)
    b = 0.018 + v * edge
    k = 1 + 0.022 * np.sin(14 * a + 3 * v) + 0.026 * np.cos(11 * a - 2 * v)
    if m.name == KATE:
        k = 1 + (k - 1) * 0.28
    p = vec(
        10.41 * np.sin(a) * np.sin(b) * k,
        156.18 + 12.31 * np.cos(b),
        -0.88 + 11.99 * np.cos(a) * np.sin(b) * k,
    )
    p[..., ::2] *= (1 - 0.165 * fade(v, 0.876, 1))[..., None]
    z = mix(0.97, 0.81, fade(v, 0.72, 1))
    m.surface(
        p,
        swatch="hair",
        color=rgb(color) * z[..., None],
        closed=True,
        flip=True,
        mat=HAIR,
    )


def lock(m, points, color, *, axis=(0, 0, 1), drape=False, fine=False, twist=0.56):
    if fine and not m.detail:
        return
    k = m.select(8, 6, 4) if not fine else m.select(5, 4, 3)
    steps = max(4, int((len(points) - 1) * m.select(2.5, 1.4, 0.92)))

    def tint(p, u, v):
        light = (
            0.95
            + 0.096 * np.cos(2 * pi * (u - 0.5))
            + 0.153 * np.sin(v * pi)
            - 0.084 * np.cos(8 * pi * u + v)
        )
        return rgb(color) * light[..., None]

    def weights(p, u, v):
        return ("Head", "Back", fade(p[..., 1], 153, 133) * 0.96)

    m.sweep(
        points,
        k,
        steps,
        axis=axis,
        swatch="hair",
        mat=HAIR,
        grooves=0.026,
        tint=tint,
        roll=lambda t: twist * np.sin(t * 5.7),
        weights=weights if drape else None,
    )


def puff(m, color):
    # Natural coils at the crown and behind the band. Stagger both phase
    # and thickness so they gather into one loosely tied volume.
    gold = "e3932d"
    m.oval(
        (-0.94, 167.3, -6.43),
        (9.81, 8.3, 9.84),
        m.select(16, 11, 7),
        m.select(10, 7, 5),
        swatch="hair",
        mat=HAIR,
        color=color,
    )
    m.strand(
        [
            (6, 155, -6),
            (10.3, 161, -3),
            (7.11, 166.86, -1),
            (0, 168.31, -0.3),
            (-7.14, 166.24, -1),
            (-10.3, 160, -4),
            (-6, 155, -6),
        ],
        1.08,
        gold,
        m.select(9, 6, 4),
        m.select(22, 13, 9),
        swatch="cloth",
    )
    rng = np.random.default_rng(501)
    for i in range(25):
        ring = i // 12
        if not m.detail and i % 3 == 1:
            continue
        theta = i * 2 * pi / (10 if ring else 12) + 0.59 * ring
        r = 8.71 if not ring else 5.74
        x = -1.04 + np.sin(theta) * r
        z = -7.48 + np.cos(theta) * r
        y = (168.2 if not ring else 172.7) + rng.uniform(-1.46, 1.43)
        t = np.linspace(0, 1, 9)
        a = t * 8.75 + i
        p = vec(x + 1.48 * np.sin(a), y - 3.8 + 7.08 * t, z + 1.71 * np.cos(a))
        w = 2.54 * np.sin(pi * t) ** 0.51 + 0.14
        m.sweep(
            [(*pt, r, r * 0.96) for pt, r in zip(p, w)],
            m.select(7, 5, 4),
            m.select(15, 9, 6),
            grooves=0.043,
            swatch="hair",
            mat=HAIR,
            color=rgb(color) * rng.uniform(0.96, 1.57),
        )
    for i in range(7):
        a = (i - 3) * 0.448
        t = np.linspace(0.01, 0.99, 10)
        p = vec(
            np.sin(a) * (7.0 + 3.24 * t) + 1.68 * np.sin(t * pi * 2 + i),
            168.73 - 8.68 * t + 1.71 * np.sin(pi * 2 * t) - 1.58 * abs(a),
            np.cos(a) * (3.95 + 6.3 * t) + 1.41 * np.sin(3 * pi * t + 0.79),
        )
        w = 2.63 * np.sin(pi * t) ** 0.58 + 0.08
        m.sweep(
            [(*pt, r, r * 0.83) for pt, r in zip(p, w)],
            m.select(7, 5, 4),
            m.select(14, 9, 6),
            grooves=0.043,
            swatch="hair",
            mat=HAIR,
            color=rgb(color) * (1.06 + 0.25 * np.cos(i * 2.11)),
        )
    if m.detail:
        for i in [-2, -1, 0, 1, 2]:
            t = np.linspace(0, 1, 17)
            a = 12.4 * t + i * 2.3
            s = np.sign(i)
            p = vec(
                s * (7.95 + 1.28 * (abs(i) - 1) + 3.23 * t) + 1.26 * np.sin(a)
                if i
                else -4.17 + 1.61 * np.sin(a),
                164 - (6.82 if not i else 13.41 + 1.78 * abs(i)) * t + 0.56 * np.sin(a),
                (6.07 - 2.33 * abs(i) if i else 8.52) + np.cos(a) * 1.35,
            )
            m.strand(
                p,
                0.72,
                rgb(color) * 1.4,
                m.select(6, 4, 3),
                m.select(24, 14, 8),
                profile=1 - t**1.62,
                mat=HAIR,
                swatch="hair",
            )


def brushed(m, color, smith=False):
    # Short swept sides under the goggle belt, or longer windswept layers
    # that frame the cartographer's spectacles.
    for s in [-1, 1]:
        grey = "b2a89e" if smith else color
        for i in range(3):
            lock(
                m,
                [
                    (s * 6.46, 160 + i * 0.34, 4.16 - 2 * i, 0.68, 0.83),
                    (s * 9.02, 159.3 + 0.31 * i, 3.06 - 2 * i, 1.91, 1.52),
                    (
                        s * (10.01 - 0.17 * i),
                        156.83 + 0.41 * i,
                        0.43 - 2.4 * i,
                        1.71,
                        1.05,
                    ),
                    (
                        s * (8.91 - 0.46 * i if smith else 11.21 - 0.71 * i),
                        154.93 + i,
                        -3.55 - 2.31 * i,
                        0.17,
                        0.08,
                    ),
                ],
                rgb(grey) * (1.16 - 0.1 * i),
                axis=(s, 0, 0),
            )
        lock(
            m,
            [
                (s * 8.4, 159.4, 4.0, 1.53, 1.12),
                (s * 9.31, 156.93, 2.3, 1.71, 0.93),
                (s * 8.34, 152.3, 2.81, 0.22, 0.31),
            ],
            grey,
            axis=(s, 0, 0),
        )
    for i in range(-3, 4):
        x = i * 2.74
        lock(
            m,
            [
                (x, 160.24, -6.7 + abs(i), 0.27, 0.21),
                (x - 0.91, 156.2, -11.83 + 0.71 * abs(i) ** 1.69, 2.41, 1.56),
                (x + 0.32, 152.71, -11.47 + 0.51 * abs(i) ** 1.77, 2.29, 1.05),
                (
                    x + 1,
                    148.04 + 0.41 * abs(i),
                    -9.62 + 0.46 * abs(i) ** 1.62,
                    0.1,
                    0.09,
                ),
            ],
            rgb(color) * (1.23 + 0.15 * np.cos(i * 2.8)),
        )
    for i in range(-2, 3):
        x = 3.31 * i
        lock(
            m,
            [
                (x - 2.87, 163.94, 2.37, 2.16, 2.22),
                (x - 2.82, 167.86 - 0.55 * abs(x), 4.79, 2.77, 2.2),
                (x - 0.43, 169.68 - 0.46 * abs(x), 2.7, 2.66, 2.26),
                (x + 0.91, 169 - 0.26 * abs(x), -3.2, 2.77, 1.91),
                (x + 2.1, 163.87, -9.21, 2.62, 1.68),
                (x + 1.1, 154.43, -11.41 + 0.53 * abs(x), 1.62, 1.24),
                (x * 0.76, 149, -8.54, 0.14, 0.21),
            ],
            rgb(color) * (1.23 + 0.22 * np.sin(i * 2)),
            axis=(0, 1, 0),
        )
    if smith:
        return
    # Loose sweep with a tall, off-centre cowlick.
    for i in range(4):
        lock(
            m,
            [
                (5.6 - i, 162 + i * 0.67, 3.4 - i, 2.46, 1.83),
                (3.2, 165.31 + i * 0.99, 7.23 - i, 2.64, 2.03),
                (-0.5, 163.33 + i * 1.38, 9.63 - 0.95 * i, 2.14, 1.92),
                (-6.93, 159.5 + i * 1.31, 7.36 - 0.77 * i, 1.73, 1.38),
                (-10.04 - 0.57 * i, 159.6 + i, 3.89 - 0.43 * i, 0.96, 0.94),
                (-11.24 - 0.47 * i, 161.4 + i, 3.42 - i, 0.058, 0.026),
            ],
            rgb(color) * (1.03 + 0.13 * i),
        )
    for i in range(2):
        lock(
            m,
            [
                (3.27, 164.8, 6.8 - i, 1.76, 1.12),
                (7.14, 164.74 + i, 6.4 - i, 2.4, 1.68),
                (9.68, 160.23 + i, 4.64, 1.49, 1.25),
                (10.24 + 1.31 * i, 157.96, 4.51 - i, 0.65, 0.67),
                (9.46 + 1.86 * i, 156.7, 4.13 - i, 0.07, 0.04),
            ],
            rgb(color) * (1.22 + 0.23 * i),
        )
    lock(
        m,
        [
            (1, 162.3, 9.2, 0.89, 0.65),
            (-0.82, 161, 10.22, 0.99, 0.73),
            (0.05, 158.27, 10.37, 0.57, 0.4),
            (0.48, 156.61, 10.01, 0.06, 0.04),
        ],
        color,
    )
    lock(
        m,
        [
            (1.7, 167.14, 4.23, 1.22, 1.05),
            (3.06, 170.88, 3.68, 1.36, 0.89),
            (1.26, 173.12, 2.04, 0.8, 0.63),
            (-1.67, 172, 1.2, 0.02, 0.05),
        ],
        rgb(color) * 1.23,
    )


def build(m, style):
    m.bone = "Head"
    m.group("hair")
    color = dyes(m.name, style)[1]
    cap(m, rgb(color) * 0.83, m.name not in DYES)
    if m.name == NELL:
        puff(m, color)
    elif m.name in (IRI, BRAM):
        brushed(m, color, m.name == BRAM)
    elif m.name in STYLES:
        tied(m, color, STYLES[m.name][style])
    else:
        work_hair(m, color, style)


def plait(m, path, color, turns, normal=(0, 0, 1), drape=False):
    # Three independently wound locks weave across the braid, changing
    # depth twice per crossing. Carry the frame around the shoulder.
    t = np.linspace(0, 1, int(turns * m.select(14, 9, 6)) + 1)
    track = curve(path, t)
    from studio import unit

    tangent = unit(np.gradient(track[:, :3], axis=0))
    right = unit(np.cross(tangent, normal))
    up = unit(np.cross(right, tangent))
    for i in range(3):
        a = 2 * pi * (t * turns + i / 3)
        r = track[:, 3]
        p = (
            track[:, :3]
            + right * (0.61 * r * np.cos(a))[:, None]
            + up * (0.38 * r * np.sin(2 * a))[:, None]
        )
        m.sweep(
            [(*pos, w * 0.55, w * 0.51) for pos, w in zip(p, r)],
            m.select(7, 5, 4),
            len(t) - 1,
            color=rgb(color) * (1.13 - i * 0.09),
            mat=HAIR,
            swatch="hair",
            weights=(lambda p, u, v: ("Head", "Back", fade(p[..., 1], 153, 134)))
            if drape
            else None,
        )


def fringe(m, color):
    """A wide copper wave from Della’s side part."""
    for s in [-1, 1]:
        for i in range(3):
            x = 0.9 + s * (0.06 + i * 0.77)
            p = [
                (x, 160 + i * 1.5, 8.55 - i * 0.95, 0.35, 0.4),
                (x + s * 0.94, 162.81 + i * 1.92, 10.28 - i * 1.24, 2.01, 1.58),
                (x + s * 3.52, 163.51 + i * 1.76, 9.53 - i * 1.32, 2.21, 2.13),
                (s * 8.3, 160.8 + i * 1.6, 6.84 - i * 1.09, 2.24, 1.66),
                (s * (10.02 - 0.44 * i), 158.44 + i * 1.86, 1.37 - i, 2.14, 1.58),
                (s * 9.34, 157.88 + i * 1.97, -5.58, 0.96, 1.62),
                (s * 4.54, 159.79 + i * 1.52, -10.23, 0.29, 0.18),
            ]
            lock(
                m,
                p,
                rgb(color) * (1.12 + 0.12 * np.sin((s * 3 + i) * 2.32)),
                axis=(0, 0, 1),
            )
        lock(
            m,
            [
                (s * 5.19, 162.51, 7.43, 1.78, 1.48),
                (s * 8.36, 159.94, 6.26, 2.18, 1.42),
                (s * 9.82, 157.24, 4.03, 1.39, 1.35),
                (s * 8.68, 153.11, 3.94, 1.14, 0.99),
                (s * 9.62, 149.54, 3.48, 0.81, 0.52),
                (s * 10.34, 147.76, 2.94, 0.45, 0.3),
                (s * 9.69, 145.71, 2.08, 0.05, 0.04),
            ],
            rgb(color) * 1.09,
        )

    lock(
        m,
        [
            (1.8, 162.4, 7.73, 1.61, 1.29),
            (-1.44, 164.4, 10.17, 2.62, 2.48),
            (-5.11, 160.54, 9.24, 1.81, 1.57),
            (-9.72, 157.58, 6.26, 1.74, 1.34),
            (-11, 158.01, 3.64, 1.18, 0.85),
            (-10.17, 159.41, 2.43, 0.06, 0.04),
        ],
        color,
    )
    for i in range(-2, 3):
        x = i * 3.61
        lock(
            m,
            [
                (x * 0.47, 165.18 - 0.34 * abs(x), 2.64, 1.72, 1.95),
                (x * 0.87, 168.12 - 0.31 * abs(x), -0.92, 2.88, 2.11),
                (x, 165.71 - 0.32 * abs(x), -7.1, 2.51, 1.76),
                (x * 0.83, 159.9, -11.86 + 0.36 * abs(x), 2.59, 1.86),
                (x * 0.88, 153.19, -11.84 + 0.27 * abs(x), 2.61, 1.75),
                (x * 0.62, 149.29, -9.56, 0.82, 0.89),
            ],
            rgb(color) * (0.86 + 0.12 * np.cos(i)),
            axis=(0, 1, 0),
        )


def swept(m, color):
    """Follow the skull from the widow's peak to the tie, without a raised crest."""
    u, v = angles(m.select(56, 32, 16), m.select(17, 11, 7))
    a = (u - 0.5) * 2.53
    hairline = 1.037 + 0.267 * fade(abs(a), 0.53, 1.2) + 0.109 * bell(a, -0.08, 0.226)
    x = np.sin(a) * np.sin(hairline)
    phi = np.arctan2(np.sin(hairline) * np.cos(a), np.cos(hairline))
    t = fade(v, 0.06, 1.17)
    lateral = np.arcsin(x) * (1 - 0.86 * t) + 0.119 * np.sin(pi * v)
    theta = mix(phi, -1.05, v)
    bands = u * 9.37 + 0.21 * np.sin(v * 5.6 + u * 12) - 0.19 * np.cos(u * 11.6)
    lift = 0.5 * (1 - np.cos(2 * pi * bands)) * (0.72 + 0.28 * fade(v, 0, 0.4))
    k = (1.008 + lift * 0.025) * (0.927 + 0.073 * fade(v, 0, 0.08))
    k *= 1 - 0.098 * fade(v, 0.92, 1)
    p = vec(
        10.46 * k * np.sin(lateral),
        156.16 + 12.31 * k * np.cos(lateral) * np.cos(theta),
        -0.88 + 12.11 * k * np.cos(lateral) * np.sin(theta),
    )
    m.surface(
        p, color=rgb(color) * (0.92 + 0.24 * lift)[..., None], swatch="hair", mat=HAIR
    )
    # Short framing wisps come out below the temple braids.
    for s in [-1, 1]:
        for j in range(2 if m.detail else 1):
            plait(
                m,
                [
                    (s * 6.44, 161.81 - j * 2.24, 6.65, 1.01),
                    (s * 9.61, 161.97 - j * 2.31, 3.13, 1.23),
                    (s * 10.01, 161.49 - j * 2.46, -2, 1.24),
                    (s * 8.11, 161.97 - j * 2.64, -7.27, 1.27),
                    (s * 3.64, 163.22 - j * 2.62, -10.3, 0.73),
                ],
                rgb(color) * (1.19 - j * 0.23),
                1.66,
                (s, 0, 0),
            )
        lock(
            m,
            [
                (s * 2.19, 162.36, 7.37, 0.16, 0.14),
                (s * 4.71, 162.09, 8.35, 0.69, 0.64),
                (s * 7.18, 160.76, 6.92, 0.81, 0.63),
                (s * 8.64, 157.21, 5.39, 0.87, 0.78),
                (s * 8.12, 153.76, 4.72, 0.54, 0.44),
                (s * 8.94, 149.63, 3.92, 0.29, 0.24),
                (s * 8.46, 147.87, 3.43, 0.04, 0.04),
            ],
            rgb(color) * 1.17,
        )


def tied(m, color, style):
    from anatomy import blade

    if m.name == KATE:
        swept(m, color)
    else:
        fringe(m, color)
    if style == "braid":
        # The lower braid rests on the coat, with one pass over the
        # shoulder. The bottom band and tassel move with the coat.
        track = [
            (0, 153, -9.19, 4.12),
            (-5.64, 150.21, -9.18, 4.77),
            (-10.52, 146.33, -3.16, 4.46),
            (-12.26, 142.32, 3.32, 4.07),
            (-12.3, 138.18, 8.91, 3.93),
            (-11.63, 131.74, 11.28, 3.71),
            (-11.86, 124.84, 13.27, 3.24),
            (-12.14, 118.92, 14.62, 2.31),
            (-12.31, 115, 14.82, 1.43),
        ]
        plait(m, track, color, 3.06, (-0.66, 0.11, 0.78), True)
        m.sweep(
            [
                (-12.21, 117.33, 14.73, 2.51, 2.34),
                (-12.31, 115.18, 14.83, 2.18, 2.01),
                (-12.31, 114.82, 14.83, 1.58, 1.63),
            ],
            m.select(12, 8, 6),
            3,
            color="d18c37",
            mat=METAL,
            bones="Back",
        )
        lock(
            m,
            [
                (-12.31, 115.33, 14.87, 1.58, 1.46),
                (-12.43, 112.45, 15.14, 2.31, 1.94),
                (-11.54, 108.12, 14.57, 1.62, 1.21),
                (-12.11, 105.28, 14.77, 0.04, 0.04),
            ],
            color,
            drape=True,
        )
        if m.name == DELLA:
            for i in range(2):
                blade(
                    m,
                    (-13.73, 129.17, 14.37),
                    (-20 + i * 3.43, 121.48 - i * 1.32, 15.11),
                    1.07,
                    (-1.39, 0.43, 0.24),
                    "f1c37b" if i else "ffebc0",
                    swatch="hair",
                    bones="Back",
                )
            pebble(
                m,
                (-14, 129.21, 14.17),
                (0.98, 0.97, 0.87),
                "dc8b2f",
                mat=METAL,
                bones="Back",
            )
    elif style == "pony":
        if m.name == KATE:
            # A band of leather bound between two narrow brass beads.
            m.sweep(
                [
                    (0, 161.86, -9.34, 3.36, 3.08),
                    (0, 163.33, -10.71, 4.23, 3.84),
                    (0, 164.52, -11.93, 4.09, 3.61),
                    (0, 165.73, -13.08, 4.27, 3.87),
                    (0, 166.43, -13.66, 3.92, 3.25),
                ],
                m.select(18, 12, 8),
                m.select(10, 7, 5),
                axis=(1, 0, 0),
                swatch="belt",
                color="894923",
            )
            for offset in [-1.18, 1.14]:
                m.sweep(
                    [
                        (0, 164.52 + offset + t, -11.95 - offset - t, r, r * 0.925)
                        for t, r in [(-0.26, 4.09), (0, 4.41), (0.26, 4.15)]
                    ],
                    m.select(18, 12, 8),
                    4,
                    axis=(1, 0, 0),
                    color="e9a349",
                    mat=METAL,
                )
        else:
            m.oval(
                (0, 164.67, -11.28),
                (5.34, 4.65, 4.79),
                m.select(14, 9, 6),
                m.select(8, 6, 4),
                swatch="belt",
                color="b26b28",
                mat=METAL,
            )
        for i in range(-2, 3):
            x = i * 2.6
            z = abs(i)
            wave = np.sin(i * 3.87)
            p = [
                (0, 163.84, -11.52, 2.31, 1.88),
                (x * 0.66, 168.18 - z, -14.48, 2.56, 2.14),
                (x, 168.9 - z * 1.64, -18.16 + z, 2.67, 2.93),
                (x * 1.04 + 1.56, 162.44 - wave, -20.19 + 1.48 * z, 2.81, 3.11),
                (x * 1.26 + 1.74 * wave, 154.68, -19.48 + z * 1.56, 3.11, 3.42),
                (x * 1.21 - 0.84, 147.37, -17.09 + 1.78 * wave, 3.17, 3.63),
                (x * 1.12 - 2.26, 138.67 + 1.66 * wave, -18.87 - 0.91 * z, 3.34, 3.15),
                (x + 1.27, 130.13, -21.44 - z * 1.08, 2.74, 2.74),
                (x + 2.67, 121.98 + 2.71 * wave, -20.16 - z * 0.94, 2.43, 2.03),
                (x + 1.47 * wave, 116.63 + wave * 3.98, -21.42, 0.84, 0.88),
                (
                    x + 0.14,
                    111.34 + 2.23 * z + wave * 3.61,
                    -22.07 - 1.86 * wave,
                    0.05,
                    0.069,
                ),
            ]
            if m.name == KATE:
                p[:2] = [
                    (0, 163.74, -10.93, 1.68, 1.54),
                    (x * 0.48, 167.39 - z * 0.82, -14.53, 2.17, 1.89),
                ]
            lock(m, p, rgb(color) * (1.09 + 0.16 * wave), axis=(0, 1, 0), drape=True)
    else:
        high = style == "crown"
        y, z = (161, -11.47) if high else (152, -10.98)
        m.oval(
            (0, y, z),
            (7.61, 6.78, 6.56),
            m.select(18, 12, 8),
            m.select(10, 7, 5),
            swatch="hair",
            mat=HAIR,
            color=color,
        )
        if high:
            plait(
                m,
                [
                    (-8.32, 153.31, -5.37, 1.96),
                    (-10.31, 161.14, -3.52, 2.05),
                    (-6.44, 167.2, -0.74, 2.23),
                    (0, 169.16, 0.44, 2.44),
                    (6.24, 167.51, -0.64, 2.21),
                    (10.21, 161.66, -3.12, 2.02),
                    (8.1, 154, -5.81, 1.73),
                ],
                rgb(color) * 1.16,
                3.22,
            )
        for i in range(4):
            a = np.linspace(-1.16, 3.08, 9) + i * pi * 0.5
            r = np.linspace(7.47, 2.03, 9)
            path = vec(
                r * np.sin(a), y + 0.88 * r * np.cos(a), z - np.linspace(0.22, 6.31, 9)
            )
            lock(
                m,
                [
                    (*pt, w, w * 0.77)
                    for pt, w in zip(
                        path, [1, 2, 2.27, 2.05, 2.26, 2.11, 2.03, 1.71, 0.62]
                    )
                ],
                rgb(color) * (1.16 - i * 0.069),
            )
    if m.name == DELLA and style != "braid":
        for i in range(2):
            blade(
                m,
                (-9.77, 155.07, 0.81),
                (-14.1 + i * 1.13, 161.26 + 2.11 * i, -3.74),
                1.08,
                (-0.64, 0.24, 0.44),
                "efc16d" if i else "fff2ba",
                normal=(-1, 0, 0.42),
                swatch="hair",
            )


def work_hair(m, color, style):
    if style == 0:
        m.oval(
            (0, 153.1, -11.92),
            (6.09, 5.26, 5.5),
            m.select(12, 9, 6),
            m.select(8, 6, 4),
            color=color,
            mat=HAIR,
            swatch="hair",
        )
    if style == 4:
        for x in (-7.41, -3.81, 0, 3.81, 7.41):
            z = -10.1 + 0.12 * x * x
            lock(
                m,
                [
                    (x, 159, z, 2.33, 1.76),
                    (x * 1.14, 154, z - 1.14, 3.14, 2.08),
                    (x * 1.21, 146, z - 1.57, 2.98, 2.46),
                    (x * 1.42, 141, z + 0.84, 2.57, 1.96),
                    (x * 1.34, 139 + 1.07 * np.sin(x), z + 1.76, 0.28, 0.21),
                ],
                rgb(color) * 1.12,
                drape=True,
            )
    for s in [-1, 1]:
        hat = m.name == GARDEN
        lock(
            m,
            [
                (0, 161.03 if hat else 161.92, 7.91, 1.83, 1.12),
                (
                    s * 4.1,
                    160.67 if hat else 163.5,
                    8.36 if hat else 9.03,
                    1.67 if hat else 2.72,
                    1.15 if hat else 1.76,
                ),
                (s * 8.81, 159.08, 5.16, 2.05, 1.37),
                (s * 9.38, 154.68, 1.87, 1.02, 0.8),
                (s * 8.53, 151.44, 2.94, 0.07, 0.04),
            ],
            rgb(color) * 1.23,
        )
    if style == 3:
        plait(
            m,
            [
                (0, 154, -8, 3.96),
                (0, 146, -11, 3.63),
                (1, 136, -13, 3.36),
                (2, 124, -16, 1.68),
            ],
            1.13 * rgb(color),
            2.37,
            drape=True,
        )
    if m.name == GARDEN:
        # Curved straw brim, ribbon and a pinched crown.
        u, v = angles(m.select(24, 16, 10), 9)
        a = (u - 0.5) * 2 * pi
        r = np.interp(
            v,
            np.arange(10) / 9,
            [9.0, 16.57, 16.63, 11.74, 11.39, 11.71, 10.11, 9.24, 7.64, 0.04],
        )
        y = np.interp(
            v,
            np.arange(10) / 9,
            [160, 160.12, 160.61, 162, 162.74, 164.73, 168.11, 170.16, 170.72, 170.41],
        )
        y += (np.cos(2 * a) * -1.21 - 0.79 * np.sin(3 * a)) * fade(r, 11.9, 16.77)
        y += np.array([0.77, -0.37, 0.34, 1.63, -0.76, 0.19])[style] * fade(r, 11.9, 16)
        r += np.array([1.04, -0.73, 0.51, -0.06, -1.17, 0.041])[style] * fade(
            r, 11.9, 16
        )
        p = vec(r * np.sin(a), y, -1.26 + r * 1.09 * np.cos(a))
        shade = mix(
            rgb("e8b15f"),
            rgb(["387053", "b54e23", "78452a"][style % 3]),
            ((v > 0.43) & (v < 0.61))[..., None],
        )
        m.surface(p, closed=True, swatch="weave", color=shade)
        if m.detail:
            m.strand(p[1], 0.37, "cf8035", 4)
            if style % 2 == 0:
                center = np.array((7.91, 163.34, 8.18))
                for i in range(5):
                    t = i * 2 * pi / 5
                    m.oval(
                        center + [np.sin(t), np.cos(t), -0.4 * np.sin(t)],
                        (0.68, 1.21, 0.73),
                        6,
                        4,
                        color="ffe8a3" if style != 4 else "dc8451",
                        rot=-t,
                    )
                pebble(
                    m, center + [0.26, 0, 0.51], (0.94, 0.96, 0.74), "ff981c", mat=METAL
                )
    elif style in (1, 2, 5):
        for i in range(3):
            lock(
                m,
                [
                    (-7 + i * 4, 160.34, 7, 1.82, 1.36),
                    (-4 + i * 3.81, 166.42, 7.67, 3.19, 2.21),
                    (-1 + i * 3.29, 168.23, 0, 2.88, 2.26),
                    (i * 2.91, 165, -6, 0.66, 0.79),
                ],
                1.19 * rgb(color),
                axis=(0, 1, 0),
            )
    else:
        m.sweep(
            [
                (0, 160.04, -1, 9.98, 11.62),
                (0, 161.12, -1, 11.16, 11.48),
                (0, 164.31, -1, 10.57, 10.89),
                (0, 165.46, -1, 9.14, 9.15),
            ],
            m.select(18, 13, 9),
            5,
            swatch="border",
            horizontal=True,
        )
