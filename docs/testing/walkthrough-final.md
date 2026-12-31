# Alpha 56 historical follow-up

This register supplements the [original walkthrough](../alpha56-walkthrough.md)
and [second review](walkthrough-second-review.md). It records implementation
separately from hands-on acceptance. N01 is excluded at Eric’s request.
The arm solver, reach and elbow lengths stay as they were.

Use the [current remediation register](alpha56-remediation.md) for the next
review. The [earlier Review results](walkthrough-offline.md#review-candidate-4d7f2aef)
and the measurements below apply only to the builds named in each section.

## Baseline

The rollback build is `Builds/Android/0ec6dee5-review.apk`, SHA-256
`796a4025b8cb6b510c9a51e69ce4acf5a1b167745e5a84e7adce9aa1eff3c6a8`.
Use the existing `Review-0ec6dee5` receipts for the 6401 walk, sprint and
ten scenarios. Preserve the installed Alpha and private pilot. No device
results transfer automatically to another build.

The project uses Unity 6000.7.0f1, URP 17.7.0, OpenXR 1.19.0, XRI 3.7.0,
Meta Core 210.0.0 and Avatars 40.0.1. The Android pipeline uses 4× MSAA,
base render scale 1, one 1024 directional map and 30 m shadow range.
The normal Review uses automatic resolution. Use the fixed viewport only
for the paired shadow check.

## Implemented changes and acceptance criteria

| Item | Implementation and automated evidence | Remaining judgment in the headset |
|---|---|---|
| N02 | Mirror the thumb’s wrist-space direction while retaining its bind orientation. Check the authored joint directions on both hands. | Thumb contact, release and grip comfort with blocks, tools and food. |
| N03 | Low-quality URP directional filtering. Local lights keep hard shadows. The solar clock, direction, shadow range and bias are unchanged. Compare both eyes at fixed and advancing times, with the camera fixed and shifted. | Judge moving leaves, floors, water and ground contact. |
| N04 | Ignore actor bodies in bounded obstruction probes and keep the nearest structural hit. Check a resident in front of a sound and a wall behind the resident. | Listen at a fire as someone walks by and through a doorway. |
| N05 | Target 18 within 42 blocks in mixed habitat. Share 12 land/air slots and reserve six for water. Test actual spawning, a temporary peak of 22, and the 64-actor limit. | Density and variety along a normal route. |
| N06 | Rotate all takes before reshuffling. Seven Frostpad calls, five per other animal and hostile species, five shared flaps and three terrapin huffs. Swimming strokes and insect buzzes follow movement. The Tuftback rests silently with folded legs. | Species recognition, repetition and mix. |
| N07 | **On hold at Eric’s request.** Ambient human reactions, tunes and greetings are disabled. Retain the audition assets for future work. Existing conversations, work sounds and warnings are unchanged. | No human audition or approval requested. |
| N08 | Animate wildlife and hostile calls from playback timing. The Frostpad raises its muzzle from standing and feeding. Compare five distinct poses per hostile species with equalized test audio and verify Veilpaw 3–5 against the actual sound peaks. Trigger movement sounds on swimming and wing strokes. Limit incidental reactions to two and preserve warning channels. See [audio manifest and preview](../audio/ambient-calls.md). | Wildlife motion timing and interruptions. Review the 60 hostile calls in the local preview. Combat remains a separate walkthrough. Human reactions are on hold. |
| N09 | Dirt, gravel and stone use one surface representation. Remove a surface to expose the existing terrain. | Readability at edges and material transitions. |
| N10 | A surfaced top keeps the host block, sides and lighting. Mesh tests compare the covered area and worker snapshot. | Appearance in different biomes. |
| N11 | Deterministic town connections and branches with graded roads and stairs. Check navigation across generated sites in multiple seeds. | Continuity through a settlement. |
| N12 | A spade lays or lifts a path. A gravel or stone recipe yields four pieces. Check host validation, stale requests, inventory rollback and single recovery. Creative has the same materials. | Spade and piece placement affordances. |
| N13 | Deck top meets the waterline. Check generated crossings for holes, supports and dry headroom, then test water exit in fresh water and brine. | Swim back onto the deck without jumping. |
| N14 | Grove replaces 27 crossed plant entries. | Silhouettes and distance changes. |
| N15 | Grove replaces three ground decals. Existing solid surface finds stay in place. | Ground contact and targeting. |
| N16 | Keep staged garden and crop geometry, simulation and yields. | Recognizable maturity. |
| N17 | Species-specific proportions, grouped parts and deterministic variation. | Natural variation at player scale. |
| N18 | Reuse chunk shading and warm/cool light samples. Check baked lighting and portable illumination. | Shade, low lanterns and moonlight on plants. |
| N19 | Mesh selection follows the active pack. Check live swaps and legacy geometry. See the [Grove inventory](../grove-models.md). | Grove appearance. Other packs retain their original artwork. |
| N20 | Holding up either wrist only reveals a button. The opposite controller selects it. A first press from an inactive controller changes focus. A second press opens the anchored menu. The stick shortcut still works with one controller. | Button placement, intentional activation and stereo comfort. |

The earlier review used protocol 14. For the current candidate, start a fresh
schema 2 world and use matching protocol 16 builds. Keep old saves untouched.
Creative permutations stay automated. Combat, death, respawn,
threatened sleep and directional threat audio remain a separate walkthrough.

## Verification

Run the [automated checks and two bounded desk sessions](../../scripts/diagnostics/README.md#final-w56-comparison)
before scheduling any worn check. Use the same signed Review package for
both sessions. Hold a section for investigation if FPS falls below 71.5,
late application intervals exceed 1%, any terrain column is missing, or
delivery materially worsens. Keep strict and precision-aware counts in the
report alongside compositor repeats. A matched soft-shadow cost above
0.5 ms warrants review of caster complexity. Stop after local technical
review. No publication or release is authorized.

## Local candidate fc329389

The installed Review APK has SHA-256
`760bd5583d2c491493e1d7cd82850d6c670a02958f87eb4c151b6e7eb1c90281`.
The Alpha and private pilot hashes were unchanged. See the local
`Review-fc329389` evidence folder for `Review.md`, `VillageCalls/index.html`,
the signed package receipt, raw timing files, profiler summaries and test XML.

| Scope | Evidence |
|---|---|
| Integrated implementation before the final art, sound and shadow work, `8854b98a` | 3,162 EditMode, 515 PlayMode and 155 Meta XR Simulator passes. Eight superseded cases mapped to ten replacements. |
| Current creature and lighting checks | 116 EditMode, 112 PlayMode on Meta XR Simulator, 30 model and 23 audio checks passed. The focused suites overlap earlier coverage. |
| Motion and recordings | Confirmed the same 175 WAVs, 60 changed hostile pose strips, and 120 pairwise take comparisons with a fixed test envelope. Inspected Veilpaw 3–5. Each mouth opens behind the canines. No human trials are active. |
| Quest 3, seed 6401, three walking legs and three sprint legs | 71.85–72.00 app FPS, at most 0.65% late after accounting for timer precision, zero missing terrain columns. Walking repeats totaled 30 against 39 on `0ec6dee5`. Sprinting totaled 79 against 80. The first and third sprint legs rose individually. |
| Four fixed views | No repeated frames. At GPU level 4 and 545 MHz the soft setting added 0.415 ms at the shore and 0.600 ms at camp. Small sample counts and changing animal visibility limit attribution. |
| Integrated gameplay, seed 6401, `features2` | All 12 scenarios completed on the same build with zero startup pauses, 71.71–72.01 app FPS, at most 0.79% late after timer precision and zero missing terrain columns. The night walk needs separate review below. |

The camp cost is 0.100 ms above target. Both modes use the same 30 m range,
one 1024 map and at most four nearby NPC casters. Investigate unnecessary
local shadow sampling for unlit surfaces before reducing coverage. The
solar clock and sun movement are unchanged. The earlier 64-actor daylight
stress case also exceeded its 0.5 ms objective at 0.559 ms p95.

The first integrated startup stopped when tracking was unavailable. Its
receipt is retained. The approved next start completed all 12 scenarios.
Normal sensing was verified after both exits. Compare ten shared scenarios
against `0ec6dee5`. The lodge and shoreline lack earlier equivalents.

Keep technical review open. At 41.9 seconds the night walk had a 180.6 ms
application interval versus 27.8 ms previously. Its longest compositor burst
rose from four to 16 repeated frames. The trace also shows a nearby 36.6 ms
job wait. Its role in the pause is unknown. Underwater still
peaked at 41.7 ms. Digging repeats fell from 64 to 40 and storm repeats from
34 to 26. Check allocation stacks in the Pack, lodge and blizzard cases.
See `Remaining-work-plan.md` beside the local report for the investigation
order, including moon shape and visibility. Worn acceptance remains open.
