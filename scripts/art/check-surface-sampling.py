"""Reproducible source-mask comparison. This is not a GPU or headset measurement."""
import json
import math
import runpy
from pathlib import Path

art = runpy.run_path(str(Path(__file__).with_name("generate-art-assets.py")))


def tile(image, slot, channel):
    x = (slot % 16) * 48 + 8
    y = (slot // 16) * 48 + 8
    return [[pixel[channel] / 255 for pixel in row[x:x + 32]] for row in image[y:y + 32]]


def probe(data, threshold=None, step=.125):
    # Replay a steady pan across a row. The first derivative measures the
    # largest one-frame jump. Interior flips track unstable cutout silhouettes.
    def scan(row, width, x):
        lo = int(x)
        if not width:
            return row[lo]
        middle = math.floor(x + .5)
        fraction = max(0.0, min(1.0, (x - middle) / width + .5))
        return (1 - fraction) * row[(middle - 1) % len(row)] + fraction * row[middle % len(row)]

    def observe(mask, width):
        jumps = []
        for row in mask:
            before = None
            for i in range(0, int(len(row) / step)):
                value = scan(row, width, step * i)
                if threshold is not None:
                    value = int(value >= threshold)
                if before is not None:
                    jumps.append(abs(value - before))
                before = value
        return [round(max(jumps), 4), round(sum(jumps) / (len(mask) * 32), 4)]

    def mip(src):
        return [[sum((row[x] + row[x + 1]) * .25 for row in src[y:y + 2])
                 for x in range(0, len(src), 2)] for y in range(0, len(src), 2)]

    return dict(point=observe(data, 0), filtered=observe(data, 1),
                mip1=observe(mip(data), 1), mip2=observe(mip(mip(data)), 1))


def main():
    results = {}
    for name in art["BLOCK_TEXTURE_SET_IDS"]:
        image = art["read_rgba_png"](art["texture_set_atlas_path"](name))
        leaf = tile(image, 0x04, 3)
        plank = tile(image, 0x1D, 1)
        results[name] = dict(leaf=probe(leaf, .5), grain=probe(plank),
                             wall=probe([[1.0] * 32] * 32, .5))
        assert results[name]["grain"]["filtered"][0] <= results[name]["grain"]["point"][0]
        assert results[name]["wall"]["filtered"] == [0, 0]
    print(json.dumps(results, indent=2))


if __name__ == "__main__":
    main()
