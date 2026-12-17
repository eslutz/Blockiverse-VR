"""Six hand-styled village cuts with distinct silhouettes and fitted work hats.

Coordinates follow the portrait in centimetres. The uncovered crown and the
low, tucked-in version share the same hairline at the temples and nape.
"""

import numpy as np
from anatomy import pebble
from coiffure import lock
from studio import HAIR, METAL, angles, bell, fade, mix, pi, rgb, vec
from wardrobe import ARCHIVE, BAKER, GARDEN, MASON, PORTER, RUINS, dyes

CUTS = (
    "Twisted high bun",
    "Copper crop",
    "Chestnut waves",
    "Twin plaits",
    "Angled bob",
    "Short coils",
)


def foundation(m, style, color, covered):
    # Follow the taper above each ear and turn the hem back into the head.
    # Short styles are sculpted into a single uninterrupted surface, so
    # nothing detaches from the crown on the lower-detail meshes.
    crew, curly = style == 1, style == 5
    if covered:
        cols, rows = m.select(32, 20, 12), m.select(7, 5, 4)
    elif crew or curly:
        cols, rows = m.select(60, 38, 19), m.select(24, 18, 11)
    else:
        cols, rows = m.select(30, 18, 12), m.select(11, 7, 5)
    u, v = angles(cols, rows)
    a = (u - 0.5) * (2 * pi)
    side = np.abs(a)
    fringe = {0: 162.3, 1: 161.9, 3: 162.2, 5: 161.45}[style]
    rise = 0.17 * np.sin(5 * a)
    if crew:
        rise += (
            1.32 * bell(a, -0.61, 0.27)
            - 0.87 * bell(a, 0.14, 0.39)
            + 0.11 * np.cos(12 * a + 0.4)
        )
    elif curly:
        rise += (
            0.26 * bell(a, 0.0, 0.36)
            - 0.12 * np.cos(2 * a)
            + 0.19 * np.sin(14 * a + 0.48)
        )
    elif style == 3:
        rise += 1.17 * np.sin(2.4 * a) - 0.69 * bell(a, -0.21, 0.15)
    else:
        rise -= 0.49 * bell(a, 0, 0.22)
    fringe += rise
    edge = mix(fringe, 156.28, fade(side, 0.57, 1.28))
    edge -= (2.57 if crew else 2.02) * bell(side, 1.28, 0.129)
    edge += 1.23 * bell(side, 1.57, 0.235)
    edge = mix(edge, 149.15 if crew or curly else 147.38, fade(side, 1.58, 2.85))
    if covered:
        edge = np.minimum(edge, 159.91)
    height = 14.73 if curly else 12.81
    length = np.arccos((edge - 156) / height)
    t = np.minimum(1, v * rows / (rows - 1))
    b = mix(np.arccos(5.65 / height) if covered else 0.0001, length, t)
    turn = fade(v, (rows - 1) / rows, 1)
    y = 156 + height * np.cos(b)
    # On very short tapers, fade to a close cut over the temple, not
    # a second cap. Vertex shadows follow the grooves as the view turns.
    angle = a
    if crew:
        # Part above the left brow. Several shallow ridges turn back into
        # the crown, keeping the outline of a short cut at the temples.
        sweep = bell(a, 0.09, 1.12) * fade(y, 156.8, 162.9)
        angle = a - 0.34 * bell(b, 0.74, 0.51) * bell(a, 0.06, 1.61) * fade(
            side, 2.85, 1.46
        )
        phase = 12.8 * a + 6.71 * b + 0.64 * np.sin(4 * a - 2 * b)
        ridge = np.cos(phase) * 0.74 + np.cos(7 * a + 3 * b) * 0.43
        volume = sweep * (1 - 0.91 * bell(a, -0.62, 0.102))
        wave = (
            (0.043 + 0.053 * ridge) * volume * np.sin(b)
            + 0.011 * np.sin(15 * a)
            - 0.037 * fade(t, 0.82, 1)
        )
        shade = 0.99 + 0.155 * ridge * sweep - 0.28 * bell(a, -0.62, 0.083) * sweep
        y += (0.92 + 0.35 * ridge) * volume * np.sin(b) * fade(t, 0.99, 0.73)
        y += 0.22 * volume * np.cos(11 * a + 1.14) * fade(t, 0.82, 0.97)
        u = u + 0.124 * np.sin(1.92 * b) * bell(a, 0, 1.71)
    elif curly:
        # Dense offset spirals above a clean temple fade.
        shelf = fade(y, 156.1, 161.67)
        phase = 16 * a + 0.77 * np.sin(21 * b + 0.9 * np.sin(7 * a))
        latitude = 24 * b + 0.51 * np.sin(11 * a) * np.sin(b)
        facets = 0.53 * np.sin(phase) * np.sin(b) + 0.47 * np.cos(latitude)
        curls = 0.72 * np.tanh(2.13 * facets) + 0.28 * np.cos(5 * a + 7 * b) * np.sin(b)
        wave = shelf * (0.114 + 0.057 * curls)
        shade = 1.08 + shelf * (0.28 + 0.36 * curls) - 0.28 * (1 - shelf)
        y += shelf * (0.82 + 0.56 * curls)
        # Taper the close sides into the nape.
        wave -= 0.031 * (1 - shelf)
    else:
        # A few comb marks follow the direction of the gathering.
        comb = 16 * a + (3.75 if style == 0 else 2.14) * b * np.sin(a)
        wave = 0.019 * np.sin(comb) + 0.014 * np.cos(9 * a - 2 * b)
        shade = (1.12 if style == 3 else 1.02) + 3.2 * wave
    tight = fade(y, 154.7, 146) * fade(side, 1.52, 2.78)
    r = np.sin(b) * (1 + wave) * (1 - 0.12 * tight - 0.19 * turn)
    offset = fade(side, 1.5, 2.72) * (tight * 1.08 + turn * 1.91)
    y += turn * (0.68 - 1.68 * fade(side, 0.64, 1.94))
    # Pull the temple tight on the crop. The coils have a squarer
    # hairline and a more pronounced taper into the short sides.
    if crew:
        r *= 1 - 0.036 * fade(side, 0.57, 1.43) * fade(y, 162.8, 156.5)
    if curly:
        y += 1.37 * bell(side, 1.29, 0.22) * fade(t, 0.77, 0.96)
        r *= 1 - 0.042 * fade(y, 161.32, 156)
    # Coarser triangles chord across the temples. Allow extra clearance
    # there while keeping the visible hairline and hat seam in place.
    if not covered and not m.detail:
        r *= 1 + 0.049 * fade(side, 0.62, 1.42) * bell(y, 161.72, 3.78)
    p = vec(10.22 * r * np.sin(angle), y, -1 + 11.96 * r * np.cos(angle) + offset)
    shade *= 1 - 0.16 * t**4 - 0.19 * turn
    m.surface(
        p,
        swatch="hair",
        mat=HAIR,
        color=color * shade[..., None],
        flip=True,
        closed=True,
        uv=(np.clip(u, 0, 1), v),
        soften=(0.12 if curly else 0.06, (0, 156, -1), (10.4, 12.8, 12.1)),
    )


