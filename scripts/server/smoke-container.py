#!/usr/bin/env python3
"""Cold-start a local image offline or check an opt-in loopback client in an isolated Unity project."""

import argparse
import os
from pathlib import Path
import re
import secrets
import subprocess
from tempfile import TemporaryDirectory
import time


PLAYER_FAILURES = ("Exception:", "[ERROR]", "is missing!", "different serialization layout", "CreateDirectory '")


def docker(*args, timeout=25, check=True, env=None):
    result = subprocess.run(["docker", *args], text=True, encoding="utf-8", errors="replace",
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=timeout, env=env)
    if check and result.returncode:
        raise RuntimeError(f"docker {args[0]} failed ({result.returncode})\n{result.stdout}")
    return result.stdout.strip()


def wait_ready(container):
    deadline = time.monotonic() + 90
    while time.monotonic() < deadline:
        if docker("inspect", "-f", "{{.State.Running}}", container) != "true":
            raise RuntimeError("Server exited during startup")
        mode = docker("exec", container, "stat", "-c", "%a:%F", "/data/admin.sock", check=False)
        if mode == "600:socket":
            break
        time.sleep(1)
    else:
        raise RuntimeError("Server did not open a private admin socket")


def exercise(container):
    docker("start", container)
    wait_ready(container)

    def command(name, expected):
        reply = docker("exec", container, "blockiverse-server-admin", name)
        if expected not in reply:
            raise RuntimeError(f"Unexpected response to {name}: {reply!r}")
        print(reply, flush=True)

    command("status", "running:  True")
    command("list", "no players connected")
    command("save", "world saved")
    docker("exec", container, "test", "-s", "/data/multiplayer-world.vxlworld")
    command("stop", "stopping:")
    if docker("wait", container, timeout=60) != "0":
        raise RuntimeError("Server did not stop cleanly")


def run_client(container, project, bash, case, port, key):
    """Synchronize one server-initiated disconnect with the live Boot client."""
    with TemporaryDirectory(dir=project / "Library", prefix="BlockiverseLoopback-") as work:
        marker = Path(work) / "ready"
        command = [bash, "scripts/unity/run-tests.sh", "--platform", "PlayMode",
                   "--filter", case, "--results-name", "DedicatedLoopback"]
        env = {**os.environ, "BLOCKIVERSE_LOOPBACK_PORT": port, "BLOCKIVERSE_LOOPBACK_TEST_KEY": key,
               "BLOCKIVERSE_LOOPBACK_DIRECTORY": Path(work).name}
        with subprocess.Popen(command, cwd=project, env=env) as run:
            while run.poll() is None and not marker.is_file():
                time.sleep(.2)
            if not marker.is_file() or run.poll() is not None:
                raise RuntimeError("Client stopped before the first authorized visit")
            roster = docker("exec", container, "blockiverse-server-admin", "list")
            client = re.fullmatch(r"client ([1-9][0-9]*)  player [^\r\n]+", roster)
            if not client:
                raise RuntimeError("Expected one guest on the disposable server")
            reply = docker("exec", container, "blockiverse-server-admin", "kick", client[1])
            if reply != "kicked client " + client[1]:
                raise RuntimeError("The server did not disconnect the test guest")
            if run.wait() != 0:
                raise RuntimeError("Unity loopback tests failed")


