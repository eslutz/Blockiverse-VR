"""Restore original art as optional v1 texture packs outside Unity player inputs."""

import json
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / "Assets/Blockiverse/Art/Textures/Blocks/TextureSets"


def export(directory):
    directory.mkdir(parents=True, exist_ok=True)
    for source, title in (
        ("original", "Original"),
        ("ai", "AI"),
        ("ai_simplified", "AI Simplified"),
        ("enhanced", "Enhanced"),
    ):
        slug = "archive_" + source
        manifest = {
            "formatVersion": 1,
            "packId": slug,
            "displayName": title + " (archive)",
            "tilePixels": 32,
            "baseTextureSet": "enhanced",
            "packVersion": "1.0.0",
            "license": "All Rights Reserved",
        }
        files = sorted((ART / source / "Source").glob("*.png"))
        if len(files) != 100:
            raise ValueError(f"Review tile count for {source}")
        with zipfile.ZipFile(directory / (slug + ".zip"), "w", compression=zipfile.ZIP_DEFLATED) as z:
            z.writestr(slug + "/blockiverse-pack.json", json.dumps(manifest, indent=2) + "\n")
            for file in files:
                if file.stem in {"brine_flow", "emberflow_flow", "freshwater_flow"}:
                    continue  # v1 shares each fluid's source tile with its flowing cells.
                z.write(file, slug + "/blocks/" + file.name)


if __name__ == "__main__":
    export(ROOT / "TestResults/Unity/ArchivedPacks")
