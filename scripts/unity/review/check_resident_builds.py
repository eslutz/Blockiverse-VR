"""Check the two local Quest builds against the current audio resource tree.

Run after the Unity build gate has verified the manifest, permissions and signing.
Supply only your own builds and the same editor's WebExtract executable.
"""

import argparse
import mmap
import re
import shutil
import subprocess
import tempfile
import zipfile
from pathlib import Path

GAME = Path(__file__).resolve().parents[3] / "Assets/Blockiverse"
PAYLOAD = "assets/bin/Data/data.unity3d"
METADATA = "assets/bin/Data/Managed/Metadata/global-metadata.dat"
VAULT = b"dev.blockiverse.pilot.ResidentVault"
SPEECH = re.compile(rb"speech/[a-z0-9_]+/[a-z0-9_]+")
CUE = re.compile(rb"fieldsounds/[a-z0-9_]+")


def audio_keys(resources):
    groups = []
    for name, pattern in (("Speech", SPEECH), ("FieldSounds", CUE)):
        keys = set()
        for wav in (resources / name).rglob("*.wav"):
            key = wav.relative_to(resources).with_suffix("").as_posix().lower().encode()
            if not pattern.fullmatch(key) or key in keys:
                raise ValueError(f"Ambiguous or invalid Unity resource path in {name}.")
            keys.add(key)
        if not keys:
            raise ValueError(f"No WAV files found in {name}.")
        groups.append(keys)
    return groups


def check_index(index, expected):
    index = index.lower()
    for name, pattern, keys in zip(
        ("speech", "field sounds"), (SPEECH, CUE), expected, strict=True
    ):
        actual = set(pattern.findall(index))
        if actual != keys:
            raise ValueError(
                f"Incorrect {name} paths. Missing {len(keys - actual)}, stale {len(actual - keys)}."
            )


def check_code(archive, private):
    entries = archive.namelist()
    if (
        len(entries) != len(set(entries))
        or entries.count(PAYLOAD) != 1
        or entries.count(METADATA) != 1
    ):
        raise ValueError(
            "Expected unique entries, one Unity data bundle and IL2CPP metadata."
        )
    if any(
        name.lower().endswith((".pem", ".key", ".sqlite", ".env")) for name in entries
    ):
        raise ValueError(
            "Unexpected key, database or configuration file. Keep this build private."
        )
    metadata = archive.read(METADATA)
    if b"NpcRelationshipState" not in metadata:
        raise ValueError("Resident relationship code missing.")
    dex_marker = VAULT.replace(b".", b"/")
    has_vault = any(
        dex_marker in archive.read(name) for name in entries if name.endswith(".dex")
    )
    if has_vault != private or any(
        (key in metadata) != private for key in (VAULT, b"NpcMemoryBook")
    ):
        raise ValueError("Mismatched private memory or Android vault code.")


def check_motion(root, index, bank):
    if b"people/speech_timing" not in index.lower() or not bank.startswith(b"BVM1"):
        raise ValueError("Missing speech timing resource.")
    for path in root.rglob("*.assets"):
        if not path.resolve().is_relative_to(root) or path.stat().st_size < len(bank):
            continue
        with (
            path.open("rb") as f,
            mmap.mmap(f.fileno(), 0, access=mmap.ACCESS_READ) as data,
        ):
            if data.find(bank) >= 0:
                return
    raise ValueError("The APK does not contain the reviewed timing tracks.")


def check_apk(path, private, web_extract, expected):
    with (
        zipfile.ZipFile(path) as archive,
        tempfile.TemporaryDirectory(prefix="BlockiverseAudio-") as folder,
    ):
        check_code(archive, private)
        root = Path(folder).resolve()
        bundle = root / "data.unity3d"
        with archive.open(PAYLOAD) as source, bundle.open("xb") as target:
            shutil.copyfileobj(source, target)
        subprocess.run(
            [str(web_extract), str(bundle)],
            cwd=root,
            timeout=120,
            check=True,
            capture_output=True,
        )
        indices = list(root.rglob("globalgamemanagers"))
        if len(indices) != 1 or not indices[0].resolve().is_relative_to(root):
            raise ValueError("Missing or ambiguous Unity resource index.")
        index = indices[0].read_bytes()
        check_index(index, expected)
        check_motion(
            root, index, (GAME / "UI/Resources/People/speech_timing.bytes").read_bytes()
        )
    print(
        f"{path.name} passed with {len(expected[0])} timed speech clips and {len(expected[1])} field sounds."
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--web-extract",
        type=Path,
        required=True,
        help="Unity Editor Data/Tools/WebExtract",
    )
    parser.add_argument("--ordinary", type=Path, required=True)
    parser.add_argument("--private", type=Path, required=True)
    args = parser.parse_args()
    try:
        tool = args.web_extract.resolve(strict=True)
        keys = audio_keys(GAME / "Audio/Resources")
        check_apk(args.ordinary, False, tool, keys)
        check_apk(args.private, True, tool, keys)
    except (
        ValueError,
        OSError,
        zipfile.BadZipFile,
        subprocess.SubprocessError,
    ) as error:
        parser.exit(1, f"Resident build verification failed. {error}\n")


if __name__ == "__main__":
    main()
