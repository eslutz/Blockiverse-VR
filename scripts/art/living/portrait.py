"""Individual sculpting on the field portrait's shared facial landmarks."""

import mender
import numpy as np
import visage
from anatomy import pebble
from studio import HAIR, METAL, SATIN, SKIN, angles, bell, fade, mix, pi, rgb, vec
from wardrobe import BRAM, DELLA, DYES, IRI, KATE, NELL, dyes

# Jaw breadth, cheek volume, chin length, eye opening, inclination of the
# eyes, brow attitude, nose breadth, bridge height, grin and dimple.
FEATURES = {
    NELL: (-0.01, 0.39, -1.22, 1.19, 0.034, 0.51, 1.28, -0.27, 1.03, 0.25),
    BRAM: (0.205, 0.22, 1.15, 0.794, -0.062, 0.11, 1.43, 0.51, 0.64, 0.19),
    IRI: (0.08, -0.18, 1.06, 0.98, -0.07, 0.33, 0.96, 0.67, 0.67, 0.29),
    DELLA: (-0.07, 0.27, -0.44, 1.093, 0.067, 0.19, 0.98, -0.07, 0.78, -0.12),
    KATE: (0.005, 0.046, 0.35, 1.136, -0.094, 0.39, 1.099, 0.529, 0.19, 0.4),
}
VILLAGERS = (
    (0.11, 0.52, -1.0, 1.07, 0.19, 0.32, 1.14, -0.51, 0.0, 0.22),
    (0.21, 0.12, 1.2, 0.8, 0.02, -0.28, 1.05, 0.27, 0.0, -0.28),
    (0.15, 0.08, 0.78, 0.79, -0.27, -0.27, 1.28, 0.36, 0.0, -0.12),
    (0.09, 0.64, -0.31, 1.14, -0.13, 0.38, 0.94, -0.2, 0.0, -0.12),
    (0.0, -0.04, 0.11, 0.93, 0.25, -0.24, 0.92, 0.21, 0.0, 0.23),
    (0.37, 0.48, 1.38, 0.91, -0.16, 0.06, 1.31, 0.16, 0.0, 0.21),
)


def shape(p, params):
    jaw, cheek, chin, eye, cant, brow, width, nose, smile, smirk = params
    x, y, z = p.T.copy()
    q = abs(x)
    # These displacements also carry the lid rims, brows and accessories.
    low = fade(y, 154, 145) * fade(q, 11.4, 5.2)
    front = fade(z, 1, 5)
    nose_mask = bell(y, 151.34, 1.56) * bell(x, 0, 2.61) * front
    cheek_mask = bell(q, 4.94, 3.32) * bell(y, 152.58, 3.12) * front
    socket = fade(q, 1, 2.8) * fade(q, 8.6, 6.1) * front
    lids = socket * bell(y, 155.54, 2.28)
    arch = fade(y, 155.93, 157.94) * fade(y, 161.3, 158.6) * front * fade(q, 0, 1.91)
    mouth = bell(y, 148.16, 1.63) * fade(q, 5.21, 3.48) * front
    p[:, 0] += x * (
        jaw * low
        + (width - 1) * nose_mask
        + cheek_mask * cheek * 0.075
        + mouth * smile * 0.13
    )
    p[:, 0] += lids * (x - np.sign(x) * 3.84) * (eye - 1) * 0.63
    p[:, 1] -= chin * fade(y, 152.2, 143)
    p[:, 1] += lids * ((eye - 1) * (y - 155.54) * 1.42 + (q - 3.78) * cant * 0.71)
    p[:, 1] += arch * (brow * (1 - (q - 2) * 0.32) + smirk * x * 0.21)
    p[:, 1] += mouth * (smirk * x * 0.28 + (smile - 0.43) * 0.031 * q * q)
    p[:, 1] += nose_mask * (width - 1) * 0.36
    p[:, 2] += low * jaw * 1.68 + nose * nose_mask + cheek * cheek_mask
    p[:, 2] += -0.26 * brow * arch * bell(q, 3.88, 3.09) + smirk * bell(
        q, 3.6, 0.49
    ) * mouth * np.sign(x)


