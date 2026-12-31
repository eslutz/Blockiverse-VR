"""Garden crops: 24 kinds, each with four stages (0 planted, 3 ready to harvest).

The heights follow GardenPresentation, which also stretches tide kelp and the lily's stem to the depth
of the water. The button lily is modelled for water one metre deep.
"""
import math
from kit import Plant, out, add, mul, sub, norm, mix, GOLDEN, UP

STAGES = range(4)
SCALE = [.26 + .24 * s for s in STAGES]
RADIUS = .49


def seedling(p, row, size=.1, height=.07):
    """The first pair of leaves."""
    p.stem([(0, 0, 0), (.004, height, 0)], .009, .007, row, (.4, .7), 4)
    for k in range(4):
        p.leaf((0, height * (.94 if k < 2 else 1.1), 0), out(90 * k + 20, .5 + .5 * (k > 1)), size * (1 if k < 2 else .62), size * .55, row, (.4, .95), 2, .3)


def leafy(p, count, height, reach, width, row, shade=(.1, .9), spread=.03, shape="oval", stalk=True, curl=.4, segments=2):
    """A rosette: each leaf stands on its own stalk and tips outward."""
    for i in range(count):
        f = (i + .5) / count
        yaw = i * GOLDEN + p.r(-8, 8)
        axis = out(yaw)
        h = height * (1 - .5 * f) * p.r(.92, 1.06)
        foot = mul(axis, spread)
        knee = add(mul(axis, spread + reach * (.12 + .3 * f)), (0, h * .55, 0))
        if stalk: p.stem([foot, knee], .011, .008, row, (shade[0], .5), 3)
        else: knee = foot
        end = add(mul(axis, reach * (.45 + .55 * f)), (0, h, 0))
        d = sub(end, knee)
        length = math.sqrt(sum(k * k for k in d)) * 1.15
        p.leaf(knee, d, length, width * p.r(.9, 1.1), row, (shade[0] + .1, shade[1]), segments, curl * (.5 + f), shape)


def copperroot(s):
    p = Plant(f"garden_copperroot_s{s}")
    if s == 0: seedling(p, "leaf"); return p
    for i in range((0, 5, 8, 10)[s]):
        yaw = i * GOLDEN
        f = i / 10
        p.frond(mul(out(yaw), .025), yaw, (0, .24, .38, .52)[s] * (1 - .45 * f), .08 + .3 * f * (.5 + .17 * s), 5, .1 + .02 * s, .034, "leaf", (.15, .95), .5)
    size = (0, 0, .07, .115)[s]
    if size:
        p.lathe((0, 0, 0), [(size * .35, size * 1.3, .4, "leaf"), (size * .8, size * 1.12, .8), (size, size * .6, .62), (size * .92, 0, .3)], "copper", 8)
        with p.detail():
            for k in range(3): p.leaf((0, size, 0), out(k * 120, -.1), size * 1.12, .012, "copper", (.1, .3), 1, .4, "lance", 0)
    return p


def brushbean(s):
    p = Plant(f"garden_brushbean_s{s}")
    if s == 0: seedling(p, "leaf", .12); return p
    h = (0, .36, .58, .82)[s]
    ends = []
    for i in range((0, 2, 3, 4)[s]):
        yaw = i * GOLDEN + 30
        r = .05 + .045 * i
        path = [mul(out(yaw), .02), add(mul(out(yaw + 40), r * .8), (0, h * .5, 0)), add(mul(out(yaw + 10), r * 1.5), (0, h * (1 - .1 * i), 0))]
        p.stem(path, .013, .007, "leaf", (.2, .7), 4)
        for k in range((0, 3, 4, 5)[s]):
            t = .3 + .7 * k / (2 + s)
            q = mix(path[0], path[1], t * 2) if t < .5 else mix(path[1], path[2], t * 2 - 1)
            d = out(yaw + 137 * k, .5)
            stalk = add(q, mul(d, .07))
            for m in (-55, 0, 55):
                a = math.radians(yaw + 137 * k + m)
                p.leaf(stalk, (math.cos(a), .25, math.sin(a)), .1 + .02 * s, .08 + .012 * s, "leaf", (.25 + .08 * k, .7 + .07 * k), 1, .3)
            ends.append((q, out(yaw + 137 * k + 70)))
    if s == 2:
        for q, d in ends[::3]: p.flower(add(q, mul(d, .1)), add(d, UP), 4, .04, .035, "cream", "sun", .4)
    if s == 3:
        for i, (q, d) in enumerate(ends[::2]):
            top = add(q, mul(d, .1))
            p.stem([q, top], .005, .005, "leaf", (.5, .6), 3)
            # A plump hanging pod with three beans showing.
            path = [add(top, add(mul(d, .02 * math.sin(k * 1.05)), (0, -.068 * k, 0))) for k in range(4)]
            for a, r0, r1, c in ((0, .008, .024, .3), (1, .024, .024, .5), (2, .024, .005, .7)):
                p.stem([path[a], path[a + 1]], r0, r1, "bean", (c, c + .25), 5)
    return p


