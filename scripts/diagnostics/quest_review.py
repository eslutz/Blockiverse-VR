"""Summarize a measured Quest Review receipt, sibling .log and optional .frames.csv.

python -B scripts/diagnostics/quest_review.py new.json [--prior old.json] [--json]
No device access. All deltas are current minus prior or soft minus hard.
The default report is Markdown. JSON retains the numeric values, input identities
and per-leg caveats. Never add app period estimates and compositor stale frames.
"""
import argparse
from datetime import datetime
import json
import math
from pathlib import Path
import re
import statistics
import sys

from quest_delivery import cadence, frames, population_work
from quest_gpu_legs import percentile, runtime_legs


def check_log(path, report):
    # Same leg names recur across builds. Check the run's initialization clock
    # too when available. The receipt is UTC, logcat uses device-local time.
    starts = []
    stops = []
    gpu_mhz = {}
    with path.open(encoding="utf-8", errors="replace") as stream:
        for line in stream:
            if "VrApi" in line and "FPS=" in line:
                clock = re.search(r"CPU\d+/GPU=\d+/\d+,\d+/(\d+)MHz", line)
                if clock:
                    gpu_mhz[line[:18]] = int(clock[1])
            if "[ReviewRoute]" not in line:
                continue
            if "[ReviewRoute] initializing " in line:
                starts.append(line[:18])
            match = re.search(r"\[ReviewRoute\] complete \((\d+) segments?\)", line)
            if match:
                stops.append(int(match[1]))
    if len(starts) > 1 or stops and stops != [len(report["legs"])]:
        raise ValueError(f"{path}: mixed or mismatched route log")
    if not starts:
        return "leg markers only", gpu_mhz
    utc = datetime.fromisoformat(report["utc"].replace("Z", "+00:00")).replace(tzinfo=None)
    stamp = datetime.strptime(f"{utc.year}-{starts[0]}", "%Y-%m-%d %H:%M:%S.%f")
    # Choose the nearby calendar year for launches around midnight on Jan 1.
    if abs((stamp - utc).days) > 360:
        stamp = stamp.replace(year=stamp.year + (1 if stamp < utc else -1))
    offset = (stamp - utc).total_seconds()
    if abs(offset) > 14 * 3600 + 2 or abs(math.remainder(offset, 900)) > 2:
        raise ValueError(f"{path}: initialization time disagrees with receipt")
    return "leg markers and initialization clock", gpu_mhz


def runtime(samples, clocks):
    # VrApi's Stale2/5/10/max field is a runtime bucket maximum. If it is
    # unavailable, consecutive one-second samples with repeats are a different
    # quantity. Never infer an adjacent-frame streak from Stale totals.
    longest = streak = gaps = 0
    prev = None
    for sample in samples:
        if prev is not None:
            dt = (sample.stamp - prev).total_seconds()
            if dt < .5:
                raise ValueError("Overlapping VrApi samples in a measured window")
            if dt > 1.5:
                gaps += 1
                streak = 0
        streak = streak + 1 if sample.stale else 0
        longest = max(streak, longest)
        prev = sample.stamp
    stale = sum(s.stale for s in samples)
    maximum = max((s.stale_max for s in samples if s.stale_max is not None), default=None)
    gpu = [s.gpu_ms for s in samples if s.gpu_ms > 0]
    levels = sorted({s.gpu_level for s in samples})
    # A nominal performance level can cover several hardware frequencies.
    # Only use frequencies from the same VrApi lines as the measured samples.
    bands = {}
    for s in samples:
        mhz = clocks.get(s.stamp.strftime("%m-%d %H:%M:%S.%f")[:18])
        if s.gpu_ms > 0 and mhz and s.gpu_level != "?":
            bands.setdefault(f"{s.gpu_level}/{mhz}", []).append(s.gpu_ms)
    grouped = {band: dict(n=len(times), p50=statistics.median(times)) for band, times in bands.items()}
    return dict(secondsSampled=len(samples), sampleGaps=gaps, stale=stale,
                stalePerSecond=stale / len(samples), staleWorstSecond=max(s.stale for s in samples),
                staleBurstMaxFrames=maximum, consecutiveSecondsWithStale=longest,
                runtimeMinFps=min(s.fps for s in samples),
                gpuLevel=levels, gpuByLevelMHz=grouped, cpuLevel=sorted({s.cpu_level for s in samples}),
                gpuSamples=len(gpu), gpuP50=statistics.median(gpu) if gpu else None,
                gpuP95=percentile(gpu, .95) if gpu else None,
                tempMaxC=max(s.temperature for s in samples), tempEndC=samples[-1].temperature)