def impish(p):
    """Kate's long oval face and small, closed, asymmetric smile (study F)."""
    x, y, z = p.T.copy()
    q = abs(x)
    front = fade(z, 1.5, 5.6)
    cheekbone = bell(q, 5.31, 2.21) * bell(y, 152.47, 1.97) * front
    mouth = bell(y, 148.18, 1.67) * fade(q, 6, 3.45) * front
    socket = bell(q, 3.93, 3.16) * bell(y, 155.73, 2.48) * front
    brows = bell(y, 158.23, 0.94) * bell(q, 4, 3.5) * front
    nose = bell(x, 0, 1.34) * bell(y, 153.34, 2.59) * front
    tip = bell(x, 0, 1.94) * bell(y, 151.25, 1.52) * front
    p[:, 0] -= x * (
        0.179 * mouth + 0.048 * bell(y, 152.1, 4.2) + 0.015 * bell(y, 144.51, 1.88)
    )
    p[:, 0] += np.sign(x) * 0.08 * socket
    p[:, 1] += brows * (0.02 + (x > 0) * 0.162) - 0.26 * tip
    p[:, 1] += 0.16 * cheekbone * (x > 0) - 0.021 * mouth * q * q
    p[:, 2] += (
        0.41 * nose
        + 0.48 * cheekbone
        - 0.16 * bell(x, 3.83, 0.77) * bell(y, 149, 0.8) * front
    )
    p[:, 2] -= 0.13 * socket


def smile_line(m, amount, color):
    # Place the dark corners and warm enamel on a curved band following
    # the mouth line. The upper edge stays anchored while the jaw moves.
    u, v = angles(m.select(28, 16, 9), m.select(8, 5, 3))
    t = (u - 0.5) * 2
    x = 3.44 * t
    f = np.maximum(0.001, 1 - t * t) ** 0.99
    y = visage.lip_break(x) + amount * f * (v * 1.23 - 0.86)
    z = visage.locate(x, y) + 0.042 + 0.053 * f
    c = mix(rgb("67242a"), rgb(color), fade(v, 0.32, 0.04)[..., None])
    c = mix(
        c, rgb("fff1cf"), (fade(v, 0.434, 0.573) * fade(abs(t), 0.881, 0.68))[..., None]
    )
    c = mix(c, rgb("7d332c"), (0.53 * fade(v, 0.86, 1))[..., None])
    m.surface(vec(x, y, z), color=c, bones=("Jaw", "Head", fade(v, 0.12, 0.73)))


def hoop(m, center, rx, ry, width, color="f2b24e", n=None, yaw=0, pitch=0):
    t = np.linspace(0, 2 * pi, n or m.select(23, 16, 10))
    x = np.cos(t) * rx
    y = np.sin(t) * ry
    p = vec(x, y, yaw * x + pitch * y) + center
    m.strand(p, width, color, m.select(6, 4, 3), mat=METAL)


def ear_point(s, lateral, height, depth):
    """Local helix coordinates, shared by the ear shell and the piercing."""
    x = 8.93 + 0.49 * ((height - 152.62) / 2.628)
    # Turn the upper fold out at the front, clear of the hairline.
    turn = fade(height, 151.45, 153.35) if s < 0 else 0
    a = 0.657 - 0.492 * turn
    x = x + 0.48 * turn + np.sin(a) * lateral + np.cos(a) * depth
    z = 0.038 - np.cos(a) * lateral + np.sin(a) * depth
    return vec(s * x, height, z)