def goldcap_squash(s):
    p = Plant(f"garden_goldcap_squash_s{s}")
    if s == 0: seedling(p, "leaf", .13); return p
    size = (0, 0, .085, .2)[s]
    centre = (0, 0, 0)
    for i in range((0, 5, 7, 8)[s]):
        yaw = i * 360 / (5, 5, 7, 8)[s] + 10
        far = (0, .14, .23, .33)[s]
        c = add(mul(out(yaw), far), (0, (0, .13, .2, .22)[s] * (1 if i % 2 else .72), 0))
        p.stem([mul(out(yaw), .04), add(mul(out(yaw), far * .55), (0, c[1] * .8, 0)), c], .013, .009, "leaf", (.2, .6), 4)
        # A broad leaf with five points, dished in the middle.
        r = (0, .1, .13, .145)[s]
        hub = p.vert(c, UP, "leaf", .35)
        rim = []
        for k in range(10):
            d = out(yaw + 36 * k)
            q = r * (1.08 if k % 2 == 0 else .74)
            rim.append(p.vert(add(c, (d[0] * q, .03 - .035 * (k % 2 == 0), d[2] * q)), add(d, (0, 1.5, 0)), "leaf", .72 + (.2 if k % 2 else -.05)))
        for k in range(10): p.tri(hub, rim[k], rim[(k + 1) % 10])
    if s == 2:
        p.flower((.09, .16, .05), (.4, 1, .2), 5, .1, .085, "squash", "sun", .55, (.4, .9))
    if size:
        row = "bean" if s == 2 else "squash"
        p.lathe(centre, [(size * .1, size * 1.02, .2), (size * .55, size * 1.18, .92), (size * .95, size * .9, .8), (size * 1.08, size * .5, .55), (size * .75, .0, .12)], row, 14, ribs=.11)
        p.stem([(0, size, 0), (.01, size * 1.35, 0), (.045, size * 1.55, .01)], .024 if s == 3 else .014, .016 if s == 3 else .009, "bark", (.3, .7), 5)
    return p


def loomflax(s):
    p = Plant(f"garden_loomflax_s{s}")
    if s == 0:
        for i in range(4): p.blade(mul(out(i * 90), .02), i * 90, .13, .05, .025, "leaf", (.3, .95), 2)
        return p
    h = (0, .34, .56, .83)[s]
    for i in range((0, 4, 6, 8)[s]):
        yaw = i * GOLDEN
        f = i / 8
        axis = out(yaw)
        top = (h * (1 - .3 * f))
        at = lambda t: add(mul(axis, .02 + (.05 + .22 * f) * t * t), (0, top * t, 0))
        p.stem([at(0), at(.5), at(1)], .008, .005, "leaf", (.2, .75), 3)
        for k in range(4 + s):
            t = .15 + .75 * k / (3 + s)
            p.leaf(at(t), add(out(yaw + 137 * k, 1.1), mul(axis, .2)), .1, .024, "sage", (.35, .95), 1, .1, "lance", 0)
        if s == 2: p.bead(at(1), .017, "flax", (.2, .8), 1.6, 4)
        if s == 3: p.flower(at(1), add(mul(axis, .5), UP), 5, .078, .07, "flax", "sun", .25, (.25, .85), yaw)
    return p


