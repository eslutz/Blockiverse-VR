"""Read the shipping registries and art paths without starting Unity or generating assets."""

from __future__ import annotations

import re
import runpy
import zlib
from pathlib import Path

ART = Path("Assets/Blockiverse/Art/Textures")
SCRIPTS = Path("Assets/Blockiverse/Scripts")
BLOCK_SOURCE = ART / "Blocks/Source"
TEXTURE_SETS = ART / "Blocks/TextureSets"
ITEM_ART = ART / "Items"
BLOCK_REGISTRY = SCRIPTS / "Voxel/VoxelTypes.cs"
ITEM_IDS = SCRIPTS / "Survival/ItemId.cs"
ITEM_REGISTRY = SCRIPTS / "Survival/ItemRegistry.cs"
FIELD_GEAR = SCRIPTS / "Survival/FieldGear.cs"
VEGETATION_PROFILES = SCRIPTS / "WorldGen/BiomeVegetationProfile.cs"
TERRAIN_PRESET = SCRIPTS / "WorldGen/SurvivalTerrainPreset.cs"
ATLAS = SCRIPTS / "Gameplay/BlockVisualAtlas.cs"
RIG = Path("Assets/Blockiverse/Prefabs/BlockiverseXRRig.prefab")
VEGETATION_RULES = Path("docs/game-design/rulesets/voxel_biome_vegetation_ruleset.md")
SURVIVAL_RULES = Path("docs/game-design/rulesets/voxel_survival_ruleset.md")
ART_GENERATOR = Path("scripts/art/generate-art-assets.py")
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
TOOL_SILHOUETTES = {
    "Pickaxe": "A pick with a compact transverse head and a pronounced mining tip.",
    "Spade": "A shovel with a broad scoop and a short neck.",
    "Axe": "An axe with a broad wedge blade and a compact poll.",
    "Sickle": "A short-handled harvest tool with a single swept hook.",
    "Mallet": "A salvage hammer with a thick blunt head and two large striking faces.",
    "Knife": "A short carving tool with a small angled blade and a full palm grip.",
    "Tiller": "A soil tool with a low transverse hoe head and a clear working edge.",
}


def read(root: Path, path: Path) -> str:
    return (root / path).read_text(encoding="utf-8-sig")


def source(root: Path, path: Path) -> str:
    # The registry tables contain plain string literals and line comments.
    return re.sub(r"//[^\n]*", "", read(root, path))


def registrations(code: str, definition: str) -> list[str]:
    pattern = rf"\bregistry\.Register\s*\(\s*new {definition}\s*\("
    args = re.findall(pattern + r"(.*?)\)\s*\);", code, re.S)
    if not args or len(args) != len(re.findall(pattern, code)):
        raise ValueError(f"Could not read {definition} registrations. Update the art catalog reader.")
    return args


def read_blocks(root: Path) -> dict:
    blocks = {}
    for args in registrations(source(root, BLOCK_REGISTRY), "BlockDefinition"):
        fields = re.match(r'\s*(\w+),\s*"([a-z0-9_]+)"\s*,\s*"([^"\n]+)"\s*,\s*BlockCategory\.(\w+)', args)
        if not fields:
            raise ValueError(f"Unrecognized BlockDefinition registration: {args.strip()}")
        symbol, asset_id, name, category = fields.groups()
        shape = re.search(r"renderShape:\s*BlockRenderShape\.(\w+)", args)
        if symbol in blocks:
            raise ValueError(f"Duplicate block registry entry: {symbol}")
        blocks[symbol] = {"id": asset_id, "name": name, "block_kind": category,
                          "render_shape": shape[1] if shape else "Cube"}
    return blocks


