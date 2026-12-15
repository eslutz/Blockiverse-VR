# Reviewing living settlements

Use a fresh Survival world. [Player route](../living-settlements/README.md) · [Mechanics and limits](../rulesets/voxel_living_settlements_ruleset.md) · [Printable guide](../living-settlements/People-of-Blockiverse.pdf)

## Repeatable checks

Run the repository’s Unity preflight in [CLAUDE.md](../../CLAUDE.md) first. Use the pinned Unity editor, a working graphics device and a desktop OpenXR simulator. For local Windows runs, set `XR_RUNTIME_JSON` to the installed Meta XR Simulator runtime manifest in the test process. Do not change system-wide OpenXR settings. Select an isolated workspace and a separate player profile for each participant.

```sh
UNITY_EDITMODE_NOGRAPHICS=0 bash scripts/unity/run-tests.sh --platform EditMode --filter 'NpcGuideTests;NpcSimulationTests;NpcSettlementTests' --results-name NpcCore
bash scripts/unity/run-tests.sh --platform PlayMode --filter 'NpcPlayModeTests;NpcGuestReceivesPrivateDiscoveryAndHostValidatedTrade' --results-name NpcIntegration
python -B -m unittest discover -s scripts/npc_dialogue
python -B -m unittest discover -s scripts/art/living
```

Set `BLOCKIVERSE_JOURNAL_PREVIEWS=1` in the PlayMode process to write the light and dark journal panels to `TestResults/Unity/Journal`. Run the normal full gate after iteration. Keep the assembly discovery check enabled.

| Check | What it exercises |
| --- | --- |
| [Simulation](../../Assets/Blockiverse/Tests/EditMode/Npc/NpcSimulationTests.cs) | Daylight, spawn limits, warnings for all five hostile kinds, a bright escape route, blocked shelter, recovery, feeding across days, ownership, breeding, trades, gear, repeated talk and private conversation choices. |
| [Settlement generation](../../Assets/Blockiverse/Tests/EditMode/Npc/NpcSettlementTests.cs) | Streets in both directions at three sizes, cellar stairs, the evening meeting, quest conditions, one-time rewards, personal progression, reloading a pending birth, invalid data and rejection of unmarked saves. |
| [Guide data](../../Assets/Blockiverse/Tests/EditMode/Npc/NpcGuideTests.cs) | Six residents, their portraits, the twelve other entries, identity fields and fifteen unique relationships. Includes offline validation of private story settings. |
| [Survival walk](../../Assets/Blockiverse/Tests/PlayMode/Npc/NpcPlayModeTests.cs) | Create from Boot, meet Nell, trade while paused, locate markers, collect the reward, navigate Screens, restore Bram’s hearth, block a light, flood a wick and illuminate a naturally spawned midday cellar guardian. Targeting and pooled animation checks run alongside it. |
| [Host and guest](../../Assets/Blockiverse/Tests/PlayMode/Networking/MultiplayerSessionPlayModeTests.Npc.cs) | Separate journals, a remote trade, a guest’s held glowwick and the brightness received by that guest. Replay unlit and require damage only on the guest. |
| [Two desktop profiles](../../scripts/unity/review/check-paired-boot.py) | Distinct Boot processes must each see Nell and a private journal. Verify the shared world, mining, drop, pickup, placement, rejoin and save restoration. Use `python scripts/unity/review/check-paired-boot.py --help` for workspace arguments. |
| [Dedicated server](../../scripts/server/smoke-container.py) | Run the local Linux server image through a save and restart. For the client check, copy the [loopback test](../../scripts/unity/review/BlockiverseDedicatedLoopbackTests.cs) into `Assets/Blockiverse/Tests/PlayMode/` in a closed, isolated copy of the project. Add `--client-project <copy>` to the smoke command. Remove that temporary fixture and its generated metadata before normal test runs. |

## Art and in-world review

