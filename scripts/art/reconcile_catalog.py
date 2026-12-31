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
# These two standalone PNGs shipped directly in Git LFS. Pin their original
# object IDs instead of treating them as generated icons or candidate approvals.
PATH_ICON_COMMIT = "d274a26ee2e29d693f50960693b7d74001c539f8"
PATH_ICON_DIGESTS = {
    "gravel_path": "c78fd256badc6c151412247296955e128e4e21b664d06528f2cb05fc6115fbfb",
    "stone_path": "3b20352ee09f0c3d80c1f4cc8f02ee44456c4dbfccc0fe9277d2909d11941aa0",
}
# The standalone receipt for the original Paletin Bar applies only to its old
# sprite. Keep its replacement tied to the documented correction.
PALETIN_CORRECTION = {
    "source": "docs/art-direction/prompt-log.md#2026-12-13--paletin-bar-inventory-correction",
    "previous_output_sha256": "5ffed1e043c4b6d4c3e5ea492393494059ffd6026cf70e8ea5cabe6244999732",
}
PALETIN_DIGEST = "c6328d4d6f07dfc59981d542cfecf04ad920260a6eaba1a4786138287e0e0f6e"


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


def committed_icon_recipe(asset):
    key = asset["id"]
    if digest(ROOT / asset["target"]) != PATH_ICON_DIGESTS[key]:
        raise ValueError(f"Committed path icon differs from {PATH_ICON_COMMIT}: {key}")
    return {
        "source": asset["target"],
        "source_commit": PATH_ICON_COMMIT,
        "recipe": "committed inventory icon",
    }


def generated_icon_recipes(assets=None):
    # BlockInventoryArt.Rebuild supersedes Python placeholder icons for all
    # canonical block items, including the lanterns and pond basket.
    if assets is None:
        assets = build_catalog(ROOT)["assets"]
    recipes = {
        asset["id"]: {
            "source": "Assets/Blockiverse/Scripts/Editor/BlockInventoryArt.cs",
            "mesher": "Assets/Blockiverse/Scripts/Gameplay/ChunkMeshBuilder.cs",
            "block": asset["block_id"],
            "texture": ("Assets/Blockiverse/Art/Resources/Flora/flora_palette.png"
                        if asset["block_id"] in {"sapling", "thornbrush"} else
                        "Assets/Blockiverse/Art/Textures/Blocks/TextureSets/grove/blockiverse_block_atlas.png"),
            "recipe": "block geometry render",
        }
        for asset in assets if asset["category"] == "icons" and asset["render_from_block"]
    }
    generator = "scripts/art/generate-art-assets.py"
    for key, _, _, shape in runpy.run_path(str(ROOT / generator))["ITEMS"]:
        if key in recipes:
            continue
        if shape in ("guard", "striker") or shape.startswith("field:"):
            recipes[key] = {
                "source": "scripts/art/living_icons.py" if shape.startswith("field:") else generator,
                "parameters": f"{generator}#ITEMS/{key}",
                "recipe": "generated inventory icon",
            }
    return recipes


def reconcile():
    assets = build_catalog(ROOT)["assets"]
    recipes = generated_icon_recipes(assets)
    candidates = {p.name: p for p in (STAGE.parent / "candidates").rglob("*.png")}
    rows, copies = [], []
    for asset in assets:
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
        elif category == "icons" and (key in recipes or key in PATH_ICON_DIGESTS):
            if (STAGE / "inventory_icon" / key).exists():
                raise ValueError(f"Conflicting standalone approval for inventory icon: {key}")
            row.update(recipes[key] if key in recipes else committed_icon_recipe(asset))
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
            if category == "icons" and key == "paletin_bar":
                verify(source, PALETIN_CORRECTION["previous_output_sha256"])
                verify(dest, PALETIN_DIGEST)
                row.update(PALETIN_CORRECTION)
            else:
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
