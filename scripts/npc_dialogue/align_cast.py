"""Recover 10 ms mouth cues from approved WAVs. This never changes a recording.

Run --bake in the local voice workshop. With no options, verify the packed
tracks against the script and every recording without importing the engines.
"""

import argparse
import hashlib
import math
import os
import struct
from io import BytesIO
from pathlib import Path

import author
import workshop

ASSET = author.CUES.with_name("speech_timing.bytes")
MODEL = author.ROOT / ".tmp/voice-workshop"
STEP = 240
MAGIC = b"BVM1"


class OriginalPhrasing:
    """Read timing without inserting additional pauses into existing takes."""

    def __init__(self, engine):
        self.sess = engine.sess
        self.tokenizer = engine.tokenizer
        self.get_voice_style = engine.get_voice_style
        self.engine = engine

    def create_timed(self, words, **args):
        args.update(sentence_pause=0, clause_pause=0)
        return self.engine.create_timed(words, **args)


def pack(pcm, track):
    """Upper nibble selects the pose, lower nibble stores a companded RMS."""
    import numpy as np

    samples = np.frombuffer(pcm, dtype="<i2") / 32768.0
    count = len(samples)
    if not 0 < count <= 18 * 24000 or len(track) != (count + STEP - 1) // STEP:
        raise ValueError("Timing does not cover the audio.")
    frames = np.pad(samples, (0, -count % STEP)).reshape(-1, STEP)
    lengths = np.full(len(frames), STEP)
    lengths[-1] = count - (len(frames) - 1) * STEP
    rms = np.sqrt((frames**2).sum(axis=1) / lengths)
    levels = np.rint(15 * np.sqrt(np.minimum(1, rms / 0.16))).astype("uint8")
    return bytes(
        (int(c) << 4) | int(level) for c, level in zip(track, levels, strict=True)
    )


def align(take, engine, wav):
    from local_cast import mouth_track

    # The original workshop did not pad internal pauses. Try both versions
    # and accept timings only on a bit-for-bit match to the reviewed clip.
    for version in (OriginalPhrasing(engine), engine):
        marks = []
        pcm = workshop.pcm(take, version, timing=marks)
        if author.encode_wav(pcm) == wav:
            return pack(pcm, mouth_track(marks, len(pcm) // 2))
    raise ValueError("The workshop could not reproduce " + take["file"])


def record(take, engine, cache):
    name = take["file"]
    audio = (author.OUTPUT / name).read_bytes()
    digest = hashlib.sha256(audio).digest()
    target = cache / (digest.hex() + ".bin")
    if not target.is_file():
        track = align(take, engine, audio)
        target.write_bytes(track)
    return target.read_bytes()


def bake(takes, directory):
    from local_cast import mouth_track

    os.environ["HF_HUB_OFFLINE"] = "1"
    version = hashlib.sha256(MAGIC)
    for script in (
        Path(__file__),
        Path(mouth_track.__code__.co_filename),
        Path(workshop.__file__),
    ):
        version.update(script.read_bytes())
    cache = directory / version.hexdigest()
    cache.mkdir(parents=True, exist_ok=True)
    voice = workshop.local_voice(MODEL)
    out = BytesIO()
    out.write(MAGIC)
    for i, take in enumerate(takes, 1):
        track = record(take, voice, cache)
        name = take["file"]
        wav = (author.OUTPUT / name).read_bytes()
        key = name[:-4].encode("ascii")
        if not 1 <= len(key) <= 127:
            raise ValueError(name)
        out.write(bytes([len(key)]) + key)
        out.write(hashlib.sha256(wav).digest())
        out.write(struct.pack("<I", (len(wav) - 44) // 2))
        out.write(track)
        if i % 50 == 0:
            print("Verified", i, "performances", flush=True)
    return out.getvalue()


def verify(takes, data, *, prefix=False):
    source = BytesIO(data)
    if source.read(4) != MAGIC:
        raise ValueError("Unrecognized track bank.")
    for take in takes:
        name = take["file"]
        key = name[:-4].encode("ascii")
        wav = (author.OUTPUT / name).read_bytes()
        if (
            source.read(1 + len(key)) != bytes([len(key)]) + key
            or source.read(32) != hashlib.sha256(wav).digest()
        ):
            raise ValueError("Track or recording has changed. Rebuild " + name)
        n = int.from_bytes(source.read(4), "little")
        if n < 12000 or n > 18 * 24000 or n * 2 + 44 != len(wav):
            raise ValueError(name)
        count = math.ceil(n / STEP)
        poses = source.read(count)
        if len(poses) != count or max(poses) >> 4 > 8 or not any(c >> 4 for c in poses):
            raise ValueError("Invalid movement in " + name)
    if not prefix and source.read(1):
        raise ValueError("Unexpected extra tracks.")
    return source.tell()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bake", action="store_true")
    args = parser.parse_args()
    if args.bake and author.APPROVALS.exists():
        parser.error("The bank includes externally reviewed takes. Use recordings.py instead.")
    takes = list(workshop.script())
    data = bake(takes, MODEL / "timings") if args.bake else ASSET.read_bytes()
    verify(takes, data)
    if args.bake:
        ASSET.write_bytes(data)
    print(
        "Checked",
        len(takes),
        "recording hashes and timing tracks,",
        len(data),
        "bytes.",
    )


if __name__ == "__main__":
    main()
