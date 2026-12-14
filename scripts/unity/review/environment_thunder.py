"""Check that the desktop listener actually mixed the two reference claps."""

import array
from functools import lru_cache
from operator import mul
from pathlib import Path
import sys
import wave


AUDIO = Path(__file__).resolve().parents[3] / "Assets/Blockiverse/Audio"


@lru_cache(maxsize=4)
def reference(near, rate):
    # Unity imports both thunder recordings as mono, with normalization.
    name = "thunder_near.wav" if near else "thunder_far.wav"
    with wave.open(str(AUDIO / name), "rb") as stream:
        if stream.getsampwidth() != 2 or stream.getnchannels() != 2:
            raise ValueError(f"Unexpected thunder reference format in {name}")
        pcm = array.array("h", stream.readframes(stream.getnframes()))
        if sys.byteorder != "little":
            pcm.byteswap()
        ratio = stream.getframerate() / rate
    mono = [(a + b) * .5 for a, b in zip(pcm[::2], pcm[1::2])]
    signal = array.array("f")
    for i in range(int((len(mono) - 1) / ratio)):
        x = i * ratio
        k = int(x)
        signal.append(mono[k] + (x - k) * (mono[k + 1] - mono[k]))
    return signal


def dot(a, b):
    return sum(map(mul, a, b))


def contains_both_claps(rate, pcm, block):
    """Fit both source gains in the shared half-second before pause or mute."""
    start, end = round(1.44 * rate), round(1.94 * rate)
    if not 16000 <= rate <= 96000 or not 64 <= block <= rate // 10 or len(pcm) < end:
        return False
    # Thin the comparison after resampling to keep the overlap check cheap.
    mix = pcm[start:end:8]
    energy = dot(mix, mix)
    if not energy:
        return False

    def offsets(near, seconds):
        sound = reference(near, rate)
        for tick in range(round((seconds - .16) * rate / block), round((seconds + .16) * rate / block) + 1):
            offset = tick * block
            if not 0 <= start - offset < end - offset <= len(sound):
                continue
            basis = sound[start - offset:end - offset:8]
            power = dot(basis, basis)
            if power:
                yield basis, power, dot(mix, basis)

    # Search legal mixer boundaries around each propagation delay. Solve the
    # two-source least squares fit. A single clap can fit perfectly by itself,
    # so each source must also explain a share of energy the other cannot.
    distant = list(offsets(False, 1.24))
    for near, nn, nm in offsets(True, .42):
        for far, ff, fm in distant:
            cross = dot(near, far)
            determinant = nn * ff - cross * cross
            if determinant <= 0:
                continue
            near_gain = (ff * nm - cross * fm) / determinant
            far_gain = (nn * fm - cross * nm) / determinant
            if min(near_gain, far_gain) <= 0:
                continue
            fit = (near_gain * nm + far_gain * fm) / energy
            best_single = max(nm * nm / nn, fm * fm / ff) / energy
            if fit >= .96 and fit - best_single >= .04:
                return True
    return False
