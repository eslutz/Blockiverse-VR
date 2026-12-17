"""Props worn at the belt, tool aprons, satchels and survey packs."""

import numpy as np
from anatomy import loft, pebble
from fieldwork import basket
from studio import BONES, METAL, SATIN, angles, fade, mix, pi, rgb, vec
from tailoring import EDGE, GOLD, HIDE, waist_weights
from wardrobe import DELLA, GARDEN, IRI, KATE, MARA, NELL, OWEN, RUINS, SHOP


def flap(fit, center, size, color=HIDE, fasten=True, *, pack=False):
    """Leather pouch with gussets, overlapping flap and a rolled seam.
    Orient the front along +Z, or turn all parts together for a pack.
    """
    m = fit.m
    q = fit.q
    x, y, z = center
    w, h, d = size
    u, v = angles(q(16, 12, 8), q(10, 7, 5))
    a = (u - 0.5) * pi * 2

    def flat(a):
        return np.sign(a) * abs(a) ** 0.49

    r = np.interp(v, [0, 0.1, 0.21, 0.74, 0.87, 1], [0.06, 0.89, 1, 0.978, 0.94, 0.12])
    if pack and fasten:
        # Fold the base and top over sharply, even on the coarsest bag.
        step = v[1, 0]
        v = np.interp(v, [0, step, 0.5, 1], [0, 0.052, 0.5, 1])
        r[[0, -1]] = 0.003
    p = vec(
        x + flat(np.sin(a)) * r * w, y + 2 * h * (v - 0.5), z + flat(np.cos(a)) * r * d
    )
    m.surface(p, closed=True, color=color, swatch="leather")
    u, v = angles(q(10, 7, 4), q(7, 5, 4))
    t = u * 2 - 1
    a = -0.31 + 2.31 * v
    p = vec(
        x + w * 0.94 * t,
        y + h * (0.036 + 0.946 * np.sin(a) + 0.25 * t * t * (1 - v)),
        z + d * (0.37 + 0.842 * np.cos(a) - 0.172 * t**4),
    )
    if pack:
        # Round the lid over the mouth of each bag and stitch the rear
        # edge into the sack. Return the other three edges into the leather
        # so the flap has thickness in profile, including around the corners.
        turn = fade(v, 0.41, 1)
        p[..., 0] -= w * t * (0.026 + 0.18 * turn)
        p[..., 1] -= h * (0.174 * turn * t**4 + 0.061 * fade(v, 0.87, 1))
        p[..., 2] -= d * (0.083 * t**4 + 0.21 * fade(v, 0.83, 1))
        rim = np.vstack([p[:0:-1, -1], p[0, ::-1], p[1:, 0]])
        inside = center + (rim - center) * [0.787, 0.81, 0.65]
        m.surface(np.stack([rim, inside]), color=rgb(color) * 0.85, swatch="leather")
    m.surface(p, color=rgb(color) * 1.16, swatch="leather")
    if m.detail:
        m.strand(p[0], 0.213, EDGE, 4)
    if fasten:
        m.sweep(
            [
                (x, y - h * 0.64, z + d, 0.84, 0.28),
                (x, y - h * 0.54, z + d * 1.18, 1.37, 0.31),
                (x, y + h * 0.24, z + d * 1.23, 1.47, 0.33),
                (x, y + h * 0.69, z + d * 1.05, 1.33, 0.46),
            ],
            q(7, 5, 4),
            q(6, 4, 3),
            swatch="belt",
            color=EDGE,
            horizontal=True,
        )
        pebble(
            m,
            (x, y - 0.21 * h, z + d * 1.24 + 0.28),
            (0.87, 0.81, 0.46),
            GOLD,
            mat=METAL,
        )


def turn_strap(fit, front, rear, shade, width):
    """Wrap the leather over the sloping shoulder without cutting through it."""
    m = fit.m
    _, v = angles(len(front) - 1, fit.q(12, 8, 5))
    top = mix(front, rear, (0.5 - 0.5 * np.cos(pi * v))[..., None])
    # Invert the cut above the clavicle. The neck end must sit higher
    # than the outer end, especially on broad shoulders.
    ys = np.linspace(134, 139.4, 36)
    xs = fit.radii(ys)[0]
    high = np.interp(np.abs(top[..., 0]), xs[::-1], ys[::-1])
    ease = 0.82 if fit.open else 0.48 if fit.apron else 0.37
    top[..., 1] = mix(top[..., 1], high + ease, np.sin(v * pi))
    m.surface(top, swatch="leather", color=shade, bones="Back")
    if m.detail:
        for path in (top[:, 0], top[:, -1]):
            m.strand(path, width, EDGE, 4, bones="Back", mat=SATIN)


