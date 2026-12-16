"""Kate's serpent tattoo in a continuous cylindrical shoulder-to-hand UV."""

import numpy as np
from studio import curve, unit

INK, LIGHT, CUT = "263849", "bccdd4", "fffdf7"


def paint(brush, rng):
    # Unwrap the cylinder in roughly centimetres. The first coil crosses
    # the shoulder trim, the last narrows into the wrist under the leather.
    # There is deliberately no tip at the upper end.
    path = [
        (11.4, -7.1, 3.8),
        (8.81, -2.4, 3.84),
        (6.11, 1.31, 3.71),
        (4.53, 5.0, 3.57),
        (1.34, 7.42, 3.39),
        (-4.7, 6.69, 3.27),
        (-10.1, 5.44, 3.14),
        (-14.45, 6.75, 3.15),
        (-17.69, 10.33, 3.36),
        (-21.41, 14.17, 3.54),
        (-27.41, 17.4, 3.43),
        (-32.9, 17.37, 3.33),
        (-37.57, 19.12, 3.26),
        (-40.54, 22.44, 3.14),
        (-44.35, 23.57, 3.03),
        (-49.51, 22.48, 3.19),
        (-54.06, 22.41, 3.19),
        (-57.72, 25.12, 3.29),
        (-61.91, 29.31, 3.49),
        (-65.81, 31.06, 3.2),
        (-67.57, 33.26, 2.98),
        (-66.26, 36.41, 3.04),
        (-67.34, 38.23, 3.18),
        (-70.72, 39.64, 3.14),
        (-71.75, 41.31, 3.1),
        (-70.1, 44.16, 3.4),
    ]
    p = curve(path, np.linspace(0, 1, 540))
    xy, radius = p[:, :2], p[:, 2, None] * 0.65
    tangent = unit(np.gradient(xy, axis=0))
    side = tangent[:, ::-1] * np.array([-1, 1])
    distance = np.cumsum(np.linalg.norm(np.gradient(xy, axis=0), axis=1))

    # Use arc length so the weave stays even through the bends.
    def mark(station, points):
        lateral, forward = np.array(points).T
        index = np.interp(station + forward, distance, np.arange(len(xy)))
        i = np.minimum(index.astype(int), len(xy) - 2)
        f = (index - i)[..., None]
        start = xy[i] + side[i] * radius[i] * lateral[:, None]
        end = xy[i + 1] + side[i + 1] * radius[i + 1] * lateral[:, None]
        return start + f * (end - start)

    def fill(points, color):
        # A half-turn puts the longitudinal seam on the inside of the wrist.
        for shift in (0.5, 1.5, 2.5):
            part = (points + [35 * shift, 0]) / [35, 56]
            if part[:, 0].min() <= 1 and part[:, 0].max() >= 0:
                brush.fill(part, color)

    def strip(k, color):
        w = side * radius * k
        fill(np.vstack((xy + w, (xy - w)[::-1])), color)

    pattern(strip, mark, fill, distance[-1])
    head(brush)
    tongue(brush)


def pattern(strip, mark, fill, end):
    """Woven knot. Alternate the overpass at every crossing."""
    strip(1, INK)
    strip(0.85, CUT)
    strip(0.69, INK)
    t = np.linspace(-1.84, 1.84, 22)

    def band(station, r, width, ink):
        points = np.column_stack((np.r_[r + width, r[::-1] - width], np.r_[t, t[::-1]]))
        fill(mark(station, points), ink)

    for n, station in enumerate(np.arange(1.7, end - 3.21, 3.68)):
        r = 0.479 * (-1) ** n * np.sin(t * np.pi / 3.68)
        band(station, -r, 0.155, CUT)
        band(station, r, 0.29, INK)
        band(station, r, 0.155, CUT)


