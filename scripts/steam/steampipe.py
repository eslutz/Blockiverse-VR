"""Stage the tested Windows ZIP. Only the separate runner entry point contacts Steam."""

import argparse
import hashlib
import os
from pathlib import Path
import re
import shutil
import stat
import subprocess
from string import Template
from zipfile import BadZipFile, ZipFile


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
BRANCHES = ("alpha", "beta", "rc")
PACKAGER = ("scripts/unity/build-windows-client.py", "scripts/unity/stage-native-client.py")
EDITOR = "Assets/Blockiverse/Scripts/Editor/BlockiverseBuildSmoke.cs"
REQUIRED = {
    "Blockiverse.exe", "UnityPlayer.dll", "Blockiverse_Data/boot.config",
    "Blockiverse_Data/globalgamemanagers", "Blockiverse_Data/resources.assets",
    "Blockiverse_Data/Managed/Blockiverse.Core.dll",
    "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll",
}
RECEIPT = re.compile(
    r"Source revision: ([0-9a-f]{40})\nWorking tree inputs modified: (yes|no)\n"
    r"Staged inputs SHA-256: ([0-9a-f]{64})\nExecutable: Blockiverse\.exe\n"
)


def check_source(revision):
    """Reject receipts from a different revision or a local-only Windows packager."""
    def git(*args):
        return subprocess.check_output(["git", *args], cwd=ROOT, text=True, encoding="utf-8")

    if git("rev-parse", "HEAD").strip() != revision:
        raise ValueError("Windows ZIP does not match the checked out commit.")
    tracked = git("ls-tree", "-r", "--name-only", "HEAD", "--", *PACKAGER, EDITOR).splitlines()
    if not {*PACKAGER, EDITOR}.issubset(tracked) or "void BuildWindowsClient(" not in git("show", "HEAD:" + EDITOR):
        raise ValueError("Commit the Windows packager, native stager and BuildWindowsClient before review.")


def steam_ids():
    app = os.getenv("STEAM_APP_ID", "")
    windows = os.getenv("STEAM_WINDOWS_DEPOT_ID", "")
    for value in (app, windows):
        if not re.fullmatch(r"[1-9][0-9]{0,9}", value) or int(value) >= 2**32:
            raise ValueError("Set the assigned STEAM_APP_ID and STEAM_WINDOWS_DEPOT_ID.")
    if app == windows:
        raise ValueError("Check the Windows depot ID against Steamworks.")
    return app, windows


def render(destination, description, preview):
    app, windows = steam_ids()
    for name in ("depot_windows.vdf", "app_build.vdf"):
        template = Template((HERE / (name + ".in")).read_text("utf-8"))
        vdf = template.substitute(app=app, windows=windows, description=description,
                                  preview="1" if preview else "0")
        if "setlive" in vdf.lower():
            raise ValueError("Steam branch changes are manual only.")
        (destination / name).write_text(vdf, encoding="utf-8")


def validate_member(entry):
    name = entry.orig_filename
    parts = name.split("/")
    if (entry.filename != name or stat.S_ISLNK(entry.external_attr >> 16)
            or any(not re.fullmatch(r"[A-Za-z0-9_+-][A-Za-z0-9_+ .-]*", part)
                   or part.endswith((" ", "."))
                   or re.match(r"(?i)^(con|prn|aux|nul|com\d|lpt\d) *(?:\.|$)", part)
                   for part in parts)):
        raise ValueError("Unsafe path or link in Windows ZIP.")
    if name in REQUIRED or name in ("BuildInfo.txt", "UnityCrashHandler64.exe"):
        return
    if len(parts) == 1:
        if not name.endswith((".dll", ".pdb")):
            raise ValueError("Unexpected file at the player root.")
    elif parts[0] not in ("Blockiverse_Data", "MonoBleedingEdge", "D3D12"):
        raise ValueError("Unexpected directory outside the Windows player.")
    lower = name.lower()
    if (any(x in lower for x in ("donotship", "dontshipitwithyourgame", "steam_appid",
                                 "devagentsettings", "buildinfo.txt", "ssfn"))
            or lower.endswith((".vdf", ".log", ".zip", ".apk", ".exe", ".so", ".dylib",
                               ".key", ".pem", ".pfx", ".keystore", ".jks", ".msi", ".msix",
                               ".msixbundle", ".msu", ".cab", ".appx", ".bat", ".cmd", ".ps1"))):
        raise ValueError("Unexpected private or non-player file in Windows ZIP.")


