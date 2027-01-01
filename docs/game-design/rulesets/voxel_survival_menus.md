# Voxel Survival/Crafting Game Menu Specification

This is the Quest interaction contract for Survival and Creative. It replaces the
earlier always-visible HUD layout. The [Field Journal study](../../content/ui/study/README.md)
records the original visual choices. [ADR 0010](../../architecture/decisions/0010-ui-toolkit-runtime-ui.md)
covers Unity UI Toolkit, XR Interaction Toolkit (XRI) and the generated Boot scene.

## 1. UI Design Principles

Give the player an unobstructed view while walking. Use physical objects, brief
target labels, a wrist menu, a caption line and stationary panels. The Belt, clock,
vitals and recipe pins live on the wrist. Do not create a permanent overlay for them.
Preserve old HUD pose preferences on disk and ignore them at runtime.

### 1.1 Field Journal on Quest

Keep the player's choice of Light (parchment and evergreen) or Dark (brown and amber)
across sessions and independent of daylight. Use Zilla Slab headings, Barlow text,
rounded slots and the same interaction states across all routes. Indicate selection,
availability and danger by shape, text or symbols as well as colour. Show the current
item name on hover or focus. Clear it on exit, navigation, tracking loss and close.
A selected item alone never leaves a floating label.

Use a single-choice UI Toolkit ToggleButtonGroup in Settings, Pack and the
Journal. Keep the tabs together on the left and Close on the right. The group
retains the existing XR Button targets and allows Pack to route between separate
documents. Keep filters and commands separate from navigation. Remember the
reader's place between tabs during a visit. A placed crate has no Shared tab.

Keep focus, hover and press within a fixed four-pixel edge so label origins and
hit areas stay put. Give every ScrollView a 36-pixel gutter with a 26-pixel
thumb. Stick scrolling continues over the gutter. Use a centred form up to
832 pixels wide for New World, with semibold labels, aligned input columns
and Advanced Options in the fixed panel header. Scroll the expanded form
when needed. Keep the keyboard at full width.

## 2. Global UI Input Rules

### 2.1 Common Inputs

The table uses the default sticks. Swap sticks moves the face buttons with their
sticks. Trigger and Grip always work the same way on either tracked Touch controller.

| Input | Action |
| --- | --- |
| Trigger | Use the Belt item or interact with the target. Select a control on a panel. |
| Grip | Take the highlighted drop, mine in Survival or break in Creative. On a control it does nothing. |
| Swing | When enabled, make a physical tool strike. A tool swings in its equipped hand. Either bare hand can swing. |
| Left stick | Walk relative to head direction or aim a teleport. In Walk, click during movement to run until the stick centres. |
| X and Y | Step backward and forward through the Belt or recent Creative blocks. |
| Right stick | Turn left or right, or push back to turn around. Scroll the control under the active pointer when the stick belongs to that control. |
| A | Jump, stand from a seat or bed, or rise in water or flight. In Creative press again while airborne to start flight. |
| B | Toggle crouch on land, sink while swimming, descend in flight. Landing while descending ends flight. |
| Either wrist | Turn your wrist toward you and select its menu button with the other hand. |
| Left Menu | Toggle the wrist menu from play, cancel an armed tool, cancel the top dialog, or return to the root of the current stack. |
| Meta button | Reserved for the system. |

Start with the preferred controller pointing. Each hand can hold a separate belt
item. Equipment stays in place when focus moves. Pressing Trigger on the other hand first transfers focus. Release it before
using that item. The active hand can eat or feed an eligible animal. UI presses
take priority. A simultaneous transfer cannot interrupt an active press.
Replicate both held items for other players. Haptics belong to the initiating hand.

In one-controller mode either selected controller has both world actions and the
Up and Down face buttons. Push vertically to move, horizontally to turn, and fully
forward in Walk to run. Centre between actions. Click at centre to summon the wrist
menu and choose any Belt slot there. There is no strafe in this mode. Keep menus
usable from the available controller if the stored choice is disconnected.
The spare can point, select and scroll to change the controller preference.
World actions require an explicit choice of a tracked controller, centred
sticks and released buttons. See [session permissions](../player-capabilities.md)
for actions exposed by each world mode.

