# Voxel Unified Save and Versioning Schema

The Alpha 56 remediation candidate uses schema 2. Create a fresh world. Preserve incompatible slots untouched. There is no conversion of the removed stake lamp. Persist the world options, first-join starter grants, berry growth progress and pending resident door closures across reloads.

Version: 2.0

> **Addendum L · Proposed hybrid freshwater amendment.** The current writer uses schema 2. The proposed water records and compatibility checks below apply when hybrid water ships. The examples describe logical fields without fixing a future format or version.

> **[Addendum N](../../architecture/addenda/N-structure-templates.md) · Planned structure templates.** The contract in §15 applies to worlds generated with the packaged catalog. Alpha 56 has no such requirement. Its schema and terrain revisions remain unchanged here.

Companion documents: `voxel_survival_ruleset.md`, `voxel_creative_ruleset.md`, `voxel_survival_menus.md`, `voxel_world_environment_effects.md`, `voxel_structure_generation_ruleset.md`, `voxel_biome_vegetation_ruleset.md`, `voxel_multiplayer_networking_ruleset.md`, and `voxel_audio_vfx_ruleset.md`

This document defines the unified save format, the single-canonical-schema versioning policy, registry compatibility rules, chunk serialization, player data, inventory data, environment state, structure state, vegetation state, and validation behavior for the voxel game rulesets.

The schema is single-canonical with fail-fast loading: there is exactly one supported on-disk schema version at a time, and a save must match it exactly to load. The schema supports Survival and Creative worlds with deterministic generation from a seed in the generated core and any streamed frontier supported by the preset. The runtime refuses incompatible worlds with a controlled error and leaves them intact. Section 23 describes a separate, optional offline process for recognized older freshwater data.

---

## 1. Design goals

The save system should:

1. Preserve player changes, inventories, containers, stations, environment state, generated structure state, and vegetation growth state.
2. Avoid saving deterministic data that can be regenerated unless it has changed or needs persistence.
3. Support bounded, finite worlds through region/chunk files. Worlds have a fixed maximum footprint and height; they never grow or stream without bound.
4. Use a single canonical on-disk schema version with fail-fast loading: a save must match the current schema exactly or it is refused.
5. Use stable string IDs for blocks, items, recipes, structures, biomes, and menus.
6. Never reuse removed IDs for different content.
7. Use warnings and placeholders only for missing content unrelated to the generation baseline and required gameplay state.
8. Fail safely with a clear, controlled error when a save schema does not match, or when a save is corrupted.

