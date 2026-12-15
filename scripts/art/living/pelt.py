"""Paint for the wool grazer and the nocturnal stalker, in their own UV spaces."""

from paint import Palette, eye, fibres, grain, lay, mottling, mul
from studio import bell, fade, np, pi


def wool(u, v):
    # The curl pattern follows the same stagger as the sculpted locks.
    lat = v * 8
    ring = u * 17 + 0.38 * np.sin(lat * pi) + 0.16 * np.cos(u * 14 * pi + v * 9)
    y = lat - np.rint(lat)
    x = ring - np.rint(ring)
    tone = mottling(u, v, 2)
    surface = np.sin(2 * pi * ring + np.sin(lat * pi)) * 0.023 + 0.028 * grain(u, v)
    c = mul("ffe8bd", 0.958 + tone * 0.062 + surface)
    loop = np.abs(y + 0.26 - 0.98 * x * x + 0.12 * np.sin(6 * x) + 0.054 * tone)
    c = lay(c, "c08244", 0.32 * bell(loop, 0, 0.14) * fade(abs(x), 0.48, 0.16))
    c = lay(c, "ffffd9", 0.47 * bell(loop, 0.17, 0.13) * fade(abs(x), 0.48, 0.24))
    c = lay(c, "bd7841", 0.43 * fade(abs(u - 0.5), 0.33, 0.49))
    return c


def leaf(u, v):
    x = (u - 0.5) * 2
    stripe = x + 0.08 * np.sin(v * pi * 3)
    c = mul("bdd352", 0.86 + 0.09 * mottling(u, v, 4) + 0.04 * grain(u, v))
    c = lay(c, "306044", 0.92 * fade(v, 0.87, 0.01))
    c = lay(c, "edac42", 0.91 * fade(v, 0.77, 0.99))
    veins = np.sin(pi * (v * 7 - 0.86 * abs(stripe)))
    c = lay(c, "f7e779", bell(veins, 0, 0.28) * 0.45 * fade(abs(x), 1, 0.21))
    c = lay(c, "fff5ac", 0.67 * bell(stripe, 0, 0.047))
    c = lay(c, "35643b", 0.57 * fade(abs(x), 0.79, 1))
    return c


def inner_ear(u, v, cat):
    c = mul("626586" if cat else "f39d7c", 0.95 + 0.08 * mottling(u, v, 2))
    shade = 0.69 * fade(v, 0.71, 0.13) + 0.6 * fade(np.abs(u - 0.5), 0.19, 0.49)
    c = lay(c, "14142f" if cat else "7e392c", shade)
    return c * fibres(u, v, True)


def stars(c, u, v):
    # Ochre pinpoints at the tips of pale guard hairs.
    for px, py, r in [
        (0.221, 0.467, 0.014),
        (0.204, 0.416, 0.009),
        (0.169, 0.491, 0.0085),
        (0.182, 0.528, 0.006),
        (0.273, 0.49, 0.004),
        (0.241, 0.539, 0.008),
        (0.189, 0.446, 0.004),
    ]:
        c = lay(
            c,
            "ffcb71",
            0.86
            * fade(
                np.hypot(abs(u - 0.5) - px, (v - py) * 0.66), 0.66 * r, 0.66 * r - 0.002
            ),
        )
    return c


def night(u, v):
    x = abs(u - 0.5)
    grainline = 0.012 * mottling(u, v, 2) + 0.025 * np.sin(v * 15)
    p = x + grainline
    c = mul("242344", 1 + 0.16 * mottling(u, v))
    c = lay(c, "424381", 0.94 * fade(p, 0.33, 0.056))
    c = lay(c, "151530", 0.74 * fade(p, 0.27, 0.405))
    for i in range(8):
        t = 0.15 + 0.095 * i
        w = 0.056 + 0.011 * np.sin(2 * i)
        end = 0.184 + 0.046 * np.cos(i * 1.73)
        curve = (
            v
            - t
            + 0.145 * np.sin((p - 0.06) * 12 + 0.35 * i)
            + 0.02 * mottling(u, v, 2)
        )
        line = fade(abs(curve), w, 0.004) * fade(p, end + 0.10, end - 0.051)
        c = lay(c, "111536", line * 0.94)
        c = lay(
            c,
            "8391d7",
            0.56 * bell(curve, -w * 0.59, 0.008) * fade(p, end + 0.03, end - 0.04),
        )
    c = lay(c, "7b8bcb", 0.49 * fade(p, 0.135, 0.011) * fade(v, 0.22, 0.74))
    return stars(c, u, v) * fibres(u, v, True)


