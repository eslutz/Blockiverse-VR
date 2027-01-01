# Voxel Implementation Alignment Matrix

## Alpha 56 implementation status

| Area | Candidate status | Acceptance |
| --- | --- | --- |
| World creation, controls, inventory and travel | Implemented in the walkthrough branch | [Worn checks](../validation/quest-walkthrough.md) remain open. |
| Paths, Grove vegetation, lighting, weather and swimming | Implemented with Editor coverage | [Environment and streaming](../validation/environment.md) and [visual review](../validation/art-and-audio.md) remain device gates. |
| Fireplace, chimney, lanterns and fuel | Joined woodpile and shared particle effects implemented | Confirm smoke, light and frame delivery on Quest. |
| Frontier edits and starter grants | Host settlement and dedicated enrollment checks implemented | Repeat with [network peers](../validation/multiplayer.md) and a fresh world. |
| Residents and wildlife | Offline behavior and model updates implemented | [Physical checks](../validation/residents.md) remain open. Human voice reactions remain on hold. |
| Hybrid water and electricity | [Water](../architecture/addenda/L-hybrid-water.md) and [electricity](../architecture/addenda/M-electricity-automation.md) are design targets | Track individual delivery in GitHub. Existing water effects do not establish full addendum coverage. |
| Structure templates and settlement fit | [Addendum N](../architecture/addenda/N-structure-templates.md) is a design target. The baseline uses C# layout, shell and furnishing routines. | Validate [placement](rulesets/voxel_structure_generation_ruleset.md#23-implementation-and-verification), indoor lodging, story access, local Creative authoring, pinned saves and two-Quest recovery before claiming delivery. |

Record a release decision against the exact build using [release acceptance](../validation/release-acceptance.md). The table covers the candidate and does not certify the published Alpha.

## Canonical terminology

This document is not a second gameplay vocabulary. New UI, saves, registries, and gameplay data should use canonical IDs. Legacy names are listed only so old test fixtures, saved worlds, prefabs, or code paths can be migrated deliberately.

---

## 1. Canonical rule

```txt
canonical ruleset data wins
legacy names are migration inputs only
new saves must write canonical IDs
runtime registries should reject unknown legacy IDs unless a migration step is active
```

---

## 2. World preset mapping

| Legacy / Temporary Preset | Canonical Preset | Migration Rule |
|---|---|---|
| Flat creative validation world | `flat_builder` | Regenerate using canonical flat-builder rules or migrate blocks through the block mapping table. |
| Generated survival-lite validation world | `survival_terrain` | Regenerate using canonical terrain/biome/resource/vegetation/structure rules. |

Canonical presets:

```txt
survival_terrain
flat_builder
island_builder
cave_builder
sky_shelf
```

---

## 3. Block mapping

| Legacy / Temporary Block | Canonical Block ID | Notes |
|---|---|---|
| `Air` | `air` | Direct match. |
| `Meadow Turf` | `meadow_turf` | Direct match. |
| `Loam` | `loose_loam` | Direct soil migration. |
| `Slate` | `graystone` or `dark_slate` | Use `graystone` for generic stone; use `dark_slate` for deeper stone. |
| `Timber` | `branchwood_log` or `work_plank` | Natural trunk becomes `branchwood_log`; processed material becomes `work_plank`. |
| `Leafmass` | `leafmoss` | Preserve natural/persistent leaf state if available. |
| `Clearstone` | `lumen_quartz_cluster` or `clearpane_glass` | Natural crystal becomes `lumen_quartz_cluster`; crafted transparent block becomes `clearpane_glass`. |
| `Coalstone` | `embercoal_seam` | Natural resource node. |
| `Copperstone` | `rosycopper_bloom` | Natural resource node. |
| `Ironstone` | `rustcore_ore` | Natural resource node. |
| `Workbench` | `build_table` | Crafting station. |
| `Torchbud` | `glowwick` | Early light source. |
| `Storage Crate` | `storage_crate` | Container. |

---

## 4. Item/tool mapping

