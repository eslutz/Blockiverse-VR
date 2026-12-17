"""Fur, flight feathers, marsh markings, fired clay, nacre and veined stone."""

from math import pi

import numpy as np
from paint import Palette, fibres, grain, lay, mottling, mul
from studio import bell, fade

# Dorsal, flank, belly, accent, shadow, iris, pupil style.
COLORS = {
    "mossback_hare": (
        "527338",
        "af8a57",
        "ffedc7",
        "b1d054",
        "443039",
        "944b24",
        "round",
    ),
    "ironcrest_ibex": (
        "4d5465",
        "8292a5",
        "fce9c3",
        "c29a60",
        "242737",
        "eba739",
        "bar",
    ),
    "brambleback": (
        "754724",
        "c68946",
        "ffe4b3",
        "e0ae4b",
        "482634",
        "733417",
        "round",
    ),
    "sunpelt": ("cc793b", "eab760", "fff5db", "905838", "5b3440", "318081", "slit"),
    "frostpad": ("a3c6ca", "e8f6f5", "fffbf1", "8cabbe", "48556f", "3a708e", "bar"),
    "gloam_snail": (
        "887ba9",
        "bd9cbd",
        "ffdcdb",
        "f8e7ed",
        "593579",
        "ebc151",
        "round",
    ),
    "ribbonfin": ("09565c", "37c8a7", "ffde97", "f06a37", "0f3043", "f3a643", "round"),
    "glass_minnow": (
        "569ebb",
        "aae6df",
        "fffde7",
        "efa659",
        "284e68",
        "165b99",
        "round",
    ),
    "siltback_terrapin": (
        "5a5730",
        "859344",
        "d6ce71",
        "9f6c44",
        "35402d",
        "f1af36",
        "bar",
    ),
    "saltfan_shrimp": (
        "973435",
        "de6947",
        "ffc079",
        "ff9e51",
        "651f3a",
        "ffe349",
        "round",
    ),
    "duskfin": ("172741", "313454", "84659b", "a3fff6", "13172a", "8dfff3", "round"),
    "kelpback_ray": (
        "434f2c",
        "83913f",
        "faeac6",
        "c9c85d",
        "303932",
        "d69234",
        "slit",
    ),
    "windcrest": ("8c4a2a", "d28939", "ffe5b3", "f26f27", "432534", "694732", "round"),
    "reedwing": ("11604b", "25a271", "fce146", "eeb346", "122b44", "5ff7c6", "round"),
    "quartzwing_moth": (
        "b69c75",
        "efd9ad",
        "fffce8",
        "b0e9ed",
        "76535e",
        "69b9c9",
        "round",
    ),
    "lantern_swift": (
        "151e3d",
        "283761",
        "f6a433",
        "ed6d2f",
        "141724",
        "b26728",
        "round",
    ),
    "snowkite": ("bacede", "f0f4f7", "fefbf0", "f0af31", "182339", "9d5420", "round"),
    "shadehorn": ("141522", "45495a", "898795", "ee702e", "141021", "ffad41", "slit"),
    "rootlurker": ("344832", "535d37", "9d894a", "d3dc60", "232033", "f6cd49", "slit"),
    "slate_rattler": (
        "202534",
        "4d5068",
        "736889",
        "f29241",
        "1a1526",
        "ff9229",
        "slit",
    ),
    "siltmaw": ("162d38", "285965", "83af88", "ec7946", "0f2031", "ffff81", "bar"),
    "rime_prowler": (
        "919eb4",
        "d4e1ee",
        "fffbee",
        "8edbe9",
        "20243a",
        "39e4ff",
        "slit",
    ),
    "rift_skimmer": (
        "12192a",
        "343451",
        "c56543",
        "f29449",
        "0d1424",
        "ff7e55",
        "slit",
    ),
    "saltclaw": ("9d4426", "da812c", "ffbd6c", "ffdb74", "642733", "83fff2", "slit"),
    "sailbill": ("105672", "13acac", "fff0cb", "ff933d", "153655", "f6ab42", "round"),
    "siftfoot": ("9b4b36", "e89448", "ffebbd", "ffbf73", "613431", "955329", "round"),
    "chimehorn": ("7587a0", "ccdedc", "fff6db", "e6c275", "33415d", "5cc3c8", "bar"),
    "reedcaller": ("123749", "2f9685", "c8cc80", "ff7542", "182742", "fdda58", "bar"),
    "dunewheel": ("57303c", "b35232", "f2a843", "ffc054", "3e2430", "ffae24", "slit"),
    "hollowbell": ("4e6e96", "a0d3d6", "ffe9ba", "71fff0", "28304d", "a3fff5", "slit"),
    "vaultback": ("262336", "545571", "77869d", "63e1fa", "1d1b26", "55fbff", "slit"),
}


