# Voxel Creative Ruleset

Version: 1.0
Companion documents: `voxel_survival_ruleset.md`, `voxel_survival_menus.md`, `voxel_save_versioning_schema.md`, `voxel_multiplayer_networking_ruleset.md`, and `voxel_audio_vfx_ruleset.md`

The [player capability table](../player-capabilities.md)
and sections 0, 2 and 17–20 identify supported Quest behavior. Other design
examples describe possible extensions. They grant no additional permissions.
Creative and Survival share world, content and feedback registries.

**Hybrid freshwater · Addendum L.** Water and Spring in §15 are planned
palette actions. An earlier build's fluid placement rules cannot stand in for
these two distinct actions.

**Structure templates · [Addendum N](../../architecture/addenda/N-structure-templates.md).**
Section 12.6 describes proposed offline Creative tools. The current Quest
menu and permissions remain unchanged.

The Creative rules do not preserve temporary reduced worlds as a separate target. Builder worlds should use canonical presets such as `survival_terrain` and `flat_builder`. Existing working VR interaction behavior should be retained while the underlying world content migrates to the canonical rules.

---

## 0. Retained VR interaction requirements

These behaviors are implementation requirements for Creative mode because they are central to comfortable VR building:

| Area | Required behavior |
|---|---|
| Movement | Use local XR locomotion that never waits on network round trips: continuous movement, snap or continuous turn, height reset, and target-based teleport where enabled. |
| Block targeting | Use each tracked controller's own interaction ray for the target, highlight, preview and action. Trigger places or uses. Grip breaks. |
| UI safety | The active panel owns input. A wrist control consumes only the eligible ray. Releasing a press never edits through a control. |
| Reaching tools | Select the button on a turned wrist with the other hand or press Menu. Open Blocks, Tools or Menu. An armed tool owns the next eligible Trigger press. Menu cancels it. |
| Paths | In Creative Tools, select Dirt Path, Gravel Path, Stone Path or Remove Path. Aim at exposed terrain and pull the trigger. The edit changes only its upper surface and supports undo and redo. |
| Stairs | Choose Wooden Stairs or Cutstone Stairs in Crafted. Aim uphill to rotate by quarter turns. A vertical ray keeps the last facing. Continue uphill from the top or high end, downhill from the front riser or underside, or widen a flight from its side. Undo, redo and clipboard copies preserve the uphill direction. |
| Player collision | Check every occupied player capsule for placement, replay and region editing. |
| Multiplayer | Clients send edit commands to the host; only accepted host deltas apply final world changes. |
| Feedback | Play final block audio, haptics, and VFX only after an authoritative local edit or accepted host delta. |

---

## 1. Design goals

Creative mode is for building, testing, world editing, and exploration without resource pressure.

Core differences from Survival mode:

| System | Survival Mode | Creative Mode |
|---|---|---|
| Resources | Must be gathered, mined, refined, and crafted | Available instantly from catalog |
| Mining | Tool-dependent, tier-gated, durability-based | Instant or near-instant, no tool requirement |
| Crafting | Consumes ingredients and uses stations | Optional; all recipes unlocked and free |
| Inventory | Limited slots and stack sizes | Creative catalog |
| Player damage | Normal damage and survival costs | Disabled by default |
| Movement | Grounded exploration | Flight available on double jump |
| Progression | Material tier progression | All tiers available immediately |
| World editing | Single-block interaction | Optional area tools, copy, fill, replace, undo |

---

## 2. Mode flag and rule priority

Choose one mode for the entire world. A player accepts that mode on create,
load, join and resync. Until the player's mode and the authoritative world
agree, neither the Survival inventory nor the Creative catalog is available.
A player cannot opt into different permissions from another player.

---

## 3. Global Creative overrides

| Rule Area | Creative Override |
|---|---|
| Player health | Player cannot lose health from normal sources |
| Hunger/thirst/stamina | Disabled or locked at maximum |
| Fall damage | Disabled |
| Heat, cold, drowning, lightning damage | Disabled by default |
| Hostile damage | Disabled by default |
| Tool tier checks | Ignored |
| Tool durability loss | Disabled |
| Resource consumption | Disabled for catalog placement and crafting |
| Crafting station requirement | Disabled by default; stations remain usable for testing |
| Recipe unlocks | All recipes unlocked |
| Pickup restrictions | Optional; default is normal pickup allowed but unnecessary |
| Item despawn | Unchanged unless placed by Creative world-edit preview |
| Death | Disabled by default; void death still teleports to safe spawn |
| Build reach | Increased |
| Flight | Enabled |
| Inventory size | Creative catalog |

Suggested constants:

