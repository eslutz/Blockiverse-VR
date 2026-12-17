"""Inn, landing and field professions. Hand props use the palm's local rest pose."""

import numpy as np
from anatomy import loft, pebble
from coiffure import lock
from studio import METAL, SATIN, angles, fade, mix, pi, rgb, vec
from tailoring import EDGE, GOLD, HIDE, LINEN, waist_weights
from wardrobe import (
    ARCHIVE,
    BAKER,
    BEN,
    LAMP,
    MARA,
    MASON,
    NET,
    OWEN,
    POND,
    PORTER,
    TESS,
)


def cropped(m, color):
    # Taper against the ear, then turn the ends under the jaw for Tess.
    bob = m.name == TESS
    # A continuous cap with a rolled-under hem. The ribs are shallow at
    # the scalp and open up towards the bottom rather than stacking tubes.
    u, v = angles(m.select(46, 30, 18), m.select(16, 10, 7))
    edge = 1.19 if bob else 1.37
    a = edge + (2 * pi - 2 * edge) * u
    if bob:
        # Tess tucks one side behind her right ear as she works.
        a -= 0.62 * fade(u, 0.67, 1) * fade(v, 0.42, 0.69)
    where = np.minimum(a, 2 * pi - a)
    bottom = (
        (143.53 if bob else 149.7)
        + (1.87 if bob else 4) * fade(where, 2.88, edge)
        + 0.58 * np.sin(a * 5.5)
    )
    b = np.minimum(1, v / 0.59) * 1.62 + 0.17
    wave = (0.027 if bob else 0.018) * np.sin(a * 23 + 2.4 * v + np.sin(a * 9))
    rad = np.sin(b) * (1 + wave + 0.029 * np.sin(a * 6 + 2 * v))
    rad *= 1 - 0.23 * fade(v, 0.89, 1) - 0.41 * fade(where, edge + 0.15, edge)
    h = 156.42 + 12.46 * np.cos(b)
    h = mix(h, bottom, fade(v, 0.59, 1))
    p = vec(
        (11.52 if bob else 10.56) * np.sin(a) * rad,
        h,
        (12.6 if bob else 11.87) * np.cos(a) * rad - 0.88,
    )
    tone = rgb(color) * (1.09 + 0.074 * np.sin(a * 15 + 3 * v) - 0.13 * v)[..., None]
    from studio import HAIR

    m.surface(p, swatch="hair", mat=HAIR, color=tone, flip=True)
    # The part and temple lengths are specific to each character.
    if bob:
        for s in (-1, 1):
            for i in range(3):
                x = i * 0.93
                if s < 0:
                    lock(
                        m,
                        [
                            (3.1, 167.36, 1.9, 1, 1),
                            (-2.47 - x, 166.2, 6.93 - x, 2.01, 1.98),
                            (-7.23 - x, 162.21, 7.92 - x, 2.26, 1.48),
                            (-9.23 - 0.61 * x, 158.71, 5.49 - x, 1.53, 1.33),
                            (-10.22 - 0.39 * x, 156.54, 1.25 - x, 1.55, 1.16),
                            (-10.03 - 0.39 * x, 153.78, -2.28 - x, 1.57, 1.38),
                            (-9.65 - 0.41 * x, 148.91, -2.65 - x, 1.87, 1.44),
                            (-8.35 - 0.47 * x, 145.64, -1.65 - x, 1.4, 1.11),
                            (-7.1, 144.87, -1.04 - x, 0.21, 0.2),
                        ],
                        rgb(color) * (1.26 - i * 0.088),
                        twist=0.18,
                    )
                    continue
                lock(
                    m,
                    [
                        (3.1, 167.36, 1.9, 1, 1),
                        (s * (3.64 + x), 166.2, 6.74 - x, 2.03, 1.71),
                        (s * (7.65 + x), 161.51, 7.52 - x, 2.18, 1.54),
                        (s * (9.01 + x), 155, 5.63 - x, 1.7, 1.54),
                        (s * (9.35 + 0.58 * x), 149.32, 4.48 - x, 1.76, 1.2),
                        (s * (8.53 + 0.5 * x), 144.64 + x * 0.41, 3.9 - x, 1.22, 0.7),
                        (s * 7.4, 144.2 + x * 0.42, 3.85 - x, 0.11, 0.17),
                    ],
                    rgb(color) * (1.23 - i * 0.088),
                    twist=0.13,
                )
    else:
        # Choppy side-swept fringe, with the cut line sitting above the brows.
        for i, (x, width, length, sweep) in enumerate(
            [
                (-7.1, 2.33, 2.74, -1.2),
                (-4.71, 3.31, 1.62, -1.8),
                (-1.68, 3.82, 2.21, -2.8),
                (1.75, 3.36, 1.08, -1.62),
                (5.22, 3.51, 1.66, 1.48),
                (7.84, 1.81, 3.62, 1.21),
            ]
        ):
            tip = x + sweep
            lock(
                m,
                [
                    (x * 0.66 + 2, 165.9, -4.2, width * 0.71, 0.57),
                    (x * 0.72 + 1.32, 168.12 - 0.042 * x * x, 1.37, width, 1.67),
                    (
                        x - 0.21,
                        165.58 - 0.037 * x * x,
                        7.01 - 0.026 * x * x,
                        width,
                        1.57,
                    ),
                    (
                        x + sweep * 0.73,
                        163.7 - length,
                        9.67 - 0.056 * tip * tip,
                        width * 0.8,
                        1.32,
                    ),
                    (tip, 162.62 - length, 9.91 - 0.067 * tip * tip, 0.26, 0.17),
                ],
                rgb(color) * (0.93 + 0.066 * (i % 4)),
                twist=0.23,
            )


