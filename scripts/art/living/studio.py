"""Authoring helpers for the field models. Coordinates in cm. Positive Z faces the viewer.
UVs are local to an atlas patch. A model is baked into a regular skinned Unity mesh at import.
"""

import struct
from itertools import pairwise
from math import pi
from pathlib import Path

import numpy as np

SOURCE = Path(__file__).resolve().parents[3]
OUT = SOURCE / "Assets/Blockiverse/Art/Models/Field"
MODELS = SOURCE / "Assets/Blockiverse/Art/Resources/FieldModels"
BONES = (
    "Root",
    "Back",
    "Head",
    "LeftArm",
    "LeftHand",
    "RightArm",
    "RightHand",
    "LeftLeg",
    "LeftFoot",
    "RightLeg",
    "RightFoot",
    "Tail",
    "LeftEar",
    "RightEar",
    "Trim",
    "Eyes",
    "Tip",
    "Brush",
    "Jaw",
    "LeftWrist",
    "RightWrist",
    "LeftAnkle",
    "RightAnkle",
)
PARENTS = (-1, 0, 1, 1, 3, 1, 5, 0, 7, 0, 9, 0, 2, 2, 1, 2, 11, 16, 2, 4, 6, 8, 10)

# Surface response is stored in vertex alpha. Albedo comes from UVs and vertex tint.
MATTE, SKIN, HAIR, SATIN, METAL, GLASS, GLOW = 0, 42, 85, 128, 170, 212, 255


def unit(a):
    return a / np.maximum(np.linalg.norm(a, axis=-1, keepdims=True), 1e-10)


def vec(x, y, z):
    return np.stack(np.broadcast_arrays(x, y, z), axis=-1)


def rgb(color):
    if isinstance(color, (str, int)):
        color = int(color.lstrip("#"), 16) if isinstance(color, str) else color
        return np.array([color >> 16, (color >> 8) & 255, color & 255], float) / 255
    return np.asarray(color, dtype=float)


