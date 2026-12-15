"""Dark-adapted field creatures. Each warning has its own articulated silhouette."""

from anatomy import blade, gaze, legs, loft, pebble, trunk
from studio import (
    GLASS,
    GLOW,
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
    unit,
    vec,
)


def fan(m, s):
    # Each fan opens as a unit. Sew curved membranes between the seven
    # luminous ribs, leaving a wavy scalloped edge over the shoulder.
    m.group("signal frill")
    m.bone = sides(s) + "Ear"
    m.bone_at(m.bone, (s * 14, 48, 20))
    count = m.select(7, 6, 5)
    u, v = angles((count - 1) * m.select(6, 4, 2), m.select(8, 5, 3))

    def point(t, k, d=0):
        phi = (t - 0.46) * 2.56
        lobe = np.sin(pi * (count - 1) * t) ** 2
        radius = 5 + k * (37 + 7 * bell(t, 0.62, 0.29) - 6.15 * k * lobe)
        return vec(
            s * (14 + radius * np.cos(phi)),
            48 + radius * np.sin(phi),
            20 - 9 * k + 5.5 * np.sin(phi) + 4.7 * np.sin(k * pi) - 2 * lobe * k + d,
        )

    c = mix(rgb("671b3b"), rgb("fd633b"), fade(v, 0.04, 0.79)[..., None])
    c = mix(
        c,
        rgb("ffde68"),
        (fade(v, 0.72, 1) * (0.84 + 0.12 * np.cos(2 * pi * (count - 1) * u)))[
            ..., None
        ],
    )
    c = mix(c, rgb("76293d"), (0.77 * bell(v, 0.74, 0.03))[..., None])
    for d in [-1, 1]:
        m.surface(
            point(u, v, d * 0.41),
            color=c if d > 0 else 0.85 * c,
            mat=SATIN,
            swatch="plume",
            outward=(0, 0, d),
        )
    for t in np.linspace(0, 1, count):
        path = point(t, np.linspace(0, 1, 5))
        m.strand(
            path,
            2.46,
            "ffad3d",
            m.select(7, 5, 4),
            m.select(6, 4, 3),
            [1, 0.94, 0.71, 0.49, 0.07],
            mat=SATIN,
        )
        if m.detail:
            pebble(m, path[-1], (1.33, 1.33, 1.34), "ffcc56", GLOW)
    if m.detail:
        for i in range(count - 1):
            x = (i + 0.5) / (count - 1)
            p = point(x, 0.64, 1.27)
            pebble(m, p, (2.3, 2.26, 0.71), "5e2341")
            pebble(m, p + [0, 0, 0.61], (1.26, 1.26, 0.48), "ffe483", GLOW)


