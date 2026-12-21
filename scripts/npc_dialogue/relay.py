"""Supervised private Quest relay on a development PC. See README before use."""

import base64
import os
import re
import sqlite3
import ssl
import time
from hashlib import sha256
from ipaddress import IPv4Address, IPv4Network
from pathlib import Path
from threading import Lock
from wsgiref.simple_server import WSGIRequestHandler, WSGIServer, make_server

from conversation import (
    ACCOUNTS,
    LINE,
    PEOPLE,
    UNSAFE_LINE,
    choice,
    mentioned,
    output,
    proposal,
    query_data,
    request,
    structure,
)
from provider import OpenAI, decode, encode, verify_voice
from spending import Unfunded, configured_ledger

# The original one-sentence story route remains a text-only smoke test. It
# shares the real allowance and throttle with microphone requests.
MOODS = ("warm", "thoughtful", "amused")
OUTPUT = structure({"line": {"type": "string"}, "emotion": choice(MOODS)})
ROUTES = {"/v1/story": 80, "/v1/talk": 524288, "/v1/status": 2}


def request_body(character):
    bio = PEOPLE[character]
    facts = {k: bio[k] for k in ("name", "role", "location", "bio", "wish")}
    body = encode(
        {
            "model": "gpt-6-luna",
            "store": False,
            "reasoning": {"effort": "none"},
            "instructions": (
                "Speak in first person as the fictional adult resident in the record. "
                "Tell one short, family-friendly memory of daily work in the village. "
                "Use only supplied facts. No new characters, romance, quests, rewards, "
                "instructions, personal questions, claims about the player, links or markup. "
                "One English sentence, maximum 124 characters. Use letters, spaces and ordinary punctuation."
            ),
            "input": encode(facts).decode(),
            "max_output_tokens": 96,
            "text": {
                "format": {
                    "type": "json_schema",
                    "name": "story",
                    "strict": True,
                    "schema": OUTPUT,
                }
            },
        }
    )
    if len(body) > 4096:
        raise ValueError("Story request is outside the budget.")
    return body


def plain_reply(response):
    value = output(response)
    if (
        not isinstance(value, dict)
        or value.keys() != {"line", "emotion"}
        or value["emotion"] not in MOODS
    ):
        raise ValueError("Invalid story.")
    line = value["line"]
    if (
        not isinstance(line, str)
        or len(line) > 124
        or not LINE.fullmatch(line)
        or UNSAFE_LINE.search(line)
        or mentioned(line)
    ):
        raise ValueError("Invalid line.")
    return value


def route(local_voice, local_input):
    if local_input:
        if local_voice is None or not callable(
            getattr(local_voice, "transcribe", None)
        ):
            raise ValueError("Local input requires the complete offline cast.")
        return "local_audio"
    return "turn" if local_voice is None else "local_voice"


class EchoDetected(Exception):
    """Uncharged loopback of a recent reply. Discard, then rearm locally."""


def word_ends(line, cues):
    # The local synthesizer marks spaces and punctuation with rest poses. Only
    # retain offsets when they map one-to-one to the words the game approved.
    if not cues:
        return ()
    spans = list(re.finditer(r"[1-8]+", cues))
    words = list(re.finditer(r"\w+(?:['’]\w+)*", line))
    if len(spans) != len(words):
        return ()
    return tuple((span.end() * 10, word.end()) for span, word in zip(spans, words))


def heard_prefix(last, milliseconds):
    if not milliseconds or len(last) < 5:
        return ""
    stop = max((offset for end, offset in last[4] if end <= milliseconds), default=0)
    return last[1][:stop]


