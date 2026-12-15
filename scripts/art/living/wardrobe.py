"""Regional fabric, face and equipment paintings. Each resident type uses one atlas."""

from math import pi

import mender
import numpy as np
import visage
from clara_paint import hair
from paint import Palette, grain, lay, linen, mottling, mul
from studio import bell, fade, mix, rgb

NELL = "nell_alder"
BRAM = "bram_holt"
IRI = "iri_calder"
DELLA = "della_fen"
KATE = "kate_rowan"
GARDEN = "caretaker"
SHOP = "artisan"
RUINS = "salvager"

# Complexion, hair, eye colour. The workers share the same paint under a
# vertex tint so an entire profession can draw from one atlas.
DYES = {
    NELL: ("b96b47", "38212a", "9a4b1e"),
    BRAM: ("f1ad80", "493431", "58412e"),
    IRI: ("edaa74", "292332", "775028"),
    DELLA: ("f8b387", "c24c1e", "638642"),
    KATE: ("e6a171", "8b5835", "54907c"),
}
LOCALS = (
    ("9d5c43", "302433", "63452f"),
    ("f4b58a", "954527", "538382"),
    ("bb7651", "c9b6a5", "766028"),
    ("ffd5ad", "d9913f", "678040"),
    ("e6a878", "342634", "776042"),
    ("7e4838", "211a22", "6c381d"),
)


def dyes(name, style):
    return DYES.get(name, LOCALS[style])


def face(name, u, v):
    base = visage.cheek_tone(u, v)
    a = (u - 0.5) * 2 * pi
    y = 143 + v * 24.1
    x = visage.loft(y, visage.WIDTH) * np.sin(a)
    q = abs(x)
    front = fade(abs(a), 1.54, 1.07)
    skin = DYES.get(name, ("fac19a",))[0]
    # Local contrast for lip pigment, stubble, blush and brow marks.
    c = base * (rgb(skin) / rgb("fac19a"))
    d = y - visage.lip_break(x)

    def paint(col, strength):
        nonlocal c
        c = lay(c, col, front * strength)

    if name in (BRAM, IRI):
        paint(
            "52383b",
            0.27 * fade(y, 150.1, 143.97) * fade(abs(d) + q * 0.21, 0.18, 1.53),
        )
        paint("422a2b", 0.23 * bell(y, 149.12 + 0.13 * q, 0.52) * fade(q, 3.48, 2.13))
        paint("87503a", 0.41 * bell(d, -0.38, 0.43) * fade(q, 3.56, 2.73))
        paint("3d2925", 0.19 * bell(y, 157.41, 1.06) * bell(q, 3.3, 2.5))
        if name == BRAM:
            c = mender.finish(c, x, y, a)
        else:
            paint(
                "42272a",
                (0.16 + 0.17 * grain(u, v))
                * fade(y, 150.8, 145.38)
                * fade(q, 1.4, 2.71),
            )
    elif name in (NELL, DELLA):
        paint("ec6f45", 0.22 * bell(q, 5.32, 2.38) * bell(y, 152.4, 1.43))
        paint("ffdea6", 0.29 * bell(q, 5.03, 1.78) * bell(y, 153.15, 0.52))
        paint("f9a584", 0.54 * bell(d, -0.53, 0.20) * bell(q, 0, 1.94))
        if name == DELLA:
            rng = np.random.default_rng(453)
            for _ in range(76):
                xx = rng.uniform(-6.82, 6.82)
                yy = rng.normal(152.26, 0.52)
                r = rng.uniform(0.048, 0.134)
                mask = (abs(x - xx) < 0.5) & (abs(y - yy) < 0.5)
                c[mask] = lay(
                    c[mask],
                    "95452a",
                    0.65
                    * front[mask]
                    * bell(x[mask], xx, r)
                    * bell(y[mask], yy, 0.78 * r),
                )
    if name == KATE:
        paint("c15339", 0.17 * bell(q, 5.1, 1.85) * bell(y, 152.42, 1.31))
        paint("ffe1b2", 0.21 * bell(q, 5.01, 1.56) * bell(y, 153.07, 0.48))
        paint("723731", 0.23 * bell(q, 3.96, 2.17) * bell(y, 156.57, 0.59))
        paint("7f302b", 0.33 * bell(x, 3.78, 0.3) * bell(y, 148.75, 0.41))
        paint("b64337", 0.31 * bell(q, 1.28, 1.32) * bell(d, 0.19, 0.31))
        paint("ffb594", 0.47 * bell(d, -0.54, 0.15) * bell(x, -0.37, 1.54))
    if name in (BRAM, KATE):
        # The pale line is continued across the brow mesh.
        axis = (-1 if name == BRAM else 1) * (4.84 + 0.22 * (y - 158))
        paint("923f2e", 0.6 * bell(x, axis - 0.085, 0.155) * bell(y, 158.36, 2.14))
        paint("ffdfbf", 0.94 * bell(x, axis, 0.093) * bell(y, 158.36, 1.92))
    return c