def reedcaller(m):
    m.group("spotted mantle")
    m.bone_at("Back", (0, 31, 6))
    m.bone_at("Head", (0, 40, 20))
    m.bone_at("Eyes", (0, 63, 48))
    m.bone_at("Jaw", (0, 42, 30))
    m.bone_at("Trim", (0, 38, 27))
    trunk(
        m,
        [
            (-44, 24, 0.24, 0.31),
            (-38, 24, 15, 11),
            (-27, 26, 23, 17),
            (-11, 30, 27, 20),
            (9, 32, 25, 22),
            (22, 35, 18, 15),
            (31, 37, 0.4, 0.3),
        ],
        mat=SATIN,
    )
    m.group("inflating throat")
    m.bone = "Trim"
    loft(
        m,
        [
            (0, 17, 30, 0.2, 0.24),
            (0, 21, 32, 10, 10),
            (0, 31, 34, 16.46, 15.32),
            (0, 39, 32, 15, 14),
            (0, 44, 30, 11, 12),
        ],
        swatch="grain",
        mat=SATIN,
        tint=lambda p, u, v: mix(
            rgb("f67438"),
            rgb("ffde69"),
            (bell(v, 0.47, 0.26) * bell(u, 0.5, 0.21))[..., None],
        ),
    )
    m.bone = "Jaw"
    loft(
        m,
        [
            (0, 31, 35, 3, 6),
            (0, 34, 37, 13, 10),
            (0, 39, 38, 21, 16.56),
            (0, 43.5, 37, 24, 20),
            (0, 45, 37, 22, 17.57),
        ],
        color="9ccd84",
        mat=SATIN,
        swatch="scales",
    )
    m.bone = "Head"
    loft(
        m,
        [
            (0, 42, 35, 12, 12),
            (0, 43.4, 36, 23, 21.51),
            (0, 47, 36, 25.3, 23.21),
            (0, 53.55, 34, 24.1, 21.45),
            (0, 59, 32, 20, 16),
            (0, 61.5, 30, 13, 14),
            (0, 63, 28, 0.21, 0.36),
        ],
        swatch="face",
        mat=SATIN,
        deform=lambda p, u, v: (
            p + vec(0, 3.1 * bell(u, 0.5, 0.17) * fade(v, 0.41, 0.19), 0)
        ),
    )
    for s in (-1, 1):
        m.bone = "Head"
        m.oval(
            (s * 13.71, 61.1, 40.3),
            (10.8, 12.83, 11.13),
            m.select(17, 12, 7),
            m.select(12, 7, 5),
            color="207c75",
            swatch="scales",
            mat=SATIN,
            rot=-s * 0.29,
        )
        m.strand(
            [
                (0, 45, 57.53),
                (s * 10, 44.4, 55.8),
                (s * 19, 43.44, 49.45),
                (s * 24, 44.6, 40),
                (s * 23.61, 47, 32),
            ],
            1.13,
            "1c243c",
            m.select(7, 5, 4),
            m.select(12, 8, 5),
            [0.83, 1, 1.21, 0.82, 0.02],
        )
        if m.detail:
            m.strand(
                [
                    (s * 11, 51, 54.07),
                    (s * 18, 50, 51.21),
                    (s * 23, 51.98, 42.26),
                    (s * 25, 53, 32),
                ],
                0.83,
                "f6b947",
                6,
                9,
                [0.03, 0.87, 1, 0.17],
            )
            pebble(
                m, (s * 5.23, 51.61, 56.75), (1.27, 0.78, 0.79), "222b38", rot=s * 0.44
            )
        gaze(
            m,
            s,
            (s * 16.37, 63, 50.98),
            7.27,
            7.11,
            0.41,
            glow=True,
            rim="0e2734",
            slope=-0.1,
            lash=False,
        )
        m.bone = "Head"
        m.sweep(
            [
                (s * 6.91, 61, 47, 0.2, 0.18),
                (s * 8, 69, 46, 2.51, 2.81),
                (s * 15, 72, 41, 4.24, 4.1),
                (s * 22, 69, 33, 4.11, 3.15),
                (s * 24.4, 76, 27, 0.33, 0.1),
            ],
            m.select(10, 7, 5),
            m.select(11, 7, 4),
            color="47b69a",
            swatch="scales",
            mat=SATIN,
        )
        fan(m, s)
        m.group("webbed hands")
        for front in (False, True):
            if front:
                x = s * 25
                z = 31
                legs(
                    m,
                    s,
                    True,
                    (s * 18, 36, 15),
                    (s * 28, 18, 10),
                    (x, 4, z),
                    [
                        (x, 2, z, 2, 3),
                        (x, 5, z, 5.24, 6.24),
                        (s * 26, 12, 22, 6, 8.5),
                        (s * 27, 17, 12, 7.2, 8.9),
                        (s * 25, 23, 10, 7.8, 8.31),
                        (s * 20, 32, 15, 7, 10),
                        (s * 14, 40, 16, 2, 3),
                    ],
                    ("235766", "45ae84"),
                    mat=SATIN,
                    swatch="scales",
                )
            else:
                x = s * 26
                z = -13
                legs(
                    m,
                    s,
                    False,
                    (s * 18, 31, -22),
                    (s * 28, 12, -36),
                    (x, 4, z),
                    [
                        (x, 3, z, 3.8, 5),
                        (x, 6, -25, 7.6, 17.36),
                        (s * 28, 10, -35, 8, 13),
                        (s * 26, 15, -26, 12.56, 21.68),
                        (s * 25, 24, -16, 14.31, 20.32),
                        (s * 23, 33, -9, 12.2, 15.56),
                        (s * 19, 41, -7, 5, 6),
                        (s * 16, 42, -7, 0.3, 0.3),
                    ],
                    ("1d4d5a", "2c947f"),
                    mat=SATIN,
                    swatch="scales",
                )
            loft(
                m,
                [
                    (x, 0.22, z + 4, 0.1, 0.1),
                    (x, 1, z + 5, 8, 8),
                    (x, 3, z + 4, 8.5, 9),
                    (x, 6, z, 4.32, 5),
                ],
                n=(11, 8, 6),
                k=(6, 4, 3),
                swatch="scales",
                color="1d6361",
            )
            for d in (-1, 0, 1):
                tip = (x + 9 * d, 1.73, z + 19 - 3 * d * d)
                m.strand(
                    [(x + d * 4, 3, z + 5), (x + d * 7.26, 2.7, z + 10), tip],
                    2.33,
                    "368e72",
                    m.select(7, 5, 4),
                    m.select(5, 3, 2),
                    [1, 0.82, 0.55],
                )
                pebble(m, tip, (2.57, 1.52, 2.99), "f49444")


