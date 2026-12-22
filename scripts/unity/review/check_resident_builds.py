"""Verify an ordinary Quest APK and, optionally, a separate private development APK.

Run after the Unity build gate has verified the manifest, permissions and signing.
Supply only your own builds and the same editor's WebExtract executable.
Compressed development players use WebExtract. The normal release player
stores serialized assets directly in the APK, sometimes split into parts.
"""

import argparse
import mmap
import re
import shutil
import struct
import subprocess
import tempfile
import zipfile
from collections import Counter
from pathlib import Path

GAME = Path(__file__).resolve().parents[3] / "Assets/Blockiverse"
DATA = "assets/bin/Data/"
PAYLOAD = DATA + "data.unity3d"
INDEX = "globalgamemanagers"
METADATA = "assets/bin/Data/Managed/Metadata/global-metadata.dat"
VAULT = b"dev.blockiverse.pilot.ResidentVault"
PRIVATE_SCRIPTS = (b"NpcMemoryBook", b"NpcStoryInvite", b"NpcSpeechGate", b"NpcDuplexBuffer", b"NpcHoldRecording")
PRIVATE_DATA = (
    b"dev.blockiverse.pilot.", b"dev/blockiverse/pilot/", b"story-invite.json",
    b".npc-alpha.json", b"127.0.0.1:874", b"api.openai.com", b"OpenAI sharing",
    b"BEGIN PRIVATE KEY", b"sk-proj-",
)
PRIVATE_CODE = PRIVATE_DATA + PRIVATE_SCRIPTS
PRIVATE_FILE = re.compile(
    r"(?i)(?:^|/)(?:\.env(?:\..*)?|story-invite\.json|\.npc-alpha\.json|"
    r"[^/]+\.(?:pem|key|sqlite3?|gguf|onnx|pt))$"
)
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
    # Unity 6 globalgamemanagers entries are a length-prefixed string, padded
    # to four bytes, then a file ID and a 64-bit object ID. Matching only path
    # substrings would accept renamed clips and duplicate or null references.
    paths, references = set(), set()
    for hit in re.finditer(rb"(?:speech|fieldsounds|people)/", index, re.IGNORECASE):
        start = hit.start()
        if start < 4 or start % 4:
            raise ValueError("Misaligned Unity resource key.")
        size = int.from_bytes(index[start - 4:start], "little")
        end = start + size
        ref = end + (-size % 4)
        if size <= len(hit[0]) or ref + 12 > len(index) or any(index[end:ref]):
            raise ValueError("Malformed Unity resource entry.")
        key = index[start:end].lower()
        pointer = struct.unpack_from("<iq", index, ref)
        if key in paths or pointer in references or not pointer[1]:
            raise ValueError("Duplicate or missing Unity resource reference.")
        paths.add(key)
        references.add(pointer)

    for name, keys in zip((b"speech", b"fieldsounds"), expected, strict=True):
        actual = {key for key in paths if key.startswith(name + b"/")}
        if actual != keys:
            raise ValueError(
                f"Incorrect {name.decode()} paths. Missing {len(keys - actual)}, stale {len(actual - keys)}."
            )
    return paths


def check_code(archive, private):
    entries = archive.namelist()
    if len(entries) != len(set(entries)):
        raise ValueError("Duplicate APK entries.")
    if METADATA not in entries:
        raise ValueError("Missing IL2CPP metadata.")
    loose = DATA + INDEX in entries or DATA + INDEX + ".split0" in entries
    if (PAYLOAD in entries) == loose:
        raise ValueError("Expected exactly one Unity bundle or loose resource index.")
    if any(PRIVATE_FILE.search(name) for name in entries):
        raise ValueError("Unexpected enrollment, credential, model or ledger in APK.")
    metadata = archive.read(METADATA)
    if b"NpcRelationshipState" not in metadata:
        raise ValueError("Resident relationship code missing.")
    dex = [archive.read(name) for name in entries if name.lower().endswith(".dex")]
    if not private:
        if any(marker in code for code in (metadata, *dex) for marker in PRIVATE_CODE):
            raise ValueError("Mismatched ordinary APK containing private dialogue code.")
        return

    if not any(VAULT.replace(b".", b"/") in code for code in dex) or not all(
        key in metadata for key in (VAULT, b"NpcMemoryBook")
    ):
        raise ValueError("Mismatched private memory or Android vault code.")