def iris(u, v, kind):
    *_, color, style = COLORS[kind]
    x, y = 2 * u - 1, 2 * v - 1
    a = np.arctan2(y, x)
    radius = np.hypot(x, y)
    c = mul(
        color,
        (1 + 0.15 * np.cos(47 * a + radius * 5) + 0.09 * np.cos(27 * a - radius * 6))
        * (1.25 - 0.5 * y),
    )
    c = lay(c, "fff9a7", bell(radius, 0.63, 0.086) * 0.37)
    c = lay(c, "211b2b", fade(radius, 0.82, 1))
    pupil = (
        np.hypot(x, y) / 0.68
        if style == "round"
        else np.hypot(x / 0.73, y / 0.29)
        if style == "bar"
        else np.hypot(x / 0.19, y / 0.87)
    )
    c = lay(c, "131225", fade(pupil, 1.05, 0.9))
    c = lay(c, "727899", bell(y, 0.46, 0.21) * 0.23)
    for cx, cy, r in [(-0.28, 0.38, 0.18), (-0.06, 0.52, 0.055), (0.29, -0.39, 0.074)]:
        c = lay(c, "fffdf2", fade(np.hypot(x - cx, y - cy), r, r * 0.84))
    return c


def marble(u, v):
    x = pi * u * 2
    line = np.sin(x * 3 + 14 * v + np.cos(3 * x - 5 * v) * 1.4 + 0.44 * mottling(u, v))
    light = (
        0.88 + 0.12 * mottling(u, v) + 0.06 * mottling(u, v, 5) + 0.031 * grain(u, v)
    )
    return lay(
        mul("f1f8ff", light - 0.22 * bell(line, 0.52, 0.07)),
        "ffffff",
        bell(line, 0.67, 0.04) * 0.54,
    )


def scales(u, v):
    x = 2 * pi * u
    edge = (np.cos(15 * x) * 0.21 + v * 11) % 1
    return mul(
        "fff9ec",
        0.94
        + 0.048 * np.cos(15 * x)
        + 0.041 * mottling(u, v)
        + 0.031 * grain(u, v)
        - 0.19 * bell(edge, 0.14, 0.096),
    )