def ear_rim(m, s, skin):
    # A single curved shell, with a shallow bowl and rounded helix, gives
    # the two kinds of upper piercing a continuous surface to pass through.
    if s < 0 and m.detail:
        u, v = angles(m.select(28, 18, 8), m.select(18, 13, 6))
    else:
        u, v = angles(m.select(20, 13, 8), m.select(16, 10, 6))
    a = (u - 0.5) * 2 * pi
    b = (v - 0.5) * (pi - 0.028)
    y = np.sin(b)
    x = np.sin(a) * np.cos(b)
    depth = np.cos(a) * np.cos(b)
    r = np.hypot((x + 0.074) * 1.28, (y - 0.109) * 1.31)
    front = fade(depth, 0.02, 0.36)
    bowl = fade(r, 0.85, 0.54) * front
    # Leave the centre of the bar clear of the concha, with a rolled lip
    # on both sides deep enough to envelop the entire wire.
    relief = fade(y, 0.04, 0.24) if s < 0 else 0
    depth = (
        0.993 * depth
        + (0.176 + 0.198 * relief) * bell(r, 0.91, 0.185) * front
        - (0.455 + 0.084 * relief) * bowl
    )
    depth += 0.106 * bell(x, -0.33, 0.18) * bell(y, -0.071, 0.35) * front
    lateral = 1.423 * x * (1 + 0.15 * y)
    p = ear_point(s, lateral, 152.62 + 2.628 * y, depth)
    color = rgb(skin) * mix(np.ones(3), np.array([0.91, 0.69, 0.65]), bowl[..., None])
    m.surface(p, color=color, closed=True, mat=SKIN, flip=s < 0)


def kate_piercings(m, s):
    """Two low studs on each lobe. The scar side keeps both upper rings."""
    onyx, silver = "302534", "c3d3dc"
    normal = np.array((0.76 * s, 0, 0.65))

    def bead(p, r, color):
        m.oval(
            p, (r, r, r), m.select(10, 6, 4), m.select(6, 4, 3), color=color, mat=METAL
        )

    m.group("studs")
    lobe = np.array((9.11 * s, 150.72, 0.574))
    bead(lobe, 0.353, silver)
    bead(lobe + normal * 0.187, 0.265, onyx)
    bead((s * 9.64, 151.37, 0.612), 0.258, onyx)
    if s > 0:
        m.group("cuffs")
        tangent = np.array((0.65 * s, 0.16, -0.76))
        # Close the wire inside the ear, away from the visible rim.
        a = np.linspace(-pi, pi, m.select(19, 11, 7))
        path = 0.78 * np.cos(a)[:, None] * normal + 0.765 * np.sin(a)[:, None] * tangent
        for y, metal in [(153.18, silver), (153.76, onyx)]:
            m.strand(
                path + [(10.025 + (y - 153.18) * 0.16) * s, y, -0.53],
                0.136,
                metal,
                m.select(7, 5, 3),
                mat=METAL,
                axis=np.cross(tangent, normal),
            )
    else:
        m.group("bar")
        # Straight through both sides of the helix. Stop the onyx beads
        # just beyond the exit points so neither end sinks into the skin.
        t = np.array([-1.42, 1.47])
        inner, outer = ear_point(s, t, 153.90 - 0.389 * t, 0.619 + 0.058 * t)
        m.strand([inner, outer], 0.12, silver, m.select(9, 6, 4), mat=METAL)
        for p in (inner, outer):
            bead(p, 0.246, onyx)


def earring(m, name, s):
    if name == KATE:
        kate_piercings(m, s)
        return
    if name in (NELL, IRI):
        hoop(
            m,
            (s * 9.25, 149.39, 0.63),
            1.18,
            1.52,
            0.186,
            n=m.select(13, 9, 6),
            yaw=-s * 0.61,
        )
    pebble(m, (s * 9.09, 150.58, 0.87), (0.44, 0.43, 0.34), "ffca63", mat=METAL)