def rime_turnip(s):
    p = Plant(f"garden_rime_turnip_s{s}")
    if s == 0: seedling(p, "leaf"); return p
    size = (0, .0, .085, .145)[s]
    count = (0, 6, 9, 11)[s]
    for i in range(count):
        yaw = i * GOLDEN
        f = i / count
        height = (0, .2, .34, .46)[s] * (1 - .35 * f)
        p.leaf(add(mul(out(yaw), .02), (0, size * 1.05, 0)), out(yaw, 2.3 - 1.5 * f), height, height * .42, "leaf", (.12, .95), 3, .35 + .3 * f, "spoon", .4)
    if size:
        p.lathe((0, 0, 0), [(size * .3, size * 1.2, .75), (size * .8, size * 1.06, .9), (size * 1.05, size * .62, .6), (size * 1.0, size * .3, .35), (size * 1.0, size * .28, .5, "cream"), (size * .72, 0, .3, "cream")], "rime", 9)
    return p


def deeplamp_cap(s):
    p = Plant(f"garden_deeplamp_cap_s{s}")
    k = SCALE[s]
    caps = [(0, .03, .47, .2), (125, .19, .33, .15), (245, .21, .24, .13), (330, .2, .15, .085), (70, .3, .1, .06)][:2 + s]
    for i, (yaw, r, h, wide) in enumerate(caps):
        foot = mul(out(yaw), r * k)
        h *= k; wide *= k * (.72 if s == 0 else 1)
        lean = add(foot, add(mul(out(yaw), .03 * k), (0, h, 0)))
        p.stem([foot, mix(foot, lean, .5), lean], .052 * k * (wide / (.2 * k)) ** .5, .036 * k * (wide / (.2 * k)) ** .5, "gill", (.2, .8), 6)
        p.lathe(lean, [(0, wide * .62, .95), (wide * .55, wide * .5, .82), (wide * .95, wide * .16, .52), (wide, -wide * .06, .28), (wide * .82, -wide * .07, .95, "gill"), (wide * .2, wide * .08, .2, "gill")], "lamp", 9, turn=yaw)
        if s > 0:
            for m in range(4 if i < 2 else 2):
                d = out(m * GOLDEN + yaw)
                q = add(lean, (d[0] * wide * .55, wide * .5, d[2] * wide * .55))
                with p.detail(): p.bead(q, wide * .11, "gill", (.7, 1), .5, 4)
    return p


def ribbons(p, count, height, reach, width, row, shade, wave, segments, spread=.05, droop=.1, shape="strap", crease=0.0):
    for i in range(count):
        f = (i + .5) / count
        yaw = i * GOLDEN
        args = (mul(out(yaw), spread * math.sqrt(f)), yaw, height * (1 - .42 * f) * p.r(.93, 1.05), reach * (.3 + .7 * f), width, row, shade, segments, droop, shape, crease, wave * p.r(.7, 1.2), p.r(-40, 40))
        if i % 3 == 2:
            with p.detail(): p.blade(*args)
        else: p.blade(*args)


def brook_ribbon(s):
    p = Plant(f"garden_brook_ribbon_s{s}")
    ribbons(p, (4, 7, 10, 13)[s], .56 * SCALE[s] + .02, .3 * SCALE[s], .035 + .012 * s, "ribbon", (.05, .95), .035 * SCALE[s], (3, 4, 5, 5)[s])
    return p


def pebblewort(s):
    """Fat paired leaves like polished stones."""
    p = Plant(f"garden_pebblewort_s{s}")
    k = SCALE[s]
    for i in range((2, 4, 7, 10)[s]):
        yaw = i * GOLDEN
        c = mul(out(yaw), .3 * k * math.sqrt(i / 10) * 1.15)
        size = .1 * k ** .7 * p.r(.8, 1.12)
        high = size * (1.1 + .9 * (1 - i / 10))
        p.stem([(c[0] * .7, 0, c[2] * .7), (c[0], high, c[2])], .013, .011, "leaf", (.2, .6), 4)
        for sign in (-1, 1):
            d = mul(out(yaw + 90), sign * size * .5)
            p.lathe(add(add(c, d), (0, high + size * (.1 + .16 * sign), 0)), [(0, size * .3, .95), (size * .55, size * .2, .75), (size * .64, -size * .05, .42), (size * .2, -size * .3, .1)], "pebble" if s > 0 else "bean", 6, turn=yaw)
        if s == 3 and i % 3 == 0: p.flower(add(c, (0, high + size * .55, 0)), UP, 5, .042, .036, "cream", "sun", .5)
    return p


