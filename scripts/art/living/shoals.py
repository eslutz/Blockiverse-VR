"""Swimmers with flexible tails, jointed flippers, fans and bent paddles."""

import numpy as np
from anatomy import blade, trunk
from habitats import eye_pair, fin, set_head, spike, tail, volume
from hide import COLORS
from studio import GLASS, METAL, SATIN, angles, bell, fade, mix, pi, rgb, sides


def fish(m):
    ribbon = m.name == "ribbonfin"
    glass = m.name == "glass_minnow"
    _dorsal, base, belly, accent, dark, *_ = COLORS[m.name]
    l, r, h = (
        (36, 5.2, 7.11) if ribbon else (26, 4.35, 6.42) if glass else (31, 7.8, 9.6)
    )
    set_head(m, (0, 0, 0), (0, 0, l * 0.27), (0, 1.31, l * 0.43), (0, -1.4, l * 0.46))
    m.group("spindle")

    # Paired rows of caudal joints share a gradient with the caudal peduncle.
    def weights(v):
        from studio import BONES

        k = BONES.index("Tail")
        return (
            "Back",
            np.where(v > 0.5, BONES.index("Head"), k),
            fade(v, 0.68, 0.96) + fade(v, 0.29, 0.04),
        )

    m.bone_at("Tail", (0, 0, -0.32 * l))
    m.bone_at("Tip", (0, 0.01, -0.61 * l))
    m.bone_at("Brush", (0, 0, -0.89 * l))
    trunk(
        m,
        [
            (l * z, h * y, r * a, h * b)
            for z, y, a, b in [
                (-0.65, 0.02, 0.06, 0.13),
                (-0.59, 0.01, 0.24, 0.23),
                (-0.48, 0.01, 0.3, 0.28),
                (-0.33, 0.01, 0.42, 0.52),
                (-0.14, 0.01, 0.69, 0.79),
                (0.071, 0, 0.96, 0.99),
                (0.24, 0, 1, 0.98),
                (0.37, 0, 0.84, 0.79),
                (0.48, -0.056, 0.51, 0.48),
                (0.55, -0.12, 0.26, 0.21),
                (0.57, -0.15, 0.01, 0.01),
            ]
        ],
        mat=GLASS if glass else SATIN,
        bones=weights(np.linspace(0, 1, m.select(23, 14, 9) + 1)[:, None]),
    )
    m.bone = "Jaw"
    volume(
        m,
        (0, -h * 0.26, 0.489 * l),
        (0.472 * r, h * 0.141, l * 0.078),
        belly,
        n=12,
        k=7,
        mat=SATIN,
    )
    m.bone = "Head"
    volume(
        m, (0, -h * 0.196, 0.54 * l), (0.288 * r, h * 0.074, l * 0.04), dark, n=12, k=6
    )
    eye_pair(
        m,
        0.741 * r,
        0.16 * h,
        0.399 * l,
        h * 0.197,
        h * 0.211,
        1.13,
        glow=not ribbon and not glass,
    )
    m.bone = "Trim"
    m.bone_at("Trim", (0, 0.63 * h, 0.01 * l))
    fin(
        m,
        [
            (0, h * 0.31, -l * 0.33, 0, h * 0.78, l * 0.24),
            (0, h * 0.78, -l * 0.28, 0, h * 1.06, l * 0.15),
            (0, h * 1.22, -l * 0.24, 0, h * 1.39, l * 0.04),
            (0, h * 1.35, -l * (0.48 if ribbon else 0.27), 0, h * 1.64, -l * 0.217),
        ],
        accent,
        normal=(1, 0, 0),
        depth=0.44,
    )
    m.bone = "Back"
    blade(
        m,
        (0, -h * 0.6, -0.03 * l),
        (0, -h * 1.21, -0.34 * l),
        h * 0.29,
        (0, -h * 0.27, 0),
        base,
        normal=(1, 0, 0),
        mat=SATIN,
    )
    for s in (-1, 1):
        m.bone = sides(s) + "Arm"
        a = np.array([s * 0.87 * r, -h * 0.18, 0.25 * l])
        m.bone_at(m.bone, a)
        m.bone_at(sides(s) + "Hand", a + [s * 3, 0, -3])
        blade(
            m,
            a,
            a + [s * h * 1.08, -0.37 * h, -0.42 * l],
            0.307 * h,
            (s * 0.37 * h, -0.13 * h, 1.06),
            accent if not glass else belly,
            normal=(0, 1, 0),
            mat=SATIN,
        )
        m.bone = "Head"
        # Raised fine gill rim follows an arc across the flank.
        path = [
            (s * r * 0.81, h * 0.49, 0.27 * l),
            (s * r * 1.02, h * 0.13, 0.24 * l),
            (s * r * 0.94, -0.32 * h, 0.26 * l),
            (s * r * 0.67, -h * 0.66, 0.28 * l),
        ]
        if m.detail:
            m.strand(
                path,
                h * 0.046,
                belly,
                m.select(5, 4, 3),
                8,
                [0.16, 1, 1, 0.2],
                mat=METAL,
            )
        if glass:
            for i in range(m.select(7, 5, 2)):
                m.bone = "Back"
                f = i / 7
                volume(
                    m,
                    (s * r * (0.99 - 0.46 * f), 0.61, 0.16 * l - 0.46 * f * l),
                    (0.4, 0.96, 0.92),
                    "d9f9ef",
                    n=8,
                    k=5,
                    mat=METAL,
                    rot=-s * 0.14,
                )
        m.bone = "Tip"
        # Forked, trailing and moon-shaped tails vary by species.
        far = 1.37 if ribbon else 1.07 if glass else 1.01
        tip = h * (1.19 if ribbon else 0.81 if glass else 0.98)
        fin(
            m,
            [
                (0, 0, -0.55 * l, 0, s * 0.21 * h, -0.54 * l),
                (0, 0.02 * s * h, -0.68 * l, 0, s * 0.53 * h, -0.69 * l),
                (0, s * 0.23 * h, -0.84 * l, 0, s * tip, -0.96 * l),
                (0, s * tip * 0.91, -l * far, 0, s * tip, -l * far),
            ],
            lambda p, u, v: mix(rgb(base), rgb(accent), fade(v, 0.22, 0.91)[..., None]),
            normal=(1, 0, 0),
            depth=0.53,
            mat=SATIN,
        )


