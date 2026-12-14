"""Rebuild only the 49 registered equipped tools, their inventory renders and catalog hashes."""

import argparse
import hashlib
import io
import json
import tempfile
from pathlib import Path

from equipped_tool_prototype import HEAD_PROFILES, export
from PIL import Image
from reconcile_catalog import ROOT, model_folder, tool_recipe
from tool_surfaces import FINISHES


def check_or_write(source: Path, target: Path, write: bool):
    if (
        not target.is_file()
        or target.is_symlink()
        or not target.resolve().is_relative_to(ROOT / "Assets/Blockiverse/Art")
    ):
        raise ValueError(f"Expected existing project asset: {target}")
    payload = source.read_bytes()
    if payload == target.read_bytes():
        return
    # PNG encoders differ across operating systems. Require the same exact pixels.
    if target.suffix == ".png":
        with Image.open(io.BytesIO(payload)) as expected, Image.open(target) as stored:
            if (
                expected.size == stored.size
                and expected.mode == stored.mode
                and expected.tobytes() == stored.tobytes()
            ):
                return
    if not write:
        raise ValueError(f"Rebuild required for {target}")
    target.write_bytes(payload)


def rebuild(write):
    catalog = ROOT / "docs/art-direction/rollout-catalog.json"
    rows = json.loads(catalog.read_text(encoding="utf-8"))
    ids = {tier + "_" + family for tier in FINISHES for family in ("pickaxe", *HEAD_PROFILES)}
    selected = {(row["id"], row["category"]): row for row in rows if row["id"] in ids}
    if len(selected) != 2 * len(ids) or {row["id"] for row in rows if row["category"] == "tools"} != ids:
        raise ValueError("Tool catalog and generator differ")

    with tempfile.TemporaryDirectory(prefix="blockiverse-tools-") as folder:
        for key in sorted(ids):
            stage = Path(folder) / key
            export(stage, item_id=key)
            dest = ROOT / model_folder(key)
            for suffix in (".obj", "_albedo.png"):
                check_or_write(stage / (key + suffix), dest / (key + suffix), write)
            icon = ROOT / "Assets/Blockiverse/Art/Textures/Items" / (key + ".png")
            check_or_write(stage / (key + "_icon.png"), icon, write)
            for category in ("tools", "icons"):
                row = selected[key, category]
                expected = dict(category=category, id=key, **tool_recipe(key, category))
                if category == "icons":
                    expected.update(destination=icon.relative_to(ROOT).as_posix(), sprite_guid=row["sprite_guid"])
                target = ROOT / expected["destination"]
                data = target.read_bytes()
                if category == "tools":
                    data = data.replace(b"\r\n", b"\n")
                expected.update(validation="file verified", output_sha256=hashlib.sha256(data).hexdigest())
                if not write and expected != row:
                    raise ValueError(f"Outdated {category} provenance: {key}")
                row.clear()
                row.update(expected)
    if write:
        catalog.write_text(json.dumps(rows, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"Verified {len(ids)} equipped meshes, material atlases and inventory renders")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument(
        "--write", action="store_true", help="Update the generated assets in place, preserving metadata"
    )
    mode.add_argument("--check", action="store_true", help="Verify the committed files without writing them")
    rebuild(parser.parse_args().write)
