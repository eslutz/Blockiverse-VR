"""Shapes shared by every plant model. Standard library only.

Metres, +Y up, the plant's foot at the origin. Colour is a place on a ramp: each part names a row of
the palette and how bright it is there, 0 to 1. Faces carry a flag for fine parts, which the game
leaves out in distant chunks.
"""
import math
import random

STEPS = 16

# Dark to light. The row order is stored in every model file, so only append.
RAMPS = {
    "meadow": "17431f 2a7a30 4fae3e 9ad95a",
    "leaf": "153a22 27682f 439340 86c455",
    "olive": "2c3414 545f22 83903a b9bd63",
    "sage": "39492f 667a4d 98a873 cfd3a4",
    "straw": "6b4219 a8742b d9a94a f7dd8e",
    "wheat": "8a4d12 cc8419 f3b52f ffe27f",
    "ochre": "4c3418 846024 b78d3b dfbf6c",
    "frost": "214d4c 4a8986 a0cbc6 fbffff",
    "reed": "1f3f1c 416f2a 6f9b3b abc767",
    "cattail": "2e150b 552a13 7b4122 ab7145",
    "plume": "8f7657 c4aa81 ead7b0 fff6dd",
    "bark": "2c1a12 543221 805135 b07c50",
    "thorn": "4a1712 7f2c1c b14a2a dd8148",
    "berry": "5a0c18 a81a2a dc3340 ff8e86",
    "violet": "3b2473 6a44b8 9871e6 cdb6ff",
    "cream": "a88e63 dcc794 f7ebc6 ffffff",
    "sun": "a85a0c e8961a ffc53d fff0a0",
    "pine": "1e3524 38573a 5d7e51 97ae7b",
    "litter": "4f2410 8a431a bf6d2a e6a44e",
    "moss": "1c4021 34692f 57943f 94c25a",
    "lichen": "61806f 94b09c c5d8c6 f3faf0",
    # Garden crops, by their catalog tint.
    "copper": "77280f b04b1f e07a3c ffb377",
    "bean": "2a4a1d 4a7a30 78ac4b b7d980",
    "squash": "9a4b06 d98210 fbb021 ffde72",
    "flax": "263f8a 4467bd 6f93e4 bcd2ff",
    "rime": "6d4a93 a27ccb cdaaec f3e4ff",
    "lamp": "93400f d2702a f79a4c ffd29a",
    "gill": "a88b66 d8c09a f2e2c4 fffaea",
    "ribbon": "12492d 26774a 45a86d 93dcae",
    "pebble": "6b2120 a83e35 d2604f f3a28c",
    "gold": "7c4b12 b97b22 e8aa3c ffdd87",
    "kelp": "2f3f17 566f2a 7f9d49 bccb7e",
    "cress": "3f6417 709b2a abd650 e2f59a",
    "aqua": "0c5a50 1a8d7c 34c1a9 95eed9",
    "glass": "2f7f7b 5fb1aa 93dad2 dcfaf5",
    "salt": "a04f33 da7f55 ffac80 ffdcc2",
    "silver": "5b748a 8ba4b8 b9cedd f2f9ff",
    "pearl": "8d8259 bfb27f e9deb1 fffbe6",
    "silt": "5a3a20 8b6138 b98b5b e2c296",
    "tassel": "7ba5b5 aacddb d6eef6 ffffff",
    "ink": "35124a 662886 9a4cbc d59bef",
    "needle": "123a29 24613f 408a5f 84c395",
    "crown": "74481a ab7733 d6a25a f8d79b",
    "candle": "8f6413 c99526 eec350 fff0ac",
    "scarlet": "5e0f18 a12429 d23f3b ff8e78",
    "marsh": "173c33 2a6251 478d70 8cc4a0",
}
ROWS = list(RAMPS)


def ramp(name):
    stops = [[int(h[i:i + 2], 16) for i in (0, 2, 4)] for h in RAMPS[name].split()]
    out = []
    for i in range(STEPS):
        t = i / (STEPS - 1) * (len(stops) - 1)
        k = min(int(t), len(stops) - 2)
        out.append(tuple(round(a + (b - a) * (t - k)) for a, b in zip(stops[k], stops[k + 1])))
    return out


