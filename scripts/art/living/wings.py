"""Set the feather overlaps, vane veins and the elbow-to-tip flex of flyers."""

import numpy as np
from anatomy import blade, trunk
from habitats import eye_pair, fin, set_head, spike, volume
from hide import COLORS
from studio import (
    GLASS,
    HAIR,
    METAL,
    SATIN,
    bell,
    fade,
    mix,
    pi,
    rgb,
    sides,
    vec,
)


def bird(m):
    kite = m.name == "snowkite"
    swift = m.name == "lantern_swift"
    dorsal, base, belly, accent, dark, *_ = COLORS[m.name]
    y = 12 if swift else 15 if kite else 14
    w = 9.04 if swift else 12.54 if kite else 11
    set_head(m, (0, 0, 0), (0, y * 0.42, 13), (0, y + 2, 26), (0, y - 4, 26))
    m.group("breast and mantle")
    trunk(
        m,
        [
            (-27, 1, 0.6, 0.5),
            (-20, 0.34, w * 0.51, 5),
            (-11, 0.32, w * 0.84, 8.83),
            (1, 0, w, 11.8),
            (12, 2, w * 0.91, 11.39),
            (19, 6, w * 0.64, 7),
            (21, 9, 0.3, 0.2),
        ],
        mat=HAIR,
    )
    m.bone = "Head"
    volume(
        m,
        (0, y, 18),
        (10.44, 10.3, 11.67),
        "ffffff",
        n=22,
        k=15,
        swatch="face",
        mat=HAIR,
    )
    volume(
        m,
        (0, y - 7.56, 19),
        (8.12, 9.74, 7.9),
        accent if swift else belly,
        n=16,
        k=11,
        swatch="fuzz",
        mat=HAIR,
        pitch=-0.13,
    )
    eye_pair(m, 7.42, y + 2, 26.39, 2.21, 2.41, 0.759, slant=0.104)
    for s in (-1, 1):
        m.bone = "Head"
        if m.detail:
            blade(
                m,
                (s * 5.44, y + 5, 26.13),
                (s * 9.1, y + 4, 13.3),
                1.16,
                (s * 2, 1, 1.32),
                dark if kite else belly,
                normal=(s, 0, 0.4),
            )
            blade(
                m,
                (s * 8.63, y - 0.39, 22.36),
                (s * 13.42, y - 6.3, 12),
                2.69,
                (s * 0.64, 1.1, 0),
                belly if not swift else accent,
                normal=(s, 0, 0),
            )
    beak = 14.1 if kite else 7.7 if swift else 9.21
    m.bone = "Head"
    spike(
        m,
        (0, y, 25.4),
        (0, y - 5, 25 + beak),
        4.64,
        dark if swift else accent,
        bend=(0, 2.67, 0),
        mat=SATIN,
    )
    m.bone = "Jaw"
    spike(
        m,
        (0, y - 3.52, 25.67),
        (0, y - 5.21, 24.1 + beak),
        4.08,
        dark,
        bend=(0, 0.71, 0),
        thickness=0.5,
    )
    m.bone = "Trim"
    m.bone_at("Trim", (0, y + 6, 16))
    if not (swift or kite):
        for i in (-1, 0, 1):
            blade(
                m,
                (i * 2.17, y + 6, 18),
                (i * 4, y + 21 - 6 * abs(i), 0.6),
                3.31,
                (0, 3.7, 1.1),
                accent if not i else base,
            )
    for s in (-1, 1):
        m.bone = sides(s) + "Leg"
        m.bone_at(m.bone, (s * 4, -5, -4))
        m.strand(
            [(s * 4, -5, -4), (s * 5, -10, -7), (s * 5.51, -9, -15)],
            1.12,
            accent,
            m.select(9, 6, 4),
            8,
        )
        for i in (-1, 1):
            spike(
                m,
                (s * 5.5, -9, -14),
                (s * 6 + i * 1.6, -8, -21),
                0.92,
                dark,
                bend=(0, -1.21, 0),
            )
    m.group("tail")
    m.bone = "Tail"
    m.bone_at(m.bone, (0, 2, -17))
    for i in range(-3, 4):
        length = 46 + abs(i) * 4.1 if not kite else 51 - abs(i) * 1.98
        width = 4.4 if kite else 3.97
        blade(
            m,
            (i * 1.24, 1.8, -14),
            (i * (3.71 if kite else 3.04), 3.13 + 0.58 * abs(i), -length),
            width,
            (0, 2.1 - 0.28 * abs(i), -1.6),
            base if i % 2 == 0 else dorsal,
            normal=(0, 1, 0),
        )
    if kite:
        # Distinct dark transverse tail marking against snow.
        for s in (-1, 1):
            blade(
                m,
                (s * 1.5, 4, -17),
                (s * 12.93, 5.48, -48),
                2.74,
                (0, 1.49, 0),
                dark,
                normal=(0, 1, 0),
            )
    for s in (-1, 1):
        m.group("primaries")
        j = sides(s)
        m.bone = j + "Arm"
        span = 79 if kite else 62 if swift else 53
        wrist = span * 0.47
        rake = 33 if swift else 8 if kite else 13.7
        m.bone_at(m.bone, (s * 8, 4, 1))
        m.bone_at(j + "Hand", (s * wrist, 9, 3))
        m.bone_at(j + "Wrist", (s * 0.77 * span, 8, -rake * 0.41))
        for outer in (False, True):
            m.bone = j + ("Hand" if outer else "Arm")
            # The overlapping coverts hide the bending joint on both strokes.
            if not outer:
                sections = [
                    (s * 3, 4, -16, s * 3, 4, 12),
                    (s * 17, 6, -19, s * 17, 6, 12),
                    (s * (wrist - 2), 9, -12, s * (wrist - 2), 9, 11),
                    (s * (wrist + 7), 8, -5, s * (wrist + 7), 8, 5),
                ]
            else:
                sections = [
                    (s * (wrist - 8), 8, -12, s * (wrist - 8), 9, 10),
                    (s * (wrist + 3), 9, -16, s * (wrist + 3), 9, 9),
                    (
                        s * span * 0.74,
                        7,
                        -17 - rake * 0.19,
                        s * span * 0.74,
                        7,
                        6 - rake * 0.39,
                    ),
                    (
                        s * span * 0.9,
                        5,
                        -16 - rake * 0.53,
                        s * span * 0.9,
                        5,
                        2 - rake * 0.81,
                    ),
                    (s * span, 5, -rake - 3, s * span, 5, -rake),
                ]
            fin(
                m,
                sections,
                lambda p, u, v: mix(
                    rgb(dorsal), rgb(base), (0.5 + 0.47 * np.cos(2 * pi * u))[..., None]
                ),
                depth=2.08 if not outer else 1.46,
                mat=HAIR,
            )
            n = m.select(10, 8, 6)
            for i in range(n):
                a = i / (n - 1)
                x = (
                    (wrist - 5 + (span - wrist) * a * 0.77)
                    if outer
                    else (6 + (wrist - 7) * a)
                )
                tip = x + (9 + 9 * a if outer else 2 + 5 * a)
                front = (5 - rake * 0.54 * a) if outer else 1
                end = (-29 + a * (19 - rake)) if outer else -29 + 3 * a
                y = 8.4 - a * 3.77 if outer else 3.66 + 4.47 * a
                shade = (
                    dark if kite and outer and a > 0.33 else dorsal if i % 2 else base
                )
                blade(
                    m,
                    (s * x, y, front),
                    (s * tip, y - 0.4, end),
                    (span / n) * 0.559,
                    (s * 1.9, 1.88, -0.8),
                    shade,
                    normal=(0, 1, 0),
                    depth=0.28,
                )
                if m.detail:
                    shade = belly if not swift and not kite and i % 4 == 0 else base
                    blade(
                        m,
                        (s * x, y + 1, front),
                        (s * (tip - 2.1), y + 1.42, mix(front, end, 0.64)),
                        (span / n) * 0.47,
                        (s * 0.5, 2, 0),
                        shade,
                        normal=(0, 1, 0),
                    )
        if m.near:
            m.bone = j + "Arm"
            for i in range(4):
                blade(
                    m,
                    (s * (9 + i * 4), 6 + i * 1.19, 8),
                    (s * (13 + i * 4), 6 + i * 1.11, -9.33),
                    4.1,
                    (0, 3, 0),
                    accent if not kite and not swift and i == 1 else base,
                    normal=(0, 1, 0),
                )