def spectacles(m, name):
    m.group("spectacles")
    goggles = name == BRAM
    metal = "efb44f" if name == NELL else "a9682c" if goggles else "7c402a"
    cy = 164.08 if goggles else 155.12
    x = 4.5 if goggles else 4.11
    z = 9.49 if goggles else 10.11
    r = 3.76 if goggles else 3.41 if name == NELL else 3.37
    if goggles:
        m.sweep(
            [
                (0, 161.66, -1.32, 10.09, 10.42),
                (0, 161.79, -1.32, 11.22, 11.89),
                (0, 163.51, -1.32, 11.06, 11.9),
                (0, 164.5, -1.32, 10.73, 11.38),
                (0, 164.6, -1.32, 9.57, 10.02),
            ],
            m.select(32, 23, 15),
            6,
            swatch="belt",
            color="743b29",
            horizontal=True,
        )
    for s in [-1, 1]:
        center = (s * x, cy, z)
        hoop(
            m,
            center,
            r,
            r * 0.93,
            0.44 if goggles else 0.159,
            metal,
            yaw=-s * 0.36,
            pitch=-0.24 if goggles else -0.082,
        )
        if goggles:
            m.oval(
                (s * x, cy, z - 0.36),
                (4.0, 3.7, 1.76),
                m.select(16, 11, 8),
                m.select(8, 6, 4),
                yaw=-s * 0.35,
                pitch=0.23,
                color="5d3425",
                swatch="leather",
            )
            m.oval(
                (s * x, cy, z + 0.45),
                (3.66, 3.48, 1.36),
                m.select(17, 11, 8),
                m.select(8, 6, 4),
                yaw=-s * 0.35,
                pitch=0.23,
                color="55717b",
                mat=SATIN,
            )
            hoop(
                m,
                (s * (x + 0.46), cy + 0.26, z + 1),
                r * 0.97,
                r * 0.91,
                0.35,
                "e8a755",
                yaw=-s * 0.355,
                pitch=-0.25,
            )
            if m.detail:
                m.oval(
                    (s * x - 1, cy + 1.37, z + 1.58 + s * 0.31),
                    (1.2, 0.33, 0.37),
                    7,
                    4,
                    rot=0.54,
                    color="c1e8ee",
                    mat=METAL,
                )
        else:
            m.strand(
                [
                    (s * (x + r), 155.28, 8.93),
                    (s * 8.8, 155.32, 7.64),
                    (s * 9.5, 155, 3.5),
                    (s * 9.42, 154.8, -0.83),
                    (s * 9.37, 153.14, -1.37),
                ],
                0.167,
                metal,
                4,
                6,
                mat=METAL,
            )
            if m.detail:
                pebble(
                    m,
                    (s * (x + r), 155.28, 8.93),
                    (0.29, 0.41, 0.28),
                    "ffd982",
                    mat=METAL,
                )
    m.strand(
        [
            (-1.25, cy + 0.61, z + 0.88),
            (0, cy + 1.06, z + 1.21),
            (1.25, cy + 0.61, z + 0.88),
        ],
        0.47 if goggles else 0.147,
        metal,
        5,
        5,
        mat=METAL,
    )


