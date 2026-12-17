"""Fitted armholes, bent forearms and prop-specific grips in the rest pose."""

import numpy as np
from studio import BONES, METAL, SKIN, fade, mix, pi, rgb, sides, unit
from tailoring import BERRY, GOLD, LINEN
from wardrobe import (
    ARCHIVE,
    BAKER,
    BEN,
    DELLA,
    GARDEN,
    IRI,
    KATE,
    LAMP,
    MARA,
    MASON,
    NELL,
    NET,
    OWEN,
    POND,
    PORTER,
    RUINS,
    SHOP,
    TESS,
)

# Wrist prop and grip, by character side. The wrist carries the fingers
# and prop together so animation never has to resolve a world constraint.
LEFT = {
    MARA: "clay",
    TESS: "lily",
    OWEN: "clay",
    BEN: "roll",
    PORTER: "clay",
    BAKER: "plants",
    ARCHIVE: "journal",
    LAMP: "plants",
    MASON: "plants",
    NELL: "lamp",
    IRI: "map",
    DELLA: "journal",
    KATE: "hip",
    SHOP: "clay",
}
RIGHT = {
    TESS: "plants",
    POND: "clay",
    NET: "plants",
    DELLA: "pencil",
    GARDEN: "plants",
    RUINS: "lamp",
}


def roll_grip():
    # Keep fingers, thumb and parcel in the same palm frame.
    axis = unit(np.array((0.31, 1.0, -0.08)))
    across = unit(np.cross(np.array((0, 0, 1)), axis))
    return axis, across, -unit(np.cross(axis, across))


def pose(fit, s):
    prop = (LEFT if s > 0 else RIGHT).get(fit.name, "")
    a = fit.shoulder
    x = a + 5.18
    elbow = (s * x, 103.6, 0.42)
    wrist = (s * (x + 2.96), 78.93, 6.82)
    if fit.name == OWEN:
        # Relax the elbows outside the vest, leaving room for the keys and
        # keeping the candle forward of the widest part of his midsection.
        elbow = (s * 34.38, 104.68, 2.57)
        wrist = (28.61, 101.25, 27.3) if prop else (-35.03, 81.67, 12.34)
    elif fit.name == MARA:
        elbow = (s * 25.91, 104.7, 0.96)
        wrist = (23.87, 101.83, 23.71) if prop else (-29.91, 80.19, 7.93)
    elif prop == "lamp":
        wrist = (
            (s * (x + 1.37), 102.14, 24.12)
            if fit.hero
            else (s * (x + 2.1), 86.58, 18.21)
        )
    elif prop in ("map", "journal"):
        wrist = (13.34, 104.21, 21.86)
    elif prop == "roll":
        elbow = (26.81, 103.82, 1.97)
        wrist = (22.75, 96.22, 24.37)
    elif prop == "lily":
        elbow = (29.25, 105.68, 0.27)
        wrist = (31.88, 115.3, 22.71)
    elif prop == "pencil":
        wrist = (-15.18, 101.51, 23.84)
    elif prop == "hip":
        elbow = (34.11, 108.63, -2.77)
        wrist = (19.39, 96.16, 8.29)
    elif prop in ("plants", "clay"):
        wrist = (s * (x - 0.63), 95.53, 21.56)
    elif fit.heavy:
        elbow = (s * (x + 2.14), 103.44, 1.38)
        wrist = (s * (x + 2.73), 82.6, 15.76)
    elif fit.name == IRI:
        wrist = (-22.27, 87.86, 18.15)
    elif fit.name == NELL:
        wrist = (-25.34, 85.73, 17.73)
    return np.array(elbow), np.array(wrist), prop