def head(brush):
    # Start on the right edge of the cuff, curve back across the hand
    # and aim the snout at the index knuckle. These axes correct for the
    # different horizontal and vertical stretch across the back of the hand.
    def local(points, sign=1):
        x, y = np.asarray(points).T
        return np.stack(
            (17.5 - 1.53 + 0.84 * sign * x + 0.443 * y, 42 - 0.555 * sign * x + y),
            axis=-1,
        ) / [35, 56]

    def stroke(points, width, sign=1, color=CUT):
        brush.line(curve(local(points, sign), np.linspace(0, 1, 32)), color, width)

    def shield(points, sign=1, color=CUT):
        brush.fill(local(points, sign), color)

    edge = [
        (0, -2.25),
        (1.47, -1.67),
        (2.38, -0.47),
        (3.77, 0.76),
        (4.09, 2.15),
        (3.72, 3.39),
        (2.84, 4.87),
        (2.19, 6.55),
        (1.95, 7.63),
        (1.28, 8.34),
        (0, 8.61),
    ]
    outline = curve(edge, np.linspace(0, 1, 48))
    shield(np.vstack((outline, outline[-2:0:-1] * [-1, 1])), color=INK)
    # Draw the diamond on the crown and carry the
    # eye ridge back into the paired fine lines of the neck.
    shield([(0, -1.91), (1.84, 0.81), (0, 4.89), (-1.84, 0.81)])
    shield([(0, -0.63), (0.89, 0.88), (0, 3.22), (-0.89, 0.88)], color=INK)
    for sign in (-1, 1):
        shield([(0.21, 5.6), (1.94, 1.55), (3.4, 1.22), (2.33, 2.11)], sign)
        stroke(
            [(1.33, -0.98), (2.53, 0.16), (3.47, 1.14), (3.59, 2.36), (2.73, 3.41)],
            4,
            sign,
        )
        # Almond-shaped eyes with a sharply vertical pupil.
        eye = [
            (0.8, 5.86),
            (1.1, 5.08),
            (2.02, 4.42),
            (2.79, 4.19),
            (2.32, 5.16),
            (1.59, 5.68),
            (0.8, 5.86),
        ]
        brush.fill(curve(local(eye, sign), np.linspace(0, 1, 39)), CUT)
        shield([(1.9, 4.31), (1.92, 4.95), (1.48, 5.85), (1.51, 5.12)], sign, INK)
        stroke([(0.64, 6.43), (1.39, 6.23), (1.97, 5.8)], 4, sign)
        shield([(0.52, 7.81), (0.88, 7.14), (1.38, 6.98), (1.24, 7.61)], sign)
    shield([(0, 5.82), (0.45, 6.64), (0, 7.38), (-0.45, 6.64)], color=LIGHT)


def tongue(brush):
    # One uninterrupted flourish. The piece going over the knuckle is
    # registered to the second UV chart on the moving index finger.
    def tapered(points, initial, final):
        v = np.linspace(0, 1, 48)
        xy = curve(points, v)
        normal = unit(np.gradient(xy, axis=0))[:, ::-1] * [-1, 1]
        offset = normal * (initial + (final - initial) * v[:, None])
        brush.fill(np.vstack((xy + offset, (xy - offset)[::-1])), INK)

    palm = np.array(
        [
            (2.08, 50.13),
            (2.97, 50.64),
            (4.01, 51.21),
            (4.75, 52.66),
            (4.83, 54.61),
            (4.70, 56),
        ]
    )
    tapered((palm + [17.5, 0]) / [35, 56], 0.0053, 0.0047)

    def digit(points):
        return np.array(points) * [0.204, 0.242] + [0.018, 0.724]

    axis = digit(
        [
            (0.51, 0),
            (0.526, 0.114),
            (0.536, 0.212),
            (0.50, 0.265),
            (0.467, 0.295),
            (0.477, 0.324),
        ]
    )
    tapered(axis, 0.00395, 0.00347)
    for sign in (-1, 1):
        points = digit(
            [
                (0.477, 0.314),
                (0.493 + sign * 0.034, 0.34),
                (0.514 + sign * 0.075, 0.381),
                (0.537 + sign * 0.079, 0.429),
                (0.516 + sign * 0.067, 0.459),
            ]
        )
        tapered(points, 0.00378, 0.00045)
