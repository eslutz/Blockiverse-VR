"""Replay private Play Mode scenarios using Meta XR Simulator on this computer.

Run in a separate checkout, after booting through the editor-only recorder.
No hardware discovery. The local XR Operator proxy only receives the port
in that editor's own simulator log. See docs/testing/environment-effects.md.
"""
import argparse
import base64
import csv
import json
import math
from pathlib import Path
import queue
import re
import subprocess
import sys
import threading
import time


PLAN = json.loads(Path(__file__).with_name("environment-plan.json").read_text(encoding="utf-8"))


def wait_until(predicate, timeout, message):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        result = predicate()
        if result:
            return result
        time.sleep(.12)
    raise TimeoutError(message)


def simulator_port(log_path, run):
    """Bind only to a fresh desktop log associated with this private run."""
    log = log_path.read_text(encoding="utf-8", errors="replace")
    if f"[Environment review] Recorder {run}" not in log:
        raise ValueError("Log and recorder belong to different runs")
    runtimes = re.findall(r"OpenXR runtime name: ([^,\r\n]+)", log)
    if not runtimes or set(runtimes) != {"Meta XR Simulator"}:
        raise ValueError("This script requires an isolated Meta XR Simulator log")
    ports = set(re.findall(r"\[MetaXROperator\].*?MCP Server started successfully on port (\d+)", log))
    if len(ports) != 1:
        raise ValueError("Expected one local XR Operator port")
    port = int(ports.pop())
    if not 1024 <= port <= 65535:
        raise ValueError("Unexpected simulator port")
    return port


class Operator:
    """One stdio session with the registered Meta proxy for the whole replay."""

    def __init__(self, executable, port):
        self.process = subprocess.Popen([str(executable), f"http://127.0.0.1:{port}"],
                                        stdin=subprocess.PIPE, stdout=subprocess.PIPE)
        self.messages = queue.Queue()
        self.sequence = 0
        self.reader = threading.Thread(target=self.receive, daemon=True)
        self.reader.start()

    def receive(self):
        try:
            for line in self.process.stdout:
                self.messages.put(line)
        finally:
            self.messages.put(None)

    def send(self, **message):
        encoded = json.dumps({"jsonrpc": "2.0", **message}, separators=(",", ":"))
        self.process.stdin.write(encoded.encode("utf-8") + b"\n")
        self.process.stdin.flush()

    def request(self, method, **params):
        self.sequence += 1
        self.send(id=self.sequence, method=method, params=params)
        end = time.monotonic() + 30
        while True:
            try:
                raw = self.messages.get(timeout=max(0., end - time.monotonic()))
            except queue.Empty as exc:
                raise TimeoutError(f"XR Operator proxy did not answer {method}") from exc
            if not raw:
                raise RuntimeError("XR Operator proxy exited")
            reply = json.loads(raw)
            if reply.get("method") == "ping" and "id" in reply:
                self.send(id=reply["id"], result={})
                continue
            if "id" not in reply:
                continue
            if reply["id"] != self.sequence or "error" in reply or "result" not in reply:
                raise RuntimeError(f"XR Operator proxy failed {method}")
            return reply["result"]

    def initialize(self):
        info = self.request("initialize", protocolVersion="2025-06-18", capabilities={},
                            clientInfo={"name": "blockiverse-desktop-review", "version": "1.0"})
        if info.get("protocolVersion") not in {"2024-11-05", "2025-03-26", "2025-06-18"}:
            raise RuntimeError(f"Unsupported proxy protocol {info.get('protocolVersion')}")
        self.send(method="notifications/initialized")
        tools = self.request("tools/list")["tools"]
        needed = {"get_session_info", "get_instance_info", "set_controller_input", "set_head_pose",
                  "capture_composited_image", "set_controller_pose", "release_input_devices"}
        if not {"openxr_" + name for name in needed}.issubset({tool["name"] for tool in tools}):
            raise RuntimeError("Expected desktop XR tools are not registered")

    def close(self):
        self.process.stdin.close()
        try:
            self.process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            self.process.terminate()
            self.process.wait(timeout=5)
        self.reader.join(timeout=2)
        self.process.stdout.close()