def coat(name, u, v):
    dorsal, base, cream, accent, dark, *_ = COLORS[name]
    height = np.cos(u * 2 * pi - pi)
    w = height + 0.054 * mottling(u, v) + 0.038 * np.cos(20 * v)
    c = mul(base, 0.97 + 0.08 * mottling(u, v))
    c = lay(c, dorsal, fade(w, 0, 1) ** 2)
    c = lay(c, cream, fade(w, -0.33, -0.54))
    if name == "ribbonfin":
        for pos in (0.22, 0.45, 0.68):
            c = lay(c, dark, fade(abs(v - pos - 0.05 * w), 0.053, 0.029))
        return c * scales(u, v)
    if name in ("glass_minnow", "duskfin"):
        if name == "glass_minnow":
            c = lay(c, "e4ffff", fade(abs(w - 0.064), 0.37, 0.05))
            c = lay(c, "ffdfb3", bell(w, 0.33, 0.04) * 0.72)
        else:
            c = lay(c, accent, fade(w, 0.89, 0.96))
        return c * scales(u, v)
    if name in (
        "mossback_hare",
        "frostpad",
        "brambleback",
        "siltback_terrapin",
        "siltmaw",
        "rootlurker",
        "rime_prowler",
    ):
        spots = mottling(u, v, 1.7) + 0.14 * np.cos(v * 38 + np.cos(u * 44))
        c = lay(c, dorsal, fade(spots, 0.05, 0.58) * fade(w, -0.49, 0.66))
        c = lay(c, accent, fade(spots, 0.35, 0.81) * fade(w, -0.38, 0.91) * 0.61)
    if name in ("shadehorn", "ironcrest_ibex"):
        c = lay(c, dark, fade(w, 0.63, 0.92))
        c = lay(c, cream, bell(w + 0.36 * v, -0.14, 0.083) * 0.65)
    if name in ("gloam_snail", "slate_rattler", "quartzwing_moth"):
        return c * marble(u, v)
    if name in (
        "saltfan_shrimp",
        "saltclaw",
        "kelpback_ray",
        "siltback_terrapin",
        "siltmaw",
        "reedwing",
    ):
        return c * scales(u, v)
    if name == "sailbill":
        c = lay(c, "12385b", fade(v, 0.49, 0.56) * fade(v, 0.69, 0.6))
        c = lay(c, "ffde86", bell(v, 0.575 + 0.035 * w, 0.015))
        c = lay(c, "fff4cd", fade(v, 0.65, 0.81) * fade(w, 0.17, -0.52))
        return c * scales(u, v)
    if name == "siftfoot":
        c = lay(c, cream, fade(v, 0.77, 0.94) * fade(w, 0.77, 0.2))
        for i in range(8):
            trail = 0.43 + 0.09 * np.cos(v * 8 + i * 0.42)
            c = lay(
                c, "fff0bd", bell(v, 0.19 + 0.048 * i, 0.018) * bell(w, trail, 0.092)
            )
    if name == "chimehorn":
        c = lay(c, "455a75", fade(v, 0.57, 0.93) * bell(w, 0, 0.44))
        c = lay(c, "ffeab8", bell(v + 0.12 * w, 0.71, 0.036) * fade(w, -0.23, 0.26))
    if name == "reedcaller":
        for side in [-1, 1]:
            for i in range(3):
                line = 0.5 + side * (0.063 + i * 0.061 + 0.023 * np.sin(9 * v + i))
                d = np.hypot((u - line) * 5, (v * 8 + i * 0.3) % 1 - 0.5)
                c = lay(c, dark, fade(d, 0.27, 0.22))
                c = lay(c, accent if i == 1 else "8edc8b", fade(d, 0.17, 0.108))
        return c * scales(u, v)
    if name in ("dunewheel", "vaultback", "hollowbell"):
        return c * marble(u, v)
    return c * fibres(u, v, True)


def face(name, u, v):
    dorsal, base, cream, accent, dark, *_ = COLORS[name]
    x = abs(u - 0.5) * 4
    h = v + 0.012 * mottling(u, v)
    c = mul(base, 0.99 + 0.07 * mottling(u, v))
    c = lay(c, dorsal, fade(h, 0.57, 0.91) * 0.83)
    c = lay(c, cream, fade(h, 0.42 - 0.18 * x, 0.28 - 0.18 * x))
    if name == "sailbill":
        c = lay(
            c, cream, fade(h, 0.59, 0.44) * fade(h, 0.27, 0.38) * fade(x, 1.64, 0.89)
        )
        c = lay(
            c, dark, fade(h, 0.46, 0.52) * fade(h, 0.68 + 0.073 * x, 0.59 + 0.1 * x)
        )
        c = lay(c, "afffcf", bell(h - 0.09 * x, 0.675, 0.027))
    if name == "siftfoot":
        c = lay(c, "66342a", bell(x, 0.58, 0.25) * bell(h, 0.57, 0.23) * 0.87)
        c = lay(
            c,
            "ffd783",
            bell(h, 0.794 - 0.17 * abs(x - 0.53), 0.05) * fade(x, 1.03, 0.75),
        )
        c = lay(c, "fff3c3", fade(x, 0.17 - 0.086 * h, 0.03) * fade(v, 0.86, 0.55))
    if name in (
        "mossback_hare",
        "sunpelt",
        "ironcrest_ibex",
        "frostpad",
        "rime_prowler",
        "shadehorn",
    ):
        c = lay(c, dark, bell(x, 0.54, 0.32) * bell(h, 0.55, 0.21) * 0.75)
        c = lay(
            c, cream, bell(h, 0.734 - 0.23 * abs(x - 0.47), 0.055) * fade(x, 1.1, 0.74)
        )
        c = lay(c, cream, fade(x, 0.22, 0.06) * fade(h, 0.82, 0.58) * 0.8)
    if name == "chimehorn":
        c = lay(
            c, "384666", fade(x, 0.05, 0.34) * bell(x, 0.6, 0.42) * fade(h, 0.88, 0.64)
        )
        c = lay(c, "f6e9c6", bell(x, 0, 0.176))
        c = lay(c, "88d7d2", bell(h, 0.655 + 0.08 * x, 0.04) * bell(x, 0.62, 0.31))
    if name == "reedcaller":
        c = lay(c, dark, fade(h, 0.4, 0.52) * fade(h, 0.83, 0.65) * fade(x, 0.16, 0.52))
        c = lay(c, accent, bell(h, 0.48 + 0.07 * x, 0.02))
        return c * scales(u, v)
    if name == "dunewheel":
        c = lay(c, dark, fade(x, 0.031, 0.24) * bell(h, 0.61, 0.2))
        c = lay(c, accent, bell(x, 0.035, 0.074) * fade(h, 0.4, 0.63))
        return c * marble(u, v)
    if name in ("vaultback", "hollowbell"):
        return c * marble(u, v)
    return c * fibres(u, v, True)


