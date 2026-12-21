# Voxel Survival/Crafting Game Menu Specification

This document defines the game menus, screen-to-screen flows, menu actions, UI state rules, and implementation-ready menu behavior for the voxel survival/crafting game.

In Comfort → Controls & view, **Survival mining** selects **Swing** (default) or
**Trigger**. Save this per player across worlds. Only Trigger shows **Toggle to Mine**.
Preserve that preference when switching back to Swing. Show a strike prompt for Swing,
a duration for Trigger and percentage progress for either method. Creative is unchanged.

This document includes target features and early wireframes. For the current Quest
build the Field Journal requirements below take precedence over those examples.

---

## 1. UI Design Principles

- Menus should be navigable by keyboard, mouse, controller, and touch.
- Every menu element should map to one explicit action ID.
- Game simulation pauses in full-screen menus unless the screen is explicitly marked `simulationContinues = true`.
- Inventory, crafting, and station screens should be usable without leaving the game world.
- On Quest, routed game menus, modals, and the gameplay HUD are direct world-space surfaces, and **were migrated to UI Toolkit in #344**. Every uGUI menu panel has been deleted; screens are `UIDocument` + `Collider` with `PanelSettings.renderMode = WorldSpace`, driven by XR Interaction Toolkit's native world-space UI Toolkit path. Controller rays stay on the normal main-camera render path either way. Composition layers are retained **only** for the startup splash. See [ADR 0006](../adr/0006-quest-openxr-rendering-and-asset-policy.md) (Amendment 2026-08-13, which reversed the earlier shared-Quad menu model after on-headset failures) and [ADR 0010](../adr/0010-ui-toolkit-runtime-ui.md) (which makes UI Toolkit the runtime UI framework). Menus must not add their own `CompositionLayer`, `TexturesExtension`, `InteractableUIMirror`, hidden `CanvasCamera`, RenderTexture compositor, or custom pointer projection.
- The active Unity XR interaction ray draws a tapered white 18 cm guide and a white dot at the actual hit. The guide length does not limit reach. Keep teleport arcs independent. Menus and resident targets show the pointer even when the optional Survival world beam is off.
- In the default HUD, vitals sit immediately left of the belt and the clock sits below the upper edge. Preserve custom panel poses.
- Quest pointer ownership follows the player's active tool hand, which is initialized from the user's dominant-hand preference when available and remains controlled by the in-game Comfort setting.
- Menu screens should use a consistent layout model:
  - Header area
  - Main content area
  - Detail/preview panel
  - Footer actions/help bar
- Confirmation dialogs should be used for destructive actions, including deleting worlds, dropping all items, overwriting saves, resetting settings, or quitting without saving.

---

### 1.1 Field Journal on Quest

- In Comfort, select **Light** (parchment and evergreen) or **Dark** (warm brown and
  amber). Save that choice across sessions. The world clock never switches themes.
  Use the same palette, Zilla Slab headings, Barlow text and rounded slots on every
  route, including title, settings, inventory, crafting, storage and pause.
- Keep ten hotbar positions centred on the original strip. Fit the compact health and
  stamina panel entirely to its left. Align the day, time and biome panel with the left
  edge of health. Match that inset at the rightmost edge of the recipe paper. Rotate
  around its top right so the visible margin survives different ingredient counts.
  Scale the panels and offsets together with the user's UI scale.
- A slot shows the name of its current item while pointed at or focused. Clear it on
  exit, loss of focus, page change and close. The active slot keeps a distinct border.
  Selecting or holding an item must never create a permanent caption.
- Preserve native XR rays and world interaction. Only active controls receive input.
  The clock, status and pin have no colliders. A progress meter cannot accept input.
- With two controllers, the support grip opens Screens. Turning the tracked
  support wrist toward the player shows shortcuts to the four destinations.
  The shortcuts and their collider disappear on tracking loss or when the player
  enables **Use One Controller**. The chosen hand then owns the ray and item.
  Grip with B or Y opens Screens. Grip with a
  stick click pauses or goes back. Grip with horizontal stick movement turns, and
  vertical movement cycles hotbar slots. Return the stick to centre between steps.
  Grip with A or X toggles editing. Releasing a modifier during a turn cannot start
  movement or a teleport.
- In Teleport mode, hold the stick forward to aim and release to land.
  The ground ring follows a valid destination across chunk boundaries. It
  shows the space needed by the player’s collision capsule. A vertical face
  or an overhang with too little headroom is invalid. The arc can pass through
  grass and stop on water. An interrupted selection must not move the player.

## 2. Global UI Input Rules

### 2.1 Common Inputs

| Input | Action ID | Result |
|---|---|---|
| `Esc` / Menu button | `ui.back_or_pause` | Goes back one screen; opens Pause Menu from gameplay |
| `Enter` / Confirm | `ui.confirm` | Activates selected element |
| `Backspace` / Cancel | `ui.cancel` | Cancels modal or returns to previous screen |
| Arrow keys / D-pad | `ui.navigate` | Moves focus between elements |
| Mouse click / Tap | `ui.pointer_select` | Selects or activates element |
| Mouse hover / Focus | `ui.focus_changed` | Updates detail panel |
| Number keys `1–0` | `hotbar.select_slot` | Selects hotbar slot |
| Shift-click | `inventory.quick_transfer` | Transfers stack to opposite inventory area |
| Right-click | `inventory.split_stack_or_alt_use` | Splits stack in UI; alternate use in world |
| Ctrl-click | `inventory.transfer_all_matching` | Transfers all stacks with matching `itemId` |

### 2.2 Modal Priority

If a modal is open, all input goes to the modal first.

```ts
if (ui.modalStack.length > 0) {
    routeInputTo(ui.modalStack.top());
} else {
    routeInputTo(ui.activeScreen);
}
```

### 2.3 Screen Stack Rules

Use a stack-based UI router.

```ts
type ScreenRoute = {
  screenId: string;
  params?: Record<string, unknown>;
  pauseGame: boolean;
  allowWorldInput: boolean;
};

pushScreen(route);
popScreen();
replaceScreen(route);
clearToRoot(screenId);
```

Recommended behavior:

| Screen Type | Stack Behavior |
|---|---|
| Main Menu screens | Replace current screen |
| Pause Menu submenus | Push onto stack |
| Inventory/Crafting tabs | Same screen, change active tab |
| Station menus | Push screen over gameplay |
| Confirmation dialogs | Push modal, not full screen |
| Death screen | Replace gameplay menu state |

---

## 3. Complete Menu List

| Screen Name | Screen ID | Opened From | Pauses Game? | Purpose |
|---|---|---|---|---|
| Boot Screen | `boot` | App launch | Yes | Shows logo/loading status |
| Title Menu | `title_menu` | Boot, Return to Title | Yes | Main entry point |
| New World Menu | `new_world` | Title Menu | Yes | Configure and create world |
| Load World Menu | `load_world` | Title Menu | Yes | Select existing save |
| World Details Menu | `world_details` | Load World | Yes | Load, rename, duplicate, delete selected world |
| Settings Menu | `settings` | Title, Pause | Yes | Comfort, audio/feedback, and controls |
| Controls Menu | `controls` | Settings | Yes | View canonical controller mapping (no remapping) |
| Gameplay HUD | `gameplay_hud` | World loaded | No | Health/status, hotbar, crosshair, prompts |
| Pause Menu | `pause_menu` | Gameplay | Yes | Resume, settings, save, quit |
| Inventory Menu | `inventory` | Gameplay | Yes by default | Player inventory, equipment, quick crafting |
| Crafting Menu | `crafting` | Inventory, Build Table | Yes | Recipe browsing and crafting |
| Container Menu | `container` | Interacting with container block | Yes | Move items between player and container |
| Campfire Menu | `campfire` | Interacting with campfire | No or Yes | Fuel/cook/output slots |
| Clay Kiln Menu | `clay_kiln` | Interacting with Clay Kiln | Yes | Smelting with fuel |
| Bellows Forge Menu | `bellows_forge` | Interacting with Bellows Forge | Yes | Alloying, advanced smelting, advanced tools |
| Prep Board Menu | `prep_board` | Interacting with Prep Board | Yes | Food and utility recipes |
| Mend Bench Menu | `mend_bench` | Interacting with Mend Bench | Yes | Repair damaged tools |
| Map / Wayflag Menu | `map` | Keybind or Wayflag interaction | Yes | View discovered areas and markers |
| LAN Multiplayer Menu | `lan_multiplayer` | Title | Yes | Host, join, or stop a LAN co-op session |
| Death Screen | `death_screen` | Player death | Yes | Respawn or return to title |
| Confirmation Dialog | `confirm_dialog` | Any risky action | Inherits parent | Confirm/cancel destructive actions |
| Item Details Popover | `item_details` | Inventory hover/focus | Inherits parent | Stats, description, actions |
| Recipe Pin Overlay | `recipe_pin_overlay` | Crafting menu, Campfire, Prep Board | No | Shows the one pinned recipe's materials on the HUD (§6.10a) |