def summarize(leg, rows, samples, clocks):
    def dist(key, stat="p95"):
        src = leg.get(key) or {}
        return src.get(stat) if src.get("samples", 0) and (key == "gcBytes" or src.get("max", 0) > 0) else None

    def count(key):
        v = leg.get(key)
        return v if v is not None and v >= 0 else None

    def budget(key):
        value = leg.get(key)
        if value is None:
            return None
        if not isinstance(value, int) or not 0 <= value <= leg["frames"]:
            raise ValueError(f"Invalid {key} for {leg['name']}")
        return 100 * value / leg["frames"]

    if (leg["frames"] <= 0 or leg["seconds"] <= 0 or not math.isfinite(leg["fps"]) or
            leg["fps"] <= 0 or leg.get("overBudgetBeyondPrecision", 0) > leg["overBudget"]):
        raise ValueError(f"Invalid measured counts for {leg['name']}")
    data = {k: leg.get(k) for k in (
        "name", "weather", "from", "to", "phase", "seconds", "warmupSeconds", "fps", "frames",
        "overBudget", "overBudgetBeyondPrecision", "longestMissStreak", "emptyColumnFrames",
        "visibleLand", "visibleAir", "visibleWater", "presentedActors", "npcShadowCasters",
        "gen0Collections", "unityAllocatedBytes", "managedHeapBytes")}
    data.update(missingBurst=any(s.stale_max is None for s in samples), **runtime(samples, clocks), **cadence(leg, rows), **population_work(rows),
                strictPct=budget("overBudget"), beyondPrecisionPct=budget("overBudgetBeyondPrecision"),
                intervalP99=dist("intervalMs", "p99"), longestMs=dist("intervalMs", "max"),
                cpuP95=dist("cpuFrameMs"), mainP95=dist("mainThreadMs"), renderP95=dist("renderThreadMs"),
                unityGpuP95=dist("gpuFrameMs"), xrGpuP95=dist("xrGpuMs"),
                allocP95=dist("gcBytes"), allocPeak=dist("gcBytes", "max"),
                minScale=count("lowestViewportScale") or None, medianScale=dist("viewportScale", "p50"),
                xrDropped=count("dropped"), thermalStatus=count("thermalStatus"))
    for column in ("drawCalls", "triangles"):
        values = [int(r[column]) for r in rows if column in r and int(r[column]) >= 0]
        data[column + "P95"] = percentile(values, .95) if values else None
        data[column + "Peak"] = max(values, default=None)
    gc = [float(r["GC.Collect"]) for r in rows if "GC.Collect" in r and float(r["GC.Collect"]) > 0]
    data["gcMarkerPeakMs"] = max(gc, default=None)
    if data["gcMarkerPeakMs"] is None:
        for stage in leg.get("stages") or []:
            if stage["name"] == "GC.Collect" and stage["cpuMs"]["samples"]:
                data["gcMarkerPeakMs"] = stage["cpuMs"]["max"]
    return data


def band(value, good, monitor):
    if value is None:
        return "incomplete"
    return "good" if value <= good else "monitor" if value <= monitor else "investigate"


def worst(grades):
    return max(grades, key=("good", "monitor", "incomplete", "investigate").index)


def performance(run, stutter="unassessed"):
    """Use unrounded leg measurements and weight the route by seconds sampled."""
    legs = list(run["legs"].values())
    valid_hz = abs((run.get("hz") or 0) - 72) < .05
    flags = []
    if not valid_hz or run["skipped"] or run["traceGraphics"] or (run["profileStages"] and not run["frameCsv"]):
        flags.append("incomplete")
    prior_hot = False
    for leg in legs:
        seconds = leg["secondsSampled"]
        pct = 100 * leg["stale"] / (72 * seconds) if valid_hz and seconds else None
        thermal = leg["thermalStatus"]
        hot = thermal is not None and thermal > 0
        checks = dict(fps=band(-leg["fps"], -71.5, -70),
                      late=band(leg["beyondPrecisionPct"], 1, 2),
                      repeats=band(pct, 1, 2), burst=band(leg["staleBurstMaxFrames"], 3, 6),
                      terrain=band(leg["emptyColumnFrames"], 0, 0),
                      thermal=band(None if thermal is None else int(hot) + int(hot and prior_hot), 0, 1))
        if leg["sampleGaps"] or seconds < int(leg["seconds"]) - 2 or leg.get("missingBurst"):
            checks["coverage"] = "incomplete"
        prior_hot = hot
        leg.update(repeatPct=pct, grade=worst(checks.values()), checks=checks,
                   attention=", ".join(k for k, v in checks.items() if v != "good") or "none")
        flags.append(leg["grade"])
    n = sum(x["secondsSampled"] for x in legs)
    pct = 100 * sum(x["stale"] for x in legs) / (72 * n) if valid_hz and n else None
    overall = band(pct, .5, 1)
    flags.extend([overall, {"unassessed":"good", "none":"good", "isolated":"monitor",
                            "reproducible":"investigate"}[stutter]])
    return dict(grade=worst(flags), repeatPct=pct, repeatGrade=overall,
                playerStutter=stutter, incomplete="incomplete" in flags)


