#!/usr/bin/env python3
"""Render the selected Field Journal mix, or compare a temporary render with the game."""

import argparse
import tempfile
from pathlib import Path

from audio_asset_common import AUDIO_DIR, ROOT, audio_meta_text
from journal_mix import JOURNAL


def render(variant, key):
    from journal_score import action, journal

    if variant == "World":
        if key.startswith("tool_hit_"):
            stem, number = key.rsplit("_", 1)
            return action(stem, int(number) - 1)
        return action(key)
    if variant not in ("A", "B"):
        raise ValueError(f"Unknown variant {variant} for {key}")
    return journal(key, variant)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--check", action="store_true", help="Compare a temporary render without writing assets."
    )
    parser.add_argument(
        "--export", type=Path, help="Write the selected WAVs to an empty audition folder."
    )
    args = parser.parse_args()
    if args.export and args.check:
        parser.error("Choose --check or --export")
    try:
        from journal_score import write
    except ModuleNotFoundError as ex:
        if ex.name != "numpy":
            raise
        parser.error(
            "NumPy is needed only to render the Field Journal mix. See docs/content/audio/audio-asset-manifest.md."
        )

    output = {}
    with tempfile.TemporaryDirectory(prefix="blockiverse-journal-") as work:
        for name, (variant, key, _) in JOURNAL.items():
            scratch = Path(work) / f"{name}.wav"
            write(scratch, render(variant, key))
            relative = f"{AUDIO_DIR}/{name}.wav"
            wav = Path(ROOT) / relative
            output[wav] = scratch.read_bytes()
            output[wav.with_suffix(".wav.meta")] = audio_meta_text(
                relative, normalize=False
            ).encode()

    if args.export:
        args.export.mkdir(parents=True, exist_ok=True)
        if any(args.export.iterdir()):
            parser.error("Choose an empty output directory.")
    different = []
    for path, data in output.items():
        if args.export:
            if path.suffix == ".wav":
                (args.export / path.name).write_bytes(data)
            continue
        current = path.read_bytes() if path.is_file() else None
        if current and path.suffix == ".meta":
            current = current.replace(b"\r\n", b"\n")
        if current == data:
            continue
        if path.suffix == ".meta" and path.is_file():
            guid = next(line for line in data.splitlines() if line.startswith(b"guid: "))
            if guid not in path.read_bytes().splitlines():
                raise ValueError(
                    f"{path.name} has a different GUID. Preserve the existing references."
                )
        different.append(path)
    if args.check and different:
        raise SystemExit("Stale Field Journal files: " + ", ".join(p.name for p in different))
    for path in different:
        path.write_bytes(output[path])
    print(f"{len(JOURNAL)} cues, {len(different)} changed files")


if __name__ == "__main__":
    main()
