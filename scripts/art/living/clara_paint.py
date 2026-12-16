"""Clara's copper, moss and amber atlas, oriented to the seams on her bespoke dress."""

from paint import Palette, fibres, lay, leather, linen, mottling, mul
from studio import bell, fade, np, pi
from visage import cheek_tone, hazel


def skirt(u, v):
    fabric = linen(u, v, "3e5c32", 0.72 - 0.38 * v)
    c = lay(fabric, "182e22", 0.57 * fade(v, 0.83, 1) + 0.31 * fade(v, 0.25, 0))
    return lay(c, "94a64e", (0.07 + 0.07 * mottling(u, v)) * bell(v, 0.56, 0.3))


def skirt_trim(b, rng):
    b.trim(0.034, 0.066, 44)
    for i in range(19):
        t = (i + 0.5) / 19
        if abs(t - 0.559) > 0.03:
            b.fern(t, 0.11, 0.006, 0.17, 4, 4.4)
    b.braid(0.547, 0.029, 14)
    for k in range(320):
        t = (k + 0.5) / 320
        b.line([(t, 0.016), (t + 0.0018, 0.016)], "ffce7bb8", 1.5)


def bodice(u, v):
    c = linen(u, v, "3b512c", 0.33)
    c = lay(c, "152623", 0.74 * fade(v, 0.27, 0))
    c = lay(c, "6a8133", 0.25 * bell(v, 0.68, 0.21) * bell(abs(u - 0.5), 0.063, 0.055))
    return lay(c, "132320", 0.38 * bell(abs(u - 0.5), 0.17, 0.02))


def stitches(b, rng):
    for s in [1, -1]:
        for t in [0.143, 0.174, 0.226, 0.34]:
            b.line([(0.5 + s * t, 0), (0.5 + s * t, 1)], "1b2715", 8)
            b.line([(0.5 + s * t, 0), (0.5 + s * t, 1)], "986b21", 3)
        b.fern(0.5 + s * 0.009, 0.228, s * 0.085, 0.5, 5, 6.5)
        b.fern(0.5 + s * 0.022, 0.23, s * 0.031, 0.14, 2, 2.6)
    b.fern(0.5, 0.22, 0, 0.15, 2, 3.7)
    b.fern(0.05, 0.12, 0.06, 0.64, 6, 5.4)
    b.fern(0.95, 0.12, -0.06, 0.64, 6, 5.4)


def pocket(b, rng):
    for x in [0.5]:
        b.fern(x - 0.081, 0.19, 0.163, 0.57, 4, 6.1)
    b.line([(0, 0.12), (1, 0.12)], "552d20", 3)
    for i in range(60):
        for y in [0.2, 0.82]:
            b.line([(i / 60, y), ((i + 0.63) / 60, y)], "ffc57e", 2)


def sleeves(u, v):
    f = 0.3 + 0.68 * fade(v, 0.4, 0.87)
    c = linen(u, v, "ffe6bc", f)
    wrinkles = v * 49 + 6 * u + np.sin(12 * pi * u) * 0.75
    shadow = (
        0.12
        + 0.09 * np.cos(wrinkles)
        + 0.09 * bell(v, 0.19, 0.035)
        + 0.1 * fade(v, 0.88, 1)
    )
    return lay(c, "ae6536", shadow)


def hair(u, v):
    # Vary the width, value and length of each flowing highlight. Broad,
    # warm reflections are separated by chestnut shadows between the strands.
    x = u + 0.016 * np.sin(6 * pi * u + 4 * v) + 0.015 * np.sin(11 * u - 7 * v)
    bands = (
        np.sin(57 * x + 3 * v)
        + 0.44 * np.cos(156 * x - 3 * v)
        + 0.29 * np.cos(320 * x + v)
    )
    base = 0.76 + 0.078 * bands + 0.14 * np.cos(v * 2 * pi - 0.9)
    stripe = 0.31 * bell(v, 0.32 + 0.11 * np.cos(8 * u), 0.113) + 0.29 * bell(
        v, 0.74 + 0.06 * np.sin(15 * u), 0.09
    )
    flow = fibres(u, v)
    c = flow * mul("fff6ed", base + stripe)
    gleam = bell(np.cos(105 * x + 2 * v), 1.0, 0.1) * stripe * 0.43
    return c + mul("ffb968", gleam + 0.42 * stripe**2)


def make(draw):
    a = Palette(
        "clara_vale",
        2048,
        {
            "complexion": (0, 0, 896, 768),
            "hair": (896, 0, 368, 768),
            "hazel": (1264, 588, 304, 180),
            "strap": (1568, 0, 128, 768),
            "plain": (1696, 0, 64, 64),
            "sleeve": (1696, 64, 352, 704),
            "leather": (1264, 0, 304, 588),
            "wool": (0, 768, 2048, 704),
            "vest": (0, 1472, 1376, 576),
            "pocket": (1376, 1472, 672, 288),
            "belt": (1376, 1760, 672, 160),
            "linen": (1376, 1920, 672, 128),
        },
        draw,
    )
    a.put("complexion", cheek_tone)
    a.put("hazel", hazel)
    a.put("hair", hair)
    a.put(
        "strap", lambda u, v: linen(u, v, "734326"), lambda b, r: b.braid(0.04, 0.92, 6)
    )
    a.put("sleeve", sleeves)
    a.put("leather", leather)
    a.put("pocket", leather, pocket)
    a.put("wool", skirt, skirt_trim)
    a.put("vest", bodice, stitches)
    a.put(
        "belt",
        leather,
        lambda b, r: [
            b.line([(k / 72, y), ((k + 0.55) / 72, y)], "ffb46b", 3)
            for k in range(72)
            for y in (0.16, 0.84)
        ],
    )
    a.put("linen", lambda u, v: linen(u, v, "ffdfaa", 0.44))
    return a