def hoop(m, center, rx, ry, radius, color=GOLD, mat=METAL, axis=0):
    t = np.linspace(0, 2 * pi, m.select(18, 12, 8))
    p = vec(rx * np.cos(t), ry * np.sin(t), np.zeros_like(t))
    if axis == 1:
        p = p[:, [0, 2, 1]]
    m.strand(p + center, radius, color, m.select(6, 4, 3), mat=mat)


def marsh_sash(fit):
    """Bind two lengths of rush embroidery into the belt on Tess's free hip."""
    m, q = fit.m, fit.q
    m.bone = "Root"
    for lower in (True, False):
        u, v = angles(q(10, 6, 4), q(14, 10, 6))
        a = (0.34 if lower else 0.535) + (u - 0.5) * (0.4 if lower else 0.52)
        a += 0.21 * (1 - v) ** 2
        y = mix((77.7 if lower else 71.8) + 1.75 * u, 96.64, v)
        # Under the leather at the top. As cloth clears the belt, it turns
        # out over the lap of the jacket with a little air under the hem.
        pad = mix(4.88 if lower else 6.26, 1.69, fade(y, 87, 96.6))
        pad += (1 - v) * (0.39 * np.sin(3 * pi * u) + 0.44 * np.cos(2 * pi * v))
        p = fit.form(a, y, pad)
        m.surface(
            p,
            swatch="paper",
            color="d4ae80" if lower else "ffffff",
            bones=waist_weights(p),
        )
        inside = p - np.array([0.14, 0, 0.27])
        m.surface(inside, color="a16c1d", bones=waist_weights(inside), flip=True)
        for k in (0, -1):
            edge = np.stack([inside[:, k], p[:, k]], axis=1)
            m.surface(edge, color="efbe5a", flip=k == 0, bones=waist_weights(edge))
        fit.seam(p[0], 0.27, "f1bd5e", SATIN)
        if m.detail:
            for tip in p[0, 1::2]:
                m.strand(
                    [
                        tip,
                        tip + [0.03, -0.71, 0.04],
                        tip + [0.061, -2.51, 0.26],
                        tip + [0.09, -2.67, 0.21],
                    ],
                    0.41,
                    "ffcb75",
                    q(5, 4, 3),
                    4,
                    profile=(0.62, 0.41, 1, 0.21),
                )


