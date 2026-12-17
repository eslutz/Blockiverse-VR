"""Assemble the two Unity shots for each model in the offline field review."""

import argparse
import subprocess
import tempfile
from pathlib import Path

from bake import CATALOG
from studio import SOURCE

# Keep the rates here in step with FieldArtReview.Motion.cs.
FPS = 30
SHOTS = (("spin", 8 * FPS), ("detail", 4 * FPS))
REVIEW = Path("TestResults/Unity/CharacterPilot")


def frames(folder):
    """Check the whole sequence before replacing a previous review."""
    for shot, count in SHOTS:
        for i in range(count):
            frame = folder / f"{shot}-{i:03d}.png"
            if not frame.is_file() or frame.stat().st_size == 0:
                raise ValueError(f"Missing frame {frame}")
        if (folder / f"{shot}-{count:03d}.png").exists():
            raise ValueError(f"Unexpected extra frames in {folder}/{shot}")


def render(ffmpeg, folder, destination):
    frames(folder)
    inputs = []
    for shot, _ in SHOTS:
        inputs.extend(
            [
                "-framerate",
                str(FPS),
                "-start_number",
                "0",
                "-i",
                str(folder / f"{shot}-%03d.png"),
            ]
        )
    with tempfile.TemporaryDirectory(dir=destination.parent) as tmp:
        movie = Path(tmp) / destination.name
        base = [ffmpeg, "-nostdin", "-hide_banner", "-v", "error", "-xerror"]
        subprocess.run(
            [
                *base,
                *inputs,
                "-filter_complex",
                "[0:v][1:v]concat=n=2:v=1:a=0",
                "-an",
                "-c:v",
                "libx264",
                "-crf",
                "16",
                "-pix_fmt",
                "yuv420p",
                "-movflags",
                "+faststart",
                str(movie),
            ],
            check=True,
        )
        check = subprocess.run(
            [*base, "-i", str(movie), "-map", "0:v:0", "-f", "framehash", "-"],
            check=True,
            capture_output=True,
            text=True,
        )
        decoded = [
            line
            for line in check.stdout.splitlines()
            if line and not line.startswith("#")
        ]
        if len(decoded) != sum(n for _, n in SHOTS):
            raise ValueError(f"Decoded {len(decoded)} frames for {movie.name}")
        movie.replace(destination)
        print(f"{destination.name} verified {len(decoded)} frames")


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("models", nargs="+", choices=["all", *CATALOG])
    cli.add_argument(
        "--project",
        type=Path,
        default=SOURCE,
        help="Unity project that rendered the frames",
    )
    cli.add_argument("--ffmpeg", default="ffmpeg")
    options = cli.parse_args()
    out = SOURCE / REVIEW
    out.mkdir(parents=True, exist_ok=True)
    for name in CATALOG if "all" in options.models else options.models:
        render(
            options.ffmpeg,
            options.project.resolve() / REVIEW / name,
            out / f"{name}.mp4",
        )
