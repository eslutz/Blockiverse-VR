"""Sculpted meadow and night silhouettes. Curves run from rump to withers,
paw to shoulder and chin to crown. Shared lofts keep skin weights continuous.
"""

from studio import (
    BONES,
    GLOW,
    HAIR,
    SATIN,
    angles,
    bell,
    columns,
    curve,
    fade,
    mix,
    np,
    pi,
    rgb,
    sides,
    unit,
    vec,
)


def torso(m, cat):
    m.bone = "Back"
    m.group("body")
    if cat:
        # Low slung cat, flexible waist, pronounced shoulder blades and a deep chest.
        path = [
            (0, 56, -51, 0.1, 0.1),
            (0, 56, -47, 10, 10),
            (0, 55, -41, 15.6, 15.5),
            (0, 54, -32, 17.36, 19.6),
            (0, 54, -21, 15.51, 17.54),
            (0, 54.4, -9, 14, 16.62),
            (0, 53.2, 4, 16.88, 21.15),
            (0, 53.98, 16, 18.8, 21.13),
            (0, 55.61, 28, 19.71, 21.72),
            (0, 57.77, 37, 17.71, 19.17),
            (0, 62.65, 43, 15.47, 17.31),
            (0, 64, 49, 12.5, 13.42),
            (0, 65, 55, 6.1, 9.6),
        ]

        def shape(p, u, v):
            x, y, z = columns(p)
            q = abs(x)
            blade = bell(z, 24, 12) * bell(q, 10.1, 5) * fade(y, 52, 71)
            y += 4.17 * blade - 2.03 * bell(z, -7, 18) * fade(y, 56, 76)
            x += np.sign(x) * 2.38 * blade
            return vec(x, y, z)
    else:
        path = [
            (0, 56, -45, 0.15, 0.2),
            (0, 56, -42, 12.62, 12.72),
            (0, 56.6, -36, 20.95, 22.21),
            (0, 56.9, -26, 26.89, 27.74),
            (0, 57.05, -13, 29.63, 29.87),
            (0, 57, 0, 30.61, 30.9),
            (0, 56.5, 14, 29.88, 30.18),
            (0, 57.22, 25, 27.24, 28.11),
            (0, 60.55, 34, 22.13, 24.3),
            (0, 66.65, 38, 16.51, 16.98),
            (0, 72.94, 39.48, 10.2, 11.39),
        ]

        def shape(p, u, v):
            a = 2 * pi * u
            ripple = np.cos(a * 13 + np.sin(v * 26)) + 0.77 * np.sin(
                v * 40 + 2.32 * np.sin(a * 9)
            )
            wave = (
                (ripple + 0.42 * np.sin(19 * a + v * 25))
                * (0.81 if m.near else 0.59)
                * np.sin(pi * v) ** 0.6
            )
            return (
                p
                + vec(np.sin(a), -np.cos(a), np.sin(v * 2 * pi) * 0.5) * wave[..., None]
            )

    def spine(p, u, v):
        back = fade(p[..., 2], -32, 22)
        if cat:
            return ("Root", "Back", back)
        # The last three sections travel with the nape during a deep bow.
        # Transition only after the torso has reached full Back influence.
        neck = v > 0.72
        return (
            np.where(neck, BONES.index("Back"), BONES.index("Root")),
            np.where(neck, BONES.index("Head"), BONES.index("Back")),
            np.where(neck, fade(v, 0.72, 0.97), back),
        )

    m.sweep(
        path,
        m.select(34 if cat else 48, 24, 14),
        m.select(27, 17, 10),
        axis=(0, 1, 0),
        deform=shape,
        swatch="body",
        weights=spine,
        caps=not cat,
    )
    m.bone_at("Back", (0, 53, -9) if cat else (0, 54, -6))


