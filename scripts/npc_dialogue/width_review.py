"""Compare two real versions of the cast on the same recorded Unity performance."""

import argparse
import json
import wave
from pathlib import Path
from tempfile import TemporaryDirectory

import author
import screening as reel
import speech_proof
import workshop

# Keep the camera steady for Nell. The other studies turn halfway through.
SCENES = (
    ("Nell", "Barter", 14),
    ("Nell", "Gift", 14),
    ("Iri", "Barter", 10),
    ("Ben", "Gift", 10),
    ("Tess", "Barter", 0),
)
HOLD = 12


def shots():
    takes = list(workshop.script())
    for actor, scene, pick in SCENES:
        (take,) = [t for t in takes if t["kind"] == actor and t["scene"] == scene]
        key = actor.lower() + ("_turn" if actor == "Nell" and scene == "Gift" else "")
        yield {**take, "key": key, "choice": pick}


def design(items, samples):
    cuts = [0] + [end // reel.PER_FRAME for _, end in samples]
    overlay = [reel.HEADER.replace("X: 1600", "X: 1620")]
    chapters = [";FFMETADATA1\ntitle=Blockiverse · Before and after\n"]
    bold = r"\fnBarlow SemiBold\b600"
    for i, take in enumerate(items):
        a, b = cuts[i : i + 2]
        name = take["actor"]
        chapter = name + (" · turned" if take["key"].endswith("_turn") else "")
        chapters.append(
            f"[CHAPTER]\nTIMEBASE=1/{reel.FPS}\nSTART={a}\nEND={b}\ntitle={chapter}\n"
        )
        overlay.extend(
            (
                reel.label(
                    a, b, 45, 26, reel.CREAM, 47, name, r"\fnZilla Slab SemiBold\b600"
                ),
                reel.label(
                    a,
                    b,
                    1570,
                    41,
                    reel.FOAM,
                    24,
                    "BLOCKIVERSE    /    UNITY",
                    r"\an9\fsp2",
                ),
                reel.label(a, b, 810, 803, reel.CREAM, 39, take["text"], r"\an8"),
            )
        )
        w = 810
        update = (
            f"{take['choice']}% narrower" if take["choice"] else "Less visible enamel"
        )
        for j, label in enumerate(("Before", "Now    ·    " + update)):
            x = j * w
            color = reel.GOLD if j else reel.MUTED
            if j:
                overlay.append(reel.box(a, b, x - 2, 145, reel.INK, 4, 600))
            overlay.extend(
                (
                    reel.label(a, b, x + w // 2, 92, color, 31, label, r"\an8" + bold),
                    reel.box(a, b, x + 1, 141, color, w - 2, 4),
                    reel.box(a, b, x + 1, 745, color, w - 2, 3),
                )
            )
    return "".join(overlay), "".join(chapters), cuts


def assemble(stage, ffmpeg, items):
    if json.loads((stage / "takes.json").read_text("utf-8"))["takes"] != items:
        raise ValueError(
            "The script changed. Render both versions with the same recordings."
        )
    samples = []
    with TemporaryDirectory(dir=stage) as temp:
        sound = Path(temp) / "compare.wav"
        with wave.open(str(sound), "wb") as out:
            out.setparams((1, 2, reel.RATE, 0, "NONE", ""))
            for take in items:
                with wave.open(str(author.OUTPUT / take["file"]), "rb") as source:
                    if source.getparams()[:3] != (1, 2, reel.RATE):
                        raise ValueError("Unexpected recording format.")
                    pcm = source.readframes(source.getnframes())
                size = reel.PER_FRAME * 2
                frames = (len(pcm) + size - 1) // size
                start = out.tell()
                out.writeframes(
                    bytes(HOLD * size) + pcm.ljust((frames + HOLD) * size, b"\0")
                )
                take["frames"] = frames + 2 * HOLD
                samples.append((start, out.tell()))
        reel.film(
            ffmpeg,
            stage,
            sound,
            items,
            samples,
            author.ROOT / "Assets/Blockiverse/UI/Fonts",
            design=design,
            framing=f"scale=1620:600:out_color_matrix=bt709,setsar=1,pad=1620:900:0:145:0x{reel.INK}",
        )
        sound.with_suffix(".mp4").replace(speech_proof.REVIEW / "Mouth-widths.mp4")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--checkout", type=Path, required=True)
    parser.add_argument("--ffmpeg", type=Path)
    args = parser.parse_args()
    folder = args.checkout.resolve(strict=True) / speech_proof.FOLDER / "MouthWidths"
    folder.mkdir(parents=True, exist_ok=True)
    items = list(shots())
    if args.ffmpeg:
        assemble(folder, args.ffmpeg.resolve(strict=True), items)
    else:
        (folder / "takes.json").write_text(
            json.dumps({"takes": items}, indent=2), encoding="utf-8"
        )
