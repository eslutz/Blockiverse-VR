"""Deterministic 32 px Enhanced environment art. Other texture sets use their own sources."""
import math
import random
from pathlib import Path


CUTOUTS = Path("Assets/Blockiverse/Art/Textures/Environment")
ENHANCED = Path("Assets/Blockiverse/Art/Textures/Blocks/TextureSets/enhanced/Source")
WOOD = {"branchwood_log", "charred_log", "smooth_branchwood", "resin_knot",
        "branchwood_log_end", "smooth_branchwood_end"}
GROUND = {"surface_pebbles", "flinty_shingle", "shellgrit_bed", "brightsalt_crust",
          "fallen_leaves", "snow_lichen", "moss_carpet", "leafmoss"}


def is_override(root, name):
    return name in WOOD or name in GROUND or (Path(root) / CUTOUTS / (name + ".png")).is_file()


def blend(a, b, weight):
    return tuple(round(x * (1 - weight) + y * weight) for x, y in zip(a, b))


def plant(source, name):
    from PIL import Image

    with Image.open(source) as image:
        cutout = image.convert("RGBA")
    cutout = cutout.crop(cutout.getchannel("A").point(lambda a: 255 if a >= 128 else 0).getbbox())
    height = 32
    if "_s" in name and name.rsplit("_s", 1)[1].isdigit():
        family, stage = name.rsplit("_s", 1)
        sizes = {"berrybush": (13, 17, 20, 24, 28), "grain_stalk": (12, 17, 22, 28),
                 "reedgrass": (14, 20, 27), "sapling": (24, 31)}
        height = sizes[family][int(stage) - 1]
    elif name == "sapling":
        height = 16
    cutout.thumbnail((32, height), Image.Resampling.LANCZOS)
    image = Image.new("RGBA", (32, 32))
    image.paste(cutout, ((32 - cutout.width) // 2, 32 - cutout.height))
    return image


def wood_pixels(name, base, light):
    from PIL import Image, ImageDraw

    image = Image.new("RGBA", (32, 32))
    end = name.endswith("_end")
    for y in range(32):
        for x in range(32):
            if end:
                radius = math.hypot((x - 14) * 1.07, y - 16)
                grain = math.cos(radius * 1.43 + 0.6 * math.sin(y * 0.31))
            else:
                grain = math.cos(x * 1.18 + 0.9 * math.sin(y * math.tau / 32 + x * 0.18))
            value = 0.44 + 0.29 * grain + 0.14 * math.cos(x * math.pi / 8)
            image.putpixel((x, y), blend(base, light, value) + (255,))
    draw = ImageDraw.Draw(image)
    if name == "resin_knot":
        for box, color in [((9, 7, 23, 25), base), ((11, 8, 21, 22), light),
                           ((14, 10, 19, 15), (255, 205, 105))]:
            draw.ellipse(box, fill=color)
    elif name == "charred_log":
        for offset in (2, 13, 26):
            draw.line([(offset, 0), (offset + 1, 6), (offset - 2, 13), (offset, 20)], fill=(40, 35, 36), width=2)
    return image


def ground_pixels(name, base, light, seed):
    from PIL import Image, ImageDraw

    transparent = name in {"fallen_leaves", "snow_lichen", "moss_carpet", "leafmoss"}
    image = Image.new("RGBA", (32, 32), (0, 0, 0, 0) if transparent else base + (255,))
    rng = random.Random(seed)
    draw = ImageDraw.Draw(image)
    count = {"fallen_leaves": 19, "leafmoss": 50, "moss_carpet": 55, "snow_lichen": 38}.get(name, 28)
    for _ in range(count):
        cx, cy = rng.randrange(32), rng.randrange(32)
        size = rng.randrange(3, 7)
        color = blend(base, light, rng.uniform(0.2, 0.78))
        edge = blend(color, light, 0.65)
        # Wrap every facet at both edges so patches and voxel faces tile cleanly.
        for dx in (-32, 0, 32):
            for dy in (-32, 0, 32):
                x, y = cx + dx, cy + dy
                if name in {"leafmoss", "fallen_leaves"}:
                    draw.polygon([(x-size, y+2), (x-2, y-2), (x+size, y-3), (x+2, y+2)], fill=color)
                    draw.line((x-2, y+1, x+2, y-1), fill=edge)
                elif name in {"snow_lichen", "moss_carpet", "surface_pebbles", "shellgrit_bed"}:
                    draw.ellipse((x-size, y-2, x+1, y+2), fill=color)
                    draw.line((x-size+1, y-1, x-2, y-2), fill=edge)
                    if name == "shellgrit_bed":
                        draw.point((x-2, y+1), fill=base)
                else:
                    draw.polygon([(x-size, y), (x-2, y-3), (x+2, y-1), (x, y+2)], fill=color)
                    draw.line((x-size, y, x-2, y-3), fill=edge)
    return image


def rebuild(root, blocks):
    for name, _, base, accent, _, seed in blocks:
        if not is_override(root, name):
            continue
        if name in WOOD:
            image = wood_pixels(name, base, accent)
        elif name in GROUND:
            image = ground_pixels(name, base, accent, seed)
        else:
            image = plant(root / CUTOUTS / (name + ".png"), name)
        image.save(root / ENHANCED / (name + ".png"), compress_level=9)


if __name__ == "__main__":
    import runpy
    root = Path(__file__).resolve().parents[2]
    generator = runpy.run_path(str(root / "scripts/art/generate-art-assets.py"))
    rebuild(root, generator["BLOCKS"])
    generator["write_texture_set_atlas"]("enhanced")
    generator["write_grove"]()
