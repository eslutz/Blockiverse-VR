"""Run the isolated Journal PlayMode probe. Offline unless --live-nell is explicit.

A one-use server accepts exclusively a fixed synthesized question. No PC
microphone, real profile, account identity or headset invitation is used.
"""

import argparse
import hashlib
import os
import secrets
import shutil
import ssl
import subprocess
import sys
import tempfile
import threading
import time
import xml.etree.ElementTree as ET
from contextlib import contextmanager
from pathlib import Path

import pilot
import provider
import relay
import spending
from cast_scenes import SCENES

QUESTION = "Nell, please remember that I like gardening. What do you do at the camp?"


def synthetic_question(cast, line=QUESTION):
    import local_cast
    import numpy as np
    import workshop
    from scipy.signal import resample_poly

    pcm = workshop.pcm(
        {"key": "conversation", "kind": "Ben", "tone": "warm", "text": line},
        cast.voice,
    )
    data = resample_poly(local_cast.samples(pcm), 2, 3)
    question = (data * 32767).round().astype("<i2").tobytes()
    text = cast.transcribe(question, time.time() + 30)
    if provider.transcript_tokens(text) != provider.transcript_tokens(line):
        raise ValueError("Synthetic audio failed independent verification.")
    if np.max(np.abs(data)) > 0.95:
        raise ValueError("Invalid peak.")
    return question


class CastFixture:
    """Synthetic local performances only. This fixture has no provider or ledger."""

    def availability(self, kind, identity):
        if kind != "local_audio":
            raise spending.Unfunded()
        return "ready"

    def reserve(self, kind, identity):
        self.availability(kind, identity)
        return time.time() + 60


