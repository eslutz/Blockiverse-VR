"""Hand-set sections and weight paths for the lowland, ridge and cavern cast."""

import numpy as np
from anatomy import blade, legs, loft, pebble, trunk
from habitats import ear, eye_pair, set_head, spike, tail, volume
from hide import COLORS
from studio import GLASS, GLOW, HAIR, SATIN, bell, fade, mix, pi, rgb, sides

# Shoulder height, body length and girth, head (height, depth, scale),
# forefoot length, hindfoot length and muzzle length in sculpt space.
BUILD = {
    "mossback_hare": (19, 35, 11.3, 27, 16, 10.3, 5.51, 8.42, 3.18),
    "ironcrest_ibex": (61, 80, 19.4, 90, 51, 15.5, 9.6, 10.1, 14.1),
    "brambleback": (34, 66, 22, 34, 34, 15, 8.5, 8.9, 9.9),
    "sunpelt": (23, 46, 10.7, 33, 24, 10.8, 5.1, 5.8, 7.9),
    "frostpad": (42, 62, 18.7, 54, 36, 14, 9.4, 10.6, 7.1),
    "rime_prowler": (53, 113, 24.3, 60, 62, 21.6, 14.4, 15.8, 14),
    "shadehorn": (64, 92, 14.8, 77, 53, 13.4, 10.1, 11.8, 15),
}