def buckle_seat(x, y):
    # A rigid plate on the flatter run of leather below the sternum.
    return 14.49 + 0.694 * (y - 115) + 0.012 * (x + 0.82)


def clasp_frame(fit):
    """A closed gold frame and pin resting on the same plane as the strap."""
    m = fit.m
    center = np.array([-0.82, 115.0])
    a = np.linspace(0, 2 * pi, fit.q(24, 16, 12) + 1)
    # Use a rounded rectangle with samples at the middle of each side.
    c, s = np.cos(a), np.sin(a)
    dx = np.sign(c) * np.maximum(abs(c) - 1e-12, 0) ** 0.28
    dy = np.sign(s) * np.maximum(abs(s) - 1e-12, 0) ** 0.28
    x = center[0] + 3.35 * dx + 1.54 * dy
    y = center[1] - 1.71 * dx + 2.77 * dy
    loop = vec(x, y, buckle_seat(x, y) + 0.38)
    tangent = np.roll(loop[:-1], -1, axis=0) - np.roll(loop[:-1], 1, axis=0)
    normal = np.cross(tangent, [0, 0, 1])
    normal /= np.linalg.norm(normal, axis=1, keepdims=True)
    normal = np.vstack((normal, normal[0]))
    t = np.linspace(0, 2 * pi, fit.q(8, 5, 4) + 1)[:, None, None]
    frame = loop + 0.46 * np.cos(t) * normal + 0.47 * np.sin(t) * [0, 0, 1]
    first = m.offset + np.arange(len(loop))
    m.surface(frame, color=GOLD, mat=METAL, closed=True, bones="Back")
    m.seams.append((first, first + (len(t) - 1) * len(loop)))
    if m.detail:
        px = center[0] + np.array([-3.45, -2.65, -0.17])
        py = center[1] + np.array([1.76, 1.36, 0.09])
        pin = vec(px, py, buckle_seat(px, py) + np.array([0.48, 0.37, 0.07]))
        m.strand(pin, 0.24, GOLD, fit.q(6, 4, 3), mat=METAL, bones="Back")