Run `Blockiverse.Editor.NpcArtReview.CaptureHair` with a graphics device to write four-day strips to `TestResults/Unity/Population/Hairstyles`. From left to right, compare the four styles with the schedule in the ruleset. The focused simulation test checks two cycles for every species and the mesh test covers every detail level.

- [NpcRigArt](../../Assets/Blockiverse/Scripts/Gameplay/NpcRigArt.cs) selects a baked rig for each of the 42 appearances. Each actor uses one skinned renderer at one of three detail levels. [NpcRig](../../Assets/Blockiverse/Scripts/Gameplay/NpcRig.cs) animates joints, facial details, posture and stride from replicated state. The field equipment icons are sourced in [generate-art-assets.py](../../scripts/art/generate-art-assets.py).
- Run `Blockiverse.Editor.FieldArtReview.Capture` with a graphics device for the [full cast](../../scripts/art/living/README.md). Compare silhouette, close details, gestures, and transitions across all three distances under `TestResults/Unity/CharacterPilot`. The capture also samples the Unity rig for each appearance into `Poses/`. When working in an isolated copy, transfer the stills and pose files together.
- For Clara check the half-up hair from behind both shoulders, the V from above and the pendant as she turns. Trace the embroidered bands in `Clara-construction.png`, check the armholes and bent elbow in `Clara-sleeves.png` and `Clara-cuffs.png`, and compare embroidery in `Clara-detail-levels.png`.
- Compare `della_fen-fit.png` and `nell_alder-fit.png` from the front, in conversation and from above. Check that the blouse bridges two distinct contours, the V stays closed at its lining, and the bag strap clears the lapel. The scarf should stay over Nell’s shoulder. Compare `clara_vale-fit.png` at the gold trim. Check the female worker looks in `caretaker-fit.png`, `artisan-fit.png` and `salvager-fit.png` for intersections at the shoulder, apron and scarf.
- Inspect `iri_calder-pack.png` from behind, from the side and from above. Both tabs should fasten to the cowl, the scrolls should emerge from their leather holders and the free cape should begin moving below the pack. Scrub Walk and Work to check clearance.
- For Kate check both ear rims in `Kate-piercings.png` and `Kate-bar.png`. The silver shaft should pass through two folds of her right ear. Both tips should be outside the rim. In `Kate-tunic.png` check that the leather spans the bust smoothly below the gold V. From above, the two body contours should stay distinct and the skin should extend behind the trim. Check strap clearance and buckle placement in `Kate-baldric.png` during guard and celebration. Trace the tattoo across the cuff and onto the finger in `Kate-serpent.png`.
- `Blockiverse.Editor.FieldArtReview.Motion` writes 240 turntable and 120 detail frames per actor. Supply `-fieldModels kate_rowan` to refresh just Kate or a comma-separated list for several actors. Combine `spin-%03d.png` then `detail-%03d.png` at 30 fps for each `<id>.mp4`.
- For a live Survival check, copy [BlockiverseFieldStudy.cs](../../scripts/unity/review/BlockiverseFieldStudy.cs) into `Assets/Blockiverse/Tests/PlayMode/` in a closed, isolated review project. Set `BLOCKIVERSE_FIELD_STUDY` to an empty absolute output directory. Run the PlayMode filter `ObserveFieldModelsInSurvival`. Compare the Glassway conversation and grazing flock with the studio stills. One Veilpaw is placed in the night yard for repeatable combat timing. Check the host log for the warning, light-driven recoil and retreat with 18 HP. Remove the temporary fixture and its metadata before normal tests.
- To review the six residents in their settlements, set `BLOCKIVERSE_FIELD_RESIDENTS=1` for the same `ObserveFieldModelsInSurvival` run. This option starts a conversation with each resident and records eight angles, including rear views at indices 5 and 6. Check the shots for obstructions before choosing a view. Use `iri_calder-back.png` for the in-world pack view. Leave this variable unset for the pasture and night encounter run.
- Copy the chosen Survival stills to `TestResults/Unity/CharacterPilot/<id>-game.png`, place any motion clips beside them and run `python -B scripts/art/living/review.py --archive`. Open `Lineup.html` to see all six residents at the same scale. Choose **Compare** for Della and Nell, switch either selector to Clara or Kate and inspect the front in **Outfit** and **Above**. Select **Solo** to change a hairstyle. Use **Inspector** for the full cast, including workers, animals and hostile mobs. Both offline views use the close meshes with WebGL lighting. Play and scrub each action from the captured Unity poses. For Clara test fit 0, the baked 145/200 and fit 200. When comparing with an earlier mesh, use **Above** and switch between **Before** and **Revised** without moving the camera. For Kate use **Above**, **Clasp**, **Rings**, **Bar**, **Arm** and **Hand**. Use the Unity captures to judge in-engine lighting.
- Run the editor method `Blockiverse.Editor.NpcArtReview.RenderAll` in a graphics-enabled batch session. [The preview tool](../../Assets/Blockiverse/Scripts/Editor/NpcArtReview.cs) creates 18 three-view sheets in `TestResults/Unity/Population` and 12 transparent journal images in `TestResults/Unity/Bestiary`. Review the latter and copy only the matching approved PNGs into `Assets/Blockiverse/UI/Resources/Bestiary`, keeping their import metadata.
- The six transparent portrait illustrations were generated specifically for these original characters with OpenAI image generation on 2026-12-15. The PNGs in [People](../../Assets/Blockiverse/UI/Resources/People/) are the source assets. They are separate from the animated meshes. With ReportLab available, run `python scripts/art/generate-people-guide.py` to rebuild the print edition using these portraits, the rendered entries, the game fonts and `guide.json`.
- [BlockiversePopulationReview.cs](../../scripts/unity/review/BlockiversePopulationReview.cs) is an opt-in simulator walk. Copy it to the Assets root of an isolated review project only, set `BLOCKIVERSE_ENVIRONMENT_REVIEW=People` in the editor process and start Boot in Play Mode. It creates a disposable session for seed 6401 and pauses at Nell, her journal, Della, Clara and Kate. Stop play and remove the temporary script and its metadata when finished. Keep recordings and test saves out of the release.