def ground(m):
    name = m.name
    dorsal, base, belly, accent, dark, *_ = COLORS[name]
    h, length, r, y, z, w, toe, heel, snout = BUILD[name]
    goat = name in ("ironcrest_ibex", "shadehorn")
    predator = name in ("rime_prowler", "shadehorn")
    hare = name == "mossback_hare"
    shag = name == "brambleback"
    cat = name == "rime_prowler"
    snow = name == "frostpad"
    sand = name == "sunpelt"
    m.group("silhouette")
    set_head(
        m,
        (0, h, 1),
        (0, y - w * 0.64, z - w * 0.73),
        (0, y + 0.19 * w, z + 0.71 * w),
        (0, y - 0.29 * w, z + 0.41 * w),
    )
    profile = [
        (-0.55, 0.99, 0.03, 0.04),
        (-0.5, 1, 0.63, 0.71),
        (-0.38, 1.01, 0.99, 1.11),
        (-0.18, 0.99, 0.99, 1.12),
        (0.02, 0.991, 0.91, 1.02),
        (0.25, 1, 0.96, 1.14),
        (0.4, 1.05, 0.86, 1.06),
        (0.49, 1.1, 0.47, 0.73),
        (0.52, 1.13, 0.04, 0.04),
    ]
    if cat or sand:
        profile = [
            (a, b, c * (0.74 if a == 0.02 else 1), d * (0.86 if a == 0.02 else 1.1))
            for a, b, c, d in profile
        ]
    if hare or shag:
        profile = [
            (
                a,
                b,
                c * (1.16 if a < 0 else 0.84),
                d * ((1.04 if shag else 1.16) if a < 0 else 0.87),
            )
            for a, b, c, d in profile
        ]
    trunk(m, [(a * length, h * b, c * r, d * r) for a, b, c, d in profile], mat=HAIR)
    # The arched throat and shoulder overlap up to the hinge beneath the jaw.
    start = np.array((0, h - 0.45 * r, 0.31 * length))
    end = np.array((0, y + 0.27 * w, z - 0.16 * w))
    m.bone = "Back"
    m.sweep(
        [
            (
                *(
                    mix(start, end, t)
                    + [0, 0.16 * r * np.sin(pi * t), -0.22 * r * np.sin(pi * t)]
                ),
                r * a,
                r * b,
            )
            for t, a, b in [
                (0, 0.29, 0.26),
                (0.16, 0.77, 0.79),
                (0.41, 0.83, 0.79),
                (0.62, 0.69, 0.74),
                (0.86, 0.51, 0.56),
                (1, 0.08, 0.09),
            ]
        ],
        m.select(18, 12, 8),
        m.select(13, 9, 6),
        axis=(1, 0, 0),
        swatch="fuzz",
        mat=HAIR,
        tint=lambda p, u, v: mix(
            rgb(base),
            rgb(belly),
            fade(p[..., 2] - 0.42 * p[..., 1], -r, r)[..., None] * 0.61,
        ),
        weights=lambda p, u, v: ("Back", "Head", 0.72 * fade(v, 0.47, 0.97)),
    )
    m.group("stride")
    for s in (-1, 1):
        for front in (False, True):
            # The hocks fold towards the tail. Running animals carry the knee forward.
            x = s * r * (0.62 if not front else 0.54)
            b = length * (0.319 if front else -0.342)
            foot = toe if front else heel
            stout = (
                1.21
                if not front and cat
                else 1.03
                if not front and hare
                else 0.82
                if snow or shag
                else 0.94
            )
            hip = np.array([x, h * 1.09, b])
            knee = np.array(
                [x * 1.21, h * 0.59, b + (-0.09 if front else 0.148) * length]
            )
            ankle = np.array(
                [x * 1.28, foot * 0.58, b + (0.012 if front else -0.058) * length]
            )
            joint = mix(knee, ankle, 0.66) + [
                0,
                0,
                (0.041 if front else -0.07) * length,
            ]
            width = foot * (0.43 if goat else 0.53 if snow else 0.49)
            leg = [
                (ankle - [0, 0.24 * foot, 0], 0.56),
                (ankle, 0.87),
                (joint, 0.92),
                (mix(joint, knee, 0.56), 1.06),
                (knee, 1.25 * stout),
                (mix(knee, hip, 0.43), 1.63 * stout),
                (hip, 1.42 * stout),
                (hip + [0, 0.52 * r, 0], 0.1),
            ]
            rows = [(*p, k * width, k * width * 1.19) for p, k in leg]
            color = belly if not shag else dark
            if not goat:
                # Continue the shin down over the instep to a broad, flat sole.
                # The whole pad shares the ankle's weights and surface normals.
                pad = width * (1.45 if snow else 1.18)
                rows[:2] = [
                    (ankle[0], foot * y0, ankle[2] + z0 * foot, pad * rx, foot * rz)
                    for y0, z0, rx, rz in (
                        (0, 0.22, 0.015, 0.012),
                        (0.018, 0.22, 0.72, 0.56),
                        (0.135, 0.24, 0.98, 0.734),
                        (0.315, 0.225, 1.0, 0.72),
                        (0.465, 0.119, 0.88, 0.59),
                        (0.585, 0.026, 0.80, 0.503),
                        (0.735, 0, 0.737, 0.485),
                    )
                ]
            legs(
                m,
                s,
                front,
                hip,
                knee,
                ankle,
                rows,
                (dark if goat else belly, base),
                paw_color=None if goat else color,
            )
            if goat:
                for sign in (-1, 1):
                    a = ankle + [sign * width * 0.46, -0.32 * foot, 0.15 * foot]
                    loft(
                        m,
                        [
                            (
                                *(a + [0, j * foot, (0.32 - j * 0.78) * foot]),
                                width * dx,
                                width * dz,
                            )
                            for j, dx, dz in [
                                (-0.26, 0.03, 0.04),
                                (-0.25, 0.51, 0.99),
                                (-0.14, 0.53, 1.12),
                                (0.14, 0.48, 0.94),
                                (0.34, 0.3, 0.55),
                            ]
                        ],
                        n=(10, 7, 5),
                        k=(8, 6, 4),
                        color=dark,
                        mat=SATIN,
                        swatch="grain",
                    )
            else:
                toe0 = ankle + [0, -0.295 * foot, 0.29 * foot]
                if m.detail:
                    for sign in (-1, 0, 1):
                        t = toe0 + [
                            pad * 0.55 * sign,
                            -0.068 * foot,
                            foot * (0.469 - 0.091 * abs(sign)),
                        ]
                        pebble(
                            m,
                            t,
                            (pad * 0.43, 0.214 * foot, 0.309 * foot),
                            color,
                            HAIR,
                        )
                        if cat and m.near:
                            spike(
                                m,
                                t,
                                t + [0, -1.87, 7.74],
                                1.42,
                                dark,
                                bend=(0, 1.09, 0),
                            )
    m.group("muzzle")
    m.bone = "Head"

    def at(dx, dy, dz):
        return np.array([dx * w, y + dy * w, z + dz * w])

    loft(
        m,
        [
            (*at(0, j, k), a * w, b * w)
            for j, k, a, b in [
                (-0.87, 0.41, 0.03, 0.04),
                (-0.76, 0.27, 0.56, 0.59),
                (-0.5, 0.12, 0.84, 0.85),
                (-0.18, 0.05, 0.99, 0.97),
                (0.16, 0, 1, 1),
                (0.49, -0.07, 0.9, 0.93),
                (0.83, -0.11, 0.63, 0.65),
                (0.99, -0.13, 0.13, 0.22),
                (1, -0.13, 0.0005, 0.0005),
            ]
        ],
        swatch="face",
        mat=HAIR,
        n=(28, 18, 11),
        k=(19, 13, 9),
    )
    # Build the lower jaw separately so it can chew, recoil or open during a warning.
    lip = at(0, -0.31, 0.76) + [0, -0.16 * snout, snout]
    mouth_w = 0.45 * w if goat or shag else 0.55 * w
    bare = goat or shag or snow
    mat = HAIR
    m.bone = "Jaw"
    volume(
        m,
        lip + [0, -0.195 * w, -0.59 * snout],
        (mouth_w * 0.91, 0.212 * w, snout * 0.61 + 0.11 * w),
        belly,
        swatch="fuzz",
        mat=mat,
    )

    # Recess the mouth between the two jaws. On the shorter faces the
    # upper muzzle needs to continue under the nose to meet the lip.
    def lip_line(p, u, v):
        x = p[..., 0] / mouth_w
        p[..., 1] += w * (0.081 * x**2 - 0.014)
        return p

    volume(
        m,
        lip + [0, -0.116 * w, -0.51 * snout],
        (mouth_w * 0.87, 0.05 * w, snout * 0.51 + 0.119 * w),
        dark,
        deform=lip_line if bare else None,
    )
    m.bone = "Head"
    start = at(0, -0.13, 0.55)
    m.sweep(
        [
            (*(mix(start, lip, t)), a * mouth_w, b * w)
            for t, a, b in [
                (0, 0.82, 0.45),
                (0.24, 1.28, 0.43),
                (0.64, 1.11, 0.35),
                (0.89, 1.0, 0.31),
                (1.07 if bare else 1, 0.64 if bare else 0.23, 0.178 if bare else 0.109),
                (1.135 if bare else 1.02, 0.02, 0.018),
            ]
        ],
        m.select(20, 14, 9),
        m.select(14, 9, 6),
        axis=(1, 0, 0),
        mat=mat,
        swatch="fuzz",
        tint=lambda p, u, v: mix(
            rgb(belly), rgb(base), fade(p[..., 1], lip[1], lip[1] + w * 0.36)[..., None]
        ),
    )
    volume(
        m,
        lip + [0, 0.1 * w, (0.08 if bare else 0.01) * w],
        (
            (0.355 if shag else 0.265 if snow else 0.232) * w,
            (0.166 if shag else 0.137) * w,
            0.17 * w,
        ),
        dark if not hare else "a55c53",
        n=15,
        k=9,
        mat=SATIN,
    )
    if hare or sand or cat:
        for s in (-1, 1):
            volume(
                m,
                lip + [s * w * 0.248, -0.031 * w, -0.104 * w],
                (0.31 * w, 0.249 * w, 0.214 * w),
                belly,
                n=14,
                k=8,
                swatch="fuzz",
                mat=HAIR,
            )
            if m.near:
                for j in range(3):
                    a = lip + [s * 0.387 * w, w * 0.064 * (j - 1), 0.018 * w]
                    m.strand(
                        [
                            a,
                            a + [s * w * 0.44, 0.11 * w * (j - 1), 0.1 * w],
                            a
                            + [
                                s * w * (0.86 + 0.12 * j),
                                w * (0.17 * j - 0.24),
                                w * 0.22,
                            ],
                        ],
                        w * 0.012,
                        belly,
                        4,
                        6,
                        [0.6, 1, 0.04],
                    )
    eye_pair(
        m,
        0.709 * w,
        y + 0.172 * w,
        z + 0.706 * w,
        w * (0.167 if predator else 0.195),
        w * (0.122 if predator else 0.157 if goat else 0.208),
        0.754,
        glow=predator,
        slant=0.19 if predator else 0.054,
    )
    for s in (-1, 1):
        if predator:
            spike(
                m,
                at(0.5 * s, 0.26, 0.86),
                at(1.21 * s, 0.54, 0.29),
                w * 0.123,
                dark,
                bend=(0, 0.11 * w, 0.091 * w),
                mat=HAIR,
            )
            spike(
                m,
                lip + [s * 0.35 * w, -0.04 * w, -0.29 * snout],
                lip + [s * 0.39 * w, -0.42 * w, -0.17 * snout],
                0.085 * w,
                belly,
            )
        finish, extent = (
            (1.22, 1.19)
            if snow
            else (1.04, 2.64)
            if hare
            else (1.66, 1.81)
            if sand
            else (1.16, 1.53)
            if cat
            else (1.64, 0.91)
            if goat
            else (1.16, 1.04)
        )
        ear(
            m,
            s,
            at(0.57 * s, 0.56, -0.19),
            at(s * finish, extent, -0.52),
            w * (0.27 if goat else 0.441),
            dark if predator else dorsal,
            accent if not hare and not sand else "dc8e74",
            hare or snow or shag,
        )
        m.bone = "Head"
        if goat:
            horn(m, s, at(s * 0.51, 0.72, -0.02), w, accent, not predator)
        if m.detail and (cat or snow or sand):
            for i in range(3):
                blade(
                    m,
                    at(0.59 * s, 0.16 - 0.18 * i, 0.55),
                    at((1.32 - 0.11 * i) * s, -0.15 - 0.32 * i, -0.22),
                    0.21 * w,
                    (0, w * 0.066, 0),
                    belly if i else dorsal,
                )
    if goat and not predator:
        m.bone = "Jaw"
        for k in (-1, 0, 1):
            spike(
                m,
                lip + [2 * k, -4.1, -8],
                lip + [4 * k, -17 - 2 * abs(k), -15],
                4.31,
                belly,
                bend=(0, -3, 1.3),
                mat=HAIR,
                swatch="fuzz",
            )
    m.group("dorsal")
    m.bone = "Back"
    if name == "shadehorn":
        for i in range(10):
            b = i / 9
            a = (0, h + r * (1 + 0.16 * np.sin(b * 2 * pi)), length * (0.4 - 0.82 * b))
            spike(
                m,
                a,
                np.array(a) + [0, 17 - 7 * b, -15],
                5.81,
                dark if i % 2 else "696979",
                bend=(0, 1, 2.6),
                swatch="stone",
            )
    elif shag:
        rng = np.random.default_rng(3244)
        for i in range(7):
            a = (i - 3) / 3
            for j in range(7):
                if abs(a) > 0.84 and j in (0, 6):
                    continue
                sn = np.sin(a * 1.25)
                cs = np.cos(a * 1.25)
                start = np.array(
                    [
                        r * sn * 0.887,
                        h + cs * r * (0.71 + 0.11 * j / 6),
                        (0.34 - j * 0.11) * length,
                    ]
                )
                end = start + [
                    sn * 9,
                    cs * (13.81 + rng.uniform(1, 7)),
                    rng.uniform(-13, -7),
                ]
                if m.lod < 2 or i % 2 == 0 and j % 2 == 1:
                    spike(
                        m,
                        start,
                        end,
                        5.33,
                        [base, dorsal, accent, "91512a"][(i * 13 + j) % 4],
                        bend=(2 * sn, 2 * cs, 2),
                        mat=HAIR,
                        swatch="fuzz",
                    )
    elif hare:
        for i in range(6):
            p = np.array(
                [2.11 * np.sin(i * 3), h + r * (0.98 + 0.21 * i / 5), 5.0 - i * 3]
            )
            blade(
                m,
                p,
                p + [np.cos(i * 3) * 4, 5, -5],
                2.41,
                (0, 1.5, 0),
                dorsal if i % 2 == 0 else "90aa49",
                normal=(1, 0, 0),
            )
    if sand or cat:
        z0 = -length * 0.434
        sizes = [
            (0, 1, 0.27),
            (0.14, 1.17, 0.34),
            (0.33, 0.83, 0.54),
            (0.57, 0.57, 0.68),
            (0.77, 0.84, 0.57),
            (0.91, 1.24, 0.32),
            (1, 1.52, 0.019),
        ]
        tail(
            m,
            [
                (
                    np.sin(t * 3.7) * r * 0.62,
                    h * b,
                    z0 - t * length * (1 if sand else 0.81),
                    r * c,
                    r * c,
                )
                for t, b, c in sizes
            ],
            lambda p, u, v: mix(
                rgb(base),
                rgb("fff8eb" if sand else dark),
                np.maximum(
                    fade(v, 0.71, 0.75),
                    bell(np.cos(u * 2 * pi), 0, 0.26) * fade(v, 0.07, 0.34)
                    if sand
                    else 0,
                )[..., None],
            ),
        )
    else:
        m.bone = "Tail"
        m.bone_at("Tail", (0, h, -length * 0.43))
        volume(
            m,
            (0, h + 0.37 * r, -length * 0.537),
            (r * 0.32, r * 0.42, r * 0.32),
            belly if not goat else dorsal,
            mat=HAIR,
            swatch="fuzz",
            pitch=0.46,
        )