def arm(fit, s):
    m = fit.m
    r = fit.arm
    q = fit.q
    sleeve = rgb(LINEN if fit.name == OWEN else fit.coat)
    arm = sides(s) + "Arm"
    hand = sides(s) + "Hand"
    joint = sides(s) + "Wrist"
    shoulder = np.array((s * fit.shoulder, 130.67, -0.49))
    elbow, wrist, prop = pose(fit, s)
    m.group("sleeve")
    m.bone_at(arm, shoulder)
    m.bone_at(hand, elbow)
    m.bone_at(joint, wrist)
    m.bone = arm
    bare = fit.guard

    def weight(p, u, v):
        # Fold the inside of the sleeve into the armhole as the arm raises.
        w = fade(p[..., 1], 122.2, 136.84) * fade(
            abs(p[..., 0]), fit.shoulder + r * 0.6, fit.shoulder - r * 0.89
        )
        return arm, "Back", w

    def upper(t):
        return mix(shoulder, elbow, t)

    def ring(p, a, b=None):
        return (*p, a * r, (a if b is None else b) * r)

    def section(p, u, v):
        a = 2 * pi * u
        ripple = 0.11 * r * np.sin(3 * a + v * 10) * fade(v, 0.11, 0.51)
        p[..., 1] += ripple
        return p

    rows = [
        ring(shoulder + [-s * r * 0.84, 4.17, 0], 0.07),
        ring(shoulder + [-s * r * 0.328, 3.55, 0], 0.72, 0.78),
        ring(upper(0.02), 1.04, 1.11),
        ring(upper(0.18), 1.08, 1.12),
        ring(upper(0.37), 0.97, 1.03),
        ring(upper(0.59), 1.06, 1.1),
        ring(upper(0.77), 0.947, 1.01),
        ring(upper(0.89), 0.64, 0.72),
    ]
    if bare:
        rows = [
            ring(shoulder + [-s * r * 0.86, 4.29, 0], 0.05),
            ring(shoulder + [-s * r * 0.37, 3.57, 0], 0.72, 0.78),
            ring(upper(0), 1, 0.99),
            ring(upper(0.17), 1.03, 1.01),
            ring(upper(0.32), 0.9, 0.93),
            ring(upper(0.48) + [0, 0, 0.36], 0.92, 0.95),
            ring(upper(0.61) + [0, 0, 0.64], 0.88, 0.94),
            ring(upper(0.81), 0.719, 0.77),
            ring(upper(0.99), 0.646, 0.71),
        ]
    if fit.name == MARA:
        # The jacket sleeve ends inside the rolled blouse cuff.
        rows[-1] = ring(upper(0.865), 0.59, 0.6)
    if not bare:
        m.sweep(
            rows,
            q(16, 11, 8),
            q(18, 12, 8),
            horizontal=True,
            flip=True,
            swatch="wool",
            weights=weight,
            color=sleeve,
            grooves=0.029,
            deform=section,
        )
        # Roll two layers back, leaving the inside of the fold visible.
        p = [
            ring(upper(0.683), 0.91, 0.96),
            ring(upper(0.719), 1.09, 1.18),
            ring(upper(0.776), 1.19, 1.21),
            ring(upper(0.81), 1.12, 1.16),
            ring(upper(0.845), 1.17, 1.21),
            ring(upper(0.881), 1.13, 1.17),
            ring(upper(0.932), 0.97, 1.08),
            ring(upper(0.939), 0.63, 0.64),
        ]
        m.sweep(
            p,
            q(15, 10, 7),
            q(13, 8, 5),
            color=rgb(BERRY) * 1.12
            if fit.name == MARA
            else mix(sleeve, rgb(LINEN), 0.25 if fit.hero else 0.42),
            swatch="shirt",
            grooves=0.023,
            deform=section,
        )

    def lower(t):
        return mix(elbow, wrist, t)

    # Only one surface runs from under the rolled sleeve (or the shoulder)
    # around the bend of the elbow and into the palm. The tattoo occupies
    # the upper arm UVs whatever the position of the hand.
    exposed = (
        rows
        if bare
        else [
            ring(upper(0.747), 0.73, 0.77),
            ring(upper(0.826), 0.712, 0.79),
            ring(upper(0.976), 0.703, 0.737),
        ]
    )
    lead = len(exposed) - 1
    exposed.extend(
        [
            ring(lower(0.092), 0.739, 0.76),
            ring(lower(0.226), 0.813, 0.843),
            ring(lower(0.39), 0.77, 0.824),
            ring(lower(0.588), 0.656, 0.71),
            ring(lower(0.801), 0.48, 0.55),
            (*lower(0.922), 2.41 * fit.leg, 2.39 * fit.leg),
        ]
    )
    tattoo = fit.guard and s < 0
    gloves = (fit.guard and not tattoo) or fit.name == RUINS
    if gloves or tattoo:
        m.bone = hand
        m.group("bracer")
        m.sweep(
            [
                ring(lower(0.324), 0.812, 0.834),
                ring(lower(0.36), 0.926, 0.953),
                ring(lower(0.64), 0.79, 0.813),
                ring(lower(0.9 if tattoo else 0.97), 0.61, 0.653),
                ring(lower(0.947 if tattoo else 1.021), 0.49, 0.56),
            ],
            q(14, 9, 6),
            q(8, 6, 4),
            axis=(s, 0, 0),
            swatch="leather",
            color="522b22",
        )
        for t, radius in [(0.427, 0.923), (0.87, 0.72)]:
            m.sweep(
                [
                    ring(lower(t - 0.04), radius),
                    ring(lower(t), radius + 0.04),
                    ring(lower(t + 0.06), radius - 0.034),
                ],
                q(14, 9, 6),
                q(4, 3, 2),
                axis=(s, 0, 0),
                swatch="belt",
                color="935339",
            )
    m.group("grip")
    m.bone = joint
    grip(fit, s, wrist, prop, gloves, exposed, lead)
    return prop, wrist