def dunewheel(m):
    # Overlapping bands roll around a common transverse axis. The brow,
    # tail and forefeet can all tuck in below the overhanging shell.
    m.group("undercoat")
    m.bone_at("Back", (0, 48, 0))
    m.bone_at("Head", (0, 51, 32))
    m.bone_at("Jaw", (0, 41, 56))
    m.bone_at("Eyes", (0, 54, 65))
    m.bone_at("Tail", (0, 49, -35))
    m.bone_at("Tip", (0, 34, -54))
    m.bone_at("Brush", (0, 26, -58))
    trunk(
        m,
        [
            (-48, 45, 1, 1),
            (-38, 48, 21, 22),
            (-21, 49, 30, 31),
            (0, 48, 31, 32),
            (26, 47, 26, 28),
            (45, 48, 16, 17),
            (52, 45, 1, 1),
        ],
        mat=SATIN,
    )
    m.group("kiln plates")
    for j in range(-3, 4):
        # Polar strips in elevation. A flatter profile under the rim keeps
        # the feet clear while the dorsal surfaces form the rolling tread.
        phi = j * 0.359
        u, v = angles(m.select(22, 16, 10), m.select(12, 8, 5))
        a = (u - 0.5) * 3.57
        side = np.cos(a)
        rad = 31 + side * 18 + 4.35 * (np.sin(pi * v) ** 0.7) + 1.64 * np.cos(a * 6)
        p = phi + (v - 0.5) * 0.471 + 0.061 * np.cos(a * 4)
        w = 35.66 - 1.34 * j * j + 3.36 * np.sin(v * pi)
        x = w * np.sin(a) * (0.95 + 0.07 * fade(side, -0.16, 0.2))
        y = 51 + rad * np.cos(p) + 4.4 * side
        z = rad * np.sin(p)
        edge = fade(v, 0.83, 1) + 0.75 * fade(side, 0.15, -0.2)
        col = mix(rgb("a83e24" if j % 2 else "cc5925"), rgb("ffbe54"), edge[..., None])
        col = mix(col, rgb("4a2332"), (0.8 * fade(v, 0.27, 0))[..., None])
        col = mix(col, rgb("fdb656"), (0.74 * bell(v, 0.72, 0.064))[..., None])
        col = mix(col, rgb("4e2333"), (0.92 * bell(side, 0.17, 0.11))[..., None])
        # Plate cross-section arches over the upper half of the body.
        y -= np.maximum(0, 1 - side) * 22
        pts = vec(x, y, z)
        m.surface(pts, swatch="stone", color=col, mat=SATIN, flip=True)
        inset = pts.copy()
        inset[..., 0] *= 0.86
        inset[..., 1] = 51 + (y - 51) * 0.84
        inset[..., 2] = z * 0.8
        for rim, inner, flip in (
            (pts[0], inset[0], False),
            (pts[-1], inset[-1], True),
            (pts[:, 0], inset[:, 0], True),
            (pts[:, -1], inset[:, -1], False),
        ):
            m.surface(np.stack([rim, inner]), color="662a28", swatch="grain", flip=flip)
        m.surface(inset, color="502932")
        mid = (0, 51 + 50 * np.cos(phi), 50 * np.sin(phi))
        tip = (0, 51 + 70 * np.cos(phi - 0.107), 70 * np.sin(phi - 0.107))
        blade(
            m,
            mid,
            tip,
            7.15,
            (0, 1, 1.28),
            "ffbc4d",
            mat=SATIN,
            normal=(0, -np.sin(phi), np.cos(phi)),
            depth=0.59,
            swatch="grain",
        )
    m.bone = "Tail"
    for j in range(4):
        y = 45 - j * 7.46
        z = -46 - j * 3.36
        m.sweep(
            [
                (0, y + 9, z + 7, 7, 7),
                (0, y, z, 13 - j * 1.77, 11 - j * 1.29),
                (0, y - 9, z - 4, 6 - j * 1.61, 5 - j),
            ],
            m.select(13, 9, 6),
            m.select(6, 5, 3),
            swatch="grain",
            color="ac482e" if j % 2 else "d46a35",
            bones=("Tail", "Tip", "Brush", "Brush")[j],
        )
    m.bone = "Head"
    loft(
        m,
        [
            (0, 32, 56, 0.1, 0.11),
            (0, 35, 56, 10, 14),
            (0, 40, 58, 15, 18),
            (0, 47, 54, 21, 20),
            (0, 55, 50, 22, 19),
            (0, 62, 46, 20, 19),
            (0, 68, 44, 13, 13),
            (0, 71, 41, 2, 3),
        ],
        swatch="face",
        mat=SATIN,
    )
    loft(
        m,
        [
            (0, 36, 69, 3, 4),
            (0, 39, 73, 8, 6),
            (0, 44, 74, 8.7, 5.6),
            (0, 47, 73, 5, 4),
        ],
        n=(14, 10, 7),
        k=(8, 5, 3),
        color="532736",
        mat=SATIN,
    )
    for s in (-1, 1):
        m.bone = "Head"
        if m.detail:
            pebble(m, (s * 4.54, 43, 78.84), (2.23, 1.56, 0.87), "1c1722", rot=s * 0.29)
        m.bone_at(sides(s) + "Ear", (s * 16, 56, 45))
        blade(
            m,
            (s * 16, 52, 46),
            (s * 28, 64, 37),
            6.26,
            (s * 2, 3, 4),
            "a64a3a",
            bones=sides(s) + "Ear",
            depth=0.46,
        )
        gaze(
            m,
            s,
            (s * 13.78, 51.74, 66.52),
            5.31,
            3.29,
            0.54,
            glow=True,
            rim="29182b",
            slope=0.28,
        )
        m.bone = "Head"
        m.sweep(
            [
                (s * 3, 54.64, 70.2, 0.2, 0.1),
                (s * 9.9, 57.83, 67.3, 2.53, 3.08),
                (s * 17, 60.91, 59.87, 3.81, 4.65),
                (s * 20, 63, 49, 0.36, 0.61),
            ],
            m.select(12, 8, 5),
            m.select(9, 6, 4),
            color="e48836",
            swatch="stone",
        )
        m.strand(
            [(s * 0.1, 37, 74.64), (s * 9, 37.6, 69.6), (s * 16, 41.1, 57.41)],
            0.73,
            "401f2a",
            5,
            5,
            [1, 0.8, 0.22],
        )
        for front in (False, True):
            x = s * 20
            z = 21 if front else -23
            legs(
                m,
                s,
                front,
                (x, 43, z),
                (x, 22, z - 7),
                (x, 6, z),
                [
                    (x, 3, z, 4, 6),
                    (x, 8, z, 7.43, 8.63),
                    (x, 19, z - 6, 6.4, 8.8),
                    (x, 27, z - 7, 9.73, 10.78),
                    (x, 35, z - 2, 12.11, 13.19),
                    (x * 0.85, 46, z, 10.61, 11.7),
                    (x * 0.67, 56, z, 1, 2),
                ],
                ("532936", "a4512b"),
                swatch="scales",
                mat=SATIN,
            )
            loft(
                m,
                [
                    (x, 0, z + 4, 0.13, 0.17),
                    (x, 0.28, z + 4, 7.66, 11),
                    (x, 1, z + 5, 9, 12),
                    (x, 5, z + 4, 9, 12),
                    (x, 9, z, 7, 8),
                    (x, 11, z, 5, 6),
                ],
                n=(12, 8, 7),
                k=(6, 4, 3),
                swatch="grain",
                color="6d3431",
            )
            for d in (-1, 0, 1):
                dx = x + d * 5
                m.sweep(
                    [
                        (dx, 5, z + 8, 2.28, 2.9),
                        (dx, 4.2, z + 14 - d * d * 2, 2.48, 2.91),
                        (dx, 1.28, z + 21 - d * d * 2, 0.15, 0.18),
                    ],
                    m.select(8, 6, 4),
                    m.select(6, 4, 2),
                    color="ffd18c",
                    axis=(0, 1, 0),
                    mat=SATIN,
                )


