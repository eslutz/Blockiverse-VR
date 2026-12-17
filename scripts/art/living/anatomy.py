"""Shared surface constructions for the river, mountain and night animals."""

from studio import (
    BONES,
    GLASS,
    GLOW,
    HAIR,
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


def loft(m, rows, *, n=(22, 14, 9), k=(19, 13, 8), **kw):
    """Horizontal sections, measured from the chin up or sole to shoulder."""
    m.sweep(rows, m.select(*n), m.select(*k), horizontal=True, **kw)


def trunk(m, sections, *, rings=(23, 14, 9), **kw):
    # The dorsal UV seam sits under the belly. Keep transverse sections
    # vertical even for small animals with strongly arched backs.
    u, v = angles(m.select(26, 18, 11), m.select(*rings))
    a = 2 * pi * (u - 0.5)
    z, y, w, h = np.moveaxis(curve(sections, v), -1, 0)
    p = vec(-w * np.sin(a), y + h * np.cos(a), z)
    m.bone = "Back"
    m.surface(p, closed=True, swatch="body", **kw)


def gaze(
    m, s, center, rx, ry, heading, *, glow=False, rim="201b2c", slope=0, lash=True
):
    """A shaped dark rim, inset iris and a corneal dome, all on the eyelid joint."""
    out = np.array([s * np.sin(heading), 0, np.cos(heading)])
    right = np.array([np.cos(heading), 0, -s * np.sin(heading)])
    top = np.array([0.0, 1.0, 0.0])

    def at(x, y, z):
        x, y, z = np.broadcast_arrays(x, y, z)
        return (
            center
            + x[..., None] * right
            + (y + slope * s * x)[..., None] * top
            + z[..., None] * out
        )

    m.bone = "Eyes"
    u, v = angles(m.select(18, 12, 9), m.select(6, 4, 3))
    a = 2 * pi * u
    radius = 1.125 - v * 1.121
    dx = radius * np.cos(a)
    dy = radius * np.sin(a)
    depth = 0.35 * ry * (1 - radius * radius)
    p = at(dx * rx, dy * ry, depth)
    m.surface(
        p,
        swatch="eye",
        uv=(0.5 + 0.44 * dx, 0.5 + 0.44 * dy),
        mat=GLOW if glow else GLASS,
        closed=True,
        outward=out,
    )
    if m.detail:
        u, v = angles(m.select(18, 12), m.select(5, 3))
        a = 2 * pi * u
        d = np.cos(a)
        f = np.sin(a)
        r = 1.29 - 0.31 * v
        depth = ry * (-0.49 + 0.53 * fade(v, 0, 0.65) + 0.086 * bell(v, 0.72, 0.23))
        m.surface(
            at(rx * r * d, ry * r * f, depth), color=rim, closed=True, outward=out
        )
    if m.near and lash:
        x = np.linspace(-1.28, 1.31, 8)
        y = np.sqrt(1 - (x / 1.35) ** 2) * 1.19
        pts = at(x * rx, y * ry, 0.13 * ry)
        m.strand(pts, ry * 0.118, rim, 5, 9, [0.02, 0.74, 1, 1.15, 1.25, 1, 0.63, 0.04])


def blade(
    m,
    start,
    tip,
    width,
    bend,
    color,
    *,
    normal=(0, 0, 1),
    mat=HAIR,
    depth=0.2,
    swatch="plume",
    **kw,
):
    """Tapered, cambered feather with two sides and a swept tip."""
    a, b = np.array(start), np.array(tip)
    t = unit(b - a)
    x = unit(np.cross(t, normal))
    y = unit(np.cross(x, t))
    u, v = angles(m.select(8, 6, 5), m.select(7, 5, 3))
    phi = 2 * pi * (u - 0.5)
    axial = v[..., None]
    rad = width * curve([[0.06], [0.77], [1], [0.92], [0.59], [0.06]], v)[..., 0]
    p = mix(a, b, axial) + 4 * axial * (1 - axial) * np.asarray(bend)
    dx = np.sin(phi)
    p += (
        x * (rad * dx)[..., None]
        + y * (rad * (np.cos(phi) * depth - 0.24 * dx * dx))[..., None]
    )
    m.surface(
        p,
        color=color,
        swatch=swatch,
        uv=(0.5 + 0.49 * dx, v),
        closed=True,
        mat=mat,
        **kw,
    )


def legs(
    m,
    s,
    front,
    hip,
    knee,
    ankle,
    rows,
    shade,
    *,
    swatch="fuzz",
    mat=HAIR,
    paw_color=None,
):
    """Bind a continuous leg to two hinges and the foot, blending at the joints."""
    prefix = sides(s)
    upper = prefix + ("Arm" if front else "Leg")
    lower = prefix + ("Hand" if front else "Foot")
    paw = prefix + ("Wrist" if front else "Ankle")
    m.bone_at(upper, hip)
    m.bone_at(lower, knee)
    m.bone_at(paw, ankle)
    span = knee[1] - ankle[1]
    radius = 0.35 * min(span, hip[1] - knee[1])

    def weights(p, u, v):
        h = p[..., 1]
        second = np.where(
            h < ankle[1] + 0.41 * span, BONES.index(paw), BONES.index(upper)
        )
        return (
            lower,
            second,
            fade(h, ankle[1] + 0.39 * span, ankle[1])
            + fade(h, knee[1] - radius, knee[1] + radius),
        )

    def tint(p, u, v):
        if paw_color is None:
            return mix(rgb(shade[0]), rgb(shade[1]), fade(v, 0.2, 0.75)[..., None])
        y = p[..., 1]
        sock = mix(
            rgb(paw_color),
            rgb(shade[0]),
            fade(y, ankle[1] * 0.7, ankle[1] * 1.45)[..., None],
        )
        return mix(sock, rgb(shade[1]), fade(y, ankle[1], knee[1] + radius)[..., None])

    loft(
        m,
        rows,
        n=(13, 9, 7),
        k=(22, 14, 8) if paw_color is not None else (16, 10, 6),
        tint=tint,
        weights=weights,
        swatch=swatch,
        mat=mat,
    )
    m.bone = paw


def pebble(m, pos, radius, color, mat=SATIN, **kw):
    m.oval(
        pos, radius, m.select(10, 7, 5), m.select(6, 4, 3), color=color, mat=mat, **kw
    )
