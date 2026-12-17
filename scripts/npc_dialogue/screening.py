"""Produce a chaptered cast reel from Unity frames and the lossless sampler."""

import itertools
import shutil
import subprocess
import tempfile
import textwrap
import wave
from pathlib import Path

FPS = 30
RATE = 24000
PER_FRAME = RATE // FPS
HEADER = """[Script Info]
ScriptType: v4.00+
PlayResX: 1600
PlayResY: 900
WrapStyle: 2
ScaledBorderAndShadow: yes
YCbCr Matrix: TV.709

[V4+ Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
Style: Base,Barlow,36,&H00E2F1F6,&H00E2F1F6,&H00000000,&H00000000,0,0,0,0,100,100,0,0,1,0,0,7,0,0,0,1

[Events]
Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
"""

GOLD = "EBC783"
INK = "13262D"
CREAM = "FAF3E4"
FOAM = "A1DAC8"
MUTED = "A6BDBF"
DUSK = "304A50"


def clock(frame):
    # ASS uses centiseconds. Always start on the intended 30 Hz frame.
    cs = (frame * 100) // FPS
    return f"{cs // 360000}:{cs // 6000 % 60:02}:{cs // 100 % 60:02}.{cs % 100:02}"


def color(rgb):
    return r"\c&H" + rgb[4:] + rgb[2:4] + rgb[:2] + "&"


def event(start, end, x, y, rgb, tags, body, layer=1):
    return (
        f"Dialogue: {layer},{clock(start)},{clock(end)},Base,,0,0,0,,"
        rf"{{\pos({x},{y}){color(rgb)}{tags}}}{body}" + "\n"
    )


def label(start, end, x, y, rgb, size, words, tags=""):
    if any(char in words for char in "{}\\\n\r"):
        raise ValueError("Only plain text belongs on a cast card.")
    return event(start, end, x, y, rgb, rf"\fs{size}{tags}", words)


def box(start, end, x, y, rgb, w, h, fade=""):
    return event(
        start, end, x, y, rgb, fade + r"\p1", f"m 0 0 l {w} 0 {w} {h} 0 {h}", 0
    )


def card(start, end, take, index, cast_size):
    yield event(
        start,
        end,
        76,
        76,
        GOLD,
        r"\p1",
        "m 18 0 l 35 11 18 21 1 11 m 0 16 l 15 25 15 43 0 34 m 21 25 l 36 16 36 34 21 43",
    )
    bold = r"\fnBarlow SemiBold\b600"
    yield label(start, end, 132, 78, GOLD, 32, "BLOCKIVERSE", bold + r"\fsp4")
    yield label(
        start, end, 76, 231, CREAM, 87, take["actor"], r"\fnZilla Slab SemiBold\b600"
    )
    yield label(start, end, 79, 332, FOAM, 39, f"{take['role']}   ·   {take['age']}")
    yield box(start, end, 80, 422, DUSK, 583, 2)
    yield label(start, end, 78, 748, MUTED, 27, "Synthetic voices   /   Unity capture")
    yield label(
        start, end, 567, 748, CREAM, 27, f"{index + 1:02}   /   {cast_size:02}", bold
    )
    step = 590 // cast_size
    for i in range(cast_size):
        yield box(
            start, end, 80 + step * i, 804, GOLD if i <= index else DUSK, step - 7, 5
        )


def caption(start, end, take):
    fade = r"\fad(110,120)"
    yield label(
        start,
        end,
        79,
        466,
        GOLD,
        28,
        f"{take['title'].upper()}   /   {take['tone'].upper()}",
        r"\fnBarlow SemiBold\b600\fsp1" + fade,
    )
    # Keep short phrases together, especially on the last line of a caption.
    options = (
        textwrap.wrap(
            f"“{take['text']}”", width=w, break_long_words=False, break_on_hyphens=False
        )
        for w in range(18, 37)
    )
    lines = min(
        options, key=lambda group: (len(group), sum(len(line) ** 2 for line in group))
    )
    if len(lines) > 4:
        raise ValueError(f"Caption needs a closer edit for {take['key']}")
    for i, words in enumerate(lines):
        yield label(start, end, 77, 524 + 48 * i, CREAM, 42, words, fade)


