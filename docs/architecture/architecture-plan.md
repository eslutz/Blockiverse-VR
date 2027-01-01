# Blockiverse architecture plan

**Platform strategy, player interaction, avatars, and cross-platform multiplayer**

Revised January 1, 2027 · Architectural direction for implementation agents

## 1. Product direction

Build one game that people can play together from a headset, a handheld, a TV, or a desktop. Keep Quest 3 and Quest 3S as the first development priority. Make SteamOS the primary Linux target for players, with other Linux distributions as a secondary compatibility goal.

Consider a player hosting a world on Quest. A friend joins from a Steam Deck. A third streams VR from a Steam Machine to Steam Frame. All three work on the same structure, share resources, and see one another’s actions. The Quest player can choose a Meta avatar. The friend on Deck sees the Quest player’s saved Blockiverse appearance. The Steam Machine renders one player’s view while the Quest continues to run the world.

That example captures four decisions that apply throughout the project.

- **The device shapes the controls.** Use the controls, feedback, and display conventions that suit each device.
- **Blockiverse determines what actions mean.** Apply the same rules to equivalent actions from players with the same permissions.
- **A player’s identity survives a change of appearance.** Make the in-game builder the default and keep Meta Avatars available as an optional presentation.
- **Every supported client belongs to the same multiplayer community.** Preserve cross-play, LAN hosting, and self-hosted dedicated servers independently of storefront and input mode.

This plan supersedes conflicting directions in the earlier cross-platform and native avatar proposals. In particular, retain the Meta avatar integration and prefer Meta interaction on Quest. Preserve the existing game rules and release priorities unless this plan explicitly changes them. The implementation agent owns detailed design, task breakdown, testing, and acceptance criteria.

## 2. How to choose an SDK

Choose a provider for each capability. A platform can have the best controller interaction library while Unity remains the right choice for the menus that receive those interactions.

| Responsibility | Decision order | Why |
| --- | --- | --- |
| Hardware and runtime features | Platform SDK, then Unity or OpenXR, then custom code | Take advantage of device tracking, specialized input, and runtime controls where they improve the experience. |
| Portable engine features | Unity or an established open standard first. Add a platform extension for a clear benefit. Use custom infrastructure last. | A shared implementation reduces differences in behavior and the cost of maintaining multiple clients. |
| Storefront and system services | Use the platform that owns the service. Provide a portable route for optional conveniences. | An invitation can have alternatives. A required entitlement or safety restriction must be honored. |
| Game rules, identity, and data | Blockiverse owns the decisions and formats. Use established engine and transport facilities underneath. | A provider change should leave worlds, characters, and gameplay intact. |

Prefer the simpler portable option when two providers offer equivalent results. When considering a platform dependency, weigh its player benefit against the additional build, maintenance, privacy, and fallback obligations. A dependency is easier to justify when its effect stays local to the device and the game remains functional if the feature disappears.

### Applying the policy

| Capability | Preferred approach | Boundary or fallback |
| --- | --- | --- |
| Quest pointers, selection, grabs, and controller interaction | Meta XR Interaction SDK | Retain Unity XR Interaction Toolkit with OpenXR as the portable fallback. OpenXR can underlie either interaction path. |
| Steam Frame VR | Unity OpenXR with Valve’s Frame controller profile and relevant extensions | Share general OpenXR behavior with PC VR. Use Frame enhancements when the active runtime supplies them. |
| Other PC VR | Unity OpenXR across compatible runtimes | Add vendor support for capabilities the common path cannot provide well. |
| Steam gamepads and handheld controls | Steam Input for mappings and button prompts | Use Unity Input System where Steam Input is unavailable. Keep keyboard and mouse available independently. |
| Other desktop input | Unity Input System | Keep conventional controls shared across Windows, macOS, and Linux. |
| Body tracking and haptics | Prefer device-specific tracking and richer feedback where available | Infer missing body motion from available tracking. Use simpler vibration or visual and audio feedback on other devices. |
| Rendering, animation, audio, and UI | Unity’s shared systems | Apply device-specific performance controls and spatial presentation at the edge of the client. |
| Entitlements, invites, and system UI | Meta platform services, Steamworks, or the appropriate platform API | Preserve account restrictions and required ownership checks. Keep a direct way to join compatible sessions. |

