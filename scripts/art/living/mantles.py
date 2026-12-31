"""Cloth folds, coloured borders and pressed-metal details."""

import numpy as np
from anatomy import pebble
from portrait import hoop
from studio import (
    BONES,
    METAL,
    SATIN,
    angles,
    bell,
    curve,
    fade,
    mix,
    pi,
    rgb,
    tilt,
    unit,
    vec,
)
from tailoring import GOLD, HIDE
from wardrobe import DELLA, GARDEN, IRI, KATE, NELL, RUINS, textile


def medallion(fit, pt, r, compass=False):
    m = fit.m
    shade = GOLD if compass else "c88a3f"
    m.oval(pt, (r, r, 0.77), fit.q(18, 12, 8), fit.q(8, 6, 4), color=shade, mat=METAL)
    if not m.detail:
        return
    hoop(m, pt + [0, 0, 0.59], r * 0.84, r * 0.84, 0.24, GOLD)
    if compass:
        m.oval(
            pt + [0, 0, 0.67],
            (r * 0.744, r * 0.744, 0.31),
            12,
            5,
            color="ffe1a1",
            mat=SATIN,
        )
    for i in range(8 if fit.quality == 0 else 4):
        a = i * pi / (4 if fit.quality == 0 else 2)
        dx = np.sin(a)
        dy = np.cos(a)
        m.sweep(
            [
                (*(pt + [dx * k * r, dy * k * r, 1.05 if compass else 0.78]), w, 0.11)
                for k, w in [
                    (0, 0.07),
                    (0.26, 0.32),
                    (0.71 if i % 2 == 0 else 0.57, 0.045),
                ]
            ],
            4,
            2,
            mat=METAL,
            color=("a22c20" if not i else "343949") if compass else "ffcb74",
        )
    pebble(m, pt + [0, 0, 1.04], (0.59, 0.57, 0.38), GOLD, mat=METAL)


def wrapped_collar(fit, base):
    """A folded loop that widens from the neck to cover the shirt binding."""
    long = fit.name == NELL
    section = np.array(
        [
            [0.08, 0],
            [0, 0.6],
            [0.065, 0.89],
            [0.2, 1],
            [0.32, 0.96],
            [0.45, 0.74],
            [0.5, 0.66],
            [0.54, 0.8],
            [0.62, 0.88],
            [0.76, 0.81],
            [0.94, 0.63],
            [1, 0.36],
            [0.94, 0],
            [0.08, 0],
        ]
    )
    rows = (
        range(14),
        [0, 1, 2, 3, 5, 6, 8, 9, 10, 11, 12, 13],
        [0, 1, 3, 6, 8, 11, 12, 13],
    )[fit.quality]
    h, bulge = section[list(rows)].T[:, :, None]
    a = np.linspace(-pi, pi, fit.q(36, 24, 14) + 1)[None, :]
    s, c = np.sin(a), np.cos(a)
    # Lift both sides over the shoulders and the leather bag strap.
    dip = 132.8 - 2.82 * c + 3.73 * s**2 - 0.8 * s - (0.62 if long else 0)
    dip -= 0.87 * (fade(c, 0.73, 1.0) + fade(c, -0.1, -0.55))
    rim = 141.02 + 0.77 * s - 0.79 * c + 1.32 * s**2
    fold = h + 0.12 * np.sin(2 * a + 0.8) * np.sin(pi * h)
    r = (
        fit.neck
        + 0.48
        + bulge * ((8.46 if long else 7.86) + 1.23 * c + 0.6 * np.sin(3 * a + 6 * h))
    )
    p = vec(r * s, mix(dip, rim, fold), r * c - 0.56)
    shade = 1.01 + 0.13 * bulge - 0.27 * bell(h, 0.49, 0.08)
    fit.m.surface(p, swatch="wool", color=base * shade[..., None], closed=True)


