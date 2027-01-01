# Blockiverse architecture plan — Addendum G

**Quest interaction, accessibility and shared UI** · Revised January 1, 2027

Companion to Sections 2–5 and 7 of the *Blockiverse architecture plan*. Use a solo Quest session as the reference for comfort and clarity. Preserve the same actions when another headset joins. Windows desktop and Steam Deck are the next input environments under Addendum E.

## The decision

**Share the meaning and state of each interaction. Let the device determine how the player performs it.** A player who learns to craft a tool on Quest should recognize the recipe, requirements, result, and reason for a refusal on Steam Deck. The most comfortable way to inspect the ingredients can differ.

Keep Unity UI Toolkit for Blockiverse-owned runtime screens. Preserve the Field Journal’s visual language, light and dark themes, screen names, and navigation routes. Use the platform’s own surfaces for system permissions, native invitations, and text entry where appropriate. A change in pointer provider should leave the menu structure and game rules intact.

## A Quest player’s hands

Begin with a repeatable task. Open the wrist menu, pin a recipe, gather its materials, craft the item and put part of a stack into a crate. Check that the wrist, Pack, Journal and station show compatible counts. Close the panel and use the equipped item without moving accidentally. Repeat seated, with the opposite hand and with the one-controller alternative.

**Keep pointing and held equipment independent.** The [Quest walkthrough candidate](https://github.com/eslutz/Blockiverse-VR/blob/e9bc4b76da85b8edde80b194a2f31b5c8251ee71/docs/alpha56-walkthrough.md) uses a single active pointing ray, reticle, hover and prompt when pointing is available. A press that transfers pointing focus must be consumed by that transfer. Both hands may still hold different items and perform permitted actions. Use the candidate’s single pointer as the working model for this walkthrough. Verify it on the intended build before retiring prior guidance about one ray per controller. Keep the shared action model independent of the number of rays an adapter uses internally.

For example, aim the left pointer at dirt while the right hand holds a berry. In ordinary gameplay, using the berry consumes one and leaves the left pointer in place. Inside a panel, the same press must obey panel ownership. Repeat with the hands reversed. A hand switch, controller loss or canceled selection must never consume a second item or drop the original equipment.

Keep the aimed object, highlighted control, tool feedback and actual result aligned at wrist and panel distances. Check depth with both eyes. A screenshot cannot establish comfortable convergence. Keep the alternative to a wrist gesture reachable and suppress unintended menus during swings and teleportation.

## One task across the planned environments

Consider a Creative player looking for Cutstone Stairs, adding them to their recent blocks, and returning to the same spot on a build. Share the catalog, search vocabulary, selection, and placement rules. Give each setting a suitable way to complete that task.

| Setting | How the interaction should feel |
| --- | --- |
| Quest, standalone Frame, and PC VR including streamed Frame | Summon the wrist controls with either hand or use the one-controller alternative. Open a stable panel for browsing. Keep the aimed object, highlight, and selection aligned. Leave the world unobstructed during ordinary movement. |
| Steam Deck in handheld mode | Make categories, recent blocks, and search reachable with a controller. Favor readable items and a clear focus indicator over fitting every result on one screen. Preserve the selected item when the on-screen keyboard closes. |
| Steam Machine or a docked Deck on a TV | Make labels, focus, and prompts readable across the room. Keep complete controller navigation and text entry available from the couch. |
| Windows, macOS, and Linux desktop | Use the available space for comparison and details. Support precise mouse selection, keyboard navigation, shortcuts, and gamepad use without requiring a headset or Steam client for the basic interface. |

Treat text entry as part of the task. A player can name a world, edit a profile, search the catalog, or enter a server address without a physical keyboard. Keep useful alternatives to typing, including category browsing, recent selections, LAN discovery, and saved servers. Restore the initiating field and its context after editing or cancellation. Keep credentials out of search histories and ordinary saved drafts.

## Keep input ownership unambiguous

A system prompt takes precedence over game input. Within the game, the top dialog owns the decision, followed by the active panel and then eligible world interactions. The passive wrist display and captions can remain visible without taking control. Resolve one target for the active pointer. A press on a control cannot also act on the world. Tie each held-tool action to the hand that initiated it.

**Preserve the task when controls change.** On Windows, releasing mouse capture or losing window focus must cancel an in-progress action. Restore focus without acting on the click that returned to the game. If a player docks a Deck while browsing the catalog, keep the current query, selected item, and scroll position where meaningful. Move focus to the equivalent control in the new layout. Update prompts to match deliberate input and the player’s bindings. Ignore incidental pointer movement and stick drift when choosing which prompts to show.

**Cancel interrupted gestures.** If tracking drops during mining, a controller disconnects, or a platform keyboard opens, release the interrupted action. Require a valid pose and neutral controls before accepting the next fresh action. Losing a hand during a teleport must cancel the pending landing. When a menu closes, a stick held to scroll must return to center before movement resumes. Switching providers must never submit the same action twice.

**Preserve the game’s time rules.** The main Menu pauses solo play. In multiplayer it blocks the local player’s actions while the world continues. The Pack, Journal, wrist, and station views leave time running. Make that distinction visible when it matters, particularly when a player opens a system overlay or considers closing a hosted world.

## Accessibility belongs to the shared interface

Make comfort and access choices available from the first usable menu and during play. Keep them with the player on the current device or play mode so a change of world or avatar cannot undo them.

| Player need | Design direction |
| --- | --- |
| Read and understand | Support text and caption scaling, contrast, wrapping, and layouts that adapt to longer translations. Communicate selection, danger, and unavailability with words or symbols as well as color. Give controls meaningful labels, states, and a logical reading order. |
| Play without sound or vibration | Caption authored dialogue and provide a visual equivalent for essential cues. Let players reduce or disable sound and haptics independently. Show speaker activity visually. Never make live conversation necessary to complete a task. |
| Reduce reach or dexterity demands | Preserve seated play, handedness choices, one-controller navigation, and alternatives to physical swings or wrist gestures. Allow equivalent actions without precise dragging or simultaneous button holds wherever the game permits. |
| Manage motion and visual intensity | Preserve teleportation, walking, turning choices, comfort shading, and reduced effects. Respect reduced flash and motion across weather, feedback, and menus, including after a graphics preset changes. |

Accessibility can change how a player requests an action or perceives its result. The same world rules still determine range, costs, timing, and permissions. For example, a non-swing mining action uses the same tool and material rules as a physical swing.

## Water, buckets and the Well Auger

Use the same targeting and feedback model for Addendum L on both hands and in the one-controller layout. Point at the physical surface, including shallow water with reduced visual effects. Show the action that will occur. A press aimed at water above a bore should offer **Scoop**. Targeting the bore itself should offer **Cap** or **Uncap**. These actions must never fire together.

- **Survival.** Identify the Well Auger and show excavation progress from the recorded local surface. Explain when another ordinary dig is required, the floor is unsuitable or the reference changed. Distinguish an open bore that has no room to discharge from a deliberately capped bore.
- **Bucket.** Show actual volume and maximum in block units on the selected item, with an accessible fill indicator. Keep quantity separate from the item count. For example, after a partial Easy pour, show **2½ of 4 blocks**. Show the confirmed remainder even if the target filled sooner than the preview suggested. A refusal cannot spend water.
- **Creative.** Give **Water** and **Spring** separate entries in Blocks → Fluids. Identify the first as a one-block pour and the second as a continuing supply. The preview must distinguish them without relying on color.

Keep status on the target, wrist or selected item. Use text or symbols for interrupted and rejected actions. Wait for the accepted amount before final inventory, audio or haptic feedback. Cancel a held action on focus loss and never repeat it automatically after reconnecting.

## Microphone and voice controls

Apply Addendum K’s session capabilities. Separate the question “Is my microphone in use?” from “Can other players hear me?” A player checking their wrist should be able to tell the difference without opening Settings. Use words and symbols as well as color. A moving mouth or input meter must never double as a transmission indicator.

| Control | Player-visible behavior |
| --- | --- |
| Microphone Access and Disable Microphone | Show permission, routing and device availability. Explain how to restore access. Disable Microphone releases capture for both lip sync and outgoing voice. An OS denial turns Voice Chat off. Show a local level meter only during authorized use. |
| Facial animation and lip sync | Keep Automatic and Disabled under Addendum A. Explain that movement can remain visible while voice is muted. |
| Voice Chat | Show Off, unavailable with a private explanation, or enabled for this private server. Turning it off stops sending and listening. Show the destination and potential audience before opt-in. |
| Microphone Mode | Default to Voice Activation after opt-in. Offer a sensitivity control, local level preview and rebindable Push-to-Talk. A local preview never sends test audio. |
| Mute Microphone | Provide a quick wrist and menu action, including when switching to party chat. Stop sending immediately, retain listening and leave lip sync unchanged. Distinguish “Muted · lip sync active” from “Microphone off.” |
| Voice Volume and Mute Player | Adjust other players independently of resident dialogue and game sounds. Silence an individual immediately, including queued audio. |
| Block Player and Report | Block voice both ways under the server policy. Keep reporting reachable separately from blocking and independent of voice availability. Follow Addendum I for the platform reporting route. |

While speaking, show a persistent sending indicator. Distinguish waiting for speech, muted, using party chat, interrupted and unavailable states. Identify remote speakers by an accessible label associated with the correct avatar. Do not reveal another player’s age, parent-managed status or reason for a restriction. Keep captions for authored dialogue independent of player chat. Never transcribe players to create captions.

On Quest, honor the system microphone route. In a Quest LAN game show “Voice chat unavailable in LAN games. You can use Quest party chat.” Keep lip sync independently available. A controller change, tracking loss, overlay or focus change cancels a held Push-to-Talk action. Require a fresh press. Never map a talk gesture so it also spends an item or places a block. Test quick mute during a busy encounter, one-controller play and a return from an interrupted session. Keep the same actions reachable by keyboard, mouse and gamepad as those clients arrive.

## Feedback and recovery

A solo or hosting player opening Menu should see whether saving is in progress, has completed or has failed. A LAN guest should know who saves the world. In the Load World list, preserve the selected slot across refreshes. If the slot is no longer available, cancel the operation and say why. Never redirect an action to a different save.

Show the difference between an aimed block, a pending placement, and a confirmed world change. An immediate preview helps the player aim. Play final placement feedback only when the authority accepts the edit. If another player fills the space first, clear the preview and explain the refusal without losing the selected block.

A guest can read why a host-only option is unavailable. The Survival Pack and Creative catalog follow the current world mode. During a reconnect, wait for the authority to confirm that mode before restoring either view. A restricted account should never see private profile details while the interface waits for eligibility. When an invitation arrives, preserve the active world until the player chooses to leave. Addenda B, F, and I govern recovery, reachability, and access respectively.

## Project responsibilities

- **UI and UI.Toolkit** own routes, focus, labels, navigation state, and adaptable layouts. Keep rules and service decisions outside individual screens.
- **VR, Desktop, and platform adapters** supply pointers, keyboard integration, bindings, and prompts. Prefer Meta interaction on Quest and Steam Input for Steam controllers. Preserve independent Unity and OpenXR fallbacks.
- **Player, Gameplay, and Networking** expose the actions available in the current mode and return authoritative results. A shortcut follows the same path as a menu selection.

Retain the shared framework and routing decisions in [ADR 0010](../decisions/0010-ui-toolkit-runtime-ui.md). Apply the main plan’s capability policy to input providers. Reconcile older pointer guidance with the active Quest interaction model when adopting this revision. Preserve the interaction semantics in the [menu rules](https://github.com/eslutz/Blockiverse-VR/blob/e9bc4b76da85b8edde80b194a2f31b5c8251ee71/docs/rulesets/voxel_survival_menus.md) and the [Creative catalog](../../game-design/rulesets/voxel_creative_ruleset.md). Use the [player capability rules](../../game-design/player-capabilities.md) for action availability. The implementation agent chooses layouts, bindings, accessibility integrations, and validation methods.

## Electricity integration — Addendum M

Use a nonblocking coverage outline on placement and selection, with exact shared cell bounds, text and patterns for status, wire cost previews and explicit confirmation. Show water quantity, active areas, runtime, capacity, breaker state and outage cause. Campfires have no fuel control. Pairing, reassignment and reset must work seated and with one controller; cancel interrupted gestures without spending resources.

## Inspect a structure in Creative · Addendum N

The proposed [structure tools](N-structure-templates.md) use the existing selection and confirmation actions in offline solo Creative. A builder can mark a doorway, walk around a preview, rotate the design in quarter turns and inspect an invalid cell without holding a control continuously. Leave the player in control of the camera. Make the full flow usable with either controller.

Give the outline separate patterns, labels and symbols for the footprint, terrain to remove, new supports and obstructions. Allow a simplified outline and a detail view for a crowded interior. A short message such as “The bed needs a clear space on its left” should identify a reachable correction. Selecting the message highlights that spot. Preserve the selection while the author fixes it.

Follow [Creative §12.6](../../game-design/rulesets/voxel_creative_ruleset.md#126-save-as-structure) for the preview and one-step undo. A stale target requires a new preview. Cancel, lost focus and denied permission leave the world unchanged. Make outcomes readable with sound, haptics or color individually disabled.
