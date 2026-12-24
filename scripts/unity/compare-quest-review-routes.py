"""Compare paired synthetic Quest review receipts. No device or Unity access."""

import argparse
import csv
from datetime import datetime
import hashlib
import json
import math
from pathlib import Path
from statistics import median
import sys


STAGES = ("spawn", "camp", "uphill", "recovery", "return", "frontier-arrival",
          "cold", "cold-return", "repeat", "repeat-return", "settle")
SHORT = {"recovery", "frontier-arrival", "settle"}
TIMINGS = ("intervalMs", "cpuFrameMs", "gpuFrameMs", "xrGpuMs", "gcBytes")
QUANTILES = ("p50", "p95", "p99", "max")
COUNTERS = ("fps", "frames", "seconds", "overBudget", "longestMissStreak", "dropped",
            "peakVisualQueue", "peakColliderQueue", "emptyColumnFrames", "lastBusySecond",
            "finalColumns", "loaded", "released", "unityAllocatedBytes", "managedHeapBytes",
            "thermalStatus")
CONFIG = ("device", "unity", "viewChunks", "eyeWidth", "eyeHeight", "hz", "foveation", "profileStages",
          "presenceOverridden")


def number(value, minimum=0):
    if type(value) not in (int, float) or not math.isfinite(value) or value < minimum:
        raise ValueError(f"invalid measurement {value!r}")
    return value


def add_distribution(values, key, series, frames):
    count = series["samples"]
    if type(count) is not int or not 0 <= count <= frames:
        raise ValueError(f"invalid {key} sample count")
    values[key + ".samples"] = count
    previous = 0
    for field in QUANTILES:
        if count:
            previous = number(series[field], previous)
        values[key + "." + field] = previous if count else None


def metrics(leg, profile):
    values = {}
    for key in COUNTERS:
        value = number(leg[key], -1 if key in ("dropped", "thermalStatus") else 0)
        values[key] = None if value == -1 else value
    frames = leg["frames"]
    duration = 15 if leg["name"] in SHORT else 60
    if (type(frames) is not int or frames <= 0 or leg["seconds"] < duration
            or not 0 <= leg["longestMissStreak"] <= leg["overBudget"] <= frames
            or leg["emptyColumnFrames"] > frames or leg["intervalMs"]["samples"] != frames
            or abs(leg["fps"] - frames / leg["seconds"]) > .01):
        raise ValueError(f"inconsistent samples in {leg['name']}")
    values["overBudgetPercent"] = 100 * leg["overBudget"] / frames
    for key in TIMINGS:
        add_distribution(values, key, leg[key], frames)
    for stage in leg.get("stages") or []:
        name = stage["name"]
        key = f"stage.{name}.cpuMs"
        if not profile or not isinstance(name, str) or not name or key + ".samples" in values:
            raise ValueError(f"unexpected or duplicate stage marker {name!r}")
        add_distribution(values, key, stage.get("cpuMs") or {"samples": 0}, frames)
    return values


def read_receipt(path):
    raw = path.read_bytes()
    data = json.loads(raw.decode("utf-8-sig"))
    for key in ("profileStages", "presenceOverridden"):
        if type(data.setdefault(key, False)) is not bool:
            raise ValueError(f"{path}: invalid {key}")
    if (data["package"] != "dev.ericslutz.blockiversevr.review" or data["seed"] != 6401
            or data["status"] != "complete" or not data["build"] or not data["run"]
            or tuple(leg["name"] for leg in data["legs"]) != STAGES):
        raise ValueError(f"{path}: incomplete or wrong route")
    for key in ("eyeWidth", "eyeHeight", "viewChunks", "hz"):
        number(data[key], .01)
    number(data["foveation"])
    if not data["unity"] or not data["device"]:
        raise ValueError(f"{path}: missing runtime identity")
    for leg in data["legs"]:
        if number(leg["phase"]) > 1:
            raise ValueError(f"{path}: invalid clock phase")
        for end in ("from", "to"):
            for axis in ("x", "y"):
                number(leg[end][axis])
        leg["metrics"] = metrics(leg, data["profileStages"])
    data["sha256"] = hashlib.sha256(raw).hexdigest()
    return data


def summarize(pairs):
    # The device stores percentiles, not raw observations. Aggregate paired
    # run summaries, never report these as pooled frame percentiles.
    pairs = list(pairs)
    left = [a for a, b in pairs if a is not None]
    right = [b for a, b in pairs if b is not None]
    deltas = [b - a for a, b in pairs if a is not None and b is not None]
    return dict(pairs=len(deltas), baseline=median(left) if left else None,
                candidate=median(right) if right else None, delta=median(deltas) if deltas else None)


