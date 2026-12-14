"""Procedural equipped-tool UV chart and material swatches. No concept images in the game atlas."""

import math
from dataclasses import dataclass
from functools import cache, lru_cache

ATLAS_SIZE = 512


@dataclass(frozen=True)
class Chart:
    x: int
    y: int
    width: int
    height: int
    pad: int

    def uv(self, u, v):
        # Texel centers. Pixel generation extends the edge colors through the
        # gutters so the lower mip levels never sample an adjacent motif up close.
        x = self.x + self.pad + 0.5 + u * (self.width - 2 * self.pad - 1)
        y = self.y + self.pad + 0.5 + (1 - v) * (self.height - 2 * self.pad - 1)
        return x / ATLAS_SIZE, 1 - y / ATLAS_SIZE


# Each extrusion owns three islands: a continuous side strip, heel, and toe.
# The two small strips under the striking faces are the tiller's individual tines.
CHARTS = {
    "head": (Chart(0, 0, 256, 256, 12), Chart(256, 0, 128, 128, 10), Chart(384, 0, 128, 128, 10)),
}
for i, part in enumerate(("left", "right")):
    x = 256 + 128 * i
    CHARTS[part] = (Chart(x, 128, 64, 128, 7), Chart(x + 64, 128, 64, 64, 7), Chart(x + 64, 192, 64, 64, 7))
for i, part in enumerate(("shaft", "grip", "foot", "collar")):
    x = 128 * i
    CHARTS[part] = (Chart(x, 256, 128, 192, 9), Chart(x, 448, 64, 64, 7), Chart(x + 64, 448, 64, 64, 7))


@dataclass(frozen=True)
class Finish:
    body: str
    edge: str
    inlay: str
    grip: str
    timber: str


FINISHES = {
    "reedwood": Finish("bc733b", "f2ba6c", "ffdc91", "496640", "a26838"),
    "flint": Finish("667185", "b1c3cc", "e5ad63", "356962", "ad693b"),
    "rosycopper": Finish("c86349", "ffb48a", "ffce80", "774334", "a66540"),
    "bronze": Finish("ba7332", "f5be66", "ffe399", "38685f", "925231"),
    "ironroot": Finish("7f8a91", "d2dedd", "cf8e50", "744c3e", "8b5431"),
    "deepsteel": Finish("394d6c", "8baeca", "80dbde", "26384c", "794933"),
    "starforged": Finish("635283", "a0c1ea", "ffce68", "3d345d", "683e34"),
}


@cache
def rgb(hex_color):
    return tuple(bytes.fromhex(hex_color))


def shade(base, gain):
    r, g, b = rgb(base)
    return min(255, round(r * gain)), min(255, round(g * gain)), min(255, round(b * gain))


def grain(u, v):
    # Long split fibers, with the cut rings on the caps calculated separately.
    lane = (u * 13 + 0.31 * math.sin(12 * v + u * math.tau) + 0.11 * math.sin(19 * v)) % 1
    if lane < 0.105:
        return 0.73
    if lane < 0.22:
        return 1.15
    return 0.93 + 0.1 * lane


def cut(x, y, seed):
    radius = math.hypot(x + 0.14, y - 0.07) + 0.026 * math.sin(y * 10 + x * 2 + seed)
    return 0.72 if (radius * 5.4) % 1 < 0.20 else 0.97 + 0.09 * math.sin(radius * 27)


def cap(part, end, tier, family, finish, u, v):
    # A plan view of the chamfered end, never the unwrapped side material.
    x, y = 2 * u - 1, 2 * v - 1
    a, b = abs(x), abs(y)
    r = max(a, b, (a + b) / 1.64)
    if part == "shaft":
        return shade(finish.timber, cut(x, y, end))
    if part in ("foot", "collar", "grip"):
        if r < 0.62:
            return shade(finish.timber, cut(x, y, end))
        return shade(finish.grip if part == "grip" else finish.inlay, 1.07 if r > 0.84 else 0.68)

    if family == "mallet":
        # Narrow polished bevel, recessed witness line, worn striking plate.
        if r > 0.86:
            return shade(finish.edge, 1.02 - 0.13 * y)
        if r > 0.79:
            return shade(finish.body, 0.55)
        if tier == "reedwood":
            return shade(finish.body, cut(x, y, end) + 0.1)
        n = (int((x + 1) * 17) * 43 + int((1 + y) * 19) * 61 + end * 13) % 23
        wear = 1 if n > 1 else 0.78
        return shade(finish.body, wear * (1.21 + 0.09 * math.sin((x * 9 + y * 4) * 2) - 0.12 * r))
    if tier == "reedwood":
        return shade(finish.edge, cut(x, y, end))
    return shade(finish.edge if end == 2 or r > 0.79 else finish.body, 1.02 - 0.11 * y + 0.03 * x)


