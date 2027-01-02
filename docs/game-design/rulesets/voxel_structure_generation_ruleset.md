# Voxel Structure Generation Ruleset

**Revision 2 · Template design target · January 1, 2027**

[Addendum N](../../architecture/addenda/N-structure-templates.md) governs authored structures and terrain adaptation. This ruleset specifies the catalog, placement, validation and loot contract. Use the [living settlements](voxel_living_settlements_ruleset.md) rules for occupancy and quests, [Creative](voxel_creative_ruleset.md) for authoring, [Survival](voxel_survival_ruleset.md) for block behavior, and the [save](voxel_save_versioning_schema.md) and [network](voxel_multiplayer_networking_ruleset.md) contracts for persistence and authority.

**Delivery status.** The current Alpha 56 design baseline uses C# plan expansion, separate settlement furnishing and shared builders for world landmarks. The template workflow below is a target for a new generation revision. Section 23 separates that work from the existing implementation. Keep current worlds on compatible generation inputs.

## 1. Design goals

Structures should:

1. Make exploration more interesting without overwhelming natural terrain.
2. Use the custom block, item, biome, and resource names from the Survival ruleset.
3. Resolve the same lots, blocks and bindings from identical seed, profile and pinned catalog inputs regardless of chunk or worker order.
4. Let authors revise complete buildings, furniture and usable space without changing generator code.
5. Avoid clipping into cliffs, caves, fluids, vegetation, and other structures unless explicitly allowed.
6. Support simple loot, lighting, campfire, container, and station placement.
7. Preserve generation identity, accepted placement and functional bindings together with player edits and simulation state.

---

## 2. Shared constants and IDs

The numeric heights in this document illustrate the older 256-high terrain profile. Resolve elevations against the active preset and compatible save. For the current 128-high Survival Terrain baseline use sea level 64. Never use the example 96 to locate a pool, infer an ocean boundary or validate a bore in that world.

```ts
CHUNK_SIZE = 16;
WORLD_MIN_Y = 0;
WORLD_MAX_Y = 255;
SEA_LEVEL = 96;
TICKS_PER_SECOND = 20;
TICKS_PER_DAY = 38400; // New worlds. Loaded legacy worlds retain 24,000.
```

Canonical biome IDs:

```txt
meadow
pinewild
wetland
drybrush
dunes
tundra
highlands
```

Canonical game mode IDs used in save data and generation config:

```txt
survival
creative
```

Display names may remain capitalized in menus, but serialized IDs should stay lowercase.

---

## 3. Structure generation pipeline

Plan from terrain, caves, fluids and resource deposits. In template worlds use the following order for the generated core.

1. Resolve the generation profile, seed, world bounds, population option, pinned catalog and required sites. Reserve spawn, required landmarks, critical resources and water corridors.
2. Resolve site candidates and lot variants. Evaluate support, grade, access and exclusions against the same terrain snapshot. Include nearby candidates that compete for space.
3. Reserve accepted lots and their connecting routes as one provisional layout. Derive the full affected chunk set, including foundations, overhangs, clearance, paths and drainage.
4. Stage the earthwork and supports, transformed block operations, roads and reviewed optional features. Resolve final block orientation and markers. Maintain occupancy masks through lighting, vegetation and initial environment overlays.
5. Initialize approved freshwater geometry and fill once. After all geometry-changing passes, validate the final staged world against Sections 7–11 and 17. Check the entire settlement, including dependencies between lots. Discard and retry a failed plan before anything in it becomes live.
6. Commit the accepted site, bindings and initial state once. Start gameplay from that coherent baseline. A chunk reads its slice of the accepted plan even when another chunk owns the anchor.

A resource node rejects a conflicting placement by default. A designated resource site such as `drybrush_niter_pit`, `lumen_hollow` or `ember_vent_outpost` may replace only listed related nodes up to an explicit `maxResourceNodesReplaced`. Never waive spawn or world protection. Adjust the site if a required early resource becomes inaccessible.

---

### Freshwater in the finished site · Addendum L

Use the initial terrain water pass for site selection. After grading, roads,
foundations and basin geometry are final, initialize each inland pool once
from its authored or generated volume. Count only water-bearing space. A
permanent supply requires an explicit spring bore. Never infer one from a
village marker, a full cell, the old freshwater source ID or a pond's elevation.
Keep the generator's legacy ocean tag separate.

For the village pool fixture, inspect the bed, one-block bank, high spillway
and downhill catch basin in section. Use a real opening below a supported
walkway. An embankment made of full blocks must obstruct flow. Test both
cases after removing and replacing a bank block. A visual water face must
never cover an empty cell to conceal a generation error.

Publish the same starting geometry and fill to every participant. Restoring
a generated site applies saved fill changes, including explicit dry cells,
before activating the pool. Rebuilding a road or revisiting a settlement
cannot restore the original water. After publication, displace stored water
into available capacity or refuse a conflicting solid edit.

## 4. Structure categories

| Category ID | Purpose | Examples | Saves Dynamic State? |
|---|---|---|---|
| `surface_micro` | Tiny landmarks and loose sites | Pathmark Stones, Forager Cache | Usually no |
| `surface_minor` | Small shelters and work sites | Forager Lean-To, Resin Tap Grove | Yes if loot or stations exist |
| `surface_major` | Larger ruins or landmarks | Weathered Watchpost, Ruined Kiln Yard | Yes |
| `settlement_cluster` | Multiple small pieces placed together | Mossroot Hamlet, Wetland Stilt Camp | Yes |
| `underground_room` | Buried chambers connected to caves or surface | Stoneburrow Cellar, Deep Locker Room | Yes |
| `cave_feature` | Cave-integrated generated feature | Lumen Hollow, Ember Vent Outpost | Yes |
| `landmark` | Rare navigation-scale structure | Sunmetal Survey Tower, Frost Beacon | Yes |
| `decorative` | Pure scenery, no loot | Fallen Log, Old Wayflag | No unless modified |