def sweep_fringe(m, color, part, height, drop):
    # A broad parted sweep conforming to the skull. Shaded ridges run
    # along the grain from the part to the ear, with both edges tucked in.
    for s in (-1, 1):
        u, v = angles(m.select(15, 10, 6), m.select(8, 6, 4))
        a = mix(part, s * 1.99, u)
        edge = height + 1.1 * bell(u, 0, 0.13) - drop * bell(u, 0.36, 0.25)
        edge -= 5.03 * fade(abs(a), 0.47, 1.62)
        edge += 2.9 * fade(abs(a), 1.62, 2.05)
        end = fade(u, 0.72, 1)
        bias = 1.15 * np.sin(pi * u) + 0.35
        y = mix(edge, 166.32 + 1.83 * np.sin(pi * u), v)
        # Curl each section into the existing roots, the part and temples.
        ridges = np.cos(4 * pi * v + u * 1.31)
        pad = 1.52 * np.sin(v * pi) ** 0.72 + 0.22 * ridges
        pad = (pad * bias - 0.43 * fade(v, 0.75, 1)) * (1 - end)
        pad -= 1.15 * fade(u, 0.08, 0) + 2.27 * end + 0.68 * fade(v, 0.14, 0)
        r = np.sqrt(np.maximum(0.014, 1 - np.square((y - 156) / 12.96)))
        x = (10.32 + pad) * np.sin(a) * r
        z = -1 + (12.05 + pad) * np.cos(a) * r
        shade = (
            1.06
            + 0.097 * ridges
            + 0.109 * np.sin(v * pi)
            - 0.21 * (fade(u, 0.18, 0) + end)
        )
        m.surface(
            vec(x, y, z),
            color=color * shade[..., None],
            mat=HAIR,
            swatch="hair",
            uv=(v, u),
            flip=s < 0,
        )


