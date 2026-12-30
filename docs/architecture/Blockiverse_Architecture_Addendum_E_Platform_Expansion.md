# Blockiverse architecture plan — Addendum E

**Development priorities and platform expansion** · Revised December 28, 2026

Companion to Sections 1–4 and 6–9 of the *Blockiverse architecture plan*. This revision supersedes the earlier expansion sequence. Use it to prioritize work across Addenda A–J. The plan’s three friends on different devices illustrate the long-term direction. The immediate reference is one person playing on Quest.

## The decision

**Get single-player right on Quest 3 and Quest 3S. Then make an evening of local co-op dependable on those same two headsets. Windows desktop and SteamOS are the next expansion targets, with Steam Deck first among Steam hardware.**

Keep Quest playable throughout. Share gameplay rules and world data across targets. Equivalent player actions should have equivalent results. Develop the architectural boundaries as part of ordinary gameplay work. A new client, a coordinated storefront release or cross-platform multiplayer can wait until the relevant player experience warrants it.

## Order of work

| Priority | What to build or protect | Evidence that matters |
| --- | --- | --- |
| 1. Quest single-player | A complete Survival and Creative experience, comfortable hand interactions and movement, legible menus, responsive terrain, reliable saves and authored resident interactions that work offline. | On each model, play from a fresh world through a meaningful activity, interrupt it, resume it and verify progress. Use Addendum J, with G and H. |
| 2. Two Quests on one LAN | One headset hosts and one joins. Reuse the solo rules with host validation. Preserve separate personal and hosted saves. | Run Quest 3 as host and 3S as guest, then reverse the roles in separate worlds. Build together, separate, reconnect and reopen the host save. Follow B, D, F and I. |
| 3. Windows desktop | Use a conventional client to expose assumptions about headsets, hands and platform services. Support keyboard, mouse and gamepad. | Launch without a VR runtime, create and resume a local world, craft, build and navigate menus. Compare outcomes with the same Quest actions. |
| 4. SteamOS on Steam Deck | Use the shared desktop client on the first Steam hardware target. Treat handheld controls, screen size, power and suspend as design inputs. | Complete the same solo tasks without a physical keyboard, including naming a world, searching Blocks, closing the on-screen keyboard and resuming after sleep. |
| Later expansion | Add mixed-device multiplayer coverage as clients mature. Revisit docked TV play, Steam Machine, macOS, other Linux desktops, PC VR and streamed or standalone Steam Frame as separate support decisions. | Validate the actual configurations offered to players. A working desktop build cannot establish VR comfort, handheld usability or a storefront verification result. |

Windows is the recommended first engineering reference for the shared desktop client. Design for the Deck’s controller and compact display from the outset. The order expresses priorities. It does not impose release dates, require every solo defect to close before a LAN test or prevent a small desktop experiment from exposing a design mistake early.

## Boundaries worth establishing during Quest work

**Keep one action vocabulary.** A controller, keyboard or gamepad reports the action the player wants to perform. Shared rules decide reach, inventory cost, timing and permission. In a solo world those rules run locally. In a hosted world the host decides. Keep local tracking and preview feedback immediate in both cases. A solo action must work without network startup.

**Separate a player from their presentation.** Preserve a common description of intent, pose, appearance and equipment. A desktop player can express aim without inventing tracked hands. Keep Meta rendering optional and the native avatar available. Move SDK dependencies out of shared gameplay as the affected code changes. Check generated scenes, prefabs and serialized references as well as assemblies. Keep the network player compatible with a headless process.

**Separate input providers from UI.** Preserve Unity UI Toolkit, common routes, focus and actions. Let the active adapter provide pointing, prompts, text entry and feedback. Prefer Meta interaction on Quest where it meets G’s behavior, with the portable XR path available. Do not destabilize an otherwise playable Quest build to replace a provider before its behavior is verified.

**Separate process role from operating system.** A Windows or graphical Linux client needs a renderer, menus, input and a local player. A Linux dedicated server needs none of them. Remove Linux-wide exclusions from shared client code as role-specific build profiles replace them. Keep server startup independent of XR and graphics. Check for provider references in the packaged build.

**Keep data portable and permissions local.** Store game-owned values for world state and native appearance. Keep controls, comfort, display settings, permissions and account eligibility appropriate to the current player and device. A compatible save format alone does not grant another device access to a player’s progress.

## What the first desktop work should prove

Use one short scenario on Quest, Windows and Deck. Find a recipe, gather materials, craft an item, put it in a crate, quit and reload. Repeat with a Creative block search, placement and undo. Compare outcomes from equivalent starting states. Use separate local saves. Cross-device transfer, linked accounts and a shared live session are unnecessary for this comparison.

- **Windows desktop.** Preserve precise aiming, pointer capture and keyboard shortcuts. Switch to a gamepad, open a menu, change window focus and return without replaying the last input. Keep ordinary desktop play independent of Steam Input and XR.
- **SteamOS on Deck.** Prefer Steam Input where available and retain the Unity input fallback. Check small-screen readability, controller-only navigation, keyboard cancellation, suspended saves and battery-sensitive quality settings. Treat docking as a display change. It does not commit the project to Steam Machine support.
- **Delivery choice.** Preserve native graphical Linux as an architectural target. Compare it with the Windows build through Proton on actual Deck hardware using plugin reliability, control support, frame pacing, power use, suspend and maintenance cost. Choose a distribution path from evidence.

Once a second client is usable, a small mixed-device session can check for incompatible assumptions. Keep public cross-play, broader store coordination and cross-device progression separate from readiness for solo desktop play.

## Long-term commitments

Maintain the existing self-hosted Linux server and strict compatibility checks where shared changes affect them. Keep recurring multi-store release coordination, full TV layouts, other VR devices, additional hosted capacity and account portability outside the immediate Quest workload. Preserve native invitations when those platform integrations ship. Test specific hardware risks early only when they can change a near-term choice.

A Steam Frame stream depends on a working PC VR client. Standalone Frame runs on the headset and needs its own runtime, performance and plugin evidence. Treat Deck, Machine and standalone Frame verification separately. A successful stream cannot validate standalone behavior.

## Keeping the work sustainable

Choose checks according to what changed. Automate rule, save, build, dependency and compatibility checks. Reserve hands-on review for comfort, hand use, audio, legibility and recovery. Record the build, device, mode, outcome and remaining risk. Keep a known-good Quest revision available. Distinguish an experimental build from tested hardware, supported products and storefront verification.

Keep the two-seat LAN scope, including the host. Four is the current dedicated-server support limit even when operators configure more. Use measured evidence before expanding either. The project owner reviews changes to cross-play, world authority, privacy or native avatar availability. Implementation agents own the detailed design and validation within those decisions.

Follow [ADR 0007](https://github.com/eslutz/Blockiverse-VR/blob/main/docs/adr/0007-self-hosted-dedicated-server.md) for server separation and [ADR 0010](https://github.com/eslutz/Blockiverse-VR/blob/main/docs/adr/0010-ui-toolkit-runtime-ui.md) for UI Toolkit. Apply Addendum G when reconciling older pointing rules. Addendum C governs compatible releases for the platforms actually in use.