---

## 5. Structure definition schema

A packaged catalog entry describes *where and why* a structure is selected. The referenced design in §9 describes *what* gets built. One definition can select several complete designs. Keep the IDs separate.

| Catalog data | Required behavior |
| --- | --- |
| `defId`, `defVersion`, category and selection role | Specify a stable definition and revision. Separate required sites, ordinary optional structures, temporary camps and deliberate ruins. |
| Eligible designs | List template IDs, exact revisions, variants, compatible palettes, allowed rotations and positive integer weights. Intersect with the design's permissions. Never infer authorization from a filename. |
| Site filters | Use explicit biome allow/exclude lists, placement kind, active height band, relief and water limits, permitted substrates and exclusion distances. |
| Frequency | Supply region chance, cap, weights and minimum spacing for optional structures. Required town lots are scheduled by role and capacity. |
| Site budget | Bound attempts, individual cut and fill depth, total disturbance, support length, excavation depth, path length and clearance. Missing permission to alter terrain means zero allowance. |
| Functions | Declare required marker types, slot counts and allowed station, story, supply and loot policies. Resolve all references at build time. |
| Appearance | Specify valid substitutions, optional detail slots, age cap and explicitly degradable cells. Default to intact. |
| Conflicts | Default to rejecting resource, fluid and occupied-space conflicts. List any narrow site-specific exception with its limit. |

For review, provide a human-readable source design, a preview for each orientation and a validation report. Keep the source under version control. Regenerate any packed representation from the reviewed source in stable order. The runtime never needs a second handwritten copy of a building.

Catalog acceptance requires unique identities, resolvable block and marker references, a valid volume, supported operations and at least one usable variant. Content that changes a generated block, fit, binding or selection must change the corresponding revision and catalog identity. See §21.

---

## 6. Structure region selection

Use the active generation profile. Required sites in the core are placed first from the settlement plan. Derive stable site and lot identities from world generation inputs, site role and deterministic ordinal. Keep independent seeded choices for site, layout, material, details, aging and loot. Changing a decorative draw must not reroll a chest.

For optional structures, partition the eligible area into regions. The reference tuning uses 32 × 32 chunks (512 × 512 blocks with 16-block chunks), salt `0x5A77C7` and two to seven candidate slots. Use floor division at negative coordinates and intersect each region with eligible core bounds. Pick candidates from the eligible interval, including small worlds. Filter on biome and constraints before weighted selection. No generated template site may extend into the frontier.

Order claims by mandatory status, configured priority, seeded rank and stable site/lot ID. Evaluate cross-region claims with the same ordering. Never use thread timing, directory enumeration, process-dependent hashes or first chunk loaded to settle ties. Bound the attempts per lot and town in the profile. On exhaustion follow §7.

Spacing rules:

| Rule | Value |
|---|---:|
| Minimum distance from world spawn for loot structures | 96 blocks |
| Minimum distance from world spawn for decorative structures | 24 blocks |
| Minimum distance between major structures | 384 blocks |
| Minimum distance between same structure ID | 512 blocks |
| Minimum distance between minor surface structures | 96 blocks |
| Minimum distance between micro structures | 32 blocks |
| Maximum major structures per region | 1 |
| Maximum total structures per region | 7 |

These are defaults for independent optional sites. A more specific profile or §13 entry overrides its matching field. The spacing between two towns is independent of the spacing between two houses within one town. Creative presets may tune optional selection when natural generation is enabled. No preset can waive safety validation.

---

## 7. Candidate validation

### Before catalog admission

For every allowed variant, palette and rotation, resolve the complete design with gameplay block definitions. Validate all multipart blocks, marker kinds, paired references, support points, allowed openings, bounds, path access, flues and clear space. Require a complete room specification for a permanent dwelling. Independently compare marker counts with the roles expected by the site. A validator that infers its entire expected bed list from the beds present cannot detect a missing bed.

### Before placing a lot

Use the transformed footprint, approach, excavation, support columns and full 3D clearance. Query every affected chunk before deciding. Reject unknown terrain, world edges, incompatible biome or height, excessive water, forbidden cuts, unsupported spans, cave breaches, collisions, protected resources, unavailable landings or routes outside budget. Air reserved for a doorway or flue is a real reservation.

### Before publishing the finished site

| Check | Reject the provisional plan when |
| --- | --- |
| Envelope | Any required wall, floor, pane, jamb, lintel, chimney or roof component differs from its allowed transformed state. Examine corners, seams and both sides of shared walls. |
| Enclosure | A required indoor zone reaches exterior air in a bounded six-neighbor flood from a padded exterior with valid doors closed. Test the authored envelope independently of surrounding terrain and furniture. Respect actual sealing block properties, including glazed openings and enclosed flues. |
| Circulation | An allowed resident cannot walk from the road through an operable entrance to each required approach and return. Use resident clearance, turn space and real stair direction. A sealed room with no working door fails. |
| Occupancy | A bed half, dry usable space, headroom, exit or assigned indoor slot is missing. A template guest berth requires a supported two-block bed and a free standing cell beside it. Never use a porch as permanent lodging. |
| Interaction | A workstation, door, storage, light, story destination or other required marker resolves to the wrong block, a duplicate binding or an unusable side. |
| Final fit | Decoration, road grading, late fixtures, water, snow or vegetation violate support, clearance, reservations, dry rooms, stream openings or protected terrain. |

Record a reproducible rejection reason, site, design revision, turn and failed coordinate or marker for development. Retry in deterministic order with another allowed turn, variant, lot or site. A required town may use a smaller validated layout retaining all roles. Skip an exhausted optional candidate. If a mandatory plan cannot pass, fail new-world creation cleanly without changing an existing slot. Never patch in a missing bed, punch a new door or truncate a roof to salvage the attempt.

