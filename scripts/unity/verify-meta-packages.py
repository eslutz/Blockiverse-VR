"""Check the pinned Meta package set and its contents without importing or extracting it.

The default gate needs a Git LFS checkout only. --cache also checks Unity's installed
registry packages. --archives verifies Meta's original npm tarballs and reconstructs
the expected installed files, including the NGO compatibility changes and editor-only agent safeguards.
When both sources are present, a failed integrity check names the files to inspect.
"""

import argparse
import base64
import hashlib
import json
import sys
import tarfile
from pathlib import Path, PurePosixPath

REGISTRY = "https://npm.developer.oculus.com"
CORE = "com.meta.xr.sdk.core"
PINS = Path(__file__).with_name("meta-package-integrity.json")
# These are the only files that differ from Meta's release. Require each change.
NGO = "Scripts/BuildingBlocks/MultiplayerBlocks/NGO/"
EDITOR = "Editor/BuildingBlocks/BlockData/MultiplayerBlocks/NGO/"
BRIDGE = "Editor/AgentBridge/AgentBridgeManager.cs"
AGENT_BUILD = "Editor/ImmersiveDebugger/DevAgent/DevAgentBuildProcessor.cs"
AGENT_SETTINGS = "Scripts/ImmersiveDebugger/DevAgent/RuntimeSettings.cs"
AGENT_EDITOR = "Editor/ImmersiveDebugger/DevAgent/Settings.cs"
PATCHED = {
    BRIDGE, AGENT_BUILD, AGENT_SETTINGS, AGENT_EDITOR,
    NGO + "NetworkGrabbableObject/TransferOwnershipNGO.cs",
    NGO + "PlayerNameTag/Scripts/PlayerNameTagSpawnerNGO.cs",
    NGO + "NetworkedAvatar/Scripts/AvatarSpawnerNGO.cs",
    NGO + "Colocation/Scripts/NetcodeGameObjectsMessenger.cs",
    NGO + "Colocation/Scripts/NetcodeGameObjectsNetworkData.cs",
    EDITOR + "Meta.XR.MultiplayerBlocks.NGO.Editor.asmdef",
    EDITOR + "NetworkManager/Scripts/NetworkManagerNGOSetupRules.cs",
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def patch_core(path, data):
    if path == AGENT_BUILD:
        # Keep the SDK license and stable .meta GUID. Omit the entire build hook.
        license, marker, _ = data.partition(b"using Meta.XR.AI.AgentBridge;")
        require(marker and b"RemoteAgentSettings.EnsureToken()" in data, "Review DevAgent build hook")
        return license + (b"// Blockiverse uses DevAgent only in the interactive editor.\n"
                          b"// Never copy the desktop agent's credential or address into player resources.\n")
    if path == AGENT_SETTINGS:
        marker = b"using UnityEngine;\n"
        alias = (b"\n// Resources assets can outlive an SDK upgrade. Ignore every saved DevAgent field in players,\n"
                 b"// including enabled, the remote endpoint, both tokens and the voice configuration reference.\n"
                 b"#if UNITY_EDITOR\nusing DevAgentField = UnityEngine.SerializeField;\n"
                 b"#else\nusing DevAgentField = System.NonSerializedAttribute;\n#endif\n")
        require(data.count(marker) == 1 and data.count(b"[SerializeField]") == 11,
                "Review DevAgent settings serialization")
        return data.replace(marker, marker + alias).replace(b"[SerializeField]", b"[DevAgentField]")
    if path == AGENT_EDITOR:
        initial = b"            if (RuntimeSettings.Instance == null)\n                return;\n\n            var dirty"
        guard = (b"            // A clean import or disabled assistant must not persist desktop credentials.\n"
                 b"            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess() ||\n"
                 b'                !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("BLOCKIVERSE_ENVIRONMENT_REVIEW")) ||\n'
                 b"                RuntimeSettings.Instance == null || !RuntimeSettings.Instance.Enabled)\n"
                 b"                return;\n\n            var dirty")
        panel = b"if (RuntimeSettings.Instance != null && string.IsNullOrEmpty(RuntimeSettings.Instance.AccessToken))"
        enabled = (b"if (RuntimeSettings.Instance != null && RuntimeSettings.Instance.Enabled &&\n"
                   b"                string.IsNullOrEmpty(RuntimeSettings.Instance.AccessToken))")
        require(data.count(initial) == 1 and data.count(panel) == 1, "Review DevAgent token synchronization")
        return data.replace(initial, guard).replace(panel, enabled)
    if path == BRIDGE:
        marker = b"            // Register cleanup handlers"
        guard = (b"            // Automated builds, imports and tests must not inherit an interactive editor's remote agent.\n"
                 b"            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess() ||\n"
                 b'                !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("BLOCKIVERSE_ENVIRONMENT_REVIEW")))\n'
                 b"                return;\n\n")
        require(data.count(marker) == 1, "Review the Agent Bridge startup hook")
        return data.replace(marker, guard + marker)
    return (data.replace(b"[ServerRpc(RequireOwnership = false)]",
                         b"[Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]")
            .replace(b"ServerRpcParams", b"RpcParams")
            .replace(b"ServerRPC(", b"ServerRpc(")
            .replace(b"Unity.Netcode.Editor", b"Unity.Netcode.GameObjects.Editor"))


def fingerprint(files):
    digest = hashlib.sha256()
    for path, checksum in sorted(files.items()):
        digest.update(path.encode("utf-8") + b"\0" + checksum)
    return digest.hexdigest()


def file_digest(name, data):
    # Git may convert newlines in the embedded copy. The Unity cache is byte-exact.
    if name == CORE and b"\0" not in data and b"\r\n" in data:
        try:
            data.decode("utf-8")
        except UnicodeError:
            pass
        else:
            data = data.replace(b"\r\n", b"\n")
    return hashlib.sha256(data).digest()


def archive_files(name, archive, sri):
    changed = set()
    files = {}
    with archive.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha512").digest()
        require("sha512-" + base64.b64encode(digest).decode() == sri, f"Wrong SRI for {archive}")
        stream.seek(0)
        with tarfile.open(fileobj=stream, mode="r|gz") as package:
            for member in package:
                if member.isdir():
                    continue
                path = member.name.removeprefix("package/")
                require(member.isfile() and member.name.startswith("package/") and path
                        and not PurePosixPath(path).is_absolute() and ".." not in PurePosixPath(path).parts
                        and "\\" not in path and path not in files, f"Unexpected entry {member.name}")
                # Unity consumes this registry envelope and leaves it out of PackageCache.
                if name != CORE and path == ".attestation.p7m":
                    continue
                with package.extractfile(member) as item:
                    data = item.read()
                if name == CORE and path in PATCHED:
                    patched = patch_core(path, data)
                    require(patched != data, f"Revisit unneeded Core patch {path}")
                    changed.add(path)
                    data = patched
                files[path] = file_digest(name, data)
    if name == CORE:
        require(changed == PATCHED, f"Missing embedded patches {PATCHED - changed}")
    return files


def installed_files(name, folder):
    files = {}
    for path in folder.rglob("*"):
        require(not path.is_symlink(), f"Unexpected symlink {path}")
        if path.is_file():
            key = path.relative_to(folder).as_posix()
            files[key] = file_digest(name, path.read_bytes())
    return files


def check_installed(folder, actual, pinned, original=None):
    if fingerprint(actual) == pinned:
        return
    hint = "Check local edits and Git LFS materialization."
    if original is None:
        hint += " Supply --archives with the original pinned tarballs to list differences."
    else:
        # Compare against authenticated, patched sources only. Never ignore
        # editor rewrites, restore a file or print its potentially private contents.
        changes = [
            ("missing", original.keys() - actual.keys()),
            ("extra", actual.keys() - original.keys()),
            ("changed", {k for k in actual.keys() & original.keys() if actual[k] != original[k]}),
        ]
        for category, paths in changes:
            if not paths:
                continue
            names = ", ".join(ascii(p) for p in sorted(paths)[:16])
            suffix = " (first 16)" if len(paths) > 16 else ""
            hint += f" {len(paths)} {category}{suffix}: {names}."
    raise ValueError(f"Contents differ in {folder}. {hint}")


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def verify(project, cache=None, archives=None):
    packages = project / "Packages"
    manifest = read(packages / "manifest.json")
    locked = read(packages / "packages-lock.json")["dependencies"]
    pins = read(PINS)
    origins = [entry["url"] for entry in manifest["scopedRegistries"]
               if any(scope == "com.meta" or scope.startswith("com.meta.") for scope in entry["scopes"])]
    require(origins == [REGISTRY], "Review Meta scoped registries")
    direct = manifest["dependencies"]
    expected = set(pins)
    require(CORE in expected and expected == {key for key in locked if key.startswith("com.meta.")},
            "Update pins for the changed Meta package set")
    require(not {key for key in direct if key.startswith("com.meta.")} - expected,
            "Unpinned Meta dependency in manifest")
    for name, pin in pins.items():
        version = pin["version"]
        lock = locked[name]
        reference = "file:" + CORE if name == CORE else version
        require(lock["version"] == reference, f"Wrong version in lock for {name}")
        if lock["depth"] == 0 or name in direct:
            require(direct.get(name) == reference and lock["depth"] == 0,
                    f"Direct dependency mismatch for {name}")
        folder = None
        if name == CORE:
            require(lock["source"] == "embedded" and lock["depth"] == 0, "Expected embedded Meta Core")
            folder = packages / CORE
        else:
            require(lock["source"] == "registry" and lock["url"] == REGISTRY, f"Wrong origin for {name}")
            if cache:
                candidates = [p for p in cache.glob(name + "@*") if p.is_dir()
                              and read(p / "package.json")["version"] == version]
                require(len(candidates) == 1, f"Expected one {name} {version} in {cache}")
                folder = candidates[0]
        checks = ["pin"]
        original = None
        if archives:
            archive = archives / f"{name}-{version}.tgz"
            original = archive_files(name, archive, pin["integrity"])
            require(fingerprint(original) == pin["treeSha256"], f"Archive tree differs for {name}")
        if folder:
            require(not folder.is_symlink(), f"Unexpected symlink {folder}")
            meta = read(folder / "package.json")
            require(meta["name"] == name and meta["version"] == version, f"Wrong package in {folder}")
            check_installed(folder, installed_files(name, folder), pin["treeSha256"], original)
            checks.append("installed")
        if original is not None:
            checks.append("archive")
        print(f"{name} {version} OK ({', '.join(checks)})")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, default=Path(__file__).resolve().parents[2])
    parser.add_argument("--cache", type=Path, help="Unity Library/PackageCache directory")
    parser.add_argument("--archives", type=Path, help="Directory of original <package>-<version>.tgz files")
    args = parser.parse_args()
    try:
        verify(args.project, args.cache, args.archives)
    except (ValueError, KeyError, OSError, tarfile.TarError) as error:
        sys.exit(f"Meta package verification failed: {error}")
