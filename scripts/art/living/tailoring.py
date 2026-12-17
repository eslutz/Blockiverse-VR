"""Parametric tailoring in centimetres. Cloth, edging, buttons and gear
share a fitting surface and the same deformation across the waist.
"""

import numpy as np
from anatomy import loft, pebble
from studio import (
    BONES,
    METAL,
    SATIN,
    SKIN,
    angles,
    bell,
    curve,
    fade,
    mix,
    pi,
    rgb,
    sides,
    vec,
)
from wardrobe import (
    ARCHIVE,
    BAKER,
    BEN,
    BRAM,
    DELLA,
    DYES,
    GARDEN,
    IRI,
    KATE,
    LAMP,
    MARA,
    MASON,
    NELL,
    NET,
    OWEN,
    POND,
    PORTER,
    RUINS,
    SHOP,
    TESS,
    VILLAGE_MEN,
    dyes,
)

GOLD = "eeb756"
HIDE = "794026"
EDGE = "bc743c"
LINEN = "f6ddae"
BERRY = "ab4d69"
# Shoulder, chest width/depth, waist width/depth, hip, arm, neck, leg.
CUTS = {
    MARA: (17.82, 19.28, 11.37, 14.86, 10.57, 22.79, 6.32, 5.72, 1.215),
    OWEN: (23.49, 26.41, 18.61, 26.37, 20.74, 25.47, 7.35, 8.24, 1.414),
    TESS: (19.87, 18.83, 11.71, 15.88, 10.57, 18.87, 5.73, 5.42, 1.08),
    BEN: (20.76, 18.94, 11.56, 15.25, 10.83, 16.71, 5.87, 5.48, 0.96),
    NELL: (18.82, 17.82, 10.8, 14.61, 10.11, 18.47, 5.44, 5.03, 0.99),
    BRAM: (23.42, 23.64, 14.53, 19.88, 13.84, 21.12, 7.76, 7.23, 1.25),
    IRI: (18.64, 17.76, 10.96, 14.82, 9.97, 16.13, 5.13, 5.32, 0.91),
    DELLA: (18.76, 17.25, 10.72, 13.65, 9.37, 18.41, 5.26, 5.21, 0.99),
    KATE: (20.31, 18.73, 11.54, 14.18, 9.56, 18.76, 6.32, 5.69, 1.07),
}
SIZES = (
    (17.88, 16.56, 10.46, 14.97, 10.05, 18.26, 5.08, 5.22, 0.98),
    (20.88, 19.79, 11.64, 16.88, 11.34, 18.74, 5.72, 5.91, 1.09),
    (18.82, 18.71, 11.79, 17.61, 12.04, 18.86, 5.24, 5.73, 0.96),
    (18.61, 18.09, 11.23, 15.71, 10.63, 19.05, 5.64, 5.44, 1.08),
    (17.07, 16.06, 9.79, 13.13, 8.94, 16.42, 4.65, 4.86, 0.89),
    (21.62, 21.44, 13.22, 19.21, 12.79, 20.25, 6.25, 6.43, 1.19),
)
COAT = {
    MARA: "1f716d",
    OWEN: "713f32",
    TESS: "496953",
    BEN: "315570",
    LAMP: "533745",
    PORTER: "786242",
    BAKER: "dbb48a",
    NET: "75a7ac",
    POND: "4f8779",
    MASON: "c6b497",
    ARCHIVE: "613c62",
    NELL: "475537",
    DELLA: "798253",
    IRI: "f0cf9f",
    BRAM: "413839",
    KATE: "812c39",
    GARDEN: "608747",
    SHOP: "2d6a7a",
    RUINS: "ab4d32",
}


def waist_weights(p):
    return ("Root", "Back", fade(p[..., 1], 89, 110))


def buckle(m, x, y, z, half=3.31, dy=2.38, shade=GOLD):
    p = [
        (x - half, y - dy + 0.51, z),
        (x - half + 0.48, y - dy, z),
        (x + half - 0.51, y - dy, z),
        (x + half, y - dy + 0.51, z),
        (x + half, y + dy - 0.51, z),
        (x + half - 0.51, y + dy, z),
        (x - half + 0.51, y + dy, z),
        (x - half, y + dy - 0.51, z),
        (x - half, y - dy + 0.51, z),
    ]
    m.strand(p, 0.43, shade, n=m.select(6, 4, 3), mat=METAL)
    if m.detail:
        m.strand(
            [(x - half - 0.25, y, z), (x + 0.39, y, z + 0.27)],
            0.29,
            shade,
            n=4,
            mat=METAL,
        )


