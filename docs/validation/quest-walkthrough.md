# Alpha 56 walkthrough remediation

This register follows the December 30 walkthrough and its combined implementation plan. Record the exact commit and APK under test. Use **new worlds only**, starting with Survival, Grove and seed **6401**. Keep incompatible slots intact. A green simulation test cannot establish how a controller feels or what the player sees in the headset.

## Scope and evidence

| Findings | Implemented behavior | Evidence to check |
|---|---|---|
| R01, N01–N04 and creation decisions | Aligned header and advanced options, eight biome choices, five times, combined Hunger & Thirst, optional named cast and quests. First eligible Survival join gives a spade and torch. Check [dedicated enrollment](../engineering/server/security-posture.md) with changed reconnect credentials. | World option tests, starter grant persistence, host and guest replay, server configuration. Verify a fresh spawn and a returning player. |
| R02, D01–D02, N05–N11 | Small wrist launcher, Menu toggle, temperature units and warnings, pointer handoff before consumption, belt ownership, longer teleport. | Rig and ray, comfort, gesture and teleport cases. Check each wrist, seated and standing, and switched controls. |
| R03–R08, D03, D06, D09–D10, D16–D17 | Press feedback, immediate dual-hand Equip, count-first Split, safe cancellation, grip, falling items, support and stair outline. | Inventory, equipment, placement, furniture, drop, interaction and multiplayer cases. Compare selection and quantity panels, hand alignment and off-centre impacts. |
| D11–D12, N12–N20 | Removed the stake light. Safe Passage awards three fueled Lanterns. Craft and place posts, attach and retrieve lamps. Town centrepieces, shared spacing, darkness control, flame and service. | Post and fixture placement tests, seed coverage, fuel cases and Lamptender presentation. Inspect hanging heights, flask contact and daylight transitions. |
| R09–R11, D08, D20, N21–N22 | Shadow filtering and leaf caster changes, door and exterior light separation, clear solar and lunar disks, rain on exposed water. | Shadow motion comparisons, daylight and isolated emitter tests, moon and water rendering cases. Check stereo edges, color bleed, overcast glow and ring visibility. |
| R12–R13, R15, D04–D05, D07, D13–D15, N23–N33 | Closed and consistently mounted doors, crossings, travel and work, activity labels, sleeping poses, gear, wildlife rest and hostile retreat. | Streets, doors, population, navigation, rest and hostile cases. Check gear on waking, pillow contact, stationary labels and hostile movement on shore. |
| R14, D18–D19, N34–N37 | Shore-aware silt and reeds, daily berry progression and in-place harvest. Grove draws the authored wild and garden models. | Habitat, vegetation, geometry and crop tests. Check fresh water and brine separately. Review S0 through S5 against actual yield. |
| Indoor fire and smoke | Standard Lanterns provide indoor light. The lodge, bakery and inn get charged Fireplaces with masonry Chimneys. A spent Fireplace cannot cook, light the room or emit smoke. | Probe the fire, the vent and the cold room separately. Check the current station hint, lighting and fuel on both peers. |

## Indoor fire checks