```ts
CREATIVE_BLOCK_REACH = 12.0;
CREATIVE_ENTITY_REACH = 8.0;
CREATIVE_BREAK_DELAY_TICKS = 0;
CREATIVE_PLACE_COOLDOWN_TICKS = 1;
CREATIVE_MAX_FILL_VOLUME = 32768;
CREATIVE_MAX_REPLACE_VOLUME = 32768;
CREATIVE_UNDO_HISTORY_LIMIT = 50;
```

---

## 4. Player ability rules

### 4.1 Movement

Creative players enter a new world on the ground. Double-tap jump to toggle flight.
A single-player Creative save stores flight with the player position. Continue
restores hover before releasing movement. The title and other worlds start with
fresh controls. Survival ignores any flight flag.

```ts
creative.canFly = true;
creative.flightEnabledDefault = false;
creative.flightSpeed = 0.10 blocksPerTick;
creative.sprintFlightSpeed = 0.22 blocksPerTick;
creative.verticalFlightSpeed = 0.12 blocksPerTick;
```

The [shared input rules](voxel_survival_menus.md#2-global-ui-input-rules) apply to both modes.
The turn hand's lower face button is Up and its upper button is Down.
Flight uses the same motion controls as swimming.

| Action | Rule |
|---|---|
| Up from the ground | Jump in Walk or Teleport. |
| Press Up while airborne | Start flight after 0.15 seconds in air, outside water. A held jump cannot trigger it. |
| Fly or land | The Tools command also starts or stops flight. |
| Move stick | Move horizontally, respecting the player's movement settings. |
| Hold Up or Down | Ascend or descend. Descending onto the ground ends flight. |
| Sprint | Increases vertical and horizontal speed. |
| Idle | Hover with collision enabled. |

Use the locomotion mediator and the live capsule for both directions.
Apply the selected comfort shading to vertical motion.

Vertical motion is queued through the same constrained body manipulator as every other locomotion
provider, which is what restores collision and makes flight respect the live capsule height.

Gravity is suppressed with the provider **lock**, not by writing the gravity flag: the gravity
provider re-asserts that flag on every comfort change, so a raw write is undone the next time the
player touches a setting. Every exit path must release the lock, or the player hangs motionless in
mid-air on dry land with nothing to explain why.

```ts
type CreativeMovementSettings = {
  flightEnabled: boolean;
  noclipEnabled: boolean;
  sprintFlightMultiplier: number;
};
```

With one controller, drive forward and backward with the selected stick.
Push sideways to turn and centre before changing functions. Click at centre
to summon the wrist interface. X and Y perform Up and Down on the left,
A and B on the right. Grip and Trigger remain available without a modifier.

### 4.2 Invulnerability

Creative players are invulnerable to normal gameplay damage.

```ts
function applyDamage(target, damage) {
  if (target.gameMode == "CREATIVE" && damage.type != "ADMIN_KILL") {
    return 0;
  }
  return damage.amount;
}
```

Damage types disabled by default:

```txt
fall
fire
emberflow
cold
starvation
thirst
drowning
lightning
creature_attack
suffocation
blast
poison
```

Void handling:

```ts
if player.y < WORLD_MIN_Y - 32 and player.gameMode == "CREATIVE":
    teleport player to nearest safe spawn or world spawn
```

---

## 5. Creative inventory model

Creative mode should use a catalog instead of relying only on the Survival inventory.

```ts
type CreativeCatalogEntry = {
  itemId: string;
  displayName: string;
  category: CreativeCatalogCategory;
  tags: string[];
  defaultCount: number;
  metadataPresets?: Record<string, unknown>[];
};

type CreativeCatalogCategory =
  | "terrain"
  | "stone"
  | "resource_nodes"
  | "plants"
  | "crafted_blocks"
  | "tools"
  | "materials"
  | "food"
  | "lighting"
  | "stations"
  | "containers"
  | "fluids"
  | "utility"
  | "world_edit";
```

### 5.1 Catalog categories

| Category | Contents |
|---|---|
| Terrain | Turf, soil, sand, gravel, clay, snow, ice |
| Stone | Graystone, Dark Slate, Warm Granite, Limestone, Basalt, Deepmantle |
| Resource Nodes | Ore nodes, crystal nodes, salt crusts, surface resource blocks |
| Plants | Trees, logs, leaves, reeds, berrybushes, crops, seeds |
| Crafted Blocks | Planks, cutstone, bricks, glass, doors, hatches |
| Tools | Every tool material and tool class |
| Materials | Raw ore, bars, crystals, fibers, fuel, food ingredients |
| Food | Berry Mash, Trail Rations, Flatbread, cooked items |
| Lighting | Glowwicks, Lantern Posts, Lanterns, Lumen Lanterns, Everlight Lanterns, Spark Flares |
| Stations | Build Table, Clay Kiln, Bellows Forge, Prep Board, Mend Bench, Campfire, Fireplace, Chimney |
| Containers | Reed Basket, Storage Crate, Deep Locker, Tool Rack, Pantry Jar |
| Fluids | Water, Spring, Brine bucket, optional Emberflow container if enabled |
| Utility | Wayflags, ladders, buckets, flasks, bandages |
| World Edit | Fill tool, replace tool, copy tool, region wand, delete tool |

### 5.2 Catalog item granting

On Quest select a catalog block to hold it. The ten most recent unique blocks
are saved per device. The initial palette gives a new player ten choices.
Select a recent block from the wrist or step through it with the move hand's
face buttons. The optional stack-grant model below describes other interfaces.

```ts
function grantCreativeItem(player, itemId, countMode) {
  let count = getCreativeGrantCount(itemId, countMode);
  let stack = createItemStack(itemId, count, defaultCreativeMetadata(itemId));
  placeOnCursorOrHotbar(player, stack);
}
```

Grant count rules:

| Item Type | Single Click | Shift Click | Middle Click / Pick Block |
|---|---:|---:|---:|
| Blocks | 99 | 999 virtual stack | 99 |
| Raw materials | 99 | 999 virtual stack | 99 |
| Food | 20 | 99 virtual stack | 20 |
| Tools | 1 | 1 | Copy selected tool metadata |
| Buckets/fluid items | 1 | 1 | 1 |
| Stations | 10 | 99 virtual stack | 10 |
| Filled containers | 1 | 1 | Copy exact contents if allowed |

A `virtual stack` behaves like a large stack in Creative mode but should not be transferable into Survival inventories unless converted or validated by admin rules.

### 5.3 Search and filters

Catalog search should match:

```txt
item ID
item display name
category
tags
description text
material tier
tool class
```

Examples:

| Search Text | Expected Matches |
|---|---|
| `stone` | Graystone, Cutstone Block, Niterstone Pocket, stone rubble |
| `light` | Glowwick, Lantern, Lumen Lantern, Everlight Lantern, Spark Flare, Lumen Crystal |
| `tier 5` | Ironroot tools, Deepmantle mining tools |
| `ore` | All raw ores and resource nodes |
| `farm` | Tiller, seeds, crops, tended soil |
| `water` | Water (finite), Spring (steady supply) |

---

### Mirror Pane in the block catalog

Place `mirror_pane` directly from the catalog. Use the
[same visible-face and performance rules as Survival](voxel_survival_ruleset.md#mirror-pane).
Removing it in Creative consumes no durability and creates no Survival loot.

## 6. Inventory behavior in Creative mode

Keep Survival inventory separate from the Creative catalog. Entering a
different world applies that world's saved player state. Creative selection
cannot transfer resources into a Survival world.

### 6.1 Stack rules

| Rule | Creative Behavior |
|---|---|
| Stack limits | Ignored for virtual stacks; normal for physical stacks |
| Durability metadata | Preserved when copied, ignored when used |
| Container contents | Do not copy inventories, ownership or unique identifiers |
| Locked slots | Still respected |
| Item pickup | Allowed, but catalog access makes it optional |
| Auto pickup | Can be disabled to avoid clutter |
| Dropping items | Allowed by default; can be disabled in multiplayer |

### 6.2 Creative item deletion

Creative inventory should include a delete slot.

```ts
if itemStack dropped on creativeDeleteSlot:
    destroy stack immediately
```

Optional shortcuts:

| Input | Action |
|---|---|
| Drop key over catalog stack | Do nothing |
| Drop key over inventory stack | Delete one item or stack, depending modifier |
| Shift + drop | Delete full stack |
| Drag over delete slot | Delete all dragged stacks |

---

## 7. Mining and breaking rules

Creative mining ignores the Survival mining formula.

```ts
function getMineTimeSeconds(block, tool, player) {
  if (player.gameMode == "CREATIVE") {
    if (block.tags.includes("unbreakable") && !player.canBreakProtectedBlocks) {
      return Infinity;
    }
    return CREATIVE_BREAK_DELAY_TICKS / 20;
  }
  return getSurvivalMineTimeSeconds(block, tool);
}
```

### 7.1 Break permissions

| Block | Default Creative Rule |
|---|---|
| Normal terrain blocks | Instant break |
| Crafted blocks | Instant break |
| Resource nodes | Instant break |
| Plants | Instant break |
| Fluids | Apply the fluid edit and displacement rules in §15. |
| Containers | Break allowed; contents behavior depends setting |
| Worldroot | Not breakable unless admin setting is enabled |
| Protected spawn blocks | Not breakable unless player has build permission |

### 7.2 Drop behavior

By default, Creative breaking should not spawn drops. This prevents item clutter.

```ts
if player.gameMode == "creative":
    if world.allowCreativeDrops:
        resolveDropsNormally()
    else:
        dropNothing()
```

Recommended setting:

```ts
allowCreativeDrops = false;
```

### 7.3 Tool durability

```ts
if player.gameMode == "creative":
    durabilityCost = 0
```

Tools can still be used for specialized actions such as tilling, carving, or testing, but they do not wear down.

---

## 8. Placement rules

Creative placement uses normal collision and block-placement rules unless explicitly overridden.

```ts
function canPlaceBlock(player, block, targetPosition) {
  if (!isInsideWorldBounds(targetPosition)) return false;
  if (isProtected(targetPosition) && !player.canBuildInProtectedAreas) return false;
  if (block.id == "worldroot" && !player.canPlaceProtectedBlocks) return false;
  if (player.gameMode == "CREATIVE") return creativePlacementCheck(block, targetPosition);
  return survivalPlacementCheck(player, block, targetPosition);
}
```

### 8.1 Placement consumption

```ts
if player.gameMode == "creative":
    do not decrement held stack
else:
    decrement held stack by 1
```

### 8.2 Support rules

| Block Type | Creative Placement Rule |
|---|---|
| Terrain blocks | Can be placed on any exposed face |
| Logs/planks/stone | Can be placed on any exposed face |
| Plants | Can ignore soil support if `freePlantPlacement` is enabled |
| Crops | Can be placed at any growth stage from catalog presets |
| Fluids | Select Water for one finite block or Spring for a continuing supply. Follow §15. |
| Light sources | Normal placement by default |
| Doors/hatches | Normal placement by default |
| Containers | Place empty unless copied from existing filled container |
| Resource nodes | Can be placed manually regardless of natural host block |

Recommended defaults:

```ts
freePlantPlacement = false;
allowManualResourceNodePlacement = true;
allowCreativeFluidPlacement = true;
allowCreativeEmberflowPlacement = false; // enable only for admins/debug
```

### 8.3 Replace placement

Ordinary replaceable blocks disappear without drops. For water, apply the displacement check in §15 before replacing anything.

Replaceable blocks:

```txt
air
snowpack layer
reedgrass
grass-like decoration
small plant
fluid, only if replaceFluidWithBlock is true and the edit satisfies §15
```

---

## 9. Crafting rules

Creative mode keeps recipes available for inspection and testing but does not require crafting for progression.

```ts
function canCraft(player, recipe) {
  if (player.gameMode == "CREATIVE") return true;
  return survivalCanCraft(player, recipe);
}

function craft(player, recipe) {
  if (player.gameMode == "CREATIVE") {
    return createOutputs(recipe.outputs);
  }
  return survivalCraft(player, recipe);
}
```

### 9.1 Station requirement

| Station Rule | Creative Default |
|---|---|
| Handcraft recipes | Always available |
| Build Table recipes | Always available from recipe book |
| Kiln recipes | Can be previewed instantly or run through station for testing |
| Forge recipes | Can be previewed instantly or run through station for testing |
| Prep Board recipes | Always available from recipe book |
| Mend Bench recipes | Optional; repair unnecessary because durability does not decrease |

Recommended implementation:

```ts
creativeCraftingMode = "FREE_RECIPE_BOOK";
```

Valid values:

| Value | Behavior |
|---|---|
| `FREE_RECIPE_BOOK` | All recipes craftable from inventory UI for free |
| `STATION_REQUIRED_FREE` | Station required, but ingredients are not consumed |
| `CATALOG_ONLY` | Crafting disabled; use catalog instead |
| `SURVIVAL_SIMULATION` | Crafting behaves like Survival for testing |

### 9.2 Recipe visibility

Creative recipe book should show every recipe and recipe source.

| Field | Purpose |
|---|---|
| Output item | What the recipe creates |
| Station | Where it is normally crafted |
| Ingredients | Survival cost reference |
| Craft time | Survival timing reference |
| Creative action | Spawn output instantly |

---

## 10. Tools in Creative mode

Tools are optional but useful for testing and specialized actions.

| Tool Class | Creative Use |
|---|---|
| Pickaxe | Break stone/ore instantly; optional area mining brush |
| Spade | Break soil/sand/snow instantly; optional terrain smoothing brush |
| Axe | Break logs instantly; optional tree-removal brush |
| Sickle | Harvest plants instantly; optional regrow/test action |
| Mallet | Move crafted blocks and containers; copy block metadata |
| Knife | Test resin/plant/drop interactions |
| Tiller | Convert soil and test crop rules without durability cost |

Creative tool rules:

```ts
tool.tier checks ignored
tool.durability unchanged
tool.speed ignored for breaking
special tool actions still run unless disabled
```

---

## 11. World generation in Creative mode

Creative mode can use the same world generation as Survival mode. Resource scarcity does not matter because items are available from the catalog, but natural generation should still exist so builders can start from a normal world.

### 11.1 World presets

| Preset | ID | Description |
|---|---|---|
| Survival Terrain | `survival_terrain` | Uses the normal terrain, biome, cave, fluid, and resource placement rules |
| Flat Builder | `flat_builder` | Flat terrain at a selected height with no caves by default |
| Island Builder | `island_builder` | One large island surrounded by water or brine |
| Cave Builder | `cave_builder` | Exposed cavern world for underground construction |
| Sky Shelf | `sky_shelf` | Floating terrain shelves and empty space |

### 11.2 Flat Builder preset

```ts
flatBuilder = {
  height: 96,
  surfaceBlock: "meadow_turf",
  subsoilBlock: "loose_loam",
  subsoilDepth: 3,
  baseBlock: "graystone",
  baseDepth: 16,
  generateCaves: false,
  generateResources: false,
  generateFluids: false,
  generateVegetation: false
}
```

Column rules:

```ts
for y = 0..3:
    place worldroot
for y = 4..79:
    place graystone
for y = 80..95:
    place loose_loam
at y = 96:
    place meadow_turf
above y = 96:
    place air
```

## 12. World editing actions

Creative region actions are offline only. The generic examples below are subject
to §15. Reject a region operation that would bypass a water displacement check,
duplicate a spring or silently erase stored water.

```ts
type RegionSelection = {
  start: Vec3i;
  end: Vec3i;
  volume: number;
};
```

### 12.1 Region limits

| Action | Default Max Volume | Notes |
|---|---:|---|
| Fill | 32,768 blocks | Place one block type into a region |
| Replace | 32,768 blocks | Replace matching block types only |
| Delete | 32,768 blocks | Replace region with air |
| Copy | 65,536 blocks | Store block IDs and metadata |
| Paste | 65,536 blocks | Place copied region at target origin |
| Undo | 50 actions | Per-player history |
| Redo | 50 actions | Cleared after new edit |

### 12.2 Fill action

```ts
function creativeFill(player, region, blockId) {
  require player.canUseWorldEditActions;
  require region.volume <= CREATIVE_MAX_FILL_VOLUME;

  let undo = captureRegion(region);
  for pos in region.positions:
      if canPlaceBlock(player, blockId, pos):
          setBlock(pos, blockId)
  pushUndo(player, undo);
}
```

### 12.3 Replace action

```ts
function creativeReplace(player, region, fromBlockId, toBlockId) {
  require player.canUseWorldEditActions;
  require region.volume <= CREATIVE_MAX_REPLACE_VOLUME;

  let undo = captureRegion(region);
  for pos in region.positions:
      if getBlock(pos).id == fromBlockId:
          setBlock(pos, toBlockId)
  pushUndo(player, undo);
}
```

### 12.4 Copy and paste

A clipboard holds a temporary region for direct edits. Pasting it never
registers a structure or creates gameplay markers. Clipboard options apply
only to this operation. A reusable design goes through §12.6 separately.

```ts
type ClipboardRegion = {
  size: Vec3i;
  originOffset: Vec3i;
  blocks: SerializedBlock[];
};
```

Paste rule:

```ts
paste position = targeted block position + clicked face normal
```

Default paste behavior:

| Setting | Default |
|---|---|
| Paste air blocks | False |
| Paste fluids | False. Exclude water fill, bores, caps and excavation records from clipboard data. |
| Paste containers with contents | Never. Copy the empty shell only, even with special Pick permissions. |
| Rotate clipboard region | Optional, 90-degree increments |
| Mirror clipboard region | Optional for the clipboard only |

### 12.5 Undo/redo

```ts
type UndoRecord = {
  actionId: string;
  playerId: string;
  timestamp: number;
  beforeBlocks: SerializedBlock[];
  afterBlocks: SerializedBlock[];
};
```

Undo rule:

```ts
undo restores beforeBlocks, including metadata, only after the expected-state check in §15
redo restores afterBlocks, including metadata, under the same check
```

### 12.6 Save as Structure

This proposed workflow lets a builder design a house in Flat Builder,
test it on a slope in Survival Terrain and revise it without editing code.
Both worlds must be offline solo Creative. Follow the same
[placement and validation rules](voxel_structure_generation_ruleset.md)
as the world generator. Generated lots stay in the core. Each capture or
manual placement, including supports, clearance and access, must fit in
one fully loaded simulation domain. Never span the core and frontier.

**Capture and annotate**

1. Choose **Tools → Select region → Save as Structure**. Include the entire
   building, including overhangs and both halves of linked blocks. Show the
   bounds and flag any clipped assembly. Normalize the minimum corner to
   local `(0,0,0)`. The source world stays untouched.
2. Mark the footprint, ground reference, permitted foundation and terrain
   adjustments, approach and required clearance. Default unselected space
   and captured air to `KEEP` within the bounds. Use `CLEAR` deliberately
   for rooms and openings. A clearance check alone never authorizes a cut.
3. Add named anchors using a role and a stable local slot, such as
   `door.public.01`, `bed.resident.01`, `bed.guest.owen` or `work.baker`.
   Attach each to the intended feature and show its approach. Keep names
   stable across revisions. No marker assigns an actual resident.
4. Validate the design and every allowed quarter turn. Reject duplicate
   slots, dangling markers and incomplete assemblies. Rotate coordinates,
   facings, stairs, doors, bed pairs, internal links, markers and clearance
   together. Version 1 excludes mirroring. Identify the failed cell, facing
   or anchor and allow correction before saving.

| Cell | Meaning |
| --- | --- |
| `KEEP` | Leave the existing cell untouched. Reject an obstruction where clearance is required. |
| `CLEAR` | Require air here. Preview and authorize any removal explicitly. |
| `PLACE` | Write the approved block and its allowed design properties after validating the destination. |

**What the library stores**

Save a versioned, data-only `.bvstructure` v1 file under a local name that
cannot replace an official catalog entry. Allow catalog keys, approved
design properties, local geometry, constraints and validated markers.
Apply the same size, format and catalog checks on load. Reject unknown
operations, scripts, external references and invalid or oversized data.

Strip player and world identifiers, ownership, inventories, stored resources,
loot, quest and resident state, live fluids, bores, caps and excavation history.
Show omissions before saving. A pool retains its basin. A boiler starts empty.
Keep only valid internal wiring relationships expressed in local coordinates
or slots. Allocate fresh object identities and remap those links at placement.
Never link back to a source device or copy its water, power or materials.
Saving grants no world-generation eligibility. Version 1 has no automatic
sync, server upload, public sharing or distribution to other players.

**Preview, place and reverse**

Choose **Tools → Structures**, select a design and choose **Preview**.
Aim and rotate to compare sites without changing the world. Show the
final footprint, cut and fill, supports, entrance route, clearance conflicts
and affected cell count before **Place**. Either controller can confirm.
Menu or loss of focus cancels. Reject unsupported terrain, damaged room
enclosures, inaccessible required anchors and unsafe edits. Never move a
bed outdoors to make a house fit. For example, highlight an exposed bed
and the unmarked wall gap that exposes it, then let the author repair the room.

Recheck offline Creative access, bounds, loaded cells, occupancy, protection
and the expected state of every affected cell at confirmation. Apply §12.1
copy and paste limits to capture and placement respectively, including
terrain work in the edit budget. Refuse changes to live fluid or bore state and
any edit whose dependent effects cannot be reversed safely. Apply the whole
plan once as ordinary editable blocks. Manual placement cannot activate
settlement, loot, quest or water markers. The built result survives a
library rename, revision or deletion.

Record one undo action for the accepted result, including terrain, block
state and remapped links. Undo and redo use the recorded change independent
of the library. Check the entire affected set first, including resource
stores and links. If someone filled the new boiler, for example, refuse
the undo. Stale or failed operations leave both world and history unchanged.
Never replay offline placements or their history in LAN or server play.

---

## 13. Pick block and metadata copy

Creative should support a pick-block action.

```ts
function pickBlock(player, targetedBlock) {
  if player.gameMode != "CREATIVE": return;
  if targetedBlock.isSpringBore: return selectCatalogEntry("freshwater_spring");
  if targetedBlock.isFreshwater: return selectCatalogEntry("freshwater");
  let stack = createItemStack(targetedBlock.itemId, getDefaultCreativeCount(targetedBlock.itemId));

  if player.input.copyMetadata:
      stack.metadata = targetedBlock.metadata;

  placeStackInSelectedHotbarSlot(player, stack);
}
```

Metadata copy examples:

| Block | Copied Metadata |
|---|---|
| Crop | Growth stage, hydration state |
| Doorleaf | Facing direction, open/closed state |
| Storage Crate | Contents only if permission allows |
| Lantern | Catalog and mounted lanterns follow natural daylight and darkness without spending fuel. A frozen clock still allows changes to weather and shelter to affect them. |
| Lumen Lantern | Permanent fixed installation |
| Everlight Lantern | Unlimited placement and handheld use in Creative. No Survival reward credit. |
| Fireplace | Each Creative placement starts fully charged and burns without spending fuel. Stack Chimney blocks directly above it to vent smoke. |
| Freshwater or bore | Select Water or Spring. Do not copy live volume, cap state, origin or bore identity. |
| Brine | Existing fluid level and source state |
| Sign/label block, if added | Text only if permission allows |

---

## 14. Containers in Creative mode

Creative players can create, fill, copy, and delete containers.

| Action | Rule |
|---|---|
| Place container from catalog | Places empty container |
| Pick empty container | Gives empty container item |
| Pick filled container | Requires `canCopyContainerContents` |
| Break container | Deletes block and contents by default if Creative drops are disabled |
| Use container | Opens normal container UI |
| Fill container | Optional action to populate with selected catalog item |
| Clear container | Optional action to remove all contents |

The content permission applies only to an explicit Pick of a single container. Log that use in multiplayer. Region paste and Save as Structure always use empty containers, even when the player has this permission.

```ts
if container.hasContents and player.copyMode == "WITH_CONTENTS":
    require player.canCopyContainerContents
```

---

## 15. Fluid rules in Creative mode

Use the shared finite freshwater simulation from Addendum L and the
[Survival water rules](voxel_survival_ruleset.md#54-water-and-fluids).
Offer both palette entries in Flat Builder and Survival Terrain. Disabling
generated fluids in Flat Builder leaves deliberate placement available.

| Palette entry | Default | One accepted placement |
|---|---|---|
| **Water** | Allowed | Add exactly one full block of finite water (`Q` units). Reject the placement if the target cannot accept the whole amount. |
| **Spring** | Allowed | Place one steady bore at the chosen location and elevation. No auger or excavation depth is required. |
| Brine bucket | Allowed | Keep the existing brine source rules. |
| Emberflow | Admin/debug only | Keep the existing heat, flow and contact rules. |

Use the existing `freshwater` material for Water. The `freshwater_spring`
palette action places a bore feature with its own state. Do not allocate
a second kind of water block.

**Water** can settle in a pond, spread thinly or drain over an edge. The
catalog stays available for another placement. Supply from the first placement
ends after the stored amount drains. A bucket’s difficulty-based capacity never
changes this amount.

**Spring** uses the same per-bore supply, blockage and cap behavior as Survival.
Edge-adjacent bores at the same height add supply independently. A second
placement on the same bore cannot double it. Capping pauses one bore. Removing
a Spring ends that supply. Either action leaves previously released water free
to settle. A narrow outlet can restrict discharge even when both bores are open.

**Protect the volume.** Use the normal authority, reach, bounds, collision and
permission checks for every edit. A solid can replace water only if the full
displaced volume has a valid destination. Otherwise refuse the edit. Treat a
deliberate Creative deletion of water as an explicit removal of the selected
amount. Show the affected quantity before accepting it. Selecting Water never
copies a reservoir or creates a hidden source. Keep the tagged ocean boundary
separate from these actions. A real bucket transfer follows Survival §9.7.

**Replay only safe edits.** Before undo or redo, compare the expected block,
water fill and bore state for the complete affected set. Reject stale actions,
including a Water placement whose fill has since moved. Never restore an old
pool by copying a stale region or rewind downstream simulation when removing
a Spring. Record the change once, after acceptance. A refused edit changes
neither history nor the world.

Keep the existing 4,096 fluid-update ceiling as a starting work budget per
tick. Carry excess work forward. Never truncate a spill or discard volume
to meet the budget. Check a high waterfall twice in the same terrain, once
with Water and once with Spring. Only the Spring sustains it.

---

## 16. Farming and growth testing

Creative mode can accelerate or bypass farming.

| Action | Creative Rule |
|---|---|
| Place seed | Allowed without consuming seed |
| Place mature crop | Available from catalog as metadata preset |
| Use growth action | Advances crop by one stage |
| Use regress action | Decreases crop by one stage |
| Tiller action | Converts eligible soil without durability cost |
| Hydration checks | Still run unless disabled for testing |
| Crop drops | Disabled by default when Creative-breaking crops |

Crop metadata presets:

```ts
cropPresets = [
  { label: "Stage 0", metadata: { growthStage: 0 } },
  { label: "Half-grown", metadata: { growthStage: 2 } },
  { label: "Mature", metadata: { growthStage: "max" } }
]
```

---

## 17. World transitions

Accept the world mode as part of restoring the authoritative snapshot.
Revoke Creative flight, catalog, environment and editing access on entering
Survival. No in-world conversion or player-specific override is supported.

---

## 18. Multiplayer permissions

Every Creative player can select blocks, fly and submit individual block
edits. The host validates each request, including undo and redo. Only the
headset host can change Creative time and weather online. Region tools are
offline only. A dedicated guest receives no administrative controls.

---

## 19. Creative menu changes

| Entry | Result |
|---|---|
| Wrist or Menu → Blocks | Select a category or search across categories. A press cannot transfer to a different block when the page changes. |
| Blocks → Fluids | Show Water as one finite block and Spring as a steady supply. Distinguish open, obstructed and capped bores. |
| Tools → Pick | Trigger on an eligible block to hold that type. |
| Tools → Select region | Choose the first and opposite corner with either hand. Show the current corner and the resulting bounds. |
| Fill and Replace | Use the selected block. Identify both materials before confirming replacement. |
| Copy and Paste | Keep a local clipboard. Preview destination bounds and reject collisions or unavailable cells. |
| Spawn | Choose tree or ruin and point to the destination. Validate the complete change before applying it. |
| Save as Structure and Structures | Planned for offline solo Creative under §12.6. Validate the selected design, preview the complete site and confirm a single reversible edit. |
| Undo and Redo | Use one ordered history of individual blocks and regions. Clear redo on a new edit. |
| Menu while targeting | Cancel the operation and its previews without editing the world. |

Keep region editing offline. Respect host permissions for network actions.
Wait for host acceptance before changing shared blocks or advancing replay
history. Verify the expected original block and state to avoid overwriting another
player's change. Protect occupied cells on direct edits, region operations
and undo. A failed edit leaves the history available for another attempt.
The wider catalog, builder roles and permission models elsewhere in this
specification describe additional capabilities and do not add controls to Quest.

---

## 20. Save data rules

The [world manifest](voxel_save_versioning_schema.md) carries the mode and preset.
Save finite fill, drained cells, bore positions and caps independently of the
catalog. Require a compatible water revision before opening or joining a world.
Preserve transferable block state in regions. Clipboard operations exclude
inventory contents, ownership and unique identities. Undo and redo compare
both the block ID and state before changing a cell.

---

## 21. Implementation override table

| Function | Survival Behavior | Creative Override |
|---|---|---|
| `canHarvestBlock` | Checks tool class and tier | True unless block is protected/unbreakable |
| `getMineTimeSeconds` | Uses hardness, tool class, tier, speed | Returns 0 or configured creative break delay |
| `resolveBlockDrops` | Rolls drop table | Returns empty unless Creative drops enabled |
| `consumePlacedBlock` | Decrements held stack | Does nothing for Creative stacks |
| `consumeCraftingIngredients` | Removes recipe inputs | Does nothing |
| `applyToolDurabilityCost` | Reduces durability | Does nothing |
| `applyPlayerDamage` | Applies damage | Returns 0 for normal damage |
| `canFly` | False unless ability/item grants it | True by default |
| `getRecipeVisibility` | Shows unlocked recipes | Shows all recipes |
| `pickupItem` | Merge into available inventory slots | Optional; can behave normally or delete clutter |

---

## 22. Example Creative mode config

```json
{
  "mode": "CREATIVE",
  "inventory": {
    "useCreativeCatalog": true,
    "keepSurvivalInventorySeparate": true,
    "allowVirtualStacks": true,
    "autoPickupWorldItems": false
  },
  "player": {
    "invulnerable": true,
    "canFly": true,
    "noclipEnabled": false,
    "blockReach": 12.0,
    "entityReach": 8.0
  },
  "blocks": {
    "instantBreak": true,
    "creativeBreakDelayTicks": 0,
    "allowCreativeDrops": false,
    "allowProtectedBlockEditing": false
  },
  "crafting": {
    "mode": "FREE_RECIPE_BOOK",
    "consumeIngredients": false,
    "allRecipesUnlocked": true
  },
  "fluids": {
    "allowFreshwaterPlacement": true,
    "allowSpringPlacement": true,
    "allowBrinePlacement": true,
    "allowEmberflowPlacement": false,
    "maxFluidUpdatesPerTick": 4096
  },
  "worldEdit": {
    "enabled": true,
    "maxFillVolume": 32768,
    "maxReplaceVolume": 32768,
    "maxCopyVolume": 65536,
    "undoHistoryLimit": 50
  }
}
```

---

## 23. Minimal Creative implementation checklist

Required for a first usable Creative mode:

```txt
Game mode flag
Creative player ability flags
Creative catalog UI data source
Catalog item granting
Instant block breaking
No block drops by default
No placement consumption
No tool durability loss
All recipe unlocks
Free crafting or catalog-only crafting
Flight controls
Creative inventory delete slot
Survival/Creative inventory separation
Save/load support for mode state
```

Recommended second pass:

```txt
Pick block
Catalog search
Metadata presets
Region selection
Fill/replace/delete actions
Copy/paste
Undo/redo
Creative world presets
Permission-gated multiplayer Creative roles
Water and Spring placement, cap, displacement and undo safeguards
Container copy permissions
```

## Electricity and automation — Addendum M

Expose electrical components in the palette. Use the same power, water, coverage and trip rules as Survival. Copy/paste creates fresh identities and empty resource stores, remaps only links internal to the copied selection and never preserves external links. Undo/redo validates current state and rejects stale reversals that duplicate consumed water or materials. Creative Water can fill an empty one-block tank; partial top-ups use measured bucket transfers.
