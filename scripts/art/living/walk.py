"""Assemble the five real Unity shots captured by BlockiverseLivingWalk."""

import argparse
import math
import re
import shutil
import subprocess
import sys
import tempfile
from array import array
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
REVIEW = ROOT / "TestResults/Unity/CharacterPilot"
sys.path.insert(0, str(ROOT / "scripts/npc_dialogue"))
from screening import CREAM, DUSK, FOAM, FPS, GOLD, HEADER, INK, box, label

SHOTS = (
    ("camp", 3, "Nell Alder", "Wickkeeper’s camp"),
    ("pasture", 3, "Tuftbacks", "Mossroot pasture"),
    ("kate", 3, "Kate Rowan", "On patrol"),
    ("garden", 3, "Clara & Della", "Evening in the garden"),
    ("night", 6, "Veilpaw", "Survey yard"),
)
EVENTS = {
    "Stalk": "Stalking",
    "Telegraph": "Preparing to strike",
    "Recoil": "Recoiling",
    "Retreat": "Retreating",
    "Cower": "Taking cover",
    "Hesitate": "Waiting",
}
BOLD = r"\fnBarlow SemiBold\b600"
TITLE = r"\fnZilla Slab SemiBold\b600"


def night(lines, start, end):
    """Use the recorded six-frame observations, including the unchanged hit points."""
    data = [
        (int(f), state, int(light), int(hp))
        for f, state, light, hp in re.findall(
            r"\[Living walk\] (\d+) \([0-9, ]+\) (\w+) light (\d+) health (\d+)", lines
        )
    ]
    if (
        [p[0] for p in data] != list(range(0, end - start, 6))
        or len({p[3] for p in data}) != 1
        or not any(a == "Telegraph" and l <= 4 for _, a, l, _ in data)
        or not any(a == "Retreat" and l >= 6 for _, a, l, _ in data)
    ):
        raise ValueError(
            "The encounter is incomplete or did not pass the lighting test."
        )
    for frame, state, light, hp in data:
        a, b = start + frame, start + frame + 6
        yield label(a, b, 450, 754, CREAM, 31, EVENTS[state], BOLD)
        yield label(a, b, 787, 754, GOLD, 31, f"Light  {light}", BOLD)
        yield label(a, b, 960, 754, FOAM, 31, f"Health  {hp}", BOLD)