def scarf(fit):
    m = fit.m
    m.bone = "Back"
    m.group("scarf")
    base = rgb(textile(fit.name))
    wrapped_collar(fit, base)
    if fit.name != NELL:
        return
    m.group("fringes")
    for i in range(2):
        u, v = angles(fit.q(11, 7, 4), fit.q(26, 15, 10))
        y = mix(62 + 19 * i - 2 * np.cos(u * 3.6) + 0.79 * u, 136.76, v)
        x = (
            (4.49 + 11.24 * (1 - v) + 2.28 * i)
            + (u - 0.5) * (8.1 if i else 11.56)
            + 1.18 * np.sin(v * 6.1 + i)
        )
        k = fade(y, 108, 74)
        anchor = fit.front(np.minimum(x, 13.16), y, 3.78 + i * 0.47)
        z = (
            mix(anchor[..., 2], 16.44 + 1.93 * i, k)
            + 1.07 * np.sin(3.61 * pi * u + 1.76 * v)
            + 1.27 * bell(y, 97, 6)
        )
        p = vec(x, y, z)
        w = fade(y, 129, 71)
        m.surface(p, swatch="border", bones=("Back", "Trim", w))
        m.surface(
            p - [0, 0, 0.52],
            color=base * 0.79,
            swatch="cloth",
            bones=("Back", "Trim", w),
            flip=True,
        )
        for row in [p[:, 0], p[:, -1]]:
            m.strand(
                row,
                0.28,
                "f9ab3a",
                4,
                weights=lambda p, u, v: ("Back", "Trim", fade(p[..., 1], 129, 71)),
            )
        if m.detail:
            for pt in p[0]:
                m.strand(
                    [pt, pt + [0.44, -3.43, 0.56], pt + [0.19, -4.02, 0.73]],
                    0.32,
                    "ffc953",
                    4,
                    bones=("Back", "Trim", 0.95 if not i else 0.88),
                    profile=[0.81, 1, 0.18],
                )
    m.oval(
        (6.96, 132.45, 12.18),
        (4.38, 4.96, 3.24),
        fit.q(12, 8, 6),
        fit.q(8, 6, 4),
        swatch="wool",
        color=base,
        rot=0.57,
    )


def gathered(fit):
    """Pleat a single length of cloth from the pin to the back of Kate's shoulder."""
    # Each section goes from the hanging outside edge through the shoulder
    # to the inside edge. All three start under the same pin. Only the tunic
    # touches the neck. The opposite end returns behind the other pauldron.
    sections = [
        [6.65, 128.71, 13.56, 6.84, 130.11, 12.93, 6.67, 131.43, 11.87],
        [12.79, 126.42, 13.18, 11.8, 131.37, 12.39, 9.47, 135.41, 8.87],
        [21.02, 122.24, 11.66, 19.2, 132.11, 11.36, 12.45, 138.67, 5.7],
        [29.41, 118.83, 8.85, 25.1, 130.42, 9.25, 14.58, 139.27, 1.05],
        [34.1, 115.67, 2.4, 29.65, 128.35, 4.19, 14.11, 139.2, -3.93],
        [33.77, 116.13, -5.9, 29.46, 128.72, -5.18, 12.48, 138.8, -6.98],
        [28.65, 117.37, -11.2, 24.1, 129.31, -10.69, 10.24, 138.13, -8.8],
        [21.32, 119.2, -14.5, 18.51, 129.29, -13.85, 7.18, 137.6, -9.93],
        [12, 120.65, -16.56, 11.28, 128.8, -14.62, 3.1, 137.55, -10.07],
        [2.2, 121.6, -16.59, 2.2, 129.26, -14.7, -0.25, 137.26, -10.04],
        [-8.47, 123.97, -14.7, -6.98, 130.32, -13.9, -5, 136.6, -8.1],
        [-15.5, 126.78, -10.57, -13.66, 131.31, -11.79, -9.68, 136.8, -6.74],
    ]
    u, v = angles(fit.q(44, 28, 16), fit.q(32, 18, 9))
    lower, mid, upper = np.split(curve(sections, u), 3, axis=-1)
    p = (
        mix(lower, upper, v[..., None])
        + (mid - 0.5 * (lower + upper)) * (4 * v * (1 - v))[..., None]
    )
    x, y, z = np.moveaxis(p, -1, 0)
    dome = bell(x, 21.6, 7.31) * bell(z, -0.31, 7.85)
    y += 3.76 * dome * fade(y, 125, 134) - 1.31 * fade(v, 0.88, 1) * fade(u, 0.08, 0.22)
    x += 3.66 * bell(z, -0.73, 8.91) * fade(y, 131, 116)
    n = unit(np.cross(np.gradient(p, axis=1), np.gradient(p, axis=0)))
    # Folds fan out of the clasp. Let them soften and spread out over
    # the shoulder, then merge gently into the longer folds at the back.
    t = v * 3.96 + 0.15 * np.sin(15 * u + 2.4 * v) - 0.53 * u + 0.13 * np.sin(6 * v)
    crown = (0.5 - 0.5 * np.cos(t * 2 * pi)) ** 0.82
    gather = fade(u, 0, 0.155) * (1 - 0.66 * fade(u, 0.28, 0.63))
    lift = (0.12 + (1.07 + 0.96 * v) * crown) * gather * (1 - 0.62 * fade(v, 0.9, 1))
    p += n * lift[..., None]
    shade = rgb("ac3436") * (1 - 0.28 * (1 - crown) * gather)[..., None]
    return p, n, shade