def leg(m, s, front, cat):
    m.group("foreleg" if front else "haunch")
    side = sides(s)
    arm = side + ("Arm" if front else "Leg")
    shin = side + ("Hand" if front else "Foot")
    ankle = side + ("Wrist" if front else "Ankle")
    x = s * ((13.56 if front else 13.1) if cat else 14.91)
    z = (31 if front else -32) if cat else (23 if front else -23)
    if cat:
        # A front carpal bend and a higher, rear-facing hock.
        if front:
            line = [
                (x, 4.6, z + 1, 3.51, 4.61),
                (x, 9, z + 0.15, 3.91, 4.72),
                (x, 14, z - 1.48, 3.72, 3.76),
                (x, 22, z - 2.41, 4.36, 4.92),
                (x, 31, z - 5.92, 5.42, 6.1),
                (x, 36, z - 8.88, 5.21, 6.39),
                (x, 42, z - 6, 6.37, 7.17),
                (x, 54, z - 2.82, 8.19, 10.42),
                (x * 0.88, 62, z - 2.46, 8.01, 10.21),
                (x * 0.74, 69, z - 4.91, 6.87, 7.85),
                (x * 0.68, 72, z - 4.9, 0.23, 0.11),
            ]
            elbow = (x, 34, z - 7)
        else:
            line = [
                (x, 3.89, z, 3.96, 4.17),
                (x, 9, z - 1, 3.91, 4.64),
                (x, 14, z - 5.1, 3.47, 4.83),
                (x, 20, z - 10.2, 3.8, 4.93),
                (x, 24, z - 10.66, 4.64, 5.85),
                (x, 28, z - 5, 5.87, 8.64),
                (x, 34, z + 1.52, 7.44, 10.01),
                (x, 41, z + 4.13, 8.77, 12.14),
                (x * 0.91, 51, z - 0.48, 9.53, 13.41),
                (x * 0.81, 60, z - 2, 7.71, 11.18),
                (x * 0.64, 66, z - 2, 5.96, 7.3),
                (x * 0.65, 71.5, z - 1, 0.18, 0.17),
            ]
            elbow = (x, 26.67, z - 7)
    else:
        # The carpus folds forward and the hock folds back. Rounded, overlapping
        # ends keep their volume through a full fold. Blending across this much
        # rotation would collapse the outside of the joint to a narrow crease.
        dz = 3.2 if front else -3.2
        line = [
            (x, 18.45, z + dz, 0.31, 0.28),
            (x, 20.07, z + dz, 4.24, 4.18),
            (x, 24, z + dz, 5.78, 5.82),
            (x, 29, z + dz * 0.87, 6.29, 6.63),
            (x, 33, z + dz * 0.66, 7.41, 8.47),
            (x, 39, z + dz * 0.4, 8.35, 9.4),
            (x * 0.94, 48, z, 8.32, 9.34),
            (x * 0.91, 56, z, 0.31, 0.28),
        ]
        elbow = (x, 24, z + dz)
    m.bone_at(arm, line[-3][:3])
    m.bone_at(shin, elbow)
    m.bone_at(ankle, (x, 8, z))

    def weights(p, u, v):
        y = p[..., 1]
        upper = fade(y, elbow[1] - 7, elbow[1] + 7)
        lower = fade(y, 12, 5)
        target = np.where(y < 16, BONES.index(ankle), BONES.index(arm))
        return shin, target, upper + lower

    if cat:
        m.sweep(
            line,
            m.select(13, 9, 6),
            m.select(18, 12, 8),
            swatch="leg",
            weights=weights,
            horizontal=True,
        )
    else:
        def segment(points, rings, **options):
            lo, hi = points[0][1], points[-1][1]
            m.sweep(
                points,
                m.select(13, 9, 6),
                rings,
                horizontal=True,
                caps=True,
                swatch="leg",
                uvmap=lambda u, v: (u, (lo + v * (hi - lo) - 5) / 51),
                **options,
            )

        segment(line, m.select(11, 8, 5), bones=arm)
        segment(
            [
                (x, 5.17, z, 0.1, 0.24),
                (x, 6.67, z, 4.56, 4.4),
                (x, 11, z + dz * 0.15, 4.15, 4.66),
                (x, 18, z + dz * 0.66, 4.68, 4.41),
                (x, 24, z + dz, 5.35, 5.47),
                (x, 27.6, z + dz, 3.67, 3.78),
                (x, 29, z + dz, 0.1, 0.24),
            ],
            m.select(9, 6, 5),
            weights=lambda p, u, v: (shin, ankle, fade(p[..., 1], 12, 5)),
        )
    m.bone = ankle
    if cat:
        m.sweep(
            [
                (x, 0.35, z + 3, 1, 2),
                (x, 0.41, z + 3, 5.96, 8.19),
                (x, 2.62, z + 3.05, 6.53, 8.63),
                (x, 5.96, z + 1.31, 5.99, 7.57),
                (x, 8.24, z, 4.41, 5.39),
                (x, 10.35, z - 0.5, 2.61, 3.46),
            ],
            m.select(12, 9, 7),
            m.select(8, 6, 4),
            horizontal=True,
            swatch="locks",
            color="302e50",
        )
        if m.detail:
            for toe in [-1, 0, 1]:
                dx = x + toe * 3.71
                dz = z + 9.17 - toe * toe
                m.sweep(
                    [
                        (dx, 0.081, dz, 0.27, 0.43),
                        (dx, 0.21, dz, 2.38, 4.04),
                        (dx, 2.31, dz, 2.58, 4.45),
                        (dx, 4.1, dz - 0.6, 2.22, 3.85),
                        (dx, 5.56, dz - 2.31, 0.68, 1.24),
                    ],
                    m.select(8, 6),
                    m.select(6, 4),
                    swatch="locks",
                    color="404169",
                    horizontal=True,
                )
                if m.near:
                    m.strand(
                        [
                            (dx, 2.5, dz + 3.91),
                            (dx, 1.81, dz + 4.89),
                            (dx, 1.19, dz + 5.28),
                        ],
                        0.57,
                        "a39bb7",
                        5,
                        2,
                        [1, 0.7, 0.03],
                    )
    else:
        for toe in [-1, 1] if m.detail else [0]:
            k = 1 if toe else 1.73
            px = x + toe * 2.28
            m.sweep(
                [
                    (px, 0.13, z + 1, 0.25, 0.39),
                    (px, 0.15, z + 1.41, 2.56 * k, 6.36),
                    (px, 0.84, z + 1.81, 2.71 * k, 6.57),
                    (px, 4.88, z + 0.72, 2.32 * k, 5.41),
                    (x + toe * 1.78, 7.89, z, 2.24 * k, 4.12),
                    (x + toe * 1.25, 8.48, z, 1.72 * k, 3.55),
                ],
                m.select(9, 6, 7),
                m.select(6, 5, 4),
                horizontal=True,
                tint=lambda p, u, v: mix(rgb("331e29"), rgb("684238"), v[..., None]),
                mat=SATIN,
            )


