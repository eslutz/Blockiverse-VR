"""Render the Unity script or twenty sample takes locally. No API, credentials or runtime TTS.

Usage and the optional Kokoro ONNX dependencies are documented in README.md.
Only reads the local model. Never emits files in Unity's Assets directory.
"""

import argparse
import hashlib
import json
from dataclasses import asdict, dataclass
from pathlib import Path

import author
import preview


@dataclass(frozen=True)
class Part:
    main: str
    color: str
    mix: float
    pace: float
    pitch: float
    pause: float


# The same two timbres and register are used in every take for each role.
CAST = {
    "Nell": Part("af_heart", "af_sarah", 0.25, 0.95, 0.975, 0.29),
    "Bram": Part("bm_george", "bm_daniel", 0.24, 0.935, 0.93, 0.34),
    "Iri": Part("am_puck", "am_fenrir", 0.18, 1.025, 1.025, 0.21),
    "Della": Part("bf_emma", "bf_lily", 0.26, 0.93, 0.972, 0.29),
    "Clara": Part("bf_isabella", "bf_alice", 0.23, 0.965, 1.015, 0.27),
    "Kate": Part("af_kore", "af_aoede", 0.36, 1.0, 0.938, 0.30),
    "Mara": Part("af_bella", "af_heart", 0.32, 1.045, 1.015, 0.20),
    "Owen": Part("am_michael", "am_onyx", 0.34, 0.94, 0.945, 0.35),
    "Tess": Part("af_aoede", "af_sarah", 0.30, 0.98, 0.976, 0.26),
    "Ben": Part("bm_fable", "bm_lewis", 0.31, 0.955, 1.03, 0.26),
}

# Pace changes and spaces between sentences are in addition to the natural
# pauses in the recording. Copy remains identical to the game subtitles.
DIRECTION = {
    "hurt": (-0.113, 0.19),
    "firm": (0.033, -0.07),
    "concerned": (-0.046, 0.13),
    "amused": (0.012, 0.055),
    "delighted": (0.048, -0.03),
    "thoughtful": (-0.044, 0.11),
    "warm": (0, 0),
}
# Opening pace offset and the rest between sentences in seconds. Add to
# the ~110 ms of unvoiced margin left around the two syllable boundaries.
BEATS = {
    "firm": (0.027, 0.05),
    "hurt": (-0.117, 0.44),
    "delighted": (-0.013, 0.24),
}
# These invitations and acknowledgments work best in a single breath.
# Isolating "water" for Tess, for example, inserts a spurious final s.
CONTINUOUS = {
    ("Tess", "WelcomeGroup"),
    ("Kate", "WelcomeGroup"),
    ("Tess", "OnePromise"),
    ("Tess", "Date"),
    ("Tess", "Attraction"),
    ("Ben", "Appreciation"),
    ("Ben", "KeptPromise"),
    ("Della", "Date"),
}

# Keep a clean beat between a reaction and the rest of the line.
REACTION = {
    "challenge": ("Finally.", 0.22),
    "flare": ("A flare!", 0.15),
    "berries": ("Berries!", 0.11),
    ("Kate", "NothingDue"): ("Nothing due.", 0.31),
    ("Kate", "ExclusivePartners"): ("Yes. Just us.", 0.31),
    ("Kate", "Reassure"): ("Look at me when you say that.", 0.39),
    ("Kate", "Promise"): ("One trail ration.", 0.24),
    ("Kate", "Celebration"): ("Everyone here?", 0.31),
    ("Mara", "Amends"): ("My tray's as good as new.", 0.21),
    ("Owen", "Celebration"): ("To a full house and a warm hearth!", 0.25),
    ("Iri", "Remember"): ("Yes!", 0.15),
    ("Iri", "Reassure"): ("Oh, good.", 0.18),
    ("Iri", "KeptPromise"): ("You brought it!", 0.21),
    ("Ben", "SharedGarden"): ("I can build a dock in a day.", 0.21),
}
MODELS = {
    "kokoro-v1.0.onnx": "7d5df8ecf7d4b1878015a32686053fd0eebe2bc377234608764cc0ef3636a6c5",
    "voices-v1.0.bin": "bca610b8308e8d99f32e6fe4197e7ec01679264efed0cac9140fe9c29f1fbf7d",
}