def read_items(root: Path, blocks: dict) -> list[dict]:
    ids = dict(re.findall(r'\bstatic readonly ItemId\s+(\w+)\s*=\s*new\("([a-z0-9_]+)"\);',
                          source(root, ITEM_IDS)))
    registry = source(root, ITEM_REGISTRY)
    items = []
    expanded_tools = 0
    for args in registrations(registry, "ItemDefinition"):
        fields = re.match(r'\s*ItemId\.(\w+)\s*,\s*"([^"\n]+)"\s*,\s*ItemKind\.(\w+)', args)
        if not fields:
            if re.match(r'\s*new ItemId\(\$"\{materialId\}_\{idSuffix\}"\)', args):
                expanded_tools += 1
                continue
            raise ValueError(f"Unrecognized ItemDefinition registration: {args.strip()}")
        symbol, name, kind = fields.groups()
        if symbol == "None":
            continue
        block = re.search(r"\bBlockRegistry\.(\w+)", args)
        item = {"id": ids[symbol], "name": name, "item_kind": kind,
                "block_id": blocks[block[1]]["id"] if block else None}
        if kind == "Tool":
            tool_class = re.search(r"toolClass:\s*HarvestToolKind\.(\w+)", args)
            tier = re.search(r"toolTier:\s*(\d+)\b", args)
            if not tool_class or not tier:
                raise ValueError(f"Unrecognized class or tier for tool {symbol}")
            item.update(tool_class=tool_class[1], tool_tier=int(tier[1]))
        items.append(item)

    classes = re.findall(r'\(HarvestToolKind\.(\w+)\s*,\s*"([a-z0-9_]+)"\s*,\s*"([^"\n]+)"\s*,', registry)
    tiers = re.findall(
        r'\bRegisterToolTier\(registry\s*,\s*"([a-z0-9_]+)"\s*,\s*"([^"\n]+)"\s*,\s*tier:\s*(\d+)\b',
        registry,
    )
    if not classes or not tiers or expanded_tools != 1 or len(tiers) != registry.count("RegisterToolTier(registry"):
        raise ValueError("Could not expand the registered tool tiers. Update the art catalog reader.")
    items.extend(
        {"id": f"{material_id}_{suffix}", "name": f"{material_name} {class_name}", "item_kind": "Tool",
         "block_id": None, "tool_class": tool_class, "tool_tier": int(tier)}
        for material_id, material_name, tier in tiers
        for tool_class, suffix, class_name in classes
    )
    if "FieldGear.Register(registry)" in registry:
        sets = re.findall(
            r'\(\s*"([^"]+)"\s*,\s*\d+\s*,\s*\d+\s*,\s*ItemId\.\w+\s*,\s*'
            r'ItemId\.(\w+)\s*,\s*ItemId\.(\w+)\s*\)',
            source(root, FIELD_GEAR),
        )
        if not sets:
            raise ValueError("Could not read the field gear sets")
        for material, striker, guard in sets:
            for symbol, suffix in ((striker, "Striker"), (guard, "Guard")):
                items.append({"id": ids[symbol], "name": f"{material} {suffix}",
                              "item_kind": "FieldGear", "block_id": None})
    if len(items) != len({item["id"] for item in items}):
        raise ValueError("Duplicate canonical item ID in the art catalog")
    return items


def rule_table(markdown: str, heading: str, key_column: int, value_column: int) -> dict[str, str]:
    section = re.search(rf"(?m)^## {re.escape(heading)}\b[^\n]*\n(.*?)(?=^## |\Z)", markdown, re.S)
    if not section:
        raise ValueError(f"Could not find the canonical ruleset table for section {heading}")
    entries = {}
    for line in section[1].splitlines():
        if not line.startswith("|"):
            continue
        columns = [column.strip() for column in line.strip("|").split("|")]
        if len(columns) <= max(key_column, value_column):
            continue
        key = re.fullmatch(r"`([a-z0-9_]+)`", columns[key_column])
        if key:
            entries[key[1]] = columns[value_column]
    if not entries:
        raise ValueError(f"Could not read any canonical IDs in ruleset section {heading}")
    return entries


