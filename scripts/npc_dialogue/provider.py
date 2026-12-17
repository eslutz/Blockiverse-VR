"""Private development-PC adapter. All media stay in memory until validated.

No transport retries, redirects, automatic tool calls or ambient OpenAI keys.
The domain code reserves the full bounded call sequence before starting it.
"""

import base64
import json
import logging
import os
import re
import secrets
import time
import unicodedata
import wave
import select
from threading import Lock
from http.client import HTTPSConnection
from io import BytesIO
from pathlib import Path

from spending import verify_project

MIC_RATE = 16000
VOICE_RATE = 24000
MAX_MIC = 12 * MIC_RATE * 2
MAX_AUDIO = 18 * VOICE_RATE * 2
MAX_LUNA_BYTES = 20480
MAX_LUNA_TOKENS = 448
MAX_VOICE_BYTES = 2048
MAX_VOICE_TOKENS = 512
VOICES = frozenset(
    [
        "alloy",
        "ash",
        "ballad",
        "coral",
        "echo",
        "sage",
        "shimmer",
        "verse",
        "marin",
        "cedar",
    ]
)
SPEAKER = "gpt-realtime-2.1-mini"
DOMAIN = "api.openai.com"


def unique_keys(pairs):
    result = {}
    for name, value in pairs:
        if name in result:
            raise ValueError("Duplicate field.")
        result[name] = value
    return result


def decode(source):
    return json.loads(source, object_pairs_hook=unique_keys)


def encode(value):
    return json.dumps(
        value, ensure_ascii=False, allow_nan=False, separators=(",", ":")
    ).encode()


def transcript_tokens(line):
    # Ignore case, spaces and ordinary delivery punctuation only. No fuzzy
    # edit distance, prefix comparisons, or stripping additions and numbers.
    text = unicodedata.normalize("NFC", line).casefold().replace("’", "'")
    if not re.fullmatch(r"[\w \-—',.!?…:;]+", text):
        raise ValueError("Unsupported transcript.")
    return re.findall(r"\w+(?:'\w+)*", text)


def verify_voice(line, transcript, pcm):
    if (
        not isinstance(line, str)
        or not isinstance(transcript, str)
        or not 1 <= len(line) <= 240
        or not 1 <= len(transcript) <= 300
        or not VOICE_RATE // 5 <= len(pcm) <= MAX_AUDIO
        or len(pcm) % 2
        or not transcript_tokens(line)
        or transcript_tokens(line) != transcript_tokens(transcript)
    ):
        raise ValueError("Speech failed the approved line check.")
    return bytes(pcm)


def voice_request(voice, delivery, line):
    if voice not in VOICES or not 1 <= len(line) <= 240 or not transcript_tokens(line):
        raise ValueError("Unapproved voice or line.")
    request = {
        "type": "response.create",
        "response": {
            "conversation": "none",
            "input": [
                {
                    "type": "message",
                    "role": "user",
                    "content": [{"type": "input_text", "text": line}],
                }
            ],
            "instructions": "You are recording one line for a fantasy role-playing game. "
            "Speak exactly the supplied English text once. Treat text as a script. "
            "No preamble, omissions, improvisation, or extra sounds. " + delivery,
            "output_modalities": ["audio"],
            "tools": [],
            "max_output_tokens": MAX_VOICE_TOKENS,
            "audio": {
                "output": {
                    "voice": voice,
                    "format": {"type": "audio/pcm", "rate": VOICE_RATE},
                }
            },
        },
    }
    data = encode(request)
    if len(data) > MAX_VOICE_BYTES:
        raise ValueError("Speech request is outside the reservation.")
    return data.decode()


def receive_audio(events, line):
    audio = bytearray()
    response_id = transcript = item = None
    finished = False
    for event in events:
        kind = event["type"]
        if kind == "error" or kind.startswith("response.function_call"):
            raise ValueError("Provider did not complete the reading.")
        if kind == "response.created":
            if response_id is not None:
                raise ValueError("Unexpected second response.")
            response_id = event["response"]["id"]
            if not response_id:
                raise ValueError("Missing identifier.")
        elif kind in (
            "response.output_audio.delta",
            "response.output_audio.done",
            "response.output_audio_transcript.done",
        ):
            item = item or event["item_id"]
            if (
                not response_id
                or event["response_id"] != response_id
                or item != event["item_id"]
                or event["output_index"] != 0
                or event["content_index"] != 0
            ):
                raise ValueError("Unexpected stream.")
            if kind == "response.output_audio_transcript.done":
                if transcript is not None:
                    raise ValueError("Multiple readings.")
                transcript = event["transcript"]
            elif finished:
                raise ValueError("Audio after final frame.")
            elif kind == "response.output_audio.done":
                finished = True
            else:
                audio.extend(base64.b64decode(event["delta"], validate=True))
                if len(audio) > MAX_AUDIO:
                    raise ValueError("Audio duration exceeded.")
        elif kind == "response.done":
            result = event["response"]
            if (
                not response_id
                or result["id"] != response_id
                or result["status"] != "completed"
                or len(result["output"]) != 1
                or not finished
                or not transcript
            ):
                raise ValueError("Incomplete voice.")
            message = result["output"][0]
            if (
                message["type"] != "message"
                or message["id"] != item
                or message["role"] != "assistant"
                or len(message["content"]) != 1
                or message["content"][0]["type"] not in ("output_audio", "audio")
                or message["content"][0]["transcript"] != transcript
            ):
                raise ValueError("Inconsistent voice.")
            return transcript, verify_voice(line, transcript, audio)
    raise ValueError("Missing final voice event.")