def tail(m, cat):
    m.group("tail")
    if cat:
        path = [
            (0, 56, -47, 4.91, 5.1),
            (2, 57, -58, 5.13, 5.42),
            (4, 51.37, -69, 4.43, 4.71),
            (8.21, 40.42, -78, 4.89, 5.09),
            (15.37, 34.2, -87, 5.48, 5.89),
            (26.8, 32.43, -94, 6.93, 7.13),
            (40, 36.17, -95.42, 8.41, 8.23),
            (49.71, 49.13, -94, 8.32, 8.78),
            (48.57, 64.1, -89.36, 6.13, 7.09),
            (40.54, 73, -87.18, 3.73, 4.12),
            (39.64, 79.66, -86, 0.06, 0.09),
        ]

        def tail_weights(p, u, v):
            return (
                np.where(v < 0.52, BONES.index("Tail"), BONES.index("Tip")),
                np.where(v < 0.52, BONES.index("Tip"), BONES.index("Brush")),
                np.where(v < 0.52, fade(v, 0.18, 0.47), fade(v, 0.56, 0.85)),
            )

        m.bone_at("Tail", path[0][:3])
        m.bone_at("Tip", path[3][:3])
        m.bone_at("Brush", path[7][:3])
        m.sweep(
            path,
            m.select(16, 10, 7),
            m.select(36, 22, 12),
            axis=(0, 1, 0),
            swatch="tail",
            grooves=0.047,
            weights=tail_weights,
        )
        if m.detail:
            for s in [-1, 1]:
                m.sweep(
                    [
                        (50.11, 51, -94, 2.22, 1.91),
                        (50.81 + s * 2, 61.24, -92.52 + s * 6, 3.72, 3.04),
                        (46.1, 71, -88.5 + s * 5.42, 2.09, 2.41),
                        (42, 78.42 - s, -89.1 + s * 4.31, 0.04, 0.03),
                    ],
                    m.select(8, 5),
                    m.select(9, 6),
                    swatch="locks",
                    bones="Brush",
                    color="858ed4",
                )
    else:
        m.bone_at("Tail", (0, 58, -39))
        m.sweep(
            [
                (0, 58, -39, 3.45, 4.44),
                (0, 62, -46, 6.67, 6.41),
                (0, 63.9, -53, 7.61, 7.71),
                (1.94, 67.46, -57.71, 5.66, 5.42),
                (4.98, 73.72, -56.4, 3.71, 3.51),
                (3, 78.24, -54.57, 0.18, 0.14),
            ],
            m.select(15, 10, 6),
            m.select(14, 9, 5),
            axis=(0, 1, 0),
            grooves=0.047,
            swatch="tail",
            bones="Tail",
        )


