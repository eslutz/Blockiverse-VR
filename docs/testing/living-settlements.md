# Reviewing living settlements

Use a fresh Survival world. [Player route](../living-settlements/README.md) · [Mechanics and limits](../rulesets/voxel_living_settlements_ruleset.md) · [Printable guide](../living-settlements/People-of-Blockiverse.pdf)

## Offline acceptance

Start with the [resident workday](resident-workday.md) and the
[conversation scenarios](resident-benchmark.md). Run `NpcKnowledgeTests`,
`NpcDialogueTests` and the Boot walk in `NpcPlayModeTests`. With the relay
unavailable, meet Nell, start her task and select **Talk → Your past → Tell me more**.
Check that **Back** returns to her offers and **Leave** ends the visit. Open the
Journal from the wrist and verify the task still needs an explicit turn-in.
Repeat after leaving range,
during rain, at night and after the quest. Check both partners' introductions
before asking about their first walk.

Follow the [cast instructions](../../scripts/npc_dialogue/README.md) and
[ordinary package checks](private-voice-pilot.md#offline-alpha). Reject an
incomplete recording report even if all existing clips and timings pass.
Expect 993 timed speech clips and 82 field sounds for this release. Listen
for the same voice across older lines and new stories. Observe several
work cycles per trade and check that consecutive gestures vary. Check
Owen's glasses at each detail level and his candle when changing poses.
Keep the signed package receipt separate from distribution and wearer results.

## Workshop, night and furniture checks

### Alpha 56 walkthrough regressions

* **A56-05, 06, 13**. Run `FurnitureTests`, `SettlementInteriorTests` and `NpcSettlementTests` on 6401, 123, 42 and the fixed variation seeds. Check the lamp walk, paired leaves, the level landing, solid lintels and every registered approach. Run `GuestDoorEditIsSingleUseAndReplicatesBothPanels` for the authoritative two-cell edit. Restore an edited earlier base and verify both the original approach metadata and saved furnishings.
* **A56-07, 21, 46, 47**. Run `NavigationLocalMinimumTests`, `PopulationLoadTests`, `ResidentWorkdayTests` and `CommuteTests`. Hold two player capsules across both doorway lanes, edit an aisle and clear the entrance again. Nell must resume work without stepping onto a crate. Observe a restored Tuftback on either side of a wall and check that its front and rear stay clear. Log 64-actor host p95 and allocations separately from headset frame timings.
* **A56-04, 27, 28**. Run `UseVerbResolverTests`, `NpcWorkshopRigTests`, `NpcRigMemoryTests` and `NpcPlayModeTests`. Compare the rendered root, head, wrists, foot contacts and prop bounds through repeated samples, hover, Talk, Leave, sleep and waking. Verify the lamp remains supported and a long tool lies flat. On the headset, compare movement against a stationary doorway and check that bedding, hair and scarf stay aligned in both eyes.

Compare compact seeds `6401`, `2` and `4` for three roof profiles and furniture arrangements at the lodge, inn and repair workshop. Repeat the first seed after the others and compare all the blocks. Verify that neighboring houses differ, Owen’s three lantern markers face glass, and Bram can sit at a table and find a pillow in each workshop. Check the rain hoods from the street, then walk through the lodge in both directions. Look for contrasting ridge directions above the two Glassway stalls.

Run `SettlementInteriorTests` for all three sizes of seed 6401, two compact regression worlds, both integer seed limits and six reproducible random worlds. Inspect the generated floors, perimeter walls, roofs, workstations, tables and inn bedroll. Walk from each threshold to each seat and pillow. Trace both directions on every staircase and check all three blocks of jump clearance. Verify that a second traveler can pass a worker at the bench and reach the far side of the room. Check the storage crate in the inn cellar and both upstairs beds. The replay check removes a seat and closes the workshop before regenerating the seed. Bram must reopen both panels at the threshold without replacing the seat. A separate check follows him from the street to the dining seat and then to bed.

Use a fresh Survival world with seed 6401. Watch Clara from the eastern stall. Check the two sand firings, pane firing and shelf. Interrupt the kiln by using it, reload between firings and remove the shelf. Check Bram's mallet and repair at a bench, then repeat with the bench missing. Watch the stock, durability and player bag throughout. Inspect the lamp, journal, pencil and basket when a person sits, sleeps, stands or loses a table. Check near and distant poses after pooling.

Run EditMode filters `ResidentDutyTests;WorkshopTests;SettlementWalkHintsTests;FurnitureTests;LightingCycleEditModeTests;CommuteTests`. Run PlayMode filters `PlayerSeatUseRequiresClearanceAndReleasesOnRemoval;SoloSleepStopsWhenInterruptedAndReachesTheFirstDawnTick;SleepWaitsForLateGuestAndWakingPlayerAndReplaysEveryTick;GuestDoorEditIsSingleUseAndReplicatesBothPanels;LightingCyclePlayModeTests`. Repeat on a dedicated host, disconnect a sleeper and compare weather, crops, water and station progress at dawn. Interrupt one bed with water, a hit and an early wake. Rejoin during the wait.

For the Alpha 55 regressions, include EditMode `NpcReactionTests` and `VisitTests` and PlayMode `HostileWakesSleeperMidBatchWithFullWarningAndStopsRepeatSleep`. Keep a Talk panel open as Kate accepts an escort. Check her first step on the next decision and verify that the saved deadline still provides a full three minutes. Repeat with a private visit and cancel it. During a multiplayer sleep, allow a Veilpaw to approach a sleeper outside the sanctuary. Check that every peer wakes on the same elapsed tick and the attack warning lasts at least 16 normal ticks. Verify that a protected player can still sleep.

`FourDaysOfWorkAcrossSettlements` runs four dawn-to-dawn cycles in each 384 × 128 × 384 world on seeds 123, 42 and 6401. To repeat the extended soak, use the same fixture with seeds 987059828, 2051597057, 456044278, 638924432, 81065019, 1338449596, 1179280838, 74775441, 1679264085 and 1191885267. Check all 19 productive roles, the three daily handoffs, Ben's route-board stock and planks, and the population save after each day.

In clear night air view a campfire and lamps from 64 m with over 24 closer emitters. Approach and retreat with a held wick, check both eyes, cover the source and extinguish it. Check that the surface glow persists when the point light changes owner. Compare with a storm. Record 72 Hz frame stability and p95 extra host CPU on the NPC tick with 64 actors. Target 0.5 ms or less. Measure the deterministic host voxel routes on editable terrain. Use the [resident acceptance fixtures](alpha55-residents.md) for deferred paths, blocked entrances and recovery.

## Repeatable checks

Run the repository’s Unity preflight in [CLAUDE.md](../../CLAUDE.md) first. Use the pinned Unity editor, a working graphics device and a desktop OpenXR simulator. For local Windows runs, set `XR_RUNTIME_JSON` to the installed Meta XR Simulator runtime manifest in the test process. Do not change system-wide OpenXR settings. Select an isolated workspace and a separate player profile for each participant.

```sh
UNITY_EDITMODE_NOGRAPHICS=0 bash scripts/unity/run-tests.sh --platform EditMode --filter 'NpcGuideTests;NpcSimulationTests;NpcSettlementTests;CommuteTests;NpcRigMemoryTests;VisitTests;NpcDialogueTests;HabitatTests;GardenTests;AquaticLightTests;LivingWorldReviewTests' --results-name NpcCore
bash scripts/unity/run-tests.sh --platform PlayMode --filter 'NpcPlayModeTests;NpcGuestReceivesPrivateDiscoveryAndHostValidatedTrade' --results-name NpcIntegration
python -B -m unittest discover -s scripts/npc_dialogue
python -B -m unittest discover -s scripts/art/living
```

Set `BLOCKIVERSE_JOURNAL_PREVIEWS=1` in the PlayMode process to write the light and dark journal panels to `TestResults/Unity/Journal`. Run the normal full gate after iteration. Keep the assembly discovery check enabled.

| Check | What it exercises |
| --- | --- |
| [Simulation](../../Assets/Blockiverse/Tests/EditMode/Npc/NpcSimulationTests.cs) | Daylight, spawn limits, warning and retreat behavior, a bright escape route, blocked shelter, recovery, feeding across days, ownership, breeding, trades, gear, repeated talk and private conversation choices. |
| [Settlement generation](../../Assets/Blockiverse/Tests/EditMode/Npc/NpcSettlementTests.cs) | Streets in both directions at three sizes, cellar stairs, the evening meeting, quest conditions, one-time rewards, personal progression, reloading a pending birth, invalid data and rejection of unmarked saves. |
| [Guide data](../../Assets/Blockiverse/Tests/EditMode/Npc/NpcGuideTests.cs) | Ten residents, portraits, 43 illustrated entries, individual quests and 45 unique relationships. Includes offline validation of private story settings. |
| [Relationships and outings](../../Assets/Blockiverse/Tests/EditMode/Npc/VisitTests.cs) | Entitlement, joint choices, votes, disclosure, loss of eligibility, walls built while walking, all ten personal visits, five group activities, the inn doorway Iri leaving the cellar and prices for both inn services across the three relationship tiers. |
| [Habitat](../../Assets/Blockiverse/Tests/EditMode/Npc/HabitatTests.cs) and [gardens](../../Assets/Blockiverse/Tests/EditMode/Npc/GardenTests.cs) | Air and water routes, hostile encounters and underwater cultivation. |
| [Authored speech](../../Assets/Blockiverse/Tests/EditMode/Npc/NpcDialogueTests.cs) | Voice and caption integrity, game-side validation, treatment limits and individual memory. |
| [Survival walk](../../Assets/Blockiverse/Tests/PlayMode/Npc/NpcPlayModeTests.cs) | Create from Boot, meet Nell, trade while paused, locate markers, collect the reward, navigate Screens, restore Bram’s hearth, block a light, flood a wick and illuminate a naturally spawned midday cellar guardian. At the inn, check each spoken price hint and handover against the specific trade selected. In the rendered Journal, verify that **Up** and **Down** are legible and that each price separates the cost and goods with “for”. The body font lacks arrow glyphs. Targeting and pooled animation checks run alongside it. |
| [Host and guest](../../Assets/Blockiverse/Tests/PlayMode/Networking/MultiplayerSessionPlayModeTests.Npc.cs) | Separate journals, a remote trade, a guest’s held glowwick and the brightness received by that guest. Replay unlit and require damage only on the guest. |
| [Two desktop profiles](../../scripts/unity/review/check-paired-boot.py) | Distinct Boot processes must each see Nell and a private journal. Verify the shared world, mining, drop, pickup, placement, rejoin and save restoration. Use `python scripts/unity/review/check-paired-boot.py --help` for workspace arguments. |
| [Dedicated server](../../scripts/server/smoke-container.py) | Build to an empty output directory, for example with `bash scripts/unity/build-linux-server.sh Builds/LocalCheck/BlockiverseServer` on the first run. A reused destination can make the Meta postprocessor report an existing `RuntimeActionBindings.json` despite a successful build. Check the error count before staging the server. Run the local Linux server image through a save and restart. For the client check, copy the [loopback test](../../scripts/unity/review/BlockiverseDedicatedLoopbackTests.cs) into `Assets/Blockiverse/Tests/PlayMode/` in a closed, isolated copy of the project. Add `--client-project <copy>` to the smoke command. Remove that temporary fixture and its generated metadata before normal test runs. |

### Seed survey

Use the optional [sweep project](../../scripts/unity/review/sweep/Program.cs) with a local [.NET 10 SDK](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core). It compiles the same simulation, terrain and inventory sources as the game and uses the same ingredient check as EditMode. No Unity editor or provider configuration is needed. Use the first command for a short regression pass, the second for the full resource sample and the third for one seed and width. The fourth command runs the wildlife survey.

```sh
dotnet run --project scripts/unity/review/sweep -c Release
dotnet run --project scripts/unity/review/sweep -c Release -- --full
dotnet run --project scripts/unity/review/sweep -c Release -- -1233627622 128
dotnet run --project scripts/unity/review/sweep -c Release -- --wildlife
```

The survey checks required sites, every step in both directions, wild propagation stock, mineral and crafting paths, and the initial population save. [CommuteTests](../../Assets/Blockiverse/Tests/EditMode/Npc/CommuteTests.cs) exercises the timing of the same walks in Unity, including traffic from a full day of work.

The [wildlife survey](../../scripts/unity/review/sweep/Wildlife.cs) checks 80 seeds per width. One observer moves between surface, landmark, cave and pond viewpoints, facing two directions at each stop. The six passes vary daylight and rain. A uniform sky value isolates habitat selection. At each width every catalog entry must appear somewhere in the sample. The survey counts each actor once per world, checks the active budget and validates the population save after each pass. For a compact island with all three Highland specialists, use seed `852708498`.

## Offline review site

The [review script](../../scripts/art/living/README.md) uses game art and captures. Use Python with FFmpeg, Pillow, ReportLab and pypdf. The Unity review fixtures write the registry and playtest files into the project where tests ran. Copy the outputs or pass those paths when working from a separate project.

```sh
python -B scripts/field_guide.py --snapshot TestResults/Unity/FieldGuide/Registry.json --check
python -B scripts/art/generate-people-guide.py
python -B scripts/art/generate-field-reference.py
python -B scripts/art/check-field-guides.py
python -B scripts/npc_dialogue/author.py --review
python -B scripts/npc_dialogue/booth.py --ffmpeg /path/to/ffmpeg
python -B scripts/art/living/companion.py --scenarios TestResults/Unity/FieldGuide/Playtests.json --films /path/to/ffmpeg
python -B scripts/art/living/review.py --archive
```

Build the Cast reel, Field walk, [Both sides](../../scripts/npc_dialogue/README.md#film-the-two-perspectives) and the [voice comparison](../../scripts/npc_dialogue/README.md) before packaging. When reproducing the simulation pages alone, omit `--films`. In `TestResults/Unity/CharacterPilot`, open `Review.html`. Choose **Both sides** and jump to **Friendly rivals**. Check that Iri speaks first and Kate responds. Compare three takes in `Range.html` and open `Journal.html`. Follow Spring Stew to its clippings and the beds that produce them. Find both spades. Open Clara’s story, then Della’s. Play a quest response and compare its caption with the game. In `World.html` follow a promise to morning, see a visit through to completion, then vary a submerged bed and test a trapped and an untrapped Veilpaw under the same light. The encounter and garden results come from [Unity simulation runs](../../Assets/Blockiverse/Tests/EditMode/Npc/LivingWorldReviewTests.cs). For every line and the in-engine sampler, see the [dialogue workflow](../../scripts/npc_dialogue/README.md).

## Art and in-world review

Run `Blockiverse.Editor.NpcArtReview.CaptureHair` with a graphics device to write four-day strips to `TestResults/Unity/Population/Hairstyles`. From left to right, compare the four styles with the schedule in the ruleset. The focused simulation test checks two cycles for every species and the mesh test covers every detail level.

- [NpcRigArt](../../Assets/Blockiverse/Scripts/Gameplay/NpcRigArt.cs) selects a baked rig for each of the 112 appearances. Each actor uses one skinned renderer at one of three detail levels. [NpcRig](../../Assets/Blockiverse/Scripts/Gameplay/NpcRig.cs) animates joints, facial details, posture and stride from replicated state. The field equipment icons are sourced in [generate-art-assets.py](../../scripts/art/generate-art-assets.py).
- Run `Blockiverse.Editor.FieldArtReview.Capture` with a graphics device for the [full cast](../../scripts/art/living/README.md). Compare silhouette, close details, gestures, and transitions across all three distances under `TestResults/Unity/CharacterPilot`. The capture also samples the Unity rig for each appearance into `Poses/`. When working in an isolated copy, transfer the stills and pose files together.
- Run `Blockiverse.Editor.FieldArtReview.Inn` to capture Della, Mara, Owen and Bram on a shared floor at one scale in `Copper-Kettle.png`. Compare their faces in `Copper-Kettle-faces.png`. Inspect the band and ends of Mara’s waves in `mara_finch-hair.png` and the bare crown, temples and moustache in `owen_brook-hair.png`. In `mara_finch-fit.png` check the scoop, drawstring and rolled berry cuffs. Follow the cream apron under the belt from the low angle. The teal jacket and edging should stay behind it. In Walk, Work and Talk check for fingers protruding through the tray or candleplate. Open `Lineup.html#mara_finch,della_fen` and `Lineup.html#owen_brook,bram_holt` to rotate each pair together.
- For Clara check the half-up hair from behind both shoulders, the V from above and the pendant as she turns. Trace the embroidered bands in `Clara-construction.png`, check the armholes and bent elbow in `Clara-sleeves.png` and `Clara-cuffs.png`, and compare embroidery in `Clara-detail-levels.png`.
- Compare `della_fen-fit.png` and `nell_alder-fit.png` from the front, in conversation and from above. Check that the blouse bridges two distinct contours, the V stays closed at its lining, and the bag strap clears the lapel. The scarf should stay over Nell’s shoulder. Compare `clara_vale-fit.png` at the gold trim. Check the female worker looks in `caretaker-fit.png`, `artisan-fit.png` and `salvager-fit.png` for intersections at the shoulder, apron and scarf.
- Inspect `iri_calder-pack.png` from behind, from the side and from above. Both tabs should fasten to the cowl, the scrolls should emerge from their leather holders and the free cape should begin moving below the pack. Scrub Walk and Work to check clearance.
- For Kate check both ear rims in `Kate-piercings.png` and `Kate-bar.png`. The silver shaft should pass through two folds of her right ear. Both tips should be outside the rim. In `Kate-tunic.png` check that the leather spans the bust smoothly below the gold V. From above, the two body contours should stay distinct and the skin should extend behind the trim. Check strap clearance and buckle placement in `Kate-baldric.png` during guard and celebration. Trace the tattoo across the cuff and onto the finger in `Kate-serpent.png`.
- `Blockiverse.Editor.FieldArtReview.Motion` writes 240 turntable and 120 detail frames per actor. Supply `-fieldModels kate_rowan` to refresh just Kate or a comma-separated list for several actors. Combine `spin-%03d.png` then `detail-%03d.png` at 30 fps for each `<id>.mp4`.
- For a live Survival check, copy [BlockiverseFieldStudy.cs](../../scripts/unity/review/BlockiverseFieldStudy.cs) into `Assets/Blockiverse/Tests/PlayMode/` in a closed, isolated review project. Set `BLOCKIVERSE_FIELD_STUDY` to an empty absolute output directory. Run the PlayMode filter `ObserveFieldModelsInSurvival`. Compare the Glassway conversation and grazing flock with the studio stills. One Veilpaw is placed in the night yard for repeatable combat timing. Check the host log for the warning, light-driven recoil and retreat with 18 HP. Remove the temporary fixture and its metadata before normal tests.
- To review the ten residents in their settlements, set `BLOCKIVERSE_FIELD_RESIDENTS=1` for the same `ObserveFieldModelsInSurvival` run. This option starts a conversation with each resident and records eight angles, including rear views at indices 5 and 6. Check the shots for obstructions before choosing a view. Use `iri_calder-back.png` for the in-world pack view. Leave this variable unset for the pasture and night encounter run.
- Copy the chosen Survival stills to `TestResults/Unity/CharacterPilot/<id>-game.png`, place any motion clips beside them and run `python -B scripts/art/living/review.py --archive`. Open `Lineup.html` to see all ten residents at the same scale. Choose **Compare** for Della and Nell, switch either selector to Clara or Kate and inspect the front in **Outfit** and **Above**. Select **Solo** to change a hairstyle. Use **Inspector** for the full cast, including workers, animals and hostile mobs. Both offline views use the close meshes with WebGL lighting. Play and scrub each action from the captured Unity poses. For Clara test fit 0, the baked 145/200 and fit 200. When comparing with an earlier mesh, use **Above** and switch between **Before** and **Revised** without moving the camera. For Kate use **Above**, **Clasp**, **Rings**, **Bar**, **Arm** and **Hand**. Use the Unity captures to judge in-engine lighting.
- Run the editor method `Blockiverse.Editor.NpcArtReview.RenderAll` in a graphics-enabled batch session. [The preview tool](../../Assets/Blockiverse/Scripts/Editor/NpcArtReview.cs) creates 53 three-view sheets in `TestResults/Unity/Population` and 43 transparent journal images in `TestResults/Unity/Bestiary`. Review the latter and copy only the matching approved PNGs into `Assets/Blockiverse/UI/Resources/Bestiary`, keeping their import metadata.
- The ten transparent portrait illustrations were generated specifically for these original characters with OpenAI image generation. The PNGs in [People](../../Assets/Blockiverse/UI/Resources/People/) are the source assets. They are separate from the animated meshes. With ReportLab available, run `python scripts/art/generate-people-guide.py` to rebuild the print edition using these portraits, the rendered entries, the game fonts and `guide.json`.
- [BlockiversePopulationReview.cs](../../scripts/unity/review/BlockiversePopulationReview.cs) is an opt-in simulator walk. Copy it to the Assets root of an isolated review project only, set `BLOCKIVERSE_ENVIRONMENT_REVIEW=People` in the editor process and start Boot in Play Mode. It creates a disposable session for seed 6401 and pauses at Nell, her journal, Della, Clara and Kate. Stop play and remove the temporary script and its metadata when finished. Keep recordings and test saves out of the release.

### Creature survey

Check the [photo edition](../../TestResults/Unity/CharacterPilot/Creature-photos.html) and [full fieldbook](../../TestResults/Unity/CharacterPilot/Creatures.html) in separate empty folders with only one HTML file in each. Open Siftfoot, change angles, enlarge the image, then try **Model**, **Poses** and **Detail**. Verify that all 33 entries can show both photos and all three sheets without requesting sibling images. Play a call in both editions and a turn in the full one. Test links to companion pages separately from the extracted ZIP.

In a closed, isolated Unity project, copy [BlockiverseFieldStudy.cs](../../scripts/unity/review/BlockiverseFieldStudy.cs) and [BlockiverseCreatureStudy.cs](../../scripts/unity/review/BlockiverseCreatureStudy.cs) together into `Assets/Blockiverse/Tests/PlayMode/`. Set `BLOCKIVERSE_FIELD_STUDY` to a new empty absolute directory. Enable graphics and run the PlayMode filter `BlockiverseFieldStudy.ObserveCreaturesInSurvival`. Remove both temporary files and their metadata after Unity exits. Confirm that all four seed tables, 33 species records and the photographs exist. The fixture skips capture when the variable is absent.

Each sample starts from the same baseline for its world. The scout changes location and time. The host chooses the population and checks the actor budget, passable spawn cells and darkness. A second pass restores selected encounters in Boot and verifies the visible near mesh. Compare the home light in the seed table with the light at the photographed position in the species record. Use the [fieldbook workflow](../../scripts/art/living/README.md#creature-fieldbook) to publish the reviewed angles.

Run [CreaturePoseTests](../../Assets/Blockiverse/Tests/PlayMode/Npc/CreaturePoseTests.cs) separately for floor contact, movement clearance and the transition between flight and perching. In the field check Hollowbell’s three feet, Dunewheel’s roll and the warning before a Slate Rattler rush. Swim past a tall plant and check that the leaves spring back while the base stays in place.

### A day in the settlements

To reproduce the walk, stage [BlockiverseLivingWalk.cs](../../scripts/unity/review/BlockiverseLivingWalk.cs) and [BlockiverseStereoCapture.cs](../../scripts/unity/review/BlockiverseStereoCapture.cs) under `Assets/Blockiverse/Tests/PlayMode` in an isolated editor copy. Set `BLOCKIVERSE_LIVING_WALK` to an empty absolute folder and leave `BLOCKIVERSE_WALK_PROOF` unset. Run `RecordTheWickkeeperAndTheNightRoad` in PlayMode with graphics and stereo audio. Save the editor log and remove the temporary fixtures from that copy before running the regular suites. Then run the following from the source workspace with FFmpeg and libass. Rebuild the companion and archive afterwards.

```sh
python -B scripts/art/living/walk.py /path/to/capture --log /path/to/unity.log --ffmpeg /path/to/ffmpeg
```

The walkthrough uses camera cuts and an accelerated clock to travel from morning to night. The final shot stages a Veilpaw and places a Glowwick as it prepares to strike. The movement and lighting use the game simulation. The captions below the image follow the observed action, light and health every six frames. Five sound captures use the game mix, with short fades at the cuts. The separate cast reel covers spoken dialogue.

### Motion and sound

For a reproducible camera pass, copy [BlockiverseLivingWalk.cs](../../scripts/unity/review/BlockiverseLivingWalk.cs) and [BlockiverseStereoCapture.cs](../../scripts/unity/review/BlockiverseStereoCapture.cs) to the PlayMode test assembly in an isolated copy. Set `BLOCKIVERSE_LIVING_WALK` to an empty absolute output directory and run the PlayMode filter `RecordTheWickkeeperAndTheNightRoad`. Set `BLOCKIVERSE_WALK_PROOF=1` for a sparse frame sample, or leave it off for the 540-frame sequence. Remove the two temporary files and their metadata before running the normal gate.

The camera records 1280 × 720 at 30 fps. Each shot writes interleaved stereo float PCM at the rate in the log. Order the shots as camp, pasture, Kate, garden and night. The first four last three seconds each. The last lasts six seconds. The final shot places one Veilpaw in the survey yard and places a glowwick once the creature signals an attack. The host controls the response. On the reviewed run the light sequence was 4, 7, 6, then back to cover at 4. Health stayed at 18 throughout. The separate PlayMode cellar test verifies natural spawning.

### Portrait source checksums

| Asset | SHA-256 |
| --- | --- |
| ben_tanner.png | `eb03648d58e631902c9365423c670597c3c437ee349fdaa60fd68a2d86b304d1` |
| bram_holt.png | `a690d7be4d9b6b1401f613464cafc8d464ae049814b4545f1b5f8fe6dc1c5e5f` |
| clara_vale.png | `f39c8027254339f808d6c11f2ad77cf347ef0c772922bd972186df1dfa7195d2` |
| della_fen.png | `9e4b178cfd2b4ef873535ffe583dcd386706bf7837cfde8a9cbe5ed0851f74f7` |
| iri_calder.png | `1d12f73109ca7720b85d11f65a10d6bc14759b5f80730fff1ce613671c23d7f1` |
| kate_rowan.png | `6b77c9c2e9cab4fab371942ea6cf537f125d4698db27f6a93083ea376e16f811` |
| mara_finch.png | `b9e11b63390fe7bf5c534fc0abd9d768f2da5de8eaacded8fbca4f84ad8261fe` |
| nell_alder.png | `7d85fb4833ce8e3bf565ef1f72804be7465c88265e84aee95266766e1621c72d` |
| owen_brook.png | `45055b54101d329e0ba4c42c6dc0acaa1a66074dc30a6f9d18377a4e6f4d991f` |
| tess_marsh.png | `64ba6b450c559bc979d3b3289006ab57fb152cb9ae33348107cab7f1ed7460b6` |

## Local findings on 2026-12-18

Unity 6000.7.0f1 passed 2,485 EditMode and 347 PlayMode tests with graphics and the Meta XR Simulator. All ten test assemblies were discovered. The three-player sleep check covered a late arrival, an early wake and equal tick counts and weather at dawn. The workshop checks covered all 20 resident and worker roles, an interrupted glass firing across a save, a missing repair station and finite supplies. The held inventory preview now initializes the renderer before sampling pixels. The campfire flame remains visible above the collision surface of the logs.

The first development APK caught an Android phone vibration permission from App UI, then a dependency of Unity Behavior. Both packages were removed on 2026-12-20. All 2,486 EditMode tests passed with the extra permission case. An isolated build with the pinned Meta package files and local editor integrations excluded produced an ARM64 development APK. Its v2 signature, four-byte alignment and all 21 URP resources passed verification. The final permissions were `INTERNET` and `ACCESS_NETWORK_STATE`. These checks do not measure on-device performance.

The offline checks passed 95 dialogue tests, including an ephemeral HTTPS loopback with a fake provider, and 32 art tests. The generated Field Guide matched 349 entries and 141 recipes. The contextual comparison ran only in preview. No credits were used.

For Linux, use a fresh build output directory. Meta’s build hook tries to copy `RuntimeActionBindings.json` without overwriting a previous copy. Check the reported error count even if the editor exits successfully.

The dedicated server no longer carries Unity Behavior or App UI. With networking disabled, the new player mounted read-only in a local container started, saved a fresh world, stopped, reloaded the world and stopped cleanly. Check the startup logs for missing scripts, mismatched settings and native library errors on both runs. A successful save alone missed those issues during development.

## Local findings on 2026-12-16

The unavailable-host LAN test now enters its assigned port in the menu and confirms the destination. A bare address would connect to the default server if the same-port loopback test were also running. Keep the two Boot projects idle for the paired check.

### Quest feedback build

Open the [local Unity review](../../TestResults/Unity/QuestReview-20261216/After/index.html) to compare the [seven original Quest captures](../../TestResults/Unity/QuestReview-20261216/index.html) with the new geometry, water, interface and conversation panel. The follow-up views are desktop Unity captures. The [held inventory](../../TestResults/Unity/QuestReview-20261216/After/Held.html) has 229 in-engine previews. To reproduce the catalog images, run the EditMode test `RenderHeldInventoryWithUnityGraphics` with `BLOCKIVERSE_MESH_REVIEW=1` and inspect `TestResults/Unity/GroveHeld`. Seed 6401 reproduced the missing water at the settlement bank. After the repair the bank holds water on a fresh Survival start, and paired views of a fixed post show the waterline rising and falling from both sides.

The full suites passed 2,437 EditMode and 336 PlayMode tests with no skips. Changing from the Linux build to a desktop graphics check once produced a black held plank preview. The repeat matched the other editor copy byte for byte. The separate 229-item check caught a flat held window. All 229 passed after switching the pane to face-local coordinates. The interaction collider stays on the pointer layer while transparent glass renders with normal scene depth. The wildlife survey covered 80 worlds at each of three widths. Each width produced all 53 kinds across its sample. Peak simultaneous populations were 34, 34 and 36. Those counts cover the world. Each small village has two or three background workers in addition to the named residents. All 32 local art checks and 58 offline dialogue checks passed. Two independent desktop profiles passed the host and guest test and restored their shared save. The Linux server saved and restored its world, then a separate guest retained Nell’s private relationship change across a forced disconnect and rejoin.

The installed side-by-side Voice Pilot matched the signed ARM64 build. Startup, entitlement and the authenticated USB status check passed. The simulator exercised automatic follow-up listening and ten resident voices with scripted answers. No live calls were spent during this pass. Use the [paired walkthrough](paired-quest-walkthrough.md) for real controller movement, visibility in both eyes, field sounds, end-to-end voice latency and frame timing.

### Animals and hostile mobs

The [creature fieldbook](../../TestResults/Unity/CharacterPilot/Creatures.html) covers all 21 animals and 12 hostile species. The four fresh Survival worlds (6401, 6402, 6403 and 6538) produced 7,318 creature spawns across 6,738 independent visits. All 2,673 hostile spawns were at light 0–4. These are targeted habitat checks. The scout revisits locations at different hours, so the counts do not measure typical encounter frequency.

The Unity review includes 66 in-world photographs, 99 studio sheets and 33 motion clips. The edge check covered all 11,880 frames. The [validation folder](../../TestResults/Unity/LivingWorldValidation/CreatureChecks/README.md) holds the seed tables and test results. Quest 3 and 3S frame timing still needs hardware.

### Private speech and facial animation

For shared headset checks, use the [paired walkthrough](paired-quest-walkthrough.md). Follow the [owner test route](private-voice-pilot.md) for the simulator rehearsal, ledger checks and headset install. The single synthetic Nell exchange went through Unity, the pinned relay, cloud speech recognition, structured dialogue and Realtime voice. The approved 5.65-second response began positional playback 7.98 seconds after release in that single test. This used three of the original four upstream calls. The owner subsequently approved a fresh four-call headset batch. Check the local ledger for the current balance.

On December 16, the separate **Blockiverse Voice Pilot** launched on Quest 3 alongside Alpha 42. The installed digest matched the local APK. The USB connection to the pinned relay returned a ready response, Meta verified entitlement, and the policy service reported a live response. These checks left the microphone permission prompt and spoken exchanges for the wearer.

Before the unpaused visit change, the simulator used local speech with scripted proposals. They covered Nell on a repeat visit, all ten resident profiles and separate notes, mouth movement on each active mesh while the journal paused the world, and fallback when the allowance was exhausted or the certificate fingerprint was wrong.

That earlier desktop run passed 2,420 EditMode and 332 PlayMode tests without skips. The two simulator shortcuts passed separately. The cast rehearsal played all ten residents with no provider requests. All 55 offline dialogue tests, 31 art and fieldbook tests and 25 Unity review tests passed. The ordinary and USB pilot Android builds passed signature and content checks with 869 resident recordings and 62 field sounds each. Only the pilot build requests the microphone. See the [local results and response timings](../../TestResults/Unity/NpcVoicePilot/README.md).

The [interactive review](../../TestResults/Unity/CharacterPilot/Faces.html) and [portrait sheets](../../TestResults/Unity/CharacterPilot/Face-review.pdf) show 19 named appearances and six villager faces in each of ten jobs. The [cast reel](../../TestResults/Unity/CharacterPilot/Resident-Lip-Sync.mp4) uses synthetic local readings. The [smile comparison](../../TestResults/Unity/CharacterPilot/Mouth-widths.mp4) uses the same recorded lines and speech timing on the original and current game meshes. Check Nell from the front and in three-quarter view, then Iri, Ben and Tess. The [village rotations](../../TestResults/Unity/CharacterPilot/Villager-turns.mp4) show each cut uncovered and with both types of work hat. See the [capture instructions](../../scripts/art/living/README.md#face-and-speech-review) to repeat the comparison. All 869 offline recordings have verified timing tracks. The original audio matched sample for sample before packing 306,501 ten-millisecond mouth cues in 368,899 bytes. No user speech or generated live transcript is part of the reel.

The [four smile changes](../../TestResults/Unity/CharacterPilot/Smile-changes.png) apply at all three levels of detail. Option B narrows Nell’s mouth by 14% and Iri’s and Ben’s by 10%. Tess keeps her smile width and tilt with about a third less enamel visible. Check [looks 2, 3 and 6](../../TestResults/Unity/CharacterPilot/Village-men.png) for upper lids that end at the eye corners, a natural lip color and distinct jawlines. Look 2 has a crooked grin, [look 3](../../TestResults/Unity/CharacterPilot/Look-03.png) a shorter, tapered jaw and fuller cheeks, and look 6 a broader chin. In the [paired 3D review](../../TestResults/Unity/CharacterPilot/Village-faces.html), turn the heads together under side light and check both eye corners at an angle. Compare the [six village cuts](../../TestResults/Unity/CharacterPilot/Villager-lineup.png) with their [fitted baker caps](../../TestResults/Unity/CharacterPilot/Baker-lineup.png). In [Survival](../../TestResults/Unity/CharacterPilot/Village-worksites.pdf), all 60 appearances loaded their matching mesh and shader at the worksite. A separate check found no hair crossing the clothing in 82,800 pose samples. This covered 460 frames of idle, walking, work, warning and rest animations for each outfit at each detail level. All 112 baked rigs matched a fresh rebuild byte for byte.

### Living World expansion

- The original 19 model tests passed, including checks for the inn staff’s silhouettes, grip on the tray and candleplate, and clearance between Mara’s jacket, apron and belt. Across 436 sampled frames per detail level, the apron cleared the outer belt, jacket and piping during Idle, Walk, Talk, Work and Celebrate. Rebuilding the 112 rig files in memory reproduced every saved byte. The Survival capture at seed 6401 checked all ten residents again after the fitting pass.
- On Unity 6000.7.0f1 the complete desktop run passed all 2,410 EditMode and 329 PlayMode tests across ten assemblies, with no skips. A separate host and guest joined from Boot, rejoined and verified the saved world. The Linux container passed the restart test and accepted a simulated desktop player over both same-port and translated loopback connections.
- Both Android builds passed the package, permission and signature checks. Their Unity resource paths and clip lengths covered 869 voice lines and 62 field sounds. The game audio payload was identical in the two builds. The private development build adds the microphone path and encrypted memory store. The later synthetic pilot check is recorded above. On-device permissions and sustained 72 Hz testing on Quest 3 and 3S remain open.
- The **Both sides** film has 45 chapters and 13,436 frames. The first 51 seconds include the entire cast. The player stops in the silence after the second recording of each chapter. In the browser, **Watch pair** stopped on Clara and **Replay** returned to Della.
- The ten residents each answered Talk in the Survival capture at seed 6401. Check the inn and both landings when a wall, a bench or the water could obstruct the view. The full inspector contains 53 types and 112 appearances. All 112 GLBs had valid tracks for a total of 572 animations. Those files are a close-up review of mutually exclusive appearances. Unity loads the appropriate detail mesh for each visible actor.
- The 869 locally synthesized English recordings total 51 minutes and 1 second. There are 862 distinct captions. Seven lines shared by Clara and Della have separate performances. The cast has individual dialogue for trading, errands, agreements and group invitations. A performance pass covered 191 delighted, hurt and firm reactions. The offline recognizer matched 807 recordings to their captions after normalization. The other 62 passed listening checks tied to the file digests. The optional listening exercise in `Range.html` uses 30 separate takes of the same words. Listen there for emotional differences and compare them with a quest or conversation in `Voices.html`.
- Every one of the 45 resident pairs has two first-person accounts. In PlayMode at the Copper Kettle, both Mara and Owen answered questions about Nell and Ben. The test checked the speaker, actual audio clip and unchanged progress. In the browser, **Play both sides** advanced from Della to Clara, and the Journal linked back to the selected pair.
- Starting with empty Survival inventory, the sweep found sources for all 134 recipes in 13,951 generated worlds across the three widths. Each world also had the settlement stops, all three bidirectional roads and wild stock for cultivation. The test follows tool, station, fuel and ingredient requirements. It checks for a path to each resource. It does not model how many blocks an individual player uses up.
- Across 155,580 population checks in 240 worlds, all 53 actor types appeared at each width. The busiest sample had 51 actors. The survey caught flocks and schools that never left the population when a pond or flight path crossed a settlement. Only livestock and ongoing care now persist away from all players.
- In [AquaticLightTests](../../Assets/Blockiverse/Tests/EditMode/Npc/AquaticLightTests.cs), the player harvested wild beds at seed 6401. The test ran 12 trials with different offsets in the growth cycle, using the game clock and changing world light. All 18 underwater species regrew within eight game days in each trial.
- A separate schedule survey ran seven starting conditions per seed at widths 128, 192 and 256 across 256 seeds. All 5,376 evening trials reached the garden conversation. All 5,376 other commutes brought Clara, Ben, Iri or Owen to their destination. The in-world recording shows the evening meeting on seed 6401.
- An Editor memory check sampled 336 meshes, verified the poses after releasing CPU mesh copies and measured a 36,434,512 byte reduction in aggregate mesh memory. That total covers every appearance and detail level together. A running world loads a subset. Only the player releases these copies during ordinary play.
- A desktop fixture simulated 160 host steps with 64 actors. At light level 15 the number of light samples fell from 83,975 to 47,766 after limiting repeated searches by trapped creatures. The median step took 0.533 ms and the 95th percentile took 0.987 ms. With the same population at level 2 the median was 0.367 ms and the 95th percentile was 0.792 ms. The fixture uses a fixed light field. It does not measure rendering, thermal behavior, or frame time on a headset.
- The private relay tests use a loopback HTTPS endpoint, test certificates and simulated provider replies. The simulated exchange returned 90 connection selections. Unity resolved all 90 to the matching game recordings and left the Journal unchanged. Unity also passed both sets of 20 buffered audio checks. The first replayed bundled audio. The second used [new scripted sentences](../../scripts/npc_dialogue/cast_scenes.py) performed in memory by the same PC cast. All 20 checked transcripts matched the wording, including both readings for each resident. The local render and recognition stages together took a median of 1.42 seconds per sentence on this PC. The first sentence was slowest at 3.73 seconds. These figures exclude the simulated online stages and the initial model load. Open **Voice match** in the offline listening test for paired samples. The live pilot, provider voice comparison and headset measurements remain outstanding.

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

Unity reported four persistent allocations at editor shutdown after both the earlier and revised Android builds. The warning did not appear in the rendering captures, EditMode or PlayMode runs. [Later Linux traces](quest-performance-review.md#focused-editor-allocation-checks) identified a Netcode build allocation. Confirm the Android owner with native stacks during the next local build. Physical Quest rendering, frame time and memory still need device validation.

### Earlier palette models

With Clara’s forest-green dress and half-up portrait, all 24 focused EditMode cases and four NPC PlayMode cases passed. Rig reuse now exercises all four hair variants for Clara, Della and Kate at each of three detail levels. The 126 meshes together used 380,192 triangles and 9,220,768 bytes in the editor. These totals cover all appearances and distances, including variants that cannot appear together.

After adding hairstyle rotation, the focused simulation run passed 22 tests. The expanded geometry test passed for all 126 combinations of appearance and detail level. Together they used 373,680 triangles and 9,041,088 mesh bytes in the editor. The earlier measurements below cover the original 99 combinations.

The full Unity suites passed all 2,231 EditMode and 262 PlayMode cases with no skips. Two desktop Boot profiles passed the shared world and save restoration checks. The Linux server build passed a save and restart in a container with networking disabled. In a separate password-protected loopback session, a guest walked to Nell, earned one point of trust, disconnected and returned under a new connection ID. Nell remembered the guest. The server reported zero connected players after exit.

The optional private story branch compiled in a separate editor copy and passed both guide checks. Six relay tests passed offline. No live conversation service was contacted.

The ARM64 Quest development APK passed Unity’s shader and package checks. Android SDK Build Tools 36.0.0 verified the APK v2 signature and four-byte alignment. The manifest requests only `INTERNET` and `ACCESS_NETWORK_STATE`. No physical headset was connected for this run.

A separate deterministic terrain sample covered 207 seeds. Each produced traversable roads and a meeting between Clara and Della during the evening window. The maintained tests include representative seeds.

The editor generated all 99 combinations of kind, worker appearance and detail level. Every successive level reduced the triangle count. Across the full set the geometry contained 270,488 triangles. Using [a current-thread allocation recorder](https://docs.unity.com/en-us/engine/6000.0/script-reference/unity/profiling/profilerrecorderoptions/collectonlyoncurrentthread), pooling the temporary lists and supplying one joint weight per vertex reduced the generation count from 8,479 to 3,959 managed allocations. Summed Unity mesh size fell from 10,667,416 to 6,567,880 bytes. These are editor measurements over all variants, including ones never visible together.

## Physical Quest checks still needed

Before travel, try both Touch controllers on Nell, her Talk questions, More,
a confirmation, Back and Leave. Check that the same dot remains visible at
the selected point as a resident moves across the ray. Hold one Trigger during
a refresh. Confirm that only an unchanged choice can activate on release.
Walk away during an unanswered choice. Verify the visit closes, the relationship
is unchanged and the next world press uses the correct hand.

1. On Quest 3 and 3S, start seed 6401 from a fresh profile. Approach Glassway from both routes. Record frame time, allocations, memory and temperature during the first arrival and after a sustained loop. Confirm 72 Hz under a crowded market, multiple nearby threats and a remote player. Inspect both eyes for floor contact, LOD changes, held-light brightness and legible silhouettes.
2. Use seated and standing poses. Repeat with single-controller left and right setups. Read and scroll the longest biography and the connections page in both themes. Check the first and last options, task return directions and placement of a lamp under the gold marker. Recenter and resume after sleep.
3. Check call direction and warning timing on the headset speakers. Confirm that turning **World** down to zero silences creatures, weather and UI sounds while retaining music and dialogue. Test a submerged wick, a lumen lamp, a wall, sunrise and a blocked escape. Light must never cause health loss.
4. Host a shared world, reconnect from a second headset and compare journal privacy, guard wear, partner access and pet ownership. Confirm that someone else cannot claim a reserved animal or trade using another player’s inventory.
5. Check the offline and unavailable-account cases. Every romance option requires a live entitled adult in solo play. Verify the friendly and neutral choices without affecting any reward. For the separately provisioned [USB pilot](private-voice-pilot.md), confirm the invite, adult entitlement, opt-in and system microphone permission before sending a question. Check lip timing, interruption, speaker distance and the correct memory page. Reopen the app to verify encrypted recall even if the call budget is spent. Use the settings page to edit and forget the fictional note and confirm progression is unchanged.