def fur_face(u, v, cat):
    # Front of the head is u=.5. Soft masks surround the chin and the eyes.
    p = abs(u - 0.5) * 2
    grainline = 0.007 * mottling(u, v, 3)
    c = mul(
        "3a417a" if cat else "8c5035",
        0.96 + 0.12 * mottling(u, v, 2) + 0.03 * grain(u, v),
    )
    c = lay(
        c,
        "17182d" if cat else "53291f",
        0.67 * fade(p, 0.33, 0.78) + 0.26 * fade(v, 0.42, 0.12),
    )
    c = lay(
        c,
        "1c1734" if cat else "46201b",
        0.94 * bell(p, 0.177, 0.108) * bell(v, 0.53, 0.134),
    )
    blaze = fade(
        p + grainline,
        0.098 + 0.07 * fade(v, 0.62, 0.87),
        0.039 + 0.04 * fade(v, 0.62, 0.87),
    )
    if cat:
        c = lay(c, "696db6", 0.79 * blaze * fade(v, 0.33, 0.76))
        for k in range(3):
            direction = (
                v - 0.59 - 0.083 * k - 0.21 * np.sin(p * 6 - 0.4 * k) - grainline
            )
            c = lay(c, "121431", 0.84 * bell(direction, 0, 0.043))
            c = lay(c, "818cde", 0.71 * bell(direction, 0.041, 0.015))
        c = lay(
            c,
            "8995da",
            0.76 * bell(v, 0.32 + 0.23 * p + grainline, 0.033) * fade(p, 0.088, 0.21),
        )
        c = lay(c, "bbbde2", 0.65 * fade(v, 0.21, 0.06))
    else:
        c = lay(c, "ffc588", 0.46 * bell(p, 0.26, 0.13) * bell(v, 0.39, 0.128))
        c = lay(c, "ffdf9e", blaze * 0.96 * fade(v, 0.28, 0.76))
        c = lay(c, "c17c48", 0.76 * bell(p, 0.172, 0.068) * bell(v, 0.71, 0.063))
        c = lay(c, "edac68", 0.64 * fade(v + grainline, 0.34, 0.18))
        cream = 0.29 + 0.054 * np.cos(p * 18) - 0.39 * p + 0.015 * mottling(u, v, 4)
        c = lay(c, "ffe0a6", 0.89 * fade(v - cream, 0.051, -0.04) * fade(p, 0.42, 0.21))
    return c * fibres(u, v, True)


def legs(u, v, cat):
    x = abs(u - 0.5)
    if cat:
        c = mul("22223e", 1 + 0.18 * mottling(u, v))
        c = lay(c, "55558f", 0.84 * fade(v, 0.01, 0.86) * fade(x, 0.44, 0.27))
        for i in range(3):
            k = v - (0.42 + i * 0.148) - 0.085 * np.cos(u * 2 * pi + 0.8 * i)
            c = lay(c, "14162e", 0.91 * bell(k, 0, 0.046) * fade(x, 0.08, 0.3))
            c = lay(c, "8287cd", 0.55 * bell(k, 0.051, 0.018) * fade(x, 0.03, 0.3))
        c = lay(
            c,
            "9da7e8",
            0.67
            * bell(v, 0.176 + 0.036 * np.cos(6 * pi * u), 0.019)
            * fade(x, 0.43, 0.31),
        )
    else:
        c = mul("693626", 0.99 + 0.12 * mottling(u, v))
        c = lay(c, "d89a63", 0.88 * fade(v, 0.11, 0.54))
        c = lay(c, "ffe3b5", fade(v + 0.019 * mottling(u, v, 3), 0.46, 0.68))
    return c * fibres(u, v, True)


def brush(u, v):
    c = mul("2c2e55", 0.98 + 0.13 * mottling(u, v))
    c = lay(c, "655aab", 0.83 * fade(v, 0.29, 0.78))
    for i in range(7):
        t = v - 0.13 * i + 0.05 * np.cos(pi * 2 * u)
        c = lay(c, "121934", 0.73 * bell(t, 0, 0.029))
        c = lay(c, "9fafe7", 0.62 * bell(t, 0.032, 0.007))
    c = lay(c, "a4bbf4", 0.91 * fade(v + 0.047 * np.sin(6 * pi * u), 0.82, 0.987))
    return c * fibres(u, v, True)


def make(kind, draw):
    cat = kind == "veilpaw"
    a = Palette(
        kind,
        1024,
        {
            "body": (0, 0, 1024, 380),
            "face": (0, 380, 512, 336),
            "leg": (512, 380, 268, 336),
            "eye": (780, 380, 244, 220),
            "plain": (780, 600, 116, 116),
            "nose": (896, 600, 128, 116),
            "ruff": (0, 716, 280, 308),
            "ear": (280, 716, 212, 308),
            "locks": (492, 716, 234, 308),
            "tail": (726, 716, 298, 308),
        },
        draw,
    )
    a.put("body", night if cat else wool)
    a.put("face", lambda u, v: fur_face(u, v, cat))
    a.put("leg", lambda u, v: legs(u, v, cat))
    a.put("eye", lambda u, v: eye(u, v, kind))
    a.put(
        "nose",
        lambda u, v: mul(
            "ffffff", 0.85 + 0.091 * mottling(u, v, 2) + 0.067 * grain(u, v)
        ),
    )
    a.put("ruff", brush if cat else leaf)
    a.put("ear", lambda u, v: inner_ear(u, v, cat))
    a.put("locks", lambda u, v: fibres(u, v, True))
    a.put("tail", brush if cat else wool)
    return a
