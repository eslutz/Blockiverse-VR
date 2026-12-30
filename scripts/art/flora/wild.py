"""Wild plants and ground cover. Every model stays inside its own block."""
import math
from kit import Plant, out, add, mul, sub, norm, mix, GOLDEN, UP

# A leaning tip may enter the next block by an eighth, as VoxelWorldRenderer expects. The mesh
# builder moves a plant by up to .12, so the model itself has to end at the block's edge.
RADIUS = .5
TALL = .97


def tuft(p, blades, height, reach, width, row, shade=(.02, .9), spread=.1, droop=.25, segments=3, core=.45, crease=0.0):
    """Tall blades in the middle, short ones leaning out around them."""
    for i in range(blades):
        f = (i + .5) / blades
        yaw = i * GOLDEN + p.r(-14, 14)
        h = height * (1.0 - .58 * f) * p.r(.9, 1.08)
        foot = mul(out(yaw), spread * math.sqrt(f))
        lift = p.r(-.1, .06)
        args = (foot, yaw, h, reach * (.2 + .8 * f), width * p.r(.85, 1.15), row, (shade[0], shade[1] + lift), segments, droop * (.4 + f))
        if i % 9 < 9 * core: p.blade(*args, crease=crease)
        else:
            with p.detail(): p.blade(*args, crease=crease)


def meadow_tuft():
    p = Plant("meadow_tuft")
    tuft(p, 15, .86, .36, .095, "meadow", droop=.35)
    return p.fit(.86, RADIUS)


def drygrass_tuft():
    p = Plant("drygrass_tuft")
    tuft(p, 14, .84, .3, .066, "straw", droop=.1, spread=.12)
    with p.detail():
        for i in range(3):
            yaw = 40 + i * 120
            # A round stalk that stays wide enough to see right up to the last seed.
            at = lambda t: add(mul(out(yaw), .03 + .13 * t * t), (0, (.9 - .07 * i) * t, 0))
            p.stem([at(0), at(.55), at(1)], .009, .006, "ochre", (.2, .7), 3)
            for k in range(4):
                a = at(1 - .045 * k)
                p.leaf(a, out(yaw + 180 * k + 40, .9), .075, .028, "straw", (.6, 1), 1, 0)
    return p.fit(.93, RADIUS)


def spike(p, foot, yaw, height, reach, stem_row, head_row, kind, size=1.0, shade=(.3, .95)):
    """A stalk that carries a head of grain, a cattail or a plume."""
    axis = out(yaw)
    at = lambda t: add(foot, add(mul(axis, reach * t * t), (0, height * t, 0)))
    if kind == "cattail":
        p.stem([at(0), at(.55), at(1)], .013, .009, stem_row, (.2, .75), 3)
        top = at(.96)
        r = .034 * size
        p.lathe(sub(top, (0, .2 * size, 0)), [(0, .2 * size, .95), (r * .85, .17 * size, .75), (r, .03 * size, .55), (0, 0, .15)], head_row, 6)
        with p.detail(): p.blade(add(top, (0, -.012, 0)), yaw, .075 * size, .0, .014, "straw", (.5, .9), 1)
        return
    p.stem([at(0), at(.5), at(.8)], .013, .009, stem_row, (.2, .75), 3)
    top = at(1)
    lean = norm(sub(at(1), at(.8)))
    if kind == "grain":
        rows = max(2, round(4 * size))
        for i in range(rows):
            c = add(at(.78), mul(lean, .058 * i * size))
            for k in range(3):
                d = out(yaw + 120 * k + 60 * (i % 2), .95)
                q = add(c, mul(d, .013 * size))
                p.leaf(q, d, .085 * size, .046 * size, head_row, (shade[0], shade[1]), 1, -.1, crease=.5)
        with p.detail():
            for k in range(3):
                p.blade(add(at(.78), mul(lean, .05 * rows * size)), yaw + 120 * k, .12 * size, .035, .012, head_row, (.7, 1), 1)
    else:
        for i in range(5):
            c = add(at(.72), mul(lean, .05 * i * size))
            for k in range(3):
                d = out(yaw + 120 * k + 55 * i, 1.5)
                p.leaf(c, d, (.12 - .012 * i) * size, .04 * size, head_row, (shade[0] + .08 * i, shade[1]), 1, .15)


