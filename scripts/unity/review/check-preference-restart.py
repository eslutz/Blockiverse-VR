#!/usr/bin/env python3
"""Run two real Windows Editor processes using a unique test identity in a disposable copy."""

import argparse
import os
from pathlib import Path
import subprocess
import uuid

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
CASE = "BlockiversePreferenceRestartTests"
COMPANY = b"  companyName: Eric Slutz"
PRODUCT = b"  productName: Blockiverse VR"


def check(project, bash):
    project = project.resolve(strict=True)
    # An isolated checkout may test its own fixture before the changes reach the primary
    # checkout. Always compare settings with the primary project, including in that case.
    primary = ROOT.parent.parent if ROOT == project and ROOT.parent.name == ".tmp" else ROOT
    scratch = (primary / ".tmp").resolve(strict=True)
    if (os.name != "nt" or scratch.parent != primary or project.parent != scratch or
            project.samefile(primary) or not (project / "Library").is_dir()):
        raise ValueError("Use an imported, isolated Windows project immediately under .tmp")
    settings = project / "ProjectSettings/ProjectSettings.asset"
    runner = project / "scripts/unity/run-tests.sh"
    fixture = project / f"Assets/Blockiverse/Tests/PlayMode/{CASE}.cs"
    meta = fixture.with_name(fixture.name + ".meta")
    token = uuid.uuid4().hex
    archive = project / "Library" / ("Restart-" + token)
    lock = project / "Temp/UnityLockfile"
    for path in (settings, fixture, meta, runner, archive, lock):
        if path.resolve() != path or not path.is_relative_to(project):
            raise ValueError("Links or junctions are not supported")
    if (lock.exists() or fixture.exists() or meta.exists() or
            settings.samefile(primary / "ProjectSettings/ProjectSettings.asset")):
        raise RuntimeError("Use a closed project with independent settings and without the fixture")
    initial = settings.read_bytes()
    if initial.splitlines().count(COMPANY) != 1 or initial.splitlines().count(PRODUCT) != 1:
        raise ValueError("Expected the original Blockiverse VR identity")
    company = b"  companyName: Blockiverse Test"
    product = b"  productName: Preferences-" + token.encode("ascii")
    alternate = initial.replace(COMPANY, company, 1).replace(PRODUCT, product, 1)
    archive.mkdir()
    (archive / settings.name).write_bytes(initial)
    source = (HERE / fixture.name).read_bytes()
    print("Windows preference restart test, recovery copy at", archive, flush=True)
    try:
        with fixture.open("xb") as out:
            out.write(source)
        settings.write_bytes(alternate)
        for stage in ("Write", "Read"):
            if lock.exists() or product not in settings.read_bytes().splitlines():
                raise RuntimeError("The isolated editor must be closed and retain its test identity")
            print("Starting independent Unity process for", stage, flush=True)
            subprocess.run([bash, runner.as_posix(), "--platform", "PlayMode", "--filter", CASE,
                            "--results-name", "Preference" + stage], cwd=project, check=True,
                           env={**os.environ, "BLOCKIVERSE_TEST_PROFILE_ID": token,
                                "BLOCKIVERSE_TEST_PROFILE_PASS": stage})
    finally:
        if lock.exists():
            raise RuntimeError(f"Editor still open. Check isolated project and backup in {archive}")
        current = settings.read_bytes()
        if current == alternate:
            settings.write_bytes(initial)
        elif current != initial:
            if current.splitlines().count(company) != 1 or current.splitlines().count(product) != 1:
                raise RuntimeError(f"Unexpected settings. Check the copy in {archive}")
            settings.write_bytes(current.replace(company, COMPANY, 1).replace(product, PRODUCT, 1))
        if fixture.exists() and fixture.resolve() == fixture and fixture.read_bytes() == source:
            fixture.rename(archive / fixture.name)
            if meta.exists() and meta.resolve() == meta:
                meta.rename(archive / meta.name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path, help="Closed isolated copy under .tmp")
    parser.add_argument("--bash", default="C:/Program Files/Git/bin/bash.exe")
    args = parser.parse_args()
    check(args.project, args.bash)