def horn(m, s, base, w, accent, goat):
    # Cut, blocky horn tips on the Ibex, inward-curving hooks on the Shadehorn.
    shape = (
        [
            (0, 0, 0, 0.32),
            (0.16, 0.31, 0.01, 0.39),
            (0.31, 0.83, -0.34, 0.35),
            (0.37, 1.13, -1, 0.29),
            (0.42, 1.21, -1.64, 0.23),
            (0.49, 1.08, -1.97, 0.195),
            (0.5, 1.07, -2, 0.01),
        ]
        if goat
        else [
            (0, 0, 0, 0.32),
            (0.21, 0.54, -0.09, 0.36),
            (0.49, 1.36, -0.61, 0.263),
            (0.59, 2.1, -0.5, 0.17),
            (0.39, 2.49, 0.16, 0.086),
            (0.09, 2.66, 0.77, 0.012),
        ]
    )

    def square(p, u, v):
        if not goat:
            return p
        x = 2 * pi * u
        r = (np.cos(x) ** 8 + np.sin(x) ** 8) ** (-0.125)
        return (
            p.mean(axis=1, keepdims=True)
            + (p - p.mean(axis=1, keepdims=True)) * r[..., None]
        )

    def paint(p, u, v):
        band = 1 - 0.21 * np.maximum(0, np.cos(2 * pi * v * 10)) ** 3
        return (
            mix(
                rgb("40323a"),
                rgb("dec696" if goat else accent),
                fade(v, 0.06, 1)[..., None],
            )
            * band[..., None]
        )

    m.sweep(
        [(*(base + [s * x * w, y * w, z * w]), r * w, r * w) for x, y, z, r in shape],
        m.select(14, 10, 8),
        m.select(27, 17, 11),
        axis=(1, 0, 0),
        tint=paint,
        deform=square,
        swatch="grain",
        mat=SATIN,
    )