def plume(u, v):
    x = 2 * u - 1
    a = v - 0.18 * abs(x) + 0.026 * np.sin(9 * v)
    shaft = 0.35 * bell(x, 0, 0.055) * (1 - v)
    fine = 0.063 * np.sin(359 * a) + 0.035 * np.sin(273 * a + np.cos(310 * a))
    return mul(
        "fffaf1",
        0.84 + fine + 0.079 * np.cos(4 * x) + shaft + 0.11 * v + 0.026 * grain(u, v),
    )


def band(u, v, name):
    # The raised border and the softer echo follow the UV seam around the shell.
    _, base, cream, accent, dark, *_ = COLORS[name]
    x = np.abs((u * 12) % 1 - 0.5) * 2
    d = np.abs(v - 0.51)
    c = mul(base, 0.65 + 0.2 * np.cos(2 * pi * x) + 0.18 * mottling(u, v))
    c = lay(c, dark, fade(d, 0.29, 0.48))
    c = lay(c, accent, bell(d, 0.372, 0.026) + bell(d, 0.425, 0.012))
    c = lay(c, accent, bell(d, 0.23 * (1 - x), 0.033))
    c = lay(c, cream, fade(x * 0.38 + d, 0.12, 0.08))
    return c


def make(name, draw):
    atlas = Palette(
        name,
        1024,
        {
            "body": (0, 0, 512, 512),
            "face": (512, 0, 512, 368),
            "eye": (512, 368, 144, 144),
            "band": (656, 368, 368, 144),
            "plume": (0, 512, 224, 512),
            "fuzz": (224, 512, 288, 384),
            "stone": (512, 512, 320, 320),
            "scales": (832, 512, 192, 320),
            "grain": (512, 832, 512, 192),
            "plain": (224, 896, 128, 128),
            "inside": (352, 896, 160, 128),
        },
        draw,
    )
    atlas.put("body", lambda u, v: coat(name, u, v))
    atlas.put("face", lambda u, v: face(name, u, v))
    atlas.put("eye", lambda u, v: iris(u, v, name))
    atlas.put("band", lambda u, v: band(u, v, name))
    atlas.put("plume", plume)
    atlas.put("fuzz", lambda u, v: fibres(u, v, True))

    def slate(u, v):
        vein = np.abs(np.sin(u * 9 * pi + v * 5 + mottling(u, v, 0.8) * 0.88))
        rock = mul(
            "f7faff", 0.91 + 0.21 * mottling(u, v, 0.8) + 0.08 * mottling(u, v, 3)
        )
        rock = lay(rock, "363566", fade(vein, 0.19, 0.02) * 0.86)
        return lay(rock, "8ffafa", fade(vein, 0.06, 0.021) * fade(v, 0.31, 0.72))

    atlas.put("stone", slate if name == "vaultback" else marble)
    atlas.put("scales", scales)
    atlas.put(
        "grain",
        lambda u, v: mul(
            "fff8e4",
            0.9
            + 0.072 * np.cos(24 * pi * v + np.cos(u * 13))
            + 0.11 * mottling(u, v)
            + 0.03 * grain(u, v),
        ),
    )
    atlas.put(
        "inside",
        lambda u, v: lay(
            mul("ac4944", 0.96 + 0.14 * mottling(u, v)),
            "ffc19d",
            bell(u, 0.5, 0.3) * bell(v, 0.55, 0.58),
        ),
    )
    return atlas