def grain(name, stage):
    """Shoots, a leafy clump, green ears, then full gold heads."""
    p = Plant(name)
    height = (.3, .52, .74, .95)[stage - 1]
    leaves = (6, 9, 10, 11)[stage - 1]
    tuft(p, leaves, height * (.95 if stage < 3 else .66), .13 + .06 * stage, .05 + .008 * stage, "reed" if stage < 4 else "olive",
         (.12, .92), .05 + .015 * stage, .45)
    if stage >= 2:
        for i in range((0, 3, 5, 6)[stage - 1]):
            yaw = i * GOLDEN + 20
            f = i / 6
            spike(p, mul(out(yaw), .025 + .05 * f), yaw, height * (1 - .24 * f), .05 + .15 * f, "reed" if stage < 4 else "ochre",
                  ("reed", "reed", "olive", "wheat")[stage - 1], "grain", (.4, .52, .8, 1.06)[stage - 1],
                  (.45, .95) if stage < 4 else (.3, .95))
    return p.fit(height, RADIUS)


def reedgrass(name, stage):
    """New blades, a taller clump, then a stand with cattails."""
    p = Plant(name)
    height = (.36, .64, .96)[stage - 1]
    tuft(p, (8, 11, 12)[stage - 1], height * (1 if stage < 3 else .86), .12 + .07 * stage, .05 + .006 * stage, "reed", (.05, .9), .06 + .02 * stage, .12)
    if stage == 2:
        spike(p, (.02, 0, .01), 60, height * .95, .06, "reed", "olive", "cattail", .62)
    if stage == 3:
        for i in range(4):
            yaw = i * GOLDEN + 25
            spike(p, mul(out(yaw), .07), yaw, .96 - .1 * i, .06 + .04 * i, "reed", "cattail", "cattail", 1.05)
    return p.fit(height, RADIUS)


def salt_reed():
    p = Plant("salt_reed")
    tuft(p, 11, .68, .33, .062, "marsh", (.12, .95), .08, .3)
    for i in range(5):
        yaw = i * GOLDEN
        spike(p, mul(out(yaw), .05), yaw, .95 - .075 * i, .05 + .035 * i, "marsh", "plume", "plume", 1.0, (.25, .8))
    return p.fit(TALL, RADIUS)


def hanging_reed():
    """An arching crown whose leafy strands fall back to the ground."""
    p = Plant("hanging_reed")
    for i in range(3):
        p.stem([mul(out(i * 120), .045), add(mul(out(i * 120 + 40), .05), (0, .45, 0)), (0, .86, 0)], .02, .012, "olive", (.15, .6), 3)
    for i in range(11):
        yaw = i * 360 / 11 + p.r(-8, 8)
        axis = out(yaw)
        reach = p.r(.3, .43)
        drop = p.r(.42, .74)
        def at(t, axis=axis, reach=reach, drop=drop):
            rise = .1 * math.sin(math.pi * min(1, t * 2.2))
            return add(mul(axis, reach * (1 - (1 - t) ** 2.6)), (0, .84 + rise - drop * t ** 1.9, 0))
        fine = i % 3 == 2
        with_detail = p.detail() if fine else None
        if with_detail: with_detail.__enter__()
        p.strip([at(k / 4) for k in range(5)], .013, out(yaw + 90), "olive", (.3, .6), "strap")
        for k in range(6):
            t = .22 + k * .15
            c = at(min(1, t))
            s = 1 if k % 2 else -1
            d = add(mul(out(yaw + 90), .75 * s), add(mul(axis, .5), (0, -.55, 0)))
            p.leaf(c, d, .165, .09, "leaf", (.5 - .04 * k, .95 - .06 * k), 1, .15)
        if with_detail: with_detail.__exit__(None, None, None)
    return p.fit(TALL, RADIUS)