def snail(m):
    m.group("mantle")
    set_head(m, (0, 7, -1), (0, 7, 9), (0, 20, 22), (0, 10, 22))
    trunk(
        m,
        [
            (-26, 1.9, 0.1, 0.1),
            (-19, 2.9, 7, 3),
            (-12, 4, 12, 4),
            (-4, 4, 14, 4),
            (8, 4, 13, 4),
            (16, 3.9, 11, 3.9),
            (24, 3, 6, 3),
            (27, 3.1, 0.1, 0.1),
        ],
        mat=SATIN,
    )
    m.bone = "Head"
    loft(
        m,
        [
            (0, 2, 16, 4, 4),
            (0, 5.5, 12, 9.4, 10),
            (0, 11, 14.3, 7.1, 7),
            (0, 16, 18, 6.8, 7),
            (0, 18, 18, 6.2, 6),
            (0, 21, 18, 0.1, 0.1),
        ],
        weights=lambda p, u, v: ("Head", "Back", fade(v, 0.48, 0.07)),
        swatch="face",
        mat=SATIN,
    )
    for s in (-1, 1):
        a = np.array((s * 6.1, 18, 19))
        m.bone = sides(s) + "Ear"
        m.bone_at(m.bone, a)
        m.strand(
            [a, (s * 7, 21, 20), (s * 10.71, 26.62, 23), (s * 11, 29, 24)],
            1.33,
            "703e8f",
            m.select(12, 8, 6),
            m.select(12, 8, 5),
            [1.31, 1, 0.69, 1.17],
            mat=SATIN,
        )
        volume(m, (s * 11, 29, 24), (2.18, 2.44, 2.44), "9b65c0", mat=GLASS)
        m.bone = "Head"
        spike(m, (s * 4, 12.11, 20), (s * 10.87, 11.71, 26), 1.06, "8a4f95")
    eye_pair(m, 3.51, 16.59, 23.69, 1.65, 1.91, 0.54)
    m.bone = "Back"
    m.group("nacre")
    volume(
        m,
        (0, 21, -5),
        (12.84, 16.5, 18.11),
        "f3dfd8",
        swatch="stone",
        mat=GLASS,
        n=26,
        k=18,
    )
    for s in (-1, 1):
        t = np.linspace(0, 1, 38)
        rad = 14.21 * (1 - t) ** 1.13
        arc = t * 3.77 * pi
        p = [
            (s * (6.32 + 6.18 * t**0.61), 21 - y * np.cos(a), -5 + y * np.sin(a))
            for a, y, t in zip(arc, rad, t)
        ]
        m.sweep(
            [(*a, 4.22 - 3.16 * f, 4.51 - 3.42 * f) for a, f in zip(p, t)],
            m.select(15, 10, 7),
            m.select(49, 32, 23),
            axis=(1, 0, 0),
            tint=lambda p, u, v: mix(
                rgb("fae9c3"),
                rgb("9e91cb"),
                (0.5 - 0.46 * np.cos(2 * pi * u + 7 * v))[..., None],
            ),
            swatch="stone",
            mat=GLASS,
        )
        if m.detail:
            m.strand(
                np.array(p) + np.array([s * (4.22 - 3.16 * t), t * 0, t * 0]).T,
                0.22,
                "ffe5ad",
                5,
                43,
                mat=SATIN,
            )


