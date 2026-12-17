"""Operate the provisioned USB pilot. Never create or reset credit."""

import argparse
import hashlib
import hmac
import json
import os
import re
import shutil
import sqlite3
import ssl
import subprocess
import sys
import threading
import time
from contextlib import closing, contextmanager
from datetime import UTC, datetime
from http.client import HTTPSConnection
from pathlib import Path

import provider
import relay
import spending

PROJECT = Path(__file__).resolve().parents[2]
ALPHA_VERIFIER = "c6555c001a1c80752e751312dba0c1661c6ebf7a683d04a6526655d7c3e1a017"
PORT = 8746
ADDRESS = "127.0.0.1"
PACKAGE = "dev.ericslutz.blockiversevr"
APK = PROJECT / "Builds/LivingWorld/LivingWorld-usb-private.apk"
SIDE_PACKAGE = PACKAGE + ".voicepilot"
SIDE_APK = APK.with_name("LivingWorld-usb-side-private.apk")
ALPHA_INVITE = f"/sdcard/Android/data/{PACKAGE}/files/.npc-alpha.json"
MODES = ("local_audio", "turn", "local_voice")


class PilotError(Exception):
    """Only fixed operator-facing messages, without private parameters."""


def home():
    return Path(os.environ["LOCALAPPDATA"]) / "BlockiverseVR/NpcVoicePilot"


def load_ledger(folder):
    path = folder / "pilot.sqlite3"
    with closing(sqlite3.connect(path.as_uri() + "?mode=ro", uri=True)) as db:
        row = db.execute(
            "SELECT project,expires FROM periods ORDER BY expires DESC LIMIT 1"
        ).fetchone()
        if not row:
            raise PilotError(
                "No active credit period. Verify funding before activation."
            )
    return spending.Ledger(path, row[0]), datetime.fromtimestamp(row[1], UTC)


def config(folder):
    raw = (folder / "story-invite.json").read_bytes()
    if not 1 <= len(raw) <= 1024:
        raise PilotError("Invalid local invite.")
    invitation = provider.decode(raw.decode("utf-8-sig"))
    cert = ssl.PEM_cert_to_DER_cert((folder / "relay.pem").read_text("ascii"))
    pin = hashlib.sha256(cert).hexdigest()
    if (
        set(invitation) != {"endpoint", "invite", "certificateSha256"}
        or invitation["endpoint"] != f"https://{ADDRESS}:{PORT}/v1/talk"
        or invitation["certificateSha256"] != pin
        or not re.fullmatch("bv_[A-Za-z0-9_-]{32,64}", invitation["invite"])
    ):
        raise PilotError("The USB invite and PC certificate do not match.")
    return invitation


def settings(folder):
    return {
        "BLOCKIVERSE_STORY_BIND": ADDRESS,
        "BLOCKIVERSE_STORY_CERT": str(folder / "relay.pem"),
        "BLOCKIVERSE_STORY_TLS_KEY": str(folder / "relay-key.pem"),
    }


_dlls = []


def _enable_cuda(folder):
    # Keep the pinned dependencies local to this process, not system PATH.
    if os.name != "nt" or not (folder / "onnxruntime").is_dir():
        return False
    paths = sorted((folder / "nvidia").glob("*/bin"))
    if not any((p / "cublas64_12.dll").is_file() for p in paths):
        return False
    _dlls.extend(os.add_dll_directory(str(p)) for p in paths)
    os.environ["PATH"] = os.pathsep.join([*map(str, paths), os.environ.get("PATH", "")])
    sys.path.insert(0, str(folder))
    import onnxruntime as ort
    ort.preload_dlls(directory="")
    import ctranslate2
    return (ctranslate2.get_cuda_device_count() > 0 and
            "CUDAExecutionProvider" in ort.get_available_providers())


