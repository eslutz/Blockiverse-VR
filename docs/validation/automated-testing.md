# Editor and simulator validation

Follow [test selection and CI requirements](README.md). Use the project-pinned toolchain and record local versions with each run.

## Unity CLI and Editor connections

Updated 2026-12-12 for Unity CLI 1.3. Run `unity pipeline editors` and
`unity editors running` before batchmode. An interactive editor holds the
project lock even when Pipeline is missing. Work in a separate checkout or
close that editor gracefully before a batch run. Use the
[committed test and build scripts](README.md) for acceptance. For CLI-only
diagnostics, inspect `unity test --help` and `unity build --help`. Always
check for fresh results and the exit status of the actual command.

For live editor commands use `unity command --project-path <checkout>` with
the approved local Pipeline 1.1.0 package. Check the target path and whether
the server is reachable. A dormant editor may appear in cached discovery.
Keep this package local. The old Core 205 HTTP editor bridge and its tool
names are historical. Core 210 no longer contains that directory.

For the runtime XR session use the registered XR Operator stdio proxy.
During this pass the installed Windows proxy was standalone-public v207.0.1
from Meta VR CLI. Windows can redirect the roaming AppData path into the
desktop app's package cache. Check the path visible to the launching process.
When the configured proxy path is missing in the shell, check `metavr tools info xroperator`.
Use [Meta's installation command](https://developers.meta.com/vr/documentation/unity/meta-xr-operator/getting-started/)
`metavr tools install xroperator` in the affected Windows profile and check the configured path again.
Leave the desktop API layer on the version from Core. Tool discovery alone cannot
confirm a live connection. Verify the application name and a focused session.
Run only one operator client against a session. The [environment replay](environment.md)
uses an isolated editor and the desktop simulator identified in its log.

## Meta XR Operator (Runtime Agent Validation)

Added 2026-08-13. Meta XR Operator (experimental, Core SDK `205+`) runs an MCP
server inside the app during Play mode, giving agents runtime access to session
state, frame/composition-layer info, composited eye captures, head/controller
poses, and input injection. Docs: https://developers.meta.com/horizon/documentation/unity/meta-xr-operator/

Historical macOS setup for the 205 SDK. Use the current Windows instructions above.

1. One-time: `Meta > Meta XR Operator > Activate` (persists in EditorPrefs).
2. Per editor session: `Meta > Meta XR Simulator > Activate`.
3. Enter Play mode. On macOS the editor sets `XR_API_LAYER_PATH` /
   `XR_ENABLE_API_LAYERS` automatically at Play entry when activated.
4. Connect through the proxy `~/meta-xr-operator/meta-xr-operator-mcp-proxy`
   (stdio MCP; registered with `claude mcp add meta-xr-operator` in the local
   project config). The editor-side Agent Bridge is registered separately as
   `meta-xr-unity-runtime`.

Hard-learned constraints:

- **Do not open or probe raw connections to `http://localhost:8720/sse` while the
  layer is starting.** Aborted/early SSE connections double-faulted
  `libXrApiLayer_METAX_operator` and crashed the entire editor twice on
  2026-08-13. Wait for `[MetaXROperator] Registered ... tool` lines in the
  project `Logs/Editor.log`, then connect via the proxy only.
- The server exists only during Play mode; it dies with the XR session. If the
  simulator frontend disconnects, restart the simulator app before re-entering
  Play.
- The AI Tools panel's "Run Command" registration buttons fail because Unity's
  process PATH lacks the `claude` CLI; run the `claude mcp add ...` commands from
  a terminal instead.
- Simulator-injected controller input via `openxr_set_controller_input` reaches
  the OpenXR layer but has not been observed to trigger app-level input actions
  (e.g. the pause menu). Use simulator keyboard/mouse or on-device input for
  menu-flow validation.

- **Controllers only track in the simulator if the Touch Plus/Pro interaction profiles are
  enabled for the Standalone target.** The simulator presents Touch Plus/Pro controllers and the
  runtime binds `/interaction_profiles/meta/touch_controller_plus` (or `facebook/touch_controller_pro`);
  with only the legacy Oculus Touch profile enabled, Unity's `<XRController>{Hand}/...` actions stay
  unbound — Operator reports tracked poses while the rig's controllers never move. The bootstrapper
  enables the three Touch profiles for Standalone since 2026-08-19; check with
  `openxr_get_active_interaction_profile` and by reading a controller transform in Play mode.
- **Do not leave `adb forward tcp:8720 tcp:8720` active while targeting the editor.** The forward
  binds `127.0.0.1:8720` on the host and the proxy then reaches the (absent) device server instead of
  the editor's; the proxy reports `Server unavailable / offline`. Remove it with
  `adb forward --remove tcp:8720` before editor sessions, add it for on-device sessions.
- Operator MCP tools are not mounted in every agent session. The proxy is a stdio MCP server that
  takes the backend URL as its first argument (`meta-xr-operator-mcp-proxy http://127.0.0.1:8720`),
  so a small JSON-RPC-over-stdio client works when the registered tools are missing. Bundled tools
  include `openxr_get_controller_pose` with `pose_type: grip|aim` and `base_space`, which is how the
  grip→aim offset for the pointer ray was measured (recorded in the commit history, 2026-08-19).
- On-device Operator sessions need a Development build, `adb shell setprop
  debug.oculus.experimentalEnabled 1`, the forward above, a worn headset (session must reach
  `FOCUSED`), and — for captures — `adb shell setprop debug.meta_xr_operator.request_capture_permission 1`.
  `openxr_set_head_pose` is unavailable on a headset. Details: `.claude/skills/meta-xr-operator-unity-meta-quest`.

Validation evidence 2026-08-13: with Unity 6000.5.8f1 + Meta XR 205.0.0 +
Composition Layers 2.5.0 and the world-space menu baseline, Operator inspection in
the simulator showed the session reaching `FOCUSED`, a single healthy projection
layer at frame end (splash layer released, no rogue quad layers), and composited
captures rendering world, UI, and hands — the July "black screen after splash"
symptom did not reproduce. On-device validation remains outstanding.

## Meta XR Simulator Validation Flow

Use Computer Use for editor-facing validation. Unity MCP may also be used from a local tooling profile when available, but it should not be required for the clean simulator/headset validation signal.

1. Open the Unity project in the target worktree.
2. Activate the simulator from `Meta > Meta XR Simulator > Activate`.
3. Enter Play mode in the `Boot` scene.
4. Drive keyboard/mouse input or forwarded controllers.
5. Capture screenshots for PR evidence.
6. Collect simulator logs from `~/Library/Application Support/MetaXR/MetaXrSimulator/logs` when that directory exists.
7. If session capture is stable locally, capture the session for debugging only. Do not commit `.vrs` or other recording artifacts.

MQDH and physical Touch controller forwarding are only needed when keyboard/mouse input is insufficient for a validation case.

## Sources

- [Unity MCP overview](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.9/manual/unity-mcp-overview.html)
- [Unity MCP setup](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.9/manual/unity-mcp-get-started.html)
- [Meta AI tooling overview](https://developers.meta.com/horizon/documentation/unity/ts-ai-tooling-overview/)
- [Horizon Debug Bridge MCP](https://developers.meta.com/horizon/documentation/unity/ts-mqdh-mcp/)
- [Meta XR Unity MCP Extension](https://developers.meta.com/horizon/documentation/unity/unity-mcp-extension/)
- [Meta AI solutions](https://developers.meta.com/horizon/documentation/unity/ai-solutions/)
- [Unity CLI reference](https://docs.unity.com/en-us/unity-cli/unity-cli-reference)
- [Meta XR Operator](https://developers.meta.com/horizon/documentation/unity/meta-xr-operator/)
- [Meta XR Simulator overview](https://developers.meta.com/horizon/documentation/unity/xrsim-intro/)
- [Meta XR Simulator setup](https://developers.meta.com/horizon/documentation/unity/xrsim-getting-started/)
- [Meta XR Simulator session capture](https://developers.meta.com/horizon/documentation/unity/xrsim-session-capture/)
- [Meta XR Simulator logs](https://developers.meta.com/horizon/documentation/unity/xrsim-logs/)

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
invitation. See the [remaining release checks](../planning/active/quest-social-sessions.md).

## Focused procedures

### Windows XR Operator after a core upgrade or new worktree

Use the pinned packages and active project path. Confirm the Unity process and MCP connection belong to the intended worktree before running the operator. Check that transient OpenXR registrations and Unity Pipeline dependencies stay out of the player build. Inspect the working tree after closing Unity.

### Android diagnostic collection

Check the diagnostic configuration for the actual build target. Record whether crash reporting, analytics and log collection are enabled. Compare the installed release-channel behavior with the [data disclosure](../release/privacy/data-and-safety.md). Keep credentials, identifiers and raw headset recordings out of public logs.

### Co-op building and avatar handoff

Connect a host and guest. Build and remove blocks at the same location, verify the authoritative result on both peers, and repeat through a reconnect. Check local first-person hands, remote head and hand alignment, stale-pose recovery, fallback avatar and return of the loaded model. Follow the [network checks](multiplayer.md).

### Linux client and server compatibility

Match application version, protocol, registry and network prefab configuration. Run an actual client against the packaged Linux server. Verify admission, edits, inventory, restart and rejoin. Reject an incompatible peer before it changes the world.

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
cues](../content/audio/audio-asset-manifest.md). Check remaining actions with the
automated tests and the sound catalog. Listen separately on Quest before
deciding on the final balance. The recorded mix uses paper and wood for
frequent controls and glass for successful crafts and player connections.

### Replaying both controller choices

Use the [isolated simulator setup](environment.md#reproduce).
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

### System menus and focus

On Android the rig combines Unity pause and focus callbacks with OpenXR
session focus, user presence and the system keyboard. The keyboard keeps
its current form. The HUD enters Pause until the player chooses Resume.
Read [Meta's focus guidance](https://developers.meta.com/vr/documentation/unity/unity-focus-awareness/)
and [app lifecycle](https://developers.meta.com/vr/documentation/unity/unity-lifecycle/)
alongside the [menu rules](../game-design/rulesets/voxel_survival_menus.md#67-pause-menu).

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
  [ADR 0007](../architecture/decisions/0007-self-hosted-dedicated-server.md) before using a shared profile.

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
age and entitlement checks. Follow the [remaining checks](../release/store-submission/checklist.md)
on a permitted test account. Record the stage and sanitized response code.
Keep tokens and user IDs out of the capture.
