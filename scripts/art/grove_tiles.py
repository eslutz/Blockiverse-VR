"""Original 32 px Grove artwork. See generate-art-assets.py --grove-only."""

import math

GROVE_TILES = frozenset(
    {
        "glowwick",
        "lumen_lamp",
        "spark_flare",
        "campfire",
        "snowpack",
        "snow_block",
        "snowcap_turf",
        "work_plank",
        "wooden_stairs",
        "build_table",
        "prep_board",
        "storage_crate",
        "tool_rack",
        "mend_bench",
        "pantry_jar",
        "reed_basket",
        "freshwater",
        "freshwater_flow",
        "brine",
        "brine_flow",
        "emberflow",
        "emberflow_flow",
    }
)


def liquid(name, x, y):
    """Periodic brushwork. Offsets and frequencies all close at the tile edge."""
    flowing = name.endswith("_flow")
    u, v = (x + 0.5) * math.tau / 32, (y + 0.5) * math.tau / 32
    if flowing:
        u, v = v, -u  # direction of the source-art waterfall variant
    if name.startswith("emberflow"):
        # A hot current splits around rafts of cooling crust. Uneven,
        # rounded, curling edges avoid a regular grid of stone cracks.
        a = u + 0.39 * math.sin(2 * v + 0.9) + 0.12 * math.cos(3 * v - u)
        b = v + 0.46 * math.cos(u + 0.6) + 0.20 * math.sin(2 * u + v)
        heat = (
            0.65 * math.sin(2 * b)
            + 0.45 * math.sin(a - 2 * b)
            + 0.44 * math.cos(3 * a + b)
            + 0.26 * math.sin(2 * a + 3 * b)
            + 0.16 * math.cos(5 * b + 4 * a)
            + 0.11 * math.sin(5 * a - b)
        )
        line = abs(heat + 0.10 * math.sin(3 * a))
        if flowing:
            line *= 0.85
        if line < 0.105:
            return "ffda66" if math.sin(3 * b - a) > -0.15 else "ffab36"
        if line < 0.26:
            return "ff9526"
        if line < 0.48:
            return "f55d16"
        if line < 0.68:
            return "cc3719"
        if line < 0.81:
            return "932522"
        return "632330" if line < 1.12 else "3a2531"

    # Broken, long reflections, with compact pale tips rather than noisy
    # white flecks. The saltwater has a longer swell and cooler green shelf.
    salt = name.startswith("brine")
    bias = 1.1 if salt else 0.0
    bend = 0.28 * math.sin(u + bias) + 0.10 * math.cos(2 * u + v) + 0.06 * math.sin(4 * u - v)
    swell = v + bend
    weight = (
        0.52 * math.sin(2 * swell + bias)
        + 0.34 * math.cos(u - swell)
        + 0.24 * math.sin(3 * u + swell)
        + 0.10 * math.sin(4 * swell - 2 * u)
    )
    peak = math.cos((4 if salt else 5) * swell + 0.5 * math.sin(u + 2 * v))
    gaps = math.sin(2 * u + v) + 0.3 * math.cos(5 * u + v)
    palette = (
        ("146172", "196e7c", "217e88", "298f94", "3ba6a5", "6dc7ba", "b3e3cf")
        if salt
        else ("216397", "286fa7", "2c80b4", "368fc0", "42a2ce", "74c4e6", "b3e5f4")
    )
    step = int(2.55 + weight * 2.05 + (0.42 if flowing else 0))
    if peak > 0.67 and gaps > -0.55:
        step += 1
    if peak > 0.92 and gaps > 0.18:
        step = 6 if gaps > 0.91 else 5
    return palette[max(0, min(step, 6))]