def load_cast():
    root = PROJECT / ".tmp/voice-workshop"
    if not (root / "check/model.bin").is_file():
        raise PilotError("The offline cast and recognizer are missing from this PC.")
    sys.path[:0] = [str(root / "lib"), str(root / "check/lib")]
    os.environ.update(
        HF_HUB_OFFLINE="1",
        TOKENIZERS_PARALLELISM="false",
        OMP_NUM_THREADS="4",
        OPENBLAS_NUM_THREADS="1",
        ONNX_PROVIDER="CPUExecutionProvider",  # Base tokenizer session, replaced by the split network.
    )
    from local_cast import LocalCast

    if os.environ.get("BLOCKIVERSE_SPEECH_CPU") != "1":
        try:
            if _enable_cuda(home() / "gpu12"):
                cast = LocalCast(root, gpu=True)
                # The first real kernels, not library discovery, reveal an incompatible driver.
                cast("nell_alder", "warm", "Good morning.", time.time() + 30)
                return cast
        except (ImportError, OSError, RuntimeError, ValueError, AttributeError):
            print("GPU speech unavailable. Using local CPU speech.", flush=True)
    return LocalCast(root)


def check_pc(folder, invitation):
    tls = ssl.create_default_context(cafile=str(folder / "relay.pem"))
    with closing(HTTPSConnection(ADDRESS, PORT, context=tls, timeout=4)) as pc:
        pc.connect()
        actual = hashlib.sha256(pc.sock.getpeercert(True)).hexdigest()
        if actual != invitation["certificateSha256"]:
            raise PilotError(
                "The active relay did not present the provisioned certificate."
            )
        pc.request(
            "POST",
            "/v1/status",
            b"{}",
            {
                "Content-Type": "application/json",
                "Authorization": "Bearer " + invitation["invite"],
            },
        )
        reply = pc.getresponse()
        if reply.status != 200:
            raise PilotError(
                "The active relay rejected the status check. Restart the owner relay."
            )
        state = provider.decode(reply.read(257))
        if state["state"] not in ("ready", "spent") or state["mode"] not in MODES:
            raise PilotError("Invalid response from the pilot PC.")
        return state


def alpha_ticket(invitation):
    # Independent, revocable USB capability. The private development bearer
    # and provider credentials never go to the Alpha package.
    digest = hmac.digest(invitation["invite"].encode("ascii"),
                         b"blockiverse/alpha/owner/v1", "sha256")
    return dict(invitation, invite="bv_" + digest.hex())


def alpha_verifier(ticket):
    return hashlib.sha256((ticket["invite"] + ":" + ticket["certificateSha256"]).encode("ascii")).hexdigest()


def device_digest(ticket, serial):
    # Never retain a headset serial or the bearer in the route marker.
    return hmac.digest(ticket["invite"].encode("ascii"), serial.encode("ascii"), "sha256").hex()


def route_binding(ticket, serial, payload):
    return device_digest(ticket, serial) + " " + hashlib.sha256(payload).hexdigest()


def restore_route(marker, ticket, port, checksum):
    if not marker.is_file():
        return
    binding = marker.read_text("ascii")
    if not re.fullmatch(r"[0-9a-f]{64} [0-9a-f]{64}", binding):
        return
    expected, digest = binding.split()
    tool = adb_path(None)
    serial = android(tool, "-d", "get-serialno", timeout=4)
    if not re.fullmatch("[A-Za-z0-9_-]+", serial) or not hmac.compare_digest(
        expected, device_digest(ticket, serial)
    ):
        return

    def usb(*args):
        return android(tool, "-s", serial, *args, timeout=4)

    local = f"tcp:{port}"
    if any(row.split()[-2:-1] == [local] for row in usb("reverse", "--list").splitlines()):
        return  # Already restored or owned by another service. Never rebind.
    if usb("shell", "am", "get-current-user") != "0":
        return
    if usb("shell", *checksum).split()[:1] != [digest]:
        return
    if marker.read_text("ascii") == binding:
        usb("reverse", "--no-rebind", local, local)