def brine_lace(s):
    """A flat, branching fan with a lacy edge."""
    p = Plant(f"garden_brine_lace_s{s}")
    height = .56 * SCALE[s] + .02

    def fork(a, angle, length, yaw, depth, width):
        d = add(mul(out(yaw), math.sin(math.radians(angle))), (0, math.cos(math.radians(angle)), 0))
        b = add(a, add(mul(d, length), mul(out(yaw + 90), p.r(-.1, .1) * length)))
        lo = .85 - .2 * depth
        p.strip([a, mix(a, b, .5), b], width, out(yaw), "gold", (lo - .2, lo), "strap", 0)
        if depth == 0:
            with p.detail(): p.bead(b, width * .9, "gold", (.6, 1), 1, 4)
            return
        for spread in (-29, 29) if depth < 3 else (-46, 0, 46):
            fork(b, angle * .92 + spread * p.r(.8, 1.15), length * .72, yaw, depth - 1, width * .74)
    fans = (1, 2, 3, 4)[s]
    for i in range(fans):
        fork(mul(out(i * 60 + 90), .02), 0, height * (.36, .33, .3, .29)[s], 20 + i * 180 / fans, (1, 2, 3, 3)[s], .009 + .006 * SCALE[s])
    return p.fit(height)


def tide_kelp(s):
    """Broad crinkled blades on stalks, held up by small floats."""
    p = Plant(f"garden_tide_kelp_s{s}")
    height = 2.66 * SCALE[s]
    for i in range(6):
        p.stem([(0, .05, 0), add(mul(out(i * 60), .07), (0, .03, 0)), mul(out(i * 60 + 12), .13)], .02, .007, "bark", (.6, .3), 3)
    for i in range((2, 3, 4, 5)[s]):
        yaw = i * GOLDEN
        top = height * (1 - .13 * i)
        axis = out(yaw)
        at = lambda t: add(add(mul(axis, .02 + .13 * t), mul(out(yaw + 90), .055 * math.sin(t * 7 + i))), (0, top * t, 0))
        n = 5 + 2 * s
        p.stem([at(k / 5) for k in range(6)], .014, .006, "kelp", (.1, .7), 3)
        for k in range(n):
            t = .1 + .86 * k / (n - 1)
            c = at(t)
            turn = yaw + 180 * k + 35 * math.sin(k * 2.1)
            length = (.17 + .06 * s) * (1 - .35 * t)
            def one():
                p.leaf(c, out(turn, .85), length * 1.15, length * .56, "kelp", (.12 + .45 * t, .55 + .42 * t), 3, .1, "lance", .3)
                if s > 0 and k % 2: p.bead(add(c, mul(out(turn), .022)), .021, "gold", (.2, .9), 1.3, 4)
            if k % 3 == 2:
                with p.detail(): one()
            else: one()
        p.leaf(at(.97), (axis[0] * .3, 1, axis[2] * .3), .26 * SCALE[s] + .04, .07, "kelp", (.6, 1), 2, 0, "lance", .3)
    return p.fit(height, RADIUS)


def anchor_cress(s):
    p = Plant(f"garden_anchor_cress_s{s}")
    k = SCALE[s]
    for i in range((4, 8, 14, 20)[s]):
        yaw = i * GOLDEN
        f = math.sqrt((i + .4) / 20)
        c = add(mul(out(yaw), .37 * f * (.45 + .55 * k)), (0, .35 * k * (1 - .62 * f * f), 0))
        p.stem([mul(out(yaw), .2 * f * k), c], .008, .006, "cress", (.05, .4), 3)
        size = .058 + .042 * k * p.r(.8, 1.1)
        for m in range(3):
            p.leaf(c, add(out(yaw + 120 * m), (0, .28, 0)), size, size * .95, "cress", (.38, .95 - .25 * f), 1, .35, "oval", .2)
    if s == 3:
        for i in range(5): p.flower(add(mul(out(i * 72 + 20), .13), (0, .35, 0)), UP, 4, .032, .03, "cream", "sun", .3)
    return p