class Pattern:
    def __init__(self, m, style):
        self.m = m
        name = self.name = m.name
        self.hero = name in DYES
        self.style = style
        self.male = name in (BRAM, IRI, OWEN, BEN) or (
            not self.hero and style in VILLAGE_MEN
        )
        self.skin = dyes(name, style)[0]
        self.coat = rgb(COAT[name]) * (
            1 if self.hero else [1.12, 0.86, 1.25, 1, 0.79, 0.92][style]
        )
        self.open = name in (NELL, DELLA, MARA, TESS)
        self.apron = name in (BRAM, SHOP)
        self.heavy = name in (BRAM, OWEN)
        self.guard = name == KATE
        self.cuffed = name in (MARA, OWEN, TESS, BEN)
        self.quality = m.lod if self.hero else min(2, m.lod + 1)
        a, b, d, w, r, h, g, k, l = CUTS.get(name, SIZES[style])
        self.shoulder, self.arm, self.neck, self.leg = a, g, k, l
        self.chest, self.waist, self.hip, self.belt = b, w, h, r
        self.sections = np.array(
            [
                (71, h + 0.84, 11.58 * l, -0.73),
                (80, h + 0.71, 11.91 * l, -0.81),
                (87, h - 0.07, 11.77 * l, -0.81),
                (94, w + 0.64, r + 0.62, -0.25),
                (98, w, r, 0),
                (103, w + 0.74, r + 0.58, 0.03),
                (110, b * 0.86, d * 0.94, -0.32),
                (116, b * 0.968, d * 1.04, -0.22),
                (121, b, d * 1.08, 0.17),
                (126, b * 1.034, d * 1.05, 0.11),
                (131, a + 0.46, d * 0.91, -0.47),
                (134, a - 0.73, d * 0.73, -0.58),
                (136.52, a * 0.67, d * 0.63, -0.39),
                (138.62, k + 1.11, k * 1.13, -0.28),
                (141.61, k, k * 1.12, -0.46),
                (146, k + 0.13, k * 1.16, -0.78),
                (151, k + 0.22, k * 1.17, -1.08),
            ]
        )
        self.bulk = 0 if self.male else (3.29 if self.hero else 2.03)
        if name == MARA:
            # Keep the ribs narrow under the blouse. The coat flares over
            # the hips, and the sash sits at the narrowest part of the waist.
            self.bulk = 5.04
            self.sections[2:8, 1:] = [
                (h - 1.36, 13.45, -0.92),
                (w + 1.44, r + 0.92, -0.31),
                (w, r, 0),
                (w - 0.27, r - 0.12, -0.04),
                (w + 1.04, r, -0.28),
                (b - 0.68, d, -0.31),
            ]
        elif name == OWEN:
            # The waistcoat buttons over a forward, rounded abdomen. Keep
            # the rear relatively upright and tuck in below the low belt.
            self.sections[:, 1:] = [
                (h + 0.48, 16.02, -1.05),
                (h + 0.86, 17.44, -0.56),
                (h + 0.77, 18.87, 0.27),
                (w - 0.32, r - 0.41, 1.83),
                (w, r, 2.32),
                (w + 2.01, r + 2.22, 3.39),
                (w + 2.63, r + 2.18, 3.41),
                (b + 1.68, d + 2.89, 2.42),
                (b, d + 0.86, 1.43),
                (b - 1.29, d - 1.59, 0.49),
                (a - 0.06, d - 4.87, -0.15),
                (a - 2.75, d - 7.57, -0.36),
                (a * 0.66, 9.84, -0.53),
                (k + 1.02, 8.83, -0.57),
                (k - 0.24, 8.21, -0.77),
                (k - 0.12, 8.14, -0.95),
                (k + 0.14, 8.51, -1.08),
            ]

    def q(self, a, b, c):
        if not self.hero and not self.m.detail and c >= 6:
            return max(4, round(c * 0.72))
        return (a, b, c)[self.quality]

    def radii(self, y):
        h = self.sections[:, 0]
        t = np.interp(y, h, np.linspace(0, 1, len(h)))
        return np.moveaxis(curve(self.sections[:, 1:], t), -1, 0)

    @staticmethod
    def guard_depth(x, y, cs):
        """Kate's body surface in centimetres, independent of clothing."""
        front = fade(cs, 0.04, 0.79)
        base = -1.84 * bell(y, 121.6, 9.94) * bell(x, 0, 14.3)
        q = np.hypot(x, 0.41)
        bridge = 1.56 * bell(y, 122.84, 3.19)
        q = np.hypot(q, bridge * bell(q, 0, 3.57))
        inner = 1.0 - 0.69 * bell(q, 0, 1.56 + 1.07 * fade(y, 124, 130))
        fullness = 6.49 * bell(q, 7.28, 7.71) * bell(y, 121.29, 7.74)
        upper = 1.34 * bell(q, 3.48, 3.4) * bell(y, 126.38, 3.31)
        fullness += upper * fade(q, 0.92, 2.0)
        fullness += (
            0.39 * bell(q, 2.23, 1.78) * bell(y, 125.6, 2.47) * fade(abs(x), 0.2, 1.53)
        )
        return front * (base + fullness * inner) * fade(y, 104, 111) * fade(y, 135, 131)

    def guard_panel(self, w, d, sn, cs, y):
        """Span the front between the two tangent points of each section."""
        # Half-distance between the contact points in the horizontal body
        # sections. The panel meets the sides tangentially and rounds to
        # the waist. Only the free edge of the V turns slightly inward.
        span = np.interp(
            y,
            [107, 110, 113, 115, 118, 121, 123, 126, 129, 132, 134],
            [0, 2.8, 4.8, 5.7, 6.4, 6.5, 6.0, 4.45, 4.9, 4.6, 0],
        )
        x = abs(sn) * w
        contact = np.maximum(x, span)
        tangent = np.minimum(cs, np.sqrt(1 - (span / w) ** 2))
        depth = d * tangent + self.guard_depth(contact, y, tangent)
        tension = np.maximum(0, 1 - (x / np.maximum(span, 0.01)) ** 2) ** 2
        front = fade(cs, 0.1, 0.84) * fade(y, 107, 115) * fade(y, 133, 130)
        ease = 0.12 * bell(x, 0, 9.5)
        turn = 1.65 * fade(y, 120.3, 123.86) * bell(x, 0, 3.6)
        return depth + front * (ease + tension * (0.06 - turn))

    def form(self, a, y, pad=0, *, skin=False):
        w, d, z = self.radii(y)
        sn = np.sin(a)
        cs = np.cos(a)
        x = (w + pad) * sn
        if self.guard:
            if skin:
                return vec(x, y, z + (d + pad) * cs + self.guard_depth(x, y, cs))
            return vec(x, y, z + self.guard_panel(w, d, sn, cs, y) + pad * cs)
        roll = (
            self.bulk
            * fade(cs, 0.02, 0.91)
            * bell(y, 120.23, 7.68)
            * (0.78 + 0.36 * bell(abs(x), 6.38, 4.26))
        )
        if self.open:
            # Fit each open jacket over the same layered linen construction.
            # The skin rounds back towards the sternum. The linen lies across
            # both sides and only turns inward at the free edge of the V.
            q = abs(w * sn)
            front = fade(cs, 0.15, 0.82)
            if skin:
                groove = 1.9 * bell(q, 0, 1.62 + fade(y, 126, 131))
                groove += 0.38 * bell(q, 0, 3.4)
                rounding = 0.36 * bell(q, 2.9, 1.72) * bell(y, 128.2, 2.6)
                roll += front * (
                    rounding - groove * bell(y, 127.7, 3.63) * fade(y, 123.5, 126.6)
                )
            else:
                span = 0.46 * bell(y, 120.2, 5.63) * bell(q, 0, 3.25)
                if self.name == MARA:
                    # Let the linen bridge the shallow gap beneath the V.
                    span += 0.56 * bell(y, 120.5, 6.18) * bell(q, 0, 3.79)
                lip = 0.42 * fade(y, 123.4, 125.8) * bell(q, 0, 2.61)
                rounding = 0.27 * bell(q, 3.8, 3) * bell(y, 126.8, 3)
                roll += front * (span + rounding - lip * fade(y, 132.5, 128))
        return vec(x, y, z + (d + pad) * cs + roll)

    def front(self, x, y, pad=0.4):
        w = self.radii(y)[0]
        return self.form(np.arcsin(np.clip(x / (w + pad), -0.991, 0.991)), y, pad)

    def edge(self, a):
        low = (
            122.96
            if self.guard
            else 125.1
            if self.open
            else 128.6
            if self.heavy
            else 129.32
        )
        y = (
            136.83
            - (136.83 - low) * np.maximum(0, 1 - abs(a) / 0.768) ** 1.35
            - 0.92 * fade(abs(a), 1.57, 3.14)
        )
        if self.name == MARA:
            # Gather the linen into a scoop. Keep the same centre height and
            # blend into the existing shoulders under the teal lapels.
            y -= (y - low) * bell(a, 0, 0.317)
        if self.open:
            # Run the blouse binding under the lapel before the shoulder
            # turns towards the neck. Avoid a hooked tip above the jacket.
            y -= 2.3 * fade(abs(a), 0.28, 0.71) * fade(abs(a), 1.7, 1.22)
        return y

    def seam(self, p, width, shade=GOLD, mat=METAL, **kw):
        """An applied cord. Weight by height rather than by station index."""
        self.m.strand(
            p,
            width,
            shade,
            n=self.q(6, 4, 3),
            mat=mat,
            weights=lambda p, u, v: waist_weights(p),
            **kw,
        )

    def neck_angles(self):
        # Kate's standing collar begins at 0.45 radians. Put the extra samples
        # inside this interval where the sternum and the V are visible.
        half = np.r_[
            np.linspace(0, 0.45, self.q(12, 8, 5), endpoint=False) ** 1.23 / 0.45**0.23,
            np.linspace(0.45, 1.45, self.q(8, 5, 4), endpoint=False),
            np.linspace(1.45, pi, self.q(10, 7, 5) + 1),
        ]
        return np.r_[-half[:0:-1], half]

    def lined_neck(self, seam, panel):
        # Continuous horizontal rings under the tunic. The skin is independent
        # of the V and keeps its own normals under the turned facing.
        m = self.m
        count = self.q(8, 6, 4) + 1
        # Keep a ring at the base of the neck in the low-detail blouse.
        # Otherwise the shoulder cuts across the necklace on a head turn.
        shoulder = (
            np.interp(
                np.linspace(0, 4, count),
                np.arange(5),
                [134, 136.52, 138.62, 141.61, 149.3],
            )
            if self.open
            else np.linspace(134, 149.3, count)
        )
        rows = np.r_[
            np.linspace(119.8, 134, self.q(15, 10, 6), endpoint=False),
            shoulder,
        ]
        a, y = np.meshgrid(seam, rows)
        x = np.sin(a) * self.radii(y)[0]
        clearance = self.q(0.23, 0.36, 0.69)
        if self.open:
            inset = clearance + self.q(0.12, 0.32, 0.74) * fade(abs(a), 0.19, 0.6)
            p = self.form(a, y, -inset * fade(y, 138, 134), skin=True)
            groove = (0.18 * bell(x, 0, 0.76) + 0.05 * bell(x, 0, 1.65)) * bell(
                y, 126.9, 2.95
            )
        else:
            p, groove = self.guard_skin(a, y, x, clearance)
        shadow = 0.17 * fade(y, 140, 148) + groove * fade(np.cos(a), 0, 1)
        m.surface(
            p,
            closed=True,
            mat=SKIN,
            color=rgb(self.skin) * (1 - shadow)[..., None],
            bones=("Back", "Head", 0.58 * fade(y, 138, 150)),
        )
        m.group("collar facing")
        top = self.edge(seam)
        if self.open:
            lining = self.form(seam, top - 0.94, -clearance - 1.09, skin=True)
        else:
            lining = self.guard_lining(seam, top, panel, clearance)
        m.surface(
            np.stack([panel, lining]),
            closed=True,
            swatch="shirt" if self.open else "leather",
            color="6d293f"
            if self.name == MARA
            else "b2946c"
            if self.open
            else "883942",
            bones="Back",
        )

    def guard_skin(self, a, y, x, clearance):
        # Hide the shoulder behind the standing collar at every distance.
        inset = clearance + self.q(1.23, 1.82, 2.32) * fade(abs(a), 0.42, 0.66)
        inset += (
            self.q(0.24, 0.63, 1.54) * fade(abs(a), 0.13, 0.44) * fade(y, 130.5, 125.8)
        )
        inset *= fade(y, 140, 138)
        p = self.form(a, y, -inset, skin=True)
        # Continue the skin forward just below the tip, behind the leather.
        # Keep the existing contours throughout the opening.
        under = fade(self.edge(a) - y, 0.1, 1.25) * fade(abs(a), 0.18, 0.075)
        overlap = 15.44 + 0.13 * abs(x) - clearance
        p[..., 2] += under * np.maximum(0, overlap - p[..., 2])
        groove = (0.23 * bell(x, 0, 0.76) + 0.055 * bell(x, 0, 1.98)) * bell(
            y, 124.4, 3.4
        )
        return p, groove

    def guard_lining(self, seam, top, panel, clearance):
        # The facing turns back inside the tunic at the point of the V.
        drop = 0.83 + 1.32 * bell(seam, 0, 0.12)
        lining = self.form(
            seam, top - drop, -clearance - self.q(0.54, 0.54, 0.76), skin=True
        )
        # Turn farther under on coarse meshes to close the gap between samples.
        turn_in = self.q(0.88, 1.01, 2.12)
        lining[:, 2] = mix(
            lining[:, 2], panel[:, 2] - turn_in, fade(abs(seam), 0.21, 0.09)
        )
        return lining

    def torso(self):
        m = self.m
        name = self.name
        m.group("tunic")
        m.bone = "Back"
        m.bone_at("Back", (0, 95.83, 0))
        m.bone_at("Trim", (0, 132, -7.5))
        n = self.q(44, 28, 16)
        if self.guard or self.open:
            a, v = np.meshgrid(
                self.neck_angles(), np.linspace(0, 1, self.q(24, 16, 10) + 1)
            )
        else:
            u, v = angles(n, self.q(22, 14, 9))
            a = (u - 0.5) * 2 * pi
        ymin = 96.02
        y = mix(ymin - 0.68 * np.cos(a * 2), self.edge(a), v)
        p = self.form(a, y)
        color = LINEN if self.open else self.coat
        if name == MARA:
            # Shallow pleats spread from the drawstring and disappear before
            # the smooth lower panel. The sewn edge stays on the facing.
            down = self.edge(a) - y
            gather = fade(abs(a), 0.46, 0.29) * fade(down, 8, 0)
            pleats = np.cos(44 * a / (1 + 0.041 * down))
            p[..., 2] += 0.117 * (1 - pleats) * gather * fade(down, 0, 1.35)
            color = rgb(BERRY) * (1 - gather * (0.045 + 0.16 * pleats))[..., None]
        m.surface(
            p,
            closed=True,
            color=color,
            swatch="shirt"
            if self.open or name == IRI
            else "leather"
            if self.guard
            else "cloth",
            bones=waist_weights(p),
        )
        m.group("neck")
        if self.guard or self.open:
            self.lined_neck(a[-1], p[-1])
        else:
            u, v = angles(n, self.q(11, 7, 5))
            a = (u - 0.5) * 2 * pi
            y = mix(self.edge(a), 149.3, v)
            p = self.form(a, y)
            m.surface(
                p,
                closed=True,
                color=rgb(self.skin) * (1 - 0.17 * fade(y, 140, 148))[..., None],
                mat=SKIN,
                bones=("Back", "Head", 0.58 * fade(y, 138, 150)),
            )
        if not self.open and not self.guard:
            self.seam(p[0], 0.49, self.coat * 1.28, SATIN)
        if self.open:
            self.jacket()
        elif not self.hero:
            # A bound neckline stays below the two apron straps. The
            # caretakers' and salvagers' scarves cover the same seam.
            if self.apron:
                self.seam(p[0], 0.38, self.coat * 1.28, SATIN)
        elif (
            not self.guard
            and self.name not in (BEN, OWEN)
            and (self.hero or self.m.detail)
        ):
            self.collar()
        if self.name == MARA:
            self.drawstring()
        elif m.detail and not self.apron and self.name not in (NET, BAKER, OWEN):
            m.bone = "Back"
            # The upper fastenings are hidden under Kate's leather strap.
            buttons = (
                (105, 111, 123)
                if self.open
                else range(105, 111 if self.guard else 124, 6)
            )
            for y in buttons:
                pebble(
                    m,
                    self.front(0, y, 0.31),
                    (0.51, 0.53, 0.46),
                    GOLD if self.hero else "cd985b",
                    mat=METAL,
                )

    def drawstring(self):
        """A bound neckline with a gathered centre and two short knotted ends."""
        m = self.m
        m.bone = "Back"
        cord = "f7c483"
        a = self.neck_angles()
        a = a[np.abs(a) < 0.78]
        self.seam(self.form(a, self.edge(a), 0.11), 0.5, "8c344e", SATIN)
        self.seam(self.form(a, self.edge(a) - 0.11, 0.46), 0.19, cord, SATIN)
        top = self.edge(0) - 0.27
        if m.detail:
            for side in (-1, 1):
                # Silk cords follow the front instead of cutting through folds.
                t = np.linspace(0, 1, self.q(9, 6, 4))
                x = side * (0.26 + 1.48 * t + 0.31 * np.sin(1.6 * pi * t))
                y = top - (4.85 + 0.76 * side) * t
                line = self.front(x, y, 0.51 - 0.29 * t)
                self.seam(line, 0.155, cord, SATIN)
                pebble(m, line[-1], (0.34, 0.51, 0.33), GOLD, mat=METAL)
        pebble(m, self.front(0, top, 0.56), (0.73, 0.6, 0.52), GOLD, mat=METAL)

    def collar(self):
        m = self.m
        m.bone = "Back"
        for s in [-1, 1]:
            u, v = angles(self.q(5, 4, 2), self.q(8, 5, 3))
            a = s * mix(0.088, 0.97, u)
            y = mix(
                self.edge(a) - 3.61 * (1 - u) * np.sin(pi * u), 138.34 + 1.72 * u, v
            )
            p = self.form(a, y, 0.58 + 0.83 * np.sin(v * pi))
            m.surface(p, swatch="shirt", color=self.coat * 1.18, flip=s < 0)
            if self.hero and m.detail:
                self.seam(p[0], 0.23, self.coat * 1.49, SATIN)

    def opening(self, y):
        if self.name == MARA:
            return 0.315 + 0.31 * fade(y, 99, 78) + 0.28 * fade(y, 112, 136)
        if self.name == TESS:
            return 0.248 + 0.075 * fade(y, 98, 78) + 0.285 * fade(y, 112, 136)
        return 0.281 + 0.086 * fade(y, 99, 78) + 0.289 * fade(y, 114, 136)

    def jacket(self):
        m = self.m
        m.group("coat")
        u, v = angles(self.q(40, 26, 18), self.q(24, 16, 12))
        # Concentrate the top rings at the shoulder where the coat turns.
        v += 0.42 * v * (1 - v)
        y = mix(
            76.21 - 1.94 * np.cos(u * 2 * pi) + 2.83 * fade(abs(u - 0.5), 0.4, 0.5),
            135.57,
            v,
        )
        a = mix(self.opening(y), 2 * pi - self.opening(y), u)
        sweep = fade(y, 101, 75)
        if self.name == MARA:
            # Let the coat flare over the two hips, cut back from the apron.
            y += sweep * (2.3 + 1.3 * np.cos(6 * a))
            sweep *= 1.7 + 1.46 * np.sin(a) ** 2 + 0.35 * np.cos(9 * a)
        pad = 1.18 + 0.63 * sweep
        if self.name == MARA:
            # Compress the coat and its piping together under the apron ties.
            waist = fade(y, 87, 93.4) * fade(y, 102, 98.5)
            pad -= 0.93 * fade(np.cos(a), 0.5, 0.74) * waist
        p = self.form(a, y, pad)
        m.surface(p, swatch="cloth", color=self.coat, bones=waist_weights(p))
        # Fold the top edge inward against the shoulder. At the collar,
        # the lapel and strap sit on this facing.
        inside = self.form(a[-1], y[-1] + 0.37, -0.33)
        m.surface(
            np.stack([p[-1], inside]),
            swatch="cloth",
            color=self.coat * 1.02,
            bones="Back",
        )
        # A single binding turns the corners of the coat. Close both front
        # returns onto the top facing so the tip cannot float over the blouse.
        border = np.vstack([p[:-1, 0], p[-1], p[-2::-1, -1]])
        self.seam(border, 0.39, self.coat * 1.26, SATIN)
        self.seam(p[0], 0.46, self.coat * 1.26, SATIN)
        for k in [0, -1]:
            lining = self.form(a[:, k], y[:, k], -0.33)
            lining[-1] = inside[k]
            side = np.stack([p[:, k], lining], axis=1)
            m.surface(
                side,
                swatch="cloth",
                color=self.coat * 0.92,
                flip=k == 0,
                bones=waist_weights(side),
            )
        for s in [-1, 1]:
            # Turn a lapel back from the front edge, rolling up the collar.
            u, v = angles(self.q(6, 4, 3), self.q(14, 9, 6))
            y = mix(114.24 + 2.1 * u, 135.49 - 0.93 * u, v)
            a = s * (
                self.opening(y) + (0.02 + 0.48 * np.sin(pi * v * 0.93) ** 1.23) * u
            )
            p = self.form(a, y, 1.45 + 0.26 * u + 0.24 * v**4 + 0.58 * np.sin(u * pi))
            roll = fade(v, 0.84, 1)
            # Ease the lapel into the corner instead of leaving an open notch.
            lapel_end = self.form(s * (self.opening(135.57) + 0.096 * u), 135.57, 1.18)
            p = mix(p, lapel_end, roll[..., None])
            m.surface(p, color=self.coat * 1.18, swatch="cloth", flip=s < 0)
            binding = "ebba63" if self.name == MARA else self.coat * 1.52
            self.seam(p[:, -1], 0.28, binding, SATIN)
            if m.detail or self.name == MARA:
                for y in [111.5, 117] if self.name == MARA else [82, 91, 111.5, 117]:
                    m.bone = "Back" if y > 100 else "Root"
                    pebble(
                        m,
                        self.form(s * (self.opening(y) + 0.163), y, 1.97),
                        (0.81, 0.86, 0.63),
                        GOLD,
                        mat=METAL,
                    )
            # A stitched cuff around the opening of the cotton shirt.
            if self.name != MARA:
                front = self.neck_angles()
                a = front[(front >= 0) & (front < 0.85)] * s
                self.seam(self.form(a, self.edge(a), 0.11), 0.44, LINEN, SATIN)

    def waistband(self):
        m = self.m
        m.group("belt")
        m.bone = "Root"
        u, v = angles(self.q(36, 23, 14), self.q(6, 4, 3))
        a = (u - 0.5) * 2 * pi
        y = 97.9 + (v - 0.5) * (7.11 if self.guard else 5.61) + 0.41 * np.cos(a * 2)
        layered = self.apron or self.name in (NET, BAKER)
        pad = (2.05 if self.open else 1.96 if layered else 0.73) + 0.34 * np.sin(pi * v)
        p = self.form(a, y, pad)
        m.surface(
            p,
            color="754025" if not self.guard else "572d20",
            swatch="belt",
            closed=True,
            bones=waist_weights(p),
        )
        if self.name == MARA:
            # Turn the bottom of the leather over the gathered apron waist.
            inside = self.form(a[0], y[0] + 0.08, 0.72)
            fold = np.stack((inside, p[0]))
            m.surface(
                fold,
                closed=True,
                color="59301d",
                swatch="belt",
                bones=waist_weights(fold),
            )
        z = self.front(0, 98, (2.94 if self.open else 2.81 if layered else 1.55))[2]
        start = len(m.parts)
        buckle(
            m, 0, 98.23, z, 4.2 if self.guard else 3.44, 2.81 if self.guard else 2.37
        )
        if self.name == OWEN:
            # Tip the frame and its pin as a unit to clear the curved belt.
            for points, *_ in m.parts[start:]:
                h, depth = points[:, 1] - 98.23, points[:, 2] - z
                points[:, 1] = 98.23 + 0.89 * h - 0.456 * depth
                points[:, 2] = z + 0.69 + 0.456 * h + 0.89 * depth
        if m.detail:
            for i in range(3):
                pebble(
                    m,
                    self.form(
                        0.31 + i * 0.14,
                        98.12,
                        2.5 if self.open else 2.31 if layered else 1.15,
                    ),
                    (0.21, 0.23, 0.24),
                    "281614",
                )

    def trousers(self):
        m = self.m
        m.group("breeches")
        m.bone = "Root"
        pant = {
            NELL: "653922",
            BRAM: "4d3b32",
            IRI: "463d40",
            DELLA: "805136",
            KATE: "49302d",
            TESS: "484428",
            MARA: "713535",
            BEN: "504441",
            OWEN: "4b3a36",
        }.get(self.name, "554036")
        joining = None
        for s in [-1, 1]:
            l = self.leg
            leg = sides(s) + "Leg"
            knee = sides(s) + "Foot"
            foot = sides(s) + "Ankle"
            x = self.hip * 0.516
            f = x + 2.31 * l
            k = x + 1.15 * l
            if self.name == MARA:
                # A light-footed serving stance. Bring the knees and the
                # matching pivots in under the hips rather than splaying out.
                f, k = x - 0.48, x - 1.42
            m.bone_at(leg, (s * x, 82, 0.01))
            m.bone_at(knee, (s * k, 45, 2.12))
            m.bone_at(foot, (s * f, 7.62, 0.23))
            # Soft fullness at the boot top, a break at the knee and a
            # fitted thigh. A single skin carries both sides of the bend.
            high = self.guard or self.name in (DELLA, TESS, BEN)
            top = 32.34 if high else 22.81

            contact = self.leg_panel(s, x, f, k, top, pant)
            if joining is None:
                joining = contact
            else:
                m.seams.append((joining, contact))
            m.bone = knee
            if self.guard:
                # Formed leather knee with an inlaid ridge.
                m.oval(
                    (s * k, 45, 6.07),
                    (6.77, 7.44, 4.31),
                    self.q(13, 8, 6),
                    self.q(9, 6, 4),
                    color="653426",
                    swatch="leather",
                )
                m.strand(
                    [
                        (s * (k + 5.91), 47.43, 7.47),
                        (s * (k + 2.73), 50.23, 8.14),
                        (s * k, 51.26, 8.51),
                        (s * (k - 2.73), 50.23, 8.14),
                        (s * (k - 5.91), 47.43, 7.47),
                    ],
                    0.38,
                    "c69045",
                    4,
                )
            self.boot(s, foot, f, k, top)

    def boot(self, s, foot, f, k, top):
        m = self.m
        l = self.leg
        dark = self.name in (KATE, BRAM, SHOP, RUINS)
        leather = "633325" if dark else "95552d"
        band = "854531" if dark else "b4713f"
        x = s * f
        loft(
            m,
            [
                (x, 6.05, 0.29, 4.74 * l, 6.06 * l),
                (x, 10.77, 0.53, 5.11 * l, 5.9 * l),
                (x, 14.97, 0.05, 5.16 * l, 5.75 * l),
                (x, top - 0.49, 0.22, 6.72 * l, 6.71 * l),
                (x, top + 0.72, 0.31, 6.96 * l, 6.78 * l),
            ],
            n=(14, 10, 7) if self.hero else (10, 8, 6),
            k=(8, 6, 4),
            color=leather,
            swatch="leather",
        )
        for i in range(2 if m.detail and self.hero and not self.cuffed else 1):
            y = top - 1.14 - i * (12.64 if self.guard else 7.25)
            r = (6.97 - 1.28 * i) * l
            loft(
                m,
                [
                    (x, y - 2, 0.16, r - 0.51, r - 0.23),
                    (x, y - 1.62, 0.12, r + 0.38, r + 0.33),
                    (x, y + 1.71, 0.12, r + 0.41, r + 0.41),
                    (x, y + 2.06, 0.12, r - 0.53, r - 0.48),
                ],
                n=(13, 9, 7),
                k=(4, 3, 3),
                swatch="belt",
                color=band,
            )
            if self.hero and m.detail:
                buckle(m, x + s * r * 0.45, y, r + 0.21, 1.63, 1.23, "cc883f")
        if not dark and (m.detail or self.name in (MARA, OWEN)):
            loft(
                m,
                [
                    (
                        x,
                        top,
                        0.15,
                        (6.64 if self.cuffed else 5.92) * l,
                        (6.66 if self.cuffed else 6.12) * l,
                    ),
                    (x, top + 2, 0.18, 7.41 * l, 7.51 * l),
                    (x, top + 3.8, 0.18, 7.28 * l, 7.43 * l),
                    (x, top + 4.27, 0.18, 5.32 * l, 5.33 * l),
                ],
                k=(3, 3, 2),
                n=(14, 10, 6),
                swatch="weave" if self.name == TESS else "shirt",
                color="dcac61" if self.name == TESS else "e5c291",
            )
        m.bone = foot

        def toe(p, u, v):
            p[..., 0] += s * 0.119 * p[..., 2]
            return p

        u, v = angles(self.q(16, 10, 7), 1)
        a = (u - 0.5) * 2 * pi
        r = 1 - 0.999 * v
        p = vec(
            x + 5.82 * l * r * np.sin(a), 0.004 * v, (4.9 + 11.55 * r * np.cos(a)) * l
        )
        m.surface(toe(p, u, v), closed=True, color="351f1a", flip=True)
        for sole in (True, False):
            rows = (
                [
                    (0, 0, 4.9, 5.81, 11.54),
                    (0, 0.55, 4.82, 6.04, 11.97),
                    (0, 2.24, 4.74, 6.16, 12.08),
                    (0, 2.67, 4.7, 5.92, 11.64),
                ]
                if sole
                else [
                    (0, 1.73, 4.83, 5.87, 11.32),
                    (0, 3.57, 4.89, 6.09, 11.79),
                    (0, 5.76, 4.76, 5.92, 11.41),
                    (0, 7.71, 4.03, 5.42, 9.73),
                    (0, 9.21, 1.77, 4.97, 6.83),
                    (0, 12.42, 0.15, 4.61, 5.23),
                ]
            )
            loft(
                m,
                [(x, y, z * l, r * l, d * l) for _, y, z, r, d in rows],
                n=(16, 10, 7) if self.hero else (10, 8, 6),
                k=(4, 3, 3) if sole else (8, 6, 4),
                swatch="belt" if sole else "leather",
                color="412320" if sole else leather,
                deform=toe,
            )
        if self.hero and m.detail:
            for i in range(0 if self.name in (TESS, OWEN) else 3):
                y = 9.54 + 2.1 * i
                z = (7.29 if not i else 6.53) * l
                m.strand(
                    [
                        (x - 2.43, y, z - 0.64),
                        (x, y + 0.71, z + 0.21),
                        (x + 2.47, y + 1.62, z - 0.71),
                    ],
                    0.21,
                    "d29d62",
                    4,
                )
                m.strand(
                    [
                        (x + 2.43, y, z - 0.64),
                        (x, y + 0.68, z + 0.05),
                        (x - 2.47, y + 1.62, z - 0.71),
                    ],
                    0.21,
                    "cf9554",
                    4,
                )
        m.bone = "Root"

    def leg_panel(self, s, x, f, k, top, pant):
        """Continuous trousers from the cuff up to the waistband.

        Unroll the outer three quarters of the thigh into half the hips.
        The inside quarter ends in a saddle shared with the other leg.
        Welding the lighting across these UV splits keeps the centre soft.
        """
        m = self.m
        l = self.leg
        shape = [
            (f, top - 4.21, 0.61, 4.06, 4.21),
            (f, top - 0.43, 0.67, 5.32, 5.56),
            (f - 0.21, top + 1.53, 0.64, 6.71, 6.59),
            (f - 0.31, top + 4.06, 0.68, 6.39, 6.43),
            (k, 42, 1.32, 5.92, 5.89),
            (k, 45.36, 2.13, 5.74, 6.01),
            (k, 49.64, 1.76, 6.58, 6.83),
            (x + 0.61, 55.8, 1.19, 7.22, 7.78),
            (x + 0.36, 64, 0.51, 8.01, 8.61),
            (x, 72.13, -0.28, 8.33, 9.18),
            (x, 78, -0.46, 8.71, 9.63),
            (x, 84, -0.71, 8.92, 10.02),
        ]
        if self.cuffed:
            # Tuck the leg below both the leather band and the rolled lining.
            shape[2:4] = [
                (f - 0.07, top + 1.53, 0.26, 5.72, 5.65),
                (f - 0.21, top + 4.06, 0.44, 6.18, 6.1),
            ]
        if self.name == MARA:
            shape[7:9] = [
                (x - 0.97, 55.8, 1.19, 7.6, 7.96),
                (x - 0.49, 64, 0.51, 8.29, 8.88),
            ]
        # At the inseam, keep the two legs separate until the saddle.
        n = m.select(20, 12, 8) if self.hero else m.select(12, 8, 8)
        rings = m.select(22, 14, 10) if self.hero else m.select(13, 9, 7)
        upper = self.q(5, 4, 3)
        u, v = angles(n, rings + upper)
        t = v * (rings + upper)
        cx, y, cz, w, d = np.moveaxis(curve(shape, np.minimum(t / rings, 1)), -1, 0)
        y += np.maximum(0, t - rings) * 13.43 / upper
        ang = 2 * pi * u - pi * 0.25
        w = np.minimum(w * l, cx - 0.067)
        dx = cx + w * np.sin(ang)
        dz = cz + d * l * np.cos(ang)
        fwd = np.clip(u / 0.75, 0, 1)
        arc = self.form(s * fwd * pi, y)
        # Map the inner seam from the back to the front through the arch.
        inside = fade(u, 0.75, 1)
        arc[..., 2] = np.where(
            u > 0.75,
            mix(self.form(pi, y)[..., 2], self.form(0, y)[..., 2], inside),
            arc[..., 2],
        )
        arc[..., 1] -= 32.61 * inside * (1 - inside)
        rise = fade(y, 63.81, 84)
        p = mix(vec(dx * s, y, dz), arc, rise[..., None])
        h = p[..., 1]
        p[..., 2] += bell(y, 43.7, 9.8) * (
            0.74 * np.sin(0.84 * y + 0.94 * np.sin(3 * ang)) + 0.23 * np.cos(ang * 5)
        )
        p[..., 2] += (
            bell(y, 69.7, 8.53)
            * (0.52 * np.sin(0.63 * y + 0.82 * np.sin(3 * ang)))
            * np.cos(ang)
        )
        x0 = abs(p[..., 0])
        root = fade(h, 68.4, 85.61)
        root = mix(root, 1, fade(x0, 6.54, 0.01) * fade(y, 69.6, 83.97))
        bend = fade(y, 51.31, 38.92)
        side = sides(s)
        j = np.where(y < 56, BONES.index(side + "Foot"), BONES.index("Root"))
        fraction = np.maximum(root, bend)
        split = n * 3 // 4
        trough = rings + 1

        def grid(rows, cols):
            part = p[rows, cols]
            idx = m.offset + np.arange(part.shape[0] * part.shape[1]).reshape(
                part.shape[:2]
            )
            m.surface(
                part,
                color=pant,
                swatch="cloth",
                uv=(u[rows, cols], v[rows, cols]),
                bones=(side + "Leg", j[rows, cols], fraction[rows, cols]),
                flip=s < 0,
            )
            return idx

        outer = grid(slice(None), slice(None, split + 1))
        inner = grid(slice(None, trough), slice(split, None))
        m.seams.append((outer[:trough, 0], inner[:, -1]))
        m.seams.append((outer[:trough, -1], inner[:, 0]))
        return np.r_[outer[rings:, 0], inner[-1, 1:-1], outer[rings:, -1]]