### 2.2 Modal Priority

Input belongs to the top modal, then the active screen. In the world, the wrist
menu accepts a free ray on its interactive surface. A control
press cannot also use the world. Require release before the same button can act
after a route change, loss of tracking or suspension. A held stick cannot change
from scrolling into locomotion without centring.

Use a single pointing system on world objects, wrist, full panels, visits and dialogs.

1. Each controller has an XRI interactor. Only the active one points and hovers
   except during two-hand Belt assignment in Equip.
   Read its cached physical contact once. Trigger or Grip on the other controller
   switches focus and consumes that press. Release before selecting. A captured
   control retains ownership until release or cancellation.
   For world actions resolve reachable virtual targets along that same ray and
   follow a transparent surface only when the selected interaction permits it.
   Physical contact with a drop at the palm remains a direct Take action.
2. Give all interactive documents the common panel layer and input mask. A routed
   panel owns pointer input, so surrounding geometry cannot intercept the
   click. Passive captions, the status band and target labels never receive input.
3. Render the short tapered guide and a high-contrast dot in the final interaction
   pass. Keep the centre of the same passive dot at the resolved hit. The 18 cm
   guide never limits reach. Hide the dot on a miss, lost tracking or teleport.
   Teleport arcs and landing rings have their own purpose.
   In the title world, respect opaque depth so the avatar's nearer arms can
   cover the panel. In active worlds, keep controls readable when the available
   space is shallower than the document's comfortable viewing distance.
4. Keep an unchanged action attached through a refresh. A recycled button whose
   command changed during a press cannot act on release. Never draw a per-screen
   cursor or re-create a hit from the panel dimensions.

### 2.3 Screen Stack Rules

`UiScreenRouter` owns the screen stack and modal stack. Each screen specifies
whether to pause and whether world actions are available. A modal blocks world
input and inherits the underlying pause state. Pop a visit and its dialogs in
one change when the player leaves. Clear old confirmation callbacks. Never expose
a single gameplay frame between two panels.

## 3. Complete Menu List

The public route IDs are defined in [MenuActions](../../../Assets/Blockiverse/Scripts/UI/MenuActions.cs).
The internal ID `gameplay_hud` denotes play with the wrist launcher available.
It does not imply that a visible panel exists.

| Area | Routes and responsibilities |
| --- | --- |
| Start | `title_menu`, `new_world`, `load_world`, `world_loading` |
| World | `gameplay_hud`, `pause_menu`, `death_screen` |
| Pack | `inventory`, `crafting`, `station_crate` for Shared and placed storage, `station_menu` for processing |
| People and animals | `people` presents the Journal or a visit. The visit remains live. |
| Creative | `catalog`, `creative_tools` |
| Preferences | `settings`, `controls` |
| Network | `lan_multiplayer` |
| Decisions | `confirm_dialog`, `error_dialog` |

## 4. High-Level Menu Flow Diagram

```text
Title → Continue, New World, Load World or LAN → Loading → Play
Play → Wrist → Pack or Blocks, Journal or Tools, Menu
Play → Menu → Resume, Pack or Blocks, Journal, Settings, How to play, LAN, Tools, Exit
Play → Trigger on target → storage, station, conversation, care or direct world action
Pack → Items ↔ Craft ↔ Shared
Play → Death → Respawn or Return to Title
```

Filter entries by mode, permissions, available saves and services. The private
development build also offers Memories. No route in a signed build starts a
microphone or model session.

## 5. Screen Flow Table