def ray(m):
    set_head(m, (0, 3, 3), (0, 3, 16), (0, 8, 21), (0, 2, 24))
    trunk(
        m,
        [
            (-28, 3, 0.21, 0.21),
            (-22, 3, 7, 2.91),
            (-7, 3, 14, 5.34),
            (12, 3, 20, 6.94),
            (23, 3, 14, 4.15),
            (29, 2, 4, 2),
            (30, 2, 0.3, 0.3),
        ],
        rings=(24, 18, 12),
        mat=SATIN,
    )
    m.bone = "Head"
    for s in (-1, 1):
        volume(
            m, (s * 8.84, 7.22, 19.21), (3.69, 3.98, 4.37), "868341", swatch="scales"
        )
    eye_pair(m, 9.21, 8.66, 22.62, 1.43, 1.62, 0.49)
    for s in (-1, 1):
        j = sides(s)
        m.bone = j + "Arm"
        m.bone_at(m.bone, (s * 13.7, 3, 2))
        m.bone_at(j + "Hand", (s * 29, 3, 0))
        u, v = angles(m.select(25, 17, 11), m.select(25, 16, 10))
        a = 2 * pi * (u - 0.5)
        x = 7 + v * 44
        center = 6 - 16 * v**1.4
        width = 23 * (1 - 0.26 * v) * np.sqrt(1 - 0.9998 * v * v)
        z = center + np.sin(a) * width
        y = (
            2.6
            + (0.41 + 4 * (1 - v)) * np.cos(a)
            + 1.81 * np.sin(v * 2 * pi)
            + 1.63 * np.sin(a)
        )
        p = np.stack([s * x, y, z], -1)
        spots = bell(np.sin(v * 9 * pi), 0, 0.31) * bell(
            np.sin(z * 0.41 + v * 2), 0, 0.28
        )
        c = mix(
            rgb("879744"),
            rgb("4b5a2a"),
            (0.32 * v + 0.52 * fade(v, 0.71, 0.92))[..., None],
        )
        c = mix(
            c, rgb("eadd95"), np.maximum(spots * 0.81, fade(v, 0.94, 0.99))[..., None]
        )
        c = mix(c, rgb("f9edc8"), fade(np.cos(a), -0.04, -0.23)[..., None])
        m.surface(
            p,
            closed=True,
            bones=(m.bone, j + "Hand", fade(v, 0.29, 0.73)),
            color=c,
            swatch="scales",
            flip=s < 0,
        )
        m.bone = j + "Leg"
        m.bone_at(m.bone, (s * 5, 3, -14))
        blade(
            m,
            (s * 4, 3, -14),
            (s * 16, 1.5, -34),
            5.1,
            (s * 4, 1.2, 1.4),
            "707334",
            normal=(0, 1, 0),
        )
    tail(
        m,
        [
            (0, 3, -15, 6, 2.71),
            (0, 3, -25, 4.13, 2.27),
            (0, 3, -45, 1.85, 1.57),
            (3, 5, -62, 0.98, 0.87),
            (6, 8, -79, 0.14, 0.14),
        ],
        lambda p, u, v: mix(rgb("6f7c36"), rgb("ddd49a"), fade(v, 0.48, 1)[..., None]),
        "scales",
        SATIN,
    )