# Horizontal cranial sections: y, half-width, centre Z, depth.
GRAZER = [
    (57.9, 0.21, 52, 0.21),
    (59.7, 6.24, 52, 9.22),
    (62.2, 9.72, 51.87, 12.41),
    (66.48, 12.24, 50.11, 14.61),
    (70.12, 14.97, 47.8, 14.87),
    (74.88, 16.61, 45.23, 15.02),
    (79.13, 17.25, 44.05, 15.14),
    (83.94, 17.46, 43.18, 15.13),
    (88.64, 14.31, 42.63, 13.86),
    (92.32, 10.12, 42.17, 10.31),
    (95.26, 0.19, 42, 0.21),
]
STALKER = [
    (48.77, 0.14, 57.97, 0.31),
    (49.84, 7.13, 57.45, 11.18),
    (52.38, 11.12, 56.88, 16.42),
    (55.21, 14.72, 55.36, 18.87),
    (59.86, 17.48, 54.23, 18.71),
    (64.74, 17.77, 52.32, 17.34),
    (69.32, 18.73, 51.89, 16.12),
    (73.21, 18.12, 52.14, 15.72),
    (77.93, 15.66, 51.43, 14.01),
    (81.35, 11.18, 51.1, 9.72),
    (84.38, 0.2, 50.1, 0.31),
]


def sculpt(a, t, cat):
    y, w, z, d = columns(curve(STALKER if cat else GRAZER, t))
    x = w * np.sin(a)
    edge = np.cos(a)
    q = abs(x)
    z += d * edge
    # Paired muzzle pads, higher cheek and an eye socket beneath a brow plane.
    if cat:
        detail = (
            3.79 * bell(q, 4.37, 4.21) * bell(y, 57.38, 4.12)
            + 2.12 * bell(x, 0, 4.24) * bell(y, 61, 5.49)
            + 2.2 * bell(q, 10.42, 5.66) * bell(y, 62.47, 3.17)
            - 1.19 * bell(q, 7.86, 4.61) * bell(y, 66.91, 2.27)
            + 2.27 * bell(q, 7.91, 5.43) * bell(y, 70.92 + 0.27 * (q - 7), 2.46)
        )
        x += np.sign(x) * 2.28 * bell(y, 61.1, 2.81) * fade(q, 12, 18)
    else:
        detail = (
            1.96 * bell(q, 4.18, 4.85) * bell(y, 64.37, 3.54)
            + 1.34 * bell(q, 8.54, 5.16) * bell(y, 73.2, 3.87)
            - 0.56 * bell(q, 8.62, 4.01) * bell(y, 78.37, 2.76)
            + 1.54 * bell(q, 8.87, 4.18) * bell(y, 83.74, 2.74)
        )
    return vec(x, y, z + detail * fade(edge, 0.09, 0.56))


def face_z(x, y, cat):
    t = np.linspace(0, 1, 160)
    ys, ws, _, _ = columns(curve(STALKER if cat else GRAZER, t))
    a = np.arcsin(np.clip(x / np.interp(y, ys, ws), -1, 1))
    return sculpt(a, np.interp(y, ys, t), cat)[..., 2]


def gaze(m, s, cat):
    m.group("eye")
    m.bone = "Eyes"
    cy = 67.53 if cat else 77.65
    cx = 8.12 if cat else 8.38
    rx, ry = (5.54, 2.63) if cat else (4.02, 3.81)
    # Elliptical, tilted insets with a convex face. A dark rim and a raised brow
    # silhouette stay legible even with the distance meshes.
    for ring in [True, False]:
        u, v = angles(m.select(20, 14, 9), m.select(6, 4, 3))
        a = 2 * pi * u
        t = 0.003 + 0.997 * v
        dx = np.cos(a) * t
        dy = np.sin(a) * t
        if cat:
            dy *= 1 - 0.41 * dx * dx
        k = (1.19 if cat else 1.107) if ring else 1
        x = (cx + dx * rx * k) * s
        y = cy + dy * ry * k + dx * (2.33 if cat else 0.34)
        z = (
            face_z(x, y, cat)
            + (0.31 if ring else 0.62)
            + (1 - v * v) * (1.32 if cat else 1.38)
        )
        # The ring rolls into the orbital contour instead of sitting above it.
        if ring:
            z -= fade(v, 0.81, 1) * 0.71
        p = vec(x, y, z)
        opts = (
            {"color": "11101e" if cat else "422125"}
            if ring
            else {
                "swatch": "eye",
                "uv": (0.5 + 0.488 * dx * s, 0.5 + 0.489 * dy),
                "mat": GLOW if cat else SATIN,
            }
        )
        m.surface(p, closed=True, flip=s > 0, **opts)
    if m.detail:
        pts = []
        for k in np.linspace(-1, 1, 11):
            x = s * (cx + rx * k * 1.11)
            y = cy + ry * (1.67 - 0.65 * k * k) + k * (2.79 if cat else -0.36)
            z = face_z(x, y, cat)
            r = 0.05 + (0.98 if cat else 0.61) * (1 - k * k)
            pts.append((x, y, z + 0.18, r, r * 0.81))
        m.sweep(
            pts,
            6,
            11,
            swatch="locks",
            bones="Head",
            color="8589ce" if cat else "e9af6c",
        )


