"""GPU time for each view and look of a review-route probe. No device or Unity access.

Usage: quest_probe.py <folder> <label>...
Reads <label>.log and <label>.json as written by quest-measure.sh. The headset runtime logs the
app's GPU time once a second. Each look keeps the readings that start 2.5 s after it began, so a
reading that covers the previous look is left out.
The headset changes its GPU speed level by itself. "at L4" is the time scaled to level 4 by the
levels' clocks, so looks that ran at different levels can be compared. "raw" is the time as logged.
On USB power, levels 4 and 5 took the same raw time in the same views (December 2026), so level 5 is
not scaled. Whether that holds on battery is not known.
"""
import datetime as D
import json
import re
import statistics
import sys

MHZ = {"2": 456, "3": 492, "4": 545, "5": 545}
folder = sys.argv[1] + "/"
for label in sys.argv[2:]:
    receipt = json.load(open(folder + label + ".json", encoding="utf-8"))
    legs = {leg["name"]: leg for leg in receipt["legs"]}
    marks, rows = [], []
    for line in open(folder + label + ".log", encoding="utf-8", errors="replace"):
        stamp = re.match(r"(\d\d-\d\d \d\d:\d\d:\d\d\.\d+)", line)
        if not stamp:
            continue
        at = D.datetime.strptime(receipt["utc"][:4] + "-" + stamp[1], "%Y-%m-%d %H:%M:%S.%f")
        if "[ReviewRoute] map" in line:
            print(line.split("[ReviewRoute] ")[1].strip())
            continue
        mark = re.search(r"\[ReviewRoute\] (?:running: )?(\S+)", line)
        if mark:
            marks.append((at, mark[1]))
        if "VrApi" in line and " FPS=" in line:
            rows.append((at, float(re.search(r",App=([\d.]+)", line)[1]), re.search(r"/GPU=\d/(\d)", line)[1]))
    print("==", label, receipt["status"], "build", receipt["build"])
    base = {}
    for (start, name), (end, _) in zip(marks, marks[1:]):
        used = [row for row in rows if start + D.timedelta(seconds=2.5) <= row[0] <= end]
        if name not in legs or not used:
            continue
        gpu = [row[1] * MHZ.get(row[2], 545) / 545 for row in used]
        middle = statistics.median(gpu)
        view = name.split("/")[0]
        if name.endswith("/shipped"):
            base[view] = middle
        change = f"{middle - base[view]:+6.2f}" if view in base else "      "
        print(f"{name:26} GPU at L4 {middle:5.2f} ms {change} raw {statistics.median(row[1] for row in used):5.2f} (n={len(gpu)}, {min(gpu):.2f} to {max(gpu):.2f}) "
              f"fps {legs[name]['fps']:5.1f} levels {''.join(sorted({row[2] for row in used}))}"
              + (f" scale {legs[name]['viewportScale']['p50']:.2f} lowest {legs[name]['lowestViewportScale']:.2f}"
                 if "lowestViewportScale" in legs[name] else ""))