| Starting point | Open | Return |
| --- | --- | --- |
| Title | New World, Load World, Settings, How to play or LAN | Close goes to Title. |
| Play | Menu | Resume restores world input after release. |
| Menu | Settings, How to play or LAN | Close returns to Menu. The physical Menu button returns to play. |
| Menu or wrist | Pack, Journal, Blocks or Tools | Replaces Menu. Close returns to play. |
| Pack | Another tab | Replace the panel at the same pose. |
| World target | Station, crate, visit or care | Close, damage, lost reach or deliberate departure ends the interaction. |
| Dialog | Confirm, Cancel or Close | Dispatch once, or dismiss and keep the parent. |
| Loading, movement choice or death | Only the displayed actions | Menu cannot bypass the required step. |

## 6. Screen Specifications and Behavior

### 6.1 Boot Screen

Load saved preferences and show a one-time movement choice if the player has
never selected a movement style. List Teleport first and Walk second. Confirming
a choice enables normal navigation. Keep an existing player's saved style.

### 6.2 Title Menu

Initialize the local title backdrop at noon on boot and on return to Title.
A new game starts at dawn. Loading a saved world restores that world's clock.

Show the most recent listed world on the cover. Continue attempts to load it
and reports any incompatibility. Always offer New World, LAN Multiplayer, Settings and How to play. Include
Load World when saves exist and Quit on platforms that support it.

### 6.3 New World Menu

Offer Survival and Creative, a name and a generated seed. Default to Survival,
Normal difficulty and the first available World N name. Advanced Options exposes
the seed, difficulty, preset, textures and applicable world rules. Preserve the draft on return.

| Rule | Choices | Default |
|---|---|---|
| Starting biome on Survival Terrain | Automatic, Meadow, Pinewild, Wetland, Drybrush, Dunes, Tundra, Highlands | Automatic |
| Starting time | Sunrise (05:40), Morning (09:00), Midday (12:00), Sunset (17:40), Night (21:00) | Morning |
| Hunger & Thirst | On or Off together | On |
| Named Characters & Quests | On or Off together | On |

The biome choice blends into the terrain around the same spawn for that seed.
Solar phase is independent of simulation age. Sunrise and Sunset begin twenty game
minutes before the horizon crossing. LAN hosts choose the same rules for new worlds.
Saved worlds restore their own rules. Joining players inherit the host's rules.

With needs off, both meters stay full and hidden. Hunger and dehydration cause no
damage. Eating, drinking, stamina, exposure and other difficulty effects still work.
With story off, named characters, quests and the Survival Everlight reward are absent.
Workers, Lamptenders, wildlife and hostiles remain. Creative keeps its catalog.

Each eligible new Survival player receives a full-durability Reedwood Spade and one
Glowwick Torch in the first two free belt slots. The world records each grant once,
including on a guest's first join. Emptying an inventory, dying or reconnecting
cannot grant a replacement. Dedicated servers require a verified Meta account or an explicitly allowlisted GUID for the grant. See [server enrollment](../../engineering/server/security-posture.md).


Reject blank names and the Creative-only Flat Builder preset in Survival.
Use an unsigned numeric seed directly or hash the trimmed text deterministically
with the game's existing 64-bit FNV-1a rule. The world streams beyond its Large
core. See [world generation](voxel_survival_ruleset.md) for supported presets.

### 6.4 Load World Menu

Put all saves in one scrollable list. Show name and day in each row, with details for the selection.
Check the selected save's compatibility. Require a fresh world for an incompatible
schema, generation layout or population. Leave the old save untouched.

### 6.5 World Details Menu

Manage the selected save inline. Load, rename, duplicate and delete operate on
the selected slot. A refreshed list cannot redirect a pending operation to
another slot. Confirm destructive changes and report failures.

### 6.6 Wrist menu and target feedback

Look within 35° of a turned wrist for 0.25 s to reveal a small menu button.
Looking alone never opens the panel or changes pointer ownership. Aim the other
hand and select the button. If necessary, press once to transfer the pointer,
release, then press again to select. One-controller mode uses the stick shortcut.
The raised hand's stick must be centred and its
buttons released. Suppress glances during mining, a recent swing or other active
hand work. Suppress both summons during a teleport, loading, a routed panel,
keyboard entry or suspended input. The controller Menu button needs no wrist gesture.