---

## 4. High-Level Menu Flow Diagram

```mermaid
flowchart TD
    Boot[Boot Screen] --> Title[Title Menu]

    Title --> NewWorld[New World Menu]
    Title --> LoadWorld[Load World Menu]
    Title --> SettingsTitle[Settings Menu]
    Title --> LanMenu[LAN Multiplayer Menu]
    Title --> QuitConfirm[Confirm Quit Dialog]

    NewWorld --> WorldGen[Generating World]
    WorldGen --> HUD[Gameplay HUD]

    LoadWorld --> WorldDetails[World Details Menu]
    WorldDetails --> HUD
    WorldDetails --> DeleteConfirm[Confirm Delete Dialog]
    DeleteConfirm --> LoadWorld

    HUD --> Pause[Pause Menu]
    Pause --> HUD
    Pause --> SettingsPause[Settings Menu]
    Pause --> SaveGame[Save Game Action]
    Pause --> ReturnTitleConfirm[Confirm Return to Title]
    ReturnTitleConfirm --> Title

    HUD --> Inventory[Inventory Menu]
    Inventory --> Crafting[Crafting Menu]
    Inventory --> ItemDetails[Item Details Popover]
    Crafting --> RecipePin[Recipe Pin Overlay]
    RecipePin --> HUD

    HUD --> Container[Container Menu]
    HUD --> Campfire[Campfire Menu]
    HUD --> Kiln[Clay Kiln Menu]
    HUD --> Forge[Bellows Forge Menu]
    HUD --> Prep[Prep Board Menu]
    HUD --> Mend[Mend Bench Menu]
    HUD --> Map[Map / Wayflag Menu]

    Campfire --> HUD
    Kiln --> HUD
    Forge --> HUD
    Prep --> HUD
    Mend --> HUD
    Container --> HUD
    Map --> HUD
    LanMenu --> HUD
    LanMenu --> Title

    HUD --> Death[Death Screen]
    Death --> HUD
    Death --> Title
```

---

## 5. Screen Flow Table

| From Screen | User Action | Condition | To Screen / Result |
|---|---|---|---|
| `boot` | Loading complete | Assets and save index loaded | `title_menu` |
| `title_menu` | Continue | At least one valid save exists | Load most recent world, then `gameplay_hud` |
| `title_menu` | New World | Always | `new_world` |
| `title_menu` | Load World | At least one save exists | `load_world` |
| `title_menu` | Settings | Always | `settings` |
| `title_menu` | Multiplayer | Always | `lan_multiplayer` |
| `title_menu` | Quit | Desktop/platform supports quit | `confirm_dialog` then exit app |
| `new_world` | Create | Valid name and settings | Generate world, save metadata, then `gameplay_hud` |
| `new_world` | Back | Always | `title_menu` |
| `load_world` | Select world | Save exists | `world_details` |
| `load_world` | Back | Always | `title_menu` |
| `world_details` | Play | Save valid | Load world, then `gameplay_hud` |
| `world_details` | Rename | Save not locked | Inline rename field |
| `world_details` | Duplicate | Enough storage | Duplicate save, refresh list |
| `world_details` | Delete | Always | `confirm_dialog`; on confirm delete save |
| `gameplay_hud` | Pause input | Always | `pause_menu` |
| `gameplay_hud` | Inventory input | Player alive | `inventory` |
| `gameplay_hud` | Interact with station | Targeted station block | Matching station menu |
| `gameplay_hud` | Interact with container | Targeted container block | `container` |
| `gameplay_hud` | Map input | Player has map or wayflag discovered | `map` |
| `pause_menu` | Resume | Always | Pop to `gameplay_hud` |
| `pause_menu` | Save Game | World allows saving | Save world, stay on `pause_menu` |
| `pause_menu` | Settings | Always | `settings` |
| `pause_menu` | Return to Title | Unsaved changes | `confirm_dialog`; on confirm `title_menu` |
| `pause_menu` | Quit Game | Unsaved changes | `confirm_dialog`; on confirm exit app |
| `inventory` | Open Crafting tab | Always | Same screen with `activeTab = crafting` or `crafting` |
| `inventory` | Close | Always | `gameplay_hud` |
| `crafting` | Craft recipe | Ingredients available | Consume inputs, add outputs |
| `crafting` | Pin recipe | Always | Pin this recipe to the HUD tracker, replacing whatever was pinned; pinning the pinned recipe clears it |
| `container` | Close | Always | Save container state, return to HUD |
| `clay_kiln` | Start smelt | Valid input and fuel | Begin station job |
| `bellows_forge` | Start forge | Valid input and fuel | Begin station job |
| `mend_bench` | Repair | Tool and material valid | Increase durability, consume material |
| `death_screen` | Respawn | Valid spawn exists | Restore player at spawn, then HUD |
| `death_screen` | Return to Title | Always | `title_menu` |
| `lan_multiplayer` | Host LAN Session | Valid local world and no active session | Start host, remain on `lan_multiplayer` |
| `lan_multiplayer` | Join LAN Session | Address valid and no active session | Start client, remain on `lan_multiplayer` until connected |
| `lan_multiplayer` | Stop Session | Active host/client session | Shutdown session; host saves before stopping |
| `lan_multiplayer` | Close | Always | Previous screen |

---

## 6. Screen Specifications and Mockups

### 6.1 Boot Screen

**Purpose:** Load assets, registries, settings, save index, and user profile.

**State fields:**

```ts
type BootScreenState = {
  loadStep: "assets" | "registries" | "settings" | "saves" | "done";
  progress01: number;
  errorMessage?: string;
};
```

**Mockup:**

```txt
+--------------------------------------------------+
|                                                  |
|                  VOXEL SURVIVAL                 |
|                                                  |
|                 [ loading... 72% ]              |
|                                                  |
|            Loading item and block data           |
|                                                  |
+--------------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Loading progress | `boot.update_progress` | Updates progress bar as systems load |
| Retry button | `boot.retry_after_error` | Restarts failed load step |
| Continue after error | `boot.continue_safe_mode` | Starts game with defaults where possible |

---

### 6.2 Title Menu

**Purpose:** Entry point for starting, loading, configuring, or quitting the game.

**Mockup:**

```txt
+--------------------------------------------------+
|                  VOXEL SURVIVAL                 |
|        Build, delve, craft, endure.              |
|                                                  |
|                 [ Continue ]                     |
|                 [ New World ]                    |
|                 [ Load World ]                   |
|                 [ LAN Multiplayer ]              |
|                 [ Settings ]                     |
|                 [ Quit ]                         |
|                                                  |
|  v0.1.0-alpha                         Profile: P1|
+--------------------------------------------------+
```

**Actions:**

| Element | Action ID | Enabled When | Logic |
|---|---|---|---|
| Continue | `title.continue_latest_save` | Latest save exists | Loads most recently played world |
| New World | `title.open_new_world` | Always | Opens `new_world` |
| Load World | `title.open_load_world` | Any save exists | Opens `load_world` |
| Multiplayer | `title.open_lan_multiplayer` | Always | Opens `lan_multiplayer` |
| Settings | `title.open_settings` | Always | Opens `settings` with `returnTo = title_menu` |
| Quit | `title.quit_requested` | Platform allows app quit | Opens quit confirmation dialog |

---

### 6.3 New World Menu

**Purpose:** Configure a new generated world.

**Default values:**

```ts
worldName = "New World";
seed = randomUInt64().toString();
gameMode = "survival";
difficulty = "normal";
worldSize = "small";
worldPreset = "survival_terrain";
startingBiomePreference = "balanced";
textureSet = "enhanced";
```

**Mockup:**

```txt
+------------------------------------------------------------+
| New World                                                  |
+--------------------------+---------------------------------+
| World Name              | New World                       |
| Seed                    | 918273645                       |
| Game Mode               | < Survival >                    |
| Difficulty              | < Normal >                      |
| World Preset            | < Survival Terrain >            |
| Starting Biome          | < Balanced >                    |
| Texture Set             | < Enhanced >                    |
+--------------------------+---------------------------------+
| [ Create World ]                         [ Back ]          |
+------------------------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| World Name field | `new_world.set_name` | Updates pending world name; validates non-empty and unique display name |
| Seed field | `new_world.set_seed` | Accepts text or number; hashes text seeds into numeric seed |
| Game Mode selector | `new_world.cycle_game_mode` | Cycles `survival`, `creative` |
| Difficulty selector | `new_world.cycle_difficulty` | Cycles `easy`, `normal`, `hard` |
| World Preset selector | `new_world.cycle_world_preset` | Cycles `survival_terrain`, `flat_builder`; advanced presets may unlock later |
| Starting Biome selector | `new_world.cycle_starting_biome` | Changes spawn-biome preference |
| Texture Set selector | `new_world.cycle_texture_set` | Cycles the four **built-in** sets `enhanced`, `ai_simplified`, `ai`, `original`; the selection is saved with the world and restored on load. User-supplied packs are chosen in Settings → Textures (§Textures Settings), not here |
| Create World | `new_world.create` | Validates settings, creates save, starts generation |