@contextmanager
def maintain_route(marker, ticket, port, checksum):
    # A Unity or Developer Hub restart can erase adb reverse during a visit.
    # Watch only for the lifetime of the owner relay, outside the speech loop.
    stopped = threading.Event()

    def watch():
        while not stopped.wait(8):
            try:
                restore_route(marker, ticket, port, checksum)
            except (OSError, UnicodeError, subprocess.TimeoutExpired, PilotError):
                pass  # Cable disconnected or owner disabled access.

    thread = threading.Thread(target=watch, name="Quest USB route", daemon=True)
    thread.start()
    try:
        yield
    finally:
        stopped.set()
        thread.join(timeout=1)


def alpha_access(app, folder, invitation):
    ticket = alpha_ticket(invitation)
    expected = "Bearer " + ticket["invite"]

    # Only the opted-in Alpha owner gets short-term context. Never replay review files.
    history = []

    def authorize(env, start_response):
        auth = env.get("HTTP_AUTHORIZATION", "")
        if auth.isascii() and hmac.compare_digest(auth, expected):
            if (folder / "alpha.active").is_file():
                if env.get("PATH_INFO") == "/v1/status":
                    history.clear()
                if env.get("HTTP_X_BLOCKIVERSE_ROUTE") == "local_audio":
                    env = dict(env, **{"blockiverse.history": history})
                if (folder / "review.enabled").is_file() and env.get("HTTP_X_BLOCKIVERSE_ROUTE") == "local_audio":
                    from pilot_review import writer
                    env = dict(env, **{"blockiverse.review": writer(folder)})
                # Keep both clients on the same ledger identity and limits.
                env = dict(env, HTTP_AUTHORIZATION="Bearer " + invitation["invite"])
        return app(env, start_response)
    return authorize


def run(folder, mode):
    ledger, expires = load_ledger(folder)
    invitation = config(folder)
    identity = hashlib.sha256(invitation["invite"].encode("ascii")).hexdigest()
    if ledger.availability(mode, identity) == "spent":
        raise PilotError(
            "No live turns available in this mode. Recorded dialogue remains available."
        )
    os.environ.pop("BLOCKIVERSE_VOICE_KEY_FILE", None)
    sys.path.insert(0, str(folder / "dependencies"))
    if mode == "turn":
        import websockets.sync.client  # noqa: F401
    remote = provider.OpenAI(ledger.project)
    cast = None if mode == "turn" else load_cast()
    app = relay.application(
        ledger, {identity}, remote, local_voice=cast, local_input=mode == "local_audio"
    )
    with relay.listener(alpha_access(app, folder, invitation), settings(folder), PORT) as server, \
         maintain_route(folder / "alpha.active", alpha_ticket(invitation), PORT, ("sha256sum", ALPHA_INVITE)):
        pid_path = folder / "relay.pid"
        stop_path = folder / "relay.stop"
        stop_path.unlink(missing_ok=True)
        pid = str(os.getpid())
        pid_path.write_text(pid, encoding="ascii")
        print(
            f"USB relay listening on loopback in {mode} mode. Press Ctrl+C to stop.",
            flush=True,
        )
        try:
            server.timeout = 1
            while time.time() < expires.timestamp():
                if stop_path.is_file() and stop_path.read_text("ascii").strip() == pid:
                    break
                server.handle_request()
        finally:
            remote.close()
            if pid_path.is_file() and pid_path.read_text("ascii").strip() == pid:
                pid_path.unlink()
                stop_path.unlink(missing_ok=True)


def start(folder, mode):
    invite = config(folder)
    try:
        state = check_pc(folder, invite)
    except ConnectionRefusedError:
        state = None
    if state:
        if state["mode"] != mode:
            raise PilotError(
                "Another voice mode is running. Stop it before choosing a different route."
            )
        return state
    ledger, _ = load_ledger(folder)
    if ledger.balance() < spending.COST[mode]:
        raise PilotError("No complete live turn remains for this mode.")
    flags = subprocess.CREATE_NO_WINDOW | subprocess.CREATE_NEW_PROCESS_GROUP
    process = subprocess.Popen(
        [
            sys.executable,
            "-X",
            "utf8",
            "-B",
            str(Path(__file__).resolve()),
            "run",
            "--mode",
            mode,
        ],
        creationflags=flags,
        cwd=PROJECT,
        stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        env={k: v for k, v in os.environ.items() if k.upper() != "OPENAI_API_KEY"},
    )
    until = time.monotonic() + 60
    while process.poll() is None and time.monotonic() < until:
        pid_path = folder / "relay.pid"
        if pid_path.exists() and pid_path.read_text("ascii").strip() == str(
            process.pid
        ):
            return check_pc(folder, invite)
        time.sleep(0.25)
    raise PilotError(
        "Relay did not start. Check the voice files and run the foreground command for diagnostics."
    )