def loose_assets(archive):
    """Group Unity's loose serialized files without using APK names as output paths."""
    groups = {}
    for item in archive.infolist():
        if not item.filename.startswith(DATA):
            continue
        leaf = item.filename[len(DATA):]
        if "/" in leaf or "\\" in leaf:
            continue
        name, split, suffix = leaf.partition(".split")
        # Unity writes individual Resources assets under 32-digit GUIDs.
        # Streaming media (.resource, .resS) isn't serialized object data.
        if name != INDEX and not name.endswith(".assets") and not re.fullmatch("[a-fA-F0-9]{32}", name):
            continue
        if not item.file_size:
            raise ValueError("Empty Unity asset or split part.")
        if split and not re.fullmatch("0|[1-9][0-9]{0,8}", suffix):
            raise ValueError("Malformed Unity split part number.")
        parts = groups.setdefault(name, {})
        number = int(suffix) if split else None
        if number in parts:
            raise ValueError("Duplicate Unity asset part.")
        parts[number] = item
    return groups


def extract_player(archive, root, web_extract):
    groups = loose_assets(archive)
    if PAYLOAD in archive.namelist():
        if groups:
            raise ValueError("Mixed bundled and loose Unity assets.")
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
        return
    if INDEX not in groups:
        raise ValueError("Missing loose Unity resource index.")
    for i, (name, parts) in enumerate(groups.items()):
        if None in parts:
            if len(parts) != 1:
                raise ValueError("Mixed whole and split Unity asset.")
            ordered = [parts[None]]
        else:
            if set(parts) != set(range(len(parts))):
                raise ValueError("Missing Unity split part.")
            ordered = [parts[n] for n in range(len(parts))]
        # Only these two files have special roles in the checks below.
        # Stage every other object as an asset for both privacy and cast checks.
        output = f"object-{i}.assets"
        if name == INDEX:
            output = INDEX
        elif name == "globalgamemanagers.assets":
            output = "globalgamemanagers.assets"
        with (root / output).open("xb") as target:
            for part in ordered:
                with archive.open(part) as source:
                    shutil.copyfileobj(source, target)


def check_ordinary_resources(root):
    # Unity can serialize TextAssets and configuration outside IL2CPP metadata.
    # Scan the unpacked assets, never print any matched values.
    for path in root.rglob("*"):
        if path.suffix.lower() != ".assets" and path.name != "globalgamemanagers":
            continue
        if not path.resolve().is_relative_to(root):
            raise ValueError("Unexpected link in the unpacked player.")
        if not path.is_file() or not path.stat().st_size:
            continue
        # Unity retains MonoScript names in globalgamemanagers.assets even after
        # preprocessing removes the class. Verify compiled types in IL2CPP above.
        markers = PRIVATE_DATA if path.name == "globalgamemanagers.assets" else PRIVATE_CODE
        with (
            path.open("rb") as source,
            mmap.mmap(source.fileno(), 0, access=mmap.ACCESS_READ) as data,
        ):
            if any(data.find(marker) >= 0 for marker in markers):
                raise ValueError("Unexpected private dialogue data in ordinary Unity resources.")


