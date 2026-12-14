#!/usr/bin/env python3
"""Stage a grip-centered equipped tool and render its icon from the exported mesh."""

import argparse
import itertools
import json
import math
from dataclasses import dataclass
from pathlib import Path

from tool_surfaces import ATLAS_SIZE, CHARTS, make_atlas

ROOT = Path(__file__).resolve().parents[2]
ITEM_ID = "flint_pickaxe"
# Ring points are counterclockwise looking down the positive extrusion axis.
CHAMFERED_RING = ((-0.64, -1), (0.64, -1), (1, -0.64), (1, 0.64), (0.64, 1), (-0.64, 1), (-1, 0.64), (-1, -0.64))

# Cross-sections of the working heads, in meters, from the grip-centered origin.
HEAD_PROFILES = {
    "spade": (
        (
            "shaft",
            (
                (0.355, 0, 0.021, 0.027),
                (0.403, 0, 0.052, 0.015),
                (0.489, 0, 0.060, 0.012),
                (0.536, 0, 0.039, 0.009),
                (0.555, 0, 0.008, 0.005),
            ),
        ),
    ),
    "axe": (
        (
            "head",
            (
                (-0.063, 0.381, 0.024, 0.026),
                (0.006, 0.381, 0.034, 0.028),
                (0.073, 0.378, 0.058, 0.021),
                (0.132, 0.375, 0.076, 0.010),
                (0.145, 0.375, 0.061, 0.003),
            ),
        ),
    ),
    "sickle": (
        (
            "head",
            (
                (-0.021, 0.416, 0.022, 0.025),
                (0.035, 0.473, 0.026, 0.022),
                (0.103, 0.481, 0.024, 0.017),
                (0.162, 0.447, 0.023, 0.014),
                (0.194, 0.391, 0.016, 0.010),
                (0.199, 0.344, 0.004, 0.004),
            ),
        ),
    ),
    "mallet": (
        (
            "head",
            (
                (-0.132, 0.385, 0.042, 0.042),
                (-0.107, 0.385, 0.060, 0.060),
                (0.093, 0.385, 0.060, 0.060),
                (0.119, 0.385, 0.043, 0.043),
            ),
        ),
    ),
    "knife": (
        (
            "shaft",
            (
                (0.365, 0, 0.022, 0.015),
                (0.426, 0, 0.033, 0.012),
                (0.494, 0.008, 0.024, 0.008),
                (0.551, 0.014, 0.005, 0.003),
            ),
        ),
    ),
    "tiller": (
        ("head", ((-0.054, 0.397, 0.022, 0.032), (0.070, 0.395, 0.024, 0.033), (0.093, 0.390, 0.017, 0.025))),
        ("shaft", ((0.258, -0.081, 0.010, 0.010), (0.307, -0.081, 0.015, 0.012), (0.409, -0.062, 0.022, 0.017))),
        ("shaft", ((0.258, 0.081, 0.010, 0.010), (0.307, 0.081, 0.015, 0.012), (0.409, 0.062, 0.022, 0.017))),
    ),
}


@dataclass(frozen=True)
class Triangle:
    indices: tuple[int, int, int]
    uv: tuple[tuple[float, float], tuple[float, float], tuple[float, float]]
    normal: tuple[float, float, float]


def dot(a, b):
    return sum(left * right for left, right in zip(a, b))


