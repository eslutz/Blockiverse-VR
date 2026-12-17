"""Prepare or assemble a ten-character Unity voice audition. Always offline.

Inputs are bundled recordings or audition takes from workshop.py. The standalone website
embeds the Unity captures. These auditions stay outside the game build.
"""

import argparse
import base64
import hashlib
import json
import subprocess
import wave
from pathlib import Path

import screening
from author import OUTPUT, ROOT, dialogue

WORK = ROOT / ".tmp/character-pilot/cast"
REVIEW = ROOT / "TestResults/Unity/CharacterPilot"
TAKES = (
    (
        "lanterns",
        "Nell",
        "See those three lights?",
        "The way home",
        "You lit the last bend of the path before dusk.",
    ),
    (
        "boundary",
        "Nell",
        "I need some space.",
        "A little space",
        "Nell turns down a favor after repeated insults.",
    ),
    (
        "hearth",
        "Bram",
        "Four fired bricks",
        "The old hearth",
        "Bram offers you a first job at the yard.",
    ),
    (
        "box",
        "Bram",
        "There’s a little box",
        "Beyond repair",
        "A trusted friend asks what he keeps at his bench.",
    ),
    (
        "stairs",
        "Iri",
        "I’ve put your initials",
        "Signed and sealed",
        "Iri adds your discovery to his map.",
    ),
    (
        "flare",
        "Iri",
        "A flare!",
        "One room too soon",
        "You remember what the cartographer always runs out of.",
    ),
    (
        "calf",
        "Della",
        "Did you notice the little",
        "First steps",
        "A newborn tries to stand in the enclosure.",
    ),
    (
        "winter",
        "Della",
        "Clara makes a little",
        "A bead for each",
        "Della tells you how she and Clara mark the end of winter.",
    ),
    (
        "glass",
        "Clara",
        "Della likes the little",
        "Bubbles in the glass",
        "Clara shares a detail she once considered a flaw.",
    ),
    (
        "garden",
        "Clara",
        "We met on this walk.",
        "The first walk",
        "You finished the garden walk for Clara and Della.",
    ),
    (
        "watch",
        "Kate",
        "Light the markers",
        "After dark",
        "Kate explains where to meet her patrol.",
    ),
    (
        "challenge",
        "Kate",
        "Finally.",
        "A map for two",
        "An adult solo player and Kate have both expressed interest.",
    ),
    (
        "berries",
        "Mara",
        "Berries!",
        "The last batch",
        "You bring Mara something for her next cordial.",
    ),
    (
        "table",
        "Mara",
        "The table by the door",
        "A saved seat",
        "A quiet moment at the Copper Kettle after closing.",
    ),
    (
        "shelter",
        "Owen",
        "The window light",
        "An open door",
        "Owen offers shelter for the night.",
    ),
    (
        "key",
        "Owen",
        "I keep a key",
        "The first house",
        "Owen explains why he keeps the inn open in storms.",
    ),
    (
        "water",
        "Tess",
        "Check for still water.",
        "Reading the current",
        "Tess shows you where a cutting will take root.",
    ),
    (
        "banks",
        "Tess",
        "I nearly lost",
        "Two banks",
        "She tells you what her first garden taught her.",
    ),
    (
        "bank",
        "Ben",
        "Mark the bank first.",
        "A safe landing",
        "Ben checks the route from the water to dry ground.",
    ),
    (
        "sunset",
        "Ben",
        "Look at that sky.",
        "Off the clock",
        "After you repair the landing, Ben invites you to watch the sunset.",
    ),
)


def samples():
    readings = dialogue()
    for key, actor, start, title, note in TAKES:
        (r,) = (
            line
            for line in readings
            if line.actor["name"].split()[0] == actor and line.text.startswith(start)
        )
        mood, gesture = r.direction
        yield {
            "key": key,
            "actor": r.actor["name"],
            "kind": actor,
            "text": r.text,
            "title": title,
            "note": note,
            "role": r.actor["role"],
            "age": r.actor["age"],
            "mood": mood,
            "gesture": gesture,
            "tone": r.tone,
            "file": r.file,
        }


def copy_bundled(items):
    """Start from the exact imported WAVs, even without the generation tools."""
    WORK.mkdir(parents=True, exist_ok=True)
    for take in items:
        audio = (OUTPUT / take["file"]).read_bytes()
        signature = hashlib.sha256(audio).hexdigest()
        base = WORK / take["key"]
        stamp = {"file": take["file"], "sha256": signature}
        base.with_suffix(".wav").write_bytes(audio)
        base.with_suffix(".json").write_text(json.dumps(stamp) + "\n", encoding="utf-8")


def prepare(items, stage, tracks):
    WORK.mkdir(parents=True, exist_ok=True)
    for take in items:
        base = WORK / take["key"]
        stamp = json.loads(base.with_suffix(".json").read_text("utf-8"))
        digest = hashlib.sha256(base.with_suffix(".wav").read_bytes()).hexdigest()
        if stamp["file"] != take["file"] or stamp["sha256"] != digest:
            raise ValueError("Re-record the updated take " + take["key"])
        take["sha256"] = digest
    document = json.dumps({"takes": items}, indent=2, ensure_ascii=False) + "\n"
    (WORK / "takes.json").write_text(document, encoding="utf-8")
    if tracks:
        stage.mkdir(parents=True, exist_ok=True)
        (stage / "takes.json").write_text(document, encoding="utf-8")
        for item in items:
            key = item["key"]
            with wave.open(str(WORK / f"{key}.wav")) as clip:
                if (clip.getnchannels(), clip.getframerate(), clip.getsampwidth()) != (
                    1,
                    24000,
                    2,
                ):
                    raise ValueError("Expected 24 kHz mono PCM16.")
                (stage / f"{key}.pcm").write_bytes(clip.readframes(clip.getnframes()))