def button_lily(s):
    """Floating pads around a many-petalled bloom. PAD is the water's surface at a depth of one metre."""
    p = Plant(f"garden_button_lily_s{s}")
    pad_y = .88 * SCALE[s]
    pads = [(0, .0, .3), (150, .22, .2), (265, .24, .17), (40, .27, .15)][:1 + s]
    if s == 0: pads = [(0, 0, .3)]
    for i, (yaw, off, r) in enumerate(pads):
        r *= .45 + .55 * SCALE[s]
        c = add(mul(out(yaw), off * SCALE[s] * 1.05), (0, pad_y - .008 * i, 0))
        p.stem([mul(out(yaw), .03), add(mul(c, .5), mul(out(yaw + 90), .04)), sub(c, (0, .01, 0))], .012, .009, "leaf", (.1, .5), 4)
        hub = p.vert(c, UP, "leaf", .9)
        rim = []
        for k in range(12):
            d = out(yaw + 14 + 332 * k / 11)
            rim.append(p.vert(add(c, (d[0] * r, .014 + .008 * (k % 2), d[2] * r)), add(d, (0, 2, 0)), "leaf", .5 + .18 * (k % 2)))
        for k in range(11): p.tri(hub, rim[k], rim[k + 1])
    top = (0, pad_y + .02, 0)
    if s == 2:
        for k in range(5): p.leaf(top, out(72 * k, 2.6), .12, .055, "sun", (.3, .9), 1, -.15, "oval", .3)
        for k in range(4): p.leaf(top, out(90 * k + 30, 1.9), .09, .05, "leaf", (.3, .8), 1, -.1)
    if s == 3:
        p.flower(top, UP, 9, .185, .082, "cream", None, .28, (.35, .95), 0, 0)
        p.flower(add(top, (0, .015, 0)), UP, 8, .15, .072, "sun", None, .62, (.55, 1), 20, 0)
        p.flower(add(top, (0, .03, 0)), UP, 6, .1, .055, "sun", None, 1.1, (.4, .85), 5, 0)
        p.bead(add(top, (0, .055, 0)), .036, "squash", (.3, .95), .8, 6)
    return p


def bluewater_moss(s):
    p = Plant(f"garden_bluewater_moss_s{s}")
    p.sky = .4
    k = SCALE[s]
    cushions = [(0, 0, .25, .13), (.2, .13, .18, .09), (-.19, .16, .17, .1), (-.12, -.21, .19, .085), (.17, -.19, .15, .07)][:2 + s]
    for i, (x, z, r, h) in enumerate(cushions):
        x, z, r, h = x * k, z * k, r * (.35 + .65 * k), h * k
        p.mound(r, h, "aqua", (.08, .72), 8, .12, (x, 0, z))
        for m in range(5 + 2 * s):
            d = mul(out(m * GOLDEN + i * 40), r * (.15 + .6 * ((m * .37) % 1)))
            p.blade((x + d[0], h * .6, z + d[2]), m * 100, .05 + .035 * k, .045, .03, "aqua", (.4, 1), 2, .3, "lance")
    return p


def glassleaf_eelgrass(s):
    p = Plant(f"garden_glassleaf_eelgrass_s{s}")
    ribbons(p, (5, 8, 11, 14)[s], 1.72 * SCALE[s], .36 * SCALE[s], .04 + .007 * s, "glass", (.02, .98), .06, (4, 5, 6, 7)[s], .07, .08, "strap")
    return p.fit(1.72 * SCALE[s], RADIUS)


def salt_buttons(s):
    """Stacks of fat round beads, brightest at the tips."""
    p = Plant(f"garden_salt_buttons_s{s}")
    k = SCALE[s]
    for i in range((3, 5, 8, 11)[s]):
        yaw = i * GOLDEN
        f = math.sqrt(i / 11)
        foot = mul(out(yaw), .3 * f * (.5 + .5 * k))
        beads = max(1, round((1 + s) * (1.15 - .5 * f)))
        y = 0
        for b in range(beads):
            r = (.05 + .022 * k) * (1 - .13 * b)
            c = add(foot, add(mul(out(yaw), .02 * b), (0, y + r * .75, 0)))
            tone = b / 3.5
            p.lathe(c, [(0, r * .8, min(1, .75 + tone * .3)), (r * .85, r * .4, .55 + tone * .3), (r * .95, -r * .2, .3 + tone * .25), (r * .4, -r * .75, .08)], "salt" if b or s == 3 else "sage", 5, turn=yaw + 36 * b)
            y += r * 1.35
        if s == 3 and i % 3 == 0: p.flower(add(foot, add(mul(out(yaw), .02 * beads), (0, y + .012, 0))), UP, 5, .036, .03, "cream", "sun", .4)
    return p