def stop(folder):
    pid_path = folder / "relay.pid"
    if not pid_path.is_file():
        print("The owner relay is already stopped.")
        return
    pid = pid_path.read_text("ascii").strip()
    if not re.fullmatch(r"[1-9][0-9]{0,9}", pid):
        raise PilotError("No active owner process recorded.")
    (folder / "relay.stop").write_text(pid, encoding="ascii")
    until = time.monotonic() + 65
    while pid_path.exists() and time.monotonic() < until:
        time.sleep(0.25)
    if pid_path.exists():
        raise PilotError(
            "Could not confirm a graceful stop. No other process was interrupted."
        )
    print("The owner relay stopped.")


def status(folder):
    ledger, expiry = load_ledger(folder)
    invitation = config(folder)
    balance = ledger.balance()
    print(f"Unreserved allowance USD {balance / 1e6:.3f}. Period ceiling USD {spending.CEILING / 1e6:.2f}.")
    print(f"Credit window closes {expiry:%Y-%m-%d %H:%M UTC}.")
    try:
        state = check_pc(folder, invitation)
    except ConnectionRefusedError:
        print("The PC relay is stopped.")
        return
    mode = state["mode"]
    print(f"PC relay {state['state']}. Mode {mode}. Daily safeguard {spending.MAX_DAILY} turns per invite.")
    try:
        mappings = android(adb_path(None), "-d", "reverse", "--list")
    except (PilotError, OSError, subprocess.TimeoutExpired):
        print("Quest USB link unverified. Attach one authorized headset and reconnect the pilot.")
        return
    port = f"tcp:{PORT}"
    if not any(line.split()[-2:] == [port, port] for line in mappings.splitlines()):
        print("Quest USB tunnel missing. For signed Alpha run pilot.ps1 Connect -Alpha.")
        return
    print("Quest USB tunnel mapped on port 8746.")


def adb_path(explicit):
    if explicit:
        return explicit
    version = (
        (PROJECT / "ProjectSettings/ProjectVersion.txt")
        .read_text()
        .splitlines()[0]
        .split()[-1]
    )
    editor = (
        Path(os.environ.get("ProgramFiles", "C:/Program Files"))
        / "Unity/Hub/Editor"
        / version
    )
    bundled = (
        editor / "Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"
    )
    if bundled.is_file():
        return bundled
    known = shutil.which("adb")
    if not known:
        raise PilotError(
            "Connect using --adb with the installed Android platform-tools path."
        )
    return Path(known)


def android(tool, *args, data=None, timeout=210):
    result = subprocess.run(
        [str(tool), *args], input=data, capture_output=True, check=False, timeout=timeout
    )
    if result.returncode:
        raise PilotError(
            "USB command failed. Check authorization, developer mode, signing and the installed version. No uninstall attempted."
        )
    return result.stdout.decode("utf-8", "replace").strip()


def verify_parallel_package(tool, apk):
    # A mislabeled APK must never target the ordinary package, even if a
    # freshly calculated checksum accompanies it.
    sdk = Path(tool).resolve().parents[1]
    tools = sorted((sdk / "build-tools").glob("*/aapt.exe"), reverse=True)
    if not tools:
        raise PilotError("Use the Unity Android SDK to verify the parallel package.")
    info = android(tools[0], "dump", "badging", str(apk))
    if (
        not info.startswith(f"package: name='{SIDE_PACKAGE}' ")
        or "application-debuggable" not in info.splitlines()
    ):
        raise PilotError("Expected the separate, debuggable Blockiverse Voice Pilot.")