There is no world size to choose. Every new world generates a 384 × 384 core around spawn, holding
the village, Reedwater Landing and the roads between them, and the land beyond it streams in as
players explore, up to 8,192 blocks from the core's centre ([ADR 0013](../adr/0013-streamed-worlds.md)).
| Back | `new_world.back` | Returns to Title Menu |

Experimental rules are deferred until optional rules systems exist; they are not part of the current New World menu or save schema.

### Textures Settings (`settings_textures`)

Reachable from the Settings hub (`settings.open_textures`), which is itself reachable from **both** the title menu and the pause menu — so a texture can be chosen before playing or changed mid-session.

| Element | Action ID | Behaviour |
|---|---|---|
| Built-in list | `settings_textures.select` | Grove (default) and Enhanced |
| Installed packs list | `settings_textures.select` | One row per installed pack: display name, plus a byline of author · version · tile size · attribution |
| Empty state | — | Shown when no packs are installed |
| Refresh | — | Rescans the pack directory, so a pack sideloaded while the game is running appears without a restart |
| Close | `settings_textures.close` | Returns to the Settings hub |

Selecting a row does two things: it stores the choice as the player's **local preference** (used by new worlds and by multiplayer joins), and it applies it to the world currently loaded — live, with no reload and no chunk re-mesh. The applied token is what the next save writes.

If a world names a pack that is not installed, the world loads normally with the default textures and a **status toast** (Refused severity) names the missing pack. It is a toast rather than an error dialog because nothing failed: the world is fully playable and the fallback is cosmetic. **The save keeps the original selection**, so reinstalling the pack restores it.

Packs are never shared between players — see [voxel_texture_pack_format.md §8](voxel_texture_pack_format.md).

**Create world logic:**

```ts
function createWorld(config) {
  assert(config.name.trim().length > 0);
  const seed = hashSeed(config.seed);
  const saveId = createSaveRecord(config.name, seed, config);
  generateSpawnRegion(saveId, seed, radiusChunks = 6);
  setActiveWorld(saveId);
  replaceScreen({ screenId: "gameplay_hud", pauseGame: false, allowWorldInput: true });
}
```

---

### 6.4 Load World Menu

**Purpose:** Browse saved worlds.

**Mockup:**

```txt
+----------------------------------------------------------------+
| Load World                                                     |
+-------------------------------+--------------------------------+
| > Meadow Home                 | Name: Meadow Home              |
|   Day 18 - Normal - Survival  | Seed: 918273645                |
|                               | Last Played: 2026-06-06        |
|   Salt Flats Test             | Progression: Bronze            |
|   Day 4 - Easy - Survival     | Biome: Meadow                  |
|                               |                                |
|   Deep Cave Run               | [ Load ] [ Details ]           |
|   Day 33 - Hard - Survival    |                                |
+-------------------------------+--------------------------------+
| [ Back ]                                                       |
+----------------------------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| World list item | `load_world.select_save` | Updates selected save and preview panel |
| Load | `load_world.load` | Loads selected save if compatible |
| Details | `load_world.open_details` | Opens `world_details` for selected save |
| Back | `load_world.back` | Returns to Title Menu |

Deleting, renaming, and duplicating saves are handled from the World Details menu. Sort and search controls are deferred until the save list needs more than the current paged selector.

---

### 6.5 World Details Menu

**Purpose:** Show save metadata and management actions for the save selected on the Load World
menu (opened with its Details button).

**Mockup:**

```txt
+------------------------------------------------------------+
| World Details                                              |
+------------------------------------------------------------+
| Mode: Survival              Difficulty: Normal             |
| Day: 18                     Seed: 918273645                |
| Created: 2026-06-02         Last Played: 2026-06-06        |
|                                                            |
| Name                                                       |
| [ Meadow Home                                          ]   |
|                                                            |
| [ Play ] [ Rename ] [ Duplicate ]                          |
| [ Delete ] [ Back ]                                        |
+------------------------------------------------------------+
```

The name field uses the system keyboard; Rename applies its text. Renaming and duplicating
uniquify clashing names (" (2)", " (3)", …); deleting opens the shared confirmation dialog.

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Details (on Load World) | `load_world.open_details` | Opens this screen for the selected save |
| Play | `world_details.play` | Loads the shown save |
| Rename | `world_details.rename` | Renames the save to the name field's text |
| Duplicate | `world_details.duplicate` | Copies the save folder under a unique name |
| Delete | `world_details.delete_requested` | Opens the confirmation dialog, then deletes |
| Back | `world_details.back` | Returns to Load World Menu |

---

### 6.6 Gameplay HUD

**Purpose:** In-world overlay for survival, hotbar, crosshair, tool state, and contextual prompts.

**Quest layout** (the bottom row is one horizontal band)

```txt
[Day 18   14:32   Meadow]                       [Pinned recipe]
                                                  Glass   1/1
                                                  Tin     0/1

[Health  ███████░]   [1] [2] [3] [4] [5] [6] [7] [8] [9] [10]
[Stamina ██████░░]
```

**HUD elements:**

| Element | Action / Update ID | Logic |
|---|---|---|
| Crosshair | `hud.target_update` | Raycasts target block/entity each frame |
| Target prompt | `hud.show_context_prompt` | Shows block name, usable action, tool warning, mine time |
| Hotbar | `hotbar.render` | Shows 10 quick slots and selected slot |
| Status bars | `hud.status_update` | Displays health, stamina, hunger/thirst/temperature if enabled |
| Recipe pin | `hud.recipe_pin_update` | Shows the pinned recipe's requirements as have/needed (§6.10a) |
| Damage indicators | `hud.damage_feedback` | Shows directional hit/heat/fall feedback |
| Pickup feed | `hud.pickup_feed` | Shows recently collected item stacks |

**Gameplay inputs that open menus:**

| Input | Action ID | Target Screen |
|---|---|---|
| Inventory key | `gameplay.open_inventory` | `inventory` |
| Pause/Menu key | `gameplay.open_pause` | `pause_menu` |
| Interact with container | `gameplay.open_container` | `container` |
| Interact with station | `gameplay.open_station` | Station-specific screen |
| Map key | `gameplay.open_map` | `map` |

---

### 6.7 Pause Menu

**Purpose:** Suspend gameplay and expose save/settings/quit actions.

**Mockup:**

```txt
+--------------------------------------+
| Paused                               |
+--------------------------------------+
| [ Resume ]                           |
| [ Save Game ]                        |
| [ Settings ]                         |
| [ Controls ]                         |
| [ Return to Title ]                  |
| [ Quit Game ]                        |
+--------------------------------------+
| World: Meadow Home       Unsaved: 03m|
+--------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Resume | `pause.resume` | Closes Pause Menu and resumes simulation |
| Save Game | `pause.save_game` | Serializes world/player state; shows result toast |
| Settings | `pause.open_settings` | Opens Settings Menu, return target is Pause Menu |
| Controls | `pause.open_controls` | Opens Controls Menu |
| Return to Title | `pause.return_to_title_requested` | Confirms if unsaved changes exist; unloads world |
| Quit Game | `pause.quit_requested` | Confirms if unsaved changes exist; exits app |

**System interruptions**

When Android pauses the app, an OpenXR session loses input focus or the wearer
leaves, stop local control. Hide the hands, equipped item and both controller
rays. Cancel pending teleports, including a release already accepted by the
locomotion provider. If the gameplay HUD was open, show Pause. Keep an open
menu or text field in place so the player can finish it.

In a solo world, the pause route stops the world clock and gameplay simulation.
A host or guest pauses only local actions. The shared clock and connection
continue. A player coming back must release the active controls before the
game accepts a fresh press. One-controller mode requires only the active hand.
Resume the world explicitly from Pause. A loading transition keeps its own
movement lock.

---

### 6.8 Inventory Menu

On Quest the backpack has 34 slots in pages of ten. The ten hotbar destinations stay
visible. Select a backpack stack, select a hotbar destination and press **Swap**.
**Hold** closes the menu and equips the selected stack. **Use** consumes one eligible
item. **Drop One** releases one unit with its original properties. A pending transfer
cannot be submitted twice. UI and in-world uses go through the same inventory model.
For a tool with wear, the inventory preview reports remaining and maximum
durability. A stackable item shows its count. Using a Clean Water Flask to
drink or till dry soil leaves a Water Flask in the slot that held the full one.

**Extended equipment concept for future versions**