def hollowbell(m):
    m.group("porcelain resonator")
    m.bone = "Back"
    m.bone_at("Back", (0, 75, 0))
    m.bone_at("Head", (0, 87, 0))
    m.bone_at("Eyes", (0, 114, 26))
    m.bone_at("Trim", (0, 74, 0))
    m.bone_at("Jaw", (0, 70, 0))
    # The silhouette is a cast bell with a fluted lip. All rings are
    # sampled from the same profile so the gilding hugs the scallops.
    profile = [
        (74, 45),
        (77, 45),
        (82, 41),
        (89, 36),
        (102, 31),
        (117, 26),
        (133, 21),
        (145, 14),
        (150, 6),
        (151, 0.1),
    ]

    def wall(y, r, a):
        fluting = np.cos(a * 10)
        rho = r * (1 - 0.024 * fluting)
        return vec(
            rho * np.sin(a), y + fade(y, 102, 73) * 1.07 * fluting, rho * np.cos(a)
        )

    u, v = angles(m.select(60, 40, 20), m.select(24, 15, 10))
    h, r = np.moveaxis(curve(profile, v), -1, 0)
    phi = 2 * pi * (u - 0.5)
    tint = mix(rgb("aec4dd"), rgb("f7f2dc"), fade(v, 0.38, 0.88)[..., None])
    tint = mix(
        tint, rgb("385b7c"), (0.55 * bell(phi, 0, 0.41) * bell(h, 117, 26))[..., None]
    )
    m.surface(wall(h, r, phi), color=tint, swatch="stone", closed=True, mat=SATIN)

    def course(low, high, radius, shade, mat, band=False):
        u, v = angles(m.select(60, 40, 20), m.select(5, 4, 3) if band else 3)
        t = mix(low, high, v)
        w = radius * (0.944 + 0.056 * fade(v, 0, 0.2) * fade(v, 1, 0.78))
        m.surface(
            wall(t, w, 2 * pi * (u - 0.5)),
            swatch="band" if band else "plain",
            color=shade,
            mat=mat,
            closed=True,
        )

    course(69, 78, 47.1, "1e2d49", METAL)
    course(71.5, 74, 47.63, "edaf5b", METAL)
    course(76.9, 82, 46.1, "65edd4", GLOW)
    course(80.9, 93, 43.33, "ffffff", SATIN, True)
    course(81, 84, 44.76, "294665", METAL)
    course(90, 93, 43.61, "ba874a", METAL)
    course(141, 145, 17.6, "476985", METAL)
    course(143, 147, 16.06, "ffc266", METAL)
    # Inside dome and the old brass clapper, visible from the cellar floor.
    loft(
        m,
        [
            (0, 69, 0, 44.6, 44.6),
            (0, 72, 0, 44.8, 44.8),
            (0, 82, 0, 34, 34),
            (0, 108, 0, 0.1, 0.1),
        ],
        n=(35, 20, 12),
        k=(7, 5, 3),
        swatch="stone",
        color="27354a",
        flip=True,
    )
    m.bone = "Trim"
    loft(
        m,
        [
            (0, 29, 1, 1, 1),
            (0, 36, 0, 7, 7),
            (0, 44, 0, 9.87, 9.87),
            (0, 51, 0, 6.2, 6.2),
            (0, 55, 0, 2.2, 2.2),
            (0, 96, 0, 2.44, 2.44),
        ],
        n=(13, 10, 7),
        k=(15, 10, 7),
        mat=METAL,
        color="f8af4d",
        swatch="grain",
    )
    pebble(m, (0, 42, 0), (10.1, 1.65, 10.1), "67f9e6", GLOW)
    m.bone = "Back"
    # Crown loop above the cast shell.
    theta = np.linspace(0, 2 * pi, m.select(17, 12, 9))
    m.strand(
        vec(8 * np.cos(theta), 157 + 8 * np.sin(theta), 0),
        2.92,
        "c88d48",
        m.select(8, 6, 5),
        len(theta) - 1,
        mat=METAL,
    )
    m.group("sound ports")
    for s in (-1, 1):
        m.bone = sides(s) + "Ear"
        m.bone_at(m.bone, (s * 18, 130, 0))
        blade(
            m,
            (s * 17, 121, 1),
            (s * 35, 156, -5),
            5,
            (s * 3, -1, 0),
            "416080",
            mat=METAL,
            depth=0.63,
            swatch="stone",
        )
        blade(
            m,
            (s * 20.8, 127, 2.83),
            (s * 32.3, 151, -0.61),
            2.55,
            (s * 3, -2, 0),
            "55f5dc",
            mat=GLOW,
        )
    m.bone = "Head"
    for i in range(6):
        a = i * pi / 3

        def aperture(width, height, push, shade, mat, bone, a=a, **kw):
            u, v = angles(m.select(16, 10, 7), m.select(7, 5, 4))
            k = 1 - 0.994 * v
            x = np.cos(u * 2 * pi) * width * k
            y = 114 + np.sin(2 * pi * u) * height * k
            r = (
                27.6
                - 0.338 * (y - 114)
                + 0.0032 * (y - 114) ** 2
                + push
                + 0.97 * (1 - k * k)
            )
            a1 = a + x / r
            m.surface(
                vec(r * np.sin(a1), y, r * np.cos(a1)),
                closed=True,
                color=shade,
                mat=mat,
                bones=bone,
                outward=(np.sin(a), 0, np.cos(a)),
                **kw,
            )

        if i != 0:
            if m.detail:
                aperture(5, 12, 0.93, "324263", METAL, "Head")
            aperture(2, 9, 1.18, "73fff3", GLOW, "Head")
        else:
            aperture(12.3, 22.94, 1.51, "c89354", METAL, "Head")
            aperture(10.84, 21.53, 2.33, "1c2f49", METAL, "Head")
            aperture(6.91, 16.77, 3.22, "66f0db", GLOW, "Eyes")
            aperture(2.09, 11.4, 3.49, "193358", GLASS, "Eyes")
    m.group("tripod")
    for j in range(3):
        a = (2 * j + 1) * pi / 3

        def at(r, y, w, d, a=a):
            return (r * np.sin(a), y, r * np.cos(a), w, d)

        upper, lower, foot = [
            ("LeftArm", "LeftHand", "LeftWrist"),
            ("LeftLeg", "LeftFoot", "LeftAnkle"),
            ("RightArm", "RightHand", "RightWrist"),
        ][j]
        m.bone_at(upper, at(26, 72, 1, 1)[:3])
        m.bone_at(lower, at(56, 48, 1, 1)[:3])
        m.bone_at(foot, at(45, 4, 1, 1)[:3])
        m.bone = upper
        m.sweep(
            [
                at(25, 80, 5, 6),
                at(32, 65, 5, 5),
                at(45, 56, 8, 8),
                at(55, 48, 5.22, 5.22),
            ],
            m.select(12, 8, 6),
            m.select(8, 5, 4),
            axis=(np.cos(a), 0, -np.sin(a)),
            color="426480",
            swatch="stone",
            mat=METAL,
        )
        m.bone = lower
        pebble(m, at(56, 48, 0, 0)[:3], (8.54, 8.54, 8.54), "54efe3", GLOW)
        for start, end, color in ((42, 37, "dfa95e"), (39, 1, "afcfe5")):
            if start == 42:
                rows = [at(56, 44, 8, 8), at(56, 42, 10, 10), at(56, end, 8, 8)]
            else:
                rows = [
                    at(56, 41, 8, 7),
                    at(56, 31, 8, 7),
                    at(50, 14, 5, 4),
                    at(44, end, 1, 1),
                ]
            m.sweep(
                rows,
                m.select(10, 8, 6),
                m.select(7, 5, 3),
                axis=(np.cos(a), 0, -np.sin(a)),
                swatch="stone",
                color=color,
                mat=METAL,
            )
        pebble(m, at(44, 1, 0, 0)[:3], (1.8, 1.7, 1.8), "294064", METAL)


