"""Protected Windows runner. No paths, commands, account or IDs from dispatch inputs."""

import os
from pathlib import Path
import re
import subprocess
import tempfile
from zipfile import BadZipFile

import steampipe


def upload(destination):
    account = os.environ.get("STEAM_BUILD_ACCOUNT", "")
    if not re.fullmatch(r"[A-Za-z0-9_]+", account):
        raise ValueError("Check the protected Steam build account.")
    builder = Path(os.environ["STEAM_BUILDER"]).resolve(strict=True)
    if not (builder / "config/config.vdf").is_file():
        raise ValueError("Authorize SteamCMD interactively outside Actions first.")
    # Keep prompts, login output and Steam logs out of Actions. Never pass a password.
    result = subprocess.run(
        [str(builder / "steamcmd.exe"), "+login", account, "+run_app_build",
         str(destination / "app_build.vdf"), "+quit"],
        cwd=builder, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT, timeout=2100)
    app, _ = steampipe.steam_ids()
    build = re.search(rb"Successfully finished AppID " + app.encode("ascii")
                      + rb" build \(BuildID ([1-9][0-9]*)\)", result.stdout, re.I)
    if result.returncode or not build or b"ERROR!" in result.stdout.upper():
        raise ValueError("Upload unconfirmed. Inspect Steamworks Builds before any retry.")
    print(f"Steam BuildID {build[1].decode()}. Verify the Windows manifest before manual assignment.")


def main():
    mode = os.environ["MODE"]
    digest = os.environ["ZIP_SHA256"]
    if mode not in ("dry-run", "upload") or not re.fullmatch(r"[0-9a-f]{64}", digest):
        raise ValueError("Expected dry-run or upload with a lowercase ZIP SHA-256.")
    archive = Path(os.environ["STEAM_WINDOWS_INBOX"]) / (digest + ".zip")
    # Unity Addressables have long generated names. Leave room under Windows MAX_PATH.
    with tempfile.TemporaryDirectory(prefix="sp-", dir=os.environ["RUNNER_TEMP"]) as temp:
        destination = Path(temp) / "stage"
        steampipe.stage(archive, destination, os.environ["BRANCH"], expected_digest=digest, candidate=True,
                        expected_payload=os.getenv("PAYLOAD_SHA256") or None,
                        upload_revision=os.environ["GITHUB_SHA"] if mode == "upload" else None)
        if mode == "upload":
            upload(destination)


if __name__ == "__main__":
    try:
        main()
    except (OSError, subprocess.SubprocessError):
        # In particular, TimeoutExpired includes the complete command line.
        raise SystemExit("Steam job stopped. Check the private runner and Steamworks before retrying.") from None
    except (KeyError, ValueError, BadZipFile) as error:
        raise SystemExit(str(error)) from None
