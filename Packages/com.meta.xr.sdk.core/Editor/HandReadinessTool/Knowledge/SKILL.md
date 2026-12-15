---
name: device-readiness
description: Audits a Unity project for Meta VR Glasses readiness — input that needs hand tracking, gameplay that eye gaze could improve, and content a narrower field of view would clip — and applies the fixes only when asked. Powers the Device Readiness Check and applies when the user asks about device readiness, hand tracking or eye gaze in a Unity app, OVRInput replacement, ISDK adoption, or head-locked UI clipping.
---

# Device Readiness

Meta VR Glasses are controllerless and have a narrower field of view than Quest. Readiness covers three things: every interaction works with hand tracking, eye gaze where it would add something (the developer's choice), and important content stays visible in the narrower view. Most Quest projects were built controller-first, so find every controller dependency, work out what it is *for*, and map it to a hand interaction in the stack the project already uses. Keep controllers working: the goal is dual-mode, where hands alone can finish the whole experience.

**Docs over memory.** Take API names and design values from the Meta docs: `metavr docs search "<topic>"`, then `metavr docs fetch "<path>"`. Paths in this skill that start with `documentation/`, `design/`, or `essentials/` are those docs pages, not local files; without the CLI they are Markdown at `https://developers.meta.com/vr/llmstxt/<path>`. Start from `essentials/getting-started-with-hands-and-eyes.md`; the design rules are in `design/hands-best-practices.md` and `design/eyes-best-practices.md`. Related skills install with `metavr skills install <name>`, or `--all` for every Meta skill, including the Meta XR Operator set: `hz-unity-meta-interaction-sdk` (every Quick Action), `hz-unity-meta-core-sdk` (project settings), `hz-xr-simulator-control` (simulated headset).

## Audit or migrate

- **Audit** (the default, and what the Device Readiness Check asks for): scan, then write the report below. Don't modify the project.
- **Migrate** (only when asked to apply changes): audit first, then read `references/migration.md`, `references/porting-parity.md`, and `references/hand-input.md` before editing — they carry the setup calls and SDK names, written for Interaction SDK and Core SDK projects — apply the fixes, measure the field-of-view candidates (`references/fov.md`), and prove the changes at runtime with `references/verification.md`.

## Step 0: Identify the interaction stack

Recommend changes in the stack the project already uses. `Packages/manifest.json` usually settles it; open the rig prefab only if it doesn't.

| The project uses | Recommend |
|---|---|
| Meta XR Interaction SDK (`com.meta.xr.sdk.interaction*`, or the All-in-One `com.meta.xr.sdk.all`) | Extend ISDK, set up with the Interaction SDK Quick Actions. |
| Meta XR Core SDK (`OVRCameraRig`, `OVRInput`) without ISDK | Add ISDK and set it up with the Quick Actions (`GameObject > Interaction SDK`, or `QuickActionsAPI` from an editor script). |
| XR Interaction Toolkit, or its own OpenXR rig | Stay in that stack: XR Hands, XRI hand interaction, `XRGazeInteractor`. Offer ISDK only as an option. |

Name the stack in the report and phrase every recommendation in its components. Component names below are ISDK; `references/stacks.md` maps them to XR Interaction Toolkit and lists the settings that turn hands and eyes on.

## Step 1: Scan in one direct pass

Run these searches yourself, read the files they hit plus the main rig prefab or scene, and write the report. Don't split the audit across sub-agents or open every scene and prefab — the extra coverage rarely changes the findings and multiplies the cost.

```bash
grep -rn "OVRInput\.\(Get\|GetDown\|GetUp\)\|OVRInput\.Button\|OVRInput\.Axis" --include="*.cs" Assets Packages
grep -rn "XRGrabInteractable\|XRRayInteractor\|XRDirectInteractor\|Input\.GetButton\|Input\.GetAxis\|Input\.GetKey" --include="*.cs" Assets Packages
grep -rn "Grabbable\|IGrabbable\|OnGrab\|OnRelease\|Raycast" --include="*.cs" Assets Packages
grep -rn "ControllerRef\|HandRef\|Handedness\|SetControllerVibration" --include="*.cs" Assets Packages
grep -rln "GazeInteractor\|GazeInteractable\|OVREyeGaze\|XRGazeInteractor" --include="*.cs" --include="*.prefab" --include="*.unity" Assets Packages
# Field of view: screen-space canvases, and content attached to the head
grep -rln "m_RenderMode: [01]" --include="*.prefab" --include="*.unity" Assets
grep -rn "CenterEyeAnchor\|centerEyeAnchor\|Camera\.main\.transform" --include="*.cs" Assets
```

Three things a first pass usually misses:

- **Input buried in gameplay logic.** A raw `OVRInput` read deep inside a behaviour reads 0 with hands and silently breaks that one mechanic. Triage every hit: gameplay input → convert; haptics target → leave it (it no-ops) and add a visual or audio cue; debug hotkey → leave and note it.
- **Player-facing affordances.** Prompts, tutorials, hints, localization tables, and button glyphs that say "Trigger", "Grip", "press A/B/X/Y", or "thumbstick" — including text that scripts set at runtime on `TMP_Text`.
- **Serialized wiring.** Most of what breaks hands lives in scenes and prefabs, not C#: which interactors and interactables exist, pointer-routing modules, the reticle's layer and material, EventSystem modules, layer masks. Inspect the relevant `.unity`, `.prefab`, and `.asset` files.

## Step 2: Check each issue class

Report every class that applies. Adding hand interactors is necessary but not sufficient: the controller path already made pointing, grabbing, and clicking work, so for each interaction find the link the hand side is missing.

| Issue | Look for | Fix |
|---|---|---|
| Controller input | `OVRInput`, XRI controller actions, or legacy `Input` driving gameplay | A hand input beside each controller read, best kept in one shared provider (`references/hand-input.md`) |
| Use or fire | A trigger or button that fires, shoots, or uses a held item | Pinch, separate from grab, acting on the intended target (`references/hand-input.md`) |
| Grabbables | Objects with only `GrabInteractable` / `DistanceGrabInteractable`, which hand grab interactors can't select, even when the rig has them | Add a wired `HandGrabInteractable` to each; both halves must exist (`references/porting-parity.md`) |
| Handedness | The acting hand resolved through `ControllerRef` only — throws with hands | Accept `HandRef` too (`references/porting-parity.md`) |
| UI clicks | Hand ray or poke with no pointer-routing module (`PointableCanvasModule`); near panels with no poke | Match the controller path's routing; poke for near UI, keeping the ray (`references/porting-parity.md`) |
| Reticle | Hand cursor behind the UI, often an `OVROverlay` layer | Fix the layer, not the material (`references/porting-parity.md`) |
| Far targets | A controller ray at distant objects or panels | The hand ray; where the project has a gameplay use for gaze, suggest look and pinch too (`references/gaze.md`) |
| Affordances | Controller words and glyphs in prompts, tutorials, hints, and localization tables | Choose wording and glyphs by the active input mode at the data layer: modality-specific localization keys and glyph assets, refreshed when the input mode changes, not strings rewritten in place (`references/porting-parity.md`) |
| Haptics | Vibration as the only feedback | Keep the call; add a visual or audio cue |
| Menus and system gestures | Pause or menu only on a controller button, or a palm-up gesture with a loose pose test | A gated gesture: ignore pinching or gripping hands, require a deliberate pose held briefly, then cool down (`references/porting-parity.md`) |
| Held items | Hide or drop logic keyed to controller tracking; a grip offset tuned to the controller pose, so the hand floats off or clips through the item | Check hand tracking too, with loss cancelling the hold; author hand grab poses that fit the item's shape rather than hiding the hand (`references/porting-parity.md`) |
| Passthrough hands | Opaque hand mesh over the real hands in mixed reality | Configure the hand visual for hands mode (`references/porting-parity.md`) |
| Tracking loss | Hand reads without a tracked and confidence gate, or loss treated as release | Gate, and cancel once loss outlasts a short grace period (`references/hand-input.md`) |
| Movement | Thumbstick locomotion and turning | Hand-ray teleport or microgestures (`references/stacks.md`) |
| Manipulation | Two-hand grabs, thumbstick rotation, or button scaling still on controller input | A hand grab on each hand; direct rotation; two-hand transformers |
| Field of view | Head-locked UI (screen-space canvases, UI under the camera or center eye), and cues placed off to the side that players are meant to notice | List them as candidates; measure and move them only when migrating (`references/fov.md`) |

Project settings — hand tracking support and, where gaze is adopted, eye tracking support and the OpenXR Eye Gaze Interaction Profile — are covered by the Meta XR Project Setup Tool's rules; point to them instead of repeating their findings. The eye tracking permission is requested at runtime, not set, so check that request wherever gaze is used.

**Gaze opportunities** are suggestions, not issues, but always report them. Look for gameplay where knowing where the player looks would add something — characters that notice attention, choosing among many targets, inspecting objects, aim assist. Where the project has such a use, suggest eye gaze for it, and look and pinch for its UI and far targets, since both run on the same eye tracking permission. Note with the suggestion that the player must grant that permission at runtime, separately from hand tracking. If the project has no such use and UI is the only candidate, the hand ray is enough: mention look and pinch as an option without recommending it. The developer decides (`references/gaze.md`).

## Step 3: Prioritize

- **High** — core gameplay on controller APIs (grab, shoot), and anything that blocks the core experience with hands, such as a required menu hands can't click or an invisible reticle.
- **Medium** — secondary interactions (thumbstick scrolling, ray UI navigation).
- **Low** — improvements to code that already works with hands (hover feedback, audio cues, two-hand support), and gaze suggestions.

ISDK components being present and raw controller reads absent don't make a project hand-ready: objects can still be un-grabbable, UI deaf to hand clicks, the reticle hidden. Call it hand-ready only after the runtime checks in `references/verification.md` pass.

## Output format

1. **Project summary** — type of project, core mechanics, interaction stack.
2. **Readiness score** — the share of applicable Step 2 rows that already pass; score behaviour, not component presence.
3. **Required changes** — prioritized; for each, what was found (files, classes), what to change, the pattern or Quick Action in the project's stack, and complexity (Low / Medium / High).
4. **Affordance and feedback updates** — controller wording and glyphs to replace, and haptics that need a visual or audio equivalent.
5. **Field of view** — head-locked UI and peripheral cues to measure, unmeasured.
6. **Gaze opportunities** — gameplay that gaze would improve; where there is any, suggest gaze for it and look and pinch for UI and far targets, with the permission it needs. The developer decides.
7. **Quick wins** — easy, high-impact changes.
8. **Migration risks**.

## References

Open a reference only when a finding needs it. To migrate an ISDK or Core SDK project, read `migration.md`, `porting-parity.md`, and `hand-input.md`; open another only for an issue it owns.

| Read | When |
|---|---|
| `references/stacks.md` | The project isn't plain ISDK, or you need the settings for hands, eyes, or simultaneous hands and controllers |
| `references/porting-parity.md` | Grabbables, handedness, UI routing, reticle, affordances, system gestures, held items, passthrough hands (ISDK examples) |
| `references/hand-input.md` | A script reads input directly: pinch, tracking loss, edges, controller-to-hand patterns, a shared dual-mode provider |
| `references/gaze.md` | Eye gaze: look and pinch on UI and objects, gaze in gameplay |
| `references/migration.md` | You are applying the changes (ISDK and Core SDK steps) |
| `references/verification.md` | Proving a change works: hands mode, XR Simulator, Meta XR Operator, acceptance checklist |
| `references/fov.md` | Field of view: the audit's quick scan, and measuring when migrating |