def cowl(fit):
    u, v = angles(fit.q(36, 22, 13), fit.q(15, 10, 6))
    a = mix(0.29, 2 * pi - 0.29, u)
    f = fade(abs(a - pi), 1.78, 2.89)
    y = 122.68 + v * 19.48 + 5.69 * f * (1 - v)
    fold = 1.24 * np.sin(v * pi * 5 + 0.93 * np.cos(4 * a)) + 0.67 * np.sin(
        a * 8 + 2 * v
    )
    y += 1.4 * np.sin(v * pi) + 0.51 * np.sin(4 * a)
    width = np.interp(
        y,
        [118, 123, 130, 134, 136, 138, 140, 142],
        [30.91, 29.41, 27.24, 25.71, 23.45, 18.54, 11.47, 9.44],
    )
    d = mix(15.73, 9.13, fade(y, 127, 140))
    radius = np.hypot(np.sin(a) / width, np.cos(a) / d) ** -1 + fold * 0.84
    radius += 0.93 * bell(a, pi / 2, 0.66) * bell(y, 135.59, 3.74)
    n = vec(np.sin(a), 0, np.cos(a))
    x = radius * np.sin(a)
    z = radius * np.cos(a) - 0.86
    # The pack bears on the rear of the shoulder wrap. Compress the folds
    # where the harness sits, keeping the neckline and both shoulders free.
    contact = fade(-np.cos(a), 0.12, 0.64) * fade(abs(x), 24, 12) * fade(y, 136, 131)
    return vec(x, y, mix(z, pack_lining(x, y), contact)), n, "3958a4"


def pack_lining(x, y):
    return -15.82 + 0.06 * (y - 117) + 0.002 * x**2


