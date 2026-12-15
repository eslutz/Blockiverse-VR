"""Clara Vale. The bodice, chain, piping and brooches share the same dress form."""

import clara_head
from studio import (
    BONES,
    GLASS,
    METAL,
    SATIN,
    SKIN,
    angles,
    bell,
    columns,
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

SKIN_COLOR = "f9bd98"
GOLD = "eba33c"
# The selected projection in the model viewer. Its scale runs from 0 to 200.
REFERENCE_FIT = 145
FIT = REFERENCE_FIT


# Additional depth in centimetres over a fixed torso at fit 145, measured
# from the sternum to the side seam on each half of the body. The rows above
# and below the supported volume land flat on the ribcage.
# fmt: off
VOLUME = np.array([
    # y     0     .05   .12   .23   .38   .51   .65   .8   .98  1.2  1.4  pi/2
    [107, 0,    0,    0,    0,    0,    0,    0,    0,    0,    0,   0, 0],
    [109, 0.11, 0.12, 0.13, 0.16, 0.18, 0.17, 0.15, 0.12, 0.08, 0.0, 0, 0],
    [111, 0.62, 0.76, 0.91, 1.15, 1.35, 1.42, 1.37, 1.07, 0.54, 0.1, 0, 0],
    [113, 1.88, 2.31, 2.92, 3.62, 4.24, 4.49, 4.41, 3.68, 1.91, 0.4, 0, 0],
    [115, 3.31, 4.14, 5.11, 6.21, 6.96, 7.30, 7.13, 6.16, 3.62, 0.9, 0, 0],
    [117, 4.69, 5.87, 6.96, 7.94, 8.65, 8.97, 8.81, 7.77, 5.10, 1.4, 0, 0],
    [119, 5.46, 6.81, 7.88, 8.72, 9.55, 9.92, 9.68, 8.45, 5.75, 1.7, 0, 0],
    [121, 5.26, 6.73, 7.92, 8.85, 9.78,10.20, 9.92, 8.58, 5.75, 1.7, 0, 0],
    [123, 4.43, 5.92, 7.15, 8.28, 9.25, 9.60, 9.28, 7.86, 4.99, 1.4, 0, 0],
    [125, 2.44, 3.62, 5.21, 6.57, 7.79, 8.03, 7.77, 6.41, 3.78, 0.8, 0, 0],
    [127, 0.65, 1.25, 2.53, 4.18, 5.87, 6.24, 5.88, 4.54, 2.24, 0.4, 0, 0],
    [129, 0.03, 0.12, 0.65, 2.02, 3.54, 3.82, 3.35, 2.29, 0.86, 0.1, 0, 0],
    [131, 0,    0,    0.08, 0.59, 1.18, 1.25, 0.99, 0.53, 0.12, 0.0, 0, 0],
    [133, 0,    0,    0,    0,    0,    0,    0,    0,    0,    0,   0, 0],
])
CROSS = np.array([0,.05,.12,.23,.38,.51,.65,.8,.98,1.2,1.4,pi/2])
# Station heights, half-width, back radius and front radius. These landmarks
# remain fixed at every fit, including at the waist and across both shoulders.
TORSO = np.array([
    [91,   16,    11.99, 11.99],
    [94,   14.7,  11.6,  11.6 ],
    [97,   14.5,  11.24, 11.24],
    [100,  14.7,  11.55, 11.17],
    [105,  15.48, 11.98, 11.02],
    [109,  15.92, 11.99, 10.23],
    [112,  16.35, 11.91,  9.71],
    [115,  17.34, 11.81,  9.31],
    [119,  18.18, 11.69,  9.13],
    [122,  18.17, 11.55,  9.13],
    [125,  17.84, 11.52,  9.27],
    [129,  17.73, 11.43,  9.02],
    [132,  18.33, 10.96,  8.49],
    [134,  16.28,  9.46,  7.92],
    [135.5,11.9,   8.34,  7.47],
    [137.5, 7,     6.97,  6.91],
    [140,   5.6,   5.99,  5.99],
    [144,   5.16,  5.38,  5.38],
    [149,   5.3,   5.37,  5.37],
])
# fmt: on


def cubic_basis(keys, value):
    # Four station interpolation, valid for the uneven spacing at the neckline.
    x = np.clip(value, keys[0], keys[-1])
    i = np.clip(np.searchsorted(keys, x) - 1, 0, len(keys) - 2)
    prev, after = np.maximum(i - 1, 0), np.minimum(i + 2, len(keys) - 1)
    span = keys[i + 1] - keys[i]
    t = (x - keys[i]) / span
    b = t * t * (3 - 2 * t)
    left = span * t * (1 - t) ** 2 / (keys[i + 1] - keys[prev])
    right = -span * t * t * (1 - t) / (keys[after] - keys[i])
    return ((prev, -left), (i, 1 - b - right), (i + 1, b + left), (after, right))


def upper(a):
    # Keep the open square with its gold V, then roll the edges into the straps.
    t = np.clip(abs(a) / 0.224, 0, 1)
    lip = (
        114.95
        + 7.05 * t**0.94
        + 0.61 * fade(abs(a), 0.201, 0.71)
        + 0.56 * bell(abs(a), 0.467, 0.231)
        + 1.59 * fade(abs(a), 0.78, 1.7)
    )
    inset = fade(abs(a), 0.71, 0.92) * fade(abs(a), 2.45, 2.23)
    return mix(lip, 119.25, inset)


def torso(a, y):
    """Return the fixed torso, with separate front and back radii."""
    w, back, front = columns(
        sum(TORSO[i, 1:] * k[..., None] for i, k in cubic_basis(TORSO[:, 0], y))
    )
    edge = np.cos(a)
    axis = np.interp(
        y, [91, 104, 111, 120, 134, 141, 149], [-0.6, -0.38, 0, 0, -0.6, -0.8, -0.68]
    )
    return w * np.sin(a), axis + edge * mix(back, front, fade(edge, -0.28, 0.28))


def form(a, y, cloth=False):
    a, y = np.broadcast_arrays(a, y)
    x, z = torso(a, y)
    edge = np.cos(a)
    q = abs(x)
    volume = 0
    vertical = cubic_basis(VOLUME[:, 0], y)
    for i, h in cubic_basis(CROSS, abs(a)):
        for j, k in vertical:
            volume += h * k * VOLUME[j, i + 1]
    scale = 1 + (REFERENCE_FIT - FIT) * 0.0021
    z += scale * np.maximum(0, volume) * fade(abs(a), 1.4, 1.28)
    # Support the centre from the inside. Sample the same section over
    # the ribcage for both layers, independent of the neckline or the fit.
    contact = 4  # 0.38 radians from the centre of the bodice
    depth = sum(k * VOLUME[j, contact + 1] for j, k in vertical)
    crest = torso(CROSS[contact], y)[1] + scale * depth
    middle = fade(edge, 0.1, 0.75) * fade(y, 108, 113)
    if cloth:
        # The embroidered front spans the centre, then rolls back at the lip.
        span = middle * fade(q, 7.4, 2.5)
        z += span * np.maximum(0, crest - z)
        ease = 0.27 * bell(y, 122.8, 2.81) * fade(edge, 0.1, 0.75)
        return vec(x * 1.031, y, z + 0.61 * edge + ease)
    support = middle * fade(y, 122.6, 116.65) * fade(q, 5, 1)
    z += support * np.maximum(0, crest - z - 0.14 - 0.29 * bell(q, 0, 1.32))
    # Round the upper volume into its own underside. This curve is smooth
    # across the centre and independent of the dress edge and its V.
    roll = 0.98 * bell(y, 125.11, 2.87) - 0.46 * bell(y, 122.09, 1.86)
    z += roll * fade(q, 0.77, 5.1) * fade(q, 16.3, 10.5) * fade(edge, 0, 0.84)
    z += fade(edge, 0.05, 0.72) * (
        0.36 * bell(y, 133 + 0.095 * q, 0.57) * bell(q, 8.11, 6.2)
        - 0.32 * bell(y, 135.59, 0.96) * bell(q, 0, 2.09)
        + 0.38 * bell(q, 3.57 - 0.29 * (144 - y), 0.85) * bell(y, 140, 3.41)
    )
    return vec(x, y, z)


def vest(a, y):
    return form(a, y, True)


def skin(m):
    m.group("collar and neck")
    m.bone = "Back"
    # Continuous horizontal rings extend under the bodice. Changing the
    # neckline must never create a matching crease in the surface behind it.
    half = np.linspace(0, pi, m.select(31, 18, 10) + 1)
    half = half - 0.72 * np.sin(half)
    rows = np.r_[
        np.linspace(110.5, 118.75, m.select(5, 4, 3), endpoint=False),
        np.linspace(118.75, 130, m.select(15, 9, 4), endpoint=False),
        np.linspace(130, 139.5, m.select(9, 6, 4), endpoint=False),
        np.linspace(139.5, 148.67, m.select(5, 4, 3)),
    ]
    a, y = np.meshgrid(np.r_[-half[:0:-1], half], rows)
    p = form(a, y)
    strength = (
        0.13 * bell(y, 138, 5)
        + 0.23 * fade(y, 142, 148)
        + 0.085 * fade(y, 123, 114)
        + 0.47 * bell(a, 0, 0.049) * bell(y, 121.26, 4.94)
        + 0.11 * bell(abs(a), 0.108, 0.091) * bell(y, 122.91, 3.72)
        + 0.22 * bell(abs(a), 0.49, 0.283) * bell(y, 122.33, 1.37)
    )
    m.surface(
        p,
        closed=True,
        bones=("Back", "Head", fade(y, 136, 147)),
        mat=SKIN,
        color=mix(
            mix(
                rgb(SKIN_COLOR),
                rgb("ffe0b4"),
                (0.38 * bell(y, 124.67, 2.64) * bell(abs(a), 0.39, 0.185))[..., None],
            ),
            rgb("b36446"),
            strength[..., None],
        ),
    )


def dress(m):
    m.group("bodice")
    m.bone = "Back"
    # Use the same bottom edge for the outer panel and the rolled piping.
    # The edge then turns over a rounded top into a darker inner facing.
    base = np.linspace(0, pi, m.select(29, 17, 11) + 1)
    corners = m.select(
        [0.038, 0.074, 0.112, 0.154, 0.194, 0.224, 0.265, 0.315],
        [0.076, 0.151, 0.224, 0.309],
        [0.123, 0.224, 0.309, 0.442, 0.697, 0.952],
    )
    half = np.sort(np.r_[0, corners, base[base > 0.35]])
    seam = np.r_[-half[:0:-1], half]
    top = upper(seam)
    a, v = np.meshgrid(seam, np.linspace(0, 1, m.select(20, 13, 9) + 1))
    # Maintain a consistent visible width along the diagonal parts of the V.
    width = 1 + 0.58 * fade(abs(seam), 0.277, 0.19)
    y = mix(94.5, top - 0.68 * width, 1 - (1 - v) ** 1.33)
    p = vest(a, y)
    m.surface(p, swatch="vest", uv=(0.5 + a / (2 * pi), (y - 94) / 36), closed=True)

    def facing(profile, colors, material):
        rows = (
            range(len(profile)) if m.near else ([0, 2, 4, 5] if m.detail else [0, 2, 5])
        )
        dy, offset = np.array(profile)[rows].T[:, :, None]
        a, y = np.broadcast_arrays(seam, top + dy * width)
        offset = offset * (1 + 1.06 * bell(a, 0, 0.169) * fade(-offset, 0.42, 0.93))
        direction = vec(np.sin(a), 0, np.cos(a))
        inset = fade(abs(a), 0.706, 0.91) * fade(abs(a), 2.44, 2.247)
        # Turn the trim under the sleeve from the panel's exact top row.
        if material == METAL:
            inset *= fade(dy, -0.68, -0.126)
        p = vest(a, y) + direction * (offset - 0.83 * inset)[..., None]
        pigment = np.stack([rgb(colors[i]) for i in rows])[:, None, :]
        m.surface(p, closed=True, color=pigment, mat=material)

    facing(
        [
            (-0.68, 0),
            (-0.61, 0.145),
            (-0.47, 0.231),
            (-0.18, 0.239),
            (-0.07, 0.135),
            (0.01, -0.065),
        ],
        ["a05a22", "d79235", "efab46", "ffbf54", "ffca64", "d88e35"],
        METAL,
    )
    # Run the last fold into the hidden torso so a player looking straight
    # down over the rim cannot see through an open shell at the base of the V.
    facing(
        [
            (0.01, -0.065),
            (0.078, -0.272),
            (0.093, -0.49),
            (-0.01, -0.745),
            (-0.58, -1.12),
            (-1.47, -2.26),
        ],
        ["ba7335", "ae733a", "8c542d", "53351a", "3a2a16", "251d14"],
        SATIN,
    )
    for s in [-1, 1]:
        shoulder(m, s)
        if m.detail:
            laces(m, s)


def armhole(m, s):
    # The same closed seam is used on the dress and on the linen sleeve.
    # Start under the arm, pass the back, crest the shoulder and return in front.
    t = np.linspace(-pi, pi, m.select(24, 16, 16) + 1)
    return vec(
        s * (17.57 - 1.09 * np.cos(t)),
        127.42 + 8.06 * np.cos(t),
        -0.42 + 7.32 * np.sin(t),
    )


def shoulder(m, s):
    m.group("shoulder band")
    opening = armhole(m, s)[::-1]
    count = len(opening) - 1
    # A single bias band from the front waist to the back waist. The width
    # changes direction over the shoulder instead of pinching at the crest.
    u = np.linspace(0, 1, m.select(7, 4, 2) + 1)

    def fitted(a, width, y, lift=0.39):
        t = a + (u - 0.5) * width * (1 if a < pi / 2 else -1)
        pad = lift + 0.09 * np.sin(pi * u) + m.select(0, 0.065, 0.21)
        return vest(s * t, y) + vec(s * np.sin(t) * pad, 0, np.cos(t) * pad)

    def crest(x0, x1, y0, y1, z0, z1):
        return vec(
            s * mix(x0, x1, u), mix(y0, y1, u) + 0.13 * np.sin(pi * u), mix(z0, z1, u)
        )

    shoulder_rows = [
        fitted(0.806, 0.232, 119.5),
        fitted(0.810, 0.232, 121.8),
        fitted(0.811, 0.237, 123.52),
        fitted(0.827, 0.258, 125.6),
        fitted(0.833, 0.293, 127.61),
        fitted(0.839, 0.331, 129.81),
        fitted(0.844, 0.367, 132.1),
        crest(11.16, 15.87, 135.04, 134.8, 5.21, 3.11),
        crest(11.34, 15.88, 136.57, 135.76, -0.44, -0.42),
        crest(11.43, 15.8, 134.91, 134.64, -6.03, -3.91),
        fitted(2.295, 0.36, 132.46),
        fitted(2.314, 0.34, 130.02),
        fitted(2.338, 0.316, 127.55),
        fitted(2.35, 0.302, 125.33),
        fitted(2.372, 0.293, 123.33),
        fitted(2.385, 0.289, 121.51),
        fitted(2.39, 0.287, 119.5),
    ]
    crown = np.stack(
        [curve(row, np.linspace(0, 1, count + 1)) for row in zip(*shoulder_rows)],
        axis=1,
    )
    crown[1:-1] += (crown[:-2] - 2 * crown[1:-1] + crown[2:]) * m.select(
        0.12, 0.044, 0.022
    )
    sections = m.select(14, 11, 9)

    def front(y):
        return fitted(
            0.74 + 0.05 * fade(y, 94, 109) + 0.016 * fade(y, 110, 119.5),
            0.264 - 0.032 * fade(y, 108, 119),
            y,
            0.31 + 0.18 * bell(y, 111.65, 3.15),
        )

    bottom = np.linspace(96.1, 119.5, sections, endpoint=False)
    p = np.stack(
        [
            *[front(y) for y in bottom],
            *crown,
            *[fitted(2.4, 0.287, y, 0.31) for y in bottom[::-1]],
        ]
    )
    # Map the braid by distance so the pattern continues across the cap.
    run = np.linalg.norm(np.diff(p, axis=0), axis=-1).mean(axis=1)
    v = np.r_[0, np.cumsum(run)] / run.sum()
    m.surface(p, swatch="strap", mat=SATIN, uv=(u, v[:, None]), flip=s < 0)

    # Turn the inside edge back into the dress. The green side inset fills
    # the gap between the outer braid and the entire sleeve opening.
    tangent = unit(np.gradient(p, axis=0))
    normal = unit(np.cross(np.gradient(p, axis=1), tangent)) * s
    inside = p[:, 0]
    lengthwise = unit(p[:, 1] - p[:, 0])
    inner = np.stack(
        [
            inside
            - normal[:, 0] * (0.67 + 1.23 * fade(inside[:, 1:2], 119, 125))
            + lengthwise * 0.14,
            inside - normal[:, 0] * 0.24 - lengthwise * 0.065,
            inside,
        ],
        axis=1,
    )
    m.surface(
        inner,
        color=np.stack([rgb(k) for k in ("352219", "8e481a", "dca648")]),
        flip=s < 0,
    )
    m.group("armhole inset")
    across = np.linspace(0, 1, m.select(5, 3, 2) + 1)[None, :]
    panel = mix(crown[:, -1:, :], opening[:, None, :], across[..., None])
    t = np.linspace(pi, -pi, count + 1)[:, None]
    depth = np.sin(across * pi) * np.sin(t) ** 2
    panel += vec(s * depth * 0.62, 0.14 * depth, 0.28 * depth * np.sin(t))
    # At the two underarm corners blend onto the actual side contours.
    # A straight chord would cut the fabric through the shoulder blade.
    for i, endpoint in [(0, 0.922), (-1, 2.2465)]:
        arc = s * mix(endpoint, pi / 2, across[0])
        bend = vest(arc, 119.5) + vec(np.sin(arc), 0, np.cos(arc)) * 0.47
        delta = bend - panel[i]
        delta -= mix(delta[0], delta[-1], across.T)
        weight = fade(t * (1 if i == 0 else -1), 0.53 * pi, 0.99 * pi)
        panel += delta[None, :, :] * weight[..., None]
    m.surface(
        panel,
        swatch="vest",
        uv=(0.283 + 0.025 * across, 0.61 - 0.12 * np.cos(t)),
        color=vec(1 - 0.27 * across, 1 - 0.29 * across, 1 - 0.26 * across),
        flip=s < 0,
    )

    # Continue the inset into the side panel below the arm. Both halves
    # share the low point of the sleeve opening. Tuck the return inside
    # the bodice well below its upper edge so there is no open seam.
    hem = np.concatenate([panel[0], panel[-1, -2::-1]])
    path = s * np.r_[mix(0.922, pi / 2, across[0]), mix(pi / 2, 2.2465, across[0, 1:])]
    radial = vec(np.sin(path), 0, np.cos(path))
    lower = np.stack(
        [vest(path, 117.42) - 0.38 * radial, vest(path, 118.56) + 0.32 * radial, hem]
    )
    m.surface(
        lower,
        swatch="vest",
        uv=(
            0.283 + np.linspace(0, 0.025, len(hem)),
            np.array([0.64, 0.655, 0.665])[:, None],
        ),
        color="e3dbbd",
        flip=s < 0,
    )

    j = sections + round(count * 0.125)
    i = len(u) // 2
    origin = mix(p[j, -i - 1], p[j, i], 0.5)
    normal = unit(0.74 * normal[j, i] + 0.26 * vec(0, 0.05, 1))
    across = unit(np.cross(tangent[j, i], normal))
    up = unit(np.cross(normal, across))
    brooch(m, origin, across, up, normal)


def brooch(m, origin, across, up, normal):
    # The pin lies in a plane tangent to the actual band on either side.
    m.group("sun pin")

    def local(p, u, v):
        x, y, z = columns(p)
        return (
            origin + x[..., None] * across + y[..., None] * up + z[..., None] * normal
        )

    if not m.detail:
        m.oval(
            (0, 0, 0.49),
            (2.29, 2.29, 0.88),
            7,
            3,
            color="efa53b",
            mat=METAL,
            deform=local,
        )
        return
    for r, z, d, paint in [
        (2.39, 0.24, 0.39, "743914"),
        (2.24, 0.46, 0.42, GOLD),
        (1.93, 0.66, 0.34, "a25a23"),
        (0.86, 1.06, 0.65, "ffc554"),
    ]:
        m.oval(
            (0, 0, z),
            (r, r, d),
            m.select(16, 10),
            4,
            color=paint,
            mat=METAL,
            deform=local,
        )
    if m.near:
        for a in np.arange(10) * pi / 5:
            m.oval(
                (1.36 * np.sin(a), 1.36 * np.cos(a), 0.96),
                (0.2, 0.37, 0.19),
                5,
                3,
                color="ffe28c",
                mat=METAL,
                rot=-a,
                deform=local,
            )


def laces(m, s):
    m.group("side laces")

    def point(side, y, rise):
        a = s * (1.165 + 0.168 * side)
        return vest(a, y) + vec(np.sin(a) * rise, 0, np.cos(a) * rise)

    # Leather tabs under the eyelets sew down at the belt and armhole.
    for side in [-1, 1]:
        u, v = angles(4 if m.near else 2, m.select(17, 10))
        y = 97 + 22 * v
        ridge = fade(v, 0, 0.075) * fade(v, 1, 0.935)
        p = point(side + (u - 0.5) * 0.55, y, 0.26 * ridge - 0.15 * abs(2 * u - 1) ** 4)
        m.surface(p, swatch="leather", color="bd935d", flip=s < 0)
        for i in range(5):
            y = 99.8 + 4.35 * i
            m.oval(
                point(side, y, 0.27),
                (0.46, 0.46, 0.46),
                m.select(6, 4),
                3,
                color="e6a743",
                mat=METAL,
            )
        for i in range(4):
            t = np.linspace(0, 1, m.select(7, 5))
            cord = point(
                side * (t * 2 - 1),
                99.8 + 4.35 * (i + t),
                0.38 + (0.13 + 0.18 * side) * np.sin(pi * t),
            )
            m.strand(cord, 0.19, "ce8646", n=4)


def necklace(m):
    m.group("pendant")
    m.bone = "Back"
    # A rigid setting sits across the hollow. Draw the chain taut from its
    # bail to the collar so the chain bridges the dip instead of tracing it.
    base = form(0.074, 124.36)[..., 2] + 0.92
    tilt = 0.619
    center = vec(0, 124.36, base)
    up = vec(0, np.cos(tilt), -np.sin(tilt))
    forward = vec(0, np.sin(tilt), np.cos(tilt))
    bail = center + 2.22 * up + 0.26 * forward
    for s in [-1, 1]:

        def node(t, s=s):
            t = t**1.44
            a = s * (0.011 + (pi - 0.011) * t)
            y = bail[1] + (137.34 - bail[1]) * (1 - (1 - t) ** 6.07)
            x, y, z = form(a, y) + vec(0.31 * np.sin(a), 0, 0.32 * np.cos(a))
            span = abs(x) / 8.25
            taut = mix(bail[2], 6.94, span)
            contact = (z + taut + np.sqrt((taut - z) ** 2 + 0.15)) * 0.5
            return vec(x, y, mix(z, contact, fade(t, 0.18, 0.11)))

        length = m.select(39, 22, 14)
        path = [node(t) for t in np.linspace(0, 1, length)]
        m.strand(
            path, 0.161 if m.detail else 0.218, GOLD, n=m.select(5, 4, 3), mat=METAL
        )
        if m.near:
            for t in np.linspace(0.055, 0.91, 15):
                m.oval(node(t), (0.219, 0.24, 0.219), 5, 3, color="ffcd55", mat=METAL)
    m.oval(bail, (0.52, 0.62, 0.51), 9, 4, color=GOLD, mat=METAL, pitch=-tilt)
    for k in [0, 1]:
        # Both parts of the teardrop share one axis. The lower surface of
        # the stone is seated in its bezel even when the bodice fit changes.
        a, v = angles(m.select(16, 10, 6), m.select(9, 6, 4))
        theta = 2 * pi * a
        r = (0.045 + np.sin(pi * v) ** 0.61) * (1.48 - 1.01 * v) * (1.48 - 0.26 * k)
        x = r * np.sin(theta)
        h = (v - 0.5) * (4.27 - 0.53 * k)
        z = 0.21 + 0.48 * k + r * (0.44 + 0.08 * k) * np.cos(theta)
        p = center + vec(x, 0, 0) + h[..., None] * up + z[..., None] * forward
        paint = mix(rgb("01b9b4"), rgb("005088"), v[..., None]) if k else rgb(GOLD)
        m.surface(p, closed=True, color=paint, mat=GLASS if k else METAL)
    if m.detail:
        m.oval(
            center + [-0.34, 0, 0] + 0.17 * up + 1.23 * forward,
            (0.205, 0.31, 0.16),
            7,
            4,
            color="b6ffff",
            mat=GLASS,
            pitch=-tilt,
        )


def skirts(m):
    m.group("kirtle")
    m.bone = "Root"
    # Folds deepen as the fabric falls from gathers at the belt. The lower
    # panels pick up a fraction of the leading leg's swing, leaving the waist fixed.
    for slip in [False, True]:
        u, v = angles(
            m.select(78, 48, 24) if not slip else m.select(68, 36, 22),
            m.select(14, 9, 6) if not slip else m.select(4, 3, 2),
        )
        a = (u - 0.5) * 2 * pi
        y = mix(16.37, 97, v) if not slip else mix(13.48, 23.55, v)
        y += fade(y, 46, 16) * (
            0.47 * np.sin(a * 5 + 0.45)
            + 0.31 * np.sin(a * 11 - 1.3)
            + 1.62 * bell(a, 0, 0.79)
        )
        levels = [12, 17, 35, 49, 66, 74, 82, 88, 92, 97]
        w = np.interp(
            y,
            levels,
            [35.91, 35.02, 32.41, 30, 26.24, 24.36, 22.92, 20.79, 18.76, 14.35],
        )
        d = np.interp(
            y,
            levels,
            [31.34, 30.93, 27.86, 24.67, 21, 18.21, 16.6, 15.04, 13.91, 11.14],
        )
        n = 24 if slip else 17
        phase = (
            a * n + 0.87 * np.sin(a * 4.0 + v * 0.65) + 0.69 * np.cos(v * 2.33 + 5 * a)
        )
        folds = np.sin(phase) - 0.29 * np.cos(phase * 2 + 0.7)
        crease = (
            folds
            * (0.61 + 0.36 * fade(y, 68, 20))
            * (0.94 if m.near else 0.69)
            * fade(y, 95, 87)
        )
        if slip:
            crease -= 1.73 + 1.31 * v
        x = (w + crease) * np.sin(a)
        z = (d + crease) * np.cos(a) - 1.59 - 0.91 * fade(y, 85, 27)
        color = (1 - 0.14 * fade(y, 88, 97) + 0.035 * folds)[..., None] * np.ones(3)
        leg = np.where(x > 0, BONES.index("LeftLeg"), BONES.index("RightLeg"))
        m.surface(
            vec(x, y, z),
            color=color,
            swatch="linen" if slip else "wool",
            closed=True,
            bones=("Root", leg, fade(y, 92, 15) * (0.23 + 0.38 * abs(np.sin(a)))),
        )
        # Finish both hems with a narrow turned edge.
        if m.detail:
            p = vec(x[0], y[0], z[0])
            edge = np.stack([p * [0.961, 1, 0.961] + [0, 0.12, 0], p])
            m.surface(
                edge,
                closed=True,
                color="dba15d" if slip else "493817",
                bones=(
                    "Root",
                    leg[0],
                    fade(y[0], 92, 15) * (0.23 + 0.38 * abs(np.sin(a[0]))),
                ),
            )


def belt(m):
    m.group("belt and sample case")
    m.bone = "Back"
    # Turn the leather back under at both edges. The interior laps over
    # the waist panels, even from a steep downward viewing angle.
    a = np.linspace(-pi, pi, m.select(40, 26, 16) + 1)[None, :]
    profile = [
        (93.83, 15.03, 12.03, 0.02),
        (93.61, 17.01, 13.69, 0.021),
        (93.82, 17.38, 13.99, 0.053),
        (94.19, 17.38, 14.10, 0.125),
        (97.8, 16.29, 13.19, 0.88),
        (98.29, 16.09, 13.05, 0.955),
        (98.43, 15.83, 12.73, 0.98),
        (98.34, 14.08, 11.09, 0.985),
    ]
    if not m.near:
        profile = [profile[i] for i in (0, 2, 4, 6, 7)]
    y, w, d, v = columns(np.asarray(profile)[:, None, :])
    p = vec(w * np.sin(a), y, d * np.cos(a) - 0.68)
    m.surface(p, closed=True, swatch="belt", uv=(a / (2 * pi) + 0.5, v))
    m.strand(
        [
            (0, 98.17, 12.85),
            (2.36, 98.11, 12.86),
            (3.09, 97.51, 12.79),
            (3.04, 94.64, 13.58),
            (2.32, 93.94, 13.75),
            (-2.32, 93.94, 13.75),
            (-3.04, 94.64, 13.58),
            (-3.09, 97.51, 12.79),
            (-2.36, 98.11, 12.86),
            (0, 98.17, 12.85),
        ],
        0.39,
        GOLD,
        n=m.select(5, 4, 3),
        m=m.select(19, 12, 9),
        mat=METAL,
    )
    if m.detail:
        m.strand([(-3.13, 96, 13.22), (-1.01, 96, 13.72)], 0.24, "ffbc46", mat=METAL)
        for x in [-8, -6, -4.41, 4.41, 6, 8]:
            m.oval(
                (x, 96.27, 12.89 - 0.026 * x * x),
                (0.24, 0.21, 0.22),
                6,
                3,
                color="2d1914",
            )
    m.bone = "Root"

    # The outside of the hanging pouch follows the bell of the skirt.
    def bend(p, u, v):
        x, y, z = columns(p)
        return vec(x, y, z + 0.58 * (x + 13.3) - 0.215 * (y - 83))

    m.sweep(
        [
            (-13, 72.6, 14.43, 1.2, 0.1),
            (-13, 72.97, 14.35, 5.19, 1.61),
            (-13, 74.4, 14.24, 6.18, 2.47),
            (-13, 82.7, 14.24, 6.21, 2.97),
            (-13, 85.1, 14.24, 6.05, 2.66),
            (-13, 85, 14.24, 5.36, 2.17),
            (-13, 83.2, 14.24, 5.22, 1.65),
            (-13, 81.35, 14.24, 0.3, 0.1),
        ],
        m.select(23, 15, 9),
        m.select(12, 9, 6),
        deform=bend,
        horizontal=True,
        swatch="pocket",
    )
    if m.detail:
        m.sweep(
            [
                (-8.35, 81, 18.41, 1.35, 0.31),
                (-8.31, 87, 16.13, 1.21, 0.46),
                (-7.38, 93, 12.18, 1.47, 0.32),
                (-7.02, 96, 10.47, 1.21, 0.32),
            ],
            7,
            6,
            swatch="leather",
            roll=0.57,
        )
        for x, y, z in [(-8.38, 82.4, 18.66), (-7.5, 92, 13.21)]:
            m.oval((x, y, z), (0.45, 0.46, 0.37), 7, 4, color="e8a74d", mat=METAL)
    for i, paint in enumerate(["3f98bc", "42bca2", "ef9a21"]):
        x = -16.65 + 3.54 * i
        z = 14.04 + (x + 13.3) * 0.58
        t = 89.82 - 2.07 * (i - 1) ** 2
        m.sweep(
            [
                (x, 81, z, 1.26, 1.2),
                (x, 84.6, z, 1.46, 1.34),
                (x + 0.84, t, z, 1.44, 1.25),
                (x + 0.91, t + 0.74, z, 0.86, 0.74),
                (x + 0.91, t + 0.9, z, 0.05, 0.05),
            ],
            m.select(9, 7, 5),
            m.select(8, 6, 4),
            color=paint,
            mat=GLASS,
        )


def boots(m, s):
    m.group("boot")
    x = s * 9.53
    m.bone = sides(s) + "Foot"
    m.bone_at(sides(s) + "Leg", (x, 82, 0))
    m.bone_at(m.bone, (x, 44, 0))
    m.bone_at(sides(s) + "Ankle", (x, 6.52, 0))
    m.sweep(
        [
            (x, 9, -1, 3, 3),
            (x, 21, -1.22, 5, 5.13),
            (x, 37, -1.41, 5.34, 6.11),
            (x, 46, 0.3, 5.48, 6),
            (x, 65, 0, 6.94, 7.52),
            (x, 83, 0, 7.74, 8.75),
        ],
        m.select(10, 7, 5),
        m.select(9, 6, 4),
        color="52302a",
        weights=lambda p, u, v: (m.bone, sides(s) + "Leg", fade(p[..., 1], 38, 51)),
    )
    m.bone = sides(s) + "Ankle"

    def toe(p, u, v):
        x, y, z = columns(p)
        return vec(x + s * 0.139 * z, y, z + 1.51 * fade(z, 10, 14))

    m.sweep(
        [
            (x, 0.05, 4.84, 0.41, 0.8),
            (x, 0.04, 5.08, 4.91, 10.98),
            (x, 1.4, 5, 5.08, 11.12),
            (x, 2.15, 5.07, 4.97, 11.09),
        ],
        m.select(15, 10, 8),
        4,
        deform=toe,
        horizontal=True,
        color="392120",
    )
    m.sweep(
        [
            (x, 1.91, 5, 4.88, 10.96),
            (x, 3.25, 4.94, 5.026, 10.84),
            (x, 5.77, 4.87, 4.83, 10.23),
            (x, 7.11, 3, 4.41, 7.91),
            (x, 9.35, 0.62, 4.03, 5.96),
            (x, 12.4, -0.23, 4.06, 5.41),
            (x, 16, -0.69, 4.65, 5.58),
            (x, 21, -1.19, 5.21, 6.07),
        ],
        m.select(16, 11, 8),
        m.select(11, 8, 6),
        deform=toe,
        horizontal=True,
        swatch="leather",
    )
    if m.detail:
        for side in [-1, 1]:
            for j in range(3):
                line = []
                for t in np.linspace(0, 1, 5):
                    y = 7.5 + 2.34 * (j + t)
                    z = np.interp(y, [7.5, 9, 11, 15], [9.85, 7.66, 5.77, 5.15])
                    line.append(
                        (
                            x + 1.96 * side * (2 * t - 1) + s * 0.139 * z,
                            y,
                            z - 0.46 * abs(2 * t - 1),
                        )
                    )
                m.strand(line, 0.135, "edac4c", n=4)


def sleeves(m, s):
    m.group("sleeve")
    arm = sides(s) + "Arm"
    hand = sides(s) + "Hand"
    m.bone = arm
    m.bone_at(arm, (18.97 * s, 130.3, 0))
    m.bone_at(hand, (24.36 * s, 103, 0.06))
    # Start at the armhole. Rings rotate from a vertical seam into a
    # horizontal tube as linen folds over the shoulder and around the arm.
    opening = armhole(m, s)
    t = np.linspace(-pi, pi, len(opening))[None, :]
    c, b = np.cos(t), np.sin(t)
    radial = vec(0, c, b)
    side = vec(s, 0, 0)
    # A narrow turned edge between the patterned yoke and the pleats.
    edge = np.concatenate(
        [
            opening[None, :, :] + offset * side + lift * radial
            for offset, lift in [(0, 0), (0.16, 0.18), (0.39, 0.16), (0.52, -0.015)]
        ]
    )
    m.surface(
        edge,
        closed=True,
        flip=s < 0,
        bones="Back",
        color=np.array([rgb(k) for k in ("5e391c", "f4bc5f", "c7872f", "754411")])[
            :, None, :
        ],
    )
    # x centre, x radius, y centre, y radius, z radius, z centre
    cap = [
        (18.09, -1.09, 127.42, 8.045, 7.305, -0.42),
        (18.58, -0.59, 127.45, 8.33, 7.61, -0.36),
        (19.61, 0.48, 127.24, 8.48, 7.76, -0.31),
        (20.68, 2.13, 126.39, 8.11, 7.79, -0.23),
        (21.24, 3.99, 125.28, 7.29, 7.73, -0.11),
        (21.47, 5.38, 123.70, 6.18, 7.65, 0),
        (21.78, 6.02, 121.72, 4.76, 7.68, 0.04),
        (22.19, 6.32, 119.29, 2.81, 7.37, 0.08),
        (22.71, 6.69, 116.97, 0.91, 7.21, 0.08),
        (23.03, 7.29, 114.97, 0, 7.66, 0.08),
    ]
    u, v = angles(len(opening) - 1, m.select(14, 10, 6))
    x, rx, y, ry, rz, z = columns(curve(cap, v))
    pleat = (
        0.32 * np.cos(7 * t + v * 0.93 - 1.1)
        + 0.12 * np.sin(5 * t - v * 1.7)
        + 0.044 * np.cos(11 * t + v * 4)
    )
    pleat *= fade(v, 0, 0.15) * fade(v, 1, 0.22)
    roll = 0.2 * np.sin(6 * t + 0.68 * np.sin(v * 8)) * fade(v, 0, 0.2)
    rise = (pleat + roll) * (1 + 0.18 * c)
    p = vec(
        s * (x + (rx + rise * fade(v, 0, 0.42)) * c),
        y + (ry + rise * fade(v, 0.76, 0.38)) * c,
        z + (rz + rise) * b,
    )
    p[0] = edge[-1]
    # The glass-bearing arm is already bent in the rest pose. Carry the
    # rolls around the elbow, with the opening perpendicular to the forearm.
    # Each row is distance along the fabric, width, depth and fold shade.
    folds = [
        (0, 7.29, 7.66, 1),
        (1.24, 7.4, 7.53, 0.98),
        (2.65, 6.68, 6.48, 0.84),
        (2.91, 5.93, 5.88, 0.68),
        (3.28, 6.71, 6.6, 0.89),
        (4.85, 7.63, 7.34, 1),
        (6.59, 7.37, 7.01, 0.99),
        (7.7, 6.45, 6.47, 0.87),
        (7.85, 5.91, 5.85, 0.69),
        (8.34, 6.8, 6.59, 0.86),
        (9.88, 7.24, 7.02, 1),
        (11.61, 6.88, 6.57, 0.97),
        (12.02, 5.9, 5.87, 0.67),
        (12.33, 5.32, 5.39, 0.62),
        (12.55, 6.24, 6.05, 0.87),
        (13.8, 6.63, 6.40, 1),
        (15.35, 6.36, 6.04, 0.95),
        (16.07, 5.61, 5.43, 0.9),
        (16.45, 5.01, 4.97, 0.77),
        (16.1, 4.55, 4.39, 0.59),
        (15.68, 3.48, 3.51, 0.42),
    ]
    if not m.near:
        indices = (
            [0, 1, 3, 5, 6, 8, 10, 12, 14, 15, 17, 18, 20]
            if m.detail
            else [0, 3, 5, 8, 10, 12, 15, 18, 20]
        )
        folds = [folds[i] for i in indices]
    run, r, d, shade = columns(np.asarray(folds)[:, None, :])
    w = run / 16.45
    tuck = fade(w, 0, 0.18) * fade(w, 1, 0.72)
    # Stagger adjacent folds. Compression is greatest inside the bent arm.
    run = (
        run
        + (0.61 * np.sin(3 * t + 5 * w) + 0.52 * np.cos(2 * t - 4 * w) + 0.93 * c)
        * tuck
    )
    ripple = (
        0.25 * np.sin(6 * t + 0.68 * np.sin(8 + w * 8)) + 0.19 * np.cos(3 * t - 5 * w)
    ) * fade(w, 1, 0.78)
    x = 23.03 + 1.51 * fade(w, 0, 0.78)
    if s < 0:
        height = 111.48
        radius = 9.44
        a = np.maximum(0, run - (114.97 - height)) / radius
        y = np.maximum(height, 114.97 - run) - radius * np.sin(a)
        z = 0.08 + radius * (1 - np.cos(a))
        d = d - 0.66 * fade(b, 0, 1) * tuck
    else:
        a = 0.093 * fade(w, 0, 0.7)
        y = 114.97 - 0.93 * run
        z = 0.08 + 0.52 * fade(w, 0.32, 0.98)
    bottom = vec(
        s * (x + (r + ripple) * c),
        y + (d + ripple) * b * np.sin(a),
        z + (d + ripple) * b * np.cos(a),
    )
    if m.detail:
        bottom[1:-1] += 0.13 * (bottom[:-2] - 2 * bottom[1:-1] + bottom[2:])
    p = np.vstack([p, bottom[1:]])
    gathers = 1.02 + 0.23 * pleat - 0.33 * bell(v, 0, 0.11) - 0.08 * bell(v, 0.97, 0.09)
    color = np.vstack([gathers, np.broadcast_to(shade[1:], bottom[1:, :, 0].shape)])
    # Keep the shoulder seam on Back. Blend through the upper arm, then
    # carry the cuff with the forearm so the wrist can move independently.
    end = fade(w[1:], 0.14, 0.87)
    blend = np.vstack([fade(v[:, :1], 0, 0.77), end])
    lower = np.arange(len(p))[:, None] >= len(v)
    start = np.where(lower, BONES.index(arm), BONES.index("Back"))
    finish = np.where(lower, BONES.index(hand), BONES.index(arm))
    m.surface(
        p,
        swatch="sleeve",
        closed=True,
        flip=s < 0,
        color=vec(color, color, color),
        bones=(start, finish, blend),
        uv=(u[:1], np.vstack([1 - v[:, :1] * 0.55, 0.45 - 0.45 * w[1:]])),
    )
    m.bone = hand
    if s < 0:
        wrist = (-21.3, 104.21, 22.51)
        line = [
            (-24.34, 102.28, 4.53, 1.9, 1.86),
            (-24.51, 102.06, 6.96, 4.12, 4.23),
            (-24.45, 102.16, 9.17, 4.62, 4.4),
            (-23.43, 102.43, 12.87, 3.94, 3.6),
            (-22.11, 103.73, 19.86, 3.1, 2.46),
            (*wrist, 2.78, 2.39),
        ]
    else:
        wrist = (27.85, 78.24, 6.32)
        line = [
            (24.23, 105, 0.1, 4.2, 4.19),
            (24.81, 101.14, 0.32, 4.81, 4.92),
            (25.64, 95.1, 1.51, 4.29, 4.43),
            (26.71, 86.44, 3.53, 3.27, 3.68),
            (*wrist, 2.08, 2.81),
        ]
    joint = sides(s) + "Wrist"
    m.bone_at(joint, wrist)
    base = np.array(wrist)
    # Use a continuous forearm and palm surface so no open tube shows
    # between the rolled sleeve and the fingers when the wrist rotates.
    forward = unit(np.array((0.18, 0.055, 1) if s < 0 else (0.04, -1, 0.14)))
    normal = np.array((0, 1, 0) if s < 0 else (-1, 0, 0))
    axis = unit(np.cross(normal, forward))
    normal = np.cross(forward, axis)
    if s > 0:
        line = [(x, y, z, d, r) for x, y, z, r, d in line]
    index = len(line) - 1
    for x, y, z, r, d in [
        (0, 1.87, 0.12, 3.16, 2.03),
        (0.11, 4.77, 0.16, 3.83, 1.93),
        (0.09, 7.41, 0.57, 3.44, 1.43),
        (0.14, 8.13, 0.96, 2.17, 0.64),
        (0, 8.71, 1.36, 0.14, 0.07),
    ]:
        line.append((*(base + x * axis + y * forward + z * normal), r, d))
    m.sweep(
        line,
        m.select(12, 9, 6),
        m.select(19, 12, 9),
        axis=normal,
        mat=SKIN,
        tint=lambda p, u, v: mix(
            rgb(SKIN_COLOR), rgb("df875f"), 0.18 * fade(v[..., None], 0.6, 1)
        ),
        weights=lambda p, u, v: (
            hand,
            joint,
            fade(v * (len(line) - 1), index - 1.45, index + 0.69),
        ),
    )
    m.bone = joint
    fingers(m, s, base, axis, forward, normal)


def fingers(m, s, base, axis, forward, normal):
    m.group("hand")

    def grip(path):
        chain = [
            (*(base + x * axis + y * forward + z * normal), r, d)
            for x, y, z, r, d in path
        ]
        m.sweep(
            chain,
            m.select(7, 5, 4),
            m.select(7, 5, 4),
            axis=normal,
            mat=SKIN,
            tint=lambda p, u, v: mix(
                rgb(SKIN_COLOR), rgb("df875f"), 0.21 * v[..., None]
            ),
        )

    grip(
        [
            (1.07, 2.35, 0.25, 1.43, 1.34),
            (3.17, 4.37, 1.11, 1.64, 1.51),
            (4.14, 6.13, 2.29, 1.21, 1.27),
            (4.04, 8.54, 3.28, 1.08, 1.09),
            (3.19, 9.94, 3.69, 0.79, 0.83),
            (2.97, 10.27, 3.69, 0.19, 0.17),
        ]
    )
    for i in range(4 if m.detail else 2):
        x = 2.71 - i * 1.8 if m.detail else 1.63 - 3.33 * i
        size = [0.94, 0.985, 0.89, 0.76][i] if m.detail else 1.7
        end = 6.85 + [6.78, 7.34, 6.97, 5.56][i]
        if s < 0:
            grip(
                [
                    (x, 6.33, 0.56, size, 1.34),
                    (x * 1.03, 8.45, 1.33, size, 1.13),
                    (x * 1.12, end - 3.2, 2.07, size * 0.88, 1.09),
                    (x * 1.06, end - 2.8, 4.17, size * 0.81, 0.86),
                    (x * 0.82, end - 4.13, 5.21, size * 0.73, 0.76),
                    (x * 0.72, end - 4.61, 5.29, 0.08, 0.12),
                ]
            )
        else:
            dx = 1.35 + i * 0.77
            grip(
                [
                    (x, 6.37, 0.53, size, 1.13),
                    (x * 1.04, 8.93, 0.54, size, 0.96),
                    (x * 1.02, end - 2.77, dx * 0.41, size * 0.92, 0.92),
                    (x * 0.93, end - 1.13, dx * 0.79, size * 0.86, 0.74),
                    (x * 0.81, end - 0.21, dx, size * 0.67, 0.61),
                    (x * 0.72, end, dx + 0.13, 0.11, 0.12),
                ]
            )
    if s < 0:
        # A hand-blown sample from her stall, seated between the thumb and fingers.
        x, z = -19.85, 29.41
        m.sweep(
            [
                (x, 106.42, z, 0.16, 0.15),
                (x, 107.11, z, 2.68, 2.36),
                (x, 108.4, z, 3.13, 2.89),
                (x, 109.26, z, 2.54, 2.44),
                (x, 110, z, 3.38, 3.12),
            ],
            m.select(12, 8, 6),
            6,
            swatch="leather",
        )
        m.sweep(
            [
                (x, 109.51, z, 3.18, 3.01),
                (x, 110.17, z, 3.51, 3.24),
                (x, 110.81, z, 3.32, 3.01),
            ],
            m.select(12, 8, 6),
            3,
            color=GOLD,
            mat=METAL,
        )
        u, v = angles(m.select(9, 7, 5), 4)
        a = 2 * pi * u + 0.23 * v
        r = np.interp(v, [0, 0.25, 0.5, 0.75, 1], [2.8, 3.07, 3.24, 2.23, 0.04])
        y = 110 + v * 9.18
        tint = mix(rgb("007882"), rgb("82ffec"), v[..., None]) * (
            0.85 + 0.12 * np.cos(4 * a[..., None])
        )
        m.surface(
            vec(x + r * np.sin(a), y, z + r * np.cos(a)),
            mat=GLASS,
            color=tint,
            closed=True,
        )
        if m.detail:
            m.strand(
                [
                    (x - 1.51, 111, z + 2.51),
                    (x - 1.6, 114.42, z + 2.91),
                    (x - 1.07, 116, z + 2.1),
                ],
                0.17,
                "dffffd",
                mat=GLASS,
            )


def build(m, style):
    m.bone_at("Back", (0, 95, 0))
    m.bone_at("Head", (0, 143, -0.8))
    m.bone_at("Eyes", (0, 155.43, 7))
    m.bone_at("Jaw", (0, 151, -3))
    skirts(m)
    for s in [-1, 1]:
        boots(m, s)
    skin(m)
    dress(m)
    necklace(m)
    belt(m)
    for s in [-1, 1]:
        sleeves(m, s)
    clara_head.face(m)
    clara_head.hair(m, style, REFERENCE_FIT - FIT)
