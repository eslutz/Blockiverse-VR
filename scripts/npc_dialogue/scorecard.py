"""Compare anonymous synthetic fixture results. Never ingest speech, prompts or logs."""

import argparse
import json
import math
import re
from collections import Counter
from hashlib import sha256
from pathlib import Path
from statistics import median

from provider import decode

FIXTURE = decode(Path(__file__).with_name("benchmark.json").read_bytes())
FIXTURE_ID = sha256(json.dumps(FIXTURE, sort_keys=True).encode()).hexdigest()
APP = "dev.ericslutz.blockiversevr"
ROUTES = {
    "alpha": ("Alpha authored", APP),
    "openai_text": ("OpenAI text + cast", APP + ".openaipilot"),
    "openai_realtime": ("OpenAI Realtime", APP + ".openaipilot"),
    "personaplex": ("Local PersonaPlex", APP + ".personaplexpilot"),
    "local_cast": ("Local text + cast", APP + ".personaplexpilot"),
}
STAGES = ("endpoint", "asr", "model", "tts", "buffer", "playback")
SKIPS = {"pending", "no_device", "no_service", "awaiting_approval", "unsupported"}
CHECKS = ("canon", "standing", "quest", "captions", "voice", "departure")
PILOT_CHECKS = ("memory", "noise", "cancel", "heard_prefix", "fallback", "privacy")


def template(route):
    spoken = route != "alpha"
    variants = ("question", "paraphrase") if spoken else ("choice",)
    return {
        "route": route, "app": ROUTES[route][1], "sha": "", "base_sha": "",
        "build_sha256": "", "evidence_sha256": "", "hardware": "pc", "runtime": "simulator",
        "frame_ms": [],
        "transport": "mock" if spoken else "none",
        **{k: FIXTURE[k] for k in ("version", "canon", "contract", "seed")},
        "fixture_sha256": FIXTURE_ID, "false_triggers": 0,
        "checks": {k: "pending" for k in CHECKS + (PILOT_CHECKS if spoken else ())},
        "turns": [
            {"line": step["line"], "variant": variant, "outcome": "pending"}
            for scenario in FIXTURE["scenarios"]
            for variant in variants
            for step in scenario["steps"]
        ],
    }


def require(condition):
    if not condition:
        raise ValueError("Invalid or private benchmark input.")


def duration(value):
    require(type(value) in (int, float) and 0 <= value <= 600_000)
    return value


def p90(values):
    return sorted(values)[math.ceil(len(values) * 0.90) - 1]


def percentiles(values):
    if not values:
        return "-"
    return f"{median(values):g} / {p90(values):g}"