### Motion and sound

For a reproducible camera pass, copy [BlockiverseLivingWalk.cs](../../scripts/unity/review/BlockiverseLivingWalk.cs) and [BlockiverseStereoCapture.cs](../../scripts/unity/review/BlockiverseStereoCapture.cs) to the PlayMode test assembly in an isolated copy. Set `BLOCKIVERSE_LIVING_WALK` to an empty absolute output directory and run the PlayMode filter `RecordTheWickkeeperAndTheNightRoad`. Set `BLOCKIVERSE_WALK_PROOF=1` for a sparse frame sample, or leave it off for the 540-frame sequence. Remove the two temporary files and their metadata before running the normal gate.

The camera records 1280 × 720 at 30 fps. Each shot writes interleaved stereo float PCM at the rate in the log. Order the shots as camp, pasture, Kate, garden and night. The first four last three seconds each. The last lasts six seconds. The final shot places one Veilpaw in the survey yard and places a glowwick once the creature signals an attack. The host controls the response. On the reviewed run the light sequence was 4, 7, 6, then back to cover at 4. Health stayed at 18 throughout. The separate PlayMode cellar test verifies natural spawning.

### Portrait source checksums

| Asset | SHA-256 |
| --- | --- |
| bram_holt.png | `a690d7be4d9b6b1401f613464cafc8d464ae049814b4545f1b5f8fe6dc1c5e5f` |
| clara_vale.png | `f39c8027254339f808d6c11f2ad77cf347ef0c772922bd972186df1dfa7195d2` |
| della_fen.png | `9e4b178cfd2b4ef873535ffe583dcd386706bf7837cfde8a9cbe5ed0851f74f7` |
| iri_calder.png | `1d12f73109ca7720b85d11f65a10d6bc14759b5f80730fff1ce613671c23d7f1` |
| kate_rowan.png | `6b77c9c2e9cab4fab371942ea6cf537f125d4698db27f6a93083ea376e16f811` |
| nell_alder.png | `7d85fb4833ce8e3bf565ef1f72804be7465c88265e84aee95266766e1621c72d` |

