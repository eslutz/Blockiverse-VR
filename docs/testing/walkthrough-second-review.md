# December 27 second walkthrough fixes

This is the implementation follow-up to the two worn reviews. The [first review](walkthrough-44.md)
maps R01–R44 to the original A56 register. The second review used the horizon
candidate on Survival seed 6401. Times below are local replay times from
`session-20261227-162049`. Input feel, binocular depth and sound come from Eric's
observations. The USB mirror cannot establish those results.

## Changes and tests

| Worn observation | Implementation | What would falsify the fix |
|---|---|---|
| 16:22–24, R05–R06. Wrists bend, elbows look straight and the pointer aims high. | At the local Meta SDK boundary, convert the XRI grip to the controller anchor the body solver expects. Validate native pointer tracking separately and discard aliased aim samples. Keep the real XRI grip for reach and replication. | At natural grip a valid ray still points high, the wrist folds, or lowering a seated hand to chest level shortens a straight arm. Synthetic transforms alone cannot establish the account rig result. |
| 16:24. Title covers an arm in front of it. | The URP world UI pass depth-tests against opaque geometry in the title scene. In-game panel behavior remains accessible near walls. | An arm clips behind the title in either eye, or a wall hides an in-game control. |
| 16:25–29, R24–R30. Form and Pack hierarchy, redundant Move button. | Keep compact fields, emphasize labels and align options. Use one Pack heading before stable tabs with Close on the right. Drag transfers replace the ordinary Move action. Split keeps its separate flow. | A theme shifts tabs or obscures controls. Check keyboard release on a panel that actually overflows. |
| 16:36–38, R10–R11 and R25. Frozen drag and cross-hand pulses. | Follow the capturing ray through labels, gaps and release. Distinguish the grab pulse from hover. Keep activation and hover coalescing local to each controller and input generation. | Release over another slot cancels, or a left interaction vibrates the right controller. Release outside, interrupted tracking and Cancel must preserve inventory. |
| 16:40, R07. Open hand beside a large cube. | The local Meta avatar uses a mirrored finger pose around a block at most 66 mm across in the palm. Release clears the override. World blocks, ground art and tool reach keep their dimensions. | A pose remains after unequipping or contaminates a tool, food or the other hand. |
| 16:45–46, R10. Overlapping drops, unreliable collection. | Host and preflight resolve clearance, stack height and headroom before accepting new drops. The client shows a short fall and roll to the authoritative point. A deliberate discard stays put until crossed or left behind. Automatic collection preserves equipment, including when the final free slot is selected. Grip prefers the empty grabbing hand and stores when occupied. | A restored or newly unsupported stack duplicates, flickers, disappears or crosses a wall. Test different owners, occupied hands, partial capacity, full inventory and retry after space opens. |
| 16:33–34 and 16:50, R08 and R14. Recesses and sleeper are black. | A nearby emitter can supply weak indirect light via a visible open neighbour. Solid walls still block direct light. Sample at the sleeping resident's actual bed and above it. Preserve tint away from the bed. | A sealed room lights up or the character is silhouetted against a lit mattress. Check both floors in the waterfront building without assuming it was the inn. |
| Upper peripheral resolution band, R36. | Request 0.33 fixed foveation instead of 0.66. Leave dynamic resolution and terrain fade independent. The runtime can quantize the setting. | Visible band persists, or GPU delivery regresses. Compare the same views and route with casting off before accepting this change. |
| R34. Rain disappears under eaves and fire is too quiet through a door. | Sample lateral exposure separately from shelter. Mix sheltered precipitation with audible openings. Weight spatial obstructions by material and probe around edges within four physics queries per frame. Preserve urgent cues. | An open doorway sounds like a closed wall or a roof silences nearby rain. Listen along the same path both ways. |
| 16:50–52, R14–R17. Floating sleeper and bed art. | Share mattress geometry with support contacts, reshape the pillow, keep the foot rail clear of the blanket, map side surfaces independently and vary textiles across the five atlases. | Side view shows a gap, buried head, tense pose, stretched pattern or protruding rail. Check different residents and wake transitions. |
| 16:30, 16:55–57, R21–R22. Rigid animals, rest and cape. | Adjust Tuftback geometry and motion, incline response, Kate's cape and the hostile gait. Tuftbacks seek nearby safe bedding with bounded navigation, lie down, breathe, close their eyes and react to approach. | Neck or slope clipping persists, wildlife blocks a door or never resumes, or Kate's cape floats during motion. Hostile movement review does not cover combat. |
| 01:26 game time, A56-67. No visible moon. | A faint unlit limb preserves the disk at new moon. Sky and voxel clouds share a phase-weighted glow and direction. Gameplay illumination still follows the phase. | Check known sky direction at new, partial and full moon in clear and cloudy weather. Roundness and changes in star visibility remain visual checks. |
| R35 and the final pool. Abrupt shallow fade, gap and short flow. | Ease water extinction across the upper four metres. Preserve exposed slopes beneath a bank. Increase horizontal reach including source to ten cells for freshwater and eight for brine. Emberflow stays at four. | A view from either side exposes a missing face, deep water becomes transparent, or removing a source fails to drain symmetrically. |
| Final pool. Suspended pebble. | Resolve loose finds down an opened column without awarding loot. Preserve the find's state and make the same edit on replicas. | Mining support deletes or duplicates the find, leaves it floating, or changes the harvest reward. |