def stereo(raw, rate, seconds):
    # Unity delivers complete DSP blocks. Match the picture clock at every cut.
    count = rate * seconds
    if len(raw) % 8 or abs(len(raw) // 8 - count) > 1024:
        raise ValueError("Missing or misaligned Unity stereo data.")
    pcm = array("f")
    pcm.frombytes(raw)
    if sys.byteorder != "little":
        pcm.byteswap()
    if any(not math.isfinite(x) for x in pcm) or not 0.0005 < max(map(abs, pcm)) < 1:
        raise ValueError("Silent, clipped or non-finite room sound.")
    limit = min(2 * count, len(pcm))
    fade = rate // 80
    for i in range(2 * fade):
        gain = (i // 2) / fade
        pcm[i] *= gain
        pcm[limit - 1 - i] *= gain
    if sys.byteorder != "little":
        pcm.byteswap()
    return pcm[:limit].tobytes().ljust(8 * count, b"\0")


def assemble(folder, lines, directory):
    overlay = [HEADER.replace("1600", "1280").replace("900", "816")]
    metadata = [";FFMETADATA1\ntitle=Blockiverse • A day in the settlements\n"]
    rates = set()
    start = 0
    with (directory / "field.f32").open("wb") as mix:
        for i, (name, seconds, subject, place) in enumerate(SHOTS, 1):
            if f"[Living walk] {name} at frame {start}" not in lines:
                raise ValueError(f"Missing shot {name}.")
            rate = int(re.search(rf"\[Living walk\] {name} audio (\d+) Hz", lines)[1])
            rates.add(rate)
            mix.write(stereo((folder / f"{name}.f32").read_bytes(), rate, seconds))
            end = start + seconds * FPS
            metadata.append(
                f"[CHAPTER]\nTIMEBASE=1/{FPS}\nSTART={start}\nEND={end}\ntitle={subject}\n"
            )
            overlay.extend(
                (
                    box(start, end, 0, 720, GOLD, 1280, 2),
                    label(
                        start, end, 38, 734, GOLD, 21, place.upper(), BOLD + r"\fsp2"
                    ),
                    label(start, end, 36, 757, CREAM, 45, subject, TITLE),
                    label(start, end, 1148, 744, CREAM, 27, f"{i:02}   /   05", BOLD),
                )
            )
            for index in range(len(SHOTS)):
                overlay.append(
                    box(
                        start,
                        end,
                        1148 + index * 19,
                        782,
                        GOLD if index < i else DUSK,
                        15,
                        4,
                    )
                )
            if name == "night":
                overlay.extend(night(lines, start, end))
            else:
                overlay.append(
                    label(start, end, 893, 757, FOAM, 25, "Unity PlayMode", BOLD)
                )
            start = end
    if len(rates) != 1:
        raise ValueError("Different sample rates within a single take.")
    (directory / "field.ass").write_text("".join(overlay), encoding="utf-8")
    (directory / "field.ffmeta").write_text("".join(metadata), encoding="utf-8")
    return start, rates.pop()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "capture", type=Path, help="BLOCKIVERSE_LIVING_WALK output directory"
    )
    parser.add_argument(
        "--log", type=Path, help="Matching Unity test log. Defaults to <capture>.log"
    )
    parser.add_argument("--ffmpeg", type=Path, default=shutil.which("ffmpeg"))
    options = parser.parse_args()
    if not options.ffmpeg:
        parser.error("Supply an FFmpeg executable with libass support.")
    source = options.capture.resolve()
    lines = (options.log or source.with_suffix(".log")).read_text(
        encoding="utf-8-sig", errors="replace"
    )
    REVIEW.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=REVIEW) as tmp:
        directory = Path(tmp)
        count, rate = assemble(source, lines, directory)
        (directory / "fonts").mkdir()
        for font in (
            "Barlow-Regular.ttf",
            "Barlow-SemiBold.ttf",
            "ZillaSlab-SemiBold.ttf",
        ):
            shutil.copyfile(
                ROOT / "Assets/Blockiverse/UI/Fonts" / font, directory / "fonts" / font
            )
        cmd = [
            options.ffmpeg.resolve(),
            "-nostdin",
            "-hide_banner",
            "-v",
            "error",
            "-xerror",
        ]
        movie = directory / "Blockiverse-walk.mp4"
        subprocess.run(
            [
                *cmd,
                "-framerate",
                str(FPS),
                "-start_number",
                "0",
                "-i",
                source / "image-%04d.png",
                "-f",
                "f32le",
                "-ar",
                str(rate),
                "-ac",
                "2",
                "-i",
                "field.f32",
                "-i",
                "field.ffmeta",
                "-map",
                "0:v",
                "-map",
                "1:a",
                "-map_metadata",
                "2",
                "-map_chapters",
                "2",
                "-vf",
                f"scale=1280:720:out_color_matrix=bt709,setsar=1,pad=1280:816:0:0:0x{INK},ass=field.ass:fontsdir=fonts",
                "-pix_fmt",
                "yuv420p",
                "-colorspace",
                "bt709",
                "-color_primaries",
                "bt709",
                "-color_trc",
                "bt709",
                "-c:v",
                "libx264",
                "-crf",
                "16",
                "-threads",
                "4",
                "-c:a",
                "aac",
                "-b:a",
                "192k",
                "-movflags",
                "+faststart",
                movie,
            ],
            cwd=directory,
            check=True,
        )
        decoded = subprocess.run(
            [*cmd, "-i", movie, "-progress", "pipe:1", "-f", "null", "-"],
            check=True,
            text=True,
            capture_output=True,
        )
        if f"frame={count}" not in decoded.stdout.splitlines():
            raise ValueError("The walk needs all five shots at full frame rate.")
        movie.replace(REVIEW / movie.name)
        print(f"{movie.name}  {count} frames, {rate} Hz stereo")


if __name__ == "__main__":
    main()