---

## 8. Terrain fit rules

Sample the top stable bearing surface under every footprint column before grading. Track fluid, vegetation, overhangs, unsupported substrate and cave voids separately. Let `h` be the height of the bearing block and `g` the intended top supporting block below the floor. Relief is `max(h) − min(h)`. Water coverage is the number of wet footprint columns divided by the footprint column count. An allowed water fraction never licenses a leak into occupied rooms.

For each allowed grade, cut depth is `max(0, h − g)` and fill depth is `max(0, g − h)` per graded column. Check each depth, the sum across columns and the complete set of affected cells including approaches. Count excavation, abutments, retaining walls and supports in their corresponding budgets. Reject invalid options, then prefer fewer disturbed terrain cells, shorter exposed supports and shorter viable connections. Use stable candidate order as the final tie break. Never flatten the enclosing settlement square by default.

| Strategy | Use | Conditions |
| --- | --- | --- |
| `snap_to_surface` | Small markers | Keep the terrain. Require a stable base and clear space at the chosen height. |
| `level` | Near-level lots | Grade only the allowed columns. A fill must bear on stable material. Exclude overhangs from automatic filling. |
| `raised_foundation` | Sloping lots | Extend authored foundation strips or points down to bearing material within the depth limit. Use specified edge treatment and a supported entry landing. |
| `terrace` | Hillside neighborhoods | Grade separate lots with bounded retaining work. Join landings by walkable steps. Change levels inside a building only where the design contains that change. |
| `stilts` | Docks and wet ground | Check every post against an allowed bottom within reach. Keep planned water paths and the dry route open. |
| `embed` | Cellars, caves and hillside rooms | Excavate explicitly marked space only. Retain surrounding material, a supported roof, exit and dry access where required. |
| `span` | Bridges and raised walks | Require both abutments, bounded span and clear stream section. Check any piers against the hydraulic plan. |

Verify every designated support and permitted span. A center sample cannot excuse a floating corner. No strategy may extend through the world floor, protected layers or a live spring. Never shear or stretch a template to match terrain.

---

## 9. Structure template contract

### 9.1 Design data

The proposed `.bvstructure` v1 format contains a single bounded data record. The following are logical fields. A packed build representation may differ from the editable authoring format. No executable behavior, external asset paths or Unity scene objects are permitted.

| Field | Contract |
| --- | --- |
| `formatVersion`, `templateId`, `templateRevision` | Version 1, namespaced stable ID and positive integer revision. Separate official and local namespaces. |
| `size`, `groundY`, `footprint` | Positive width, height and depth in blocks. Local minimum is (0,0,0). The local ground datum maps to grade Y and can be −1 when the floor occupies local Y 0. The footprint identifies bearing columns independently of decorative bounds. |
| `cells` | Unique integer positions inside the volume. Missing cells mean `KEEP`. `CLEAR` requires air. `PLACE` requires a registered block or palette slot and approved design properties. |
| `rotations`, `terrainStrategies` | Nonempty sets of allowed quarter turns and fit options, plus limits, support points, span permissions and any excavation masks. |
| `zones`, `masks` | Required shell, dry rooms, explicit openings, head and leg space, paths, allowed exterior clearances, optional detail and degradable regions. Declare and bound any extensions outside the block volume. |
| `markers` | Stable local key, role, target cell, facing and required approaches, associated cells or linked keys as needed. No player identity or runtime object ID. |
| `palette`, `variantId` | Optional constrained material choices and complete design variation. Required references must resolve before placement. |

A clearance or `KEEP` cell grants no removal permission. Grade changes and support additions are separate explicit operations outside protected cells. If clearance requires removing an obstruction, authorize it through the design's cut or `CLEAR` operation or reject the site. Validate all edits, including replacement by `PLACE`, against protection and the edit budget. Resolve each cell once. Reject conflicting operations.

Check lengths, coordinate arithmetic, decoded cell counts, IDs, links, rotations and property types before allocation or world writes. Reject duplicates, unsupported versions, unknown capabilities, malformed or oversized data and partial assemblies. Limit both input bytes and expanded work. Local Creative uses its existing selection and paste budgets. Official builds specify independent finite compilation and generation budgets.

### 9.2 Rotations

Use +X east, +Z north and Y up, matching the settlement compass. For local width W and depth D, a 90° clockwise turn viewed from above maps `(x,y,z)` to `(z,y,W−1−x)` and swaps width and depth. Repeat for 180° and 270°. Rotate directions and offsets as vectors, mapping `(dx,dy,dz)` to `(dz,dy,−dx)`. A design with a bed foot along local +Z must support a foot along world +X after one turn. Reject an unsupported facing until gameplay, storage and replication all represent it correctly. World anchor is the transformed bounding box minimum for the design volume. Its Y is `gradeY − groundY`. The final affected bounds also include terrain and access works.

Transform door pairs and jambs, bed head and foot, stairs, wall mounts, marker approaches, wire endpoints, zones, clearance and bearing columns in lockstep. Resolve context-dependent hinges from final neighbors. Recheck supports and paired state across chunk edges. Four successive turns must return the original design. Version 1 has no mirroring.

### 9.3 Functional markers

| Example | Binding |
| --- | --- |
| `door.public.01` | Working threshold, landing, exterior approach and road connection |
| `bed.resident.01` | Indoor bed, companion half, access and standing cell |
| `bed.guest.owen` | Reserved two-block bed in the inn guest room with a clear bedside approach and exit |
| `work.baker` | Station type, operating side and supporting equipment |
| `loot.pantry.01` | Authorized container role and catalog loot policy, never inventory contents |
| `quest.window.01` | Stable story destination with a reachable interaction position |
| `light.path.01` | Required fixture and mounting surface |
| `water.basin.01` | Basin geometry and outlet for an approved initial fill plan |
| `power.terminal.01` | Permitted terminal and local link targets, independent of coverage |