def crawler(m):
    root = m.name == "rootlurker"
    dorsal, base, cream, accent, dark, *_ = COLORS[m.name]
    set_head(m, (0, 19, 5), (0, 21, 24), (0, 25, 47), (0, 16, 39))
    m.group("underbody")
    trunk(
        m,
        [
            (-49, 12, 0.1, 0.1),
            (-38, 16, 15, 11),
            (-15, 18, 21, 14),
            (6, 21, 23, 15),
            (21, 20, 17, 12),
            (34, 20, 0.21, 0.13),
        ],
        mat=SATIN,
    )
    m.bone = "Head"
    loft(
        m,
        [
            (0, 13, 32, 0.1, 0.1),
            (0, 15, 36, 12, 12),
            (0, 19, 36, 17, 15),
            (0, 25, 35, 16, 14),
            (0, 31, 31, 11, 9),
            (0, 34, 25, 0.1, 0.1),
        ],
        weights=lambda p, u, v: ("Head", "Back", fade(v, 0.48, 0.07)),
        swatch="face",
        mat=SATIN,
    )
    m.bone = "Jaw"
    volume(m, (0, 13, 39), (13.84, 5.11, 13.62), dark, swatch="grain")
    for s in (-1, 1):
        for i in range(3):
            a = (s * (11 - i * 3.9), 13, 45 + i * 1.9)
            spike(
                m,
                a,
                np.array(a) + [s * (3 - i), 7 - i, 9],
                2.26,
                cream,
                bend=(0, -2, 1),
            )
        m.bone = "Head"
    eye_pair(m, 9.19, 24, 46.22, 3.73, 1.63, 0.536, glow=True, slant=0.26)
    for s in (-1, 1):
        m.bone = sides(s) + "Ear"
        m.bone_at(m.bone, (s * 7, 27, 34))
        spike(
            m,
            (s * 5, 27, 36),
            (s * 19, 45, 25),
            5.08,
            accent if root else dorsal,
            bend=(s * 5, 1, 4),
            swatch="grain" if root else "stone",
        )
    m.group("legs")
    for s in (-1, 1):
        for front in (True, False):
            z = 21 if front else -22
            sign = 1 if front else -1
            hip = (s * 14, 19, z)
            knee = (s * 32, 24, z * 1.37)
            ankle = (s * 42, 5, z * 1.55)
            joint = sides(s)
            upper = joint + ("Arm" if front else "Leg")
            lower = joint + ("Hand" if front else "Foot")
            end = joint + ("Wrist" if front else "Ankle")
            for j, p in ((upper, hip), (lower, knee), (end, ankle)):
                m.bone_at(j, p)
            m.bone = upper
            m.sweep(
                [
                    (*hip, 6, 7),
                    (s * 23, 23, z * 1.18, 8, 7),
                    (*knee, 6, 6),
                    (s * 34, 23, z * 1.4, 1.7, 3.3),
                ],
                m.select(14, 9, 7),
                m.select(11, 8, 5),
                axis=(0, 0, 1),
                swatch="grain",
                color=base,
            )
            m.bone = lower
            m.sweep(
                [
                    (*knee, 5.9, 6.42),
                    (s * 36, 20, z * 1.44, 7.55, 6),
                    (s * 39, 10, z * 1.4, 3.7, 4.16),
                    (*ankle, 3.4, 3.51),
                ],
                m.select(13, 10, 6),
                m.select(13, 8, 5),
                axis=(0, 0, 1),
                swatch="grain",
                color="714432" if root else dorsal,
            )
            m.bone = end
            for i in (-1, 0, 1):
                spike(
                    m,
                    ankle,
                    (s * (46 + 3 * i), 0.05, z * 1.57 + 8 * sign - 6 * i),
                    3.27,
                    cream if not root else "5a3425",
                    bend=(s * 3.1, 1, 0),
                    swatch="grain",
                )
    m.bone_at("Tail", (0, 19, -10))
    m.bone_at("Tip", (0, 15, -36))
    m.bone_at("Brush", (0, 14, -50))
    m.bone_at("Trim", (0, 25, 14))
    m.group("overlapping scutes")
    if not root:
        for i in range(4):
            m.bone = "Brush"
            volume(
                m,
                (0, 14 + i * 4, -58 - i * 5),
                (7 - i, 5.14, 6.54),
                ["554d65", "8d6f68"][i % 2],
                n=10,
                k=7,
                swatch="stone",
            )
        spike(m, (0, 24, -73), (0, 36, -81), 3.47, accent, mat=GLOW)
    sections = 6 if root else 10
    for i in range(sections):
        t = i / (sections - 1)
        depth = 23 - t * (67 if root else 91)
        h = 24 - 11 * t * t
        r = (0.87 + 0.24 * np.sin(pi * t)) * (1 - 0.66 * t**4)
        m.bone = (
            "Trim"
            if i == 0
            else "Back"
            if t < 0.41
            else "Tail"
            if t < 0.62
            else "Tip"
            if t < 0.84
            else "Brush"
        )
        material = "grain" if root else "stone"
        for s in (-1, 1):
            v = (s * r * 9, h + r * 6, depth)
            volume(
                m,
                v,
                (r * 15.11, 7.71 * r, 13.42 * r),
                base if i % 2 else dorsal,
                n=14,
                k=9,
                swatch=material,
                rot=-s * 0.46,
                pitch=0.12,
                mat=SATIN,
            )
            if root:
                spike(
                    m,
                    v,
                    np.array(v) + [s * 14, 16 * r, -11],
                    7 * r,
                    "738039" if i % 2 else "67743a",
                    bend=(s * 3, 5, 0),
                    swatch="fuzz",
                    mat=HAIR,
                )
                if m.detail:
                    for j in range(3):
                        blade(
                            m,
                            np.array(v) + [s * j * 3, 5, -3],
                            np.array(v) + [s * (5 + j * 4), 16 - j, -14],
                            3.24,
                            (-s, 3, 1),
                            accent if not j else "819534",
                        )
            else:
                spike(
                    m,
                    v,
                    np.array(v) + [s * 8, 13 * r, -23 * r],
                    8 * r,
                    "656e81" if i % 2 else "4e5369",
                    thickness=0.67,
                    swatch="stone",
                )
        if not root:
            volume(
                m,
                (0, h + 10.67 * r, depth),
                (3.96 * r, 2.34 * r, 6.76 * r),
                accent,
                n=10,
                k=6,
                mat=GLOW,
            )


def build(m):
    if m.name in BUILD:
        ground(m)
    elif m.name == "gloam_snail":
        snail(m)
    elif m.name in ("rootlurker", "slate_rattler"):
        crawler(m)
    else:
        raise ValueError(m.name)