def bun(m, color, covered):
    # Loose, uneven spirals hanging in front of the ear. With a hat, the
    # gathered knot is coiled flat inside the crown, leaving just these curls.
    for s in (-1, 1):
        lock(
            m,
            [
                (s * 7.1, 160.58, 4.3, 0.66, 0.55),
                (s * 8.84, 158.67, 5.16, 0.91, 0.77),
                (s * 9.47, 156.57, 4.04, 0.81, 0.61),
                (s * 8.83, 154.67, 4.47, 0.52, 0.54),
                (s * 9.31, 152.81, 4.76, 0.47, 0.36),
                (s * 9.05, 151.64 + s * 0.41, 4.06, 0.34, 0.33),
                (s * 8.17, 152.21 + s * 0.41, 4.39, 0.035, 0.035),
            ],
            color * 1.36,
            twist=0.94,
        )
    if covered:
        return
    sweep_fringe(m, color, 0.21, 162.43, 1.11)
    u, v = angles(m.select(32, 22, 12), m.select(11, 7, 5))
    a, b = 2 * pi * u, (v - 0.5) * pi
    phase = 8 * a + 4 * b
    r = np.cos(b) * (1 + 0.09 * np.cos(phase) + 0.04 * np.sin(3 * a + b))
    crown = vec(
        0.4 + 6.35 * r * np.sin(a) + 0.64 * np.sin(b),
        168.36 + 5.61 * np.sin(b) + 0.3 * r * np.cos(phase),
        -4.84 + 6.86 * r * np.cos(a),
    )
    tone = (1.06 + 0.15 * np.cos(phase) + 0.14 * np.sin(b))[..., None]
    m.surface(crown, closed=True, color=color * tone, swatch="hair", mat=HAIR)
    if m.detail:
        # Turn the braid over the front edge of the twist. Two brass hairpins.
        lock(
            m,
            [
                (-6.35, 166.17, -5, 0.4, 0.5),
                (-4.19, 168.52, 0.41, 1.86, 1.19),
                (0.4, 169.01, 1.68, 1.58, 1.06),
                (5.63, 167.7, -0.83, 1.64, 1.34),
                (6.73, 166.09, -4.0, 0.18, 0.22),
            ],
            color * 1.31,
        )
        for x, y in ((6.91, 168.46), (6.43, 169.93)):
            m.strand([(2.41, 166.0, -1.4), (x, y, -2.0)], 0.14, "d49036", 5, mat=METAL)
            m.oval((x, y, -2), (0.58, 0.58, 0.58), 7, 4, mat=METAL, color="ffc366")