| Legacy / Temporary Item | Canonical Item or Tool | Notes |
|---|---|---|
| `Chipper` | Axe/Knife family | Use Axe behavior for wood and leaves; Knife behavior for cutting/resin workflows. |
| `Pick` | Pickaxe family | Use Pickaxe for stone, ores, and crystals. |
| `Mallet` | Mallet | Direct conceptual match. |
| `Recovery Wrap` | `field_bandage` | Healing/utility item. |
| `Coalstone` item | `embercoal` or `embercoal_seam` drop result | Convert held resources to `embercoal`; placed block nodes to `embercoal_seam`. |
| `Copperstone` item | `raw_rosycopper` or `rosycopper_bloom` drop result | Convert held resources to raw material; placed block nodes to resource node. |
| `Ironstone` item | `raw_rustcore` or `rustcore_ore` drop result | Convert held resources to raw material; placed block nodes to resource node. |

---

## 5. Behavior mapping

| Legacy Behavior | Canonical Replacement |
|---|---|
| Direct local block set in single-player | `BlockMutationRequest` validated through the same command path used by host authority. |
| Client directly mutates local chunk state | Client sends request; host validates and sends ordered delta. |
| Flat-only builder world | `flat_builder` preset with canonical block layers and world metadata. |
| Simplified harvest work units | Translate to canonical hardness/tool/tier values or implement as a UI progress adapter over canonical mine time. |
| Simplified resource blocks | Replace with canonical resource nodes and drop tables. |
| Single shared inventory assumptions | Use canonical player inventory, container inventory, and multiplayer ownership schemas. |

---

### Hybrid freshwater mapping · Addendum L

| Earlier interpretation | Target behavior |
| --- | --- |
| Every freshwater source is permanent | Treat inland freshwater as stored volume. Keep the generator's explicit ocean classification separate. |
| A flowing cell is a distance from a feed | Retain integer fill, including partial cells and explicit drained overrides. Remove the eight-block freshwater cutoff. |
| A bucket places a source | Transfer measured contents. Surplus remains in the same vessel. Capacity depends on difficulty. |
| One Creative water action | **Water** adds one block of finite volume. **Spring** installs a bore. |
| Drilling inferred from current elevation | Record the local top before the first cut. Validate the next cut and auger the third block. |

Use `freshwater` for the material, `freshwater_spring` for the bore feature
and `well_auger` for the reusable tool. Keep `empty_bucket` and
`freshwater_bucket` with actual contents on the vessel. The texture's
source tile does not identify a supply. Add no spring merely because an
old block looks like water.

Keep legacy conversion out of ordinary gameplay. Preserve the original,
use only a validated offline copy and refuse ambiguous conversions. See
[save rules](rulesets/voxel_save_versioning_schema.md) and
[networking rules](rulesets/voxel_multiplayer_networking_ruleset.md).

## 6. Migration checklist

```txt
Create canonical block/item/tool registries.
Add explicit legacy ID migration table in save migration layer.
Regenerate or migrate existing test worlds to canonical presets.
Update creative hotbar/catalog to use canonical IDs.
Update world generation to emit canonical terrain, resources, vegetation, and structures.
Update networking snapshots to include canonical world metadata and registry versions.
Update save/load validation to reject incompatible unmigrated worlds.
Update UI labels and mockups to use canonical names only.
Tag known-good state before and after migration using kg/... tags.
```

---

## 7. Assembly alignment (ratified)

The implementation's assembly layout is documented below. See the [architecture decisions](../architecture/decisions/).

| Concern | Canonical assembly | Notes |
|---|---|---|
| World generation (terrain, resources, vegetation, structures, weather) | `Blockiverse.WorldGen` | Consolidated — no separate Environment/Structures/Vegetation assemblies. |
| Gameplay systems (creative tools, vitals runtime, feedback/settings) | `Blockiverse.Gameplay` | Consolidated — no separate AudioVfx assembly. |
| Multiplayer netcode (survival sync, chunk authority, world persistence sync) | `Blockiverse.Networking` | **Extracted out of `Blockiverse.Gameplay` (A1).** Acyclic: depends on Core/Voxel/WorldGen/Survival/Persistence only. |
| Cross-cutting seams for UI decoupling | `Blockiverse.Core` | Dependency-free; hosts interface/event seams (A2). |

Networking snapshots and world metadata (matrix rows above) are emitted from
`Blockiverse.Networking` after the A1 extraction; no behavior changed in the move.

## Electricity and automation — Addendum M

Use canonical electrical IDs from [voxel_electricity_automation_ruleset.md](rulesets/voxel_electricity_automation_ruleset.md) when adopted. Do not treat provisional recipes or balance values as legacy mappings. Campfire fuel consumption and fuel UI are not part of the intended rules.
