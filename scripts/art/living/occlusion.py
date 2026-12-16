"""Bake soft contact shading once, offline, to the vertex pigments."""

import numpy as np
from studio import unit


def cloud(p, tri, pixel):
    a, b, c = p[tri].transpose(1, 0, 2)
    lengths = np.maximum.reduce(
        [np.linalg.norm(v, axis=1) for v in (a - b, b - c, c - a)]
    )
    # Regular, stratified barycentric coverage. Keep the samples away from most edges.
    n = np.clip(np.ceil(lengths / pixel), 1, 100).astype(int)
    out = []
    for k in np.unique(n):
        f = n == k
        x, y = np.tril_indices(k)
        u = ((x - y + 0.32) / k)[:, None, None]
        v = ((y + 0.32) / k)[:, None, None]
        out.append((a[f] + (b[f] - a[f]) * u + (c[f] - a[f]) * v).reshape(-1, 3))
    return np.concatenate(out).astype("f")


def cavity(p, n, tri, lod):
    span = np.linalg.norm(np.ptp(p, axis=0))
    center = (np.min(p, axis=0) + np.max(p, axis=0)) * 0.5
    resolution = (400, 320, 220)[lod]
    pp = np.asarray((p - center) / span * resolution, dtype="f")
    pts = cloud(pp, tri, 1.34)
    pp += n * 1.2
    total = np.zeros(len(pp))
    blocked = total.copy()
    size = resolution + 16
    depth = np.empty(size * size, dtype="f")
    count = 48 if lod == 0 else 36
    for i in range(count):
        t = i * 2.39996323
        z = (i + 0.5) * 2 / count - 1
        r = np.sqrt(1 - z * z)
        view = np.array([r * np.cos(t), r * np.sin(t), z])
        up = unit(np.cross(view, [1, 0, 0]))
        axes = np.array([np.cross(view, up), up, view], dtype="f")
        x, y, d = (pts @ axes.T).T
        depth.fill(-1e6)
        index = (x + size / 2).astype("i") + (y + size / 2).astype("i") * size
        np.maximum.at(depth, index, d)
        x, y, d = (pp @ axes.T).T
        index = (x + size / 2).astype("i") + (y + size / 2).astype("i") * size
        delta = depth[index] - d
        for offset in (-1, 1, -size, size):
            delta = np.maximum(delta, depth[index + offset] - d - 0.85)
        weight = np.maximum(0, n @ view)
        total += weight
        blocked += np.where(
            delta > 0.25,
            weight * (0.25 + 0.75 * np.exp(-np.abs(delta) / (0.11 * resolution))),
            0,
        )
    shade = blocked / np.maximum(1, total)
    # Keep contact on eyelids, cloth and paw joints without baking a fixed key light.
    edges = np.vstack([tri[:, [i, (i + 1) % 3]] for i in range(3)])
    i, j = edges.T
    w = np.maximum(np.sum(n[i] * n[j], axis=1), 0)
    smooth = np.bincount(i, w * shade[j], minlength=len(p)) / np.maximum(
        np.bincount(i, w, minlength=len(p)), 1
    )
    return np.maximum(0.54, 1 - 0.64 * (0.67 * shade + 0.33 * smooth))