def read_run(receipt):
    path = Path(receipt)
    if path.suffix != ".json":
        raise ValueError("Pass a .json receipt with a sibling .log")
    legs = list(runtime_legs(path.parent, path.stem))
    report = legs[0][0]
    result = {k: report.get(k) for k in (
        "run", "build", "utc", "device", "package", "seed", "hz", "viewChunks", "eyeWidth",
        "eyeHeight", "foveation", "coarseChunks", "profileStages", "automaticResolution", "skipped")}
    result["traceGraphics"] = report.get("traceGraphics", False)
    result["receipt"] = str(path)
    result["alignment"], clocks = check_log(path.with_suffix(".log"), report)
    profiled = bool(report.get("profileStages") and path.with_suffix(".frames.csv").is_file())
    result["frameCsv"] = profiled
    source = frames(path.parent, path.stem, report) if profiled else iter(())
    measured = result["legs"] = {}
    for _, leg, _, samples in legs:
        if leg["name"] in measured:
            raise ValueError(f"Duplicate measured leg {leg['name']}")
        values = next(source)[1] if profiled else []
        measured[leg["name"]] = summarize(leg, values, samples, clocks)
    # Consume the generator's trailing orphan-row check.
    if next(source, None) is not None:
        raise ValueError("Unexpected extra frame leg")
    result["performance"] = performance(result)
    return result


DELTA_KEYS = ("fps", "strictPct", "beyondPrecisionPct", "estimatedExtraPeriods", "stale", "stalePerSecond",
              "staleBurstMaxFrames", "cpuP95", "gpuP50", "gpuP95", "minScale", "allocPeak", "gen0Collections",
              "drawCallsP95", "trianglesP95", "emptyColumnFrames", "tempEndC")


def compare(before, after, *, shadow=False):
    # Verify matched camera positions before attributing any difference to
    # filtering. A clock change is still worth reporting but spoils isolation.
    mismatch = [k for k in ("weather", "from", "to") if before[k] != after[k]]
    if abs(before["seconds"] - after["seconds"]) > .25:
        mismatch.append("duration")
    if (before["phase"] is not None and after["phase"] is not None and
            abs(before["phase"] - after["phase"]) > .001):
        mismatch.append("phase")
    if shadow:
        mismatch.extend(k for k in ("from", "to", "weather", "phase") if before[k] is None)
        if before["from"] != before["to"] or after["from"] != after["to"]:
            mismatch.append("moving view")
    caveats = []
    for k in ("gpuLevel", "cpuLevel"):
        if before[k] != after[k] or len(before[k]) != 1 or "?" in before[k]:
            caveats.append(k)
    for k in ("medianScale", "minScale"):
        if (before[k] is None or after[k] is None or abs(before[k] - after[k]) > .001 or
                shadow and abs(before[k] - 1) > .001):
            caveats.append(k)
    if before["thermalStatus"] != after["thermalStatus"] or abs(after["tempEndC"] - before["tempEndC"]) >= 2:
        caveats.append("thermal change")
    if any(r["sampleGaps"] or r["secondsSampled"] < int(r["seconds"]) - 2 or
           r["gpuSamples"] < r["secondsSampled"] for r in (before, after)):
        caveats.append("partial runtime coverage")
    low, high = before["gpuByLevelMHz"], after["gpuByLevelMHz"]
    if low.keys() != high.keys() or len(low) > 1:
        caveats.append("GPU MHz changed")
    if any(sum(b["n"] for b in r["gpuByLevelMHz"].values()) < r["gpuSamples"] for r in (before, after)):
        caveats.append("GPU MHz unavailable")
    common = {}
    if not mismatch:
        for band in sorted(low.keys() & high.keys()):
            common[band] = dict(beforeSamples=low[band]["n"], afterSamples=high[band]["n"],
                                deltaP50=high[band]["p50"] - low[band]["p50"])
    keys = DELTA_KEYS if not mismatch else ()
    return dict(before=before["name"], after=after["name"], mismatch=mismatch, caveats=caveats, gpuMatched=common,
                delta={k: after[k] - before[k] if after[k] is not None and before[k] is not None else None
                       for k in keys})