Place the menu beside the raised wrist and hold it still in the world. Use the
other hand to point. With one controller, or after pressing Menu, use the
one-metre pose. Scale the same document by distance and UI scale. It is 445 by
410 mm at one metre at normal scale. A visible control accepts hover immediately.
Require release if that hand is already working or holding a press. Dismiss after looking more than 55°
away for 0.15 s. Pressing Menu dismisses either pose. Require
a fresh glance to reopen. Show the current hand’s actions at the target once.
Do not add an either-hand banner or a separate floating menu-close tutorial.

The status band shows day, time, local temperature, daylight and
local weather. The sun means daytime even in snow. Read the local precipitation
type at head height, so the same rainstorm can show snow on a cold ridge.
Select temperature to switch between °F and °C. The initial unit follows device
locale. Cold and heat warnings apply to exposed players. Heat is advisory at
30 °C or above. Survival adds biome (or remaining air), vitals and a compact pin summary.
Creative adds flight status. Ten slots occupy two rows. Selecting an
item leaves the menu open. The three tiles open Pack, Journal and Menu in Survival
or Blocks, Tools and Menu in Creative. Give the summoning hand a short pulse and cue.

Keep two distinct optional belt slots. A belt selection equips the pointing hand.
Choose Equip in Pack to use both pointers. Each selection places the item in
that hand immediately. Deliberately choosing the other hand’s item transfers
it. Cycling with X or Y skips it, including at the end of the Belt. Done returns
to one pointer. Keep held models visible in Pack and suppress world actions.

Each equipped stack has one model bound to a tracked grip. Either hand can bring edible food from at least 23 cm away to within
12 cm of the mouth for 350 ms. Withdraw before another bite. Menu ownership,
tracking loss, changing equipment, a pending use or pressing Trigger cancels
the approach. Trigger and gesture use the same inventory and vitals command.

Show Trigger and Grip verbs at the target. Show mining progress at the work, a valid or
crossed placement preview, and the reason for a refusal. Name the required tool
or station. Warn on downward crossings of 50% and 25% health, food, water or stamina.
Show a short caption and play a cue. Keep all meters on the wrist. Keep the playfield clear between events.

### 6.7 Pause Menu

Show Paused in solo play and indicate that a network world is live. Show day, time
and available vitals. Each time Menu opens request a save for a solo world or host.
Show Saving until the writer finishes. Display the completion time or the failure,
even when a subpage was open at completion. Guests see that the host saves.

### 6.8 Inventory Menu

Items, Craft and Shared keep one panel size, with the Pack title first, tabs
beside it and Close at the right edge. A placed crate retains Move Items. A keyboard,
overlay or panel switch cancels drag capture. Require a fresh trigger press
before dragging again. Thumbstick scrolling remains available over lists.

Show all 44 player slots together, including ten Belt positions. Choose a stack
to inspect it. Selecting a backpack stack during Equip moves it to an empty
Belt position, respecting the other hand. A full Belt requires a deliberate swap.
Hold Trigger on a stack and drag to another slot. The grabbing hand pulses
on the initial press, before the drag threshold. Follow the same ray as the visible cursor, including
across labels and gaps. Release over a valid destination to complete one
move, merge or swap. Releasing elsewhere cancels. There is no Move button.
Choose Split to start at half rounded down, leaving the extra item in the
source. Adjust the count and press the green Split N button, then click a
destination for the portion on the pointer. Choosing a different item before
confirmation resets the action row. Cancel, closing Pack or an inventory
revision change cancels the pending transfer without changing quantities.
A partial stack cannot displace another item. During two-pointer Equip,
each controller receives feedback for its own hovering and selection.
Hands follow stacks reordered on the Belt and release stacks moved to the
backpack or removed. Worn guard gear follows its stack.

Drop opens a quantity picker. Use minus, plus or All, then confirm Drop N or
Drop All. Pressing the source again only increments a quantity during quantity
selection. Cancelling, closing Pack or changing the inventory voids the preview.
A drop produces one recoverable stack with the chosen count and contents.