A world has a generated core of fixed size (384 × 384 blocks for new worlds; the manifest's `width` and `depth`) and, for survival terrain, a frontier that streams in beyond it up to 8,192 blocks from the core's centre on each axis ([ADR 0013](../../architecture/decisions/0013-streamed-worlds.md)). World height is 128 blocks (Y 0..127) with sea level at Y 64. Saved edits may lie anywhere inside that limit; regions use floor division, so their file coordinates can be negative (`r.-1.0.vxlr`).

---

## 2. Version taxonomy

The save uses a single canonical integer schema version, required gameplay markers and informational build metadata. Registry compatibility is checked by content hash, not by a version field.

| Version Field | Example | Meaning |
|---|---|---|
| `schemaVersion` | `2` | The single canonical on-disk save schema version. Must match the engine's `CurrentSchemaVersion` exactly. |
| `waterRulesId` and `unitsPerCell` | Exact water rules and integer resolution | Required in the hybrid format even when the world is dry. |
| `terrainRevision` and `structureVersion` | Terrain and structure generation rules | Together identify the algorithms used to generate the original world. |
| `structureCatalogId` and `structureCatalogDigest` | Versioned catalog identity and content digest | Both must match for template worlds, even if a given seed produces no buildings. |
| `engineVersion` | `0.1.0` | Game executable or engine build version (informational only). |
| `contentPackVersion` | `pack-id@1.0.0` | Optional external content pack version (informational only). |

The engine defines one supported schema version, `CurrentSchemaVersion` (currently `2`). The manifest stores a single integer `schemaVersion`.

### 2.0 Alpha 56 compatibility

Alpha 56 supersedes the earlier schema 1 freeze. Start a fresh world with schema 2. Reject older saves without modifying or migrating them. All clients and the host must use the same build.

A matching schema number alone does not establish compatibility. Keep the population, terrain and registry checks. A Survival Terrain save needs terrain revision 2. Its regions hold only edits, and the current generator no longer reproduces the ground that revisions 0 and 1 were edited against. List such a save as incompatible and leave it untouched. Flat Builder worlds stay at revision 0. When hybrid water ships, also verify the freshwater rules and encoding before loading.

### 2.1 Single-schema load policy

```txt
schemaVersion is a single integer.
Load requires manifest.schemaVersion == CurrentSchemaVersion exactly.
Any other value (older or newer) refuses the load with a controlled error.
Hybrid water also requires a matching waterRulesId and unitsPerCell.
Template generation requires the exact generation rules and packaged catalog in §15.
Never convert in place, upgrade on load or substitute a degraded recovery mode.
```

Rules:

```ts
if manifest.schemaVersion != engine.CurrentSchemaVersion:
    refuse to load with: "World save schema {manifest.schemaVersion} is unsupported (expected {engine.CurrentSchemaVersion}).";

if !matchesRequiredWaterRulesAndEncoding(manifest, engine):
    refuse load and preserve the original slot

if !matchesRequiredGenerationAndCatalog(manifest, engine):
    refuse load and preserve the original slot

// Only unrelated, recoverable registry drift can continue (see Section 7).
if manifest.blockRegistryHash != engine.currentBlockRegistryHash:
    log non-fatal warning and continue loading;
    unknown block/item IDs fall back to missing_block / missing_item placeholders;
```

---

## 3. Save directory layout

### Alpha 52 world compatibility

Alpha 52 changed settlement placement and added Reedwater Landing. A Survival Terrain
world needs the current `FrontierLimit` (8192), including when played in Creative mode.
Flat Builder needs no frontier marker. An active population also needs the exact
`PopulationCatalogHash` for the current resident and creature catalog.

Check these fields before loading region data or applying edits. On a mismatch,
explain that a fresh world is required and leave the original directory untouched.
Solo and default LAN hosts create separate saves. A dedicated server refuses to
start until its operator selects a compatible world or a new directory.

Alpha 52 may already have rewritten an older save with current markers. There is
no reliable way to identify that history from the rewritten manifest. If buildings
or resident homes moved after an update, keep a backup and start fresh.

### Schema 2 on disk

The current writer keeps the manifest at the root. Dimension, environment, container,
simulation and region files live in `dimensions/main/`. Player files live in `players/`.
The wider target layout below includes optional and future files. The current reader
requires only the directories used by the shipped format.

The manifest requires a `Population` marker. An `empty` world has no saved actors.
For `active`, validate the [population](voxel_living_settlements_ruleset.md)
in `dimensions/main/simulation.json` before loading. Store actor identities,
positions, homes, daily timers, care state and per-player progression in the
same snapshot as the world. A pending attack is transient. A missing marker,
invalid population or missing active record prevents loading. Start a new
world for this build. A water conversion cannot migrate earlier population layouts.

`simulation.json` has an optional `GroundItems` array. Each entry holds finite world
coordinates `X`, `Y`, `Z`, a `Stack`, `RemainingTicks`, `ProtectionTicks` and a `LocalOwner`
flag. Reject invalid stacks, out-of-world positions and impossible lifetimes. On load,
give items fresh session IDs and restore the time left. Only the local owner can reclaim
their own protection. Other recent drops remain reserved until the short interval ends.
Never persist a network client number as proof of ownership.

For remote inventories, the current identifier is the public local GUID, `_h1_`, and
a truncated HMAC derived from the reconnect token. The reader can normalize a legacy
GUID/token identifier within a compatible save. It still rejects schema 1 worlds.
Treat old files and backups as sensitive. The private per-device derivation key stays
on the joining device.

The reader and writer bound UTF-8 file sizes by role. Small metadata is limited to
1 MiB, world data to 64 MiB and individual region files to 512 MiB. Save-slot operations
use direct child directories, reject filesystem links and stage copies before exposing
the destination. Validate the current slot before acting on an earlier list selection.

### Recommended folder layout

```txt
<saveId>.vxlworld/
  manifest.json
  rules.json
  registries/
    registry-manifest.json
  dimensions/
    main/
      dimension.json
      environment.json
      structures.json
      vegetation.json
      regions/
        r.<regionX>.<regionZ>.vxlr
  players/
    <playerId>.json
  maps/
    map-index.json
  ui/
    local-session.json
  backups/
    <timestamp>/manifest.json
  thumbnails/
    world.png
```

Required for first playable:

```txt
manifest.json
rules.json
dimensions/main/dimension.json
dimensions/main/environment.json
dimensions/main/regions/*.vxlr
players/<playerId>.json
```

Optional files may be absent and should be recreated when needed.

---

## 4. Stable IDs

### 4.1 ID format

```ts
type RegistryId = string; // lowercase snake_case
```

Valid examples:

```txt
branchwood_log
rosycopper_bloom
lumen_grotto
creative_catalog
weather_state_thunderstorm
```

Invalid examples:

```txt
BranchWoodLog       // uppercase
branchwood log      // spaces
minecraft:stone     // external IP namespace should not be used
ore#1               // punctuation-heavy unstable ID
```

### 4.2 ID rules

| Rule | Requirement |
|---|---|
| Never reuse IDs | A removed ID cannot be assigned to new content. |
| Avoid renaming stable IDs | Stored IDs are not rewritten on load. If content is renamed in the registry, old saves keep the old ID and resolve to a placeholder if the old ID no longer exists. |
| Preserve unknown IDs | Unknown content becomes a missing placeholder with original ID metadata. |
| Keep display names separate | Display names can change without rewriting saved data. |
| Use namespaces only for content packs | Example: `base:branchwood_log`, `skylands:cloud_reed`. |

---

## 5. Manifest schema

```ts
type SaveManifest = {
  schemaVersion: number;            // single canonical integer; must equal CurrentSchemaVersion (2)
  waterRulesId: string;             // required for hybrid worlds
  unitsPerCell: number;             // exact positive integer Q divisible by four
  structureVersion?: string;       // these three fields are required together for template worlds
  structureCatalogId?: string;
  structureCatalogDigest?: string;
  engineVersion: string;            // informational only

  blockRegistryHash: string;        // content hash of the block registry at save time
  itemRegistryHash: string;         // content hash of the item registry at save time

  saveId: string;
  worldId: string;
  worldName: string;
  createdAtUtc: string;
  modifiedAtUtc: string;
  lastPlayedAtUtc?: string;

  gameMode: "survival" | "creative";
  worldSeed: string;
  worldPreset: "survival_terrain" | "flat_builder";
  terrainRevision?: number;        // Alpha 56 accepts only 2 for Survival Terrain and 0 for Flat Builder
  population: "empty" | "active";  // required in this build
  environmentPreset: "normal" | "clear_builder" | "storm_test" | "winter_test";
  textureSet: string;               // texture TOKEN -- see 5.1. Local only, never on the wire.

  spawn: Vec3i;
  spawnBiomePreference: string;
  width, depth: int;                // the generated core (384 x 384 for new worlds)
  frontierLimit: int;               // 8192: the world streams this far from the core's centre (ADR 0013)

  dimensions: DimensionManifest[];
  playerIndex: PlayerIndexEntry[];
  contentPacks: ContentPackRef[];

  saveFlags: SaveFlag[];
  checksum?: string;
};

type Vec3i = { x: number; y: number; z: number };

type SaveFlag =
  | "has_creative_edits"
  | "survival_simulation_enabled"
  | "uses_experimental_rules"
  | "has_missing_content"
  | "was_recovered_from_backup";
```

Example:

```json
{
  "schemaVersion": 2,
  "waterRulesId": "example-hybrid-rules",
  "unitsPerCell": 16,
  "engineVersion": "0.1.0",
  "blockRegistryHash": "sha256:9f1c0a3e7b2d4c6f8a1b5d7e9c0f2a4b6d8e0c1f3a5b7d9e1c3f5a7b9d0e2c4f",
  "itemRegistryHash": "sha256:1a2b3c4d5e6f7a8b9c0d1e2f3a4b5c6d7e8f9a0b1c2d3e4f5a6b7c8d9e0f1a2b",
  "saveId": "save_01jz_voxel_meadow_home",
  "worldId": "world_01jz9q2n7qk9m7v8t3qk5b4d2p",
  "worldName": "Meadow Home",
  "createdAtUtc": "2026-06-06T15:00:00Z",
  "modifiedAtUtc": "2026-06-06T15:30:00Z",
  "gameMode": "survival",
  "worldSeed": "1384750923847509238",
  "worldPreset": "survival_terrain",
  "terrainRevision": 2,
  "population": "active",
  "environmentPreset": "normal",
  "spawn": { "x": 8, "y": 70, "z": -12 },
  "spawnBiomePreference": "balanced",
  "worldSizePreset": "small",
  "dimensions": [
    { "dimensionId": "main", "folder": "dimensions/main", "enabled": true }
  ],
  "playerIndex": [
    { "playerId": "local_player", "file": "players/local_player.json", "lastKnownName": "Player" }
  ],
  "contentPacks": [],
  "saveFlags": []
}
```

---

### 5.1 Texture token vocabulary

`textureSet` holds a local texture token.

| Form | Example | Meaning |
|---|---|---|
| built-in set id | `grove` | `grove` (default) or `enhanced` |
| archived set id | `original` | `original`, `ai_simplified` or `ai` from a previous version |
| pack token | `pack:mossy_stones` | A user-supplied texture pack, by id |

A pack id is 1-48 characters of `a-z`, `0-9` or `_`. Tokens are matched case-insensitively and stored lowercase. `.`, `/` and `\` are excluded so a pack id can never become a path when it is resolved against the filesystem.

`Blockiverse.Core.BlockiverseTextureSelection.NormalizeToken` normalizes these forms before checking which packs are installed.

```txt
unknown BUILT-IN id   -> coerced to the default set
malformed pack token  -> coerced to the default set
archived set id        -> keep the normalized id
well-formed pack token -> keep the normalized pack token
```

When a requested archive or user pack is missing, the game tells the player and displays Grove. Autosave retains the original selection. Reinstalling the matching [pack](voxel_texture_pack_format.md) restores the artwork when the world reopens.

**The token is local to each peer and is never transmitted.** It is not in the connection-approval payload, the world-snapshot header, or any RPC. In multiplayer each peer renders with its own token, so a host and a client may legitimately disagree about textures; no pack file is ever sent between players.

## 6. Rules file schema

`rules.json` stores world-level game rules that can differ between saves.

```ts
type WorldRules = {
  gameMode: "survival" | "creative";
  difficulty: "easy" | "normal" | "hard";
  worldPreset: "survival_terrain" | "flat_builder";
  environmentPreset: "normal" | "clear_builder" | "storm_test" | "winter_test";

  survivalSimulation: boolean;
  dynamicWeather: boolean;
  daylightCycle: boolean;
  mobSpawning?: boolean;             // Reserved for future entity ruleset
  fireSpread?: boolean;              // Reserved for fire simulation

  creativeRules?: CreativeRulesSave;
  permissions?: WorldPermissionRules;
};

type CreativeRulesSave = {
  flightEnabled: boolean;
  instantBreak: boolean;
  freePlacement: boolean;
  inventoryMode: "catalog" | "normal" | "hybrid";
  worldEditEnabled: boolean;
  maxWorldEditVolume: number;
};
```

Persist the world’s difficulty across mode changes and reloads. It determines bucket capacity, never cell size or spring output. Preserve each vessel’s actual quantity. Refuse any change that would leave an over-capacity vessel unresolved.

The required water rules identify volume encoding, terrain and ocean classification, transfer order and limits, spring rate, boundary handling and other simulation choices that affect results. The candidate resolution is 16 units per full cell. Reject unknown or mismatched rules and precision. Never guess missing fields from a seed, the alpha schema number or a texture pack.

---

## 7. Registry manifest and compatibility

### 7.1 Registry manifest

```ts
type RegistryManifest = {
  registries: {
    blocks: RegistrySummary;
    items: RegistrySummary;
    recipes: RegistrySummary;
    structures: RegistrySummary;
    biomes: RegistrySummary;
    menus: RegistrySummary;
  };
};

type RegistrySummary = {
  contentHash: string;
  entryCount: number;
};
```

The save does not need to store full registries if the base game registry is bundled with the engine. Registry compatibility is determined by content hash only. The manifest stores `blockRegistryHash` and `itemRegistryHash` so a hash mismatch can be detected on load.

### 7.2 Registry compatibility tolerance

First refuse missing or incompatible inputs required for generation, structure bindings, electrical state, water, springs, caps, frozen stores or bucket contents. For unrelated content, registry compatibility is tolerant. Stored IDs are never rewritten or converted. When the registry has changed since a save was created, loading continues and unresolved content resolves to engine-reserved placeholders.

Block registry hash mismatch (non-fatal):

```ts
if manifest.blockRegistryHash != engine.currentBlockRegistryHash:
    log warning: "World save registry hash mismatch ... block registry has changed since this save was created.";
    continue loading;
```

Missing block fallback:

```ts
if blockId not in registry:
    replace runtime block with `missing_block` placeholder;
    placeholder.metadata.originalBlockId = blockId;
    mark save flag `has_missing_content`;
```

Missing item fallback:

```ts
if itemId not in registry:
    replace runtime item with `missing_item` placeholder;
    placeholder.metadata.originalItemId = itemId;
```

`missing_block` and `missing_item` should be engine-reserved placeholders and not normal Survival items. This placeholder behavior is corruption/compatibility tolerance, not a data-conversion step — the underlying save data is left unchanged unless the world is later modified and re-saved.

---

## 8. Dimension schema

```ts
type DimensionManifest = {
  dimensionId: "main" | string;
  folder: string;
  enabled: boolean;
};

type DimensionSave = {
  dimensionId: string;
  seedSalt: string;
  minY: number;
  maxY: number;
  seaLevel: number;
  chunkSize: 16;
  regionSizeChunks: 32;
  generator: GeneratorState;
  generatedBounds?: Bounds2i;
};

type GeneratorState = {
  worldSeed: string;
  generatorVersion: string;
  terrainVersion: string;
  resourceVersion: string;
  structureVersion: string;
  vegetationVersion: string;
  environmentVersion: string;
};

type Bounds2i = {
  minChunkX: number;
  maxChunkX: number;
  minChunkZ: number;
  maxChunkZ: number;
};
```

---

## 9. Region and chunk storage

### 9.1 Region files

A region file stores `32 × 32` chunks.

```ts
REGION_SIZE_CHUNKS = 32;
```

Region coordinate:

```ts
regionX = floorDiv(chunkX, REGION_SIZE_CHUNKS);
regionZ = floorDiv(chunkZ, REGION_SIZE_CHUNKS);
```

Region file contents:

```ts
type RegionFile = {
  format: "vxlr";
  schemaVersion: number;            // must equal the manifest schemaVersion / CurrentSchemaVersion
  dimensionId: string;
  regionX: number;
  regionZ: number;
  chunkIndex: RegionChunkIndexEntry[];
  chunks: SerializedChunk[];
  checksum?: string;
};

type RegionChunkIndexEntry = {
  chunkX: number;
  chunkZ: number;
  offset: number;
  byteLength: number;
  compression: "none" | "zstd" | "gzip";
  chunkChecksum?: string;
};
```

For a first playable build, each chunk may also be stored as a separate JSON or binary file. Region packing can be added later without changing higher-level schemas.

### 9.2 Chunk schema

```ts
type SerializedChunk = {
  chunkX: number;
  chunkZ: number;
  minY: number;
  maxY: number;
  status: ChunkStatus;
  lastSavedAtWorldTimeTicks: number;

  generationStages: GenerationStageFlags;
  biomeMap: ChunkBiomeMap;
  heightmaps: ChunkHeightmaps;
  sections: ChunkSection[];
  blockEntities: BlockEntitySave[];
  scheduledTicks: ScheduledTick[];
  dirtyFlags: ChunkDirtyFlag[];
};

type ChunkStatus =
  | "empty"
  | "terrain_generated"
  | "features_generated"
  | "fully_generated"
  | "player_modified";

type GenerationStageFlags = {
  terrain: boolean;
  caves: boolean;
  fluids: boolean;
  structures: boolean;
  resources: boolean;
  largeVegetation: boolean;
  detailVegetation: boolean;
  environmentOverlays: boolean;
  lighting: boolean;
};
```

### 9.3 Chunk section schema

Each chunk is split into `16 × 16 × 16` vertical sections.

```ts
type ChunkSection = {
  sectionY: number;                     // floor(y / 16)
  blockPalette: BlockState[];
  blockData: string;                    // bit-packed or RLE-encoded indices into blockPalette
  skyLight?: string;                    // packed 0..15 nibbles
  blockLight?: string;                  // packed 0..15 nibbles
  fluidData?: string;                   // separate channel only when required data lives here
  metadata?: Record<string, unknown>;
};
```

Recommended first playable encoding:

```txt
JSON + run-length encoding for blockData
zstd or gzip compression at region-file level
```

Recommended later encoding:

```txt
Palette indices bit-packed by minimum required bits per section
Nibble arrays for light
Binary region file with chunk index
```

**Implemented shape (schema 2).** Each section stores a list of changes to blocks
relative to the terrain regenerated from the seed.

```ts
type VxlwSectionData = {
  SectionY: number;
  BlockPalette: string[];        // canonical block IDs
  ChangePositions: number[];     // local index within the 16³ section
  PaletteIndices: number[];      // index-aligned with ChangePositions
  BlockStates: number[];         // index-aligned; EMPTY when the section is all-default
};
```

`BlockStates` is the on-disk form of §5.1's block state. It is a plain `int` per changed block
rather than the structured object §27 shows, and it is **empty** — not a run of zeros — for any
section with nothing to record, which is nearly all of them. A section whose `BlockStates` is
shorter than `ChangePositions`, empty, or absent reads the remainder as default; that is normal
output, not corruption.

The empty form is a fixed ~17 bytes per section, not zero: Unity's `JsonUtility` serialises a null
array as `[]` rather than dropping the key. The saving is the per-delta zero, which is what scales
— a fully-edited section would otherwise carry roughly 8 KB of zeros.

Light is not persisted at all: `skyLight`/`blockLight` are rebuilt on load.

---

### 9.4 Hybrid freshwater checkpoint

Save one completed simulation step. Use sparse deltas against the exact generation baseline and retain changes in unloaded frontier columns. A newly dry cell in a generated village pool needs an explicit zero override. Omitting it refills the pool on reload. A change in fill alone must dirty the cell even when its block ID is unchanged.

| Record | Required meaning |
|---|---|
| Cell | Position and integer freshwater fill from zero to Q. Preserve finite versus tagged ocean classification wherever regeneration cannot reproduce it. Fixed ocean cells exchange no passive flow with finite neighbors. Account for approved bucket withdrawals and explicit returns as boundary transfers. |
| Frozen store | A frozen full finite cell holds Q units in ice and zero as liquid. Preserve its origin, separate from legacy ice. Thaw transfers that store back exactly once. Mining the tagged ice consumes the reserve once as part of the harvest. Untagged frostglass creates no water. |
| Spring | Position of each installed `freshwater_spring` bore and its cap state. Retain a blocked outlet as an open bore with no accumulated credit. Derive same-height edge-connected groups, available discharge and visual effects on load. A cap never clears downstream fill. |
| Excavation | For each valid dig, record column, starting local top block Y = T and progress through removal of T and T−1. Preserve built terraces. Solid refill, rebuilding above the shaft or changing the floor invalidates the attempt. On successful use of the `well_auger` at T−2, retire the record and store the bore. Do not infer a dig from an existing hole. |
| Pending work | Store the completed tick, outstanding scheduled work, ordering or cursor, suspended boundary work and any rate remainder affecting the next step. An equivalent deterministic reconstruction must produce the same next step and must not repeat a discharge. |

Keep the generated baseline and its changes distinct. Restore terrain and edits, then all water records and pending work before enabling actors, sampling the waterline or advancing time. A closed or unloaded boundary transfers zero. Retain frontier work while suspended and resume its persisted schedule only when eligible. There is no catch-up discharge or production debt for blocked, unloaded or paused time. Rebuild the presentation from the same partial heights as gameplay.

Reject duplicate or out-of-range records, incomplete required arrays, inconsistent cap or ice state, impossible bucket amounts and missing changed regions. The general defaults for legacy block states and the repair table in §22 cannot recreate missing required water data. A simulated change counts as a saved edit even when no player touched the region.

---

## 10. Block state schema

```ts
type BlockState = {
  blockId: string;
  state?: Record<string, string | number | boolean>;
};
```

Examples:

```json
{ "blockId": "branchwood_log", "state": { "axis": "y", "treeVariant": "crownbranch", "natural": true } }
```

```json
{ "blockId": "snowpack", "state": { "depth": 3 } }
```

```json
{ "blockId": "tended_soil", "state": { "moisture": 5, "plantedCropId": "meadow_grain" } }
```

Block state rules:

| Rule | Requirement |
|---|---|
| State keys use camelCase | Example: `treeVariant`, `decayDistance`, `fuelSecondsRemaining`. |
| State values are primitive | Use block entities for inventories or complex nested data. |
| Unknown state keys are preserved | Engine may ignore unknown keys but should not delete them during load/save. |
| State defaults come from registry | Missing state keys use default values from the block registry. |
| Large state is not allowed | Inventories, station progress, and custom names belong in block entities. |

Save the exact remaining Fireplace charge in the placed `fireplace` cell.
The explicit spent state (`2`) keeps a generated hearth cold after reload.
A recovered Fireplace carries no charge. Neither `chimney` blocks nor local
smoke require a separate inventory or simulation record.

---

## 11. Block entity schema

Use block entities for blocks with inventory, timers, ownership, custom names, or complex state.

```ts
type BlockEntitySave = {
  blockEntityId: string;
  blockId: string;
  position: Vec3i;
  type: BlockEntityType;
  version: number;
  data: Record<string, unknown>;
};

type BlockEntityType =
  | "container"
  | "crafting_station"
  | "fuel_station"
  | "campfire"
  | "kiln"
  | "forge"
  | "mend_bench"
  | "tool_rack"
  | "crop"
  | "loot_container"
  | "sign_or_note";
```

Container data:

```ts
type ContainerBlockEntityData = {
  displayName?: string;
  slots: InventorySlot[];
  locked?: boolean;
  ownerPlayerId?: string;
  lootState?: GeneratedLootContainerState;
};
```

Station data:

Only the Clay Kiln and Bellows Forge use the station fuel fields below. Omit both fields for a Campfire, including one beneath a boiler. Store the Campfire’s lit state separately from the boiler’s water balance. A Fireplace keeps its own charge in the placed block.

```ts
type StationBlockEntityData = {
  stationId: "campfire" | "clay_kiln" | "bellows_forge" | "prep_board" | "mend_bench";
  inputSlots: InventorySlot[];
  fuelSlot?: InventorySlot;
  outputSlots: InventorySlot[];
  activeRecipeId?: string;
  progressTicks: number;
  fuelTicksRemaining?: number;
  totalCraftTicks?: number;
};
```

---

## 12. Item stack and inventory schema

### 12.1 Item stack

Schema 2 writes canonical item IDs, count, durability and optional `ContentId`. The
last field distinguishes otherwise identical stacks with different contents. Missing
values mean empty contents. Keep the discriminator when transferring a stack between
the backpack, hotbar, ground, placed storage and station slots. Reject incompatible
merges and occupied slots beyond the inventory limit. The broader metadata model below
describes the target schema.

```ts
type ItemStack = {
  itemId: string;
  count: number;
  metadata?: ItemMetadata;
};

type ItemMetadata = {
  durability?: {
    current: number;
    max: number;
    repairCount: number;
  };
  fluid?: {
    fluidId: "freshwater" | "brine" | "emberflow";
    amount: number;
  };
  blockState?: Record<string, string | number | boolean>;
  customName?: string;
  containerContents?: InventorySlot[];
  originalMissingId?: string;
};
```

**Hybrid buckets.** Persist the freshwater type and exact integer amount in every owner’s stack, including hands, containers, stations, ground drops and disconnected player records. A content ID alone cannot distinguish two partial fills. Zero is the empty vessel. A nonempty freshwater bucket contains at most 4Q on Easy, Q on Normal or Q/4 on Hard. At the candidate resolution the limits are 64, 16 and 4 units. Never scale the stored amount on load or infer fullness from the item ID. Keep bucket stacks at one. Preserve brine behavior.

### 12.2 Inventory slot

Tool IDs from the earlier naming scheme are accepted when loading inventories, containers, and crafting station state. The next save writes the canonical Knife, Pickaxe, and Axe IDs.

```ts
type InventorySlot = {
  slotIndex: number;
  locked: boolean;
  filterItemId?: string;
  stack?: ItemStack;
};
```

### 12.3 Inventory container

```ts
type InventorySave = {
  inventoryId: string;
  ownerType: "player" | "block_entity" | "entity" | "temporary_ui";
  slots: InventorySlot[];
  selectedHotbarSlot?: number;
};
```

Stack compatibility must match the Survival inventory rules:

```ts
canStack = same itemId
    && same metadata
    && same durability state if applicable
    && same fluid contents if applicable
    && same container contents hash if applicable;
```

---

## 13. Player save schema

This proposed player record has its own format identifier. The current loader checks
the integer schema version in the world manifest.

```ts
type PlayerSave = {
  playerId: string;
  displayName: string;
  schemaVersion: string;
  lastSavedAtUtc: string;

  dimensionId: string;
  position: Vec3d;
  rotation: Vec2f;
  velocity: Vec3d;

  gameMode: "survival" | "creative";
  creativeFlight?: boolean;        // false if absent, ignored for Survival
  spawnPoint?: PlayerSpawnPoint;

  hotbar: InventorySave;
  backpack: InventorySave;
  equipment: InventorySave;
  cursorStack?: ItemStack;

  survivalState?: SurvivalPlayerState;
  creativeState?: CreativePlayerState;
  recipeState: PlayerRecipeState;
  mapState?: PlayerMapState;
  permissions?: PlayerPermissionState;
};

type Vec3d = { x: number; y: number; z: number };
type Vec2f = { yaw: number; pitch: number };
```

Reserved survival fields:

```ts
type SurvivalPlayerState = {
  health: number;
  maxHealth: number;
  hunger?: number;
  thirst?: number;
  stamina?: number;
  temperatureExposure?: number;
  statusEffects: StatusEffectSave[];
  deathState?: PlayerDeathState;
};
```

The detailed survival stat math is reserved for a future player ruleset.

Creative state:

```ts
type CreativePlayerState = {
  flightEnabled: boolean;
  noClipEnabled: boolean;
  selectedCatalogCategory?: string;
  selectedWorldEditTool?: string;
  worldEditClipboardId?: string;
  undoStackRefs: string[];
  redoStackRefs: string[];
};
```

---

## 14. Environment save schema

Environment data belongs in `dimensions/main/environment.json`.

Save only durable state and transition state. Derived values such as current sky light can be recalculated unless a cache is needed.

```ts
type EnvironmentSave = {
  environmentVersion: string;
  worldTimeTicks: number;
  dayIndex: number;
  timeOfDayTicks: number;

  daylightCycle: boolean;
  dynamicWeather: boolean;

  currentWeather: WeatherRuntimeState;
  nextWeather?: WeatherTransitionState;
  cloudState: CloudSaveState;
  windState: WindSaveState;
  randomState: DeterministicRandomState;
};

type WeatherRuntimeState = {
  weatherState:
    | "CLEAR"
    | "PARTLY_CLOUDY"
    | "OVERCAST"
    | "LIGHT_RAIN"
    | "HEAVY_RAIN"
    | "THUNDERSTORM"
    | "LIGHT_SNOW"
    | "HEAVY_SNOW"
    | "BLIZZARD"
    | "FOG";
  precipitationIntensity: number;
  stormIntensity: number;
  fogDensity: number;
  startedAtTick: number;
  minimumEndTick: number;
};
```

Snowpack, ice, stormglass, and charred logs are saved as normal chunk blocks or block states.

---

## 15. Structure save schema

### 15.1 Generation identity

For [template generation](voxel_structure_generation_ruleset.md), read the preset, seed, population option, terrain revision and structure generation version together. Pin the catalog by ID and digest. Compute the digest over canonical gameplay content, including template IDs and revisions, blocks and state, variants, palettes, markers, placement constraints and selection tables. Exclude authoring paths, texture choices and file ordering. A local Creative library cannot participate in seed generation.

Use a distinct generation revision when a change can move a building, alter the blocks beneath an edit or change a functional binding. Never reuse Alpha 56 Survival Terrain revision 2 for the new layout. Validate the generation profile before loading edits or opening a host. A compatible earlier world continues only with its original generator under the supported schema. Never infer a missing catalog from the installed default. If exact reconstruction is unavailable, leave the slot untouched and offer a new world. Flat Builder stays independent of the generation catalog when it contains only ordinary builds or materialized Creative copies.

### 15.2 Instance records

The proposed `dimensions/main/structures.json` represents the logical records below. The manifest, generator and structure records must agree on `structureVersion`. Store one accepted instance for all affected core chunks. A rejected or provisional claim cannot create an instance, resident or loot grant.

```ts
type StructureSaveFile = {
  structureVersion: string;
  instances: StructureInstanceState[];
  generatedRegionClaims: StructureRegionClaim[];
};

type StructureInstanceState = {
  instanceId: string;
  defId: string;
  defVersion: number;
  structureSeed: string;
  template?: {                     // required for every template-generated instance
    templateId: string;
    templateRevision: number;
    variantId?: string;
    paletteId?: string;
    terrainStrategy: string;
    gradeY: number;
    markers: { markerId: string; position: Vec3i }[];
  };
  anchor: Vec3i;
  rotation: 0 | 90 | 180 | 270;
  boundingBox: AABB;
  generatedAtWorldTimeTicks: number;
  generatedInChunks: ChunkCoord[];
  stateFlags: string[];
  lootContainerIds: string[];
  discoveredByPlayerIds: string[];
};

type StructureRegionClaim = {
  regionSizeChunks: number;
  regionX: number;
  regionZ: number;
  structureDefId: string;
  instanceId?: string;
  placementResult: "placed" | "rejected" | "reserved";
};
```

Loot containers are stored as block entities in chunks and referenced by `lootContainerIds`.

Record the accepted world anchor, rotation, bounds and affected chunks, including supports and access works. Preserve resolved variant and palette choices where applicable. Store any additional grading, foundation or material choices the pinned generator cannot reproduce exactly. Keep generated settlements and their complete write footprints inside the core under [ADR 0013](../../architecture/decisions/0013-streamed-worlds.md).

Use `(instanceId, markerId)` for stable functional bindings. Two homes can each have `bed.resident.01`. Resolve each marker to its transformed world cell and preserve its association with the relevant resident, guest, work post, doorway or story record. Never reassign a bed by scanning for the nearest block on load.

Retain each directional block state needed to interpret an edited or manually placed design without a template file. A bed with its foot facing east must still occupy the same two cells after reload. Check head and foot membership, stair direction and both door panels across chunk boundaries. Preserve deliberate removals without recreating missing halves.

### 15.3 Restore order

1. Verify the pinned inputs and reconstruct the original baseline in empty staging storage. Match accepted instances, transforms, grades, claims and marker locations. Duplicate identities or a mismatch in the original layout fail validation before adoption.
2. Overlay changes in committed order, including explicit air, state-only edits, emptied water cells, opened containers and removed fixtures. Restore population, assignments, door closures, inventories and simulation state from the same checkpoint.
3. Rebuild navigation and check fixture usability against the edited world before scheduling residents. A removed bed or wall is a valid edit. Preserve the binding and suspend any use that now fails. Never stamp over edits, repeat furnishing or grant loot, story progress or residents again.

A template saved by an author lives outside the world slot. A successful offline Creative placement becomes ordinary block and state edits with fresh identities and sanitized contents under the [Creative rules](voxel_creative_ruleset.md). It grants no settlement claims. Each capture or placement must fit inside one fully loaded simulation domain, including all supports, clearance and access. Allow ordinary chunk crossings inside that domain. Reject a crossing between the generated core and streamed frontier. A saved build must reopen even after the author deletes the source file.

---

## 16. Vegetation save schema

Vegetation data belongs in `dimensions/main/vegetation.json`.

```ts
type VegetationSaveFile = {
  vegetationVersion: string;
  saplings: SaplingState[];
  wildRegrowthMarkers: WildRegrowthMarker[];
  pendingLeafDecayPositions: Vec3i[];
  generatedChunkVegetationVersions: ChunkVegetationVersion[];
};

type SaplingState = {
  position: Vec3i;
  ageStage: 0 | 1 | 2 | 3 | 4;
  plantedByPlayer: boolean;
  targetVariant?: string;
  nextGrowthCheckTick: number;
};

type WildRegrowthMarker = {
  blockId: string;
  position: Vec3i;
  biomeId: string;
  harvestedAtTick: number;
  regrowAfterTicks: number;
  maxAttempts: number;
};

type ChunkVegetationVersion = {
  chunkX: number;
  chunkZ: number;
  largeVegetationVersion: string;
  detailVegetationVersion: string;
};
```

Generated trees and plants are primarily saved as normal chunk block data after chunk generation.

---

## 17. Map, discovery, and wayflag schema

Maps and wayflags may be saved separately from chunks if the UI needs quick access.

```ts
type MapIndex = {
  mapVersion: string;
  playerMaps: Record<string, PlayerMapState>;
  globalMarkers: MapMarker[];
};

type PlayerMapState = {
  discoveredChunks: ChunkCoord[];
  discoveredStructures: string[];
  customMarkers: MapMarker[];
};

type MapMarker = {
  markerId: string;
  dimensionId: string;
  position: Vec3i;
  markerType: "wayflag" | "structure" | "death" | "custom";
  label?: string;
  color?: string;
  visibleToPlayerIds?: string[];
};
```

---

## 18. Menu and local session schema

Most menu state should not be stored in the world save. Store only local convenience state.

```ts
type LocalSessionSave = {
  lastOpenedScreen?: string;
  selectedSaveId?: string;
  uiScale?: number;
  language?: string;
  autosaveMinutes?: number;
  lastSelectedCreativeCategory?: string;
  lastSelectedWorldEditTool?: string;
};
```

Do not store temporary confirmation dialogs, drag-and-drop cursor previews, or unsaved UI text fields in the world save.

---


## 19. LAN multiplayer save profile

LAN multiplayer uses the same world save schema as single-player, with host-only authority for world writes.

Rules:

| Rule | Behavior |
|---|---|
| Authoritative writer | The host is the only writer of multiplayer world state. |
| Client storage | Clients may store local UI/session convenience values, but not authoritative world chunks, registries, structure state, vegetation state, or environment state. |
| Host start | Before hosting, the host loads the selected save or generates the canonical world preset, then validates ruleset, registry, bounds, chunk size, seed, environment, structure, and vegetation metadata. |
| Client join | Client receives host metadata, validates compatibility, generates the deterministic baseline, then applies host snapshot/deltas. |
| Host shutdown | Host saves dirty world state before completing session shutdown. |
| Save failure | If host save-on-shutdown fails, keep the session active when possible and show a blocking error instead of silently disconnecting clients. |
| Reconnect | Reconnected clients treat the host as authoritative and resync from snapshot/deltas. |

Default LAN save intent:

```txt
<saveId>.vxlworld/
  manifest.json
  rules.json
  dimensions/main/*
  players/<hostPlayerId>.json
  players/<remotePlayerId>.json
  ui/local-session.json
```

Required metadata match before restoring a host save:

```txt
schemaVersion
worldPreset
core dimensions and applicable frontier limit
bounds / dimension limits
chunkSize
seed
waterRulesId, unitsPerCell and saved world difficulty for hybrid worlds
blockRegistryHash, itemRegistryHash (unrelated local drift may warn, network admission still requires exact matches)
environmentStateHash, when environment state is deterministic
terrainRevision and the required generation and catalog identity from §15
structureStateHash, when structures are generated
vegetationStateHash, when vegetation is generated
```

Clients should not overwrite host state during join. Any local cached session data must be discarded or treated as non-authoritative when the host snapshot arrives.

---

## 20. Autosave and transaction rules

Autosave interval is controlled by the Settings menu.

```ts
autosaveIntervalSeconds = settings.autosaveMinutes * 60;
```

Save transaction sequence:

```txt
1. Pause chunk unload for dirty chunks selected for save.
2. Snapshot player state, environment state, structure state, and dirty chunk list.
3. Write changed files to temporary `.tmp` files.
4. Flush temporary files.
5. Validate checksums.
6. Atomically rename `.tmp` files over old files.
7. Update `manifest.json` last, also using temporary write + atomic rename.
8. Clear dirty flags only for data included in the successful transaction.
```

The current region writer stages the entire `regions.tmp` directory, moves the
last complete `regions` to `regions.bak`, then promotes the staged directory.
If Windows briefly denies a rename, the writer retries only that move while
the original kind of source exists and the destination remains vacant. The
five waits total 31 ms per affected move. This applies to region swaps,
transaction parts and journal markers during publication and recovery.
Disk-full errors, missing sources and occupied targets fail immediately.
The synchronous save diagnostic includes the operation and hexadecimal
error code without including the filesystem path.

The writer stages the complete generation in `.vxl-transaction/next`, checks
the flushed files, then moves the previous parts to `prior` and publishes
the replacements with `manifest.json` last. If interrupted before the commit
marker, the next recovery restores the previous generation. After commit,
recovery keeps the new generation and removes staging.

**Hybrid transaction requirement.** A scoop or pour can change several regions and one inventory. Capture them together with pending water work and the same world tick. Stage all participants as one recoverable generation. Publish the generation only after validation and retain the previous complete one until success. A region swap by itself is insufficient. After an interrupted save, restore the previous complete generation or the complete new one. Never recover half a transfer.

**Structure transaction requirement.** Capture affected regions, instance records, marker bindings, population and dependent gameplay state at one simulation boundary. Include them in the same journaled generation under [ADR 0014](../../architecture/decisions/0014-world-publication.md). Recovery must restore either the whole prior generation or the whole committed one. Keep the current schema policy in §2.

Crash safety rule:

```ts
if .tmp files exist on load:
    ignore incomplete tmp files unless a transaction journal says commit was complete;
```

**Illustrative transaction journal fields**

```ts
type SaveTransactionJournal = {
  transactionId: string;
  startedAtUtc: string;
  files: string[];
  status: "started" | "files_written" | "committed";
};
```

---

## 21. Dirty tracking

Dirty flags should be granular enough to avoid full-world saves.

| Dirty Flag | Meaning | Save Target |
|---|---|---|
| `water_state` | Fill, ice, spring, cap, excavation or pending step changed | Affected regions and simulation work in the same commit as changed vessels |
| `chunk_blocks` | Blocks changed in chunk | Region file chunk entry |
| `chunk_light` | Light cache changed | Region file chunk entry or cache rebuild |
| `block_entities` | Container/station data changed | Region file chunk entry |
| `player_state` | Player moved, inventory changed, mode changed | Player file |
| `environment_state` | Time/weather transition changed | Environment file |
| `structure_state` | Instance, claim, binding, discovery or loot changed | Structure state, affected chunks and dependent population or gameplay records |
| `vegetation_state` | Growth marker, sapling, decay queue changed | Vegetation file and affected chunks |
| `rules_state` | World settings changed | rules.json and manifest if needed |

---

## 22. Validation and repair

### 22.1 Load validation

Required checks:

```txt
manifest.json exists and parses
schemaVersion matches the current schema (exact match; otherwise refuse load)
worldSeed exists
main dimension exists
player file exists for selected player
water compatibility and all records in §9.4 pass before play
required generation inputs and the unedited structure baseline match §15
instance and marker keys are unique in scope and all saved references resolve
registry hashes match, or only unrelated drift is logged as a non-fatal warning
region files have valid chunk indexes
chunk coordinates match region coordinates
block palette IDs exist or can become missing_block
item IDs exist or can become missing_item
block entities point to matching block positions
container slot counts match container definitions
```

### 22.2 Repair behavior

| Problem | Repair |
|---|---|
| Missing optional UI file | Recreate with defaults |
| Missing thumbnail | Regenerate when world loads |
| Missing non-loaded region | Regenerate only from the pinned baseline if proven untouched. Refuse recovery when required changes are missing. |
| Corrupt generated-only chunk with no player edits | Rebuild from the pinned baseline only if no required changes are missing. |
| Corrupt player-modified chunk | Recover a complete verified generation or refuse load and preserve the slot. |
| Unknown unrelated block ID | Use `missing_block` placeholder |
| Unknown unrelated item ID | Use `missing_item` placeholder |
| Invalid player position | Move player to world spawn or last safe position |
| Invalid environment value | Clamp to valid range and mark save repaired |

### 22.3 Last safe position

```ts
type LastSafePosition = {
  dimensionId: string;
  position: Vec3d;
  recordedAtWorldTimeTicks: number;
};
```

Update rule:

```ts
if player is standing on solid block
   and head space is air
   and not in damage fluid
   and not falling:
      update lastSafePosition every 5 seconds;
```

---

## 23. Compatibility policy

| Scenario | Behavior |
|---|---|
| Save schema does not match current schema | Refuse load with: "World save schema {n} is unsupported (expected {m})." |
| Hybrid marker, required content or water checkpoint missing or incompatible | Refuse load, preserve the original and offer a separate new world. |
| Unrelated registry hash mismatch | Log a non-fatal warning and continue loading. |
| Required catalog, generation revision or instance binding incompatible | Preserve the slot. Refuse loading and hosting. Never substitute a newer design. |
| Missing unrelated block or item content | Resolve to `missing_block` / `missing_item` placeholders and warn. |
| Missing optional content pack | Load with placeholders if content is not required. |
| Corrupt generated-only chunk with no player edits | Apply §22.2 only with the original baseline and proof that no changes are missing. |
| Corrupt player-modified chunk | Recover a complete verified generation or refuse load and preserve the slot. |
| Experimental rules enabled | Show warning in World Details menu. |

### 23.1 Older freshwater worlds

Normal play, hosting and join never migrate a save. An optional offline converter may operate on a separate copy only when it recognizes the complete source format and can reproduce the old generator, edits, ocean tags and fluid state. Preserve the original and refuse uncertain inputs. Do not classify water by height, size or present connectivity.

1. Reconstruct the old world at its saved tick. Keep tagged oceans fixed. Convert each remaining freshwater source to Q stored units, including all ordinary village pool cells. Convert each occupied flow cell once by integrating its undisplaced surface over the cell footprint, rounding to the nearest unit with ties up and limiting the result to 1…Q. Report quantization. Empty cells stay dry. Preserve brine and Emberflow. Create no implicit spring or excavation record.
2. Give each old full freshwater bucket Q units regardless of difficulty. On Easy that is a quarter bucket. On Hard require three additional empty vessels owned by the same inventory to split the amount into four equal fills. If a safe split is impossible, refuse conversion. Never discard overflow, create vessels or borrow from another owner.
3. Rebuild active work for the converted state without advancing time. Compare the conversion ledger against the fresh checkpoint after reload, including each vessel, unchanged boundaries and dry overrides. Report conversions and splits. Publish the separate output only after validation. The new marker prevents a second conversion.

### 23.2 Acceptance

Save mid-breach, with a capped neighbor beside an open bore, halfway through excavation and after partial transfers on all difficulties. Repeat across chunk edges, frontier unload and reload, freeze and thaw, and a simulated interrupted write. Compare the restored state and next steps with uninterrupted play. Verify that legacy and incompatible hybrid saves remain untouched.

For a template home spanning core chunks, remove a wall and a bed, empty a chest and save during a pending door closure. Interrupt publication before and after commit and run recovery twice. Check the same household, unavailable bed, doorway state, edits and inventory against the matching complete checkpoint. Repeat with a changed catalog digest and with a missing instance record. Both failures must leave the slot intact. Reopen a separate Creative build after deleting its source template.

---

## 24. Checksums and integrity

Recommended checksum fields:

| Scope | Field | Purpose |
|---|---|---|
| Manifest | `checksum` | Detect partial writes or manual edits |
| Region file | `checksum` | Detect region-level corruption |
| Chunk entry | `chunkChecksum` | Detect individual chunk corruption |
| Registry manifest | `contentHash` | Detect registry mismatch |

Checksum rule:

```ts
checksum = hash(canonicalSerializedBytesWithoutChecksumField);
```

Use a stable canonical JSON serialization for JSON files, or a binary checksum for binary region files.

---

## 25. Save size strategy

| Data Type | Save Strategy |
|---|---|
| Deterministic untouched terrain | Regenerate from seed and pinned generation inputs only when no edits are missing |
| Player-modified blocks | Save full changed chunk section or chunk |
| Lighting | Save cache only if useful; otherwise rebuild on load |
| Weather derived values | Recalculate from environment state |
| Structure templates | Store catalog identity, resolved instances and deltas. Save Creative placements as edits. Keep source files outside world saves. |
| Loot state | Save generated container contents and opened state |
| Vegetation growth | Save only saplings, regrowth markers, and decay queues |
| Creative undo history | Save only if configured; otherwise session-only |

First playable recommendation:

```txt
Save full chunks once generated or modified.
Optimize to generated-delta storage later.
```

---

## 26. Example player save

This example illustrates the proposed player record in section 13. The world
manifest must still specify schema 2.

```json
{
  "playerId": "local_player",
  "displayName": "Player",
  "schemaVersion": "1.0.0",
  "lastSavedAtUtc": "2026-06-06T15:30:00Z",
  "dimensionId": "main",
  "position": { "x": 8.5, "y": 105.0, "z": -12.5 },
  "rotation": { "yaw": 90, "pitch": 0 },
  "velocity": { "x": 0, "y": 0, "z": 0 },
  "gameMode": "survival",
  "spawnPoint": {
    "dimensionId": "main",
    "position": { "x": 8, "y": 104, "z": -12 },
    "source": "world_spawn"
  },
  "hotbar": {
    "inventoryId": "local_player_hotbar",
    "ownerType": "player",
    "selectedHotbarSlot": 0,
    "slots": [
      {
        "slotIndex": 0,
        "locked": false,
        "stack": {
          "itemId": "flint_pickaxe",
          "count": 1,
          "metadata": {
            "durability": { "current": 74, "max": 90, "repairCount": 0 }
          }
        }
      }
    ]
  },
  "backpack": {
    "inventoryId": "local_player_backpack",
    "ownerType": "player",
    "slots": []
  },
  "equipment": {
    "inventoryId": "local_player_equipment",
    "ownerType": "player",
    "slots": []
  },
  "recipeState": {
    "knownRecipeIds": ["craft_work_plank", "craft_stout_pole", "craft_flint_pickaxe"],
    "pinnedRecipeIds": []
  }
}
```

---

## 27. Example chunk section

```json
{
  "sectionY": 6,
  "blockPalette": [
    { "blockId": "air" },
    { "blockId": "graystone" },
    { "blockId": "loose_loam" },
    { "blockId": "meadow_turf" },
    { "blockId": "branchwood_log", "state": { "axis": "y", "treeVariant": "crownbranch", "natural": true } },
    { "blockId": "leafmoss", "state": { "leafVariant": "crownbranch", "persistent": false, "decayDistance": 2 } }
  ],
  "blockData": "rle:1x120,2x20,3x16,0x3800,4x5,5x30",
  "skyLight": "packed-nibbles-base64-or-rle",
  "blockLight": "packed-nibbles-base64-or-rle"
}
```

---

## 28. Minimal implementation checklist

Required for first playable save/versioning:

```txt
Save manifest schema
World rules schema
Player save schema
Inventory and item stack schema
Chunk schema with section palette storage
Block entity schema for containers and stations
Environment save file
Structure instances, pinned catalog, scoped marker references and recovery checks
Vegetation save file for saplings/regrowth/decay
Stable registry ID policy
Missing block/item placeholder policy
Autosave transaction sequence
Exact schemaVersion match check (refuse load on mismatch)
Hybrid rules match, sparse fills, springs, excavation, frozen stores and partial bucket checks
Consistent world, work queue and inventory generation across interrupted writes
Registry hash mismatch warning
Load validation and safe player position repair
```

Recommended later:

```txt
Binary region format
Content pack dependency resolver
Chunk-level checksums
World diff/export format
Cloud sync conflict resolution
Multiplayer authority snapshots
```

## Electricity and automation — Addendum M

Persist electrical topology, stable component IDs, fire lit state, tank quantity and fractional consumption, breaker state/order, switch state, device assignments and control pairings in one coherent generation with inventory and clock. Rebuild derived connectivity before actions. Campfires have no fuel account; retain fuel fields only for stations that use fuel. Reject unsupported electrical revisions without overwriting saves.