def check_cast_assets(root, paths, speech, people):
    # The cue sheet is the set of currently active recordings. Development
    # can preview pending stories. The separate release gate requires every
    # story take and verifies the timing bank against its approved WAV.
    cues = (people / "performances.txt").read_bytes()
    active = [b"speech/" + row.split(b" ", 1)[0] for row in cues.splitlines()]
    if set(active) != speech or len(active) != len(speech):
        raise ValueError("The active speech keys and performance index disagree.")
    bank = (people / "speech_timing.bytes").read_bytes()
    if not bank.startswith(b"BVM1"):
        raise ValueError("Missing speech timing resource.")
    pending = {
        b"performances": cues,
        b"speech_timing": bank,
        b"stories": (people / "stories.json").read_bytes(),
    }
    for name, content in pending.items():
        if b"people/" + name not in paths or not content:
            raise ValueError(f"Missing People/{name.decode()} resource.")

    # Match a TextAsset's complete, length-prefixed name and content. Checkouts
    # can have different line endings. Binary timing must match byte for byte.
    for path in root.rglob("*.assets"):
        if not path.resolve().is_relative_to(root) or not path.is_file() or not path.stat().st_size:
            continue
        with (
            path.open("rb") as source,
            mmap.mmap(source.fileno(), 0, access=mmap.ACCESS_READ) as data,
        ):
            for name, content in list(pending.items()):
                tag = struct.pack("<I", len(name)) + name + bytes(-len(name) % 4)
                versions = [content]
                if name != b"speech_timing":
                    lf = content.replace(b"\r\n", b"\n")
                    versions = [lf, lf.replace(b"\n", b"\r\n")]
                if any(data.find(tag + struct.pack("<I", len(blob)) + blob) >= 0 for blob in versions):
                    del pending[name]
        if not pending:
            return
    raise ValueError("Missing or stale packaged People/" + next(iter(pending)).decode())


def check_game_assets(archive, root):
    """Check linked IL2CPP types and serialized project resources separately."""
    metadata = archive.read(METADATA)
    for component in (b"BlockiverseInputRig", b"BlockiversePlayerBodyManipulator",
                      b"VoxelWorldRenderer", b"PointerReticle", b"NpcWorldPresenter"):
        if component not in metadata:
            raise ValueError(f"Missing linked component {component.decode()}")
    documents = {path.stem.encode() for path in (GAME / "UI/Documents").glob("*.uxml")}
    if not documents:
        raise ValueError("Missing project UI documents")
    missing = documents | {b"bv-station-pin", b"bv-save-list", b"blockiverse_block_atlas"}
    for path in root.rglob("*.assets"):
        if not path.stat().st_size:
            continue
        with path.open("rb") as stream, mmap.mmap(stream.fileno(), 0, access=mmap.ACCESS_READ) as data:
            missing = {name for name in missing if data.find(name) < 0}
        if not missing:
            return
    raise ValueError(f"Missing serialized UI or atlas resources {sorted(missing)}")


def check_apk(path, private, web_extract, expected):
    with (
        zipfile.ZipFile(path) as archive,
        tempfile.TemporaryDirectory(prefix="BlockiverseAudio-") as folder,
    ):
        check_code(archive, private)
        root = Path(folder).resolve()
        extract_player(archive, root, web_extract)
        indices = list(root.rglob("globalgamemanagers"))
        if len(indices) != 1 or not indices[0].resolve().is_relative_to(root):
            raise ValueError("Missing or ambiguous Unity resource index.")
        index = indices[0].read_bytes()
        paths = check_index(index, expected)
        if not private:
            check_ordinary_resources(root)
        check_cast_assets(root, paths, expected[0], GAME / "UI/Resources/People")
        check_game_assets(archive, root)
    # check_index has just established exact set equality with the packaged clips.
    counts = Counter(key.split(b"/")[1].decode("ascii") for key in expected[0])
    print(
        f"{path.name} packaged speech by resident: "
        + ", ".join(f"{key}={counts[key]}" for key in sorted(counts))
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
    parser.add_argument("--private", type=Path, help="Optional separate development pilot")
    args = parser.parse_args()
    try:
        tool = args.web_extract.resolve(strict=True)
        keys = audio_keys(GAME / "Audio/Resources")
        check_apk(args.ordinary, False, tool, keys)
        if args.private:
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