```txt
+--------------------------------------------------------------------+
| Inventory                                                [X Close] |
+-----------------------------+--------------------------------------+
| Equipment                   | Character                            |
| Head:   [      ]            | Health: 80/100                       |
| Body:   [      ]            | Stamina: 65/100                      |
| Charm:  [      ]            | Tool Tier: Flint                     |
| Satchel:[Reed Basket]       |                                      |
+-----------------------------+--------------------------------------+
| Backpack                                                           |
| [Loam 64] [Fiber 22] [Flint 8] [Coal 4] [Clay 12] [      ]         |
| [Log 18 ] [Pole 16 ] [Food 3 ] [      ] [      ] [      ]          |
| [      ] [      ] [      ] [      ] [      ] [      ]              |
|                                                                    |
| Hotbar                                                             |
| [1 Pickaxe] [2 Spade] [3 Axe] [4 Glowwick] [5 Food] ...          |
+-----------------------------+--------------------------------------+
| Quick Craft                 | Details                              |
| > Work Plank x6             | Branchwood Log                       |
|   Stout Pole x4             | Common tree trunk.                   |
|   Fiber Cord x2             | Actions: Use / Split / Drop          |
+--------------------------------------------------------------------+
```

**Slot actions:**

| Element | Action ID | Logic |
|---|---|---|
| Item slot click | `inventory.pickup_or_place_stack` | Picks up stack, places held stack, swaps, or merges |
| Right-click slot | `inventory.split_or_place_one` | Splits stack or places one item from cursor stack |
| Shift-click slot | `inventory.quick_transfer` | Moves stack to preferred destination |
| Ctrl-click slot | `inventory.transfer_all_matching` | Moves all stacks with same item ID |
| Drag over slots | `inventory.distribute_stack` | Evenly distributes held stack across target slots |
| Drop button | `inventory.drop_selected` | Drops selected item or held cursor stack into world |
| Drop all | `inventory.drop_all_selected` | Requires confirmation for full stack or locked item |
| Lock slot | `inventory.toggle_slot_lock` | Prevents crafting from consuming that slot |
| Sort backpack | `inventory.sort_backpack` | Sorts by category, tier, name, stack fullness |
| Quick stack | `inventory.quick_stack_to_nearby_containers` | Moves matching items to open/nearby containers |
| Use/equip | `inventory.use_or_equip_selected` | Equips gear, consumes food, places block if allowed |
| Inspect | `inventory.inspect_selected` | Opens `item_details` popover |
| Close | `inventory.close` | Returns to Gameplay HUD |

**Quick transfer destinations:**

```ts
if sourceArea === "hotbar" or "backpack":
    if targetContainerOpen: destination = targetContainer
    else if itemIsEquipment: destination = equipmentSlot
    else destination = firstCompatibleInventorySlot

if sourceArea === "container":
    destination = playerInventory
```

---

### 6.9 Item Details Popover

**Purpose:** Show item description, stats, compatible recipes, and available actions.

**Mockup:**

```txt
+------------------------------------------+
| Knapped Flint Pickaxe                     |
| Tool Class: Pickaxe                       |
| Tier: 2 - Flint                          |
| Durability: 64 / 90                      |
| Speed: 1.5                               |
|                                          |
| Used for stone, ore, and crystal.        |
|                                          |
| [ Equip ] [ Repair Info ] [ Drop ]       |
+------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Equip | `item_details.equip` | Moves item to appropriate slot or hotbar |
| Use | `item_details.use` | Applies item use action if available |
| Repair Info | `item_details.show_repair_info` | Shows needed repair material and station |
| Recipes Using This | `item_details.show_related_recipes` | Filters crafting menu to recipes using selected item |
| Drop | `item_details.drop` | Drops selected stack after confirmation if needed |
| Close | `item_details.close` | Closes popover |

---

### 6.10 Crafting Menu

**Purpose:** Browse recipes, check requirements, craft items, and pin recipes.

**Mockup:**

```txt
+------------------------------------------------------------------------+
| Crafting: Build Table                                        [X Close] |
+----------------------+-----------------------------+-------------------+
| Categories           | Recipes                     | Recipe Details    |
| > Basics             | > Glowwick x4               | Glowwick x4       |
|   Blocks             |   Campfire x1               | Placeable light   |
|   Tools              |   Storage Crate x1          |                   |
|   Stations           |   Clay Kiln x1              | Requires:         |
|   Food               |   Reed Basket x1            | ✓ Stout Pole x1   |
|   Utility            |                             | ✓ Embercoal x1    |
|                      |                             | ✓ Fiber Cord x1   |
+----------------------+-----------------------------+-------------------+
| [ Craft 1 ] [ Craft 5 ] [ Craft Max ] [ Pin Recipe ] [ Back ]          |
+------------------------------------------------------------------------+
```

**Recipe visibility rules:**

```ts
recipe.visible =
  recipe.station === activeStation &&
  recipe.unlocked === true &&
  recipe.matchesSearch(searchText) &&
  recipe.category === selectedCategory;
```

**Craftability states:**

| State | UI Treatment | Logic |
|---|---|---|
| Craftable | Normal text, enabled craft buttons | Player has all ingredients |
| Missing ingredients | Dimmed recipe, disabled craft buttons | Ingredient count insufficient |
| Wrong station | Hidden or labeled with station requirement | `recipe.station !== activeStation` |
| Locked | Hidden by default | Unlock condition not met |

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Category tab | `crafting.select_category` | Filters recipes |
| Recipe row | `crafting.select_recipe` | Updates recipe detail panel |
| Search field | `crafting.search` | Filters recipe list by name, tag, ingredient |
| Craft 1 | `crafting.craft_one` | Crafts selected recipe once |
| Craft 5 | `crafting.craft_five` | Crafts selected recipe up to 5 times |
| Craft Max | `crafting.craft_max` | Crafts as many as inventory allows |
| Pin Recipe | `crafting.toggle_pin_recipe` | Toggles the single pinned slot (§6.10a): pins this recipe, replacing any previous pin, or clears the slot if this recipe is already pinned |
| Show Missing Only | `crafting.toggle_missing_filter` | Shows needed items for selected recipe |
| Back | `crafting.back` | Returns to previous screen |

**Craft action logic:**

Crafting is **host-authoritative**. The client never consumes ingredients or grants outputs
locally — it submits a request and mirrors the authoritative result. The client-side
craftability check below is a UI affordance only (to disable buttons and show a reason); it is
not the decision, and the host re-validates everything.

```ts
function craft(recipeId, countRequested) {
  const recipe = getRecipe(recipeId);

  // Local pre-check: drives button state and the toast only.
  if (getMaxCraftableCount(playerInventory, recipe) <= 0)
    return showToast("Missing ingredients");

  // Host resolves: validates station + ingredients, consumes, grants output,
  // and broadcasts the inventory snapshot the client then mirrors.
  submitCraftRequest(recipe.outputItemId, activeStation, countRequested);
}
```

Implemented as `MultiplayerSurvivalSync.TrySubmitCraft(outputItemId, availableStation, out
requestSentToHost)`, called from `CraftingScreenController`. Note the shipped command takes **no
count** — see the multi-craft note below.

> **Multi-craft is a command-layer change, not a button.** `Craft 5` and `Craft Max` require
> adding a count to the host-authoritative craft command and to its validation, so that the host
> resolves an N-craft atomically. Adding client-side repetition instead would issue N independent
> requests and can partially succeed, leaving the UI and the authoritative inventory disagreeing.

---

### 6.10a Recipe Pin Overlay

**Purpose:** Keep one recipe's material requirements visible on the HUD while the player is out
gathering, so they can see what they still need without reopening a crafting screen.

**Screen id:** `recipe_pin_overlay`. Does not pause. It is a HUD element, not a focusable screen:
it never takes input and never appears in the modal stack.

#### One slot, not a list

**Exactly one recipe can be pinned at a time.** Pinning a second replaces the first; there is no
list, no cap, no ordering, and no eviction rule to specify.

This resolves a set of contradictions that had accumulated across the document. `crafting.toggle_pin_recipe`
described "adds/removes", while the campfire and prep-board pin actions had no removal verb at
all — with a single slot, "pin" from any source is unambiguous and the missing removal verb stops
mattering, because pinning something else is the removal. The §3 table's singular "tracked recipe
materials" and the §6.6 HUD row's plural "requirements" are reconciled in favour of the singular.

The Crafting menu and the timed station page both toggle this same recipe slot. The
station page uses the active recipe or its available output. Pinning the current
recipe again clears it. Selecting a different recipe replaces the previous pin.
Show the required station when a recipe cannot be made by hand. The Campfire and Prep
Board concepts below use that same slot if added as separate screens.

#### State and lifetime

| Property | Value | Reason |
|---|---|---|
| Authority | **Client-local** | A pin changes no world state, so host authority buys nothing. This is the same carve-out player vitals already have, and it keeps pinning off the survival command channel entirely. |
| Persistence | **Session-only** | Not written to the save. Avoids touching the player save for a HUD convenience. |
| On successful craft or collection | **Auto-unpin** | Only the matching result clears the pin. |
| On world unload | Cleared | Session state does not survive leaving the world. |

Auto-unpin fires only when the **pinned** recipe is successfully crafted. Crafting anything else
leaves the pin alone.

#### Contents

For the pinned recipe, the overlay shows the output name and each ingredient as
`have / needed`, with insufficient ingredients visually distinguished. It does not show craft
buttons — it is a tracker, not a control surface.

Requirement counts are recomputed whenever inventory changes, using the same craftability logic
the Crafting Menu already uses. There is no second source of truth for "can I make this".

#### Actions

| Element | Action ID | Logic |
|---|---|---|
| (none) | `hud.recipe_pin_update` | Emitted when the pinned recipe or the player's inventory changes; refreshes the overlay |

The overlay accepts no pointer input. Refresh it when the pin or the inventory changes.

#### Not the item pin

The item-details action list previously offered a `Pin` verb on an inventory **item**. That is
removed. It was a near-duplicate of this feature — the recipe pin already shows materials — with
its own HUD cost and no action id of its own, which is what marked it as a leftover.

---

### 6.11 Container Menu

**Purpose:** Move items between player inventory and a container.

The Quest page shows twelve storage positions at a time with previous and next page
controls. The ten hotbar slots let the player change the held stack. **Deposit Held**
stores it. Selecting an occupied storage slot withdraws that stack. Reject a transfer
when it cannot fit. Close when its block disappears or the player walks out of reach.

**Extended container concept for future versions**

```txt
+--------------------------------------------------------------------+
| Storage Crate                                           [X Close]  |
+--------------------------------+-----------------------------------+
| Crate                          | Player Backpack                   |
| [Stone 64] [Loam 48] [Coal 12] | [Fiber 22] [Flint 8] [Clay 12]    |
| [Copper 9] [Tin 3] [      ]    | [Log 18] [Pole 16] [Food 3]       |
| [      ] [      ] [      ]     | [      ] [      ] [      ]        |
+--------------------------------+-----------------------------------+
| Hotbar                                                             |
| [1 Pickaxe] [2 Spade] [3 Axe] [4 Glowwick] [5 Food] ...          |
+--------------------------------------------------------------------+
| [ Sort Crate ] [ Quick Stack ] [ Take All ] [ Rename ] [ Close ]   |
+--------------------------------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Container slot | `container.slot_interact` | Same pickup/place/swap rules as player inventory |
| Player slot | `container.player_slot_interact` | Same as inventory slot rules |
| Sort Crate | `container.sort` | Sorts only container contents |
| Quick Stack | `container.quick_stack` | Moves matching player items into container partial stacks |
| Take All | `container.take_all` | Moves all container items to player inventory; overflow remains |
| Rename | `container.rename` | Updates display name if container supports naming |
| Close | `container.close` | Persists container inventory and returns to HUD |