def scatter_biomes(root: Path) -> dict[str, set[str]]:
    placements: dict[str, set[str]] = {}
    profiles = re.split(r"\bnew\(TerrainBiome\.(\w+)\s*,\s*treeDensityPercent:",
                        source(root, VEGETATION_PROFILES))
    if len(profiles) < 3:
        raise ValueError("Could not read any biome vegetation profiles")
    for biome, body in zip(profiles[1::2], profiles[2::2]):
        for symbol in re.findall(r"new VegetationPlant\(BlockRegistry\.(\w+)", body):
            placements.setdefault(symbol, set()).add(biome)

    surface_nodes = re.search(r"SurfaceNodeTable\s*=\s*\{(.*?)\};", source(root, TERRAIN_PRESET), re.S)
    if not surface_nodes:
        raise ValueError("Could not read the surface resource node table")
    for biome, symbol in re.findall(r"\(TerrainBiome\.(\w+)\s*,\s*BlockRegistry\.(\w+)", surface_nodes[1]):
        placements.setdefault(symbol, set()).add(biome)
    return placements


def rig_sprite_guids(root: Path) -> dict[str, str]:
    rig = read(root, RIG)
    library = re.search(r"(?m)^  m_EditorClassIdentifier: [^\n]*\bBlockiverseItemIconLibrary\n(.*?)(?=^---|\Z)",
                        rig, re.S)
    if not library:
        return {}

    def rows(field: str) -> list[str]:
        # Other serialized arrays (including held-item silhouettes) use
        # the same list indentation. Only read this field's adjacent rows.
        block = re.search(rf"(?m)^  {field}:\n((?:  - [^\n]+(?:\n|\Z))*)", library[1])
        return [line[4:] for line in block[1].splitlines()] if block else []

    ids = rows("itemIds")
    guids = [re.search(r"\bguid: ([0-9a-f]{32})\b", row) for row in rows("sprites")]
    if any(not re.fullmatch(r"[a-z0-9_]+", item_id) for item_id in ids):
        raise ValueError("The XR rig item icon library has an invalid item ID")
    if len(ids) != len(guids) or len(set(ids)) != len(ids):
        raise ValueError("The XR rig item icon library has misaligned or duplicate entries")
    return {item_id: guid[1] for item_id, guid in zip(ids, guids) if guid}


def png_available(root: Path, path: Path) -> bool:
    try:
        with (root / path).open("rb") as stream:
            return stream.read(len(PNG_SIGNATURE)) == PNG_SIGNATURE
    except FileNotFoundError:
        return False


def existing_references(root: Path, paths: list[Path]) -> list[str]:
    return [path.as_posix() for path in paths if png_available(root, path)]


def icon_entry(root: Path, item: dict, blocks: dict, rig_guids: dict, art_origin: str, read_png) -> dict:
    item_id = item["id"]
    target = ITEM_ART / f"{item_id}.png"
    meta = target.with_suffix(".png.meta")
    missing_art = []
    png_exists = png_available(root, target)
    if not png_exists:
        missing_art.append(target.as_posix())
    quality_flags = []
    source_pixels = None
    if png_exists:
        try:
            pixels = read_png(str(root / target))
            source_pixels = [len(pixels[0]), len(pixels)]
            if not any(pixel[3] == 0 for row in pixels for pixel in row):
                quality_flags.append("opaque_background")
        except (ValueError, IndexError, zlib.error):
            quality_flags.append("png_requires_manual_check")
    metadata = read(root, meta) if (root / meta).is_file() else ""
    if not re.search(r"(?m)^  textureType: 8$", metadata) or not re.search(r"(?m)^  spriteMode: 1$", metadata):
        missing_art.append(f"single Sprite importer: {meta.as_posix()}")
    guid = re.search(r"(?m)^guid: ([0-9a-f]{32})$", metadata)
    wired = bool(guid and rig_guids.get(item_id) == guid[1])

    paths = [target]
    block_id = item["block_id"]
    block = blocks.get(block_id)
    strategy = "Original isolated item art or reference-based edit."
    render_model = False
    if item["item_kind"] == "Tool":
        strategy = "Render the approved equipped mesh from a fixed three-quarter camera."
        render_model = True
    elif block:
        paths.extend(BLOCK_SOURCE / f"{block_id}{suffix}.png" for suffix in ("", "_side", "_end"))
        if item_id == block_id and block["block_kind"] != "Resource":
            strategy = "Render the canonical block geometry with its existing face textures."
            render_model = True
        else:
            strategy = "Depict the collected item. Use its source block art as a palette and material reference."

    return {**item, "category": "icons", "profile": "inventory_icon", "target": target.as_posix(),
            "status": "missing" if missing_art or not wired else "existing", "missing": bool(missing_art or not wired),
            "missing_art": missing_art, "rig_sprite_bound": wired,
            "art_origin": art_origin if png_exists else None, "source_pixels": source_pixels, "quality_flags": quality_flags,
            "render_from_block": render_model and item["item_kind"] != "Tool",
            "selectable": not render_model or png_exists, "references": existing_references(root, paths),
            "approach": strategy, "description": f"A single readable inventory icon for {item['name']}. {strategy}"}