def insect(m):
    moth = m.name == "quartzwing_moth"
    dorsal, base, belly, accent, dark, *_ = COLORS[m.name]
    m.group("thorax")
    set_head(m, (0, 0, 0), (0, 1, 9), (0, 2, 19), (0, 0, 14))
    trunk(
        m,
        [
            (-21, 0, 0.1, 0.05),
            (-13, 0, 5, 4),
            (-6, 0, 7.41, 6),
            (3, 0, 7.7, 7.22),
            (9, 1, 6, 5),
            (12, 1, 0.1, 0.1),
        ],
        mat=HAIR if moth else METAL,
    )
    m.bone = "Head"
    volume(m, (0, 1, 12), (7.17, 6.59, 7.3), base, swatch="fuzz", mat=SATIN)
    for s in (-1, 1):
        volume(m, (s * 5, 2, 15), (4.37, 4.74, 4.69), dark, mat=GLASS)
    eye_pair(m, 5.49, 2.09, 19.1, 3.19, 3.74, 0.37)
    for s in (-1, 1):
        m.bone = sides(s) + "Ear"
        m.bone_at(m.bone, (s * 3, 6, 12))
        m.strand(
            [(s * 3, 6, 12), (s * 5, 14, 16), (s * 11, 18, 22)],
            0.77,
            dorsal,
            m.select(7, 5, 4),
            m.select(13, 9, 5),
            [0.88, 1, 0.21],
        )
        if moth:
            for i in range(7):
                a = i / 6
                spike(
                    m,
                    (s * (4 + 6 * a), 11 + 7 * a, 14 + 7 * a),
                    (s * (8 + 3 * a), 13 + 6 * a, 12 + 9 * a),
                    0.56,
                    base,
                    mat=HAIR,
                )
        m.bone = "Back"
        for i in range(3 if m.detail else 1):
            m.strand(
                [
                    (s * 3, -1, 6 - i * 6),
                    (s * 7, -4, 6 - i * 6),
                    (s * 8, -8, 4 - i * 7),
                    (s * 6, -10, 3 - i * 7),
                ],
                0.46,
                dark,
                5,
                7,
                [1, 0.83, 0.64, 0.14],
            )
    m.bone = "Tail"
    m.bone_at("Tail", (0, 0, -9))
    for i in range(4 if moth else 9):
        a = 1 - 0.057 * i
        volume(
            m,
            (0, 0, -10 - 5.3 * i),
            (5.02 * a, 4.27 * a, 4.1),
            base if i % 2 == 0 else accent,
            swatch="scales",
            mat=SATIN,
            n=11,
            k=7,
        )
    m.group("wing cells")
    for s in (-1, 1):
        for rear in (False, True):
            j = sides(s)
            m.bone = j + ("Leg" if rear else "Arm")
            z = -9 if rear else 6
            m.bone_at(m.bone, (s * 3, 0, z))
            m.bone_at(j + "Hand", (s * 29, 6, z))
            reach = (39 if rear else 48) if moth else 55
            depth = (14.6 if rear else 15.2) if moth else 7.7

            def point(t, u, s=s, z=z, rear=rear, reach=reach, depth=depth):
                f = np.interp(t, [0, 0.26, 0.61, 0.87, 1], [0.03, 0.74, 1, 0.93, 0.06])
                zz = z + t * ((-23 if rear else 11) if moth else (-12 if rear else 3))
                return vec(
                    s * (3 + t * reach),
                    2 + t * 7 + 1.5 * np.sin(t * pi),
                    zz + depth * f * u,
                )

            def pattern(p, u, v):
                a = np.sin(2 * pi * (u - 0.5))
                edge = np.maximum(fade(np.abs(a), 0.73, 0.96), fade(v, 0.79, 0.96))
                tone = mix(
                    rgb(belly if moth else "9adab7"),
                    rgb(dark if moth else dorsal),
                    edge[..., None],
                )
                tone = mix(tone, rgb(accent), bell(v, 0.73, 0.03)[..., None])
                return tone

            fin(
                m,
                [(*point(t, -1), *point(t, 1)) for t in np.linspace(0, 1, 8)],
                pattern,
                mat=GLASS,
                depth=0.66,
            )
            if m.detail:
                for k in (-1, -0.35, 0.35, 1):
                    m.strand(
                        [
                            point(t, k) + [0, 0.57, 0]
                            for t in np.linspace(0.03, 0.99, 8)
                        ],
                        0.21,
                        dorsal if moth else "dbaa32",
                        4,
                        12,
                    )
            if moth:
                for i in range(m.select(8, 6, 3)):
                    a = i * 2.4
                    p = point(0.51 + 0.24 * np.cos(a), 0.69 * np.sin(a))
                    volume(
                        m,
                        p,
                        (1.3 + 0.56 * np.cos(i), 1.09, 1.37),
                        "f4ffff" if i % 2 else accent,
                        n=8,
                        k=5,
                        mat=METAL,
                    )


