"""Licensed local validation. Results are written only after every gate passes."""
import hashlib
import json
import os
from pathlib import Path
import platform
import re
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


# Match native compiler and analyzer output from Unity's Editor and IL2CPP
# compilation. Normalize Windows paths before matching. Asset import and
# runtime warnings have no source diagnostic ID and are tracked separately.
DIAGNOSTIC = re.compile(
    r"(?:^|[/\s])(?P<path>(?:Assets|Library/PackageCache|Packages)/.+?\.cs)"
    r"\((?P<position>\d+,\d+(?:,\d+,\d+)?)\):\s*(?:warning|error)\s+"
    r"(?P<rule>[A-Z]+\d+)\s*:", re.IGNORECASE)


def generated(path):
    return "/Generated/" in path or path.endswith((".generated.cs", ".g.cs"))


def check_source(root):
    count = 0
    for path in root.rglob("*.cs"):
        if generated(path.as_posix()):
            continue
        count += 1
        text = path.read_text(encoding="utf-8-sig")
        if re.search(r"^[ ]*\t", text, re.MULTILINE):
            raise ValueError(f"Tab indentation in {path}")
        if re.search(r"^\s*#(?:if|elif)\b[^\n]*\bDEVELOPMENT_BUILD\b", text, re.MULTILINE):
            raise ValueError(f"Deprecated DEVELOPMENT_BUILD in {path}")
    if not count:
        raise ValueError("No project C# source files found")
    return count


def diagnostics(path, started_ns):
    checksum = fresh(path, started_ns)
    owned, external = set(), set()
    initialized = False
    with path.open(encoding="utf-8-sig", errors="replace") as log:
        for line in log:
            if "Initialize engine version:" in line:
                initialized = True
            if ": warning " not in line and ": error " not in line:
                continue
            match = DIAGNOSTIC.search(line.replace("\\", "/"))
            if match is None:
                continue
            source = match["path"]
            project = source.startswith("Assets/Blockiverse/") and not generated(source)
            (owned if project else external).add(f'{source}({match["position"]}) {match["rule"]}')
    if not initialized:
        raise ValueError(f"Missing Unity initialization in {path.name}")
    # Baseline is zero owned compiler warnings. No wildcard exemptions.
    if owned:
        raise ValueError(f"Project diagnostics in {path.name}: " + ", ".join(sorted(owned)))
    return dict(log_sha256=checksum, project=0, vendor_or_generated=len(external))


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

    source_count = check_source(ROOT / "Assets/Blockiverse")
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
    os.environ["UNITY_TEST_DIAGNOSTIC_LOGS"] = "1"
    run(bash, "scripts/unity/run-tests.sh", "--platform", "all", "--results-dir", str(results))
    suites = {key: report(results / (key + ".xml"), key, started) for key in PROBES}
    compiler = {key: diagnostics(results / (key + ".log"), started) for key in PROBES}
    android_log = results / "Android.log"
    if android_log.exists():
        android_log.replace(android_log.with_suffix(".log.previous"))
    os.environ["UNITY_BUILD_LOG"] = str(android_log)
    build_started = time.time_ns()
    run(bash, "scripts/unity/build-development-apk.sh", str(apk))
    compiler["Android"] = diagnostics(android_log, build_started)
    checksum = package(apk, build_started)
    run(*py, "scripts/unity/review/check_resident_builds.py", "--ordinary", str(apk),
        "--web-extract", str(extract))
    if git("rev-parse", "HEAD") != revision:
        raise ValueError("Checkout changed during validation")
    data = dict(commit=revision, dirty_at_start=bool(status), patch_sha256=changes, dirty_at_end=bool(git("status", "--porcelain")),
                started_ns=started, finished_ns=time.time_ns(), platform=platform.platform(),
                python=platform.python_version(), unity=Path("ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0],
                packages_sha256=fresh(Path("Packages/packages-lock.json"), 0),
                csharp_sources=source_count, compiler=compiler,
                tests=suites, apk=dict(filename=apk.name, sha256=checksum, resources_verified=True))
    draft = receipt.with_suffix(".tmp")
    draft.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
    draft.replace(receipt)
    print(f"Review receipt {receipt}")


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())