---

### 6.12 Campfire Menu

**Purpose:** Manage simple cooking, boiling, and fuel.

**Mockup:**

```txt
+------------------------------------------------------------+
| Campfire                                          [X Close] |
+------------------------------------------------------------+
| Fuel       [ Embercoal x1 ]      Burn: █████░░░  42s       |
| Cook Input [ Grain Bundle x2 ]   Cook: ███░░░░░  4s        |
| Output     [ Flatbread x1 ]                                |
|                                                            |
| Valid Recipes:                                             |
| > Grain Bundle x2 -> Flatbread x1                          |
|   Berry Cluster x3 -> Berry Mash x1                        |
|   Freshwater Bucket x1 -> Clean Water Flask x3             |
+------------------------------------------------------------+
| [ Add Fuel ] [ Take Output ] [ Pin Recipe ] [ Close ]      |
+------------------------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Fuel slot | `campfire.set_fuel` | Accepts items with fuel value |
| Cook input slot | `campfire.set_input` | Accepts valid cook recipe input |
| Output slot | `campfire.take_output` | Moves completed output to player inventory |
| Add Fuel | `campfire.quick_add_fuel` | Moves best available fuel from inventory |
| Pin Recipe | `campfire.pin_recipe` | Pins the selected campfire recipe to the HUD, replacing any previous pin (§6.10a). Pin-only: clear it from the Crafting Menu or by pinning something else |
| Close | `campfire.close` | Returns to HUD; campfire continues while chunk is active |

**Station tick logic:**

```ts
if fuelRemainingSeconds <= 0 and fuelSlot.hasFuel():
    consumeOneFuelItem();
    fuelRemainingSeconds += getFuelValue(fuelItem);

if fuelRemainingSeconds > 0 and inputMatchesRecipe():
    fuelRemainingSeconds -= deltaTime;
    craftProgress += deltaTime;

if craftProgress >= recipe.time:
    consumeRecipeInput();
    addToOutputSlot(recipe.output);
    craftProgress = 0;
```

---

### 6.13 Clay Kiln Menu

A Clay Kiln has **two** input slots, one fuel slot and one output. The second input
supports recipes such as Clearpane Glass plus a Paletin Bar for a Mirror Pane.

| Action | Result |
|---|---|
| Select a hotbar slot | Change the held item without closing the station. |
| Add Input or Add Fuel | Deposit one held item in the appropriate section. |
| Point at an input and press the trigger | Withdraw that exact stack, preserving contents and durability. |
| Take Input or Take Fuel | Withdraw the available stack into the player inventory if it fits. |
| Collect | Take the finished output. |
| Pin or Unpin | Change the single passive HUD recipe. |
| Close | Leave the station running in the world. |

The host owns elapsed ticks. Show the remaining time and a read-only progress bar.
Leaving the area or losing the station ends the active view.

---

### 6.14 Bellows Forge Menu

**Purpose:** Alloy metals, smelt iron and advanced ores, and create advanced tool components.

**Mockup:**

```txt
+----------------------------------------------------------------+
| Bellows Forge                                        [X Close] |
+----------------------------------------------------------------+
| Input A [ Rosycopper Bar x3 ]                                  |
| Input B [ Paletin Bar x1    ]       Heat: ██████░░  Hot         |
| Input C [                  ]       Fuel: Embercoal x2           |
| Output  [ Bronze Bar x4    ]       Progress: ████░░░ 9s/16s    |
|                                                                |
| Selected Recipe: Bronze Bar x4                                 |
| Requires: Rosycopper Bar x3, Paletin Bar x1                    |
+----------------------------------------------------------------+
| [ Add Fuel ] [ Start ] [ Take Output ] [ Recipes ] [ Close ]   |
+----------------------------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Input A/B/C slots | `forge.set_input_slot` | Accepts valid forge ingredients |
| Fuel slot | `forge.set_fuel` | Accepts fuel item; forge burns fuel at `2×` speed |
| Start | `forge.start_recipe` | Locks matching recipe while processing |
| Take Output | `forge.take_output` | Moves completed output to player inventory |
| Recipes | `forge.open_recipe_list` | Opens recipe list filtered to forge recipes |
| Auto-fill | `forge.autofill_recipe` | Moves required inputs from player inventory if available |
| Close | `forge.close` | Saves station state and returns to HUD |

**Forge recipe selection logic:**

```ts
const matchingRecipes = recipes.filter(r =>
  r.station === "bellows_forge" &&
  inputsMatchIgnoringOrder(forge.inputSlots, r.inputs)
);

selectedRecipe = matchingRecipes[0] ?? null;
```

---

### 6.15 Prep Board Menu

**Purpose:** Craft food, bandages, and small utility items.

**Mockup:**

```txt
+------------------------------------------------------------+
| Prep Board                                       [X Close] |
+-----------------------+------------------------------------+
| Recipes               | Details                            |
| > Trail Ration x2     | Grain Bundle x2                    |
|   Berry Mash x1       | Berry Cluster x2                   |
|   Field Bandage x2    | Brightsalt x1                      |
|                       |                                    |
|                       | Output: Trail Ration x2            |
+-----------------------+------------------------------------+
| [ Craft 1 ] [ Craft Max ] [ Pin Recipe ] [ Close ]         |
+------------------------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Recipe row | `prep_board.select_recipe` | Selects recipe and updates detail panel |
| Craft 1 | `prep_board.craft_one` | Crafts once if ingredients exist |
| Craft Max | `prep_board.craft_max` | Crafts until ingredients or inventory space run out |
| Pin Recipe | `prep_board.pin_recipe` | Pins the selected recipe to the HUD, replacing any previous pin (§6.10a). Pin-only, as with the campfire |
| Close | `prep_board.close` | Returns to HUD |

---

### 6.16 Mend Bench Menu

**Purpose:** Repair damaged tools using matching materials.

**Mockup:**

```txt
+------------------------------------------------------------+
| Mend Bench                                       [X Close] |
+------------------------------------------------------------+
| Tool Slot      [ Knapped Flint Pickaxe 64/90 ]              |
| Material Slot  [ Flint Shard x1             ]              |
|                                                            |
| Repair Preview:                                            |
| Durability: 64/90 -> 87/90                                 |
| Cost: Flint Shard x1                                       |
| Prior Repairs: 1                                           |
|                                                            |
| [ Repair ] [ Auto-Fill Material ] [ Close ]                |
+------------------------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Tool slot | `mend.set_tool` | Accepts damaged tools only |
| Material slot | `mend.set_material` | Accepts matching repair ingredient |
| Repair | `mend.repair` | Applies repair formula and consumes material |
| Auto-fill Material | `mend.autofill_material` | Finds matching repair item in inventory |
| Close | `mend.close` | Returns to HUD |

