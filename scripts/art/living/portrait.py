"""Individual sculpting on the field portrait's shared facial landmarks."""

import mender
import numpy as np
import visage
from anatomy import pebble
from studio import BONES, METAL, SATIN, SKIN, angles, bell, fade, mix, pi, rgb, vec
from wardrobe import (
    BEN,
    BRAM,
    DELLA,
    DYES,
    IRI,
    KATE,
    MARA,
    NELL,
    OWEN,
    TESS,
    VILLAGE_MEN,
    dyes,
)

# Jaw breadth, cheek volume, chin length, eye opening, inclination of the
# eyes, brow attitude, nose breadth, bridge height, grin and dimple.
FEATURES = {
    MARA: (-0.01, 0.63, -0.76, 1.055, 0.108, 0.43, 1.11, 0.11, 1.12, 0.56),
    OWEN: (0.245, 0.91, 0.35, 0.875, -0.135, 0.44, 1.56, 0.39, 1.04, -0.12),
    TESS: (0.045, -0.15, 0.74, 0.934, 0.11, 0.05, 1.36, -0.08, 0.51, -0.32),
    BEN: (0.115, 0.04, 1.61, 1.018, 0.039, 0.26, 1.033, 0.49, 1.02, 0.42),
    NELL: (-0.01, 0.39, -1.22, 1.19, 0.034, 0.51, 1.28, -0.27, 1.03, 0.25),
    BRAM: (0.205, 0.22, 1.15, 0.794, -0.062, 0.11, 1.43, 0.51, 0.64, 0.19),
    IRI: (0.08, -0.18, 1.06, 0.98, -0.07, 0.33, 0.96, 0.67, 0.67, 0.29),
    DELLA: (-0.07, 0.27, -0.44, 1.093, 0.067, 0.19, 0.98, -0.07, 0.78, -0.12),
    KATE: (0.005, 0.046, 0.35, 1.136, -0.094, 0.39, 1.099, 0.529, 0.19, 0.4),
}
VILLAGERS = (
    (0.11, 0.52, -1.0, 1.07, 0.19, 0.32, 1.14, -0.51, 0.0, 0.22),
    (0.20, 0.03, 1.24, 0.908, 0.024, -0.025, 1.25, 0.51, 0.0, -0.355),
    (0.065, 0.17, 0.87, 0.944, -0.024, 0.043, 1.29, 0.565, 0.0, -0.09),
    (0.09, 0.64, -0.31, 1.14, -0.13, 0.38, 0.94, -0.2, 0.0, -0.12),
    (0.0, -0.04, 0.11, 0.93, 0.25, -0.24, 0.92, 0.21, 0.0, 0.23),
    (0.311, 0.22, 1.32, 0.915, -0.055, 0.02, 1.61, 0.19, 0.0, 0.248),
)


# Zero-based appearance slots. Keep the copper crop youthful, the man with
# waves more tapered and the short coils broad-faced with a softer smile.
# Brow height, thickness, arch, ridge depth, chin breadth and corner drop.
WORKMEN = {
    1: (157.32, 0.875, 0.29, 0.23, 0.11, 0.113),
    2: (157.41, 0.96, 0.185, 0.26, 0.071, 0.20),
    5: (157.31, 0.994, 0.09, 0.28, 0.196, 0.132),
}


def workman_planes(p, style):
    _, _, _, ridge, breadth, drop = WORKMEN[style]
    x, y, z = p.T.copy()
    q = abs(x)
    front = fade(z, 1.3, 5.6)
    # Keep the hairline, ears, neck junction and head pivot in place.
    orbit = bell(q, 3.88, 3.1) * front
    p[:, 2] += orbit * (ridge * bell(y, 157.44, 1.17) - 0.20 * bell(y, 155.49, 0.8))
    p[:, 2] += ridge * bell(x, 0, 1.45) * bell(y, 154.53, 2.49) * front
    # Flatten the upper lip and bring down the raised outer corners. Leave
    # a little more depth at the center of the lower lip on the broad face.
    seam = y - visage.lip_break(x)
    mouth = front * fade(q, 5.11, 3.44) * bell(seam, 0, 1.48)
    p[:, 1] -= mouth * (drop * np.minimum(1, q / 3.46) ** 2 + 0.12)
    p[:, 2] -= mouth * (
        0.125 * bell(seam, 0.34, 0.58)
        + (-0.05 if style == 5 else 0.065) * bell(seam, -0.43, 0.54)
    )
    p[:, 0] -= x * mouth * (0.063 if style == 1 else 0.012)
    # Adjust the chin separately from the corner below the ear so the
    # chestnut-haired look can taper below fuller cheeks.
    chin = bell(y, 144.14, 2.02) * front
    corner = bell(y, 147.3, 2.53) * fade(q, 3.13, 6.35) * fade(z, -1.7, 0.98)
    p[:, 0] += breadth * x * (chin * fade(q, 7.8, 3.38) + 0.122 * corner)
    p[:, 2] += chin * (0.13 + 0.72 * ridge) * fade(q, 5.4, 2.72)
    p[:, 2] -= ridge * bell(q, 5.53, 1.44) * bell(y, 149.49, 1.83) * front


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