def lily(fit, wrist):
    """Mirror the pencil grip. The curved stem passes between thumb and forefinger."""
    m, q = fit.m, fit.q
    m.group("water lily")
    palm = wrist + [-4.91, 0.0, 6.47]
    heart = palm + [-1.36, 11.74, 1.12]
    m.strand(
        [
            palm + [1.17, -7.44, -0.06],
            palm + [0.07, -2, 0],
            palm,
            palm + [-0.23, 5.33, 0.41],
            heart,
        ],
        0.46,
        "849e38",
        q(7, 5, 4),
        q(10, 6, 4),
        profile=(0.8, 1, 1, 0.84, 1.54),
    )
    # A heart-shaped pad, folded and drooping over the edge of her hand.
    u, v = angles(q(16, 10, 6), q(5, 3, 2))
    a = mix(0.109, 2 * pi - 0.109, u)
    r = (0.014 + v) * (1 - 0.24 * np.cos(a))
    x = 4.29 * r * np.cos(a)
    z = 3.26 * r * np.sin(a)
    p = heart + vec(x - 3.28, x * 0.29 - 0.73 - 0.88 * r**3 - 0.2 * z, z)
    m.surface(
        p, color=mix(rgb("41591e"), rgb("97ad52"), v[..., None]), outward=(0, 1, 0)
    )
    m.surface(p - [0, 0.14, 0], color="6b822b", outward=(0, -1, 0))
    m.strand(
        [palm + [-0.26, 6.81, 0.34], heart + [-2.08, -2.02, 0.01], p[0, 0]],
        0.21,
        "779234",
        q(6, 4, 3),
        q(6, 4, 2),
    )
    if m.near:
        drop = p[-1, p.shape[1] // 2] - [0, 0.47, 0]
        pebble(m, drop, (0.26, 0.51, 0.25), "7ddedd", mat=SATIN)
    # Stagger the two whorls. Each petal cups the centre, with a pale tip
    # and a darker back to keep the shape legible in daylight.
    for inner in (0, 1) if m.detail else (0,):
        count = q(8, 7, 6) - 2 * inner
        u, v = angles(q(4, 3, 2), q(5, 4, 3))
        r = (4.77 - 1.65 * inner) * v**1.19
        width = (1.74 - 0.48 * inner) * (np.sin(pi * v) ** 0.73 + 0.045) * (2 * u - 1)
        elevation = 0.56 * v + (2.7 + 1.24 * inner) * v**2 + 0.26 * width**2
        for i in range(count):
            a = (i + 0.41 * inner) * 2 * pi / count
            x = np.sin(a) * r + np.cos(a) * width
            z = np.cos(a) * r - np.sin(a) * width
            p = heart + vec(x, elevation - 0.32 * z - 0.12 * x, z)
            m.surface(
                p,
                color=mix(
                    rgb("fff3b6"), rgb("efdfff" if inner else "c09ae5"), v[..., None]
                ),
                outward=(0, 1, 0.35),
            )
            m.surface(
                p - [0, 0.095, 0],
                color=mix(rgb("9672be"), rgb("edcaff"), v[..., None]),
                outward=(0, -1, -0.35),
            )
    pebble(m, heart + [0, 1.24, 0.16], (1.46, 1.4, 1.38), "ffad27", mat=SATIN)
    if m.near:
        for i in range(9):
            a = 2 * pi * i / 9
            tip = heart + [np.sin(a) * 1.29, 2.81 - 0.37 * np.cos(a), np.cos(a) * 1.18]
            m.strand([heart, tip], 0.17, "ffcc60", 4, 2)
            pebble(m, tip, (0.18, 0.32, 0.18), "ffdf87")


def vest(fit):
    # Two short skirt panels cover the trousers at the back and sides and
    # open at the button placket. The strap and key ring hang over the hem.
    m, q = fit.m, fit.q
    m.group("waistcoat")
    m.bone = "Root"
    u, v = angles(q(40, 26, 16), q(10, 7, 4))
    start = 0.026 + 0.113 * (1 - v) ** 2
    a = mix(start, 2 * pi - start, u)
    hem = 83.5 + 1.14 * np.cos(4 * a) + 0.72 * np.sin(a * 2)
    y = mix(hem, 96.6, v)
    pad = mix(1.94 + 0.6 * np.cos(7 * a), 0.31, v)
    p = fit.form(a, y, pad)
    m.surface(p, color=fit.coat, swatch="cloth", bones=waist_weights(p))
    liner = fit.form(a[0], y[0] + 0.97, -0.43)
    m.surface(np.stack((liner, p[0])), color=fit.coat * 0.54, swatch="cloth")
    fit.seam(p[0], 0.3, fit.coat * 1.42, SATIN)
    for k in (0, -1):
        turn = np.stack((p[:, k], fit.form(a[:, k], y[:, k], -0.34)), axis=1)
        m.surface(
            turn,
            color=fit.coat * 0.57,
            swatch="cloth",
            bones=waist_weights(turn),
            flip=k == 0,
        )
    m.bone = "Back"
    end = 130.07 if fit.name == OWEN else 124.81
    h = np.linspace(100.36, end, q(14, 9, 6))
    seam = fit.form(-0.205 if fit.name == OWEN else -0.066, h, 0.1)
    fit.seam(seam, 0.23, fit.coat * 0.57, SATIN)
    if m.detail:
        fit.seam(
            fit.form(-0.23 if fit.name == OWEN else -0.092, h, 0.16),
            0.14,
            fit.coat * 1.42,
            SATIN,
        )


def uniform(fit):
    name, m, q = fit.name, fit.m, fit.q
    if name not in (
        MARA,
        OWEN,
        TESS,
        BEN,
        LAMP,
        BAKER,
        MASON,
        POND,
        PORTER,
        NET,
        ARCHIVE,
    ):
        return
    if name in (BEN, OWEN):
        vest(fit)
    m.group("workwear")
    m.bone = "Back"
    if name in (OWEN, TESS, MARA):
        # A sewn yoke reaches to the collar, covering the shoulder
        # between the top of the jacket and the rolled seam of the sleeve.
        u, v = angles(q(32, 21, 13), q(9, 7, 4))
        a = mix(0.47, 2 * pi - 0.47, u)
        y = mix(132.31 - 3.45 * np.cos(a), 139.05 + 0.49 * np.sin(a) ** 2, v)
        pad = 0.87 + 1.2 * np.sin(v * pi) + (0.76 if fit.open else 0)
        if name == OWEN:
            pad = mix(-0.47, pad, fade(v, 0.09, 0.36))
        elif name == MARA:
            # The front of the yoke tucks under the two rolled lapels.
            a = mix(fit.opening(y) + 0.02, 2 * pi - fit.opening(y) - 0.02, u)
            pad = mix(0.51, pad, fade(v, 0.27, 0.61))
        p = fit.form(a, y, pad)
        m.surface(p, swatch="cloth", color=fit.coat * 1.08)
        inside = fit.form(a[-1], y[-1] - 0.57, -0.51)
        m.surface(np.stack([p[-1], inside]), color=fit.coat, swatch="cloth")
        fit.seam(p[-1], 0.31, fit.coat * 1.31, SATIN)
        for i in [0, -1]:
            m.surface(
                np.stack(
                    [
                        p[:, i],
                        fit.form(a[:, i], y[:, i], -0.93 if name == OWEN else -0.19),
                    ],
                    axis=1,
                ),
                flip=i == 0,
                color=fit.coat,
                swatch="cloth",
            )
            if name != OWEN:
                fit.seam(p[:, i], 0.38, fit.coat * 1.41, SATIN)
        if name == OWEN:
            # A turned linen shirt collar peeks through the waistcoat.
            u, v = angles(q(32, 21, 14), q(8, 5, 3))
            a = mix(0.006 + 0.22 * v, 2 * pi - 0.006 - 0.22 * v, u)
            low = 128.28 + 7.85 * fade(np.minimum(a, 2 * pi - a), 0, 0.81)
            y = mix(low, 141.69 + 0.97 * np.cos(a), v)
            # Tuck the neckband inside the yoke all the way around the back.
            stand = fade(np.minimum(a, 2 * pi - a), 0.42, 0.76)
            inset = stand * fade(y, 140.4, 138.83)
            p = fit.form(a, y, 1.14 + 0.63 * np.sin(v * pi) - 1.71 * inset)
            m.surface(p, color=LINEN, swatch="shirt")
            rim = fit.form(a[-1], y[-1] - 0.43, -0.21)
            m.surface(np.stack((p[-1], rim)), color="c19c67")
            for side in (0, -1):
                edge = np.stack(
                    (p[:, side], fit.form(a[:, side], y[:, side] - 0.11, -0.13)), axis=1
                )
                m.surface(edge, color="d7b07b", flip=side == 0)
                fit.seam(p[:, side], 0.23, LINEN, SATIN)
            for s in (-1, 1):
                u, v = angles(q(6, 4, 3), q(11, 8, 6))
                a = s * (0.004 + v * 0.479 + u * (0.39 * np.sin(v * pi) + 0.094 * v))
                y = 128.31 + v * 10.12 - 0.83 * u * v**2 + 0.31 * u
                pad = 0.76 + 2.71 * np.sin(v * pi) + 0.55 * np.sin(u * pi) * v
                p = fit.form(a, y, pad)
                m.surface(p, swatch="cloth", color=fit.coat * 1.17, flip=s < 0)
                # Fold the free edge back onto the waistcoat. The underside
                # is visible in profile when viewed at conversation distance.
                for k in (0, -1):
                    lining = fit.form(a[:, k], y[:, k], -0.11)
                    m.surface(
                        np.stack((p[:, k], lining), axis=1),
                        swatch="cloth",
                        color=fit.coat * 0.91,
                        flip=(k == 0) == (s > 0),
                    )
                fit.seam(p[:, -1], 0.32, "ce9752", SATIN)
                m.surface(
                    np.stack([p[-1], fit.form(a[-1], y[-1] - 0.6, 0.4)]),
                    color=fit.coat,
                    flip=s < 0,
                )

    if name in (BEN, PORTER, MASON, ARCHIVE):
        shade = {BEN: "a6a7a5", PORTER: "315e9a", MASON: "aa7e52", ARCHIVE: "463356"}[
            name
        ]
        u, v = angles(q(36, 19, 13), q(11, 7, 4))
        a = 2 * pi * (u - 0.5)
        drape = 1 - np.abs(np.sin(a + (0.17 if name == BEN else 0)))
        y = mix(131.2 - 6.4 * drape, 140.94 + 1.51 * np.sin(a * 2), v)
        pad = 1.65 + 1.48 * np.sin(v * pi) + 0.59 * np.sin(v * 5 * pi + np.sin(a * 2))
        if name == BEN:
            # Both layers of the scarf rise together where they rest on the
            # sleeve. Keep the bottom facing clear of the swinging arm.
            phase = v * pi * 5.1 + 1.22 * np.sin(a + 0.64)
            hem = 124.76 + 7.81 * np.abs(np.sin(a + 0.17)) + 2.15 * np.sin(a) ** 6
            hem += 0.86 * np.sin(2 * a) - 0.32 * np.cos(a)
            y = mix(hem, 141.48 + 1.21 * np.sin(a * 2), v)
            y += (np.sin(a * 2 + v * 3) - 0.56 * np.cos(phase)) * np.sin(v * pi)
            pad = 1.56 + 2.43 * np.sin(v * pi) + 0.74 * np.sin(phase)
            pad += 0.89 * np.sin(a) ** 4 * (1 - v)
        p = fit.form(a, y, pad)
        m.surface(
            p,
            closed=True,
            swatch="wool",
            color=rgb(shade) * (1 + 0.09 * np.sin(v * 5 * pi))[..., None],
        )
        if m.detail:
            fit.seam(p[0], 0.42, rgb(shade) * 1.42, SATIN)
        # Fold the cowl in against the neck on top.
        p1 = fit.form(a[-1], y[-1] - 0.53, -0.57)
        m.surface(np.array([p[-1], p1]), closed=True, swatch="wool", color=shade)
        if name == BEN:
            lining = fit.form(a[0], hem[0] + 0.47, -0.26)
            m.surface(
                np.stack([lining, p[0]]), closed=True, swatch="wool", color="847d75"
            )
            pin = fit.front(6.35, 131.7, 5.51 if m.detail else 4.47)
            if m.detail:
                # Visible folded facing, with its lower edge bound in tan thread.
                u, v = angles(q(36, 19, 13), q(5, 4, 3))
                a = 2 * pi * (u - 0.5)
                start = hem[0] + 1.66 + np.cos(a[0] - 0.73)
                y = start + v * (4.86 - 2.18 * np.sin(a) ** 4)
                pad = 1.63 + (2.51 + 1.27 * np.sin(v * pi)) * (1 - v**3)
                pad -= 1.91 * fade(np.cos(a), -0.26, -0.94) * (1 - v) ** 2
                fold = fit.form(a, y, pad)
                inside = fit.form(a[0], start + 0.31, 1.12)
                m.surface(
                    np.stack((inside, fold[0])),
                    closed=True,
                    swatch="wool",
                    color="827c73",
                )
                m.surface(fold, closed=True, swatch="wool", color="b4afa4")
                fit.seam(fold[0], 0.26, "d6b78e", SATIN)
            # A slanted clasp follows the plane of the wool. Both ends of
            # the fastening pin turn back under the scarf.
            angle = np.linspace(0, 2 * pi, q(21, 14, 9))
            x, y = 1.77 * np.cos(angle), 1.71 * np.sin(angle)
            ring = vec(x, y, -0.22 * x - 0.52 * y)
            m.strand(pin + ring, 0.35, GOLD, q(6, 4, 3), mat=METAL)
            m.strand(
                pin
                + np.array(
                    [
                        (-1.44, -1.79, -1.88),
                        (-1.24, -1.83, 1.46),
                        (1.21, 1.87, -0.96),
                        (1.17, 1.93, -3.36),
                    ]
                ),
                0.24,
                GOLD,
                q(6, 4, 3),
                mat=METAL,
            )
    if name in (MARA, TESS, OWEN, LAMP):
        # A counter sash, placket, or waterproof facing cut on the torso.
        if name == OWEN:
            for s in (-1, 1):
                for y in (105, 111, 117, 123):
                    pebble(
                        m,
                        fit.front(s * 3.1, y, 0.33),
                        (0.89, 0.89, 0.62),
                        GOLD,
                        METAL,
                    )
            m.bone = "Root"
            # Keeper's keys clipped to the belt, wards offset in length.
            ring = fit.front(11, 97.23, 2.84)
            hoop(m, ring, 3.18, 3.29, 0.44)
            m.strand([ring + [0, 2, 0], ring + [0, 2.91, -3]], 0.63, HIDE)
            for i, off in enumerate((-2.23, 0.04, 2.13)):
                pt = ring + [off, -2.92 + abs(off) * 0.37, 0.06 + i * 0.27]
                tone = ["dfad5b", "a9b1b3", "e69e47"][i]
                hoop(m, pt, 1.03, 1.34, 0.36, tone)
                end = pt + [off * 0.56, -6.52 - i * 1.65, 1]
                m.strand([pt + [0, -1, 0], end], 0.37, tone, 5, mat=METAL)
                for j in range(1 if not m.detail else 2):
                    m.strand(
                        [end + [0, j * 1.05, 0], end + [1.42 - 0.54 * j, j * 1.05, 0]],
                        0.34,
                        tone,
                        4,
                        mat=METAL,
                    )
        else:
            u, v = angles(q(32, 17, 10), q(6, 4, 3))
            a = 2 * pi * (u - 0.5)
            y = 101 + 5 * v + 1.19 * np.sin(a)
            pad = (1.94 if fit.open else 0.92) + 0.42 * np.sin(pi * v)
            tone = {MARA: "b04428", TESS: "c58a2b", LAMP: "f2ab31"}[name]
            if name in (MARA, TESS):
                y = mix(100.2 + 0.42 * np.cos(a * 2), 107.52 + 1.17 * np.sin(a), v)
                fold = np.cos(4 * pi * v + 0.95 * np.sin(a * 2))
                pad += 0.43 + 0.31 * fold
                # The bottom edge disappears beneath the leather belt.
                y -= 0.97 * fade(v, 0.22, 0)
                pad = mix(1.27, pad, fade(v, 0, 0.25))
                tone = rgb(tone) * (0.94 + 0.18 * fold[..., None])
            p = fit.form(a, y, pad)
            m.surface(
                p, closed=True, swatch="cloth", color=tone, bones=waist_weights(p)
            )
            if name in (MARA, TESS):
                edge = np.stack([p[-1], fit.form(a[-1], y[-1] - 0.49, 0.59)])
                m.surface(edge, color=tone[-1], bones=waist_weights(edge))
            if name == TESS:
                marsh_sash(fit)
            if m.detail:
                fit.seam(p[-1], 0.34, GOLD)
    if name in (NET, BAKER, MARA):
        # Front apron, cut away at both hips so it doesn't bridge the knees.
        u, v = angles(q(20, 13, 9), q(12, 9, 6))
        a = (u - 0.5) * (1.55 if name == MARA else 1.97)
        if name == MARA:
            m.group("apron")
            # Keep a ring near the belt even with six rows of cloth.
            v += 0.42 * v * (1 - v)
        h = 97 if name == MARA else 121.8
        y = mix(72.72 + 3.84 * (2 * u - 1) ** 4, h, v)
        if h > 100:
            a *= 1 - 0.47 * fade(y, 99, 122)
        pad = (
            (1.92 if fit.open else 1.09)
            + 1.23 * fade(y, 97, 72)
            + 0.28 * np.cos(a * 14) * fade(y, 96, 73)
        )
        p = fit.form(a, y, pad)
        tone = {MARA: "f3d6a4", NET: "265183", BAKER: "f2dbba"}[name]
        if name == MARA:
            # More fullness at the hem, gathered into the waist on both sides.
            pad += (1.04 + 0.43 * np.cos(10 * pi * u)) * (1.0 - v**2)
            pad += 0.45 * fade(v, 0.83, 0.2) * np.abs(2 * u - 1) ** 2
            # Tuck the gathers inside the leather, leaving the hem free.
            pad = mix(pad, 1.39, fade(y, 90.7, 94.5))
            p = fit.form(a, y, pad)
            m.surface(p, swatch="paper", bones=waist_weights(p))
        else:
            m.surface(p, swatch="shirt", color=tone, bones=waist_weights(p))
        if m.detail:
            fit.seam(p[0], 0.47, rgb(tone) * 0.73, SATIN)
        if h > 100:
            for s in (1, -1):
                a = s * np.linspace(0.48, 0.76, q(10, 7, 5))
                y = np.linspace(120, 135.6, len(a))
                fit.seam(fit.form(a, y, 1.18), 0.89, tone, SATIN)
    if name == POND:
        for s in (-1, 1):
            m.bone = "LeftFoot" if s == 1 else "RightFoot"
            x = s * (fit.hip * 0.516 + 1.83 * fit.leg)
            h = 29.52
            loft(
                m,
                [
                    (x, h + a, 0, r * fit.leg, r * fit.leg * 1.08)
                    for a, r in [
                        (-6.9, 5.12),
                        (-3, 5.94),
                        (-1, 6.21),
                        (0, 6.14),
                        (0.62, 4.63),
                    ]
                ],
                n=(14, 10, 7),
                k=(6, 5, 4),
                color="c0a47c",
                swatch="weave",
            )


def ferrywright_roll(fit, wrist):
    """Wool-lined canvas wrap, tied above and below the ferrywright's grip."""
    from sleeves import roll_grip

    m, q = fit.m, fit.q
    m.group("canvas roll")
    axis, across, inward = roll_grip()
    center = wrist + 6.8 * across + 6.12 * inward

    def at(h, x=0, z=0):
        return center + h * axis - x * across - z * inward

    # Return the rim into the roll. Leave a shadow inside the open end
    # and let the handle ends disappear between the wrapped cloth layers.
    m.sweep(
        [
            (*at(h), r, r)
            for h, r in [
                (-10.03, 0.07),
                (-10.11, 2.74),
                (-10.16, 4.31),
                (-9.91, 4.62),
                (-6.35, 4.57),
                (-4.75, 4.32),
                (-2, 4.49),
                (3.1, 4.52),
                (5.63, 4.34),
                (8.95, 4.56),
                (12.52, 4.81),
                (12.8, 4.57),
                (12.71, 4.19),
                (10.8, 4.08),
                (10.07, 0.1),
            ]
        ],
        q(20, 13, 9),
        q(24, 16, 11),
        axis=across,
        swatch="shirt",
        tint=lambda p, u, v: mix(
            rgb("deb177"), rgb("6a351c"), fade(v, 0.84, 0.949)[..., None]
        ),
    )
    for h, r in ((-5.58, 4.61), (6.32, 4.66)):
        m.sweep(
            [
                (*at(h + t), w, w)
                for t, w in [
                    (-0.82, r - 0.43),
                    (-0.56, r + 0.13),
                    (0.54, r + 0.12),
                    (0.8, r - 0.41),
                ]
            ],
            q(16, 11, 8),
            q(5, 4, 3),
            axis=across,
            swatch="belt",
            color="8a4524",
        )
        if m.detail:
            knot = at(h, 0, r + 0.28)
            pebble(m, knot, (0.81, 0.68, 0.56), HIDE)
            for side in (-1, 1):
                path = [
                    knot,
                    at(h + 0.79, side * 1.67, r + 0.54),
                    at(h + 0.36, side * 2.47, r + 0.22),
                    at(h - 0.39, side * 1.98, r + 0.29),
                    knot,
                    at(h - 0.91, side * 0.94, r + 0.29),
                    at(h - 1.93, side * 1.41, r + 0.17),
                ]
                m.strand(path, 0.23, "914625", q(5, 4, 3), q(14, 9, 5))
    if m.detail:
        m.strand(
            [at(h, -2.69, 3.73) for h in (-10.02, -7.43, -3.15, 4, 8.56, 12.49)],
            0.19,
            "914625",
            5,
        )
        # A visible spiral at the tightly rolled bottom edge.
        a = np.linspace(0, 4.6 * pi, q(33, 22, 14))
        m.strand(
            [
                at(-10.23, r * np.sin(t), r * np.cos(t))
                for t, r in zip(a, np.linspace(0.58, 4.38, len(a)))
            ],
            0.17,
            "976238",
            4,
        )
    for x, z, top, dye in (
        (-2, 0.51, 19.6, "a55229"),
        (0.35, -1.21, 16.7, "94522b"),
        (1.87, 0.85, 18.43, "ab734a"),
    ):
        m.sweep(
            [
                (*at(h, x, z), r, r)
                for h, r in [
                    (9.74, 0.78),
                    (13.34, 0.89),
                    (14, 1.1),
                    (top - 2.36, 1.09),
                    (top - 0.61, 1.23),
                    (top, 0.97),
                    (top + 0.33, 0.07),
                ]
            ],
            q(10, 7, 5),
            q(10, 7, 5),
            axis=across,
            tint=lambda p, u, v, dye=dye: mix(
                rgb(dye), rgb("e6ac53"), ((v > 0.239) & (v < 0.42))[..., None]
            ),
            mat=SATIN,
        )


def implements(fit, wrist, prop):
    name, m, q = fit.name, fit.m, fit.q
    if not prop or name not in (
        MARA,
        OWEN,
        TESS,
        BEN,
        LAMP,
        PORTER,
        BAKER,
        POND,
        NET,
        MASON,
    ):
        return False
    m.group("implements")
    # The handle sits inside the grasp, the trays on top of the palm.
    if name in (MARA, OWEN):
        # Rest the turned foot on the high point of the palm. The knuckles
        # and thumb spread beneath the plate, moving on the same wrist.
        p = wrist + ([0, 2.04, 9.71] if name == OWEN else [0, 1.91, 8.02])
    elif prop == "clay":
        p = wrist + [0, 1.39, 6.71]
    else:
        p = wrist + [0, -3.1, 7.2]
    x, y, z = p
    if name in (MARA, POND):
        # Shallow brass salver and reed sieve use different rims and bases.
        radius = 10.48 if name == MARA else 8.43
        shade = "d59a49" if name == MARA else "bc8449"
        rings = [
            (0.01, 0),
            (0.43, 0.06),
            (0.91, 0.29),
            (1, 1.42),
            (1, 2.04),
            (0.94, 2.21),
            (0.86, 0.8),
            (0.15, 0.58),
            (0.01, 0.6),
        ]
        loft(
            m,
            [(x, y + h, z, r * radius, r * radius * 0.86) for r, h in rings],
            n=(22, 15, 9),
            k=(13, 10, 8),
            color=shade,
            mat=METAL if name == MARA else SATIN,
        )
        if name == MARA:
            for i, (a, b) in enumerate([(-4.4, 0), (3.07, -2.38), (2.42, 3.32)]):
                # One brown glazed pitcher and a pair of cordial cups.
                rings = [
                    (0.08, 0),
                    (1.66, 0),
                    (1.72, 0.48),
                    (2.04, 1.46),
                    (2.16, 3.64),
                    (1.65, 4),
                    (1.23, 3.54),
                    (0.02, 3.52),
                ]
                if not i:
                    rings = [
                        (0.12, 0),
                        (2.11, 0.1),
                        (2.84, 2.03),
                        (2.95, 4.63),
                        (1.36, 6.8),
                        (1.68, 8.29),
                        (1.22, 8.26),
                        (0.03, 7.14),
                    ]
                    hoop(m, (x - 7.12, y + 5.24, z), 1.83, 2.41, 0.41, "ac6032", SATIN)
                loft(
                    m,
                    [(x + a, y + 0.54 + h, z + b, r, r) for r, h in rings],
                    n=(12, 9, 6),
                    k=(13, 10, 7),
                    mat=SATIN,
                    tint=lambda p, u, v, i=i: (
                        mix(
                            rgb("1e7971" if i else "b76332"),
                            rgb("ffce82"),
                            ((v < 0.26) | (v > 0.65))[..., None],
                        )
                        * (1 - 0.68 * (v > 0.8))[..., None]
                    ),
                )
        elif m.detail:
            for i in range(-2, 3):
                d = np.sqrt(42 - 4 * i * i)
                for s in (-1, 1):
                    m.strand(
                        [p + [2 * i, 0.97, -d], p + [2 * i + s * 0.2, 0.99, d]],
                        0.22,
                        HIDE,
                        3,
                    )
    elif name == OWEN:
        # Candle in a chamberstick with a broad, turned foot.
        loft(
            m,
            [
                (x, y + h, z, r, r)
                for h, r in [
                    (0, 0.13),
                    (0.14, 4.8),
                    (1.2, 6.53),
                    (1.6, 6.48),
                    (0.71, 4.2),
                    (0.94, 3.2),
                    (3.7, 2.36),
                    (3.91, 0.22),
                ]
            ],
            n=(20, 14, 9),
            k=(14, 10, 7),
            color="c99151",
            mat=METAL,
        )
        loft(
            m,
            [
                (x, y + h, z, r, r)
                for h, r in [(3, 1.97), (9.6, 1.83), (10.18, 1.92), (10.21, 0.02)]
            ],
            n=(14, 10, 7),
            k=(7, 5, 4),
            color=LINEN,
        )
        from studio import GLOW

        m.strand([p + [0, 9.2, 0], p + [0, 11, 0]], 0.22, "473434", 4)
        if m.detail:
            for a, length in (
                (0.16, 2.21),
                (0.94, 1.33),
                (-1.24, 1.78),
                (-0.51, 0.75),
                (2.46, 1.42),
            ):
                lip = p + [1.94 * np.sin(a), 10.08, 1.94 * np.cos(a)]
                m.strand(
                    [lip + [0, -d * length, 0] for d in (0, 0.31, 0.84, 1)],
                    0.37,
                    "ffe2a4",
                    q(6, 4, 3),
                    5,
                    profile=(1.14, 0.68, 1, 0.28),
                )
        loft(
            m,
            [
                (x + a, y + h, z, r, r)
                for h, r, a in [
                    (10.34, 0.07, 0),
                    (11.32, 0.87, 0.13),
                    (12.89, 0.64, 0.28),
                    (14.24, 0.03, -0.56),
                ]
            ],
            n=(9, 6, 5),
            k=(8, 6, 4),
            color="ffb43e",
            mat=GLOW,
        )
        hoop(m, p + [5.46, 3.12, 0], 2.16, 2.58, 0.46)
    elif name == TESS and prop == "lily":
        lily(fit, wrist)
    elif name == TESS:
        from fieldwork import basket

        basket(fit, wrist + [0, -16, 7.13], True)
        # A short bent hook latches over the rim.
        m.strand(
            [
                p + [-5, -13, 2],
                p + [-7, -10, 2.4],
                p + [-8, -6, 1.7],
                p + [-9, -5, 0.66],
                p + [-10, -6, 0.07],
                p + [-9.6, -7, 0],
            ],
            0.47,
            "a9c6ba",
            q(7, 5, 3),
            q(14, 9, 6),
            mat=METAL,
        )
    elif name == BEN:
        ferrywright_roll(fit, wrist)
    elif name == PORTER:
        # The cord is on the outside of the stave crate at each end.
        def square(p, u, v):
            a = 2 * pi * (u - 0.5)
            p[..., 0] = x + 9 * np.clip(1.42 * np.sin(a), -1, 1) * np.minimum(
                1, np.minimum(v, 1 - v) * 6
            )
            p[..., 2] = z + 7 * np.clip(1.42 * np.cos(a), -1, 1) * np.minimum(
                1, np.minimum(v, 1 - v) * 6
            )
            return p

        loft(
            m,
            [(x, y + h, z, 6, 7) for h in [0.05, 0.05, 1, 8, 13, 14, 14]],
            n=(16, 12, 8),
            k=(12, 8, 6),
            color="ae6a39",
            swatch="belt",
            deform=square,
        )
        for a in (-6.11, 6.11):
            m.strand(
                [
                    p + [a, 0.21, -7],
                    p + [a, 0.24, 7],
                    p + [a, 14.22, 7],
                    p + [a, 14.22, -7],
                    p + [a, 0.2, -7],
                ],
                0.62,
                "e4ba82",
                q(6, 4, 3),
            )
    elif name == LAMP:
        m.strand(
            [p + [0, -19, -3], p + [0, -15, -2.4], p, p + [0, 36, 5], p + [0, 38, 5.4]],
            0.93,
            "9e5e31",
            q(9, 6, 5),
            7,
            profile=[0.12, 1, 0.9, 0.86, 0.72],
        )
        m.strand(
            [
                p + [0, 34, 4.65],
                p + [0, 38, 5.4],
                p + [0, 41, 5.79],
                p + [0, 42, 8],
                p + [0, 40, 10.1],
                p + [0, 38.2, 10.02],
            ],
            0.87,
            GOLD,
            q(8, 6, 4),
            q(17, 11, 7),
            mat=METAL,
        )
    elif name == BAKER:
        m.strand([p + [0, 0, -14], p, p + [0, 1, 18]], 0.94, EDGE, q(8, 6, 4), 6)
        m.oval(
            p + [0, 1.68, 21],
            (8.79, 0.69, 11.6),
            q(13, 9, 7),
            q(6, 5, 4),
            color="c57634",
            swatch="belt",
        )
        pebble(m, p + [0, 3.96, 21], (6.3, 3.14, 8.7), "e6a34d")
        if m.detail:
            for t in (-3, 0, 3):
                m.oval(
                    p + [0, 7.03 - t * t * 0.03, 21 + t],
                    (3.67, 0.22, 0.71),
                    7,
                    4,
                    yaw=0.33,
                    color="fff3b4",
                )
    elif name == NET:
        m.strand([p + [0, 0, -9.3], p, p + [0, 0, 7.1]], 1.22, EDGE, q(8, 5, 4), 4)
        for s in (-1, 1):
            m.strand(
                [
                    p + [0, 0, 6],
                    p + [s * 1.79, 0, 9],
                    p + [s * 1.72, 0, 14],
                    p + [0, 0, 19],
                ],
                0.66,
                "e2a85f",
                q(6, 4, 3),
                q(9, 6, 4),
            )
        if m.detail:
            for i in range(4):
                m.strand(
                    [p + [-1.77, 0.4, 10 + i], p + [1.73, -0.13, 11 + i]],
                    0.49,
                    LINEN,
                    4,
                )
    elif name == MASON:
        for i in range(q(4, 3, 2)):
            hoop(
                m,
                p + [0.4 * i, -6.91, 0.73 * i],
                4.24 + i * 0.2,
                7.42,
                0.59,
                "dc9f47",
                SATIN,
            )
        m.strand([p + [1, -1, 1], p + [4, -9, 1], p + [3, -19, 1]], 0.29, HIDE, 4, 6)
        loft(
            m,
            [
                (x + 3, y + h, z + 1, r, r)
                for h, r in [(-23, 0.12), (-20, 2), (-18, 1.11), (-17, 0.19)]
            ],
            n=(7, 5, 4),
            k=(5, 4, 3),
            color="77665a",
            mat=METAL,
        )
    return True