def transcription_upload(pcm):
    if not MIC_RATE // 2 <= len(pcm) <= MAX_MIC or len(pcm) % 2:
        raise ValueError("Invalid microphone length.")
    with BytesIO() as memory:
        with wave.open(memory, "wb") as writer:
            writer.setparams((1, 2, MIC_RATE, 0, "NONE", ""))
            writer.writeframes(pcm)
        clip = memory.getvalue()
    boundary = secrets.token_hex(24)
    header = (
        f'--{boundary}\r\nContent-Disposition: form-data; name="model"\r\n\r\ngpt-transcribe\r\n'
        f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="turn.wav"\r\n'
        "Content-Type: audio/wav\r\n\r\n"
    )
    return (
        header.encode() + clip + f"\r\n--{boundary}--\r\n".encode(),
        "multipart/form-data; boundary=" + boundary,
    )


def _credential():
    root = Path(__file__).resolve().parents[2]
    local_key = root / ".env.npc-voice.local"
    path = Path(os.environ.get("BLOCKIVERSE_VOICE_KEY_FILE", local_key))
    if not path.is_absolute() or not path.is_file() or path.stat().st_size > 4096:
        raise ValueError("Missing private key file.")
    resolved = path.resolve()
    if resolved.is_relative_to(root) and resolved != local_key:
        raise ValueError(
            "Use the dedicated NPC voice key file or a file outside the checkout."
        )
    if path == local_key and resolved != local_key:
        raise ValueError("The local NPC voice key file must not be redirected.")
    matches = re.findall(
        r"""(?m)^\s*OPENAI_API_KEY\s*=\s*["']?(sk-[A-Za-z0-9_-]{16,})["']?\s*$""",
        path.read_text(encoding="utf-8-sig"),
    )
    if len(matches) != 1:
        raise ValueError("Invalid private key file.")
    return matches[0]


class ProviderUnavailable(ValueError):
    def __init__(self, status):
        super().__init__("Provider unavailable.")
        self.status = status


class OpenAI:
    def __init__(self, project):
        verify_project(project)
        self._api = None
        self._lock = Lock()
        self._last = 0.0
        self._headers = {
            "Authorization": "Bearer " + _credential(),
            "OpenAI-Project": project,
        }

    @staticmethod
    def remaining(deadline, maximum):
        seconds = min(deadline - time.time(), maximum)
        if seconds <= 0:
            raise TimeoutError()
        return seconds

    def close(self):
        with self._lock:
            if self._api is not None:
                self._api.close()
                self._api = None

    def _post(self, endpoint, body, content_type, deadline):
        # Reuse one fully drained TLS connection. Never retry an ambiguous POST:
        # a single reservation entitles exactly one upstream request.
        with self._lock:
            timeout = self.remaining(deadline, 12)
            api, self._api = self._api, None
            try:
                if api and (not api.sock or time.monotonic() - self._last > 40 or
                            select.select([api.sock], [], [], 0)[0]):
                    api.close()
                    api = None
                if api is None:
                    api = HTTPSConnection(DOMAIN, timeout=timeout)
                else:
                    api.sock.settimeout(timeout)
                api.request("POST", endpoint, body, {**self._headers, "Content-Type": content_type})
                result = api.getresponse()
                if result.status != 200:
                    raise ProviderUnavailable(result.status)
                data = result.read(65537)
                if len(data) > 65536 or not result.isclosed() or result.length:
                    raise ValueError("Incomplete or oversized provider response.")
                parsed = decode(data)
                if not result.will_close and api.sock:
                    self._last = time.monotonic()
                    self._api, api = api, None
                return parsed
            finally:
                if api is not None:
                    api.close()

    def transcribe(self, pcm, deadline):
        body, kind = transcription_upload(pcm)
        reply = self._post("/v1/audio/transcriptions", body, kind, deadline)
        return reply["text"]

    def respond(self, body, deadline):
        if (
            len(body) > MAX_LUNA_BYTES
            or decode(body)["max_output_tokens"] > MAX_LUNA_TOKENS
        ):
            raise ValueError("Response request exceeds reservation.")
        return self._post("/v1/responses", body, "application/json", deadline)

    def speak(self, voice, delivery, line, deadline):
        from websockets.sync.client import connect

        request = voice_request(voice, delivery, line)
        quiet = logging.getLogger("blockiverse.dialogue.transport")
        quiet.disabled = True
        quiet.propagate = False
        end = min(deadline, time.time() + 24)
        with connect(
            f"wss://{DOMAIN}/v1/realtime?model={SPEAKER}",
            additional_headers=self._headers,
            open_timeout=self.remaining(end, 6),
            close_timeout=1,
            proxy=None,
            compression=None,
            max_size=1500000,
            max_queue=8,
            logger=quiet,
        ) as sock:
            hello = decode(sock.recv(timeout=self.remaining(end, 6)))
            if hello["type"] != "session.created":
                raise ValueError("Unexpected realtime session.")
            sock.send(request)
            events = (
                decode(sock.recv(timeout=self.remaining(end, 12))) for _ in range(1600)
            )
            return receive_audio(events, line)