## Keep the next review short

1. Check aim, elbow and wrist alignment, foreground arms and the upper band while using the title screen. Compare hover and click on each hand.
2. In Pack, drag across the Belt label, use one-hand Equip, Cancel, then compare Grip with walking over two different drops. Check the quantity, sound and haptic hand.
3. At camp, use a stairwell, bed and doorway for lighting and audio. Look for the moon and animal rest if it is already nighttime.
4. In daylight, open a pool outlet beneath a bank, follow a supported pebble and dip below the raised path. Resume the interrupted Sprint and bubble check.

Keep the prior passes for the noon title, horizon fade, wrist dismissal, stable
Pack size, two-hand preview and Done, tested stairs, seat facing, skin and animal
tint, and Della's status. These passes apply to the observed interactions.
Retain the [first review's other checks](walkthrough-44.md#what-to-verify),
including tracking recovery, worker schedules and motion, shadow edges,
the tool rack, distant tree support and guest stair traversal. Keep Creative
and further crafting permutations automated. Combat, death, respawn,
threatened sleep and directional warnings stay in the separate walkthrough.

## Local results on the W56 working tree

Unity 6000.7.0f1, Windows Editor, changes on top of `33f6fbaf`.
The four final filtered reports under `TestResults/Unity` contain 1,549
distinct EditMode cases across eight assemblies and 171 PlayMode cases
across two assemblies. There were no failures or skips in these runs.
The EditMode groups overlap by 92 cases. This is targeted coverage.

| Local report | Passed | Scope |
|---|---:|---|
| `Walk2-E2.xml` | 855 | Gameplay, flow and drainage, contacts, inventory, lighting, UI, rig, avatar, NPC and habitat |
| `Walk2-E4.xml` | 786 | Save and terrain, resource and inventory rules, art, server, networking and platform |
| `Walk2-P2.xml` | 146 | Rendered views, keyboard, Pack, gesture and haptic routing, avatar, residents, audio and swimming |
| `Walk2-P4.xml` | 25 | Network pickup and storage, guest tracking recovery, controller feedback, stairs and movement |

The first EditMode run exposed expectations tied to old water limits and
occupied Grip. Tests now check the actual outer ring and quantity conservation
while keeping equipped gear. The broader run caught a stale wooden bed icon.
Rebuilding from the shipping mesher changed only that inventory icon.
The model checks passed 29 cases and the environment atlas checks passed three.

The first terrain comparison inherited extra scene lighting, and the first
teleport pulse test failed after networking. Repeating each sequence with its
own scene passed the same assertions, including the original color thresholds.
These are Editor isolation changes. The full unfiltered Unity gate, simulator
and physical device acceptance remain separate before release review.

## Validation boundary

Use a matching build on every peer. Retest a dry walk and sprint on the
candidate with casting off. Report application frame intervals and compositor
repeats separately. The previous horizon build's timing cannot qualify these
shaders or the lower foveation tier. The prior blizzard allocation and isolated
swimming hitch need an attributed trace if they recur. Do not infer a cause
from a mirrored clip. Preserve the original gesture and binocular comfort
gates without deliberately recreating discomfort.

Keep deployment isolated to Blockiverse Review when authorized. Player guide
and website follow-up should cover Pack, pickup and pile behavior, flowing
water, support loss and wildlife rest before release. This change does not
publish either site.