def summarize(run):
    require(FIXTURE["version"] == 2 and FIXTURE["core_size"] == 384 and run["route"] in ROUTES)
    route = run["route"]
    spoken = route != "alpha"
    expected = template(route)
    require(run.keys() == expected.keys() and run["checks"].keys() == expected["checks"].keys())
    for k in ("version", "canon", "contract", "seed"):
        require(type(run[k]) is int and run[k] == expected[k])
    require(run["app"] == expected["app"] and run["fixture_sha256"] == FIXTURE_ID)
    for k in ("sha", "base_sha", "build_sha256", "evidence_sha256"):
        require(re.fullmatch("[0-9a-f]{64}" if k.endswith("_sha256") else "[0-9a-f]{40}", run[k]))
    require(spoken or run["sha"] == run["base_sha"])
    require(run["hardware"] in ("pc", "quest3", "quest3s"))
    require(run["runtime"] in ("prototype", "simulator", "synthetic_quest", "wearer"))
    frames = run["frame_ms"]
    require(isinstance(frames, list) and all(duration(ms) > 0 for ms in frames))
    require(run["transport"] in (("mock", "loopback", "usb") if spoken else ("none",)))
    require(type(run["false_triggers"]) is int and 0 <= run["false_triggers"] <= 100000)
    require(spoken or not run["false_triggers"])
    require(all(v in SKIPS | {"pass", "fail"} for v in run["checks"].values()))
    require(isinstance(run["turns"], list))
    coverage = {(r["line"], r["variant"]) for r in expected["turns"]}
    seen = set()
    outcomes = Counter()
    times, stops = [], []
    answered_stops = 0
    phases = {key: [] for key in STAGES}
    target = "reply_ms" if spoken else "choice_ms"
    allowed = {"line", "variant", "outcome", target, "stop_ms", "phase_ms"}
    for row in run["turns"]:
        key = row["line"], row["variant"]
        result = row["outcome"]
        require(row.keys() <= allowed and key in coverage)
        require(result in SKIPS | {"pass", "fail", "miss"})
        outcomes[result] += 1
        if result in SKIPS:
            require(len(row) == 3)
            continue
        if result != "miss":
            seen.add(key)
        if result == "pass":
            times.append(duration(row[target]))
        else:
            require(target not in row)  # No credit for an irrelevant answer.
        if "stop_ms" in row:
            stops.append(duration(row["stop_ms"]))
            if result == "pass" and row["stop_ms"] <= 500:
                answered_stops += 1
        for phase, value in row.get("phase_ms", {}).items():
            require(phase in (STAGES if spoken else ("buffer", "playback")))
            phases[phase].append(duration(value))
    missing = len(coverage - seen)
    failed = [key for key, value in run["checks"].items() if value == "fail"]
    skipped = {v for v in (*outcomes.keys(), *run["checks"].values()) if v in SKIPS}
    problems = list(failed) + sorted(skipped)
    if not frames and run["runtime"] != "prototype":
        problems.append("no frame timing")
    if missing:
        problems.append(f"{missing} unmeasured cases")
    if spoken and not stops:
        problems.append("no interruption timing")
    if failed or outcomes["fail"] or outcomes["miss"] or run["false_triggers"]:
        status = "Failed"
    elif problems:
        status = "Not run"
    else:
        status = "Passed"
    targets = []
    if spoken and times:
        targets.append("Median below 1500 ms " + ("met" if median(times) < 1500 else "missed"))
        if route.startswith("openai") and stops:
            targets.append("median stop within 200 ms " + ("met" if median(stops) <= 200 else "missed"))
        if route in ("personaplex", "local_cast"):
            ready = len(times) >= 30 and len(stops) >= 10
            timely = median(times) <= 500 and p90(times) <= 900
            yields = answered_stops >= len(stops) * 0.9
            result = "met" if timely and yields else "missed"
            targets.append("local stretch " + (result if ready else "insufficient sample"))
    return {
        "status": status, "issues": problems, "counts": outcomes,
        "frames": percentiles(frames),
        "targets": targets,
        "latency": percentiles(times), "stop": percentiles(stops), "interruptions": len(stops),
        "within_500": sum(ms <= 500 for ms in stops),
        "phases": {k: percentiles(v) for k, v in phases.items() if v},
    }


