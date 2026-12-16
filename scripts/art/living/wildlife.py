"""A fish-catching sailbill, a burrowing siftfoot and a highland chimehorn."""

from anatomy import blade, gaze, legs, loft, pebble, trunk
from studio import (
    HAIR,
    METAL,
    SATIN,
    angles,
    bell,
    curve,
    fade,
    mix,
    np,
    pi,
    rgb,
    sides,
    vec,
)


def sailbill(m):
    m.group("keel")
    m.bone_at("Back", (0, 33, 1))
    m.bone_at("Head", (0, 44, 21))
    m.bone_at("Eyes", (0, 59, 36))
    m.bone_at("Jaw", (0, 54, 38))
    m.bone_at("Tail", (0, 36, -23))
    # One continuous feathered surface under the bill, with the ventral
    # half turning up later than the back to create a rounded breast.
    u, v = angles(m.select(30, 20, 12), m.select(27, 18, 11))
    a = 2 * pi * (u - 0.5)
    cap, back, low, front, radius = np.moveaxis(
        curve(
            [
                (38.1, -39, 37.9, -39, 0.1),
                (44, -29, 30, -29, 10.7),
                (47, -17, 23, -17, 15.1),
                (48, -5, 19, -5, 17.8),
                (48, 4, 18.7, 7, 17.66),
                (47.6, 10, 21.3, 17, 15.6),
                (48.7, 13, 27.6, 24, 13.8),
                (51, 14.4, 35, 29, 12.1),
                (54, 15.2, 43, 32.3, 10.74),
                (58, 17, 51, 35.4, 9.57),
                (61, 20, 58, 35, 7.4),
                (62, 24, 61, 31, 2.71),
            ],
            v,
        ),
        -1,
        0,
    )
    t = 0.5 + 0.5 * np.cos(a)
    m.surface(
        vec(-radius * np.sin(a), mix(low, cap, t), mix(front, back, t)),
        closed=True,
        swatch="body",
        mat=SATIN,
        bones=("Back", "Head", fade(v, 0.6, 0.96)),
    )
    m.bone = "Head"
    loft(
        m,
        [
            (0, 46, 26, 3, 5),
            (0, 49, 29, 9, 10),
            (0, 54, 29, 12.1, 14.2),
            (0, 60, 28, 12.4, 14),
            (0, 65, 27, 10, 11),
            (0, 68, 26, 5, 6),
            (0, 69, 26, 0.12, 0.21),
        ],
        mat=SATIN,
        swatch="face",
    )
    m.group("scoop bill")
    for top in (False, True):
        m.bone = "Head" if top else "Jaw"
        u, v = angles(m.select(18, 12, 7), m.select(14, 9, 5))
        a = 2 * pi * u
        w = 8.2 - 3.2 * v + 2.4 * bell(v, 0.78, 0.21)
        r = fade(v, 1, 0.81) ** 0.5 * 0.99 + 0.01
        base = 54.6 - 0.94 * v + 0.4 * np.sin(v * pi)
        h = (4.34 - 3.43 * v + 1.5 * bell(v, 0.9, 0.12)) if top else 2.2 - 1.18 * v
        y = (
            base
            + (0.45 * h * r if top else -0.54 * h * r - 0.04)
            + np.cos(a) * 0.55 * h * r
        )
        z = 36 + v * (24 if top else 23)
        color = mix(rgb("ffcb56" if top else "af482a"), rgb("fa6336"), v[..., None])
        color = mix(color, rgb("462532"), (0.87 * fade(v, 0.78, 0.97))[..., None])
        m.surface(vec(-np.sin(a) * w * r, y, z), color=color, closed=True, mat=SATIN)
    for s in (-1, 1):
        m.bone = "Head"
        if m.detail:
            pebble(m, (s * 3.63, 57.7, 42.7), (1, 0.29, 1.54), "783c29", pitch=0.32)
        gaze(m, s, (s * 9.13, 59, 38.32), 2.91, 3.1, 0.79, rim="102037")
        m.bone = "Head"
        if m.detail:
            m.strand(
                [
                    (s * 10.7, 60, 35),
                    (s * 11.8, 61, 30),
                    (s * 12.1, 61.7, 25),
                    (s * 11.1, 63, 20),
                ],
                0.76,
                "ffca59",
                profile=[0.2, 0.96, 1, 0.03],
            )
            blade(
                m,
                (s * 10, 53, 30),
                (s * 15, 51, 17),
                2.62,
                (s * 1.48, -0.5, 0.41),
                "def5de",
                normal=(s, 0, 0.11),
            )
        m.bone_at(sides(s) + "Ear", (s * 4, 65, 25))
        m.bone = sides(s) + "Ear"
        for i in range(m.select(3, 3, 2)):
            blade(
                m,
                (s * (2 + i * 2), 64, 28 - i),
                (s * (2.5 + i * 5.1), 82 - 4.8 * i, 9 - 3 * i),
                3.1,
                (s * 1.5, 3.68, 1.84),
                ("ffdc59", "ff7945", "f74830")[i],
                normal=(0, 0.24, 1),
            )
        m.group("flight feathers")
        m.bone_at(sides(s) + "Arm", (s * 12.1, 42, 8))
        m.bone = sides(s) + "Arm"
        m.sweep(
            [
                (s * 13, 44, -38, 0.1, 0.1),
                (s * 17, 41, -26, 3.6, 7),
                (s * 17, 36, -9, 6.63, 13),
                (s * 15, 36, 4, 6.19, 11.77),
                (s * 13, 38, 11, 2.7, 6),
                (s * 10, 36, 13, 0.3, 0.12),
            ],
            m.select(14, 9, 6),
            m.select(13, 10, 6),
            axis=(0, 1, 0),
            mat=SATIN,
            swatch="scales",
            color="12577b",
        )
        for i in range(m.select(6, 4, 3)):
            d = i / (m.select(6, 4, 3) - 1)
            blade(
                m,
                (s * 17.5, 30 + d * 14, 1),
                (s * (16 + 2 * d), 30 + d * 17, -35 - d * 7),
                3.41,
                (s * (4.77 - 3 * d), -2.5, 0),
                ("142d55", "165179", "147392", "29b4ab", "9eeed8", "fadd82")[
                    round(d * 5)
                ],
                normal=(s, 0.12, 0.02),
            )
        for i in range(4) if m.detail else (0, 2):
            blade(
                m,
                (s * 16, 36 + i, 10.1),
                (s * 22.8, 27 + i * 5, -16),
                3.85,
                (s * 4.7, 2.47, 1),
                ("f7d481", "4dccc4", "168b9c", "1b5979")[i],
                normal=(s, 0.12, 0.02),
            )
        m.group("webbed feet")
        x = s * 8.36
        legs(
            m,
            s,
            False,
            (x, 28, 0),
            (x, 15, -4),
            (x, 4, 0),
            [
                (x, 2, 0, 1, 1.1),
                (x, 4, 0, 1.52, 1.56),
                (x, 10, -2, 1.22, 1.54),
                (x, 15, -4, 1.89, 1.99),
                (x, 20, -3, 1.6, 1.7),
                (x, 25, -1, 3.56, 4),
                (x, 31, 0, 4.1, 4.8),
                (x, 36, 0, 0.1, 0.1),
            ],
            ("ed873d", "e69b45"),
            swatch="grain",
            mat=SATIN,
        )
        loft(
            m,
            [
                (x, 0.16, 4, 0.1, 0.12),
                (x, 0.28, 4.5, 5.65, 9.86),
                (x, 1, 4.3, 6, 9.7),
                (x, 2.11, 1, 2.84, 4.72),
                (x, 4, 0, 1.3, 1.68),
            ],
            n=(12, 9, 7),
            k=(7, 5, 4),
            color="ef7636",
            swatch="grain",
            deform=lambda p, u, v: p + vec(np.sin(6 * pi * u) * fade(v, 0.64, 0), 0, 0),
        )
        if m.detail:
            for d in range(-1, 2):
                m.strand(
                    [
                        (x, 1.56, -1),
                        (x + d * 3.9, 1.71, 7),
                        (x + d * 6, 0.93, 15 - 4 * d * d),
                    ],
                    0.93,
                    "ffad4d",
                    6,
                    5,
                    [1, 0.75, 0.23],
                )
    m.bone = "Tail"
    for s in range(-2, 3):
        blade(
            m,
            (s * 4, 36, -21),
            (s * 6.66, 48 - 1.3 * s * s, -54 + 3 * s * s),
            4,
            (0, -1.3, 1.5),
            ["ffe6ac", "138597", "16345c"][abs(s)],
            normal=(0, 1, 0),
        )


