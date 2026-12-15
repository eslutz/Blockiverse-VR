"""Regression checks for the local Unity gate. Uses no Unity processes."""

from contextlib import redirect_stderr, redirect_stdout
import io
import os
from pathlib import Path
import runpy
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET


CHECK = runpy.run_path(str(Path(__file__).with_name("check-test-suites.py")))


class TestUnityReports(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        self.baseline = self.folder / "counts.json"
        for platform in ("EditMode", "PlayMode"):
            self.report(platform)

    def check(self, *args):
        out = io.StringIO()
        with patch.object(sys, "argv", ["check", "--results-dir", str(self.folder), *args]):
            with redirect_stdout(out), redirect_stderr(out):
                return CHECK["main"]()

    def report(self, platform, *, filtered=False, missing=False, failed=False):
        names = sorted(CHECK["EXPECTED_ASSEMBLIES"][platform])
        if missing:
            names.pop()
        total = len(names)
        root = ET.Element("test-run", total=str(total), passed=str(total - int(failed)),
                          result="Failed(Child)" if failed else "Passed", failed=str(int(failed)))
        case = ET.SubElement(root, "test-suite")
        ET.SubElement(ET.SubElement(case, "properties"), "property", name="platform", value=platform)
        for name in names:
            suite = ET.SubElement(case, "test-suite", type="Assembly", name=name,
                                  testcasecount="2" if filtered else "1")
            ET.SubElement(suite, "test-case", result="Failed" if failed and name == names[-1] else "Passed")
        path = self.folder / (platform + ".xml")
        ET.ElementTree(root).write(path, encoding="utf-8")
        return path

    def test_full_report_round_trips(self):
        self.assertEqual(0, self.check("--record", "--against", str(self.baseline)))
        self.assertEqual(0, self.check("--exact", "--against", str(self.baseline)))

    def test_partial_or_failed_report_cannot_replace_a_baseline(self):
        for flag in ("filtered", "missing", "failed"):
            with self.subTest(flag=flag):
                self.baseline.write_text("previous")
                self.report("PlayMode", **{flag: True})
                self.assertEqual(1, self.check("--record", "--against", str(self.baseline)))
                self.assertEqual("previous", self.baseline.read_text())

    def test_filtered_report_still_requires_the_right_platform_and_real_cases(self):
        report = self.report("PlayMode", filtered=True, missing=True)
        self.assertEqual(0, self.check("--filtered", "--report", "PlayMode", str(report)))
        self.assertEqual(1, self.check("--filtered", "--report", "EditMode", str(report)))
        # A copied header cannot stand in for actual executed cases.
        doc = ET.parse(report)
        assembly = doc.find(".//test-suite[@type='Assembly']")
        assembly.remove(assembly.find("test-case"))
        doc.write(report)
        self.assertEqual(1, self.check("--filtered", "--report", "PlayMode", str(report)))

    def test_distinct_performance_reports_and_no_stale_results_after_an_early_exit(self):
        bash = os.environ.get("GIT_BASH") if os.name == "nt" else shutil.which("bash")
        if not bash:
            self.skipTest("Set GIT_BASH on Windows to run the shell integration test.")
        stub = self.folder / "test editor.sh"
        stub.write_bytes(b"""#!/usr/bin/env bash
set -eu
while [ "$#" -gt 0 ]; do
    case "$1" in
        -testResults) xml="$2"; shift ;;
        -perfTestResults) perf="$2"; shift ;;
    esac
    shift
done
[ "$xml" = "$EXPECT_XML" ] && [ "$perf" = "$EXPECT_PERF" ] || exit 1
exit 39
""")
        stub.chmod(0o700)
        output = self.folder / "result files"
        output.mkdir()
        prefix = output / "host-EditMode"
        env = dict(os.environ, UNITY_EDITOR=stub.as_posix(), EXPECT_XML=prefix.as_posix() + ".xml",
                   EXPECT_PERF=prefix.as_posix() + "-performance.json")
        reports = [output / ("host-" + platform + ext) for platform in ("EditMode", "PlayMode")
                   for ext in (".xml", "-performance.json", "-performance.json.tmp")]
        for path in reports:
            path.write_text("stale")
        sibling = output / "guest-PlayMode-performance.json"
        sibling.write_text("guest")
        run = subprocess.run([bash, Path(__file__).with_name("run-tests.sh").resolve().as_posix(),
                              "--results-name", "host", "--results-dir", output.as_posix()],
                             env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        self.assertEqual(run.returncode, 39, run.stdout)
        for path in reports:
            self.assertFalse(path.exists())
            self.assertEqual(Path(str(path) + ".previous").read_text(), "stale")
        self.assertEqual(sibling.read_text(), "guest")

    def test_failed_truncated_and_missing_files(self):
        report = self.report("EditMode", failed=True)
        self.assertEqual(1, self.check("--filtered", "--report", "EditMode", str(report)))
        report.write_text('<test-run result="Passed" passed="1" failed="0">')
        self.assertEqual(1, self.check())
        report.unlink()
        self.assertEqual(66, self.check())


if __name__ == "__main__":
    unittest.main()
