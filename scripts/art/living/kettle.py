"""The Copper Kettle pair. Dimensions in the shared centimetre tailoring space."""

import numpy as np
import visage
from studio import BONES, HAIR, METAL, SATIN, angles, bell, fade, mix, pi, rgb, vec
from wardrobe import MARA, OWEN


def head_size(m):
    """Set adult head proportions before attaching the shirt and collar."""
    if m.name not in (MARA, OWEN):
        return
    anchor = np.array([0, 145.1, -0.4])
    scale = (1.045, 1.04, 1.04) if m.name == MARA else (1.302, 1.128, 1.19)
    for p, *_ in m.parts:
        p[:] = anchor + (p - anchor) * scale
    for name in ("Head", "Eyes", "Jaw"):
        p = m.pivots[BONES.index(name)]
        p[:] = anchor + (p - anchor) * scale


def stature(m):
    """Shorten the stride from hip to ankle. Keep all shoes and props rigid."""
    if m.name not in (MARA, OWEN):
        return
    rise = 4.1 if m.name == MARA else 13.6

    def fit(p):
        y = p[:, 1]
        y += rise * np.clip((82 - y) / 69, 0, 1)

    for p, *_ in m.parts:
        fit(p)
    fit(m.pivots)


def cheeks(p, original):
    """Round Owen's jaw under the smile, including the turn into the neck."""
    x, y, z = original.T
    a = np.arctan2(
        x / visage.loft(y, visage.WIDTH),
        (z - visage.loft(y, visage.CENTER))
        / (visage.loft(y, visage.FRONT) - visage.loft(y, visage.CENTER)),
    )
    low = fade(y, 148.1, 145.9)
    w = visage.loft(y, [0.41, 3.78, 5.61, 6.82, 7.61, 8.29] + visage.WIDTH[6:])
    depth = visage.loft(y, [4.24, 7.38, 9.14, 9.44, 9.16, 9.31] + visage.FRONT[6:])
    middle = visage.loft(y, [3.96, 3.53, 2.74, 1.84, 0.94, 0.31] + visage.CENTER[6:])
    wrap = mix(low, fade(y, 151.41, 148.66), fade(abs(a), 0.37, 1.38))
    p[:, 0] = mix(p[:, 0], w * np.sin(a), wrap)
    p[:, 2] = mix(p[:, 2], middle + (depth - middle) * np.cos(a), wrap)
    p[:, 1] += low * (0.89 * (1 - np.cos(a)) - 0.37)
    # A broad, round nose and full cheeks above the moustache.
    tip = bell(y, 151.35, 1.14) * bell(x, 0, 1.91) * fade(z, 5, 8)
    p[:, 0] += 0.29 * x * tip
    p[:, 2] += (0.77 - 1.04 * bell(x, 0, 0.99)) * tip
    p[:, 0] += 1.14 * bell(y, 150.65, 3.08) * np.sin(a)
    p[:, 2] += 0.27 * bell(y, 151.2, 1.83) * bell(abs(x), 5.83, 1.64) * fade(z, 1, 5)


def spectacles(m):
    """Owen's black acetate frames, fitted before the shared head scaling."""
    m.group("frames")
    m.bone = "Head"
    color, radius, cy, thick = "17161a", 3.53, 155.32, 0.31
    t = np.linspace(0, 2 * pi, m.select(41, 25, 17))

    def rounded(v):
        return np.sign(v) * abs(v) ** 0.63

    for side in (-1, 1):
        def point(x, y, side=side):
            return (side * (4.02 + x), cy + y + 0.10 * x, 10.37 - 0.34 * x - 0.075 * y)

        # Round the corners and weight the top rim, leaving the eyes unobstructed.
        rim = [
            point(radius * rounded(np.cos(a)) * (1 + 0.045 * np.sin(a)), 2.62 * rounded(np.sin(a)))
            for a in t
        ]
        m.strand(rim, thick, color, m.select(7, 5, 3), mat=SATIN, profile=1 + 0.23 * np.sin(t))
        start = point(radius, 0.5)
        m.strand(
            [
                start,
                (side * 8.84, 156, 7.4),
                (side * 9.74, 155.35, 3.22),
                (side * 9.51, 154.85, -0.62),
                (side * 9.35, 153.6, -1.53),
            ],
            thick * 0.88, color, m.select(6, 4, 3), m.select(10, 6, 4), mat=SATIN,
        )
        if m.detail:
            m.oval(
                (start[0], start[1], start[2] + thick),
                (0.2, 0.108, 0.088), 8, 5, color="e7b965", mat=METAL,
            )
    inner = 4.02 - radius
    m.strand(
        [(-inner, cy + 0.21, 11.47), (0, cy + 0.49, 11.85), (inner, cy + 0.21, 11.47)],
        thick * 0.96, color, m.select(6, 4, 3), m.select(8, 4, 2), mat=SATIN,
    )


