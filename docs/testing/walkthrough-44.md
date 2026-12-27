# December 27 Review follow-up

For subsequent changes and items requiring another worn check, see the
[second walkthrough fixes](walkthrough-second-review.md). The results
below refer to the earlier build.

Scope is the local W56 branch, starting at `1d9d9274`. The parent preserves
the earlier work and the checkpoint captures the pre-remediation working
changes. The private source for observations is the owner’s USB replay
session `session-20261227-103037/Review.html`. No recordings ship.

The [Alpha 56 register](../alpha56-walkthrough.md) and the private 66-row
acceptance CSV stay independent. The preceding walkthrough recorded 18
observed passes, 22 open and 26 unverified. The A56 column below gives the
related historical numbers. A dash marks additional scope. Keep physical
comfort, paired headsets and the moon open. Leave Creative and crafting
permutations automated and hostile encounters for a separate walkthrough.

## Candidate results

The December 27 candidate is `ace699c1`. The isolated build is
`Builds/Android/ace699c1-review.apk`, labelled Blockiverse Review, package
`dev.ericslutz.blockiversevr.review`, version code `209332236`. Its SHA-256
is `984bc83398db755c475deb6e2e0f84293bacbe1e7b9d180391c2518a38c3171a`.
The signer and two network permissions match the prior Delivery4 Review.
The ordinary development APK was built only for validation. Both passed
the resident audit with 993 timed clips and 82 field sounds.

| Check | Result |
| --- | --- |
| EditMode | 3,115 passed, zero failed or skipped |
| PlayMode | 505 passed, zero failed or skipped |
| Meta XR Simulator 210 | 153 passed, zero failed or skipped |
| Protocol and discovery | Protocol 13 and all expected assemblies verified |
| Field guide | 351 entries and 143 recipes |

The full validation script returned a nonzero exit because it compared
literal case names against `661e17f3`. The old Editor case
`ChunkMeshWorkEditModeTests.AFrozenCopyMakesTheSameDistantPicture`
already had separate False and True cases at the start of this follow-up.
Both passed. The historical comparison identified no other missing case.
The simulator stage ran separately on the same revision. No assertion or
comparison rule was relaxed. The XML, name comparison, logs and package
records are local in `TestResults/Walkthrough44/ace699c1/`.

- Automated traversal covered the inn, cellar and three other generated
  routes in both directions without jumping. Player-built stairs crossed
  a chunk boundary at walking and sprint speeds. Ordinary cubes still block
  walking at their full height.
- The two synthetic lodge views went from 465 and 509 anomalous floor
  pixels to zero in both views while retaining the reference shadow. The
  cost of up to four nearby directional shadows still needs a device check.
- The 64-actor Editor stress run measured 0.360 ms and 0.204 ms p95 in
  the light and dark fixtures with zero managed bytes allocated. These
  measurements cover the simulation workload only.
- R34 passed the simulated attenuation checks. The batch audio output
  measured zero RMS, so the audible result remains open.
- R05 and R06 still need account-avatar joint evidence. The fallback
  arm correction cannot establish how the Meta avatar bends. R28 remains
  a prototype and keeps the accessible Move action and backpack access.
  No headset timing, paired-device result or wearer acceptance is claimed.

## R36 return trip follow-up

The repaired dry route in `e9bc4b76` started beyond the starting region.
Turning back exposed a much larger workload. The renderer kept drawing the
starting region far beyond the radius used for streamed land. Older passes
used different coordinates. They cannot establish when this cost began.

The Review build `09e41000` includes the shared horizon from `5a67b964`.
The ten-chunk radius now applies in all directions. At that radius the
terrain fades into the existing fog colour between approximately 97 and
137 blocks, allowing for the chunk diagonal. Nearby detail, the simulation,
collision, save data and unstreamed worlds retain their previous behaviour.

One unworn Quest 3 pair per build used fresh seed 6401, normal automatic
resolution and no casting. From (456, 86) the walk went east to (510, 86)
and the sprint to (574.8, 86). Each returned west and then repeated east.
Each leg ran for 30 seconds. Compare the same leg across builds.

| Return leg | App FPS before → after | GPU p95 ms | Median draw calls | Repeats per sampled second |
| --- | --- | --- | --- | --- |
| Walk | 67.89 → 71.91 | 15.19 → 9.97 | 1,885 → 492 | 7.32 → 0.55 |
| Sprint | 67.22 → 71.86 | 16.65 → 10.34 | 1,979 → 458 | 7.83 → 1.28 |

The new build passed all six legs at 71.86–72.00 FPS and 0.46–0.70%
strictly over budget. No empty columns were reported. The original strict
count is sensitive to clock rounding. Application intervals exceeding 1.5
periods fell from 5.94% and 7.09% on the returns to 0.093% on each. The
[diagnostic notes](../../scripts/diagnostics/README.md#matched-dry-routes)
explain how CSV writes now occur after the timed legs.

Each return still had one streak of nine repeated frames. The walk streak
was in the first eligible window after the turn. The sprint streak was
mid-leg. The repeat eastbound sprint logged 24 repeats in 29 samples,
up from 17 in 28. Check the horizon and perceived motion during the worn
review. Focused validation passed 36 EditMode tests, two rendered PlayMode
tests and 15 offline evidence checks. The earlier full suite was on a
different build.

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

## Evidence and next review

- [Inn, shops, cellar and player-built routes](walkthrough-stairs.md)
- [Floor, outdoor and underwater shadow controls](walkthrough-shadows.md)
- [Dry routes and diagnostics](../../scripts/diagnostics/README.md)
- [Paired Quest checks](paired-quest-walkthrough.md)

For the next separately approved desk session, turn casting off. Compare
one matched pair first. Check 72 Hz delivery, the 64-actor 0.5 ms p95
stress target separately from live play, storm streaming, blizzard startup,
digging repeats, 2718 growth and immersion hitches. Carry A56-01 and A56-59
formal comparisons separately. Stop for boundary, tracking or suspension.
Do not authorize a longer campaign implicitly.

After clearance and permission, keep a single short worn route on Snap.
Check keyboard return, the inn round trip, arm pose and grip, Pack, one
worker or sleeper, night hand lighting and a water crossing. Leave any
unobserved result open. No headset deployment or publication accompanies
this document.