def tool_entry(root: Path, item: dict, addresses: set[str]) -> dict:
    strategy = "Create concept artwork and a paintable material study, then build a low-poly equipped mesh."
    silhouette = TOOL_SILHOUETTES.get(item["tool_class"], f"A readable {item['tool_class']} silhouette.")
    key = item["id"]
    folder = Path("Assets/Blockiverse/Art/Models/Equipped") / "".join(s.capitalize() for s in key.split("_"))
    required = [folder / (key + suffix) for suffix in (".obj", ".mat", "_albedo.png", ".prefab")]
    missing = [p.as_posix() for p in required if not (root / p).is_file()]
    if key not in addresses:
        missing.append("equipped/" + key)
    return {**item, "category": "tools", "profile": "concept", "target": None,
            "equipped_prefab": required[-1].as_posix(), "status": "missing" if missing else "existing",
            "missing": bool(missing), "missing_art": missing, "selectable": True, "references": [],
            "approach": strategy,
            "description": f"{item['name']}, tier {item['tool_tier']} {item['tool_class']}. {silhouette} "
                           "Show the full working head, handle and unobstructed hand grip with practical proportions."}


def environment_entries(root: Path, blocks: dict, texture_set_ids: tuple[str, ...]) -> list[dict]:
    rules = read(root, VEGETATION_RULES)
    descriptions = rule_table(rules, "4. Vegetation registry additions", 1, 2)
    habitats = rule_table(rules, "11. Plant and groundcover placement table", 1, 3)
    related = rule_table(rules, "3. Relationship to existing blocks and items", 0, 2)
    placements = scatter_biomes(root)
    block_atlas = source(root, ATLAS).split("TileIndexByBlockId =", 1)[1].split("};", 1)[0]
    atlas_symbols = set(re.findall(r"\{\s*BlockRegistry\.(\w+)\.Value\s*,", block_atlas))
    if not atlas_symbols or not texture_set_ids:
        raise ValueError("Could not read the runtime atlas mappings or texture sets")
    set_paths = [TEXTURE_SETS / name for name in texture_set_ids]
    strategies = {
        "Cross": "An alpha-cut texture on three fixed crossed planes in the existing chunk mesh.",
        "Decal": "An opaque ground decal using the existing single-quad chunk mesh.",
        "CutoutCube": "The existing cutout voxel canopy and light-transmission contract.",
        "Cube": "Keep the existing block art. Evaluate a small low-poly ground prop for added volume.",
    }
    entries = []
    for symbol, block in blocks.items():
        asset_id = block["id"]
        if block["block_kind"] != "Organic" and symbol not in placements:
            continue
        shape = block["render_shape"]
        source_tile = BLOCK_SOURCE / f"{asset_id}.png"
        texture_paths = [source_tile]
        for path in set_paths:
            texture_paths.extend((path / "Source" / source_tile.name, path / "blockiverse_block_atlas.png"))
        missing_art = [path.as_posix() for path in texture_paths if not png_available(root, path)]
        missing_art.extend(
            path.with_suffix(".png.meta").as_posix()
            for path in texture_paths
            if not (root / path.with_suffix(".png.meta")).is_file()
        )
        if symbol not in atlas_symbols:
            missing_art.append("runtime block-to-atlas mapping")
        stage_path = ART / "Environment" / source_tile.name if shape == "Cross" else None
        strategy = strategies[shape]
        description = descriptions.get(asset_id, related.get(asset_id, block["name"]))
        entries.append({
            **block, "category": "environment", "profile": "environment_cutout" if stage_path else "concept",
            "target": stage_path.as_posix() if stage_path else None,
            "status": "missing" if missing_art else "existing", "missing": bool(missing_art), "missing_art": missing_art,
            "selectable": stage_path is not None, "references": existing_references(root, [source_tile]),
            "art_source": source_tile.as_posix(), "scatter_biomes": sorted(placements.get(symbol, ())),
            "ruleset_habitat": habitats.get(asset_id), "approach": strategy, "description": f"{description} {strategy}",
        })
    return entries


