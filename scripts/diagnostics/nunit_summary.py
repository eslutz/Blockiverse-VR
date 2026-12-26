"""Enforce complete, passing diagnostic suites and retain named test coverage."""
import argparse
from collections import Counter
import sys
import xml.etree.ElementTree as ET


def results(path):
    root = ET.parse(path).getroot()
    cases = list(root.iter("test-case"))
    names = Counter(case.get("fullname") for case in cases)
    if not cases or None in names or "" in names or len(cases) != int(root.get("total", -1)):
        raise ValueError(f"{path}: missing, unnamed or uncounted tests")
    return root, cases, names


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report")
    parser.add_argument("--previous", help="Archived results for this suite")
    args = parser.parse_args()
    root, cases, names = results(args.report)
    print({k: root.get(k) for k in ("total", "passed", "failed", "skipped", "start-time", "end-time")})
    ok = root.get("result") == "Passed" and int(root.get("passed", -1)) == len(cases)
    for case in cases:
        if case.get("result") != "Passed":
            ok = False
            print("==", case.get("fullname"), case.get("result"), case.get("duration"))
            for tag in ("message", "stack-trace"):
                for message in case.iter(tag):
                    print((message.text or "").strip()[:1800])
    if args.previous:
        _, _, before = results(args.previous)
        missing = before - names
        print("missing since the previous gate:", sorted(missing.elements()) or "none",
              "| new:", sum((names - before).values()))
        ok = ok and not missing
    return 0 if ok else 1


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
