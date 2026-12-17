"""Verify approved candidates against their receipts. Run from the repository root."""

import argparse
import hashlib
import json
import re
import runpy
import shutil
from pathlib import Path

from ai_asset_catalog import build_catalog

ROOT = Path(__file__).resolve().parents[2]
STAGE = ROOT / ".blockiverse-art/approved"
MODELS = Path("Assets/Blockiverse/Art/Models/Equipped")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def verify(path, expected):
    if digest(path) != expected:
        raise ValueError(f"Approval hash mismatch: {path}")


def model_folder(key):
    return MODELS / "".join(word.capitalize() for word in key.split("_"))


def tool_recipe(key, category):
    if category == "icons":
        return {
            "source": "scripts/art/equipped_tool_prototype.py",
            "recipe": "equipped mesh render",
            "model": (model_folder(key) / (key + ".obj")).as_posix(),
        }
    folder = model_folder(key)
    return {
        "source": "scripts/art/equipped_tool_prototype.py",
        "recipe": "procedural equipment",
        "surface": "scripts/art/tool_surfaces.py",
        "hashes": {
            "mesh_sha256": digest(ROOT / folder / (key + ".obj")),
            "atlas_sha256": digest(ROOT / folder / (key + "_albedo.png")),
        },
        "destination": (folder / (key + ".prefab")).as_posix(),
    }


def generated_icon_recipes():
    generator = "scripts/art/generate-art-assets.py"
    recipes = {}
    for key, _, _, shape in runpy.run_path(str(ROOT / generator))["ITEMS"]:
        if shape in ("guard", "striker") or (shape.startswith("field:") and key != "pond_basket"):
            recipes[key] = {
                "source": "scripts/art/living_icons.py" if shape.startswith("field:") else generator,
                "parameters": f"{generator}#ITEMS/{key}",
                "recipe": "generated inventory icon",
            }
    return recipes


def reconcile():
    recipes = generated_icon_recipes()
    candidates = {p.name: p for p in (STAGE.parent / "candidates").rglob("*.png")}
    rows, copies = [], []
    for asset in build_catalog(ROOT)["assets"]:
        key, category = asset["id"], asset["category"]
        row = {"category": category, "id": key}
        source = None
        if category == "tools" or (category == "icons" and asset.get("item_kind") == "Tool"):
            # Never promote isolated concept images or a retired UV layout over generated tools.
            row.update(tool_recipe(key, category))
        elif category == "environment" and asset["render_shape"] != "Cross":
            row.update(
                source="scripts/art/environment_tiles.py",
                parameters=f"scripts/art/generate-art-assets.py#BLOCKS/{key}",
                recipe="local environment tile",
            )
        elif category == "icons" and key in recipes:
            row.update(recipes[key])
        elif category == "icons" and asset["render_from_block"]:
            if (STAGE / "inventory_icon" / key).exists():
                raise ValueError(f"Conflicting standalone approval for block render: {key}")
            row.update(
                source="Assets/Blockiverse/Scripts/Gameplay/ChunkMeshBuilder.cs",
                block=asset["block_id"],
                texture="Assets/Blockiverse/Art/Textures/Blocks/TextureSets/grove/blockiverse_block_atlas.png",
                recipe="block geometry render",
            )
        else:
            profile = "environment_cutout" if category == "environment" else "inventory_icon"
            receipt = STAGE / profile / key / "approval.json"
            data = json.loads(receipt.read_text())
            if data["asset_path"] != asset["target"]:
                raise ValueError(f"Unexpected receipt destination: {receipt}")
            source = receipt.parent / data["asset_path"]
            verify(candidates[data["source_name"]], data["source_sha256"])
            verify(source, data["asset_sha256"])
            meta = source.with_suffix(".png.meta")
            verify(meta, data["meta_sha256"])
            dest = ROOT / asset["target"]
            copies.append((category, source, dest))
            if not dest.with_suffix(".png.meta").exists():
                copies.append((category, meta, dest.with_suffix(".png.meta")))
            row.update(
                source=source.relative_to(STAGE).as_posix(),
                receipt=receipt.relative_to(STAGE).as_posix(),
                candidate_sha256=data["source_sha256"],
                staged_sha256=data["asset_sha256"],
            )
        if category == "icons":
            row["destination"] = asset["target"]
            meta = (ROOT / asset["target"]).with_suffix(".png.meta").read_text()
            row["sprite_guid"] = re.search(r"(?m)^guid: ([0-9a-f]{32})$", meta)[1]
            if not asset["rig_sprite_bound"]:
                raise ValueError(f"Original inventory GUID binding missing: {key}")
        elif category == "environment":
            row["destination"] = f"Assets/Blockiverse/Art/Textures/Blocks/TextureSets/enhanced/Source/{key}.png"
        rows.append(row)
    return rows, copies


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--import-approved", choices=["icons", "environment", "tools"])
    parser.add_argument("--manifest", type=Path)
    args = parser.parse_args()
    rows, copies = reconcile()
    selected = [(source, dest) for category, source, dest in copies if category == args.import_approved]
    for source, dest in selected:
        if dest.exists() and digest(dest) != digest(source):
            raise SystemExit(f"Existing production file differs. Review the replacement individually: {dest}")
    for source, dest in selected:
        if not dest.exists():
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, dest)
    if args.manifest:
        for row in rows:
            destination = ROOT / row["destination"]
            row["validation"] = "file verified" if destination.exists() else "awaiting import"
            if destination.exists():
                # Text assets have LF in Git and may have CRLF in a Windows checkout.
                data = destination.read_bytes()
                if destination.suffix == ".prefab":
                    data = data.replace(b"\r\n", b"\n")
                row["output_sha256"] = hashlib.sha256(data).hexdigest()
                if row["category"] == "icons" and row.get("receipt"):
                    verify(destination, row["staged_sha256"])
        args.manifest.write_text(json.dumps(rows, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"Reconciled {len(rows)} catalog entries and checked the approved source files.")
