"""Prepare generated Blockiverse images for review and stage approved Unity imports."""

from __future__ import annotations

import hashlib
import importlib.util
import io
import json
import re
import tempfile
import textwrap
import time
from dataclasses import dataclass
from datetime import datetime, timezone
from functools import cache
from pathlib import Path, PurePosixPath

try:
    from PIL import Image, ImageDraw, ImageFont
except ModuleNotFoundError as error:
    if error.name != "PIL":
        raise
    Image = None


PROJECT_ROOT = Path(__file__).resolve().parents[2]
TEXTURE_ROOT = PurePosixPath("Assets/Blockiverse/Art/Textures")
ALPHA_THRESHOLD = 8
HOTBAR_ICON_PIXELS = 48  # 64 px slot, with an 8 px inset on each side.


@dataclass(frozen=True)
class ImageProfile:
    size: int
    folder: str | None = None
    sprite: bool = False
    cutout: bool = False
    pad: int = 0
    ground_aligned: bool = False


PROFILES = {
    "inventory_icon": ImageProfile(64, "Items", sprite=True, cutout=True, pad=6),
    "environment_cutout": ImageProfile(128, "Environment", cutout=True, pad=6, ground_aligned=True),
    "tool_albedo": ImageProfile(128, "Tools"),
    "concept": ImageProfile(768),
}


@cache
def legacy_generator():
    path = Path(__file__).with_name("generate-art-assets.py")
    spec = importlib.util.spec_from_file_location("blockiverse_procedural_art", path)
    generator = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(generator)
    return generator


def _outside_unity_imports(path: Path) -> Path:
    resolved = path.resolve()
    if any(resolved.is_relative_to(PROJECT_ROOT / folder) for folder in ("Assets", "Packages")):
        raise ValueError("Candidate and approval outputs must be outside Unity's Assets and Packages folders")
    if path.is_symlink():
        raise ValueError(f"Output cannot be a symlink: {path}")
    return resolved


def _load_image(source: bytes) -> Image.Image:
    if Image is None:
        raise ValueError("Image preparation requires Pillow 13.0.0. Install it in your asset tooling environment.")
    with Image.open(io.BytesIO(source)) as image:
        if getattr(image, "is_animated", False):
            raise ValueError("Candidate must contain one still image")
        return image.convert("RGBA")


