"""Summarize Unity native allocation diagnostics without copying raw log contents.

Run python -B scripts/diagnostics/unity_allocations.py <log> [<log> ...].
Line numbers locate warnings in the input. A cleanup stack cannot identify the allocator.
"""
import csv
from pathlib import Path
import re
import sys

OLD = re.compile(r"older than its permitted lifetime.*?age\s*=\s*(\d+)")
PERSISTENT = re.compile(r"Leak Detected\s*:\s*Persistent allocates (\d+)")


def summarize(path):
    ages, counts = [], []
    diagnostic = False
    shutdown = None
    with path.open(encoding="utf-8-sig", errors="replace") as stream:
        for number, line in enumerate(stream, 1):
            if "JobTempMemoryLeakValidation: True" in line:
                diagnostic = True
            if shutdown is None and "Batchmode quit successfully" in line:
                shutdown = number
            if match := OLD.search(line):
                ages.append(f"{number}/{match[1]}")
            if match := PERSISTENT.search(line):
                counts.append(f"{number}/{match[1]}")
    return dict(log=path.name, jobTempValidation=diagnostic, oldTempWarnings=len(ages),
                linesAndFrameAges=" ".join(ages), persistentWarnings=len(counts),
                linesAndAllocationCounts=" ".join(counts), shutdownLine=shutdown)


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    records = [summarize(Path(path)) for path in sys.argv[1:]]
    writer = csv.DictWriter(sys.stdout, fieldnames=records[0], lineterminator="\n")
    writer.writeheader()
    writer.writerows(records)