def canopy(p, centre, radii, count, row, size, shade=(.15, .9), core=True, flat=.0, fine_from=.6):
    """A dark heart wrapped in overlapping leaves, so a bush reads as solid from every side."""
    rx, ry, rz = radii
    if core:
        p.lathe(centre, [(0, ry * .72, shade[0] + .22), (rx * .6, ry * .32, shade[0] + .08), (rx * .64, -ry * .22, shade[0] - .05), (0, -ry * .62, 0)], row, 6, turn=p.r(0, 60))
    for i in range(count):
        y = 1 - 1.72 * (i + .5) / count
        ring = math.sqrt(max(0, 1 - y * y))
        d = out(i * GOLDEN + p.r(-9, 9))
        n = (d[0] * ring, y, d[2] * ring)
        # Shingled: each leaf starts high on the crown and drapes down over the one below.
        foot = add(centre, (n[0] * rx * .66, n[1] * ry * .66 + size * .22, n[2] * rz * .66))
        aim = (n[0] + d[0] * .3, .55 * y - .42 + flat, n[2] + d[2] * .3)
        s = shade[0] + (shade[1] - shade[0]) * (.5 + .5 * y)
        length = size * p.r(.88, 1.14)
        if i % 10 < 10 * fine_from: p.leaf(foot, aim, length, length * .74, row, (s - .24, s + .1), 1, .12)
        else:
            with p.detail(): p.leaf(foot, aim, length, length * .74, row, (s - .24, s + .1), 1, .12)


def surface(centre, radii, i, count, top=.8, span=1.15):
    y = top - span * (i + .5) / count
    ring = math.sqrt(max(0, 1 - y * y))
    d = out(i * GOLDEN + 33)
    return add(centre, (d[0] * ring * radii[0], y * radii[1], d[2] * ring * radii[2])), (d[0] * ring, y, d[2] * ring)


def berrybush(name, stage):
    """A sprig, a small shrub, first green berries, then a full bush in fruit."""
    p = Plant(name)
    height = (.28, .45, .62, .77, .9)[stage - 1]
    r = (.12, .19, .27, .34, .4)[stage - 1]
    foot = height * .16
    centre = (0, height * .5, 0)
    for i in range(min(4, 1 + stage)):
        yaw = i * GOLDEN
        p.stem([mul(out(yaw), .03 + .012 * stage), add(mul(out(yaw), r * .3), (0, foot + .03, 0)), add(mul(out(yaw), r * .42), centre)], .011 + .004 * stage, .008, "bark", (.2, .7), 4)
    radii = (r, height * .5, r)
    canopy(p, centre, radii, (12, 22, 34, 44, 52)[stage - 1], "leaf", (.14, .16, .175, .18, .185)[stage - 1])
    if stage >= 3:
        clusters = (0, 0, 7, 9, 12)[stage - 1]
        for i in range(clusters):
            c, n = surface(centre, (r * .98, radii[1] * .92, r * .98), i, clusters)
            for k in range(1 if stage == 3 else 3):
                q = add(c, mul(out(k * 120 + i * 50, .2 - .3 * (k == 1)), .031))
                size = (0, 0, .026, .032, .04)[stage - 1] * p.r(.9, 1.1)
                tint = "cress" if stage == 3 else "berry"
                if k < 1: p.bead(q, size, tint, (.2, .95), sides=5)
                else:
                    with p.detail(): p.bead(q, size, tint, (.2, .95), sides=4)
    return p.fit(height, RADIUS)