def encode(item, stage, ffmpeg):
    key = item["key"]
    track = WORK / f"{key}.wav"
    segment = WORK / f"{key}.mp4"
    frame_count = ((stage / f"{key}.pcm").stat().st_size // 2 + 799) // 800 + 9
    frames = stage / key
    if not all((frames / f"take-{i:03}.png").is_file() for i in range(frame_count)):
        raise ValueError("Missing Unity frame in " + key)
    common = [ffmpeg, "-nostdin", "-hide_banner", "-loglevel", "error", "-xerror"]
    subprocess.run(
        [
            *common,
            "-y",
            "-framerate",
            "30",
            "-start_number",
            "0",
            "-i",
            str(frames / "take-%03d.png"),
            "-i",
            str(track),
            "-frames:v",
            str(frame_count),
            "-c:v",
            "libx264",
            "-threads",
            "4",
            "-crf",
            "15",
            "-pix_fmt",
            "yuv420p",
            "-c:a",
            "aac",
            "-b:a",
            "96k",
            "-movflags",
            "+faststart",
            str(segment),
        ],
        check=True,
    )
    decoded = subprocess.run(
        [*common, "-i", str(segment), "-progress", "pipe:1", "-f", "null", "-"],
        check=True,
        encoding="utf-8",
        stdout=subprocess.PIPE,
    )
    if f"frame={frame_count}" not in decoded.stdout.splitlines():
        raise ValueError("Wrong decoded frame count for " + key)
    still = frames / "take-030.png"
    item["frames"] = frame_count
    item["clip"] = (
        "data:video/mp4;base64," + base64.b64encode(segment.read_bytes()).decode()
    )
    item["poster"] = (
        "data:image/png;base64," + base64.b64encode(still.read_bytes()).decode()
    )
    print(f"{key}: {frame_count} frames verified, {item['tone']} / {item['gesture']}")


def render(items, stage, ffmpeg, movie):
    template = Path(__file__).with_name("preview.html").read_text(encoding="utf-8")
    data = json.dumps(items, ensure_ascii=False, separators=(",", ":")).replace(
        "<", "\\u003c"
    )
    REVIEW.mkdir(exist_ok=True, parents=True)
    audio = REVIEW / "Blockiverse-voices.wav"
    samples = make_reel(items, audio)
    download = ""
    if movie:
        screening.film(
            ffmpeg, stage, audio, items, samples, ROOT / "Assets/Blockiverse/UI/Fonts"
        )
        download = '<a href="Blockiverse-voices.mp4">Watch the cast · MP4</a>'
    template = template.replace("<!--FILM-->", download)
    (REVIEW / "Dialogue.html").write_text(
        template.replace("/*TAKES*/", data), encoding="utf-8"
    )


def make_reel(items, audio):
    intervals = []
    with wave.open(str(audio), "wb") as out:
        out.setparams((1, 2, 24000, 0, "NONE", "not compressed"))
        for i, t in enumerate(items):
            if i:
                out.writeframes(
                    bytes(24000 if items[i - 1]["kind"] == t["kind"] else 52800)
                )
            with wave.open(str(WORK / (t["key"] + ".wav")), "rb") as source:
                start = out.tell()
                out.writeframes(source.readframes(source.getnframes()))
                intervals.append((start, out.tell()))
    return intervals


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, default=ROOT)
    parser.add_argument("--prepare", action="store_true")
    parser.add_argument(
        "--bundled",
        action="store_true",
        help="Refresh the local audition cache from the bundled game recordings before preparing.",
    )
    parser.add_argument("--ffmpeg", type=Path)
    parser.add_argument(
        "--film",
        action="store_true",
        help="Include a chaptered MP4 with captions. Requires FFmpeg with libass.",
    )
    options = parser.parse_args()
    if options.film and not options.ffmpeg:
        parser.error("--film requires --ffmpeg.")
    samples_to_review = list(samples())
    stage = options.project.resolve() / "TestResults/Unity/CharacterPilot/Readings"
    if options.bundled:
        if options.ffmpeg:
            parser.error("Use --bundled before capturing Unity frames.")
        copy_bundled(samples_to_review)
    if options.ffmpeg:
        current = json.loads((stage / "takes.json").read_bytes())
        for sample, previous in zip(samples_to_review, current["takes"], strict=True):
            if any(
                sample[field] != previous[field]
                for field in ("file", "text", "kind", "key", "mood", "gesture")
            ):
                raise ValueError(
                    "Capture the updated lines in Unity before assembling the review."
                )
            track = WORK / (sample["key"] + ".wav")
            sample["sha256"] = hashlib.sha256(track.read_bytes()).hexdigest()
            if sample["sha256"] != previous["sha256"]:
                raise ValueError("Recapture updated audio in Unity.")
            encode(sample, stage, options.ffmpeg.resolve())
        render(samples_to_review, stage, options.ffmpeg.resolve(), options.film)
    else:
        prepare(samples_to_review, stage, options.prepare)


if __name__ == "__main__":
    main()
