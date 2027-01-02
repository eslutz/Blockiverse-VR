# Voxel Survival and Crafting Ruleset

This document defines the canonical Blockiverse survival/crafting ruleset, including block types, terrain, resources, tools, crafting, mining, world generation, inventory behavior, and progression. Runtime implementation should replace temporary registries and world presets with the canonical IDs, schemas, and rules defined here and in the companion documents.

**Hybrid freshwater · Addendum L.** The water rules in this revision describe the
planned simulation. Use a matching game and world version. Never reinterpret a
pre-change freshwater source as a working well on load.

Assumptions:

- `1 block = 1 cubic tile`
- Read bounds and sea level from the compatible generation preset and save. The current new Survival Terrain baseline is 128 blocks high with sea level 64.
- The older 256-high example below cannot be used to infer a waterline or classify an ocean in another preset.
- Chunks are `16 × 16` columns
- Game simulation runs at `20 ticks/second`


## 0. Canonical implementation direction

The ruleset-defined Blockiverse world is the source of truth for implementation. See [Living settlements](voxel_living_settlements_ruleset.md) for people, husbandry, night encounters, the six field gear recipes and the new-world boundary.

Implementation rules:

| Area | Canonical Rule |
|---|---|
| World registry | Runtime block, item, recipe, and tool registries should use the IDs in this ruleset and companion rulesets. |
| Existing worlds | Create a new world for living settlements. The unreleased build rejects older saves without attempting migration. |
| Movement and block editing | Keep the refined VR locomotion, XR ray interaction, block placement, and block removal behavior, but point it at canonical world data. |
| Networking | Keep host-authoritative mutation validation and delta synchronization, but synchronize canonical world metadata, registry versions, structure state, vegetation state, and environment state. |
| Vertical slices | A development slice may implement a subset of the canonical content, but it should not introduce separate gameplay names or incompatible schemas. Missing canonical content should be marked unavailable, not replaced by a parallel vocabulary. |

### 0.1 Historical temporary IDs

The following mapping describes old design terminology. It does not authorize a save importer.

Use this table only for save migration, test fixture migration, or code refactors from earlier temporary registries. Player-facing UI and new saves should use the canonical IDs.

| Legacy / Temporary Term | Canonical Target | Migration Notes |
|---|---|---|
| `Loam` | `loose_loam` | Direct terrain-soil migration. |
| `Slate` | `dark_slate` or `graystone` | Prefer `dark_slate` for deeper stone and `graystone` for generic generated stone. |
| `Timber` | `branchwood_log` | If the old block represented processed lumber, migrate to `work_plank`. |
| `Leafmass` | `leafmoss` | Preserve leaf metadata when available. |
| `Clearstone` | `lumen_quartz_cluster` or `clearpane_glass` | Use `lumen_quartz_cluster` for natural crystal, `clearpane_glass` for crafted transparent blocks. |
| `Coalstone` | `embercoal_seam` | Natural resource node migration. |
| `Copperstone` | `rosycopper_bloom` | Natural resource node migration. |
| `Ironstone` | `rustcore_ore` | Natural resource node migration. |
| `Workbench` | `build_table` | Station migration. |
| `Torchbud` | `glowwick` | Early light-source migration. |
| `Storage Crate` | `storage_crate` | Container migration. |
| `Chipper` | `axe` or `knife` family | Use `axe` for wood/leaf harvesting; use `knife` for cutting/resin behavior. |
| `Pick` | `pickaxe` family | Stone and ore harvesting. |
| `Mallet` | `mallet` | Preserve as canonical tool class. |
| `Recovery Wrap` | `field_bandage` | Healing/utility item migration. |

### 0.2 Canonical development slice rule

When implementing in stages, start with the smallest canonical slice that proves the game loop while remaining compatible with the full ruleset:

```txt
survival_terrain world preset
canonical chunk size 16
canonical block registry loader
branchwood / flint / rosycopper / bronze / ironroot / deepsteel / starforged material path
Pickaxe, Spade, Axe, Sickle, Mallet, Knife, and Tiller tool classes
Build Table, Clay Kiln, Bellows Forge, Campfire, and Storage Crate stations
host-authoritative block mutation commands
save/version metadata from voxel_save_versioning_schema.md
```

---

## 1. Core Stat Model

### 1.1 Harvest Tiers

| Tier | Tier Name | Main Materials | Intended Progression |
|---:|---|---|---|
| 0 | Bare | Hands, simple gathering | Plants, loose soil, surface items |
| 1 | Reedwood | Branchwood tools | Basic stone, logs, soft blocks |
| 2 | Flint | Flint tools | Coal, copper, tin, granite |
| 3 | Rosycopper | Copper tools | Iron, basalt, quartz |
| 4 | Bronze | Bronze tools | Sunmetal, tougher stone |
| 5 | Ironroot | Iron tools | Deep stone, umbralite |
| 6 | Deepsteel | Deepsteel tools | Staropal, highest natural blocks |
| 7 | Starforged | Endgame tools | All breakable blocks quickly |

### 1.2 Tool Classes

| Tool Class | Game Name | Primary Use |
|---|---|---|
| `HAND` | Bare Hand | Very soft blocks and gathering |
| `PICKAXE` | Pickaxe | Stone, ores, crystals |
| `SPADE` | Spade | Soil, sand, clay, snow |
| `AXE` | Axe | Logs, planks, woody blocks |
| `SICKLE` | Sickle | Plants, fiber, crops |
| `MALLET` | Mallet | Crafted stone/brick blocks, salvage |
| `KNIFE` | Knife | Cutting, food prep, hide, vines |
| `TILLER` | Tiller | Farming soil preparation |
| `WELL_AUGER` | Well Auger | Open a spring bore in an eligible excavated floor (§7.5) |

### 1.3 Suggested Block Schema

```ts
type BlockDef = {
  id: string;
  name: string;
  category: "terrain" | "stone" | "resource_node" | "plant" | "crafted" | "fluid";
  hardness: number;              // Used by mining formula
  preferredTool: ToolClass | null;
  minTier: number;
  stackMax: number;
  drops: DropRule[];
  tags: string[];
  placement?: PlacementRule;
};

type DropRule = {
  itemId: string;
  min: number;
  max: number;
  chance: number;                 // 0.0 to 1.0
};
```

### 1.4 Difficulty Model

World creation offers `easy` / `normal` / `hard` (`SurvivalDifficultyProfile`, selected per-world and
persisted per world). The host includes the selected difficulty with the
calendar. Each peer integrates its own needs once per world tick. Rates use
20 ticks per real second at normal speed.

| Effect | Easy | Normal | Hard |
|---|---:|---:|---:|
| Hunger ticks per point | 1,080 (90 min full) | 720 (60 min full) | 480 (40 min full) |
| Thirst ticks per point | 720 (60 min full) | 540 (45 min full) | 360 (30 min full) |
| Submerged air | 1,200 ticks (60 s) | 900 ticks (45 s) | 600 ticks (30 s) |
| Full freshwater bucket (§9.7) | 4 blocks | 1 block | ¼ block |
| Stamina regen rate | ×1 | ×1 | ×1 |
| Starvation damage interval | ×2 (half as often) | ×1 | ×0.5 |
| Starvation damage per interval | ×1 | ×1 | ×2 |
| Hazard damage (lava, cactus, etc.) | 50% | 100% | 150% |
| Environment exposure damage interval | ×2 (half as often) | ×1 | ×0.5 |
| Environment exposure damage per interval | ×1 | ×1 | ×2 |
| Fall damage | 50% | 100% | 150% |

The capacity rule changes how much freshwater a bucket holds. The volume of a
block and the supply from each bore stay constant. A recipe that calls for one
full bucket still consumes one full bucket at the current difficulty.

Difficulty does not change mining times, tool durability, recipe item counts, drop tables, world
generation, or mob-equivalent hazards beyond the damage scaling above — it is a survival-pressure
dial, not a content gate. Stamina regen is intentionally identical across all three: it governs
mining/sprint pacing, not survival pressure. Hazard and fall damage are scaled per-hit
(`ScaleHazardDamage`/`ScaleFallDamage`, rounding up, floor of 1 damage) rather than by changing the
hazard's base damage value, so the same hazard table in §12 applies at every difficulty.

### 1.5 Baseline (Normal) Vitals Constants

```ts
hungerTicksPerPoint = 720;                    // 36 sec per hunger point at 20 ticks/sec
thirstTicksPerPoint = 540;                    // 27 sec per thirst point
staminaRegenTicksPerPoint = 20;               // 1 sec per stamina point
starvationDamageIntervalTicks = 600;          // 30 sec between starvation ticks
starvationDamagePerInterval = 2;
environmentExposureDamageIntervalTicks = 600; // 30 sec between exposure ticks (§5.6 cold gate)
environmentExposureDamagePerInterval = 1;
```

Walking, sprinting, hand crafting and open inventory panels use the same
elapsed-time needs rates as idle play. An actual pause contributes zero.
Accelerated sleep charges hunger and thirst at one quarter rate. At Normal,
14,400 sleep ticks cost 5 food and 6⅔ water. Whole quarter-tick residuals
survive interruption, saves and guest reconnect. Weather, hazards, air and
workstations keep normal tick counts.

---

## 2. Terrain and Block Catalog

Blocks stack to `99` unless otherwise noted.

