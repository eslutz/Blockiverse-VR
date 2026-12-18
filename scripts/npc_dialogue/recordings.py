"""Prepare, review and import the complete externally recorded resident script.

Offline and standard library only. No microphones, voice synthesis or model calls.
"""

import argparse
import array
import csv
import json
import math
import re
import sys
from collections import Counter
from hashlib import sha256
from pathlib import Path

import align_cast
import author
from provider import decode

MANIFEST = Path(__file__).with_name("recording_manifest.json")
# Keep in sync with NpcKnowledge.Context.Allows, Knows and Choices.
UNLOCKS = {"met", "history", "active", "completed", "friendly", "partners", "rain", "snow", "night", "grievance"}
FACT_FIELDS = {"id", "scope", "resident", "truth", "source", "unlock", "text"}
LINE_FIELDS = {"id", "resident", "text", "scene", "unlock", "tone", "pronunciation", "fact"}
FORMAT = {
    "audio": "24 kHz mono PCM16 WAV, standard 44-byte header",
    "duration": "Over 0.7 s and under 18 s, including 50 ms quiet at each end",
    "peak": "1351 to 31129 absolute PCM units",
    "timing": "WAV-only delivery accepted. Review .poses drafts with one digit 0-8 per 10 ms, rounded up.",
}


def encode(value):
    return (json.dumps(value, indent=2, ensure_ascii=False) + "\n").encode()


def validate_fields(row, fields):
    if not isinstance(row, dict) or row.keys() != fields or any(
        not isinstance(v, str) or not v.isprintable() or v != v.strip()
        or (not v and k != "resident")
        for k, v in row.items()
    ):
        raise ValueError("Incomplete story fact or line.")


def story_facts(script):
    if (
        not isinstance(script, dict) or script.keys() != {"version", "facts", "lines"}
        or type(script["version"]) is not int or script["version"] != 1
        or not isinstance(script["facts"], list) or not script["facts"]
        or not isinstance(script["lines"], list) or not script["lines"]
    ):
        raise ValueError("Expected story version 1 with facts and lines.")
    facts = {}
    for fact in script["facts"]:
        validate_fields(fact, FACT_FIELDS)
        if (
            fact["id"] in facts or fact["unlock"] not in UNLOCKS
            or fact["truth"] not in ("canon", "perspective", "rumor")
            or fact["scope"] not in ("common", "resident", "discovery")
            or (fact["resident"] != "" if fact["scope"] == "common" else fact["resident"] not in author.PEOPLE)
        ):
            raise ValueError("Invalid or duplicate story fact: " + fact["id"])
        facts[fact["id"]] = fact
    return facts


def manifest(stock):
    script = decode(author.STORIES.read_bytes())
    facts = story_facts(script)
    rows, ids = [], set()
    used = {r.file for r in stock}
    references = {}
    for r in stock:
        if r.scene == "Speak" and r.tone == "warm":
            references.setdefault(r.resident, r.file)

    for line in script["lines"]:
        validate_fields(line, LINE_FIELDS)
        fact = facts.get(line["fact"])
        # Both gates must match the unlock printed on the recording sheet.
        if not fact or fact["resident"] not in ("", line["resident"]) or fact["unlock"] != line["unlock"]:
            raise ValueError("Missing, foreign or differently gated fact for " + line["id"])
        r = author.story_reading(line)
        if (
            line["id"] != r.resident + "." + r.scene or line["id"] in ids
            or r.file in used or r.resident not in references
            or r.tone not in author.TONE or len(r.text) > 152
            or re.search(r"\b(TODO|TBD|placeholder)\b", r.text, re.IGNORECASE)
        ):
            raise ValueError("Invalid or duplicate story line: " + line["id"])
        ids.add(line["id"])
        used.add(r.file)
        rows.append({
            **line,
            "delivery": r.delivery,
            "reference": references[r.resident],
            "file": r.file,
        })
    if {row["resident"] for row in rows} != set(author.PEOPLE):
        raise ValueError("Every resident needs an authored contribution.")
    return {"version": 1, "format": FORMAT, "lines": rows}


def export_csv(script, destination):
    with destination.open("w", encoding="utf-8-sig", newline="") as output:
        writer = csv.writer(output)
        writer.writerow([
            "Resident", "Line ID", "Exact subtitle", "Scene", "Unlock", "Tone",
            "Delivery", "Pronunciation", "Reference WAV", "Output WAV", "Mouth cues (optional delivery)",
            "Audio format", "Duration", "Peak", "Timing", "Fact ID",
        ])
        for row in script["lines"]:
            writer.writerow([
                author.PEOPLE[row["resident"]]["name"], row["id"], row["text"],
                row["scene"], row["unlock"], row["tone"], row["delivery"],
                row["pronunciation"], row["reference"], row["file"],
                row["file"][:-4] + ".poses", *FORMAT.values(), row["fact"],
            ])