def grain(x, y, seed):
    """Hash for one pixel. It repeats every 32 pixels, so the tile has no seams."""
    n = ((x % 32) * 374761393 + (y % 32) * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return n ^ (n >> 16)


def cover(x, y, cells, seed):
    """Smooth 0 to 1 noise with the given number of cells across, wrapped at the edges."""
    fx, fy = x * cells / 32, y * cells / 32
    ix, iy = int(fx), int(fy)
    u, v = fx - ix, fy - iy
    u, v = u * u * (3 - 2 * u), v * v * (3 - 2 * v)
    a, b, c, d = (grain((ix + i) % cells, (iy + j) % cells, seed) % 1000 / 999 for j in (0, 1) for i in (0, 1))
    return (a * (1 - u) + b * u) * (1 - v) + (c * (1 - u) + d * u) * v


def snow(name, x, y):
    """Snow seen from above, so no edge may look like the top. The block sides have their own tile."""
    step = int((cover(x, y, 8, 71) * 0.6 + grain(x, y, 71) % 100 / 100 * 0.4) * 4)
    if name == "snow_block":
        if x in (0, 31) or y in (0, 31):
            return "c3d7df"
        return ("cfe0e8", "dce9ef", "e7f1f5", "f2f8fa")[min(3, step)]
    # Snowcap turf: grass tips show where the snow is thin.
    depth = cover(x, y, 5, 53) * 0.6 + cover(x, y, 10, 59) * 0.4
    if depth < 0.37 and grain(x, y // 2, 61) % 100 < 72:
        blade = grain(x, y // 2, 11) % 100 / 100 * 0.55 + cover(x, y, 8, 12) * 0.45
        return ("56756d", "638379", "719286", "82a294", "98b5a7")[min(4, int(blade * 5))]
    if depth < 0.43:
        return "bdd1ce"
    if grain(x, y, 67) % 100 < 2:
        return "82a294"
    return ("cfdfe0", "dde9e9", "e8f1f0", "f3f8f7")[min(3, step)]


def paint(name, x, y):
    u, v = x - 15.5, y - 15.5
    r = math.hypot(u, v)
    noise = (x * 71 + y * 39 + x * y * 13) % 13 - 6
    if name.startswith(("freshwater", "brine", "emberflow")):
        c = liquid(name, x, y)
        noise = noise // 3
    elif name in ("snow_block", "snowcap_turf"):
        c, noise = snow(name, x, y), 0
    elif name == "snowpack":
        c = "d5e6ee" if (x + int(3 * math.sin(y * 0.4))) % 16 < 3 and y % 11 < 3 else "eef6fa"
        if (x * 39 + y * 73) % 89 == 0:
            c = "ffffff"
    elif name == "campfire":
        # Charred basalt courses and a bed of coals. Fire itself is animated separately.
        c = "292431"
        if y < 6 or y > 25 or x < 5 or x > 26:
            if (x + 9 * (y // 5)) % 11 and y % 5:
                c = ("55515a", "77717a", "494854")[(x // 8 + y // 5) % 3]
        elif (x * 3 + y * 7 + x * y) % 11 < 5:
            c = ("ee782c", "b23c20", "743328", "ffb946")[(x // 3 + y // 2) % 4]
    elif name == "glowwick":
        # Top twelve rows are a plan view of the burning pitch, with a
        # central 12 x 12 crop. The lower twenty wrap around the four walls.
        if y < 12:
            radius = math.hypot(x - 15.5, y - 5.5) + noise * 0.105
            c = (
                "fff6bd"
                if radius < 2.2
                else "ffd15e"
                if radius < 3.5
                else "ff912d"
                if radius < 4.6
                else "c74a21"
                if radius < 5.6
                else "78342a"
                if radius < 6.4
                else "392021"
            )
            if (x, y) in {(14, 4), (16, 7), (17, 5), (12, 7), (19, 3)}:
                c = "a84120"
        else:
            grade = y - 12 + int(math.sin(x * 1.8)) + (x * 7 + y) % 3
            c = (
                "ffdb72"
                if grade < 4
                else "ff9930"
                if grade < 7
                else "df5e1f"
                if grade < 10
                else "9a391c"
                if grade < 12
                else "572724"
            )
            if y > 20 and x % 5 == 0:
                c = "341d22"
            winding = (y + (x * 8 + 4) // 32) % 8
            if winding < 3 and y > 19:
                c = ("572825", "e39a50", "9c4f2d")[winding]
    elif name == "pantry_jar":
        # Honey glaze, a geometric teal slip band and a bright shoulder.
        c = (
            "864134"
            if y > 28
            else "b8603e"
            if y > 23
            else "dd8752"
            if y > 10
            else "e49a62"
            if y > 4
            else "ae543a"
        )
        if y in (1, 8, 9, 22, 27):
            c = "6c3431"
        if y in (3, 7, 10, 21, 26):
            c = "ffd790"
        if 11 <= y <= 20:
            d = abs((x % 16) - 7.5) + abs(v) * 1.4
            c = "21616a" if d > 6 else "ffcf85" if d > 3 else "338987"
        if x in (4, 5, 6) and y in (5, 6, 12, 13, 14, 23):
            c = "ffe3ae"
    elif name == "reed_basket":
        # Alternating warp and weft. The brightest strand traces the turned lip.
        row, col = y // 4, x // 4
        u1, v1 = (x % 4, y % 4) if (row + col) % 2 else (y % 4, x % 4)
        c = ("83502d", "ebba68", "ce9144", "a56632")[u1] if v1 else "985d32"
        if y < 4 or y > 28:
            c = ("72412a", "b8773c", "ffcf7b", "d99d4f")[(x + y) % 4]
    elif name in ("lumen_lamp", "spark_flare"):
        edge = max(abs(u), abs(v))
        c = "262638" if edge > 14 else "395260"
        if edge < 12:
            d = abs(u) + abs(v) if name == "spark_flare" else max(abs(u) * 1.22, abs(v))
            c = "193440"
            if d < 11:
                c = "31868e" if d > 8 else "57b6be" if d > 5 else "a7e3d5"
            if name == "spark_flare":
                c = "f8bb5d" if d < 6 else "d95b33" if d < 10 else "521f37"
        if abs(u) > 11 and abs(v) > 11 and edge < 14:
            c = "d09552"
        if y in (3, 28) or x in (9, 22):
            c = "332d36"
    elif name in ("build_table", "prep_board", "work_plank", "wooden_stairs", "storage_crate", "tool_rack", "mend_bench"):
        line = (x + 11 * (y // 8)) % 24
        c = (
            "563225"
            if y % 8 == 0 or line == 0
            else "ce9157"
            if y % 8 == 1
            else ("985631", "a7683a", "b67541", "a36133")[y // 8]
        )
        if y % 8 in (3, 6) and (line + y) % 11 < 6:
            c = "87502d"
        if name == "wooden_stairs":
            if y % 8 == 4 and x in (3, 28):
                c = "573526"
            if y % 8 == 1:
                c = "dcaa69"
        elif name != "work_plank":
            if min(x, y, 31 - x, 31 - y) < 3:
                c = "392d2a" if min(x, y, 31 - x, 31 - y) == 0 else "67422a"
            if abs(u) > 12 and abs(v) > 12:
                c = "48505a" if (x + y) % 4 else "b0aba0"
        if name == "storage_crate" and abs(abs(u) - abs(v)) < 2:
            c = "d59855"
        if name == "build_table" and 5 <= x <= 26 and 5 <= y <= 26:
            c = "dbac69" if (x - 5) % 7 == 0 or (y - 5) % 7 == 0 else "774231"
        if name == "prep_board" and 5 < x < 26 and 5 < y < 26:
            c = "d3a365" if (x + y) % 13 else "ae7646"
        if name == "tool_rack" and 6 <= y <= 25:
            if x % 7 in (0, 1):
                c = "402625"
            if y < 11 and (x + 2) % 7 < 5:
                c = "a4b5bd"
        if name == "mend_bench" and (abs(v) < 2 or abs(u) < 2) and r < 9:
            c = "f2c69a"
    else:
        raise ValueError(name)
    return tuple(min(255, max(0, int(c[k : k + 2], 16) + noise)) for k in (0, 2, 4)) + (255,)
