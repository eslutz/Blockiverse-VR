"""64-pixel silhouettes and highlights for the living-world item registry."""

from itertools import pairwise
from math import cos, pi, sin


def draw(key, base, light, style):
    # All three uses (inventory, HUD and held mesh) share the same alpha mask.
    data = [[None] * 64 for _ in range(64)]
    dark = (54, 37, 35)
    pale = (255, 235, 186)
    green = (91, 155, 59)
    gold = (255, 193, 78)
    wood = (139, 75, 38)
    bright = (221, 147, 70)
    silver = (170, 196, 203)
    white = (255, 250, 223)

    def shade(c, factor):
        return tuple(min(255, max(0, round(v * factor))) for v in c)

    def tint(x, y, c):
        if 2 <= x < 62 and 2 <= y < 62:
            data[y][x] = c

    def oval(x, y, w, h, c):
        for j in range(int(y - h), int(y + h) + 1):
            for i in range(int(x - w), int(x + w) + 1):
                u, v = (i - x) / w, (j - y) / h
                if u * u + v * v <= 1:
                    tint(
                        i,
                        j,
                        shade(c, 1.04 - 0.14 * u - 0.21 * v - 0.12 * (u * u + v * v)),
                    )

    def poly(points, c):
        for y in range(2, 62):
            hits = []
            for (x0, y0), (x1, y1) in zip(points, [*points[1:], points[0]]):
                if min(y0, y1) <= y < max(y0, y1):
                    hits.append(x0 + (x1 - x0) * (y - y0) / (y1 - y0))
            hits.sort()
            for left, right in zip(hits[::2], hits[1::2]):
                for x in range(round(left), round(right) + 1):
                    tint(x, y, c)

    def line(points, c, r=1.5):
        for (x, y), (u, v) in pairwise(points):
            count = 1 + round(max(abs(x - u), abs(y - v)))
            for i in range(count + 1):
                oval(
                    round(x + (u - x) * i / count),
                    round(y + (v - y) * i / count),
                    r,
                    r,
                    c,
                )

    def box(x, y, w, h, c):
        poly([(x, y), (x + w, y), (x + w, y + h), (x, y + h)], c)

    def leaf(x, y, u, v, width, c):
        a, b = u - x, v - y
        d = max(1, (a * a + b * b) ** 0.5)
        p = x + 0.49 * a, y + 0.49 * b
        l = (p[0] - width * b / d, p[1] + width * a / d)
        r = (p[0] + width * b / d, p[1] - width * a / d)
        poly([(x, y), l, (u, v), r], c)
        poly([(x, y), r, (u, v)], shade(c, 0.71))
        line([(x, y), p, (u, v)], shade(c, 1.22), 1)

    def sparkle(x, y):
        line([(x - 4, y), (x + 4, y)], white, 1)
        line([(x, y - 5), (x, y + 5)], white, 1)
        oval(x, y, 2, 2, white)

    def frame(x, y, w, h):
        box(x - 2, y - 1, w + 4, h + 2, dark)
        box(x, y, w, h, wood)
        box(x + 1, y, w - 2, 2, bright)

    def tie(x, y):
        line([(x - 8, y - 1), (x + 8, y - 2)], dark, 3)
        line([(x - 8, y - 2), (x + 7, y - 3)], gold, 2)
        line([(x - 7, y + 2), (x + 7, y + 3)], bright, 1)
        oval(x - 1, y, 3, 3, pale)

    cutting = style.startswith("cut_")
    if cutting:
        style = style[4:]
    cooked = key.startswith(("roasted_", "cooked_", "dried_"))
    if cooked:
        oval(32, 46, 26, 11, dark)
        oval(31, 44, 25, 10, bright)
        oval(32, 43, 21, 7, wood)
    if style == "lamp":
        crystal = key == "everlight_lantern"
        metal = silver if crystal else bright
        trim = pale if crystal else gold
        dark = shade(base, 0.45)
        # A high wire bail and raised shoulders read against any hotbar colour.
        bail = [(16, 27), (16, 13), (23, 5), (41, 5), (48, 13), (48, 27)]
        line(bail, dark, 2.5)
        line(bail, metal, 1.2)
        box(15, 24, 34, 31, dark)
        box(18, 26, 28, 26, base)
        box(21, 28, 22, 22, shade(base, 1.38))
        oval(32, 39, 11, 13, (58, 185, 224) if crystal else (246, 123, 28))
        if crystal:
            poly([(31, 24), (40, 37), (33, 51), (24, 38)], light)
            poly([(31, 24), (32, 39), (24, 38)], white)
            poly([(32, 39), (40, 37), (33, 51)], (73, 175, 255))
            sparkle(31, 37)
        else:
            poly([(28, 47), (24, 40), (27, 34), (29, 37), (34, 27),
                  (39, 39), (36, 45)], light)
            poly([(28, 45), (29, 41), (33, 36), (35, 44), (32, 47)], white)
            box(29, 47, 6, 3, dark)
        for x in (16, 45):
            box(x, 24, 3, 28, metal)
            box(x, 26, 1, 15, trim)
            oval(x + 1, 46, 1, 1, pale)
        poly([(11, 24), (21, 18), (24, 13), (40, 13), (43, 18), (53, 24)], base)
        box(25, 13, 13, 2, metal)
        line([(15, 23), (49, 23)], metal, 1.5)
        line([(15, 22), (26, 22)], trim, 1)
        box(13, 51, 38, 5, base)
        box(17, 56, 30, 3, dark)
        box(14, 51, 36, 2, metal)
        box(15, 51, 12, 1, trim)
        if crystal:
            for y in (20, 53):
                poly([(27, y), (32, y - 5), (37, y), (32, y + 5)], trim)
                oval(32, y, 2, 3, light)
            sparkle(50, 32)
    elif style == "oil":
        # Cork, glass shoulder, golden meniscus and a stamped droplet label.
        oval(32, 39, 19, 21, base)
        box(24, 10, 16, 14, base)
        box(26, 5, 12, 9, wood)
        box(25, 5, 14, 3, bright)
        box(21, 12, 22, 5, silver)
        box(23, 13, 7, 2, white)
        oval(32, 41, 16, 16, (183, 82, 25))
        oval(32, 32, 15, 4, light)
        oval(32, 41, 10, 12, pale)
        poly([(32, 32), (37, 43), (27, 43)], wood)
        oval(32, 44, 5, 5, wood)
        oval(30, 43, 1.5, 2, light)
        line([(18, 36), (20, 29), (24, 25)], white, 1.5)
        oval(20, 47, 1, 2, pale)
    elif style == "seed":
        poly([(14, 11), (49, 6), (54, 50), (19, 56)], wood)
        poly([(15, 12), (47, 8), (51, 47), (19, 51)], pale)
        poly([(14, 11), (47, 8), (49, 18), (15, 22)], base)
        line([(16, 12), (47, 9)], light, 1)
        leaf(28, 41, 37, 22, 8, green)
        oval(28, 39, 8, 7, base)
        for x, y in [(45, 49), (39, 54), (51, 55)]:
            oval(x, y, 4.5, 3.1, dark)
            oval(x, y - 1, 3.4, 2.5, light)
    elif style in ("roots", "turnip"):
        if not cooked:
            for p in [(12, 18), (21, 6), (39, 6), (53, 11)]:
                leaf(34, 27, *p, 6, green if style == "turnip" or not cutting else base)
        if style == "roots":
            poly([(11, 54), (19, 30), (30, 20), (48, 29), (34, 46)], base)
            oval(34, 29, 13, 11, base)
            line([(17, 47), (25, 31), (32, 25)], light, 2)
            for x, y in [(19, 40), (29, 39), (34, 32)]:
                line([(x, y), (x + 4, y + 3)], shade(base, 0.61), 1)
        else:
            oval(31, 37, 19, 15, pale)
            oval(31, 32, 19, 11, base)
            oval(24, 29, 5, 2, light)
            line([(34, 48), (32, 54), (27, 56)], pale, 2)
    elif style == "beans":
        for i in (0, 12):
            path = [
                (10 + i, 39 + i // 2),
                (19 + i, 43 + i // 2),
                (31 + i, 36),
                (38 + i, 17),
                (34 + i, 11),
            ]
            line(path, dark, 8)
            line(path, base, 7)
            for x, y in path[1:4]:
                oval(x - 2, y - 2, 4, 4, light)
        leaf(37, 14, 18, 8, 5, green)
    elif style == "squash":
        for i in [-2, 2, -1, 1, 0]:
            oval(32 + i * 7, 35, 10, 20 - abs(i) * 2, shade(base, 1 - 0.106 * abs(i)))
        line([(30, 21), (32, 10), (39, 8)], wood, 3)
        if not cooked:
            leaf(34, 16, 13, 9, 7, green)
        for i in [-2, -1, 0]:
            oval(28 + i * 7, 28, 2.46, 4, light)
    elif style == "mushroom":
        poly([(27, 30), (39, 29), (44, 53), (31, 56), (23, 52)], pale)
        oval(32, 32, 21, 6, wood)
        oval(32, 28, 24, 8, light)
        oval(32, 24, 21, 14, base)
        for x, y, r in [(21, 23, 4), (34, 15, 3), (43, 21, 2), (31, 25, 2)]:
            oval(x, y, r, r - 1, white if not cooked else light)
    elif style in ("ribbons", "blades", "fringe"):
        for i in range(-2, 3):
            x = 32 + i * 7
            r = 4 if style == "ribbons" else 2
            path = [
                (31 + i * 2, 54),
                (x - 2 * i, 42),
                (x + 3, 29),
                (x - 2, 17),
                (x + 1, 7 + abs(i) * 4),
            ]
            line(path, shade(base, 0.64), r + 1)
            line(path, base, r)
            line([(x - 1, y) for x, y in path], light, 1)
            if style == "fringe":
                oval(*path[-1], 3, 5, light)
        if not cutting:
            tie(32, 45)
    elif style in ("leaves", "fan", "spikes", "flower", "moss"):
        n = 7 if style == "fan" else 3
        for i in range(n):
            a = i / (n - 1) * 1.45 - 0.725
            u = 32 + 33 * sin(a)
            v = 48 - 36 * cos(a)
            line([(31, 54), (u, v)], shade(base, 0.75), 2.2)
            for j in range(1, 4):
                x = 32 + (u - 32) * j / 4
                y = 48 + (v - 48) * j / 4
                k = 1 if (i + j) % 2 else -1
                if style == "moss":
                    oval(x, y, 8.3, 7.6, base)
                else:
                    leaf(
                        x,
                        y,
                        x + k * (7 if n > 3 else 13),
                        y - 10,
                        2.6 if style == "spikes" else 5.6,
                        base if j % 2 else light,
                    )
            if style == "flower" or style == "spikes":
                for k in range(5):
                    oval(u + 4 * sin(k * 1.26), v + 4 * cos(k * 1.26), 3.3, 3.3, light)
                oval(u, v, 2.2, 2.2, gold)
            else:
                oval(u, v, 3.1, 5.1, light)
        if not cutting:
            tie(32, 48)
    elif style in ("lily", "beads", "pod"):
        if style == "lily":
            oval(30, 43, 24, 10, green)
        line([(33, 52), (31, 32), (36, 12)], green, 3)
        for i in range(7):
            a = i * 2 * pi / 7
            x, y = 32 + 14 * sin(a), 28 + 13 * cos(a)
            if style == "lily":
                leaf(32, 29, x + 7 * sin(a), y + 5 * cos(a), 7, light)
            elif style == "pod":
                leaf(32, 35, x, y - 4, 7.4, base)
            else:
                oval(x, y, 7.71, 8.3, base if i % 2 else light)
        oval(32, 28, 7, 7, base)
        oval(29, 26, 2, 2, white)
    elif style == "facets":
        for i in (-1, 1, 0):
            x, y = 30 + i * 13, 6 + abs(i) * 10
            poly(
                [
                    (x - 9, y + 12),
                    (x + 4, y),
                    (x + 10, y + 13),
                    (x + 6, 48),
                    (x - 4, 56),
                    (x - 10, 41),
                ],
                base,
            )
            poly([(x - 9, y + 12), (x + 4, y), (x + 1, y + 17), (x - 3, 47)], light)
            poly(
                [(x + 1, y + 17), (x + 10, y + 13), (x + 6, 48), (x - 4, 56)],
                shade(base, 0.79),
            )
        sparkle(34, 17)
    elif style == "soil":
        oval(31, 43, 24, 11, wood)
        for i in range(4):
            for j in range(4 - i):
                oval(
                    14 + i * 6 + j * 12,
                    42 - i * 8,
                    9 - i,
                    8,
                    base if (i + j) % 2 else shade(base, 0.88),
                )
        for i in range(7):
            oval(14 + i * 6, 42 - (i * 5) % 13, 2.51, 1.61, light)
        if key == "garden_compost":
            leaf(31, 28, 13, 12, 7, green)
            leaf(31, 28, 43, 6, 6, light)
    elif style == "pearl":
        oval(31, 36, 24, 17, (132, 114, 161))
        oval(32, 31, 21, 21, base)
        oval(29, 28, 17, 16, light)
        oval(23, 21, 6, 5, white)
        sparkle(47, 16)
    elif style == "tile":
        poly(
            [(8, 21), (32, 7), (55, 20), (55, 43), (31, 57), (8, 44)], shade(base, 0.66)
        )
        poly([(8, 21), (32, 7), (55, 20), (31, 37)], light)
        poly([(8, 21), (31, 37), (31, 56), (8, 44)], base)
        poly([(17, 21), (32, 12), (46, 20), (31, 30)], base)
        poly([(25, 21), (32, 16), (38, 20), (31, 25)], light)
        for x, y in [(15, 34), (22, 39), (38, 39), (46, 34)]:
            oval(x, y, 2.8, 3.3, light)
    elif style == "flask":
        box(24, 13, 16, 17, silver)
        oval(32, 39, 20, 18, silver)
        oval(32, 40, 17, 14, base)
        oval(32, 34, 16, 5, light)
        frame(23, 8, 18, 7)
        line([(21, 31), (18, 38), (19, 42)], white, 1.8)
        line([(24, 20), (40, 20)], gold, 1)
        oval(32, 44, 7, 6, pale)
        oval(32, 44, 4, 4, base)
    elif style == "stew":
        line([(37, 36), (52, 9)], bright, 3)
        oval(31, 35, 24, 19, wood)
        oval(31, 30, 25, 13, bright)
        oval(31, 30, 22, 10, base)
        for i in range(6):
            oval(16 + i * 6, 29 + i * 7 % 8 - 3, 3.6, 2.8, light if i % 2 else pale)
        line([(15, 45), (25, 49), (39, 49), (46, 45)], bright, 1)
        line([(21, 19), (18, 14), (21, 8)], pale, 1.5)
    elif style == "post":
        # A reinforced post and an empty hook. Players supply the light.
        box(14, 6, 9, 50, base)
        box(15, 6, 3, 46, light)
        line([(21, 23), (34, 11)], wood, 3)
        box(12, 9, 42, 6, wood)
        box(12, 9, 42, 2, bright)
        for y in (15, 43):
            box(13, y, 11, 3, silver)
            oval(16, y + 1, 1, 1, pale)
        box(11, 50, 15, 4, silver)
        box(8, 54, 21, 5, shade(silver, 0.7))
        line([(46, 14), (46, 25), (42, 29), (38, 28), (37, 24)], dark, 2)
        line([(46, 14), (46, 24), (42, 28), (38, 27)], gold, 1)
    elif style == "board":
        line([(31, 10), (31, 55)], wood, 4)
        for i in (0, 1):
            q = [(9, 12), (43, 12), (55, 20), (43, 27), (9, 27)]
            poly([(64 - x if i else x, y + 17 * i) for x, y in q], light if i else base)
            line([(20, 19 + 17 * i), (43, 19 + 17 * i)], pale, 1.4)
            oval(31, 22 + 17 * i, 2, 2, dark)
    elif style == "peg":
        poly([(10, 55), (20, 35), (44, 9), (54, 19), (27, 46)], base)
        line([(16, 49), (47, 15)], bright, 2)
        line([(40, 9), (54, 23)], light, 5)
        line([(27, 24), (40, 36)], gold, 2)
        leaf(32, 26, 12, 21, 7, green)
    elif style == "float":
        line([(8, 52), (12, 43), (44, 12), (55, 9)], wood, 3)
        oval(31, 30, 21, 21, base)
        line([(13, 20), (44, 50)], light, 5)
        line([(20, 12), (51, 41)], light, 3)
        sparkle(40, 20)
    elif style in ("basket", "kit"):
        line([(12, 33), (16, 15), (30, 9), (44, 14), (52, 33)], wood, 3)
        if style == "kit":
            leaf(24, 32, 11, 10, 6, green)
            leaf(23, 32, 40, 12, 5, light)
            line([(34, 32), (50, 8)], silver, 3)
        poly([(7, 25), (57, 25), (50, 52), (16, 54)], base)
        for i in range(4):
            line([(11 + i * 2, 28 + i * 6), (53 - i * 2, 27 + i * 6)], bright, 1.6)
        for x in range(14, 52, 9):
            line([(x, 25), (x + (32 - x) * 0.28, 52)], shade(base, 0.77), 1)
        frame(8, 23, 48, 5)
        box(28, 23, 8, 11, light)
    else:
        raise ValueError(style)
    if cutting:
        # The root ball and the light new shoot distinguish planting stock
        # from loose harvested produce without relying on colour or labels.
        oval(30, 50, 13, 8, wood)
        line([(24, 46), (33, 56), (38, 49)], pale, 1.5)
        leaf(36, 51, 54, 36, 6, green)
    result = []
    for y, row in enumerate(data):
        pixels = []
        for x, c in enumerate(row):
            if (
                c is None
                and x
                and y
                and x < 63
                and y < 63
                and any(data[y + j][x + i] for i in (-1, 0, 1) for j in (-1, 0, 1))
            ):
                c = dark
            pixels.append((*c, 255) if c else (0, 0, 0, 0))
        result.append(pixels)
    return result