def long_cut(m, color, covered, bob):
    # A continuous surface from crown to bevel. Follow an ellipse as far
    # as the temple, then drop the lengths vertically around the nape.
    # Keep the two sides of the part and the bottom fold at every detail.
    nu, nv = m.select(44, 30, 19), m.select(17, 11, 7)
    if not bob:
        nu, nv = m.select(62, 40, 21), m.select(24, 16, 9)
    if covered:
        nv -= m.select(4, 2, 1)
    u, v = angles(nu, nv)
    a = (u - 0.5) * 2 * pi
    q = np.abs(a)
    if bob:
        border = np.where(a > 0, 0.84, 1.67)
        edge = 160.31 - 0.56 * np.sin(2.2 * a) - 0.27 * np.sin(9 * a)
        edge -= 4.78 * fade(-a, 0.83, 1.33)
        edge += 0.82 * bell(a, -1.58, 0.16)
        end = 146.54 - 4.41 * bell(a, 0.95, 0.51) + 0.38 * np.cos(9 * a)
        high, width, depth = 13.70, 11.08, 12.76
    else:
        border = 1.064 + 0.112 * np.sin(a)
        edge = (
            162.63
            - 4.14 * fade(q, 0.31, 1.29)
            + 1.12 * bell(a, -0.23, 0.17)
            - 0.66 * bell(a, 0.39, 0.32)
        )
        end = (
            144.33
            - 1.04 * np.cos(8 * a)
            + 0.39 * np.sin(5 * a)
            + 2.23 * bell(q, 1.1, 0.21)
        )
        high, width, depth = 13.61, 11.54, 13.07
    # Turn the tips up over the rolled scarf when the wearer looks
    # down. The asymmetrical cut needs clearance only on its long side.
    if m.name in (GARDEN, RUINS):
        end += 2.84 * bell(a, 1.02, 0.68) if bob else 0.94
    skirt = fade(q, border - 0.131, border + 0.14)
    if covered:
        edge = np.minimum(edge, 159.77)
    hem = mix(edge, end, skirt)
    # Extend the last two rows beneath the hair instead of cutting off
    # the sheet in midair. Keep the rim visible from below.
    start = np.arccos(5.65 / high) if covered else 0.0001
    arc = np.arccos(np.maximum(0, hem - 156) / high) + np.maximum(0, 156 - hem) / high
    t = np.minimum(1, v * nv / (nv - 1))
    b = mix(start, arc, t)
    y = 156 + high * (np.cos(np.minimum(b, pi / 2)) - np.maximum(0, b - pi / 2))
    base = np.sin(np.minimum(b, pi / 2))
    tail = fade(y, 160, 144) * skirt
    under = fade(v, (nv - 1) / nv, 1)
    if bob:
        # Leave the short side tucked behind the ear and let the other
        # follow the jaw. Change flow direction gradually through the fringe.
        phase = 17 * a + 0.93 * np.sin(b * 1.83) + 0.19 * np.cos(4 * a)
        angle = a + 0.08 * np.sin(b * 1.8) - 0.14 * tail * bell(a, 1.0, 0.52)
        ripple = 0.013 * np.cos(phase) + 0.009 * np.sin(8 * a - 1.77 * b)
        roll = 0.065 * fade(t, 0.84, 1) + 0.19 * under
        highlight = 0.058 * np.cos(phase) + 0.073 * np.sin(6 * a - b)
    else:
        # Comb away from the off-centre part. Wide, staggered waves
        # continue over the sides all the way around to the nape.
        around = fade(q, 0.61, 1.33)
        side_flow = 0.104 * np.sin(b * 6.37 + 0.61 * np.sin(4 * a)) * around
        angle = (
            a
            + side_flow
            + 0.24 * np.sin(3.71 * b) * np.sin(2.4 * a + 0.31) * bell(a, 0, 1.1)
        )
        part = bell(a, -0.23, 0.12) * fade(y, 160, 164)
        lift = 0.099 * bell(q, 0.49, 0.51) * bell(b, 0.91, 0.47)
        phase = 9 * a + 1.23 * np.sin(6.13 * b)
        ripple = (
            0.056 * np.cos(phase)
            + 0.024 * np.sin(17 * a - 3.8 * b)
            + lift
            - 0.084 * part
        )
        # Let the waves flatten under the hat. A hard cut across a raised
        # crest would fold two adjacent rows back onto the same plane.
        crest = (1.3 * np.cos(phase) + 0.41 * np.sin(4.3 * a)) * lift * 2.67
        y += crest * fade(y, 161.65, 159.96) if covered else crest
        roll = 0.12 * fade(t, 0.89, 1) + 0.24 * under
        highlight = 0.178 * np.cos(phase) + 0.069 * np.sin(15 * a - 3 * b) - 0.21 * part
        u = np.clip(
            u
            + 0.041 * np.sin(5.6 * b) * np.sin(a)
            + 0.103 * bell(a, 0.3, 0.93) * np.sin(b * 2.67),
            0,
            1,
        )
    r = base * (1 + ripple - roll)
    x = width * r * np.sin(angle)
    z = -1 + depth * r * np.cos(angle) + 1.74 * tail
    if bob:
        x *= 1 - 0.115 * bell(a, -1.5, 0.32) * fade(y, 158.3, 154)
    y += (1.71 * skirt - 0.51) * under
    shade = 1.13 + highlight - 0.19 * fade(t, 0.84, 1) - 0.26 * under
    m.surface(
        vec(x, y, z),
        color=color * shade[..., None],
        mat=HAIR,
        swatch="hair",
        flip=True,
        closed=True,
        uv=(u, np.clip((b - start) / (pi - start), 0, 1)),
    )
    return vec(x, y, z)


