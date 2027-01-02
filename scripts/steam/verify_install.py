"""Compare the installed Windows depot to the reviewed pre-upload payload."""

import argparse
import hashlib
from pathlib import Path

from steampipe import payload_manifest


def verify(root, expected):
    if not (root / "Blockiverse.exe").is_file() or not (root / "SteamBuild.txt").is_file():
        raise ValueError("Select the Blockiverse install root from Steam's Browse installed files.")
    actual = hashlib.sha256(payload_manifest(root)).hexdigest()
    if actual != expected:
        raise ValueError(f"Installed files differ from the approved depot. Actual SHA-256 {actual}")
    print(f"Windows payload verified: {actual}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("--payload-sha256", required=True)
    args = parser.parse_args()
    try:
        verify(args.root, args.payload_sha256)
    except (OSError, ValueError) as error:
        parser.error(str(error))