def check_client(image, project, bash, same_port):
    """Exercise the shipping server against Boot using a throwaway password and world."""
    case = "BlockiverseDedicatedLoopbackTests"
    template = Path(__file__).resolve().parents[1] / "unity" / "review" / f"{case}.cs"
    fixture = project / "Assets" / "Blockiverse" / "Tests" / "PlayMode" / template.name
    if (project / "Temp" / "UnityLockfile").exists() or fixture.read_text("utf-8") != template.read_text("utf-8"):
        raise RuntimeError("Close the isolated Unity editor and install the current loopback fixture first")
    if os.environ.get("DOCKER_HOST") or not docker("context", "inspect", "-f",
                                                  "{{.Endpoints.docker.Host}}").startswith(("unix:", "npipe:")):
        raise RuntimeError("Use a local Docker context")
    if int(docker("version", "-f", "{{.Server.Version}}").split(".")[0]) < 28:
        raise RuntimeError("Publishing to localhost requires Docker Engine 28 or later")

    host_port = "7777" if same_port else ""
    key = secrets.token_hex(16)
    container = docker("run", "--detach", "--rm", "--pull=never", "--cpus=2", "--read-only",
                       "--cap-drop=ALL", "--security-opt=no-new-privileges:true",
                       "--tmpfs=/tmp:rw,nosuid,nodev,noexec,size=64m",
                       "--tmpfs=/data:rw,nosuid,nodev,noexec,size=256m,uid=10001,gid=10001,mode=0700",
                       "--env=BLOCKIVERSE_SERVER_SECRET", "--env=BLOCKIVERSE_SECURITY_REQUIRE_SECRET=true",
                       f"--publish=127.0.0.1:{host_port}:7777/udp", "--", image,
                       env={**os.environ, "BLOCKIVERSE_SERVER_SECRET": key}).splitlines()[-1]
    if not re.fullmatch(r"[0-9a-f]{64}", container):
        raise RuntimeError("Expected a disposable container ID")
    try:
        mapping = docker("port", container, "7777/udp")
        match = re.fullmatch(r"127\.0\.0\.1:(\d+)", mapping)
        if not match or not 1024 <= int(match[1]) <= 65535:
            raise RuntimeError("Expected a temporary IPv4 loopback port")
        wait_ready(container)
        print("Running Boot client against local Linux server", flush=True)
        run_client(container, project, bash, case, match[1], key)
        if "no players connected" not in docker("exec", container, "blockiverse-server-admin", "list"):
            raise RuntimeError("Client still present after disconnect")
        logs = docker("logs", container)
        if key in logs:
            raise RuntimeError("The disposable room key was written to the server log")
        lines = logs.splitlines()
        failures = []
        for index, line in enumerate(lines):
            if not any(text in line for text in PLAYER_FAILURES):
                continue
            failures.append(line)
            for frame in lines[index + 1:index + 18]:
                if not frame.strip():
                    break
                if frame.strip().startswith(("at ", "Parameter name:", "Blockiverse.", "UnityEngine.", "System.")):
                    failures.append(frame)
        if failures:
            summary = "\n".join(re.sub(r"[a-fA-F0-9]{16,}", "[redacted]", row[:240])
                                for row in list(dict.fromkeys(failures))[:24])
            raise RuntimeError("Unhealthy server log\n" + summary)
        print("Loopback client exited cleanly, no players remain")
    finally:
        docker("exec", container, "blockiverse-server-admin", "stop", check=False)
        deadline = time.monotonic() + 40
        while docker("ps", "-aq", "--no-trunc", "--filter=id=" + container):
            if time.monotonic() >= deadline:
                docker("stop", "--time=10", container, check=False)
                raise RuntimeError("The disposable server did not stop gracefully")
            time.sleep(.5)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("image", help="Local Linux server image or image ID")
    parser.add_argument("--client-project", type=Path, help="Exercise Boot with a private UDP loopback port")
    parser.add_argument("--bash", default="bash", help="Bash to run the project's Unity tests")
    parser.add_argument("--same-port", action="store_true", help="Use host UDP 7777 as the control case")
    args = parser.parse_args()
    if args.same_port and not args.client_project:
        parser.error("--same-port requires --client-project")
    if args.client_project:
        check_client(args.image, args.client_project.resolve(strict=True), args.bash, args.same_port)
        return
    container = docker("create", "--pull=never", "--network=none", "--cpus=2",
                       "--read-only", "--cap-drop=ALL", "--security-opt=no-new-privileges:true",
                       "--tmpfs=/tmp:rw,nosuid,nodev,noexec,size=64m", "--", args.image)
    if not re.fullmatch(r"[0-9a-f]{64}", container):
        raise RuntimeError(f"Expected a disposable container ID, got {container!r}")
    try:
        exercise(container)
        # The same private data volume must survive a graceful restart.
        exercise(container)
        logs = docker("logs", container)
        if logs.count("No clean-shutdown marker") != 1:
            raise RuntimeError("Expected a fresh world on first boot and an orderly restart")
        if "Loaded multiplayer host world before start" not in logs:
            raise RuntimeError("Saved world was not restored on restart")
        for failure in PLAYER_FAILURES:
            if failure in logs:
                raise RuntimeError(f"Player logged {failure}")
    except Exception:
        print(docker("logs", "--tail", "80", container, check=False))
        raise
    finally:
        docker("rm", "-fv", container)


if __name__ == "__main__":
    main()
