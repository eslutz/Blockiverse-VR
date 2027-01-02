# Blockiverse VR project memory

Updated 2027-01-01 UTC. Keep durable decisions here and detailed checks in [testing](docs/validation/README.md).

## Private Windows distribution

The [Steam runbook](docs/engineering/steam-private.md) uses one app and a Windows-only
depot. Uploads are unassigned. Check manifests and passwords before manually
assigning alpha, beta or rc. Use the existing app credit after approval.
Require a clean ZIP from the committed Windows packager
and compare both archive and unpacked payload hashes. Keep this separate from Quest releases.

## Quest interaction and Alpha 56 walkthrough

The [December 30 remediation](docs/validation/quest-walkthrough.md) requires fresh worlds (schema 2). The approval protocol stays at 1 until the first official release, so build every peer from the same commit. Use the candidate register for pending gates. The older device receipts below cover earlier binaries only.

The combined fireplace and Grove candidate `40a0f9d5` passed 3,416 EditMode and 565 PlayMode tests. Preserve the full-block brick joint where hoods meet the stack. Standard Lanterns light interiors independently of cooking. Keep the Grove plant material on the same distance fade as the terrain. Repack edited OBJs with `python3 -B scripts/art/flora/build.py --pack` and verify with `--check` before building.

Review `4d7f2aef` is the pre-lantern baseline. The [Quest results](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/walkthrough-offline.md#review-candidate-4d7f2aef)
cover all 12 integrated scenarios and a separate completed graphics trace.
The underwater hitch cleared in both. The shadow run met the application
targets but did not establish the 0.5 ms GPU budget. Use a fresh world.
Keep worn acceptance, the paired-headset check and combat review separate.

Keep investigation source changes in place for Eric to review. Discuss the
results with him before restoring or discarding any investigation source.
Keep unrelated Unity-generated import changes separate from the investigation.

Review `f4a2a4f6` is installed on the Quest. The temporary Comparison
app was removed after verifying Review. Alpha and the private pilot were
unchanged. Normal sensing is enabled. Use the [72 Hz standards](docs/validation/README.md#quest-72-hz-performance-standards)
for future checks. The [prior Comparison measurement](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/walkthrough-offline.md#follow-up-quest-comparison)
of this gameplay source scored monitor for bursts in night walking,
shoreline and Pack. Its overall repeat rate was 0.224%. The repackaged
Review APK has not been run. Full suites and worn checks remain open.

Review `7191288c` is the archived lantern control. The [integrated Quest comparison](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/walkthrough-offline.md#quest-comparison-7191288c)
passed all 12 application checks. Limiting light queries and terrain refreshes
by individual source radius reduced night and storm mesh rebuilds. Runtime
stale counts fell from 103 to 52 across the complete route, versus 45 before
lanterns. Digging recorded nine. Keep the adjacent mesh preparation fix.
Watch night and storm travel, a storm interval with garbage collection,
and the Pack and shoreline bursts in worn review. Alpha and pilot hashes
were unchanged. Normal sensing was verified. This desk approval is spent.
Use only the first eight scenes from [interrupted ef0ccc26](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/walkthrough-offline.md#nearby-mesh-preparation-ef0ccc26).

The previous [Quest comparison for 77bb4f95](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/walkthrough-offline.md#lighting-read-bounds-77bb4f95)
passed all 12 application checks. The bounds check restored 30 rebuilds per
steady digging cycle, down from 38. Digging repeats rose from 52 to 66
in 44 sampled seconds. Keep the bounds fix. A separate [digging trace](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/walkthrough-offline.md#digging-submission-trace-77bb4f95)
found 75 of 87 actual frame reuses at the second consecutive rebuild.
Submission left 7.19 ms for a completion signal taking 10.32 ms at the
median. Use ordinary runs for rates and traces for frame IDs and deadlines.

Use a fresh world for the lighting review. Check the lodge entrance, stairs,
cellar, refueling and the Everlight reward. Every player who finishes all
eleven stories earns one, and it is then an ordinary item. Lanterns burn their
charge underwater. Keep the Keeper Lumen installations fixed. Creative has
unlimited Everlights independent of the story reward.

The [walkthrough register](docs/validation/quest-walkthrough.md) starts at Alpha 56
(`554f11a3`). Later candidates added two distinct, authority-validated belt
references, directional stairs, surfaced paths, connected settlements, lantern
fuel and the story reward state. Use a fresh
world and keep incompatible worlds untouched. See the [final walkthrough register](docs/validation/quest-walkthrough.md)
for Grove, wildlife, sound and controls. A glance reveals a wrist button. Only
selection opens the anchored menu. The stick shortcut remains. The [December
follow-up](docs/validation/quest-walkthrough.md) records the R01 through R44
candidate, test results and remaining headset checks. The
[second worn review](docs/validation/quest-walkthrough.md) supersedes
the earlier Move fallback and occupied-hand pickup behavior. Walk-over
stores without equipping. Grip equips only into an empty grabbing hand when
a Belt slot is available. The host resolves drop contacts. The new fixed
foveation request and local Meta controller conversion still require a
matching, worn Review build. Keep the earlier 72 Hz results with their APK.
Keep pending inputs and pointer focus local. The host checks permissions.
Use the [isolated review build](docs/validation/quest-walkthrough.md)
for technical checks. It does not replace Alpha or the private pilot.
The [performance follow-up](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-performance-review.md#implementation-and-evidence-after-the-review)
uses the existing mesh workers for distant views and reduces frontier and navigation costs.
The [four-issue follow-up](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-performance-review.md#four-diagnostic-follow-ups)
compares fixed-viewport Review builds against the [stationary baseline](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-performance-review.md#quest-3-stationary-desk-capture).
The first candidate reduced the worst swim interval but regressed compositor delivery when
digging. Avoid promoting that candidate. The lighting correction passed 137 EditMode and
44 PlayMode checks. All four 64-actor Editor median p95s were within 0.5 ms across three
runs, with individual outliers. The stress fixtures and observed Quest populations differ.
The [offline follow-up](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-performance-review.md#offline-walkthrough-follow-up)
and [Editor checks](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-performance-review.md#focused-editor-allocation-checks)
cover allocations, collider jobs and Netcode cleanup. Full validation, XR simulator rain,
a normal automatic-resolution Review and seed 2718 growth timing remain open.
The [independent review](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/alpha56-walkthrough.md#independent-verification-after-handoff)
on `582bd86e` predates these changes.
An earlier [fixed-viewport Review](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-performance-review.md#npc-timing-storm-allocations-and-repeated-digging-frames)
`Builds/Android/W56-Delivery4-review.apk` (`c7b1823aa715`) was installed and verified.
57/57 focused PlayMode checks passed. The seed 6401 desk run passed all ten app and
NPC thresholds. Digging repeats fell from 58 to 13 over 44 seconds and storm peak
allocation fell 74%. See PerformanceFollowup/Delivery4/Report.md for remaining spikes.
Normal proximity was restored. Alpha and pilot remained unchanged. Keep worn review and
release on hold.

**Unattended Quest tests.** For an explicitly approved desk run, use the [diagnostic launcher](scripts/diagnostics/README.md)
from this worktree in Git Bash. Keep Unity closed. Use one authorized USB Quest, unworn,
stationary in a lit room with normal proximity and no boundary prompt. Verify the installed
Review hash separately. A stopped Review can be upgraded over USB at idle Home. Waking the
display alone can leave the map inactive. The timed desk override can request initial
tracking before launch. Require three active-map 6DoF samples. Set `SERIAL`, `ADB`, `APK`
and an external `OUT` folder. The fixed-viewport command is below.

```bash
bash scripts/diagnostics/quest-measure.sh --serial "$SERIAL" --adb "$ADB" --apk "$APK" \
  --out "$OUT" --label "desk-6401-$(date +%Y%m%d-%H%M%S)" --mode scenarios --seed 6401 --resolution fixed --desk approved
```

For the approved final set use two invocations with distinct labels. Run
`--mode dry-walk,dry-sprint,comparison` then `--mode integrated`. Leave
automatic resolution on. Only comparison mode fixes the viewport. Keep the
two sessions separate to fit the timed sensor window. The launcher wakes standby once,
allows up to 30 seconds for initial tracking at Home, and checks three consecutive
samples before each launch. Never retry after loss of lock. The batch shares one
15-minute Meta proximity timeout and restores the sensor on exit.
For each explicitly approved cold start add `--startup-wait approved` to allow
up to 30 seconds for the first system screen to clear **on its own** when acquiring a
dormant map or waiting for the first valid HMD pose. The same 30 seconds cover wake,
acquisition and three stable checks. An invalid pose after lock stops immediately.
Default behavior stops on a prompt. Never dismiss a prompt, retry an
interrupted route automatically or launch without confirmed tracking. A later
prompt, movement, tracking loss, suspension or focus loss stops the capture.
Preflight records tracking classifications in the run’s `.device.txt` file.
Keep each stopped receipt. Use a fresh label for any later authorized start.
Do not restart a completed batch to fill in a different one. See the earlier
[local Review evidence](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/walkthrough-final.md#local-candidate-fc329389)
for the creature audition and paused human reactions. The latest run
compared all 12 integrated scenarios with `b6484fdd`. The separate movement
session was last measured on `eb232210`. The latest shadow run used `4d7f2aef`.
Verify `hzdb --device "$SERIAL" device proximity status` reports normal behavior after
every exit. Require a fresh receipt matching the build, run and expected
sections (ten for scenarios, twelve for integrated), `presenceOverridden=true`
and zero startup pauses. Keep desk results separate from worn acceptance.
The approved sessions are complete. Obtain fresh approval for a new session.

Single USB runs on Quest 3 of `661e17f3` on 26 December met 71.5 FPS with at most
1% late application intervals across eleven legs and twenty scenarios. Three matched pairs are open, and battery is not measured.
See the [timing result](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/alpha56-walkthrough.md#quest-timing).
The owner chose two settings: land from 288 blocks away draws two blocks as one (`CoarseChunks`), and Unity's
automatic dynamic resolution may go down to 0.7. The earlier swim hitch of about 0.2 s predates the fixed-viewport comparison above.
GPU times in the headset log follow the performance level, not the MHz printed beside it. Compare at one level.
Builds that carry dynamic resolution also reach level 5, sometimes 8% faster than 4 and sometimes not. The far
returns pass by less than the spread between runs.
Keep the 72 Hz target and actual device stereo verification open.
65 findings have implementations. A56-67 is diagnosis only. See the review table
for defects found before the gate. Physical acceptance stays open for all ranks.
Reserve one integration PR for all priorities. Obtain final approval of the
reviewed changes before merging or publishing.

The wire also carries inventory revisions, rest decisions, terrain and
calendar identity. Preserve compatible older terrain and linear-clock
worlds on their original bases. Fresh Survival uses the new jambs and
headers, a 20-minute day and 12-minute night. Keep recipe pins private
to each player and world until unpinned. See the [regression map](docs/validation/quest-walkthrough.md)
and [environment checks](docs/validation/environment.md).

Either hand may own the one active pointer. A switch press only transfers
focus. In gameplay a food-holding hand can use its item without taking
focus. See the [controls](docs/game-design/rulesets/voxel_survival_menus.md).
Only active control surfaces may capture rays. Raise either wrist or click
the turn stick for the Belt, status, pins and destinations. Menu saves solo
and host worlds. Pack, Journal and in-person visits keep time running.
Leave closes a visit. A relationship change needs a separate confirmation.

## Streamed worlds (2026-12-21)

[ADR 0013](docs/architecture/decisions/0013-streamed-worlds.md) introduced a fixed 384 × 384 core for solo worlds and hosted Survival Terrain (256 × 256 for hosted Flat Builder) plus frontier columns streamed around every player to ±8,192 blocks. The World Size selector is gone. Read blocks with `world.Contains`, gate sims with `world.Simulates`, validate saved or wire positions with `Bounds.WithinLimit`. The host alone simulates the frontier and broadcasts its changes. Not yet checked on a headset: streaming cost and the look of the 160 m loaded edge. Late join and saves include both changed cells and state-only cells. Only the core has towns.

Alpha 52 moved towns and added Reedwater. Require a fresh world for incompatible Survival Terrain saves and preserve the original, including when hosting. See the [test matrix and Quest route](docs/validation/environment.md). The [manifest checks](docs/game-design/rulesets/voxel_save_versioning_schema.md#alpha-52-world-compatibility) cannot identify older worlds already rewritten by Alpha 52.

## Living settlements (2026-12-18)

Owen wears the selected A frames, rounded black acetate with gold hinge pins up close. Bake the glasses with his head at all three detail levels and refresh his entry in FieldGrips.json whenever vertex counts change.

The full cast is selected. Keep Nell, Iri and Ben. Bram 6 is selected for future takes, with `Part("am_fenrir", "am_onyx", 0.48, 1.09, 0.97, 0.17)` and an amused delivery for his cocky audition. Owen L is selected with `Part("am_santa", "am_adam", 0.33, 1.18, 1, 0.13)`, amused delivery in the sample, light New Jersey inflection and no artificial gravel. Use the revised Della, Clara, Kate, Mara and Tess and worker reactions 2 and 3. Owen's mesh and three work sounds per job need in-game review.

Eric approved the recordings. Unity now has 124 story takes, 613 replacement performances, 256 preserved originals and the matching 993-line timing bank. Worker looks 2 and 3 use the new reactions. The 82 field sounds include three work variations per trade with no consecutive repeats.

Use fresh worlds for this feature. No old-save migration or extra terrain revision.
Survival records sites while generating terrain. The host runs [population logic](Assets/Blockiverse/Scripts/Npc/)
and sends private journal progress. Darkness enables encounters. Bright light forces retreat without damage.
Clara and Della are partners. Kate is a warrior with no rank. See the [guide](docs/player-guides/living-settlements/README.md)
and [validation notes](docs/validation/residents.md). Physical Quest checks remain open.

The journal retains a private 64-bit discovery mask, 16-bit story masks and host-owned
social state. Use catalog families, profile indices and personal story ownership.
Ten residents have 45 permanent bonds. Each perspective uses a reviewed local
recording shared by Connections and the optional relay. Romance requires current entitled adult solo
play. An invitation expires on reload. Only completed milestones are persisted.
[Generate the Field Guide](scripts/field_guide.py) from the Unity registry snapshot.
Keep the in-game data, both printable guides and the review site in step.

The [workday](docs/validation/residents.md) begins at Wickkeeper Lodge.
Use a fresh schema 2 Survival world with seed 6401 and the 384-block core.
Clients and servers need matching builds. Use host voxel routing for residents.

Ordinary Alpha uses recorded conversations. No microphone, learned notes or
enrollment. The [recording workflow](scripts/npc_dialogue/README.md) tracks
reviewed audio, matching timings and package verification for all ten residents.
Preserve the separate [legacy pilot](docs/validation/private-voice-pilot.md),
its encrypted data, invitations and spending ledger.

After verifying the signed Alpha, merge its exact main commit into
`pilot/gen-ai-alpha-refresh`. Preserve the combined app's signer, existing
ID, enrollment, consent and microphone state. Check OpenAI Realtime,
MiniCPM-o with Kokoro and PersonaPlex without live conversations or spending.
Keep local visits offline. The earlier [comparison scenarios](docs/validation/resident-benchmark.md)
remain useful as human test plans. They do not authorize a live test.

Alpha run 47 stopped before upload because the first cast verifier only
recognized bundled development data. Keep both Unity layouts in the
package tests, including loose GUID assets and numbered release parts.

Local Group 1 validation passed 2,529 EditMode and 347 PlayMode tests, the
13,951-world survey and the three-size wildlife survey. The Linux container
saved and restarted offline. The development APK passed the cast, guide,
signature, alignment and rendering checks. The recording gate passed for
all ten residents after import. Use the protected Alpha workflow receipt
to identify the signed revision and the separate Meta upload result.

Small settlements use two or three workers with reserved shifts and distinct looks.
Wild spawns respect nearby groups and observer direction. Physical actor bodies
are pooled with the models. The personal Journal is for reading. Keep
trades, care, quests and conversations on the nearby target.

All 53 actor types use [offline-authored rigs](scripts/art/living/README.md). There are
112 appearances and three detail levels each. Clara, Della and Kate rotate four hairstyles.
Keep the selected B smiles on Nell (14% narrower), Iri and Ben (10% narrower each).
Tess keeps the width and tilt of her smile with a third less visible enamel.
Use the six [villager cuts](scripts/art/living/village_hair.py) across all ten trades.
Keep looks 2, 3 and 6 clean-shaven with distinct brows, lips and jawlines. Look 3 has
chestnut waves and a younger face with a tapered jaw. Fit all cuts under both hats at every detail level.
Preserve Clara's approved face, half-up portrait C and fit 145/200 with independent torso
and bust contours. The fit slider is for offline review only. Keep Bram's lighter complexion
and continuous grey beard. Kate uses face F, chestnut 4, the gathered red cloak and
woven serpent B. Her right ear has a bar through both upper folds, her left has two
rings and each lobe has two studs. The tunic spans the bust smoothly below the V.
Keep the separate skin contours and check the strap above the clasp on a head turn.
Della, Nell and Mara have separate blouse and body surfaces. Pin Iri’s cape under the pack until it clears the base.
Mara (1.58 m) has honey-blonde waves, a teal headband and a gathered berry blouse.
Her cream apron sits under the belt and over the jacket. Owen (1.72 m) has a rounded
waistcoat, a bald crown and a silver handlebar moustache.
Use `FieldArtReview.Inn` to compare them with Della and Bram at the same scale.
Check in the source atlases, `.bvskin` files and Unity metadata.
Keep `Review.html`, the audition pages, `Lineup.html`, `Inspect.html`, GLBs and captures under ignored `TestResults/Unity/CharacterPilot`.
Test `Creature-photos.html` and `Creatures.html` as single files. Previewers may only receive the HTML, so embed the images in both.
Preserve the approved human designs. For all 33 creatures, repeat the [four-world survey](docs/validation/residents.md#creature-survey)
and check the captured model against its host encounter before rebuilding the offline archive.

## Survival controls (2026-12-22)

Physical Swing starts enabled alongside timed Grip mining. Use controlled
contact with the working edge or either free fist. Keep variable strike
strength (16/8/4 light/regular/strong Branchwood punches). Preserve held
items during automatic pickup. See [mining rules](docs/game-design/rulesets/voxel_survival_ruleset.md#61-mining-formula).

## Where to start

- Read [CLAUDE.md](CLAUDE.md) via [AGENTS.md](AGENTS.md). Use the [rulesets](docs/game-design/rulesets/) for design, [execution plan](docs/planning/roadmap.md) for sequencing and [ADRs](docs/architecture/decisions/) for architectural decisions.
- The upstream is [eslutz/Blockiverse-VR](https://github.com/eslutz/Blockiverse-VR). Check the live branch and worktree. Fetch before branching. Earlier stale local branches missed the merged UI Toolkit migration. Avoid restoring generated assets from a different revision.
- [PR #358](https://github.com/eslutz/Blockiverse-VR/pull/358) covers the December audit on `feature/quest-inventory-and-runtime`. The subsequent Grove pass is local. Eric requested closure of #337, #316, #320 and #340. All four are closed. No merge or release was authorized. [Quest modernization](docs/validation/automated-testing.md) maps the local changes to #291, #316, #317, #320, #337, #338 and #340. [Environment checks](docs/validation/environment.md) covers the desktop replays.
- The initial worktree included local simulator tooling in the manifest, lockfile and Standalone OpenXR API layer, repository instructions, ignore rules, testing notes and a Core 205 bridge fix. Keep local tooling separate when preparing a patch. Preserve the original design study under `docs/quest-ui/` as an external reference. Never stage generated evidence, credentials, signing material, Unity caches, test saves or local operator binaries.
- Preserve both compact Field Journal themes independently of daylight. Keep all ten Belt slots and one recipe pin on the wrist. Ignore legacy HUD positions without deleting saved data. Slot labels follow pointers or focus and clear on exit. Selection survives.

## Toolchain and build boundaries · 2026-12-13

- [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt), [manifest](Packages/manifest.json) and [lockfile](Packages/packages-lock.json) are authoritative. Unity 6000.7.0f1, matching Android and Linux server support, URP 17.7, XRI 3.7, OpenXR 1.19, NGO 3.3 and Transport 6.7 were used in this pass. Prefer the latest compatible stable versions and recheck official releases before upgrades. Test them in isolation.
- Core and Platform use Meta 210.0.0. Avatars and sample assets use 40.0.1. Core is embedded for NGO compatibility and agent isolation. Run `scripts/unity/verify-meta-packages.py`. See the [package notes](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/meta-xr-simulator-and-mcp.md#unity-package-notes) for archive reconstruction and the player credential boundary. Ignoring a resource in Git alone does not keep its contents out of a Unity player. Keep the sample presets and the Android Operator service out of the APK.
- Unity CLI 1.3.0 is the active standalone CLI. Run `unity pipeline editors` and `unity editors running` before batch work. Do not compete with an editor lock. The local Pipeline 1.1.0 package and Meta XR Operator layer are for interactive work. Check the published player configuration without them. Keep the XR Simulator selection process-local. Use a single client with the registered proxy and the port from that editor session.
- The October 2026 local desktop setup is historical. The 205 HTTP MCP server needed an empty HTTP 202 for ID-less initialized notifications. The original patch and notes were retained locally. SDK 210 no longer ships that file. There is no reason to restore the old registration, token, listener or long-lived WMI launch. Use the [Windows Operator runbook](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/meta-xr-simulator-and-mcp.md#windows-xr-operator-after-a-core-upgrade-or-new-worktree).
- The project deliberately uses Classic Activity for the Quest system keyboard. Meta's setup tool flags GameActivity as required. Keep the conflict visible for a later keyboard and release check. The app owns NGO startup. Leave `EnableClientServerBootstrap` off in `Assets/NetcodeConfig.asset`.
- Run `scripts/unity/review/check_urp_resources.py` on source before importing. A cold import cleared the list during a successful suite. The Android player contained all 21 expected entries. See [the serialization checks](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-modernization.md#checking-the-serialized-build-settings). Keep temporary Netcode script order entries out of the source preload list and the AR simulation setting bound to the tracked asset.
- Do not accept incidental package, analytics, Addressables or importer rewrites from a target switch. The generated URP global settings must retain XR, variable rate shading and the other runtime resource references. Reconcile by resource type and ID. A blank runtime list can survive an apparently successful import.

## Gameplay and persistence · 2026-12-13

- [Boot](Assets/Blockiverse/Scenes/Boot.unity) is the normal in-game entry point. Keep changes to generated scenes, the rig, materials and Android configuration reproducible through `BlockiverseProjectBootstrapper`. Re-run the generator after source changes. Check the whole diff, including package-managed defines. Old App UI and Sentis symbols belong to packages removed in August.
- Menus and contextual displays use world-space UI Toolkit with the XRI input bridge, native panel coordinates, localized strings and common styles. [ADR 0010](docs/architecture/decisions/0010-ui-toolkit-runtime-ui.md) and [ADR 0011](docs/architecture/decisions/0011-unity-localization-adoption.md) cover those decisions. Optional per-screen USS loads by **document name**. Splitting UXML without moving its selectors can leave an unstyled but functioning panel. Test rays, navigation, close and reopen, and both scale extremes.
- Keep both controllers equivalent for Use and Take. Swap sticks moves the face buttons too. One-controller mode uses the chosen stick for movement and turning. Gate changes on release and recentering. Audio uses the shared gait and live supporting block. Keep circular support at submerged ledges. A shallow supported eye dip can change sight and sound while gravity stays on.
- The 141 inventory icons, 49 model prefabs and current environment textures are source art. Rebuild the equipped bundles, including their Addressables catalog, during packaging. Local and remote tools map model +Y to the converted OpenXR grip +Z. Keep aiming independent. See the [grip comparison](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-modernization.md#checking-grip-alignment). Held tools retain individual durability. Grip pickup and a new use press are separate operations. Paletin Bar has its own silver and mint ingot icon and matching equipped mesh.
- The host owns ground stacks, inventory transfers, stations, world edits and the population. Use protocol **12** on both ends. The initial snapshot carries the host’s game mode. Keep Swing progress host-side and separate from timed Grip mining. The client waits for the host's world and inventory snapshots from the current connection before entering play. Wait for network shutdown before recreating the title world. Keep an active save if a write fails. Server avatars require tracking anchors even without a graphics device. Test authority, capacity, position, input limits, rollback and reconnect. Use the versioned [save schema](docs/game-design/rulesets/voxel_save_versioning_schema.md). Check canonical IDs and state data independently from render definitions.
- [Server security](docs/engineering/server/security-posture.md) distinguishes admission, Meta identity, encryption and access control. The join secret uses a post-connect nonce challenge. Do not send it with the approval payload. Hold snapshots and gameplay data until authorization. Validate DTLS against the embedded roots. By default a local bookmark can hold the accepted room password in plain text. The LAN preference can remove saved passwords and disable future storage while preserving trust settings. Treat those files as private. Keep server credentials in restricted files. Keep external party chat and ordinary LAN play independent of Meta availability. Signed-in profile use requires current entitlement, identity and an eligible age result. Unknown, late or failed responses must preserve the fallback. Native invitations use the [gated LAN flow](docs/planning/active/quest-social-sessions.md) and remain disabled.
- A Mirror Pane displays a bounded local third-person view. The Horizon avatar path depends on an eligible platform session and working tracking providers. A remote peer and the mirror share the tracked block character. Wait for a fresh pose to show remote visuals. Legs remain outside the first-person Meta view.

## Render and simulation invariants · 2026-12-14

- `ChunkSightlines` keeps unreachable chunks out of the picture and `DistantChunkMesh` simplifies columns from seven chunks away. Both change renderers only: collision, targeting and shadows stay. A far chunk drops its lake bed, so it closes the lake with a wall at its border and keeps every face that touches the next column. `ChunkMeshWork` builds surfaces beyond two chunks on worker threads from a main-thread copy of the blocks and light, never from the live world. Chunks near the viewer are built at once. Measure the effect with `scripts/diagnostics`. Never run Unity on the PC during a headset run, because it restarts adb.
- Keep solidity, face occlusion, light transmission, render shape and passability separate. Leaves transmit a fraction of skylight and must allow faces behind their cutouts. Avoid coincident geometry at leaf boundaries. Ignore passable vegetation and fluids for support and teleport while retaining interaction with them. Physics layers 13 and 15 are intentional. The interaction and UI or teleport masks have separate purposes.
- [Grove](docs/validation/art-and-audio.md) is the default, Enhanced the other built-in. Preserve legacy save IDs across fallback and optional archive installation. Keep the earlier Art and gameplay views when adding to the private review.
- Soil crops grow by sunlight alone (Eric, 2026-12-31). Lamps and fires never count, because only the host tracks their fuel. Water plants and cave fungi still use total light.
- Thin weather caps are separate from ground snowpack. The host advances snow and spent Spark Flare fuel. Carried torches, Lanterns and Everlights share the local light budget with placed fixtures. LightSources separates source levels through 30 from calibrated output, radius and gameplay light capped at 15. Sample the moving wick at its tip. A liquid directly above a placed torch douses it. Use the fluid surface triangles for contact, immersion and hazards. See the [environment rules](docs/game-design/rulesets/voxel_world_environment_effects.md).
- Grove uses [126 authored models](scripts/art/flora/README.md) and a dedicated palette. Preload `PlantModels` on the main thread before worker meshing. Preserve Enhanced and other packs' legacy plants. Grove also provides distinct seamless snowcap turf and snow textures. Use `python scripts/art/flora/build.py --check` to verify packed data. Use `--pack` to retain hand-edited OBJ sources.
- The integrated plant branch also rejects non-finite dropped-item positions on ARM and allows joining guests to queue 8,192 changes during initial world construction.
- The December 14 Studio pass uses per-part UV strips and separate end faces for all 49 tools. Regenerate through `scripts/art/build_tool_art.py` and keep the grip, collider and prefab references. Never project a whole concept painting onto a part. Sample all exposed fed landings, with one local wash per fluid group and the same trigger for each hot pop and shower. [Capture both video and stereo](docs/validation/art-and-audio.md#compare-tool-surfaces-and-capture-stereo-sound). Add review chapters alongside existing ones, including Field Journal and the 49-tool grid.
- Keep 16 columns in the atlas. Append rows and update both the offline and runtime row counts, the texture limits and all affected atlases together. Keep the tile index stable. Gameplay definitions and save identity are independent from the selected art pack.
- [ADR 0006](docs/architecture/decisions/0006-quest-openxr-rendering-and-asset-policy.md) and the [environment rules](docs/game-design/rulesets/voxel_world_environment_effects.md) own lighting. A single directional light covers sun and moon. The Quest baseline uses Forward, one 1024 main shadow cascade and a limited additional light budget. Check URP build prefiltering against the player as well as the editor.
- Vertex colour in the lit voxel path carries skylight, emitter occlusion and self-emission. Use the shadow map for a shadowed punctual light and the baked emitter term for an unshadowed one. Multiplying both makes shadows step along block boundaries. Gameplay growth reads the air light. Eric retained crystal values of 7 and 5 and the canopy diffuse floor of 0.25. Revisit farming tests if these change.
- In the sky path the vertex stream carries literal sRGB. Convert it in the shader in a linear project. The skybox ground, distance fog, cloud rim and horizon skirt must agree. Clear through Overcast use the geometry deck. Precipitation and fog use the sky veil. Use materials that honor the particle colour stream. Keep atmospheric particles bounded and stop their local sources at menu, immersion and world teardown.
- Ambience starts at 30% and music at 20%. A previously saved 60% ambience or 50% music default takes the quieter level independently. Subsequent slider choices persist.
- [Audio manifest](docs/content/audio/audio-asset-manifest.md) owns provenance. Its generation scripts and offline finishing steps are under `scripts/audio`. Keep licensed masters in the external staging directory or set `BLOCKIVERSE_AUDIO_STAGING`. The Sonniss license forbids AI training. Preserve filenames and path-derived GUIDs. The original generator owns music, Classic blocks, bandage, snow and quench. Environmental renders use NumPy and first-pass masters. Keep dry wind and snow separate, with one stroke rotation across the waterline. Validate the committed files and the generator independently. CI runs the former. Check levels, loop continuity and low-frequency energy. A licensed raw recording is not a shippable game asset by itself.

## Validation, release and handoff · 2026-12-14

- Unity 6.7 moved diagnostic collection to build profiles. Keep it disabled on Android. The [December 14 Studio run](docs/validation/art-and-audio.md) passed 2,193 EditMode and 257 PlayMode tests in an isolated project with graphics and no skips. The earlier six environment routes passed 1,230 checks and the controller routes passed 226. Two [independent Boot clients](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-modernization.md#two-boot-instances) also checked the shared world through a disconnect and rejoin. Both local player exports passed the editor-data scan. The Linux server passed cold start, upgrade and client visits on matching and translated ports. Two complete Meta reports agreed on 92 of 98 tasks. [Results and limits](docs/validation/automated-testing.md) separate these from device and service checks.
- Use focused tests during iteration, then `scripts/unity/run-tests.sh` for EditMode and PlayMode. Use the repository commands in [testing](docs/validation/README.md) for player builds. The runner checks exit status, suite coverage and fresh, completed NUnit results. A clean process exit alone does not establish that any tests ran. The private test root covers saves, bookmarks and preferences. Never clean a developer's normal profile or treat its contents as fixtures.
- Desktop XR uses Meta XR Simulator 207.1, the Operator API layer on Windows and the single 207.0.1 proxy. No raw SSE probes. The December test used the in-game Boot route with private test worlds. See the [six environment runs](docs/validation/environment.md) for movement and audio validation and [both one-controller routes](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-modernization.md#replaying-both-controller-choices) for tracked controls and inventory. Verify mixer PCM as well as cue names. The [journal score](docs/content/audio/audio-asset-manifest.md) has 31 cues. Pointing stays silent and a completed action should have one outcome sound. Keep replay code and any external-server fixture out of shipping scenes. See the [local server test](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-modernization.md#linux-client-and-server-compatibility).
- Keep Gradle signing work out of shared caches. The alpha workflow caches public UPM content only. [Signing checks](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-modernization.md#protecting-android-signing-data) use synthetic settings.
- [Quest CI](.github/workflows/quest-ci.yml) validates pull requests. Alpha and promotion workflows require an explicit age group. The repository variable was `MIXED_AGES` at this review. A local APK does not establish channel access. No production upload or promotion was attempted. On December 13 the registered app ID matched the desktop and Android settings. User ID, User profile, User age group and Avatars showed Active. Eric confirmed organization verification. On December 14 the dashboard also showed [Deep Linking and Invites](docs/release/compliance/meta-access-review.md) as Active. Keep the destination and feature flag separate from these grants. The [private Beta](docs/validation/release-acceptance.md) is empty. Retain the approval rules for all protected channels and recheck the grants before release.
- The wiki and website are separate repositories. Their branches can publish on push. Review local changes and the destination first. Keep any wiki-local agent instructions out of publication. This pass leaves review patches only.
- No physical-device run was requested for this pass. Leave account-backed Horizon rendering, the Quest system keyboard, comfort, headset speakers, sustained GPU timing and physical multiplayer checks open. See [open issues](https://github.com/eslutz/Blockiverse-VR/blob/37a557fe5db02b7b7cfaa75ad6a656c710cf6859/docs/testing/quest-modernization.md#open-issue-review). #317 uses gated same-LAN Quest invitations. See [activation and player flow](docs/planning/active/quest-social-sessions.md).
- Windows currently uses 6000.7.0f1. Hub 4.0.3 replaced Hub 3.22.4. Only the 6000.7 editor remains. The retired CLI copies and old Meta MCP processes were removed. The previous 50 worlds and five local bookmarks were removed with approval. Keep all new fixtures under the isolated profile. Use the Windows guide for historical Blender and editor bridge checks. Keep Unity's retired in-editor MCP registration out of this setup.