def jaw(y, cat):
    return ("Head", "Jaw", fade(y, 55.16 if cat else 65.42, 51.12 if cat else 60.18))


def snarl(m):
    # A narrow seam at rest opens behind the fixed canines. The upper rim
    # follows the muzzle line and the lower rim swings with the chin. Keep
    # the corners joined to the cheeks as the mandible opens.
    m.group("mouth")
    u, v = angles(m.select(20, 14, 10), 4)
    t = abs(2 * u - 1)
    x = (2 * u - 1) * 6.97
    rim = 55.82 + 1.41 * t**2 + 0.77 * np.exp(-t * 6)
    width = 1 - fade(t, 0.52, 1)
    y = rim - v * (0.06 + 0.19 * width)
    z = face_z(x, rim, True) + 0.24 + 0.16 * np.sin(pi * v)
    lining = mix(rgb("1a0e20"), rgb("763042"), (v**3 * width)[..., None])
    m.surface(
        vec(x, y, z),
        color=lining,
        bones=("Head", "Jaw", v * width),
        outward=(0, 0, 1),
    )


def muzzle(m, cat):
    m.group("muzzle")
    m.bone = "Head"
    if cat:
        base, width, height = 60.13, 4.45, 2.23
    else:
        base, width, height = 66.32, 4.31, 2.24
    u, v = angles(m.select(14, 10, 7), m.select(8, 6, 4))
    a = 2 * pi * u
    r = 0.021 + np.sin(pi * v) ** 0.61
    x = width * np.sin(a) * r * (0.51 + v)
    y = base + height * (v * 2 - 1) - 0.51 * bell(x, 0, 1.25) * fade(v, 0.51, 1)
    z = face_z(x, y, cat) + 0.79 + 1.64 * np.cos(a) * r
    m.surface(
        vec(x, y, z),
        closed=True,
        color="211e39" if cat else "493038",
        mat=SATIN,
        swatch="nose",
    )
    if m.detail:
        for s in [-1, 1]:
            x = s * 2.49
            y = base - 0.26
            m.oval(
                (x, y, face_z(x, y, cat) + 2.37),
                (1.07, 0.42, 0.35),
                8,
                4,
                color="110e1e",
                rot=s * 0.37,
            )
    for s in [-1, 1]:
        line = []
        for t in np.linspace(0, 1, m.select(10, 8, 5)):
            x = 6.97 * s * t
            y = base - (4.31 if cat else 3.34) + 1.41 * t**2 + 0.77 * np.exp(-t * 6)
            line.append((x, y, face_z(x, y, cat) + 0.21))
        m.strand(
            line,
            0.237 if cat else 0.21,
            "191629" if cat else "44201d",
            n=m.select(5, 4, 3),
            profile=np.linspace(1, 0.57, len(line)),
            weights=lambda p, u, v: jaw(p[..., 1], cat),
        )
        if cat:
            x = 5.69 * s
            z = face_z(x, 56.6, True)
            m.sweep(
                [
                    (x, 56.42, z + 0.23, 1.14, 0.87),
                    (x, 54.53, z + 0.57, 0.83, 0.72),
                    (x * 0.91, 52.82, z + 0.66, 0.52, 0.59),
                    (x * 0.85, 51.88, z + 0.46, 0.04, 0.04),
                ],
                m.select(8, 6, 4),
                m.select(5, 4, 3),
                color="efe7c8",
            )
        if m.near:
            for q, dy in [(4.2, -1.66), (5.97, -1.19), (5.22, -1.96)]:
                x = q * s
                y = base + dy
                m.oval(
                    (x, y, face_z(x, y, cat) + 0.14),
                    (0.22, 0.22, 0.21),
                    5,
                    3,
                    color="b6b4eb" if cat else "573222",
                )
    m.strand(
        [
            (0, base - 0.97, face_z(0, base - 0.97, cat) + 0.72),
            (0, base - 2.13, face_z(0, base - 2.13, cat) + 0.39),
            (0, line[0][1], line[0][2]),
        ],
        0.205,
        "311821",
        n=4,
        weights=lambda p, u, v: jaw(p[..., 1], cat),
    )


