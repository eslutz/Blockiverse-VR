# Alpha 56 walkthrough remediation

See [Review 4d7f2aef](testing/walkthrough-offline.md#review-candidate-4d7f2aef)
for current device results. Earlier sections describe their named builds.
A56-67 now has a moon rendering fix and automated coverage. Appearance
through the headset lenses still needs confirmation.

The source baseline is 554f11a3. Each row retains the walkthrough ID and implementation order. The unrelated controller hardware incident is excluded.

Review implementation, automated coverage, Quest measurements and wearer observations separately. An open check is never a pass. Preserve the two installed packages and their saves during review. Do not request another dizziness or double vision reproduction.

## Independent verification after handoff

Review candidate `582bd86e` is a local development APK. The earlier device timing belongs to
`661e17f3`. No new install, route, physical acceptance or release was performed here.
The 66 original findings map to 31 shared tasks. A56-08 remains excluded. A56-67 has
diagnostic coverage only. Keep all physical checks open.

| Coverage | Result | Still needed |
| --- | --- | --- |
| Regressions | 3,064 EditMode, 454 PlayMode and 146 Meta XR Simulator cases passed. All named tests from the previous suites are present. | Separate automated success from physical acceptance. |
| A56-31, 48, 51, 56 | Both pointers reached all 18 interactive documents. Four passive documents did not intercept input. 362 synthetic pairs had at most 0.232 pixels of reprojection error. All 32 seat exits and both tracking-loss sequences passed. | Actual eye buffers, hardware tracking transitions and comfort clearance. Keep Snap. |
| A56-01, 59, 60 | Live irrigation and reader reuse preserve the deterministic water and crop checks. Incomplete edge or top sections retain full geometry. | Measure growth in 2718, compare matched routes, verify distant silhouettes and thermal behavior. |
| A56-34, 44 | An older hand choice cannot consume a replaced stack. Support and pickup use the furniture boxes shared with rendering. | Second device and physical contact review. |
| A56-62, 66 | New review-only recording identifies native loop stage peaks alongside immersion and bubble state. | Attribute the 194–222 ms stall before resuming swim review. |
| A56-67 | Synthetic full-disc width divided by height was 0.997–1.024 in two views. Adjacent phases narrow the lit portion. | Compare the actual phase and projection in each eye before changing the shader. |
| Packaging | Ordinary and isolated development APKs passed the recorded cast and sound checks. Linux server scene, configuration parity, offline startup, save and stop passed. | No live multiplayer headset validation. |

The full-population CPU timing needs work. The median of three isolated Editor p95 values
was 0.527 ms in daylight and 0.534 ms in darkness against 0.5 ms. The fixed-route fixture
remained below target. See the [measurement review](testing/quest-performance-review.md)
for the observed spread, causes still to investigate and ranked recommendations.

[Player copy](store-submission/alpha56-review-draft.md) is an unpublished draft. No wiki or public site was changed.

## P1 verification

Use Survival seed 6401 and retain Snap as the default. Test actual tracking loss with injected inputs. Keep the full validation gate separate from subsystem checks.

| Check | Evidence | Outcome |
| --- | --- | --- |
| Original public tree | Licensed local EditMode and PlayMode, then isolated stick-swap replay | 2,857 of 2,857 EditMode and 385 of 386 PlayMode passed. The stick-swap test passed alone. Retain the full-run failure for comparison. |
| Original development APK | Android build, merged manifest, development signer and resident resource inspection | Built. All 993 timed clips and 82 field sounds present. Never install this ordinary development package over Alpha. |
| Candidate EditMode | P1Edit5 | All 543 checks passed, covering save round-trips, inventory, reordered selections, host replay, protocol and rendering. |
| Candidate PlayMode | P1Play3 through P1Play7 | Early tests caught a panel blocked by an actor, a test device overwriting a simultaneous press, and an unstable seat height fixture. All 26 checks in P1Play7 passed, including mirrored wrists, simultaneous Grip and 32 seat exit combinations. |
| Networked equipment | P1Play6, P1Play9 and P1Play10 | Passed pickup after equipping in the same frame, automatic collection, swaps, returning a flask or bucket, reconnect, late join, host and dedicated equipment. The last focused multiplayer run passed all seven tests. |
| Gameplay and menu transitions | P1Play9 | All 27 passed, including both controllers through low needs, death, title, Settings and LAN, the stick-swap regression and the shared edit and simulation budget. |
| Gravel path | P1Play9 and Shore.csv | At both simulated eyes, the gravel path remained distinguishable from turf and freshwater at noon, dusk and midnight. The lowest measured distances in 8-bit RGB were 15.42 and 20.92 respectively. Confirm path readability on the device. |
| Paired projections and action routing | P1Play8 and strict stereo and hand checks | All 46 passed. Both hands hit and clicked each of 18 interactive documents. Four passive documents had no colliders. Across 214 synthetic eye pairs, the largest projection error was 0.241 px or less. The rendered point matched the input point. Binocular comfort is open. |
| Locomotion | P1Play8 | Across 10 tracking samples, held input did not rearm. Cancelled teleports moved 0 m. The largest integrated turn error was 0.000006°. All 32 seat exits passed. Keep Snap until wearer checks are appropriate. |
| Fixed-light descent | Water/Optics.csv and 48 synthetic eye images | Seabed contrast increased toward the viewer across three phases, two water types and both eyes. Hardware readability remains open. |
| Build identity | Ordinary → review → ordinary from B56 | The isolated Android build passed the package checks. The replay returned to the ordinary ID without the review driver. Both variants passed the same 993-clip and 82-sound checks. The first review Gradle packaging attempt failed and was rebuilt successfully. |
| Final hand transfer checks | P1Edit6 and P1Play11 | All 108 EditMode and four network PlayMode checks passed. Pack respects the opposite hand's reserved slot and retains the requesting hand through a focus change while waiting for the host. |
| Device candidate | USB Quest 3, separate review app | Verified the review signer, permissions, resources and installed APK. Both original game hashes were unchanged. The title, world and rig were ready with a focused XR display. The headset was unworn and untracked before suspension. Zero segments ran. The review process was stopped. |
| Device baseline | USB Quest 3, isolated development package | Verified all three installed APK hashes. OpenXR stopped when the unworn device slept during initialization. Normal wake reported timeout with zero segments. This run gives no device performance result. |
| Desktop streaming probe | Three paired runs at seed 6401, 240 observations per stage and run | Median p95 for emitter indexing fell from 0.4760 to 0.0996 ms. Terrain generation and adoption showed no consistent improvement. See [measurement scope](testing/streamed-worlds-alpha.md). |
| Review performance | Separate development package and synthetic camera route | Matched device runs are open. Keep USB-powered results separate from unplugged measurements. A synthetic viewer cannot certify player collision or comfort. |

Local test evidence belongs in `TestResults/Unity` outside version control. The ordinary app and private pilot must retain their installed identities and data. No checkpoint authorizes a merge.

## P1 technical checkpoint

The four commits ending at `bf56a494` reproduce the validated patch against
`554f11a3`. Its SHA-256 was `2088514f74f455254589bafe4666befbf5aa233753a3fc24bac61cdd09252ebb`.
The licensed gate passed 2,902 EditMode tests in eight assemblies and 394
PlayMode tests in two, with no skips or first-party compiler warnings.
The ordinary Android development build passed package checks. Its two
deprecation diagnostics were in the bundled Meta vignette. The Linux
dedicated player passed component and network configuration checks. Two
isolated server runs saved and stopped cleanly using the same private volume.

A subsequent held-stick replay reproduced full forward input on the first
frame of a new life. Session, map and world transitions now cancel the prior
gesture and require each tracked hand to return to neutral. The focused replay
and related access and teleport tests passed 8 of 8. Both front-end fixtures
also exercise an actual second low-needs save and loopback host shutdown.

**Open technical gate.** The Quest entered sleep before tracking began.
Neither isolated build recorded a leg. No Quest CPU, GPU, thermal, dropout,
allocation or sustained frame-rate comparison is available. Rebuild from
the reviewed revision before resuming the [matched routes](testing/paired-quest-walkthrough.md).
Keep actual eye buffers, wearer comfort, Quest 3S and second-headset results
separate from synthetic checks. Do not reproduce dizziness or double vision.

One exploratory setup encountered an I/O error duplicating a slot. The
independent duplicate-and-load test passed. The pointer fixture creates its
second slot directly so a duplication error cannot mask pointer behavior.
Retain the first result and check operation and error code if it recurs.

## P2 implementation and regression map

All ranks use the same public build. Find each named test in the NUnit results
or source. The status column below separates implementation from physical
acceptance. Keep device timing and user observations open until measured.
The [world and effects checks](testing/alpha56-environment.md) and
[settlement scenarios](testing/living-settlements.md) describe the comparisons.

| Rank | Owner and changed behavior | Regression and control | Still to verify on hardware |
| --- | --- | --- | --- |
| 8 | Publish ground before dependent vegetation, including neighboring crowns, on host and guest. | GroundThenTrunkThenCrossColumnCrownPublishAcrossBudgetedGuestAndHostFrames and a retired job returning after edits | Uphill, return and crossing overhead |
| 9 | Water simulation and contact meshes distinguish fluid continuity, actual drops and supporting decks. | ExcavatedBankAtADeepSourceFillsAcrossTheChunkSeamAndSurvivesRestore, BothSidesOfMixedWaterContactEmitOnlyTheExposedStep and neighbor unload | Shore, submerged seam and a real waterfall |
| 10 | Version settlement entrances and headers. Derive mirrored hinges from jambs for mesh and navigation. | EveryHomeHasAnEntranceAndReachableIndoorFurniture and PairedLeavesFoldToOuterJambsAndKeepTheAisleClear. Keep older generation identities. | Walk the revised entrances |
| 11 | Reserve clearance for bodies and player positions. Treat movable furniture as an obstacle. | RestoredTuftbackTurnsClearOfTheWallAndReservesBothEnds, blocked aisles and LamptenderWaitsOrFindsAnotherApproachWithoutReversingRepeatedly | Crowded doorways and a newly placed crate |
| 12 | Distinguish actual duty from profession. Present locomotion, attention, rest and props independently. | WorkerRoleCannotReplaceCurrentActivity, TalkTopicsHoverAndLeaveKeepFeetPlantedAndSeatedPropsOnTheSurface and ResidentsReachTheBedBeforeRecliningAndHoverLeavesGroundedPropsStill | Cloth, props and step timing at camp |
| 13 | Authoritative rest results explain rejection. Show progress without forcing a head pose. | PlayerSeatUseRequiresClearanceAndReleasesOnRemoval, SoloSleepStopsWhenInterruptedAndReachesTheFirstDawnTick and SleepWaitsForLateGuestAndWakingPlayerAndReplaysEveryTick | Bed transition. Reserve danger for the separate walkthrough. |
| 14 | Align shared grip sockets and elbows to tracked hands. Keep the use hint near its item and consume once per deliberate approach. | BothElbowsBendAtTheFaceAndExtendToTheTrackedGripInEitherHeightMode and BothHandsEatOnceOnDeliberateApproachAndNeverThroughTrackingLossOrPanels | Arm reach and comfort on both avatar providers |
| 15 | Keep environmental effects running during non-pausing panels. Shelter is local to each precipitation path. | RainAndFireKeepTheirSourcesWhenPanelsOwnInputUntilTheWorldCloses and RainAndSnowStayOutsideThroughRoofEditsAndListenerMovement | Doorway crossing and close/reopen continuity |
| 16 | Sample sky, emitters and weather at the receiver, including each grip, wildlife, plant beds and impacts. | HandLightFollowsItsOwnAnchorRestoresPropertyBlocksAndLeavesTheOldCave and ImpactsFollowTheWeatherAndSkyWithoutDimmingTheirAlphaTwice | Moving splash brightness, fur, plants and account-backed hands |
| 17 | Filter textures in their native mip chains, bound atlas gradients and avoid overlapping fixture faces. | WoodworkNeverPaintsTheSameOutwardAreaTwice, paired wood and stone captures and source pan sweeps | Centered wood, icon lines and peripheral detail at matched foveation |
| 18 | Filter cutout shadow coverage while preserving holes. Keep receiver shadows independent of surface waves. | StereoSurfaceSequenceSeparatesLeafShadowsFromWoodGrainAndHeadMotion, with fixed, sun and view controls | Tree and seabed motion |
| 19 | Use a bounded obstruction pass for spatial sources with Unity low-pass filtering and independent dry gain. | WallMufflesSpatialLoopsAndShotsAndReopeningRestoresTheOriginalMix. Clear path and both source types are controls. | Door, speech, rain and directional audibility |
| 20 | New dawn calendar and difficulty rates use authoritative elapsed ticks, including reduced drain while asleep. | AuthoredWorldScenesStartWithTheSameCalendar, DawnCalendarRoundTripsEveryTickAndKeepsSleepOnTheSameTimeline and IdleRatesAndAirWarningsAreExactAcrossBatches | Perceived pacing in an ordinary session |
| 21 | Use tracked immersion for air, gentle descent and held swim sprint. | ASubmergedPlayerDescendsSlowlyUntilSupportedAndPausesWithoutDrift, SwimSprintFollowsTheMoveHandOnlyWhileHeld and SurfacingCancelsPendingDamageAndRefillsAirProgressively | Visibility of warning cues and water exit |
| 22 | Private world profiles store independent pins until explicitly removed. Shared ingredients count once. | LocalPinsSurviveReentryAndStayPrivateToTheirWorld, CombinedDemandUsesOnePileAndDoesNotChargeForStandingAtATable and independent removal | Legibility with multiple targets |
| 23 | Commit versioned inventory moves and explicit drop quantities. Keep equipment attached to its item. | PackMovesNeedConfirmationAndPreviewMergesSplitsAndSwaps, DropPreviewResetsOnCancelReplacementAndEmptySelection and NetworkedBackpackDropPickupAndLateJoinShareOneHostOwnedStack | Reachability and simultaneous input |
| 24 | One XRI projectile and landing decision supplies the marker, blocked state and release check. | LevelProjectileReachesVisibleGroundWithAClearBend and LandingChecksTheSameActorPlayerAndLoadedSurfaceAfterPreview | Arc readability and marker contrast |
| 25 | Coalesce contact and activation per controller, with progress and completion pulses. | ToolkitContactCoalescesCrossingsAndPrioritizesOneActivationOnTheCorrectHand and GripStartsMiningWithSwingEnabledAndCancelsAfterAimGraceOrSlotChange | Pulse strength, duration and comfort |

## P2 performance check

Use the licensed desktop Editor for each of the two 64-actor fixtures.
Take the median of three independent p95 values, with 160 measured steps
per run. The columns compare the first implementation with cached floor
eligibility and early pruning, then the shared live vertical span lookup.
The latter reads support, feet and head together, including at chunk edges.
Do not cache occupied cells, permissions or a moving player's position.

| Host step at light level | Initial p95 ms | Pruned p95 ms | Live span p95 ms |
| --- | ---: | ---: | ---: |
| Fixed route, 15 | 0.5494 | 0.4022 | 0.3371 |
| Fixed route, 2 | 0.2289 | 0.1820 | 0.1495 |
| Full population, 15 | 0.739 | 0.551 | 0.454 |
| Full population, 2 | 0.672 | 0.456 | 0.394 |

The fixed route recorded zero allocated bytes and the full population recorded
zero allocation events during all three final samples. These are isolated host
steps. Neither whole-frame latency nor device performance can be inferred.
A separate four-day model replay on seeds 123, 42, 6401, 56502658 and -1926648
completed 148 batches and 12 handoffs per seed, including eight batches from
Ben. Keep obstructed approaches, failed yields and births at occupied homes in
the route fixtures.

## P3 implementation and regression map

Physical acceptance stays open for every row. The [paired route](testing/paired-quest-walkthrough.md)
lists what to look at.

| Rank | Owner and changed behavior | Regression and control | Still to verify on hardware |
| --- | --- | --- | --- |
| 26 | One tab group serves Settings, Pack and Journal. Focus, hover and press share a fixed edge, scroll views have a full-width gutter and New World uses a centred column. | AllDocumentLayoutsAtEveryScaleAndTheme, SettingsKeepBoundsAcrossRayHoverFocusAndPress and ExpandedWorldFieldsKeepKeyboardFocusAtLargestScale. LeftPointerFromRightWristAcrossThePackAndBack and RightPointerFromLeftWristAcrossThePackAndBack drag the Craft and Journal thumbs to both ends. | Reach, handle size and text comfort |
| 27 | Craft states what is missing and the next action. Move Items names the storage, slot, stack and direction. | EmptyFiltersExplainTheNextActionAndShowAllKeepsSelections, CraftAndPinsExplainFuelBusyOutputAndStationWithoutProcessing. UsingWorldStorageRoutesTheLiveScreenAndReleasesItsModel takes one of two stacks and reopens the crate. ContainerContentsRoundTripThroughSave reloads both. | An uncoached reading of both screens |
| 28 | Daylight and local weather are separate readings. Recalibrate Height appears only where it applies. | WristSeparatesDaylightFromLocalPrecipitationAndFog and HeightActionFollowsOriginAcrossPhysicalPostureAndFloorOffsetRestoration | Seated and standing eye level |
| 29 | The crate has a framed lid and clasp. Drops are grounded models that follow their support without changing identity. | CrateUsesAFlushFramedLidAndClaspWithTheOriginalCollisionEnvelope, DroppedModelsStayGroundedAndFixedWhileTheEyeCirclesAndFocusChanges and GroundStacksFollowSupportWithoutChangingIdentityOrOwnership | Recognition without a label, shimmer at distance |
| 30 | Rain rings take the local water tint and sky exposure. Bubbles keep world positions outside an eye clearance. | RainInheritsWaterTintAndDiminishesWithLightAndShelter, AmbientBubblesStayInWaterAndClearOfBothEyesAcrossTurnsAndMovement and StereoWaterEffectsAtRoofEdgeAndSubmergedAcrossBothFluids | Rings on dark water, bubbles in motion |
| 31 | Diagnosis only. The rendered disc is round in both projections and phase clips one side. No shader change. | LunarDiscHasEqualAngularDiametersAndOnlyThePhaseClipsOneSide | A full and a gibbous moon in the headset |

## Integration review

Four read-only reviews compared the whole branch with Alpha 56 before the
final gate. Each accepted defect has a test that fails without its correction.
The findings below were introduced on this branch, not reported on Alpha 56.

| Area | Defect | Correction and test |
| --- | --- | --- |
| Rain cover | Transparent roof edits left the old weather surface. | Update the column with each renderable cover change. RainSurfaceFollowsEveryCoverEditThroughTheLiveQueue |
| Swimming | A resting swimmer stayed up after the floor was mined. | Confirm support with the live gravity check. ASubmergedPlayerDescendsSlowlyUntilSupportedAndPausesWithoutDrift |
| Pack | Pointing with the other hand changed the inspected item and cancelled a transfer. | Separate pointer focus from a Belt choice. PointingWithTheOtherHandKeepsTheInspectedItemAndTransfer |
| Collection | One drop that did not fit blocked others, and a filled hand cell did not trigger a retry. | Track refusals per drop and capacity change. FullPackCollectsWhatFitsAndRetriesOnlyWhenRoomOpens |
| Guest pickup | A bag change in flight refused an unrelated pickup. | Accept it with the committed hands. NetworkedBackpackDropPickupAndLateJoinShareOneHostOwnedStack |
| Seat exit | A guest world resync lost the exit offer and left the player seated. | Repeat an unanswered offer each second. SleepWaitsForLateGuestAndWakingPlayerAndReplaysEveryTick |
| Attacks | Leaning over a cell edge blocked warned strikes. | Treat the leaning body as contact in line. AWarnedStrikeReachesAPlayerWhoLeansTowardsIt |
| Large animals | Mining below left the animal in the air. | Step to a cell that fits, or fall. MiningTheFloorNeverLeavesALongAnimalInTheAir |
| Pets | Long bodies stopped at narrow stairs and corners. | Pass over a step edge, or rejoin out of sight. PetsTakeStairsHeadFirstInBothDirections and APetStoppedByATightCornerRejoinsOutOfSight |
| Conversation | A resident spoke with their back to a listener behind them. | Turn once past a right angle. ASpeakerTurnsOnceToAListenerBehindAndThenKeepsTheFeetPlanted |

## Quest timing

Same route, seed 6401, sun position, resolution, foveation and view distance on one Quest 3,
24 and 25 December 2026. One run per build, on USB power with nobody wearing the headset. GPU times come from the
headset runtime log. This is a diagnosis, not the three-pair certification.

- Alpha 56 on 24 December and `6779d080` on the morning of 25 December: the earlier matched pair.
- Hidden: `ca7c7b6a`, which skips terrain that no sight line can reach.
- Distant: `21730c4d`, which also draws terrain beyond about 96 blocks with a simpler mesh.

| Leg | FPS, Alpha 56 | FPS, `6779d080` | FPS, hidden | FPS, distant | GPU p50 / p95 ms, distant |
| --- | ---: | ---: | ---: | ---: | ---: |
| Spawn | 61.0 | 55.1 | 71.9 | 71.9 | 9.1 / 9.2 |
| Camp | 70.8 | 70.5 | 71.9 | 71.7 | 8.8 / 9.0 |
| Uphill | 64.1 | 71.3 | 71.5 | 71.4 | 7.8 / 9.7 |
| Walk back | 50.8 | 46.6 | 58.8 | 71.7 | 9.3 / 10.2 |
| New terrain, first crossing | 43.9 | 69.6 | 70.0 | 70.1 | 6.3 / 9.7 |
| Return over loaded terrain | 28.3 | 25.6 | 35.1 | 67.7 | 11.0 / 13.0 |
| Second return | 27.9 | 25.7 | 35.1 | 67.7 | 11.1 / 13.1 |

On `21730c4d` every leg keeps GPU p95 inside the 13.9 ms budget and none is slower than Alpha 56.

Later builds moved terrain work off the main thread. Before: `be800078`, which prepares collision on
worker threads. After: `12c1604b`, which also works out chunk surfaces beyond two chunks there. One
run each, 25 and 26 December 2026, same route and settings. The headset was about 2 degrees cooler in
the second run. Two runs of the same code differ by at most 0.2 FPS and 0.4 points of late frames.

| Leg | FPS before | FPS after | Late frames before | Late frames after |
| --- | ---: | ---: | ---: | ---: |
| Spawn | 71.9 | 71.9 | 0.5% | 0.8% |
| Camp | 71.9 | 71.9 | 0.6% | 0.7% |
| Uphill | 71.4 | 71.9 | 1.2% | 0.6% |
| Recovery | 71.9 | 71.9 | 0.6% | 0.6% |
| Walk back | 71.6 | 71.9 | 1.0% | 0.7% |
| Arrival in new terrain | 70.5 | 71.5 | 2.8% | 1.3% |
| New terrain, first crossing | 70.1 | 71.8 | 3.0% | 0.7% |
| Return over loaded terrain | 69.1 | 71.1 | 4.6% | 1.7% |
| New terrain, second crossing | 70.7 | 71.9 | 2.3% | 0.8% |
| Second return | 69.2 | 71.2 | 4.5% | 1.6% |
| Settle | 71.8 | 71.9 | 0.9% | 0.4% |

The working target is 71.5 FPS with at most 1% late frames. Eight of eleven legs meet it. The arrival
and both far returns do not, with at most two late frames in a row. A sustained 72 Hz is therefore not
shown on every leg, and three matched pairs are still open.

The recordings point to three causes of the remaining late frames. On the far returns the late frames
fall in the seconds where the GPU needs 11 to 13.8 ms at its highest clock. After new terrain loads, the
leaf decay check runs over all new leaves in one frame every 6 seconds (2 to 61 ms on a PC). Hitches of
about 21 ms, roughly every 14 seconds, are very likely sound clips released as soon as they stop. The last
two are fixed in `4b62e872`: leaves read each section of blocks once, and a clip is released half a second
after its last use.

`4b62e872` on the headset, 26 December 2026, one run each. On the route nine of eleven legs meet the target.
Both far returns miss it at 71.3 FPS with 1.45% and 1.31% late frames, from GPU load. The [scenario
mode](../scripts/diagnostics/README.md) covers night, rain, storm, blizzard, turning, digging, swimming and an
open pack in two worlds. Nineteen of twenty meet the target. Turning in the heavy view in world 6401 has 1.02%.
The crop growth check, every 96 seconds, makes one frame of 16 to 24 ms of world work in world 6401 and 34 to
47 ms in world 2718. `661e17f3` reduced that growth spike. Its measured 2718 cost remained above target.

`661e17f3` on the headset, 26 December 2026, one run each, on USB power. All eleven legs and all twenty scenarios
meet the target. The first far return has 71.8 FPS with 0.77% late frames and the second 71.9 with 0.79%. Turning
in the heavy view has 72.0 with 0.56% in both worlds. The far returns pass by less than two runs of one build
can differ (up to 0.4 points of late frames), so this is one passing run, not a margin. Its changes:

- Land from 288 blocks away draws two blocks as one and leaves out plants. In a fixed view at the slowest stretch,
  at one GPU level, it saves 2.0 ms. The highest sampled GPU App time on the final far returns was 10.91 ms.
  The p95 was 10.58 ms on both legs, down from 12.15 and 12.47 ms. GPU levels also changed. From 240 or 192 blocks it would save
  only 0.3 ms more. Leaving out faces turned away saved at most 0.2 ms and was removed.
- The headset may lower the resolution by itself, down to 0.7 of the width and height. It did so for moments in two
  legs, not on the far returns. Views at normal load cost the same with it on or off. With all terrain drawn in
  full, it raised spawn from 55 to 64 FPS and the walk back from 47 to 54. One of the two dips came at a GPU time of
  6 to 8 ms, so it does not follow GPU load alone. Builds that carry the feature also reach GPU level 5, even with
  it switched off. Five standing scenes in world 2718 ran at level 5 instead of 4 at only 9 to 10 ms, 7 to 8% faster.
  That may cost heat and battery.
- The crop growth check rolls first and looks for water only when it matters, with the same growth. It takes about 3
  ms in world 6401 and 6 to 9 ms in world 2718. The aim was below 5 ms, so world 2718 misses it. Changed crops are
  drawn over several frames. One of its four checks there was followed by a late frame.

One interruption of about 0.2 s recurs during the swim in both worlds on both builds. Existing
counters cannot explain the entire interruption. Its cause remains unknown. Battery is unmeasured.
Level 5 was 7 to 8% faster than level 4 in those standing scenes but not in the heaviest fixed views, so the walks'
gain cannot be split between the land and the level. An optional run with `--coarse 1000` could help separate the effects only under comparable GPU
levels. No extra run is approved. On the two final returns the headset still reported 1.64 and
1.58 stale frames per sampled second. Application FPS and presentation continuity are separate checks.

GPU times in the headset log follow the reported performance level, not the MHz printed beside it: the same
still view takes the same time at 456 and 545 MHz, and changes with the level by the ratio of the levels' nominal
clocks. Compare views at one level. At level 4 the fixed views cost about 1 ms per 100,000 triangles.

Fixed views in one session, drawing the same place each way, median GPU ms:

| View | As built | Without the far mesh | Without either | Without terrain past 96 blocks |
| --- | ---: | ---: | ---: | ---: |
| Spawn | 9.1 | 11.6 | 16.1 | 8.7 |
| Middle of the walk back | 10.0 | 15.6 | 19.0 | 8.0 |
| Far return | 10.4 | 21.6 | 24.9 | 5.7 |

## Findings

| Priority | Rank | ID | Observation | Required result | Status |
| --- | ---: | --- | --- | --- | --- |
| P1 | 1 | A56-31 | Wrist double vision | At near and far wrist positions, both eyes project the dot onto the selected control within one rendered pixel of the reference point in a static fixture. Verify no duplicate mark, vitals or depth jump in motion. Confirm binocular comfort separately. | Synthetic pass, headset stereo open |
| P1 | 1 | A56-48 | Vitals on title | Start hungry and thirsty. Return to title, enter Settings, load another slot and disconnect. Both hands stay free of survival icons in every state. | Automated checks passed |
| P1 | 2 | A56-56 | Unintended movement | Zero unintended displacement, turn, click, consumption or placement on invalidation, held recovery or release. A fresh valid gesture works once. A valid but hidden behind-back controller cannot commit a landing. | Automated checks passed |
| P1 | 3 | A56-01 | Low steady frame rate | Repeat spawn and a populated camp. Target sustained 72 Hz with a 13.89 ms interval. Report CPU and GPU p50, p95 and p99 separately, actual stale and dropped frames, and every sustained miss. Spawn previously settled around 58–60 FPS. | Historical 661e17f3 passed once. Candidate timing and matched pairs open. See Quest timing. |
| P1 | 3 | A56-59 | Uphill stutter | On seed 6401 walk the same uphill path with the water on the left, stop and return. Remove repeatable streaming stalls and keep collision continuous. Compare against the 32 FPS low and 11 of 12 samples below 72 at 22:25:26–37. | Historical 661e17f3 passed once. Stale frames, new timing and matched pairs open. See Quest timing. |
| P1 | 4 | A56-51 | Smooth turn discomfort | At 45, 60 and 120 degrees per second, full deflection matches the selected rate, partial onset is continuous and release produces zero additional turn. Recheck combined walking. Keep dizziness as a reported result pending comfortable verification. | Synthetic pass, wearer open |
| P1 | 5 | A56-29 | Bench exit dip and standing on furniture | A and movement both place the player beside the furniture. Verify no frame below the lower valid endpoint, no overlap, forced rotation, height drift or residual movement. | Synthetic pass, wearer open |
| P1 | 6 | A56-02 | Night navigation | Shore, path edge, obstacles and an exit remain distinguishable at the normal movement distance in each lighting state without washing out the sky. | Synthetic pass, device open |
| P1 | 6 | A56-66 | Seabed visibility inversion | A nearby feature remains readable as the viewer approaches at fixed light, with no sudden blackout at the surface or unreasonable clarity through deep water from above. | Synthetic pass, device open |
| P1 | 7 | A56-33 | Single active pointer | Exactly one ray, reticle, hover and target prompt when pointing is eligible. Transfer consumes the switch press. No hover-dependent change to jump or crouch and no click-through. | Automated checks passed |
| P1 | 7 | A56-34 | Independent held actions | Mirror the berry example. Verify two distinct equipped slots, either trigger, Grip transfer, swing ownership and hand-specific feedback. No lost or duplicated items or late focus changes. | Automated checks passed, second headset open |
| P2 | 8 | A56-60 | Trees before terrain | Per-frame assertions never show vegetation before its supporting surface. No new collision gap or timing regression along the uphill route. Temporary pop-in was reported, with intact ground at the player. | Implemented, see rank checks |
| P2 | 9 | A56-03 | Shoreline hole | A fed, reachable hole fills according to flow rules after the bank is mined. An obstructed hole stays dry. No perpetual falling sheet over an empty fed cell. | Implemented, see rank checks |
| P2 | 9 | A56-12 | Water under paths | Verify cross-sections under supported decking and next to embankments. No exposed void, false green strip or leak through a solid. | Implemented, see rank checks |
| P2 | 9 | A56-61 | Brine and freshwater wall | Equal levels have no internal curtain above or below water. A real height difference exposes only the difference. Waves and distinct water types remain legible. | Implemented, see rank checks |
| P2 | 10 | A56-05 | Missing headers | Enclose all intended door openings including the three reported positions. A traveler with the largest supported bounds can still get through from uphill. | Implemented, see rank checks |
| P2 | 10 | A56-06 | Same-handed door pairs | Open leaves fold toward opposite outer jambs. Center clearance, hit tests and pathfinding agree before and after save and replay. | Implemented, see rank checks |
| P2 | 10 | A56-13 | Too many entrances | Each opening serves an actual route. The compact camp room no longer has four independent entryways. Every registered destination retains an approach. | Implemented, see rank checks |
| P2 | 11 | A56-07 | Short-step pacing | The lamptender reaches work, selects a valid alternative or waits with a reason. No repeated two-cell oscillation for the same duty. | Implemented, see rank checks |
| P2 | 11 | A56-21 | Animal clipping at a wall | Check standing bounds, turn and recovery on both sides of a wall and after reload. No body intrusion and a reachable exit when one exists. | Implemented, see rank checks |
| P2 | 11 | A56-46 | Nell mounting a crate | Place a crate mid-route with its screen open and closed. Nell walks around it or waits without repeated up/down transitions. | Implemented, see rank checks |
| P2 | 11 | A56-47 | Walking through the player | Hold a player still at the doorway. The resident yields or replans while inventory is open. Releasing the route restores progress. | Implemented, see rank checks |
| P2 | 12 | A56-04 | Talk jitter | Nell’s planted feet and root remain stable through hover, Talk, topic changes and Leave. Correct head focus still works and the panel stays steady. | Implemented, see rank checks |
| P2 | 12 | A56-27 | Working while resting | A seated or sleeping worker reports the actual activity. A role title cannot override it. Waking through a valid interaction updates state once. | Implemented, see rank checks |
| P2 | 12 | A56-28 | Pose and prop alignment | Kate walks through a doorway without gliding or rigid arms. Nell and the lamptender settle on the mattress without floating or crossing the headboard. Hair, scarf, hands, lantern and tools stay attached or supported, including on hover. | Implemented, see rank checks |
| P2 | 13 | A56-30 | Bed rejection and invisible transition | Each invalid condition gives the correct reason. One of one and all active sleepers reach dawn once with visible entry and exit, preserved simulation ticks and consistent wake state. | Implemented, see rank checks |
| P2 | 14 | A56-24 | Floating held items | Berries, resin, block, light and tool sit against the fingers across hand rotations. Counts update without duplicate meshes. | Implemented, see rank checks |
| P2 | 14 | A56-25 | Distant eat hint | An eat action follows its edible item while the other pointer can describe the terrain. The hint cannot capture a click. | Implemented, see rank checks |
| P2 | 14 | A56-26 | Hand-to-mouth use | One deliberate gesture consumes one serving through the same inventory and vitals path as Trigger. No bite on panel use, repeated dwell, accidental brush or simultaneous trigger. | Implemented, see rank checks |
| P2 | 14 | A56-58 | Short arms and elbow mismatch | Compare full extension, thumb near lip, hands down and bent reach in both height modes. Hands reach their tracked grips and elbows flex plausibly without rigid stretching or pose jumps. | Implemented, see rank checks |
| P2 | 15 | A56-38 | Panels interrupt fire and rain | Fire, crackle, rain streaks and rain audio continue with awake residents. Closing a non-pausing panel creates no new loop and no empty interval before drops reach the player. | Implemented, see rank checks |
| P2 | 15 | A56-57 | Shelter reverses precipitation | Rain outdoors remains visible through the open doorway while inside. The sheltered floor stays dry from both viewpoints. Remove and replace roof blocks and verify the affected area updates. | Implemented, see rank checks |
| P2 | 16 | A56-09 | Animals at night | Non-emissive fur responds to shelter and darkness consistently with the adjacent ground. | Implemented, see rank checks |
| P2 | 16 | A56-10 | Plants at night | Ordinary leaves and stems darken with adjacent surfaces while intentional emissive details remain recognizable. | Implemented, see rank checks |
| P2 | 16 | A56-11 | Dark indoor hands | Both hands and held items brighten when entering a lit room at night and darken continuously on leaving. | Implemented, see rank checks |
| P2 | 16 | A56-22 | Bright rain and splashes | Streaks stay readable. Impacts in shade lose the glowing contrast against nearby terrain. Verify moving splashes directly since the still is inconclusive. | Implemented, see rank checks |
| P2 | 17 | A56-14 | Centered wooden edges | Door and bed outlines stay stable while centered, stationary and unhighlighted. Adjacent wall edges retain their clarity. | Implemented, see rank checks |
| P2 | 17 | A56-15 | Peripheral terrain | Move the same terrain patch between center and periphery at fixed distance, in both eyes. Resolve edge shimmer without hiding detail or losing the performance budget. | Implemented, see rank checks |
| P2 | 17 | A56-18 | Menu icons | Title block, pause campfire and Craft icon lines stabilize across panel scales. Recipe text stays sharp. | Implemented, see rank checks |
| P2 | 17 | A56-19 | Plank textures | Check the interior grain away from silhouettes under oblique and direct views. Eliminate sampling crawl without bleeding between atlas tiles. | Implemented, see rank checks |
| P2 | 18 | A56-39 | Tree shadows flicker | Static leaves and sun produce a stable edge on land. Slow sun travel produces continuous motion with no repeated jumps. | Implemented, see rank checks |
| P2 | 18 | A56-65 | Seabed shadow ripples | A fixed seabed shadow is stable with wave effects isolated. Intentional surface motion remains visible and no longer drives false flickering on the floor. | Implemented, see rank checks |
| P2 | 19 | A56-20 | Sound through obstructions | A wall audibly reduces and muffles a campfire and a second class of sound without silence or loss of direction. Opening a door restores the clear signal without clicks. | Implemented, see rank checks |
| P2 | 20 | A56-36 | Short days and nights | A fresh standard world starts at dawn. At normal speed the first dusk occurs after 1,200 seconds and the next dawn after 1,920. The server, connected clients, labels and restored save agree within one simulation tick. | Implemented, see rank checks |
| P2 | 20 | A56-49 | Frequent hunger and thirst interruptions | From full at idle, each meter reaches zero on the specified difficulty tick, independent of frame batching. Sleep, reconnect and pause never apply a second charge. Preserve existing food and water gains. | Implemented, see rank checks |
| P2 | 21 | A56-62 | Neutral buoyancy | Submerged idle motion descends slowly and consistently. A deliberate ascent wins immediately and a resting player cannot sink through the terrain. | Implemented, see rank checks |
| P2 | 21 | A56-63 | Swim sprint | Travel increases only while Sprint is held, returns to normal on release and clears when reaching land or losing input. | Implemented, see rank checks |
| P2 | 21 | A56-55 | Missing underwater air | Exact air duration is 60/45/30 seconds on Easy/Normal/Hard. Both warnings precede damage. No damage with air remaining, during paused time or after recovery. | Implemented, see rank checks |
| P2 | 22 | A56-40 | Automatic unpin | Unavailable, failed and successful crafting leave the pin in place through reload until the player explicitly removes it. | Implemented, see rank checks |
| P2 | 22 | A56-41 | Only one pin | The table and crate coexist across Craft, Guide and wrist. Unpin either independently. Four owned planks reduce combined demand only once. | Implemented, see rank checks |
| P2 | 23 | A56-42 | Free organization | Move both directions between Pack and belt, reorder, merge, split and swap. Preserve equipped item identity and the tested two-pole crate round trip. | Implemented, see rank checks |
| P2 | 23 | A56-43 | Fixed Drop 1 | Select four, reduce to three, confirm once and retain one. Test Drop All, cancellation and empty slots. Exactly the selected quantity reaches the ground and can be picked up once. | Implemented, see rank checks |
| P2 | 24 | A56-50 | Straight blue teleport and ambiguous rejection | The arc is visually distinct from ordinary aiming. Players can distinguish blocked and valid positions without relying on color. The target never disagrees with the landing decision. | Implemented, see rank checks |
| P2 | 25 | A56-37 | Weak or missing haptics | Both controllers give perceptible boundary, click, progress and completion cues in the correct hand. No stationary buzzing, doubled click or vibration when disabled. | Implemented, see rank checks |
| P3 | 26 | A56-16 | New World too wide | Mode selectors form a compact group within comfortable view. Expanded options and the keyboard remain usable at the largest text size. | Implemented, see rank checks |
| P3 | 26 | A56-17 | Scrollbar clipped | The complete handle is visible on both sides and can be dragged to each end. Journal and a second scrollable document match. | Implemented, see rank checks |
| P3 | 26 | A56-53 | Inconsistent tabs | Play and Sound sit together as tabs with a clear selected state and Close at far right. All other multi-view menus follow the same rule. | Implemented, see rank checks |
| P3 | 26 | A56-54 | Hover shifts text | Movement, Controllers, Height, Move Speed and Turning keep identical text origins and clickable bounds at rest, hover and focus. No focus highlight is lost. | Implemented, see rank checks |
| P3 | 27 | A56-35 | Craft guidance | Missing ingredients and the route out of Can make now are readable in every text scale. An unavailable attempt explains why it cannot proceed and retains the pin. | Implemented, see rank checks |
| P3 | 27 | A56-45 | Storage wording | A reader can identify the crate, backpack, selected belt slot, count and transfer direction before activating a stack. The other stored stack survives transfer and reload. | Implemented, see rank checks |
| P3 | 28 | A56-32 | Snow displays as sunshine | At midday in snow the player can tell it is daytime and snowing. Changing weather or crossing dusk changes only the relevant indicators. | Implemented, see rank checks |
| P3 | 28 | A56-52 | Reset Height unclear | Three seated recalibrations produce no drift. After a posture change, Standard restores the reference eye level. The redundant floor-tracked action is absent. | Implemented, see rank checks |
| P3 | 29 | A56-44 | Crate appearance and related drop feedback | Players can identify usable storage without a label. Dropped resin and a second item settle visibly and show different sides as the camera moves. No hover scaling, suspended flat icon or lost Grip pickup. | Implemented, see rank checks |
| P3 | 30 | A56-23 | Rain rings | Ripples fade into the local surface and remain visible without bright artificial circles, especially on dark water. | Implemented, see rank checks |
| P3 | 30 | A56-64 | Bubbles crowd the face | A dispersed field rises through the surrounding water. None spawn in the eye exclusion zone or follow the camera on a turn. | Implemented, see rank checks |
| P3 | 31 | A56-67 | Moon looks elongated | A full disc has the same angular width and height within raster tolerance in both eyes. The observed phase is explainable and atmospheric appearance remains intact. | Renderer ruled out on desktop, headset open |