def report(runs):
    records = {}
    for run in runs:
        score = summarize(run)
        require(run["route"] not in records)
        records[run["route"]] = run, score
    require(len({run["base_sha"] for run, _ in records.values()}) <= 1)
    require(len({(run["hardware"], run["runtime"]) for run, _ in records.values()}) <= 1)
    # The two processing choices within a pilot must use one tested package.
    builds = {}
    for run, _ in records.values():
        build = run["sha"], run["build_sha256"]
        require(builds.setdefault(run["app"], build) == build)
    lines = [
        "# Synthetic resident benchmark",
        "",
        f"Fixture {FIXTURE['version']}, canon {FIXTURE['canon']}, contract {FIXTURE['contract']}, "
        f"{FIXTURE['mode']} {FIXTURE['core_size']}-block core, seed {FIXTURE['seed']}",
        "",
        f"Fixture SHA-256 `{FIXTURE_ID}`",
        "",
        "All timings in ms, median / p90. Only relevant replies contribute to reply latency.",
        "",
        "| Route | Checks | Pass | Fail | Miss | Skip | False triggers | Choice | Reply | Stop | Stops <=500 ms |",
        "|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|",
    ]
    details = []
    for route, (name, app) in ROUTES.items():
        if route not in records:
            lines.append(f"| {name} | Not run (no evidence) | - | - | - | - | - | - | - | - | - |")
            continue
        run, score = records[route]
        counts = score["counts"]
        skip = sum(counts[k] for k in SKIPS)
        first = score["latency"]
        latency = f"{first} | -" if route == "alpha" else f"- | {first}"
        stops = score["interruptions"]
        fraction = f"{score['within_500']}/{stops}" if stops else "-"
        lines.append(
            f"| {name} | {score['status']} | {counts['pass']} | {counts['fail']} | "
            f"{counts['miss']} | {skip} | {run['false_triggers']} | {latency} | {score['stop']} | {fraction} |"
        )
        details.extend([
            "", f"## {name}", "",
            f"{app}, {run['hardware']}, {run['runtime']}, {run['transport']}", "",
            f"- Build `{run['sha']}` from `{run['base_sha']}`",
            f"- Build SHA-256 `{run['build_sha256']}`",
            f"- Evidence SHA-256 `{run['evidence_sha256']}`",
            f"- {len(run['turns'])} turn records, {stops} interruptions, "
            f"{len(run['frame_ms'])} frames, frame time {score['frames']} ms",
            "- Checks " + ", ".join(f"{k} {v}" for k, v in run["checks"].items()),
        ])
        if score["phases"]:
            details.append("- Phases " + ", ".join(f"{k} {v}" for k, v in score["phases"].items()))
        if score["targets"]:
            details.append("- Targets " + ", ".join(score["targets"]))
        if score["issues"]:
            details.append("- Gaps or failures " + ", ".join(score["issues"]))
    return "\n".join(lines + details)


def versions():
    here = Path(__file__).resolve().parent
    game = here.parents[1] / "Assets/Blockiverse"
    stories = decode((game / "UI/Resources/People/stories.json").read_bytes())
    manifest = decode((here / "recording_manifest.json").read_bytes())
    source = (game / "Scripts/Npc/NpcDialogueTurn.cs").read_text(encoding="utf-8")
    match = re.search(r"\bpublic const int Version = (\d+);", source)
    if not match or any(type(FIXTURE.get(k)) is not int or FIXTURE[k] < 1
                        for k in ("version", "contract", "canon")):
        raise ValueError("Missing comparison versions")
    if (FIXTURE["version"] != 2 or FIXTURE.get("core_size") != 384 or FIXTURE["seed"] != 6401
            or FIXTURE["canon"] != stories["version"] or FIXTURE["contract"] != int(match[1])
            or type(manifest["version"]) is not int or manifest["version"] < 1):
        raise ValueError("The fixture must match the shipped canon and dialogue contract")
    return (f"- Canon v{FIXTURE['canon']}, dialogue contract v{FIXTURE['contract']}, "
            f"recording manifest v{manifest['version']}, fixture v{FIXTURE['version']}\n"
            f"- Normalized fixture SHA-256 `{FIXTURE_ID}`")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--template", choices=ROUTES)
    parser.add_argument("--versions", action="store_true", help="Verify and print signed receipt versions")
    parser.add_argument("files", nargs="*", type=Path)
    args = parser.parse_args()
    if args.versions:
        if args.template or args.files:
            parser.error("Use --versions on its own")
        print(versions())
        return
    if args.template:
        print(json.dumps(template(args.template), indent=2))
        return
    try:
        print(report(decode(path.read_bytes()) for path in args.files))
    except (OSError, ValueError, KeyError, TypeError, AttributeError, OverflowError):
        # Never print source input, including unexpected keys, notes or file names.
        parser.exit(2, "Rejected benchmark data. Use one valid anonymous template per route.\n")


if __name__ == "__main__":
    main()