def fan(p, foot, yaw, height, spread, ribs, row, shade, cup=.12, edge=.05, lean=.25):
    """A ribbed fan on a short stalk. Alternate ribs catch the light."""
    axis, side = out(yaw + 90), out(yaw)
    neck = add(foot, (0, height * .2, 0))
    p.stem([foot, neck], .013, .012, row, (.05, .25), 4)
    root = p.vert(neck, axis, row, shade[0])
    mid, rim = [], []
    for k in range(ribs + 1):
        a = math.radians((k / ribs - .5) * spread)
        fold = (1 if k % 2 else -1) * .018
        for ring, f in ((mid, .55), (rim, 1)):
            reach = height * .84 * f * (1 + (edge if k % 2 else -edge) * (f == 1)) * (1 - .1 * abs(k / ribs - .5) * 2)
            q = add(neck, add(mul(side, math.sin(a) * reach), (0, math.cos(a) * reach, 0)))
            q = add(q, mul(axis, lean * height * f * f + cup * math.sin(a) ** 2 * height + fold * f))
            ring.append(p.vert(q, add(axis, mul(side, (1 if k % 2 else -1) * .5)), row, shade[0] + (shade[1] - shade[0]) * f + (.1 if k % 2 else -.12)))
    for k in range(ribs):
        p.tri(root, mid[k], mid[k + 1]); p.quad(mid[k], rim[k], rim[k + 1], mid[k + 1])


def mirror_fan(s):
    p = Plant(f"garden_mirror_fan_s{s}")
    k = SCALE[s]
    for i in range((1, 2, 4, 5)[s]):
        yaw = 20 + i * GOLDEN
        fan(p, mul(out(yaw + 90), .05 + .08 * k * (i > 0)), yaw, (.58 - .06 * i) * k + .02, 105, 8, "silver", (.1, .92), .1, .05, .16 + .1 * i)
    return p.fit(.56 * k + .02, RADIUS)


def silt_fan(s):
    p = Plant(f"garden_silt_fan_s{s}")
    k = SCALE[s]
    for i in range((2, 3, 5, 7)[s]):
        yaw = i * GOLDEN
        fan(p, mul(out(yaw + 90), .03 + .11 * k), yaw, (.5 - .025 * i) * k + .03, 68, 6, "silt", (.08, .95), .05, .1, .45)
    return p.fit(.5 * k + .03, RADIUS)


def pearlwort(s):
    p = Plant(f"garden_pearlwort_s{s}")
    p.sky = .45
    k = SCALE[s]
    for x, z, r in ((0, 0, .24), (.17, .12, .17), (-.18, .1, .17), (-.05, -.2, .18), (.2, -.14, .12))[:2 + s]:
        p.mound(r * (.3 + .7 * k), (.05 + .2 * r) * k, "moss", (.05, .7), 7, .14, (x * k, 0, z * k))
    for i in range((6, 12, 20, 28)[s]):
        yaw = i * GOLDEN
        f = math.sqrt((i + .4) / 28)
        c = mul(out(yaw), .36 * f * (.35 + .65 * k))
        h = (.17 - .06 * f) * k + .02
        def tip():
            p.blade((c[0] * .9, 0, c[2] * .9), yaw, h, .03, .03, "cress", (.2, .9), 2, 0, "lance")
            if s >= 2 and i % 2 == 0: p.bead(add(c, (0, h + .008, 0)), (0, 0, .015, .025)[s], "pearl", (.35, 1), 1, 5 if s == 3 else 4)
        if i % 4 == 3:
            with p.detail(): tip()
        else: tip()
    return p


