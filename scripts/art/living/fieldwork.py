"""Hand props and the naturalist's cuttings, attached to their carrier's rig."""

import numpy as np
from anatomy import blade, loft, pebble
from studio import GLOW, METAL, SATIN, angles, bell, mix, pi, rgb, vec
from tailoring import EDGE, GOLD, HIDE


def carry(fit, wrist, prop):
    m = fit.m
    if not prop or prop == "hip":
        return
    m.group(prop)
    if prop == "lamp":
        lantern(fit, wrist + [0, -3.23, 7.34])
    elif prop == "plants":
        basket(fit, wrist + [0, -16, 7.13], True)
    elif prop in ("journal", "map"):
        pages(fit, wrist, prop == "journal")
    elif prop == "pencil":
        p = wrist + [4.87, 0.19, 6.83]
        m.sweep(
            [
                (*(p + off), r, r)
                for off, r in [
                    ((-4.21, 11.1, -3.71), 0.03),
                    ((-4, 10.81, -3.29), 0.64),
                    ((2.07, -5.16, 1.42), 0.63),
                    ((2.87, -6.94, 1.96), 0.04),
                ]
            ],
            fit.q(9, 6, 4),
            fit.q(11, 7, 4),
            tint=lambda p, u, v: mix(
                rgb("a13a20"), rgb("ffca63"), ((v < 0.22) | (v > 0.67))[..., None]
            ),
        )
    elif prop == "clay":
        # Different vessel shapes share a bare ochre foot and rim.
        x, y, z = wrist + [0, 1.26, 6.56]
        form = [
            (0.04, 0),
            (3.81, 0.01),
            (4.24, 0.48),
            (4.2, 1.03),
            (6.11, 4.22),
            (6.03, 6.22),
            (3.07, 8.41),
            (3.12, 10.21),
            (3.71, 10.84),
            (3.72, 11.51),
            (2.98, 11.62),
            (2.5, 10.11),
            (0.03, 7.37),
        ]
        glaze = ["329889", "b54f31", "5173a2", "d5a452", "547358", "d2dfcf"][fit.style]
        if fit.style % 3 == 1:
            form = [
                (0.04, 0),
                (2.61, 0.03),
                (3.51, 0.49),
                (3.32, 1.73),
                (5.31, 2.89),
                (7.33, 5.11),
                (7.83, 6.9),
                (7.84, 7.3),
                (7.21, 7.53),
                (6.85, 5.7),
                (4.62, 3.31),
                (2.11, 2.35),
                (0.03, 2.37),
            ]
        elif fit.style % 3 == 2:
            form = [(r * 0.84, h * 1.21) for r, h in form]
        loft(
            m,
            [(x, y + h, z, r, r) for r, h in form],
            n=(15, 10, 7),
            k=(14, 12, 9),
            mat=SATIN,
            tint=lambda p, u, v: (
                mix(rgb(glaze), rgb("d48345"), ((v > 0.62) | (v < 0.17))[..., None])
                * (1 - 0.55 * (v > 0.86))[..., None]
            ),
        )