def sapling(name, stage):
    """Two leaves on a shoot, a whip with side twigs, then a small tree with its own crown."""
    p = Plant(name)
    height = (.42, .68, .95)[stage - 1]
    lean = .02 * stage
    p.stem([(0, 0, 0), (lean, height * .4, lean * .4), (0, height * .82, 0)], .017 + .006 * stage, .009, "bark", (.15, .75), 5)
    if stage == 1:
        for i in range(8):
            t = .45 + .07 * i
            p.leaf((0, height * min(.84, t), 0), out(i * GOLDEN, .5 + .06 * i), .2 - .008 * i, .115, "leaf", (.35, .95), 2, .25)
    elif stage == 2:
        for i in range(3):
            y = height * (.42 + .15 * i)
            d = out(i * GOLDEN + 20, .7)
            end = add((0, y, 0), mul(d, .16 - .02 * i))
            p.stem([(0, y, 0), end], .009, .006, "bark", (.3, .6), 3)
            canopy(p, end, (.1, .085, .1), 10, "leaf", .125)
        canopy(p, (0, height * .82, 0), (.13, .12, .13), 14, "leaf", .14)
    else:
        for i in range(4):
            y = height * (.36 + .1 * i)
            d = out(i * GOLDEN + 20, .62)
            end = add((0, y, 0), mul(d, .22 - .02 * i))
            p.stem([(0, y, 0), end], .012, .007, "bark", (.3, .6), 3)
            canopy(p, add(end, (0, .03, 0)), (.14, .1, .14), 12, "leaf", .135)
        canopy(p, (0, height * .77, 0), (.21, .19, .21), 26, "leaf", .16)
    return p.fit(height, RADIUS)


def wildflower_cluster():
    p = Plant("wildflower_cluster")
    for i in range(12):
        yaw = i * GOLDEN
        f = i / 12
        p.leaf(mul(out(yaw), .03 + .1 * f), out(yaw, 1.15 - .5 * f), .3, .085, "leaf", (.12, .85), 2, .35, "lance")
    blooms = [(.92, .03, 0, "violet", 5), (.74, .19, 75, "violet", 5), (.66, .22, 205, "violet", 5),
              (.52, .25, 310, "cream", 6), (.46, .27, 140, "cream", 6), (.6, .13, 260, "sun", 5), (.4, .3, 20, "cream", 6)]
    for i, (h, reach, yaw, tint, petals) in enumerate(blooms):
        axis = out(yaw)
        root = mul(axis, .035)
        top = add(mul(axis, reach), (0, h - .04, 0))
        middle = add(mul(axis, reach * .35), (0, h * .55, 0))
        p.stem([root, middle, top], .0085, .006, "leaf", (.2, .7), 3)
        size = .125 if tint == "violet" else .092
        p.flower(top, add(mul(axis, .55), UP), petals, size, size * .82, tint, "sun" if tint != "sun" else "wheat", .22, (.3, .82) if tint != "cream" else (.5, .95), yaw)
        with p.detail():
            p.leaf(middle, out(yaw + 100, .5), .12, .05, "leaf", (.3, .85), 1, .2)
            p.leaf(add(mul(axis, reach * .2), (0, h * .36, 0)), out(yaw - 90, .5), .13, .05, "leaf", (.25, .8), 1, .2)
    return p.fit(.94, RADIUS)


def twig(p, start, direction, length, radius, row, depth, ends, bend=.35):
    direction = norm(direction)
    mid = add(start, add(mul(direction, length * .55), (p.r(-bend, bend) * length * .3, 0, p.r(-bend, bend) * length * .3)))
    end = add(start, mul(direction, length))
    p.stem([start, mid, end], radius, radius * .55, row, (.2, .75), 4 if depth else 3)
    if depth == 0:
        ends.append((end, direction)); return
    base = p.r(0, 360)
    for k in range(3 if depth > 1 else 2):
        d = add(mul(direction, .85), out(base + k * (120 if depth > 1 else 180), .1))
        twig(p, mix(mid, end, .3 + .35 * k), d, length * .66, radius * .58, row, depth - 1, ends, bend)


def thornbrush():
    """Red, angular branches with hooked thorns and a few tough leaves."""
    p = Plant("thornbrush")
    ends = []
    for i in range(4):
        yaw = 25 + i * 90
        twig(p, mul(out(yaw), .025), out(yaw, 1.45 if i % 2 else 2.4), .42, .024, "thorn", 1, ends)
    twig(p, (0, 0, 0), (0.05, 1, 0), .56, .026, "thorn", 1, ends)
    for i, (end, d) in enumerate(ends):
        for k in range(4):
            p.leaf(add(end, mul(d, -.05 * k)), add(d, out(i * 60 + k * 95, .25)), .13, .078, "olive", (.2, .85), 1, .1)
        with p.detail():
            for k in range(2):
                q = add(end, mul(d, -.09 - .07 * k))
                p.leaf(q, add(out(i * 70 + k * 170), mul(d, .5)), .085, .022, "thorn", (.5, 1), 1, -.2, "lance", 0)
    return p.fit(.9, RADIUS)


