"""Expression landmarks shared by the face mesh and its painted colour islands.
There is no portrait projection. Socket, lids, iris, the lip break and bridge
are sculpted and shaded independently, with a single continuous jaw surface.
"""

from paint import grain, lay, mul
from studio import SATIN, SKIN, angles, bell, fade, mix, np, pi, rgb, vec

# Stations through chin, jaw, temples and crown, in centimetres.
Y = [
    143.0,
    143.4,
    144.25,
    145.4,
    146.7,
    148.7,
    150.9,
    153,
    155.5,
    158,
    160,
    162.8,
    165,
    166.4,
    167.1,
]
WIDTH = [
    0.38,
    2.08,
    3.46,
    4.77,
    6.07,
    7.31,
    8.38,
    9.03,
    9.18,
    9.29,
    9.21,
    8.42,
    6.5,
    4,
    0.16,
]
FRONT = [
    6.76,
    7.86,
    8.69,
    8.84,
    8.76,
    9.13,
    9.17,
    8.94,
    8.63,
    9.54,
    9.42,
    8.11,
    6,
    3.76,
    -0.54,
]
CENTER = [
    6.27,
    5.18,
    4.26,
    3.06,
    1.56,
    0.18,
    -0.17,
    -0.44,
    -0.65,
    -0.96,
    -1.1,
    -1.12,
    -1.06,
    -1.05,
    -0.7,
]
EYELINE = 155.43


def loft(y, values):
    # Cubic interpolation stops planar bands at the lower jaw and eye socket.
    p = np.asarray(values)
    keys = np.asarray(Y)
    k = np.clip(np.searchsorted(keys, y) - 1, 0, len(keys) - 2)
    delta = keys[k + 1] - keys[k]
    t = np.clip((y - keys[k]) / delta, 0, 1)
    slope = np.gradient(p, keys)
    return mix(p[k], p[k + 1], t * t * (3 - 2 * t)) + t * (1 - t) * delta * mix(
        slope[k], -slope[k + 1], t
    )


def lip_break(x):
    t = np.clip(x / 3.48, -1, 1)
    return (
        147.97
        + 0.76 * t * t
        + 0.041 * bell(abs(x), 0.71, 0.48)
        - 0.027 * bell(x, 0, 0.4)
    )


def relief(x, y):
    q = abs(x)
    cheek = 1.28 * bell(q, 4.98, 2.81) * bell(y, 152.68, 2.19)
    brow = 0.62 * bell(q, 4.23, 2.39) * bell(y, 157.34, 1.27)
    socket = -0.66 * bell(q, 4.21, 2.22) * bell(y, EYELINE, 1.18)
    # Broader rounded tip, gentle alar wings and a subtle hollow at the root.
    bridge = 1.38 * bell(x, 0, 1.05 + 0.28 * fade(y, 154, 150)) * bell(y, 153.47, 3.27)
    bridge += 1.48 * bell(x, 0, 1.23) * bell(y, 151.27, 1.16)
    bridge += 1.04 * bell(q, 1.31, 0.59) * bell(y, 150.85, 0.72)
    bridge -= 0.15 * bell(q, 1.98, 0.36) * bell(y, 150.83, 0.51)
    bridge -= 0.18 * bell(q, 1.08, 0.32) * bell(y, 150.42, 0.24)
    bridge -= 0.147 * bell(x, 0, 0.31) * bell(y, 149.62, 0.71)
    t = y - lip_break(x)
    mask = fade(q, 3.63, 1.41)
    mouth = 0.56 * bell(q, 1, 2.63) * bell(y, 148.16, 1.81)
    mouth += mask * (
        0.37 * bell(t, 0.37, 0.53)
        + 0.265 * bell(t, -0.51, 0.51)
        - 0.15 * bell(t, 0, 0.185)
    )
    mouth -= (
        0.28 * bell(q, 3.43, 0.57) * bell(y, 148.64, 0.61)
        + 0.213 * bell(t, -1.27, 0.53) * mask
    )
    return cheek + brow + socket + bridge + mouth