def cape(fit):
    m = fit.m
    hero = fit.guard
    m.bone = "Back"
    m.group("mantle")
    p, normal, tint = gathered(fit) if hero else cowl(fit)

    def bind(p, u=None, v=None):
        if not hero:
            # Pin the cape to the same joint as the pack until it clears the base.
            return "Back", "Trim", fade(p[..., 1], 99, 67)
        amount = fade(p[..., 1], 113, 73)
        f = (
            fade(p[..., 0], 14, 25)
            * fade(p[..., 1], 138, 118)
            * fade(p[..., 1], 111, 119)
            * 0.61
        )
        return (
            "Back",
            np.where(f > 0, BONES.index("LeftArm"), BONES.index("Trim")),
            np.maximum(f, amount),
        )

    bones = bind(p)
    m.surface(
        p,
        color=tint,
        swatch="cloth",
        bones=bones,
        closed=False,
    )
    m.surface(
        p - 0.34 * normal,
        color="682429" if hero else "213255",
        swatch="cloth",
        bones=bones,
        flip=True,
    )
    for path in (p[:, 0], p[:, -1], p[0], p[-1]):
        m.strand(
            path,
            0.33,
            "e5a256" if not hero else "8e2929",
            fit.q(5, 4, 3),
            weights=bind,
        )
    # Hang the fabric from the back half of the cowl. Folds widen and
    # the trailing corner lifts as it clears the heels.
    if hero:
        anchors = p[0, round((p.shape[1] - 1) * 0.44) :]
    else:
        anchors = p[
            0, round((p.shape[1] - 1) * 0.245) : round((p.shape[1] - 1) * 0.755) + 1
        ]
    u, v = angles(anchors.shape[0] - 1, fit.q(25, 17, 11))
    t = 1 - v
    a = 2 * u - 1
    flow = 1.43 * np.sin(11 * pi * u + 2 * v) + 1.02 * np.sin(7 * pi * u - v)
    x = (10.31 - 29.61 * a if hero else -4.71 - 32.91 * a) + 2.41 * np.sin(
        t * 5.31 + a * 2.34
    )
    y = (
        41.43 + 7 * abs(a) ** 1.78 - 5.37 * a if hero else 51.43 + 5.7 * a * a + 6.2 * a
    ) + 1.16 * flow
    z = -26.21 + 8.43 * a * a + 2.33 * flow - 3.96 * np.sin(4.1 * t - 0.34)
    if hero:
        x += t * (1.48 * flow + 3.26 * np.cos(a * 2.4))
        y += 4.13 * a + 0.5 * flow - 1.97 * np.cos(a * 3)
        # Gravity draws the free hem down behind the legs. Keep enough room
        # behind the belt for stride swing and preserve the pinned seam.
        z = -17.9 + 3.6 * a * a + 1.13 * flow - 2.2 * t - 1.9 * np.sin(pi * t)
        z += 5.6 * fade(t, 0.56, 0.93)
    k = fade(t, 0, 0.8)
    sheet = vec(
        mix(anchors[:, 0], x, k),
        mix(anchors[:, 1], y, t),
        mix(anchors[:, 2], z, fade(t, 0, 0.33)),
    )
    if not hero:
        # Keep the exact seam shared with the cowl. Let the free sides fold
        # while the centre stays against the back down to the bag's base.
        x, y, z = np.moveaxis(sheet, -1, 0)
        flat = mix(anchors[:, 2], pack_lining(x, y), fade(t, 0, 0.18))
        sheet[..., 2] = mix(z, flat, fade(abs(x), 24, 16) * fade(y, 86, 102))
    m.surface(sheet, swatch="border", bones=bind(sheet))
    m.surface(
        sheet + [0, 0, 0.66],
        color="781c24" if hero else "293461",
        swatch="wool",
        flip=True,
        bones=bind(sheet),
    )
    for path in [sheet[:, 0], sheet[:, -1], sheet[0]]:
        m.strand(
            path,
            0.39,
            "c36b36" if hero else "d59846",
            fit.q(5, 4, 3),
            weights=bind,
        )
    if hero:
        start = len(m.parts)
        pin = np.array((6.68, 129.81, 13.94))
        medallion(fit, pin, 3.83)
        for points, *_ in m.parts[start:]:
            points[:] = tilt(points, -0.57, pin, (1, 2))
    else:
        for s in [-1, 1]:
            pebble(m, (s * 5.03, 129.28, 15.3), (2.03, 2.08, 1.28), GOLD, mat=METAL)
        m.strand(
            [(-5.03, 129.33, 15.08), (0, 128.16, 15.73), (5.03, 129.33, 15.08)],
            0.72,
            HIDE,
            5,
            8,
        )
        m.strand(
            [(-5.03, 129.33, 15.08), (-7.37, 126.84, 13.32), (-7.47, 121.16, 13.28)],
            0.33,
            GOLD,
            5,
            8,
            mat=METAL,
        )
        medallion(fit, np.array((-7.51, 119.38, 13.39)), 3.94, True)