def head(part, tier, family, finish, u, v):
    # The wide faces of a chamfered cross-section occupy the first ~72%
    # of each quarter of the perimeter. Preserve a thin bright arris.
    edge = (u * 4) % 1
    bevel = edge > 0.71
    on_ridge = 0.69 < edge < 0.74 or edge > 0.97
    rough = 0.055 * math.sin(int(u * 21) * 6.7 + int(v * 35 - u * 8) * 3.8)
    if tier == "flint":
        rough += 0.12 * math.sin(int(u * 12 + v * 6) * 1.8 + int(v * 14 - u * 5) * 2.7)
    elif tier == "reedwood":
        rough += grain(u, v) - 0.93
    else:
        rough += 0.055 * math.cos(math.floor(31 * u + 8 * v) * 2.3)
    gain = 1 + rough + (0.2 if bevel else 0)

    if part != "head":
        return shade(finish.edge if v < 0.18 or on_ridge else finish.body, gain)
    if family == "mallet":
        d = min(v, 1 - v)
        if d < 0.104:
            return shade(finish.edge, 0.84 + 0.18 * bevel + rough)
        if d < 0.183:
            return shade(finish.inlay if 0.125 < d < 0.158 else finish.body, 1.0 if 0.125 < d < 0.158 else 0.57)
        # A collar lines up with the shaft socket. Pin both broad cheeks.
        socket = abs(v - 0.526)
        if socket < 0.103:
            pin = math.hypot(((u + 0.16) % 0.5 - 0.25) * 1.85, socket)
            if pin < 0.051:
                return shade(finish.inlay, 1.12 if pin < 0.036 else 0.51)
            if socket > 0.081:
                return shade(finish.inlay, 0.89)
            return shade(finish.body, 0.70 + 0.14 * bevel)
    elif family == "pickaxe":
        if v < 0.066 or v > 0.894:
            return shade(finish.edge, 0.91 + rough)
        d = abs(v - 0.40)
        if d < 0.095:
            return shade(finish.inlay, 0.96) if d > 0.066 else shade(finish.body, 0.61)
    elif family == "tiller":
        if min(v, 1 - v) < 0.105 or 0.071 < abs(v - 0.365) < 0.115:
            return shade(finish.inlay, 0.97)
    else:
        # A ground edge on the working side, with the spine left dark.
        if family == "axe":
            sharpened = v > 0.86 - 0.06 * math.cos(math.tau * u * 2)
        elif family == "spade":
            sharpened = v > 0.82 - 0.11 * math.cos(math.tau * (u - 0.34) * 2)
        else:
            sharpened = 0.5 < u < 0.69 if family == "knife" else 0.70 < u < 0.975
            sharpened = sharpened or v > 0.92
        if sharpened:
            return shade(finish.edge, 0.98 + rough * 0.7)
        if v < 0.095:
            return shade(finish.inlay if v > 0.064 else finish.body, 0.9 if v > 0.064 else 0.54)
    if on_ridge:
        return shade(finish.edge, 0.94)
    return shade(finish.body, gain)


def sample(part, end, tier, family, u, v):
    finish = FINISHES[tier]
    if end:
        return cap(part, end, tier, family, finish, u, v)
    if part == "shaft":
        return shade(finish.timber, grain(u, v) * (0.9 if v < 0.34 else 1))
    if part in ("grip", "foot", "collar"):
        grip = part == "grip"
        if min(v, 1 - v) < 0.055:
            return shade(finish.inlay, 0.64)
        if min(v, 1 - v) < 0.125 and not grip:
            return shade(finish.inlay, 1.13)
        # Wrap by an integer turn around the seam, including the short ferrule.
        stripe = (v * (7 if grip else 3) + u) % 1
        return shade(
            finish.grip if grip else finish.inlay,
            0.59 if stripe < 0.115 else 1.21 if stripe < 0.23 else 0.99 - stripe * 0.11,
        )
    return head(part, tier, family, finish, u, v)


@lru_cache(maxsize=64)
def swatch(part, end, tier, family):
    from PIL import Image

    chart = CHARTS[part][end]
    # Deliberate small blocks of color keep the painted detail legible on a moving tool.
    step = 3 if chart.width > 128 else 2
    width = (chart.width - 2 * chart.pad) // step
    height = (chart.height - 2 * chart.pad) // step
    colors = [
        [sample(part, end, tier, family, i / (width - 1), 1 - j / (height - 1)) for i in range(width)]
        for j in range(height)
    ]
    tile = Image.new("RGB", (chart.width, chart.height))
    xs = [max(0, min(width - 1, (i - chart.pad) // step)) for i in range(chart.width)]
    ys = [max(0, min(height - 1, (j - chart.pad) // step)) for j in range(chart.height)]
    tile.putdata([colors[y][x] for y in ys for x in xs])
    return tile


def make_atlas(item_id):
    from PIL import Image

    tier, family = item_id.rsplit("_", 1)
    if tier not in FINISHES:
        raise ValueError(f"Unsupported tool material: {tier}")
    result = Image.new("RGB", (ATLAS_SIZE, ATLAS_SIZE), rgb(FINISHES[tier].body))
    for part, charts in CHARTS.items():
        if part in ("left", "right") and family != "tiller":
            continue
        for end, chart in enumerate(charts):
            common = part in ("shaft", "grip", "foot", "collar")
            tile = swatch(part, end, tier, "" if common else family)
            result.paste(tile, (chart.x, chart.y))
    return result