**Repair validation:**

```ts
canRepair =
  toolSlot.item?.category === "tool" &&
  toolSlot.item.durability < toolSlot.item.maxDurability &&
  materialSlot.item?.itemId === toolSlot.item.repairItem;
```

---

### 6.17 Map / Wayflag Menu

**Purpose:** Show discovered terrain, player position, placed wayflags, and notes.

**Mockup:**

```txt
+----------------------------------------------------------------+
| Map                                                 [X Close]  |
+-------------------------------+--------------------------------+
|                               | Markers                        |
|        ^ North                | > Home Base                    |
|                               |   Copper Cave                  |
|    ~~~~~ River                |   Salt Flats                   |
|   TTTTT Pinewild              |                                |
|   ...@ Player                 | Selected: Home Base            |
|                               | X: 122  Z: -44                 |
+-------------------------------+--------------------------------+
| [ Add Marker ] [ Rename ] [ Remove ] [ Center Player ] [Back] |
+----------------------------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Pan map | `map.pan` | Moves map viewport |
| Zoom | `map.zoom` | Changes map scale |
| Marker row | `map.select_marker` | Selects marker and centers preview |
| Add Marker | `map.add_marker` | Creates marker at player position or cursor position |
| Rename | `map.rename_marker` | Edits selected marker label |
| Remove | `map.remove_marker_requested` | Opens confirmation dialog |
| Center Player | `map.center_player` | Centers view on current player position |
| Close | `map.close` | Returns to previous screen |

---


### 6.18 LAN Multiplayer Menu

**Purpose:** Host, join, or stop a LAN co-op session — or a self-hosted dedicated server reachable
beyond the LAN — while keeping the host/server authoritative over world state. Session security
(join secret, encryption, Meta identity, bans) is defined in
[voxel_multiplayer_networking_ruleset.md](voxel_multiplayer_networking_ruleset.md) §2 "Session
security"; this section covers only the menu surface for it.

**State fields:**

```ts
type LanMultiplayerMenuState = {
  sessionMode: "offline" | "host" | "client";
  connectionState: "stopped" | "starting_host" | "hosting" | "starting_client" | "connected_client" | "disconnecting" | "disconnected" | "failed";
  address: string;         // default: 127.0.0.1; host:port form accepted, and always overrides
                            // any port picked up from a bookmark or the discovery beacon
  listenAddress: string;   // default: 0.0.0.0
  port: number;            // configured default: 7777; a bare/empty address always means this
  serverPassword: string;  // join secret; empty for an unauthenticated LAN session
  encrypted: boolean;      // TLS toggle for a session reachable beyond the LAN
  discoveredSessions: DiscoveredSession[];  // populated only while this menu is open
  lastDisconnectReason?: string;
  lastHostSaveError?: string;
};