def iris(name, u, v):
    x = (u - 0.5) * 5.84
    y = (v - 0.5) * 3.44
    if name == KATE:
        x = x * 0.954 + 0.07
        y = (y - 0.079) * 0.906
    r = np.hypot(x, y)
    a = np.arctan2(y, x)
    c = mul("fff6e1", 0.92 + 0.065 * bell(x, 0, 1.72))
    dye = DYES[name][2] if name in DYES else "9f8051"
    light = (
        0.96
        - 0.42 * y
        + 0.097 * np.sin(a * 33 + 3 * r)
        + 0.084 * np.cos(a * 62 - r * 7)
    )
    ring = mul(dye, light)
    ring = lay(ring, "ffb545", 0.47 * bell(r, 0.875, 0.16))
    ring = lay(ring, "24202a", fade(r, 1.06, 1.34))
    ring = lay(ring, "16151f", fade(r, 0.86, 0.73))
    c = mix(c, ring, fade(r, 1.39, 1.31)[..., None])
    c = lay(c, "332239", 0.48 * fade(y, 0.24, 1.16))
    c = lay(c, "dccdae", 0.37 * bell(r, 1.08, 0.135) * bell(y, -0.9, 0.5))
    for hx, hy, w in [(-0.41, 0.47, 0.253), (-0.76, 0.18, 0.085), (0.51, -0.56, 0.125)]:
        c = lay(c, "fffdeb", fade(np.hypot(x - hx, y - hy), w + 0.032, w - 0.023))
    return c


def hide(u, v):
    n = (
        0.888
        + 0.072 * mottling(u, v, 2)
        + 0.048 * mottling(u, v, 6)
        + 0.065 * grain(u, v)
    )
    worn = np.abs(v * 2 - 1) ** 5
    return lay(mul("f8ece1", n), "fffecd", 0.52 * worn)


def stitching(b, rng):
    # Raised edges on boot cuffs, folded straps, belts and pockets.
    for y in (0.105, 0.895):
        b.line([(0, y), (1, y)], "4d353273", 6)
        for x in np.arange(0.005, 1, 0.027):
            b.line([(x, y), (x + 0.016, y)], "ffeeccac", 2.5)


def hem(name, b, rng):
    # A warp stripe and a separate repeat for each trade.
    for y in (0.047, 0.127, 0.932):
        b.line([(0, y), (1, y)], "160f2d90", 6)
        b.line([(0, y), (1, y)], "ffd777", 2)
    for i in range(16):
        x = (i + 0.5) / 16
        if name in (IRI, RUINS):
            b.line([(x - 0.03, 0.07), (x, 0.104), (x + 0.03, 0.07)], "e9c478", 2)
            b.dot(x, 0.069, 1.85, "ffe29c")
        elif name in (DELLA, GARDEN, NELL):
            b.leaf(x - 0.021, 0.066, 0.036, 0.045, 0.01)
        else:
            b.line(
                [
                    (x - 0.024, 0.085),
                    (x, 0.111),
                    (x + 0.024, 0.085),
                    (x, 0.062),
                    (x - 0.024, 0.085),
                ],
                "ffc974",
                2,
            )
            b.dot(x, 0.085, 1.93, "ffe5a2")
    if name == IRI:
        for x, y in ((0.2, 0.25), (0.8, 0.25), (0.5, 0.54)):
            compass(b, x, y, 0.093)
    if name == KATE:
        for x in (0.18, 0.5, 0.82):
            for k in (0, 0.024):
                b.line(
                    [
                        (x - 0.104 + k, 0.26),
                        (x, 0.375 - 1.2 * k),
                        (x + 0.104 - k, 0.26),
                        (x, 0.146 + 1.16 * k),
                        (x - 0.104 + k, 0.26),
                    ],
                    "f2a749",
                    4,
                )
            b.fill(
                [(x - 0.022, 0.26), (x, 0.318), (x + 0.022, 0.26), (x, 0.198)], "ffbd59"
            )


def compass(b, x, y, r):
    for k in range(8):
        a = k * pi / 4

        def ray(t, s, angle=a):
            return (x + s * r * np.sin(angle + t), y + s * r * np.cos(angle + t))

        tip = ray(0, 0.76 if k % 2 else 1.22)
        b.fill([(x, y), ray(pi / 5, 0.29), tip], "ffdb72")
        b.fill([(x, y), ray(-pi / 5, 0.29), tip], "ae6929")
    b.dot(x, y, 4, "8d4323")