**Choose fallbacks independently.** A single provider owns each interaction at a given time. If a capability fails, replace or disable only the affected feature. Losing advanced body tracking should leave controller aiming, locomotion, and the player’s chosen appearance intact. Never use a fallback to bypass a denied permission.

## 3. Platforms and ways to play

Separate the device, the computer running the game, the active controls, and the multiplayer role. Each answers a different architectural question. A Steam Machine can render a TV game today and a streamed VR game tomorrow. Either session can join a world hosted elsewhere.

| Target | Where the game runs | Player experience |
| --- | --- | --- |
| Quest 3 and 3S | On the headset | Standalone VR with Meta interaction, comfortable movement, and controller support. |
| Steam Frame standalone | On the headset, without a PC | Full VR using the shared mobile VR foundation and Frame-specific capabilities. |
| Steam Frame streamed | On a Steam Machine or another capable PC | Full PC VR with Frame tracking, controllers, and headset display. |
| Other PC VR headsets | On a compatible PC | Common OpenXR behavior with runtime-specific enhancements. |
| Steam Deck | On the handheld, including when docked | Controller-first play, readable compact menus, efficient graphics, and recovery after sleep. |
| Steam Machine | On the living-room PC | TV-friendly menus, full gamepad support, and scalable graphics. It can also render PC VR for Frame. |
| Windows, macOS, and other Linux desktops | On the local computer | Conventional first-person play with keyboard, mouse, or gamepad and no required VR runtime. |
| Linux dedicated server | On a self-hosted machine | Authoritative world simulation without a local player, renderer, headset, or storefront session. |

### Steam Deck and Steam Machine

Treat the Deck as the design reference for compact screens and controller-only navigation. Treat Steam Machine as the reference for a player sitting across the room from a TV. A good shared interface adapts text size, information density, focus, prompts, and navigation to those contexts. Docking a Deck can change the display and active controller without changing the player, inventory, or world.

Design the whole experience around those controls. A player can build an avatar, enter a world name, connect to a server, search the creative catalog, and craft without reaching for a physical keyboard. Preserve mouse precision and keyboard shortcuts for desktop players. Use the same underlying menu actions for both.

Keep native Linux as an architectural target and Windows through Proton as a viable SteamOS delivery option. Decide which builds to distribute based on performance, reliability, and maintenance cost. Evaluate living-room play and PC VR streaming separately because they exercise different runtime capabilities. Aim for Steam Deck Verified and Steam Machine Verified.

### Steam Frame as a VR game

Both modes deliver tracked controller interaction, physical tool use, VR locomotion, immersive menus, avatars, and multiplayer. Treat each mode as immersive VR even when the same device can also display conventional games.

**Standalone VR.** Reuse the mobile rendering and performance work developed for Quest. The preferred starting point is a separate Android ARM64 and Unity OpenXR build profile for Valve’s Lepton compatibility layer on SteamOS. An Android build can target either headset. Select Quest and Frame integrations independently so a Frame player can launch, create an avatar, and join a world without Meta services. Aim for Steam Frame Standalone Verified.

**Streamed VR.** The Steam Machine or other PC runs the PC VR client through SteamVR and OpenXR. Frame provides the headset and controller experience. Valve handles the stream. Keep Frame support available to the PC VR client without pulling in the on-device build or its mobile performance settings.

**What follows the player.** Comfort preferences and controller hints should suit the headset. Graphics quality should suit the machine rendering the scene. The world and character remain portable between modes. Starting the game on another machine is a new client session unless a future continuity feature explicitly supports live handoff.

## 4. Player interaction and presentation

### From input to a world action

Use a common interpretation of player actions across devices. A platform adapter reports what the player attempted and where they aimed. Shared interaction logic decides what the target means in the current context. The world authority decides whether the action is allowed.

