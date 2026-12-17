"""Same words in three deliveries. These local tests never go into the game."""

import argparse
import array
import base64
import json
import math
import sys
import wave
from pathlib import Path

import author
import booth
import preview
import workshop
from cast_scenes import SCENES
from provider import verify_voice

WORDS = "You came back. I thought you’d gone."
TONES = ("delighted", "hurt", "firm")
ROOT = preview.WORK / "readthrough"


def take(person, tone):
    name = person["name"].split()[0]
    return {
        "kind": name,
        "key": f"return-{tone}",
        "file": f"{person['id']}/{tone}.wav",
        "tone": tone,
        "text": WORDS,
        "pronunciation": workshop.pronounce(WORDS)
        if workshop.CAST[name].main.startswith("b")
        else workshop.pronounce(WORDS).rstrip("."),
    }


def envelope(samples, bins=80):
    peaks = []
    for i in range(bins):
        part = samples[i * len(samples) // bins : (i + 1) * len(samples) // bins]
        peaks.append(math.sqrt(sum(v * v for v in part) / len(part)))
    top = max(peaks)
    if top < 20:
        raise ValueError("Silent take.")
    return [max(2, round(46 * (v / top) ** 0.66)) for v in peaks]


def clip(t):
    path = ROOT / t["file"]
    if not workshop.saved(t, path):
        raise ValueError("Regenerate the reading first. " + t["file"])
    return performance(path, t["tone"])


def performance(path, tone):
    with wave.open(str(path), "rb") as w:
        if w.getparams()[:3] != (1, 2, 24000):
            raise ValueError("Expected 24 kHz mono PCM16.")
        samples = array.array("h")
        samples.frombytes(w.readframes(w.getnframes()))
        if sys.byteorder != "little":
            samples.byteswap()
    if len(samples) < 24000 or max(map(abs, samples)) >= 32000:
        raise ValueError("Short or clipped take.")
    return {
        "tone": tone,
        "shape": envelope(samples),
        "audio": booth.embed(path.read_bytes(), "audio/wav"),
        "seconds": round(len(samples) / 24000, 3),
    }


def matches(directory, resident, stock):
    # Only pair the synthetic test sentences from test_local_cast_rehearsal.
    # Query files, model notes and live conversation data never enter the page.
    pair = []
    for mode, (tone, words) in zip(("share", "off"), SCENES[resident], strict=True):
        path = directory / f"{resident}-{mode}-reply.json"
        item = json.loads(path.read_text("utf-8"))
        if (item["character"], item["line"], item["emotion"]) != (
            resident,
            words,
            tone,
        ):
            raise ValueError("Expected a fixed offline rehearsal for " + resident)
        pcm = verify_voice(
            words, item["transcript"], base64.b64decode(item["audio"], validate=True)
        )
        samples = array.array("h")
        samples.frombytes(pcm)
        if sys.byteorder != "little":
            samples.byteswap()
        options = [r for r in stock if r.resident == resident and r.tone == tone]
        chosen = min(options, key=lambda r: abs(len(r.text) - len(words)))
        bundled = performance(author.OUTPUT / chosen.file, tone)
        pair.append({**bundled, "source": "In game", "words": chosen.text})
        pair.append(
            {
                "tone": tone,
                "words": words,
                "source": "Rehearsal",
                "shape": envelope(samples),
                "audio": booth.embed(author.encode_wav(pcm), "audio/wav"),
                "seconds": round(len(samples) / 24000, 3),
            }
        )
    return pair


def build(models, rehearsal=None):
    cast = booth.cast()
    stock = author.dialogue() if rehearsal else []
    engine = None
    for person in cast:
        if rehearsal:
            person["matches"] = matches(rehearsal, person["id"], stock)
        person["takes"] = []
        for tone in TONES:
            t = take(person, tone)
            path = ROOT / t["file"]
            if not workshop.saved(t, path):
                if not models:
                    raise ValueError(
                        "Supply --models to create the missing comparison takes."
                    )
                if engine is None:
                    engine = workshop.local_voice(models)
                workshop.record(t, engine, path)
            person["takes"].append(clip(t))
        if len({c["audio"] for c in person["takes"]}) != len(TONES):
            raise ValueError("Repeated performance for " + person["name"])
    preview.REVIEW.mkdir(parents=True, exist_ok=True)
    data = json.dumps(
        {"people": cast, "words": WORDS}, ensure_ascii=False, separators=(",", ":")
    ).replace("<", "\\u003c")
    template = Path(__file__).with_suffix(".html").read_text("utf-8")
    site = preview.REVIEW / "Range.html"
    site.write_text(template.replace("/*READINGS*/", data), encoding="utf-8")
    print(
        f"Verified {len(cast) * len(TONES)} comparison readings. {site.stat().st_size} bytes."
    )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--models", type=Path, help="Local Kokoro workshop directory")
    parser.add_argument(
        "--rehearsal", type=Path, help="Directory of fixed PC cast test replies"
    )
    args = parser.parse_args()
    build(args.models, args.rehearsal)