def waves(m, color, covered):
    long_cut(m, color, covered, False)


def plaits(m, color, covered):
    # Two low braids loop out behind the ears. At distance, a single
    # channelled strand replaces the three interwoven strands on each side.
    if not covered:
        sweep_fringe(m, color, 0.47, 161.62, 1.57)
    for s in (-1, 1):
        braid_start = len(m.parts)
        path = [
            (s * 6.9, 155.18, -5.53, 3.28),
            (s * 8.41, 151.51, -4.56, 2.84),
            (s * 9.91, 147.91, -2.74, 2.41),
            (s * 10.94, 144.38, -0.02, 1.85),
            (s * 11.27, 141.05, 2.48, 1.39),
        ]
        if m.detail:
            # Follow the braid's tangent so the three shaded strands cross
            # alternately in front and behind, including around the bend.
            from coiffure import plait

            plait(m, path, color, 1.30)
        else:
            m.sweep(
                [(*p[:3], p[3], p[3] * 0.81) for p in path],
                6,
                7,
                mat=HAIR,
                swatch="hair",
                color=color,
                grooves=0.08,
                roll=lambda t: t * 6.14,
            )
        m.oval(
            (s * 11.27, 140.98, 2.49),
            (1.53, 0.83, 1.35),
            m.select(8, 6, 5),
            m.select(4, 3, 3),
            pitch=-0.57,
            color="1e7271",
            swatch="cloth",
        )
        lock(
            m,
            [
                (s * 11.27, 141.1, 2.51, 0.82, 0.69),
                (s * 11.24, 139.5, 3.67, 1.35, 1.09),
                (s * 10.58, 137.6, 5.15, 1.21, 0.97),
                (s * 9.29, 137.21, 6.84, 0.07, 0.05),
            ],
            color * 1.11,
            twist=0.18,
        )
        # Keep the ends above work scarves through a turn of the head.
        rise = (
            7.4
            if m.name in (GARDEN, RUINS)
            else 6.4
            if m.name in (PORTER, ARCHIVE, MASON)
            else 2.89
        )
        for points, *_ in m.parts[braid_start:]:
            points[:, 1] += (155.2 - points[:, 1]) * rise / 18.0


def bob(m, color, covered):
    hair = long_cut(m, color, covered, True)
    if not m.detail or covered:
        return
    # Lay the pins directly on the short side, starting and ending
    # beneath the hair. Sample the true grid including its small waves.
    x, y, z = hair.transpose(2, 0, 1)
    for height in (160.72, 161.66):
        path = []
        for column in range(
            round(0.228 * (hair.shape[1] - 1)), round(0.344 * (hair.shape[1] - 1)) + 1
        ):
            h = height - 0.97 * (column / hair.shape[1] - 0.30) * 11
            yp = y[-2::-1, column]
            xj = np.interp(h, yp, x[-2::-1, column])
            zj = np.interp(h, yp, z[-2::-1, column])
            path.append([xj, h, zj])
        path = np.array(path)
        path[[0, -1], 0] += 0.31
        path[[0, -1], 2] -= 0.29
        path[1:-1, 0] -= 0.15
        m.strand(path, 0.14, "f2b04c", 6, mat=METAL)


def tuck(m, start):
    # All hair that reaches the inside of a hat is rigidly bound to Head.
    # Leave the visible locks below the seam, and progressively narrow their
    # roots to clear the inscribed ellipse of the coarsest brim tessellation.
    for p, *_ in m.parts[start:]:
        x, y, z = p.T
        k = fade(y, 157.0, 159.65)
        r = np.hypot(x / 10.32, (z + 1.1) / 11.44)
        scale = mix(1, 1 / np.maximum(1, r), k)
        x *= scale
        z[:] = -1.1 + (z + 1.1) * scale
        y[:] = np.minimum(161.65, y)