def shot_boundaries(items, samples):
    """Align changes of shot to the shared audio timeline, without cumulative rounding."""
    if len(items) != len(samples) or not items:
        raise ValueError("Need one sampled range per take.")
    frames = (samples[-1][1] + PER_FRAME - 1) // PER_FRAME
    cuts = [0]
    for previous, current in itertools.pairwise(samples):
        if current[0] < previous[1]:
            raise ValueError("Audio takes cannot overlap.")
        cuts.append((current[0] + previous[1] + PER_FRAME) // (2 * PER_FRAME))
    cuts.append(frames)
    return cuts


def layout(items, samples):
    cuts = shot_boundaries(items, samples)
    frames = cuts[-1]
    credits = [";FFMETADATA1\n", "title=Blockiverse · Character voices\n"]
    overlay = [HEADER]
    cast = list(dict.fromkeys(t["actor"] for t in items))
    first = 0
    for i, take in enumerate(items):
        a, b = cuts[i : i + 2]
        overlay.extend(caption(a, b, take))
        if i + 1 < len(items) and take["actor"] == items[i + 1]["actor"]:
            continue
        overlay.extend(card(first, b, take, cast.index(take["actor"]), len(cast)))
        credits.append(
            f"[CHAPTER]\nTIMEBASE=1/{FPS}\nSTART={first}\nEND={b}\ntitle={take['actor']}\n"
        )
        if b != frames:
            overlay.append(box(b - 9, b + 9, 746, 0, INK, 854, 900, r"\fad(280,280)"))
        first = b
    return "".join(overlay), "".join(credits), cuts


LANDSCAPE = f"scale=854:900:out_color_matrix=bt709,setsar=1,pad=1600:900:746:0:0x{INK}"


def film(
    ffmpeg, stage, audio, items, samples, fonts, *, design=layout, framing=LANDSCAPE
):
    overlay, chapters, cuts = design(items, samples)
    with wave.open(str(audio), "rb") as track:
        if track.getnframes() != samples[-1][1] or track.getframerate() != RATE:
            raise ValueError("Rebuild the audio sampler.")
    with tempfile.TemporaryDirectory(dir=audio.parent) as temp:
        directory = Path(temp)
        (directory / "reel.ass").write_text(overlay, encoding="utf-8")
        (directory / "reel.ffmeta").write_text(chapters, encoding="utf-8")
        (directory / "fonts").mkdir()
        for font in (
            "Barlow-Regular.ttf",
            "Barlow-SemiBold.ttf",
            "ZillaSlab-SemiBold.ttf",
        ):
            shutil.copyfile(fonts / font, directory / "fonts" / font)
        movie = directory / "cast.mp4"
        base = [ffmpeg, "-nostdin", "-hide_banner", "-v", "error", "-xerror"]
        command = [
            *base,
            "-f",
            "image2pipe",
            "-c:v",
            "png",
            "-framerate",
            str(FPS),
            "-i",
            "pipe:0",
            "-i",
            str(audio),
            "-i",
            "reel.ffmeta",
            "-map",
            "0:v",
            "-map",
            "1:a",
            "-map_metadata",
            "2",
            "-map_chapters",
            "2",
            "-vf",
            f"{framing},ass=reel.ass:fontsdir=fonts",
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
            "112k",
            "-movflags",
            "+faststart",
            str(movie),
        ]
        with subprocess.Popen(command, cwd=directory, stdin=subprocess.PIPE) as process:
            for i, take in enumerate(items):
                folder = stage / take["key"]
                start = round(samples[i][0] / PER_FRAME)
                previous = -1
                for frame in range(cuts[i], cuts[i + 1]):
                    number = min(take["frames"] - 1, max(0, frame - start))
                    if previous != number:
                        image = (folder / f"take-{number:03}.png").read_bytes()
                        previous = number
                    process.stdin.write(image)
            process.stdin.close()
            if process.wait():
                raise ValueError(
                    "Could not encode the Unity cast reel. Check FFmpeg libass support."
                )
        decoded = subprocess.run(
            [*base, "-i", str(movie), "-progress", "pipe:1", "-f", "null", "-"],
            check=True,
            text=True,
            capture_output=True,
        )
        if f"frame={cuts[-1]}" not in decoded.stdout.splitlines():
            raise ValueError("Cast reel was truncated.")
        movie.replace(audio.with_suffix(".mp4"))
        print(f"{len(items)} lines. Checked {cuts[-1]} frames of {audio.stem}.mp4")
