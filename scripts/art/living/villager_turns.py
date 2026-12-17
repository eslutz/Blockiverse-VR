"""Assemble the three six-person Unity rotations, retaining the review's look numbers."""

import argparse
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from turnaround import REVIEW, SOURCE
from village_hair import CUTS

sys.path.insert(0, str(SOURCE / "scripts/npc_dialogue"))
import screening as reel

ROLES = (
    ("artisan", "Uncovered hair"),
    ("baker", "Baker caps"),
    ("caretaker", "Straw hats"),
)
FPS = 24
SECONDS = 6
COUNT = SECONDS * FPS
W, H, BAR, TOP = 540, 600, 56, 100
CANVAS = (3 * W, TOP + 2 * (H + BAR))


def captions(selected):
    width, height = CANVAS
    yield reel.HEADER.replace("X: 1600", f"X: {width}").replace(
        "Y: 900", f"Y: {height}"
    )
    end = SECONDS * reel.FPS
    bold = r"\fnBarlow SemiBold\b600"
    yield reel.label(
        0, end, 31, 11, reel.GOLD, 25, "BLOCKIVERSE    /    VILLAGERS", bold + r"\fsp2"
    )
    yield reel.label(
        0,
        end,
        29,
        37,
        reel.CREAM,
        53,
        ROLES[selected][1],
        r"\fnZilla Slab SemiBold\b600",
    )
    for j, (_, title) in enumerate(ROLES):
        color = reel.GOLD if j == selected else reel.MUTED
        x = width - 789 + 252 * j
        yield reel.label(0, end, x, 29, color, 32, title, bold)
        yield reel.box(0, end, x, 77, color if j == selected else reel.DUSK, 228, 4)
    for i, cut in enumerate(CUTS):
        x = 28 + W * (i % 3)
        y = TOP + H + (H + BAR) * (i // 3) + 8
        yield reel.label(0, end, x, y, reel.GOLD, 33, f"{i + 1:02}", bold)
        yield reel.label(0, end, x + 60, y, reel.CREAM, 33, cut, bold)


def render(project, ffmpeg):
    frames = project.resolve() / REVIEW / "HairTurns"
    target = SOURCE / REVIEW / "Villager-turns.mp4"
    tool = [
        shutil.which(ffmpeg) or str(Path(ffmpeg).resolve()),
        "-nostdin",
        "-v",
        "error",
        "-xerror",
    ]
    layout = "|".join(f"{i % 3 * W}_{i // 3 * (H + BAR)}" for i in range(6))
    width, height = CANVAS
    graph = "".join(f"[{i}:v]" for i in range(6)) + (
        f"xstack=inputs=6:layout={layout}:fill=0x{reel.INK},"
        f"pad={width}:{height}:0:{TOP}:0x{reel.INK},ass=labels.ass:fontsdir=fonts"
    )
    with tempfile.TemporaryDirectory(dir=target.parent) as tmp:
        root = Path(tmp)
        (root / "fonts").mkdir()
        for font in (SOURCE / "Assets/Blockiverse/UI/Fonts").glob("*.ttf"):
            shutil.copy2(font, root / "fonts")
        segments = []
        metadata = [";FFMETADATA1\ntitle=Blockiverse · Village hairstyles\n"]
        for chapter, (role, title) in enumerate(ROLES):
            inputs = []
            for i in range(len(CUTS)):
                directory = frames / role / str(i)
                expected = [f"turn-{f:03}.png" for f in range(COUNT)]
                if (
                    sorted(
                        p.name for p in directory.glob("turn-*.png") if p.stat().st_size
                    )
                    != expected
                ):
                    raise ValueError(f"Incomplete rotation in {directory}")
                inputs += [
                    "-threads",
                    "2",
                    "-framerate",
                    str(FPS),
                    "-i",
                    str(directory / "turn-%03d.png"),
                ]
            (root / "labels.ass").write_text(
                "".join(captions(chapter)), encoding="utf-8"
            )
            segment = f"{role}.mp4"
            subprocess.run(
                [
                    *tool,
                    *inputs,
                    "-filter_complex",
                    graph,
                    "-an",
                    "-c:v",
                    "libx264",
                    "-threads",
                    "6",
                    "-crf",
                    "16",
                    "-pix_fmt",
                    "yuv420p",
                    segment,
                ],
                cwd=root,
                check=True,
            )
            segments.append(f"file {segment}\n")
            metadata.append(
                f"[CHAPTER]\nTIMEBASE=1/{FPS}\nSTART={chapter * COUNT}\nEND={(chapter + 1) * COUNT}\ntitle={title}\n"
            )
        (root / "list.txt").write_text("".join(segments), encoding="utf-8")
        (root / "chapters.txt").write_text("".join(metadata), encoding="utf-8")
        subprocess.run(
            [
                *tool,
                "-f",
                "concat",
                "-i",
                "list.txt",
                "-i",
                "chapters.txt",
                "-map",
                "0:v:0",
                "-map_metadata",
                "1",
                "-map_chapters",
                "1",
                "-c",
                "copy",
                "-movflags",
                "+faststart",
                target.name,
            ],
            cwd=root,
            check=True,
        )
        movie = root / target.name
        check = subprocess.run(
            [*tool, "-i", str(movie), "-map", "0:v:0", "-f", "framehash", "-"],
            check=True,
            capture_output=True,
            text=True,
        )
        hashes = [
            line.split(",")[-1]
            for line in check.stdout.splitlines()
            if line and not line.startswith("#")
        ]
        if len(hashes) != len(ROLES) * COUNT or len(set(hashes)) < len(ROLES) * (
            COUNT - 20
        ):
            raise ValueError("Missing or repeated motion in the village rotation")
        movie.replace(target)
        print(f"{target.name} verified {len(hashes)} frames")


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--project", type=Path, default=SOURCE)
    cli.add_argument("--ffmpeg", default="ffmpeg")
    args = cli.parse_args()
    render(args.project, args.ffmpeg)
