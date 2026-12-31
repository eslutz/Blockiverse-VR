# Alpha 56 walkthrough remediation

This register follows the December 30 walkthrough and its combined implementation plan. Use the gameplay worktree on `fix/alpha56-walkthrough`, based on `f0f40e09`. Use **new worlds only**, starting with Survival, Grove and seed **6401**. Keep incompatible slots intact. A green simulation test cannot establish how a controller feels or what the player sees in the headset.

## Scope and evidence

| Findings | Implemented behavior | Evidence to check |
|---|---|---|
| R01, N01–N04 and creation decisions | Aligned header and advanced options, eight biome choices, five times, combined Hunger & Thirst, optional named cast and quests. First eligible Survival join gives a spade and torch. Check [dedicated enrollment](../server/security-posture.md) with changed reconnect credentials. | World option tests, starter grant persistence, host and guest replay, server configuration. Verify a fresh spawn and a returning player. |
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

## Verification record

### Validated on desktop

Unity 6000.7.0f1 ran the same eight EditMode and two PlayMode assemblies on both candidates. See the locally retained XML files under `TestResults/Unity`.

| Source | EditMode | PlayMode | Report prefix |
|---|---:|---:|---|
| Before the plant merge, `5f4bf856` | 3,404 passed | 564 passed | `A56BeforePlants` |
| Integrated, `40a0f9d5` | 3,416 passed | 565 passed | `A56Grove` |

The integration updates three plant tests for authored geometry, adds twelve more EditMode cases and adds a PlayMode case for a changing world during a join. No assemblies were lost. The first integrated run caught a missing distance fade on the plant material. After applying the same horizon parameters as terrain, 33 focused checks and both full suites passed. The gameplay inputs matched before and after the full run.

The 126-model bundle and palette passed the asset check. Both levels of detail contain zero through five separate fruit shapes on berry stages S0 through S5. The field guide check covered 358 entries and 149 recipes, and the link audit reached all 92 field guide pages and 34 resident guide pages.

- The dedicated Linux player initially packaged the Android renderer, which depends on a UI script excluded from Linux. The server build suspends the default pipeline and every quality-level override for that build only. The restore tests exercise success and cancellation. The rebuilt server passed scene and network checks, a Docker save, shutdown and restart, and the Boot client test including disconnect and rejoin. Use a new output directory for this build. The Meta postprocessor refuses to overwrite an existing `RuntimeActionBindings.json`.
- The merged `40a0f9d5` server passed scene and configuration checks, Docker save and restart, and a separate Unity Boot client join, disconnect and rejoin check. The local container used `blockiverse-server:a56-hearth-w56`. See the local logs `TestResults/A56HearthServer.log`, `TestResults/A56HearthDockerSmoke.log` and `TestResults/A56HearthLoopback.log`.
- Six focused EditMode cases and a 64-image PlayMode comparison covered the door correction. Both direct reach and rendered pixels are checked. On an inward-mounted closed door seen from inside, the exterior Lumen changed 29,923 of 43,776 sampled pixels in the left eye before the correction and 1,209 afterward. The right eye went from 30,075 to 1,204. With the door open, the outside source still lights the entrance. See `DoorsBeforeFaceCorrection/DoorLighting.csv` and `Doors/DoorLighting.csv` below the local `TestResults/Unity` directory.
- The desktop neutral-surface measurements for all eleven emitters were within 0.92 percentage points of the target brightness. Campfire and lit Fireplace each measured 65.4% of the clear midday reference, with level 12 and a 10-block range. See `A56Studio/Photometry/comparison.csv`. The rain comparison recorded no shelter intrusions in 48 views across fresh water and brine. The sky comparison covers 45 views. Review the per-eye PNGs with `Water/Effects.csv`.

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

## Rendering investigation

In the controlled desktop motion study, Unity’s additional directional-light data must be set explicitly for the chosen shadow quality to take effect. Across 32 moving-sun comparisons, the sum of sampled pixels changing by more than eight green-channel units fell from 1,033 at low filtering to 87 at medium. Peak change fell from 35 to 16. Static samples were unchanged. The mean changed from 0.0334 to 0.0337, so this result describes reduced high-contrast shimmer. Head motion remained similar. The selected configuration preserves the original view distance and solar clock. Confirm on Quest before claiming a device gain.

A single light sample at the center of a door cell shaded both faces from the same side. The mesh now traces one additional sample between the leaf and the near cell boundary and applies it only to the corresponding face. This reuses the same emitter list and ray cache and adds no real-time lights. The existing ray tests still govern gameplay.

Keep the supplementary [Grove workloads](../../scripts/diagnostics/README.md#supplemental-grove-workloads) separate from the comparison. Their vegetation, active-drop and navigation counters confirm that each scenario actually exercised its intended system. Route backfill must preserve the original block and its state, including path finish and stair direction.

## Reproduction

- Start at 09:00 by default. Sunrise and Sunset select 05:40 and 17:40 on the game clock. Compare the same seed with story off and both needs off. Check that generic services remain, the meters stay hidden and Creative still exposes Everlight.
- For controlled render comparisons enable `BLOCKIVERSE_SHADOW_PREVIEWS=1`, `BLOCKIVERSE_WATER_PREVIEWS=1` and `BLOCKIVERSE_JOURNAL_PREVIEWS=1` on the graphics PlayMode run. Set `BLOCKIVERSE_MESH_REVIEW` to an output directory for the graphics Grove EditMode fixture. Preserve these local captures outside tracked assets.
- Compare the same receiver, view and time samples in `TestResults/Unity/FloorShadows/Motion.csv`. Record static jitter, moving edges and camera motion separately. Never infer a GPU time saving from the number of changed pixels.
- Use an integrated 12-scene Review run under the [Quest performance standards](README.md#quest-72-hz-performance-standards). Include storm streaming, digging, night lighting, shoreline, Pack and swimming. Record missing geometry, thermal behavior and compositor repeat bursts in addition to application timing.
- Each desk session needs fresh approval for the stationary, unworn USB headset in a lit room. Wake once and allow up to 30 seconds of passive startup recovery. Stop for a persistent boundary or tracking loss. Restore and verify proximity sensing on exit. Keep performance capture separate from casting.

## Worn checks after the automated and hardware gates

1. Create a world, confirm the clock and loadout, and inspect temperature on each wrist. Use Menu, dismiss it, switch hands holding food, then use the item.
2. Equip from both sides of Pack. Split three of four, cancel and repeat. Drop balanced and off-centre piles. Check the thumb, lantern handle, stairs and unsupported placement.
3. Compare flat teleport travel and tree-to-ground descent. Verify blocked targets and safe return to walking.
4. Follow a maintained path at dusk. Look across a solid shadow and a canopy. Check open and closed doors with the outside lamp behind a solid wall, a civic Lumen, a mounted flame and a keeper pouring oil.
5. Check a villager through a shared doorway and on a route, inspect activities with food in hand, then check hair, covers, breathing, gear and wildlife at rest.
6. Compare the Grove plants, one growing and one mature bush, yield and regrowth. Inspect both kinds of shoreline.
7. Compare clear skies with overcast, rain rings above and below shelter, and a retreating hostile near water. Record observed behavior separately from suspected causes.