def skimmer(m):
    m.group("cave glider")
    set_head(m, (0, 0, 0), (0, 0, 11), (0, 3.21, 22), (0, -4.13, 19))
    trunk(
        m,
        [
            (-36, 1, 0.04, 0.12),
            (-19, 0, 6, 7),
            (-6, 0, 11, 10),
            (8, 0, 13, 12),
            (20, 1, 6, 7),
            (23, 2, 0.1, 0.1),
        ],
        mat=SATIN,
    )
    m.bone = "Head"
    volume(m, (0, 0, 16), (11, 8, 10), "313350", swatch="grain", mat=SATIN)
    eye_pair(m, 6.16, 2.11, 24.33, 2.74, 1.41, 0.53, glow=True, slant=0.31)
    m.bone = "Jaw"
    volume(m, (0, -5.1, 18), (9.3, 4, 8.74), "74372c", swatch="scales")
    m.bone = "Back"
    for i in range(4):
        volume(
            m,
            (0, -7.91 - i * 0.44, 13 - 6.41 * i),
            (8.81, 4.64, 5.73),
            "b3562b" if i else "f0803c",
            swatch="grain",
            mat=METAL,
        )
    for s in (-1, 1):
        j = sides(s)
        m.bone = j + "Ear"
        m.bone_at(m.bone, (s * 6, 6, 15))
        spike(
            m,
            (s * 6, 6, 15),
            (s * 17, 22, 1),
            4.3,
            "252337",
            bend=(s * 1.61, 4, 0),
            swatch="stone",
        )
        m.bone = j + "Arm"
        m.bone_at(m.bone, (s * 9, 1, 3))
        m.bone_at(j + "Hand", (s * 33, 4, 6))
        fin(
            m,
            [
                (s * 4, 0, -22, s * 4, 1, 14),
                (s * 21, 4, -24, s * 21, 3, 17),
                (s * 37, 2, -17, s * 37, 2, 14),
                (s * 46, 1, -8, s * 46, 1, 6),
            ],
            "353554",
            swatch="grain",
            depth=2.84,
        )
        m.bone = j + "Hand"
        fin(
            m,
            [
                (s * 26, 2, -16, s * 26, 4, 13),
                (s * 48, 3, -19, s * 48, 3, 8),
                (s * 64, 4, -29, s * 64, 4, -4),
                (s * 79, 8, -31, s * 79, 8, -29),
            ],
            lambda p, u, v: mix(
                rgb("27233d"),
                rgb("a45532"),
                fade(np.sin(u * 2 * pi), -0.71, -0.96)[..., None],
            ),
            swatch="grain",
            depth=2.74,
        )
        for i in range(3):
            spike(
                m,
                (s * (31 + i * 9), 3, 7),
                (s * (54 + i * 8), 4, -37 - i * 3),
                3.3,
                "452b42" if i else "c76433",
                bend=(s * 5, 2, 1),
            )
        m.bone = "Tail"
        m.bone_at("Tail", (0, 0, -18))
        blade(
            m,
            (s * 1, 0, -16),
            (s * 25, 5, -57),
            6.91,
            (s * 1, 4, 0),
            "b5633a",
            normal=(0, 1, 0),
        )


def build(m):
    if m.name == "rift_skimmer":
        skimmer(m)
    elif m.name in ("reedwing", "quartzwing_moth"):
        insect(m)
    else:
        bird(m)