class Probe:
    """Record stages and counters only. The cloud test has no fallback or retries."""

    def __init__(self, question, remote=None, *, roster=False):
        if roster and remote is not None:
            raise ValueError("Roster test cannot contact a provider.")
        self.roster = roster
        self.checked = set()
        self.actor = "nell_alder"
        self.question = question
        self.remote = remote
        self.stage = "preflight"
        self.turns = 0
        self.recall = False
        self.responses = 0
        self.calls = 0

    def call(self, function, *args):
        self.calls += 1
        try:
            return function(*args)
        except Exception as exc:
            # Never include messages, payloads, credentials or remote error text.
            code = getattr(exc, "status", None)
            print(
                "Stopped at",
                self.stage,
                type(exc).__name__,
                code if isinstance(code, int) else "",
                flush=True,
            )
            raise

    def transcribe(self, pcm, deadline):
        if self.remote is None or self.calls != 0 or pcm != self.question:
            raise ValueError("Expected the single known test clip.")
        self.stage = "recognition"
        heard = self.call(self.remote.transcribe, pcm, deadline)
        if "gardening" not in heard.lower():
            raise ValueError("Incorrect speech recognition.")
        print("Cloud recognition preserved the fictional hobby.", flush=True)
        self.stage = "prompt"
        return heard

    def respond(self, body, deadline):
        self.stage = "observations"
        observation = provider.decode(provider.decode(body)["input"])
        context = observation["observations"]
        bio = relay.PEOPLE[self.actor]
        if not context["remember"] or any(
            observation["resident"][k] != bio[k]
            for k in (
                "name",
                "bio",
                "personality",
                "role",
                "delivery",
                "wish",
                "quote",
                "schedule",
            )
        ):
            raise ValueError("The active resident's record did not reach the prompt.")
        if (
            len(observation["resident"]["permanent_connections"])
            != len(relay.PEOPLE) - 1
        ):
            raise ValueError("Incomplete resident connections.")
        if self.roster:
            if self.actor in self.checked or context["memories"] != [
                {"kind": "topic", "value": bio["name"].split()[0]}
            ]:
                raise ValueError("Unexpected speaker or memory page.")
            self.checked.add(self.actor)
        elif self.turns == 0 and context["memories"]:
            raise ValueError("Expected a fresh test profile.")
        elif self.turns in (1, 2):
            expected = SCENES[self.actor][0][1] if self.turns == 1 else ""
            if context.get("lastReply", "") != expected:
                raise ValueError(
                    "Follow-up context missing or leaked into a new visit."
                )
            self.recall = context["memories"] == [
                {"kind": "interest", "value": "gardening"}
            ]
            if not self.recall:
                raise ValueError("No persistent note.")
        self.turns += 1
        if self.remote is not None:
            if self.calls != 1 or self.turns != 1:
                raise ValueError("Only one cloud turn.")
            self.stage = "structured response"
            answer = self.call(self.remote.respond, body, deadline)
            self.stage = "proposal validation"
            return answer
        # In rehearsals only the text proposal is fixed. Actual local ASR,
        # performance, independent transcription, HTTPS and Unity playback run.
        tone, line = SCENES[self.actor][0 if self.roster else (self.turns - 1) % 2]
        value = {
            "line": line,
            "about": "none",
            "intent": "neutral",
            "certainty": "clear",
            "emotion": tone,
            "gesture": "nod",
            "memoryKind": "interest",
            "memoryValue": "gardening",
        }
        self.stage = "offline speech and verification"
        return {
            "status": "completed",
            "output": [
                {
                    "type": "message",
                    "content": [
                        {"type": "output_text", "text": provider.encode(value).decode()}
                    ],
                }
            ],
        }

    def speak(self, voice, delivery, line, deadline):
        if self.remote is None or self.calls != 2:
            raise ValueError("Synthesis was not requested.")
        self.stage = "speech and transcript validation"
        return self.call(self.remote.speak, voice, delivery, line, deadline)

    def guard(self, app, live):
        def handler(env, start):
            if env["PATH_INFO"] == "/v1/status":
                return app(env, start)
            if (
                env["PATH_INFO"] != "/v1/talk"
                or self.responses >= (len(SCENES) if self.roster else 1 if live else 3)
                or int(env.get("CONTENT_LENGTH") or "0") > relay.ROUTES["/v1/talk"]
            ):
                start("403 Forbidden", [])
                return [b""]
            from io import BytesIO

            raw = env["wsgi.input"].read(int(env["CONTENT_LENGTH"]))
            character, context, pcm = relay.query_data(provider.decode(raw))
            if (
                (not self.roster and character != "nell_alder")
                or pcm != self.question
                or (live and context["memories"])
            ):
                self.stage = "synthetic fixture mismatch"
                start("403 Forbidden", [])
                return [b""]
            env["wsgi.input"] = BytesIO(raw)
            self.actor = character
            self.stage = "reservation"
            self.responses += 1
            reply = app(env, start)
            if reply and reply[0]:
                result = provider.decode(reply[0])
                if "audio" in result:
                    if self.remote is None:
                        cues = result.get("mouth", "")
                        if (
                            not cues
                            or not set(cues) <= set("012345678")
                            or not set(cues).intersection("4567")
                        ):
                            raise ValueError("Missing timing for the local voice.")
                    self.stage = "Unity playback"
                    print(
                        "Verified reply. Hobby proposed",
                        result["memoryValue"].lower() == "gardening",
                        flush=True,
                    )
            return reply

        return handler


@contextmanager
def temporary_fixture(checkout):
    """Install only the offline probe in an isolated, idle desktop copy."""
    source = pilot.PROJECT / "scripts/unity/review/BlockiverseVoicePilotTests.cs"
    dest = checkout / "Assets/Blockiverse/Tests/PlayMode" / source.name
    meta = dest.with_suffix(".cs.meta")
    lock = checkout / "Temp/UnityLockfile"
    if (
        checkout == pilot.PROJECT
        or not dest.parent.resolve(strict=True).is_relative_to(checkout)
        or dest.parent.samefile(pilot.PROJECT / "Assets/Blockiverse/Tests/PlayMode")
        or not (checkout / "scripts/unity/run-tests.sh").is_file()
        or lock.exists()
        or dest.is_symlink()
        or meta.is_symlink()
    ):
        raise ValueError("Use a closed, independent desktop project copy.")
    if dest.exists():
        if dest.read_bytes() != source.read_bytes():
            raise ValueError("A different probe is already installed.")
        yield
        return
    if meta.exists():
        raise ValueError("Unexpected fixture metadata in the test copy.")
    data = source.read_bytes()
    with dest.open("xb") as handle:
        handle.write(data)
    try:
        yield
    finally:
        if (
            not lock.exists()
            and dest.is_file()
            and not dest.is_symlink()
            and dest.read_bytes() == data
        ):
            dest.unlink()
            if meta.is_file() and not meta.is_symlink():
                meta.unlink()