def crossbelt(fit):
    m = fit.m
    m.group("shoulder strap")
    # A single piece, including the section that passes over the shoulder.
    for back in [False, True]:
        u, v = angles(fit.q(5, 4, 2), fit.q(30, 20, 12))
        y = mix(97.41, 134.63, v)
        x = mix(-fit.waist * 0.787, 10.71, v) + (u - 0.5) * (
            6.14 if fit.guard else 4.48
        )
        if fit.guard:
            # Turn the inner edge away from the V and narrow the leather
            # slightly as it passes beneath the clasp onto the shoulder.
            x += 4.30 * fade(y, 121, 135) * (1 - 0.31 * u)
        w = fit.radii(y)[0]
        a = np.arcsin(np.clip(x / (w + 1), -0.999, 0.999))
        pad = 0.69 + 0.12 * np.sin(pi * u) + 0.26 * fade(y, 106, 98)
        if fit.open and back:
            pad += 1.18
        elif fit.open:
            # Span the thickness of the rolled coat edge before the strap
            # crosses it, at both the lower opening and the raised lapel.
            edge = fit.opening(y)
            pad += 1.52 * fade(abs(a), edge - 0.26, edge - 0.075)
            pad += 0.24 * fade(y, 100, 105) * fade(y, 117, 113)
            pad += 0.63 * fade(y, 119, 125) * fade(y, 135, 131)
        pad += (0.17 if fit.guard else 0.68) * fade(y, 131, 134.63)
        pad *= fade(y, 97.12, 101.3)
        if fit.guard and not back and m.lod == 2:
            # The longer triangles of the distant strap bridge the curve.
            pad += 0.24 * fade(y, 105, 109) * fade(y, 128, 125)
        p = fit.form(pi - a if back else a, y, pad)
        if fit.guard and not back:
            # Pull the leather taut under the frame. Ease it back onto the
            # tunic before it reaches the rivets, without moving the seams.
            along = 0.47 * (p[..., 0] + 0.82) + 0.88 * (y - 115)
            seat = buckle_seat(p[..., 0], y)
            p[..., 2] = mix(p[..., 2], seat, fade(abs(along), 6.5, 3.25))
            # Tension keeps the diagonal leather from following every hollow
            # in the tunic. The clasp and buckle are fixed end points.
            z = p[..., 2]
            free = fade(y, 118.5, 121) * fade(y, 130, 127)
            for _ in range(fit.q(5, 3, 1)):
                chord = 0.5 * (z[:-2] + z[2:])
                z[1:-1] += free[1:-1] * np.maximum(0, chord - z[1:-1])
        shade = "582e21" if fit.guard else HIDE
        m.surface(p, flip=back, color=shade, swatch="leather", bones=waist_weights(p))
        if fit.hero:
            inner = p.copy()
            inner[..., 2] += 0.42 if back else -0.42
            m.surface(
                inner,
                flip=not back,
                color=rgb(shade) * 0.63,
                swatch="leather",
                bones=waist_weights(p),
            )
        if m.detail:
            for path in [p[:, 0], p[:, -1]]:
                fit.seam(path, 0.221, "c78749", SATIN)
        if not back:
            front = p[-1]
            if m.detail:
                for h in [0.26, 0.34, 0.42] if fit.open else [0.31, 0.74]:
                    m.bone = "Root" if h < 0.27 else "Back"
                    center = p[round(h * (len(p) - 1)), p.shape[1] // 2]
                    pebble(m, center, (0.411, 0.41, 0.47), GOLD, mat=METAL)
            if fit.guard:
                clasp_frame(fit)
            elif fit.name == IRI:
                m.bone = "Back"
                k = round(0.63 * (len(p) - 1))
                pt = p[k, p.shape[1] // 2]
                a0 = np.linspace(0, 2 * pi, 9) + pi / 8
                xx, yy = np.cos(a0), np.sin(a0)
                dx = np.sign(xx) * np.abs(xx) ** 0.31
                dy = np.sign(yy) * np.abs(yy) ** 0.31
                band = 2.81
                buckle = pt + vec(
                    band * dx + 1.54 * dy,
                    -1.61 * dx + 2.77 * dy,
                    0.54 - 0.24 * dy,
                )
                m.strand(
                    buckle,
                    0.51,
                    GOLD,
                    fit.q(6, 4, 3),
                    mat=METAL,
                )
        else:
            turn_strap(fit, front, p[-1], shade, 0.221)


def pack_harness(fit):
    """Suspend the survey bag from two leather tabs on the shoulder wrap."""
    m, q = fit.m, fit.q
    m.group("pack harness")
    for side in (-1, 1):
        if fit.name == RUINS:
            # Two short tabs tuck under the shoulder wrap. Keep the low
            # detail pair to just sixteen triangles across both shoulders.
            m.sweep(
                [
                    (side * 5.65, 126, -18.46, 1.52, 0.27),
                    (side * 7.7, 132, -11.32, 1.63, 0.38),
                    (side * 9.3, 134.0, -4.72, 1.34, 0.23),
                ],
                q(8, 6, 4),
                q(6, 4, 2 if m.detail else 1),
                color=HIDE,
                swatch="belt",
            )
            continue
        m.sweep(
            [
                (side * 6.0, 126, -21.1, 1.62, 0.32),
                (side * 6.3, 130, -19.3, 1.88, 0.49),
                (side * 7.5, 133, -16.8, 1.9, 0.49),
                (side * 9.0, 135.8, -12.8, 1.84, 0.44),
                (side * 9.1, 137.1, -8.4, 1.29, 0.32),
            ],
            q(9, 6, 5),
            q(12, 7, 4),
            color=HIDE,
            swatch="belt",
        )
        pebble(m, (side * 8.7, 135.6, -13.77), (0.73, 0.7, 0.73), GOLD, mat=METAL)
    if fit.name == IRI and m.detail:
        m.strand(
            [
                (-4.7, 130.8, -23),
                (-3.7, 134.9, -23.3),
                (0, 135.7, -23.75),
                (3.7, 134.9, -23.3),
                (4.7, 130.8, -23),
            ],
            0.72,
            EDGE,
            q(7, 5, 3),
            q(14, 9, 5),
            swatch="belt",
        )


def pack(fit):
    m = fit.m
    m.bone = "Back"
    m.group("surveyor pack")
    start = len(m.parts)
    surveyor = fit.name == IRI
    flap(fit, (0, 117, 16.01), (12.03, 16.16, 6.63), "75432d", pack=True)
    if m.detail or surveyor:
        for s in [-1, 1]:
            flap(
                fit,
                (s * 12, 112, 16.31),
                (3.86, 7.43, 4.31),
                "82452a",
                False,
                pack=True,
            )
    # Face the pack behind the wearer, retaining front-face winding.
    for p, *_ in m.parts[start:]:
        p[:, 0] *= -1
        p[:, 2] *= -1
    # Iri carries his pack over a thick mantle. Salvagers have a shirt.
    offset = 7.0 if surveyor else (3.62 if fit.male else 3.21)
    for p, *_ in m.parts[start:]:
        p[:, 2] += -offset + 0.06 * (p[:, 1] - 117)
    for i in range(2 if fit.hero or m.detail else 1):
        x = -8.94 - 8.01 * i
        y = 147.84 - i * 3.86
        z = -22.59 - 1.24 * i if surveyor else -15.06 - 1.39 * i
        if not surveyor:
            z -= offset

        def roll(h, r, x=x, z=z, i=i):
            return (x - h * (0.083 + i * 0.054), h, z - 0.042 * h, r, r)

        bottom = -33.1
        heights = [
            (bottom, 0.12),
            (bottom + 0.1, 2.8),
            (-5.31, 2.91),
            (-0.06, 3.18),
            (0, 2.64),
            (-1.8, 2.23),
            (-3.12, 0.03),
        ]
        m.sweep(
            [(a, b + y, c, r, d) for a, b, c, r, d in (roll(h, r) for h, r in heights)],
            fit.q(13, 9, 6),
            fit.q(11, 8, 6),
            horizontal=True,
            color="f4d69f",
            swatch="weave",
            tint=lambda p, u, v: mix(
                rgb("ffe5ac"), rgb("663c24"), fade(v, 0.66, 0.911)[..., None]
            ),
        )
        # Match the circumference samples of the rolls and their leather bands.
        widths = (3.4, 3.5, 3.4)
        if surveyor or m.detail:
            # Open leather sockets seat the rolls above the bag and side
            # pocket. The raised lip turns down inside the paper's outline.
            lip = (134.15 if i == 0 else 126.42) - y
            shell = [
                (lip - 14.42, 2.8),
                (lip - 11, 3.62),
                (lip - 1.03, 3.66),
                (lip - 0.49, 3.86),
                (lip, 3.73),
                (lip, 3.17),
                (lip - 0.96, 2.63),
            ]
            a, h, c, r, _ = np.array([roll(h, r) for h, r in shell]).T
            u, v = angles(fit.q(13, 9, 6), len(shell) - 1)
            angle = (u - 0.5) * pi * 2
            slot = vec(
                a[:, None] + r[:, None] * np.sin(angle),
                h[:, None] + y,
                c[:, None] + r[:, None] * np.cos(angle),
            )
            m.surface(
                slot,
                closed=True,
                swatch="leather",
                color=mix(rgb("6b3623"), rgb("bc7a45"), fade(v, 0.36, 0.64)[..., None])
                * (1 - 0.74 * fade(v, 0.75, 0.99))[..., None],
            )
        for h in [-10.78 if i == 0 else -13, -5] if fit.hero else [-9]:
            m.sweep(
                [
                    (a, b + y, c, r, d)
                    for a, b, c, r, d in [
                        roll(h - 1.38, widths[0]),
                        roll(h - 0.3, widths[1]),
                        roll(h + 0.97, widths[2]),
                    ]
                ],
                fit.q(13, 9, 6),
                3,
                horizontal=True,
                color=HIDE,
                swatch="belt",
            )


def apron(fit):
    # A separate bib curves up to two straps. Below the belt the apron
    # widens into a stiff panel. The apron hem hangs free of the knees.
    m = fit.m
    m.group("apron")
    q = fit.q
    u, v = angles(q(25, 17, 10), q(23, 16, 10))
    y = mix(64.46 + 0.96 * np.cos(2 * pi * u) + 1.51 * u, 123.52, v)
    a = (2 * u - 1) * (0.554 + 0.47 * fade(y, 120, 96) + 0.23 * fade(y, 95, 65))
    pad = 0.78 + 0.64 * fade(y, 96, 86)
    if not fit.male and m.lod == 2:
        pad += 0.19 * fade(y, 96, 103)
    p = fit.form(a, y, pad)
    p[..., 0] += np.sin(a) * 3.14 * fade(y, 92, 65)
    p[..., 2] += fade(y, 96, 68) * (4.53 + 0.68 * np.cos(6 * pi * u)) + 0.47
    m.bone_at("Trim", (0, 96, fit.belt))

    def hang(p, u=None, v=None):
        y = p[..., 1]
        return (
            "Root",
            np.where(y < 94, BONES.index("Trim"), BONES.index("Back")),
            fade(y, 92, 65) + fade(y, 96, 110),
        )

    color = "84452c" if fit.name == SHOP else "753d28"
    m.surface(p, color=color, swatch="leather", bones=hang(p))
    m.surface(
        p - [0, 0, 0.49],
        color=rgb(color) * 0.78,
        swatch="leather",
        bones=hang(p),
        flip=True,
    )
    for path in [p[0], p[-1], p[:, 0], p[:, -1]]:
        m.strand(path, 0.41, EDGE, n=q(6, 4, 3), mat=SATIN, weights=hang)
    m.bone = "Back"
    for s in [-1, 1]:
        u, v = angles(q(4, 3, 2), q(8, 6, 3))
        x = s * (fit.chest * 0.49 - 0.89 * v) + (u - 0.5) * 4.26
        y = mix(122.51, 134.63, v)
        k = np.arcsin(np.clip(x / (fit.radii(y)[0] + 1.54), -0.992, 0.992))
        p = fit.form(k, y, 1.54)
        rear = fit.form(pi - k, y, 1.54)
        turn_strap(fit, p[-1], rear[-1], HIDE, 0.17)
        for strip, flip in ((p, False), (rear, True)):
            m.surface(strip, swatch="leather", color=HIDE, flip=flip)
            if m.detail:
                for edge in (strip[:, 0], strip[:, -1]):
                    m.strand(edge, 0.17, EDGE, 4)
        pebble(
            m,
            p[0, p.shape[1] // 2] + [0, 0.42, 0.34],
            (0.87, 0.87, 0.58),
            GOLD,
            mat=METAL,
        )
        # Return to the waistband at the back.
        u, v = angles(q(4, 3, 2), q(12, 8, 5))
        y = mix(97.56, 122.51, v)
        x = s * fit.chest * 0.49 + (u - 0.5) * 4.26
        pad = 1.54 * fade(y, 97.21, 103.11)
        k = np.arcsin(np.clip(x / (fit.radii(y)[0] + 1.54), -0.992, 0.992))
        back = fit.form(pi - k, y, pad)
        m.surface(
            back, swatch="leather", color=HIDE, flip=True, bones=waist_weights(back)
        )
        if m.detail:
            fit.seam(back[:, 0], 0.17, EDGE, SATIN)
            fit.seam(back[:, -1], 0.17, EDGE, SATIN)
    if m.detail:
        # Lapped pocket on the bib.
        u, v = angles(q(9, 6, 4), q(6, 4, 3))
        y = 106.13 + v * 10.18
        p = fit.front((2 * u - 1) * 7.34, y, 2.06)
        m.surface(p, swatch="leather", color="824832")
        m.strand(p[-1], 0.48, EDGE, 4)
        for pt in (p[-1, 0], p[-1, -1]):
            pebble(m, pt, (0.46, 0.51, 0.46), GOLD, mat=METAL)


def bench_tools(fit):
    m = fit.m
    m.group("repair kit")
    m.bone = "Root"
    size = fit.leg
    # Riveted leather rolls holding a box spanner, awl and a folded rag.
    x = -fit.hip * 0.69
    z = 9.3 * size + 2.1
    flap(fit, (x, 87.38, z), (6.36, 7.43, 3.66), "854526", False)
    for i in range(3 if m.detail else 2):
        a = x + (i - 1) * 3.76
        c = "945131" if i != 1 else "959da3"
        m.sweep(
            [
                (a, 87.5, z, 1.79, 1.16),
                (a, 94.23, z + 0.67, 1.52, 1.33),
                (a, 98.11 + i * 0.63, z + 0.73, 1.07, 1.01),
                (a, 101.34 + i * 0.27, z + 0.87, 1.34, 1.09),
                (a, 101.85 + i * 0.43, z + 0.86, 0.24, 0.22),
            ],
            fit.q(9, 6, 4),
            fit.q(9, 6, 4),
            color=c,
            mat=SATIN if i != 1 else METAL,
        )
        if i == 1:
            t = np.linspace(0, 2 * pi, fit.q(13, 9, 6))
            m.strand(
                vec(a + 2.01 * np.cos(t), 102.97 + 2.21 * np.sin(t), z + 1.11),
                0.68,
                c,
                fit.q(6, 4, 3),
                mat=METAL,
            )
        elif m.detail:
            pebble(m, (a, 98.41, z + 1.06), (1.34, 0.66, 1.23), GOLD, mat=METAL)
    if fit.hero:
        flap(fit, (fit.hip * 0.79, 88.94, z - 2.43), (5.96, 7.71, 4.01))
        u, v = angles(10, 7)
        p = vec(
            6.02 + 4.68 * u + v * 1.61,
            77.46 + v * 20.41 + 2.38 * u,
            z
            + 1.82
            + 2.51 * np.cos(u * 4 * pi) * (0.8 - 0.57 * v)
            + 1.35 * np.sin(v * pi),
        )
        m.surface(p, swatch="border")
        m.surface(p - [0, 0, 0.36], swatch="border", flip=True)


def equip(fit):
    m = fit.m
    m.group("gear")
    if fit.apron:
        apron(fit)
        bench_tools(fit)
        return
    if fit.name in (IRI, RUINS):
        pack(fit)
        pack_harness(fit)
    if fit.name in (NELL, IRI, DELLA, GARDEN, RUINS, KATE):
        crossbelt(fit)
    m.bone = "Root"
    x = -fit.hip * 0.79
    # A flat satchel has to follow the angle of the hip on the fuller cuts.
    inn = fit.name in (MARA, OWEN)
    pouch_z = 9.41
    if inn:
        x = -fit.hip * 0.74
        pouch_z = fit.front(x, 88.43, 5.36)[2]
    if fit.name != KATE:
        # Loop through the belt and down into the gusset. The basket has
        # two narrow loops, one near each end of the willow rim.
        for offset in [-3.12, 3.12] if fit.name == DELLA else [0]:
            side = x + offset
            end = (
                (side, 90.11, pouch_z - 1.02)
                if inn
                else (side, 87.71, 13 if fit.open else 9.63)
            )
            a = np.arcsin(
                np.clip((-0.72 * fit.waist + offset) / (fit.waist + 1), -0.96, 0.96)
            )
            edge = fit.form(a, 97.53, 2.83 if fit.open else 1.72)
            m.sweep(
                [
                    (*end, 1.34, 0.43),
                    (
                        mix(side, edge[0], 0.32) if inn else side,
                        92.94,
                        (end[2] + edge[2]) * (0.506 if inn else 0.57),
                        1.38,
                        0.38,
                    ),
                    (*edge, 1.43, 0.44),
                    (*fit.form(a, 100.83, 2.56 if fit.open else 1.51), 1.39, 0.49),
                    (*fit.form(a, 101.14, 0.44), 1.34, 0.53),
                ],
                fit.q(9, 6, 4),
                fit.q(9, 6, 4),
                horizontal=True,
                color=HIDE,
                swatch="belt",
            )
            if m.detail:
                pebble(m, edge + [0, 0, 0.48], (0.51, 0.51, 0.42), GOLD, mat=METAL)
    if fit.name == NELL:
        flap(fit, (x, 86.21, 12.68), (9.83, 10.96, 4.36), "904d2d")
        for i in range(2):
            a = x + 7.11 + 2.91 * i
            loft(
                m,
                [
                    (a, 80.91, 16.04, 0.09, 0.09),
                    (a, 81.41, 16.04, 1.37, 1.33),
                    (a, 88.24, 16.04, 1.41, 1.38),
                    (a, 89.14, 16.04, 0.78, 0.84),
                    (a, 90.24, 16.04, 0.71, 0.77),
                    (a, 90.84, 16.04, 0.08, 0.07),
                ],
                n=(9, 6, 5),
                k=(9, 6, 5),
                color="f59a31" if i else "cd6031",
                mat=METAL,
            )
    elif fit.name == DELLA:
        basket(fit, (x - 1.21, 89.16, 13.68))
        flap(fit, (fit.hip * 0.77, 89, 10.04), (4.26, 5.84, 3.31), fasten=False)
    elif fit.name != KATE:
        start = len(m.parts)
        flap(fit, (x, 88.43, pouch_z), (6.19, 6.71, 3.67), pack=inn)
        if inn:
            yaw = 0.59 if fit.name == MARA else 0.62
            co, si = np.cos(yaw), np.sin(yaw)
            for points, *_ in m.parts[start:]:
                dx, dz = points[:, 0] - x, points[:, 2] - pouch_z
                points[:, 0] = x + co * dx - si * dz
                points[:, 2] = pouch_z + si * dx + co * dz
                if fit.name == MARA:
                    points[:, 2] -= 0.24 * (points[:, 1] - 88.43)
