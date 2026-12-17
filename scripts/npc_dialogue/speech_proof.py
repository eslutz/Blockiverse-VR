"""Render fixed, fictional mouth tests without a microphone, invite or API call."""

import argparse
import json
import time
import wave
from pathlib import Path
from tempfile import TemporaryDirectory

import pilot
import provider
import screening as reel
from cast_scenes import SCENES
from conversation import PEOPLE

FOLDER = Path("TestResults/Unity/CharacterPilot")
REVIEW = pilot.PROJECT / FOLDER
BLOOMS = "Please bring me three blue blooms for the garden."


def playlist():
    yield "blue_blooms", "nell_alder", "warm", BLOOMS
    for key, takes in SCENES.items():
        yield key, key, *takes[0]


def readings(stage):
    stage.mkdir(parents=True, exist_ok=True)
    cast = pilot.load_cast()
    results = []
    for key, actor, tone, line in playlist():
        heard, pcm, mouth = cast(actor, tone, line, time.time() + 45)
        provider.verify_voice(line, heard, pcm)
        if len(mouth) != (len(pcm) + 479) // 480 or mouth[0] != "0" or mouth[-1] != "0":
            raise ValueError("Bad synthetic timing.")
        (stage / (key + ".pcm")).write_bytes(pcm)
        (stage / (key + ".mouth")).write_text(mouth, encoding="ascii")
        results.append(
            {
                "key": key,
                "kind": PEOPLE[actor]["name"].split()[0],
                "text": line,
                "emotion": tone,
            }
        )
    (stage / "takes.json").write_text(json.dumps({"takes": results}), encoding="utf-8")


def captions(items, samples):
    cuts = [0] + [end // reel.PER_FRAME for _, end in samples]
    overlay = [reel.HEADER.replace("X: 1600", "X: 912").replace("Y: 900", "Y: 1080")]
    chapters = [";FFMETADATA1\ntitle=Blockiverse · Voice and motion\n"]
    for i, take in enumerate(items):
        a, b = cuts[i : i + 2]
        title = take["name"]
        chapters.append(
            f"[CHAPTER]\nTIMEBASE=1/{reel.FPS}\nSTART={a}\nEND={b}\ntitle={title}\n"
        )
        overlay.append(reel.box(a, b, 0, 960, reel.GOLD, 912, 2))
        overlay.append(
            reel.label(a, b, 32, 976, reel.GOLD, 34, title, r"\fnBarlow SemiBold\b600")
        )
        overlay.append(
            reel.label(
                a, b, 879, 987, reel.FOAM, 21, "UNITY    /    VOICE TEST", r"\an9\fsp2"
            )
        )
        overlay.append(reel.label(a, b, 32, 1019, reel.CREAM, 37, take["line"]))
    return "".join(overlay), "".join(chapters), cuts


def assemble(stage, ffmpeg):
    # No concatenated AAC priming delay. Frame zero of every shot starts
    # on the exact first sample of that take, including its initial silence.
    shots, samples, chapters = [], [], []
    with TemporaryDirectory(dir=stage) as temp:
        sound = Path(temp) / "casts.wav"
        with wave.open(str(sound), "wb") as out:
            out.setparams((1, 2, reel.RATE, 0, "NONE", ""))
            for key, actor, _, line in playlist():
                pcm = (stage / (key + ".pcm")).read_bytes()
                size = reel.PER_FRAME * 2
                frames = (len(pcm) + size - 1) // size + 9
                if not all(
                    (stage / key / f"take-{i:03}.png").is_file() for i in range(frames)
                ):
                    raise ValueError("Incomplete Unity review frames for " + key)
                first = out.tell()
                out.writeframes(pcm.ljust(frames * size, b"\0"))
                name = PEOPLE[actor]["name"]
                if key == "blue_blooms":
                    name += " · Sound check"
                chapters.append(
                    {"name": name, "line": line, "start": first / reel.RATE}
                )
                shots.append({"key": key, "name": name, "line": line, "frames": frames})
                samples.append((first, out.tell()))
        reel.film(
            ffmpeg,
            stage,
            sound,
            shots,
            samples,
            pilot.PROJECT / "Assets/Blockiverse/UI/Fonts",
            design=captions,
            framing=f"scale=912:960:out_color_matrix=bt709,setsar=1,pad=912:1080:0:0:0x{reel.INK}",
        )
        (REVIEW / "Faces").mkdir(parents=True, exist_ok=True)
        sound.with_suffix(".mp4").replace(REVIEW / "Resident-Lip-Sync.mp4")
        (REVIEW / "Faces/chapters.json").write_text(
            json.dumps(chapters), encoding="utf-8"
        )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--checkout", type=Path, required=True)
    parser.add_argument(
        "--ffmpeg", type=Path, help="Encode after Unity renders the readings."
    )
    args = parser.parse_args()
    project = args.checkout.resolve(strict=True)
    stage = project / FOLDER / "SpeechProof"
    if args.ffmpeg:
        assemble(stage, args.ffmpeg.resolve(strict=True))
    else:
        readings(stage)