```mermaid
flowchart TD
    A["Quest, Frame, PC VR, or desktop input"] --> B["Shared player intent and target"]
    B --> C{"Who handles the input?"}
    C -->|UI| D["Menu or inventory"]
    C -->|World| E["Resolve tool and target"]
    D -->|Navigation| F["Update local view"]
    D -->|Craft or equip| G["Shared gameplay request"]
    E -->|Use or edit| G
    G --> H["Local world, host, or dedicated server"]
    H --> I["Apply or reject the request"]
    I --> J["Show the result to affected players"]
```

**Placing a block.** A Quest player points with a controller, a Frame player uses a tracked tool, and a Deck player aims with a stick. Each device can show an immediate preview. The same rules determine the selected block, legal placement face, reach, occupancy, and inventory cost. Only an accepted placement changes the shared world and consumes inventory. Present the result through the appropriate sound, visual effect, and haptic feedback.

A menu can also request a world change. Selecting a crafting recipe changes the local view. Confirming the craft goes through the same authority as a world interaction. A different interface never grants different permissions.

### Pointer ownership and comfort

Preserve the existing Quest interaction model while changing the preferred SDK. Either controller can act. Each controller has one resolved target shared by its pointer, selection, and feedback. A wrist menu or active panel can capture the action and prevent edits behind it. Passive information can remain visible without intercepting the player’s aim.

Keep control ownership stable through a press or grab. An interruption, tracking loss, or provider change should release affected interactions safely. A held mining action must not turn into a menu choice or an accidental placement when input returns.

Keep UI Toolkit as the shared framework for Blockiverse-owned UI. The wrist display, Field Journal, desktop panels, and TV layout can arrange the same information differently. Preserve shared menu routes, actions, and focus behavior. Replacing the Quest pointer provider should leave the menu system usable from every other input source.

Share VR comfort behavior across headsets, including seated play, accessible reach, turning, teleportation, and one-controller use. Desktop movement and camera control can feel different. Speed, collision, flight permissions, and the rules of Survival and Creative stay with the game. Optional hand or body tracking can improve embodiment while controllers remain sufficient for the Quest experience.

## 5. Avatar ownership and player identity

### The native builder

Every player starts with a valid Blockiverse character and can personalize it in game. Offer a curated selection of body and face shapes, skin tones, hair, clothing, colors, and accessories. Let players preview changes, keep their existing look, or return to a default. Use an original visual style that fits the voxel world and remains recognizable at handheld and headset distances.

Store appearance as a portable description of the selected parts and colors. Native avatars share a rig, animation conventions, and equipment attachment points so a new outfit can work across devices. Clients can reduce visual detail for distant players without changing their identity or equipment. Unknown parts resolve to native defaults while preserving the saved choices where possible.

### Meta Avatars as a choice

Keep the preference to use a Meta avatar separate from the saved native appearance. A player can switch between them without rebuilding their character. Explain in the selector that some players will see the native version. Keep that version editable even while Meta is selected.

| Situation | What the viewer sees |
| --- | --- |
| The player prefers Blockiverse | Their native character on every client. |
| The player prefers Meta and both sides are eligible | The selected Meta appearance once it is ready. |
| The viewer lacks Meta support, or the service is unavailable | The same player’s personalized native character. Preserve the player’s preference for future use. |
| Account or privacy rules restrict Meta avatar access | The native character. Preserve existing restrictions on profile lookup, publication, and retrieval of other players’ Meta data. |

The local and remote choices can differ in the same session. Two eligible Quest players can see one another’s Meta avatars while a Deck player sees their native characters. A Linux server can host that world without rendering any of them. Keep provider-specific presentation data optional and limited to eligible participants.

### Motion and equipment

Treat tracking as a source of motion, independent of visual appearance. Quest tracking can animate a native character. Frame and other VR devices can supply head and hand poses to the same native rig. Desktop players express movement, stance, aim, and tool use through animation. Preserve immediate local tracking and smooth remote movement independently.

The reported arm-tracking problem illustrates why this separation matters. A bad controller pose, an elbow inferred from incomplete tracking, and a misaligned avatar rig can look similar. Keep the responsibilities distinct so correcting the arm pose does not change where the player points, how far they can reach, or where a tool strikes.