class Replay:
    def __init__(self, root, label, log):
        self.folder = root / "TestResults" / "Unity" / ("Environment" + label)
        self.commands = root / "Temp" / "BlockiverseEnvironmentReview.txt"
        self.events = self.folder / "events.tsv"
        self.lock = root / "Temp" / "UnityLockfile"
        if not self.lock.exists() or not (root / "Assets" / "BlockiverseEnvironmentReview.cs").is_file():
            raise ValueError("Expected a running, instrumented editor")
        rows = self.rows()
        if (not rows or rows[0]["event"] != "started" or "private=true title=True" not in rows[0]["value"]
                or any(entry["stage"] != "Boot" for entry in rows)):
            raise ValueError("Start with a fresh review session at the private title screen")
        token = re.search(r"\brun=([a-f0-9]{32})\b", rows[0]["value"])
        if not token:
            raise ValueError("No recorder token")
        self.log = log
        self.run = token[1]
        self.port = simulator_port(log, self.run)
        self.label = label
        self.action_count = 0

    def rows(self):
        # The editor can flush in the middle of a frame or UTF-8 character.
        # Accept a row only once its terminating newline has been written.
        data = self.events.read_bytes()
        lines = data[:data.rfind(b"\n") + 1].decode("utf-8-sig").splitlines()
        return list(csv.DictReader(lines, delimiter="\t"))

    def check_session(self):
        if not self.lock.exists():
            raise RuntimeError("Editor closed")
        with self.events.open(encoding="utf-8-sig") as stream:
            stream.readline()
            if self.run not in stream.readline():
                raise RuntimeError("The review session changed")

    def operator(self, tool, **parameters):
        self.check_session()
        answer = self.proxy.request("tools/call", name="openxr_" + tool, arguments=parameters)
        if answer.get("isError"):
            raise RuntimeError(f"XR Operator rejected {tool}")
        part = answer["content"][0]
        if part["type"] == "image":
            return part
        value = json.loads(part["text"])
        if value.get("success") is False:
            raise RuntimeError(f"XR Operator could not perform {tool}")
        return value

    def capture(self, name):
        if not re.fullmatch(r"[A-Za-z0-9]+", name):
            raise ValueError("Unsafe frame name")
        part = self.operator("capture_composited_image", eye="left")
        if part.get("mimeType") != "image/jpeg":
            raise ValueError("Expected a JPEG from the XR compositor")
        data = base64.b64decode(part["data"], validate=True)
        if not data.startswith(b"\xff\xd8"):
            raise ValueError("Invalid frame")
        with (self.folder / (name + ".jpg")).open("xb") as image:
            image.write(data)

    def action(self, name, delay):
        self.check_session()
        if self.commands.exists() or not re.fullmatch(r"[A-Za-z]{1,24}", name):
            raise ValueError(f"Invalid or pending request at {name}")
        pending = self.commands.with_suffix(".part")
        with pending.open("x", encoding="ascii") as task:
            task.write(name)
        pending.rename(self.commands)
        self.action_count += 1
        print(f"{self.label} {self.action_count:02d}  {name}", flush=True)
        time.sleep(delay / 1000)

        def acknowledged():
            actions = [row["stage"] for row in self.rows() if row["event"] == "action"]
            return len(actions) == self.action_count and actions[-1] == name
        wait_until(acknowledged, 30, f"Editor did not accept {name}")

    def head(self, pitch, height=1.7):
        t = math.radians(pitch) / 2
        self.operator("set_head_pose", base_space="local_floor", position=[0, height, 0],
                      orientation=[math.sin(t), 0, 0, math.cos(t)])

    def axis(self, kind, value, duration=0):
        extra = {"sub_component": "Y"} if kind == "stick" else {}
        self.operator("set_controller_input", hand="left",
                      component="Thumbstick" if kind == "stick" else "ThumbstickClick",
                      value=value, auto_release=duration > 0, hold_duration=duration or .2, **extra)

    def motion(self, name):
        try:
            for op, *args in PLAN["motion"][name]:
                if op in ("stick", "button"):
                    self.axis(op, *args)
                elif op == "height":
                    self.head(-9, *args)
                elif op == "frame":
                    self.capture(*args)
                elif op == "scenario":
                    self.action(*args)
                elif op == "wait":
                    time.sleep(args[0] / 1000)
                else:
                    raise ValueError(f"Unknown operation {op}")
        finally:
            if name == "dip":
                self.head(-9)
            else:
                self.axis("stick", 0)
                if name in ("walk", "sprint"):
                    self.axis("button", 0)
                time.sleep(1.03)

    def play(self, proxy):
        self.proxy = proxy
        session = self.operator("get_session_info")
        if session["state"]["name"] != "XR_SESSION_STATE_FOCUSED":
            raise RuntimeError("Simulator must be focused")
        if self.operator("get_instance_info")["application"]["name"] != "Blockiverse VR":
            raise RuntimeError("Unexpected application")
        if self.label == "AfterMix":
            wait_until(lambda: any(r["event"] == "song" and r["value"].startswith("Menu music_menu ")
                                   and float(r["value"].split()[3]) > .3 for r in self.rows()),
                       24, "Title music did not start")
            time.sleep(3.2)
        self.action("NewWorld", 1200)
        try:
            for hand, x in (("left", -.28), ("right", .28)):
                self.operator("set_controller_pose", hand=hand, position=[x, 1.01, -.12],
                              orientation=[-.28, 0, 0, .96], base_space="local_floor")
            self.head(-8 if self.label.endswith("Dunes") else -4)
            mode = "Creative" if self.label in ("AfterExtra", "HandsCreative") else "Survival"
            wait_until(lambda: any(row["event"] == "ready" and f"mode={mode}" in row["value"]
                                   for row in self.rows()), 180, "World failed to load")
            if self.label in ("BeforeGrip", "AfterGrip"):
                from controller_scenarios import play_tools
                play_tools(self)
                return
            if self.label in ("FocusCycle", "WaterArrival"):
                from controller_scenarios import play_focus
                play_focus(self)
                return
            if self.label == "CampReturn":
                from controller_scenarios import play_return
                play_return(self, wait_until)
                return
            if self.label in ("HandsSurvival", "HandsCreative"):
                from controller_scenarios import play_hands
                play_hands(self)
                return
            for group in PLAN["scenarioOrder"][self.label]:
                for entry in PLAN["groups"][group]:
                    if "pitch" in entry:
                        self.head(entry["pitch"])
                        continue
                    self.action(entry["action"], entry["wait"])
                    if entry["action"] == "MusicGap":
                        wait_until(lambda: any(row["stage"] == "MusicGap" and row["event"] == "track"
                                               for row in self.rows()), 176, "Music never restarted")
                        time.sleep(5)
                    if "motion" in entry:
                        self.motion(entry["motion"])
                    if "frame" in entry:
                        self.capture(entry["frame"])
                    if entry["action"].startswith("Ramp"):
                        time.sleep(2.78)
        finally:
            self.operator("release_input_devices")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path, help="Isolated Unity project directory")
    parser.add_argument("label", choices=[*PLAN["scenarioOrder"], "HandsSurvival", "HandsCreative", "BeforeGrip", "AfterGrip", "FocusCycle", "WaterArrival", "CampReturn"])
    parser.add_argument("--editor-log", required=True, type=Path, help="Fresh log from this editor process")
    parser.add_argument("--proxy", required=True, type=Path, help="Absolute path of Meta's registered XR Operator proxy")
    args = parser.parse_args()
    if not args.proxy.is_absolute() or args.proxy.stem != "meta-xr-operator-mcp-proxy":
        raise ValueError("Use the absolute path to the local XR Operator MCP proxy")
    replay = Replay(args.project.resolve(strict=True), args.label, args.editor_log)
    proxy = Operator(args.proxy.resolve(strict=True), replay.port)
    try:
        proxy.initialize()
        replay.play(proxy)
    finally:
        proxy.close()


if __name__ == "__main__":
    try:
        main()
    except (OSError, RuntimeError, ValueError, subprocess.SubprocessError) as error:
        sys.exit(str(error))
