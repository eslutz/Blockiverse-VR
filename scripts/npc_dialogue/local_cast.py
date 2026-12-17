"""Optional PC performance of an approved reply using the bundled cast.

In local_audio mode the same offline model also recognizes microphone audio
in a separate stateless pass. No recordings, text history or upstream calls.
"""

import logging
import time

import workshop
from conversation import EMOTIONS, LINE, PEOPLE, UNSAFE_LINE


def mouth_track(marks, samples_count):
    """One bounded mouth pose per 240 PCM samples. No phoneme text on the wire."""
    # 0 rest, 1 bilabial seal, 2 teeth on lip, 3 dental, 4 spread,
    # 5 open, 6 rounded, 7 soft round, 8 mid. See NpcSpeechMotion.cs.
    groups = ("", "pbm", "fv", "θðsztdn", "iɪeɛɨjA", "ɑɐæʌaɒ", "uʊwoO", "ɔɹɚɜʃʒʤʧ")
    codes = {phone: str(i) for i, group in enumerate(groups) for phone in group}
    frames = ["0"] * ((samples_count + 239) // 240)
    last = "0"
    for index, (start, end, phone) in enumerate(marks):
        if not 0 <= start < end <= samples_count:
            raise ValueError("Mouth cue outside the approved audio.")
        first = (start + 120) // 240
        stop = (end + 120) // 240
        if phone == "ː":
            code = last
        elif phone in "ˈˌ":
            # A stress mark belongs to the vowel that follows it.
            following = marks[index + 1][2] if index + 1 < len(marks) else ""
            code = codes.get(following, "8")
        elif phone in " .,;!?…—-":
            code = "0"
        else:
            code = codes.get(phone, "8")
        if phone in ("I", "W", "Y"):
            # These diphthongs use a single token in the English voice model.
            split = (first + stop) // 2
            frames[first:split] = ["7" if phone == "Y" else "5"] * (split - first)
            first = split
            code = "6" if phone == "W" else "4"
        frames[first:stop] = [code] * (stop - first)
        last = code
    return "".join(frames)


def samples(pcm):
    import numpy as np

    data = np.frombuffer(pcm, dtype="<i2").astype(np.float32) / 32768
    if not 16800 < data.size < 432000 or np.max(np.abs(data)) >= 0.95:
        raise ValueError("Bad take duration or peak.")
    loud = np.flatnonzero(np.abs(data) >= 0.005)
    if not len(loud) or loud[0] < 1200 or loud[-1] + 1200 >= len(data):
        raise ValueError("Silent or cut off at the edge.")
    if np.max(np.diff(loud)) > 24000 * 1.55:
        raise ValueError("Unexpected silence within a line.")
    return data


def recognizer(model_root, *, gpu=False):
    from faster_whisper import WhisperModel

    return WhisperModel(
        str(model_root),
        device="cuda" if gpu else "cpu",
        compute_type="float16" if gpu else "int8",
        cpu_threads=4,
        local_files_only=True,
    )


def listen(model, data):
    from scipy.signal import resample_poly

    # No prompt or text hint. This is a check of the sound, not forced alignment.
    segments, _ = model.transcribe(
        resample_poly(data, 2, 3),
        language="en",
        beam_size=3,
        temperature=0,
        condition_on_previous_text=False,
        without_timestamps=True,
    )
    return " ".join(s.text.strip() for s in segments)


class LocalCast:
    """Resident identity comes from the validated roster, never a client voice ID."""

    def __init__(self, root, *, gpu=False):
        if not root.is_absolute() or not (root / "check" / "model.bin").is_file():
            raise ValueError("Expected a local cast directory and offline recognizer.")
        self.roles = {key: bio["name"].split()[0] for key, bio in PEOPLE.items()}
        if set(self.roles.values()) != workshop.CAST.keys():
            raise ValueError("Cast assignments do not match the roster.")
        self.voice = workshop.local_voice(root, gpu=gpu)
        self.model = recognizer(root / "check", gpu=gpu)
        self.gpu = gpu
        # Library debug output can include the text passed to the phonemizer.
        for name in ("kokoro_onnx", "faster_whisper"):
            logging.getLogger(name).setLevel(logging.CRITICAL + 1)

    def transcribe(self, pcm, deadline):
        import numpy as np
        from provider import MAX_MIC, MIC_RATE

        if not MIC_RATE // 2 <= len(pcm) <= MAX_MIC or len(pcm) % 2:
            raise ValueError("Bad recording length.")
        if time.time() >= deadline:
            raise TimeoutError()
        samples_in = np.frombuffer(pcm, dtype="<i2").astype(np.float32) / 32768
        if np.max(np.abs(samples_in)) < 0.003:
            raise ValueError("Silent input.")
        segments, _ = self.model.transcribe(
            samples_in,
            language="en",
            beam_size=3,
            temperature=0,
            condition_on_previous_text=False,
            without_timestamps=True,
        )
        speech = []
        for part in segments:
            if time.time() >= deadline:
                raise TimeoutError()
            if part.no_speech_prob > 0.55 or part.avg_logprob < -1.0:
                raise ValueError("Unclear speech.")
            speech.append(part.text.strip())
        if not speech:
            raise ValueError("No speech.")
        return " ".join(speech)

    def __call__(self, character, emotion, line, deadline):
        if (
            character not in self.roles
            or emotion not in EMOTIONS
            or len(line) > 152
            or not LINE.fullmatch(line)
            or UNSAFE_LINE.search(line)
        ):
            raise ValueError("Unapproved performance.")
        if time.time() >= deadline:
            raise TimeoutError()
        timing = []
        pcm = workshop.pcm(
            {
                "key": "conversation",
                "kind": self.roles[character],
                "tone": emotion,
                "text": line,
            },
            self.voice,
            timing=timing,
        )
        if time.time() >= deadline:
            raise TimeoutError()
        heard = listen(self.model, samples(pcm))
        if time.time() >= deadline:
            raise TimeoutError()
        # The relay and game both check the transcript against the approved
        # sentence before playback. Never substitute the supplied text here.
        return heard, pcm, mouth_track(timing, len(pcm) // 2)