def dune_sage():
    """Soft grey-green wands in a low dome, tipped with ochre seed."""
    p = Plant("dune_sage")
    for i in range(12):
        yaw = i * GOLDEN
        f = i / 12
        h = .84 - .42 * f + p.r(-.04, .04)
        reach = .06 + .34 * f
        axis = out(yaw)
        at = lambda t: add(mul(axis, .03 + reach * t ** 1.4), (0, h * t, 0))
        p.stem([at(0), at(.5), at(.95)], .011, .006, "ochre", (.1, .6), 3)
        for k in range(7):
            t = .28 + .1 * k
            def leaf(t=t, k=k): p.leaf(at(t), add(out(yaw + 137 * k, .75), mul(axis, .25)), .17 - .009 * k, .068, "sage", (.2 + .06 * k, .7 + .04 * k), 1, .05, "lance", .3)
            if k % 2 == 0: leaf()
            else:
                with p.detail(): leaf()
        p.bead(at(1), .02, "ochre", (.3, .95), 2.1, 4)
    return p.fit(.86, RADIUS)


def windroot_shrub():
    """Bent by the wind: gnarled roots, a leaning trunk and flat pads of dark leaf."""
    p = Plant("windroot_shrub")
    for i in range(5):
        yaw = i * 72 + 15
        p.stem([(0, .1, 0), add(mul(out(yaw), .1), (0, .055, 0)), add(mul(out(yaw), .24), (0, .004, 0))], .03, .01, "bark", (.6, .3), 4)
    p.stem([(0, .02, 0), (.05, .2, .02), (-.02, .4, 0), (.08, .58, .02)], .052, .024, "bark", (.2, .75), 5)
    pads = [((.1, .72, .02), .24), ((-.2, .54, .1), .19), ((.24, .47, -.12), .18), ((-.07, .44, -.23), .17), ((.06, .39, .25), .16)]
    for i, (c, r) in enumerate(pads):
        if i: p.stem([(0, .3 + .04 * i, 0), mix((0, .36, 0), c, .6), c], .02, .009, "bark", (.3, .65), 4)
        canopy(p, c, (r, r * .55, r), 17 if i == 0 else 12, "pine", .14, (.12, .95), flat=.1)
    return p.fit(.88, RADIUS)


def frost_fern():
    p = Plant("frost_fern")
    for i in range(9):
        inner = i < 3
        yaw = i * 120 + 20 if inner else (i - 3) * 60 + p.r(-7, 7)
        h, reach = (.86 - .08 * i, .12) if inner else (.47 + p.r(-.05, .06), .42)
        args = (mul(out(yaw), .03), yaw, h, reach, 7, .17 if inner else .19, .046, "frost", (.12, 1), .25 if inner else .6)
        if i % 3 == 2:
            with p.detail(): p.frond(*args)
        else: p.frond(*args)
    return p.fit(.88, RADIUS)


def fallen_leaves():
    """Curled leaves lying over each other, with a twig."""
    p = Plant("fallen_leaves")
    p.sky = .6
    rows = ["litter", "litter", "ochre", "thorn", "wheat"]
    for i in range(32):
        yaw = i * GOLDEN
        r = .43 * math.sqrt((i + .4) / 32)
        c = add(mul(out(yaw), r), (0, .008 + .0016 * (i % 9), 0))
        turn = p.r(0, 360)
        size = p.r(.18, .26)
        axis = out(turn)
        side = out(turn + 90)
        lift = p.r(.012, .05)
        row = rows[p.rng.randrange(len(rows))]
        s = p.r(.35, .72)
        path = [add(c, add(mul(axis, size * (t - .5)), (0, lift * abs(2 * t - 1) ** 1.6, 0))) for t in (0, .5, 1)]
        def leaf():
            a = p.vert(path[0], UP, row, s - .15)
            b = p.vert(add(path[1], add(mul(side, -size * .3), (0, lift * .7, 0))), mul(side, .6), row, s + .16)
            d = p.vert(add(path[1], add(mul(side, size * .3), (0, lift * .5, 0))), mul(side, -.6), row, s - .06)
            e = p.vert(path[2], UP, row, s + .12)
            m = p.vert(path[1], UP, row, s - .2)
            for f in ((a, b, m), (b, e, m), (e, d, m), (d, a, m)): p.tri(*f)
        if i % 3: leaf()
        else:
            with p.detail(): leaf()
    p.stem([(-.3, .012, .2), (-.02, .026, .1), (.24, .014, .22)], .011, .006, "bark", (.4, .7), 3)
    return p.fit(None, RADIUS)