def verify_apk(apk):
    expected = apk.with_suffix(".apk.sha256").read_text("ascii").split()[0].lower()
    with apk.open("rb") as stream:
        actual = hashlib.file_digest(stream, "sha256").hexdigest()
    if expected != actual:
        raise PilotError("The private APK failed its checksum.")
    return actual


def device(folder, args):
    parallel = args.side_by_side
    package, apk = (SIDE_PACKAGE, SIDE_APK) if parallel else (PACKAGE, APK)
    tool = adb_path(args.adb)
    connected = [
        row.split() for row in android(tool, "devices").splitlines()[1:] if row.strip()
    ]
    if len(connected) != 1 or len(connected[0]) != 2 or connected[0][1] != "device":
        raise PilotError(
            "Connect one Quest and accept USB debugging inside the headset."
        )
    serial = connected[0][0]
    if not re.fullmatch("[A-Za-z0-9_-]+", serial) or serial.startswith("emulator-"):
        raise PilotError("Use a directly attached USB headset.")

    def adb(*argv, data=None):
        return android(tool, "-s", serial, *argv, data=data)

    if android(tool, "-d", "get-serialno") != serial:
        raise PilotError("Use a USB connection for this relay.")
    if "quest" not in adb("shell", "getprop", "ro.product.model").lower():
        raise PilotError("The attached device does not identify as a Quest.")

    port = f"tcp:{PORT}"
    bindings = [r.split()[-2:] for r in adb("reverse", "--list").splitlines()]
    if any(b[:1] == [port] and b != [port, port] for b in bindings):
        raise PilotError("The headset port is already assigned to another service.")
    installed = adb("shell", "pm", "list", "packages", package).splitlines()
    present = "package:" + package in installed
    if getattr(args, "alpha", False):
        # Only the attached Quest owner profile, never shared Downloads.
        enabled = folder / "alpha.active"
        if args.action == "disconnect":
            enabled.unlink(missing_ok=True)
        if not present or adb("shell", "am", "get-current-user") != "0":
            raise PilotError("Select the invited Quest owner profile with Alpha installed.")
        details = adb("shell", "dumpsys", "package", package)
        if "DEBUGGABLE" in details or not re.search(r"versionName=\S+-alpha\.run[0-9]+", details):
            raise PilotError("Use the signed Blockiverse Alpha installation.")
        target = ALPHA_INVITE
        if args.action == "disconnect":
            adb("shell", "rm", "-f", target)
            print("Alpha access revoked. Other clients and saved worlds unchanged.")
            return
        ticket = alpha_ticket(config(folder))
        if alpha_verifier(ticket) != ALPHA_VERIFIER:
            raise PilotError("The local invitation does not match this Alpha build.")
        ledger, _ = load_ledger(folder)
        funded = ledger.availability(args.mode, hashlib.sha256(
            config(folder)["invite"].encode("ascii")).hexdigest()) == "ready"
        if funded:
            start(folder, args.mode)
            enabled.touch()
        else:
            enabled.unlink(missing_ok=True)
        try:
            if funded:
                check_pc(folder, ticket)
            if args.mode == "local_audio" and (folder / "review.enabled").is_file():
                ticket["terms"] = "local-review-v1"
            payload = json.dumps(ticket, separators=(",", ":")).encode("ascii")
            adb("shell", "-T", f"umask 077 && cat > {target}.new && mv {target}.new {target}", data=payload)
            if adb("shell", "sha256sum", target).split()[0] != hashlib.sha256(payload).hexdigest():
                raise PilotError("Alpha ticket verification failed.")
            if [port, port] not in bindings:
                adb("reverse", "--no-rebind", port, port)
            if [port, port] not in [r.split()[-2:] for r in adb("reverse", "--list").splitlines()]:
                raise PilotError("Could not verify Alpha relay mapping.")
            if funded:
                enabled.write_text(route_binding(ticket, serial, payload), encoding="ascii")
        except Exception:
            enabled.unlink(missing_ok=True)
            raise
        if funded:
            print("Alpha owner ticket, PC authorization and USB route verified.")
        else:
            print("Alpha owner ticket verified. No allowance. Connect again after approval.")
        return

    path = "no_backup/story-invite.json"
    if args.action == "disconnect":
        if [port, port] in bindings:
            adb("reverse", "--remove", port)
        if present and "DEBUGGABLE" in adb("shell", "dumpsys", "package", package):
            adb("shell", "run-as", package, "rm", "-f", path)
        print("USB pilot disconnected. No saved worlds or memories removed.")
        return

    invitation = config(folder)
    state = start(folder, args.mode)
    if state["state"] == "spent":
        raise PilotError(
            "The live pilot has no turns available. Recorded conversations remain available."
        )
    digest = verify_apk(apk)
    if present and "DEBUGGABLE" not in adb("shell", "dumpsys", "package", package):
        raise PilotError(
            "A non-development build is installed. Left it intact. Use -SideBySide for a separate pilot."
        )

    def matches():
        stub = adb("shell", "pm", "path", package).splitlines()
        if len(stub) != 1 or not re.fullmatch(
            r"package:/data/app/[-A-Za-z0-9/_.=+~]+/base\.apk", stub[0]
        ):
            return False
        return adb("shell", "sha256sum", stub[0][8:]).split(" ", 1)[0] == digest

    if not present or not matches():
        if not args.install:
            raise PilotError(
                "Run connect --install to install the verified development APK."
            )
        if parallel:
            verify_parallel_package(tool, apk)
        if "Success" not in adb("install", "-r", str(apk)):
            raise PilotError(
                "No compatible upgrade was possible. Left the existing app in place."
            )
        if not matches():
            raise PilotError(
                "Installed APK differs from the checked private build. No invite transferred."
            )
    # Nothing private goes in adb arguments, stdout, shared storage, or adb push.
    # run-as writes to the debuggable package's private no-backup directory.
    payload = provider.encode(invitation)
    cmd = f"run-as {package} sh -c 'umask 077 && mkdir -p no_backup && cat > {path}.new && mv {path}.new {path}'"
    adb("shell", "-T", cmd, data=payload)
    actual = adb("shell", "run-as", package, "sha256sum", path).split(" ", 1)[0]
    if actual != hashlib.sha256(payload).hexdigest():
        raise PilotError("Private provisioning check failed.")
    if [port, port] not in bindings:
        adb("reverse", "--no-rebind", port, port)
    if [port, port] not in [
        r.split()[-2:] for r in adb("reverse", "--list").splitlines()
    ]:
        raise PilotError("The USB tunnel could not be verified.")
    print(
        "Verified the installed private build, app-only invite and USB reverse. "
        + ("Open Blockiverse Voice Pilot." if parallel else "Open Blockiverse.")
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "action", choices=("run", "start", "stop", "status", "connect", "disconnect")
    )
    parser.add_argument("--mode", choices=MODES, default="local_audio")
    parser.add_argument("--install", action="store_true")
    parser.add_argument("--side-by-side", action="store_true")
    parser.add_argument("--alpha", action="store_true")
    parser.add_argument("--adb", type=Path)
    args = parser.parse_args()
    if args.alpha and (args.action not in ("connect", "disconnect") or args.install or args.side_by_side):
        parser.error("Use --alpha with connect or disconnect only. Install via Meta Alpha.")
    if args.side_by_side and args.action not in ("connect", "disconnect"):
        parser.error("Use --side-by-side only with connect or disconnect.")
    if args.install and args.action != "connect":
        parser.error("Use --install only with connect.")
    folder = home()
    if args.action == "run":
        run(folder, args.mode)
    elif args.action == "start":
        start(folder, args.mode)
        status(folder)
    elif args.action == "stop":
        stop(folder)
    elif args.action == "status":
        status(folder)
    else:
        device(folder, args)


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        pass
    except PilotError as exc:
        raise SystemExit(str(exc)) from None
    except Exception:  # noqa: BLE001 - suppress private OS, authentication and network details
        raise SystemExit(
            "Check the owner PC, local files, USB connection and credit status."
        ) from None