def moustache(m):
    """Two joined, swept-up wings under the nose. The lower lip is free to move."""
    m.group("moustache")
    m.bone = "Head"
    for s in (-1, 1):
        path = [
            (-0.38 * s, 149.57, 10.46, 0.47, 0.39),
            (0.63 * s, 149.68, 10.71, 0.82, 0.68),
            (2.05 * s, 149.68, 10.23, 1.04, 0.93),
            (3.46 * s, 149.34, 9.94, 1.12, 0.98),
            (4.99 * s, 148.93, 9.44, 0.99, 0.84),
            (6.21 * s, 148.93, 9.11, 0.79, 0.68),
            (7.27 * s, 149.59, 8.93, 0.52, 0.45),
            (7.58 * s, 150.54, 8.91, 0.26, 0.21),
            (7.18 * s, 151.18, 9.03, 0.012, 0.017),
        ]
        m.sweep(
            path,
            m.select(12, 8, 6),
            m.select(25, 16, 10),
            grooves=0.042,
            tint=lambda p, u, v: mix(
                rgb("b39d89"), rgb("fff8eb"), fade(p[..., 1], 147.8, 150.2)[..., None]
            ),
            mat=HAIR,
            swatch="hair",
        )
        if m.near:
            # A single broken highlight follows the outer curl.
            m.strand(
                [
                    (0.27 * s, 150.08, 10.89),
                    (1.86 * s, 150.07, 11.04),
                    (3.86 * s, 149.37, 10.81),
                    (5.72 * s, 148.94, 9.98),
                    (6.84 * s, 149.25, 9.42),
                    (7.61 * s, 150.39, 9.12),
                ],
                0.16,
                "fff8ee",
                4,
                14,
                profile=[0, 1, 1, 0.76, 0.34, 0],
                mat=HAIR,
                swatch="hair",
            )


