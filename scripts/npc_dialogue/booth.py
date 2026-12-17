"""Build an offline audition library from only the bundled game recordings."""

import argparse
import base64
import hashlib
import json
import subprocess
import wave
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import author
import preview
import stories


def embed(binary, mime):
    return "data:" + mime + ";base64," + base64.b64encode(binary).decode("ascii")


def track(reading, encoder, cache):
    path = author.OUTPUT / reading.file
    fingerprint = hashlib.sha256(path.read_bytes()).hexdigest()
    copy = cache / (fingerprint + ".mp3")
    with wave.open(str(path), "rb") as audio:
        seconds = round(audio.getnframes() / audio.getframerate(), 3)
    if not copy.is_file():
        # Only the little browser copies are lossy. The game originals stay PCM.
        command = [str(encoder), "-loglevel", "error", "-nostdin", "-xerror"]
        temp = copy.with_suffix(".part.mp3")
        subprocess.run(
            [
                *command,
                "-i",
                str(path),
                "-map_metadata",
                "-1",
                "-ar",
                "24000",
                "-c:a",
                "libmp3lame",
                "-b:a",
                "80k",
                "-threads",
                "1",
                "-y",
                str(temp),
            ],
            check=True,
        )
        audio = subprocess.check_output([*command, "-i", str(temp), "-f", "s16le", "-"])
        if abs(seconds - len(audio) / 48000) > 0.06:
            raise ValueError("Incomplete audition " + reading.file)
        temp.replace(copy)
    return {
        "id": reading.resident,
        "scene": reading.scene,
        "tone": reading.tone,
        "words": reading.text,
        "hash": fingerprint,
        "file": reading.file,
        "seconds": seconds,
        "audio": embed(copy.read_bytes(), "audio/mpeg"),
    }


def cast():
    result = []
    for actor in author.PEOPLE.values():
        shot = (
            author.ROOT
            / "TestResults/Unity/CharacterPilot"
            / (actor["id"] + "-portrait.png")
        )
        if not shot.is_file():
            shot = (
                author.ROOT
                / "Assets/Blockiverse/UI/Resources/People"
                / (actor["id"] + ".png")
            )
        item = {
            k: actor[k]
            for k in ("id", "name", "role", "age", "delivery", "personality")
        }
        item["image"] = embed(shot.read_bytes(), "image/png")
        result.append(item)
    return result


def build(encoder):
    cache = preview.WORK / "listening"
    cache.mkdir(parents=True, exist_ok=True)
    readings = author.dialogue()
    with ThreadPoolExecutor(4) as workers:
        tracks = list(workers.map(lambda r: track(r, encoder, cache), readings))
    pairs = stories.connections(readings)
    stories.attach_film(pairs, tracks)
    data = json.dumps(
        {
            "people": cast(),
            "tracks": tracks,
            "pairs": pairs,
            "movie": stories.FILM if pairs and "times" in pairs[0] else None,
        },
        ensure_ascii=False,
        separators=(",", ":"),
    ).replace("<", "\\u003c")
    template = Path(__file__).with_name("booth.html").read_text("utf-8")
    link = (
        '<a id="range" href="Range.html">Blind listening</a>'
        if (preview.REVIEW / "Range.html").is_file()
        else ""
    )
    template = template.replace("<!--RANGE-->", link)
    site = preview.REVIEW / "Voices.html"
    site.parent.mkdir(parents=True, exist_ok=True)
    site.write_text(template.replace("/*AUDITIONS*/", data), encoding="utf-8")
    print(
        f"Verified {len(tracks)} clips · {sum(x['seconds'] for x in tracks):.1f} s · {site.stat().st_size} bytes"
    )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ffmpeg", required=True, type=Path)
    build(parser.parse_args().ffmpeg.resolve())