def validated(path):
    with path.open("rb") as file:
        if hashlib.file_digest(file, "sha256").hexdigest() != MODELS[path.name]:
            raise ValueError(f"Unexpected model revision for {path.name}.")
    return str(path)


def first_beat(take):
    return REACTION.get(take["key"]) or REACTION.get((take["kind"], take.get("scene")))


def pronounce(text):
    # Pronunciation hints for local names and homographs leave captions unchanged.
    for symbol, spoken in (
        ("I’d read the whole thing", "I’d red the whole thing"),
        ("A blank patch on a map. You", "A blank patch on a map, you"),
        ("Iri", "Eerie"),
        ("Veilpaw", "veil paw"),
        ("Chimehorn", "chime horn"),
        ("Mossroot", "moss root"),
        ("Dunewheel", "dune wheel"),
        ("glowwick", "glow wick"),
        ("tuftback", "tuft back"),
        ("sailbill", "sail bill"),
    ):
        text = text.replace(symbol, spoken)
    return text.replace("’", "'")


def continuous(take):
    return (take["kind"], take.get("scene")) in CONTINUOUS


def delivery(take, text):
    """Respect a directed reaction first. Never split within a word."""
    if continuous(take):
        return None, 0
    cue = first_beat(take)
    timing = BEATS.get(take["tone"])
    if timing and not cue:
        # Only the first boundary can cue a reaction, even if either part
        # is too short. Never rescan the remaining dialogue for a match.
        line = text.removesuffix("\n")
        if "\n" not in line:
            for end in range(2, len(line)):
                if line[end] == " " and line[end - 1] in ".?!…":
                    if end >= 5 and len(line) - end - 1 >= 5:
                        return (line[:end], timing[1]), timing[0]
                    break
    return cue, -0.07


# In some short lines a following plosive colors the previous vowel.
# Direct an open pause instead. The following words never enter a game clip.
OPEN_PAUSE = {
    ("Della", "WelcomeGroup"),
    ("Clara", "Gift"),
    ("Clara", "Refuse"),
    ("Clara", "AtEase"),
    ("Clara", "SetAside"),
    ("Clara", "WelcomeGroup"),
    ("Clara", "PackFull"),
    ("Clara", "AcceptClarification"),
    ("Bram", "Appreciation"),
    ("Kate", "ExclusivePartners"),
}
SOFT_STOP = {
    ("Bram", "OnePromise"),
}
PACE = {
    ("Kate", "WelcomeGroup"): -0.042,
    ("Tess", "OnePromise"): -0.042,
}


def phrase_ending(take):
    key = take["kind"], take.get("scene")
    if key in OPEN_PAUSE:
        return "... I see."
    if key in SOFT_STOP:
        return "Maybe."
    return None


def _speak(engine, words, marks, **settings):
    if marks is None:
        return engine.create(words, **settings)
    audio, rate, times = engine.create_timed(words, **settings)
    if not times or rate != 24000:
        raise ValueError("The current voice model did not return sample timings.")
    marks.extend((round(t.start * rate), round(t.end * rate), t.phoneme) for t in times)
    return audio, rate