def silver(m, color):
    """Neat horseshoe with the silver brushed back from each temple."""
    u, v = angles(m.select(48, 30, 18), m.select(15, 10, 7))
    a = mix(1.04, 2 * pi - 1.04, u)
    side = abs(a - pi)
    low = 146.42 + 7.92 * fade(side, 0.28, 1.74) - 2.84 * fade(side, 1.66, 2.09)
    high = 162.33 - 0.61 * np.cos(a * 4) - 2.87 * fade(side, 1.62, 2.09)
    y = mix(low, high, v)
    # Follow the scalp at the parting, with a narrow turned-under edge.
    crown = np.sqrt(1 - np.maximum(0, (y - 158) / 9.78) ** 2)
    entry = fade(v, 0.95, 1) + fade(side, 1.91, 2.09)
    r = 0.57 + 1.14 * np.sin(v * pi) + 0.16 * np.sin(16 * a + 3.36 * v)
    r -= (
        1.53 * fade(side, 1.07, 1.92)
        + 1.22 * entry
        + 1.83 * fade(v, 0.18, 0)
        + 3.52 * fade(y, 154, 146)
    )
    p = vec((9.29 * crown + r) * np.sin(a), y, -0.96 + (10.5 * crown + r) * np.cos(a))
    shade = mix(0.81, 1.16, v) + 0.051 * np.cos(a * 21 + v)
    comb = 1 - abs((u * 6) % 2 - 1)
    m.surface(
        p, swatch="hair", uv=(comb, v), color=rgb(color) * shade[..., None], mat=HAIR
    )

    # The long upper wave leads into a short tuft behind the ear. Stagger
    # their edges and vary their radii so the hair reads as one swept mass.
    for s in (-1, 1):

        def wing(path, tint, turn=0.1, s=s):
            curl(
                m,
                [(s * x, y, z, w, d) for x, y, z, w, d in path],
                tint,
                (s, 0, 0),
                turn=s * turn,
            )

        wing(
            [
                (7.09, 155.93, 3.59, 0.83, 0.45),
                (9.13, 155.67, 2.55, 1.46, 1.17),
                (9.59, 156.2, 1.28, 1.57, 1.12),
                (10.01, 155.69, -1.85, 2.1, 1.62),
                (9.58, 154.21, -4.94, 2.27, 1.92),
                (8.88, 153.72, -6.11, 2.21, 1.56),
                (7.62, 154.69, -8.24, 1.02, 0.86),
                (6.11, 156.18, -8.53, 0.067, 0.03),
            ],
            "d0c3b1",
        )
        wing(
            [
                (7.78, 157.08, 2.89, 0.93, 0.45),
                (9.01, 158.77, 2.63, 1.21, 0.93),
                (9.38, 158.49, 0.32, 2.34, 1.41),
                (10.17, 156.73, -2.92, 2.11, 1.73),
                (10.56, 156.47, -5.76, 1.61, 1.26),
                (9.09, 157.51, -6.85, 1.12, 0.88),
                (6.61, 158.31, -7.36, 0.03, 0.03),
            ],
            "f4e8d6",
            0.36,
        )
        wing(
            [
                (7.48, 159.43, 2.01, 0.82, 0.56),
                (8.91, 160.26, 1.35, 1.58, 0.86),
                (9.53, 159.83, -1.58, 1.71, 1.42),
                (9.29, 158.41, -4.89, 1.73, 1.44),
                (8.35, 158.32, -6.91, 1.46, 1.28),
                (7.05, 159.37, -7.57, 0.51, 0.48),
                (6.04, 160.42, -7.61, 0.023, 0.02),
            ],
            "fff5e6",
            0.18,
        )
        wing(
            [
                (7.19, 157.65, 2.79, 1.0, 0.49),
                (8.93, 156.61, 3.29, 1.53, 0.96),
                (9.52, 155.31, 2.87, 1.38, 0.91),
                (9.41, 153.48, 2.36, 0.87, 0.61),
                (8.56, 152.31, 2.49, 0.047, 0.023),
            ],
            "f1e3cd",
        )
        wing(
            [
                (7.19, 154.64, -4.17, 0.74, 0.73),
                (9.17, 153.39, -4.05, 1.81, 1.34),
                (9.48, 151.52, -4.54, 1.93, 1.37),
                (8.95, 150.04, -6.7, 1.86, 1.21),
                (7.69, 150.57, -7.29, 0.76, 0.67),
                (7.37, 151.15, -7.51, 0.05, 0.02),
            ],
            "e3d5c3",
            -0.42,
        )
    # Shorter, irregular waves meeting at the nape.
    for i in range(-3, 4):
        a = i * 0.299
        path = []
        for j, (r, y, w, d) in enumerate(
            [
                (7.3, 160.51, 0.5, 0.34),
                (8.59, 160.42, 2.41, 0.75),
                (9.77, 158.32, 3.37, 1.39),
                (10.16, 154.66, 3.34, 1.36),
                (9.86, 152.25, 3.46, 1.47),
                (9.01, 149.72, 2.71, 1.45),
                (7.74, 147.92, 1.8, 0.96),
                (5.62, 148.29, 0.17, 0.16),
            ]
        ):
            turn = a + 0.089 * np.sin(j * 1.46 + 1.13 * i) + 0.062 * np.sin(j * 1.08)
            rise = (abs(i) + 0.44 * np.sin(i * 2.1)) * (j / 7) ** 2
            path.append(
                (r * np.sin(turn), y + rise, -1.03 - 1.075 * r * np.cos(turn), w, d)
            )
        curl(m, path, rgb(color) * (1.03 + 0.054 * (i % 2)), (np.sin(a), 0, -np.cos(a)))


def curl(m, path, color, normal=(0, 0, 1), *, turn=0.26, drape=False, fine=False):
    """A flat ribbon of hair with a darker root and a rounded turning edge."""
    if fine and not m.detail:
        return

    def tint(p, u, v):
        gleam = 0.93 + 0.06 * np.cos(2 * pi * u) + 0.13 * np.sin(v * pi)
        gleam += 0.064 * np.cos(6 * pi * u + v * 6)
        return rgb(color) * gleam[..., None]

    def weights(p, u, v):
        return "Head", "Back", 0.94 * fade(p[..., 1], 151.0, 137.75)

    steps = m.select(3.0, 1.79, 1.03) if not fine else m.select(2.25, 1.3, 0)
    m.sweep(
        path,
        m.select(9, 6, 4) if not fine else m.select(6, 4, 3),
        max(6, round((len(path) - 1) * steps)),
        axis=normal,
        roll=lambda t: turn * np.sin(t * 6.3),
        weights=weights if drape else None,
        grooves=0.029,
        swatch="hair",
        mat=HAIR,
        tint=tint,
    )