def cairn(m, center, radii, paint, lean=0, yaw=0, *, shade=SATIN, cut=1):
    # Chamfered blocks from the same slate formation. The narrow bevel at
    # each end catches light when the guardian turns about the spine.
    from studio import tilt

    u, v = angles(m.select(12, 8, 6), m.select(7, 5, 4))
    a = 2 * pi * (u - 0.5) + 0.24
    y = np.interp(v, [0, 0.19, 0.34, 0.72, 0.865, 1], [-1, -0.96, -0.62, 0.53, 0.94, 1])
    r = np.interp(v, [0, 0.18, 0.34, 0.72, 0.865, 1], [0.04, 0.79, 1, 0.95, 0.65, 0.05])

    def plane(k):
        return np.sign(k) * np.abs(k) ** (0.6 * cut)

    r = np.maximum(0.017, r + 0.065 * np.sin(4 * a + 3 * v) + 0.051 * np.cos(2 * a))
    p = vec(r * plane(np.sin(a)), y, r * plane(np.cos(a))) * radii
    p = tilt(p, lean)
    p = tilt(p, yaw, axes=(0, 2))
    # Split just the planes of large blocks so their strata stay crisp.
    if m.detail and max(radii) > 12:
        for i in range(p.shape[1] - 1):
            span = slice(i, i + 2)
            m.surface(
                p[:, span] + center,
                swatch="stone",
                color=paint,
                mat=shade,
                uv=(u[:, span], v[:, span]),
            )
    else:
        m.surface(p + center, closed=True, swatch="stone", color=paint, mat=shade)