def add(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def mul(a, s): return (a[0] * s, a[1] * s, a[2] * s)
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def norm(a):
    n = math.sqrt(dot(a, a))
    return mul(a, 1 / n) if n > 1e-9 else (0.0, 1.0, 0.0)
def mix(a, b, t): return add(mul(a, 1 - t), mul(b, t))
def out(deg, y=0.0):
    return (math.cos(math.radians(deg)), y, math.sin(math.radians(deg)))

UP = (0.0, 1.0, 0.0)
GOLDEN = 137.508

# Half width along a leaf, as fractions of its widest point.
SHAPES = {
    "grass": lambda t: 1 - .55 * t - .45 * t ** 3,
    "strap": lambda t: min(1, .55 + 1.6 * t) * (1 - max(0, t - .72) ** 2 * 7),
    "lance": lambda t: math.sin(math.pi * min(1, .12 + t * .88) ** .8),
    "oval": lambda t: math.sin(math.pi * (.08 + .92 * t)) ** .7 if t < 1 else 0,
    "spoon": lambda t: .22 + .78 * max(0, math.sin(math.pi * max(0, t - .25) / .78)) if t > .3 else .22,
}


class Plant:
    def __init__(self, name):
        self.name = name
        self.rng = random.Random("blockiverse/" + name)
        self.points, self.normals, self.paint = [], [], []
        self.faces = []
        self.fine = False
        # How far normals lean to the sky. Upright leaves would otherwise read as dark walls.
        self.sky = .55

    def r(self, a, b): return self.rng.uniform(a, b)

    def detail(self):
        plant = self

        class Scope:
            def __enter__(self): self.was, plant.fine = plant.fine, True
            def __exit__(self, *_): plant.fine = self.was
        return Scope()

    def vert(self, p, n, row, shade):
        self.points.append(p)
        n = norm(add(mul(norm(n), 1 - self.sky), mul(UP, self.sky)))
        self.normals.append(n if n[1] > .12 else norm((n[0], .12, n[2])))
        self.paint.append((ROWS.index(row), max(0.0, min(1.0, shade))))
        return len(self.points) - 1

    def tri(self, a, b, c): self.faces.append((a, b, c, self.fine))
    def quad(self, a, b, c, d): self.tri(a, b, c); self.tri(a, c, d)

    def strip(self, path, width, side, row, shade=(.1, .9), shape="lance", crease=.0, split=.08):
        """A leaf along a path. A crease gives it a midrib and two differently lit halves."""
        n = len(path) - 1
        rings = []
        for i, p in enumerate(path):
            t = i / n
            tangent = norm(sub(path[min(n, i + 1)], path[max(0, i - 1)]))
            across = norm(sub(side, mul(tangent, dot(side, tangent))))
            face = norm(cross(across, tangent))
            if face[1] < 0: face = mul(face, -1)
            w = width * max(0, SHAPES[shape](t))
            s = shade[0] + (shade[1] - shade[0]) * t
            if i == n:
                rings.append([self.vert(p, face, row, s)])
            elif crease == 0:
                rings.append([self.vert(add(p, mul(across, -w)), add(face, mul(across, -.5)), row, s - split),
                              self.vert(add(p, mul(across, w)), add(face, mul(across, .5)), row, s + split)])
            else:
                mid = add(p, mul(face, -crease * w))
                rings.append([self.vert(add(p, mul(across, -w)), add(face, mul(across, .6)), row, s - split),
                              self.vert(mid, face, row, s - .16),
                              self.vert(add(p, mul(across, w)), add(face, mul(across, -.6)), row, s + split)])
        for a, b in zip(rings, rings[1:]):
            if len(b) == 1:
                for k in range(len(a) - 1): self.tri(a[k], b[0], a[k + 1])
            else:
                for k in range(len(a) - 1): self.quad(a[k], b[k], b[k + 1], a[k + 1])

    def blade(self, foot, yaw, height, reach, width, row, shade=(.05, .9), segments=3, droop=0.0,
              shape="grass", crease=.0, wave=0.0, twist=0.0, split=.08):
        """Rises from the foot, then leans out. Droop lets the tip fall again."""
        axis = out(yaw)
        side = out(yaw + 90 + twist)
        path = []
        for i in range(segments + 1):
            t = i / segments
            y = height * (t * (1 + droop) - droop * t ** 2.6)
            sway = math.sin(t * math.pi * 2.3 + yaw) * wave * t
            path.append(add(foot, add(mul(axis, reach * t ** 1.8), add((0, y, 0), mul(side, sway)))))
        self.strip(path, width / 2, side, row, shade, shape, crease, split)
        return path[-1]

    def leaf(self, foot, direction, length, width, row, shade=(.2, .85), segments=2, curl=.25, shape="oval", crease=.35, split=.09):
        """Leaves the foot along any direction and bends towards the ground by curl."""
        direction = norm(direction)
        side = cross(direction, UP)
        side = norm(side) if dot(side, side) > .001 else (1.0, 0.0, 0.0)
        path = [add(foot, add(mul(direction, length * t), (0, -curl * length * t * t, 0)))
                for t in (i / segments for i in range(segments + 1))]
        if segments == 1:
            path.insert(1, mix(path[0], path[1], .45))
        self.strip(path, width / 2, side, row, shade, shape, crease, split)
        return path[-1]

    def stem(self, path, r0, r1, row, shade=(.15, .7), sides=4):
        rings = []
        n = len(path) - 1
        for i, p in enumerate(path):
            tangent = norm(sub(path[min(n, i + 1)], path[max(0, i - 1)]))
            x = norm(cross(tangent, (1.0, 0.0, 0.0) if abs(tangent[1]) > .8 else UP))
            y = cross(tangent, x)
            r = r0 + (r1 - r0) * i / n
            s = shade[0] + (shade[1] - shade[0]) * i / n
            ring = []
            for k in range(sides):
                d = out(360 * k / sides + 20)
                around = add(mul(x, d[0]), mul(y, d[2]))
                ring.append(self.vert(add(p, mul(around, r)), around, row, s + .12 * d[0]))
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            for k in range(sides):
                j = (k + 1) % sides
                self.quad(a[k], b[k], b[j], a[j])

    def lathe(self, centre, profile, row, sides=7, ribs=0.0, turn=0.0, squash=1.0):
        """Profile is a list of (radius, height, shade) from top to bottom. A row name may follow."""
        rings = []
        for i, step in enumerate(profile):
            radius, y, s = step[:3]
            tint = step[3] if len(step) > 3 else row
            if radius <= .0001:
                rings.append([self.vert(add(centre, (0, y, 0)), UP if i == 0 else (0, -1, 0), tint, s)])
                continue
            above = profile[max(0, i - 1)]
            below = profile[min(len(profile) - 1, i + 1)]
            slope = below[0] - above[0]
            drop = above[1] - below[1]
            ring = []
            for k in range(sides):
                d = out(turn + 360 * k / sides)
                rr = radius * (1 - ribs * (k % 2))
                ring.append(self.vert(add(centre, (d[0] * rr, y, d[2] * rr * squash)), (d[0] * drop, slope, d[2] * drop), tint,
                                      s - (.22 * (k % 2) if ribs else 0) + .07 * d[0]))
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            for k in range(sides):
                j = (k + 1) % sides
                if len(a) == 1: self.tri(a[0], b[j], b[k])
                elif len(b) == 1: self.tri(a[k], a[j], b[0])
                else: self.quad(a[k], a[j], b[j], b[k])

    def bead(self, centre, r, row, shade=(.2, .95), tall=1.0, sides=5):
        """A berry, bud or seed."""
        lo, hi = shade
        if sides <= 4:
            self.lathe(centre, [(0, r * tall, hi), (r, 0, (lo + hi) / 2), (0, -r * tall, lo)], row, 4, turn=self.r(0, 90))
        else:
            self.lathe(centre, [(0, r * tall, hi), (r * .86, r * tall * .45, lo + (hi - lo) * .72),
                                (r * .8, -r * tall * .5, lo + (hi - lo) * .25), (0, -r * tall, lo)],
                       row, sides, turn=self.r(0, 72))

    def flower(self, centre, facing, petals, length, width, row, heart="sun", cup=.35, shade=(.35, .95), turn=0.0, bead=.3):
        facing = norm(facing)
        x = norm(cross(facing, (0.0, 0.0, 1.0) if abs(facing[1]) > .8 else UP))
        y = cross(facing, x)
        for k in range(petals):
            d = out(turn + 360 * k / petals)
            axis = add(mul(x, d[0]), mul(y, d[2]))
            side = cross(facing, axis)
            root = add(centre, mul(axis, length * .12))
            mid = add(centre, add(mul(axis, length * .62), mul(facing, cup * length * .45)))
            tip = add(centre, add(mul(axis, length), mul(facing, cup * length)))
            a = self.vert(root, facing, row, shade[0])
            b = self.vert(add(mid, mul(side, -width / 2)), facing, row, shade[1] - .22)
            c = self.vert(add(mid, mul(side, width / 2)), facing, row, shade[1])
            e = self.vert(tip, facing, row, shade[1] + .05)
            self.tri(a, b, c); self.tri(b, e, c)
        if bead: self.bead(add(centre, mul(facing, length * .1)), length * bead, heart, (.4, .95), .7, 4)

    def frond(self, foot, yaw, height, reach, pairs, span, width, row, shade=(.1, .95), droop=.3, rise=.35, spine=None, tip=True, shape="fern"):
        """A fern leaf: a thin spine and pairs of narrow leaflets, longest below the middle."""
        axis = out(yaw)
        side = out(yaw + 90)

        def at(t):
            y = height * (t * (1 + droop) - droop * t ** 2.4)
            return add(foot, add(mul(axis, reach * t ** 1.5), (0, y, 0)))
        path = [at(i / 3) for i in range(4)]
        self.strip(path, .011 + span * .03, side, spine or row, (shade[0], shade[1] * .75), "grass")
        for i in range(pairs):
            t = .2 + .75 * i / max(1, pairs - 1)
            p = at(t)
            forward = norm(sub(at(min(1, t + .05)), at(max(0, t - .05))))
            long = span * (math.sin(math.pi * (.2 + .72 * t)) if shape == "fern" else 1 - .6 * t)
            s = shade[0] + (shade[1] - shade[0]) * (.25 + .6 * t)
            for sign in (-1, 1):
                d = norm(add(mul(side, sign), add(mul(forward, .75), mul(UP, rise * .4))))
                end = add(p, mul(d, long))
                w = mul(forward, width * (1.1 - .5 * t))
                n = cross(d, forward)
                if n[1] < 0: n = mul(n, -1)
                mid = mix(p, end, .5)
                a = self.vert(p, n, row, s - .2)
                b = self.vert(add(mid, w), n, row, s + (.1 if sign > 0 else -.03))
                c = self.vert(sub(mid, mul(w, .6)), n, row, s - .06)
                e = self.vert(end, n, row, s + .25)
                self.tri(a, b, e); self.tri(a, e, c)
        if tip:
            end = at(1)
            self.leaf(at(.93), sub(end, at(.85)), span * .5, width * 2.2, row, (shade[1] - .2, shade[1]), 1, .1)

    def mound(self, radius, height, row, shade=(.1, .7), sides=9, lumps=.15, centre=(0, 0, 0)):
        """A low cushion of ground."""
        wob = [1 + self.r(-lumps, lumps) for _ in range(sides)]
        ring = lambda f, y, s: [self.vert(add(centre, (out(360 * k / sides)[0] * radius * f * wob[k], y * (1 + self.r(-lumps, lumps)),
                                                       out(360 * k / sides)[2] * radius * f * wob[k])),
                                          out(360 * k / sides, 1.0), row, s + self.r(-.09, .09)) for k in range(sides)]
        a = ring(1, .004, shade[0]); b = ring(.68, height * .72, (shade[0] + shade[1]) / 2)
        top = self.vert(add(centre, (0, height, 0)), UP, row, shade[1])
        for k in range(sides):
            j = (k + 1) % sides
            self.quad(a[k], b[k], b[j], a[j]); self.tri(b[k], top, b[j])

    # ---- limits -----------------------------------------------------------------------------

    @property
    def height(self): return max(p[1] for p in self.points)
    @property
    def radius(self): return max(math.hypot(p[0], p[2]) for p in self.points)

    def fit(self, height=None, radius=None):
        """Scales to a height and pulls stray tips inside a radius."""
        if height:
            s = height / self.height
            self.points = [(x, y * s, z) for x, y, z in self.points]
        if radius and self.radius > radius:
            s = radius / self.radius
            self.points = [(x * s, y, z * s) for x, y, z in self.points]
        self.points = [(x, max(0.0, y), z) for x, y, z in self.points]
        return self