def converse(identity, data, ledger, provider, local_voice=None, *, local_input=False, review=None, history=None, captions=False):
    started = time.monotonic()
    character, context, pcm = data
    context = dict(context)
    played = context.pop("heardMs", 0)
    mode = route(local_voice, local_input)
    if local_input:
        # An accidental noise, uncertain local recognition or invalid message must
        # never consume a live call. Only validated speech reaches the reservation.
        if ledger.availability(mode, identity) != "ready":
            raise Unfunded()
        heard = local_voice.transcribe(pcm, time.time() + 10)
        if history:
            last = history[-1]
            if last[0] != character or started - last[2] > 120:
                history.clear()
            elif context.get("interrupted"):
                echo = re.findall(r"\w+", last[1].casefold())
                candidate = re.findall(r"\w+", heard.casefold())
                if len(candidate) >= 3 and any(
                    echo[i:i + len(candidate)] == candidate for i in range(len(echo))
                ):
                    raise EchoDetected()
                # An answer still in flight, or without reliable timing, has no
                # audible prefix. Never carry the unplayed suffix into a later turn.
                history[-1] = (character, heard_prefix(last, played), last[2], last[3])
            elif last[1] != context.get("lastReply"):
                history.clear()
            if history:
                context = dict(context, recent=[[h[3], h[1]] for h in history])
        body = request(character, context, heard, fast=True)
        deadline = ledger.reserve(mode, identity)
    else:
        deadline = ledger.reserve(mode, identity)
        heard = provider.transcribe(pcm, deadline)
        body = request(character, context, heard)
    recognized = time.monotonic()
    result = proposal(provider.respond(body, deadline), context, heard, character)
    generated = time.monotonic()
    # Older clients require an exact field set. Only an opted-in headset receives
    # the player's recognized words for display. A known account remains an ID lookup.
    if captions:
        result = dict(result, heard=heard)
    if "about" in result:
        if review:
            review(character, heard, ACCOUNTS[character][result["about"]][0], "none",
                   [round(1000 * (recognized - started)), round(1000 * (generated - recognized)), 0])
        return result
    # The operator selects the voice path at startup. The headset cannot
    # switch it. Never retry an unverified local reading via a paid service.
    cues = None
    if local_voice is None:
        bio = PEOPLE[character]
        delivery = bio["delivery"] + " The emotional tone is " + result["emotion"] + "."
        transcript, audio = provider.speak(
            bio["voice"], delivery, result["line"], deadline
        )
    else:
        reading = local_voice(character, result["emotion"], result["line"], deadline)
        if len(reading) == 3:
            transcript, audio, cues = reading
        else:
            transcript, audio = reading
    verify_voice(result["line"], transcript, audio)
    if cues is not None:
        if len(cues) != (len(audio) + 479) // 480 or not re.fullmatch("[0-8]+", cues):
            raise ValueError("Invalid mouth cue track.")
        # Only the local renderer may contribute timing. No model-selected
        # expressions or arbitrary animation instructions enter the channel.
        result["mouth"] = cues
    if history is not None:
        history.append((character, result["line"], time.monotonic(), heard, word_ends(result["line"], cues)))
        del history[:-3]
    if review:
        review(character, heard, result["line"], result["memoryKind"],
               [round(1000 * t) for t in (recognized - started, generated - recognized, time.monotonic() - generated)])
    return {
        **result,
        "character": character,
        "transcript": transcript,
        "audio": base64.b64encode(audio).decode("ascii"),
    }


def application(ledger, invites, provider, *, local_voice=None, local_input=False):
    mode = route(local_voice, local_input)
    if not invites or any(not re.fullmatch("[a-f0-9]{64}", entry) for entry in invites):
        raise ValueError("Supply hashed invites only.")

    # Keep turns serial even if a threaded WSGI server is used. A completed
    # response releases the voice immediately, without a wall-clock throttle.
    in_turn = Lock()

    def handle(env, start):
        def finish(status, data=None, next_state=None):
            payload = encode(data) if data else b""
            extra = (
                [("X-Blockiverse-Next", next_state)]
                if next_state in ("ready", "spent")
                else []
            )
            start(
                status,
                [
                    ("Content-Type", "application/json"),
                    ("Content-Length", str(len(payload))),
                    ("Cache-Control", "no-store"),
                    *extra,
                ],
            )
            return [payload]

        path = env.get("PATH_INFO", "")
        if (
            env.get("REQUEST_METHOD") != "POST"
            or path not in ROUTES
            or env.get("QUERY_STRING")
        ):
            return finish("404 Not Found")
        match = re.fullmatch(
            r"Bearer (bv_[a-zA-Z0-9_-]{32,64})", env.get("HTTP_AUTHORIZATION", "")
        )
        identity = sha256(match[1].encode()).hexdigest() if match else None
        if not identity or identity not in invites:
            return finish("403 Forbidden")
        length = env.get("CONTENT_LENGTH", "")
        if (
            env.get("CONTENT_TYPE") != "application/json"
            or not re.fullmatch(r"[0-9]{1,6}", length)
            or not 1 <= int(length) <= ROUTES[path]
            or env.get("HTTP_TRANSFER_ENCODING")
            or env.get("HTTP_CONTENT_ENCODING")
        ):
            return finish("400 Bad Request")
        try:
            raw = env["wsgi.input"].read(int(length))
            if len(raw) != int(length):
                return finish("400 Bad Request")
            query = decode(raw)
            if path == "/v1/status":
                if query != {}:
                    return finish("400 Bad Request")
            elif path == "/v1/talk":
                # Bind consent to the selected audio route even across a PC
                # restart. An old local-only client must not send cloud audio.
                if env.get("HTTP_X_BLOCKIVERSE_ROUTE", "turn") != mode:
                    return finish("409 Conflict")
                data = query_data(query)
            else:
                if (
                    not isinstance(query, dict)
                    or query.keys() != {"character"}
                    or not isinstance(query["character"], str)
                    or query["character"] not in PEOPLE
                ):
                    return finish("400 Bad Request")
                body = request_body(query["character"])
        except (ValueError, TypeError, RecursionError, OSError):
            return finish("400 Bad Request")

        try:
            if path == "/v1/status":
                return finish(
                    "200 OK",
                    {"mode": mode, "state": ledger.availability(mode, identity)},
                )
            if not in_turn.acquire(blocking=False):
                return finish("409 Conflict")
            try:
                if path == "/v1/talk":
                    reply = converse(
                        identity,
                        data,
                        ledger,
                        provider,
                        local_voice,
                        local_input=local_input,
                        review=env.get("blockiverse.review"),
                        history=env.get("blockiverse.history"),
                    captions=env.get("HTTP_X_BLOCKIVERSE_CAPTIONS") == "player",
                    )
                    return finish("200 OK", reply, ledger.availability(mode, identity))
                deadline = ledger.reserve("story", identity)
                return finish("200 OK", plain_reply(provider.respond(body, deadline)))
            finally:
                in_turn.release()
        except EchoDetected:
            return finish("204 No Content")
        except Unfunded:
            return finish("429 Too Many Requests")
        except Exception:  # noqa: BLE001 - untrusted transport exceptions can contain private content.
            # Provider errors can include user content. No exception logging.
            return finish("503 Service Unavailable")

    return handle