def shard(m, base, tip, w, lit=False):
    a, b = np.array(base), np.array(tip)
    v = unit(b - a)
    right = np.cross(v, (0, 0, 1))
    if np.linalg.norm(right) < 0.2:
        right = np.cross(v, (1, 0, 0))
    right = unit(right)
    normal = np.cross(right, v)
    count = m.select(6, 5, 4)
    for i in range(count):
        u, t = angles(1, 3)
        phi = 2 * pi * (i + u) / count
        rr = w * np.interp(t, [0, 0.33, 0.66, 1], [0.72, 1, 0.88, 0.02])
        h = np.interp(t, [0, 0.33, 0.66, 1], [0, 0.19, 0.62, 1])
        p = mix(a, b, h[..., None]) + rr[..., None] * (
            np.sin(phi)[..., None] * right + np.cos(phi)[..., None] * normal
        )
        c = mix(rgb("20314e"), rgb("72faff" if lit else "78c1d8"), (t**1.4)[..., None])
        m.surface(
            p,
            color=c * (1 - 0.14 * (i % 3)),
            swatch="stone",
            mat=GLASS if lit else METAL,
        )


def vaultback(m):
    m.group("slate core")
    m.bone = "Back"
    m.bone_at("Back", (0, 81, -9))
    m.bone_at("Head", (0, 128, 26))
    m.bone_at("Jaw", (0, 113, 47))
    m.bone_at("Eyes", (0, 131, 56))
    m.bone_at("Trim", (0, 103, 36))
    loft(
        m,
        [
            (0, 40, -8, 5, 6),
            (0, 53, -10, 33, 25),
            (0, 76, -10, 42, 33),
            (0, 107, -3, 55, 42),
            (0, 131, 0, 52, 38),
            (0, 146, -7, 35, 22),
            (0, 149, -6, 1, 2),
        ],
        swatch="stone",
        color="322f46",
        mat=SATIN,
        n=(16, 12, 8),
        k=(12, 8, 6),
        grooves=0.08,
    )
    m.group("geode")
    for i in range(-2, 3):
        b = abs(i)
        x = i * 19
        cairn(
            m,
            (x, 114 - 5 * b, -30 + 4 * b),
            (19, 47 - 6 * b, 18),
            "49536b" if b % 2 else "535878",
            lean=-i * 0.14,
        )
        shard(
            m,
            (x, 118, -29),
            (i * 28, 195 - b * 17, -39 - 7 * b),
            17 - 2 * b,
            i % 2 == 0,
        )
        if m.detail:
            shard(m, (x, 94, -40), (x * 1.27 + 4, 148 - b * 10, -64), 11)
    m.group("keystone")
    m.bone = "Trim"
    cairn(m, (0, 94, 32), (14, 17, 8), "222033", 0.035)
    for size, z, paint, mat in [
        (16, 40, "66829c", METAL),
        (12.5, 41, "101f39", METAL),
        (8.3, 42, "52e8ff", GLOW),
        (4, 43, "b3ffff", GLOW),
    ]:
        u, v = angles(4, 2)
        a = u * 2 * pi
        p = vec(
            size * np.sin(a) * (1 - 0.995 * v),
            94 + 1.27 * size * np.cos(a) * (1 - 0.995 * v),
            z + 2 * v,
        )
        m.surface(p, closed=True, mat=mat, color=paint, outward=(0, 0, 1))
    for s in (-1, 1):
        m.bone = "Back"
        for j in range(3 if m.detail else 2):
            cairn(
                m,
                (s * (21 + j * 2), 70 + j * 16, 17 + j * 5),
                (21, 12, 10),
                ["3b4259", "485574", "53728b"][j],
                lean=s * 0.31,
                yaw=s * 0.47,
            )
            if m.detail:
                m.strand(
                    [
                        (s * (9 + j * 3), 70 + j * 16, 33 + j * 3),
                        (s * 25, 74 + j * 16, 27 + j * 5),
                        (s * 35, 82 + j * 16, 21 + j * 5),
                    ],
                    0.85,
                    "42cbdb",
                    4,
                    4,
                    [0.36, 1, 0.17],
                    mat=GLOW,
                )
        x = s * 24
        m.group("stone greaves")
        legs(
            m,
            s,
            False,
            (x, 67, -14),
            (x, 31, -32),
            (x, 8, -20),
            [
                (x, 6, -21, 10, 12),
                (x, 25, -31, 12, 14),
                (x, 35, -31, 16, 18),
                (x, 49, -22, 19, 19),
                (x, 61, -13, 19, 21),
                (x * 0.72, 77, -14, 9, 12),
            ],
            ("30394c", "2a263a"),
            swatch="stone",
            mat=SATIN,
        )
        cairn(m, (x, 10, -14), (17, 10, 22), "51506c")
        m.bone = sides(s) + "Foot"
        cairn(m, (x, 25, -25), (16, 14, 16), "505672", s * 0.1)
        m.bone = sides(s) + "Leg"
        cairn(m, (x * 1.17, 49, -20), (17, 16, 21), "414964", s * 0.1)
        m.group("forearm")
        x = 54 * s
        legs(
            m,
            s,
            True,
            (x, 121, 8),
            (s * 70, 71, 3),
            (s * 71, 19, 36),
            [
                (s * 71, 15, 36, 12, 14),
                (s * 73, 36, 26, 17, 19),
                (s * 72, 57, 11, 16.4, 17.54),
                (s * 70, 76, 3, 16.78, 17.7),
                (s * 63, 94, 8, 21, 21),
                (s * 53, 118, 6, 23, 25),
                (s * 41, 132, 0, 17, 13),
            ],
            ("37374f", "272433"),
            mat=SATIN,
            swatch="stone",
        )
        m.group("knuckles")
        cairn(m, (s * 71, 15, 40), (19, 15, 22), "3f4962", -0.12 * s)
        for j in range(-1, 2):
            cairn(
                m,
                (s * (71 + j * 11), 9, 55 - abs(j) * 3),
                (7, 9, 12),
                "697891",
                -0.1 * s,
                yaw=-s * j * 0.13,
            )
            if m.detail:
                shard(
                    m,
                    (s * (71 + j * 11), 9, 61 - 3 * abs(j)),
                    (s * (71 + j * 12), 3, 73 - abs(j) * 5),
                    4.2,
                )
        cairn(m, (s * 54, 13, 37), (8, 10, 12), "586881", s * 0.19)
        m.bone = sides(s) + "Hand"
        cairn(m, (s * 75, 51, 21), (22, 27, 23), "4a5471", s * 0.06)
        for i in range(2):
            cairn(
                m,
                (s * 72, 30 + 6 * i, 29 - 3 * i),
                (21 - i, 4.6, 21 - i),
                "4becff" if i == 0 else "2c2c46",
                shade=GLOW if i == 0 else SATIN,
            )
        for i in range(3 if m.detail else 1):
            shard(
                m,
                (s * 82, 44, 17 - i * 5),
                (s * (101 - i * 4), 70 + i * 7, 30 - i * 18),
                9,
                i == 1,
            )
        m.bone = sides(s) + "Arm"
        cairn(m, (x, 120, 6), (32, 32, 31), "3d415e", -0.33 * s)
        cairn(m, (x + 6 * s, 130, 7), (35, 24, 34), "70809a", -0.43 * s)
        for i in range(3 if m.detail else 2):
            shard(
                m,
                (s * (52 + i * 8), 129, 10 - i * 7),
                (s * (62 + i * 19), 177 - i * 11, 23 - i * 16),
                13 - 1.6 * i,
                i == 1,
            )
        if m.detail:
            for i in range(2):
                cairn(
                    m,
                    (s * (53 + 19 * i), 120 - i * 6, 33 - 4 * i),
                    (11, 14, 7),
                    "768099",
                    -0.41 * s,
                )
    m.group("mask")
    m.bone = "Head"
    cairn(m, (0, 130, 34), (31, 26, 25), "232338", cut=1.17)
    cairn(m, (0, 145, 32), (26, 16, 23), "475575")
    shard(m, (0, 143, 46), (0, 163, 54), 9, True)
    for s in (-1, 1):
        m.bone = "Head"
        cairn(m, (s * 18, 120, 48), (11, 11, 11), "52627d", -0.31 * s, yaw=0.4 * s)
        gaze(
            m,
            s,
            (s * 13.7, 131, 60.79),
            8.66,
            3.68,
            0.27,
            glow=True,
            rim="101427",
            slope=0.33,
        )
        m.bone = "Head"
        cairn(m, (s * 14, 141, 54), (18, 5, 7), "71839b", s * 0.38, yaw=s * 0.34)
        m.bone_at(sides(s) + "Ear", (s * 22, 139, 27))
        m.bone = sides(s) + "Ear"
        shard(m, (s * 23, 127, 26), (s * 37, 162, 20), 8.3)
    m.bone = "Head"
    cairn(m, (0, 121, 56), (13, 10, 10), "414760")
    m.bone = "Jaw"
    cairn(m, (0, 109, 48), (19, 9, 15), "32394f")
    if m.detail:
        for s in [-1, 1]:
            shard(m, (s * 12, 109, 59), (s * 17, 125, 68), 4.8, True)
            cairn(m, (s * 5.13, 121, 65.34), (2.67, 2.23, 1.25), "111627", s * 0.28)


def build(m):
    {
        "vaultback": vaultback,
        "hollowbell": hollowbell,
        "reedcaller": reedcaller,
        "dunewheel": dunewheel,
    }[m.name](m)
