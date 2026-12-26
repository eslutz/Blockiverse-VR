"""Compare app intervals and headset delivery, one independent run at a time.

Usage: python -B scripts/diagnostics/quest_delivery.py <folder> <label>...
Add --windows for individual VrApi windows rather than the per-leg summary.
Output is CSV. A blank counter is unavailable. No device access is required.
"""
import argparse
from bisect import bisect_right
import csv
from pathlib import Path
import sys

from quest_gpu_legs import percentile, runtime_legs


# Delayed streams are not in lockstep. Report independent peaks inside a
# one-second window, never a sum or a claim about a particular displayed frame.
COLUMNS = {
    "interval": "interval", "loop": "PlayerLoop", "cpu": "cpu", "main": "main",
    "render": "render", "jobWait": "WaitForJobGroupID", "xrUpdate": "EarlyUpdate.XRUpdate",
    "presentWait": "Gfx.WaitForPresentOnGfxThread", "gc": "GC.Collect",
    "growth": "Blockiverse.World.CropGrowth", "fluids": "Blockiverse.Frontier.Fluids",
    "adopt": "Blockiverse.Frontier.Adopt", "copy": "Blockiverse.VoxelWorldRenderer.Copy",
    "publish": "Blockiverse.VoxelWorldRenderer.Publish", "upload": "Blockiverse.VoxelWorldRenderer.Upload",
    "farUpload": "Blockiverse.VoxelWorldRenderer.DistantUpload", "cook": "Blockiverse.VoxelWorldRenderer.Cook",
    "pending": "Blockiverse.VoxelWorldRenderer.PendingDistant", "npc": "Blockiverse.Npc.Present",
    "views": "Blockiverse.Npc.SyncViews", "speaker": "Blockiverse.Npc.Speaker",
    "release": "Blockiverse.Npc.ReleaseAsset",
}
COUNTS = ("allocatedBytes", "drawCalls", "batches", "setPass", "triangles")


def frames(folder, label, report):
    if not report["profileStages"]:
        return
    with (Path(folder) / (label + ".frames.csv")).open(encoding="utf-8-sig", newline="") as stream:
        rows = csv.DictReader(stream)
        for leg in report["legs"]:
            times, values = [], []
            for _ in range(leg["frames"]):
                row = next(rows, None)
                if row is None or row["leg"] != leg["name"]:
                    raise ValueError(f"{label}: missing or mismatched rows for {leg['name']}")
                interval = float(row["interval"])
                end = float(row["elapsed"]) if "elapsed" in row else (times[-1] if times else 0) + interval / 1000
                if interval <= 0 or (times and end < times[-1]):
                    raise ValueError(f"{label}: invalid frame timing")
                times.append(end)
                values.append(row)
            if not values or abs(max(float(r["interval"]) for r in values) - leg["intervalMs"]["max"]) > .001:
                raise ValueError(f"{label}: interval peak disagrees with receipt for {leg['name']}")
            yield times, values
        if next(rows, None) is not None:
            raise ValueError(f"{label}: unexpected extra rows")


def peaks(rows):
    result = {}
    for title, key in COLUMNS.items():
        top = max((float(r[key]) for r in rows if key in r), default=0)
        result[title + "MaxMs"] = top if top > 0 else None
    for key in COUNTS:
        top = max((float(r[key]) for r in rows if key in r), default=-1)
        result[key + "Max"] = int(top) if top >= 0 else None
    result["minScale"] = min((float(r["viewportScale"]) for r in rows
                              if "viewportScale" in r and float(r["viewportScale"]) > 0), default=None)
    return result


def delivery(folder, label, windows=False):
    legs = list(runtime_legs(folder, label))
    report = legs[0][0]
    profiled = report["profileStages"]
    source = frames(folder, label, report)
    for _, leg, start, samples in legs:
        times, values = next(source) if profiled else ([], [])
        late = 100 * leg["overBudget"] / leg["frames"]
        thermal = leg.get("thermalStatus", -1)
        base = dict(run=label, build=report["build"], mode="stages" if profiled else "timing",
                    presenceOverride=report.get("presenceOverridden"), seed=report["seed"], leg=leg["name"],
                    warmupSec=leg.get("warmupSeconds"), appFps=round(leg["fps"], 3), latePct=round(late, 3),
                    appPass=leg["fps"] >= 71.5 and late <= 1, emptyFrames=leg.get("emptyColumnFrames"),
                    xrDrops=leg["dropped"] if leg["dropped"] >= 0 else None, thermalEnd=thermal if thermal >= 0 else None)
        if windows:
            for sample in samples:
                end = (sample.stamp - start).total_seconds()
                window = values[bisect_right(times, end - 1):bisect_right(times, end)]
                yield dict(**base, endSec=round(end, 4), runtimeFps=sample.fps, stale=sample.stale,
                           longestStale=sample.stale_max, gpuMs=sample.gpu_ms, cpuLevel=sample.cpu_level,
                           gpuLevel=sample.gpu_level, tempC=sample.temperature,
                           intervalRows=len(window) if profiled else None, **peaks(window))
        else:
            yield dict(**base, secondsSampled=len(samples), runtimeFpsMin=min(s.fps for s in samples),
                       stalePerSample=round(sum(s.stale for s in samples) / len(samples), 3),
                       staleWorstSecond=max(s.stale for s in samples), staleFirstSecond=samples[0].stale,
                       staleWorstLater=max((s.stale for s in samples[1:]), default=None),
                       longestStale=max((s.stale_max for s in samples if s.stale_max is not None), default=None),
                       gpuMsP95=percentile([s.gpu_ms for s in samples], .95),
                       levels=" ".join(sorted({s.cpu_level + "/" + s.gpu_level for s in samples})),
                       tempMaxC=max(s.temperature for s in samples), **peaks(values))
    if next(source, None) is not None:
        raise ValueError(f"{label}: extra legs")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder")
    parser.add_argument("labels", nargs="+")
    parser.add_argument("--windows", action="store_true")
    args = parser.parse_args()
    results = [row for label in args.labels for row in delivery(args.folder, label, args.windows)]
    writer = csv.DictWriter(sys.stdout, fieldnames=results[0], lineterminator="\n")
    writer.writeheader()
    writer.writerows(results)