def lantern(fit, anchor):
    m = fit.m
    x, y, z = anchor
    r = 1 if fit.hero else [0.84, 0.75, 0.92, 0.79, 0.89, 0.94][fit.style]

    def pos(dx, dy, dz):
        return (x + dx * r, y + dy * r, z + dz * r)

    def shape(profile, shade, mat=METAL):
        loft(
            m,
            [(*pos(0, h, 0), w * r, w * r) for h, w in profile],
            n=(14, 10, 7) if fit.hero else (9, 7, 5),
            k=(len(profile) + 3, len(profile), max(3, len(profile) - 2)),
            color=shade,
            mat=mat,
        )

    m.strand(
        [
            pos(-4.81, -11.3, 0),
            pos(-6.2, -6.34, 0),
            pos(-5.06, -1.86, 0),
            pos(-2.67, 0, 0),
            pos(2.67, 0, 0),
            pos(5.06, -1.86, 0),
            pos(6.2, -6.34, 0),
            pos(4.81, -11.3, 0),
        ],
        0.416,
        HIDE,
        fit.q(6, 4, 3),
        fit.q(19, 12, 7),
        mat=METAL,
    )
    shape(
        [
            (-24.73, 0.02),
            (-24.67, 4.92),
            (-23.07, 5.71),
            (-22.11, 5.43),
            (-21.64, 4.82),
        ],
        "894018",
    )
    shape([(-22.76, 5.73), (-22.46, 5.91), (-21.75, 5.73)], GOLD)
    shape([(-22.16, 4.96), (-19, 5.41), (-15.1, 5.02), (-12.37, 4.73)], "ff9927", GLOW)
    shape(
        [
            (-12.91, 5.13),
            (-12.48, 6.4),
            (-11.68, 6.46),
            (-10.96, 4.96),
            (-8.16, 3.87),
            (-7.61, 1.41),
            (-6.3, 1.31),
            (-6.1, 0.09),
        ],
        "a4561b",
    )
    shape([(-12.48, 6.48), (-12.11, 6.59), (-11.79, 6.49)], GOLD)
    for i in range(5 if m.detail and fit.hero else 3):
        a = 2 * pi * i / (5 if m.detail and fit.hero else 3)
        x1 = np.sin(a)
        z1 = np.cos(a)
        m.strand(
            [
                pos(x1 * 5.09, -12.03, z1 * 5.09),
                pos(x1 * 5.7, -17.61, z1 * 5.7),
                pos(x1 * 5.43, -22.53, z1 * 5.43),
            ],
            0.36,
            "864318",
            fit.q(5, 4, 3),
            fit.q(4, 3, 2),
            mat=METAL,
        )
        if m.detail and fit.hero:
            for j in [-1, 1]:
                m.strand(
                    [
                        pos(np.sin(a + j * k) * w, h, np.cos(a + j * k) * w)
                        for k, h, w in [
                            (0, -12.41, 5.11),
                            (0.71, -17.55, 5.68),
                            (1.256, -22.53, 5.33),
                        ]
                    ],
                    0.163,
                    HIDE,
                    4,
                    6,
                    mat=METAL,
                )
    if m.detail:
        pebble(m, pos(0, -6.71, 0), (1.28, 1.27, 1.21), GOLD, mat=METAL)


def pages(fit, wrist, book):
    m = fit.m
    # Rest the right-hand leaf on the open palm. Lift the far edge so
    # Della and Iri can look down at the drawings. Bind the paper edge
    # to the cover, with a separate curved gutter down the centre.
    x, y, z = wrist + [-7.19, 5.84 if book else 6.11, 5.41]
    w = 12.43 if book else 14.5
    d = 9 if book else 10.37
    u, v = angles(fit.q(23, 14, 8), fit.q(10, 7, 4))

    def fold(u, v):
        h = (u - 0.5) * 2
        if book:
            return 1.3 * bell(abs(h), 0.32, 0.211) + 0.77 * abs(h)
        return (
            0.57 * np.sin(2.81 * pi * u + 1.9 * v)
            + 2.08 * abs(h) ** 3
            + 0.46 * np.cos(11 * u + v * 2)
        )

    def at(u, v, level):
        h = (u - 0.5) * 2
        l = (v - 0.5) * 2
        yy = fold(u, v) + level + (1.6 if book else 0.31) * np.abs(h) ** 1.59
        return vec(
            x + w * h - l * 1.01,
            y + 4.08 * l + yy - 0.43 * h,
            z + d * l - 0.36 * yy + 1.27 * h,
        )

    top = at(u, v, 0.56 if book else 0.32)
    bottom = at(u, v, -0.81 if book else 0.11)
    m.surface(top, swatch="paper", flip=True)
    m.surface(
        bottom, swatch="leather" if book else "paper", color=HIDE if book else "e9c894"
    )
    for a, b, out in [
        (top[0], bottom[0], (0, 0, -1)),
        (top[-1], bottom[-1], (0, 0, 1)),
        (top[:, 0], bottom[:, 0], (-1, 0, 0)),
        (top[:, -1], bottom[:, -1], (1, 0, 0)),
    ]:
        m.surface(np.stack([a, b]), color="ffe8b8", outward=out)
        if book:
            m.strand(b, 0.39, HIDE, fit.q(5, 4, 3))
    if book:
        m.strand(at(0.5, np.linspace(0, 1, 9), -0.86), 0.59, HIDE, fit.q(6, 4, 3))
        marker = at(0.79, np.linspace(0.47, 1, 6), 0.68)
        end = marker[-1] + np.array(
            [[0, -0.19, 0.91], [0, -1.67, 1.16], [0.28, -3.71, 1.3]]
        )
        m.strand(np.vstack([marker, end]), 0.23, "a1252c", 4)
    else:
        for t in [0, 1]:
            m.strand(top[:, t * -1], 0.24, "d49c51", fit.q(5, 4, 3))