def paper(name, b, rng):
    b.line(
        [
            (0.027, 0.034),
            (0.973, 0.034),
            (0.973, 0.966),
            (0.027, 0.966),
            (0.027, 0.034),
        ],
        "94522c",
        3,
    )
    for x in (0.044, 0.956):
        b.line([(x, 0.047), (x, 0.953)], "ac522c", 1)
    if name == DELLA:
        for x in (0.25, 0.75):
            b.fern(x, 0.27, 0.058 if x < 0.5 else -0.1, 0.53, 6, 0.013)
            for i in range(3):
                b.line(
                    [
                        (x - 0.131, 0.127 + 0.033 * i),
                        (x + 0.124 - 0.022 * i, 0.132 + 0.033 * i),
                    ],
                    "72422d",
                    2.4,
                )
            for k in range(5):
                b.dot(
                    x + 0.078 * np.sin(k * 1.11),
                    0.82 + 0.035 * np.cos(k * 1.11),
                    4.4,
                    "a65341",
                )
    else:
        # Coast, contours, a dotted trail and the surveyor's rose.
        for y in np.arange(0.10, 0.94, 0.13):
            b.line([(0.04, y), (0.96, y)], "76382b49", 1)
        for x in np.arange(0.09, 0.98, 0.103):
            b.line([(x, 0.05), (x, 0.95)], "76382b49", 1)
        for x, y, rx, ry in (
            (0.34, 0.49, 0.235, 0.28),
            (0.69, 0.63, 0.158, 0.191),
            (0.59, 0.239, 0.108, 0.12),
        ):
            for n in range(4):
                t = np.linspace(0, 2 * pi, 90)
                r = (1.17 - n * 0.154) * (
                    1 + 0.106 * np.sin(t * 6) + 0.076 * np.cos(9 * t)
                )
                p = list(zip(x + rx * np.sin(t) * r, y + ry * np.cos(t) * r))
                if n == 1:
                    b.fill(p, "aeae6e80")
                b.line(p, "548479" if n == 0 else "88532b", 2)
        for i in range(25):
            k = i / 24
            b.dot(
                0.145 + k * 0.656,
                0.253 + 0.52 * k + 0.087 * np.sin(k * 4 * pi),
                2.6,
                "ac3724",
            )
        compass(b, 0.832, 0.213, 0.1)


def textile(name):
    return {
        NELL: "ed9a23",
        IRI: "3459a4",
        KATE: "982c37",
        DELLA: "728450",
        GARDEN: "539265",
        RUINS: "b7532d",
        SHOP: "286376",
        BRAM: "99402d",
    }[name]


def make(name, draw):
    # Named portraits have more pixels for the mouth, hair and eye islands.
    regions = {
        "complexion": (0, 0, 896, 768),
        "hair": (896, 0, 384, 768),
        "hazel": (1280, 0, 352, 224),
        "plain": (1632, 0, 128, 96),
        "leather": (1280, 224, 384, 544),
        "belt": (1664, 224, 384, 128),
        "shirt": (1664, 352, 384, 416),
        "weave": (1760, 0, 288, 224),
        "cloth": (0, 768, 896, 704),
        "border": (896, 768, 1152, 768),
        ("ink" if name == KATE else "paper"): (0, 1472, 896, 576),
        "wool": (896, 1536, 1152, 512),
    }
    if name == KATE:
        # The large plain cloth repeat can share room with the ink. Give the
        # wrapped linework nearly twice as many rows within the same atlas.
        regions["cloth"] = (0, 768, 896, 256)
        regions["ink"] = (0, 1024, 896, 1024)
    scale = 1 if name in DYES else 2
    a = Palette(
        name,
        2048 // scale,
        {k: tuple(i // scale for i in r) for k, r in regions.items()},
        draw,
    )
    a.put("complexion", lambda u, v: face(name, u, v))
    a.put("hazel", lambda u, v: iris(name, u, v))
    a.put("hair", hair)
    a.put("leather", hide)
    a.put("belt", hide, stitching)
    a.put("shirt", lambda u, v: linen(u, v, "fff5e5", 0.5))
    a.put(
        "weave",
        lambda u, v: mul(
            "ffe6c3",
            0.9 + 0.087 * np.cos(57 * u) * np.sin(85 * v) + 0.029 * grain(u, v),
        ),
    )
    a.put("cloth", lambda u, v: linen(u, v, "fffcf4", 0.23))
    a.put(
        "border",
        lambda u, v: linen(u, v, textile(name), 0.41),
        lambda b, r: hem(name, b, r),
    )
    if name == KATE:
        import serpent

        a.put("ink", lambda u, v: rgb("ffffff"), serpent.paint)
    else:
        a.put(
            "paper",
            lambda u, v: mul(
                "ffdf9b", 0.94 + 0.052 * mottling(u, v, 4) + 0.04 * grain(u, v)
            ),
            lambda b, r: paper(name, b, r),
        )
    a.put("wool", lambda u, v: linen(u, v, "fff6ea", 0.54))
    return a