def analyze(receipt, prior=None, *, side_by_side=False):
    if side_by_side and not prior:
        raise ValueError("Side-by-side comparison requires a prior Review receipt")
    current = read_run(receipt)
    data = dict(current=current, shadows={}, prior=None, comparisons={}, unmatched={})
    measured = current["legs"]
    for scene in ("camp", "shore"):
        hard, soft = scene + "-hard", scene + "-soft"
        if hard in measured or soft in measured:
            if not (hard in measured and soft in measured):
                raise ValueError(f"{scene}: missing shadow comparison leg")
            result = compare(measured[hard], measured[soft], shadow=True)
            if current["automaticResolution"]:
                result["caveats"].append("automatic resolution enabled")
            data["shadows"][scene] = result
    if prior:
        earlier = data["prior"] = read_run(prior)
        mismatch = [k for k in ("seed", "device", "profileStages", "traceGraphics", "eyeWidth", "eyeHeight")
                    if earlier[k] != current[k]]
        if side_by_side:
            if (earlier["package"], current["package"]) != (
                    "dev.ericslutz.blockiversevr.review", "dev.ericslutz.blockiversevr.comparison"):
                raise ValueError("Expected the Review package followed by Comparison")
            mismatch.extend(k for k in ("coarseChunks", "automaticResolution", "viewChunks", "foveation")
                            if current[k] != earlier[k])
        elif earlier["package"] != current["package"]:
            mismatch.append("package")
        if abs((earlier["hz"] or 0) - (current["hz"] or 0)) > .05:
            mismatch.append("hz")
        if mismatch:
            raise ValueError("Prior uses different " + ", ".join(mismatch))
        original = earlier["legs"]
        data["unmatched"] = dict(current=sorted(measured.keys() - original.keys()),
                                 prior=sorted(original.keys() - measured.keys()))
        if not (measured.keys() & original.keys()):
            raise ValueError("No common leg names with prior")
        for name, new in measured.items():
            if name in original:
                pair = compare(original[name], new)
                pair["caveats"].extend(k for k in ("coarseChunks", "automaticResolution", "viewChunks", "foveation")
                                       if current[k] != earlier[k])
                if current["run"] and current["run"] == earlier["run"]:
                    pair["caveats"].append("same run")
                data["comparisons"][name] = pair
    return data


def table(rows, columns):
    def cell(v):
        if isinstance(v, list):
            return ",".join(v)
        if isinstance(v, float):
            return f"{v:.3f}"
        return str(v) if v is not None else "—"
    print("| " + " | ".join(columns) + " |")
    print("|" + "---|" * len(columns))
    for row in rows:
        print("| " + " | ".join(cell(row[k]) for k in columns) + " |")
    print()