def short_phrase(engine, words, blend, speed, language, ending, marks=None):
    """Suppress a spurious final sound in short, isolated phrases.

    Model the transition into a pause or consonant. Only keep the original
    utterance up to its punctuation, with a fade at the quietest part of that
    token. The conditioning phonemes must never reach the listener.
    """
    import numpy as np

    phones = engine.tokenizer.phonemize(words, language)
    count = 1 + len(engine.tokenizer.tokenize(phones))
    apply = engine.sess.adjust
    boundary = []

    def adjust(frequency, effort, duration):
        marks = duration.flatten()
        # This export emits two pitch frames and 600 samples per timing frame.
        start = int(marks[:count].sum())
        boundary.extend((start * 600, (start + int(marks[count])) * 600))
        end = start * 2
        apply(frequency[:end], effort[:end], marks[:count])

    engine.sess.adjust = adjust
    try:
        samples, rate = _speak(
            engine,
            phones + " " + engine.tokenizer.phonemize(ending, language),
            marks,
            voice=blend,
            is_phonemes=True,
            speed=speed,
            trim=False,
        )
    finally:
        engine.sess.adjust = apply
    if (
        rate != 24000
        or len(boundary) != 2
        or not 3200 < boundary[0] < boundary[1] <= len(samples)
    ):
        raise ValueError("Unexpected timing in a short phrase.")
    # Leave at least 15 ms before the next token and fade before the
    # closure. A final plosive can otherwise sound like another syllable.
    start = boundary[0]
    stop = min(
        range(start - 2040, start - 360, 60),
        key=lambda i: np.mean(np.abs(samples[i - 60 : i + 60])),
    )
    samples = samples[:stop].copy()
    samples[-864:] *= np.linspace(1, 0, 864)
    if marks is not None:
        marks[:] = [
            (start, min(end, stop), ch) for start, end, ch in marks if start < stop
        ]
    return samples