class QuietHandler(WSGIRequestHandler):
    def log_message(self, *args):
        pass

    def get_stderr(self):
        # Also suppress wsgiref's unexpected-error tracebacks.
        from io import StringIO

        return StringIO()


PRIVATE_NETWORKS = tuple(
    IPv4Network(net)
    for net in ("10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.0/8")
)


class PrivateServer(WSGIServer):
    # One supervised tester at a time. Bound both the handshake and request
    # reads. Don't wrap the listening socket, where a stalled handshake could
    # hold up every subsequent connection indefinitely.
    context = None

    def get_request(self):
        sock, peer = super().get_request()
        sock.settimeout(6)
        if self.context is None:
            return sock, peer
        try:
            return self.context.wrap_socket(sock, server_side=True), peer
        except Exception:
            sock.close()
            raise

    def handle_error(self, request, client_address):
        # Interruption, invalid input or disconnect. No addresses or traces.
        pass


def listener(app, settings, port=8746):
    address = settings.get("BLOCKIVERSE_STORY_BIND", "127.0.0.1")
    if not any(IPv4Address(address) in network for network in PRIVATE_NETWORKS):
        raise ValueError("Use one local network interface.")
    chain = settings.get("BLOCKIVERSE_STORY_CERT")
    key = settings.get("BLOCKIVERSE_STORY_TLS_KEY")
    context = None
    # TLS is mandatory on every non-loopback listener. No wildcard bind,
    # upgrade negotiation, plaintext fallback, or client certificate override.
    if chain is not None or key is not None or address != "127.0.0.1":
        for file in (chain, key):
            if not file or not Path(file).is_absolute():
                raise ValueError("Expected absolute TLS paths.")
            if Path(file).resolve().is_relative_to(Path(__file__).resolve().parents[2]):
                raise ValueError("Keep test credentials outside the project.")
        context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        context.minimum_version = ssl.TLSVersion.TLSv1_2
        context.load_cert_chain(chain, key, password=lambda: b"")
    server = make_server(
        address, port, app, server_class=PrivateServer, handler_class=QuietHandler
    )
    server.context = context
    return server


def main():
    try:
        ledger = configured_ledger()
        allow = set(os.environ["BLOCKIVERSE_STORY_INVITE_HASHES"].split(","))
        if not ledger.balance():
            raise Unfunded()
        local_voice = None
        if "BLOCKIVERSE_LOCAL_CAST" in os.environ:
            from local_cast import LocalCast

            local_voice = LocalCast(Path(os.environ["BLOCKIVERSE_LOCAL_CAST"]))
        app = application(
            ledger,
            allow,
            OpenAI(ledger.project),
            local_voice=local_voice,
            local_input=os.environ.get("BLOCKIVERSE_LOCAL_INPUT") == "1",
        )
        server = listener(app, os.environ)
    except (KeyError, OSError, ValueError, Unfunded, sqlite3.Error):
        raise SystemExit(
            "Check the private project, active credit ledger and invite configuration."
        ) from None
    with server:
        server.serve_forever()


if __name__ == "__main__":
    main()