# The approved B studies were measured on the finished face in centimetres.
# Keep the painted lip, cheek transition and enamel in the same coordinates.
SMILE_REDUCTION = {NELL: 0.14, IRI: 0.10, BEN: 0.10}


def fit_smile(points, reduction):
    x, y, z = points.T
    influence = fade(abs(x), 6.90, 3.94) * fade(abs(y - 147.97), 2.97, 1.24)
    x *= 1 - reduction * influence * (z >= 4)


def smile_line(m, amount, color):
    # Place the dark corners and warm enamel on a curved band following
    # the mouth line. The upper edge stays anchored while the jaw moves.
    u, v = angles(m.select(28, 16, 9), m.select(8, 5, 3))
    t = (u - 0.5) * 2
    x = 3.44 * t
    f = np.maximum(0.001, 1 - t * t) ** 0.99
    # Tess keeps the length and tilt of her relaxed smile. Bring up the
    # lower edge and soften the exposed enamel without moving the corners.
    if m.name == TESS:
        amount *= 0.66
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


def ear_point(s, lateral, height, depth, pierced=True):
    """Local helix coordinates, shared by the ear shell and the piercing."""
    x = 8.93 + 0.49 * ((height - 152.62) / 2.628)
    # Turn the upper fold out at the front, clear of the hairline.
    turn = fade(height, 151.45, 153.35) if pierced and s < 0 else 0
    a = 0.657 - 0.492 * turn
    x = x + 0.48 * turn + np.sin(a) * lateral + np.cos(a) * depth
    z = 0.038 - np.cos(a) * lateral + np.sin(a) * depth
    return vec(s * x, height, z)


def ear_rim(m, s, skin):
    # A single curved shell, with a shallow bowl and rounded helix, gives
    # the two kinds of upper piercing a continuous surface to pass through.
    if m.name != KATE:
        u, v = angles(m.select(15, 10, 7), m.select(11, 7, 4))
    elif s < 0 and m.detail:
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
    relief = fade(y, 0.04, 0.24) if m.name == KATE and s < 0 else 0
    depth = (
        0.993 * depth
        + (0.176 + 0.198 * relief) * bell(r, 0.91, 0.185) * front
        - (0.455 + 0.084 * relief) * bowl
    )
    depth += 0.106 * bell(x, -0.33, 0.18) * bell(y, -0.071, 0.35) * front
    lateral = 1.423 * x * (1 + 0.15 * y)
    p = ear_point(s, lateral, 152.62 + 2.628 * y, depth, m.name == KATE)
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
    if name in (NELL, IRI, MARA):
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


def distant_head(m, style):
    # Out in the village the whole head is only a few pixels tall. Keep
    # the same jaw line and eye placement but drop the eyelid rolls.
    m.group("face")
    start = len(m.parts)
    skin, _, _ = dyes(m.name, style)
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
        swatch=VILLAGE_MEN.get(style, "complexion"),
        color=rgb(skin) / rgb("fac19a"),
        mat=SKIN,
        uv=(visage.portrait_u(a) if style in WORKMEN else u, (y - 143) / 24.1),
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
    for p, *_ in m.parts[start:]:
        if style in WORKMEN:
            workman_planes(p, style)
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
    # a lighter head and share the atlas for their trade.
    lod = m.lod
    if local:
        m.lod = min(lod + 1, 2)
        m.near = False
        m.detail = not lod
    workman = local and male
    visage.head(
        m,
        bare_crown=name == OWEN,
        worker_brow=WORKMEN[style][:3] if workman else None,
        swatch=VILLAGE_MEN[style] if workman else "complexion",
    )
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
            col = rgb({BRAM: "583226", MARA: "9a532b"}.get(name, hair)) * 0.77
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
            elif name == MARA:
                p[:, 1] = 157.99 + (p[:, 1] - 157.99) * 1.23 + 0.29 * np.sign(p[:, 0])
            elif workman:
                c *= 0.82 if style == 1 else 0.91
            elif male:
                p[:, 1] = 157.98 + (p[:, 1] - 157.98) * 1.51
        else:
            c = c * (rgb(skin) / rgb("fac19a"))
        m.parts[i] = (p, uv, c, mat, j, w, tri, soft)
    m.group("ears")
    for s in [-1, 1]:
        if name in (KATE, MARA, OWEN):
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
    if name in (NELL, DELLA, IRI, MARA, OWEN, TESS, BEN):
        smile_line(m, params[-2], "c45642" if name != NELL else "873433")
    if name in (BRAM, OWEN):
        source = m.parts[start][0].copy()
    for p, _, _, _, joints, *_ in m.parts[start:]:
        if workman:
            workman_planes(p, style)
        shape(p, params)
        if name in SMILE_REDUCTION and BONES.index("Jaw") in joints[0]:
            fit_smile(p, SMILE_REDUCTION[name])
        if name == KATE:
            impish(p)
    if name == BRAM:
        mender.sculpt(m.parts[start][0], source)
    if name == OWEN:
        import kettle

        kettle.cheeks(m.parts[start][0], source)
        kettle.moustache(m)
        kettle.spectacles(m)
    if name in (NELL, BRAM, IRI):
        spectacles(m, name)
