"""Verify approved candidates against their receipts. Run from the repository root."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil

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


def reconcile():
    candidates = {p.name: p for p in (STAGE.parent / "candidates").rglob("*.png")}
    rows, copies = [], []
    for asset in build_catalog(ROOT)["assets"]:
        key, category = asset["id"], asset["category"]
        row = {"category": category, "id": key}
        source = None
        if category == "tools":
            folder = STAGE / "equipped_models" / key
            icon = STAGE / "equipped_model_icons/inventory_icon" / key / "approval.json"
            provenance = json.loads(icon.read_text())["provenance"]
            concept, = (STAGE / "concept" / key).glob("*/approval.json")
            reference = json.loads(concept.read_text())
            verify(concept.with_name("reference.png"), provenance["concept_sha256"])
            verify(candidates[reference["job"] + ".png"], reference["sha256"])
            surface = STAGE / "tool_albedo" / key / "approval.json"
            sample = json.loads(surface.read_text())
            verify(candidates[sample["source_name"]], sample["source_sha256"])
            verify(surface.parent / sample["asset_path"], provenance["surface_sha256"])
            verify(folder / (key + ".obj"), provenance["mesh_sha256"])
            verify(folder / (key + "_albedo.png"), provenance["atlas_sha256"])
            row.update(source=folder.relative_to(STAGE).as_posix(), receipts=[
                p.relative_to(STAGE).as_posix() for p in (concept, surface, icon)],
                hashes=provenance, destination=(model_folder(key) / (key + ".prefab")).as_posix())
            for suffix in (".obj", ".mtl", "_albedo.png"):
                filename = key + suffix
                copies.append((category, folder / filename, ROOT / model_folder(key) / filename))
        elif category == "environment" and asset["render_shape"] != "Cross":
            row.update(source=asset["art_source"], recipe="local environment tile")
        elif category == "icons" and asset["item_kind"] != "Tool" and not (STAGE / "inventory_icon" / key).exists():
            if not asset["block_id"]:
                raise ValueError(f"No approved sprite or geometry: {key}")
            row.update(source=asset["block_id"], recipe="block geometry render")
        else:
            profile = "environment_cutout" if category == "environment" else "inventory_icon"
            group = "equipped_model_icons/inventory_icon" if asset.get("item_kind") == "Tool" else profile
            receipt = STAGE / group / key / "approval.json"
            data = json.loads(receipt.read_text())
            if data["asset_path"] != asset["target"]:
                raise ValueError(f"Unexpected receipt destination: {receipt}")
            source = receipt.parent / data["asset_path"]
            raw = ((STAGE / "equipped_models" / key / data["source_name"])
                   if group.startswith("equipped_model") else candidates[data["source_name"]])
            verify(raw, data["source_sha256"])
            verify(source, data["asset_sha256"])
            meta = source.with_suffix(".png.meta")
            verify(meta, data["meta_sha256"])
            dest = ROOT / asset["target"]
            copies.append((category, source, dest))
            if not dest.with_suffix(".png.meta").exists():
                copies.append((category, meta, dest.with_suffix(".png.meta")))
            row.update(source=source.relative_to(STAGE).as_posix(), receipt=receipt.relative_to(STAGE).as_posix(),
                       candidate_sha256=data["source_sha256"], staged_sha256=data["asset_sha256"])
        if category == "icons":
            row["destination"] = asset["target"]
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
    for category, source, destination in copies:
        if category == args.import_approved:
            destination.parent.mkdir(parents=True, exist_ok=True)
            if not destination.exists() or digest(destination) != digest(source):
                shutil.copyfile(source, destination)
    if args.manifest:
        for row in rows:
            destination = ROOT / row["destination"]
            row["validation"] = "file verified" if destination.exists() else "awaiting import"
            if destination.exists():
                row["output_sha256"] = digest(destination)
        args.manifest.write_text(json.dumps(rows, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"Reconciled {len(rows)} catalog entries and checked the approved source files.")
