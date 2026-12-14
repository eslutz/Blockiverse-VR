"""Compare two Meta XR Project Setup exports from a Blockiverse Android checkout.

This checks coverage and reproducibility only. Review open items separately.
"""
import argparse
from collections import Counter
import json
from pathlib import Path


def read_report(path):
    report = json.loads(path.read_text(encoding="utf-8-sig"))
    if report["buildTargetGroup"] != "Android":
        raise ValueError(f"{path.name} is not an Android export.")
    tasks = report["tasksStatus"]
    by_id = {task["uid"]: task for task in tasks}
    if len(by_id) != len(tasks) or not all(by_id):
        raise ValueError(f"{path.name} has missing or duplicate task IDs.")
    if any(type(task["isDone"]) is not bool for task in tasks):
        raise ValueError(f"{path.name} has non-boolean setup results.")

    # Core registers these tasks conditionally on PackageList, which can
    # finish after the synchronous CLI export. Even two exports can race.
    packages = [t["message"] for t in tasks if t["group"] == "Packages"]
    features = [t["message"] for t in tasks if t["group"] == "Features"]
    for term, messages in (("OpenXR", packages), ("XR Plug-in Management", packages),
                           ("Data Use Checkup", features), ("application ID", features)):
        if not any(term in msg for msg in messages):
            raise ValueError(f"{path.name} lacks the {term} check. "
                             "Repeat after package resolution or review the SDK task list.")
    return report, by_id


def compare(first, second):
    a, before = read_report(first)
    b, after = read_report(second)
    if a["unityVersion"] != b["unityVersion"] or a["projectName"] != b["projectName"]:
        raise ValueError("Use exports from the same project and editor version.")
    if not (a["createdAt"] and b["createdAt"]) or a["createdAt"] == b["createdAt"]:
        raise ValueError("Use two distinct report runs.")
    if before != after:
        raise ValueError("Task coverage, severity or results changed between exports.")
    return list(after.values())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("first", type=Path)
    parser.add_argument("second", type=Path)
    args = parser.parse_args()
    try:
        tasks = compare(args.first, args.second)
        levels = Counter(row["level"] for row in tasks if not row["isDone"])
    except (ValueError, OSError, KeyError, TypeError) as error:
        parser.error(str(error))
    print(f"Matching reports. Complete {len(tasks) - sum(levels.values())}/{len(tasks)}.")
    for level, count in sorted(levels.items()):
        print(f"Open {level.lower()} tasks {count}")


if __name__ == "__main__":
    main()