def difference(a, b):
    return tuple(left - right for left, right in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def unit(vector):
    length = math.sqrt(dot(vector, vector))
    return tuple(number / length for number in vector)


def build_tool(tool_family="pickaxe"):
    vertices = []
    triangles = []

    def triangle(indices, uv, chart):
        a, b, c = (vertices[index] for index in indices)
        normal = unit(cross(difference(b, a), difference(c, a)))
        triangles.append(Triangle(indices, tuple(chart.uv(*point) for point in uv), normal))

    def extrude(sections, point, part):
        """A strip of chamfered rings, with wrapped side UVs and planar cap UVs."""
        first = len(vertices)
        sides = len(CHAMFERED_RING)
        for position, offset, width, depth in sections:
            vertices.extend(point(position, offset + u * width, v * depth) for u, v in CHAMFERED_RING)

        # Follow the curved centerline (especially the sickle tip). Allocate the
        # perimeter by arc length so a narrow bevel never gets a whole face's UVs.
        distances = [0.0]
        for a, b in itertools.pairwise(sections):
            distances.append(distances[-1] + math.dist(a[:2], b[:2]))
        perimeter = [0.0]
        for i, (x, y) in enumerate(CHAMFERED_RING):
            a, b = CHAMFERED_RING[(i + 1) % sides]
            perimeter.append(perimeter[-1] + math.hypot(a - x, b - y))
        strip, heel, toe = CHARTS[part]
        for ring in range(len(sections) - 1):
            v1, v2 = distances[ring] / distances[-1], distances[ring + 1] / distances[-1]
            base = first + ring * sides
            for side in range(sides):
                a, b = base + side, base + (side + 1) % sides
                u1, u2 = perimeter[side] / perimeter[-1], perimeter[side + 1] / perimeter[-1]
                triangle((a, b, b + sides), ((u1, v1), (u2, v1), (u2, v2)), strip)
                triangle((a, b + sides, a + sides), ((u1, v1), (u2, v2), (u1, v2)), strip)

        cap_uv = tuple(((a + 1) / 2, (b + 1) / 2) for a, b in CHAMFERED_RING)
        for ring, reverse in ((0, True), (len(sections) - 1, False)):
            base = first + ring * sides
            for corner in range(1, sides - 1):
                fan = (0, corner + 1, corner) if reverse else (0, corner, corner + 1)
                triangle(tuple(base + i for i in fan), tuple(cap_uv[i] for i in fan), heel if reverse else toe)

    def along_head(x, y, z):
        return x, y, z

    def along_handle(y, z, x):
        return x, y, z

    def along_blade(y, x, z):
        return x, y, -z

    extrude(
        (
            (-0.113, 0, 0.015, 0.019),
            (-0.092, 0, 0.020, 0.024),
            (0.085, 0, 0.015, 0.019),
            (0.335, -0.008, 0.016, 0.022),
            (0.407, -0.008, 0.018, 0.025),
            (0.424, -0.008, 0.013, 0.020),
        ),
        along_handle,
        "shaft",
    )
    extrude(
        (
            (-0.099, 0, 0.023, 0.027),
            (-0.083, 0, 0.025, 0.029),
            (0.044, 0, 0.021, 0.026),
            (0.061, 0, 0.019, 0.023),
        ),
        along_handle,
        "grip",
    )
    extrude(
        ((-0.111, 0, 0.020, 0.024), (-0.103, 0, 0.025, 0.029), (-0.091, 0, 0.025, 0.029)), along_handle, "foot"
    )
    if tool_family == "pickaxe":
        extrude(
            (
                (-0.183, 0.335, 0.018, 0.018),
                (-0.126, 0.378, 0.032, 0.026),
                (-0.035, 0.397, 0.037, 0.039),
                (0.037, 0.397, 0.036, 0.038),
                (0.127, 0.369, 0.024, 0.031),
                (0.194, 0.327, 0.013, 0.019),
                (0.226, 0.291, 0.005, 0.009),
            ),
            along_head,
            "head",
        )
    else:
        for i, (axis, sections) in enumerate(HEAD_PROFILES[tool_family]):
            extrude(sections, along_blade if axis == "shaft" else along_head, ("head", "left", "right")[i])
    extrude(
        (
            (0.336, -0.005, 0.023, 0.027),
            (0.345, -0.005, 0.032, 0.035),
            (0.372, -0.005, 0.031, 0.034),
            (0.380, -0.005, 0.025, 0.028),
        ),
        along_handle,
        "collar",
    )
    return vertices, triangles


def obj_source(vertices, triangles, item_id=ITEM_ID):
    lines = [
        f"# Blockiverse {item_id}. Coordinates in meters.",
        f"mtllib {item_id}.mtl",
        f"o {item_id}",
        "usemtl pickaxe_atlas",
        "s off",
    ]
    lines.extend(f"v {x:.6f} {y:.6f} {z:.6f}" for x, y, z in vertices)
    for triangle in triangles:
        lines.extend(f"vt {u:.6f} {v:.6f}" for u, v in triangle.uv)
    lines.extend(f"vn {x:.6f} {y:.6f} {z:.6f}" for x, y, z in (t.normal for t in triangles))
    for i, triangle in enumerate(triangles):
        corners = [f"{vertex + 1}/{i * 3 + corner + 1}/{i + 1}" for corner, vertex in enumerate(triangle.indices)]
        lines.append("f " + " ".join(corners))
    return "\n".join(lines) + "\n"


def render_reference(vertices, triangles, atlas, size=512):
    """Rasterize the same mesh and atlas with a fixed orthographic camera and matte key light."""
    from PIL import Image

    view = unit((0.37, 0.26, 1))
    right = unit(cross((0, 1, 0), view))
    up = cross(view, right)
    cosine, sine = math.cos(math.radians(24)), math.sin(math.radians(24))
    key = unit((-0.50, 0.74, 0.75))
    projected = []
    for vertex in vertices:
        x, y = dot(vertex, right), dot(vertex, up)
        projected.append((x * cosine + y * sine, -x * sine + y * cosine, dot(vertex, view)))
    left, bottom, _ = (min(axis) for axis in zip(*projected))
    right_edge, top, _ = (max(axis) for axis in zip(*projected))
    scale = size * 0.86 / max(right_edge - left, top - bottom)
    center_x, center_y = (left + right_edge) / 2, (bottom + top) / 2
    points = [((x - center_x) * scale + size / 2, (center_y - y) * scale + size / 2, z) for x, y, z in projected]

    reference = Image.new("RGBA", (size, size))
    pixels = reference.load()
    colors = atlas.load()
    depth = [-math.inf] * (size * size)
    for triangle in triangles:
        if dot(triangle.normal, view) <= 0:
            continue
        (ax, ay, az), (bx, by, bz), (cx, cy, cz) = (points[index] for index in triangle.indices)
        determinant = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(determinant) < 0.00001:
            continue
        (au, av), (bu, bv), (cu, cv) = triangle.uv
        shade = 0.66 + 0.37 * max(0, dot(triangle.normal, key))
        palette = tuple(min(255, round(channel * shade)) for channel in range(256))
        for y in range(math.floor(min(ay, by, cy)), math.ceil(max(ay, by, cy))):
            for x in range(math.floor(min(ax, bx, cx)), math.ceil(max(ax, bx, cx))):
                dx, dy = x + 0.5 - cx, y + 0.5 - cy
                a = ((by - cy) * dx + (cx - bx) * dy) / determinant
                b = ((cy - ay) * dx + (ax - cx) * dy) / determinant
                c = 1 - a - b
                if min(a, b, c) < -1e-9:
                    continue
                z = a * az + b * bz + c * cz
                index = y * size + x
                if z <= depth[index]:
                    continue
                depth[index] = z
                u = a * au + b * bu + c * cu
                v = a * av + b * bv + c * cv
                red, green, blue = colors[int(u * ATLAS_SIZE), int((1 - v) * ATLAS_SIZE)]
                pixels[x, y] = (palette[red], palette[green], palette[blue], 255)
    return reference


def export(output, *, item_id=ITEM_ID):
    from asset_preparation import prepare_candidate
    from PIL import Image

    output = output.resolve()
    if any(output.is_relative_to(ROOT / folder) for folder in ("Assets", "Packages")):
        raise ValueError("The prototype must be staged outside Unity's Assets and Packages folders.")
    if output.exists():
        raise FileExistsError(f"Choose a new staging directory. This directory already exists: {output}")
    tool_family = item_id.rsplit("_", 1)[-1]
    if (
        tool_family not in {"pickaxe", *HEAD_PROFILES}
        or not item_id.isascii()
        or not item_id.replace("_", "").isalnum()
    ):
        raise ValueError(f"Unsupported equipped tool ID: {item_id}")
    vertices, triangles = build_tool(tool_family)
    atlas = make_atlas(item_id)
    image = render_reference(vertices, triangles, atlas, size=1024).resize((512, 512), Image.Resampling.LANCZOS)

    output.mkdir(parents=True, exist_ok=False)
    (output / f"{item_id}.obj").write_text(
        obj_source(vertices, triangles, item_id), encoding="ascii", newline="\n"
    )
    (output / f"{item_id}.mtl").write_text(
        f"newmtl pickaxe_atlas\nKa 0.3 0.3 0.3\nKd 1.0 1.0 1.0\nKs 0.0 0.0 0.0\nillum 1\nmap_Kd {item_id}_albedo.png\n",
        encoding="ascii",
        newline="\n",
    )
    atlas.save(output / f"{item_id}_albedo.png")
    reference = output / f"{item_id}_reference.png"
    image.save(reference)
    prepare_candidate(reference, output / f"{item_id}_icon.png", "inventory_icon")

    report = {
        "asset_id": item_id,
        "source": "original procedural mesh",
        "tool_family": tool_family,
        "grip_pivot_meters": [0, 0, 0],
        "shaft_axis": "+Y",
        "pick_end_axis": "+X",
        "bounds_meters": [[min(axis), max(axis)] for axis in zip(*vertices)],
        "position_count": len(vertices),
        "triangle_count": len(triangles),
        "material_slot_count": 1,
        "atlas_pixels": [ATLAS_SIZE, ATLAS_SIZE],
        "atlas_recipe": "scripts/art/tool_surfaces.py",
    }
    (output / "prototype.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8", newline="\n")
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--item-id", default=ITEM_ID, help="Canonical tool ID ending in a supported tool family.")
    parser.add_argument(
        "--output", type=Path, help="New staging directory outside Unity's Assets and Packages folders."
    )
    args = parser.parse_args()
    try:
        output = args.output or ROOT / ".blockiverse-art" / args.item_id
        report = export(output, item_id=args.item_id)
    except (OSError, ValueError) as error:
        parser.exit(1, f"{error}\n")
    print(f"Staged {args.item_id} ({report['triangle_count']} triangles) in {output.resolve()}")


if __name__ == "__main__":
    main()
