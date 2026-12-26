"""Pair headset runtime samples with the logged start of each measured leg.

Usage: quest_gpu_legs.py <folder> <label>...
VrApi aggregates the preceding second. Exclude transition samples, including
the five warm-up frames after the route's running message. Never optimize the
offset against the observed FPS. Scenarios can have long gaps between legs.
"""
from datetime import datetime, timedelta
from typing import NamedTuple
import json
from pathlib import Path
import re
import sys


def percentile(values, fraction):
    ordered = sorted(values)
    return ordered[min(len(values) - 1, int(fraction * len(values)))]


class RuntimeSample(NamedTuple):
    stamp: datetime
    gpu_ms: float
    stale: int
    temperature: float
    gpu_level: str
    cpu_level: str
    fps: int
    stale_max: int | None


def runtime_legs(folder, label):
    base = Path(folder)
    report = json.loads((base / (label + ".json")).read_text(encoding="utf-8-sig"))
    if report["status"] != "complete" or not report["legs"]:
        raise ValueError(f"{label}: incomplete run")
    starts = []
    rows = []
    with (base / (label + ".log")).open(encoding="utf-8", errors="replace") as stream:
        for line in stream:
            start = re.search(r"\[ReviewRoute\] running: (\S+) \((\d+) segments?\)", line)
            metric = re.search(r"VrApi\s*: FPS=(\d+)/", line)
            if not start and not metric:
                continue
            stamp = datetime.strptime(report["utc"][:4] + "-" + line[:18], "%Y-%m-%d %H:%M:%S.%f")
            if start:
                starts.append((start[1], int(start[2]), stamp))
            elif metric:
                fields = dict(re.findall(r"(?:,| )(\w+)=([\d.]+)", line))
                level = re.search(r"CPU\d+/GPU=(\d+)/(\d+)", line)
                streak = re.search(r"Stale2/5/10/max=\d+/\d+/\d+/(\d+)", line)
                rows.append(RuntimeSample(stamp, float(fields["App"]), int(fields["Stale"]), float(fields["Temp"]),
                                          level[2] if level else "?", level[1] if level else "?", int(metric[1]),
                                          int(streak[1]) if streak else None))
    expected = [(leg["name"], i) for i, leg in enumerate(report["legs"])]
    if [(name, index) for name, index, _ in starts] != expected:
        raise ValueError(f"{label}: missing or out-of-order segment timestamps")
    for leg, (_, _, start) in zip(report["legs"], starts):
        # Newer builds report time spent positioning and warming up after logging the start.
        # Historical builds can only be aligned to the logged timestamp.
        start += timedelta(seconds=leg.get("warmupSeconds", 0))
        samples = [row for row in rows if 1.25 <= (row.stamp - start).total_seconds() < leg["seconds"]]
        if not samples:
            raise ValueError(f"{label}: no runtime samples for {leg['name']}")
        yield report, leg, start, samples


def segments(folder, label):
    for _, leg, _, samples in runtime_legs(folder, label):
        yield leg, [row[:5] for row in samples]


if __name__ == "__main__":
    for label in sys.argv[2:]:
        print(label)
        for leg, rows in segments(sys.argv[1], label):
            gpu = [row[1] for row in rows]
            print(f"{leg['name']:17} fps {leg['fps']:5.1f} | GPU ms p50 {percentile(gpu, .5):5.2f} "
                  f"p95 {percentile(gpu, .95):5.2f} | stale/s {sum(row[2] for row in rows)/len(rows):5.1f} "
                  f"| {rows[-1][3]}C levels {','.join(sorted({row[4] for row in rows}))} n={len(rows)}")