def waves(m, color):
    """Shoulder-length golden waves. The left temple is tucked behind the hoop."""
    # A single scalloped fall gives a continuous silhouette around the nape
    # even at a distance. The lower edge rolls in towards the collar.
    base = rgb(color)
    u, v = angles(m.select(42, 25, 15), m.select(18, 12, 8))
    a = mix(1.24, 2 * pi - 1.21, u)
    side = abs(a - pi)
    a += (
        0.58
        * fade(side, 1, 1.88)
        * fade(v, 0.24, 0.48)
        * fade(v, 0.89, 0.65)
        * (a < pi)
    )
    a += (0.13 * np.sin(13 * v + 2 * a) - 0.08) * fade(v, 0.27, 0.91)
    a += 0.23 * np.cos(a * 0.5) * fade(v, 0.68, 0.41)
    t = np.minimum(1, 1.95 * v)
    b = 0.0001 + t * 1.64
    finish = 138.38 + 0.83 * np.sin(a * 6.9 + 0.8) + 1.05 * np.cos(a * 3.28)
    y = mix(156.23 + 12.93 * np.cos(b), finish, fade(v, 0.51, 1))
    fullness = np.sin(b) * (1 + 0.052 * np.cos(a * 13.2 + v * 3))
    fullness += 0.145 * fade(v, 0.63, 0.86) + 0.064 * np.sin(20 * v + a * 2)
    fullness -= 0.37 * fade(v, 0.911, 1)
    fullness *= 1 - 0.35 * fade(side, 1.61, 1.92)
    p = vec(10.91 * np.sin(a) * fullness, y, -1.28 + 12.24 * np.cos(a) * fullness)
    shade = (0.89 + 0.08 * np.cos(a * 13.2 + 3 * v) - 0.14 * v)[..., None]
    m.surface(
        p,
        swatch="hair",
        mat=HAIR,
        flip=True,
        color=base * shade,
        bones=("Head", "Back", 0.94 * fade(y, 151, 137.75)),
    )
    # Flow from the top into S-shaped waves of varying lengths. Face the
    # broad side of each lock away from the head as it comes around.
    for i in range(-3, 4):
        a = i * 0.465
        phase = (i + 0.6) * 1.42
        path = []
        for j, (r, y0, w, d) in enumerate(
            [
                (1.4, 167.26, 1.11, 0.79),
                (6, 166.84, 2.47, 1.46),
                (10.15, 162.02, 3.01, 1.94),
                (11.09, 156.78, 3.32, 2.14),
                (10.7, 152.64, 3.19, 1.82),
                (12.82, 148.57, 3.61, 2.18),
                (11.86, 144.46, 3.37, 2.05),
                (13.94, 140.61, 3.01, 1.83),
                (12.54, 138.74, 2.37, 1.36),
                (10.28, 139.67, 0.22, 0.12),
            ]
        ):
            turn = a + 0.144 * np.sin(phase + j * 1.28)
            r += (0.69 + 0.11 * abs(i)) * np.cos(phase + 2.64 * j)
            y = y0 + 0.73 * np.sin(phase + j) + 0.84 * np.cos(i * 2) * (j / 9)
            path.append((np.sin(turn) * r, y, -1.02 - 1.095 * np.cos(turn) * r, w, d))
        curl(
            m,
            path,
            base * (0.91 + 0.067 * (i % 3)),
            (np.sin(a), 0, -np.cos(a)),
            drape=True,
            turn=0.55,
        )
    # The swept fringe sits ahead of the band. A loose reverse curl on the
    # fuller side turns under her jaw. Leave the face and earrings clear.
    for s in (-1, 1):
        path = [
            (s * 8.74, 159.01, -0.19, 1.86, 1.52),
            (s * 10.71, 155.11, -2.37, 2.88, 2.09),
            (s * 10.93, 151.75, -2.94, 3.21, 2.41),
            (s * 12.58, 148.14, -0.4, 3.11, 2.46),
            (s * 11.11, 144.51, 1.37, 3.48, 2.63),
            (s * 12.41, 141.75, 2.27, 3.63, 2.13),
            (s * 11.48, 139.26, 3.58, 2.64, 1.85),
            (s * 8.91, 139.03, 4.03, 1.71, 1.34),
            (s * 8.32, 140.68, 4.07, 0.92, 0.72),
            (s * 9.41, 141.18, 4.03, 0.11, 0.08),
        ]
        if s < 0:
            path = [(x - 0.73, y + 0.15, z + 1.86, w, d) for x, y, z, w, d in path]
        else:
            path = [
                (x, y, z - 4.21 * bell(y, 151.5, 5.1), w, d) for x, y, z, w, d in path
            ]
        curl(m, path, base * 1.07, (s, 0, 0), turn=-0.41, drape=True)
        curl(
            m,
            [
                (s * 10.61, 150.64, -3.11, 0.6, 0.47),
                (s * 13.4, 147.85, -1.01 if s < 0 else -4.15, 1.78, 1.48),
                (s * 12.47, 144.01, -0.38 if s < 0 else -2.87, 1.7, 1.39),
                (s * 14.46, 140.54, -0.07, 1.75, 1.4),
                (s * 16.51, 140.65, 0.31, 0.72, 0.58),
                (s * 17.35, 142.06, 0.18, 0.078, 0.056),
            ],
            "f6bf58",
            turn=0.45,
            drape=True,
        )
    # Tuck the front locks over the ear. Their tapered ends blend into
    # the sideburns just below the band, clear of the hoops.
    for s in (-1, 1):
        curl(
            m,
            [
                (s * 6.67, 161.11, 4.11, 0.72, 0.61),
                (s * 7.51, 159.12, 5.47, 1.32, 1.13),
                (s * 8.61, 157.68, 4.11, 1.45, 1.26),
                (s * 9.29, 156.72, 1.74, 1.35, 1.18),
                (s * 9.87, 155.97, -1.27, 1.11, 0.78),
                (s * 10.11, 155.23, -3.93, 0.17, 0.11),
            ],
            "efa539",
            (s, 0, 0),
            turn=-0.34,
        )
        curl(
            m,
            [
                (s * 8.28, 158.01, 3.73, 0.86, 0.69),
                (s * 8.91, 156.47, 2.81, 0.81, 0.66),
                (s * 8.49, 154.62, 3.23, 0.51, 0.44),
                (s * 8.59, 153.43, 3.63, 0.057, 0.044),
            ],
            "f7b652",
            fine=True,
        )
    wave = [
        (3.32, 163.66, 5.42, 0.9, 0.79),
        (1.91, 166.01, 7.21, 2.34, 1.76),
        (-1.49, 166.17, 8.84, 2.68, 1.78),
        (-4.28, 163.49, 9.71, 2.79, 2.2),
        (-5.19, 160.73, 9.78, 2.43, 2.19),
        (-8.11, 159.17, 8.44, 2.46, 2.05),
        (-11.27, 158.82, 5.37, 2.61, 2.02),
        (-12.49, 156.76, 3.11, 2.26, 1.78),
        (-11.94, 154.34, 1.74, 1.64, 1.46),
        (-10.43, 153.02, 0.76, 0.19, 0.12),
    ]
    curl(
        m,
        [(x - 0.84, y + 1.63, z - 2.76, w * 1.26, r * 1.34) for x, y, z, w, r in wave],
        "d99236",
        turn=-0.26,
    )
    curl(m, wave, "ffbe51", turn=0.22)
    curl(
        m,
        [
            (2.64, 163.26, 7.64, 0.64, 0.47),
            (1.23, 164.68, 8.66, 1.4, 1.03),
            (-0.68, 164.43, 9.31, 1.46, 1.13),
            (-2.38, 162.94, 9.78, 1.21, 1.21),
            (-3.66, 160.72, 9.65, 0.26, 0.17),
        ],
        "efa950",
        turn=0.15,
    )
    curl(
        m,
        [
            (2.16, 165.81, 7.53, 0.23, 0.18),
            (-0.63, 166.62, 10.32, 1.09, 0.74),
            (-3.27, 164.32, 11.13, 1.09, 0.79),
            (-4.98, 160.17, 11.42, 0.89, 0.67),
            (-7.4, 158.65, 10.04, 0.94, 0.73),
            (-11.36, 158.3, 6.89, 0.64, 0.52),
            (-12.71, 156.56, 4.04, 0.05, 0.04),
        ],
        "ffd177",
        fine=True,
    )
    curl(
        m,
        [
            (1.56, 164.19, 6.52, 1.28, 0.83),
            (4.11, 165.04, 7.01, 1.77, 1.46),
            (6.88, 162.47, 6.84, 1.91, 1.62),
            (8.68, 159.23, 5.69, 1.83, 1.42),
            (10.18, 158.07, 3.12, 1.65, 1.48),
            (10.73, 158.84, 0.81, 1.48, 1.26),
            (9.55, 160.17, -1.65, 0.18, 0.12),
        ],
        "f7b449",
        turn=-0.32,
    )
    curl(
        m,
        [
            (6.67, 161.66, 5.83, 0.43, 0.36),
            (8.37, 158.23, 5.69, 1.1, 0.84),
            (10.12, 157.09, 3.75, 0.92, 0.87),
            (11.36, 157.59, 1.07, 0.7, 0.52),
            (10.76, 159.18, -1.71, 0.16, 0.12),
        ],
        "ffcf69",
        fine=True,
    )
    curl(
        m,
        [
            (-10.12, 157.96, 4.07, 1.3, 1.02),
            (-12.27, 154.42, 4.12, 2.17, 1.83),
            (-11.01, 151.58, 3.2, 1.65, 1.61),
            (-12.76, 148.31, 3.89, 1.94, 1.71),
            (-12.15, 145.13, 5.59, 1.91, 1.64),
            (-9.51, 142.08, 7.17, 1.86, 1.33),
            (-9.74, 139.56, 7.03, 1.31, 1.03),
            (-11.64, 139.87, 6.69, 0.86, 0.62),
            (-11.66, 141.06, 6.65, 0.046, 0.045),
        ],
        "ffc55a",
        drape=True,
    )
    ribbon(m)


