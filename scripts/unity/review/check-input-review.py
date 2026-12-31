"""Summarize the timestamped PlayMode input samples for one NUnit run."""
import argparse
import json
import math
import xml.etree.ElementTree as ET
from datetime import datetime
from pathlib import Path

TELEPORT = "HeldTeleportCanAcquireAndChangeTerrainThenLandOnRelease"
TRACKING = "LosingTrackingDisarmsXriMoveUntilStickAndTriggerAreReleased"
TURN = "SmoothTurnComfortTogglesBetweenSnapAndContinuousTurn"
SEAT = "SeatExitsPlaceTheStandingBodyBesideFurnitureInOneFrameAndConsumeTheGesture"
SCREENS = "EitherControllerCanTakePointerFocusAcrossDeathAndFrontEndMenus"
NPC = "NpcVisitCardRayClickPlayModeTests"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read_samples(report, seat_report=None):
    """Only read files from passed cases in this invocation, never old snapshots."""
    samples = {}
    tests = [(report, test) for test in ET.parse(report).iter("test-case")
             if seat_report is None or test.get("methodname") != SEAT]
    if seat_report is not None:
        seats = [test for test in ET.parse(seat_report).iter("test-case") if test.get("methodname") == SEAT]
        require(len(seats) == 1, "expected one explicit seat replay result")
        tests.append((seat_report, seats[0]))
    for source, test in tests:
        name = test.get("methodname")
        if name not in (TELEPORT, TRACKING, TURN, SEAT) and not test.get("classname", "").endswith("." + NPC):
            continue
        require(test.get("result") == "Passed", f"{name} did not pass")
        path = source.parent / "Input" / f"{name}.jsonl"
        start = datetime.fromisoformat(test.get("start-time").replace("Z", "+00:00")).timestamp()
        end = datetime.fromisoformat(test.get("end-time").replace("Z", "+00:00")).timestamp()
        if name not in (TELEPORT, TRACKING, TURN, SEAT, SCREENS) and (
                not path.exists() or path.stat().st_mtime < start):
            # Some alternate visit paths never use a menu control.
            continue
        require(start <= path.stat().st_mtime < end + 1, f"stale sample for {name}")
        rows = [json.loads(line) for line in path.read_text(encoding="utf-8-sig").splitlines()]
        require(rows and all(a["time"] <= b["time"] and a["frame"] <= b["frame"]
                             for a, b in zip(rows, rows[1:])), f"out-of-order samples for {name}")
        require(len({row["sessionId"] for row in rows}) == 1, f"mixed sessions in {name}")
        samples[name] = rows
    require({TELEPORT, TRACKING, TURN, SCREENS} <= samples.keys(), "missing input fixtures")
    require(len({rows[0]["sessionId"] for name, rows in samples.items()
                 if seat_report is None or name != SEAT}) == 1, "mixed input sessions")
    return samples


def check_turns(rows):
    require([r["event"] for r in rows] == (["start_turn"] + ["turn"] * 4 + ["released"]) * 6,
            "incomplete smooth-turn trajectory")
    runs = []
    peak_error = 0
    for index, row in enumerate(rows):
        p = row["payload"]
        if row["event"] == "start_turn":
            # Stick state changes on the next Input System update.
            runs.append((p["degreesPerSecond"], rows[index + 1]["payload"]["walkStick"] > .5))
        else:
            actual = (p["yaw"] - before + 180) % 360 - 180
            expected = p["degreesPerSecond"] * p["dt"] if row["event"] == "turn" else 0
            require(math.isfinite(actual) and math.isfinite(expected), "invalid turn sample")
            peak_error = max(peak_error, abs(actual - expected))
        before = p["yaw"]
    require(sorted(runs) == [(rate, walk) for rate in (45, 60, 120) for walk in (False, True)],
            "expected stationary and walking samples at all three turn rates")
    require(peak_error <= .011, f"unexpected turn deviation {peak_error} degrees")
    return round(peak_error, 6)


def check_teleport(rows):
    require([r["event"] for r in rows] == ["preview", "behind", "returned_held", "cancelled_release",
                                            "outside_view", "headroom_lost", "landed"],
            "incomplete teleport trajectory")
    positions = [tuple(row["payload"]["origin"][axis] for axis in "xyz") for row in rows]
    require(all(math.isfinite(v) for p in positions for v in p), "invalid teleport position")
    drift = max(math.dist(positions[0], pos) for pos in positions[:-1])
    require(drift < .01 and math.dist(positions[0], positions[-1]) > .01, "unexpected teleport motion")
    return round(drift, 6)