The authoritative inventory determines what the player holds and wears. Providers may fit a backpack or armor differently. Preserve recognizable gameplay cues when detailed gear cannot fit a particular body. Purely cosmetic differences are acceptable. Hitboxes, protection, reach, and inventory ownership stay identical. The native creator uses curated assets. Arbitrary model uploads and additional hosted avatar providers remain outside this plan.

## 6. Multiplayer, persistence, and continuity

### One world authority

All supported clients must be able to host or join the same compatible world in any combination. Preserve direct LAN play and the self-hosted Linux dedicated server. Keep Netcode for GameObjects and Unity Transport as the shared networking foundation. A new client should bring its own controls and presentation to the existing simulation.

The host or dedicated server owns world changes, inventory, survival state, and permissions. Clients own their immediate view, input, and local feedback. Cross-play preserves the existing distinctions between solo play, a host, and a guest. A Creative guest on a powerful PC has the same permissions as a Creative guest on a headset.

Keep a common representation for every networked player. It carries enough information to identify the player, display the native character, and communicate motion and equipment. Desktop clients can describe aim and stance without inventing tracked hands. Clients can add richer presentation when both sides support it. Missing cosmetics or an unavailable avatar provider should never prevent an otherwise compatible session.

Steam and Meta invites should resolve to a Blockiverse session that a player on another platform can reach through a supported direct join path. Retain existing access, version, world compatibility, and reconnect rules. A platform friend relationship alone grants no power to edit a world. Preserve external party chat where available and keep in-game voice outside this work.

### Water as shared world state

Under **Addendum L**, inland freshwater has a finite volume. A bore supplies new water while it is open and can discharge. The world owns the water stored in each cell, the location and cap of each bore, the progress of an unfinished well and the amount in each bucket. A village pool can drain through an opening. Recreating its original terrain must never refill it.

The same world rules run locally, on a headset host and on a headless server. Resolve each transfer once with the associated inventory or terrain edit. Simulation provides the physical surface for movement, breath, underwater presentation and interaction. A client can simplify waves or spray without changing that surface. Check save and session compatibility before restoring or exchanging water state. Addenda B, C, G, H and J apply this decision to their respective areas.

### Which data follows the player?

| Data | Where it belongs | Consequence when a device changes |
| --- | --- | --- |
| Blockiverse identity and native appearance | Player profile, independent of worlds | A transferred profile retains its appearance. A missing service still permits local avatar use. |
| Platform account and Meta appearance preference | Player choice subject to platform eligibility | Resolve availability on the current client. Restrict provider identifiers to their authorized use. |
| Inventory, equipped items, progression, and permissions | The authoritative world and its player records | Restore under the existing access and reconnect rules. An avatar change cannot import another world’s equipment. |
| Comfort, control mapping, and graphics | Device or play-mode preferences | Preserve useful choices while allowing different settings on a handheld, headset, and TV. |
| Tracking, menu focus, and temporary previews | Current client session | Reconstruct them from current input and authoritative state after reconnecting. |

A portable profile makes continuity possible. Automatic synchronization between a Quest account and a Steam account would require a separate identity and transfer decision. Keep the format portable and offline-capable now. Leave account linking, profile transfer, and cloud synchronization open without requiring a new online account for LAN play.

### Interruptions have different consequences

- **A Deck guest goes to sleep.** The host keeps the world running. The returning guest reconnects to the current world state if the session was lost.
- **A Deck host goes to sleep.** The other players may lose their session. Preserve the existing host-loss behavior. Automatic host migration would be a separate networking decision.
- **A Frame stream drops.** The game on the source PC may still be connected. Handle loss of tracking and input independently of multiplayer connection state. Never spawn a second player just because the display reconnects.

These cases explain why the streaming computer, the player’s device, and the world authority need separate roles.

### Authored buildings and world generation

[Addendum N](addenda/N-structure-templates.md) assigns the complete building, its usable spaces and named interaction points to versioned voxel designs. World generation picks suitable designs, joins them to the terrain and paths, validates the finished settlement and commits a single coherent result. [Living settlements](../game-design/rulesets/voxel_living_settlements_ruleset.md) assigns people, work and story roles using stable markers. The [structure rules](../game-design/rulesets/voxel_structure_generation_ruleset.md) govern fitting and rejection.

