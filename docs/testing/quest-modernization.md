# Quest modernization and desktop validation

December 2026 • Local review of the Unity game, Linux server and Android build.

For the active controller, menu and packaging checks use the
[paired walkthrough](paired-quest-walkthrough.md) and
[interaction contract](../rulesets/voxel_survival_menus.md). The dated findings,
controls, environment settings and screenshots below document earlier builds.

Use this page to connect the changes to their checks and to the remaining GitHub
work. [Environment and gait](environment-effects.md) has the replay instructions,
measurements and limits for sound, motion and weather. [Editor tooling](meta-xr-simulator-and-mcp.md)
records the simulator setup, embedded SDK patch and removal criteria.
All captures, builds, diagnostics and negative test copies stay out of source control.

## Results on December 13, 2026

The repository test script ran EditMode and PlayMode in an isolated Windows checkout.
PlayMode used the graphics device. Unity discovered all ten expected assemblies.
All **2,138 EditMode tests** (including one Addressables package example)
and **244 PlayMode tests** passed. There were no skipped or inconclusive
tests. The standalone Linux client visits, controller checks and environment
recordings are separate checks with different units.

| Check | Result | Evidence |
| --- | --- | --- |
| Controller and inventory | 226 checks passed | 55 Survival, 44 Creative, 42 grip samples, 38 focus and teleport, 13 deep-water arrival and 34 save and return. See [controller replays](#replaying-both-controller-choices). |
| Environment | 1,230 checks passed across six routes | [Effect-by-effect results](environment-effects.md#what-changed-and-how-to-check-it) include the failures seen before the changes. |
| Recorded gameplay | 602 checks and 236 UI inputs in eight simulator recordings | Boot, both modes, inventory, recipe pin, tools, storage, damage, death, flight and save recovery. See [crafting across worlds](#crafting-across-worlds) and [Swing and journal audio](#journal-sounds-and-mining). |
| Shared world | [Host and guest](#two-boot-instances) completed both connections | Verified authoritative Survival mode, late edits, remote pose fallback, inventory, collection, placement and save recovery. |
| Local server | Build, cold restart, translated port and matching port passed | The [desktop client](#linux-client-and-server-compatibility) connected on each port. Both runs ended with no players. |
| Android | Development build, signature and archive checks passed | [Meta Project Setup](#reviewing-meta-project-setup) has six open items. |
| Build settings | No stale preloads or changed versions after export | Both targets preserved their settings. [Android rendering](#checking-the-serialized-build-settings) includes all 21 runtime entries. [Signing checks](#protecting-android-signing-data) used synthetic values. |
| Editor data | No fixture markers in either player | [Player boundary check](meta-xr-simulator-and-mcp.md#checking-the-player-boundary) covered the resource files and all 53 Addressables bundles on each platform, including unpacked data. |

These results cover local builds. They exclude hosted CI, Meta dashboard
state, store submission and physical devices. Issues #337, #316, #320 and #340 were closed with owner approval. The [release checklist](../store-submission/checklist.md) retains the controller and mirror hardware checks.

## Findings that changed the game

| Finding | Change | How to verify it |
| --- | --- | --- |
| A session could save another world's terrain after losing its owner. | Save and load check the world, player and inventory together. A pending write finishes before switching files. | [World replacement](#world-ownership-during-host-and-guest-transitions) exercises pause, autosave, quit and manual save. Seed 4401 must never turn into 6401. |
| A stale tracked position could authorize pickup, and one kiln could confer access to another. | Check the latest live pose, exact station, current visit and inventory before accepting a command. | [Host and guest transitions](#world-ownership-during-host-and-guest-transitions) include tracking loss, late reports and two identical stations. The [server notes](../server/security-posture.md) describe the remaining trust in a client. |
| SDK build hooks could copy editor credentials into players. | Skip automatic injection, exclude saved editor fields from player serialization and test the packed data. | Use the [harmless fixture](meta-xr-simulator-and-mcp.md#checking-the-player-boundary). Keep any previously unverified builds private. If a build containing credentials was distributed, revoke those credentials. |
| Additive scenes and disabled components could adopt unrelated clocks, menus and equipment. | Bind systems to the owning session and detach listeners when the owner goes away. Keep effect and audio lifetimes tied to the view. | [Scene ownership](#scene-ownership-and-movement), [menu focus](#system-menus-and-focus) and [detached rigs](environment-effects.md#quieting-a-detached-rig). |
| A fixed fraction of a slow step could trigger sound too early. The Dunes route missed all 45 expected surface sounds. | Cap the lead time within the shared gait cycle, guard against duplicate contacts, sample the supporting surface and its cover, and keep Smooth level. | [Pace measurements](environment-effects.md#pace-replay-results) pair contact events with recorded audio and camera movement. |
| A water teleport could leave the player falling underwater. | Choose a capsule-safe landing from the live waterline and clear inherited velocity. | [Water arrival](#system-menus-and-focus) tests floating, deliberate dive, return and splash count. |

## What a player can do

1. Open **Settings → Play**. Try Light and Dark at each end of the UI scale.
   Change the time of day and restart. Verify the choice stays put.
2. Select the button on a turned wrist or press Menu. Point at each Belt row and
   open Pack. Inspect a name and move a stack. Aim either controller at a
   block. Grip mines, Trigger uses or places and physical Swing is optional.
3. Call a drop with Grip or walk near it for automatic collection. The latter
   keeps the selected item. Drink a flask and verify the empty flask stays
   in the same slot. Repeat when tilling consumes clean water.
4. Pin a recipe and check the wrist while gathering ingredients. Try a placed
   crate, station and shared storage. Verify the selected stack and destination
   before and after closing each panel.
5. Select one-controller play on each side. Try the [menu controls](../rulesets/voxel_survival_menus.md)
   and [flight controls](../rulesets/voxel_creative_ruleset.md). Centre the
   stick before changing functions. A grip press always remains a world action.
6. Place a Mirror Pane and face it within six metres. The nearest visible
   face shows the player's full body. A block body follows the tracked pose
   when the optional Horizon profile cannot load. The mirror shows one local
   player in both solo and network games. Leaving the view stops its updates.

### What the checks establish

- `FieldJournalPlayModeTests` loads the Boot scene and verifies live data,
  wrist input eligibility, focus, recipe changes, layout at multiple scales, theme
  persistence, menu routing, world storage, station use and removal.
  `JournalSlotNames` owns hover and focus separately from selection.
  The [UI decision](../adr/0010-ui-toolkit-runtime-ui.md) describes how this
  fits the existing world-space UI Toolkit hierarchy.
- The catalog covers 141 item icons. Held items use 49 authored models, 44
  block meshes and 48 meshes shaped from the remaining art. Local and remote
  hands use the same presentation rules. Paletin Bar uses its own silver and
  mint ingot icon and mesh. The original dessert illustration and temporary
  Ironroot tint have been retired.
- `EquippedToolPlayModeTests` checks rapid hand and slot changes, grip pickup
  and a separate use press. Desktop XR captures also cover the two palettes,
  a live slot, a pin, the one-hand guide, the mirror, a dropped and recovered
  mallet and use of one bandage from a stack of four.
- `EquippedToolReplicatesFromTheHostInventoryThroughLateJoinAndDespawn`
  uses a host, a player and a late observer. It starts the observer without
  the item catalog, then supplies it after the selected bandage is replicated.
  Check that the item appears, turns with the selected hand, recovers if its
  rendered object disappears, and clears when the slot or player leaves.
  The artwork retry runs at most twice per second while an item is missing.
- EditMode exercises blocked reach, capacity, duplicate tool kinds, durability,
  filled containers, protection and expiry, rollback, saved drops and
  restoration. The feedback and movement readers replace nonfinite preference
  values with each setting's configured default. Invalid hand and locomotion
  choices fall back to supported values. Every writable comfort and feedback
  property is tested on its own across a fresh profile load. Pause before
  startup cannot write defaults over a saved profile.

### Saved-world cover and pointer stability

The controller replay exposed an orphaned day number on Pause. The journal
now gives the world name its own line. The second line keeps mode and day
together, and the save confirmation uses body text. In the Boot PlayMode
test, show **Foxglove Meadow** on day 105 in both themes. The two-line cover
must fit, and the Resume button must stay within one panel pixel of its
original position as the save message appears.

`FieldJournalPlayModeTests` measures elements in the panel's own coordinates.
The world-space checks separately compare the outer document edges at 85%,
100% and 135% scale. Check the actual rotated note after changing from
planks to a Glowwick to a Bellows Forge. Its right edge must stay within
0.25 panel pixels of the parent edge. The day panel and health share their
left edge, with room before slot 1.

### Title access notice

The [platform startup](../../Assets/Blockiverse/Scripts/MetaPlatform/BlockiversePlatformStartup.cs)
distinguishes a pending request from a timeout or failed request. An
unsuccessful check leaves local play available and profile services off.
The title shows a short notice. Creating a world or failing to save takes
priority. The notice returns when that message clears and disappears on a
successful retry. The tests use synthetic failures. They do not grant
entitlement or change live age data. Check the first request time and the
signed-in result on the intended build before distribution. See
[Meta's security recommendation](https://developers.meta.com/vr/resources/vrc-quest-security-1/)
and [Unity entitlement guidance](https://developers.meta.com/vr/documentation/unity/ps-entitlement-check/).

### Crafting across worlds

1. Start a new Survival world from Boot, gather a Branchwood Log and open
   Handcraft. Make six Work Planks. Confirm the message appears and the
   stack can be held. Page forward and back. The finished message clears.
2. Save and return to Title. Start another Survival world without quitting
   the game. Gather one log and open the same recipe. Expect one log, no
   planks and no result from the previous world. Craft once and expect one
   confirmation for six planks. Repeat with the other journal theme.
3. The desktop replay **Two fresh starts** covers both worlds followed by
   a Creative flight. Compare the second recipe before the craft at 2:52
   with its confirmation at 2:57. All 101 checks and 44 UI actions passed.
   The earlier run showed a finished craft before producing any planks.
   The inventory instance outlived the world. A completed message now
   belongs to a single visit, page and recipe.

The EditMode and Boot regressions both reproduced the old behavior before
the fix. In a guest session, leave and reopen a craft while waiting for
the host. The journal must still block duplicate work. Crafting, inventory
and crate screens use the sync’s pending requests. A reconnect invalidates
old requests and allocation skips zero, live requests and IDs still in the
expiry queue, including when the unsigned counter wraps.

### Journal sounds and mining

Run `JournalAudioPlayModeTests`, `FieldJournalPlayModeTests` and the Swing
cases in `MultiplayerSessionPlayModeTests`. Open both themes and visit all
three Comfort pages. Measure only the visible page. The mining selector
belongs on the third page and keeps its 64-pixel minimum. Move between
hotbar slots by pointer and then focus. Selection stays visible after exit.
The name disappears and neither hover nor focus should produce a sound.

In a new Survival game, approach a Branchwood Log with empty hands and
use Swing. A full-speed strike earns 64 ticks. Let the hand follow through
across the HUD. A UI crossing cannot earn another strike or extend the
1.25-second deadline. The four-contact replay showed 64, 128, 192 and a
single harvest at 256. Choose Trigger in Comfort, return and hold to gather
a second log. Trigger retains its original 257 ticks. Craft six planks,
move a stack into a crate and recover it. Close the crate and save to Title.
Check the stack count, tool state and sound after the host acknowledges
each change.

The December 13 run matched all 66 interaction sounds from the live game
mix to the exported audio. It exercised 18 of the [31 journal and world
cues](../audio/audio-asset-manifest.md). Check remaining actions with the
automated tests and the sound catalog. Listen separately on Quest before
deciding on the final balance. The recorded mix uses paper and wood for
frequent controls and glass for successful crafts and player connections.

### Replaying both controller choices

Use the [isolated simulator setup](environment-effects.md#reproduce).
With the editor closed, copy both `BlockiverseEnvironmentReview.cs` and
`BlockiverseControllerReview.cs` from `scripts/unity/review/` into the
disposable project's Assets directory. Use `HandsSurvival` for the first
`$run` and `HandsCreative` for the second, in separate editor launches.
Use a fresh record directory for each. Archive it before repeating a run.
The environment recorder also isolates these routes from the interactive
editor’s remote agent. XR Operator still uses its own desktop API layer.
Remove both copied files and their generated meta files after testing.

The [input sequence](../../scripts/unity/review/controller_scenarios.py)
sets the simulated head and controller poses, including the aim ray.
After **Title → New World**, a fixture prepares a level lane, selects
one hand with the normal comfort settings and sets snap turns to 45°.
It exercises the other stick first, then walk, sprint, release, jump,
landing, crouch, both turn directions and the edit toggle. Grip is
released before the modified button to check for a leaked base action.

The December 13 replay passed **55 Survival and 44 Creative checks**.
In Survival, test hotbar stepping, put a bandage in slot zero and call
**Drop One**. Take it at arm's length with the left grip. On the right,
aim from farther away. Grip alone must leave it on the ground. Add the
trigger, then release and press it again to use the bandage. Raising the
tool hand must leave the bandage clear of the wrist controls. In Creative,
use two taps to start flight, climb, fly forward, descend and land.

For both modes, pause and return, then open Screens. The fixture converts
the centre of a live button from local UI pixels into a floor-space aim
point. Wait for the target's pointer-enter event before pressing the
trigger. A miss fails without selecting another action. Confirm that
Inventory or Blocks opens. In Inventory, aim at the Reedwood Mallet in the
third slot. Expect its name on hover. Select it and move the ray to **Hold**.
The rim stays selected, the name clears and the durability stays visible.
Press **Hold** and verify the mallet appears in the active hand back in the world.

Compare each check with its recorded frame in `events.tsv`. The recorder
captures the held bandage, the highlighted row and the opened screen.
These tests establish input routing and visible outcomes in the editor.
The simulator replays begin with the chosen controller configured.
They leave physical reach, comfort and a complete one-handed first
session unmeasured.

`ControllerAccessPlayModeTests` covers the first launch separately.
It loads Boot with one simulated input device and the opposite hand saved.
Check the opening Comfort panel, the working ray's trigger binding, both
hand choices, the Controls screen and the transition to Title. The suite
uses UI Toolkit navigation and click events for the controls. If tracking
is unavailable for the selected hand, the other controller may point at a
menu. It must never take over world editing without an explicit hand change.

The same suite cycles through 32 hand and controller changes. Previously
the number of live input references grew from 34 to 162. Expect no growth
after warm-up and verify that teardown releases the runtime references
while leaving the authored assets available. Standalone test rays must
use scene-local services. On the next Boot load expect a single active
EventSystem and XR Interaction Manager.

### Checking grip alignment

Repeat the same setup with `AfterGrip`. The fixture selects a representative
model from each of the seven tool families in each hand. The controller
points straight ahead. In Unity the converted [OpenXR grip](https://registry.khronos.org/OpenXR/specs/1.1-khr/html/xrspec.html#semantic-path-standard-pose-identifiers)
runs along local +Z. The model's +Y handle axis must align with it. The
interaction ray keeps the aim pose. Both hands and remote players use the
same pivot and scale. Wide spades and tillers span the palm.

Check three distinct samples per loaded model and hand. The recorder
projects the eight corners of the imported mesh bounds into the left eye.
At these poses the box must be in view, at least 18 cm in front of the eye,
less than 70% of the viewport width and less than 85% of its height. These
are regression limits for this fixture. They do not set a player's reach.
`BeforeGrip` records the same measurements on the old presenter without
requiring a passing result.

The December 13 comparison went from **0/42 to 42/42**. The closest box
corner across the corrected models was 30.25 cm in front of the eye. The
mallet changed from 8.41 cm to 34.64 cm. All 14 paired grip positions and
aim directions matched. EditMode checks the imported geometry of all 49
models. PlayMode also checks the hand switch and late observer.

### Tool visibility at dusk

All 49 tools use the same texture for base color and direct emission. This
keeps the atlas detail at the same 0.12 contribution as the handheld
silhouettes without indirect lighting or another scene light. URP 17.7
validates `RealtimeDirectEmission` on import. Enabling only the shader
keyword failed on reload. `EachToolLoadsOneTexturedMeshAtItsGrip` checks
both after a separate editor launch.

Compare the mallet at 18:00 during heavy rain. In the 840 × 880 left-eye
capture the median luma of the head rose from 2.1 to 19.8 on a 0–255 scale.
For a repeatable sample, use 45 × 44 pixels starting at (590, 354) from
the upper left and RGB weights 0.2126, 0.7152 and 0.0722. This compares
image files. Headset display output and the cost of a second texture
sample on mobile remain unmeasured.

For the Android build, extract each equipped prefab bundle from the APK
using the editor's WebExtract. The serialized materials had a nonzero
base texture in all 49 bundles. In the previous build none shared that
texture with the emission map. The new build used the same texture, the
`_EMISSION` keyword and the 0.12 tint in all 49. This verifies the packed
material data. The desktop captures establish its rendered appearance.

### Scene ownership and movement

- `BootLocomotionAndInventoryShareTheSceneWorld` reads the serialized Boot
  scene. The slot screens follow their UI host even when attached to a wrist
  or the camera. The item presenter, vitals, input and menus share one
  survival session. Sound and visual feedback follow that player's world.
  The motion bob and footsteps reference the same gait cycle.
- `WristShortcutsFollowTheSupportHandAndNeverCoverASingleController`
  switches hands while an unrelated rig is active. It checks controller
  selection, loss and return of tracking, the support wrist collider and
  continued visibility of health and stamina.
- `AdditiveWorldCannotReconfigureAnotherWorldsSunOrClock` loads Boot and
  MultiplayerTest together. They have identically named suns. Verify that
  each keeps a distinct lighting controller and clock across repeated setup.
- `RigTransitionPlayModeTests` exercises interrupted and overlapping moves,
  a destroyed overlay, a paused clock, a camera below the floor and a temporary
  rig. The fade follows the player's camera just beyond its near plane.
  Disabling the transition clears the overlay. Removing it releases only the
  canvas it created. Saved positions and fall resets follow the player whose
  capsule owns the vitals. Confirm actual visibility and comfort separately
  from the desktop timing and ownership tests.

### System menus and focus

On Android the rig combines Unity pause and focus callbacks with OpenXR
session focus, user presence and the system keyboard. The keyboard keeps
its current form. The HUD enters Pause until the player chooses Resume.
Read [Meta's focus guidance](https://developers.meta.com/vr/documentation/unity/unity-focus-awareness/)
and [app lifecycle](https://developers.meta.com/vr/documentation/unity/unity-lifecycle/)
alongside the [menu rules](../rulesets/voxel_survival_menus.md#67-pause-menu).

Run the following PlayMode tests with the desktop XR simulator. They feed
the rig the independent availability signals. These tests do not open the
Quest system shell or claim to measure physical removal events.

- `ToolkitKeyboardPlayModeTests` loads Boot and opens New World. Re-tap the
  name field, move to Seed in the same frame, detach and reattach the
  field, and close and reopen the form. Only a deliberate return to a
  focused field should restore that field's focus. The system keyboard
  stays under UI Toolkit control.
- `DisabledMenuStopsListeningAndReenablingDoesNotDoubleTogglePause` and
  `RemovingAnOldMenuCannotClearTheCurrentRoute` check input ownership.
  Disabling the current menu blocks world input and preserves pause.
  Destroying a superseded menu leaves the current route intact. Destroying
  the last one releases pause and leaves world input off. The EditMode
  check `RegisteringAndRoutingBeforeStartCannotPauseALiveWorld` covers a
  preview scene that has not started yet.
- `MetaAvatarPlayModeTests` uses an editor provider to test overlay
  suppression, stop and restart, removal and replacement, and stale
  streams. Verify both fallback visibility and refusal to supply a profile
  ID or recording while the local presenter is unavailable. The mirror and
  network relay look on the player's tracking rig. A camera in another
  additive scene must never supply a different person's data.
- `SessionInterruptionKeepsTheOpenFormAndPausesAnOfflineWorldUntilResumed`
  checks the active screen, fallback hands, rays, movement gate, overlapping
  interruptions and an explicit advance of the clock before and after Resume.
- `HostInterruptionStopsLocalActionsButKeepsTheSharedClockRunning` opens LAN
  from Title with discovery off, hosts on loopback and checks that the same
  host is still listening and advancing time when input returns.
- `OverlayCancelsTeleportAndRearmsOnlyAfterActiveControlsAreReleased`
  holds an arc open and submits a destination immediately before the overlay.
  The stock provider moved the origin **3 m** on the next frame. Check that
  the origin stays put within 1 cm, that input stays off while the trigger is
  down, that loading cancels a pending move, and that a fresh 2 m move works.
  Repeat with an unused stick displaced in one-controller mode.
- The [dedicated server replay](#linux-client-and-server-compatibility)
  also tests a focus cycle on a reconnected guest. The client must keep its
  current ID, authenticated connection and snapshots.

For the in-game replay, follow [the controller setup](#replaying-both-controller-choices)
with `FocusCycle` as the run name. The fixture starts a private Survival world,
sets a level path and uses the normal restore path to equip a Reedwood Mallet.
A held thumbstick must acquire the current patch of terrain, even when the
ray was enabled after the press. A ring shows the footprint of a valid landing.
The original arc was visible on both hands but failed to select the ground.
Every release left the player in place.

1. Aim with each hand and compare the ring centre with the ray hit. Check the
   tool in hand and the first slot on the belt. Interrupt the session before
   releasing the stick. Switch from lost focus to an absent user. Check that
   the origin, clock and landing count stay fixed, and that both rays, hands,
   held tool and ring stay hidden.
2. Simulate focus returning with the trigger held. Release it to recover the
   pause controls. Resume with grip and stick click. The next stick deflection
   must select a new destination. Release once to move there.
3. Aim left towards Meadow Turf and right towards Graystone. Check one contact
   on the same frame as each arrival and no walking step. Compare the recorded
   mixer waveform to the actual variant. The second hand uses Reduced
   Particles. Finally land on deep water and check for one splash and no
   footstep or dust. `events.tsv` links each frame to the listener recordings.

The PlayMode test `HeldTeleportCanAcquireAndChangeTerrainThenLandOnRelease`
delays the appearance of a destination, crosses a chunk boundary and moves
a low ceiling and a wall into view. Both obstructions invalidate the target
without moving the player. The player can aim again as soon as a standing
capsule fits. `TeleportLandingPlayModeTests` checks the ring of dust at the
feet, the lifetime, the reduced count and reuse of the same particle slot.

### Alpha 56 locomotion regressions

For **A56-50**, run `TeleportLandingPlayModeTests`, `BlockiverseRigPrefabTests` and
`HeldTeleportCanAcquireAndChangeTerrainThenLandOnRelease`. Check both move-hand
assignments. The XRI projectile uses 8.5 m/s, 12 m/s² and 32 samples. Aim at
level ground, a vertical face, an animal and a low overhang. Only a valid
destination gets the body-radius ring. An invalid contact gets a broken line
and a cross. Move a player onto the destination and unload a previously valid
surface before release. Neither case may move the player. On cancellation the
entire guide disappears.

Run the input fixtures in `BlockiverseInputRigActionPlayModeTests` with
`ControllerSchemeTests`. Use simulated devices for these checks.

* Arm a teleport on a visible surface. Move the tracked controller behind
  the head, return it to view with the stick held and then release. Expect
  no motion. Repeat with a turn away before release, a changed input
  context and a ceiling inserted between release and XRI body movement.
  Only a fresh, visible aim and release may land. Check deep water as
  well as terrain. The water surface and the final body height differ.
* Separately inject rotation-only tracking and a session interruption.
  Restore tracking with a held control. Require a tracked neutral sample
  before a new movement. An out-of-view controller can still be tracked,
  so the behind-the-head case alone cannot establish recovery.
* For Smooth, sweep both directions between neutral and full deflection.
  Verify continuous onset and immediate stop on release. Check actual XRI
  yaw increments against elapsed time at 45, 60 and 120 degrees per second.
  Check that Snap still turns once per push and remains the default.
  Real headset comfort needs separate verification. Keep Snap for the
  current walkthrough and avoid repeating the uncomfortable test.

The opt-in development trace described below records `locomotion` events
for aim, release and cancellation. A `smooth_turn` sample records stick
input, normalized demand, configured speed, frame time and origin yaw
before XRI movement. Compare each yaw with the next frame. Disable tracing
before measuring sustained performance.

The first successful two-hand `FocusCycle` replay moved 3.83 m and 7.14 m.
The later 36-check run matched the selected soil and stone attacks at 0.984
and 0.990 respectively. It also exposed a gap in the original water checks.
A single splash and a transition into swimming could still leave the
player underwater. The recorded origin fell **2.05 m** after arrival with
passive sinking off. The submerged loop started without a dive.

Use the same setup with `WaterArrival` for a dedicated pool replay. The
fixture builds the pool and puts the player on the rim. The right stick aims
at the surface and releases through the real XRI provider. Check the
`tread` rows for base and eye height, vertical velocity, gravity lock,
torso and head immersion, underwater view, blend, sound, bubble emission
and passive sinking, in that order. The 13 checks passed on December 13.

- For at least two seconds, keep the controller neutral. The eye stayed
  **0.59 m above the pool**, with no measured drift at 0.1 mm precision.
  One splash reached the listener with a 0.995 attack match. There was
  no dust, footstep, underwater tint or submerged loop.
- Hold B to descend. The logged velocity reached −1.2 m/s and settled at
  zero on release. Eye immersion started the sound and fog, with bubble
  emission at 3.5/s under Reduced Particles. Hold A to return at up to
  1.0 m/s. The loop, fog and emission cleared without a second splash.
- Compare `PoolAim`, `PoolArrival`, `PoolDive` and `PoolReturn` with the
  listener WAV. The [environment checks](environment-effects.md) include
  normal bubble density, moving strokes and disabling the water view.
  `DeepWaterTeleportArrivesTreadingWithoutAnInvoluntaryDive` reproduces
  the release in PlayMode. `FluidSubmersionEditModeTests` also covers
  other player heights, shallow floors, a moved surface and shelf corners.

### Feedback and height reset

For **A56-37**, run `ToolkitContactCoalescesCrossingsAndPrioritizesOneActivationOnTheCorrectHand`
and both single-controller Settings walks. Check that a button crossing
produces a short tick, hovering stays quiet and one click gives one stronger
pulse. `GripStartsMiningWithSwingEnabledAndCancelsAfterAimGraceOrSlotChange`
checks progress impacts at least 400 ms apart while work advances. A successful
harvest gives a distinct completion pulse. Verify both hands on a headset at
ordinary, reduced and disabled intensity. Keep subjective strength separate
from impulses recorded before device delivery.

`TeleportSnapAndUiRespectOneHapticIntensityAndOnlyTheChosenController`
observes impulses just before the XR device call. It checks a two-hand landing,
a left-only snap, landing and click at quarter strength, disabled haptics, zero
strength and a suspended rig. `BlockiverseHapticPatternEditModeTests` checks the
120 ms limit on the built-in pulses. Physical vibration remains unmeasured.

`ToolkitScreenFeedbackEditModeTests` attaches the crafting panel to another
player, changes the menu owner and replaces a destroyed haptics component.
The success and failure cues must fire once on the intended rig. Height reset
uses the same ownership rule and leaves the other camera offset untouched.

### Alpha 55 body and input verification

**BV-02.** `BlockiverseHeightReset` samples the first usable pose and
recomposes the XR Origin camera offset from its baseline. Floor tracking
reports eye height above the floor. Device tracking reports displacement
from an origin at eye level. Standard mode calibrates to 1.7 m and retains
subsequent physical head movement. Real height uses the tracked floor
height. Reset while crouching or seated preserves the stance. The XRI
body manipulator refreshes the capsule even when stationary. Swimming
and flight use the down button for descent.

`ResetAndPostureChangesDoNotAccumulateOffsets` exercises 0.8, 1.1, 1.7
and 2.1 m in both modes. On Quest, repeat reset, sit, stand, crouch,
recenter, remove the headset and resume. Verify that the floor remains
stable, descent has no extra camera dip, and the view never drops through
the floor. Report unexpected offset changes in metres.

**BV-03.** The shared `PlayerCapsule` tests each unit cell against a
vertical segment with a 0.3 m radius. A tangent support face is legal.
The host protects the last accepted body while the player is connected.
Protocol 12 sends body height with the owner pose. A crouch request cannot
clear space while the accepted pose still has its head there.

Run `CapsuleProtectsPartialCellsWithoutBlockingClearCornersOrSupportingFloor`
and `HostPlaceValidationUsesCrouchAwarePlayerOccupancy`. With another
Quest, try placing a door, closing it, then placing and undoing beside a
standing and a crouching guest straddling two cells. Check both door
halves and confirm that failed edits leave inventory and terrain unchanged.

**BV-04 and BV-11.** XRI movement uses the same tracking-filtered input
sample as swimming, shore climbing and teleportation. Each controller
rearms only on a tracked neutral sample. When a selected single controller
loses tracking, the other controller can open the wrist menu and operate
Settings. World input still requires the selected controller.

Run `LosingTrackingDisarmsXriMoveUntilStickAndTriggerAreReleased` and the
two first-launch cases in `ControllerAccessPlayModeTests`. On Quest,
disconnect each controller in turn with a stick deflected or a trigger
held, including during teleport aiming. Recover using the spare, open
Settings from the wrist, scroll, select the available hand and release
held controls. Confirm there is no movement, turn, teleport or world
action until a fresh input. Repeat with two controllers and swapped sticks.

**BV-10.** `AndroidOpenXrSettingsAreConfiguredForQuest` checks the
[Unity OpenXR SRP feature](https://docs.unity3d.com/Packages/com.unity.xr.openxr@1.19/manual/features/foveated-rendering/foveated-rendering-srp-api.html)
and rejects competing Meta controls. The XR display may quantize the
requested level. `ReportedLevel` records provider readback and cannot
establish a GPU benefit by itself.

After release, compare matched Quest runs at levels 0 and 0.66 with gaze
disabled. Use the same seed, view, panel, refresh target and warm-up.
Record the active display provider, requested and reported levels before
and after suspension, CPU and GPU timings, dropped frames, temperature
and memory. Read the same peripheral labels with each eye and both eyes
together. Record legibility and stereo stability separately for Quest 3
and Quest 3S. These hardware checks remain open until measured.

### Pointer and presentation checks for BV-24, BV-26 to BV-28 and BV-31

Use a fresh local test profile, two tracked Touch controllers and a disposable
world. Repeat with each controller alone and then together. Repeat the
contrast and legibility checks in both journal themes. Keep physical results
separate from simulator results.

The Boot scene binds 22 UXML documents to 23 panels. Both hands have a
target label built from the same MiningProgress document. Each hand has
one XRI interaction ray and a single passive 3D reticle. The guide is
deliberately short. Compare the **dot** with the resolved hit, including
when a visible NPC stands between the controller and an active dialog.
The simulator fixtures in `NpcVisitCardRayClickPlayModeTests` cover real
trigger presses, both hands, held presses and modal transitions. Only the
active hand displays a pointer. Switching hands consumes the transfer
press. Verify a second press selects the intended target. A held action
must retain its owner while the other trigger is pressed.

With graphics enabled, `PointerRendering` renders two perspective crops
using a synthetic 64 mm eye separation, each with and without the reticle.
It checks the centre, contrast and rim for each eye, and compares the dot
with the document plane to within one pixel at a 2048-pixel projection.
Use `BLOCKIVERSE_JOURNAL_PREVIEWS=1` for paired full-view renders under
`TestResults/Unity/Pointers`. Compare the near wrist while the summoning
hand moves, the one-metre shortcut and a visit card. A null graphics device
only checks geometry. Neither case measures binocular comfort on Quest.

Use `BLOCKIVERSE_POINTER_PREVIEWS=1` or `UNITY_TEST_DIAGNOSTIC_LOGS=1`
to preserve each 96 × 96 eye crop with and without the dot. The session
folder under `TestResults/Unity/Pointers` includes `samples.jsonl`.
Each entry records the sample time, frame, hand, eye, image filenames,
3D document, input and reticle positions, their projections in a synthetic
2048 × 2048 eye, position differences in millimetres and pixels, and
measured changed, bright-centre and dark-rim pixel counts. The input
point is XRI's hit. The render point is the reticle transform. Pixel
counts come from the crops. Use `--require-stereo` to check both eyes,
all five moving-wrist samples and the far shortcut for each hand.
At the far shortcut the test puts a contact capsule in front of the
interactive surface. The same ray must hit the visible panel, then the
world after dismissal. The passive status band leaves world access open.

Run `BlockiverseInputRigActionPlayModeTests` and
`NpcVisitCardRayClickPlayModeTests` in the same graphics-enabled PlayMode
invocation. The editor records frame numbers, monotonic time and fixture
observations in `TestResults/Unity/Input/<method>.jsonl`. These samples
contain test poses, control state and document names. They omit menu text,
resident dialogue and audio. Preserve the files with the matching NUnit XML
before running those tests again.

```sh
python scripts/unity/review/check-input-review.py TestResults/Unity/PlayMode.xml --require-stereo --require-both
```

Use the XML name from the run. The checker compares each document with the
Boot scene, confirms a real hit and click on each interactive document, and
lists the hands observed per document. With `--require-both`, each of the
18 interactive documents must receive hits and clicks from both hands.
It checks the four passive documents
separately. It also compares measured XRI rotation against the frame interval
while walking and standing at a simulated 72 Hz interval, and reports
maximum displacement before a valid teleport. Each receipt must belong
to the matching test time window. When the seat matrix runs separately,
pass its NUnit XML with `--seat-report`. The summary names both reports
and still requires the UI and motion receipts to share a session.

| Route | Documents and checks |
| --- | --- |
| Start | TitleScreen, ControlsScreen, ComfortSettingsScreen. Read the first labels and adjust a slider. Check the tap and the selected hand. |
| Saves | NewWorldScreen and LoadWorldScreen. Focus the keyboard. Scroll far enough to recycle a row while pressing it. Release on a different row. Neither save should change. |
| Sessions | LanMultiplayerScreen, ErrorDialog, ConfirmDialog and WorldLoadingScreen. Exercise an unavailable test server and cancel a confirmation. No press should carry through to gameplay. Loading is passive. |
| World | HotbarStrip, InventoryScreen, CraftingScreen and NpcJournal. Raise either wrist. Press with the other hand. Scroll, pin a recipe and visit Nell. Transfer focus over Leave. The first press switches hands and the next closes the visit. |
| Stations | CrateScreen, StationScreen and CatalogScreen. Move one item at a time. Compare world block, dropped item, water and station aim before and after closing a panel. A held trigger cannot activate the world. |
| Tools and safety | CreativeToolsScreen, PauseScreen and DeathScreen. Cancel a tool without editing. Switch hands, pause, resume and respawn. Check each hand separately and simultaneous inputs. |
| Passive overlays | GameplayDebug, MiningProgress and StatusToast. Aim through every visible label and subtitle. No collider, hover, shortened reach or intercepted click is allowed. |

For a **development** build only, opt into the existing local rolling
gameplay trace before launch with `Diagnostics/enable-verbose-trace` under
the player data directory. Remove the marker before a timing run and
restart. The `pointer` channel samples the hand, resolved hit, actual
visible endpoint, XRI hover and use or take action. Compare `sample` to
`down`, `click`, `routed` and `accepted` by frame and target. A Toolkit
pointer ID is only an event correlation key within a press. XRI assigns
its indices dynamically. Use the hand-specific hover and trigger edge
instead of inferring a hand from that number. The trace never needs audio,
screen captures or form values. A signed release uses visual checks.

* **BV-24**. Over LAN, submit alternating edits with each hand. Delay and
  reorder replies, click a menu and interrupt tracking before a reply.
  Verify the XRI impulse goes only to the originating hand and expired
  interactions produce none.
* **BV-26**. Rename the camera hierarchy in a test fixture. The wrist and
  journal should follow the typed XR Origin camera and offset. A missing
  binding must fail project validation.
* **BV-27**. Open the first menu and show a caption during a cold Unity
  Localization load. Confirm readable fallback labels, no synchronous
  waits and updated text when the selected locale becomes available.
* **BV-28**. Equip a sickle and then a lamp. Repeat menu and tracking
  interruptions 30 times each. Check inactive visuals and lights during
  interruptions, immediate return of the same item and stable Addressables
  handles. Switch the item while hidden and leave the world to check release.

### Quest hand preference and generated inputs for BV-35 and BV-36

On Quest, a fresh profile reads the local hand hint once through
[OVRInput.GetDominantHand](https://developers.meta.com/vr/reference/unity/v210/class_o_v_r_input/).
The neutral interface returns no value on other platforms or when the
runtime lacks that setting. In that case the configured layout survives.
Both the current Swap Sticks and legacy Dominant Hand preference skip the
lookup. The configured turn hand starts with the tool. Either tracked hand
can take the next action in two-controller mode.

Use disposable profiles on release IL2CPP to check first launch with left,
right and unavailable device preferences. Repeat offline. Change Swap Sticks,
restart with the opposite system preference and check that the saved choice
wins. Exercise each stick assignment after reconnecting either controller.
Verify the same hand receives the impulse and suspension stops it. The
typed [XRI impulse channel](https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@3.7/api/UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics.XRInputDeviceHapticImpulseChannel.html)
and Unity XR cancellation target the same device.

Run the Editor batch method
`Blockiverse.Editor.BlockiverseProjectBootstrapper.RegenerateInputBindings`
twice in an existing generated checkout. Compare hashes of the input asset,
34 references and their metadata, XR rig prefab, Boot and MultiplayerTest.
The 72 files should be identical between passes. The normal Android bootstrap
uses the same action writer, locomotion readers and XR UI module configuration.

| Generated map | Actions | Consumers |
| --- | --- | --- |
| XRI Head | Position, Rotation, Tracking State | The head pose driver reads the center eye. The display provider supplies per-eye views. |
| Both hand maps | Position, Rotation, Tracking State | Tracked pose drivers and controller tracking |
| Both hand maps | Aim Position, Aim Rotation | Each interaction ray's grip-to-aim origin |
| Both hand maps | Select, Activate | World trigger and grip arbitration in the rig |
| Both hand maps | UI Press | XRI click reader and release gate, independent of the world trigger |
| Both hand maps | Primary Button, Secondary Button | Belt navigation, jump, stand and wrist gesture eligibility |
| Both hand maps | Crouch | Turn-hand crouch and held descent while swimming or flying |
| Both hand maps | Move | Shared stick vector for movement, turning and scrolling the hovered list |
| Both hand maps | Sprint | Movement stick sprint and single-controller wrist shortcut |
| Both hand maps | Teleport Mode, Teleport Select | The ray mediator arms the arc and XRI selection commits on release |
| Blockiverse Gameplay | Menu | Left controller menu button and recovery release gate |

### Native preferences across editor processes

`ChangingThreeMixSlidersTogetherSurvivesPauseAndReload` reproduces a
collision in the former settings hash. A 100% Weather, 50% Ambience and
75% Music mix changed to 75%, 25% and 50% respectively. Previously, the
next launch still showed 100% Weather. The save path now compares each
setting with its last saved value. It reuses two snapshots and updates
the baseline after writing the settings.

For the Windows check, close the isolated editor and use an imported copy
with independent project settings directly under `.tmp`. Configure the Unity
Editor and desktop XR Simulator environment as for the other PlayMode tests.

```powershell
python scripts/unity/review/check-preference-restart.py .tmp/Q
```

The [restart check](../../scripts/unity/review/check-preference-restart.py)
assigns a unique test company and product pair, which Unity uses for its
[Windows Editor preferences](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/playerprefs)
and [player data directory](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/application/persistentdatapath).
The fixture validates both before switching to native storage. In the first
process it opens Boot, selects Dark and Classic Sounds, changes the audio mix,
and pauses to save. The second process checks a private marker and the saved
mix, then verifies the controls and runtime values through Boot. Both
processes passed. The check restores project settings and moves the optional
fixture into the isolated Library. The disposable Windows profile retains
the test settings. This does not exercise Android app suspension or an OS reboot.

## Supported project stack

December 14. Linux CI could not import 16 sample movies from the optional Meta Interaction SDK. The game uses Unity XRI. The only serialized references were two disabled microgesture settings. Removed the unused Interaction and Interaction OVR packages and those settings while retaining Core, Platform and Avatars.

The version in [ProjectVersion.txt](../../ProjectSettings/ProjectVersion.txt)
is [Unity 6000.7.0f1](https://unity.com/releases/editor/whats-new/6000.7.0f1)
from December 9. Android and Linux Dedicated Server use the matching editor
modules. The manifest and [UPM lock](../../Packages/packages-lock.json) record
the compatible set. Use the shipped SDKs with the checked-in Android settings.
The editor automation packages and the Windows XR Operator API layer are local
tools and are excluded from the clean build checks.

On December 13, the local lock contained 86 packages. All 62 built-in
versions matched the installed editor's manifests. The 23 registry packages
and the source version of embedded Core matched the highest stable versions
returned by the [Unity](https://packages.unity.com) and
[Meta](https://npm.developer.oculus.com) registries, including indirect
dependencies. This comparison uses release numbers and excludes prereleases.
The 86 include local Pipeline 1.1.0 for Unity CLI. The test and player
checkout resolved the other 85 packages without Pipeline.

Keep `com.unity.pipeline` out of both versioned package files. The local
`XR_APILAYER_METAX_operator` registration in the Standalone OpenXR settings
references machine-specific files. Leave it in the interactive project
only. The repository check reported all three entries in the local control
and passed the Android and Linux inputs. Removing the desktop configuration
from a release checkout leaves the [interactive setup](meta-xr-simulator-and-mcp.md)
available for further simulator work.

| Area | Resolved set | Compatibility notes |
| --- | --- | --- |
| Rendering and XR | URP 17.7, OpenXR 1.19, Meta OpenXR 2.7, XRI 3.7, XR Hands 1.10, XR Management 6, AR Foundation 6.7.1, Composition Layers 2.6.1 | Preserve the runtime resource list, including XR and variable-rate shading resources. The world HUD is drawn after the transparent water pass. |
| Input and UI | Input System 6.7, Localization 2, Addressables 5, uGUI 2.7 | The XR input bridge uses UI Toolkit menus. Theme, UI scale, handedness and audio preferences survive scene reloads. |
| Platform | [Meta XR 210](https://developers.meta.com/vr/release-notes/?search_key=unity) Core and Platform, [Avatars 40.0.1](https://developers.meta.com/vr/documentation/unity/meta-avatars-app-config/) | Core is embedded. Its optional NGO blocks and editor integration need the [compatibility changes](meta-xr-simulator-and-mcp.md#unity-package-notes). Re-evaluate them on the next SDK. |
| Networking | Netcode for GameObjects 3.3, Unity Transport 6.7, Multiplayer Center and Play Mode 3 | NGO brings in Netcode and Entities. The game owns its startup, so keep `EnableClientServerBootstrap` off. Unity logs an unresolved Properties assembly reference inside the transitive Entities editor package. Do not patch the package cache. |
| Validation | Test Framework 1.9, Unity CLI 1.3, Meta XR Simulator 207.1 | Run focused checks during iteration. Check both assemblies and fresh XML with the full gate. The desktop runtime omits some optional Quest extensions. |

No project C# warning was reported on a fresh import. Core 210 still uses
deprecated Unity APIs in its optional vignette, project setup tasks and
Gradle telemetry. Check these again with the next SDK. The local overrides
are limited to compilation, compatibility and the editor data boundary.
Keep the vendor source and its upstream notices reproducible with the
package verifier.

### Checking the serialized build settings

Run the [URP check](../../scripts/unity/review/check_urp_resources.py)
before opening a checkout. A clean import during this pass left the runtime
list empty even though all the definitions remained and both test suites
passed. The checker rejects an empty list, duplicate IDs, unresolvable
references and missing XR, VRS, render graph, texture or shader resources.
Review the generated asset against its source before accepting any changes.

For an Android **development** build, extract `assets/bin/Data/data.unity3d`
from the APK into a private empty directory. Use the matching editor's
`Data/Tools/WebExtract.exe` on this local file. Point the checker to the
resulting `globalgamemanagers.assets`. Run it from the source checkout.

```powershell
python scripts/unity/review/test_urp_resources.py
python scripts/unity/review/check_urp_resources.py --player-data $globalGameManagersAssets
```

The development APK contained the complete sequence of 21 managed resource
IDs and the corresponding type names. This checks the Unity 6.7 serialized
data. It cannot establish that every shader renders correctly on device.

The editor build settings contained a deleted App UI entry and an old AR
simulation reference. The latter now resolves to the tracked
[simulation asset](../../Assets/XR/Resources/XRSimulationRuntimeSettings.asset).
Netcode also creates a temporary script order asset. It must be available
during export and absent from the source preload list after cleanup. Compare
`ProjectSettings/ProjectSettings.asset` and `ProjectSettings/EditorBuildSettings.asset`
before and after each build. Both files matched on disk after Linux and
Android exports. `BlockiverseBootstrapEditModeTests` checks reference
resolution and simulates success and interruption with changed versions
and preloads.

### Android diagnostic collection

On December 13 the cloud-linked Android project returned
`EngineDiagnosticsSettings.enabled == true` even though
`UnityConnectSettings.asset` had the old project-wide value set to zero.
In [Unity 6.7](https://docs.unity.com/en-us/engine/6000.7/manual/upgrade-guides/upgrade-guide-unity67)
each build or platform profile owns its own setting. A local platform
profile under `Library` cannot configure CI.

The [bootstrapper](../../Assets/Blockiverse/Scripts/Editor/BlockiverseProjectBootstrapper.cs)
switches to Android before setting the active profile's diagnostic collection
to Disabled. The [preprocessor](../../Assets/Blockiverse/Scripts/Editor/AndroidApkValidation.cs)
checks the API again at build time. It rejects a profile with collection enabled
even on a manual build. In Build Profiles, choose the active Android profile and
set **Diagnostic Data Collection** to **Disabled** before a direct export.
For the repository build commands, look for the following line before packaging.

```text
Quest player profile verified with Unity diagnostic data collection disabled.
```

After reopening the isolated Android project, Unity reported the setting
as disabled. The earlier development APK had a UnityConnectSettings object
(class ID 310) and the Unity configuration service URL in
`globalgamemanagers`. Both were absent in the rebuilt APK when inspected
using the same editor's `WebExtract` and `binary2text`. That comparison is
specific to the tested players. The build uses the public setting.

Keep the [data map](../store-submission/data-and-safety.md#sdk-and-build-settings)
current for each release. The engine setting does not govern Meta services,
in-game logs or the developer's separate editor preferences.

### Protecting Android signing data

The [alpha workflow](../../.github/workflows/quest-alpha.yml) accepts only
nonempty, single-line password and alias inputs. It writes a private temporary
file with a complete set of settings and removes the file on exit. An explicit
file cannot borrow a missing value from a different signing environment.
Malformed and duplicate lines produce a line number without echoing the
input. Values may contain equals signs.

Only public package content goes into the alpha cache. Keep Gradle and
signing intermediates out of it. [GitHub's cache access rules](https://docs.github.com/en/actions/reference/workflows-and-actions/dependency-caching)
allow pull requests to read base-branch caches. [Log masking](https://docs.github.com/en/actions/reference/security/secure-use)
can miss a transformed or split value.

In the editor, [keystoreName](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityeditor/playersettings/android/keystorename)
cannot distinguish a project-relative path from a location relative to the
dedicated keystore folder. Restoring an empty display path also changed the
serialized project file in both test cases. The build scope now preserves the
stored location and restores the alias, both passwords and custom signing flag
on exit. Five EditMode cases and twelve shell cases used synthetic values,
including malformed lines, an interruption and a value containing equals
signs. No production signing or upload was performed.

### Matching the CI environment

All three workflows use [Unity Builder 6.0.1](https://github.com/game-ci/unity-builder/releases/tag/v6.0.1)
with [GameCI CLI 0.1.80](https://github.com/game-ci/cli/releases/tag/v0.1.80).
Pin the CLI separately because the builder downloads it at runtime. The
two Android paths share one image. The Linux path uses the Linux IL2CPP
image, which includes the dedicated server module. Both are Ubuntu
generation 4.0.0 images from [unityci/editor](https://hub.docker.com/r/unityci/editor/tags).
When upgrading Unity, update the project version, workflow cache keys,
`unityVersion`, `customImage` tags and their digests together. Check the
Linux AMD64 variant and run `docker buildx imagetools inspect` on each
full image reference. Local checks confirm published manifest digests
and workflow syntax. They do not exercise a hosted runner or its secrets.

### Reviewing Meta Project Setup

Run `OVRProjectSetupCLI.GenerateProjectSetupReport` with `-buildTarget Android`
and `-reportFile` pointing at a fresh JSON file. Repeat after the target
switch. Compare two different exports from the same checkout.

```powershell
python scripts/unity/review/check_meta_setup.py $firstReport $secondReport
```

During this pass, one nominally successful export reported 84 of 88 complete.
It omitted ten tasks. Core 210's [package query](../../Packages/com.meta.xr.sdk.core/Editor/Utils/PackageList.cs)
runs asynchronously. The [OpenXR checks](../../Packages/com.meta.xr.sdk.core/Editor/OVRProjectSetup/Tasks/Implementations/OVRProjectSetupXRTasks.cs)
and the [entitlement checks](../../Packages/com.meta.xr.sdk.core/Editor/OVRProjectSetup/Tasks/Implementations/OVRProjectSetupEntitlementTasks.cs)
can be absent while it runs. The [comparison](../../scripts/unity/review/check_meta_setup.py)
looks for both groups, rejects identical timestamps and compares the tasks
by ID. Repeat any incomplete run once packages resolve. Review the expected
task names when upgrading Core. Agreement measures reproducibility only.

Two complete Android reports on December 13 agreed on **92 of 98** tasks
complete. The app ID in both local Platform SDK fields matched the registered
Blockiverse app. The dashboard showed active grants for User ID, User profile,
User age group and Avatars. The owner subsequently confirmed organization verification.
The new invite permissions remain separate from the existing grants. The two manual SDK reminders appear whenever
the Platform package loads, regardless of the grants. This dashboard result
does not diagnose the original avatar failure. Check the open items individually before release.

| Level | What remains | Reason or next check |
| --- | --- | --- |
| Required | GameActivity | The [bootstrapper](../../Assets/Blockiverse/Scripts/Editor/BlockiverseProjectBootstrapper.cs) and `AndroidManifestUsesOneClassicActivityForQuestKeyboard` preserve one Classic Activity. This follows an earlier Quest keyboard timeout on GameActivity. Retest both text fields, dismissal, re-entry and focus before changing it. A desktop build cannot resolve this conflict. |
| Recommended | App ID and Data Use Checkup | Inspect the [SDK checks](../../Packages/com.meta.xr.sdk.core/Editor/OVRProjectSetup/Tasks/Implementations/OVRProjectSetupEntitlementTasks.cs) and confirm the app identity and grants in the dashboard. Local configuration cannot establish those permissions. See [Meta's avatar requirements](https://developers.meta.com/vr/documentation/unity/meta-avatars-app-config/). |
| Recommended | On-tile post-processing | The current Android renderer does not assign post-processing data. Revisit the recommendation if that changes. |
| Optional | Application SpaceWarp | Keep the existing rendering path pending device measurements. |
| Optional | Manifest differs from defaults | Check the merged APK and its permission list. Preserve the network-only permission set and [editor data exclusions](meta-xr-simulator-and-mcp.md#checking-the-player-boundary). |

The Windows report in the isolated build checkout has one recommendation
about enabling the XR Operator API layer. Interactive tests used this layer.
The production validation copy intentionally omits it.

### Trust and compatibility boundaries

On December 13 the repository reported zero open Dependabot alerts and
zero open secret scanning alerts. The [first default CodeQL run](https://github.com/eslutz/Blockiverse-VR/actions/runs/49106213418)
completed successfully for C#, Python and GitHub Actions. There were no open
code scanning alerts. GitHub confirmed a weekly schedule.
These are the upstream counts at review time. They do not cover the local
changes or establish security of the game. The checks below cover the
specific boundaries exercised in this checkout.

- The [package verifier](../../scripts/unity/verify-meta-packages.py) checks the
  expected artifacts and the deliberate Core edits. A hash comparison detects
  drift from reviewed artifacts. It cannot supply a missing registry signature.
  To locate an unexpected change, add `--archives path/to/tarballs` to the
  verifier command. Use the original `<package>-<version>.tgz` files and
  optionally `--cache Library/PackageCache` for registry packages. It checks
  the archive integrity first, reconstructs the reviewed patches, then lists
  missing, extra and changed paths without printing file contents. The editor
  rewrote 14 Core PNG importer files in this pass. Preserve vendor metadata
  and inspect local diffs before accepting or reverting any changes.
  The [DevAgent patch](meta-xr-simulator-and-mcp.md#checking-the-player-boundary)
  prevents the SDK from copying the desktop agent into a player build.
  Verify the absence of stored addresses and credentials with nonsecret markers.
  The Android player excludes operator capture tooling and unused recording
  permissions. [Meta's manifest requirements](https://developers.meta.com/vr/resources/publish-mobile-manifest/)
  and the merged APK are both relevant.
- Login, [entitlement](https://developers.meta.com/vr/documentation/unity/ps-entitlement-check/)
  and [age category](https://developers.meta.com/vr/documentation/unity/ps-get-age-category-api/)
  are separate checks. On Android, start Core asynchronously before loading
  the first scene. Start the ownership request as soon as Core is ready.
  A delayed initialization keeps the age lookup pending. A slow callback
  cannot create a second SDK runner or take over a newer session. Tests
  cover immediate, delayed, failed and missing callbacks, plus two Boot
  instances competing for the same request.
  Only a live eligible result allows the optional profile.
  Unknown, stale and child results keep the local fallback. Late callbacks from
  an earlier request cannot unlock a new visit. When SDK 210 supplies both
  age signals, they must agree. The app treats both teen bands alike and
  retains only the broad category. Older runtimes can still send the original
  category on its own. The account check gates optional Meta features. Local play uses
  the fallback avatar and identity. The project does not implement a paid
  store access lock. Revisit that product decision against the
  [recommended ownership check](https://developers.meta.com/vr/resources/vrc-quest-security-1/)
  before distribution.
- Use matching protocol 16 builds for the client and server. The host checks
  admission, reach, slots, stacks, operation limits and world state. The save
  reader bounds input before restoring it. Reconnect files use derived keys
  and migrate legacy identities. Treat old saves and bookmarks as private.
  Server identity and transport security are configured separately. See the
  [server security notes](../server/security-posture.md) and
  [Meta user proofs](https://developers.meta.com/vr/documentation/unity/ps-ownership/).
- Keep deployments private by default. Compose uses loopback publishing,
  restricted files and mounted secrets. Review [Docker port exposure](https://docs.docker.com/engine/network/port-publishing/)
  and [secret handling](https://docs.docker.com/compose/how-tos/use-secrets/)
  before exposing a server. Workflow changes restrict permissions and pin
  actions following [GitHub's security guidance](https://docs.github.com/en/actions/reference/security/secure-use).
  Release credentials are outside PR validation.

### Returning to a saved world

Use `CampReturn` with the [two recorder files](#replaying-both-controller-choices)
and a fresh private profile. Start at Title and enter New World. The right
controller picks up and uses a bandage, enters Inventory, selects the mallet
and uses Hold. The recorder marks a cell, moves the clock to dusk, sets heavy
rain and drops one log from a stack of twelve. It stops if the pointer misses
a requested button. Follow Save Game, Return to Title, confirmation and
Continue. Check the save message before leaving.

Compare `CampBefore.jpg` with `CampAfter.jpg`, and listen to `CampRain`,
`CampContinue` and `CampRestored`. The HUD must show the same day with only
the elapsed minutes added. Check the seed, marked block, eleven logs in slot
11, one drop in view, mallet selected in slot 3 and restored rain. While at
Title, the old world must be inactive with no held model, drops or weather
loops. This round trip takes place in one process. The save service tests
separately load the files into fresh objects.

Use saved ticks to set the time. The first replay applied the lane's temporary
noon override before adding a quarter day. Continue correctly used the game's
initial offset, which made a 37-minute jump visible in the comparison. The
recorder now sets dusk relative to the authored clock and checks the HUD
against elapsed ticks. The event reader also ignores a trailing partial line
while the editor is writing it.

On December 13 the desktop replay passed **34 of 34 checks**. The journal
showed day 5 at 18:00 before saving and 18:06 after the return, consistent
with 104 more ticks. There were no active environmental loops on Title.
With music off, the captured game mix was silent for the last 0.98 seconds
of the pause clip and the first 2.03 seconds of the Continue clip.
This result covers the configured mix on the desktop.

- The host saves a shared world. A guest has no **Save Game** action.
  Leaving from Pause stops the client or saves and shuts down the host
  before replacing the world. A failed save returns to Pause. A retry
  from this menu cannot force an unsaved shutdown. The separate **Stop**
  recovery on the LAN screen retains its existing behavior.
- On a remote disconnect, close the reconnect screen and check that Title
  is underneath. On a rejected join, correct the password from the same
  screen. The status line and discovery rows display peer-provided names
  and messages as bounded plain text.
- Saved room passwords use local plaintext storage by default. Turning
  off **Remember room passwords** and confirming clears all saved passwords
  while retaining addresses, nicknames and transport preferences. See
  [ADR 0007](../adr/0007-self-hosted-dedicated-server.md) before using a shared profile.

### World ownership during host and guest transitions

Run the multiplayer PlayMode fixture with the server scene regenerated.
`DestroyedHostWorldCannotStartOrTakeAnotherLoadedWorld` and
`DestroyedWorldDropsWriteAccessUntilExplicitRebind` unload the configured
world and leave another manager alive. The session must refuse startup
and block edits. Explicitly assigning a new world restores that world's
permissions. `MissingTerrainCannotReplaceAHostSaveOnPauseOrShutdown`
saves a known stack, removes it from the current inventory and presents
an uninitialized world to persistence. Verify that pause, the manual save
command and a shutdown attempt leave the original file readable and intact.

In `DetachedEquipmentAndInputCannotClaimAnotherSession`, disable and
re-enable the menu with the original inventory present. Repeat after
destroying the inventory and adding a replacement. The original inventory
must reconnect on the first pass. Equipment, menu listeners and crouch
input must all stay detached from the replacement on the second pass.

The same check matters offline. In `LostWorldCannotReplaceASinglePlayerSave`
save seed 4401, then lose the original manager or swap its terrain while a
second world is loaded. Exercise manual save, pause, autosave and quit.
The file must still contain 4401. The original failure replaced it with
6401. The session now checks the terrain instance, inventory and vitals
owner, and waits for a pending write before changing a save file.
`SaveCommandCannotBorrowAnotherSessionsPersistence` and
`LootFollowsOnlyTheInventoryBoundToThisWorld` repeat this test for the
admin console and container loot.

The EditMode environment snapshot suite holds time and weather until
terrain is ready. Disconnect or change the binding during generation to
verify that no deferred update from the first visit reaches the next.
`MutationAuthoritySurvivesAnIdleTickButNotAnotherWorldOrManager` checks
that each active world uses its own registry and authority boundary.

In `GuestDropAndPickupRequireALivePoseAndResumeWithTracking` a guest
reports a known head above an unobstructed cell. Drop one of three logs.
Suspend the tracking publisher until the host expires the last pose.
Both a pickup and a drop must return `OutOfReach`, with one log on the
ground and two in the inventory. Restore tracking and confirm pickup
and drop work again. A separate three-peer test checks that an observer
loses the held model when the stream goes stale and sees it again after
tracking resumes.

### Storage Crate and shared drops

The crate still occupies one voxel. Its flush timber frame, separate lid and
contrasting clasp use the active atlas and the same geometry for the world,
held model and inventory icon. The single-colour placement preview leaves
gaps for seams and hardware. Run `Blockiverse.Editor.BlockInventoryArt.Rebuild`
after a mesh change and `Blockiverse.Editor.BlockInventoryArt.Verify` before
packaging. Check the crate from both sides without its prompt, including the
ghost against a bright floor. Store a tagged stack and reload it.

Drop resin, a tool and a block. Circle them before and after pointing. Each
should settle, hold its orientation and highlight without changing size.
Repeat on a slope, beside the water and after mining the supporting floor.
The host chooses support from live voxels. The local model and pickup target
follow the short fall together. Ownership, protection, count and expiry stay
with the original stack. Check Grip, automatic collection after moving away,
unload and return, and save and reload. Compare the host, guest and a late
observer before and after the floor changes. Watch for shimmer at multiple
distances and with both texture and graphics settings changed.

The geometry and hover checks run in
`CrateUsesAFlushFramedLidAndClaspWithTheOriginalCollisionEnvelope` and
`DroppedModelsStayGroundedAndFixedWhileTheEyeCirclesAndFocusChanges`.
`NetworkedBackpackDropPickupAndLateJoinShareOneHostOwnedStack` compares
the same item after support removal on two clients. Also run
`InventoryModelEditModeTests`, `ResourceLoopEditModeTests` and
`MultiplayerSurvivalSyncSerializationEditModeTests` to verify conservation,
including the full-store case where mining would remove a merge opportunity.

`RemoteReachNeedsAFirstPose` and
`RemoteReachFollowsTheLatestReportedHeadDuringTeleport` exercise the same
resolver as block edits, survival commands and lightning avoidance. A
fresh pose reports a destination rotated 90 degrees with a room-scale
offset. Even before the display catches up, the host must use the new
head position. An older packet must leave it there. The host cannot
authenticate a player's actual movement from pose data.

In `NetworkedStationSmeltingStaysHostAuthoritative`, put two kilns in
the same world. A nearby kiln must never grant access to the remote
one. Walk out of reach of the open kiln and confirm that its updates
stop. Walk back and open it again. This also tests the initial visit
before any station subscription exists.

### Two Boot instances

Use two idle, disposable Windows copies containing the same game files, LFS
assets, packages and test scripts. Run the command from the source checkout.
Keep both profiles outside it or in separate ignored folders. Set `UNITY_EDITOR`
to the project editor and `XR_RUNTIME_JSON` to the desktop XR Simulator JSON
for this shell. The [runner](../../scripts/unity/review/check-paired-boot.py)
uses the ordinary PlayMode script, a temporary coordination directory and
a random loopback port. Give each run a fresh output directory.

```powershell
unity pipeline editors
unity editors running
python scripts/unity/review/check-paired-boot.py .tmp/R .tmp/Q --bash 'C:/Program Files/Git/bin/bash.exe' --results TestResults/Unity/PairedBoot01
```

Require one passed `SharedPlayAcrossTwoBootInstances` in each of `host.xml`
and `guest.xml`. In the [fixture](../../scripts/unity/review/BlockiversePairedBootTests.cs)
the host first removes a surface block. A late join must receive the change
and enter Survival even if the guest started with another mode. A previous
run entered the wrong mode. Protocol 6 includes the host’s mode in the world
snapshot. After joining or rejoining, each client must see one tracked
fallback mesh around the other player's head and hands, plus a separate
shadow. Keep both visible only while the pose is fresh.
The host uses the ordinary harvest request. The guest supplies a synthetic
right grip to the Input System. The pose driver, tracked-hand check, remote
replica and host validation run in the game. The host must see the grip at
the block before the guest submits a contact. A stale block ID returns a
clear with no harvest. The first valid contact gives **64 of 80** ticks
on Snowcap Turf. Both peers still see the block and no guest item. The
second gives exactly one harvest, one item and a clear. The guest drops,
picks up and places the item. Both ends check the world and stacks after
reconnecting. The host quits, reopens the world and checks both edits.

This test supplies the two contact points and face normal. The separate
[Swing recording](#journal-sounds-and-mining) tests detection from moving
controllers. Neither run depends on a signed-in profile. The paired runner
uses independent [result files](README.md#fresh-test-reports) because
simultaneous default performance writers can collide in the player profile.

### Co-op building and avatar handoff

The first desktop capture showed a capsule with floating hands. Two regression
checks initially found four separate visible shapes per player. The
[network rig](../../Assets/Blockiverse/Scripts/Networking/BlockiverseNetworkAvatarRig.cs)
now drives the same [tracked block character](../../Assets/Blockiverse/Scripts/Networking/TrackedBlockBody.cs)
as the mirror. The remote copy uses world lighting. Local hands, shadow casting,
held items and the mirror layer remain independent.

Run `FallbackAvatarPoseSyncsBetweenOwnersAndRemoteCopies` and
`EquippedToolReplicatesFromTheHostInventoryThroughLateJoinAndDespawn`.
The tests move a hand, check the mesh follows it, exercise the transition
between a ready model and a silent stream, then stop and resume pose updates.
A test sets the readiness flags within one frame. Only the native graphics
control loads an SDK model.

For the private **Northlight** comparison, two desktop Boot instances
used a staged winter workshop and simulated controller poses. Join the
Survival host after the scene is ready. Each player starts with an empty
plank stack, harvests one Branchwood Log, crafts six Work Planks and
places two on their side of the bridge with normal inventory commands.
Confirm the opposite rail, four remaining planks and exactly one equipped
model on each observer. Have the guest leave and the host save and
reopen. Check all four placed blocks and the absence of a remote player.
The captures use an eye-position desktop camera with the in-game HUD.
The landscape and time of day are arranged for the shot. This checks the
command and replication paths. The separate controller routes check
interaction and travel.

### Linux client and server compatibility

Match `Application.version` **and** the wire protocol. The local server build
script reads `bundleVersion` from the editor settings. An explicit server
version must match the entire client version including its suffix. In the
December replay a server labeled `0.1.0-dev.phase6` rejected a
`0.1.0-dev.phase5` client with `GameVersionMismatch` before the password
check. Both used protocol 6. Rebuilding with the matching version passed the
invalid-password and reconnect checks on both port mappings. For a signed
release, use the actual Alpha version name when preparing its server.

The [offline container check](../../scripts/server/smoke-container.py) starts
the same Linux build twice without publishing ports. It checks a private
admin socket, status, player list, save, stop and cold reload. A separate
opt-in check uses an actual Unity client in a disposable project. Keep it
out of the ordinary suite. Start from Boot with an isolated profile. Verify
that the title screen opens LAN Multiplayer. Opt out of password storage
and enter a wrong room password. Expect a readable refusal, no world,
no inventory, no saved bookmark and no frame in the HUD. For each of two
correct joins, require the challenge, fresh world generation, environment
and inventory snapshots and a HUD that waits for both terrain and items. On the first
authorized visit, the local server disconnects the sole test guest. Check
that the reconnect screen opens and its Close action returns to Title.
Rejoin as a new NGO client. Lose and regain input focus, then resume without
changing client ID. Cancel Return to Title from Pause, check the
connection, then confirm. Expect a stopped transport, cleared world and
inventory snapshots, Title as the root and no gameplay input. The server must report no remaining
players, no player exceptions and no room password in the log.

Use a local Docker Engine 28 or newer on the default bridge with direct
routing disabled. Older engines have a known [loopback publishing limitation](https://docs.docker.com/engine/network/port-publishing/).
The opt-in check publishes one ephemeral IPv4 UDP port on `127.0.0.1`.
Use `--same-port` for a control with both endpoints on 7777. The normal
test also covers a translated UDP port. Approval validates the signed
client port and capacity as positive numbers. The host owns capacity and its
private listening port can differ from the address a client dials.
Each invocation creates a new password, stores the world in [tmpfs](https://docs.docker.com/engine/storage/tmpfs/)
and uses no host mounts or production accounts. Use only a trusted, locally
built image. The server runs with no extra capabilities and a read-only
root. Configure the checkout for desktop XR tests as in the [testing guide](README.md).
No headset is involved.

```powershell
# From the repository root with a closed, isolated client project.
$project = (Resolve-Path .tmp/Q).Path
$image = 'blockiverse-server:local'
$fixture = Join-Path $project 'Assets/Blockiverse/Tests/PlayMode/BlockiverseDedicatedLoopbackTests.cs'
if (Test-Path -LiteralPath $fixture) { throw 'Use an isolated project without an existing loopback test.' }
Copy-Item -LiteralPath scripts/unity/review/BlockiverseDedicatedLoopbackTests.cs -Destination $fixture
python scripts/server/smoke-container.py $image --client-project $project --bash 'C:/Program Files/Git/bin/bash.exe'
```

When the isolated editor exits, remove only the copied fixture and its
Unity-generated meta file. A successful connection to this test server
establishes transport and protocol interoperability on the local machine.
This mode does not exercise DTLS, Meta cloud identity or remote peers.

### Native avatar graphics control

Copy [BlockiverseAvatarGraphicsTests.cs](../../scripts/unity/review/BlockiverseAvatarGraphicsTests.cs)
into `Assets/Blockiverse/Tests/PlayMode` in a closed, disposable Windows
checkout. Set up the XR simulator as above. From that copy run
`bash scripts/unity/run-tests.sh --platform PlayMode --filter BlockiverseAvatarGraphicsTests`
with a graphics device. Keep the screenshots in `TestResults/Unity/AvatarControl`.
After Unity exits, remove the test copy and its generated meta file.

This Boot control explicitly requests the SDK default model. The tracking
inputs are synthetic and the native manager, stream and renderers are real.
In the December run, the first-person view had 23,363 foreground pixels.
The test left one grip tracked, then lost both. It passed the tracking
result to the visibility switch on the generic entity. The view had zero
foreground pixels while hidden and 23,363 after both controllers returned.
The test checks both halves of the image and the first-person LOD again.
The mirror applied 94 pose frames. It produced 15,128 visible pixels,
zero hidden and 15,964 after restoring visibility. Raising a controller
changed 6,719 silhouette pixels. The test rejects error shader pixels
and checks the mirror camera's registration and removal.
Use these counts as evidence from one GPU. They are not portable thresholds.

On Android, verify both packed avatar shaders in a clean Vulkan player.
URP 17.7 needs Core before Lighting in six SDK programs. A project importer
uses the installed shader sources and keeps the vendor cache intact. A
negative build with an isolated broken shader must fail even when Unity
reports that packaging succeeded. For a personalized model keep the live
age and entitlement checks. Follow the [remaining checks](../store-submission/checklist.md)
on a permitted test account. Record the stage and sanitized response code.
Keep tokens and user IDs out of the capture.

## Quest invitation validation

The invitation build used the isolated Android checkout with the feature
symbol set for the Platform adapter. Android compilation retained install,
presence, native panel, notification and clear operations. APK signature,
53 bundles and 155 archive entries passed inspection. The player data check
found no editor markers in 165 files. The regular checkout leaves the feature off.

EditMode simulated publication, stale callbacks, full sessions, failed requests,
intent expiry, duplicates, conflicting beacons and eligibility loss. The Multiplayer
screen test used its UXML document and a fake platform to check confirmation,
decline and manual fallback. A separate PlayMode pass used the installed desktop
XR simulator. A previous run had an XR initialization timeout and a streamed
chunk interrupting a teleport fixture. The fixture now positions the rig and test
geometry together above streamed terrain. No real account sent or accepted an
invitation. See the [remaining release checks](../plans/quest-social-sessions.md).

## Open issue review

The links point to the upstream records. #291, #317 and #338 remain open. Physical-device checks were excluded from this
pass.

| Issue | Improved and checked locally | Outstanding |
| --- | --- | --- |
| [#337 · shelf edge](https://github.com/eslutz/Blockiverse-VR/issues/337) | The water sample uses the circular support footprint, including narrow overlaps and diagonal corners. EditMode varies the shelf position, water depth, floor and footprint. PlayMode checks gravity, wading, swimming and the shallow head dip. | Check perceived transitions under physical head movement before shipping. |
| [#316 · weather hum](https://github.com/eslutz/Blockiverse-VR/issues/316) | Source teardown, cover, independent ambience and weather controls, and listener silence are checked in the [replays](environment-effects.md). Loop validation includes DC and low-frequency energy. | The desktop mixer establishes a silence boundary. The original speaker symptom could have other causes. |
| [#338 · production audio](https://github.com/eslutz/Blockiverse-VR/issues/338) | Captured surface banks, material edits, caves, weather, music transitions, attenuation, eating and drinking, injury, swimming and death. Classic Sounds and the three-channel mix survived a fresh Windows Editor process. [Journal controls and world contacts](#journal-sounds-and-mining) were matched against recorded audio. | Listening through Quest speakers, wearer perception and a cold OS restart remain outside this pass. |
| [#340 · placeable mirror](https://github.com/eslutz/Blockiverse-VR/issues/340) | Place, face, recover and reuse a Mirror Pane. Desktop views show the tracked fallback, visibility and framing. Rendering is limited to one 512 × 512 local view at up to 24 Hz. | Real account appearance, stereo presentation and sustained device cost. Remote avatars are outside this first version. |
| [#320 · one controller](https://github.com/eslutz/Blockiverse-VR/issues/320) | [Both controller replays](#replaying-both-controller-choices), grip combinations, neutral reset, wrist and tracking changes, ordinary two-hand controls, item use, menus and flight. | Physical reach, comfort and independently completing a full session with one controller on each side. |
| [#291 · Horizon avatar](https://github.com/eslutz/Blockiverse-VR/issues/291) | Profile, entitlement, manager and XRI input readiness, request lifetime, fallback and stream checks. The [native default model](#native-avatar-graphics-control) drew first-person and mirrored frames and the [two-process test](#two-boot-instances) exercised peer fallback and rejoin. | Account membership, signed-in cold start, token, user and avatar callbacks and a rendered real profile remain unverified. The cause of the original headset failure is unconfirmed. |
| [#317 · social sessions](https://github.com/eslutz/Blockiverse-VR/issues/317) | [Implementation and validation plan](../plans/quest-social-sessions.md) for native invites, a LAN transport, eligibility and fallback. | Deep linking and Invites are active. The opt-in implementation is disabled pending destination setup, privacy review and two-user validation. LAN play and external party chat are preserved. |

### Verification notes

A desktop XR run starts from the actual Boot scene with a private test profile.
The test runner also uses a private root for gameplay files and preferences.
Exercise a new world through the UI as well as running EditMode and PlayMode.
The simulator can establish routing, pose response and submitted frames.
It cannot establish tracking comfort, motion sickness, display legibility in a
headset, native account responses, spatial listening or on-device GPU time.
See [Meta's interaction guidance](https://developers.meta.com/vr/design/controllers/),
[locomotion guidance](https://developers.meta.com/vr/design/locomotion-best-practices/)
and [accessibility checklist](https://developers.meta.com/vr/design/accessibility-checklist/).
