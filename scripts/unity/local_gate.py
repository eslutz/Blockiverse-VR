"""Licensed local validation. Results are written only after every gate passes."""
import hashlib
import json
import os
from pathlib import Path
import platform
import runpy
import subprocess
import sys
import time
import xml.etree.ElementTree as ET
import zipfile


ROOT = Path(__file__).resolve().parents[2]
HERE = ROOT / "scripts/unity"
CHECK = runpy.run_path(str(HERE / "check-test-suites.py"))
PROBES = {
    "EditMode": ("InterruptedGenerationNeverCombinesTerrainPopulationAndPossessions",
                 "ReadinessAgreesWithExecutionForAllImmediateRecipes",
                 "EveryTimedRecipeFitsItsRuntimeStationAndProducesTheListedOutput",
                 "AuditSurvivalWorldOffersEveryRecipePath", "PanelSettingsRenderInWorldSpace",
                 "PersistentFoliageSurvivesClipboardDeletionAndReplayAndRejectsStateConflicts"),
    "PlayMode": ("LateJoinAndResyncRestoreSimulationAtTheBlockSequence",
                 "EditingAndSimulationShareOneFrameBudget",
                 "NetworkedStationSmeltingStaysHostAuthoritative",
                 "HostileWakesSleeperMidBatchWithFullWarningAndStopsRepeatSleep"),
}


def fresh(path, started_ns):
    stat = path.stat()
    if stat.st_size == 0 or stat.st_mtime_ns < started_ns:
        raise ValueError(f"Empty or stale validation artifact {path.name}")
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def report(path, suite, started_ns):
    checksum = fresh(path, started_ns)
    assemblies, count, passed = CHECK["read_suites"](path, suite, False)
    if count != passed:
        raise ValueError(f"{suite} contains skipped tests. Use a graphics-enabled editor.")
    if set(assemblies) != CHECK["EXPECTED_ASSEMBLIES"][suite]:
        raise ValueError(f"Unexpected {suite} discovery {sorted(assemblies)}")
    tests = ET.parse(path).findall(".//test-case")
    for method in PROBES[suite]:
        matches = [case for case in tests if case.get("methodname") == method]
        required = 5 if method == "AuditSurvivalWorldOffersEveryRecipePath" else 1
        if len(matches) < required or any(case.get("result") != "Passed" for case in matches):
            raise ValueError(f"Missing or unsuccessful probe {method}")
    return dict(total=count, passed=passed, assemblies=assemblies, sha256=checksum,
                ignored=[c.get("fullname") for c in tests if c.get("result") == "Skipped"])


def package(path, started_ns):
    checksum = fresh(path, started_ns)
    with zipfile.ZipFile(path) as apk:
        for member in ("AndroidManifest.xml", "classes.dex", "lib/arm64-v8a/libunity.so",
                       "lib/arm64-v8a/libil2cpp.so"):
            if not apk.getinfo(member).file_size:
                raise ValueError(f"Empty APK member {member}")
        if apk.testzip() is not None:
            raise ValueError("APK failed CRC verification")
    return checksum


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, text=True).strip()


def main(apk):
    os.chdir(ROOT)
    results = Path(os.environ.get("UNITY_TEST_RESULTS_DIR", ROOT / "TestResults/Unity")).resolve()
    results.mkdir(exist_ok=True, parents=True)
    receipt = results / "validation.json"
    if receipt.exists():
        receipt.replace(receipt.with_suffix(".previous.json"))
    editor = Path(os.environ["UNITY_EDITOR"]).resolve(strict=True)
    tools = editor.parent / "Data/Tools"
    extract = tools / ("WebExtract.exe" if os.name == "nt" else "WebExtract")
    if sys.platform == "darwin":
        extract = editor.parent.parent / "Tools/WebExtract"
    bash = os.environ.get("GIT_BASH", "bash")
    py = [sys.executable, "-B"]
    revision = git("rev-parse", "HEAD")
    status = git("status", "--porcelain")
    changes = hashlib.sha256(subprocess.check_output(["git", "diff", "--binary", "HEAD"])).hexdigest()
    started = time.time_ns()

    def run(*args):
        subprocess.run(args, check=True, cwd=ROOT)

    run(bash, "scripts/check-alpha-protocol.sh")
    for check in ("server/check-config-keys.py", "unity/verify-meta-packages.py",
                  "unity/check-netcode-config-parity.py", "unity/review/check_urp_resources.py",
                  "audio/validate-audio-assets.py", "unity/test_unity_results.py", "unity/test_local_gate.py"):
        run(*py, "scripts/" + check)
    run(*py, "scripts/npc_dialogue/recordings.py", "--release")
    run(*py, "-m", "unittest", "discover", "-s", "scripts/unity/review", "-p", "test_resident_builds.py")
    for target, scene in (("Android", "Boot"), ("LinuxStandalone64", "Server")):
        run(*py, "scripts/unity/check-prefab-assemblies.py", "--platform", target,
            "--asset", f"Assets/Blockiverse/Scenes/{scene}.unity")
    os.environ.setdefault("UNITY_EDITMODE_NOGRAPHICS", "0")
    run(bash, "scripts/unity/run-tests.sh", "--platform", "all", "--results-dir", str(results))
    suites = {key: report(results / (key + ".xml"), key, started) for key in PROBES}
    build_started = time.time_ns()
    run(bash, "scripts/unity/build-development-apk.sh", str(apk))
    checksum = package(apk, build_started)
    run(*py, "scripts/unity/review/check_resident_builds.py", "--ordinary", str(apk),
        "--web-extract", str(extract))
    if git("rev-parse", "HEAD") != revision:
        raise ValueError("Checkout changed during validation")
    data = dict(commit=revision, dirty_at_start=bool(status), patch_sha256=changes, dirty_at_end=bool(git("status", "--porcelain")),
                started_ns=started, finished_ns=time.time_ns(), platform=platform.platform(),
                python=platform.python_version(), unity=Path("ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0],
                packages_sha256=fresh(Path("Packages/packages-lock.json"), 0),
                tests=suites, apk=dict(filename=apk.name, sha256=checksum, resources_verified=True))
    draft = receipt.with_suffix(".tmp")
    draft.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
    draft.replace(receipt)
    print(f"Review receipt {receipt}")


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())