def _fit(size: tuple[int, int], longest_side: int) -> tuple[int, int]:
    width, height = size
    largest = max(width, height)
    return (
        max(1, (width * longest_side + largest // 2) // largest),
        max(1, (height * longest_side + largest // 2) // largest),
    )


def _prepare_image(image: Image.Image, profile: ImageProfile) -> Image.Image:
    if profile.folder is None:
        preview = image.copy()
        preview.thumbnail((profile.size, profile.size), Image.Resampling.LANCZOS)
        return preview

    alpha = image.getchannel("A")
    minimum, maximum = alpha.getextrema()
    if not profile.cutout:
        if minimum != 255 or image.width != image.height:
            raise ValueError("Tool albedo must be a square opaque texture matching its UV layout")
        return image.convert("RGB").resize((profile.size, profile.size), Image.Resampling.LANCZOS)

    if minimum >= ALPHA_THRESHOLD or maximum < 128:
        raise ValueError("Cutout needs a transparent background and a visible, opaque silhouette")
    alpha = alpha.point(lambda value: value if value >= ALPHA_THRESHOLD else 0)
    image.putalpha(alpha)
    cropped = image.crop(alpha.getbbox())
    # RGBA resize in Pillow resamples through premultiplied alpha to avoid dark edge halos.
    framed = cropped.resize(_fit(cropped.size, profile.size - 2 * profile.pad), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (profile.size, profile.size))
    left = (profile.size - framed.width) // 2
    if profile.ground_aligned:
        top = profile.size - 2 - framed.height
    else:
        top = (profile.size - framed.height) // 2
    canvas.paste(framed, (left, top))
    return canvas


def _png_bytes(image: Image.Image) -> bytes:
    output = io.BytesIO()
    image.info.clear()
    image.save(output, format="PNG", compress_level=9)
    return output.getvalue()


def _write_new_output(destination: Path, png: bytes) -> Path:
    destination.parent.mkdir(parents=True, exist_ok=True)
    try:
        handle = destination.open("xb")
    except FileExistsError:
        if destination.is_symlink() or not destination.is_file() or destination.read_bytes() != png:
            raise FileExistsError(f"Output already exists: {destination}") from None
    else:
        try:
            with handle:
                handle.write(png)
        except OSError:
            destination.unlink()
            raise
    return destination


def prepare_candidate(source: Path, destination: Path, profile: str) -> Path:
    """Write a reproducible PNG while leaving the raw candidate and live Unity project untouched."""
    destination = _outside_unity_imports(destination)
    image = _prepare_image(_load_image(source.read_bytes()), PROFILES[profile])
    return _write_new_output(destination, _png_bytes(image))


def _preview_tile(sheet: Image.Image, image: Image.Image, position: tuple[int, int], size: tuple[int, int]) -> None:
    width, height = size
    background = Image.new("RGBA", size, (39, 50, 59, 255))
    draw = ImageDraw.Draw(background)
    checker = 12
    for y in range(0, height, checker):
        for x in range(0, width, checker):
            if (x // checker + y // checker) % 2:
                draw.rectangle((x, y, x + checker - 1, y + checker - 1), fill=(65, 80, 90, 255))
    image.thumbnail(size, Image.Resampling.LANCZOS)
    background.alpha_composite(image, ((width - image.width) // 2, (height - image.height) // 2))
    sheet.paste(background, position)


def make_contact_sheet(candidates: list[tuple[str, Path, str]], destination: Path) -> Path:
    """Preview source art and the framed hotbar-size exports, including failed alpha checks."""
    if not candidates:
        raise ValueError("Provide at least one candidate for review")
    destination = _outside_unity_imports(destination)
    # Load once up front so a missing Pillow installation reports the usual actionable error.
    first_image = _load_image(candidates[0][1].read_bytes())
    columns = min(4, len(candidates))
    card_width, card_height = 260, 268
    rows = (len(candidates) + columns - 1) // columns
    sheet = Image.new("RGB", (columns * card_width, rows * card_height), (23, 31, 37))
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.load_default(size=12)

    for index, (label, source, profile_name) in enumerate(candidates):
        x = (index % columns) * card_width + 12
        y = (index // columns) * card_height + 12
        draw.multiline_text((x, y), "\n".join(textwrap.wrap(label, width=35)[:3]), font=font, fill="#eff5f4")
        raw = first_image if index == 0 else _load_image(source.read_bytes())
        _preview_tile(sheet, raw.copy(), (x, y + 46), (236, 136))
        try:
            prepared = _prepare_image(raw, PROFILES[profile_name])
        except ValueError as error:
            draw.multiline_text((x, y + 194), "\n".join(textwrap.wrap(str(error), width=36)), font=font,
                                fill="#ffb39c")
            continue
        if profile_name == "inventory_icon":
            size = (HOTBAR_ICON_PIXELS, HOTBAR_ICON_PIXELS)
            display = prepared.resize(size, Image.Resampling.NEAREST)
            for offset, color in ((0, "#172026"), (54, "#e7eeec")):
                tile = Image.new("RGBA", size, color)
                tile.alpha_composite(display)
                sheet.paste(tile, (x + offset, y + 194))
            draw.text((x + 110, y + 210), f"{HOTBAR_ICON_PIXELS} px hotbar", font=font, fill="#c2d6d1")
        else:
            draw.text((x, y + 194), profile_name.replace("_", " "), font=font, fill="#c2d6d1")
            if profile_name == "environment_cutout":
                _preview_tile(sheet, prepared, (x + 150, y + 191), (64, 64))

    return _write_new_output(destination, _png_bytes(sheet))


def _approval_target(relative_asset_path: str, profile_name: str, profile: ImageProfile) -> PurePosixPath:
    target = PurePosixPath(relative_asset_path)
    if (
        profile.folder is None
        or target.parent != TEXTURE_ROOT / profile.folder
        or not re.fullmatch(r"[a-z][a-z0-9_]*\.png", target.name)
    ):
        raise ValueError(f"Invalid Unity destination for {profile_name}: {relative_asset_path}")
    return target


def _stage_metadata(package: Path, target: PurePosixPath, profile: ImageProfile) -> None:
    generator = legacy_generator()
    production = PROJECT_ROOT / target
    existing_meta = production.with_suffix(".png.meta")
    staged_meta = (package / target).with_suffix(".png.meta")
    if existing_meta.is_file():
        # Serialized references depend on the existing Unity GUID and asset's file ID.
        staged_meta.write_bytes(existing_meta.read_bytes())
    else:
        generator.write_texture_meta(
            target.as_posix(),
            sprite=profile.sprite,
            max_size=profile.size,
            enable_mipmaps=not profile.sprite,
            filter_mode=0 if profile.sprite else 2,
            preserve_alpha_coverage=profile.cutout and not profile.sprite,
            output_root=package,
        )
    if not production.parent.with_suffix(".meta").is_file():
        generator.write_folder_meta(target.parent.as_posix(), output_root=package)


def stage_candidate(
    source: Path,
    staging_root: Path,
    relative_asset_path: str,
    profile: str,
    reviewer: str,
    provenance: dict,
    *,
    expected_source_sha256: str | None = None,
) -> Path:
    """Stage one selected asset and return the immutable approval receipt path."""
    settings = PROFILES[profile]
    target = _approval_target(relative_asset_path, profile, settings)
    reviewer = reviewer.strip()
    if not reviewer:
        raise ValueError("An identified reviewer is required to stage an asset")
    package = _outside_unity_imports(staging_root / profile / target.stem)
    if package.exists():
        raise FileExistsError(f"An approval package already exists: {package}")
    source_bytes = source.read_bytes()
    source_sha256 = hashlib.sha256(source_bytes).hexdigest()
    if expected_source_sha256 is not None and source_sha256 != expected_source_sha256:
        raise ValueError("Candidate bytes differ from the provenance record")
    output_bytes = _png_bytes(_prepare_image(_load_image(source_bytes), settings))
    production = PROJECT_ROOT / target
    record = {
        "schema_version": 1,
        "approved_at": datetime.now(timezone.utc).isoformat(),
        "reviewer": reviewer,
        "profile": profile,
        "asset_path": target.as_posix(),
        "source_name": source.name,
        "source_sha256": source_sha256,
        "asset_sha256": hashlib.sha256(output_bytes).hexdigest(),
        "production_path_exists": production.exists(),
        "provenance": provenance,
    }

    package.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=package.parent) as temporary:
        staged = Path(temporary) / "package"
        image = staged / target
        image.parent.mkdir(parents=True)
        image.write_bytes(output_bytes)
        _stage_metadata(staged, target, settings)
        record["meta_sha256"] = hashlib.sha256(image.with_suffix(".png.meta").read_bytes()).hexdigest()
        (staged / "approval.json").write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8", newline="\n")
        for attempt in range(5):
            try:
                staged.rename(package)
                break
            except PermissionError as error:
                # Windows can briefly lock a newly written package. Keep the atomic move.
                if getattr(error, "winerror", None) != 5 or package.exists() or attempt == 4:
                    raise
                time.sleep(.05 * (attempt + 1))
    return package / "approval.json"
