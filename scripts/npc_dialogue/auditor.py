"""Offline quality checks for locally authored NPC lines only.

Listen to discrepancies before accepting individual recordings by digest.
No microphone input, network services, or access to pilot recordings.
"""

import argparse
import hashlib
import json
import re
import wave
from pathlib import Path

import author
import workshop
from local_cast import listen, recognizer, samples

CHECK = author.ROOT / ".tmp/voice-workshop/check"
REPORTS = workshop.RECORDINGS.parent / "checks"


def spelling(text):
    return re.sub(r"[^a-z0-9]", "", text.lower())


def signal(path):
    with wave.open(str(path), "rb") as f:
        if (f.getframerate(), f.getnchannels(), f.getsampwidth()) != (24000, 1, 2):
            raise ValueError("Expected 24 kHz mono PCM16.")
        return samples(f.readframes(f.getnframes()))


def examine(model, path, take):
    data = signal(path)
    words = listen(model, data)
    return {
        "text": take["text"],
        "heard": words,
        "match": spelling(take["text"]) == spelling(words),
        "seconds": round(len(data) / 24000, 4),
        "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
    }


def report_file(take):
    return (REPORTS / take["file"]).with_suffix(".json")


def report(take, path):
    location = report_file(take)
    if not location.is_file() or not workshop.saved(take, path):
        return None
    record = json.loads(location.read_text("utf-8"))
    if (
        record["sha256"] != hashlib.sha256(path.read_bytes()).hexdigest()
        or record["text"] != take["text"]
    ):
        return None
    return record


def check(takes, model_root):
    model = recognizer(model_root)
    count = 0
    for take in takes:
        path = workshop.RECORDINGS / take["file"]
        if not workshop.saved(take, path) or report(take, path):
            continue
        record = examine(model, path, take)
        location = report_file(take)
        location.parent.mkdir(exist_ok=True, parents=True)
        location.write_text(
            json.dumps(record, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
        )
        count += 1
        if not record["match"] or count % 10 == 0:
            print(count, take["key"], "ok" if record["match"] else "listen", flush=True)
    return count


def reviewed(takes, accepted):
    for take in takes:
        path = workshop.RECORDINGS / take["file"]
        record = report(take, path)
        if record is None:
            raise ValueError("Missing current check for " + take["key"])
        if not record["match"] and accepted.get(take["file"]) != record["sha256"]:
            raise ValueError("Listen before approving " + take["key"])
        signal(path)
        yield path, record


def publish(takes, accepted, dest):
    # Validate all checks and existing audio before touching the game.
    records = list(reviewed(takes, accepted))
    for t, (path, record) in zip(takes, records, strict=True):
        audio = path.read_bytes()
        if hashlib.sha256(audio).hexdigest() != record["sha256"]:
            raise ValueError("Audio changed after review.")
        target = dest / t["file"]
        if not target.is_file() or target.read_bytes() != audio:
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(audio)
        author.unity_settings(target)
    return sum(record["seconds"] for _, record in records)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model-dir", type=Path, default=CHECK)
    actions = parser.add_mutually_exclusive_group()
    actions.add_argument("--check", action="store_true")
    actions.add_argument(
        "--import-checked",
        type=Path,
        help="Reviewed discrepancy digests as relative WAV path to SHA256.",
    )
    args = parser.parse_args()
    takes = list(workshop.script(original_only=True))
    if args.check:
        print("New checks", check(takes, args.model_dir))
    if args.import_checked:
        accepted = json.loads(args.import_checked.read_text("utf-8"))
        print(
            f"{publish(takes, accepted, author.OUTPUT):.2f} seconds of speech in {len(takes)} takes"
        )
    else:
        matched = missing = 0
        for t in takes:
            r = report(t, workshop.RECORDINGS / t["file"])
            if not r:
                missing += 1
            elif r["match"]:
                matched += 1
            else:
                print(t["file"], r["text"], " / ", r["heard"])
        print(
            matched,
            "matched,",
            missing,
            "pending,",
            len(takes) - missing - matched,
            "to listen to",
        )


if __name__ == "__main__":
    main()