def baking_cap(m):
    # A doubled band, pressed welt, then a gathered flour-cloth crown. Use
    # explicit rings so the lower and upper folds survive at every distance.
    m.group("baker cap")
    rings = np.array(
        [
            (159.96, 8.70, 9.35),
            (159.96, 11.19, 12.39),
            (160.27, 11.36, 12.57),
            (160.52, 11.38, 12.59),
            (162.25, 11.31, 12.52),
            (162.59, 11.12, 12.34),
            (162.76, 10.97, 12.19),
            (163.59, 12.41, 13.52),
            (165.44, 13.59, 14.32),
            (167.91, 13.38, 14.17),
            (169.81, 12.09, 13.17),
            (171.24, 8.72, 9.69),
            (171.91, 3.98, 4.32),
            (172.03, 0.002, 0.002),
        ]
    )
    if not m.detail:
        rings = rings[[0, 1, 3, 5, 7, 9, 11, 13]]
    u, _ = angles(m.select(42, 28, 14), len(rings) - 1)
    y, rx, rz = rings[:, None, :].transpose(2, 0, 1)
    a = (u - 0.5) * 2 * pi
    folds = np.sin(13 * a + 0.34 * np.cos(y * 0.91)) + 0.45 * np.cos(8 * a - y * 0.27)
    puff = fade(y, 162.66, 164.14) * fade(y, 171.9, 166.3)
    r = 1 + 0.04 * folds * puff
    lean = fade(y, 163, 171.9)
    x = rx * r * np.sin(a) + 1.33 * lean
    z = -1.1 + rz * r * np.cos(a) - 1.27 * lean
    height = (
        y
        + (0.29 * np.cos(3 * a) + 0.27 * folds) * puff
        - 0.39 * lean * np.sin(a) * (rx / 12)
    )
    p = vec(x, height, z)
    tint = mix(rgb("edc58e"), rgb("fff3dc"), fade(y, 160, 161.17)[..., None])
    tint = tint * (1 - 0.14 * bell(y, 162.9, 0.48) + puff * folds * 0.061)[..., None]
    m.surface(p, color=tint, swatch="shirt", closed=True)
    if m.detail:
        m.strand(p[3], 0.12, "ba7547", 4)


def straw_hat(m, style):
    m.group("straw hat")
    # Curved straw brim, ribbon and a pinched crown.
    u, v = angles(m.select(28, 20, 12), 9)
    a = (u - 0.5) * 2 * pi
    r = np.interp(
        v,
        np.arange(10) / 9,
        [9.0, 16.57, 16.63, 11.74, 11.39, 11.71, 10.11, 9.24, 7.64, 0.04],
    )
    y = np.interp(
        v,
        np.arange(10) / 9,
        [160, 160.12, 160.61, 162, 162.74, 164.73, 168.11, 170.16, 170.72, 170.41],
    )
    y += (np.cos(2 * a) * -1.21 - 0.79 * np.sin(3 * a)) * fade(r, 11.9, 16.77)
    y += np.array([0.77, -0.37, 0.34, 1.63, -0.76, 0.19])[style] * fade(r, 11.9, 16)
    r += np.array([1.04, -0.73, 0.51, -0.06, -1.17, 0.041])[style] * fade(r, 11.9, 16)
    p = vec(r * np.sin(a), y, -1.26 + r * 1.09 * np.cos(a))
    shade = mix(
        rgb("e8b15f"),
        rgb(["387053", "b54e23", "78452a"][style % 3]),
        ((v > 0.43) & (v < 0.61))[..., None],
    )
    m.surface(p, closed=True, swatch="weave", color=shade)
    if m.detail:
        m.strand(p[1], 0.37, "cf8035", 4)
        if style % 2 == 0:
            center = np.array((7.91, 163.34, 8.18))
            for i in range(5):
                t = i * 2 * pi / 5
                m.oval(
                    center + [np.sin(t), np.cos(t), -0.4 * np.sin(t)],
                    (0.68, 1.21, 0.73),
                    6,
                    4,
                    color="ffe8a3" if style != 4 else "dc8451",
                    rot=-t,
                )
            pebble(m, center + [0.26, 0, 0.51], (0.94, 0.96, 0.74), "ff981c", mat=METAL)


def build(m, style):
    m.bone = "Head"
    m.group("hair")
    color = rgb(dyes(m.name, style)[1])
    covered = m.name in (GARDEN, BAKER)
    start = len(m.parts)
    if style not in (2, 4):
        foundation(m, style, color, covered)
    cut = (bun, None, waves, plaits, bob, None)[style]
    if cut is not None:
        cut(m, color, covered)
    if covered:
        tuck(m, start)
        if m.name == BAKER:
            baking_cap(m)
        else:
            straw_hat(m, style)
