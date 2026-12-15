"""Verify a local build from a disposable project with harmless DevAgent markers.

Supply only your own Unity builds and the matching editor's WebExtract tool.
This check never copies a profile or prints values from an asset or a log.
"""
import argparse
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import zipfile


FIELDS = {
    "serverAddress": "blockiverse-editor-check.invalid",
    "witClientAccessToken": "Blockiverse-Wit-Do-Not-Package",
    "accessToken": "Blockiverse-Agent-Do-Not-Package",
}
MARKERS = tuple(value.encode(encoding) for value in FIELDS.values()
                for encoding in ("utf-8", "utf-16le"))
OVERLAP = max(map(len, MARKERS)) - 1
CHUNK = 1024 * 1024
PAYLOAD = "assets/bin/Data/data.unity3d"


def check_inputs(project, log):
    if (project / "Temp/UnityLockfile").exists():
        raise ValueError("Close the disposable editor before checking its build.")
    settings = project / "Assets/Resources/DevAgentSettings.asset"
    text = settings.read_text("utf-8-sig")
    for key, value in {**FIELDS, "enabled": "0", "useVoiceSdkForInput": "0"}.items():
        if re.findall(r"^  " + key + r": (.*)$", text, re.M) != [value]:
            raise ValueError(f"Expected the disabled test fixture. Check the {key} field.")
    finished = included = False
    with log.open(encoding="utf-8-sig", errors="replace") as stream:
        for line in stream:
            if "injected fallback server" in line.lower():
                raise ValueError("The log indicates editor settings were injected into a build.")
            finished |= "Build Finished, Result: Success." in line
            included |= "DevAgentSettings.asset" in line and "%" in line
    if not finished or not included:
        raise ValueError("Expected a successful build log showing the fixture in packed assets.")


def check_stream(stream):
    tail = b""
    while block := stream.read(CHUNK):
        chunk = tail + block
        if any(marker in chunk for marker in MARKERS):
            raise ValueError("An editor-only marker reached the player. Keep this build private.")
        tail = chunk[-OVERLAP:]


def check_addressable(stream, web_extract):
    if not web_extract:
        raise ValueError("Use --web-extract to inspect packed Addressables.")
    with tempfile.TemporaryDirectory(prefix="BlockiverseAddressable-") as folder:
        root = Path(folder).resolve()
        # WebExtract writes beside its input. Use a private copy on both targets.
        bundle = root / "content.bundle"
        with bundle.open("xb") as target:
            shutil.copyfileobj(stream, target)
        subprocess.run([str(web_extract.resolve(strict=True)), str(bundle)], cwd=root,
                       check=True, capture_output=True, timeout=120)
        count = 0
        has_serialized_data = False
        for path in root.rglob("*"):
            if not path.is_file():
                continue
            if not path.resolve().is_relative_to(root):
                raise ValueError("Unexpected link outside the unpacked bundle.")
            with path.open("rb") as packed:
                check_stream(packed)
            count += 1
            has_serialized_data |= path.name.startswith("CAB-") and not path.suffix and path.stat().st_size > 0
        if not has_serialized_data:
            raise ValueError("Expected an unpacked Addressables asset file.")
        return count


def check_tree(root, web_extract=None):
    count = 0
    resources = False
    for path in root.rglob("*"):
        if not path.is_file():
            continue
        if not path.resolve().is_relative_to(root):
            raise ValueError("Unexpected link outside the build directory.")
        with path.open("rb") as stream:
            if path.suffix.lower() == ".bundle":
                count += check_addressable(stream, web_extract)
            else:
                check_stream(stream)
                count += 1
        resources |= path.name == "resources.assets"
    if not resources:
        raise ValueError("Player resources were missing or still compressed.")
    return count


def check_apk(apk, web_extract):
    with tempfile.TemporaryDirectory(prefix="BlockiversePlayerCheck-") as folder:
        root = Path(folder).resolve()
        bundle = root / "data.unity3d"
        addressable_files = 0
        with zipfile.ZipFile(apk) as archive:
            entries = archive.infolist()
            if sum(info.filename == PAYLOAD for info in entries) != 1:
                raise ValueError("Expected one Unity data bundle.")
            for entry in entries:
                if entry.is_dir():
                    continue
                with archive.open(entry) as stream:
                    if entry.filename == PAYLOAD:
                        # Fixed target. Never use archive-supplied paths on disk.
                        with bundle.open("xb") as target:
                            shutil.copyfileobj(stream, target)
                    elif entry.filename.lower().endswith(".bundle"):
                        addressable_files += check_addressable(stream, web_extract)
                    else:
                        check_stream(stream)
        subprocess.run([str(web_extract.resolve(strict=True)), str(bundle)], cwd=root,
                       check=True, capture_output=True, timeout=120)
        return len(entries), check_tree(root, web_extract) + addressable_files


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, required=True, help="Disposable Unity project")
    parser.add_argument("--log", type=Path, required=True, help="Matching Unity build log")
    parser.add_argument("--player", type=Path, required=True, help="Linux player directory or APK")
    parser.add_argument("--web-extract", type=Path, help="Matching Unity tool for APKs and Addressables bundles")
    args = parser.parse_args()
    try:
        check_inputs(args.project, args.log)
        player = args.player.resolve(strict=True)
        if player.is_dir() and (player / "BlockiverseServer_Data").is_dir():
            count = check_tree(player, args.web_extract)
        elif player.suffix.lower() == ".apk" and args.web_extract:
            entries, count = check_apk(player, args.web_extract)
            print(f"Checked {entries} compressed entries.")
        else:
            raise ValueError("Supply a server build directory or an APK with --web-extract.")
    except (ValueError, OSError, subprocess.SubprocessError, zipfile.BadZipFile) as exc:
        parser.error(str(exc))
    print(f"No editor markers found in {count} player files including resources.assets.")


if __name__ == "__main__":
    main()