def basket(fit, at, carry=False):
    m = fit.m
    x, y, z = at
    r = 0.76 if carry else 1

    def pos(a, b, c):
        return np.array((x + a * r, y + b * r, z + c * r))

    u, v = angles(fit.q(21, 14, 9), fit.q(14, 9, 6))
    a = (u - 0.5) * 2 * pi
    radius = np.interp(
        v,
        [0, 0.068, 0.16, 0.71, 0.85, 0.936, 1],
        [0.011, 6.3, 7.8, 9.78, 9.82, 9.02, 0.024],
    )
    y0 = np.interp(v, [0, 0.13, 0.86, 0.93, 1], [-11.39, -11.31, 0, -0.26, -2.86])
    strand = np.cos(15 * a) * np.sin(v * 16 * pi)
    radius += 0.16 * strand
    p = vec(x + r * np.sin(a) * radius, y + r * y0, z + r * np.cos(a) * radius * 0.71)
    weave = rgb("ca7c38") * (0.94 + 0.144 * np.cos(15 * a) + 0.153 * strand)[..., None]
    m.surface(p, color=weave, swatch="weave", closed=True)
    for j in [0.79, 0.57, 0.51, 0.23] if m.detail and fit.hero else [0.79]:
        m.strand(
            p[round(j * (len(v) - 1))],
            0.57 * r if j == 0.79 else 0.34 * r,
            EDGE if j == 0.79 else "eab666",
            fit.q(6, 4, 3),
        )
    if carry:
        m.strand(
            [
                pos(-9.23, -0.97, 0),
                pos(-9.01, 8, 0),
                pos(-6.47, 14, 0),
                pos(0, 16.91, 0),
                pos(6.47, 14, 0),
                pos(9.01, 8, 0),
                pos(9.23, -0.97, 0),
            ],
            0.59,
            HIDE,
            fit.q(6, 4, 3),
            fit.q(21, 14, 9),
        )
    rng = np.random.default_rng(19 + (0 if fit.hero else fit.style))
    for i in range(fit.q(12, 7, 4)):
        t = 2 * pi * i / fit.q(12, 7, 4)
        start = pos(4 * np.sin(t), -4.46, 2.49 * np.cos(t))
        tip = pos(
            rng.uniform(7.2, 12.31) * np.sin(t),
            rng.uniform(3.9, 9.21),
            8.56 * np.cos(t),
        )
        blade(
            m,
            start,
            tip,
            1.82 * r,
            (0, 1.98, 0.17),
            ["a8b44b", "578338", "769246"][i % 3],
            normal=(0.13, 0.92, 0.17),
            swatch="cloth",
        )
    for i, (a, b, c) in enumerate(
        [
            (-4.04, 14.31, 0.56),
            (0.48, 11.61, 2.06),
            (4.72, 10.73, -0.83),
            (-6.42, 8.78, 3.31),
            (2.61, 7.83, 5.08),
        ]
    ):
        if i >= fit.q(5, 3, 2):
            break
        tip = pos(a, b, c)
        m.strand([pos(0.52 * a, -3, 0.53 * c), tip], 0.21 * r, "678130", 4)
        if i in (0, 3):
            for j in range(fit.q(5, 3, 2)):
                m.oval(
                    tip + np.array([0.49 * (-1) ** j, -1.31 * j, 0.07 * j]) * r,
                    np.array([1.07, 1.41, 1.06]) * r,
                    fit.q(7, 5, 4),
                    fit.q(4, 3, 3),
                    color="b461bb" if i else "945fce",
                    rot=(-1) ** j * 0.57,
                )
        else:
            shade = ["fff3bc", "f3b838", "ee7877"][
                (i - 1 + (fit.style if carry else 0)) % 3
            ]
            if m.detail:
                for j in range(5):
                    t = j * 2 * pi / 5
                    m.oval(
                        tip + np.array([np.sin(t), np.cos(t), 0.16]) * 1.22 * r,
                        np.array([0.79, 1.26, 0.73]) * r,
                        fit.q(6, 5, 4),
                        3,
                        color=shade,
                        rot=-t,
                    )
            pebble(
                m,
                tip + [0, 0, 0.57 * r],
                np.array([1, 1, 0.91]) * r,
                "efa626" if m.detail else shade,
            )