def grip(fit, s, wrist, prop, gloves, exposed, lead):
    m = fit.m
    q = fit.q
    lamp = prop in ("lamp", "plants")
    opened = prop in ("map", "journal", "clay")
    serving = prop == "clay" and fit.name in (MARA, OWEN)
    pencil = prop in ("pencil", "lily")
    closed = lamp or pencil
    if lamp or opened:
        axis = np.array((-s if lamp else s, 0.0, 0.0))
        along = np.array((0.0, 0.0, 1.0))
        normal = np.array((0.0, -1.0 if lamp else 1.0, 0.0))
        if prop in ("journal", "map"):
            along = unit(np.array((0, 0.48, 1)))
            normal = unit(np.array((0, 1, -0.48)))
    elif pencil:
        axis = np.array((0.0, 1.0, 0.0))
        along = unit(np.array((-0.32 * s, 0, 1.0)))
        normal = unit(np.array((-1.0 * s, 0, -0.32)))
    elif prop == "roll":
        axis, along, normal = roll_grip()
    elif prop == "hip":
        axis = np.array((-0.51, 0.01, 0.86))
        along = unit(np.array((-0.43, -0.91, -0.23)))
        normal = unit(np.cross(axis, along)) * -1
    else:
        axis = unit(np.array((0.23 * s, 0.07, 1)))
        along = unit(np.array((-0.068 * s, -1.0, 0.072)))
        normal = unit(np.array((-s, 0.059, 0.21)))
    scale = 1.21 if fit.heavy else 0.98 if not fit.hero else 1.0

    def point(x, y, z):
        return wrist + scale * (x * axis + y * along + z * normal)

    skin = fit.skin
    glove = "502822"
    exposed.extend(
        [
            (*point(0, d, h), w * scale, b * scale)
            for d, h, w, b in [
                (-0.13, 0, 2.63, 1.88),
                (2.93, 0.12, 3.56, 2.04),
                (5.51, 0.16, 3.76, 1.67),
                (7.11, 0.37, 3.47, 1.56),
                (7.42, 0.51, 2.96, 0.96),
            ]
        ]
    )
    count = len(exposed) - 1

    def bind(p, u, v):
        row = (1 - v) * count
        arm = BONES.index(sides(s) + "Arm")
        hand = BONES.index(sides(s) + "Hand")
        joint = BONES.index(sides(s) + "Wrist")
        wrist_zone = row > lead + 3
        cap = (row < 3.4) & fit.guard
        first = np.where(wrist_zone, hand, arm)
        second = np.where(cap, BONES.index("Back"), np.where(wrist_zone, joint, hand))
        w = fade(row, lead - 1.19, lead + 1.49)
        w = np.where(wrist_zone, fade(row, count - 5.86, count - 3.27), w)
        seam = fade(row, 3.4, 0.3) * fade(
            abs(p[..., 0]), fit.shoulder + fit.arm * 0.6, fit.shoulder - fit.arm * 0.92
        )
        return first, second, np.where(cap, seam, w)

    def tint(p, u, v):
        if not gloves:
            return rgb(skin)
        return mix(rgb(glove), rgb(skin), fade(v * count, 7.22, 7.84)[..., None])

    marked_arm = fit.guard and s < 0

    def arm_uv(u, v):
        # A single chart from the shoulder through the knuckles. Compress
        # the strip under the bracer so the hand retains the finer cuts.
        if marked_arm:
            row = (1 - v) * count
            return u, np.interp(
                row,
                [2.5, 3.46, 8, 10.56, 13.85, 15, 18.5, 19],
                [0, 0.089, 0.408, 0.569, 0.658, 0.716, 0.983, 1],
            )
        return u, np.minimum(1, (1 - v) * count / lead)

    m.sweep(
        exposed[::-1],
        q(16, 10, 7),
        q(count * 2, count + 4, count),
        axis=normal,
        mat=SKIN,
        tint=tint,
        weights=bind,
        # Put the seam on the inside of the hand, away from the face.
        roll=pi if marked_arm else 0,
        swatch="ink" if marked_arm else "plain",
        uvmap=arm_uv,
    )

    def finger(path, marked=False):
        m.sweep(
            [(*point(x, y, z), w * scale, b * scale) for x, y, z, w, b in path],
            q(12, 8, 6) if marked else q(7, 5, 4),
            q(12, 8, 5) if marked else q(8, 6, 4),
            axis=normal,
            # The nail side of the index finger is centred in a second
            # chart, clear of the palm's seam, with the stem at the knuckle.
            roll=pi if marked else 0,
            swatch="ink" if marked else "plain",
            uvmap=(lambda u, v: (0.018 + 0.204 * u, 0.724 + 0.242 * v))
            if marked
            else None,
            mat=SKIN,
            tint=lambda p, u, v: mix(
                rgb(glove if gloves else skin),
                rgb(skin) * [0.982, 0.91, 0.91],
                fade(v, 0.23 if gloves else 0.36, 0.36 if gloves else 0.95)[..., None],
            ),
        )

    finger(
        [
            (1.61, 1.17, 0.24, 1.17, 1.21),
            (3.24, 2.83, 0.98, 1.39, 1.36),
            (4.2, 2.79, 2.22, 1.23, 1.17),
            (4.17, 1.71, 3.49, 1.06, 1.08),
            (3.78, 1.46, 4.94, 0.32, 0.36),
        ]
        if prop == "roll"
        else [
            # Spread the thumb under the rim instead of cupping the pitcher.
            (1.61, 1.39, 0.34, 1.19, 1.12),
            (3.15, 3.04, 0.68, 1.48, 1.27),
            (4.27, 4.81, 0.94, 1.29, 1.12),
            (4.96, 6.36, 1.12, 1.04, 0.95),
            (5.01, 7.53, 1.43, 0.22, 0.26),
        ]
        if serving
        else [
            (1.61, 1.47, 0.64, 1.19, 1.21),
            (3.15, 3.12, 1.11, 1.48, 1.42),
            (4.14, 4.78, 2.36, 1.29, 1.28),
            (3.48 if closed else 4.59, 6.13, 3.47 if closed else 2.68, 1.01, 1.09),
            (2.24 if closed else 4.36, 7.97, 3.87 if closed else 2.86, 0.21, 0.23),
        ]
    )
    n = 4 if fit.quality != 2 or (fit.guard and s < 0) else 2
    for i in range(n):
        x = 2.71 - i * 1.78 if n == 4 else 1.71 - i * 3.42
        w = [0.98, 0.978, 0.893, 0.796][i] if n == 4 else 1.74
        end = 13.41 + [0, 0.57, -0.12, -1.22][i]
        if prop == "roll":
            path = [
                (x, 6.24, 0.2, w, 1.21),
                (x, 8.52, 0.62, w, 1.14),
                (x, 10.71, 2.1, w * 0.94, 0.98),
                (x * 0.97, 12.09, 4.52, w * 0.87, 0.84),
                (x * 0.95, 12.19, 6.56 - 0.28 * i, w * 0.72, 0.67),
                (x * 0.96, 12.03, 7.16 - 0.3 * i, 0.16, 0.16),
            ]
        elif closed:
            path = [
                (x, 6.11, 0.14, w, 1.22),
                (x, 8.45, 0.36, w, 1.08),
                (x, 10.29, 1.64, w * 0.94, 0.94),
                (x * 0.98, 9.8, 3.47, w * 0.87, 0.81),
                (x * 0.98, 8.04, 4.61, w * 0.76, 0.66),
                (x * 0.97, 7.11, 4.41, 0.09, 0.11),
            ]
        else:
            h = 1.38 + 0.49 * i if opened else 2.14 + 0.42 * i
            if serving:
                h = 1.53 + 0.038 * i
            path = [
                (x, 6.28, 0.18, w, 1.24),
                (x * 1.021, 8.1, 0.24, w, 0.99),
                (x * 1.03, end - 2.38, h * 0.46, w * 0.91, 0.83),
                (x * 0.997, end - 0.49, h * 0.91, w * 0.71, 0.69),
                (x * 0.92, end, h, 0.13, 0.12),
            ]
        if marked_arm and i == 0:
            # Bury the index root under the knuckle. The exposed side of
            # the finger must meet the wrist surface without a raised lip.
            path[0] = (x, 5.84, 0.75, w * 0.94, 0.88)
            path[1] = (x * 1.021, 8.10, 0.34, w, 1.03)
        finger(path, marked_arm and i == 0)
        if fit.heavy and s > 0 and i == 2 and m.detail:
            m.sweep(
                [(*point(x, d, 0.45), 1, 1.12) for d in (7.62, 8.48)],
                8,
                2,
                axis=normal,
                color=GOLD,
                mat=METAL,
            )