def beard(m, base, salt, long=True):
    m.group("whiskers")
    # A contour from chin to sideburns, with a centre cut around the mouth.
    if long:
        u, v = angles(m.select(38, 22, 12), m.select(11, 7, 4))
        t = 2 * u - 1
        x = 8.03 * t * (0.67 + 0.33 * v)
        floor = 141.78 + 4.91 * np.abs(t) ** 1.87 + 0.18 * np.sin(31 * t)
        rim = 146.89 + 0.76 * t * t + 5.16 * t**6 + 0.44 * bell(abs(t), 0.51, 0.25)
        y = mix(floor, rim, v)
        z = (
            10.21
            + 0.51 * np.sin(v * pi)
            - 3.36 * t**2
            - 3.61 * t**6
            - 2.4 * fade(v, 0.46, 0)
        )
        z = np.maximum(z, visage.locate(x, np.maximum(y, 143.5)) + 0.127)
        c = mix(
            rgb(base),
            rgb(salt),
            (0.21 + 0.19 * np.sin(96 * t + np.sin(4 * v)) + 0.41 * fade(v, 0.95, 0))[
                ..., None
            ],
        )
        m.surface(
            vec(x, y, z),
            color=c,
            mat=HAIR,
            swatch="hair",
            uv=(u, v * 0.31),
            bones=("Jaw", "Head", fade(abs(t), 0.61, 1)),
        )
        m.oval(
            (0, 144.49, 6.0),
            (5.56, 2.69, 3.66),
            m.select(14, 9, 6),
            m.select(9, 6, 4),
            mat=HAIR,
            swatch="hair",
            color=salt,
            bones="Jaw",
        )
        for s in [-1, 1]:
            m.sweep(
                [
                    (s * 8.76, 155.7, 2, 0.99, 0.73),
                    (s * 8.14, 151.18, 3.87, 1.55, 1.69),
                    (s * 7.21, 148.08, 4.98, 1.72, 1.77),
                    (s * 5.01, 144.98, 7.33, 1.73, 1.36),
                    (s * 2.41, 143.27, 8.32, 0.22, 0.39),
                ],
                m.select(9, 6, 4),
                m.select(10, 6, 4),
                swatch="hair",
                color=salt,
                mat=HAIR,
            )
    for s in [-1, 1]:
        m.sweep(
            [
                (0, 149.53, 9.66, 0.46, 0.28),
                (s * 1.16, 149.55, 9.95, 0.97, 0.5),
                (s * 2.93, 149.23, 9.32, 0.91, 0.66),
                (s * 4.26, 148.77, 8.14, 0.68, 0.49),
                (s * 4.86, 149.1, 7.22, 0.028, 0.021),
            ],
            m.select(9, 6, 4),
            m.select(13, 8, 5),
            color=base,
            mat=HAIR,
            swatch="hair",
        )


def distant_head(m, style):
    # Out in the village the whole head is only a few pixels tall. Keep
    # the same jaw line and eye placement but drop the eyelid rolls.
    m.group("face")
    start = len(m.parts)
    skin, hair, _ = dyes(m.name, style)
    m.bone = "Head"
    u, v = angles(12, 8)
    a = (u - 0.5) * 2 * pi
    y = np.interp(
        v,
        np.linspace(0, 1, 9),
        [143, 144.39, 146.93, 149, 151.41, 154, 156.55, 161, 166.51],
    )
    x = visage.loft(y, visage.WIDTH) * np.sin(a)
    c = visage.loft(y, visage.CENTER)
    z = (
        c
        + (visage.loft(y, visage.FRONT) - c) * np.cos(a)
        + visage.relief(x, y) * fade(abs(a), 1.67, 1.21)
    )
    m.surface(
        vec(x, y, z),
        swatch="complexion",
        color=rgb(skin) / rgb("fac19a"),
        mat=SKIN,
        uv=(u, (y - 143) / 24.1),
        closed=True,
        bones=("Head", "Jaw", fade(y, 149, 146.5)),
    )
    for s in [-1, 1]:
        m.oval(
            (s * 3.88, 155.46, 7.78),
            (2.05, 0.98, 1.17),
            6,
            3,
            yaw=-0.41 * s,
            color="382320",
            bones="Eyes",
        )
        if style in (1, 2, 5):
            m.oval(
                (s * 2, 149.32, 9.43),
                (2.56, 0.85, 0.97),
                5,
                3,
                color=hair,
                rot=-s * 0.12,
            )
    if style in (2, 5):
        m.oval(
            (0, 145.44, 4.15),
            (6.52, 3.59, 5.82),
            8,
            4,
            color=hair,
            swatch="hair",
            mat=HAIR,
        )
    for p, *_ in m.parts[start:]:
        shape(p, VILLAGERS[style])