def siftfoot(m):
    m.group("desert mantle")
    m.bone_at("Back", (0, 22, 0))
    m.bone_at("Head", (0, 28, 16))
    m.bone_at("Jaw", (0, 31, 32))
    m.bone_at("Eyes", (0, 37, 34))
    m.bone_at("Tail", (0, 26, -22))
    trunk(
        m,
        [
            (-27, 22, 0.1, 0.1),
            (-23, 22, 11, 11),
            (-13, 21, 15.2, 16),
            (-3, 22, 14.3, 15.6),
            (10, 24, 12.7, 14),
            (20, 26, 10, 11),
            (23, 28, 0.2, 0.15),
        ],
        mat=HAIR,
    )
    m.bone = "Tail"
    m.sweep(
        [
            (0, 22, -19, 2, 2),
            (1, 26, -25, 6.87, 6.26),
            (1, 30, -28, 6.37, 6.83),
            (1, 36, -29, 3.4, 4.2),
            (0, 39, -30, 0.03, 0.08),
        ],
        m.select(13, 9, 7),
        m.select(12, 8, 5),
        swatch="fuzz",
        color="fff0d5",
        grooves=0.044,
        mat=HAIR,
    )
    m.bone = "Head"
    loft(
        m,
        [
            (0, 24, 22, 2, 5),
            (0, 26, 27, 7, 10),
            (0, 30, 26, 12, 13),
            (0, 34, 25, 13.6, 14.64),
            (0, 39, 24, 12.54, 13.11),
            (0, 44, 23, 9.8, 10.8),
            (0, 47.5, 23, 0.2, 0.27),
        ],
        swatch="face",
        mat=HAIR,
        n=(29, 19, 12),
        k=(23, 15, 10),
    )
    for s in (-1, 1):
        m.bone = "Head"
        m.oval(
            (s * 2.99, 31.8, 37.4),
            (4.52, 3.97, 3.74),
            m.select(14, 9, 6),
            m.select(9, 7, 4),
            color="fff1c9",
            swatch="fuzz",
            mat=HAIR,
        )
        if m.detail:
            for i in range(3):
                m.strand(
                    [
                        (s * 4.31, 31 + i * 1.18, 40.78),
                        (s * 9.6, 30.76 + i * 1.55, 41),
                        (s * 16.5, 29 + i * 2.2, 38),
                    ],
                    0.118,
                    "ffe9cb",
                    4,
                    4,
                    [0.41, 0.89, 0.02],
                )
                pebble(
                    m,
                    (s * (4.1 + 1.11 * (i % 2)), 31 + i, 40.82 - 0.39 * (i % 2)),
                    (0.23, 0.22, 0.21),
                    "955137",
                )
        gaze(m, s, (s * 9.31, 37.25, 34.38), 3.22, 3.43, 0.73, rim="582e2c", slope=0.08)
        m.bone = "Head"
        for i in range(m.select(3, 2, 1)):
            blade(
                m,
                (s * 9.8, 32 - i * 1.21, 26),
                (s * (16.4 - i * 0.67), 35 - 4 * i, 20),
                2.64,
                (s * 1.54, 1, 1.7),
                "ffe2a3" if i else "e09851",
                normal=(s * 0.6, 0, 1),
            )
        m.group("cupped ears")
        root = np.array([s * 6, 41.6, 21])
        m.bone = sides(s) + "Ear"
        m.bone_at(m.bone, root)
        u, v = angles(m.select(20, 14, 9), m.select(18, 12, 8))
        a = (u - 0.5) * 2 * pi
        width = np.maximum(0.04, np.sin(v * pi) ** 0.56 * (4.93 + 1.78 * v))
        x = s * (6 + v * 7.63) + np.sin(a) * width
        y = 41.7 + v * (30.4 if s == 1 else 28.75) + s * width * 0.2 * np.sin(a)
        z = (
            21
            - 9 * v
            + 2.85 * np.sin(v * pi)
            + width * 0.49 * np.cos(a)
            - s * np.sin(a) * width * 0.11
        )
        inside = fade(np.cos(a), 0.37, 0.68) * fade(v, 0.06, 0.25) * fade(v, 0.94, 0.79)
        color = mix(rgb("ecac60"), rgb("56303a"), fade(v, 0.71, 0.94)[..., None])
        color = mix(
            color, rgb("fff1be"), (0.82 * fade(np.cos(a), 0.16, 0.52))[..., None]
        )
        lining = mix(rgb("b4503d"), rgb("fead84"), fade(v, 0.13, 0.69)[..., None])
        m.surface(
            vec(x, y, z - inside * 2.29),
            closed=True,
            swatch="fuzz",
            mat=HAIR,
            color=mix(color, lining, inside[..., None]),
        )
        for front in (False, True):
            m.group("scratchers" if front else "haunch")
            if front:
                x = s * 8.4
                z = 15
                legs(
                    m,
                    s,
                    True,
                    (x, 25, 14),
                    (x, 13, 11),
                    (x, 4, 16),
                    [
                        (x, 2, 16, 1, 2),
                        (x, 5, 15, 2.91, 2.76),
                        (x, 12, 11.7, 3.44, 3.62),
                        (x, 17, 11.1, 4.1, 5.01),
                        (x, 23, 14.2, 4.74, 6),
                        (x, 31, 13, 0.47, 0.18),
                    ],
                    ("995031", "e9a054"),
                )
            else:
                x = s * 12.2
                z = -14
                legs(
                    m,
                    s,
                    False,
                    (x, 22, -12),
                    (x, 11, -19),
                    (x, 4, -14),
                    [
                        (x, 3, -15, 2, 3),
                        (x, 6, -17, 5.27, 6.78),
                        (x, 12, -14, 8.7, 12),
                        (x, 18, -11, 9.11, 13.89),
                        (x * 0.87, 24, -11, 8.5, 12.2),
                        (x * 0.7, 29, -13, 5.73, 9.1),
                        (x * 0.55, 34, -14, 0.43, 0.1),
                    ],
                    ("b76637", "e39a52"),
                )
            w = 3.6 if front else 5
            l = 7 if front else 11
            loft(
                m,
                [
                    (x, 0.15, z + 3, 1, 2),
                    (x, 0.34, z + 4, w, l),
                    (x, 2.28, z + 4, w * 1.05, l),
                    (x, 4.13, z + 2, w * 0.91, l * 0.69),
                    (x, 5.36, z, 1.6, 2.3),
                ],
                n=(10, 8, 6),
                k=(7, 5, 4),
                swatch="fuzz",
                color="a65734" if front else "ffca80",
            )
            if m.detail:
                for j in (-1, 0, 1):
                    dx = x + j * 0.66 * w
                    end = z + 4 + l - j * j
                    m.sweep(
                        [
                            (dx, 1.95, end - 4, 1.33, 1.4),
                            (dx, 2.33, end - 0.8, 1.5, 1.51),
                            (dx, 0.74, end + 1.7, 0.14, 0.1),
                        ],
                        m.select(7, 5),
                        m.select(5, 3),
                        axis=(0, 1, 0),
                        color="653139" if front else "ffefbe",
                    )
    m.bone = "Head"
    loft(
        m,
        [
            (0, 32.3, 40, 0.14, 0.2),
            (0, 33.5, 40.3, 1.56, 1.2),
            (0, 34.7, 40, 2.56, 1.55),
            (0, 35.26, 39.6, 1.31, 0.31),
        ],
        n=(10, 8, 6),
        k=(7, 4, 3),
        mat=SATIN,
        color="503039",
    )
    for i in range(3):
        blade(
            m,
            (i * 2 - 2, 43, 26),
            (i * 3 - 2, 49.9 - abs(1 - i) * 2, 21),
            2,
            (0, 2, 2),
            "ffca74",
        )
    m.bone = "Jaw"
    pebble(m, (0, 29.6, 37.3), (3.54, 1.85, 3.17), "ffe4be")