def offline_listener(folder):
    """Use a disposable loopback pin without opening the operator's enrolled profile."""
    openssl = os.environ.get("BLOCKIVERSE_TEST_OPENSSL") or shutil.which("openssl")
    if not openssl:
        raise ValueError("Set BLOCKIVERSE_TEST_OPENSSL for the offline TLS fixture.")
    chain, key = folder / "relay.pem", folder / "relay-key.pem"
    subprocess.run(
        [openssl, "req", "-x509", "-nodes", "-newkey", "rsa:2048", "-days", "1",
         "-subj", "/CN=localhost", "-addext", "subjectAltName=IP:127.0.0.1",
         "-keyout", str(key), "-out", str(chain)],
        check=True, capture_output=True, timeout=30,
    )
    der = ssl.PEM_cert_to_DER_cert(chain.read_text(encoding="ascii"))
    return pilot.settings(folder), hashlib.sha256(der).hexdigest()


def run(case, checkout, tag, cast_root=None):
    if not tag.isalnum() or len(tag) > 48:
        raise ValueError("Use an alphanumeric test identifier.")
    source = pilot.PROJECT / "scripts/unity/review/BlockiverseVoicePilotTests.cs"
    dest = checkout / "Assets/Blockiverse/Tests/PlayMode" / source.name
    if (
        checkout == pilot.PROJECT
        or not dest.is_file()
        or dest.read_bytes() != source.read_bytes()
    ):
        raise ValueError(
            "Install the current optional fixture in an isolated desktop copy."
        )
    if (checkout / "Temp/UnityLockfile").exists():
        raise ValueError("Close the isolated test editor.")
    folder = pilot.home()
    live = case == "live-nell"
    cast = pilot.load_cast(cast_root)
    question = synthetic_question(
        cast,
        "Please remember that I like gardening. What do you do here?"
        if case == "cast"
        else QUESTION,
    )
    reports = pilot.PROJECT / "TestResults/Unity/NpcVoicePilot"
    reports.mkdir(parents=True, exist_ok=True)
    log = reports / (tag + ".log")
    xml = checkout / "TestResults/Unity" / (tag + ".xml")
    if xml.exists() or log.exists():
        raise ValueError("Select a new run identifier.")
    with tempfile.TemporaryDirectory(prefix="blockiverse-voice-") as tmp:
        root = Path(tmp)
        if live:
            settings, fingerprint = pilot.settings(folder), pilot.config(folder)["certificateSha256"]
        else:
            settings, fingerprint = offline_listener(root)
        if live:
            os.environ.pop("BLOCKIVERSE_VOICE_KEY_FILE", None)
            sys.path.insert(0, str(folder / "dependencies"))
            import websockets.sync.client  # noqa: F401

            ledger, _ = pilot.load_ledger(folder)
            if (
                not ledger.unused_for_probe()
                or ledger.balance() < spending.COST["turn"]
            ):
                raise ValueError("The one-time live check is unavailable.")
            adapter = Probe(question, provider.OpenAI(ledger.project))
        elif case == "cast":
            adapter = Probe(question, roster=True)
            ledger = CastFixture()
        else:
            now = int(time.time())

            def clock():
                return int(time.time())

            adapter = Probe(question)
            ledger = spending.Ledger(root / "offline.db", "proj_fixture", clock)
            spending.open_period(
                ledger.path, ledger.project, now + 3600, 10, True, now=now
            )
            if case == "spent":
                while ledger.balance() >= spending.COST["authored"]:
                    ledger.reserve("authored")
                while ledger.balance() >= spending.COST["story"]:
                    ledger.reserve("story", "a" * 64)

        token = "bv_" + secrets.token_urlsafe(32)
        identity = hashlib.sha256(token.encode()).hexdigest()
        app = relay.application(
            ledger,
            {identity},
            adapter,
            local_voice=None if live else cast,
            local_input=not live,
        )
        with relay.listener(
            adapter.guard(app, live), settings, 0
        ) as server:
            port = server.server_port
            pin = fingerprint if case != "untrusted" else "0" * 64
            (root / "probe.json").write_bytes(
                provider.encode(
                    {
                        "endpoint": f"https://127.0.0.1:{port}/v1/talk",
                        "invite": token,
                        "certificateSha256": pin,
                    }
                )
            )
            (root / "case.txt").write_text(case, encoding="ascii")
            (root / "question.pcm").write_bytes(question)
            (root / "fixture.sha256").write_text(
                hashlib.sha256(question).hexdigest(), encoding="ascii"
            )
            thread = threading.Thread(target=server.serve_forever, daemon=True)
            thread.start()
            try:
                env = dict(
                    os.environ,
                    BLOCKIVERSE_SYNTHETIC_PROBE=str(root),
                    BLOCKIVERSE_JOURNAL_PREVIEWS="1",
                )
                env.pop("OPENAI_API_KEY", None)
                with log.open("xb") as target:
                    code = subprocess.run(
                        [
                            os.environ.get(
                                "BLOCKIVERSE_BASH", "C:/Program Files/Git/bin/bash.exe"
                            ),
                            "scripts/unity/run-tests.sh",
                            "--platform",
                            "PlayMode",
                            "--results-name",
                            tag,
                            "--filter",
                            "BlockiverseVoicePilotTests",
                        ],
                        cwd=checkout,
                        stdout=target,
                        stderr=subprocess.STDOUT,
                        env=env,
                        check=False,
                    ).returncode
            finally:
                server.shutdown()
                thread.join()
            print(
                "Case",
                case,
                "stage",
                adapter.stage,
                "turns",
                adapter.turns,
                "observed recall",
                adapter.recall,
                "upstream calls attempted",
                adapter.calls,
            )
            report = ET.parse(xml).getroot() if xml.exists() else None
            if (
                code
                or report is None
                or report.get("passed") != "1"
                or report.get("failed") != "0"
            ):
                raise SystemExit(
                    "PlayMode did not pass. Inspect the local Unity test report."
                )
            expected = {
                "live-nell": 1,
                "rehearsal": 3,
                "spent": 0,
                "untrusted": 0,
                "cast": len(SCENES),
            }[case]
            if (
                adapter.turns != expected
                or adapter.calls != (3 if live else 0)
                or (case == "rehearsal" and not adapter.recall)
                or (case == "cast" and adapter.checked != set(relay.PEOPLE))
            ):
                raise SystemExit("Incomplete synthetic exchange.")
            print("PASS", case, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--checkout", type=Path, required=True)
    parser.add_argument("--tag", required=True)
    parser.add_argument("--cast-root", type=Path, help="Use the staged local speech workshop for an offline test.")
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument(
        "--offline",
        choices=("rehearsal", "spent", "untrusted", "cast"),
        default="rehearsal",
    )
    parser.add_argument(
        "--stage-offline",
        action="store_true",
        help="Temporarily install the editor fixture for a no-provider rehearsal.",
    )
    modes.add_argument("--live-nell", action="store_true")
    args = parser.parse_args()
    if args.cast_root and args.live_nell:
        parser.error("--cast-root is only for offline checks.")
    checkout = args.checkout.resolve(strict=True)
    if args.stage_offline:
        if args.live_nell:
            parser.error("Temporary staging is only for offline simulator checks.")
        with temporary_fixture(checkout):
            run(args.offline, checkout, args.tag, args.cast_root)
    else:
        run("live-nell" if args.live_nell else args.offline, checkout, args.tag, args.cast_root)