def build_catalog(root: Path) -> dict:
    """Return a JSON-ready, stable inventory and the current Unity coverage for each ID."""
    blocks = read_blocks(root)
    items = read_items(root, blocks)
    blocks_by_id = {block["id"]: block for block in blocks.values()}
    item_ids = {item["id"] for item in items}
    rig_guids = rig_sprite_guids(root)
    generator = runpy.run_path(str(root / ART_GENERATOR))
    procedural_icons = {entry[0] for entry in generator["ITEMS"]}
    approved_icons = generator["approved_item_icons"](item_ids, check_files=False)
    icons = []
    for item in items:
        item_id = item["id"]
        art_origin = "existing"
        if item_id in approved_icons:
            art_origin = "reviewed_icon"
        elif item_id in procedural_icons:
            art_origin = "procedural_baseline"
        icons.append(icon_entry(root, item, blocks_by_id, rig_guids, art_origin, generator["read_rgba_png"]))
    group = root / "Assets/AddressableAssetsData/AssetGroups/Equipped Tools.asset"
    addresses = set(re.findall(r"(?m)^\s*m_Address: equipped/(\w+)$", group.read_text())) if group.is_file() else set()
    tools = [tool_entry(root, item, addresses) for item in items if item["item_kind"] == "Tool"]
    environment = environment_entries(root, blocks, generator["BLOCK_TEXTURE_SET_IDS"])
    return {
        "schema_version": 1,
        "sources": [path.as_posix() for path in (BLOCK_REGISTRY, ITEM_IDS, ITEM_REGISTRY, FIELD_GEAR, VEGETATION_PROFILES,
                                                  TERRAIN_PRESET, ATLAS, RIG, VEGETATION_RULES, SURVIVAL_RULES,
                                                  ART_GENERATOR)],
        "assets": sorted([*environment, *tools, *icons], key=lambda entry: (entry["category"], entry["id"])),
        "unregistered_icon_files": sorted(
            path.name for path in (root / ITEM_ART).glob("*.png") if path.stem not in item_ids
        ),
        "opportunities": [
            {"category": "environment", "name": "Mushroom clusters", "biomes": ["Pinewild", "Wetland"],
             "approach": "Evaluate batched low-poly caps for stereo depth and a cutout variant for distant scatter."},
            {"category": "environment", "name": "Fallen branches and weathered twigs", "biomes": ["Meadow", "Pinewild"],
             "approach": "Prototype a few opaque low-poly props beyond the existing Branchwood and leaf-litter block art."},
            {"category": "environment", "name": "Small rock variants", "biomes": ["Drybrush", "Highlands"],
             "approach": "Evaluate low-poly clusters alongside current Surface Pebbles and Flinty Shingle resource nodes."},
            {"category": "environment", "name": "Biome-specific cutout variation", "biomes": ["Meadow", "Wetland", "Tundra"],
             "approach": "Explore varied silhouettes for grasses, flowers, reeds and ferns within existing IDs and geometry."},
        ],
    }