These examples describe roles. The packaged definition determines required counts and activation. Keys are unique within an instance. No binding may rely on discovery order, nearest furniture or a fixed world offset. Manual Creative placement grants no settlement, loot, quest or water authority.

---

## 10. Block selection rules

Resolve palette slots against approved biome and building-family choices. A palette may replace the wall material with a locally appropriate equivalent while retaining the same support, solidity, collision, exposure and gameplay requirements. Preserve the identity and behavior of beds, doors, stairs, storage, stations, lights and quest blocks. Reject unresolved tokens and substitutions that change a required property.

Select complete layouts before decorations. Use independent seeded choices for roof finish, wall material and safe detail slots. Prefer different neighboring silhouettes where viable. A missing optional prop leaves a validated base layout. Distinct catalog entries such as `saltmarker_cairn` and `frostmarker_cairn` retain their own biome and loot behavior even if they share geometry.

---

## 11. Structure mask rules

Reserve the transformed volume in three dimensions before any competing pass. Include adjacent chunks and approach space. More restrictive masks win. An allowed decoration never overrides a protected wall, roof, approach, outlet or interaction. These masks coordinate generation. They do not make player edits impossible after publication.

| Mask ID | Blocks Affected | Meaning |
|---|---|---|
| `structure_core` | Inside footprint | No other structure may overlap |
| `foundation` | Floors/supports | Do not replace with vegetation or fluids |
| `entrance_clearance` | Entrances and landings | Preserve required width and height, door operation and stair approach |
| `protected_interior` | Shell, rooms, furniture and clear space | Preserve the authored contents and empty spaces |
| `path_clear` | Walkable route | No blocking growth, furnishings, drops in grade or hazardous plants |
| `no_large_tree` | Trees and large shrubs | Check every proposed trunk, root, branch and leaf cell |
| `no_groundcover` / `allow_groundcover` | Ground detail | Exclude or explicitly permit low decorative cover |
| `no_snow` | Required openings, clearances and flues | No obstructing snow placement |
| `water_corridor` | Inlets, outlets, culverts and authorized channels | Preserve flow space, banks and required clearances |
| `path` | Roads/paths | Allow short grass/ground cover only if decorative density is low |
| `no_tree` | Around structure | Forbid all trees. Include this flag in the large-tree exclusion test. |
| `no_tall_plant` | Around windows/doors/roads | Tall plants may not generate here |
| `allow_overgrowth` | Ruin edges | Vines, moss, leafmoss, and shrubs can generate at low density |
| `loot_protected` | Containers/stations | Do not overwrite generated interactable blocks |

Mask radius recommendations:

| Structure Category | `no_tree` Radius | `no_tall_plant` Radius | Path Radius |
|---|---:|---:|---:|
| `surface_micro` | 2 | 1 | 0 |
| `surface_minor` | 8 | 4 | 2 |
| `surface_major` | 14 | 6 | 3 |
| `settlement_cluster` | 20 | 8 | 4 |
| `underground_room` | 4 near entrance | 2 near entrance | 1 |
| `cave_feature` | 0 | 0 | 0 |
| `landmark` | 20 | 8 | 4 |

---

## 12. Structure catalog

Sections 12 and 13 retain reference tuning for exploration sites. The footprint column gives nominal width × height × depth. The bound design and active terrain profile determine actual validation bounds. A listing does not establish that a reviewed template exists. Permanent settlement buildings are defined by [living settlements](voxel_living_settlements_ruleset.md). Their capacity and story roles take priority over optional landmarks.

### 12.1 Surface micro structures

| Structure | ID | Biomes | Placement | Rarity | Footprint | Loot |
|---|---|---|---|---:|---:|---|
| Pathmark Stones | `pathmark_stones` | All except `dunes` | Surface | Common | `3×2×3` | None |
| Old Wayflag | `old_wayflag` | `meadow`, `drybrush`, `highlands` | Surface | Uncommon | `2×3×2` | 20% common supply |
| Fallen Branchwood | `fallen_branchwood` | `meadow`, `pinewild`, `tundra` | Surface | Common | `5×2×2` | None |
| Saltmarker Cairn | `saltmarker_cairn` | `dunes`, `drybrush` | Surface | Uncommon | `3×3×3` | 25% brightsalt |
| Frostmarker Cairn | `frostmarker_cairn` | `tundra`, `highlands` | Surface | Uncommon | `3×3×3` | 20% frost shards |

### 12.2 Surface minor structures

| Structure | ID | Biomes | Placement | Rarity | Footprint | Main Blocks | Loot |
|---|---|---|---|---:|---:|---|---|
| Forager Lean-To | `forager_lean_to` | `meadow`, `pinewild`, `drybrush` | Surface | Common | `7×5×6` | `branchwood_log`, `work_plank`, `leafmoss` | Food + fiber |
| Resin Tap Grove | `resin_tap_grove` | `pinewild`, `meadow` | Surface | Uncommon | `9×6×9` | `branchwood_log`, `resin_knot`, `storage_crate` | Resin + cord |
| Wetland Stilt Cache | `wetland_stilt_cache` | `wetland` | Shore/shallow water | Uncommon | `7×7×7` | `branchwood_log`, `work_plank`, `river_silt` | Food + Paletin chance |
| Drybrush Niter Pit | `drybrush_niter_pit` | `drybrush`, `dunes` | Surface | Uncommon | `8×5×8` | `shingle_gravel`, `warm_granite`, `niterstone_pocket` | Spark niter |
| Frost Shelter | `frost_shelter` | `tundra`, `highlands` | Surface | Uncommon | `7×5×6` | `dark_slate`, `snow_block`, `branchwood_log` | Embercoal + food |
| Bridge Segment | `bridge_segment` | `meadow`, `wetland`, `pinewild` | Surface | Uncommon | `9×2×3` | `work_plank`, `smooth_branchwood` | None |