def ear(m, s, cat):
    ear_bone = sides(s) + "Ear"
    m.bone = ear_bone
    m.group("ear")
    if cat:
        path = [
            (10.54, 74, 50.24, 6.93, 4.44),
            (13, 78.84, 49.83, 7.81, 4.32),
            (16.41, 86.81, 46, 5.46, 2.89),
            (19.32, 92.67, 43.18, 2.49, 1.34),
            (20.03, 97.86, 42.17, 0.09, 0.18),
        ]
    else:
        path = [
            (13, 82, 42.31, 3.06, 3.31),
            (19, 84.11, 42.03, 5.11, 3.38),
            (27.34, 83.52, 42.36, 6.08, 3.11),
            (34.51, 80.33, 44.67, 4.78, 2.19),
            (38.88, 78.17, 45.92, 0.26, 0.13),
        ]
    m.bone_at(ear_bone, (s * path[0][0], *path[0][1:3]))

    def shell(t, k, z):
        x, y, depth, w, r = columns(curve(path, t))
        d = curve(path, t + 0.001) - curve(path, t - 0.001)
        nx, ny, _ = columns(unit(vec(d[..., 1], -d[..., 0], 0)))
        return vec(s * (x + nx * w * k), y + ny * w * k, depth + r * z - w * 0.152 * k)

    u, v = angles(m.select(15, 10, 7), m.select(12, 8, 5))
    a = 2 * pi * (u - 0.5)
    p = shell(v, np.sin(a), np.cos(a) * (1 - 0.44 * fade(np.cos(a), 0.61, 0.96)))
    tint = mix(
        rgb("353566" if cat else "633024"),
        rgb("16152c" if cat else "e5a564"),
        (fade(v, 0.51, 0.97) * 0.86)[..., None],
    )
    m.surface(p, closed=True, color=tint, flip=s < 0, swatch="locks")
    u, v = angles(m.select(8, 5, 4), m.select(10, 7, 5))
    k = (u * 2 - 1) * (0.71 * np.sin(pi * v) ** 0.41 + 0.015)
    p = shell(0.14 + 0.73 * v, k, 0.64 - 0.124 * bell(k, 0, 0.32) + 0.135 * np.abs(k))
    p[..., 2] += 0.31
    m.surface(p, swatch="ear", flip=s < 0)
    if cat and m.detail:
        for dx, dy in [(2.29, -1.9), (-1.13, 2.77)]:
            m.sweep(
                [
                    (s * 17, 89, 45, 1.97, 1.14),
                    (s * (18.7 + dx), 93.88, 43.1, 1.14, 0.89),
                    (s * (20 + dx * 1.89), 98 + dy, 40.71, 0.07, 0.08),
                ],
                5,
                5,
                color="272349",
            )
        if m.near:
            for n in [0, 1, 2]:
                m.sweep(
                    [
                        (s * (11.01 + n * 2.09), 77.52, 53.42, 1.72, 1.41),
                        (s * (12.14 + n * 1.24), 80.23, 54.14, 1.03, 0.89),
                        (s * (10.3 + 2.13 * n), 84.03 - n, 52.88, 0.04, 0.14),
                    ],
                    5,
                    5,
                    color="abaee7",
                    swatch="locks",
                )


def leaf(m, root, point, width, sway=0, depth=2.11):
    # Folded along the midrib. Close the underside for a solid silhouette
    # when viewed from underneath or when the animal lowers its head.
    p = np.array(root)
    d = np.array(point) - p
    right = unit(np.cross(d, [0, 0, 1]))
    top = unit(np.cross(right, d))
    u, v = angles(m.select(8, 6, 4), m.select(8, 6, 4))
    a = (u - 0.5) * 2 * pi
    w = 0.013 + np.maximum(0, np.sin(v * pi)) ** 0.78 * (1.08 - 0.15 * v)
    x = w * np.sin(a)
    z = (np.cos(a) * w * 0.86 + np.sin(v * pi) * 0.98 - 0.37 * abs(x)) * depth
    geo = (
        p
        + v[..., None] * d
        + (width * x + sway * np.sin(v * pi))[..., None] * right
        + z[..., None] * top
    )
    m.surface(
        geo,
        swatch="ruff",
        uv=(0.5 + 0.49 * np.sin(a), v),
        mat=HAIR,
        closed=True,
        # Anchor the upper collar to the skull, tapering to the shoulder.
        # Uniform weights made its lower edge slice through the neck mid-bow.
        bones=("Back", "Head", 0.18 + 0.71 * fade(geo[..., 1], 48, 81))
        if m.bone == "Back" else m.bone,
    )