| Name | ID | Description | Hardness | Tool / Tier | Drops |
|---|---|---|---:|---|---|
| Air | `air` | Empty space. Not collectible. | — | — | None |
| Worldroot | `worldroot` | Unbreakable bottom crust. Prevents falling out of the world. | ∞ | — | None |
| Deepmantle | `deepmantle` | Dense lower-world stone. Hosts rare ores. | 6.0 | Pickaxe / 5 | `deepmantle_rubble ×1` |
| Graystone | `graystone` | Common underground stone. Main building stone. | 2.0 | Pickaxe / 1 | `stone_rubble ×1` |
| Dark Slate | `dark_slate` | Layered dark stone. More common underground. | 2.4 | Pickaxe / 1 | `slate_rubble ×1` |
| Warm Granite | `warm_granite` | Tough speckled stone. Common in highlands. | 2.8 | Pickaxe / 2 | `granite_rubble ×1` |
| White Limestone | `white_limestone` | Pale stone found near caves and coastlines. | 2.0 | Pickaxe / 1 | `limestone_rubble ×1` |
| Black Basalt | `black_basalt` | Hard volcanic stone near emberflow pockets. | 3.8 | Pickaxe / 3 | `basalt_rubble ×1` |
| Meadow Turf | `meadow_turf` | Grassy surface soil. Can spread to nearby loose loam in light. | 0.7 | Spade / 0 | `loose_loam ×1`, 15% `meadow_seed ×1` |
| Dry Turf | `dry_turf` | Dry grass surface block for warm biomes. | 0.7 | Spade / 0 | `loose_loam ×1`, 10% `drygrass_seed ×1` |
| Snowcap Turf | `snowcap_turf` | Frozen grassy soil. Surface block in cold regions. | 0.8 | Spade / 0 | `loose_loam ×1`, 25% `snow_clump ×1` |
| Loose Loam | `loose_loam` | Basic dirt-like soil. Used for farming. | 0.5 | Spade / 0 | `loose_loam ×1` |
| Rootsoil | `rootsoil` | Dark fertile soil beneath forest surfaces. | 0.8 | Spade / 0 | `rootsoil ×1`, 10% `reed_fiber ×1` |
| Claybed | `claybed` | Moist clay deposit. Used for bricks and kilns. | 0.9 | Spade / 0 | `clay_lump ×2–4` |
| River Silt | `river_silt` | Soft sediment near rivers and wetlands. | 0.4 | Spade / 0 | `river_silt ×1`, 20% `clay_lump ×1` |
| Pale Sand | `pale_sand` | Loose sand from beaches and dunes. | 0.4 | Spade / 0 | `pale_sand ×1` |
| Shingle Gravel | `shingle_gravel` | Loose gravel. Early source of flint. | 0.6 | Spade / 0 | `shingle_gravel ×1`, 25% `flint_shard ×1` |
| Snowpack | `snowpack` | Soft snow layer. Can be compressed into snow blocks. | 0.2 | Spade / 0 | `snow_clump ×1–3` |
| Frostglass | `frostglass` | Blue natural ice. Slippery and translucent. | 0.5 | Pickaxe / 1 | 40% `frost_shard ×1` |
| Branchwood Log | `branchwood_log` | Common tree trunk. Core early crafting material. | 1.6 | Axe / 0 | `branchwood_log ×1` |
| Leafmoss | `leafmoss` | Soft leafy canopy block. | 0.2 | Sickle / 0 | `leafmoss ×1`, 20% `meadow_seed ×1` |
| Thornbrush | `thornbrush` | Hazardous shrub. Damages entities walking through it. | 0.3 | Sickle / 0 | `reed_fiber ×1`, 25% `resin_blob ×1` |
| Reedgrass | `reedgrass` | Tall wetland plant. Source of fiber. | 0.1 | Sickle / 0 | `reed_fiber ×1–3` |
| Freshwater | `freshwater` | Drinkable water. Finite inland storage and flow, with tagged ocean boundaries (§5.4). | — | Bucket | `freshwater_bucket` |
| Brine | `brine` | Salty water. Can be boiled into brightsalt. | — | Bucket | `brine_bucket` |
| Emberflow | `emberflow` | Hot damaging fluid. Flows slowly. Creates basalt when cooled. | — | Special | None |
| Wooden Stairs | `wooden_stairs` | One metre of rise in four treads. | 2.0 | Axe / 0 | `wooden_stairs ×1` |
| Cutstone Stairs | `cutstone_stairs` | Stone flight with four treads. | 2.0 | Mallet / 0 | `cutstone_stairs ×1` |
| Work Plank | `work_plank` | Basic crafted wood block. | 1.2 | Axe / 0 | `work_plank ×1` |
| Cutstone Block | `cutstone_block` | Refined stone building block. | 2.8 | Mallet / 1 | `cutstone_block ×1` |
| Fired Brick | `fired_brick_block` | Strong clay brick block. | 2.6 | Mallet / 1 | `fired_brick_block ×1` |
| Clearpane Glass | `clearpane_glass` | Transparent glass block. Fragile. | 0.4 | Mallet / 1 | 50% `glass_shard ×1–2` |
| Mirror Pane | `mirror_pane` | Silvered glass pane. Shows the player their own avatar (issue #340). Fragile. | 0.4 | Mallet / 1 | `mirror_pane ×1` |

### Mirror Pane

A player may place several panes. Only the nearest unobstructed vertical face in
view within six metres shows a reflection. Check both eyes, and stop drawing the
reflection when no face qualifies. The mining prompt moves below the clock while
the mirror is active. One 512 × 512 view shows the local full-body avatar, including
in multiplayer. If the Horizon avatar is unavailable, show the tracked block body.
The reflection shows the player alone. Confirm GPU cost and legibility on both
target headsets before shipping.

The front surface counts for visibility. Do not test a ray into the solid
centre of the block. Both Mirror Pane and Clearpane Glass pass light while
blocking movement and pickups. Either can support a swimmer or block headroom.

---

## 3. Resource Nodes and Raw Resources

If mining removes the support below a loose surface find, the find falls
through the open column to the next support. It stays collectible. Removing
support does not award the find or create a second copy.

Resource nodes are blocks placed during generation. Most require a `Pickaxe`.

| Node Name | ID | Resource Dropped | Description / Use | Hardness | Tool / Tier | Drop Amount |
|---|---|---|---|---:|---|---|
| Surface Pebbles | `surface_pebbles` | `stone_pebble` | Loose stones for first tools and campfires. | 0.2 | Hand / 0 | 1–2 |
| Flinty Shingle | `flinty_shingle` | `flint_shard` | Sharp stone used for early tools. | 0.6 | Spade / 0 | 1–2 |
| Embercoal Seam | `embercoal_seam` | `embercoal` | Fuel for torches, kilns, and forges. | 2.5 | Pickaxe / 2 | 1–3 |
| Rosycopper Bloom | `rosycopper_bloom` | `raw_rosycopper` | Copper-bearing ore. First metal tier. | 3.0 | Pickaxe / 2 | 1–3 |
| Paletin Thread | `paletin_thread` | `raw_paletin` | Tin-like ore used with copper to make bronze. | 3.0 | Pickaxe / 2 | 1–2 |
| Rustcore Ore | `rustcore_ore` | `raw_rustcore` | Iron-bearing ore. Midgame tool material. | 3.8 | Pickaxe / 3 | 1–2 |
| Sunmetal Fleck | `sunmetal_fleck` | `raw_sunmetal` | Rare decorative and electrical-conductive metal. | 4.8 | Pickaxe / 4 | 1 |
| Lumen Quartz Cluster | `lumen_quartz_cluster` | `lumen_crystal` | Glowing crystal for lamps and advanced crafting. | 3.5 | Pickaxe / 3 | 1–3 |
| Niterstone Pocket | `niterstone_pocket` | `spark_niter` | Powder ingredient for flares and blasting charges. | 2.4 | Pickaxe / 2 | 2–5 |
| Brightsalt Crust | `brightsalt_crust` | `brightsalt` | Salt deposit for food preservation and recipes. | 0.5 | Spade / 0 | 2–5 |
| Shellgrit Bed | `shellgrit_bed` | `shellgrit` | Crushed shell mineral for glass, lime, and fertilizer. | 0.6 | Spade / 0 | 2–4 |
| Resin Knot | `resin_knot` | `resin_blob` | Sticky tree resin for torches, glue, and bandages. | 0.4 | Knife / 0 | 1–2 |
| Berrybush | `berrybush` | `berry_cluster` | Picking fruit resets the bush to the initial shoot. | 0.2 | Hand / 0 | 1–5 |
| Grain Stalk | `grain_stalk` | `grain_bundle` | Farm crop used for rations. | 0.2 | Sickle / 0 | 1–2 |
| Umbralite Node | `umbralite_node` | `raw_umbralite` | Deep ore used to make Deepsteel. | 6.5 | Pickaxe / 5 | 1 |
| Staropal Geode | `staropal_geode` | `staropal_shard` | Very rare endgame crystal. | 8.0 | Pickaxe / 6 | 1 |

---

## 4. Resource Placement Rules

Use resource placement after terrain, caves, and fluids are generated.

```ts
attempts = floor(ratePerChunk * biomeModifier)
if random() < fractionalPart(ratePerChunk * biomeModifier):
    attempts += 1

for each attempt:
    center = random position in chunk with Y in allowed range
    if host block is valid:
        place vein using random-walk replacement
```

### 4.1 Vein Placement Table

| Resource Node | Valid Host Blocks | Y Range | Rate / Chunk | Vein or Patch Size | Biome Modifiers |
|---|---|---:|---:|---:|---|
| `surface_pebbles` | Surface loam, turf, silt, gravel | Surface | 14 | 1–3 | Highlands ×1.5, Dunes ×0.7 |
| `flinty_shingle` | Shingle gravel, river silt | Surface to 120 | 8 | 2–8 | Rivers/Wetlands ×1.6, Dunes ×1.2 |
| `embercoal_seam` | Graystone, dark slate | 35–135 | 10 | 4–16 | Pinewild ×1.2, Tundra ×1.3 |
| `rosycopper_bloom` | Graystone, granite, limestone | 45–150 | 8 | 3–10 | Drybrush ×1.4, Dunes ×1.2 |
| `paletin_thread` | Limestone, dark slate | 25–115 | 4 | 2–7 | Wetlands ×1.7, Highlands ×1.2 |
| `rustcore_ore` | Dark slate, basalt, deepmantle | 15–95 | 6 | 3–8 | Highlands ×1.5 |
| `sunmetal_fleck` | Granite, basalt | 10–65 | 1.2 | 1–4 | Dunes ×1.8, Drybrush ×1.3 |
| `lumen_quartz_cluster` | Limestone, graystone, cave walls | 15–120 | 3 | 2–6 | Caves exposed to air ×2.0 |
| `niterstone_pocket` | Limestone, dry stone | 40–130 | 3 | 2–6 | Dunes ×1.5, Drybrush ×1.4 |
| `brightsalt_crust` | Pale sand, brine shore, dry lakebed | Surface to 105 | 5 | 3–12 | Dunes ×2.0, Coast ×1.4 |
| `shellgrit_bed` | Beach sand, limestone, river silt | Surface to 105 | 4 | 3–10 | Coast ×2.0, Wetlands ×1.3 |
| `resin_knot` | Branchwood log | Tree surface | 0.15 per log | 1 | Pinewild ×1.5 |
| `berrybush` | Meadow turf, rootsoil | Surface | 2 | 1–4 | Meadow ×1.6, Pinewild ×1.2 |
| `grain_stalk` | Meadow turf, river silt | Surface | 1.5 | 2–6 | Meadow ×1.4, Wetlands ×1.3 |
| `umbralite_node` | Deepmantle, basalt | 5–35 | 0.8 | 1–4 | Near emberflow ×1.8 |
| `staropal_geode` | Deepmantle | 2–22 | 0.18 | 1–2 | Cave wall exposure ×2.5 |

---

## 5. World Generation Rules

**Settlements · [Addendum N](../../architecture/addenda/N-structure-templates.md).** In the next generation revision, build permanent homes and workplaces from complete [voxel designs](voxel_structure_generation_ruleset.md). Fit individual lots to their terrain, preserve drainage, resources and paths, and verify every permanent sleeping place indoors before admitting a town. Keep temporary field shelters and deliberate ruins separate. A player can still use ordinary outdoor camping equipment.

A generated house remains harvestable under normal tool, drop, ownership and container rules. Removing a wall, bed, stair or station updates the affected room and its uses. [Residents](voxel_living_settlements_ruleset.md) respond to the actual room. Returning to the settlement never replaces the missing blocks, reassigns a reserved guest place to another role or refills supplies. Rebuilding with ordinary blocks can make the room usable again. Survival grants no template capture or placement tools.

### 5.1 Chunk and Height Generation

The following constants and height formula illustrate an older terrain profile.
For hybrid water, use the active generator and the saved dimensions for that
world. Do not substitute these sample values during generation or conversion.

```ts
CHUNK_SIZE = 16;
WORLD_MIN_Y = 0;
WORLD_MAX_Y = 255;
SEA_LEVEL = 96;
BEDROCK_TOP_Y = 3;
```

Height formula:

```ts
continent = noise2D(seed, x * 0.002, z * 0.002);   // large shapes
hills     = noise2D(seed, x * 0.015, z * 0.015);   // regional terrain
detail    = noise2D(seed, x * 0.060, z * 0.060);   // small bumps

height = round(96 + continent * 42 + hills * 18 + detail * 5);
height = clamp(height, 40, 190);
```

### 5.2 Biome Selection

Generate two extra noise values:

```ts
temperature = noise2D(seed + 11, x * 0.004, z * 0.004);
moisture    = noise2D(seed + 23, x * 0.004, z * 0.004);

temperature -= max(0, height - 120) * 0.006; // higher places are colder
```

| Biome | Conditions | Surface Block | Notes |
|---|---|---|---|
| Meadow | Moderate temp, moderate moisture | `meadow_turf` | Balanced starter biome |
| Pinewild | Cool, moist | `rootsoil` with `leafmoss` trees | More trees and resin |
| Wetland | High moisture, near sea level | `river_silt`, `claybed` | More clay, reeds, tin |
| Drybrush | Warm, low moisture | `dry_turf` | More copper and niter |
| Dunes | Hot, very dry | `pale_sand` | More salt, sunmetal, sparse wood |
| Tundra | Very cold | `snowcap_turf`, `snowpack` | More coal, frostglass |
| Highlands | Height above 130 | Exposed stone, `warm_granite` | More iron and quartz |

### 5.3 Terrain Layering

For each `(x, z)` column:

```ts
for y = 0..3:
    place worldroot

for y = 4..height:
    if y <= 24:
        place deepmantle
    else if y < height - subsoilDepth:
        place baseStoneForBiome()
    else:
        place subsoilForBiome()

place surfaceBlockForBiome() at y = height
```

Suggested `subsoilDepth`:

```ts
subsoilDepth = randomInt(3, 6);
```

Stone selection:

| Condition | Stone Choice |
|---|---|
| `y < 35` | Mostly `deepmantle`, some `black_basalt` |
| `35 <= y < 70` | `dark_slate`, `graystone`, rare `black_basalt` |
| `70 <= y < 130` | Mostly `graystone`, some `limestone` |
| Highlands | More `warm_granite` |
| Caves near coast | More `white_limestone` |

### 5.4 Water and Fluids

After solid terrain:

```ts
if height + 1 < SEA_LEVEL:
    fill from height + 1 to SEA_LEVEL - 1 with freshwater
```

The water table tops out one block below sea level so shorelines keep a one-block step down
from dry land — a readable shore edge in VR instead of water sitting flush with the beach.

Use `brine` instead of `freshwater` in dune coastlines, salt flats, and enclosed dry basins.
A spring pool may sit above this table within a sealed rock bed. The Mossroot landing
and Glassway dock also have lined basins at the level of the settlement. Each elevated
water cell must have solid banks and a solid bottom or adjacent water of the same kind.
Initialize these elevated pools with finite water. A spring pool only receives a
continuous supply if its design explicitly places a bore. These features never
change the terrain flood height.

Emberflow placement (rolled once per carved cave pocket during §5.5 carving, matching the
§5.5 flood table):

```ts
if pocketCenterY < 18 and pocketRoll(seed, pocket) < 0.10:
    fill carved cells below y = 18 with emberflow sources
```

#### Stored freshwater and supply

The following [Addendum L](../../architecture/addenda/L-hybrid-water.md) design replaces the current ten-block horizontal freshwater limit when finite water ships. Until then, falling freshwater resets its horizontal reach on each drop.

A full `freshwater` cell holds `Q` integer units. Choose a multiple of four
and trial `Q = 16` under Addendum L. Empty cells have zero units. A full freshwater cell can drain,
even when placed by world generation. A spring (`freshwater_spring`) is an
independently saved bore feature (§7.5).
Its output immediately becomes ordinary finite water.

Initialize inland lakes, village basins and flooded freshwater caves from the
generated volume once. A breached village pool must remain drained after leaving,
returning, saving or rejoining. Preserve changed empty cells as well as partial
ones. Require explicit conversion or a separate new world for old saves.

Only a generation tag identifies a legacy ocean reservoir. Keep it at its
existing level. Prevent automatic exchange across its boundary in the first
pass. A bucket can withdraw ocean water and carry that measured amount inland.
An explicit return to the ocean is a measured export under §9.7.
Never infer a reservoir from sea level, proximity, connectivity or pool size.

Advance active cells on the synchronized world tick. Let water fall into available
space first, then flow toward lower surfaces through connected openings. Transfers
debit and credit the same quantity. Preserve shallow films even when the renderer
hides them. In still connected basins, let surfaces level to the chosen precision.
No horizontal distance cutoff, reset at a fall, drying, absorption or uphill pumping
applies to finite freshwater.

A breach above the bed leaves water below the sill. A wider opening can discharge
more water. Continued inflow can hold the pool above a narrow outlet. Without
a supply, a channel can drain while a downstream hollow stays wet. Before placing
a solid in stored water, reserve valid space for displaced water or refuse the
edit without changing the world or the player's inventory.

#### Other fluids and contacts

| Fluid | Horizontal reach | Update timing | Special rule |
|---|---|---|---|
| Freshwater | Governed by available volume and terrain | Synchronized water step under Addendum L | Freshwater contact converts an Emberflow source to `black_basalt`. |
| Brine | 8 blocks | Every 6 ticks | Can be boiled into `brightsalt`. |
| Emberflow | 4 blocks | Every 12 ticks | Deals heat damage and burns adjacent wood or foliage. |

Keep freshwater and brine distinct at contact. Preserve the existing Emberflow
reaction without creating a new freshwater supply. Thin weather snow washes away.
Full-height snow remains a bank.

Brine and Emberflow retain their source and flow rules. Count each source
in the reach above. An open drop takes priority and renews the reach at its
landing. Collect only eligible sources of those fluids. When a feed disappears,
recompute from surviving feeds, retract disconnected flow on its own cadence
and restore gradients on load or join. A newly fed edge waits for the next step.

Use the common physical surface from [the environment rules](voxel_world_environment_effects.md#194-water-surface-rendering)
for the feet, body, eyes, contact, teleport and presentation. Sample authoritative
partial fills without cosmetic waves. The player's eyes can clear the surface
while the body remains buoyant.

Keep the sloping surface visible below a solid bank when an air gap separates
it from the underside. Ease the shallow-water fade over the first four
metres while preserving long-distance and deep-water extinction.

### Field notes for the proposed water system

<!-- water-preview -->
#### Cut a channel

Dig a shallow notch in the bank of an inland pond. Water will run out until the surface reaches the bottom of the notch. Deepen the channel and more water can escape. A low opening can drain the pond completely.

#### Carry what you need

Take a bucket to the pond. If only a little water remains, you can carry a partial load. Pour just enough into a planting bed and keep the rest. The water you take leaves the pond with you.

#### Find a lasting supply

A full pool can still run dry. For a steady supply, use a Well Auger to open a spring. The spring feeds the pool over time. Leave room for the rising water and give any overflow a safe route downhill.

#### Return to the shore

Repairing a bank stops the leak. To raise the waterline again, bring water back or let a spring refill the pool. Even after you leave and reload the world, a drained pond stays dry unless water reaches it.
<!-- /water-preview -->

### 5.5 Cave Generation

Use 3D noise plus random tunnels.

```ts
caveValue = noise3D(seed + 99, x * 0.045, y * 0.045, z * 0.045);

if y < 130 and caveValue > 0.62:
    replace solid block with air
```

Additional rules:

| Rule | Value |
|---|---|
| Caves below sea level | 35% chance to flood with freshwater or brine |
| Caves below `y=18` | 10% chance of emberflow pools |
| Cave exposure bonus | Lumen quartz and staropal get higher placement chance on exposed cave walls |
| Minimum cave roof thickness | Do not carve within 4 blocks of surface unless biome is Highlands |

### 5.6 The Player In Fluid

The player can enter fluids at the feet, mid-body or head. Check the support under the
capsule before assigning vertical control.

| State | Condition | Gravity | Vertical control |
|---|---|---|---|
| Dry | no fluid at any sample | normal | normal |
| Wading | Feet in shallow fluid with support under the capsule | normal | normal |
| Surfaced | body in fluid, head in air | suspended | swim |
| Swimming | body and head in fluid | suspended | swim |

One-block water stays walkable while the capsule rests on the bottom or overlaps the top
of a neighbouring submerged shelf within its skin width. Use the circular footprint
against all eight neighbours. Standing with the centre just over the edge still counts
as supported. Once the footprint leaves the shelf, deep water takes over. The eye uses
a separate 6 cm band on each side of the surface to avoid rapid submersion changes.

A teleport onto deep fluid starts at treading depth with no fall momentum.
Keep the aim ring at the surface. Use the player's capsule height to place the
torso sample 10 cm below the top. In the shallows or on a shelf use the supported
floor. Reject a
blocked landing, a stale surface or a landing that puts the eyes within 6 cm
of the water or lower. Walking off a ledge or falling into water still carries
the normal entry momentum.

**Swimming and breath.** An arrival already at rest with the torso in water
and eyes above it treads for 1.5 seconds before gentle descent. Rising,
diving or putting the eyes underwater ends that interval immediately.
Walking and falling entries keep their momentum as it decays toward gentle descent.
Rise and descend override drift. The XR body constraint keeps the swimmer
above the seabed. Sprint uses the held move-hand input while swimming.
The single-controller layout retains its full-forward run gesture.

| Verb | Input | Freshwater / brine | Emberflow |
|---|---|---:|---:|
| Drift | No input after entry settles | 0.10 m/s down | 0 m/s |
| Descend | Down held | 1.2 m/s | 0.6 m/s |
| Rise | Up held | 1.0 m/s | 0.7 m/s |
| Horizontal | move stick | ×0.55 of walking | ×0.275 of walking |
| Swim faster | move stick and hold Sprint | ×1.8 of swimming (99% of walking speed) | No change |

In Survival a tracked head 6 cm beneath freshwater or brine starts consuming
air. The surface transition uses the same 6 cm exit margin as swimming and
the underwater view. Pausing or losing head tracking suspends air changes.
At 25% and 10% air, the normal vital-warning channel supplies sound and a
temporary caption. Wrist status shows remaining air until full. After air
reaches zero, each further 40 submerged ticks cost 2 health. Surfacing
immediately cancels pending damage and restores six air ticks per tick.
Respawns start full. Creative has no air damage.

Emberflow slows motion in every direction and deals heat damage (§5.4).
Both locomotion modes support rise and descent. In water the face buttons
control vertical movement. Crouch height and the grounded jump are suppressed.

**Climbing out.** In Walk, pushing toward a low bank can lift the swimmer
onto it. Simply reaching the edge must never pull a stationary swimmer out.
In Teleport, aim for a valid landing on shore.

| Condition | Rule |
|---|---|
| Bank height | Level with the water surface, or one block above it |
| Maximum lift | Two blocks — the reach is bounded on the bank's *surface*, and the landing is one higher again |
| Trigger | Only while the player is actively pushing toward the bank |
| Direction | Quantised to one axis, so a diagonal cannot pull the player through a corner |
| Headroom | The landing needs two clear cells, or the standing capsule would be wedged |
| Fluids | Never a bank — fluids are not solid, so a swimmer cannot climb onto the lake they are in |

Validate the two-block lift on a physical headset, including the motion
shading, diagonal approaches, low overhead blocks, support changes and the
point where downward gravity resumes. See the [XRI locomotion and gravity](../../../CLAUDE.md#xri-locomotion-and-gravity)
and [movement and settings](voxel_survival_menus.md#2-global-ui-input-rules).

Falling into freshwater or brine cancels impact damage; emberflow does not (§12).

---

## 6. Mining Rules

### 6.1 Mining Formula

```ts
function getMineTimeSeconds(block, tool) {
    if (block.hardness === Infinity) return Infinity;

    let toolClassMatches = block.preferredTool === tool.toolClass;
    let tierMatches = tool.tier >= block.minTier;

    let speed = tool.speed;

    if (!toolClassMatches) speed *= 0.25;
    if (!tierMatches) speed *= 0.15;

    return block.hardness / Math.max(speed, 0.05);
}
```

Convert to ticks:

```ts
mineTicks = ceil(getMineTimeSeconds(block, tool) * 20);
```

#### Survival mining input

Trigger uses the target or equipped item. Grip takes a highlighted drop
first. Otherwise either Grip begins timed mining on a valid target.
Press once to finish a single block, press again to cancel or hold to keep
tunnelling. Aiming away pauses progress for at most 0.2 seconds. Never
transfer accumulated progress to another block or controller. Changing the
held slot or item cancels mining. Display progress at the current target.

Physical Swing is available alongside Grip and can be disabled in Settings.
Either empty fist works. With a tool strike with its working edge in the acting
hand. Single-controller mode uses the selected controller.

Use the inward component of the contact point's motion over the last 40 ms in tracking
space. Require 8 cm of travel within 180 ms. Below 0.6 m/s award zero work. Otherwise award
`round(16 × 2 ^ ((min(speed, 2.4) − 0.6) / 0.9))` ticks per strike. A 256-tick Branchwood
Log takes about 16, 8 or 4 punches at 0.6, 1.5 or 2.4 m/s. Speeds between those examples
also count. Faster movement beyond the cap adds no benefit. For Swing only, ignore a
single extra ceiling tick if reducing hardness by one part per million eliminates it.

Withdraw at least 6 cm and clear contact to strike again. Both hands share a 200 ms
cooldown. Target or equipment changes and 1.25 seconds of inactivity end progress.
Swing and timed mining share the same tool, loot and durability rules.
See [the controls](voxel_survival_menus.md#2-global-ui-input-rules) for
acting-hand ownership, simultaneous actions and panel input.

### 6.2 Harvest Success

```ts
canHarvest =
    block.preferredTool === null ||
    block.preferredTool === tool.toolClass ||
    block.minTier === 0;

canHarvest = canHarvest && tool.tier >= block.minTier;
```

Rules:

| Situation | Result |
|---|---|
| Correct tool and sufficient tier | Full drops |
| Correct tool but insufficient tier | Block breaks very slowly, resource nodes drop nothing |
| Wrong tool but sufficient tier | Block breaks slowly; terrain drops normally; resource nodes drop nothing |
| Bare hand on soft block | Allowed if `minTier = 0` |
| Bare hand on stone/ore | Block may break very slowly but drops nothing |
| Mining interrupted for 1.25 seconds | Progress resets |
| Tool reaches 0 durability | Tool breaks immediately after the action |

### 6.3 Durability Cost

| Block Category | Durability Cost |
|---|---:|
| Plants, leaves, snow | 1 |
| Soil, sand, clay, gravel | 1 |
| Logs, planks | 1 |
| Stone | 1 |
| Common ore | 2 |
| Deep ore | 3 |
| Crafted brick/stone blocks | 1 |
| Wrong tool used | +1 extra |
| Tool tier below required tier | +2 extra |

Bare hands have no durability.

### 6.4 Drop Modifiers

Default drop roll:

```ts
for each dropRule in block.drops:
    if random() <= dropRule.chance:
        amount = randomInt(dropRule.min, dropRule.max)
        spawnItem(dropRule.itemId, amount)
```

Optional tool yield bonus:

| Tool Tier | Bonus |
|---:|---|
| 0–3 | No bonus |
| 4 | 10% chance for +1 extra raw ore |
| 5 | 15% chance for +1 extra raw ore |
| 6 | 20% chance for +1 extra raw ore |
| 7 | 25% chance for +1 extra raw ore or crystal |

---

## 7. Tool System

### 7.1 Tool Material Stats

| Material Name | Tier | Head Ingredient | Speed | Base Durability | Notes |
|---|---:|---|---:|---:|---|
| Reedwood | 1 | `work_plank` | 0.9 | 48 | Cheap, weak, cannot mine ores |
| Knapped Flint | 2 | `flint_shard` | 1.5 | 90 | First real mining tier |
| Rosycopper | 3 | `rosycopper_bar` | 2.2 | 160 | Mines iron and quartz |
| Bronze | 4 | `bronze_bar` | 3.0 | 300 | Strong midgame material |
| Ironroot | 5 | `ironroot_bar` | 4.1 | 550 | Mines deepmantle and umbralite |
| Deepsteel | 6 | `deepsteel_bar` | 5.6 | 1000 | Mines staropal geodes |
| Starforged | 7 | `starforged_core` | 7.5 | 1800 | Endgame tool material |

### 7.2 Tool Class Stats

Final tool speed:

```ts
tool.speed = material.speed * class.speedMultiplier;
tool.maxDurability = round(material.baseDurability * class.durabilityMultiplier);
tool.tier = material.tier;
```

| Tool Name | Class | Speed Multiplier | Durability Multiplier | Main Uses |
|---|---|---:|---:|---|
| Pickaxe | `PICKAXE` | 1.00 | 1.00 | Stone, ore, crystal |
| Spade | `SPADE` | 1.25 | 0.80 | Soil, sand, clay, snow |
| Axe | `AXE` | 1.10 | 0.90 | Logs, planks, woody blocks |
| Sickle | `SICKLE` | 1.60 | 0.70 | Plants, fiber, crops |
| Mallet | `MALLET` | 0.85 | 1.20 | Crafted blocks, salvage |
| Knife | `KNIFE` | 0.60 | 0.60 | Food prep, resin, hide, vines |
| Tiller | `TILLER` | 0.70 | 0.80 | Farming and soil conversion |

### 7.3 Tool Naming

Use this pattern:

```txt
<Material> <ToolName>
```

Examples:

| Item Name | ID | Class | Tier |
|---|---|---|---:|
| Knapped Flint Pickaxe | `flint_pickaxe` | Pickaxe | 2 |
| Rosycopper Spade | `rosycopper_spade` | Spade | 3 |
| Bronze Axe | `bronze_axe` | Axe | 4 |
| Ironroot Mallet | `ironroot_mallet` | Mallet | 5 |
| Deepsteel Sickle | `deepsteel_sickle` | Sickle | 6 |
| Starforged Pickaxe | `starforged_pickaxe` | Pickaxe | 7 |

### 7.4 Special Tool Actions

| Tool | Action | Logic |
|---|---|---|
| Tiller | Create Tended Soil | Use on `loose_loam`, `rootsoil`, or `river_silt`; requires freshwater within 4 blocks or consumes 1 `clean_water_flask` (the emptied `water_flask` returns) |
| Sickle | Efficient harvesting | Plant drops roll twice and keep the better result |
| Mallet | Salvage crafted blocks | Crafted blocks drop themselves instead of rubble |
| Axe | Strip log | Optional alternate action turns `branchwood_log` into `smooth_branchwood` |
| Knife | Collect resin | Required for full `resin_knot` drops |
| Pickaxe | Mine ore | Required for all mineral resource nodes |
| Well Auger | Open a bore | Use on the eligible third block after two ordinary excavations. |

### 7.5 Well Auger and spring bores

Craft the reusable Well Auger (`well_auger`) as a progression tool. The tool
is the investment. Keep it after each successful bore. Do not require a new
spring item or a bucket of water per square. Set the recipe, station and unlock
point during progression testing. This special tool has no generic material
variant in §9.5.

1. Choose a site, including a raised terrace built by the player. On the first
   accepted ordinary removal of an exposed ground block, record its block Y
   coordinate `T` in that world column. Do not use sea level, the original
   generator height or the player's position.
2. Excavate `T` and `T − 1` with ordinary tools. Aim the auger at the solid
   floor `T − 2`, the proposed third block. Require two clear excavated spaces
   above it, current reach, permission and a drillable floor. A stale or
   protected target cannot consume inventory or create a bore.
3. Preserve the pending column record across reloads and player changes.
   Refilling the shaft with a solid, rebuilding the column above it or
   changing the target floor invalidates the attempt. A fresh excavation
   starts from the new local surface. Digging deeper with ordinary tools
   cannot open a spring. Edits in a neighboring column leave the reference
   alone.
4. Use the auger once per eligible floor square. The authority replaces the
   pending dig record with the bore state. For a wider well, validate each
   new column independently. Same-height bores that share an edge form one
   spring. A diagonal contact alone does not join them.

Each open bore offers the same steady supply to its outlet or the free surface
in its open shaft. Two open bores can deliver twice the volume if the outlet
can accept it. A blocked outlet pauses production without banking unused water.
A cap stops only its own bore. Removing the cap lets the bore resume when there
is room. Capping or scooping leaves previously emitted water in the simulation
except for the quantity actually withdrawn. Tune supply and outlet throughput
in the hand-authored spring valley before fixing production values.

---

## 8. Crafting System

### 8.1 Crafting Stations

| Station | ID | Purpose | Inventory Slots |
|---|---|---|---:|
| Handcraft | `handcraft` | Basic recipes available anywhere | None |
| Build Table | `build_table` | Main 3×3-style crafting station | None |
| Campfire | `campfire` | Outdoor cooking | None |
| Fireplace | `fireplace` | Campfire recipes while lit | Fuel stored in the placed block (§12.2) |
| Clay Kiln | `clay_kiln` | Clay, glass, copper, tin and mirror panes | Input 2, Fuel 1, Output 1 |
| Bellows Forge | `bellows_forge` | Alloys, iron, advanced tools | Input 3, Fuel 1, Output 1 |
| Prep Board | `prep_board` | Food, bandages, small utility items | Input 3, Output 1 |
| Mend Bench | `mend_bench` | Repair tools | Tool 1, Material 1, Output 1 |

### 8.2 Kiln and Forge Fuel Values

| Fuel Item | ID | Burn Time |
|---|---|---:|
| Work Plank | `work_plank` | 3 sec |
| Branchwood Log | `branchwood_log` | 10 sec |
| Resin Blob | `resin_blob` | 20 sec |
| Embercoal | `embercoal` | 80 sec |
| Embercoal Block | `embercoal_block` | 720 sec |

Kiln consumes fuel normally. Forge consumes fuel at `2×` speed.

### 8.3 Timed recipe status

Craft, the Guide and the wrist check the same nearby station models. They
prefer a matching active batch, then a matching output ready to collect,
the open station, an idle station and finally a busy station. Within each
group the nearest station wins, with world coordinates breaking ties.

Closing a station ends transfer access immediately. A guest can still see
the status of their last closed batch while in reach. The host sends
content changes and drops that view when the batch empties, the station
disappears, another visit replaces it or the guest disconnects. Reopen
the station to collect. Timed recipes remain pinned until explicitly unpinned.

---

## 9. Crafting Recipes

### 9.1 Basic Recipes

| Output | Station | Ingredients | Purpose |
|---|---|---|---|
| `work_plank ×6` | Handcraft | `branchwood_log ×1` | Basic building and crafting |
| `stout_pole ×4` | Handcraft | `work_plank ×2` | Tool handles, ladders, torches |
| `fiber_cord ×2` | Handcraft | `reed_fiber ×3` | Binding material |
| `stone_rubble ×4` | Handcraft | `graystone ×1` or `cutstone_block ×1` | Converts stone blocks to raw material |
| `glowwick ×4` | Handcraft | `stout_pole ×1`, `embercoal ×1`, `fiber_cord ×1` | Placeable light |
| `campfire ×1` | Handcraft | `stone_pebble ×4`, `stout_pole ×3`, `resin_blob ×1` | Cooking and light |
| `reed_basket ×1` | Handcraft | `reed_fiber ×8`, `fiber_cord ×2` | 8-slot placed storage |
| `flint_knife ×1` | Handcraft | `flint_shard ×1`, `stout_pole ×1`, `fiber_cord ×1` | Early cutting tool |

### 9.2 Build Table Recipes

A spade turns exposed ground into a dirt path with the trigger. Grip still mines. Using a spade on a path removes its surface. Each successful use wears the spade by one point. Equip a gravel or stone path piece and use the trigger to pave exposed ground or upgrade a path. A replaced or removed paid piece returns to inventory, so leave room for it. The underlying block keeps its biome, sides and mining drops.

Fresh worlds connect town squares with gravel routes and narrower dirt branches to outposts. Stone marks the main streets. Wooden spans meet the water surface so swimmers can climb onto them. Stairs carry the path up grades.

Keep turns and junctions level wherever a single stair would put its high
side across a connecting route. Walkers must be able to follow a grade in
both directions without jumping.

| Output | Station | Ingredients | Purpose |
|---|---|---|---|
| `build_table ×1` | Handcraft | `work_plank ×8`, `fiber_cord ×2` | Unlocks advanced crafting |
| `storage_crate ×1` | Build Table | `work_plank ×12`, `stout_pole ×2` | 24-slot storage |
| `fireplace ×1` | Build Table | `cutstone_block ×4`, `campfire ×1` | Cooking and light while fueled |
| `chimney ×2` | Build Table | `cutstone_block ×2` | Vertical smoke channel through a roof |
| `clay_kiln ×1` | Build Table | `clay_lump ×12`, `stone_rubble ×8`, `embercoal ×2` | Smelting station |
| `prep_board ×1` | Build Table | `work_plank ×4`, `flint_shard ×1` | Food and bandage station |
| `mend_bench ×1` | Build Table | `work_plank ×10`, `stone_rubble ×6`, `resin_blob ×2` | Repairs tools |
| `rope_ladder ×6` | Build Table | `stout_pole ×2`, `fiber_cord ×4` | Climbing |
| `doorleaf ×1` | Build Table | `work_plank ×6`, `fiber_cord ×1` | Two-block-high hinged door |
| `trap_hatch ×2` | Build Table | `work_plank ×6`, `resin_knot ×1` | Horizontal door |
| `bedroll ×1` | Build Table | `leafmoss ×6`, `reed_fiber ×8`, `fiber_cord ×4` | Sleep and respawn |
| `gravel_path ×4` | Build Table | `shingle_gravel ×1` | Gravel path pieces |
| `stone_path ×4` | Build Table | `cutstone_block ×1` | Stone path pieces |
| `wooden_stairs ×4` | Build Table | `work_plank ×3` | Timber stairs |
| `cutstone_stairs ×4` | Build Table | `cutstone_block ×3` | Stone stairs |
| `wooden_bed ×1` | Build Table | `work_plank ×4`, `bedroll ×1` | Raised bed with a two-block footprint |
| `stool ×1` | Build Table | `work_plank ×3` | One seat |
| `bench ×1` | Build Table | `work_plank ×5` | One seat with a backrest |
| `table ×1` | Build Table | `work_plank ×6` | Work or dining surface |
| `shelf ×1` | Build Table | `work_plank ×4` | Surface for a resident’s things |
| `wayflag ×3` | Build Table | `reed_fiber ×2`, `fiber_cord ×1`, `stout_pole ×1` | Map marker |
| `cutstone_block ×4` | Build Table | `stone_rubble ×8` | Building block |
| `fired_brick_block ×4` | Build Table | `fired_brick ×8` | Strong building block |

Aim uphill to turn a stair in quarter turns. A vertical ray keeps the last
direction for that hand. Aim at a tread or its high end to continue uphill.
Aim at the front riser or underside to continue downhill. A side face widens
the same flight. Check the preview before placing. Both stair types use four equal
quarter-block treads. Keep both landings and overhead space clear. Harvest
returns the stair itself.

Place a Doorleaf at the bottom of a two-cell opening. Both panels follow the jambs
beside the lower cell. Place a Wooden Bed at its pillow. Ordinary manual placement defaults to
a foot one cell along +Z. In a rotated template use the transformed head-to-foot
direction for both halves and the sleeping pose. Store and restore that direction
even across a chunk seam. Require the second cell to be empty and both halves
supported. Removing either half removes the pair and yields one item. Use a
mallet for faster dismantling.

In Survival, use either panel or a Trap Hatch with an empty hand or a tool to
open or close it. A held placeable item lets you build beside it instead.
Open panels fold to the side, allowing movement and light through. Occupied
doorways cannot close on a player. Creative uses its place action to toggle panels.

### 9.3 Kiln Recipes

| Output | Station | Ingredients | Time | Purpose |
|---|---|---|---:|---|
| `fired_brick ×1` | Clay Kiln | `clay_lump ×2` | 8 sec | Brick crafting |
| `glass_shard ×2` | Clay Kiln | `pale_sand ×2` | 8 sec | Glass component |
| `clearpane_glass ×1` | Clay Kiln | `glass_shard ×4`, `shellgrit ×1` | 10 sec | Transparent block |
| `mirror_pane ×1` | Clay Kiln | `clearpane_glass ×1`, `paletin_bar ×1` | 12 sec | Silvered avatar mirror |
| `rosycopper_bar ×1` | Clay Kiln | `raw_rosycopper ×2` | 12 sec | Copper tools |
| `paletin_bar ×1` | Clay Kiln | `raw_paletin ×2` | 12 sec | Bronze ingredient |
| `lumen_dust ×2` | Clay Kiln | `lumen_crystal ×1` | 6 sec | Lamps and advanced recipes |
| `water_flask ×1` | Clay Kiln | `glass_shard ×3`, `resin_blob ×1` | 8 sec | Empty drink flask (fill at a Campfire) |

Brine boiling is an instant Campfire craft (see §9.6), not a timed kiln run: timed stations grant
only their primary output, and boiling must hand the emptied bucket back.

### 9.4 Forge Recipes

| Output | Station | Ingredients | Time | Purpose |
|---|---|---|---:|---|
| `bellows_forge ×1` | Build Table | `fired_brick ×16`, `rosycopper_bar ×4`, `fiber_cord ×4`, `work_plank ×4` | — | Advanced metal station |
| `bronze_bar ×4` | Bellows Forge | `rosycopper_bar ×3`, `paletin_bar ×1` | 16 sec | Bronze tools |
| `ironroot_bar ×1` | Bellows Forge | `raw_rustcore ×2`, `embercoal ×1` | 16 sec | Iron tools |
| `sunmetal_bar ×1` | Bellows Forge | `raw_sunmetal ×2`, `embercoal ×1` | 18 sec | Advanced utility items |
| `deepsteel_bar ×1` | Bellows Forge | `raw_umbralite ×2`, `ironroot_bar ×1`, `lumen_dust ×1` | 24 sec | Deep tools |
| `starforged_core ×1` | Bellows Forge | `staropal_shard ×4`, `deepsteel_bar ×2`, `lumen_crystal ×2` | 30 sec | Endgame tools |

### 9.5 Generic Tool Recipes

For tool recipes, substitute the head material based on tier.

| Tool | Ingredients | Station |
|---|---|---|
| Reedwood Pickaxe | `work_plank ×3`, `stout_pole ×2` | Build Table |
| Reedwood Spade | `work_plank ×1`, `stout_pole ×2` | Build Table |
| Reedwood Axe | `work_plank ×3`, `stout_pole ×2` | Build Table |
| Flint Pickaxe | `flint_shard ×3`, `stout_pole ×2`, `fiber_cord ×1` | Build Table |
| Flint Spade | `flint_shard ×1`, `stout_pole ×2`, `fiber_cord ×1` | Build Table |
| Flint Axe | `flint_shard ×3`, `stout_pole ×2`, `fiber_cord ×1` | Build Table |
| Metal Pickaxe | `<bar> ×3`, `stout_pole ×2` | Bellows Forge |
| Metal Spade | `<bar> ×1`, `stout_pole ×2` | Bellows Forge |
| Metal Axe | `<bar> ×3`, `stout_pole ×2` | Bellows Forge |
| Metal Sickle | `<bar> ×2`, `stout_pole ×1`, `fiber_cord ×1` | Bellows Forge |
| Metal Mallet | `<bar> ×4`, `stout_pole ×2` | Bellows Forge |
| Metal Tiller | `<bar> ×2`, `stout_pole ×2` | Bellows Forge |
| Metal Knife | `<bar> ×1`, `stout_pole ×1`, `fiber_cord ×1` | Bellows Forge |
| Starforged Tool | `starforged_core ×1`, `deepsteel_bar ×2`, `stout_pole ×2` | Bellows Forge |

Valid `<bar>` values:

```txt
rosycopper_bar
bronze_bar
ironroot_bar
deepsteel_bar
```

### 9.6 Utility and Survival Items

| Output | Station | Ingredients | Use |
|---|---|---|---|
| `lantern ×1` | Build Table | `rosycopper_bar ×1`, `glass_shard ×2`, `glowwick ×1` | Waterproof flame |
| `lantern_post ×1` | Build Table | `stout_pole ×2`, `work_plank ×2`, `fiber_cord ×1` | Empty roadside or bridge hook |
| `lantern_oil ×1` | Build Table | `loomflax_seed ×2`, `resin_knot ×1` | Full lantern charge |
| `lumen_lamp ×1` | Build Table | `lumen_crystal ×3`, `clearpane_glass ×2`, `sunmetal_bar ×2`, `staropal_shard ×1` | Permanent fixture |
| `clean_water_flask ×1` | Campfire | `water_flask ×1`, one full `freshwater_bucket` | Restores thirst and stamina. Returns `empty_bucket`. |
| `brightsalt ×3` | Campfire | `brine_bucket ×1` | Boiled brine; returns `empty_bucket` |
| `trail_ration ×2` | Prep Board | `grain_bundle ×2`, `berry_cluster ×2`, `brightsalt ×1` | Long-lasting food |
| `berry_mash ×1` | Prep Board | `berry_cluster ×3` | Quick food |
| `field_bandage ×2` | Prep Board | `reed_fiber ×4`, `resin_blob ×1` | Slow healing item |
| `spark_flare ×3` | Build Table | `spark_niter ×1`, `reed_fiber ×1`, `embercoal ×1` | Temporary bright light |
| `small_blast_charge ×1` | Bellows Forge | `spark_niter ×4`, `fiber_cord ×2`, `clay_lump ×2` | Breaks weak stone in radius 2 |
| `empty_bucket ×1` | Build Table | `rosycopper_bar ×3` | Fluid container |
| `freshwater_bucket ×1` | Scoop | Empty or partially filled freshwater bucket on reachable freshwater | Carries the exact volume withdrawn. |
| `brine_bucket ×1` | Fill action | `empty_bucket ×1` on brine | Carries brine |

### 9.7 Bucket transfers

Craft buckets empty. Preserve the existing brine source and pour behavior.
A freshwater bucket carries an exact nonnegative quantity in the same units as
the world. Keep separate fluid types. Never mix brine and freshwater in one vessel.

| World difficulty | Full capacity | Example with 16 units per block |
|---|---:|---:|
| Easy | `4Q` | 64 units |
| Normal | `Q` | 16 units |
| Hard | `Q / 4` | 4 units |

- **Scoop.** Withdraw up to the lesser of free bucket capacity and accessible
  water in a bounded, connected set of eligible cells at the aimed surface.
  A shallow moving stream is valid. A dry bore cannot fill a bucket directly.
  Drawing from a spring-fed pool leaves every bore in place.
- **Pour.** Transfer up to the lesser of carried volume and reachable free
  capacity at the target. Keep the rest in the same bucket. Pouring creates
  finite water, never a spring. A full Easy bucket pouring into a bounded basin
  with 1½ blocks of room deposits 24 trial units and keeps 40.
- **Ocean boundary.** Directly targeting an eligible tagged ocean cell is
  the sole bucket exception to finite source and destination limits. An
  accepted withdrawal fills only the free space in the bucket. An explicit
  return exports the accepted contents, leaving the ocean level fixed.
  Never redirect inland overflow to an ocean automatically.
- **Commit once.** Validate reach, current slot, fluid type, protected cells
  and capacity together at the authority. Never draw or pour across a sealed
  rim, another liquid or an unavailable boundary. Update the affected cells
  and bucket in a single operation. Reject a zero transfer without changes. Keep the
  original slot and return `empty_bucket` only at zero. Carry the quantity
  through storage, drops, pickup, saves and reconnects without rescaling.
- **Craft.** One clean flask consumes the water in one bucket full at the
  world's difficulty and returns that same vessel empty. Reject a partial
  bucket before consuming either ingredient. Account for the craft as an
  explicit use of water, separate from transfer between vessel and world.
- **Drink directly.** Charge a measured positive amount of available freshwater
  for a successful drink. Commit that withdrawal and its thirst benefit together.
  Reject a drink with insufficient water or an invalid target without removing
  water or granting the benefit. Tune the amount separately from bucket size.

---

## 10. Inventory Rules

### 10.1 Player Inventory

| Inventory Area | Slots | Notes |
|---|---:|---|
| Hotbar | 10 | Active quick-use slots |
| Backpack | 34 | General inventory, paged ten slots at a time |

The current player inventory has 44 slots. The equipped item refers to the selected
hotbar slot. Pointing, focusing and choosing a backpack source never create extra stacks.
Use **Swap** to exchange that source with the selected hotbar slot. **Hold** returns to
play, **Use** consumes an applicable item, and **Drop One** releases a single item.
Equipment and cursor slots remain future design options.

### 10.2 Stack Sizes

| Item Type | Stack Max |
|---|---:|
| Terrain blocks | 99 |
| Crafted blocks | 99 |
| Pebbles, fiber, sticks, planks | 99 |
| Raw ore | 50 |
| Metal bars | 50 |
| Crystals | 30 |
| Food | 20 |
| Buckets and fluid containers | 1 |
| Tools | 1 |
| Stations | 10 |
| Storage containers | 1 if filled, 10 if empty |

### 10.3 Stack Merge Rules

Two stacks can merge only when:

```ts
same itemId
same metadata
same durability state, if applicable
same fluid contents, if applicable
same container contents hash, if applicable
```

Examples:

| Item A | Item B | Can Stack? |
|---|---|---|
| `loose_loam ×20` | `loose_loam ×40` | Yes |
| `flint_pickaxe` at 90 durability | `flint_pickaxe` at 30 durability | No |
| Empty bucket | Empty bucket | No, the stack limit is one |
| Freshwater bucket | Brine bucket | No |
| Empty crate | Empty crate | Yes |
| Filled crate | Filled crate | No |

### 10.4 Pickup Rules

Use either Grip within 19 cm of a drop or point and squeeze Grip to call it
to that hand. The host checks line of sight and a maximum distance of 2.5
blocks from the head. On success the item travels toward the initiating hand.
With an empty grabbing hand, prefer a usable Belt stack or a free Belt
slot and equip there. Otherwise store the pickup and preserve held gear.

Automatic collection in Survival checks the player capsule within 1.5
blocks. Both hands keep their contents. An empty selected Belt slot can
store a stack as a last resort. Clear that empty hand's binding so storage
does not implicitly equip the item.

Check at most ten times per second with one outstanding request. The host
validates reach, path, ownership, protection and capacity. Leave a deliberate
drop in place until its owner leaves the radius or moves across the drop.
Grip can retrieve it immediately. Other players wait for protection to expire.
Retry a blocked path after movement. Report Pack full once and retry when
inventory space opens. Changing the active pointer cannot create capacity.

A ground stack transfers in full or stays in the world. For storage, merge
partial stacks first, then use free Belt and backpack slots. Keep differently
owned drops separate. Resolve contact on the host, settling on a free side
of the same support or piling up if there is room. Never push a new drop
through the ceiling. The client animates the short fall and deflection once.
Restoring a save uses settled positions.


| Rule | Value |
|---|---:|
| Ground item despawn time | 10 minutes of world simulation, with remaining ticks saved |
| Recently dropped by player | Cannot be picked up by another player for 3 seconds |
| Stack merge radius | 1.25 blocks |
| Max merged ground stack | Same as item stack max |
| World limit | 128 stacks. Reject a drop that cannot fit and keep its source intact. |

Before harvesting, check all rolled loot, station inputs, fuel, output and container
contents together. Fill partial stacks, then empty slots, then place only the remaining
items on the ground. An existing compatible stack can absorb a drop at the limit.
A failed check leaves the block, tool durability and inventories unchanged.

### 10.5 Container Rules

| Container | ID | Slots | Special Rule |
|---|---|---:|---|
| Reed Basket | `reed_basket` | 8 | Placed storage |
| Storage Crate | `storage_crate` | 24 | Drops contents when broken |
| Deep Locker | `deep_locker` | 48 | Four pages of 12 |
| Tool Rack | `tool_rack` | 6 | Holds tools only |
| Pantry Jar | `pantry_jar` | 12 | General storage |

The shared crate has 12 slots. Death drops can occupy the full player inventory. Placed
storage retains slot positions in the save. A successful harvest returns contents as
inventory items or ground drops. Carrying filled baskets, moving a loaded locker with
a high-tier mallet and slowing food decay in a pantry are deferred design goals.

### 10.6 Crafting Inventory Consumption

When crafting:

```ts
consume from smallest valid stacks first
preserve hotbar slots when possible
do not consume locked slots
return container items after consuming their contents
```

The clean-flask craft requires a full `freshwater_bucket` and returns `empty_bucket` (§9.7).

### 10.7 Durability and Repair

Repair formula:

```ts
repairAmount = round(tool.maxDurability * 0.25);
materialCost = 1 matching head material;
```

Repair rules:

| Tool Material | Repair Ingredient |
|---|---|
| Reedwood | `work_plank` |
| Flint | `flint_shard` |
| Rosycopper | `rosycopper_bar` |
| Bronze | `bronze_bar` |
| Ironroot | `ironroot_bar` |
| Deepsteel | `deepsteel_bar` |
| Starforged | `starforged_core` |

At the Mend Bench:

```ts
newDurability = min(maxDurability, currentDurability + repairAmount)
```

Optional balancing rule: each repair increases future repair cost by `+1` material after the third repair.

---

## 11. Farming and Regrowth Rules

### 11.1 Tended Soil

A `Tiller` can convert eligible soil into `tended_soil`.

Eligible blocks:

```txt
loose_loam
rootsoil
river_silt
```

Conversion requirements:

```ts
hasWaterNearby = any positive freshwater fill within 4 horizontal blocks and 1 vertical block
```

If no water is nearby, the action consumes `clean_water_flask ×1` (the emptied `water_flask` returns).

### 11.2 Crop Growth

Each planted crop has growth stages.

```ts
growthTickInterval = 60 seconds;
```

At each growth tick:

```ts
if sunlight >= crop.minLight and soilIsMoist:
    growthChance = crop.baseGrowthChance * biomeModifier
else:
    growthChance = crop.baseGrowthChance * 0.25

if random() < growthChance:
    crop.stage += 1
```

`sunlight` is the 0–15 sky exposure of the crop's cell. Lanterns, fires, glowing
blocks and other artificial light never grow a crop. Every peer advances these crops
independently, and only the host tracks fuel, so a lamp could otherwise grow a crop on
one peer and not another. Garden beds in soil follow the same rule against current
daylight. Water plants and cave fungi use the total light at their bed.

| Crop | Seed Item | Stages | Base Growth Chance | Harvest |
|---|---|---:|---:|---|
| Meadow Grain | `meadow_seed` | 5 | 0.35 | `grain_bundle ×1–3` |
| Drygrass Grain | `drygrass_seed` | 5 | 0.28 | `grain_bundle ×1–2`, 20% `brightsalt ×1` in Dunes |
| Reedgrass | `reed_cutting` | 4 | 0.40 near water | `reed_fiber ×2–5` |
| Berrybush | `berry_seed` | 6 | One stage per day of sunlight 7+ | `berry_cluster ×1–5`, matching S1–S5 |

---

## 12. Light and Survival Items

### 12.1 Light Levels

| Source | Level | Brightness target | Radius in blocks |
|---|---:|---:|---:|
| Staropal Geode | 5 | 15% | 5 |
| Lumen Quartz Cluster | 7 | 25% | 7 |
| Glowwick | 8 | 35% | 8 |
| Flowing Emberflow | 9 | 40% | 7 |
| Emberflow | 10 | 50% | 9 |
| Lantern | 12 | 55% | 12 |
| Campfire or lit Fireplace | 12 | 65% | 10 |
| Spark Flare | 15 | 95% | 15 |
| Lumen Lantern | 18 | 80% | 20 |
| Everlight Lantern | 20 | 90% | 24 |

Artificial source levels range from 0 to 30, with 21–30 reserved. Compare rendered
brightness on a neutral surface one block from the source against that same
surface at clear midday. Effective light for weather and encounters
remains on the 0–15 scale after distance and obstruction. Maintained entrances
and settlement paths aim for effective light 6 or higher. Wilderness routes vary.

A Glowwick lights the acting hand or a fixed mount. A wet wick goes out until
dry. Standard Lanterns work in rain and underwater. Held and mounted Lanterns
light at natural illumination 6 or below, shut off at 8 or above and retain
their state at 7. Artificial light does not affect this decision. Each starts
with one wood charge and uses fuel only while lit. Add a charge that fits in
the remaining space. Lamptenders use their own supplies near settlements.

Craft an empty Lantern Post at the Build Table with two Stout Poles, two Work
Planks and one Fiber Cord. Place it on a solid surface beside a path or on a
plank deck. Hang a standard Lantern from the hook. Recover the Lantern before
removing the post to retain both components and the remaining fuel. The empty
post supplies no light. Safe Passage awards three fueled Lanterns.

| Fuel | Hard days | Normal days | Easy days |
|---|---:|---:|---:|
| Work Plank | 0.5 | 0.75 | 1 |
| Embercoal | 1.5 | 2.25 | 3 |
| Lantern Oil | 3 | 4.5 | 6 |

The Lumen Lantern is a permanent, fixed light. Players can recover their own
installations. Keeper fixtures are protected. Clara and the garden walk each
reward one. Complete all eleven stories to earn the handheld or mounted
Everlight Lantern from Nell under the [story reward rule](voxel_living_settlements_ruleset.md).
It shines permanently, even underwater. Creative catalog use is unlimited.

Grove uses a narrow torch and a large handleless Lumen Lantern. Original and
Enhanced retain their original models. The flame Lantern and Everlight are
portable in every pack. A fixture can rest on a solid surface, hang from a
ceiling or attach to a wall face without replacing a wall block.

The Spark Flare is a single-use placed signal. It cannot be harvested for
another use. Its normal lifetime is 900 simulation ticks. Exposed blizzard
ticks consume fuel at 4/3 speed, for a lifetime of 33.75 seconds in uninterrupted
exposure. Shelter restores the normal rate. Saves retain the fuel already spent.

### 12.2 Campfires and Fireplaces

A Campfire has no fuel slot and consumes no fuel. Rain can extinguish an exposed fire. Relighting it costs no fuel.

A lit Fireplace supports every Campfire recipe, including boiling water
and brine. Cooking is immediate. A cold Fireplace provides neither cooking
nor light. Ordinary indoor lighting comes from standard Lanterns.

In Survival, a player places a Fireplace cold. Generated Fireplaces start
fully charged. Aim at the placed Fireplace with fuel in hand to add one
item. A full charge equals one Embercoal. A Work Plank adds three sevenths
of that capacity. The whole item must fit or it stays in the player's belt.
Fireplaces accept no Lantern Oil. Residents never refill them automatically.

| Fuel added in one use | Hard | Normal | Easy |
|---|---:|---:|---:|
| 1 Work Plank | 3 days | 4.5 days | 6 days |
| 1 Embercoal | 7 days | 10.5 days | 14 days |

Durations are full in-game days. The fire burns continuously while the
cell is simulated, including daylight and time between meals. Mining the
Fireplace returns a cold item and discards any remaining charge.

Place Fireplaces side by side to form one wider hearth. Campfires join
other Campfires the same way. Only edge neighbours on the same floor
connect. A corner touch, a different type or a vertical stack stays
separate. Fuel belongs to each Fireplace section. Lighting more sections
spreads the flames and increases the volume of smoke. An unlit section
still connects the masonry and carries smoke to a common flue. Removing
a section breaks that connection without changing the fuel in the rest.

To raise the opening, cover a straight or rectangular Fireplace base
with a complete layer of Chimney blocks. Its top forms a sloped hood.
Complete another layer to move the hood up and extend the supports.
The brick hood ends in a full-block square. Build a single matching
brick column above it, through the roof and one block above it. The hood funnels smoke to the column you choose, including a
column on the edge. Leave the outlet clear. A blocked flue can fill the
room with smoke.

| Example | Fireplace base | Complete Chimney layers | Stack | Total Chimney blocks |
|---|---|---|---|---|
| Cottage | 1 | 1 | 2 high | 3 |
| Common room | 3 in a row | 1 | 2 high in the centre | 5 |
| Beside a beam | 4 in a row | 1 | 2 high on the right | 6 |
| Great hall | 3 in a row | 3 | 2 high in the centre | 11 |

The example stacks assume that the roof is one block above the hood.
Continue the stack as needed to clear a higher roof. A single Fireplace
uses its first Chimney as the hood and any additional blocks as its
stack. Larger rectangular bases support up to six complete layers.
Incomplete bases and Campfires keep their low profile. The first
partial layer above the hood picks one outlet, nearest the centre when
there are multiple columns. Use a single column for a predictable exit.
See
[smoke and ventilation](voxel_world_environment_effects.md#22-audio-and-vfx-presentation-hooks).

The following recipes use the indicated food stations.

| Input | Output | Time |
|---|---|---:|
| `berry_cluster ×3` at a Prep Board | `berry_mash ×1` | Instant |
| `grain_bundle ×2` at a Campfire or lit Fireplace | `flatbread ×1` | Instant |
| `brushbean ×1` + `copperroot ×1` at a Prep Board | `raw_morsel ×1` | Instant |
| `raw_morsel ×1` at a Campfire or lit Fireplace | `cooked_morsel ×1` | Instant |

Owen also trades two uncooked portions for Berry Clusters. The [current recipe index](../../player-guides/field-guide/crafting/README.md) lists every station, batch and ingredient.

The §9.6 clean water recipe uses a Campfire or lit Fireplace. Each craft
fills one `water_flask` from a full `freshwater_bucket` and returns the empty bucket.

---

## 13. Progression Path

A simple intended progression:

1. Gather `surface_pebbles`, `reed_fiber`, `branchwood_log`, and `flint_shard`.
2. Craft `work_plank`, `stout_pole`, `fiber_cord`, and basic Flint tools.
3. Mine `embercoal_seam`, `rosycopper_bloom`, and `paletin_thread`.
4. Build a `clay_kiln`.
5. Smelt copper and tin-like ore into `rosycopper_bar` and `paletin_bar`.
6. Build a `bellows_forge`.
7. Alloy `bronze_bar`.
8. Mine `rustcore_ore`.
9. Forge `ironroot_bar`.
10. Explore deep caves for `umbralite_node`.
11. Forge `deepsteel_bar`.
12. Mine `staropal_geode`.
13. Craft `starforged_core` and endgame tools.

---

## 14. Example Data Definitions

### 14.1 Block Example

```json
{
  "id": "rosycopper_bloom",
  "name": "Rosycopper Bloom",
  "category": "resource_node",
  "hardness": 3.0,
  "preferredTool": "PICKAXE",
  "minTier": 2,
  "stackMax": 99,
  "tags": ["stone", "ore", "metal_ore"],
  "drops": [
    {
      "itemId": "raw_rosycopper",
      "min": 1,
      "max": 3,
      "chance": 1.0
    }
  ],
  "placement": {
    "hosts": ["graystone", "warm_granite", "white_limestone"],
    "minY": 45,
    "maxY": 150,
    "ratePerChunk": 8,
    "veinMin": 3,
    "veinMax": 10
  }
}
```

### 14.2 Tool Example

```json
{
  "id": "bronze_pickaxe",
  "name": "Bronze Pickaxe",
  "category": "tool",
  "toolClass": "PICKAXE",
  "tier": 4,
  "speed": 3.0,
  "maxDurability": 300,
  "stackMax": 1,
  "repairItem": "bronze_bar"
}
```

### 14.3 Recipe Example

```json
{
  "id": "craft_bronze_bar",
  "station": "bellows_forge",
  "inputs": [
    { "itemId": "rosycopper_bar", "count": 3 },
    { "itemId": "paletin_bar", "count": 1 }
  ],
  "outputs": [
    { "itemId": "bronze_bar", "count": 4 }
  ],
  "craftTimeSeconds": 16
}
```

---

## 15. Canonical Implementation Checklist

Core systems required to implement this ruleset:

```txt
Block registry
Item registry
Tool registry
Recipe registry
Chunk terrain generator
Biome selector
Ore/resource placement pass
Mining progress system
Drop table resolver
Tool durability system
Inventory stack manager
Crafting station logic
Smelting/forge fuel logic
Finite freshwater, springs, excavation records and measured bucket transfers (Addendum L)
Brine and Emberflow source and flow updates
Crop growth tick
Container storage logic
```

A minimal canonical survival slice should begin with these materials and tiers:

```txt
Branchwood
Flint
Rosycopper
Bronze
Ironroot
Deepsteel
Starforged
```

And these canonical tool classes:

```txt
Pickaxe
Spade
Axe
Sickle
Mallet
Knife
Tiller
Well Auger (special progression tool)
```

## Electricity and automation — Addendum M

Craft a boiler assembly, wire, distribution blocks and electric fixtures using existing non-electric stations. Initial material direction: bronze, Rosycopper and glass; exact recipes remain tuning decisions. Mount above a campfire, fill with measured freshwater, light and connect. Campfires consume no fuel, including when cooking or generating. Kiln and forge fuel rules remain unchanged. Dismantling preserves tank contents and fractional consumption once; no refunds of spent water. See the [electricity ruleset](voxel_electricity_automation_ruleset.md).