def ribbon(m):
    """A folded linen band, tied just above Mara's tucked temple."""
    m.group("headscarf")
    u, v = angles(m.select(12, 8, 6), m.select(40, 23, 14))
    a = mix(-1.77, 1.73, v)
    b = (u - 0.5) * 2 * pi
    x, y = np.sin(a), np.cos(a)
    z = 3.42 + 1.21 * x - 3.21 * x**4 + 1.98 * np.sin(b)
    roll = 0.57 * np.cos(b) - 0.091 * np.cos(3 * b + a)
    roll -= 0.035 * (z + 0.4) ** 2
    roll -= 0.69 * fade(np.sin(b), -0.24, -0.98)  # seat the rear edge against the crown
    roll -= 3.1 * fade(abs(a), 1.31, 1.76)
    p = vec((11.27 + roll) * x, 156.33 + (13.02 + roll) * y, z)
    shade = 0.95 - 0.08 * np.cos(3 * b + a)
    m.surface(
        p,
        closed=True,
        mat=SATIN,
        swatch="cloth",
        color=rgb("11736b") * shade[..., None],
    )
    for i, path in enumerate(
        (
            [
                (8.26, 164.2, 5.68, 0.41, 0.28),
                (8.1, 166.15, 5.45, 1.46, 0.62),
                (8.45, 168.46, 4.34, 1.34, 0.58),
                (7.96, 170.53, 3.7, 0.06, 0.09),
            ],
            [
                (8.2, 164.13, 5.58, 0.4, 0.21),
                (10.45, 164.65, 5.69, 1.35, 0.54),
                (12.36, 165.74, 5.18, 1.23, 0.58),
                (14.25, 166.11, 4.79, 0.05, 0.09),
            ],
        )
    ):
        m.sweep(
            path,
            m.select(11, 8, 5),
            m.select(11, 7, 4),
            mat=SATIN,
            swatch="cloth",
            grooves=0.127,
            roll=0.36 * (-1) ** i,
            color="127e75",
        )
    m.oval(
        (8.06, 164.06, 5.83),
        (1.42, 1.08, 1.41),
        m.select(12, 8, 6),
        m.select(9, 6, 4),
        rot=0.69,
        color="135f5f",
        swatch="cloth",
        mat=SATIN,
    )