def chimehorn(m):
    # The sweep of the horns echoes the bent wind bells of the mountain paths.
    m.group("winter coat")
    m.bone_at("Back", (0, 72, 12))
    m.bone_at("Head", (0, 88, 39))
    m.bone_at("Eyes", (0, 110, 63))
    m.bone_at("Jaw", (0, 100, 68))
    m.bone_at("Tail", (0, 84, -39))
    trunk(
        m,
        [
            (-52, 77, 0.21, 0.23),
            (-47, 74, 14, 17),
            (-35, 73, 21, 24),
            (-16, 72, 23, 24.7),
            (4, 72, 22, 27),
            (22, 74, 25, 31),
            (37, 76, 22, 29),
            (45, 76, 14, 22),
            (49, 76, 0.26, 0.24),
        ],
        mat=HAIR,
    )
    m.sweep(
        [
            (0, 80, -38, 2, 4),
            (0, 86, -49, 8, 6),
            (0, 91, -55, 6, 4),
            (0, 97, -55, 0.11, 0.19),
        ],
        m.select(11, 8, 6),
        m.select(10, 7, 5),
        mat=HAIR,
        swatch="fuzz",
        color="f5ebd6",
        bones="Tail",
    )
    loft(
        m,
        [
            (0, 59, 31, 6, 9),
            (0, 72, 33, 21, 19),
            (0, 89, 38, 18.22, 18),
            (0, 97, 45, 14, 15),
            (0, 109, 50, 12, 12),
            (0, 118, 49, 5, 7),
        ],
        swatch="fuzz",
        color="eaf3df",
        mat=HAIR,
        weights=lambda p, u, v: ("Back", "Head", fade(v, 0.32, 0.92)),
    )
    m.group("face")
    m.bone = "Head"
    loft(
        m,
        [
            (0, 87, 68, 2, 3),
            (0, 90, 67, 8.79, 10.67),
            (0, 95, 64, 10.8, 14.77),
            (0, 100, 59, 13.2, 17.27),
            (0, 108, 54, 16.1, 17.7),
            (0, 114, 52, 15.1, 16.78),
            (0, 121, 50, 10.45, 11.2),
            (0, 124, 49, 0.26, 0.31),
        ],
        n=(27, 19, 12),
        k=(22, 14, 9),
        swatch="face",
        mat=HAIR,
    )
    loft(
        m,
        [
            (0, 90, 73, 0.48, 1),
            (0, 93.86, 76, 6.4, 4.52),
            (0, 96, 76, 7.55, 4.87),
            (0, 98.6, 74, 4.97, 2.66),
        ],
        n=(15, 9, 6),
        k=(8, 6, 4),
        color="424056",
        mat=SATIN,
    )
    m.bone = "Jaw"
    m.oval(
        (0, 90.22, 70),
        (8.43, 4.17, 8.47),
        m.select(16, 9, 6),
        m.select(8, 5, 4),
        swatch="fuzz",
        color="fff7e4",
    )
    for s in (-1, 1):
        if m.detail:
            m.strand(
                [(0, 91, 78.72), (s * 6, 91.4, 76), (s * 9.9, 93.4, 70)],
                0.49,
                "403446",
                6,
                5,
                [0.79, 1, 0.25],
            )
        blade(
            m,
            (s * 4, 90, 69),
            (s * 4, 71, 66),
            4.8,
            (s * 1.4, -1, 2.3),
            "e9ecda",
            depth=0.68,
        )
        m.bone = "Head"
        if m.detail:
            pebble(
                m, (s * 4.16, 95.39, 79.91), (1.54, 0.96, 0.66), "171a31", rot=-s * 0.43
            )
        gaze(
            m, s, (s * 11.53, 109.27, 66.43), 3.4, 2.75, 0.69, slope=0.16, rim="151d37"
        )
        m.bone = "Head"
        if m.detail:
            m.sweep(
                [
                    (s * 7.88, 111.89, 68.21, 0.17, 0.1),
                    (s * 12.2, 114, 65.41, 1.26, 1.41),
                    (s * 15.6, 115.15, 56, 0.05, 0.04),
                ],
                8,
                7,
                swatch="fuzz",
                color="faf1cf",
            )
        m.bone_at(sides(s) + "Ear", (s * 13, 113, 49))
        m.bone = sides(s) + "Ear"
        blade(
            m,
            (s * 10, 111, 50),
            (s * 36, 121, 41),
            6.4,
            (s * 0.9, 2, 1.72),
            "bacfd2",
            depth=0.47,
        )
        if m.detail:
            blade(
                m,
                (s * 15, 113, 52.3),
                (s * 33, 120.4, 43.81),
                3.86,
                (0, 2.1, 1.89),
                "546885",
                depth=0.35,
            )
        m.bone = "Head"
        m.group("resonant horn")
        controls = [
            (s * 8, 114, 48, 5, 7),
            (s * 9, 123, 51, 7.74, 8.3),
            (s * 14.8, 138, 55, 6.72, 7.08),
            (s * 21, 151, 49, 5.34, 6.4),
            (s * 23, 157, 36, 4.68, 5.34),
            (s * 23, 155, 21, 3.56, 3.94),
            (s * 20, 146, 11, 2.2, 2.4),
            (s * 16, 140, 9, 0.12, 0.11),
        ]

        def rib(p, u, v):
            return (
                mix(rgb("835135"), rgb("ffe8a6"), fade(v, 0.09, 0.78)[..., None])
                * (0.96 - 0.15 * bell((v * 13) % 1, 0.5, 0.24))[..., None]
            )

        m.sweep(
            controls,
            m.select(15, 10, 7),
            m.select(33, 21, 13),
            tint=rib,
            swatch="grain",
            mat=SATIN,
            grooves=0.043,
        )
        for i in [1, 2, 4, 5] if m.near else [1, 4] if m.detail else [1]:
            a, b, c = np.array(controls[i - 1 : i + 2])
            axis = (c - a) * 0.048
            thick = np.array([0, 0, 0, 0.68, 0.68])
            m.sweep(
                [b - axis, b - axis * 0.71 + thick, b + 0.61 * axis + thick, b + axis],
                m.select(12, 9, 6),
                3,
                mat=METAL,
                color="efae47" if i in [1, 5] else "905a39",
            )
        if m.detail:
            m.strand(
                [(s * 23, 155, 21), (s * 23, 147, 21), (s * 23.5, 143, 21)],
                0.56,
                "9b4b23",
                6,
                5,
            )
            pebble(m, (s * 23.5, 142, 21), (2.96, 3.5, 3), "ffc962", METAL)
            m.strand([(s * 23.5, 140, 23.74), (s * 23.5, 142, 24.05)], 0.43, "633a38")
        # A layered winter ruff following the shoulder rather than the jaw.
        m.bone = "Back"
        for i in range(m.select(6, 4, 2)):
            f = i / (m.select(6, 4, 2) - 1)
            blade(
                m,
                (s * (13 - 11 * f), 94, 37 + 8 * f),
                (s * (23 - 17 * f), 64 - 19 * f, 39 + 17 * f),
                6.7,
                (s * 3, 1, 9.6),
                ("aed0d0", "d2e5db", "fff8da")[round(2 * f)],
                depth=0.57,
            )
        for fore in (False, True):
            m.group("split hoof")
            x = s * (14.21 if fore else 13.6)
            z = 30 if fore else -34
            bend = -5.7 if fore else -9.25
            legs(
                m,
                s,
                fore,
                (x, 74, z),
                (x, 32, z + bend),
                (x, 8, z),
                [
                    (x, 4, z, 1, 1),
                    (x, 8, z, 4, 5),
                    (x, 17, z - 1, 4.1, 4.36),
                    (x, 31, z + bend, 5.16, 5.2),
                    (x, 39, z + bend * 0.6, 5.56, 6.68),
                    (x, 50, z + (3 if fore else 9), 7.86, 10.1),
                    (x, 63, z + 2, 10.61, 14.49),
                    (x * 0.93, 77, z, 10.97, 14.21),
                    (x * 0.71, 87, z - 1, 7.34, 8.13),
                    (x * 0.57, 93, z, 0.19, 0.12),
                ],
                ("354163", "dce9db"),
            )
            for d in [-1, 1] if m.detail else [0]:
                xh = x + d * 2.39
                w = 2.74 if d else 5
                loft(
                    m,
                    [
                        (xh, 0.21, z + 2, w * 0.56, 4.2),
                        (xh, 0.55, z + 2.9, w, 7.15),
                        (xh, 3, z + 2.5, w, 7),
                        (xh, 7.54, z, w * 0.91, 5.06),
                        (x + d, 9.73, z, w * 0.82, 3.46),
                    ],
                    n=(9, 7, 6),
                    k=(6, 4, 3),
                    mat=SATIN,
                    color="34324a",
                    swatch="grain",
                )
    m.bone = "Head"
    for i in [-1, 0, 1]:
        blade(
            m,
            (i * 4, 117, 53),
            (i * 6, 128 - 3 * abs(i), 42),
            5.23,
            (0, 4, 1.3),
            "eef6ea",
            depth=0.69,
        )


def build(m):
    {"sailbill": sailbill, "siftfoot": siftfoot, "chimehorn": chimehorn}[m.name](m)