## Local findings on 2026-12-15

### Resident lineup and full cast

All 42 baked appearances reproduced byte for byte from the mesh sources. In an isolated Unity 6000.7.0f1 project the focused runs passed 34 EditMode and 24 PlayMode cases. The final PlayMode mesh check loaded all 126 detail meshes and recorded 1,925,272 triangles and 207,525,436 mesh bytes in aggregate. That sum includes mutually exclusive appearances and distances. Profile the visible population, cached models and texture memory on Quest 3 and 3S before drawing conclusions about headset performance.

The 15 [model tests](../../scripts/art/living/test_field_models.py) include cross sections of Kate’s tunic, Della’s and Nell’s blouses, skin beneath the trim, clearance of Kate’s diagonal strap, both crossings of the silver bar through the ear and the pack attachments on Iri and the salvagers. Inspect the V from above, check that the buckle stays flat and check each piercing when Kate turns her head. The close ponytail model has 59,812 triangles, the middle model 26,248 and the far model 9,178. The tiny jewelry is omitted at the far distance.

A Survival pass reached all six named residents and captured eight views of each. The offline lineup check covered 15 resident appearances and 75 clips. The full inspector loaded 18 actors, 42 appearances and 215 clips without WebGL errors. The archive check compared every bundled model, capture and video with the source file and validated the animation channel lengths and buffer bounds in all 42 GLBs. The Unity studio captures and simulator tests do not establish physical headset performance. The older Android size comparison below covers only the first three models.

### Earlier textured character pilot

With the revised bodice and sleeves, Unity 6000.7.0f1 passed 2,232 EditMode and 266 PlayMode tests with no skips in the isolated editor project. The extra Survival capture ran separately with the Meta XR Simulator. The staged night encounter went from warning at light 4 to recoil at 7 and retreat at 6. Health stayed at 18.

At 145/200, the revised close mesh brings the sternum back 3.8 cm at 1.28 m above ground and keeps peak bust depth within 0.6 mm of the earlier viewer at the same setting. The exported seam check compared 944 pairs of positions and joint weights around the two armholes across all styles and distances. All pairs matched. All four styles kept the approved face positions, normals, texture coordinates and rig pivots at all three distances.

| Rig | Close triangles | Medium | Far |
| --- | ---: | ---: | ---: |
| Clara, half-up twist | 49,450 | 20,530 | 7,986 |
| Clara, low chignon | 44,450 | 19,088 | 7,296 |
| Clara, high ponytail | 44,716 | 18,920 | 7,454 |
| Clara, braided updo | 46,290 | 20,096 | 7,672 |
| Tuftback | 16,660 | 7,252 | 2,412 |
| Veilpaw | 13,968 | 6,616 | 2,324 |

The 126 combinations in the full mesh test totaled 658,900 triangles and 44,005,228 mesh bytes in the editor. This is the sum across the cast, appearances and distances, including mutually exclusive variants. Profile actual simultaneous residents, first-use loading and repeated dawn hairstyle changes on Quest before expanding this approach.

All six rigs and three atlases reproduced byte for byte on the authoring machine. The seven [geometry checks](../../scripts/art/living/test_field_models.py) cover fit isolation, skin under the bodice, closure behind the trim, shoulder contact, matching sleeve seam weights, cloth coverage at all three distances and validity of the baked rig. Run `python -B -m unittest discover -s scripts/art/living` from the root. The desktop browser test exercised camera controls, lighting, model and hair changes, fit endpoints, PNG feedback and GLB download. The earlier and revised models retained the same camera and 145 setting for all four styles. The extracted archive opened the Unity stills and 12-second motion clips offline. The mobile check used a narrow desktop viewport.