def coldstream_tassel(s):
    p = Plant(f"garden_coldstream_tassel_s{s}")
    h = .54 * SCALE[s] + .02
    for i in range((3, 5, 7, 9)[s]):
        yaw = i * GOLDEN
        f = i / 9
        p.blade(mul(out(yaw), .03), yaw, h * (.72 - .25 * f), .1 + .22 * f * SCALE[s], .034, "marsh", (.1, .85), 3, .3, "lance")
    for i in range((0, 2, 4, 6)[s]):
        yaw = i * GOLDEN + 50
        axis = out(yaw)
        top = h * (1 - .07 * i)
        lean = .05 + .035 * i
        bend = add(mul(axis, lean), (0, top, 0))
        p.stem([mul(axis, .02), add(mul(axis, lean * .4), (0, top * .7, 0)), bend, add(bend, add(mul(axis, .05), (0, -.015, 0)))], .008, .005, "marsh", (.2, .8), 3)
        head = add(bend, add(mul(axis, .055), (0, -.015, 0)))
        size = (0, .4, .7, 1)[s]
        for ring, (n, long, flare) in enumerate(((6, .17, .33), (5, .13, .7))):
            for k in range(n):
                p.leaf(head, (out(yaw + 360 * k / n + 30 * ring)[0] * flare, -1 + .5 * ring, out(yaw + 360 * k / n + 30 * ring)[2] * flare), long * size, .03 * size, "tassel" if s > 1 else "ribbon", (.35 + .2 * ring, 1), 1, 0, "lance", .3)
        p.bead(head, .017 * size, "tassel", (.2, .6), 1, 4)
    return p.fit(h, RADIUS)


def inkroot(s):
    p = Plant(f"garden_inkroot_s{s}")
    h = .78 * SCALE[s]
    p.lathe((0, 0, 0), [(.02, .14 * SCALE[s], .5), (.07 * SCALE[s] + .012, .07 * SCALE[s], .55), (.085 * SCALE[s] + .012, 0, .15)], "ink", 7)
    for k in range(5): p.stem([(0, .05 * SCALE[s], 0), add(mul(out(k * 72), .11 * SCALE[s]), (0, .025, 0)), mul(out(k * 72 + 15), .22 * SCALE[s])], .02 * SCALE[s], .005, "ink", (.4, .15), 3)
    for i in range((2, 4, 6, 7)[s]):
        yaw = i * GOLDEN
        f = i / 7
        axis = out(yaw)
        at = lambda t: add(mul(axis, .02 + (.06 + .24 * f) * SCALE[s] * t ** 1.6), (0, h * (1 - .33 * f) * t, 0))
        p.stem([at(0), at(.45), at(.85)], .015, .009, "ink", (.3, .75), 4)
        for k in range(1 + s):
            t = .4 + .14 * k
            p.leaf(at(t), add(out(yaw + 150 * k + 60, .7), mul(axis, .3)), .1 + .1 * SCALE[s], .045 + .03 * SCALE[s], "ink", (.3, .8), 2, .3, "lance")
        p.leaf(at(.83), add(mul(axis, .35), UP), h * .22 + .05, .05 + .035 * SCALE[s], "ink", (.4, 1), 2, .05, "lance")
    return p.fit(h, RADIUS)


def cave_needle(s):
    p = Plant(f"garden_cave_needle_s{s}")
    h = .78 * SCALE[s]
    for i in range((6, 12, 18, 26)[s]):
        f = (i + .5) / 26
        yaw = i * GOLDEN
        q = lambda: p.stem([mul(out(yaw), .07 * math.sqrt(f)), add(mul(out(yaw), .07 + .3 * f * SCALE[s]), (0, h * (1 - .45 * f) * p.r(.92, 1.03), 0))], .0125, .0015, "needle", (.05, 1), 3)
        if i % 3 == 2:
            with p.detail(): q()
        else: q()
    return p.fit(h, RADIUS)