Treat the packaged catalog and the generation revision as part of the world baseline. Keep compiled designs and deterministic planning in the shared world generation code. The authority owns accepted placements, simulation and edits. Clients may preview the same plan and rebuild compatible baselines. Rendering quality has no effect on a building's geometry or behavior. Offline Creative uses the shared validation path for local designs. Its library cannot change seed results or multiplayer eligibility.

## 7. Project structure and dependencies

Extend the existing project under `Assets/Blockiverse/Scripts/`. The tables omit the `Blockiverse.` assembly prefix. Keep the existing simulation and networking layers intact where their responsibilities already fit. Introduce the proposed modules as responsibilities move out of the Quest client.

### Shared game and player contracts

| Assembly or group | Owns | Dependency boundary |
| --- | --- | --- |
| `Core` | Common vocabulary and foundational contracts | Keep device, storefront, and client startup concerns out. |
| `Voxel`, `WorldGen`, `Survival`, `Survival.Health`, `Npc`, `WorldRuntime` | Simulation, world ownership, and game rules | Retain the existing simulation layering. No renderer, input rig, or avatar SDK is required to run a world. |
| `Player` · proposed | Common actions, targeting requests, pose and appearance descriptions, feedback contracts | Keep it usable from gameplay, networking, UI, and presentation without importing those assemblies. |
| `Networking`, `Persistence` | Session authority, replication, reconnects, and portable saves | Use shared game data and player contracts. Keep vendor objects out of required network and save formats. |
| `Gameplay` | Coordinate player actions with the game and present the world | Consume shared player contracts. Leave SDK selection and raw device events to the client. |
| `UI`, `UI.Toolkit` | Menu routes, state, controls, and adaptable layouts | Accept shared actions and view state. Move device-specific pointers, keyboards, and prompts into adapters. |
| `Avatars` · proposed | Native builder, character assembly, animation, equipment presentation, and fallback appearance | Consume shared pose and appearance data. Keep the native renderer usable with no Meta packages. |

### Clients, adapters, and server

| Assembly | Responsibility |
| --- | --- |
| `VR` | Shared VR movement, comfort, tracking conventions, and portable XR interaction. |
| `VR.Quest` · proposed | Meta interaction and Quest-specific tracking, input, and performance enhancements. |
| `VR.SteamFrame` · proposed | Frame-specific controller and headset capabilities usable in either VR mode. Keep on-device configuration separate from features also used on PC. |
| `VR.PCVR` · proposed | PC OpenXR support, including SteamVR for streamed Frame sessions and other compatible runtimes. |
| `Desktop` · proposed | Conventional camera and controls, with common handheld, TV, and desktop presentation choices. |
| `SteamPlatform` · proposed | Steam Input and Steamworks services such as text entry, invites, achievements, and optional cloud features. Keep them available independently of VR. |
| `MetaPlatform`, `MetaAvatars` | Platform eligibility and services in one adapter, optional Meta appearance and provider-specific motion in the other. A Quest player can use platform services with a native avatar. |
| `Client` · proposed | Select and connect the appropriate providers for the current build, runtime, input devices, and player preferences. |
| `Server` | Own the headless entry point and authoritative session without a local player or client presentation. |
| `Editor` | Assemble scenes, prefabs, and build configurations consistent with the selected client or server role. |

**Dependency direction.** The client chooses providers. Providers implement shared contracts. Shared game code never selects or imports a concrete provider. Keep the dependency graph acyclic and respect the same boundaries in generated scenes, prefabs, serialized references, and packaged assets.

For example, standalone Frame combines shared VR behavior with the Frame adapter. A streamed Frame session combines PC VR support with the applicable Frame capabilities. Deck and Machine use the same desktop module with different presentation defaults. Steam services can accompany any of those combinations where available. This avoids a separate gameplay branch for every device.

## 8. Migration direction

The work has a dependency order. The implementation agent can choose how to divide it into changes and when to schedule each client release.

### Establish the shared boundaries on Quest