def swimmer(m):
    amphib = m.name == "siltmaw"
    dorsal, base, belly, accent, dark, *_ = COLORS[m.name]
    w = 23.4 if amphib else 14
    set_head(m, (0, 12, 3), (0, 12, 19), (0, 22, 36), (0, 11, 26))
    m.bone = "Back"
    trunk(
        m,
        [
            (-36, 12, 0.1, 0.1),
            (-25, 13, 14, 7),
            (-10, 12, 21, 12),
            (8, 12, 24, 14),
            (19, 12, 20, 11),
            (28, 12, 0.2, 0.1),
        ],
        mat=SATIN,
    )
    m.bone = "Head"
    # Shape of the upper jaw is broad and low in the hunter.
    volume(
        m,
        (0, 14, 28),
        (w, 8 if amphib else 10, 17.8),
        base,
        swatch="scales",
        n=26,
        k=15,
        mat=SATIN,
    )
    m.bone = "Jaw"
    volume(m, (0, 8, 30), (w * 0.98, 5.77, 17.6), belly, swatch="grain", n=24, k=12)
    volume(
        m, (0, 10.21, 31), (w * 0.97, 2.76, 17.11), dark, swatch="inside", n=22, k=10
    )
    m.bone = "Head"
    if amphib:
        for s in (-1, 1):
            for i in range(5):
                x = s * (3.26 + 3.83 * i)
                z = 47 - 0.024 * x * x
                spike(
                    m,
                    (x, 12.3, z - 0.63),
                    (x + s * 0.73, 6.44 + i * 0.67, z + 1.1),
                    1.4,
                    "f8e9c4",
                    bend=(0, 0, 1.23),
                )
            spike(
                m,
                (s * 8, 14, 27),
                (s * 21.7, 26.83, 17),
                6.11,
                dorsal,
                bend=(s * 1.3, 2.1, 1),
                swatch="scales",
            )
        tail(
            m,
            [
                (0, 14, -19, 9, 7),
                (0, 11, -32, 7, 6),
                (4, 11, -51, 4, 6),
                (9, 14, -63, 1.21, 4),
                (11, 16, -69, 0.03, 0.17),
            ],
            lambda p, u, v: mix(rgb(dorsal), rgb(accent), fade(v, 0.62, 1)[..., None]),
            "scales",
            SATIN,
        )
        m.bone = "Head"
    for s in (-1, 1):
        volume(m, (s * w * 0.63, 20.7, 32.77), (5.3, 5.4, 5.6), dorsal, swatch="scales")
        volume(m, (s * 4.21, 17.7, 43.5), (1.14, 0.61, 1.06), dark, n=8, k=5)
    eye_pair(m, w * 0.63, 22.2, 37.72, 2.66, 2.6, 0.39, glow=amphib, slant=0.076)
    for s in (-1, 1):
        for front in (True, False):
            k = sides(s) + ("Arm" if front else "Leg")
            b = sides(s) + ("Hand" if front else "Foot")
            m.bone = k
            d = 1 if front else -1
            pivot = np.array([s * 14, 11, d * 15])
            elbow = pivot + [s * 12, -5, 6 * d]
            m.bone_at(k, pivot)
            m.bone_at(b, elbow)
            m.sweep(
                [
                    (*pivot, 4, 6),
                    (*(pivot + [s * 7, -2, d * 4]), 6.11, 7.46),
                    (*elbow, 4.61, 4.23),
                    (*(elbow + [s * 4, -1.47, d * 6]), 6.13, 2.91),
                    (*(elbow + [s * 6, -3.21, d * 12]), 6.62, 1.97),
                    (*(elbow + [s * 9, -3.41, d * 16]), 0.07, 0.14),
                ],
                m.select(15, 10, 7),
                m.select(14, 10, 7),
                axis=(0, 1, 0),
                color=base,
                swatch="scales",
                weights=lambda p, u, v, k=k, b=b: (k, b, fade(v, 0.19, 0.63)),
            )
            m.bone = b
            for j in (-1, 0, 1):
                x = s * (5.61 + j * 2.67)
                spike(
                    m,
                    elbow + [x, -3, d * 9],
                    elbow + [x + s * 3.67, -5.31, d * (17.1 - 1.64 * j)],
                    2.06,
                    belly if amphib else "8f943c",
                    bend=(0, 0.8, 2 * d),
                    swatch="scales",
                    thickness=0.71,
                )
    m.bone = "Back"
    if not amphib:
        m.bone_at("Tail", (0, 9, -20))
        spike(m, (0, 9, -22), (0, 10, -43), 4.53, base, swatch="scales")
        m.group("mud shell")
        volume(
            m, (0, 19, -3), (26.61, 18.91, 34.18), "513322", n=28, k=18, swatch="grain"
        )
        volume(
            m, (0, 16, -3), (29.54, 4.83, 36.44), "a16634", n=30, k=9, swatch="grain"
        )
        for j in range(-2, 3):
            z = j * 11.87
            for i in (-1, 0, 1):
                x = i * (17.11 - abs(j) * 2.71)
                y = 18.61 + 18.98 * np.sqrt(
                    max(0.01, 1 - (x / 27) ** 2 - (z / 35) ** 2)
                )
                shade = ["736238", "8a7736", "674533"][(i + j) % 3]
                volume(
                    m,
                    (x, y, z - 3),
                    (9.14, 3.17, 9.04),
                    shade,
                    swatch="grain",
                    n=12,
                    k=8,
                    rot=-0.037 * x,
                    pitch=0.019 * z,
                )
    else:
        for i in range(4):
            for s in (-1, 1):
                volume(
                    m,
                    (s * (9 + i * 0.61), 22 - i * 1.17, 14 - 10.3 * i),
                    (3.32, 4, 5.31),
                    accent if i == 0 else dorsal,
                    swatch="scales",
                    n=10,
                    k=6,
                )


