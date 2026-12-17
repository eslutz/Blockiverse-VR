"""Field models share their joint layout, not their locomotion or anatomy."""

from anatomy import gaze
from hide import COLORS
from studio import BONES, HAIR, SATIN, angles, fade, np, pi, rgb, sides, vec


def build(m):
    if m.name in (
        "windcrest",
        "snowkite",
        "lantern_swift",
        "reedwing",
        "quartzwing_moth",
        "rift_skimmer",
    ):
        from wings import build
    elif m.name in (
        "ribbonfin",
        "glass_minnow",
        "duskfin",
        "saltfan_shrimp",
        "kelpback_ray",
        "siltback_terrapin",
        "saltclaw",
        "siltmaw",
    ):
        from shoals import build
    else:
        from woodlands import build
    build(m)


def set_head(m, back, head, eye, mouth):
    m.bone_at("Back", back)
    m.bone_at("Head", head)
    m.bone_at("Eyes", eye)
    m.bone_at("Jaw", mouth)
    m.bone = "Head"


def eye_pair(m, x, y, z, w, h, angle, *, glow=False, slant=0):
    for s in (-1, 1):
        gaze(
            m,
            s,
            np.array([s * x, y, z]),
            w,
            h,
            angle,
            glow=glow,
            slope=slant,
            lash=not glow,
            rim=COLORS[m.name][4],
        )
    m.bone = "Head"


def volume(m, center, radii, color, *, n=18, k=11, **kw):
    m.oval(
        center,
        radii,
        m.select(n, max(7, n * 2 // 3), max(5, n * 2 // 5)),
        m.select(k, max(4, k * 2 // 3), max(3, k * 2 // 5)),
        color=color,
        **kw,
    )


def tail(m, rows, tint, swatch="fuzz", mat=HAIR):
    # The three overlapping rotations give a swimming wave or a long swaying brush.
    for j, index in enumerate(("Tail", "Tip", "Brush")):
        m.bone_at(index, rows[round(j * (len(rows) - 1) / 3)][:3])

    def weights(p, u, v):
        mid = BONES.index("Tip")
        return (
            mid,
            np.where(v < 0.49, BONES.index("Tail"), BONES.index("Brush")),
            fade(v, 0.46, 0.22) + fade(v, 0.56, 0.81),
        )

    m.bone = "Tail"
    m.sweep(
        rows,
        m.select(17, 12, 7),
        m.select(21, 14, 9),
        axis=(1, 0, 0),
        tint=tint,
        weights=weights,
        swatch=swatch,
        mat=mat,
    )
    m.bone = "Brush"


def ear(m, s, base, tip, width, color, inside, round_end=False):
    a, b = np.array(base), np.array(tip)
    m.bone = sides(s) + "Ear"
    m.bone_at(m.bone, a)
    # Bowl-shaped outer ear narrowing to a tuft or a rounded rim.
    u, v = angles(m.select(16, 11, 8), m.select(14, 9, 6))
    r = np.interp(
        v,
        [0, 0.17, 0.48, 0.72, 0.91, 1],
        [0.3, 0.76, 1, 0.92 if round_end else 0.64, 0.62 if round_end else 0.22, 0.02],
    )
    t = 2 * pi * (u - 0.5)
    f = r * width * np.sin(t)
    g = r * width * (0.42 * np.cos(t) - 0.31 * fade(np.cos(t), 0.52, 1) + 0.12)
    direction = b - a
    tangent = np.array([direction[1], -direction[0], 0]) / np.hypot(*direction[:2])
    p = (
        a
        + v[..., None] * direction
        + f[..., None] * tangent
        + vec(0, 0, g + width * 0.34 * np.sin(v * pi))
    )
    tone = (
        rgb(color)
        + (rgb(inside) - rgb(color))
        * (fade(np.cos(t), 0.47, 0.72) * fade(v, 0.1, 0.21) * fade(v, 0.97, 0.83))[
            ..., None
        ]
    )
    m.surface(p, closed=True, swatch="fuzz", color=tone, mat=HAIR)


def spike(
    m, a, b, radius, shade, *, bend=(0, 0, 0), mat=SATIN, swatch="grain", thickness=0.74
):
    a, b = np.asarray(a), np.asarray(b)
    d = b - a
    axis = (1, 0, 0) if abs(d[0]) < 0.86 * np.linalg.norm(d) else (0, 1, 0)
    m.sweep(
        [
            (
                *(a + d * t + np.asarray(bend) * (4 * t * (1 - t))),
                radius * r,
                radius * thickness * r,
            )
            for t, r in ((0, 0.27), (0.14, 1), (0.52, 0.74), (0.82, 0.36), (1, 0.02))
        ],
        m.select(9, 7, 5),
        m.select(9, 6, 4),
        axis=axis,
        color=shade,
        swatch=swatch,
        mat=mat,
    )


def fin(m, points, shade, *, swatch="plume", normal=(0, 1, 0), depth=0.74, mat=SATIN):
    """Continuous tapered fin from matching leading/trailing edge splines."""
    from studio import curve

    u, v = angles(m.select(16, 10, 6), m.select(15, 10, 7))
    first, last = np.split(curve(points, v), 2, axis=-1)
    t = (u - 0.5) * 2 * pi
    p = first + (last - first) * (0.5 + 0.5 * np.sin(t))[..., None]
    p += (
        np.asarray(normal)
        * (depth * np.cos(t) * (0.17 + 0.83 * np.sin(pi * v)))[..., None]
    )
    if callable(shade):
        shade = shade(p, u, v)
    p1, p2 = p[2, 1] - p[2, 0], p[3, 0] - p[2, 0]
    flip = np.dot(np.cross(p1, p2), normal) > 0
    bones = None
    if m.bone.endswith(("Arm", "Leg")):
        bones = (m.bone, "Back" if m.bone.endswith("Arm") else "Root", fade(v, 0.29, 0))
    elif m.bone.endswith("Hand"):
        bones = (m.bone, m.bone.replace("Hand", "Arm"), fade(v, 0.33, 0.01))
    m.surface(
        p, closed=True, color=shade, swatch=swatch, mat=mat, flip=flip, bones=bones
    )