def check_stereo(folder):
    eyes = {}
    captures = set()
    max_projection, max_input_px, max_input_mm = 0., 0., 0.
    for line in (folder / "samples.jsonl").read_text(encoding="utf-8-sig").splitlines():
        row = json.loads(line)
        require(row["sessionId"] == folder.name, "unexpected stereo session")
        p = row["payload"]
        key = (p["pairId"], row["frame"], p["hand"], p["sample"])
        pair = eyes.setdefault(key, set())
        require(p["eye"] not in pair, f"duplicate eye observation: {key}")
        pair.add(p["eye"])
        captures.add((p["hand"], p["sample"]))
        for image in (p["before"], p["after"]):
            require(Path(image).name == image, "invalid crop name")
            with (folder / image).open("rb") as stream:
                header = stream.read(24)
            require(header.startswith(b"\x89PNG\r\n\x1a\n") and
                    header[16:24] == (96).to_bytes(4, "big") * 2, f"missing or malformed crop: {image}")
        require(p["documentRenderPx"] <= 1 and p["inputRenderMm"] < 1, f"misaligned reticle: {key}")
        require(p["changedPixels"] > 100 and p["brightCentrePixels"] > 70 and p["darkRimPixels"] > 120,
                f"obscured reticle: {key}")
        max_projection = max(max_projection, p["documentRenderPx"])
        max_input_px = max(max_input_px, p["inputRenderPx"])
        max_input_mm = max(max_input_mm, p["inputRenderMm"])
    require(all(pair == {"LeftEye", "RightEye"} for pair in eyes.values()), "incomplete eye pair")
    for hand in ("Left", "Right"):
        for stage in ("FarWrist", *(f"NearWristMotion-{i}" for i in range(5))):
            require((hand, stage) in captures, f"missing {hand} {stage} evidence")
    return {"pairs": len(eyes), "maxDocumentRenderPx": max_projection,
            "maxInputRenderPx": max_input_px, "maxInputRenderMm": max_input_mm}


def check_hands(hands, require_both=False):
    for name, coverage in hands.items():
        require(coverage["click"] and coverage["click"] <= coverage["hit"], f"missing ray click: {name}")
        if require_both:
            for action in ("hit", "click"):
                require(coverage[action] == {"Left", "Right"},
                        f"{name} requires a {action} from both hands, got {sorted(coverage[action])}")


def summarize(report, require_stereo=False, seat_report=None, require_both=False):
    samples = read_samples(report, seat_report)
    assets = Path(__file__).resolve().parents[3] / "Assets/Blockiverse/UI/Documents"
    expected = {p.stem for p in assets.glob("*.uxml")}
    passive, active, hands = set(), set(), {}
    for rows in samples.values():
        for row in rows:
            if row["channel"] != "ui":
                continue
            event, p = row["event"], row["payload"]
            name = p["document"]
            if event == "passive":
                require(p["colliders"] == 0, f"passive panel intercepts input: {name}")
                passive.add(name)
            elif event == "panel":
                active.add(name)
            elif event in ("hit", "click"):
                hands.setdefault(name, {"hit": set(), "click": set()})[event].add(p["hand"])
    require(expected == passive | active and not passive & active, "documents differ from the live Boot scene")
    require(active == set(hands), f"missed or passive targets: {sorted(active ^ set(hands))}")
    check_hands(hands, require_both)
    tracking = samples[TRACKING]
    for single in (False, True):
        group = [row for row in tracking if row["payload"]["single"] == single]
        require([r["event"] for r in group] == ["tracked", "position_lost", "restored_held",
                                                  "world_restored_held", "pending_cancelled"],
                "incomplete tracking sequence")
        require(not any(r["payload"]["eligible"] for r in group[1:3]), "held controls rearmed early")
    seats = [row["payload"] for row in samples.get(SEAT, []) if row["event"] == "released"]
    if SEAT in samples:
        poses = {(p["trackedHeight"], p["realHeight"], p["bench"], p["stick"]) for p in seats}
        require(len(poses) == 32 and all(not p["claimed"] and p["move"] == 0 for p in seats),
                "incomplete or moving seat exits")
    folder = report.parent / "Pointers" / samples[TURN][0]["sessionId"]
    stereo = check_stereo(folder) if require_stereo or folder.is_dir() else None
    return {"report": report.name, "stereo": stereo, "seatExits": len(seats),
            "seatReport": (seat_report or report).name if seats else None,
            "maxTurnErrorDegrees": check_turns(samples[TURN]),
            "cancelledTeleportMaxDriftMetres": check_teleport(samples[TELEPORT]),
            "trackingSamples": len(tracking), "passive": sorted(passive),
            "interactive": {name: {key: sorted(roles) for key, roles in actions.items()}
                            for name, actions in sorted(hands.items())}}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="NUnit PlayMode XML next to the Input directory")
    parser.add_argument("--require-stereo", action="store_true", help="require paired graphics captures")
    parser.add_argument("--require-both", action="store_true", help="require both hands on every interactive screen")
    parser.add_argument("--seat-report", type=Path, help="use an explicit seat-only replay for the seat matrix")
    args = parser.parse_args()
    print(json.dumps(summarize(args.report, args.require_stereo, args.seat_report, args.require_both), indent=2))