type DiscoveredSession = {
  address: string;   // taken from the beacon packet's sender, never from its payload
  port: number;
  hostName: string;
  playerCount: number;
  maxPlayers: number;
};
```

Joining a discovered session fills the address/port fields from it; the player may still type a
password before joining if the discovered session requires one. Each server previously joined is
remembered by address (address, port, encrypted flag, saved password) so rejoining is one tap —
see the bookmark-store rule in the networking ruleset.

**Mockup:**

```txt
+------------------------------------------------+
| LAN Multiplayer                                |
|------------------------------------------------|
| Status: LAN session stopped.                   |
|                                                |
| Discovered:                                    |
|   [ Eric's World   2/4 players   Join ]        |
|                                                |
| Saved Servers:                                 |
|   [ Eric's Server — play.example.com:7777 ]    |
|                                                |
| Host Address: [ 127.0.0.1                 ]    |
| Server Password: [                        ]    |
| [ ] Encrypted                                  |
|                                                |
| [ Host LAN Session ] [ Join LAN Session ]      |
| [ Stop Session ] [ Close ]                     |
|                                                |
| Voice: Use Meta Quest party chat.              |
| Host owns world save state and validation.      |
+------------------------------------------------+
```

**Actions:**

| Element | Action ID | Enabled When | Logic |
|---|---|---|---|
| Host LAN Session | `multiplayer.host_lan` | No active session; local world can load/generate | Loads or initializes canonical world state, then starts host session. |
| Join LAN Session | `multiplayer.join_lan` | No active session; address is valid | Starts client connection to `address`, using `port` from a `host:port` address or the configured default otherwise. |
| Join discovered session | `multiplayer.join_discovered` | No active session; a beacon is listed | Fills address/port from the beacon and joins. |
| Join saved server | `multiplayer.join_remembered` | No active session; a bookmark exists | One tap: seeds address, saved password and TLS setting from the bookmark, then joins. Rows list the bookmark store most-recent-first (up to four shown); a server enters the store on every successful join. |
| Stop Session | `multiplayer.stop_session` | Host/client session active or disconnecting | Host attempts save-on-shutdown, then stops session; client disconnects. |
| Address input | `multiplayer.set_address` | No active session | Updates pending join address (host:port accepted). |
| Password input | `multiplayer.set_password` | No active session | Updates the pending join secret; a freshly typed password wins over a bookmarked one. |
| Remember room passwords | `bv-lan-remember-passwords` | No active session | The label discloses plain text storage. Confirm turning this off to clear all saved room passwords and prevent future saves. Cancel or Back leaves them unchanged. |
| Encrypted toggle | `multiplayer.toggle_encrypted` | No active session | Sets whether the pending join validates the server's TLS certificate. |
| Close | `lan_multiplayer.close` | Always | Returns to previous screen. |

**Status text rules:**

| Session State | Status Text |
|---|---|
| `stopped` | `LAN session stopped.` |
| `starting_host` | `Starting LAN host...` |
| `hosting` | `Hosting LAN session on 0.0.0.0:7777.` |
| `starting_client` | `Joining LAN session at <address>:7777...` |
| `connected_client` | `Connected to LAN session at <address>:7777.` |
| `disconnecting` | `Stopping LAN session...` |
| `disconnected` | `LAN session ended. Join again when the host is available.` |
| `failed` | Show failure reason if available; otherwise `LAN session failed.` |

A guest enters the HUD once both the world and the player's inventory have
arrived from the host on this connection. The arrival order does not matter.
Leaving the session clears the guest's local copy of the inventory, shared
crate, selected slot and tracked item. The host retains the inventory for
the same player on reconnect. The client remembers the slot number in
memory until the destination changes or the game exits. On reconnect to
the same host, port and transport, it reselects that slot after the first
fresh inventory arrives. The other players only see a held item once the
local rig reports hand tracking again.

A refused login stays in LAN Multiplayer with a localized reason. Peer
names and messages are shown as plain text. After a host disconnect,
closing the reconnect screen returns to Title.

The host may save a running shared world. Guests have no **Save Game** action.
Return to Title waits for the local network session to stop before rebuilding
the title world. A failed save keeps the current solo or hosted game open,
even after retries. The separate **Stop** command allows a forced stop
after repeated save failures and reports that the last save failed.

Voice communication uses Meta Quest party chat. Blockiverse VR does not capture or transmit microphone audio in the LAN protocol.

**Optional Quest invites ([#317](../plans/quest-social-sessions.md)).** Keep the LAN list and direct
address entry usable without platform services. In enabled builds, eligible hosts may opt into an
**Invite on Quest** action with **Same Wi-Fi required** beside it. Open the native invite panel.
An eligible recipient confirms a world change before saving or disconnecting. A failed save,
expired invite or cancelled switch preserves the current world. Child, offline and unresolved
accounts retain normal LAN access with fallback presentation. These invite actions are hidden
unless the build enables BLOCKIVERSE_QUEST_INVITES. Leave a running session through
the usual save and quit flow before accepting an invitation in Multiplayer.

---

### 6.19 Settings Menu

**Purpose:** Configure comfort, audio/feedback, and controls reference options.

In VR the Settings menu is a hub of focused panels rather than a tabbed desktop dialog: each
entry opens its own world-space screen, and every control applies immediately (settings persist
via the player-prefs snapshot — there is no pending Apply/Reset flow).

**Mockup:**

```txt
+------------------------------+
| Settings                     |
+------------------------------+
| [ Comfort  ]                 |
| [ Audio    ]                 |
| [ Controls ]                 |
| [ Close    ]                 |
+------------------------------+
```

**Sections:**

| Section | Settings |
|---|---|
| Comfort | Locomotion mode (glide/teleport), smooth/snap turn, snap-turn degrees, turn-around toggle, vignette toggle/strength, UI scale, left-handed, toggle-to-mine, **click to toggle sprint**, **click to toggle crouch**, **use my real height**, height reset, **sink when not swimming**, **swim speed**, **vignette while sinking** |
| Audio | Master, effects, UI, and weather volume; haptic strength; mute all; haptics toggle; reduced flash; reduced particles |
| Controls | Read-only controller mapping reference (shared with the first-launch popup) |

The three swimming rows carry the accommodation for the one motion the game defaults *into*
rather than out of (`voxel_survival_ruleset.md` §5.6). **Sink when not swimming** ships on; **Climb out at low banks** ships on (the alternative is a shoreline that traps you, `voxel_survival_ruleset.md` §5.6);
turning it off restores exact neutral buoyancy, so it belongs beside the vection controls
rather than in gameplay options. **Vignette while sinking** ships on and engages the motion
vignette during passive descent, not only during driven motion. **Swim speed** scales
horizontal swimming between 0.30 and 1.00 of walking speed.

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Comfort | `settings.open_comfort` | Shows the comfort settings panel |
| Audio | `settings.open_audio` | Pushes the audio & feedback screen |
| Controls | `settings.open_controls` | Pushes the controls reference screen |
| Close | `settings.close` | Returns to the previous screen |
| Audio close | `settings_audio.close` | Returns from the audio screen |
| Controls close | `controls.close` | Returns from the controls screen |

Move-speed and standing-eye-height sliders are deferred; the current comfort panel exposes height reset instead of direct eye-height editing.

**Sprint and crouch control style.** Both default to **click-and-hold**: the modifier is active only
while the stick click is held. Each has its own checkbox — **Click To Toggle Sprint** and **Click To
Toggle Crouch** — that switches only that modifier to click-to-toggle, where a click flips it on or
off and hold duration is ignored. The two are independent, so holding to sprint while crouch is a
toggle is a valid configuration. The modes are mutually exclusive per modifier: a hold can never
leave a modifier latched on, and turning a toggle checkbox off clears any latched state.

Sprint and crouch are locomotion modifiers, so they are available wherever movement is — including
the title mini-world, where menus hold input focus but the player can still walk.

---

### 6.20 Controls Menu

**Purpose:** View the canonical controller mapping. Bindings are fixed to the Quest controller
layout (no remapping); the same mapping text backs the first-launch controller popup so the two
can never drift apart.

**Mockup:**

```txt
+------------------------------------------------------------+
| Controls                                                   |
+------------------------------------------------------------+
| Support stick: move                                        |
| Support stick click: sprint                                |
| Dominant stick: snap turn                                  |
| Dominant stick click: crouch                               |
| Either stick hold up: teleport aim, release to land        |
| Dominant trigger: press UI / break                         |
| Dominant grip: place / use                                 |
| Support grip: blocks menu                                  |
| Dominant primary button: jump                              |
| Dominant secondary button: toggle block editing            |
| Menu: pause                                                |
|                                                            |
| [ Close ]                                                  |
+------------------------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Close | `controls.close` | Returns to the Settings menu |

---

### 6.21 Death Screen

**Purpose:** Resolve player death.

**Mockup:**

```txt
+----------------------------------------------+
|                  You Fell                    |
+----------------------------------------------+
| Day 18 - Meadow                              |
| Dropped items at: X 118, Y 44, Z -39         |
|                                              |
| [ Respawn at Bedroll ]                       |
| [ Respawn at World Spawn ]                   |
| [ Return to Title ]                          |
+----------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Respawn at Bedroll | `death.respawn_bedroll` | Restores player at valid bedroll spawn |
| Respawn at World Spawn | `death.respawn_world_spawn` | Restores player at world spawn |
| Return to Title | `death.return_to_title` | Saves death state if autosave enabled, unloads world |

**Respawn logic:**

```ts
function respawn(target) {
  const spawn = resolveSpawnPoint(target);
  player.health = player.maxHealth;
  player.stamina = player.maxStamina;
  player.position = findSafeNearbyPosition(spawn);
  replaceScreen({ screenId: "gameplay_hud", pauseGame: false, allowWorldInput: true });
}
```

---

### 6.22 Confirmation Dialog

**Purpose:** Confirm risky or irreversible actions.

**Mockup:**

```txt
+----------------------------------------------+
| Delete World?                                |
+----------------------------------------------+
| This will permanently delete "Meadow Home".  |
|                                              |
| [ Delete ]                      [ Cancel ]   |
+----------------------------------------------+
```

**Actions:**

| Element | Action ID | Logic |
|---|---|---|
| Confirm button | `confirm.accept` | Executes supplied callback/action payload |
| Cancel button | `confirm.cancel` | Closes modal and returns to parent screen |
| Close input | `confirm.cancel` | Same as Cancel |

**Suggested dialog payload:**

```ts
type ConfirmDialogParams = {
  title: string;
  message: string;
  confirmLabel: string;
  cancelLabel: string;
  danger: boolean;
  onConfirmActionId: string;
  onConfirmPayload?: Record<string, unknown>;
};
```

---

## 7. Menu Actions Reference

### 7.1 Navigation Actions

| Action ID | Payload | Result |
|---|---|---|
| `nav.push` | `{ screenId, params }` | Pushes new screen onto stack |
| `nav.pop` | None | Returns to previous screen |
| `nav.replace` | `{ screenId, params }` | Replaces current screen |
| `nav.clear_to_root` | `{ screenId }` | Clears stack and opens root screen |
| `nav.open_modal` | `{ modalId, params }` | Opens modal over current screen |
| `nav.close_modal` | None | Closes top modal |

### 7.2 World and Save Actions

| Action ID | Payload | Result |
|---|---|---|
| `world.create` | New world config | Creates save record and generates spawn region |
| `world.load` | `{ saveId }` | Loads world and player state |
| `world.save` | `{ saveId }` | Serializes active world |
| `world.unload` | None | Unloads active world and returns to title/menu |
| `save.rename` | `{ saveId, name }` | Renames save display name |
| `save.duplicate` | `{ saveId }` | Creates copy of save |
| `save.delete` | `{ saveId }` | Deletes save after confirmation |

### 7.3 Inventory Actions

| Action ID | Payload | Result |
|---|---|---|
| `inventory.pickup_stack` | `{ inventoryId, slotIndex }` | Moves stack to cursor |
| `inventory.place_stack` | `{ inventoryId, slotIndex }` | Places cursor stack into slot |
| `inventory.swap_stack` | `{ sourceSlot, targetSlot }` | Swaps two stacks |
| `inventory.merge_stack` | `{ sourceSlot, targetSlot }` | Merges compatible stacks |
| `inventory.split_stack` | `{ slot, amount }` | Splits stack into cursor |
| `inventory.drop_stack` | `{ slot, amount }` | Drops item entity into world |
| `inventory.sort` | `{ inventoryId, sortMode }` | Sorts inventory slots |
| `inventory.lock_slot` | `{ slot, locked }` | Prevents crafting consumption |
| `inventory.quick_transfer` | `{ source, destinationHint }` | Moves stack to preferred destination |

### 7.4 Crafting Actions

| Action ID | Payload | Result |
|---|---|---|
| `crafting.select_recipe` | `{ recipeId }` | Updates details panel |
| `crafting.craft` | `{ recipeId, count }` | Consumes ingredients and adds output |
| `crafting.craft_max` | `{ recipeId }` | Crafts maximum possible count |
| `crafting.pin_recipe` | `{ recipeId, source }` | Sets the single pinned slot, replacing any previous pin. `source` is the screen that pinned it, so the HUD can label a station requirement |
| `crafting.unpin_recipe` | `{}` | Clears the pinned slot. Carries no id: there is only one slot, and passing an id invites a stale-id no-op |
| `crafting.filter` | `{ category, searchText, showCraftableOnly }` | Filters recipe list |

### 7.5 Station Actions

| Action ID | Payload | Result |
|---|---|---|
| `station.open` | `{ stationEntityId }` | Opens matching station screen |
| `station.set_input` | `{ stationEntityId, slotIndex, itemStack }` | Places item into station input |
| `station.set_fuel` | `{ stationEntityId, itemStack }` | Places fuel into fuel slot |
| `station.start_job` | `{ stationEntityId, recipeId }` | Starts processing recipe |
| `station.take_output` | `{ stationEntityId }` | Moves output to player inventory |
| `station.close` | `{ stationEntityId }` | Saves station state and closes screen |

### 7.6 Settings Actions

| Action ID | Payload | Result |
|---|---|---|
| `settings.set_value` | `{ key, value }` | Updates pending setting |
| `settings.apply` | Pending settings diff | Applies and persists settings |
| `settings.discard` | None | Discards pending changes |
| `settings.reset_tab` | `{ tabId }` | Restores tab defaults |
| `settings.reset_all` | None | Restores all defaults |


### 7.7 Multiplayer Actions

| Action ID | Payload | Result |
|---|---|---|
| `multiplayer.host_lan` | None | Starts a host-authoritative LAN session after host world load/validation |
| `multiplayer.join_lan` | `{ address }` | Starts a LAN client connection to the entered address on the configured default port |
| `multiplayer.stop_session` | None | Stops an active host/client session; host saves before shutdown |
| `multiplayer.set_address` | `{ address }` | Updates pending join address |
| `lan_multiplayer.close` | None | Returns to the previous screen |

---

## 8. UI State Models

### 8.1 Root UI State

```ts
type UiState = {
  activeScreen: ScreenRoute;
  screenStack: ScreenRoute[];
  modalStack: ModalRoute[];
  cursorStack?: ItemStack;
  focusedElementId?: string;
  selectedItemRef?: SlotRef;
  selectedRecipeId?: string;
  // One slot, not a list (§6.10a). Client-local and session-only: never sent to the host,
  // never written to the save, cleared on world unload and on crafting the pinned recipe.
  pinnedRecipeId: string | null;
  pinnedRecipeSource: "crafting" | "campfire" | "prep_board" | null;
  pendingSettings: Partial<GameSettings>;
};
```

### 8.2 Inventory State

```ts
type InventoryScreenState = {
  playerInventoryId: string;
  activeTab: "items" | "crafting" | "equipment";
  selectedSlot?: SlotRef;
  cursorStack?: ItemStack;
  sortMode: "category" | "name" | "tier" | "quantity";
  showDetailsPanel: boolean;
};
```

### 8.3 Crafting State

```ts
type CraftingScreenState = {
  activeStation: "handcraft" | "build_table" | "clay_kiln" | "bellows_forge" | "prep_board" | "mend_bench";
  selectedCategory: string;
  searchText: string;
  selectedRecipeId?: string;
  showCraftableOnly: boolean;
  showMissingOnly: boolean;
};
```

### 8.4 Station State

```ts
type StationState = {
  stationEntityId: string;
  stationType: "campfire" | "clay_kiln" | "bellows_forge" | "prep_board" | "mend_bench";
  inputSlots: ItemStack[];
  fuelSlot?: ItemStack;
  outputSlots: ItemStack[];
  activeRecipeId?: string;
  progressSeconds: number;
  requiredSeconds: number;
  fuelRemainingSeconds: number;
};
```

---

## 9. Menu Element Schema

Use a declarative schema for UI screens.

```ts
type MenuElement = {
  id: string;
  type: "button" | "label" | "slot" | "list" | "tabs" | "slider" | "toggle" | "text_field" | "progress";
  text?: string;
  enabled?: boolean;
  visible?: boolean;
  value?: unknown;
  actionId?: string;
  actionPayload?: Record<string, unknown>;
  focusOrder?: number;
  tooltip?: string;
};
```

Example:

```json
{
  "id": "btn_create_world",
  "type": "button",
  "text": "Create World",
  "enabled": true,
  "actionId": "new_world.create",
  "actionPayload": {}
}
```

---

## 10. Menu Implementation Notes

### 10.1 Pause Behavior

| Screen | Pause Game? | Notes |
|---|---|---|
| Title/New/Load/Settings | Yes | No active world simulation |
| Pause Menu | Yes | Freezes world update loop |
| Inventory | Yes by default | Optional hardcore mode can keep world running |
| Container | Yes by default | Safer for item transfer |
| Campfire | Optional | Can remain unpaused because station continues over time |
| Kiln/Forge | Yes by default | Station progress can continue after closing |
| Death Screen | Yes | World waits for respawn choice |

"Pause Game" freezes the world clock, vitals, and station progress **only while no LAN
session is live**. A host-authoritative shared world cannot pause for one player's menu,
so in a multiplayer session pause routes leave the shared clock running and menus are
per-peer. Menus never suppress locomotion in either case: the player keeps free
movement with a menu open, and only block editing stays gated (`AllowWorldInput`) while a
menu has focus. The world-loading transition is the one route that blocks locomotion,
because the rig is being repositioned.

### 10.0 Player Size And Crouch

The player's collision volume is a game rule, not a property of whoever is wearing the
headset. Two modes, selected by the **Use My Real Height** comfort setting:

There is deliberately no eye-height slider: letting the view height be dialed independently of
the collision capsule made the player feel too tall and detached from their body. Fixed mode uses
the `FixedStandingEyeHeight` constant (1.6 m); real-height mode uses the tracked height as-is.

| Mode | Setting | Standing capsule | Crouched capsule | Effect |
|---|---|---|---|---|
| Fixed size | **default** (off) | 1.8 m (fits a 2-block opening) | 0.9 m (fits a 1-block opening) | Every player occupies the same volume, so the same gaps fit everyone and level design is predictable. The view is normalized to the standing-eye-height setting. |
| Real height | on | player's tracked height (clamped 0.4–2.4 m) | tracked height, or the crouch height if that is lower | Collision and view follow the player's real height: tall players must physically duck or use crouch to fit where shorter players walk through. Height reset clears the offset instead of normalizing. |

Crouch is a physical state in both modes: it shrinks the collision capsule and lowers the
view by the same amount (eased, never an instant vertical jump), and it feeds block-placement
rules. It toggles on a **dominant stick click** (a click ≤0.25 s toggles; holding crouches
for the duration), mirroring sprint on the support stick click.

Implementation note: XRI's stock `CharacterControllerBodyManipulator` resizes the capsule to
the tracked camera height on every move, which makes fixed-size play impossible and silently
undoes crouch. `BlockiversePlayerBodyManipulator` replaces it and owns the height.

### 10.1a Menu Placement

Routed world-space menus place themselves by game state, not per panel:

- **Title state (mini-world):** menus are fixtures of the world. Every title-route panel
  (title, new/load world, settings, LAN, controller map, world details) shares one
  spawn-relative pose: `titlePanelDistance` (2.0 m) out from the spawn block along the
  rig's spawn heading, `titlePanelHeight` (1.4 m — standing eye level) above the block
  base, facing back toward spawn. The pose is computed whenever the title world is
  (re)initialized and **never derives from the headset**, so head pitch, seated/standing
  height, and where the player has walked cannot move it. Walk away and it stays put,
  like a sign at spawn.
- **Session state (in-world play):** pause, inventory, settings and other routed menus
  use **lazy follow**. They open 0.95 m ahead and 0.38 m below the eyes at a
  fixed 10° tilt. They retain this world pose inside a 30° yaw cone and 1.5 m
  horizontal threshold. Virtual vertical movement moves the menu by the same
  amount so a player can still point while swimming or flying. Small changes
  in head height leave the target alone. A physical height change over 0.30 m
  or crossing the yaw or horizontal threshold starts a smooth glide (0.35 s).
  Navigation keeps the current pose and vertical reference across screens.
- Gameplay strips follow the player's own head. Two-controller shortcuts
  follow the support wrist. Hand and mode changes update them immediately.
  Select a block or tool on the hotbar by pointing and pressing the trigger.
  The Creative catalog is also available through **Screens → Blocks**.

### 10.2 Autosave Rules

```ts
autosaveIntervalSeconds = settings.autosaveMinutes * 60;

if worldLoaded && timeSinceLastSave >= autosaveIntervalSeconds:
    saveWorldAsync();
```

Autosave should not trigger while a destructive confirmation dialog is open.


### 10.3 Accessibility Requirements

- Every action must have a visible text label or accessible name.
- Color must not be the only indicator of craftability, danger, rarity, or selection.
- Text size and UI scale should be configurable.
- Hold-to-mine and toggle-to-mine should both be supported.
- Recipe requirements should use symbols and text:
  - `✓` available
  - `✗` missing
  - `!` wrong station

### 10.4 Error and Toast Messages

| Situation | Message |
|---|---|
| Missing recipe ingredients | `Missing required materials.` |
| Inventory full | `Inventory full. Dropped overflow nearby.` |
| Save successful | `Game saved.` |
| Save failed | `Could not save game.` |
| Tool cannot mine target | `This tool is not strong enough.` |
| Wrong station | `Use a different station for this recipe.` |
| Invalid world name | `Enter a world name.` |
| Cannot delete active world | `Exit the world before deleting this save.` |

---

## 11. Recommended First Playable Menu Set

For a first playable build, implement only these screens:

```txt
title_menu
new_world
load_world
gameplay_hud
pause_menu
inventory
crafting
container
campfire
clay_kiln
bellows_forge
mend_bench
settings
lan_multiplayer
confirm_dialog
death_screen
```

Minimum usable loop:

```txt
Title Menu
  -> New World
  -> Gameplay HUD
  -> Inventory
  -> Crafting
  -> Station Menus
  -> Pause Menu
  -> Save / Return to Title
```

---

## 12. Developer Checklist

Implement these systems in order:

1. UI router with `push`, `pop`, `replace`, and modal stack.
2. Global input mapping and focus navigation.
3. Title, New World, Load World, Pause, and Confirm Dialog screens.
4. HUD with hotbar and target prompt.
5. Inventory slot interaction rules.
6. Crafting recipe filtering and craft execution.
7. Container transfer rules.
8. Station screens for Campfire, Kiln, Forge, and Mend Bench.
9. Settings persistence. Controller bindings are fixed to the Quest layout; see §6.20.
10. LAN multiplayer session menu and reconnect flow.
11. Death and respawn flow.