def moss_carpet():
    """Soft cushions of different heights, with spore stalks on the crowns."""
    p = Plant("moss_carpet")
    p.sky = .4
    cushions = [(0, 0, .3, .082), (.27, .14, .2, .06), (-.24, .2, .21, .066), (-.22, -.24, .22, .058), (.2, -.25, .21, .072), (.02, .33, .16, .042), (-.36, -.02, .14, .038), (.38, -.08, .12, .036), (.02, -.4, .1, .03)]
    for i, (x, z, r, h) in enumerate(cushions):
        p.mound(r, h, "moss", (.12, .74 + p.r(-.08, .1)), 8 if r > .15 else 6, .13, (x, 0, z))
    for i in range(26):
        x, z, r, h = cushions[i % 6]
        d = mul(out(i * GOLDEN), r * p.r(.1, .62))
        c = (x + d[0], h * .72, z + d[2])
        with p.detail():
            p.blade(c, i * 77, p.r(.035, .06), .02, .03, "moss", (.55, 1), 1)
    for i in range(5):
        x, z, r, h = cushions[i]
        top = (x + .03, h + .07, z - .02)
        with p.detail():
            p.stem([(x + .02, h * .8, z - .02), top], .0035, .003, "thorn", (.5, .8), 3)
            p.bead(top, .0095, "copper", (.3, .95), 1.6, 4)
    return p.fit(None, RADIUS)


def snow_lichen():
    """Pale ruffled rosettes and small cups."""
    p = Plant("snow_lichen")
    p.sky = .5
    patches = [(0, .02, .2), (.29, .17, .14), (-.27, .2, .16), (-.25, -.22, .17), (.22, -.25, .17), (.03, .37, .1), (.03, -.4, .08), (.4, -.03, .08), (-.41, 0, .08)]
    for i, (x, z, r) in enumerate(patches):
        lobes = 8 if r > .12 else 6
        for ring in range(2 if r > .12 else 1):
            for k in range(lobes):
                yaw = 360 * k / lobes + 22 * ring + 31 * i
                long = r * (1 if ring == 0 else .6)
                p.leaf((x, .012 + .012 * ring, z), out(yaw, .16 + .5 * ring), long, long * .95, "lichen", (.15 + .1 * ring, .8 + .15 * ring), 1, .05 + .2 * ring, "spoon", .3)
    for i in range(9):
        x, z, r = patches[i % 5]
        d = mul(out(i * GOLDEN), r * .5)
        h = p.r(.045, .085)
        with p.detail():
            p.lathe((x + d[0], 0, z + d[2]), [(0, h * .82, .3), (.021, h, 1), (.007, h * .55, .5), (.009, .01, .25)], "lichen", 5)
    return p.fit(None, RADIUS)


def models():
    made = [berrybush("berrybush", 5)] + [berrybush(f"berrybush_s{i}", i) for i in range(1, 6)]
    made += [grain("grain_stalk", 4)] + [grain(f"grain_stalk_s{i}", i) for i in range(1, 5)]
    made += [reedgrass("reedgrass", 3)] + [reedgrass(f"reedgrass_s{i}", i) for i in range(1, 4)]
    made += [sapling("sapling", 1), sapling("sapling_s1", 2), sapling("sapling_s2", 3)]
    made += [meadow_tuft(), drygrass_tuft(), dune_sage(), frost_fern(), hanging_reed(), salt_reed(), thornbrush(), wildflower_cluster(), windroot_shrub()]
    made += [fallen_leaves(), moss_carpet(), snow_lichen()]
    return made