def dress(fit):
    if fit.name in (NELL, GARDEN, RUINS):
        scarf(fit)
    if fit.name in (IRI, KATE):
        cape(fit)
    if fit.guard:
        bronze(fit)
    if fit.name == DELLA:
        m = fit.m
        m.bone = "Back"
        # A continuous loop follows the base of the neck under the braid.
        m.group("pendant")
        k = fit.q(27, 20, 15)
        t = np.linspace(-1, 1, k * 2 + 1)
        a = np.sign(t) * np.pi * np.abs(t) ** 1.62
        y = np.interp(
            abs(a),
            [0, 0.15, 0.35, 0.66, 1.18, 1.67, pi],
            [131.62, 133.54, 136.24, 138.35, 139.3, 139.46, 139.21],
        )
        # Round the path in height first, then lay the cord around the
        # neck. Averaging 3D points shortens the cord through the skin.
        y[1:-1] = (y[:-2] + 2 * y[1:-1] + y[2:]) * 0.25
        pad = fit.q(0.42, 0.49, 0.58) + 0.18 * fade(y, 137, 139)
        # Keep the cord spreading outwards as the shoulder narrows into
        # the neck. Follow the changing surface depth at each height.
        target = np.interp(
            abs(a), [0, 0.26, 0.43, 0.71, 1.24], [0, 3.93, 4.68, 5.14, 5.94]
        )
        elbow = np.arcsin(np.minimum(0.98, target / (fit.radii(y)[0] + pad)))
        a = mix(
            a, np.sign(a) * elbow, fade(abs(a), 0.15, 0.33) * fade(abs(a), 1.23, 0.86)
        )
        path = fit.form(a, y, pad, skin=True)
        m.strand(path, 0.23, HIDE, fit.q(5, 4, 3))
        pebble(
            m,
            path[len(a) // 2] + [0, -1.43, 0.76],
            (1.44, 1.92, 0.81),
            "c99149",
            mat=METAL,
        )


def bronze(fit):
    """Kate's single sculpted shoulder and a split riding tunic."""
    m = fit.m
    q = fit.q
    m.group("bronze")
    m.bone = "RightArm"
    for j in range(2):
        u, v = angles(q(27, 18, 11), q(10, 7, 5))
        a = (u - 0.5) * 2 * pi
        b = mix(0.28 if j else -0.31, pi * 0.49999, v)
        r = (8.67 if j else 8.47) * np.cos(b)
        # Raised central crease and two lapped scallops over the bicep.
        x = (-20.17 if j else -21.36) + r * np.sin(a)
        y = (
            (130.17 if j else 128.34)
            + (8 if j else 7.19) * np.sin(b)
            + 0.93 * np.cos(a * 3) * (1 - v)
        )
        z = -0.23 + 1.13 * r * np.cos(a)
        p = vec(x, y, z)

        def move(p, u=None, v=None):
            return ("RightArm", "Back", fade(p[..., 0], -23, -12) * 0.85)

        patina = (
            rgb("b57337" if j else "966138")
            * (0.84 + 0.14 * np.sin(a * 3) + 0.26 * fade(v, 0.14, 0.34))[..., None]
        )
        m.surface(
            p, closed=True, color=patina, swatch="leather", mat=METAL, bones=move(p)
        )
        m.strand(p[0], 0.47, "ffc466", q(6, 4, 3), mat=METAL, weights=move)
        if m.detail and j:
            m.strand(p[2], 0.21, "da9b45", 4, mat=METAL, weights=move)
            # Hammered lozenge around the outer rivet, above the lower rim.
            for offset in (0, -np.pi / 2):
                a1 = offset + 0.39 * np.array(
                    [0.0, 0.42, 1, 0.42, 0, -0.42, -1, -0.42, 0]
                )
                b1 = np.array([0.52, 0.7, 0.82, 0.93, 1.22, 0.93, 0.82, 0.7, 0.52])

                def plate(a, b):
                    r = 8.87 * np.cos(b)
                    return vec(
                        -20.17 + r * np.sin(a),
                        130.17
                        + 8.19 * np.sin(b)
                        + 0.93 * np.cos(3 * a) * (1 - (b - 0.28) / 1.29),
                        -0.23 + 1.13 * r * np.cos(a),
                    )

                m.strand(plate(a1, b1), 0.26, "ffc466", 5, mat=METAL, weights=move)
                pin = plate(offset, 0.845)
                pebble(m, pin, (0.59, 0.59, 0.59), GOLD, mat=METAL, bones=move(pin))
            for pt in p[1, 1::4]:
                pebble(m, pt, (0.41, 0.41, 0.41), GOLD, mat=METAL, bones=move(pt))
    m.bone = "Back"
    # Shaped tunic seams, standing collar, and edges of the waist panels.
    for s in [-1, 1]:
        a = s * np.linspace(0.45, pi, q(20, 12, 7))
        u, v = angles(len(a) - 1, q(6, 4, 2))
        y = mix(fit.edge(a) - 0.22, 140.68 + 1.21 * np.sin(abs(a)), v)
        p = fit.form(a, y, 0.17 + v * 2.03)
        m.surface(p, swatch="leather", color="6e2631", flip=s < 0)
        m.surface(
            p * 0.994 + [0, 0.74, -0.09], swatch="leather", color="531923", flip=s > 0
        )
        collar = fit.neck_angles()
        neck = s * collar[(collar >= 0) & (collar <= 0.45)]
        edge = fit.form(neck, fit.edge(neck), 0.17)
        m.strand(np.vstack([edge[:-1], p[:-1, 0], p[-1]]), 0.32, "e7a044", 5, mat=METAL)
        a = s * np.linspace(0.64, 0.46, q(14, 10, 6))
        y = np.linspace(99.81, 131.75, len(a))
        fit.seam(fit.form(a, y, 0.26), 0.192, "c07840", SATIN)
        if m.detail:
            fit.seam(fit.form(a + 0.063 * s, y, 0.25), 0.114, "481d1c", SATIN)
        u, v = angles(q(14, 10, 7), q(10, 7, 4))
        a = s * mix(0.52, 2.44, u)
        y = mix(73.01 + u * 3.61 + 2.38 * np.sin(pi * u), 96.71, v)
        p = fit.form(a, y, 1.42 + 0.86 * (1 - v))
        p[..., 2] += fade(y, 94, 73) * 3.23
        bones = ("Root", "LeftLeg" if s > 0 else "RightLeg", fade(y, 92, 71) * 0.56)
        m.surface(p, swatch="leather", color="613326", bones=bones, flip=s < 0)
        m.strand(
            p[0],
            0.34,
            "b87541",
            4,
            bones=("Root", "LeftLeg" if s > 0 else "RightLeg", 0.51),
        )
    m.bone = "Root"
    u, v = angles(q(16, 11, 7), q(11, 7, 5))
    a = (u - 0.5) * 1.31
    y = mix(68.54 + 10.46 * abs(u - 0.5), 95.34, v)
    p = fit.form(a, y, 2.36 + 1.32 * (1 - v))
    p[..., 2] += fade(y, 94, 68) * 3.81
    p[..., 0] += 1.36 * (1 - v)
    w = fade(y, 94, 66) * 0.28
    m.surface(p, swatch="border", color="e7d1c7", bones=("Root", "Trim", w))
    m.surface(p - [0, 0, 0.51], color="4d211e", flip=True, bones=("Root", "Trim", w))
    for path in (p[:, 0], p[:, -1], p[0]):
        m.strand(
            path,
            0.32,
            "d49b4c",
            q(5, 4, 3),
            weights=lambda p, u, v: ("Root", "Trim", fade(p[..., 1], 94, 66) * 0.28),
        )
    for s in [-1, 1]:
        for a in [0.43, 0.78, 1.13]:
            pebble(m, fit.form(s * a, 98.31, 1.13), (0.42, 0.47, 0.43), GOLD, mat=METAL)
