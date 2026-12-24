"""Compare fixed patches across the Unity stereo wood and foliage motion probe."""
import argparse
import json
import runpy
from pathlib import Path
from statistics import mean

read = runpy.run_path(str(Path(__file__).with_name("generate-art-assets.py")))["read_rgba_png"]
# Top-left origin, both 256px views. Leave room for 11 steps of .09 degrees
# and the interocular shift. Exclude the moving door, sky and bed silhouettes
# when measuring the front face of Work Plank.
PATCHES = {
    "plank interior": (54, 98, 83, 122),
    "door edge": (85, 64, 107, 123),
    "bed corner": (121, 114, 174, 142),
    "stone control": (179, 190, 224, 215),
    "leaf shadow edge": (48, 138, 80, 177),
    "log shadow edge": (171, 138, 202, 177),
}


def measure(directory, trial):
    results = {name: [] for name in PATCHES}
    for eye in ("Left", "Right"):
        previous = None
        for frame in range(12):
            pixels = read(directory.resolve() / f"Surface-{trial}-{frame:02d}-{eye}.png")
            if len(pixels) != 256 or len(pixels[0]) != 256:
                raise ValueError("Camera projection changed. Recheck patch bounds.")
            if previous is not None:
                for name, (x0, y0, x1, y1) in PATCHES.items():
                    results[name].extend(abs(pixels[y][x][1] - previous[y][x][1])
                                         for x in range(x0, x1) for y in range(y0, y1))
            previous = pixels
    return {key: [round(mean(values), 4), sorted(values)[len(values) * 99 // 100], max(values)]
            for key, values in results.items()}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="Unity Water or archived Surface folder")
    args = parser.parse_args()
    print(json.dumps({"units": ["mean", "p99", "max"], "channel": "green8 absolute difference",
                      **{trial: measure(args.directory, trial) for trial in ("Still", "Sun", "View")}},
                     indent=2))