def mane(m):
    m.group("autumn ruff")
    m.bone = "Back"
    # A small underlayer of warm fleece protects the throat as the head tilts.
    m.sweep(
        [
            (0, 49, 30, 10, 12),
            (0, 63, 35, 15, 16.7),
            (0, 75, 33, 14.12, 14.4),
            (0, 78, 31, 10.28, 10.43),
            (0, 76, 30, 4.73, 4.8),
        ],
        m.select(20, 12, 8),
        m.select(10, 7, 4),
        swatch="tail",
        weights=lambda p, u, v: ("Back", "Head", fade(v, 0.14, 0.78)),
    )
    for s in [-1, 1]:
        for i in range(6 if m.detail else 4):
            t = (i + 0.54) / (6 if m.detail else 4)
            a = t * pi * 0.611
            x = 17.47 * np.sin(a) * s
            y = 72.89 - 16 * np.cos(a)
            z = 43.38 + 9.11 * np.cos(a)
            tip = (
                x * 1.65 + s * 2.21,
                y - 14.63 * np.cos(a) - 2.69,
                z + 1.86 * np.cos(a) - 2,
            )
            leaf(
                m,
                (x * 0.59, y + 3, z - 0.89),
                tip,
                6.16 if m.detail else 8.11,
                s * 1.44,
                2.39,
            )
        if m.detail:
            for k in range(4):
                a = 0.36 + k * 0.39
                x = 17.45 * np.sin(a) * s
                y = 72.59 - 16.62 * np.cos(a)
                z = 45.45 + 11.02 * np.cos(a)
                leaf(
                    m,
                    (x * 0.66, y + 3.46, z - 2),
                    (x * 1.44, y - 10.23 * np.cos(a), z + 2.22),
                    4.62,
                    s * 1.63,
                )
    m.bone = "Head"
    m.group("wool curl")
    # A rolling forelock and a bright young shoot interrupt the line of the ears.
    u, v = angles(m.select(32, 22, 12), m.select(12, 9, 5))
    a = 2 * pi * (u - 0.5)
    # Shared, scalloped fleece cap. Lift the outer edges clear of both eyes.
    angle = 0.004 + v * (
        1.97
        + 0.21 * bell(a, 0.02, 0.32)
        + 0.09 * np.sin(5 * a + 0.8)
        - 0.09 * np.sin(a)
    )
    k = 1 + 0.068 * np.sin(7 * a + 1.8 * v) + 0.054 * np.cos(10 * a - v * 4)
    x = 16.82 * k * np.sin(a) * np.sin(angle)
    y = 89.4 + 9.93 * np.cos(angle) + 0.65 * np.sin(6 * a + 3 * v) * np.sin(angle)
    z = 43.89 + 15.3 * k * np.cos(a) * np.sin(angle)
    m.surface(vec(x, y, z), swatch="tail", flip=True, closed=True)
    m.sweep(
        [
            (-9.69, 88, 47, 3.04, 3.16),
            (-8.57, 94.24, 52.42, 4.17, 4.58),
            (-2.14, 94.34, 55.43, 5.8, 5.32),
            (4.94, 91.76, 56.41, 5.46, 5.91),
            (6.42, 87.92, 56.98, 4.17, 4.65),
            (2.84, 85.94, 57.88, 3.34, 3.65),
            (0.19, 87.98, 58.92, 2.39, 2.07),
            (1.57, 90.11, 59.54, 0.13, 0.11),
        ],
        m.select(12, 9, 6),
        m.select(21, 14, 7),
        grooves=0.046,
        swatch="locks",
        color="ffebba",
    )
    if m.detail:
        m.sweep(
            [
                (-9.31, 91.6, 47.1, 3.03, 2.51),
                (-13.1, 89.91, 52.34, 4.28, 3.94),
                (-11.48, 86.42, 54.78, 4.21, 4.16),
                (-7.74, 85.41, 55.31, 3.11, 3.26),
                (-5.42, 88.31, 55.86, 0.21, 0.19),
            ],
            m.select(11, 7),
            m.select(12, 8),
            swatch="locks",
            color="fff0c6",
            grooves=0.043,
        )
    m.bone = "Head"
    leaf(m, (0.09, 93.55, 41.52), (-7.42, 107.48, 38.35), 4.11, -1.09, 1.41)
    leaf(m, (0.77, 94.62, 41.88), (11.99, 104.01, 42.58), 4.61, -0.46, 1.31)
    if m.detail:
        leaf(m, (-0.57, 94, 44.32), (-0.23, 103.19, 49.41), 2.67, 0.9, 1.31)
    # Low, overlapping locks break up the line of the withers.
    if m.near:
        m.group("guard wool")
        for s in [-1, 1]:
            for i in range(4):
                z = 16 - i * 11
                x = s * (10.43 + 2.17 * np.cos(i * 1.86 + s))
                y = 82.69 - 6.48 * ((z + 4) / 27) ** 2
                m.sweep(
                    [
                        (x, y - 9, z + 6, 5.61, 5.3),
                        (x, y - 2.71, z + 3, 7.51, 5.32),
                        (x - s * 1.96, y - 0.36, z - 4, 6, 4.61),
                        (x - s * 2.4, y - 4.52, z - 9.12, 0.11, 0.19),
                    ],
                    10,
                    8,
                    swatch="tail",
                    axis=(0, 0, 1),
                    bones=("Root", "Back", fade(z, -32, 22)),
                )