def locate(x, y):
    a = np.arcsin(np.clip(x / loft(y, WIDTH), -1, 1))
    c = loft(y, CENTER)
    return c + (loft(y, FRONT) - c) * np.cos(a) + relief(x, y)


def cheek_tone(u, v, *, base_only=False):
    # Place gradients in the same parametric space as the sculpture.
    a = (u - 0.5) * 2 * pi
    y = 143 + v * 24.1
    x = loft(y, WIDTH) * np.sin(a)
    q = abs(x)
    face = fade(abs(a), 1.53, 0.96)
    c = mul("fac19a", 0.992 + 0.007 * grain(u, v))

    def shade(col, opacity):
        nonlocal c
        c = lay(c, col, opacity * face)

    shade("ffddbc", 0.38 * bell(x, 0, 6) * bell(y, 154, 9.35))
    shade(
        "b7674b",
        0.22 * fade(q, 5.9, 9)
        + 0.18 * bell(y, 143.3, 0.84)
        + 0.22 * fade(y, 159.6, 162.8),
    )
    shade("ffe2b7", 0.35 * bell(q, 4.42, 1.81) * bell(y, 153.07, 1.02))
    shade("d4875d", 0.13 * bell(q, 5.38, 2.11) * bell(y, 151.48, 1.61))
    # Lids carry the edge contrast. The surrounding skin only gets soft ambient shadow.
    shade("8f4f38", 0.29 * bell(q, 4.07, 2.65) * bell(y, 156.56, 1.42))
    shade("915130", 0.09 * bell(q, 4.17, 2.28) * bell(y, 154.36, 0.42))
    shade("ffefc9", 0.19 * bell(q, 3.91, 2.31) * bell(y, 157.74, 0.56))
    shade("8c4831", 0.22 * bell(q, 1.27, 0.67) * bell(y, 152.65, 1.98))
    shade("ffedc6", 0.29 * bell(x, 0, 0.54) * bell(y, 152.64, 1.99))
    shade("c87952", 0.32 * bell(x, 0, 1.52) * bell(y, 150.65, 0.57))
    shade("ffdcb0", 0.53 * bell(x, -0.12, 0.66) * bell(y, 151.44, 0.33))
    shade(
        "793a2b",
        0.85
        * bell(q, 1.05, 0.377)
        * bell(y, 150.49 + 0.21 * (q - 1) - 0.71 * (q - 1) ** 2, 0.097),
    )
    shade("a95542", 0.19 * bell(x, 0, 1.61) * bell(y, 150.22, 0.19))
    shade("ad674b", 0.21 * bell(q, 1.74, 0.18) * bell(y, 150.89, 0.35))
    shade("ffdbb0", 0.33 * bell(q, 1.41, 0.32) * bell(y, 150.98, 0.18))
    shade("96503a", 0.17 * bell(q, 3.4, 0.49) * bell(y, 148.57, 0.47))
    if base_only:
        return c
    # A cupid's bow, softened corners, a slight asymmetric smile and a fuller lower lip.
    d = y - lip_break(x)
    length = fade(q, 3.59, 1.32)
    top = (0.56 + 0.16 * bell(q, 0.76, 0.59) - 0.04 * bell(x, 0, 0.51)) * length
    bottom = (0.36 + 0.49 * bell(q, 0, 2.14)) * fade(q, 3.46, 1.58)
    shade("b46d54", 0.35 * bell(d, -0.97, 0.26) * bell(q, 0, 1.49))
    shade("fff2cf", 0.41 * bell(d, top + 0.058, 0.079) * fade(q, 2.91, 1.95))
    shade(
        "b95647",
        fade(d, top + 0.079, top - 0.05) * fade(d, -0.15, 0.04) * fade(q, 3.68, 3.08),
    )
    shade(
        "de7964",
        fade(d, -bottom - 0.09, -bottom + 0.037)
        * fade(d, 0.04, -0.12)
        * fade(q, 3.56, 3.09),
    )
    shade("ffac8c", 0.69 * bell(d, -0.42, 0.16) * bell(x, -0.21, 1.31))
    shade("75342b", 0.87 * bell(d, 0, 0.083 + 0.043 * length) * fade(q, 3.66, 3.29))
    shade("75392b", 0.77 * bell(q, 3.42, 0.14) * bell(d, 0, 0.127))
    # Deliberately sparse, uneven freckles instead of skin noise.
    for xx, yy, r in [
        (-5.88, 152, 0.108),
        (-5.12, 151.76, 0.077),
        (-4.49, 152.31, 0.076),
        (-5.3, 152.63, 0.053),
        (4.72, 152.18, 0.075),
        (5.27, 151.77, 0.091),
        (5.92, 152.25, 0.117),
        (4.17, 151.87, 0.05),
        (6.27, 151.53, 0.061),
        (-2.73, 152.08, 0.054),
        (2.24, 152.19, 0.066),
    ]:
        shade("a25432", 0.59 * bell(x, xx, r) * bell(y, yy, r))
    return c