Keep Quest playable as the shared player model emerges. Move interpretation of interaction, menu ownership, and game actions out of the device-specific path. Preserve the current one-pointer-per-controller behavior and the UI Toolkit investment as Meta becomes the preferred interaction provider. Retain the portable XR path for fallback and other headsets.

The current `Gameplay` assembly references both Meta Avatars and XR Interaction Toolkit. Moving SDK calls into new folders alone would leave those dependencies in place. The intended outcome is a shared client that can operate with different input and visual providers.

### Decouple the networked player from its appearance

The shared player prefab currently carries Meta avatar behavior that contributes to how a network player is created. Removing that behavior from selected builds in isolation could leave clients and servers expecting different player structures. Establish a common network representation before making the visual providers independently selectable.

Build the native avatar and its in-game editor around that representation. Promote the native character to the default while preserving Meta as an eligible player’s choice. Keep the existing privacy protections for restricted accounts. Use the same player representation on a headless server, where neither visual provider is needed.

### Expand through the shared clients

The existing server design excludes `Gameplay`, `UI`, and `VR` from Linux builds. Separate the server role from the operating system before treating a graphical Linux client as supported. Preserve the server’s ability to run without XR and keep the conventional desktop client independent of an installed VR runtime.

With those boundaries in place, the desktop and VR work can progress independently. Develop Deck and Machine alongside the common desktop experience. Extend PC VR to streamed Frame. Reuse the mobile VR foundation for standalone Frame. Keep cross-play and portable saves part of each expansion so later clients do not need a second multiplayer architecture.

### Keep project decisions consistent

When adopting this plan in the repository, reconcile the following sources with the new direction. Preserve the history and rationale of earlier decisions where they still explain existing constraints.

| Existing guidance | Direction to carry forward |
| --- | --- |
| `CLAUDE.md` and the execution roadmap | Replace the blanket Unity-first preference with the capability policy. Distinguish Quest release priority from long-term platform support. |
| [ADR 0010 on runtime UI](decisions/0010-ui-toolkit-runtime-ui.md) and the menu rules | Preserve UI Toolkit, interaction ownership, and consistent targeting while allowing the input provider to change. |
| [ADR 0007 on dedicated servers](decisions/0007-self-hosted-dedicated-server.md) | Preserve headless simulation and compatible player creation while separating Linux client and server builds. |
| [Player capabilities](../game-design/player-capabilities.md) and the [multiplayer rules](../game-design/rulesets/voxel_multiplayer_networking_ruleset.md) | Preserve session permissions and account restrictions. Replace Meta-first representation with the native default and optional per-viewer Meta appearance. |

## 9. Decisions left open

The implementation agent can choose packages, internal APIs, rig and animation techniques, input bindings, performance budgets, build tooling, and validation methods within these boundaries. Use the [Valve Unity guidance for Frame](https://partner.steamgames.com/doc/steamhardware/steamframe/engines/unity), [Frame standalone guidance](https://partner.steamgames.com/doc/steamhardware/steamframe/compat), and [Deck and Machine guidance](https://partner.steamgames.com/doc/steamhardware/compat) when making platform decisions.

Keep the following product decisions separate from the architecture work.

- Which native Linux or Proton builds to distribute, and when to release each new client.
- How players transfer their profile across devices and whether to offer account linking or cloud synchronization.
- Whether to add host migration, live transfer between VR modes, in-game voice, or external avatar imports in the future.

None of these decisions needs to be resolved to establish the shared architecture. Changes to cross-play, world authority, player privacy, or the availability of the native avatar should return to the project owner for review.

## Electricity integration — Addendum M

Electricity is a shared world simulation responsibility under [Addendum M](addenda/M-electricity-automation.md) and the [electricity ruleset](../game-design/rulesets/voxel_electricity_automation_ruleset.md). WorldRuntime owns generation, connectivity, capacity and device state; the local world or multiplayer authority commits water transfers and edits. Presentation owns previews, lights, steam and sound. No platform SDK or renderer determines electrical outcomes. Campfires consume no fuel. Preserve the Quest-first sequence; electricity does not require a new client or service.