def markdown(data):
    print("# Quest measured legs\n")
    print("Strict counts use the original 72 Hz budget. Beyond-precision counts allow 0.001 ms of clock "
          "rounding and come only from the receipt. A dash indicates unavailable data. App misses and "
          "compositor repeats are independent.\n")
    print("VrApi statistics use one-second windows ending at least 1.25 seconds after warmup and before "
          "each measured leg ends. Burst frames are VrApi's reported maximum. A run of seconds containing "
          "repeats does not establish a frame streak. GPU times are VrApi App milliseconds. "
          "Visible wildlife, presented actors and shadow casters are end-of-leg snapshots. Wildlife excludes "
          "tamed animals. npcActorsMax only counts sampled decision ticks. Allocation values are bytes.\n")
    for key in ("current", "prior"):
        run = data[key]
        if not run:
            continue
        print(f"## {key.title()} · {run['receipt']}\n")
        if run["traceGraphics"]:
            print("Graphics tracing was active. Use this run for diagnosis only.\n")
        print(f"Build {run['build']} · {run['package']} · {run['device']} · seed {run['seed']} · {run['hz']} Hz · "
              f"matched by {run['alignment']}\n")
        if run["skipped"]:
            print("Skipped", run["skipped"], "\n")
        if run["profileStages"] and not run["frameCsv"]:
            print("Missing frame CSV. Frame-only measurements are unavailable.\n")
        rows = run["legs"].values()
        policy = run["performance"]
        print(f"**{policy['grade'].upper()}** · player stutter {policy['playerStutter']}\n")
        table([policy], ("repeatPct", "repeatGrade", "incomplete"))
        table(rows, ("name", "grade", "attention", "repeatPct", "staleBurstMaxFrames"))
        table(rows, ("name", "frames", "fps", "overBudget", "strictPct", "overBudgetBeyondPrecision",
                     "beyondPrecisionPct", "multiPeriodIntervals", "estimatedExtraPeriods", "emptyColumnFrames"))
        table(rows, ("name", "secondsSampled", "sampleGaps", "runtimeMinFps", "stale", "stalePerSecond",
                     "staleBurstMaxFrames", "consecutiveSecondsWithStale", "xrDropped", "longestMs"))
        table(rows, ("name", "cpuP95", "mainP95", "gpuP50", "gpuP95", "cpuLevel", "gpuLevel", "minScale",
                     "medianScale", "tempMaxC", "thermalStatus"))
        table(rows, ("name", "allocP95", "allocPeak", "gen0Collections", "gcMarkerPeakMs", "drawCallsP95",
                     "trianglesP95", "visibleLand", "visibleAir", "visibleWater", "presentedActors",
                     "npcActorsMax", "npcShadowCasters"))
    for key, title in (("shadows", "Soft minus hard"), ("comparisons", "Current minus prior")):
        if not data[key]:
            continue
        print("## " + title + "\n")
        print("A difference with changing scale, clock levels or thermal conditions is descriptive only.\n")
        rows, clocks = [], []
        for name, pair in data[key].items():
            if pair["mismatch"]:
                print(f"{name} excluded for mismatched " + ", ".join(pair["mismatch"]) + "\n")
            else:
                rows.append(dict(name=name, notes=", ".join(pair["caveats"]) or "—", **pair["delta"]))
                for band, costs in pair["gpuMatched"].items():
                    clocks.append(dict(name=name, gpuLevelMHz=band, **costs))
        if rows:
            table(rows, ("name", "gpuP50", "gpuP95", "cpuP95", "fps", "strictPct", "beyondPrecisionPct",
                         "estimatedExtraPeriods", "stalePerSecond", "minScale", "tempEndC", "notes"))
        if clocks:
            print("Same GPU level and MHz, median GPU milliseconds. Samples are one-second windows. "
                  "Small counts and remaining caveats limit attribution.\n")
            table(clocks, ("name", "gpuLevelMHz", "beforeSamples", "afterSamples", "deltaP50"))
    for key, names in data["unmatched"].items():
        if names:
            print(f"Only in {key}", ", ".join(names))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("receipt", type=Path)
    parser.add_argument("--prior", type=Path)
    parser.add_argument("--side-by-side", action="store_true",
                        help="compare the Comparison app against a matching --prior Review run")
    parser.add_argument("--json", action="store_true", help="emit JSON instead of Markdown")
    parser.add_argument("--gate", action="store_true", help="exit 1 for investigate or incomplete")
    parser.add_argument("--integrated", action="store_true", help="require all 12 integrated scenes")
    parser.add_argument("--stutter", choices=("unassessed", "none", "isolated", "reproducible"), default="unassessed")
    args = parser.parse_args()
    try:
        result = analyze(args.receipt, args.prior, side_by_side=args.side_by_side)
        current = result["current"]
        if args.integrated and list(current["legs"]) != (
                "day-camp night-camp night-walk rain-camp storm-new-terrain blizzard-camp "
                "turn-heavy-view digging underwater lodge shoreline pack-open").split():
            raise ValueError("Expected all twelve integrated scenarios in order")
        policy = current["performance"] = performance(current, args.stutter)
        if args.json:
            print(json.dumps(result, indent=2, allow_nan=False))
        else:
            if hasattr(sys.stdout, "reconfigure"):
                sys.stdout.reconfigure(encoding="utf-8")
            markdown(result)
        if args.gate and policy["grade"] in ("investigate", "incomplete"):
            sys.exit(1)
    except (KeyError, OSError, ValueError, TypeError, IndexError) as exc:
        parser.error(str(exc))
