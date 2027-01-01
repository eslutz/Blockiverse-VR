# Blockiverse roadmap

Use [GitHub issues](https://github.com/eslutz/Blockiverse-VR/issues) for active work and the [implementation matrix](../game-design/implementation-matrix.md) for design coverage. The [architecture plan](../architecture/architecture-plan.md) and addenda govern platform direction. Historical milestone numbers describe scope, not release approval.

## Current priorities

1. Complete the [Alpha 56 acceptance route](../validation/quest-walkthrough.md), including actual Quest performance and physical comfort.
2. Validate [multiplayer](../validation/multiplayer.md) and dedicated service operation, especially identity, publication and reconnect behavior.
3. Reconcile [hybrid water](../architecture/addenda/L-hybrid-water.md) and [electricity](../architecture/addenda/M-electricity-automation.md) with the implementation matrix before scheduling releases.
4. Complete [release acceptance](../validation/release-acceptance.md) before promoting builds.

## Milestone acceptance

## M0 — Repo, docs, and checkpoint policy

```text
Ruleset docs are committed.
Roadmap identifies rulesets as source of truth.
Known-good tag policy exists.
Pre-migration kg tag exists.
Validation commands are documented.
```

## M1 — Quest VR foundation

```text
Quest app launches.
Movement and turn work.
Controllers track reliably.
Menus are interactable through XRI UI.
Block targeting works.
Comfort settings persist.
```

## M2 — Canonical voxel core

```text
Canonical registries load.
Temporary IDs migrate.
New worlds write canonical IDs only.
Registry tests pass.
kg checkpoint exists.
```

## M3 — Canonical world generation

```text
survival_terrain generates.
flat_builder generates.
Resources, caves, spawn safety, and biome selection are deterministic.
Temporary validation world is not used for new worlds.
kg checkpoint exists.
```

## M4 — Environment, vegetation, structures

```text
Day/night and weather exist.
Biome vegetation exists.
Generated structures exist.
Environment, vegetation, and structure state save/load.
Audio/VFX hooks exist.
```

[Addendum N](../architecture/addenda/N-structure-templates.md) adds a prospective structure milestone. First compare a cottage, workshop, Wickkeeper lodge and Copper Kettle Inn against the existing generation path. Verify indoor capacity, complete envelopes and working public routes after terrain and decoration. Gate adoption on deterministic core generation, save compatibility, LAN rejoin and measured Quest costs. Keep this separate from Alpha 56 release acceptance.

## M5 — Creative mode

```text
Creative catalog uses canonical IDs.
Player can build/remove/undo in VR.
World tools work.
Environment/structure/vegetation creative tools exist.
Creative saves use canonical schema.
kg checkpoint exists.
```

For the [planned Creative structure tools](../game-design/rulesets/voxel_creative_ruleset.md#126-save-as-structure), demonstrate a local save, rotation, terrain preview, placement and one-step undo in offline Creative. Confirm that local designs cannot change a generated world baseline or duplicate gameplay state.

## M6 — Survival systems

```text
Mining/tool/durability/drop rules work.
Inventory and containers work.
Crafting stations and recipes work.
Farming/regrowth works.
Progression is playable.
```

## M7 — Save/load and migration

```text
Canonical save schema is stable.
Autosave/manual save work.
Corruption recovery works.
Temporary save data migrates or fails clearly.
LAN host save metadata is supported.
kg checkpoint exists.
```

## M8 — LAN multiplayer

```text
Two Quest devices can connect over LAN.
Players see avatars or fallback proxies.
Block edits sync.
Inventory/crafting/resource commands are host-authoritative.
Environment/structure/vegetation state syncs.
Host save/load works.
Host disconnect UX is clear.
kg checkpoint exists.
```

## M8.5 — Rendering and menu completion gate

```text
Phase 4 chunk rendering is fully implemented.
Canonical worlds render with authored block visuals and no missing materials.
Dirty chunk rebuilds and collider rebuilds are throttled and validated.
Phase 10 menu and VR UI flows are fully implemented.
All major menus, settings, confirmations, and error dialogs match the menu specification.
UI/world-edit suppression works consistently in VR.
Quest readability and interaction validation passes before M9 polish begins.
```

## M9 — Audio/VFX/art polish

```text
Required audio cues exist.
Haptics exist.
VFX are pooled and readable.
Weather ambience exists.
Art assets are original and Quest-readable.
No missing materials.
```

## M10 — Quest performance and store candidate

```text
Quest 3 and Quest 3S performance evidence exists.
Signed APK builds from main v* tag.
Meta release channel testing works.
Store metadata and privacy docs are ready.
Submission package is complete.
```

## M11 — Self-hosted dedicated server

```text
Linux dedicated server builds from a committed script and from CI.
Server starts headless with no local player, renderer, or XR.
Weather, growth, and fluid flow tick on a headless world (no silent no-op).
Clients join by address and port, and reach validation accepts valid actions and rejects invalid ones.
World saves on autosave and on admin stop, and reloads on restart.
Container image runs the same build and persists its world to a mounted volume.
Reconnect inventory stash is bounded.
Server secret is configurable and required-secret mode refuses the default.
Operator documentation covers install, config, ports, security posture, and backups.
Binary distribution grant and server EULA are published.
```

Future feature definitions of done are tracked in [14. Future features and later expansion](#future-features-and-later-expansion).

---

## Future features and later expansion

Future features are intentionally outside the first Store / Early Access candidate. Do not implement them as part of M0-M10 unless the roadmap is updated and the linked issue or pull request explicitly promotes the work into active scope.

This is the canonical home for later expansion feature definitions. When a future feature becomes active, move its relevant scope into the roadmap overview, phase plan, implementation outline, testing plan, and milestone definition of done in the same change.

| Feature | Status | Promotion trigger |
|---|---|---|
| Seasons | Future feature | Promote after Phase 5 weather/day-night systems are stable and seasonal variation is needed for survival or world feel. |
| Full survival expansion | Future feature | Promote after the Store / Early Access candidate is stable and deeper survival is the next product goal. |
| Self-hosted dedicated server | **Promoted 2026-08-21** | Active scope. Tracked as EPIC-11 and M11; see [ADR 0007](../architecture/decisions/0007-self-hosted-dedicated-server.md). |
| Managed hosted private worlds | Future feature | Promote after the self-hosted server is stable in the field and entitlement, privacy, billing, and cost guardrails are proven enough for a paid service. |
| [Quest social sessions](active/quest-social-sessions.md) | Feature gated in #317 | Promote after portal access, age and privacy review, and a two-headset validation plan. Keep direct LAN access. |
| Hand tracking and hand motion control | Future feature (V2 target) | Promote after the first Store / Early Access candidate ships and controller-based interaction is stable enough to add a second input mode. |
| Mixed reality room play | Future feature (V3 target) | Promote after the V2 hand-tracking release is stable; MR room play builds on the hand-interaction layer and Meta scene/passthrough capabilities. |

## Future feature — Seasons

### Deliverable

Spring, summer, fall, and winter seasons affect day/night timing, weather probabilities, precipitation types, snow behavior, and environment presentation while preserving deterministic world simulation.

### Scope

```text
Season state in world environment save data
Deterministic season calendar progression
Optional fixed-season world preset or creative override
Season-aware day/night duration curves
Season-aware sunrise/sunset transition timing
Season-aware weather probability tables
Spring: lengthening days, frequent rain/fog, thawing snow, and crop/regrowth tuning hooks
Summer: longest days, warmer clear weather, thunderstorms, and rare snow only in cold biome/elevation conditions
Fall: shortening days, increased fog/wind/rain, harvest/regrowth tuning hooks, and vegetation-color hooks
Winter: shortest days, longer nights, higher snow/cloud probability, snow accumulation, and reduced rain except warm biomes
Biome and elevation modifiers layered over season defaults
Audio/VFX hooks for seasonal ambience and weather intensity
Save/load and migration support for worlds created before seasons
```

### Out of scope

```text
Real-world calendar dates
Paid or time-limited seasonal events
Public live-service event scheduling
Region-specific climate simulation beyond biome/elevation modifiers
New third-party seasonal art identity
```

### Implementation outline

```text
FEATURE: Seasonal environment state
  STORY: Add season enum and deterministic calendar progression
  STORY: Persist season state and migrate pre-season saves
  STORY: Add creative/world settings override for fixed season and season-cycle speed

FEATURE: Seasonal day/night and weather
  STORY: Add season-aware day/night curves
  STORY: Add season-aware weather probability tables
  STORY: Layer biome/elevation modifiers over season defaults

FEATURE: Seasonal feedback
  STORY: Add seasonal ambience hooks
  STORY: Add seasonal VFX/readability hooks for rain, fog, snow, and vegetation tinting
```

### Tests

```text
Unit: season calendar advances deterministically from world time.
Unit: fixed-season override prevents automatic season changes.
Unit: day/night curves vary by season and preserve valid sunrise/sunset ordering.
Unit: weather probabilities change by season and remain deterministic for a given seed.
Unit: winter snow accumulation only occurs in valid cold conditions.
Integration: season state saves, loads, and migrates from older world saves.
PlayMode: creative/world settings can override season without corrupting weather state.
```

### Validation

```text
Spring, summer, fall, and winter are readable in headset without relying only on UI labels.
Season changes visibly affect day length and weather mix.
Weather remains comfortable and readable in VR.
Season simulation does not break existing biome, vegetation, structure, or save/load behavior.
```

### Definition of done

```text
All four seasons exist.
Day/night cycle changes by season.
Weather patterns change by season.
Season state is deterministic and saved.
Pre-season saves migrate or default cleanly.
Quest readability and comfort validation passes.
```

## Living settlements and the remaining survival expansion

The [living settlements milestone](../game-design/rulesets/voxel_living_settlements_ruleset.md)
covers daily work for ten residents and ten trades, shared furniture, group sleep,
animal routines and light-sensitive encounters. The host decides for
residents in plain C# and validates actions against the live world. Gameplay works offline.
Start with [Nell's workday](../validation/residents.md) and use the same
[three scenarios and scorecard](../validation/resident-benchmark.md) throughout.

1. **Offline Alpha.** Ship the same build to clients and servers.
   Verify authored interactions, recordings, timing and packaged keys for
   all ten residents. Require review before a merge can trigger distribution.
2. **Verify the source.** Match the signed Alpha's commit, signer, artifact
   digest and upload receipt. After release, [check workshops, lights and
   sleep on Quest](../validation/residents.md#workshop-night-and-furniture-checks).
3. **Combined pilot.** Refresh the existing private app from that exact commit.
   Preserve OpenAI Realtime, MiniCPM-o with Kokoro and PersonaPlex. Keep
   [packaging](../game-design/player-capabilities.md) separate from
   optional wearer sessions, provider calls and local isolation checks.

Broader difficulty settings, status effects, biomes and dungeons remain future work.

### Deliverable

A deeper survival game with original NPCs/mobs, combat, armor, progression, and expanded multiplayer survival interactions.

### Scope

```text
Original passive creatures
Original hostile creatures
Original articulated NPCs and mobs with readable silhouettes in voxel terrain
Mob spawning
Mob pathfinding
Combat
Armor
Weapons/tools progression
Status effects
Difficulty settings
Biome expansion
Dungeon/cave points of interest
Advanced structures
Advanced crafting
Multiplayer combat sync
```

### Out of scope

```text
Minecraft mob names
Minecraft mob silhouettes
Creeper-like behavior identity
Meta Horizon avatars for NPCs/mobs
Public matchmaking
Marketplace/modding
```

### Implementation outline

```text
FEATURE: NPCs/mobs
  STORY: Original passive creature
  STORY: Original hostile creature
  STORY: AI and pathfinding
  STORY: Spawn rules

FEATURE: Combat/progression
  STORY: Weapons/tools progression
  STORY: Armor
  STORY: Damage/status effects
  STORY: Multiplayer combat sync
```

### Tests

```text
Unit: spawn rules obey safe zones.
Unit: combat damage and armor formulas are deterministic.
PlayMode: hostile mob can navigate simple test arena.
PlayMode: combat damage syncs in multiplayer.
Performance: mob counts stay within Quest budget.
```

### Validation

```text
Survival mode feels distinct from creative.
Mobs and combat remain comfortable in VR.
NPCs/mobs are original.
Multiplayer remains stable.
```

### Definition of done

```text
Original mobs/NPCs exist.
Combat and armor/progression exist.
Multiplayer survival remains stable.
Quest performance remains acceptable.
```

## Future feature — Managed hosted private worlds

> The **self-hosted** half of this feature was promoted into active scope on 2026-08-21 as EPIC-11.
> The server runtime, headless simulation, and operator tooling now live there. What remains future
> here is the *managed, paid* service built on top of that runtime: provisioning, billing, identity,
> and the control plane.

### Deliverable

Managed, owner-scoped private worlds persist when empty and can be joined by invited members over the internet, without the owner running any infrastructure. LAN and self-hosted servers remain available as separate low-cost modes.

### Scope

```text
Managed provisioning and orchestration of the EPIC-11 server runtime
Stable cloud world IDs
Owner identity
Durable member list
Owner-only invite code generation/regeneration
One active reusable invite code per world
Invite codes expire 48 hours after generation
Auto-accept invite redemption by default
Owner-approval-required invite mode
Pending member requests
Permanent membership until owner removal or self-removal
Owner management: remove, block, approve, deny, regenerate invite
Meta identity, entitlement, membership, and access-state validation on join
Cloud persistent storage
Save versioning and migration
Atomic writes
Restore validation
Corruption recovery
Idle spin-down with final save
On-demand spin-up
Session registry/routing
Lifecycle diagnostics
Cost and quota guardrails
Privacy/data-use/store documentation
```

### Out of scope

```text
Public matchmaking
Public/community world browser
Community world discovery
Public moderation/reporting surfaces
Marketplace or mod distribution
In-app voice chat
Members generating invite codes
Single-use per-recipient invite codes
Replacing LAN multiplayer
```

### Implementation outline

```text
FEATURE: Cloud architecture
  SPIKE: Choose hosting/runtime/provider model
  STORY: Define cost, quota, region, privacy guardrails
  STORY: Define server-authoritative runtime

FEATURE: Owner/member access
  STORY: Stable cloud world IDs
  STORY: Owner model
  STORY: Member list
  STORY: Invite codes
  STORY: Removal/block/approval flows

FEATURE: Cloud persistence
  STORY: Cloud save schema
  STORY: Spin-down final save
  STORY: On-demand spin-up
  STORY: Reconnect sync
```

### Tests

```text
Unit: invite code generation prevents collisions.
Unit: expired invite codes are rejected.
Unit: membership persists after code expiration.
Unit: removed/blocked members cannot rejoin.
Integration: session registry routes authorized players.
Integration: cloud save/load restores terrain, structures, inventories, environment, vegetation, and metadata.
Integration: idle spin-down saves before teardown.
Integration: spin-up restores latest world state before admitting players.
Network simulation: edit/save/spin-down/reconnect remain stable under expected latency.
```

### Validation

```text
Owner can create a cloud private world.
Owner can share a 48-hour invite code.
Entitled signed-in redeemers become members in auto-accept mode.
Owner can approve/deny/remove/block members.
Cloud world saves when empty and spins down.
Authorized members reconnect and trigger spin-up.
Two Quest devices can resume a persisted world over the internet.
LAN mode still works without cloud dependencies.
```

### Definition of done

```text
LAN remains available.
Owner can create cloud private world.
Invite/member model works.
Cloud save/spin-down/spin-up works.
Authorized Quest users can resume persisted world over internet.
Privacy/cost/quota diagnostics are documented.
```

## Opt-in feature — Quest social sessions

Use [the #317 proposal](active/quest-social-sessions.md) as the scope for an opt-in, same-network
invite experiment. Before enabling, verify the Quest destination and DUC grants, document privacy changes
and test the join-intent parser without a live host. Then add host presence, the native invite
panel, confirmation and resolution against nearby sessions. Reuse existing authority and saves.
Ship only after the two-headset matrix passes cold starts, foreground joins, declines, full
sessions, offline and restricted users, party chat and manual fallback. Internet reachability
and hosted-world membership remain separate decisions.

## Future feature — Hand tracking and hand motion control (V2 target)

### Deliverable

Meta Quest hand tracking becomes a supported input mode alongside controllers: players can navigate menus, select hotbar items, and place/break blocks using tracked hands and natural hand motions, with automatic switching between controllers and hands.

### Scope

```text
Meta Quest hand tracking as an optional input mode (controllers remain fully supported)
Automatic runtime switching between controller and hand input when controllers are set down/picked up
Pinch/poke/grab interactions through the XRI hand-interaction layer (Unity XR Hands)
Hand-ray UI interaction across every existing menu, panel, and the system keyboard field
Hand-driven block place/break using the existing placement preview and mutation authority path
Hand-pose hotbar/item selection and a palm or wrist gesture to open the quick menu
Survival interactions mapped to hand motions: harvest, place, till, plant, station deposit/collect
Audio/VFX feedback substitution where controller haptics do not exist
Hand-tracking-loss handling: graceful fallback, re-acquire messaging, no unintended block edits
Comfort settings and an explicit settings toggle to disable hand input
Meta Avatars hand pose streaming so remote players see tracked hands
Store metadata and VRC items for hand-tracking support
```

### Out of scope

```text
Hand-tracking-only requirement (controllers stay primary and required)
Custom ML gesture recognition beyond the platform pinch/poke/grab set
Finger-level voxel sculpting or per-finger physics
Two-handed gesture combos for locomotion (teleport/move stay on standard interactions)
Desktop or PC VR input modes
```

### Implementation outline

```text
FEATURE: Hand input foundation
  SPIKE: Validate Unity XR Hands + XRI hand interaction against the current OpenXR/Meta stack
  STORY: Add hand-tracking subsystem setup and controller/hand mode switching to the input rig
  STORY: Wire hand-ray UI interaction into the existing world-space menu stack

FEATURE: Hand gameplay interactions
  STORY: Map block place/break to pinch interactions through the existing mutation authority path
  STORY: Map survival verbs (harvest, till, plant, station ops) to hand interactions
  STORY: Add quick-menu and hotbar selection gestures

FEATURE: Feedback and presence
  STORY: Substitute audio/VFX cues where haptics are unavailable
  STORY: Stream hand poses through the Meta Avatars layer
  STORY: Add comfort/settings toggles and tracking-loss handling
```

### Tests

```text
Unit: input mode switching is deterministic and never duplicates bound actions.
Unit: hand-driven mutations flow through BlockMutationAuthority like controller mutations.
Integration: every menu action id is reachable with hand-ray interaction.
PlayMode: place/break with simulated hand input matches controller behavior.
PlayMode: tracking loss cancels in-progress interactions without committing edits.
```

### Validation

```text
All menus, the hotbar, and block place/break are usable with hands only.
Switching between controllers and hands mid-session works without restart.
Remote players see tracked hand poses on avatars.
Hand interaction passes Quest comfort and readability checks.
```

### Definition of done

```text
Hand tracking is an optional input mode on Quest 3/3S.
Every controller-reachable interaction has a hand equivalent or documented exception.
Controller play is unchanged.
Store/VRC hand-tracking requirements pass.
```

## Future feature — Mixed reality room play (V3 target)

### Deliverable

A passthrough mixed-reality mode anchors a voxel play volume in the player's real room: the room is visible through passthrough, the voxel world sits on real surfaces, and the player walks around their physical space placing and breaking blocks that persist exactly where they left them.

### Scope

```text
Passthrough rendering mode with an explicit in-game toggle (VR worlds remain the default)
Meta scene/room understanding: floor, walls, ceiling, and furniture surfaces as placement context
Room-scaled bounded voxel volume preset sized from the scanned room
Spatial anchoring so the voxel volume stays registered to the real room across sessions
Block place/break against real-room surfaces through the existing mutation authority path
MR world saves: world data plus spatial-anchor references, with re-anchoring on load
Lighting/readability adaptation of voxel rendering against the passthrough background
Safety behavior around real obstacles (no guardian-required free locomotion in MR mode)
Creative-first MR builder experience; survival systems evaluated separately for MR fit
Performance budgets revalidated for passthrough + voxel rendering on Quest 3/3S
Store metadata, privacy notes for scene data, and VRC items for mixed reality
```

### Out of scope

```text
Co-located multiplayer (shared-room sessions are a later expansion on top of MR play)
Occlusion-perfect blending of voxels behind real furniture
Dynamic re-scanning or scene-mesh deformation during play
Outdoor or multi-room continuous play spaces
Porting the full survival loop to MR in the first MR release
```

### Implementation outline

```text
FEATURE: Passthrough and scene foundation
  SPIKE: Validate Meta passthrough + scene/room APIs against the current OpenXR/URP stack
  STORY: Add passthrough mode toggle and MR camera/rendering configuration
  STORY: Ingest room scene data into a bounded room-scale world preset

FEATURE: Anchored voxel volume
  STORY: Anchor the voxel volume with spatial anchors and re-anchor on load
  STORY: Extend the save schema with anchor references for MR worlds
  STORY: Map block placement onto detected floor/table surfaces

FEATURE: MR experience
  STORY: Adapt voxel lighting/contrast for passthrough readability
  STORY: Add MR-specific comfort/safety behavior and onboarding
  STORY: Revalidate performance budgets for passthrough + voxel rendering
```

### Tests

```text
Unit: room-preset bounds derive deterministically from scene dimensions.
Unit: MR saves serialize and validate anchor references.
Integration: anchored worlds reload with block positions registered to the same room pose.
Integration: mutation authority rules hold unchanged in MR mode.
PlayMode: passthrough toggle transitions cleanly without world or input state loss.
```

### Validation

```text
A scanned room produces a sensibly sized play volume on the real floor.
Blocks placed on real surfaces persist across save/load in the same room.
Voxel content stays readable over passthrough in bright and dim rooms.
Frame timing meets Quest MR budgets with a fully built room volume.
```

### Definition of done

```text
Passthrough MR mode ships as an explicit opt-in.
Room-anchored voxel worlds save and reload in place.
VR-world play is unchanged.
MR privacy, comfort, and VRC requirements pass.
```

---