def compare(baseline, candidate):
    if not baseline or len(baseline) != len(candidate):
        raise ValueError("supply equal numbers of baseline and candidate receipts in pair order")
    all_runs = baseline + candidate
    if len({r["run"] for r in all_runs}) != len(all_runs):
        raise ValueError("a run was reused")
    if len({r["build"] for r in all_runs}) != 2 or any(
            len({r["build"] for r in group}) != 1 for group in (baseline, candidate)):
        raise ValueError("each group must use one distinct build")
    first = baseline[0]
    settings = {key: first[key] for key in CONFIG}
    for run in all_runs:
        for key, expected in settings.items():
            # The runtime measures the refresh rate, so equal modes differ in the fifth decimal.
            if abs(run[key] - expected) > .01 if key == "hz" else run[key] != expected:
                raise ValueError(f"{run['run']}: mismatched {key}")
        for a, b in zip(first["legs"], run["legs"]):
            if any(a[end] != b[end] for end in ("from", "to")):
                raise ValueError(f"{run['run']}: changed path in {a['name']}")

    marker_names = sorted({marker["name"] for run in all_runs for leg in run["legs"]
                           for marker in leg.get("stages") or []})
    fields = sorted({key for run in all_runs for leg in run["legs"] for key in leg["metrics"]})
    stages = []
    for index, name in enumerate(STAGES):
        pairs = [(a["legs"][index], b["legs"][index]) for a, b in zip(baseline, candidate)]
        caveats = []
        if settings["profileStages"] and not marker_names:
            caveats.append("stage markers unavailable in every receipt")
        for n, (a, b) in enumerate(pairs, 1):
            phase = abs(a["phase"] - b["phase"])
            if min(phase, 1 - phase) > .01:
                caveats.append(f"pair {n} clock phase differs by over 1% of a day")
            if not a.get("weather") or a["weather"] != b.get("weather"):
                caveats.append(f"pair {n} weather differs or is unavailable")
            if a["thermalStatus"] < 0 or a["thermalStatus"] != b["thermalStatus"]:
                caveats.append(f"pair {n} thermal state differs or is unavailable")
            for side, leg in (("baseline", a), ("candidate", b)):
                missing = [m for m in marker_names if not leg["metrics"].get(f"stage.{m}.cpuMs.samples")]
                if missing:
                    caveats.append(f"pair {n} {side} markers unavailable: " + ", ".join(missing))
        comparison = {key: summarize((a["metrics"].get(key), b["metrics"].get(key)) for a, b in pairs)
                      for key in fields}
        stages.append(dict(name=name, caveats=caveats, metrics=comparison))
    def provenance(group):
        return [{key: r[key] for key in ("run", "build", "sha256")} for r in group]
    return dict(settings=settings, baseline=provenance(baseline), candidate=provenance(candidate),
                aggregation="Medians by build. Delta is median(candidate - baseline) across matched measurements.",
                stages=stages)


def require_matched(baseline, candidate, result):
    """Check whether receipts support a timing comparison, independent of the FPS outcome."""
    if len(baseline) < 3 or len(candidate) != len(baseline):
        raise ValueError("timing review requires at least three pairs")
    if result["settings"]["profileStages"] or abs(result["settings"]["hz"] - 72) > .1:
        raise ValueError("use the 72 Hz timing runs without stage profiling")
    for leg in result["stages"]:
        if leg["caveats"]:
            raise ValueError(leg["name"] + ": " + ", ".join(leg["caveats"]))

    # Each pair contains one run from each build. A group of baseline runs
    # followed by a group of candidates would bias the thermal comparison.
    previous = None
    for left, right in zip(baseline, candidate):
        pair = []
        for run in (left, right):
            stamp = run.get("utc")
            if not isinstance(stamp, str) or not stamp.endswith("Z"):
                raise ValueError("missing UTC start timestamp")
            pair.append(datetime.fromisoformat(stamp[:-1] + "+00:00"))
        start, end = sorted(pair)
        if start == end or previous is not None and start <= previous:
            raise ValueError("runs must be collected in disjoint chronological pairs")
        previous = end


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--baseline", type=Path, nargs="+", required=True)
    parser.add_argument("--candidate", type=Path, nargs="+", required=True)
    parser.add_argument("--csv", action="store_true", help="write a flat comparison instead of JSON")
    parser.add_argument("--require-matched", action="store_true",
                        help="require three interleaved, comparable 72 Hz timing pairs")
    args = parser.parse_args()
    try:
        baseline = [read_receipt(p) for p in args.baseline]
        candidate = [read_receipt(p) for p in args.candidate]
        result = compare(baseline, candidate)
        if args.require_matched:
            require_matched(baseline, candidate, result)
    except (OSError, ValueError, KeyError, TypeError) as exc:
        parser.error(str(exc))
    if not args.csv:
        print(json.dumps(result, indent=2, allow_nan=False))
        return
    writer = csv.writer(sys.stdout, lineterminator="\n")
    writer.writerow(("stage", "metric", "pairs", "baseline", "candidate", "delta", "caveats"))
    for stage in result["stages"]:
        for key, values in stage["metrics"].items():
            writer.writerow((stage["name"], key, values["pairs"], values["baseline"],
                             values["candidate"], values["delta"], " | ".join(stage["caveats"])))


if __name__ == "__main__":
    main()
