#!/usr/bin/env python3
"""Stage a grip-centered equipped tool and render its icon from the exported mesh."""

import argparse
from dataclasses import dataclass
import hashlib
import io
import json
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageOps


ROOT = Path(__file__).resolve().parents[2]
ITEM_ID = "flint_pickaxe"
ATLAS_SIZE = 512
TILE_SIZE = ATLAS_SIZE // 2
TILE_GUTTER = 24
TILES = {"flint": (0, 0), "timber": (1, 0), "fiber": (0, 1), "wrap": (1, 1)}
COLORS = {"flint": (86, 118, 141), "timber": (172, 103, 53), "fiber": (181, 131, 65), "wrap": (48, 102, 94)}
# Ring points are counterclockwise looking down the positive extrusion axis.
CHAMFERED_RING = ((-.64, -1), (.64, -1), (1, -.64), (1, .64), (.64, 1), (-.64, 1), (-1, .64), (-1, -.64))

# Cross-sections of the working heads, in meters, from the grip-centered origin.
HEAD_PROFILES = {
    "spade": (
        ("shaft", ((.355, 0, .021, .027), (.403, 0, .052, .015), (.489, 0, .060, .012),
                   (.536, 0, .039, .009), (.555, 0, .008, .005))),
    ),
    "axe": (
        ("head", ((-.063, .381, .024, .026), (.006, .381, .034, .028),
                  (.073, .378, .058, .021), (.132, .375, .076, .010), (.145, .375, .061, .003))),
    ),
    "sickle": (
        ("head", ((-.021, .416, .022, .025), (.035, .473, .026, .022), (.103, .481, .024, .017),
                  (.162, .447, .023, .014), (.194, .391, .016, .010), (.199, .344, .004, .004))),
    ),
    "mallet": (
        ("head", ((-.132, .385, .042, .042), (-.107, .385, .060, .060),
                  (.093, .385, .060, .060), (.119, .385, .043, .043))),
    ),
    "knife": (
        ("shaft", ((.365, 0, .022, .015), (.426, 0, .033, .012),
                   (.494, .008, .024, .008), (.551, .014, .005, .003))),
    ),
    "tiller": (
        ("head", ((-.054, .397, .022, .032), (.070, .395, .024, .033), (.093, .390, .017, .025))),
        ("shaft", ((.258, -.081, .010, .010), (.307, -.081, .015, .012), (.409, -.062, .022, .017))),
        ("shaft", ((.258, .081, .010, .010), (.307, .081, .015, .012), (.409, .062, .022, .017))),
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


def atlas_uv(material, u, v):
    column, row = TILES[material]
    usable = TILE_SIZE - 2 * TILE_GUTTER
    return (
        (column * TILE_SIZE + TILE_GUTTER + u * usable) / ATLAS_SIZE,
        1 - (row * TILE_SIZE + TILE_GUTTER + (1 - v) * usable) / ATLAS_SIZE,
    )


def flint_pickaxe(tool_family="pickaxe"):
    vertices = []
    triangles = []

    def triangle(indices, uv, material):
        a, b, c = (vertices[index] for index in indices)
        normal = unit(cross(difference(b, a), difference(c, a)))
        triangles.append(Triangle(indices, tuple(atlas_uv(material, *point) for point in uv), normal))

    def extrude(sections, point, material):
        """A strip of chamfered rings, with wrapped side UVs and planar cap UVs."""
        first = len(vertices)
        sides = len(CHAMFERED_RING)
        for position, offset, width, depth in sections:
            vertices.extend(point(position, offset + u * width, v * depth) for u, v in CHAMFERED_RING)

        start = sections[0][0]
        length = sections[-1][0] - start
        for ring, (lower, upper) in enumerate(zip(sections, sections[1:])):
            v1, v2 = (lower[0] - start) / length, (upper[0] - start) / length
            base = first + ring * sides
            for side in range(sides):
                a, b = base + side, base + (side + 1) % sides
                u1, u2 = side / sides, (side + 1) / sides
                triangle((a, b, b + sides), ((u1, v1), (u2, v1), (u2, v2)), material)
                triangle((a, b + sides, a + sides), ((u1, v1), (u2, v2), (u1, v2)), material)

        cap_uv = tuple(((a + 1) / 2, (b + 1) / 2) for a, b in CHAMFERED_RING)
        for ring, reverse in ((0, True), (len(sections) - 1, False)):
            base = first + ring * sides
            for corner in range(1, sides - 1):
                fan = (0, corner + 1, corner) if reverse else (0, corner, corner + 1)
                triangle(tuple(base + i for i in fan), tuple(cap_uv[i] for i in fan), material)

    def along_head(x, y, z):
        return x, y, z

    def along_handle(y, z, x):
        return x, y, z

    def along_blade(y, x, z):
        return x, y, -z

    extrude(((-.113, 0, .015, .019), (-.092, 0, .020, .024), (.085, 0, .015, .019),
             (.335, -.008, .016, .022), (.407, -.008, .018, .025), (.424, -.008, .013, .020)),
            along_handle, "timber")
    extrude(((-.099, 0, .023, .027), (-.083, 0, .025, .029), (.044, 0, .021, .026),
             (.061, 0, .019, .023)), along_handle, "wrap")
    extrude(((-.111, 0, .020, .024), (-.103, 0, .025, .029), (-.091, 0, .025, .029)),
            along_handle, "fiber")
    if tool_family == "pickaxe":
        extrude(((-.183, .335, .018, .018), (-.126, .378, .032, .026), (-.035, .397, .037, .039),
                 (.037, .397, .036, .038), (.127, .369, .024, .031), (.194, .327, .013, .019),
                 (.226, .291, .005, .009)), along_head, "flint")
    else:
        for axis, sections in HEAD_PROFILES[tool_family]:
            extrude(sections, along_blade if axis == "shaft" else along_head, "flint")
    extrude(((.336, -.005, .023, .027), (.345, -.005, .032, .035), (.372, -.005, .031, .034),
             (.380, -.005, .025, .028)), along_handle, "fiber")
    return vertices, triangles


def make_atlas(flint_surface):
    atlas = Image.new("RGB", (ATLAS_SIZE, ATLAS_SIZE))
    for material, (column, row) in TILES.items():
        tile = Image.new("RGB", (TILE_SIZE, TILE_SIZE), COLORS[material])
        draw = ImageDraw.Draw(tile)
        if material == "flint":
            draw.polygon(((0, 41), (94, 0), (190, 70), (135, 139), (0, 167)), fill=(101, 137, 156))
            draw.polygon(((190, 70), (255, 47), (255, 204), (135, 139)), fill=(77, 108, 128))
            draw.polygon(((0, 167), (135, 139), (206, 255), (12, 255)), fill=(90, 125, 146))
        elif material == "timber":
            for x in (2, 66, 153, 206):
                draw.polygon(((x, 0), (x + 18, 0), (x + 30, 128), (x + 11, 255), (x + 7, 126)), fill=(192, 126, 64))
        else:
            stripe, sheen = ((68, 128, 114), (87, 147, 127)) if material == "wrap" else ((143, 94, 48), (207, 157, 85))
            for y in range(-36, TILE_SIZE + 37, 36):
                draw.line(((0, y), (255, y + 31)), fill=stripe, width=8)
                draw.line(((0, y + 8), (255, y + 39)), fill=sheen, width=3)
        atlas.paste(tile, (column * TILE_SIZE, row * TILE_SIZE))

    if flint_surface is not None:
        with Image.open(io.BytesIO(flint_surface)) as source:
            if getattr(source, "is_animated", False):
                raise ValueError("The flint surface must be one still image.")
            surface = ImageOps.exif_transpose(source).convert("RGBA")
            if surface.getchannel("A").getextrema() != (255, 255):
                raise ValueError("The flint surface must be an opaque, full-bleed material image.")
            tile = ImageOps.fit(surface.convert("RGB"), (TILE_SIZE, TILE_SIZE), Image.Resampling.LANCZOS)
        atlas.paste(tile, (0, 0))
    return atlas


def obj_source(vertices, triangles, item_id=ITEM_ID):
    lines = [f"# Blockiverse {item_id}. Coordinates in meters.", f"mtllib {item_id}.mtl",
             f"o {item_id}", "usemtl pickaxe_atlas", "s off"]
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
    view = unit((.37, .26, 1))
    right = unit(cross((0, 1, 0), view))
    up = cross(view, right)
    cosine, sine = math.cos(math.radians(24)), math.sin(math.radians(24))
    key = unit((-.50, .74, .75))
    projected = []
    for vertex in vertices:
        x, y = dot(vertex, right), dot(vertex, up)
        projected.append((x * cosine + y * sine, -x * sine + y * cosine, dot(vertex, view)))
    left, bottom, _ = (min(axis) for axis in zip(*projected))
    right_edge, top, _ = (max(axis) for axis in zip(*projected))
    scale = size * .86 / max(right_edge - left, top - bottom)
    center_x, center_y = (left + right_edge) / 2, (bottom + top) / 2
    points = [((x - center_x) * scale + size / 2, (center_y - y) * scale + size / 2, z)
              for x, y, z in projected]

    reference = Image.new("RGBA", (size, size))
    pixels = reference.load()
    colors = atlas.load()
    depth = [-math.inf] * (size * size)
    for triangle in triangles:
        if dot(triangle.normal, view) <= 0:
            continue
        (ax, ay, az), (bx, by, bz), (cx, cy, cz) = (points[index] for index in triangle.indices)
        determinant = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(determinant) < .00001:
            continue
        (au, av), (bu, bv), (cu, cv) = triangle.uv
        shade = .66 + .37 * max(0, dot(triangle.normal, key))
        palette = tuple(min(255, round(channel * shade)) for channel in range(256))
        for y in range(math.floor(min(ay, by, cy)), math.ceil(max(ay, by, cy))):
            for x in range(math.floor(min(ax, bx, cx)), math.ceil(max(ax, bx, cx))):
                dx, dy = x + .5 - cx, y + .5 - cy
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


def export(output, flint_surface=None, *, item_id=ITEM_ID):
    from asset_preparation import prepare_candidate

    output = output.resolve()
    if any(output.is_relative_to(ROOT / folder) for folder in ("Assets", "Packages")):
        raise ValueError("The prototype must be staged outside Unity's Assets and Packages folders.")
    if output.exists():
        raise FileExistsError(f"Choose a new staging directory. This directory already exists: {output}")
    surface = flint_surface.read_bytes() if flint_surface is not None else None
    tool_family = item_id.rsplit("_", 1)[-1]
    if tool_family not in {"pickaxe", *HEAD_PROFILES} or not item_id.isascii() or not item_id.replace("_", "").isalnum():
        raise ValueError(f"Unsupported equipped tool ID: {item_id}")
    vertices, triangles = flint_pickaxe(tool_family)
    atlas = make_atlas(surface)
    image = render_reference(vertices, triangles, atlas, size=1024).resize((512, 512), Image.Resampling.LANCZOS)

    output.mkdir(parents=True, exist_ok=False)
    (output / f"{item_id}.obj").write_text(obj_source(vertices, triangles, item_id), encoding="ascii", newline="\n")
    (output / f"{item_id}.mtl").write_text(
        f"newmtl pickaxe_atlas\nKa 0.3 0.3 0.3\nKd 1.0 1.0 1.0\nKs 0.0 0.0 0.0\nillum 1\nmap_Kd {item_id}_albedo.png\n",
        encoding="ascii", newline="\n",
    )
    atlas.save(output / f"{item_id}_albedo.png")
    reference = output / f"{item_id}_reference.png"
    image.save(reference)
    prepare_candidate(reference, output / f"{item_id}_icon.png", "inventory_icon")

    report = {
        "asset_id": item_id,
        "source": "original procedural mesh",
        "tool_family": tool_family,
        "flint_surface_sha256": hashlib.sha256(surface).hexdigest() if surface is not None else None,
        "grip_pivot_meters": [0, 0, 0],
        "shaft_axis": "+Y",
        "pick_end_axis": "+X",
        "bounds_meters": [[min(axis), max(axis)] for axis in zip(*vertices)],
        "position_count": len(vertices),
        "triangle_count": len(triangles),
        "material_slot_count": 1,
        "atlas_pixels": [ATLAS_SIZE, ATLAS_SIZE],
        "atlas_top_left_tile": "flint",
    }
    (output / "prototype.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8", newline="\n")
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--item-id", default=ITEM_ID, help="Canonical tool ID ending in a supported tool family.")
    parser.add_argument("--output", type=Path,
                        help="New staging directory outside Unity's Assets and Packages folders.")
    parser.add_argument("--flint-surface", type=Path, help="Optional approved full-bleed opaque flint albedo image.")
    args = parser.parse_args()
    try:
        output = args.output or ROOT / ".blockiverse-art" / args.item_id
        report = export(output, args.flint_surface, item_id=args.item_id)
    except (OSError, ValueError) as error:
        parser.exit(1, f"{error}\n")
    print(f"Staged {args.item_id} ({report['triangle_count']} triangles) in {output.resolve()}")


if __name__ == "__main__":
    main()