def carapace(m):
    tiny = m.name == "saltfan_shrimp"
    dorsal, base, belly, accent, dark, *_ = COLORS[m.name]
    m.group("carapace")
    set_head(m, (0, 9, 3), (0, 10, 13), (0, 15, 27), (0, 6, 19))
    w = 9 if tiny else 22
    trunk(
        m,
        [
            (-32, 7, 1, 1),
            (-19, 9, w * 0.71, 7),
            (-5, 10, w, 10),
            (11, 10, w * 1.09, 11),
            (22, 10, w * 0.8, 8),
            (29, 9, w * 0.38, 5),
            (31, 8, 0.1, 0.1),
        ],
        mat=SATIN,
    )
    m.bone = "Head"
    spike(m, (0, 14, 13), (0, 9, 39), 5.42, base, bend=(0, 1, 0), swatch="scales")
    for s in (-1, 1):
        pos = (s * w * 0.62, 15, 24)
        volume(m, pos, (3.74, 3.53, 4.11), dark, n=12, k=8)
        m.bone = sides(s) + "Ear"
        m.bone_at(m.bone, (s * 3, 11, 24))
        m.strand(
            [(s * 3, 11, 24), (s * 8, 20, 41), (s * 17, 21, 51), (s * 22, 15, 61)],
            0.71,
            accent,
            m.select(7, 5, 4),
            m.select(17, 10, 7),
            [1, 1, 0.56, 0.03],
        )
        m.bone = "Head"
    eye_pair(m, w * 0.62, 15.62, 27.55, 2.13, 2.3, 0.53, glow=not tiny)
    tail(
        m,
        [
            (0, 11, -12, w * 0.7, 6.17),
            (0, 10, -22, w * 0.78, 7.04),
            (0, 8, -32, w * 0.53, 5.76),
            (0, 6, -40, w * 0.4, 4.04),
            (0, 8, -49, w * 0.3, 2.13),
        ],
        lambda p, u, v: mix(
            rgb(base), rgb(accent), (0.82 * fade(np.cos(31 * v), 0.58, 0.99))[..., None]
        ),
        "scales",
        SATIN,
    )
    for i in range(-2, 3):
        a = np.array([i, 8, -45])
        b = a + [8 * i, 7 + 4 * np.cos(i), -23 + 3 * abs(i)]
        blade(
            m,
            a,
            b,
            6.43,
            (i * 2, 3, 0),
            accent if i % 2 else base,
            normal=(0, 1, 0),
            mat=SATIN,
            swatch="plume",
        )
        if m.near:
            m.strand(
                [a, a * 0.49 + b * 0.51 + [2 * i, 3.7, 0], b],
                0.32,
                belly,
                4,
                9,
                [0.4, 1, 0.12],
            )
    for s in (-1, 1):
        j = sides(s)
        m.bone = j + "Leg"
        m.bone_at(m.bone, (s * w * 0.69, 7, 0))
        for k in range(4):
            a = np.array([s * w * 0.62, 8, 12 - 7.7 * k])
            b = a + [s * (11 if tiny else 17), -1.87, -2]
            c = b + [s * 4, -5.1, -9.14]
            m.sweep(
                [
                    (*a, 1.31, 1.47),
                    (*b, 2.08, 1.72),
                    (*c, 1.05, 1.06),
                    (*(c + [s * 2, 2, -8]), 0.12, 0.08),
                ],
                m.select(9, 7, 5),
                m.select(11, 8, 5),
                axis=(0, 1, 0),
                color=accent if k % 2 else base,
                swatch="scales",
            )
        m.bone = j + "Arm"
        root = np.array([s * 0.74 * w, 8, 13])
        elbow = root + [s * 13, -1.81, 12 if tiny else 16]
        m.bone_at(m.bone, root)
        m.bone_at(j + "Hand", elbow)
        m.sweep(
            [(*root, 3, 4), (*(root + [s * 9, 2, 5]), 4.7, 4), (*elbow, 3.6, 3.36)],
            m.select(12, 9, 7),
            m.select(10, 7, 4),
            color=dorsal,
            swatch="grain",
        )
        m.bone = j + "Hand"
        if tiny:
            for k in (-1, 1):
                spike(
                    m,
                    elbow,
                    elbow + [s * 3 + k * 1.87, 2, 13],
                    2.66,
                    base,
                    bend=(k * 2, 1, 1),
                    swatch="scales",
                )
        else:
            # Broad, opposing fingers and pale gripping ridges.
            x, y, z = elbow
            m.sweep(
                [
                    (x, y, z, 3.33, 4.61),
                    (x + s * 3, y + 1, z + 8, 11, 6.18),
                    (x + s * 6, y + 2, z + 17, 12.3, 6.81),
                    (x + s * 9, y + 2, z + 28, 8.73, 4.91),
                    (x + s * 6, y + 3, z + 37, 5.11, 3),
                    (x - s * 3, y + 4, z + 46, 0.26, 0.33),
                ],
                m.select(20, 13, 8),
                m.select(17, 11, 7),
                axis=(1, 0, 0),
                color=base,
                swatch="scales",
                mat=SATIN,
            )
            spike(
                m,
                elbow + [-s * 3, 0, 8],
                elbow + [-s * 8, 3, 39],
                6.74,
                accent,
                bend=(-s * 5, 3, 1),
                swatch="grain",
            )
            for i in range(3):
                a = elbow + [-s * 9, 3, 21 + 6 * i]
                spike(m, a, a + [s * 6, 0, 2], 2.41, belly)
            for i in range(4):
                a = (s * w * (0.74 - i * 0.08), 16.3, 15 - i * 8)
                spike(
                    m,
                    a,
                    np.array(a) + [s * 11, 11, -12],
                    6.83,
                    base if i % 2 else accent,
                    swatch="grain",
                )


def build(m):
    if m.name == "kelpback_ray":
        ray(m)
    elif m.name in ("siltback_terrapin", "siltmaw"):
        swimmer(m)
    elif m.name in ("saltfan_shrimp", "saltclaw"):
        carapace(m)
    else:
        fish(m)