### 12.3 Surface major structures and landmarks

| Structure | ID | Biomes | Placement | Rarity | Footprint | Main Blocks | Loot Tier |
|---|---|---|---|---:|---:|---|---:|
| Weathered Watchpost | `weathered_watchpost` | `meadow`, `drybrush`, `highlands` | Surface or cliff | Rare | `11×14×11` | `branchwood_log`, `work_plank`, `cutstone_block` | 1–2 |
| Ruined Kiln Yard | `ruined_kiln_yard` | `meadow`, `drybrush`, `dunes` | Surface | Rare | `15×7×15` | `fired_brick_block`, `clay_kiln`, `shingle_gravel` | 1–3 |
| Mossroot Hut Cluster | `mossroot_hut_cluster` | `pinewild`, `wetland` | Surface | Rare | `21×8×21` | `rootsoil`, `branchwood_log`, `leafmoss` | 1–2 |
| Sunmetal Survey Tower | `sunmetal_survey_tower` | `dunes`, `highlands` | Surface | Very rare | `13×22×13` | `warm_granite`, `clearpane_glass`, `sunmetal_bar` marker loot | 3–4 |
| Frost Beacon Ruin | `frost_beacon_ruin` | `tundra`, `highlands` | Surface | Very rare | `13×16×13` | `dark_slate`, `frostglass`, `lumen_lamp` | 2–4 |

### 12.4 Underground and cave structures

| Structure | ID | Biomes / Hosts | Placement | Rarity | Footprint | Loot Tier |
|---|---|---|---|---:|---:|---:|
| Cave Shrine | `cave_shrine` | Any biome; first cave pocket beneath its column (surface fallback) | Cave feature | Rare | `3×3×3` | 1 |
| Stoneburrow Cellar | `stoneburrow_cellar` | Any surface biome, stone below | Underground room | Rare | `11×7×11` | 1–2 |
| Lumen Hollow | `lumen_hollow` | Cave walls with `lumen_quartz_cluster` nearby | Cave feature | Uncommon below `y=80` | `12×9×12` | 2–3 |
| Ember Vent Outpost | `ember_vent_outpost` | `black_basalt`, emberflow nearby | Cave feature | Rare below `y=35` | `13×9×13` | 3–4 |
| Deep Locker Room | `deep_locker_room` | `deepmantle` below `y=28` | Underground room | Very rare | `9×7×9` | 4–5 |
| Staropal Pocket Shrine | `staropal_pocket_shrine` | `deepmantle`, cave wall exposure | Cave feature | Extremely rare below `y=22` | `9×8×9` | 5 |

The word “shrine” here is a neutral landmark term. It should not imply a real-world religion or faction unless narrative systems are added later.

---

## 13. Detailed placement tables

### 13.1 Surface structure rules

| Structure ID | Allowed Biomes | Y Range | Region Chance | Max / Region | Min Same Distance | Max Slope | Water Limit |
|---|---|---:|---:|---:|---:|---:|---:|
| `pathmark_stones` | all except dunes | `50–190` | `0.95` | 4 | 48 | 4 | 0.20 |
| `old_wayflag` | meadow, drybrush, highlands | `55–190` | `0.45` | 2 | 128 | 5 | 0.10 |
| `forager_lean_to` | meadow, pinewild, drybrush | `55–160` | `0.55` | 2 | 192 | 3 | 0.05 |
| `resin_tap_grove` | pinewild, meadow | `55–155` | `0.35` | 1 | 256 | 4 | 0.05 |
| `wetland_stilt_cache` | wetland | `80–105` | `0.35` | 1 | 256 | 2 | 0.70 |
| `drybrush_niter_pit` | drybrush, dunes | `55–140` | `0.30` | 1 | 256 | 3 | 0.00 |
| `frost_shelter` | tundra, highlands | `75–180` | `0.30` | 1 | 256 | 4 | 0.10 |
| `weathered_watchpost` | meadow, drybrush, highlands | `65–190` | `0.20` | 1 | 512 | 5 | 0.05 |
| `ruined_kiln_yard` | meadow, drybrush, dunes | `55–150` | `0.18` | 1 | 512 | 2 | 0.05 |
| `mossroot_hut_cluster` | pinewild, wetland | `60–130` | `0.12` | 1 | 640 | 3 | 0.20 |
| `sunmetal_survey_tower` | dunes, highlands | `80–190` | `0.06` | 1 | 1024 | 4 | 0.00 |
| `frost_beacon_ruin` | tundra, highlands | `90–190` | `0.06` | 1 | 1024 | 5 | 0.05 |

### 13.2 Underground and cave structure rules

| Structure ID | Required Host / Context | Y Range | Attempts / Region | Chance / Attempt | Air Requirement | Fluid Limit |
|---|---|---:|---:|---:|---:|---:|
| `stoneburrow_cellar` | Solid stone within 20 blocks of surface | `45–110` | 5 | `0.18` | Low, generated room | 0.00 |
| `lumen_hollow` | Cave wall, `lumen_quartz_cluster` within 20 blocks | `20–100` | 8 | `0.22` | At least 35% cave air | 0.10 |
| `ember_vent_outpost` | `black_basalt` and emberflow within 24 blocks | `5–35` | 6 | `0.12` | At least 25% cave air | Emberflow allowed below floor only |
| `deep_locker_room` | `deepmantle`, no cave required | `8–28` | 4 | `0.06` | Low, generated room | 0.00 |
| `staropal_pocket_shrine` | `deepmantle`, cave wall exposure | `2–22` | 3 | `0.03` | At least 20% cave air | 0.00 |

---

## 14. Structure degradation and overgrowth