def fade(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    return a + (b - a) * t


def bell(x, c, r):
    return np.exp(-(((x - c) / r) ** 2))


def curve(points, t):
    """Catmull-Rom section through the given control cage."""
    p = np.asarray(points, dtype=float)
    t = np.clip(t, 0, 1) * (len(p) - 1)
    i = np.minimum(t.astype(int), len(p) - 2)
    a, b, c, d = (
        p[np.maximum(i - 1, 0)],
        p[i],
        p[i + 1],
        p[np.minimum(i + 2, len(p) - 1)],
    )
    f = (t - i)[..., None]
    return b + 0.5 * f * (
        (c - a) + f * ((2 * a - 5 * b + 4 * c - d) + f * (3 * (b - c) + d - a))
    )


def columns(p):
    return np.moveaxis(p, -1, 0)


def angles(n, m):
    return np.meshgrid(np.linspace(0, 1, n + 1), np.linspace(0, 1, m + 1))


def sides(s):
    return "Left" if s > 0 else "Right"


def tilt(p, angle, center=(0, 0, 0), axes=(0, 1)):
    q = p - np.array(center)
    a, b = axes
    c, s = np.cos(angle), np.sin(angle)
    q[..., a], q[..., b] = q[..., a] * c - q[..., b] * s, q[..., a] * s + q[..., b] * c
    return q + center


def normals(p, tri, seams):
    pts = p[tri]
    cross = np.cross(pts[:, 1] - pts[:, 0], pts[:, 2] - pts[:, 0])
    ns = np.zeros_like(p)
    for col in tri.T:
        np.add.at(ns, col, unit(cross))
    for a, b in seams:
        ns[a] = ns[b] = ns[a] + ns[b]
    return unit(ns)


class Model:
    def __init__(self, name, height, lod, atlas):
        self.name = name
        self.height = height
        self.lod = lod
        self.near = lod == 0
        self.detail = lod < 2
        self.atlas = atlas
        self.pivots = np.zeros((len(BONES), 3))
        self.bone = "Root"
        self.parts = []
        self.offset = 0
        self.seams = []
        self.groups = {}

    def select(self, *values):
        return values[self.lod]

    def group(self, name):
        self.groups[name + str(len(self.groups))] = len(self.parts)

    def bone_at(self, bone, point):
        self.pivots[BONES.index(bone)] = point

    def surface(
        self,
        p,
        *,
        swatch="plain",
        color="ffffff",
        mat=MATTE,
        uv=None,
        bones=None,
        closed=False,
        caps=False,
        flip=False,
        outward=None,
        soften=0,
    ):
        """One authored grid, including UV cuts with welded normals."""
        p = np.array(p, float)
        ny, nx, _ = p.shape
        if uv is None:
            uv = angles(nx - 1, ny - 1)
        x, y, w, h = self.atlas.bounds[swatch]
        pad = self.atlas.pad
        a, b = (np.broadcast_to(axis, (ny, nx)) for axis in uv)
        tex = (
            np.stack(
                (
                    x + pad + 0.5 + a * (w - 2 * pad - 1),
                    self.atlas.size - y - h + pad + 0.5 + b * (h - 2 * pad - 1),
                ),
                axis=-1,
            )
            / self.atlas.size
        )
        idx = np.arange(nx * ny).reshape(ny, nx)[:-1, :-1].ravel()
        tri = np.stack(
            (idx, idx + 1, idx + nx, idx + 1, idx + nx + 1, idx + nx), axis=-1
        ).reshape(-1, 3)
        if caps:
            # A closed UV strip duplicates its first meridian. Close each
            # convex end against the original ring with the same skin weights.
            assert closed and nx >= 4
            end = np.arange(1, nx - 2)
            fan = np.stack((np.zeros_like(end), end, end + 1), axis=-1)
            tri = np.vstack((tri, fan[:, ::-1], fan + (ny - 1) * nx))
        if outward is not None:
            cross = np.cross(np.diff(p, axis=1)[:-1], np.diff(p, axis=0)[:, :-1])
            flip = np.sum(cross * outward) < 0
        if flip:
            tri = tri[:, ::-1]
        painting = np.broadcast_to(rgb(color), p.shape)
        joints = np.zeros((ny, nx, 2))
        weights = np.zeros((ny, nx))
        if bones is None:
            bones = self.bone
        if isinstance(bones, str):
            joints[..., 0] = joints[..., 1] = BONES.index(bones)
        else:
            j1, j2, fraction = bones
            joints[..., 0] = BONES.index(j1) if isinstance(j1, str) else j1
            joints[..., 1] = BONES.index(j2) if isinstance(j2, str) else j2
            weights[:] = np.clip(fraction, 0, 1)
        if closed:
            first = self.offset + np.arange(ny) * nx
            self.seams.append((first, first + nx - 1))
        self.parts.append(
            (
                p.reshape(-1, 3),
                tex.reshape(-1, 2),
                painting.reshape(-1, 3),
                np.full(nx * ny, mat),
                joints.reshape(-1, 2),
                weights.ravel(),
                tri + self.offset,
                soften,
            )
        )
        self.offset += nx * ny

    def sweep(
        self,
        controls,
        n,
        m,
        *,
        axis=(0, 0, 1),
        roll=0,
        grooves=0,
        deform=None,
        tint=None,
        uvmap=None,
        weights=None,
        horizontal=False,
        **options,
    ):
        """Sculpt a varying elliptical profile along a centreline. Supports twists and taper."""
        u, v = angles(n, m)
        t = v[:, 0]
        c = curve(controls, t)
        center = c[:, :3]
        w, r = np.maximum(c[:, 3:5].T, 0.004)
        tangent = unit(np.gradient(center, axis=0))
        if horizontal:
            tangent[:] = [0.0, 1.0, 0.0]
        a = np.broadcast_to(np.array(axis, float), center.shape)
        # Parallel transport avoids sudden flips around bends.
        right = np.zeros_like(tangent)
        prev = np.cross(tangent[0], a[0])
        if np.linalg.norm(prev) < 1e-4:
            prev = np.cross(tangent[0], (1, 0.2, 0.3))
        for i, fwd in enumerate(tangent):
            prev = prev - np.dot(prev, fwd) * fwd
            if np.linalg.norm(prev) < 1e-6:
                prev = np.cross(fwd, a[i])
            right[i] = prev = unit(prev)
        up = np.cross(right, tangent)
        if callable(roll):
            roll = roll(t)
        co = np.cos(np.asarray(roll))[..., None]
        si = np.sin(np.asarray(roll))[..., None]
        right, up = co * right + si * up, co * up - si * right
        angle = (u - 0.5) * 2 * pi
        k = 1 + grooves * np.cos(angle * 4 + v * 2)
        p = (
            center[:, None, :]
            + right[:, None, :] * (w[:, None] * np.sin(angle) * k)[..., None]
            + up[:, None, :] * (r[:, None] * np.cos(angle) * k)[..., None]
        )
        if deform:
            p = deform(p, u, v)
        if tint:
            options["color"] = tint(p, u, v)
        if weights:
            options["bones"] = weights(p, u, v)
        self.surface(p, closed=True, uv=uvmap(u, v) if uvmap else (u, v), **options)

    def oval(
        self, center, scale, n=10, m=6, *, rot=0, pitch=0, yaw=0, deform=None, **kw
    ):
        # For the iris, beadwork, rivets and small rounded details.
        u, v = angles(n, m)
        a = (u - 0.5) * 2 * pi
        b = (v - 0.5) * (pi - 0.025)
        p = vec(np.sin(a) * np.cos(b), np.sin(b), np.cos(a) * np.cos(b)) * scale
        if rot:
            p = tilt(p, rot)
        if pitch:
            p = tilt(p, pitch, axes=(1, 2))
        if yaw:
            p = tilt(p, yaw, axes=(0, 2))
        p += center
        if deform:
            p = deform(p, u, v)
        self.surface(p, closed=True, **kw)

    def strand(self, points, width, paint, n=5, m=None, profile=None, **kw):
        radii = profile if profile is not None else [1] * len(points)
        self.sweep(
            [(*p, width * r, width * r) for p, r in zip(points, radii)],
            n,
            m or len(points) - 1,
            color=paint,
            **kw,
        )

    def finish(self, bake=True, stats=False):
        if stats:
            marks = [*self.groups.items(), ("end", len(self.parts))]
            print(
                self.name,
                self.lod,
                {
                    name: sum(len(p[6]) for p in self.parts[i:j])
                    for (name, i), (_, j) in pairwise(marks)
                },
            )
        p, uv, c, mat, j, w, tri = (
            np.concatenate(seq) for seq in list(zip(*self.parts))[:7]
        )
        n = normals(p, tri, self.seams)
        offset = 0
        for part in self.parts:
            end = offset + len(part[0])
            if part[7]:
                amount, center, scale = part[7]
                n[offset:end] = unit(
                    mix(n[offset:end], unit((p[offset:end] - center) / scale), amount)
                )
            offset = end
        floor = p[:, 1].min()
        # Scale about the ground line and preserve the height in the game catalog.
        factor = self.height / (p[:, 1].max() - floor)
        p = (p - [0, floor, 0]) * factor
        self.pivots = (self.pivots - [0, floor, 0]) * factor
        self.pivots[0] = 0
        if bake:
            from occlusion import cavity

            shade = cavity(p, n, tri, self.lod)
            c = c * mix(
                1,
                shade[:, None],
                np.where(
                    mat[:, None] == GLOW, 0, np.where(mat[:, None] == SKIN, 0.53, 1)
                ),
            )
        assert np.isfinite(p).all() and np.isfinite(uv).all() and np.isfinite(c).all()
        assert len(p) < 65535 and tri.min() >= 0 and tri.max() < len(p)
        assert np.min(uv) > 0 and np.max(uv) < 1
        self.data = p, n, uv, np.clip(c, 0, 1), mat, j.astype(np.uint8), w, tri
        return len(p), len(tri)

    def binary(self):
        p, n, uv, c, mat, j, w, tri = self.data
        # Mirror into Unity space. Save artist normals and seam splits explicitly.
        mirror = (-1, 1, 1)
        out = bytearray(
            struct.pack("<4sIII", b"BVS1", len(p), len(tri), len(self.pivots))
        )
        out.extend(np.asarray(self.pivots * mirror, "<f4").tobytes())
        dtype = [
            ("position", "<f4", 3),
            ("normal", "<i2", 3),
            ("uv", "<u2", 2),
            ("tint", "u1", 4),
            ("bones", "u1", 2),
            ("weight", "<u2"),
        ]
        raw = np.zeros(len(p), dtype=dtype)
        raw["position"] = p * mirror
        raw["normal"] = np.rint(n * mirror * 32767)
        raw["uv"] = np.rint(uv * 65535)
        raw["tint"][:, :3] = np.rint(c * 255)
        raw["tint"][:, 3] = mat
        raw["bones"] = j
        raw["weight"] = np.rint(w * 65535)
        out.extend(raw.tobytes())
        out.extend(np.asarray(tri[:, ::-1], "<u2").tobytes())
        return out