def hazel(u, v):
    x = (u - 0.5) * 5.84
    y = (v - 0.5) * 3.44
    r = np.hypot(x, y)
    a = np.arctan2(y, x)
    c = mul("fff6df", 0.89 + 0.072 * bell(x, 0, 1.72))
    depth = np.sin(a * 33 + r * 6) + 0.63 * np.cos(a * 47 - r * 9)
    iris = mul("677b3a", 1 + 0.092 * depth)
    iris = lay(iris, "cf9a3e", 0.79 * bell(r, 0.834, 0.23))
    iris = lay(iris, "393220", fade(r, 1.12, 1.33))
    iris = lay(iris, "151821", fade(r, 0.87, 0.74))
    iris = lay(iris, "cbdb66", 0.43 * bell(r, 0.99, 0.18) * bell(y, -0.85, 0.53))
    c = mix(c, iris, fade(r, 1.38, 1.303)[..., None])
    c = lay(c, "392638", 0.48 * fade(y, 0.32, 1.29))
    c = lay(c, "a4c1be", 0.27 * bell(r, 0.91, 0.19) * bell(y, 0.68, 0.36))
    for px, py, w in [(-0.42, 0.51, 0.234), (-0.76, 0.25, 0.073), (0.51, -0.54, 0.107)]:
        c = lay(c, "fffef2", fade(np.hypot(x - px, y - py), w + 0.029, w - 0.021))
    return c


# Small portrait patches spend most of their texels on the front of the
# head. The inverse is used to paint the lips in the same coordinates.
def portrait_u(a):
    return 0.5 + 0.5 * np.tanh(a) / np.tanh(pi)


def portrait_angle(u):
    return np.arctanh((2 * u - 1) * np.tanh(pi))