- Craft one Fireplace at a Build Table from four Cutstone Blocks and one Campfire. Craft two Chimney blocks from two Cutstone Blocks. A Survival fireplace starts empty. Aim a Work Plank or Embercoal at it and press the trigger. On Hard, time one fuel item through three or seven full days respectively, including daylight. Normal uses 4.5 or 10.5 days and Easy uses 6 or 14. Verify that a rejected full charge costs nothing and that oil cannot be used.
- Check cooking with a charged Fireplace, an empty Fireplace and a Campfire in isolation. Save just before burnout, then reload and join from a second client. Burnout must disable the light, flame, smoke source and cooking access. A recovered fireplace carries no fuel. Generated kitchens must still have light available independently of cooking.
- Place each fire in a sealed cabin. Look for ceiling smoke first, then lower layers. Check an open door, glass window, roof opening and a vertical Chimney. Cap the stack, then remove the cap. Smoke must escape outside without passing through solid walls, a closed door or the sides of a flue. This is local visual smoke. It causes no damage and is rebuilt as players approach. The client samples at most eight nearby fires within 20 blocks and stores up to 512 affected cells.
- Join two or three matching fires across a chunk boundary on each axis. Check the combined bed, changed flames, shared chimney plume and faster smoke buildup with the outlet capped. Let the middle section burn out, then remove it. Only the removal should separate the masonry. Check diagonal and mixed pairs remain separate.
- Cover three Fireplaces with one full Chimney row. Add a second row and check the raised opening. Move the single stack from the centre to the right edge. Verify a single plume at its tip and no smoke through the shoulders. Cap and reopen the stack. Repeat across a chunk seam and after a reload.
- Enable `BLOCKIVERSE_HEARTH_PREVIEWS=1` for the graphics PlayMode run to compare both eyes with the same room sealed, cleared and viewed above its chimney. Check `TestResults/Unity/Hearth` and the fireplace PNGs under the EditMode mesh review directory. Its `installed_*.png` views show the full-width brick junction in four furnished rooms. These use staged rooms to illustrate construction, independently from the procedural building tests. The room views and `lantern_detail.png` sample the same fixture particle batch at 1.72 seconds. Set BLOCKIVERSE_CAMP_VIDEO=1 and BLOCKIVERSE_FLAME_VIDEO=1 with BLOCKIVERSE_MESH_REVIEW pointing to an output directory to capture 180 frames per fixture at 30 fps in EditMode. Check flame motion separately in PlayMode. Verify standby, depletion, underwater use and wrist rotation.


## Verification status

### Partially validated

The desktop views exercise sky clarity, rain, the sleeping and refueling poses, held-item tilt, drop behavior, fixtures and moving shadows. Verify the thin highlights around the door hardware in the headset. Inspect the wrist, pointer, thumb and menu depth with real hand poses. Check haptic timing and comfort during travel. Include close and distant views of the Grove models in the physical review.

### Implemented and awaiting verification

The merged source contains the changes in the table. The Review APK build, installation and related testing were deferred at the owner’s request. The local server checks cover one client. Multiplayer on two physical headsets and testing against a real controller remain separate checks.

### Remaining work

When device work resumes, build a matching Review APK and run a fresh approved desk comparison before a worn walkthrough. No performance result from an earlier APK transfers to this one.

## Grove model review

- [Model sources](../../scripts/art/flora/README.md) include 30 wild meshes and four stages of each of 24 garden plants. Check the shipped data against the OBJ files with `python -B scripts/art/flora/build.py --check`.
- Check the visible berry count, Loomflax, reeds, wet roots, lily depth and dormant gardens. Review Potter’s Ochre separately. The owner accepted the lantern post, Surface Pebbles and Resin Knot.
- Walk across the detail boundary, change from Grove to Enhanced and back, then check held, dropped, planted and world forms. Confirm that interaction and harvest stay consistent and that all 108 texture sources contribute to the atlas, including the two Grove snow changes.
## Worn checks after the automated and hardware gates

1. Create a world, confirm the clock and loadout, and inspect temperature on each wrist. Use Menu, dismiss it, switch hands holding food, then use the item.
2. Equip from both sides of Pack. Split three of four, cancel and repeat. Drop balanced and off-centre piles. Check the thumb, lantern handle, stairs and unsupported placement.
3. Compare flat teleport travel and tree-to-ground descent. Verify blocked targets and safe return to walking.
4. Follow a maintained path at dusk. Look across a solid shadow and a canopy. Check open and closed doors with the outside lamp behind a solid wall, a civic Lumen, a mounted flame and a keeper pouring oil.
5. Check a villager through a shared doorway and on a route, inspect activities with food in hand, then check hair, covers, breathing, gear and wildlife at rest.
6. Compare the Grove plants, one growing and one mature bush, yield and regrowth. Inspect both kinds of shoreline.
7. Compare clear skies with overcast, rain rings above and below shelter, and a retreating hostile near water. Record observed behavior separately from suspected causes.

## Earlier findings still requiring a wearer

Keep Snap enabled. Stop on discomfort and do not repeat known double-vision or smooth-turn triggers. Arm shortening was explicitly excluded. Ambient human voice reactions remain on hold.