### 6.9 Item details

Use a transient slot label and a selection detail area. Explain the next action
and any unavailable action at the selection. Do not require a separate gear page.

#### Hybrid freshwater interactions · Addendum L

Use the water surface that gameplay samples. Aiming at water with a bucket
offers a transfer. Aiming at a bore offers **Cap** or **Uncap** when permitted.
Show which action owns the press. Use a second, deliberate input after a
target change. Never execute both actions from one press.

| Selection | Show the player |
| --- | --- |
| Well Auger | The recorded excavation depth and next eligible action. After two ordinary cuts, identify the floor for the third-block bore. Explain a changed floor, protection or insufficient reach. |
| Freshwater bucket | Contents and capacity in blocks, independent of the stack count. A full bucket holds 4 blocks on Easy, 1 on Normal or ¼ on Hard. Report actual accepted volume and remainder after a partial transfer. |
| Creative Water | A finite deposit of one block. Indicate when there is no room for the whole amount. |
| Creative Spring | A continuing supply at the selected elevation. Show open, obstructed and capped states distinctly. No excavation is required. |

Show the same amount on Belt, Pack, storage, drop inspection and the selected
crafting input. A partly filled bucket does not satisfy a full-bucket ingredient.
For example, after an Easy pour of 1½ blocks from a full bucket, the player
keeps 2½ of 4 blocks. A rejected transfer preserves the prior amount. Keep
the indicator readable with reduced effects and without sound or color.
Wait for the accepted result before final feedback. Clear any stale preview
on interruption or rejoin. Follow the [Survival transfer rules](voxel_survival_ruleset.md#97-bucket-transfers)
and [Creative placement rules](voxel_creative_ruleset.md#15-fluid-rules-in-creative-mode).

### 6.10 Crafting Menu

Open Craft from Pack or use a bench directly. List makeable recipes first.
Switch between ready and all recipes. Filter by station, including hand recipes.
Show the missing quantities, intended output and required station. Keep the
reason visible on an unavailable row. A full output, unloaded ingredients,
missing fuel and a batch in progress each require different next steps. Use the
wrist pin evaluation for the same recipe and station. Explain an empty filter
and offer Show all recipes without changing pins.
Craft once per press, rechecking the inventory, station and output capacity.
Timed recipes direct the player to the matching station. Show a repair action
first near a Mend Bench. Keep the list scrollable with either pointer.

### 6.10a Recipe pins

Pin any number of recipes in Craft or Guide. Unpin one at a time from either
surface or the wrist list. Crafting or collecting leaves every pin intact.
Pins are private to the local player and world. The list follows insertion
order and survives reconnects. Open Pins on the wrist to scroll through recipe
readiness and total shortages. Combine quantities before subtracting each
available stack once. For example, with four Work Planks, a Build Table and a
Storage Crate together still need sixteen. A station requirement consumes no item.

### 6.11 Container Menu

Shared retains the Pack title. Placed crates and lockers open in reach with
the title Move Items. Label the actual storage, Backpack and Belt separately.
Show the selected slot
apart from the item count. On hover or focus, state Store or Take, the stack
count and item. Press once to move that whole stack. The Pack quantity selector
does not affect these transfers. Keep the player
grid visible. Scroll the storage area for larger inventories. Close a placed
visit when access ends and leave the host in charge of transfers.

### 6.12 Campfire and Fireplace

Open Craft for Campfire recipes at either a Campfire or a lit Fireplace.
A Campfire has no fuel controls or burn timer.
Show the remaining fuel percentage when aiming at a lit Fireplace. Show
the fuel requirement when it is cold. With a Work Plank or Embercoal in
hand, use the placed Fireplace to add one item if the full charge fits.
Keep fuel handling separate from the immediate cooking recipes.

### 6.13 Clay Kiln Menu

For timed stations show input, fuel, output, progress, transfer amount and the
whole player grid. Choose All, 10 or 1. Send the selected stack directly to
the only valid well. When both wells accept it, light both and let the player
choose. Press a populated well to take its contents. Recheck the chosen slot
and quantity on the host. Processing continues with the panel closed.

Resin Knot can go to either well when both destinations are valid. A full
output must not discard the result.

### 6.14 Bellows Forge Menu

Use the timed-station controls. For Embercoal, choose between feed and fuel when
both are valid. Keep the occupied-well and capacity checks in the host path.

### 6.15 Prep Board Menu

Open Craft at Prep Board recipes. Show the reason for unavailable recipes
and re-evaluate if the board leaves reach.

### 6.16 Mend Bench Menu

Show the held tool, missing durability, material cost and repair availability.
Only consume materials for an accepted repair. Recheck station access and the
selected tool after inventory or equipment changes.

### 6.17 Map / Wayflag Menu

This is a proposed route. The wireframe below is reserved for future work.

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

Selecting an open discovery row joins the displayed address and port. To supply
a password manually, use the address and password fields. Keep saved endpoints,
transport settings and opt-in room passwords as specified by the networking
ruleset. A row changed by discovery or a bookmark refresh during a press cannot
redirect the join. Require a fresh press.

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

A guest enters play once both the world and the player's inventory have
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

Opening Menu saves on the host. Guests see that the host manages saves.
Return to Title waits for the local network session to stop before rebuilding
the title world. A failed save keeps the current solo or hosted game open,
even after retries. The separate **Stop** command allows a forced stop
after repeated save failures and reports that the last save failed.

Voice communication uses Meta Quest party chat. Blockiverse VR does not capture or transmit microphone audio in the LAN protocol.

**Optional Quest invites ([#317](../../planning/active/quest-social-sessions.md)).** Keep the LAN list and direct
address entry usable without platform services. In enabled builds, eligible hosts may opt into an
**Invite on Quest** action with **Same Wi-Fi required** beside it. Open the native invite panel.
An eligible recipient confirms a world change before saving or disconnecting. A failed save,
expired invite or cancelled switch preserves the current world. Child, offline and unresolved
accounts retain normal LAN access with fallback presentation. These invite actions are hidden
unless the build enables BLOCKIVERSE_QUEST_INVITES. Leave a running session through
the usual save and quit flow before accepting an invitation in Multiplayer.

---

### 6.19 Settings Menu

Use one Settings screen. Keep a single Back or Close route. Persist choices locally.

| Page | Controls |
| --- | --- |
| Play | Teleport or Walk, pace, Snap or Smooth, turn amount, comfort shading, swap sticks, one-controller mode and side, swing mining, height mode and reset, Journal appearance and scale, installed textures |
| Sound | Master, Music, World, Dialogue and Haptics sliders, caption size, reduced effects |
| Memories | Private development pilot only. Availability and access depend on the selected service and the player's consent. |

Walk speeds are 1.4, 1.8 and 2.4 m/s. Snap steps are 30°, 45° and 90°.
Smooth rates are 45°, 60° and 120° per second. Remember Snap and Smooth
amounts independently. Shading can be Off, Light or Strong. Preserve a missing
texture selection as unavailable. Never silently select a different installed pack.

Zero on each slider turns that channel off. The World mix includes ambient loops
and creatures. Offer captions at 50, 75, 100, 150 or 200 percent, or Off. The
development diagnostics are optional, passive and unavailable in the release player.

### 6.20 Controls Menu

Build How to play from the same controller scheme that drives the rig. Show the
available controls for the current player, including their stick assignment, walk
or teleport choice, single-controller side, Grip, Trigger, flight and wrist access.
Show again resets learned tips and keeps the controls and preferences intact.

In play, offer a short contextual tip when a relevant action is available. Suppress
tips while the player is busy with a route, a system prompt or a critical message.
Remember completed lessons across sessions. Leave the full guide accessible.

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

### 6.23 Journal and visits

Open the Journal from the wrist or Menu to look up people, places, relationships,
requests, discoveries and recipes. Restore the player's page. Guide entries with a
recipe can use the same pin as Craft. Reading the book cannot accept a trade, advance
a relationship or send a request across the map.

Use Trigger on a resident in reach to visit. The stationary card keeps the resident
visible. Offer context-appropriate actions and keep deeper choices behind More.
Show prerequisites and material costs. Use Back to return from a subpage. Leave
closes the conversation. A change of relationship requires its own explicit action
and confirmation. Care actions belong to the animal and turn-ins to the appropriate
target. The host checks reach, line of sight, state and costs again at execution.
Keep the card bound to the original target. Release any local recording and clear
its dialogs when the visit ends.

Show brief speech above a reading panel or below the normal view. Use a speaker
label and at most two rolling lines. Keep critical feedback legible during speech.
See [living settlements](voxel_living_settlements_ruleset.md) for the offer rules
and [private voice testing](../../validation/private-voice-pilot.md) for the separate
hold-to-speak pilot.

### 6.24 Blocks and Tools

Blocks filters Creative inventory by category or search. Keep ten recent blocks
for the wrist. Pick and region tools return to the world to collect a target.
Show the intended target, bounds or refusal before an edit. Menu cancels an armed
operation. Creative edits share the undo history. Apply permissions and protect
players during every edit, including undo. See [Creative](voxel_creative_ruleset.md).

**Structure tools · [Addendum N](../../architecture/addenda/N-structure-templates.md).** The proposed tools appear in offline solo Creative only. In Survival keep the ordinary block actions. Follow [Creative §12.6](voxel_creative_ruleset.md#126-save-as-structure) for the full action and permission rules.

| Screen | Required feedback |
| --- | --- |
| Tools → Select region → Save as Structure | Show bounds, clipped pairs, ground reference, required space, marker roles, stripped state, local name and revision. Saving a design leaves the world unchanged. |
| Tools → Structures → Preview | Show orientation, footprint, planned cuts, fills, supports, access, occupied cells and full edit count. Explain the first blocking conflict in words and highlight it on demand. |
| Place or cancel | Disable confirmation for invalid, stale or unloaded sites. Confirm once after revalidation. Cancel without edits on focus loss. Offer one undo for an accepted edit. |
| Open a saved world | On a generation mismatch keep the original slot and offer a compatible build or a separate new world. Never use a local file to repair a missing packaged design. |

Use localized labels, symbols and patterns for maintain, clear, build and conflict states. Support either hand. A nearby player, occupied doorway or protected spring must produce a useful refusal even when the design itself is valid.

## 7. Menu Actions Reference

Use the action constants and lists in `MenuActions` for navigation. The router owns
which screen can act. Each player-facing action belongs to the visible control.
Never dispatch by matching the translated label. For a world action the decision
comes from the shared `UseVerbResolver`. Execution remains subject to the world
simulation and server. Game state, feedback and the pointer must agree on the target.

## 8. UI State Models

Keep the authoritative inventory, resident and storage state in the simulation.
The screen tracks selection, the active tab, search, scroll position and pending
requests. A change in availability must refresh the displayed action. Preserve
focus and pointer captures for unchanged rows. Reject a stale action on replacement
and require a new press. Compare the identity of the world slot, block, item,
recipe, host or offer rather than the row number or display name.

## 9. Menu Element Schema

Declare one `UiToolkitScreenAttribute` per screen controller. It supplies the
route, UXML path, pixel dimensions and placement. At normal UI scale, 1,000
document pixels occupy one metre. Use `NonInteractive` for read-only displays.
Interactive documents use one rectangular input plane. Full pages use the
generated bounds. For a smaller card or passive band, mark the visible control
groups with `bv-input-surface` in UXML. The shared controller fits the plane
to the enclosing rectangle as layout changes. Keep passive areas outside that
rectangle. With no active group visible, disable the plane. Screens must
never draw a cursor, change the pointer mask or perform their own hit test.

The input bridge publishes each dot in the same update as the selected hit.
If the wrist or controller moves after selection, the shared bridge updates
the mark on the same live document plane just before drawing. XRI retains
ownership of the target. A ray outside that document hides the mark. This
visual refresh cannot select a new target or send another press.
The rig owns both ray masks. A panel that shares input with the world supplies
each hand’s eligibility to `UpdateWorldPanelAccess`. The common surface waits
for a clear ray and releases access when hidden or detached. An exclusive
panel takes both rays and rejects late requests from a shared panel. On return,
both hands point into the world until an eligible surface requests access again.
The generator omits colliders from read-only displays, including world loading.

## 10. Menu Implementation Notes

### 10.1 Pause Behavior

Solo Menu pauses the world. Multiplayer Menu blocks local actions while the world
continues. Pack, Journal, visits, stations, tools and the wrist leave time running.
Respect focus loss, system overlays, keyboard input and permission dialogs. Resume
only when the player can see and control the game again.

### 10.2 Player Size And Crouch

Use a fixed 1.8 m standing capsule, 1.7 m standing eye height and 0.9 m crouch
capsule by default. Real height follows the tracked capsule height clamped to
0.4–2.4 m and uses the lower of the tracked or crouch height when crouching.
In Standard, **Recalibrate Height** sets the current posture to standard eye
level. Use it after changing between a seat and standing. In My Height, floor
tracking already reports physical height, so hide the control. Device tracking
instead offers **Restore eye offset** to reapply the standard offset above the
tracking origin. This leaves headset recentering to the system.
`BlockiversePlayerBodyManipulator` owns the capsule. Toggle crouch with Down
while grounded. Apply the height change to the view and placement checks.
In water and flight the same button controls descent.

### 10.3 Placement and rendering

Menus, dialogs, wrist controls, target labels and captions are direct world-space surfaces.
Composition layers are retained **only** for the startup splash.
Use world-space `UIDocument` panels, XRI and the main camera. Never add a second
UI camera or per-panel pointer projection. See [ADR 0006](../../architecture/decisions/0006-quest-openxr-rendering-and-asset-policy.md)
and [ADR 0010](../../architecture/decisions/0010-ui-toolkit-runtime-ui.md).

Keep Title fixed. Let Menu and loading follow only outside their comfort zone.
Place live player panels once, in front and below the sight line. Leave enough
space to see a resident. Keep the reading pose when changing tabs. Dismiss a
live panel when its centre is over two metres away, after a continuous second
looking more than 60° away, or on damage. A short glance away should do nothing.
Protect system prompts and cancel unanswered actions on interruption.

### 10.4 Autosave and failures

Serialize background writes. A Menu request during a save must include the newer
state and wait for that write before displaying a time. Keep the newest queued
snapshot. A failure must be visible and permit a later retry. Wait for completion
on exit. Never report a host save from a guest. Keep stale saves available for
inspection or deliberate removal. Do not rewrite them to force compatibility.

## 11. Validation routes

Exercise the title and first-run choice, both modes, both wrists, either trigger
and grip, each one-controller side, the same dot over the world and panels,
paired interactions, interrupted visits, late responses and overlapping saves.
Use the [paired Quest walkthrough](../../validation/quest-walkthrough.md) for
headset-only decisions. Record the build and distinguish device observations
from automated tests.

## 12. Developer Checklist

- Rebuild the controls and screens from the editor bootstrapper after changing the contract.
- Validate the generated rig, panel masks, input bounds, controller mapping,
  localization, keyboard focus, action feedback and release gates.
- Test all routes in both Journal themes. Verify a visible hit at the same point
  that receives the action on both hands. Verify misses and passive areas as well.
- Recheck offline and network authority, save handling, accessibility and the
  separate public and private packaging boundaries.

## Electricity and automation — Addendum M

Provide boiler inspection (water, enabled distribution count, runtime and cause of outage), wire route and material preview, coverage outline, capacity, branch breaker, fixture switch and pairing controls. No Campfire fuel slot or fuel countdown; timed kiln and forge controls remain unchanged. Use shared actions, accessible indicators and authoritative results.