def samples_for(audio):
    # Require the exact PCM container understood by BVM1 and the cast checks.
    pcm = audio[44:]
    if not 16800 * 2 < len(pcm) < 432000 * 2 or len(pcm) % 2 or author.encode_wav(pcm) != audio:
        raise ValueError("Expected a standard 24 kHz mono PCM16 WAV between 0.7 and 18 s.")
    samples = array.array("h", pcm)
    if sys.byteorder != "little":
        samples.byteswap()
    if not 1350 < max(max(samples), -min(samples)) < 31130:
        raise ValueError("Check the recording level.")
    if max(map(abs, samples[:1200] + samples[-1200:])) >= 165:
        raise ValueError("Leave 50 ms of quiet at both ends.")
    return samples


def draft_pose(frame):
    # Quantize the same energy and edge cues used by NpcSpeechMotion.Measure
    # for untimed players. This approximates the motion, not speech phonemes.
    energy = sum(v * v for v in frame)
    rms = math.sqrt(energy / len(frame)) / 32768
    if rms <= 0.004:
        return "0"
    changes = sum((a - b) ** 2 for a, b in zip(frame, frame[1:]))
    edge = math.sqrt(changes / energy)
    if edge >= 0.80:
        return "3"
    if edge >= 0.31:
        return "4"
    if edge < 0.15:
        return "6" if rms > 0.06 else "7"
    return "5" if rms > 0.06 else "8"


def draft_timing(script, directory):
    written = available = 0
    step = align_cast.STEP
    for row in script["lines"]:
        path = directory / row["file"]
        if not path.is_file():
            continue  # Allow recording sessions in small batches.
        available += 1
        target = path.with_suffix(".poses")
        if target.exists():
            continue  # Never overwrite reviewed or manually adjusted cues.
        audio = path.read_bytes()
        samples = samples_for(audio)
        poses = "".join(
            draft_pose(samples[i:i + step]) for i in range(0, len(samples), step)
        )
        poses = "0" + poses[1:-1] + "0"
        movement(audio, poses)
        with target.open("x", encoding="ascii") as f:
            f.write(poses + "\n")
        written += 1
    if not available:
        raise ValueError("No manifest WAVs found in the staging folder.")
    print(f"{written} new motion drafts for {available} supplied WAVs. Review timing before approval.")


def movement(audio, poses):
    samples = samples_for(audio)
    step = align_cast.STEP
    if len(poses) != math.ceil(len(samples) / step) or not re.fullmatch("[0-8]+", poses):
        raise ValueError("Expected one pose digit (0-8) per 10 ms of audio.")
    track = bytearray()
    for i, pose in enumerate(poses):
        frame = samples[i * step : (i + 1) * step]
        rms = math.sqrt(sum(s * s for s in frame) / step) / 32768
        level = round(15 * math.sqrt(min(1, rms / 0.16)))
        track.append((int(pose) << 4) | level)
    if track[0] >> 4 or track[-1] >> 4 or not any((v >> 4) >= 2 and (v & 15) for v in track):
        raise ValueError("Check resting ends and visible speech movement.")
    return bytes(track)


def track_record(row, audio, track):
    key = row["file"][:-4].encode("ascii")
    samples = (len(audio) - 44) // 2
    return bytes([len(key)]) + key + sha256(audio).digest() + samples.to_bytes(4, "little") + track


def review(script, takes, approved):
    return {
        "manifest_sha256": author.digest(script),
        "takes": [
            {
                "id": row["id"],
                "text": row["text"],
                "wav_sha256": sha256(audio).hexdigest(),
                "timing_sha256": sha256(track).hexdigest(),
                "approved": approved,
            }
            for row, (audio, track) in zip(script["lines"], takes, strict=True)
        ],
    }


def supplied(script, directory):
    takes = []
    for row in script["lines"]:
        path = directory / row["file"]
        try:
            audio = path.read_bytes()
            poses = path.with_suffix(".poses").read_text("ascii").strip()
            takes.append((audio, movement(audio, poses)))
        except ValueError as error:
            raise ValueError(f"{row['id']}: {error}") from error
    return takes


def check_files(readings, *, replacing=None):
    expected = {r.file for r in readings}
    actual = {p.relative_to(author.OUTPUT).as_posix() for p in author.OUTPUT.rglob("*.wav")}
    # The initial import cannot overwrite existing loose takes. A retake may
    # replace any reviewed key or supply a new one after a changed caption.
    if replacing and author.APPROVALS.is_file():
        actual -= replacing.keys()
    if diff := actual ^ expected:
        raise ValueError("Missing or unlisted recording: " + min(diff))
    replacing = replacing or {}
    hashes = {sha256(audio).digest() for audio, _ in replacing.values()}
    for name in sorted(expected):
        path = author.OUTPUT / name
        if not path.with_suffix(".wav.meta").is_file():
            raise ValueError("Missing Unity metadata: " + name)
        hashes.add(sha256(path.read_bytes()).digest())
    if len(hashes) != len(expected | replacing.keys()):
        raise ValueError("Duplicate recording.")