def build(m, style, male):
    m.bone_at("Eyes", (0, 155.5, 7.7))
    m.bone_at("Jaw", (0, 149.25, 1.36))
    m.bone_at("Head", (0, 144.84, -1))
    if m.name not in DYES and not m.detail:
        distant_head(m, style)
        return
    name = m.name
    skin, hair, iris = dyes(name, style)
    local = name not in DYES
    params = FEATURES.get(name, VILLAGERS[style])
    start = len(m.parts)
    # Reserve the densest facial sampling for conversations. Workers have
    # a lighter head and one shared per-trade complexion swatch.
    lod = m.lod
    if local:
        m.lod = min(lod + 1, 2)
        m.near = False
        m.detail = not lod
    visage.head(m)
    m.lod, m.near, m.detail = lod, lod == 0, lod < 2
    first_eye = list(m.groups.values())[-2]
    second_eye = list(m.groups.values())[-1]
    for i in range(start, len(m.parts)):
        p, uv, c, mat, j, w, tri, soft = m.parts[i]
        if i in (first_eye, second_eye):
            if local:
                f = bell(np.abs(p[:, 0]), 3.78, 1.21)
                c = c * mix(1, np.minimum(rgb(iris) / rgb("9f8051"), 1.49), f[:, None])
        elif i < first_eye:
            if name == IRI:
                shade = (
                    bell(p[:, 0], 0, 2.22)
                    * bell(p[:, 1], 145.42, 1.58)
                    * fade(p[:, 2], 6, 8)
                )
                c = c * mix(1, 0.81, shade[:, None])
            if local:
                c = c * (rgb(skin) / rgb("fac19a"))
        elif i in (second_eye - 1, len(m.parts) - 1):
            col = rgb("583226" if name == BRAM else hair) * 0.77
            if style == 2 and local:
                col = rgb("654a39")
            c = c[:, 0:1] * 2.17 * col
            if name in (BRAM, KATE):
                s = -1 if name == BRAM else 1
                gap = bell(p[:, 0], s * (4.84 + 0.22 * (p[:, 1] - 158)), 0.143)
                c = mix(c, rgb("efae80"), gap[:, None])
            if name == BRAM:
                u, v = angles(m.select(15, 10, 6), m.select(4, 3, 2))
                u, v = u.ravel(), v.ravel()
                x = np.sign(p[:, 0]) * (1.03 + 5.98 * u)
                width = 1.36 * (0.5 + 0.5 * fade(u, 0, 0.095)) * (1 - 0.93 * u**1.69)
                y = 157.99 + 0.33 * np.sin(pi * u) - 0.53 * u + (v - 0.5) * width
                p[:] = vec(x, y, visage.locate(x, y) + 0.15 + 0.24 * np.sin(v * pi))
            elif male:
                p[:, 1] = 157.98 + (p[:, 1] - 157.98) * 1.51
        else:
            c = c * (rgb(skin) / rgb("fac19a"))
        m.parts[i] = (p, uv, c, mat, j, w, tri, soft)
    m.group("ears")
    for s in [-1, 1]:
        if name == KATE:
            ear_rim(m, s, skin)
        else:
            m.oval(
                (s * 8.72, 152.6, -0.06),
                (1.51, 2.61, 1.13),
                m.select(10, 7, 5),
                m.select(7, 5, 3),
                rot=-s * 0.26,
                color=skin,
                mat=SKIN,
            )
            if m.detail:
                m.oval(
                    (s * 9.21, 152.94, 0.64),
                    (0.73, 1.69, 0.47),
                    7,
                    4,
                    color=rgb(skin) * [0.89, 0.64, 0.61],
                    rot=-s * 0.22,
                    mat=SKIN,
                )
        if (not male and m.detail) or name == IRI and s < 0:
            earring(m, name, s)
    if name in (NELL, DELLA, IRI):
        smile_line(m, params[-2], "c45642" if name != NELL else "873433")
    if local and style in (1, 2, 5):
        beard(m, hair, rgb(hair) * 0.92, style != 1)
    if name == BRAM:
        source = m.parts[start][0].copy()
    for p, *_ in m.parts[start:]:
        shape(p, params)
        if name == KATE:
            impish(p)
    if name == BRAM:
        mender.sculpt(m.parts[start][0], source)
    if name in (NELL, BRAM, IRI):
        spectacles(m, name)