Apply the following seeded roll only to an explicitly ageable site. Limit the result to the definition's age cap. Only designated degradable cells of a ruin may lose material. Exclude supports, occupied envelopes, routes, openings, waterways, mandatory containers, stairs, stations and story markers. Permanent occupied buildings allow cosmetic weathering only. Validate the result after rubble and overgrowth. An authored opening in a ruin must be distinguishable from a failed wall check in a home.

```ts
ageRoll = randomFloat(hash(worldSeed, structureInstanceId, "age"));
if ageRoll < 0.20: ageState = "intact";
else if ageRoll < 0.65: ageState = "weathered";
else if ageRoll < 0.92: ageState = "ruined";
else: ageState = "collapsed";
```

| Age State | Missing Block Chance | Extra Rubble Chance | Overgrowth Chance | Loot Modifier |
|---|---:|---:|---:|---:|
| `intact` | 0.00 | 0.02 | 0.03 | ×1.00 |
| `weathered` | 0.04 | 0.08 | 0.08 | ×1.00 |
| `ruined` | 0.12 | 0.18 | 0.16 | ×0.85 |
| `collapsed` | 0.24 | 0.30 | 0.22 | ×0.70 |

Block replacement rules:

| Original Block | Weathered Result | Collapsed Result |
|---|---|---|
| `work_plank` | `work_plank` with metadata `{ age: "weathered" }` | 50% `air`, 50% `branchwood_log` with fallen orientation |
| `branchwood_log` | `branchwood_log` with metadata `{ age: "weathered" }` | 25% `charred_log` if dry/hot biome, otherwise `branchwood_log` |
| `cutstone_block` | `cutstone_block` with metadata `{ cracked: true }` | `stone_rubble` item marker or `graystone` block |
| `fired_brick_block` | `fired_brick_block` with metadata `{ cracked: true }` | `claybed` or `stone_rubble` item marker |
| `clearpane_glass` | 30% broken into `glass_shard` item marker | 70% `air`, 30% `glass_shard` item marker |

Overgrowth rules:

```ts
if mask allows overgrowth:
    place leafmoss, hanging_vine, thornbrush, snowpack, or dry_sagebrush based on biome
```

The optional plant blocks `hanging_vine`, `dry_sagebrush`, and `snow_lichen` are defined in the Biome Vegetation ruleset.

---

## 15. Loot generation

Loot should be useful but not replace core progression. Early structures may give small amounts of materials; deep or rare structures may provide one or two advanced items.

```ts
type LootTable = {
  id: string;
  rolls: { min: number; max: number };
  entries: LootEntry[];
};

type LootEntry = {
  itemId: string;
  min: number;
  max: number;
  weight: number;
  chance?: number;
  requiredStructureTier?: number;
};
```

Loot algorithm:

```ts
function generateLoot(containerId, tableId, structureInstanceId) {
  const seed = hash(worldSeed, structureInstanceId, containerId, tableId);
  const table = lootTables[tableId];
  const rolls = randomInt(seed, table.rolls.min, table.rolls.max);
  const output = [];

  for i in 0..rolls-1:
      entry = weightedPick(table.entries, seed+i);
      if entry.chance == null or randomFloat(seed+i+99) <= entry.chance:
          output.add(entry.itemId, randomInt(seed+i+77, entry.min, entry.max));

  return normalizeStacks(output);
}
```

### 15.1 Loot tables

| Loot Table | ID | Rolls | Typical Use |
|---|---|---:|---|
| Common Supply | `loot_common_supply` | 2–4 | Small caches and old wayflags |
| Forager Food | `loot_forager_food` | 2–5 | Lean-tos, shelters, huts |
| Builder Cache | `loot_builder_cache` | 3–6 | Kiln yards, work sites, watchposts |
| Miner Cache | `loot_miner_cache` | 2–5 | Niter pits, cellars, cave structures |
| Metal Cache | `loot_metal_cache` | 1–4 | Rare surface landmarks and deep rooms |
| Deep Cache | `loot_deep_cache` | 2–4 | Deep Locker Room, Staropal Pocket |
| Empty Ruin | `loot_empty_ruin` | 0–1 | Mostly decorative ruins |

Common Supply entries:

| Item | Count | Weight |
|---|---:|---:|
| `reed_fiber` | 2–8 | 16 |
| `fiber_cord` | 1–4 | 12 |
| `stout_pole` | 1–5 | 12 |
| `stone_pebble` | 2–8 | 10 |
| `flint_shard` | 1–4 | 8 |
| `glowwick` | 1–3 | 6 |
| `berry_cluster` | 1–4 | 5 |

Forager Food entries:

| Item | Count | Weight |
|---|---:|---:|
| `berry_cluster` | 2–8 | 14 |
| `grain_bundle` | 2–6 | 12 |
| `trail_ration` | 1–3 | 7 |
| `clean_water_flask` | 1–2 | 5 |
| `brightsalt` | 1–4 | 4 |
| `field_bandage` | 1–2 | 3 |

Builder Cache entries:

| Item | Count | Weight |
|---|---:|---:|
| `work_plank` | 4–16 | 12 |
| `branchwood_log` | 2–8 | 10 |
| `stone_rubble` | 6–18 | 10 |
| `fired_brick` | 2–10 | 7 |
| `glass_shard` | 1–6 | 5 |
| `clay_lump` | 3–12 | 8 |
| `resin_blob` | 1–5 | 5 |

Miner Cache entries:

| Item | Count | Weight |
|---|---:|---:|
| `embercoal` | 2–8 | 12 |
| `spark_niter` | 1–5 | 8 |
| `raw_rosycopper` | 1–4 | 6 |
| `raw_paletin` | 1–3 | 4 |
| `raw_rustcore` | 1–2 | 2 |
| `small_blast_charge` | 1 | 1 |

Metal Cache entries:

| Item | Count | Weight |
|---|---:|---:|
| `rosycopper_bar` | 1–3 | 10 |
| `paletin_bar` | 1–2 | 6 |
| `bronze_bar` | 1–2 | 4 |
| `ironroot_bar` | 1 | 2 |
| `sunmetal_bar` | 1 | 1 |
| `lumen_crystal` | 1–2 | 2 |

Deep Cache entries:

| Item | Count | Weight |
|---|---:|---:|
| `raw_umbralite` | 1–2 | 6 |
| `deepsteel_bar` | 1 | 2 |
| `lumen_crystal` | 1–3 | 6 |
| `lumen_dust` | 2–5 | 5 |
| `staropal_shard` | 1 | 1 |
| `field_bandage` | 1–3 | 4 |

---

## 16. Structure container and station rules

Generated loot containers should use normal inventory rules from the Survival ruleset.

```ts
container.generatedByStructure = true;
container.lootTableId = marker.lootTableId;
container.id = stableContainerId(structureInstanceId, marker.markerId);
container.generated = false;
```

Bind an authorized container to its stable slot once. Use the same seed inputs as §15. Commit the initial contents and generated flag together. A retry, reload or later chunk visit cannot restock the container. A copied shell never inherits this authorization.

Lazy loot generation is preferred:

```ts
onContainerOpened(container):
    if container.generatedByStructure and container.generated == false:
        container.inventory = generateLoot(container.id, container.lootTableId, container.structureInstanceId)
        container.generated = true
        markChunkDirty(container.chunkPos)
```

Station rules:

| Station | Structure Use | Initial State |
|---|---|---|
| `clay_kiln` | Kiln yards, desert camps | Empty, 25% chance to contain 1–2 `embercoal` as fuel |
| `prep_board` | Lean-tos, huts, shelters | Empty |
| `mend_bench` | Watchposts, miner rooms | Empty, rare in early structures |
| `campfire` | Open-sky Frost Shelter | Lit. Substitute a standard Lantern if the site is covered. |
| `fireplace` | Wickkeeper lodge, Mossroot bakery and Copper Kettle Inn | Fully charged, with a clear vertical chimney |
| `storage_crate` | Loot containers | Lazy-generated loot |

A Campfire consumes no fuel. Weather may put it out. Never generate a Campfire indoors. Use standard Lanterns for room lighting,
including underground rooms. Where a building needs cooking, add a Fireplace.
Run a continuous column of solid `chimney` blocks from the cell immediately
above it through the roof. End one block above the roof and leave the next
cell open to the sky. The internal channel vents smoke and keeps rain out.
Keep the stack clear of stairs, doors and working positions. Maintained
entrances and paths must stay lit even after the Fireplace runs out of fuel.

---

## 17. Roads, paths, and entrances

Connect settlement buildings to the existing road plan through public entrance markers. Place a level landing on each side of the door. Begin changes of grade beyond those landings. For each required public route test both directions, including the through-routes of the inn and lodge. Optional landmarks can end in a local trail.

Plan the entire path to a supported destination with the same slope, collision and clearance rules used by residents. Avoid foundations, door swings, bank blocks, bores, stream openings, quest targets and other reserved volumes. Use an approved crossing when needed. Reroute or reject a conflict before publication.

Path block by biome:

| Biome | Path Block |
|---|---|
| `meadow` | `shingle_gravel` |
| `pinewild` | `rootsoil` |
| `wetland` | `branchwood_log` with metadata `{ variant: "plank_walkway" }` |
| `drybrush` | `shingle_gravel` |
| `dunes` | `pale_sand` with metadata `{ compacted: true }` |
| `tundra` | `snow_block` or `shingle_gravel` |
| `highlands` | `warm_granite` |

Allow at least two open cells above each ordinary walking surface and three above each stair. Follow the stair axis and check upper landing headroom. Respect larger clearance volumes declared by the design. Functional doors may open for traversal only according to the existing door rules. Never carve a public route after the final wall check.

---

## 18. Environment interaction rules

Structures should respond to weather without requiring expensive whole-structure updates.

| Environment Effect | Structure Rule |
|---|---|
| Rain | Use the weather exposure check for Campfires. The boiler alone provides no shelter. Wetland planks can show wetness |
| Thunderstorm | Lightning can convert exposed `branchwood_log` to `charred_log`; lightning rods can be added later using `sunmetal_bar` |
| Snow | Snow can accumulate on exposed roofs and paths unless mask has `no_snow` |
| Fog | No generation impact; rendering can increase landmark discovery distance penalty |
| Cloud coverage | No generation impact |
| Seasonal cold | Tundra and highland structures may receive initial `snowpack` overlay |
| Emberflow proximity | Wooden blocks within 3 blocks of exposed emberflow are replaced by `charred_log` or avoided during validation |

Use current voxel shelter, exposure and chimney behavior from the [environment rules](voxel_world_environment_effects.md). A single block overhead does not prove that a room is enclosed. A solid working chimney vents through its internal channel. A generated interior never needs an invisible weather barrier.

---

## 19. Creative mode structure rules

These are design defaults where the corresponding Creative preset is supported. Use current world creation options to decide which presets a player can actually select.

| World Preset | Structure Default |
|---|---|
| `survival_terrain` | Enabled |
| `flat_builder` | Disabled |
| `island_builder` | Enabled unless player disables it |
| `cave_builder` | Underground/cave structures enabled; surface structures disabled |
| `sky_shelf` | Disabled unless floating structures are added |