def extract(bundle, content):
    # The SteamCMD builder may still enforce MAX_PATH even on a long-path aware host.
    root = content.resolve()
    if any(len(str(root / name).encode("utf-16-le")) >= 260 * 2
           for name in bundle.namelist() if not name.lower().endswith(".pdb")):
        raise ValueError("Windows path too long. Shorten the staging directory or runner work path.")
    seen = set()
    for entry in bundle.infolist():
        validate_member(entry)
        name = entry.filename
        if name.lower() in seen:
            raise ValueError("Duplicate Windows path.")
        seen.add(name.lower())
        if name == "BuildInfo.txt" or name.lower().endswith(".pdb"):
            continue
        target = content / name
        target.parent.mkdir(parents=True, exist_ok=True)
        with bundle.open(entry) as source, target.open("xb") as output:
            if name == "Blockiverse_Data/boot.config":
                # Unity development builds record the build machine's network addresses.
                for line in source:
                    if not line.startswith(b"player-connection-ip="):
                        output.write(line)
            else:
                shutil.copyfileobj(source, output)
    if any(not (content / path).is_file() or not (content / path).stat().st_size
           for path in REQUIRED):
        raise ValueError("Incomplete Windows Mono player.")
    # Check the current Unity x64 launcher shape as well as the filename. This
    # guards against packaging mistakes, not a substitute for trusted provenance.
    with (content / "Blockiverse.exe").open("rb") as launcher:
        header = launcher.read(1024 * 1024)
    offset = int.from_bytes(header[60:64], "little")
    if (not header.startswith(b"MZ") or header[offset:offset + 6] != b"PE\0\0\x64\x86"
            or not re.search(rb"UnityMain2?\x00", header) or b"UnityPlayer.dll\0" not in header):
        raise ValueError("Expected the Windows x64 Unity launcher, never an installer.")


def payload_manifest(content):
    """Hash exactly the unpacked depot, independent of ZIP metadata and staging paths."""
    lines = []
    for path in sorted(content.rglob("*"), key=lambda p: p.relative_to(content).as_posix()):
        if path.is_symlink() or not path.resolve().is_relative_to(content.resolve()):
            raise ValueError("Unexpected link in depot.")
        if path.is_file():
            with path.open("rb") as stream:
                digest = hashlib.file_digest(stream, "sha256").hexdigest()
            lines.append(f"{digest}  {path.relative_to(content).as_posix()}\n")
    return "".join(lines).encode("utf-8")


def stage(archive, destination, branch, *, expected_digest=None, candidate=False,
          upload_revision=None, expected_payload=None):
    if branch not in BRANCHES:
        raise ValueError("Expected alpha, beta or rc.")
    version = (ROOT / "ProjectSettings/BlockiverseVersion.txt").read_text().strip()
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version):
        raise ValueError("Invalid project version.")
    if archive.suffix.lower() != ".zip":
        raise ValueError("Supply the packager's Windows player ZIP, never an installer.")
    with archive.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
        if expected_digest is not None and digest != expected_digest:
            raise ValueError("Windows ZIP SHA-256 mismatch.")
        stream.seek(0)
        with ZipFile(stream) as bundle:
            if (bundle.namelist().count("BuildInfo.txt") != 1
                    or bundle.getinfo("BuildInfo.txt").file_size > 65536):
                raise ValueError("Expected a single small Windows build receipt.")
            receipt = RECEIPT.match(bundle.read("BuildInfo.txt").decode().replace("\r\n", "\n"))
            if not receipt:
                raise ValueError("Unexpected Windows build receipt.")
            revision, dirty, fingerprint = receipt.groups()
            preview = upload_revision is None
            if candidate or not preview:
                if dirty != "no" or not expected_digest or (not preview and revision != upload_revision):
                    raise ValueError("Candidate requires a verified ZIP from the clean selected revision.")
                check_source(revision)
            destination.mkdir(parents=True, exist_ok=False)
            content = destination / "content"
            content.mkdir()
            extract(bundle, content)
    description = f"Windows {version} {branch} {revision[:12]} zip-{digest[:12]}"
    # Never ship the packager's command lines, local paths or original receipt.
    (content / "SteamBuild.txt").write_text(
        f"{description}\nSource revision: {revision}\nWorking tree inputs modified: {dirty}\n"
        f"Staged inputs SHA-256: {fingerprint}\nSource ZIP SHA-256: {digest}\n", encoding="utf-8", newline="\n")
    manifest = payload_manifest(content)
    payload = hashlib.sha256(manifest).hexdigest()
    (destination / "payload.sha256").write_bytes(manifest)
    print(f"{description}\nSource ZIP SHA-256: {digest}\nModified inputs: {dirty}\nPayload SHA-256: {payload}")
    if (not preview or expected_payload is not None) and payload != expected_payload:
        raise ValueError("A matching reviewed payload SHA-256 is required.")
    if preview and (not candidate or not (os.getenv("STEAM_APP_ID") or os.getenv("STEAM_WINDOWS_DEPOT_ID"))):
        print("Local staging only. No VDF generated or SteamCMD invoked.")
        return
    (destination / "output").mkdir()
    render(destination, description, preview)
    print("Preview VDF ready." if preview else "Unassigned upload VDF ready.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("destination", type=Path, help="New empty staging path outside the player")
    parser.add_argument("--branch", choices=BRANCHES, default="alpha", help="Review label only")
    parser.add_argument("--sha256", help="Expected lowercase digest of the tested ZIP")
    parser.add_argument("--payload-sha256", help="Reviewed payload manifest digest. Required for upload.")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--candidate", action="store_true", help="Require a clean ZIP matching HEAD and --sha256.")
    mode.add_argument("--prepare-upload", metavar="REVISION",
                      help="Render an unassigned upload VDF for this clean commit. Requires both digests.")
    args = parser.parse_args()
    try:
        stage(args.archive, args.destination, args.branch, expected_digest=args.sha256,
              candidate=args.candidate, expected_payload=args.payload_sha256, upload_revision=args.prepare_upload)
    except (OSError, ValueError, BadZipFile, subprocess.CalledProcessError) as error:
        parser.error(str(error))


if __name__ == "__main__":
    main()
