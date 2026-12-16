"""Replay the exact in-place motions sampled by FieldArtReview in Unity."""

import struct

import numpy as np
from studio import BONES, PARENTS


def read(path):
    data = path.read_bytes()
    magic, joints, fps, count = struct.unpack_from("<4sBBB", data)
    if magic != b"BVP1" or joints != len(BONES) or not 0 < fps <= 120 or not count:
        raise ValueError(f"Invalid pose file {path}")
    offset = 7
    clips = {}
    for _ in range(count):
        # All action names are ASCII, shorter than 128 bytes. BinaryWriter
        # therefore emits a single byte before the name.
        size = data[offset]
        name = data[offset + 1 : offset + 1 + size].decode("ascii")
        n = struct.unpack_from("<H", data, offset + 1 + size)[0]
        offset += 3 + size
        if n < 2 or name in clips:
            raise ValueError(f"Invalid action {name} in {path}")
        pose = (
            np.frombuffer(data, "<f4", n * joints * 10, offset)
            .reshape(n, joints, 10)
            .copy()
        )
        offset += pose.nbytes
        if not np.isfinite(pose).all() or not np.allclose(
            np.linalg.norm(pose[:, :, 3:7], axis=-1), 1, atol=1e-4
        ):
            raise ValueError(f"Invalid pose in {path}, clip {name}")
        # Reflect X, as for the imported positions. For a quaternion the
        # reflection negates the other two vector components.
        pose[:, :, [0, 4, 5]] *= -1
        clips[name] = pose
    if offset != len(data):
        raise ValueError(f"Trailing data in {path}")
    return fps, clips


def matrices(pose, pivots):
    """Column-vector skinning matrices. The browser consumes the first three rows."""
    x, y, z, w = np.moveaxis(pose[..., 3:7], -1, 0)
    mat = np.zeros((*x.shape, 4, 4), dtype="<f4")
    mat[..., 0, 0] = 1 - 2 * (y * y + z * z)
    mat[..., 0, 1] = 2 * (x * y - z * w)
    mat[..., 0, 2] = 2 * (x * z + y * w)
    mat[..., 1, 0] = 2 * (x * y + z * w)
    mat[..., 1, 1] = 1 - 2 * (x * x + z * z)
    mat[..., 1, 2] = 2 * (y * z - x * w)
    mat[..., 2, 0] = 2 * (x * z - y * w)
    mat[..., 2, 1] = 2 * (y * z + x * w)
    mat[..., 2, 2] = 1 - 2 * (x * x + y * y)
    mat[..., :3, :3] *= pose[..., None, 7:]
    mat[..., :3, 3] = pose[..., :3]
    mat[..., 3, 3] = 1
    for j, parent in enumerate(PARENTS):
        if parent >= 0:
            mat[:, j] = mat[:, parent] @ mat[:, j]
    mat[..., :3, 3] -= np.einsum("njab,jb->nja", mat[..., :3, :3], pivots)
    return np.ascontiguousarray(mat[..., :3, :])


def animate(doc, attr, fps, clips):
    """Add standard local TRS animation channels to a portable glTF rig."""
    if not clips:
        return
    doc["animations"] = []
    for name, frames in clips.items():
        times = attr((np.arange(len(frames)) / fps)[:, None], "SCALAR", bounds=True)
        channels, samplers = [], []
        for j in range(len(BONES)):
            node = doc["nodes"][j + 1]
            for key, part, default, fmt in (
                ("translation", slice(3), node["translation"], "VEC3"),
                ("rotation", slice(3, 7), (0, 0, 0, 1), "VEC4"),
                ("scale", slice(7, 10), (1, 1, 1), "VEC3"),
            ):
                values = frames[:, j, part]
                if np.allclose(values, default, rtol=0, atol=1e-7):
                    continue
                channels.append(
                    {"sampler": len(samplers), "target": {"node": j + 1, "path": key}}
                )
                samplers.append(
                    {
                        "input": times,
                        "output": attr(values, fmt),
                        "interpolation": "LINEAR",
                    }
                )
        if channels:
            doc["animations"].append(
                {"name": name, "channels": channels, "samplers": samplers}
            )