def prefix(stock, *, complete):
    bank = align_cast.ASSET.read_bytes()
    length = align_cast.verify([{"file": r.file} for r in stock], bank, prefix=complete)
    return bank[:length], bank[length:]


def publish(script, stock, directory):
    # Check the whole batch against the human review before any writes.
    takes = supplied(script, directory)
    expected = review(script, takes, approved=True)
    if author.digest(decode((directory / "review.json").read_bytes())) != author.digest(expected):
        raise ValueError("Missing approval or changed direction, caption, WAV or timing.")
    new = [author.story_reading(row) for row in script["lines"]]
    bank, _ = prefix(stock, complete=author.APPROVALS.exists())
    check_files(stock, replacing=dict(zip((r.file for r in new), takes, strict=True)))
    tail = b"".join(
        track_record(row, audio, track)
        for row, (audio, track) in zip(script["lines"], takes, strict=True)
    )
    for r, (audio, _) in zip(new, takes, strict=True):
        target = author.OUTPUT / r.file
        if not target.is_file() or target.read_bytes() != audio:
            target.write_bytes(audio)
        author.unity_settings(target)
    author.CUES.write_bytes(author.cues(stock + new).encode())
    align_cast.ASSET.write_bytes(bank + tail)
    author.APPROVALS.write_bytes(encode(expected))


def check(script, stock, *, release=False):
    approved = author.APPROVALS.is_file()
    rows = script["lines"]
    count = Counter(r["resident"] for r in rows)
    original = Counter(r.resident for r in stock)
    recorded = Counter(r["resident"] for r in rows if (author.OUTPUT / r["file"]).is_file())
    active = author.dialogue()
    check_files(active)
    if author.CUES.read_text("utf-8-sig") != author.cues(active):
        raise ValueError("The Unity performance index is stale.")
    _, tail = prefix(stock, complete=approved)
    if approved:
        takes = []
        for row in rows:
            audio = (author.OUTPUT / row["file"]).read_bytes()
            n = math.ceil((len(audio) - 44) / (2 * align_cast.STEP))
            entry_length = 1 + len(row["file"][:-4]) + 36 + n
            entry, tail = tail[:entry_length], tail[entry_length:]
            poses = "".join(str(v >> 4) for v in entry[-n:])
            track = movement(audio, poses)
            if entry != track_record(row, audio, track):
                raise ValueError("Changed motion bank for " + row["id"])
            takes.append((audio, track))
        expected = review(script, takes, approved=True)
        if tail or author.digest(decode(author.APPROVALS.read_bytes())) != author.digest(expected):
            raise ValueError("Stale approvals or unexpected timing data.")
    print("Manifest SHA256", author.digest(script))
    print("Resident       Original  Expected  Recorded  Approved  Total in source")
    for resident in sorted(author.PEOPLE):
        n = count[resident]
        ready = n if approved else 0
        print(f"{resident:14} {original[resident]:8} {n:9} {recorded[resident]:9} {ready:9} {original[resident]+ready:16}")
    if not approved:
        print(f"{len(rows)} new lines awaiting the complete reviewed cast.")
        if release:
            raise ValueError("Alpha blocked until every resident has approved recordings.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    action = parser.add_mutually_exclusive_group()
    action.add_argument("--manifest", type=Path, help="Write the full recording script to this JSON file.")
    action.add_argument("--csv", type=Path, help="Export the recording script to a UTF-8 spreadsheet.")
    action.add_argument("--draft-timing", type=Path, help="Estimate missing mouth cues from staged WAVs for review.")
    action.add_argument("--review", type=Path, help="Check supplied WAVs and .poses and prepare a review form.")
    action.add_argument("--import-reviewed", type=Path, help="Import all reviewed takes from this folder.")
    action.add_argument("--release", action="store_true", help="Block if any recording is outstanding.")
    args = parser.parse_args()
    try:
        stock = author.stock()
        script = manifest(stock)
        if args.manifest:
            args.manifest.write_bytes(encode(script))
            print(len(script["lines"]), "new lines. Manifest SHA256", author.digest(script))
            return
        if decode(MANIFEST.read_bytes()) != script:
            raise ValueError("Recording manifest differs from the current story script.")
        if args.csv:
            export_csv(script, args.csv)
            return
        if args.draft_timing:
            draft_timing(script, args.draft_timing)
            return
        if args.review:
            takes = supplied(script, args.review)
            with (args.review / "review.json").open("xb") as f:
                f.write(encode(review(script, takes, approved=False)))
            print("Review each take against its subtitle and timing before approving it.")
            return
        if args.import_reviewed:
            publish(script, stock, args.import_reviewed)
        check(script, stock, release=args.release)
    except (OSError, KeyError, TypeError, ValueError) as error:
        parser.exit(1, f"Recording check failed. {error}\n")


if __name__ == "__main__":
    main()