def head(m, *, bare_crown=False, worker_brow=None, swatch="complexion"):
    m.group("face")
    m.bone = "Head"
    n = m.select(48, 28, 14)
    rear = m.select(14, 10, 6)
    rows = [
        143,
        143.19,
        143.4,
        143.79,
        144.25,
        144.81,
        145.4,
        145.98,
        146.46,
        146.87,
        147.16,
        147.47,
        147.8,
        147.98,
        148.22,
        148.48,
        148.74,
        149.13,
        149.44,
        149.94,
        150.2,
        150.47,
        150.76,
        151,
        151.33,
        151.68,
        152,
        152.46,
        153,
        153.7,
        154.39,
        154.82,
        155.24,
        155.59,
        156.11,
        156.52,
        157,
        157.64,
        158.26,
        159.2,
        160,
        161.4,
        162.8,
        165,
        166.4,
        167.1,
    ]
    if not m.near:
        rows = sorted(
            Y
            + [
                144.81,
                146.22,
                147.42,
                147.98,
                148.42,
                150.22,
                150.72,
                151.46,
                152.21,
                154.39,
                156.31,
                157,
            ]
        )
    if not m.detail:
        rows = sorted(Y + [147.98, 151.46])
    if bare_crown:
        # Keep the facial grid, including the final UV row used by
        # FieldExpressions. Redistribute only the stations above the brow.
        temples = [y for y in rows if y <= 158]
        rows = temples + list(np.linspace(158, 167.1, 1 + len(rows) - len(temples))[1:])
    t = np.linspace(-1, 1, n + 1)
    angles_front = (0.544 * t + 0.456 * t**3) * pi / 2
    back = np.linspace(pi / 2, pi, rear // 2 + 1)[1:]
    a, y = np.meshgrid(np.r_[-back[::-1], angles_front, back], rows)
    x = loft(y, WIDTH) * np.sin(a)
    c = loft(y, CENTER)
    z = c + (loft(y, FRONT) - c) * np.cos(a) + relief(x, y) * fade(abs(a), 1.67, 1.21)
    if bare_crown:
        crown = y > 158
        b = (y[crown] - 158) * ((pi / 2 - 0.0001) / 9.1)
        x[crown] = 9.29 * np.cos(b) * np.sin(a[crown])
        z[crown] = -0.96 + 10.5 * np.cos(b) * np.cos(a[crown])
        y[crown] = 158 + 9.78 * np.sin(b)
    q = abs(x)
    jaw = fade(y, 148.64, 147.19) * fade(q, 7.9, 3.11) * fade(abs(a), 2.85, 1.31)
    m.surface(
        vec(x, y, z),
        closed=True,
        swatch=swatch,
        mat=SKIN,
        uv=(
            portrait_u(a) if worker_brow is not None else 0.5 + a / (2 * pi),
            np.minimum(1, (y - 143) / 24.1),
        ),
        bones=("Head", "Jaw", jaw),
    )
    for s in [-1, 1]:
        orbit(m, s, worker_brow=worker_brow)


def orbit(m, s, *, worker_brow=None):
    workman = worker_brow is not None
    # A domed cornea enclosed by a raised, tapered upper and lower margin.
    # The dome uses its own UVs so highlights stay round at oblique angles.
    m.group("eye")
    cx = 3.93
    radius = 2.23

    def dome(t, h):
        x = s * (cx + radius * t)
        mid = EYELINE + 0.167 * t + 0.1 * t * t
        height = np.power(np.maximum(0.0004, 1 - t * t), 0.71)
        if workman:
            # A low upper lid with a straighter inner half. Keep the lower
            # lid rounded so the eye still opens naturally when blinking.
            mid = EYELINE + 0.034 * t - 0.013 * t * t
            top = 0.81 - 0.115 * t + 0.085 * np.abs(t)
            y = mid + height * mix(-0.69, top, h)
        else:
            y = mid + height * mix(-0.763, 1.032, h)
        z = locate(x, y)
        # Roll the outer edge into the temple while the centre sits in front of the socket.
        depth = (
            8.36
            - 0.885 * t
            - 0.71 * t * t
            - 0.412 * t**4
            - 0.261 * (y - EYELINE) ** 2
            - 0.09 * t * (y - EYELINE)
        )
        return vec(x, y, np.maximum(depth, z + 0.087))

    segments = m.select(20, 12, 8)
    u, v = angles(segments, m.select(8, 5, 3))
    p = dome(u * 2 - 1, v)
    uv = (
        0.5 + (p[..., 0] - s * (cx - 0.191)) / 4.92,
        0.5 + (p[..., 1] - EYELINE - 0.102) / 3.03,
    )
    if workman:
        # Narrow the iris without pulling its center out towards the temple.
        # Ease the white of the eye into the ends of its atlas patch. A
        # linear scale all the way to the corners would sample the hair.
        offset = (p[..., 0] - s * (cx - 0.155)) / 4.09
        margin = 0.18
        outer = np.maximum(abs(offset) - (0.5 - margin), 0)
        offset += np.sign(offset) * (margin * np.tanh(outer / margin) - outer)
        uv = (0.5 + offset, 0.5 + (p[..., 1] - EYELINE - 0.055) / 2.81)
    m.surface(p, mat=SATIN, bones="Eyes", flip=s < 0, swatch="hazel", uv=uv)
    # Fold the lid outward at its rim and ease it into the orbital plane.
    for top in [False, True]:
        sign = 1 if top else -1
        u, v = angles(segments, m.select(4, 3, 2))
        t = u * 2 - 1
        width = 0.028 + np.power(np.maximum(0.001, 1 - t * t), 0.46)
        rim = dome(t, float(top))
        x = rim[..., 0] + s * 0.17 * t * v
        y = rim[..., 1] + v * sign * width * (0.72 if top else 0.31)
        z = mix(rim[..., 2] + 0.022, locate(x, y) - 0.113, v**1.12) + 0.065 * np.sin(
            pi * v
        )
        p = vec(x, y, z)
        lid = mix(
            rgb("c68260" if top else "f0ad80"),
            rgb("f7bb93"),
            fade(v, 0.1, 0.84)[..., None],
        )
        if workman and top:
            lid = mix(rgb("9c593c"), rgb("b67b55"), fade(v, 0.15, 0.8)[..., None])
        m.surface(
            p, mat=SKIN, bones=("Eyes", "Head", v**2), color=lid, flip=s * sign < 0
        )
        if top or m.detail:
            # A single taper with the flick just outside the eye.
            ts = np.linspace(-1, 1, segments + 1)
            path = dome(ts, float(top))
            path[:, 2] += 0.085
            path[:, 1] += sign * 0.034
            w = (0.025 + (0.132 if top else 0.009) * (1 - ts**2) ** 0.58) * (
                0.92 + 0.41 * ts
            )
            if workman:
                # The lid line ends at the actual corner, with no lash wing.
                w = 0.008 + (0.072 if top else 0.013) * (1 - ts**2) ** 0.67
            elif top:
                end = path[-1] + [s * 0.49, 0.34, -0.28]
                path = np.vstack((path, end))
                w[-2] = 0.101
                w = np.r_[w, 0.005]
            else:
                w *= fade(ts, -0.73, 0.28)
            m.sweep(
                [(*pt, r, r) for pt, r in zip(path, w)],
                m.select(5, 4, 3),
                len(path) - 1,
                bones="Eyes",
                color=("543124" if workman else "392026") if top else "a26141",
            )
    # Brows use the head bone, independent of blinking.
    u, v = angles(m.select(15, 10, 6), m.select(4, 3, 2))
    if workman:
        height, thickness, arch = worker_brow
        # Full inner edge and a short tail that follows the temple.
        x = s * (1.09 + 5.66 * u + (0.14 + 0.34 * v) * (1 - u) ** 4)
        width = thickness * (0.49 + 0.51 * fade(u, 0, 0.17)) * (1 - 0.91 * u**2.36)
        y = height + arch * np.sin(u * pi) + 0.21 * u - 0.37 * fade(u, 0.58, 1)
        y += (v - 0.48) * width
        z = locate(x, y) + 0.148 + 0.084 * np.sin(v * pi)
    else:
        x = s * (1.24 + 5.51 * u)
        width = (0.133 + 0.596 * np.maximum(0, np.sin(pi * u**0.61)) ** 0.65) * (
            1 - 0.42 * u
        )
        y = 157.75 + 0.66 * np.sin(u * 3.05) - 0.22 * u + (v - 0.44) * width
        z = locate(x, y) + 0.127 + 0.082 * np.sin(v * pi)
    m.surface(
        vec(x, y, z), flip=s < 0, color=mix(rgb("643020"), rgb("9c502c"), v[..., None])
    )
