"""Compare app intervals and headset delivery, one independent run at a time.

Usage: python -B scripts/diagnostics/quest_delivery.py <folder> <label>...
Add --windows for individual VrApi windows rather than the per-leg summary.
Output is CSV. A blank counter is unavailable. No device access is required.
"""
import argparse
from bisect import bisect_right
import csv
import math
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
    "decisions": "Blockiverse.Npc.Advance", "snapshot": "Blockiverse.Npc.Publish",
    "views": "Blockiverse.Npc.SyncViews", "speaker": "Blockiverse.Npc.Speaker",
    "release": "Blockiverse.Npc.ReleaseAsset",
}
COUNTS = ("allocatedBytes", "drawCalls", "batches", "setPass", "triangles")


# CSV intervals have only three decimal places. The JSON count was measured
# before rounding. Keep the old, more selective hitch filter for attribution.
LONG_INTERVAL_MS = 1.5 * 1000 / 72


def validate_intervals(label, leg, intervals):
    if (not intervals or len(intervals) != leg["frames"] or
            not all(math.isfinite(v) and v > 0 for v in intervals) or
            not math.isclose(max(intervals), leg["intervalMs"]["max"], abs_tol=.001)):
        raise ValueError(f"{label}: interval samples disagree with receipt for {leg['name']}")


def active_samples(values):
    # At five decisions per second a p95 across 72 frames mostly measures idle time.
    positive = sorted(v for v in values if v > 0)
    return len(positive), positive[math.ceil(.95 * len(positive)) - 1] if positive else None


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
                if not math.isfinite(end) or end < 0 or (times and end < times[-1]):
                    raise ValueError(f"{label}: invalid frame timing")
                times.append(end)
                values.append(row)
            validate_intervals(label, leg, [float(r["interval"]) for r in values])
            yield times, values
        if next(rows, None) is not None:
            raise ValueError(f"{label}: unexpected extra rows")


def population_work(rows):
    # A count recorder can be unavailable (-1) or flush one frame away
    # from a timing marker. Never silently pair such rows with a decision.
    marker = COLUMNS["decisions"]
    fields = ("actors", "decisions", "localSearches", "localNodes", "deferredPaths")
    available = bool(rows and marker in rows[0] and all(k in rows[0] for k in fields))
    active = [r for r in rows if float(r[marker]) > 0 and float(r["actors"]) > 0
              and float(r["decisions"]) > 0] if available else []
    actors = [int(r["actors"]) for r in active]

    def total(key):
        counts = [int(r[key]) for r in active]
        return sum(counts) if counts and min(counts) >= 0 else None

    return dict(npcMatchedSamples=len(active) if available else None,
                npcActorsMin=min(actors, default=None), npcActorsMax=max(actors, default=None),
                npcDecisions=total("decisions"), npcSearches=total("localSearches"),
                npcNodes=total("localNodes"), npcDeferred=total("deferredPaths"))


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
    result["longIntervals"] = sum(float(r["interval"]) > LONG_INTERVAL_MS for r in rows) if rows else None
    name = COLUMNS["decisions"]
    count, p95 = active_samples(float(r[name]) for r in rows if name in r)
    result["decisionSamples"] = count if rows and name in rows[0] else None
    result["decisionActiveP95Ms"] = p95
    result.update(population_work(rows))
    return result


def cadence(leg, values):
    # One-period jitter around 13.888889 ms can dominate the strict budget
    # count. Attribute a missed tick only when the nearest whole number of
    # display periods is at least two. Keep runtime stale frames independent.
    long_count = leg.get("multiPeriodIntervals")
    extra = leg.get("estimatedExtraPeriods")
    source = "receipt"
    if long_count is None and values:
        source = "csv"
        intervals = [float(row["interval"]) for row in values]
        long_count = sum(ms > LONG_INTERVAL_MS for ms in intervals)
        extra = sum(max(0, math.ceil(ms * 72 / 1000 - .5) - 1) for ms in intervals)
    if long_count is None and extra is None:
        return dict(cadenceSource=None, multiPeriodIntervals=None, multiPeriodPct=None, estimatedExtraPeriods=None)
    if not isinstance(long_count, int) or not isinstance(extra, int) or not 0 <= long_count <= leg["frames"] or extra < long_count:
        raise ValueError("Invalid multi-period counts")
    return dict(cadenceSource=source, multiPeriodIntervals=long_count,
                multiPeriodPct=round(100 * long_count / leg["frames"], 3), estimatedExtraPeriods=extra)


def delivery(folder, label, windows=False):
    legs = list(runtime_legs(folder, label))
    report = legs[0][0]
    profiled = report["profileStages"]
    source = frames(folder, label, report)
    for _, leg, start, samples in legs:
        times, values = next(source) if profiled else ([], [])
        late = 100 * leg["overBudget"] / leg["frames"]
        adjusted = leg.get("overBudgetBeyondPrecision")
        adjusted_pct = 100 * adjusted / leg["frames"] if adjusted is not None else None
        thermal = leg.get("thermalStatus", -1)
        base = dict(run=label, build=report["build"], mode="stages" if profiled else "timing",
                    presenceOverride=report.get("presenceOverridden"), seed=report["seed"], leg=leg["name"],
                    warmupSec=leg.get("warmupSeconds"), appFps=round(leg["fps"], 3),
                    **cadence(leg, values), appOverBudget=leg["overBudget"], strictOverBudgetPct=round(late, 3),
                    adjustedLatePct=adjusted_pct,
                    appPass=leg["fps"] >= 71.5 and (adjusted_pct if adjusted_pct is not None else late) <= 1
                    and leg.get("emptyColumnFrames", 0) == 0, emptyFrames=leg.get("emptyColumnFrames"),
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