def pcm(take, engine, *, timing=None):
    import numpy as np

    part = CAST[take["kind"]]
    tone = take["tone"]
    pace, pause = DIRECTION[tone]
    pace += take.get("speed", 0) + PACE.get((take["kind"], take.get("scene")), 0)
    first = engine.get_voice_style(part.main)
    second = engine.get_voice_style(part.color)
    blend = first * (1 - part.mix) + second * part.mix
    text = take.get("pronunciation", pronounce(take["text"]))

    def say(words, speed, marks, accent=False):
        import prosody

        engine.sess.adjust = prosody.contour(take["tone"], accent, words.endswith("?"))
        language = "en-us" if part.main.startswith("a") else "en-gb"
        ending = phrase_ending(take)
        if ending or (
            language == "en-gb" and len(words) <= 40 and words.endswith((".", "?", "!"))
        ):
            return short_phrase(
                engine, words, blend, speed, language, ending or "Perhaps.", marks
            )
        track, rate = _speak(
            engine,
            words,
            marks,
            voice=blend,
            lang=language,
            speed=speed,
            sentence_pause=part.pause + pause,
            clause_pause=0.105,
            trim=False,
        )
        if rate != 24000:
            raise ValueError("Unexpected sampling rate")
        return track

    marks = [] if timing is not None else None
    cue, opening = delivery(take, text)
    opening += part.pace
    if cue:
        reaction, beat = cue
        if not text.startswith(reaction + " "):
            raise ValueError("Update cue " + take["key"])
        words = reaction
        if tone == "delighted" and words.endswith("."):
            words = words[:-1] + "!"
        remaining = [] if timing is not None else None
        first_words = say(words, opening, marks, tone != "firm")
        finish = say(text[len(reaction) :].strip(), part.pace + pace, remaining)
        tail = np.flatnonzero(np.abs(first_words) > 0.0025)[-1]
        head = np.flatnonzero(np.abs(finish) > 0.0025)[0]
        first_words = first_words[: tail + 1500].copy()
        finish = finish[max(0, head - 1200) :].copy()
        first_words[-96:] *= np.linspace(1, 0, 96)
        finish[:96] *= np.linspace(0, 1, 96)
        if tone == "hurt":
            finish *= 0.85
        pause_samples = round(24000 * beat)
        if marks is not None:
            cut = len(first_words)
            marks[:] = [(a, min(b, cut), p) for a, b, p in marks if a < cut]
            skip = max(0, head - 1200)
            shift = cut + pause_samples - skip
            marks.extend(
                (max(a, skip) + shift, b + shift, p)
                for a, b, p in remaining
                if b > skip
            )
        track = np.concatenate((first_words, np.zeros(pause_samples), finish))
    else:
        track = say(text, part.pace + pace, marks)
    if not np.all(np.isfinite(track)):
        raise ValueError("Invalid audio.")
    # Resample once for a subtle change of register. Remove DC and silence at
    # the outer edges, leaving consonants, internal rests and breath intact.
    track = np.interp(
        np.arange(0, len(track), part.pitch), np.arange(len(track)), track
    )
    track -= np.mean(track)
    indices = np.flatnonzero(np.abs(track) > 0.0025)
    if not len(indices):
        raise ValueError("Silent take.")
    trim = max(0, indices[0] - 1750)
    track = track[trim : indices[-1] + 3200]
    if not 12000 < len(track) < 24_000 * 17:
        raise ValueError("Take outside the review duration.")
    # Level match voiced 20 ms windows, without flattening natural emphasis.
    energy = np.mean(track[: len(track) // 480 * 480].reshape((-1, 480)) ** 2, axis=1)
    level = np.sqrt(energy[energy > 1e-5].mean())
    peak = np.max(np.abs(track))
    gain = min(0.83 / peak, 0.103 / level)
    track *= gain
    if tone == "hurt":
        track *= np.interp(
            np.linspace(0, 1, len(track)), [0, 0.55, 0.91, 1], [0.95, 0.90, 0.75, 0.75]
        )
    fade = np.linspace(0, 1, 192)
    track[:192] *= fade
    track[-192:] *= fade[::-1]
    data = np.pad(track, (2600, 2400))
    if timing is not None:
        # Transform the token bounds through every splice, pitch resampling,
        # trim and pad used by the actual audio. Never retain a transcript.
        for a, b, phone in marks:
            start = max(0, round(a / part.pitch) - trim)
            end = min(len(track), round(b / part.pitch) - trim)
            if start < end:
                timing.append((int(start + 2600), int(end + 2600), phone))
    return np.rint(data * 32767).astype("<i2").tobytes()


def local_voice(directory, *, gpu=False):
    from kokoro_onnx import Kokoro
    from prosody import Session

    source, voices = (validated(directory / name) for name in MODELS)
    engine = Kokoro(source, voices)
    engine.sess = Session(source, directory / "stages", gpu=gpu)
    engine.has_timings = True
    return engine


RECORDINGS = preview.ROOT / ".tmp/character-pilot/ensemble"


def script(*, original_only=False):
    short = {s["file"]: s["key"] for s in preview.samples()}
    for r in author.stock() if original_only else author.dialogue():
        yield {
            "key": short.get(r.file, r.file[:-4]),
            "kind": r.actor["name"].split()[0],
            "actor": r.actor["name"],
            "file": r.file,
            "text": r.text,
            "tone": r.tone,
            "scene": r.scene,
        }


def needs_closure(take):
    text = take.get("pronunciation", pronounce(take["text"]))
    cue, _ = delivery(take, text)
    phrases = [cue[0], text[len(cue[0]) :].strip()] if cue else [text]
    return any(
        (32 if take["tone"] in BEATS else 0) < len(words) <= 40
        and words.endswith((".", "?", "!"))
        for words in phrases
    )


def direction(take):
    from prosody import DELIVERY

    part = CAST[take["kind"]]
    return author.digest(
        [
            MODELS,
            asdict(part),
            take["file"],
            take["tone"],
            DIRECTION[take["tone"]],
            DELIVERY[take["tone"]],
            "continuous" if continuous(take) else first_beat(take),
            take.get("pronunciation", pronounce(take["text"])),
            take.get("speed", 0) + PACE.get((take["kind"], take.get("scene")), 0),
            *([phrase_ending(take)] if phrase_ending(take) else []),
            *(
                ["closed-ending"]
                if part.main.startswith("b") and needs_closure(take)
                else []
            ),
            ("v3" if part.main.startswith("b") else "v2", BEATS[take["tone"]])
            if take["tone"] in BEATS
            else "v1",
        ]
    )


def saved(take, path):
    receipt = path.with_suffix(".json")
    if not receipt.is_file() or not path.is_file():
        return False
    stamp = json.loads(receipt.read_text("utf-8"))
    return (
        stamp.get("revision") == direction(take)
        and stamp["sha256"] == hashlib.sha256(path.read_bytes()).hexdigest()
    )


def record(take, engine, path):
    path.parent.mkdir(parents=True, exist_ok=True)
    wav = author.encode_wav(pcm(take, engine))
    path.write_bytes(wav)
    stamp = {
        "file": take["file"],
        "model": "Kokoro 1.0",
        "revision": direction(take),
        "sha256": hashlib.sha256(wav).hexdigest(),
    }
    path.with_suffix(".json").write_text(
        json.dumps(stamp, indent=2) + "\n", encoding="utf-8"
    )
    return (len(wav) - 44) / 48000


def background(root, engine):
    """Short nonverbal reactions for six worker looks, never interactive dialogue."""
    import numpy as np
    import prosody

    styles = ["af_nicole", "am_adam", "bm_lewis", "bf_emma", "af_sarah", "am_michael"]
    for i, s in enumerate(styles):
        engine.sess.adjust = prosody.contour("concerned", accent=True, question=True)
        words = ["Oh!", "Huh?", "Oh!", "Oh!", "Oh!", "Oh!"][i]
        take, _ = engine.create(
            words,
            voice=s,
            lang="en-us" if s.startswith("a") else "en-gb",
            speed=0.98 + 0.02 * (i % 4),
            trim=False,
        )
        take -= take.mean()
        indices = np.flatnonzero(np.abs(take) > 0.003)
        take = take[max(0, indices[0] - 1200) : indices[-1] + 2500].copy()
        take *= min(0.71 / np.max(np.abs(take)), 0.096 / np.mean(take**2) ** 0.5)
        take[:165] *= np.linspace(0, 1, 165)
        take[-420:] *= np.linspace(1, 0, 420)
        print(s, words, len(take) / 24000)
        (root / f"startle_{i}.wav").write_bytes(
            author.encode_wav(np.rint(take * 32767).astype("<i2").tobytes())
        )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    default = preview.ROOT / ".tmp/voice-workshop"
    parser.add_argument("--model-dir", type=Path, default=default)
    parser.add_argument("--only", nargs="+")
    parser.add_argument(
        "--workers",
        action="store_true",
        help="Only audition six brief background reactions in the model work folder.",
    )
    parser.add_argument(
        "--script",
        action="store_true",
        help="Locally voice the full Unity script in the ignored review folder.",
    )
    args = parser.parse_args()
    samples = list(script(original_only=True)) if args.script else list(preview.samples())
    if set(args.only or []) - {take["key"] for take in samples}:
        parser.error("Unknown take.")
    engine = local_voice(args.model_dir)
    if args.workers:
        if args.only or args.script:
            parser.error("Use --workers separately.")
        background(args.model_dir, engine)
        return
    count = 0
    for take in samples:
        key = take["key"]
        if args.only and key not in args.only:
            continue
        path = (
            RECORDINGS / take["file"] if args.script else preview.WORK / (key + ".wav")
        )
        if saved(take, path):
            continue
        seconds = record(take, engine, path)
        count += 1
        print(f"{count:3} {key:<12} {take['actor']:<15} {seconds:.2f} s", flush=True)
    print(f"{count} new takes")


if __name__ == "__main__":
    main()