Apply the current preset and permission rules in [Creative §12.6](voxel_creative_ruleset.md#126-save-as-structure). Preset defaults above concern natural generation. Local templates never enter that selection.

| Action | Rule |
| --- | --- |
| Save as Structure | Offline solo Creative only. Normalize and validate the selection. Strip live state and report omissions. |
| Preview | Resolve the exact turn, affected blocks, terrain work, links, supports and conflicts. Mutate nothing. |
| Place | Recheck current permissions, loaded bounds, occupancy and destination state. Commit one complete authorized edit or none. |
| Undo and redo | Restore the recorded terrain, blocks, links and affected state atomically. Refuse an unsafe reversal. Never reread the design to replay the action. |
| Modify a generated building | Apply normal voxel edits and persist their consequences. No automatic restamping or duplicate rewards. |

No admin or warning-only bypass is defined for template validation. Ordinary clipboard paste and the existing catalog hooks do not grant template authoring or world-generation rights.

---

## 20. Structure audio/VFX hooks

Generated structures should emit gameplay-neutral discovery and interaction events that presentation systems can subscribe to.

| Event ID | Trigger | Audio/VFX intent | Multiplayer rule |
|---|---|---|---|
| `structure_discovered` | Player first enters discovery radius or reveals marker. | Short discovery cue, optional map/wayflag sparkle. | Local to discovering player unless shared discovery is enabled. |
| `structure_chest_open` | Loot container opens for the first time. | Container open cue, dust motes, subtle glow from generated loot marker. | Host validates container state before final cue. |
| `structure_place_vfx` | One accepted manual placement in offline Creative. | One bounded confirmation at the selected site. | Local only. Silent during world generation and replay. |
| `structure_loot_empty` | Player opens already-looted container. | Soft empty/wood knock cue. | Uses authoritative opened-container state. |

These events should not regenerate loot, mutate blocks, or unlock progression by themselves. They are presentation hooks only.

---

## 21. Persistence rules

Use the [save schema, §15](voxel_save_versioning_schema.md#15-structure-save-schema) as the authority for records. Pin `terrainRevision`, `structureVersion`, `structureCatalogId` and `structureCatalogDigest` alongside the world generation inputs. Verify the exact compatible baseline before replay. An incompatible slot stays intact. Never assign a new template to an older structure on the strength of a similar name or position.

Store one accepted instance and reference it from all affected chunks. Preserve definition and template revisions, stable identity, placement, palette, variant, grade, terrain strategy and transformed marker bindings. Store additional choices that cannot be rederived. Assignments refer to `(instanceId, markerId)`. Reapply player changes, explicit absences, opened containers, station state, water changes, electrical links and resident state before exposing the world. A marker cannot overwrite a later player action.

A manually placed Creative design persists as ordinary blocks and state independent of the local file. Neither a local library nor a client-sent blueprint establishes a generated baseline. See the [network rules](voxel_multiplayer_networking_ruleset.md) for peers joining a changed site.

---

## 22. Worked cottage placement

Use a 9 × 9 lot for a test cottage with a designated bearing surface below its floor. Permit four quarter turns. Require a dry footprint, relief ≤ 3, cut ≤ 2 per column, fill ≤ 3 per column and three clear cells above the approach. For this fixture cap total grading at 20 cells. Test the supports and access route separately. These numbers exercise the planner and are not global defaults.

| Footprint columns | Support height before | Grade 65 work |
| ---: | ---: | --- |
| 9 | 64 | Add 9 supported foundation blocks |
| 63 | 65 | No change |
| 9 | 66 | Remove 9 permitted terrain blocks |

All 81 columns are accounted for. Relief is 2. Grade 65 needs 18 changes, with maximum cut and fill of 1 each. The lot passes this part of the test. Grades 64 and 66 each need 81 changes and exceed the budget. A spring beneath a required foundation, a blocked flue or an unusable route still disqualifies the placement.

For a square design with local door position `(4,1,8)` facing north, the first clockwise turn moves it to `(8,1,4)` facing east. Its outside approach at `(4,1,9)` moves to `(9,1,4)`. Reserve the latter beyond the footprint. If that landing crosses an unbridgeable cut, try a permitted orientation facing the path. A cliff with relief 4 fails before any grading.

---

## 23. Implementation and verification

The earlier `StructureService` selects procedural builders for ruins, underground rooms, cave shrines and bridge segments. Settlement plans use separate shell and furnishing routines. Existing region selection, basic spacing, loot and Creative hooks are useful inputs. They do not by themselves implement this revision.

| Gate | Required evidence for the new generation profile |
| --- | --- |
| Catalog | Reject invalid operations, exceeded bounds, duplicate keys, missing pairs, broken variants and unknown references. Round-trip every allowed turn, including rectangular designs and directional state. |
| Pilot | Exercise a cottage, workshop, Wickkeeper lodge and Copper Kettle Inn in every supported orientation. Verify walls, beds, entrances, stairs, flues, storage and service anchors after all passes. |
| Terrain | Run §22 and compare level, raised, terraced, stilt, embedded, span and impossible sites. Force a shared chunk edge, a cave void, protected water and a failed final route. Leave no abandoned writes. |
| Settlement | Meet required indoor capacity, public routes, reserved guest and story markers with population enabled and maintain valid geometry without it. Force a missing pane, late canopy and blocked bedside. |
| Determinism | Compare full blocks, grade, footprint, masks, marker identities, loot and paths for the same seed with varied chunk and worker order. Repeat after cold load and two-headset join. |
| Recovery | Mine a wall, empty a crate, move a fixture and breach a pool. Reload without refilling or rebuilding. Preserve an incompatible save untouched. |
| Creative | Round-trip a local house, reject unsafe edits, cancel preview, undo and redo a cross-chunk placement, delete its file and reload. No duplicated resources, rewards or bindings. |
| Device | Measure the old and proposed work on Quest 3 and 3S under [Addendum H](../../architecture/addenda/H-performance-visual-fidelity.md). Keep timings, rejection counts, memory and visual results with the tested build. |

Convert by family. Give each converted lot one writer. Disable its old shell, furnishing, overflow and repair passes together. Mixed pilots must reserve procedural and templated lots in the same plan. Continue using procedural terrain, roads, drainage, foundations and unconverted landmark builders only where they respect these reservations.