def ruff(m):
    m.group("temple feathers")
    m.bone = "Head"
    for s in [-1, 1]:
        for k in range(3 if m.detail else 2):
            y = 68.11 - 5.38 * k
            z = 57.04 - 1.84 * k
            m.sweep(
                [
                    (s * 12.55, y + 2.13, z + 2.15, 4.7, 4.47),
                    (s * 16.44, y, z, 4.18, 4.22),
                    (s * 20.34, y - 3.43, z - 2.62, 3.58, 2.37),
                    (s * (22.84 - k * 1.13), y - 7.22, z - 7.12, 0.03, 0.05),
                ],
                m.select(9, 6, 5),
                m.select(8, 5, 3),
                swatch="locks",
                color=["474779", "6f76bf", "919ed5"][k],
                mat=HAIR,
            )
        for k in range(3 if m.detail else 1):
            y = 61.64 - 2.33 * k
            p = []
            for x in [9.43, 11.53, 13.22]:
                p.append(
                    (
                        s * x,
                        y + 0.57 * (x - 9),
                        face_z(x, y + 0.57 * (x - 9), True) + 0.22,
                    )
                )
            m.strand(
                p,
                0.37 if not k else 0.25,
                "ffc571" if k == 0 else "b5bdf6",
                n=5,
                m=4,
                profile=[0.15, 1, 0.1],
                mat=GLOW if k == 0 else SATIN,
            )
    # Light the line from the brow to the nose.
    for i in [-1, 1]:
        path = []
        for t in np.linspace(0, 1, 10):
            x = i * (0.13 + 2.78 * np.sin(pi * t))
            y = 71.26 + t * 8.34
            path.append((x, y, face_z(x, y, True) + 0.34))
        m.strand(
            path,
            0.41,
            "ffb74d",
            4,
            9,
            profile=[0.41, 0.83, 1, 1, 0.74, 0.67, 0.56, 0.45, 0.31, 0.24],
            mat=GLOW,
        )


def build(m):
    cat = m.name == "veilpaw"
    torso(m, cat)
    tail(m, cat)
    for s in [-1, 1]:
        leg(m, s, False, cat)
        leg(m, s, True, cat)
    m.group("head")
    m.bone_at("Head", (0, 61, 42) if cat else (0, 58, 24))
    m.bone_at("Eyes", (0, 67.53, 66) if cat else (0, 77.65, 56))
    m.bone_at("Jaw", (0, 58, 53) if cat else (0, 66, 45))
    u, v = angles(m.select(40, 26, 16), m.select(22, 15, 10))
    p = sculpt((u - 0.5) * 2 * pi, v, cat)
    m.surface(p, swatch="face", closed=True, bones=jaw(p[..., 1], cat))
    for s in [-1, 1]:
        ear(m, s, cat)
        gaze(m, s, cat)
    muzzle(m, cat)
    if cat:
        snarl(m)
        ruff(m)
    else:
        mane(m)