| Area | Check |
| --- | --- |
| Hands and input | Verify both eye buffers, seated and standing grip, wrist placement, thumb contact, hand switching, tracking recovery and item poses. |
| Pack | Verify immediate grab feedback, split and cancel, placement, both Equip pointers, belt cycling, held inventory updates and multi-item pickup. |
| World | Check settlement routes, matching stairs, water entry, unsupported finds, door mounting, lantern spacing, fireplace fuel, refueling and smoke. |
| Lighting | Check indoor light leaks and black patches, shadows on solid objects and foliage, sky clarity, moon phases, water impacts and underwater visibility. |
| Residents and creatures | Check activity labels, walking, equipment, pillow contact, sleep reactions, hostile movement, sound variety and material occlusion. |
| Cooperative play | Run the [host and guest checks](multiplayer.md) separately, including save, rejoin, crafting, combat and directional warnings. |

## What to verify

The checks below describe automated coverage and limits. Report results
against the tested commit and actual APK hash. A passing test does not
establish physical acceptance.

| ID | A56 | Implementation and automated check | Still to establish |
| --- | --- | --- | --- |
| R01 | 17 | Toolkit keyboard dismissal cancels capture and stale clicks. ToolkitKeyboard tests cover return and interrupted drag. | Native Quest keyboard confirm, cancel and stick scrolling. |
| R02 | 33,34,56 | Rig disarms an untracked ray immediately. Delay idle takeover for 350 ms. Exercise both trigger transfer and loss with NpcVisitCardRayClick. | Compare pointer trace with real brief occlusion. |
| R03 | 58 | Keep the loaded local avatar through a brief tracking gap, hide stale poses and delay the block fallback. MetaAvatar tests cycle recovery. | Check real account loading and sustained loss. |
| R04 | 28 | Reserve bedroll foot space, including the inn table conflict. SettlementInterior and ResidentDuty check final access and edits. | The exact bed in Mara’s clip remains unconfirmed. |
| R05 | 58 | Preserve two-link length on the fallback arm as the grip lowers. ShadowBodySolver and AvatarArmReach measure reach and compression. | Verify the Meta solver at the chest. Do not claim the account elbow is fixed. |
| R06 | 58 | Compare grip and wrist on both sides. MetaAvatarTracking protects the raw XRI origin and rotation. | Palms-down kink needs account-joint evidence before an offset change. |
| R07 | 24,26,34 | HeldItemGeometry supplies sockets and visual finger curl separately from controller actions. Exercise EquippedTool and hand use. | Review support of blocks, fruit, resin and tools at the fingers. |
| R08 | 11 | Send local lamp radiance to the Meta shader, fallback and carried model. LightingCycle tests property restoration. | Compare both eyes and hands across the doorway near a fire. |
| R09 | 29 | Face a nearby unobstructed table once on entry. SeatExits checks free gaze and both stand paths. | Confirm comfortable heading change. |
| R10 | 44 | Use the accepted pickup count and saved drop cell for one caption and spatial cue. MultiplayerSession checks duplicates, rejected, automatic and manual requests. | Caption stays on the passive status surface to keep it readable when walking over an item. Check sound and Grip feedback. |
| R11 | 37 | Differentiate short hover from stronger click using the existing controller haptics provider. Check haptic patterns. | Perceived separation and correct controller. |
| R12 | 25,33 | AimText and coaching use the target and live action without the ambiguous either-hand line. | Inspect held-block prompts. |
| R13 | 25 | Remove the floating close hint at its shared source. InteractionCoach and panel tests protect required hints. | Inspect Pack and Journal. |
| R14 | 28 | Sleep support and pillow height use shared fixture geometry. NpcWorkshopRig checks head and wrist contact. | Review hair, scarves, hands and clothing. |
| R15 | 28,30 | Route recline and rising through furniture poses. Check prop stability and restored standing pose. | Watch interrupted entry and exit. |
| R16 | 27,28 | Check sleeper placement and wake against room geometry and actual shift. Cover the guest bed foot after edits. | Check Mara’s transition in the generated room. |
| R17 | 27 | Use actual activity for sleeping prompts including named residents. UseVerbResolver and ResidentDuty cover the distinction. | Verify Nell asleep and awake. |
| R18 | 27 | Lamp work uses a reachable work position and an explicit task. ResidentWorkday and Commute check access. | Verify gaze and tool action. |
| R19 | 27 | Distinguish working, waiting and rest in the worker routine. Exercise shifts and deliveries over four days. | Inspect the salvager, archivist and mason. |
| R20 | 27 | Preserve overnight shifts and allowed daytime rest. Test schedule and recovery across seeds. | Check individual cases against the actual assigned duty. |
| R21 | 21 | Revise grazing motion and attachments. CreaturePose exercises habitat and pose at three levels of detail. | Inspect the Tuftback neck in motion. |
| R22 | 21,46 | Check ground support at the body ends on slopes and through turns. Protect wall clearance. | Review ascents and descents. |
| R23 | 01 | Limit nearby bodies using the main directional map to four. Keep contacts at range. NpcWorkshopRig checks eligibility. | Compare against contact-only cost on Quest. |
| R24 | 53,54 | Pack documents share panel and tab geometry. Check tab world positions and scroll extents. | Reach and readability in both themes. |
| R25 | 42 | Capture and drag belt and bag stacks, cancel on loss, keep accessible Move. Test PackDrag and authoritative moves. | Check fast drag versus scrolling. |
| R26 | 43 | Separate quantity controls, confirmation and Cancel. Test limits, All and rejection. | Confirm visual hierarchy. |
| R27 | 42 | Split starts at half rounded down and leaves the remainder at source. Test odd, even and single stacks. | Confirm flow. |
| R28 | 33,34,42 | Equip prototype stages both belt choices, one owner commits the pair. Check both rays and reordered snapshots. | Eric’s decision on the prototype. Preserve direct backpack access. |
| R29 | 16 | Group compact inline name and seed inputs and reduce selector widths. NewWorldScreen checks layout. | Review text fit in both themes. |
| R30 | 16,17 | Compact options and remove technical world dimensions. Check expanded panel and scroll. | Check native keyboard return. |
| R31 | 31 | Clicking the turn stick closes the visible wrist or front menu until rearmed. WristLauncher checks latching. | Binocular acceptance remains separate. |
| R32 | 14,19,39 | Isolate fixed solar angle, head motion, texture and fire in the lodge. See shadow controls below. | Reproduced and removed in both synthetic eyes. Check the real floor at dusk. |
| R33 | 14 | Eliminate overlapping fixture surfaces at the tool rack. Check fixture geometry and art. | Confirm from oblique angles. |
| R34 | 20,38 | Place fire audio above its logs and smooth obstruction. EnvironmentFeedback samples approach, return and obstruction. | Verify audible slope through a door and beside the fire. |
| R35 | 61,66 | Attenuate by submerged path at the surface. WaterRendering checks transition, depth and seams. | Revisit path supports at fixed light. |
| R36 | 01,59 | Add matched dry walk and sprint routes to Review. The original 107 s and 73 s windows had 10 and 36 repeats and included pauses or water. | [Both routes met the application thresholds](#r36-return-trip-follow-up). Confirm horizon and motion in the worn review. |
| R37 | 36 | Initialize title only at noon. MenuFlow tests a saved world clock across reload. | Inspect title brightness. |
| R38 | 02,09,10 | Lower the exterior ambient floor modestly. LightingCycle covers dusk and local lighting. | Keep paths and shores readable. |
| R39 | 09,10 | Remove resin’s extra emission while preserving texture colour. Inspect surface-find mesh data. | Check ordinary night shading beside other finds. |
| R40 | 39,65 | Compare steady and advancing solar angles on ground and underwater. Keep continuous motion. | Measure GPU cost with matched lighting. |
| R41 | 64 | Emit intermittent bubble bursts at occluded world sites. WaterRendering checks quiet intervals. | Swim past the vents and check density. |
| R42 | 55,62,63 | Tune held swim sprint to 1.8×. BlockiverseSwim tests distance and release. | Check the speed change while preserving the accepted sink. |
| R43 | 15,60 | FrontierSeam tests support before tree crowns across borders and on return. Preserve radius. | Compare visibility from the same coast. |
| R44 | — | Generated wood and cutstone plus Survival and Creative building. See routes below. Protocol 13. No stair migration. | Worn traversal, headset timings and physical guest checks. |

## Remaining acceptance

1. Keep the untraced run as the delivery control. Monitor Pack repeats and
   the isolated storm and digging intervals. Use the new candidate for both routes.
2. Before another GPU comparison use a controlled fixture with a fixed
   crowd and active casters. Match the sun, camera, scale and GPU clock.
   Record foveation at both render scales. Keep the 0.5 ms budget.

3. Group checks in one approved desk session when possible. Wake once.
   Allow up to 30 seconds for initial readiness without input. Stop on a
   persistent boundary prompt, subsequent tracking loss, movement, suspension
   or focus loss. Restore normal sensing at exit.
4. Keep worn comfort, thumb contact, haptics, audio balance, shadow distraction
   and lens appearance open. Do not ask anyone to reproduce double vision or
   dizziness. A34 needs another headset. Combat, death, respawn, threatened
   sleep and directional warnings retain their separate walkthrough.

The earlier arm-shortening request is excluded. Ambient human reactions remain on hold. Keep the ordinary
Alpha and private pilot intact. No migration, release or publication is part
of this pass. For the later public notes, include the path and footstep
changes, moon and water lighting, sleeping spaces, drop contacts and wing sounds.

## Walkable stairs and room clearance

The fixture uses a fresh Survival world, seed 6401. Coordinates are offsets
from the named site at foot height. Each flight rises toward +Z. A level
turn leads into the room at the end. Four treads per metre give the
CharacterController a 0.25 m rise with its existing 0.30 m step limit.

| Location | Lower landing | Upper end | Material |
| --- | --- | --- | --- |
| Copper Kettle Inn at Market | (3, 0, 9) | (3, 4, 13) | Wood |
| Inn cellar at Market | (3, −4, 9) | (3, 0, 13) | Cutstone |
| Garden at Village | (−4, 0, 5) | (−4, 4, 9) | Wood |
| Joinery at Market | (12, 0, 9) | (12, 4, 13) | Wood |
| Survey cellar at Kiln | (4, −8, −2) | (4, 0, 6) | Cutstone |

## R04 room checks

The inn's guest bedroll at Market + (2, 0, 13) occupies one cell. Its
sleeper extends into (2, 0, 12), formerly the table in two of three layouts.
This is a plausible explanation for the reported clipping. The video does
not establish Mara's exact position or bed assignment. Verify those in the
simulation before closing the report. Full wooden beds require two cells.

Use `SettlementInteriorTests.EveryHomeHasAnEntranceAndReachableIndoorFurniture`
to exercise the furnished lots, two open lanes at the inn door, working
stations, clear bed halves, room access and reverse navigation. Include
the random seed cases. Recheck the level turn at the back of the survey
cellar and the path on the east side of the inn stairwell. Validate only
fresh generation. Leave player edits intact on reload.

## R44 technical checks

- `GeneratedInnStairsWalkBothWaysWithoutJumpOrTeleport` runs a full-block
  obstruction control followed by all five generated flights with Unity
  colliders and XRI continuous movement. Teleport is disabled.
- `BuiltStairsCrossChunkSeamBothWaysAtWalkAndSprint` assembles Creative
  wood and Survival cutstone in a test world, then crosses the chunk
  boundary at an angle both ways at 2 and 4 m/s.
- The EditMode stair cases cover facing, rejected requests, crafting,
  harvest, replay conflicts, clipboard, worker snapshots, internal face
  removal and a new save with a missing middle stair. Retain the same
  block and facing after reconnecting a guest. Use a fresh schema 2 world
  and matching builds on the host and guest.
- On a separately approved device pass, compare the same room and route
  with the same lighting and resolution settings. Record mesh size,
  collision preparation, NPC time, delivered frames and repeated frames.
  Include stopping midway, turning and reversing on the landing, and
  head clearance with both height modes. A successful automated traverse
  alone cannot establish wearer comfort.

## R35, R41 and R42 water checks

Compare dry path supports and the wet bed from just above and below the
same waterline at a fixed time and weather. Test both water families.
The eye-side correction uses one local surface plane. Multiple separated
pools and overhangs remain approximations. Verify deep water still looks
deep. Ambient bubbles should rise in occasional clusters that stay in
the water as the swimmer moves on. Stroke feedback remains independent.

`SwimSprintCoversMoreDistanceAndReturnsToCruisingOnRelease` measures
three equal intervals with the move stick held. Normal swim is 55% of
walk speed. The new 1.8× boost reaches 99% while held. The passive sink,
vertical controls and low-air warning stay independent of this change.

## Shadow and horizon review

## What to compare

| Finding | Repeatable check | Remaining decision |
| --- | --- | --- |
| R32 and R40 | Run `TerrainVisibilityPlayModeTests.WickkeeperFloorAndOutdoorShadowsSeparateLightingFromCameraAndTexture` in a graphics-enabled Editor. Set `BLOCKIVERSE_SHADOW_PREVIEWS=1` to write left and right views in `TestResults/Unity/FloorShadows`. | Follow the bright rows through the lodge images. Compare the same row with and without the directional shadow, the static campfire light and the plank texture. A change in pixel count alone cannot establish what Eric saw. |
| R23 | `NpcWorkshopRigTests.NearbyOutdoorBodiesCanShareTheMainShadowMap` checks material support and caster eligibility. | Compare contact-only and directional shadows in the same scene on Quest. Inspect a worker and a Tuftback beside the player's shadow in sunlight, under a roof and near the distance cutoff. Confirm that feet stay grounded without a second mark. |
| R43 | `FrontierSeamEditModeTests` loads a crown from the side and across a corner, unloads it and returns from another direction. The root layer and trunk must precede the crown on host and guest. `TerrainVisibilityPlayModeTests.DistantTerrainHasNoHolesAndKeepsItsColour` checks the far picture. | Check the coastline from the same hill on approach and return. Keep the existing radius and blend unless the transition remains conspicuous in the headset. |

The floor check generates the seed 6401 lodge and uses an aisle view toward the workbench. It compares fixed and restored solar angles with an advancing angle, a small head translation and a hard-shadow control in each eye. Open ground and a submerged view provide separate receivers. Shader time stays fixed within each comparison. The synthetic camera and static hearth isolate variables and cannot reproduce every headset condition. A headless run provides no picture evidence.

The reported shadow movement was steady. The earlier back-and-forth flicker was absent during the walkthrough. Keep the continuous solar rotation. The first camera control did not use the selected sun. The corrected fixture checks the active sun, a reference pillar and both eyes. In the fixed-seed lodge the two bright rows remained with a plain floor and with the fire off, moved with the sun and disappeared when its shadows were disabled. The pipeline normal inset moved duplicate corner vertices in different directions on adjacent faces. The opaque directional caster now retains depth bias alone. Cutouts, punctual lights and the global pipeline settings are unchanged.

In the two predefined strips of the untextured floor, the original image pair contained 465 and 509 pixels that exceeded both neighbouring rows by over 25 green levels. The corrected pair contained zero. The reference pillar and lodge still respond to the sun in both eyes. These are synthetic views. The submerged view showed no directional change at the small time step. Validate the real shore and floor separately.

For an authorized device comparison, disable capture and hold the world, weather, clock, camera path, resolution policy and thermal conditions constant. Compare GPU time, delivered frames and repeated frames with the four-caster limit and with contact marks only. Separate the cost of the directional shadow map by switching it off once at the same load. Keep the existing 72 Hz target, with at least 71.5 fps and at most 1% late frames per section. No physical pass follows from an Editor render.

## Isolated technical review

Build in Git Bash with `bash scripts/unity/build-development-apk.sh Builds/Android/BlockiverseVR-review.apk --review`. The ordinary development APK shares the Alpha ID, so keep that artifact off an enrolled headset. The review command builds without installing or launching. It uses development signing and checks the packaged recordings, resources, public permissions and absence of private dialogue code. Compare the signer fingerprint in the build log and the APK digest against the intended build before installation.

Check `hzdb --version` and `hzdb device list`, one intended USB headset and available storage. Record the installed Alpha and private pilot identities and hashes before and after review. Install only **Blockiverse Review** (`dev.ericslutz.blockiversevr.review`). Stop on an identity or signing mismatch. Keep all existing applications and data intact. Report the actual avatar provider and reserve any account-dependent check that needs the signed Alpha for release.

~~~powershell
.\scripts\unity\quest-walkthrough.ps1 Status -Review
.\scripts\unity\quest-walkthrough.ps1 Start -Review
.\scripts\unity\quest-walkthrough.ps1 Timing
.\scripts\unity\quest-walkthrough.ps1 Stop
~~~

Timing shows the latest development performance samples from the selected PID. Use a fresh app session to isolate a route. Keep [hardware measurements](performance.md) separate from this rolling log. Review disables casting. The offline command `.\scripts\unity\test-quest-walkthrough.ps1` checks target selection and process changes using simulated responses.

### Unattended renderer and terrain measurements

Keep the headset off the wearer throughout the synthetic route. Launch from a stopped **Blockiverse Review** process. The review build alone includes this driver. It requires a fresh one-use file in that app's private storage and an explicit launch argument. The script leaves a running app alone. The route requires a focused, running XR display and a tracked headset. Normal runs require the sensor to report no wearer throughout. Discard interrupted runs, including loss of focus or tracking, suspension, and unexpected presence changes.

If Horizon OS withholds tracking while unworn, record the interruption and stop. A separate, explicitly approved [stationary desk capture](../../scripts/diagnostics/README.md) can use the launcher's timed developer proximity setting. Keep tracking and boundary checks enabled. Stop if the device moves.
Runs with a presence override are a distinct measurement cohort. Do not mix them with normal sensor
runs in matched comparisons. Select the authorized USB serial explicitly when using adb.

~~~powershell
.\scripts\unity\quest-review-route.ps1 Start
.\scripts\unity\quest-review-route.ps1 Read
~~~

Read after the app initializes, then again after about nine minutes plus world loading. For a USB bridge already owned by Android platform tools, pass the installed executable with `-AdbPath` and the chosen `-Serial` on both commands. The fallback requires exactly one authorized device and explicitly selects USB. It leaves the ADB server and its settings alone. Read only accepts the current run's ID, seed and package. Partial and completed JSON receipts go under `TestResults/Unity/ReviewRoute`. Check the build GUID against the installed review build. The script never casts, takes pictures or opens Alpha or pilot storage.

Each run uses the New World flow with a fresh Survival slot and seed 6401. Measure 60 seconds each at spawn and Wickkeeper Camp, then 60 seconds uphill, 15 seconds at rest and 60 seconds back. The original headset track was not recorded. The synthetic uphill endpoint uses the same deterministic search for a higher dry route with water to the left. Compare the actual coordinates in both receipts. Measure the 15-second approach from Reedwater to the bank and the first and repeat crossings to the [documented meadow](environment.md) and back. Each crossing takes 60 seconds. Finish with 15 seconds at rest. Compare actual column loads and releases for each traversal before calling it cold or cached.

Compare headset model, resolution, refresh rate, foveation, weather, starting phase and view distance. Each leg reports frame intervals, CPU and GPU timings, GC bytes, Unity memory, XR drops, consecutive misses above the 72 Hz budget and terrain queues. A zero sample count or a status of −1 indicates unavailable data. Use separate device metrics for process memory, temperature, clock throttling and compositor behavior. This synthetic path moves the XR origin directly. It cannot establish collision, player control, eye comfort or the terrain a wearer actually saw.

Run the same route separately with `Start -ProfileStages` to record Unity profiler markers. A stage sample is the inclusive CPU duration for a frame in which that marker ran. Keep worker generation separate from main-thread work and avoid summing nested markers. A missing marker or counter has zero samples and is unavailable. Compare three or more matched pairs with `python scripts/unity/compare-quest-review-routes.py --baseline a1.json a2.json a3.json --candidate b1.json b2.json b3.json`. Keep unprofiled and profiled results separate.

To find what a slow view spends its time on, use the probe and the other [diagnostic tools](../../scripts/diagnostics/README.md).
The probe holds a fixed view and removes one part of the picture at a time, so it is never a release measurement.

### Seat exit regression

In Survival, approach a bench beside a table at an angle. Entry should face the table once and leave free head movement. Use A to stand. Repeat with the movement stick, including a sustained push. Both must return the standing body to open adjacent ground with no dip, jump, forced turn or continued movement before neutral. Repeat with each height setting after crouching. With every side blocked, stay seated and show a reason. Clear one side and retry. Test a removed seat, delayed guest acknowledgement and two players competing for the same floor cell. The host reserves the floor and clearance until the guest confirms the move or reports failure. Since protocol 12 the rest state carries a destination and serial for the offer or a blocked result. Death and disconnect release outstanding reservations.

## Physical checks for rest and held items

- At A, note which avatar provider draws the arms. Compare relaxed, extended,
  bent and thumb-near-lip poses on both sides, standing and seated. Compare
  the grip and virtual wrist from the same angle. Elbows are estimated. Desktop
  solver fixtures cannot establish a correct fit on the wearer.
- At B, inspect a single held resin knot, a block, a light and a tool. Rotate
  each hand. A food hint belongs beside the held item. Bring food near the
  mouth once and hold it there. Expect one serving, with no second use before
  withdrawal. Repeat with a menu open, where no serving should be consumed.
- At C, compare the daytime prompt with a clear bed at night. Watch the
  bedside transition, number sleeping and wake cue. Verify one dawn advance
  and a collision-free exit with head orientation preserved. Keep hostile
  checks in the separate walkthrough.

## Interface review after the walkthrough

Run the EditMode recipe, inventory and crate fixtures, then the PlayMode
FieldJournal and NpcVisitCardRayClick fixtures. Inspect the recorded
`[PanelBounds]` samples and the `layout` records under `TestResults/Unity/Input/*.jsonl`
for both themes, each Settings scale and each phase
from rest through release. Check thumb bounds and both ends of the Journal
and Craft scroll range, then repeat with the turn stick. Confirm the saved tab
position survives navigation while closing Pack starts a fresh visit.
Use the largest scale for expanded New World, a long mode name and the keyboard.

Use an uncoached layout review for the Craft empty state and a saved crate
holding two Stout Poles and two Resin Knots. The reviewer should identify
the selected belt slot, source, destination and stack size before moving the
poles. Reopen the crate and confirm only the two knots remain. Keep further
recipe permutations in automation.

## Share a view

Run these commands from the repository root in PowerShell. The wearer should be in the game before the operator begins. Use only one connected development headset.

~~~powershell
.\scripts\unity\quest-walkthrough.ps1 Status
.\scripts\unity\quest-walkthrough.ps1 Start -Cast
~~~

**Cast shows the headset display on this PC.** The mirror may show system menus or notifications. Stop before leaving the game. Omit **-Cast** to work entirely from individual frames. If the PC cannot start its casting client, the frame commands work independently.

The human operator watches the mirror. A chat assistant can examine frames sampled during an active chat. It does not hear the wearer through this tool. Use chat or a companion at the PC to call out **mark** and briefly hold the view steady. For a transient issue, take a Quest screenshot immediately. If you are wearing the headset alone, take one screenshot per issue. The PC operator can run **Sync** before stopping to import just the new screenshots from the selected game in capture order. Add notes in chat, by dictation to chat, or using the commands below.

~~~powershell
.\scripts\unity\quest-walkthrough.ps1 Sync
.\scripts\unity\quest-walkthrough.ps1 Frame -Note "Grazing beside the tree"
.\scripts\unity\quest-walkthrough.ps1 Note -Number 1 -Note "Look above the collar at full bend"
.\scripts\unity\quest-walkthrough.ps1 Arms
.\scripts\unity\quest-walkthrough.ps1 Stop
~~~

**Frame** checks the active package and PID before and after capture. It saves a numbered still in the session folder under **TestResults/Unity/PairedWalk**. **Sync** checks the selected package filename and ignores all screenshots present at Start or previously imported. It leaves the originals on the Quest. **Note** attaches text to the latest frame by default. **Arms** displays recent development checks for the elbow test. **Stop** ends a cast requested for this walk and keeps the local notes and frames. These commands do not record microphone input, submit a voice request or change the live allowance.

Open **index.html** in the walk folder to see the numbered screenshots with their notes. Select a frame to see it at full size. Refresh the page after adding more observations. The gallery works offline and reads only the images beside it.

## R36 return trip follow-up

Measure the same terrain in both directions. Record walking and sprinting independently. Start in the same weather, compare a fresh frontier with a return through already loaded columns and check mesh readiness, repeated frames and allocations. Apply the [current acceptance criteria](performance.md).