def crown_bladderweed(s):
    p = Plant(f"garden_crown_bladderweed_s{s}")
    h = 2.56 * SCALE[s]
    at = lambda t: (.05 * math.sin(t * 6), h * t, .05 * math.cos(t * 5) - .05)
    p.stem([at(k / 7) for k in range(8)], .024, .012, "crown", (.05, .6), 5)
    for k in range(5): p.stem([(0, .06, -.0), add(mul(out(k * 72), .08), (0, .03, 0)), mul(out(k * 72 + 20), .16)], .018, .006, "crown", (.35, .1), 3)
    n = 5 + 4 * s
    for i in range(n):
        t = .1 + .78 * i / (n - 1)
        yaw = i * GOLDEN
        c = at(t)
        reach = (.17 + .1 * SCALE[s]) * (1.1 - .3 * t)
        p.leaf(c, out(yaw, .55), reach, .085 + .02 * s, "olive", (.15 + .3 * t, .6 + .35 * t), 2, .15, "lance")
        if s > 0:
            b = add(c, mul(out(yaw + 70, .35), .062))
            p.stem([c, b], .006, .006, "crown", (.4, .5), 3)
            p.bead(b, .018 + .009 * s, "crown", (.2, 1), 1.35, 5)
    for k in range(5 + s):
        d = out(360 * k / (5 + s), 1.5)
        p.leaf(at(1), d, .1 + .14 * SCALE[s], .05 + .03 * SCALE[s], "crown" if s == 3 else "olive", (.35, 1), 2, .25, "lance")
    if s == 3: p.bead(add(at(1), (0, .035, 0)), .06, "gold", (.3, 1), 1.1, 7)
    return p.fit(h, RADIUS)


def candle_thread(s):
    p = Plant(f"garden_candle_thread_s{s}")
    h = .56 * SCALE[s] + .02
    for i in range((5, 9, 14, 19)[s]):
        f = (i + .5) / 19
        yaw = i * GOLDEN
        axis = out(yaw)
        top = add(mul(axis, .04 + .28 * f * SCALE[s]), (0, h * (1 - .4 * f) * p.r(.9, 1.03), 0))
        def thread():
            p.stem([mul(axis, .06 * math.sqrt(f)), add(mul(top, .5), (0, h * .08, 0)), top], .0065, .0045, "marsh" if s < 2 else "olive", (.15, .85), 3)
            if s >= 2 or i % 2: p.bead(top, .009 + .0045 * s, "candle", (.35, 1), 2.4, 4)
        if i % 3 == 2:
            with p.detail(): thread()
        else: thread()
    return p.fit(h, RADIUS)


def scarlet_brinebrush(s):
    """A small red tree of stiff branches, bristling at the ends."""
    p = Plant(f"garden_scarlet_brinebrush_s{s}")
    h = .86 * SCALE[s]
    ends = []

    def branch(a, d, length, r, depth):
        b = add(a, mul(norm(d), length))
        tone = .75 - .17 * depth
        p.stem([a, add(mix(a, b, .5), mul(out(p.r(0, 360)), length * .05)), b], r, r * .65, "scarlet", (tone - .18, tone), 4 if depth else 3)
        if depth == 0:
            ends.append((b, norm(d)))
            for k in range(5):
                q = lambda: p.leaf(mix(a, b, .5 + .1 * k), add(norm(d), out(k * GOLDEN, .1)), .075 * (.5 + .5 * SCALE[s]), .022, "scarlet", (.55, 1), 1, 0, "lance", 0)
                if k % 2:
                    with p.detail(): q()
                else: q()
            return
        turn = p.r(0, 360)
        for k in range(3):
            branch(mix(a, b, .62 + .19 * k), add(mul(norm(d), .9), out(turn + 120 * k, .12)), length * .7, r * .66, depth - 1)
    depth = (0, 1, 2, 2)[s]
    branch((0, 0, 0), (0, 1, 0), h * .4, .012 + .014 * SCALE[s], depth)
    if s > 0:
        for i in range(1 + s): branch(mul(out(i * 120), .02), out(i * 120 + 40, 1.2), h * .34, .01 + .008 * SCALE[s], depth - 1)
    if s == 3:
        for c, d in ends[::2]: p.flower(add(c, mul(d, -.01)), add(d, mul(UP, .6)), 5, .062, .048, "salt", "sun", .4, (.35, 1))
    return p.fit(h, RADIUS)


KINDS = [copperroot, brushbean, goldcap_squash, loomflax, rime_turnip, deeplamp_cap, brook_ribbon, pebblewort, brine_lace, tide_kelp,
         anchor_cress, button_lily, bluewater_moss, glassleaf_eelgrass, salt_buttons, mirror_fan, pearlwort, silt_fan, coldstream_tassel,
         inkroot, cave_needle, crown_bladderweed, candle_thread, scarlet_brinebrush]


def models():
    return [kind(s).fit(None, RADIUS) for kind in KINDS for s in STAGES]