A local clean Android development build for ARM64 included six baked rigs, three paint atlases and the shared Field Surface shader with eight Vulkan variants. Signature, permissions and alignment passed. The clean APK was 166,997,797 bytes, up 873,856 bytes from the previous 166,123,941-byte build. The intermediate incremental APK contained about 41 MB of unused space between archive entries. Compare clean builds when measuring changes.

Unity reported four persistent allocations at editor shutdown after both the earlier and revised Android builds. The warning did not appear in the rendering captures, EditMode or PlayMode runs. The cause is unconfirmed. Physical Quest rendering, frame time and memory still need device validation.

### Earlier palette models

With Clara’s forest-green dress and half-up portrait, all 24 focused EditMode cases and four NPC PlayMode cases passed. Rig reuse now exercises all four hair variants for Clara, Della and Kate at each of three detail levels. The 126 meshes together used 380,192 triangles and 9,220,768 bytes in the editor. These totals cover all appearances and distances, including variants that cannot appear together.

After adding hairstyle rotation, the focused simulation run passed 22 tests. The expanded geometry test passed for all 126 combinations of appearance and detail level. Together they used 373,680 triangles and 9,041,088 mesh bytes in the editor. The earlier measurements below cover the original 99 combinations.

The full Unity suites passed all 2,231 EditMode and 262 PlayMode cases with no skips. Two desktop Boot profiles passed the shared world and save restoration checks. The Linux server build passed a save and restart in a container with networking disabled. In a separate password-protected loopback session, a guest walked to Nell, earned one point of trust, disconnected and returned under a new connection ID. Nell remembered the guest. The server reported zero connected players after exit.

The optional private story branch compiled in a separate editor copy and passed both guide checks. Six relay tests passed offline. No live conversation service was contacted.

The ARM64 Quest development APK passed Unity’s shader and package checks. Android SDK Build Tools 36.0.0 verified the APK v2 signature and four-byte alignment. The manifest requests only `INTERNET` and `ACCESS_NETWORK_STATE`. No physical headset was connected for this run.

A separate deterministic terrain sample covered 207 seeds. Each produced traversable roads and a meeting between Clara and Della during the evening window. The maintained tests include representative seeds.

The editor generated all 99 combinations of kind, worker appearance and detail level. Every successive level reduced the triangle count. Across the full set the geometry contained 270,488 triangles. Using [a current-thread allocation recorder](https://docs.unity.com/en-us/engine/6000.0/script-reference/unity/profiling/profilerrecorderoptions/collectonlyoncurrentthread), pooling the temporary lists and supplying one joint weight per vertex reduced the generation count from 8,479 to 3,959 managed allocations. Summed Unity mesh size fell from 10,667,416 to 6,567,880 bytes. These are editor measurements over all variants, including ones never visible together.

## Physical Quest checks still needed

1. On Quest 3 and 3S, start seed 6401 from a fresh profile. Approach Glassway from both routes. Record frame time, allocations, memory and temperature during the first arrival and after a sustained loop. Confirm 72 Hz under a crowded market, multiple nearby threats and a remote player. Inspect both eyes for floor contact, LOD changes, held-light brightness and legible silhouettes.
2. Use seated and standing poses. Repeat with single-controller left and right setups. Read and scroll the longest biography and the connections page in both themes. Check the first and last options, task return directions and placement of a lamp under the gold marker. Recenter and resume after sleep.
3. Check call direction and warning timing on the headset speakers. Confirm that turning **Creatures** down to zero leaves environmental and UI sounds alone. Test a submerged wick, a lumen lamp, a wall, sunrise and a blocked escape. Light must never cause health loss.
4. Host a shared world, reconnect from a second headset and compare journal privacy, guard wear, partner access and pet ownership. Confirm that someone else cannot claim a reserved animal or trade using another player’s inventory.
5. Check the offline and unavailable-account cases. Kate’s playful option requires a live entitled adult in solo play. Verify the friendly and neutral choices without affecting any reward. Follow the [private story notes](../../scripts/npc_dialogue/README.md) only for a separately provisioned test build.
