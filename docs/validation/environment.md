# Environment, water and streaming

## Running world and roof

Run `EnvironmentFeedbackPlayModeTests`, `BlockiverseWeatherVolumeEditModeTests` and `WeatherExposureEditModeTests`. The Alpha 56 failure was a lost clip when an open panel took input. The world lifetime controls the loops. Opening Pack, Craft, Journal, Talk or the wrist should retain the source identity, clip and live drops. Leaving the world must release them. Verify bounded resource counts through retries.

The weather volume reuses the sky-column index. The highest precipitation surface is separate from opaque height. In the paired-column test put drops over an open cell and under a glass or solid roof, then edit the roof and move the listener. Check that the indoor floor stays dry and exterior rain remains visible from either side. Capture moving splash contacts independently of the falling streak.

## Light and surface sampling

Run the lighting fixtures, including the off-axis lamp and the covered particle checks, plus the NPC model and garden tests. Outdoors, compare the same body and receiver at noon, dusk and midnight. Enter a lamp-lit room, then leave. Check both tracked hands, held items, non-emissive pigment and intentionally luminous features. Verify remote and local fallback hands and the account-backed avatar independently. Measure draw cost on each provider. Monitor light-source counts and the two bounded particle arrays during transitions.

Run `python scripts/art/check-surface-sampling.py` from the repository root. It sweeps rows of the actual 32-pixel plank and foliage source tiles across all five sets. The first value is peak adjacent-sample change at a one-eighth texel step. The second is total variation per row divided by the original tile width. These are source-mask comparisons without the GPU's coverage scaling or shadow-map projection. A flat control must stay constant. The two-texel minimum applies to cutout casters. Both foreground and background use the same cutoff. Avoid the coarser floor that removed gaps in three source masks. Check the eight-texel gutter on original and enlarged packs. Regenerate the importer settings with `python scripts/art/generate-art-assets.py --refresh-sampling`.

For actual Unity eye offsets set `BLOCKIVERSE_WATER_PREVIEWS=1` and run the graphics-enabled `WaterRenderingPlayModeTests`. The saved projections and `Surface.csv` under `TestResults/Unity/Water` compare 12 frames per eye for fixed sun and pose, moving sun, and moving view. Compare the wood, foliage and log control separately. A blank patch cannot validate stability. Keep the paired submerged checkerboard descent. Compare against the same angle on the shore with the water removed. The seabed receives terrain shadows at a fixed position, independent of the surface waves.

In the headset record centered and off-axis views of the same terrain, icon lines against text and unhighlighted bed and door edges against a wall. Keep resolution, refresh and MSAA fixed. Pair disabled and active foveation runs and record the applied level. Record CPU, GPU, allocations, thermal state, frame misses, both eye projections and whether the wearer noticed instability. Synthetic captures alone cannot settle perception.

## Spatial sound

`WallMufflesSpatialLoopsAndShotsAndReopeningRestoresTheOriginalMix` uses a loop and one shot at the same range. Insert and remove a solid collider while each plays. Check gain, low-pass cutoff, dry gain restoration and query budget. Sound must remain spatial. Repeat with a moving listener, a door, a window, and a changed slider. Reuse the same source on a clear path to test reset. Verify UI and music stay unfiltered and captions remain legible. Include real speech and footsteps at camp. Test danger cues during weather in the separate encounter walkthrough.

## Falling liquids and fire

The [Studio replay](art-and-audio.md#compare-tool-surfaces-and-capture-stereo-sound)
adds synchronized Unity stereo recordings to the prior silent Workshop views.
The full `Workshop72` reports contain the following regression coverage.

- **Open and sheltered landings** use the real flow service for freshwater,
  brine and Emberflow. Check all four sides, block one with a wall and remove
  the supply before the next flow tick. A six-column curtain covers fourteen
  edges including the two ends. Its interior stays clear. A separate dry
  floor test covers a ledge, open air, lost support, near-eye suppression and
  the absence of rings and whitewater on stone.
- **Sound and particles** use one wash per liquid group. Check two independent
  fades, anchored playback, three rotating pop takes, coincident spark bursts,
  the Weather slider, Reduced Particles, immersion, pause, disable and the
  return to the quieter molten shore. The local maximum per kind is 128
  droplets, 32 foam patches, 24 surface rings and 96 sparks, independent of
  the number of falls. Newly emitted sparks clear half a metre around the eyes.
- **Fire** includes a moving grip, near-eye suppression, recovery, transfer to
  the waterproof lamp, wet and dry states, placed lights, a raised campfire
  plume and coexistence with breath. The hand flame rises vertically even as
  its socket rotates. The reduced setting keeps the primary flame visible.
- **Stereo replay** in `Workshop66` and `Workshop67` uses the Boot scene and
  both controller roles. In the right-hand replay, the two falls survive
  reduced particles, stop on pause and resume together. Removing each
  source leaves no fed impact at the first 0.2 s check. Each loop stops by
  0.6 s and removing the second exposes the still-pool bed. The earlier
  recorder let file-writing speed determine fade length. Fixed-rate recording
  now advances fades on the mixer capture clock.
- **Immersion** in two extended Boot replays (`Workshop73` and `Workshop74`) moves the simulated
  eyes below the brine surface while both columns remain fed. The underwater
  loop takes over and both impact loops and spray stop. No pop fires during
  the next 33 frames. Surfacing restores both washes and the spray before
  the pause, restart and source removal checks. In `Workshop74`, the
  offscreen log identifies submersion on frame 664, continued suppression
  on frame 714 and the return of both impact sounds on frame 715.

The stage tests run at 30 fps. `Workshop69` records two isolated fire sources,
a moving light, three falling fluids, a wall-backed double fall and a mixed
start/stop scene. In the two staged hot takes the nearest decoded peak for
all 22 pop events was within 20 ms of the paired spark frame. A full-frame
decode also checks that the isolated mixed scene starts and ends in silence.
Rebuild and verify the original audio with
`python scripts/audio/generate-cascades.py --check` using NumPy, then
`python scripts/audio/validate-audio-assets.py`. Headset speaker balance,
perceived direction and the mobile rendering budget remain release checks.

## How the replays work

Use an isolated, bootstrapped checkout with the [local simulator and Operator](automated-testing.md).
Keep the local Pipeline package and the Operator layer out of player builds.
All review tooling lives under [scripts/unity/review](../../scripts/unity/review).
Copy just `BlockiverseEnvironmentReview.cs` into the isolated project's `Assets`
directory while its editor is closed. It is guarded by `UNITY_EDITOR` and a
process-local opt-in. Do not add it to the game's Assets or a shipping prefab.

The recorder selects a private player profile before Boot initializes the
game. It skips the two first-run help screens, enters **Title â†’ New World**,
sets the seed, checks the requested game mode and waits until spawn and
collision are ready. It drives the real menu actions. A small number of
fixtures use direct game methods to freeze time, change weather, put test
blocks into the world, place the rig, or reproduce a lightning strike.
Movement on the material lanes, submersion by ducking, and the swim passes
use simulated XR input. No runtime console or network listener is added to
the game by this fixture.

| Run | Seed and mode | What it exercises |
| --- | --- | --- |
| `AfterExtra` | 101652131, Creative | Break and restore nine materials, Classic Sounds on and back off, all eight nights, freshwater and brine in rain. |
| `AfterMix` | 101652131, Survival | Title, surface, night, underground and back to title, two mutes, natural end of track, full silence interval, distance falloff. |
| `AfterStorm` | 101652131, Survival | Strike two columns together, listen for both claps, mute and pause the tails, repeat with Reduced Flash. |
| `AfterDunes` | 40, Survival | Hot weather, dusk and dawn ramps, cave entry and exit in rain, a second material lane. |
| `AfterPace` | 101652131, Survival | Repeating two-block material strips, slow walking and restarts, continuous stick pressure changes, two sprints, bob on and off. |
| `After` | 101652131, Survival | Wetlands, storms, shelter, snow, heat sources, swimming, wading, walking and sprinting, cooling lava, cold breath, survival feedback and teardown. |

### Reproduce

1. Start a **new editor process** for each row. Use a new recording path
   for each run. Archive a previous `TestResults/Unity/Environment<run>` if
   present. Do not switch profiles in a running editor. Use one Operator
   client at a time. The example uses PowerShell from the repository root
   and an already prepared isolated project. Set `$proxy` to the full path
   of Meta's registered `meta-xr-operator-mcp-proxy.exe` on your machine.
   The simulator manifest and example proxy paths are version-specific.
2. Set the run name and open the isolated Boot scene. The local CLI commands
   below use the editor already installed for the project. Accept licensing
   terms directly through Unity when required by a new installation.

```powershell
$project = (Resolve-Path .tmp/Q).Path
$proxy = Join-Path $env:APPDATA 'metavr/tools/meta-xr-operator/meta-xr-operator-standalone-public-v207.0.1/windows/meta-xr-operator-mcp-proxy.exe'
if (!(Test-Path -LiteralPath $proxy -PathType Leaf)) { throw "Set proxy to the registered executable's installed path." }
$run = 'AfterMix'
$log = Join-Path $project "TestResults/Unity/Review-$run.log"
$boot = Join-Path $project 'Assets/Blockiverse/Scenes/Boot.unity'
$priorRuntime = $env:XR_RUNTIME_JSON
$priorReview = $env:BLOCKIVERSE_ENVIRONMENT_REVIEW
$env:XR_RUNTIME_JSON = 'C:/Program Files/MetaXRSimulator/v207.1/meta_openxr_simulator.json'
$env:BLOCKIVERSE_ENVIRONMENT_REVIEW = $run
unity pipeline editors
unity editors running
unity open $project --until-ready --timeout 200 --args "-logFile $log -openfile $boot"
unity command --project-path $project scene open Assets/Blockiverse/Scenes/Boot.unity
unity command --project-path $project --timeout 90 editor.playmode start
```

3. Wait for the title screen and the matching `[Environment review] Recorder`
   line in that fresh log. Run the replay with Python 3.10+ and no other XR
   client. The tool verifies the recorder token, named runtime, single port,
   focused session and application before starting a world. It pins every
   call to that desktop port via the [Meta proxy](https://developers.meta.com/vr/documentation/unity/meta-xr-operator/).
   A failed or ambiguous button press stops the run.

```powershell
python scripts/unity/review/replay-environment.py $project $run --editor-log $log --proxy $proxy
unity command --project-path $project --timeout 90 editor.playmode stop
unity close $project --timeout 110
$env:BLOCKIVERSE_ENVIRONMENT_REVIEW = $priorReview
$env:XR_RUNTIME_JSON = $priorRuntime
```

4. After all six runs, run the validator. The optional HTML report is local
   and includes clips, screenshots and timing graphs. It can pair historical
   `EnvironmentBefore`, `EnvironmentBeforeDunes` and `EnvironmentBeforeStorm` recordings if present.
   It works without them. Keep the WAV, TSV, images, logs and report out of
   source control. Remove the copied recorder and its generated meta file
   from the isolated checkout before any packaging step.

```powershell
python scripts/unity/review/check-environment.py "$project/TestResults/Unity" --report TestResults/Unity/QuestAudit/Environment
python scripts/audio/validate-audio-assets.py
python scripts/audio/validate-generated-audio.py
```

## What changed and how to check it

The baseline replays used the same seeds, terrain lanes and game entry. They
showed what was already working. The original turf-to-stone lane selected
42 correct clips in 42 contacts. It was the Dunes lane that
failed all 45 contacts. The rain loop already muted when its category was
zero. Walking under the test roof left the emitter at 294 drops/s and
reduced the recorded RMS by less than 1%. Fire and swimming already had
sources. The nearby torch was silent, rain stayed active under water, and
camera motion reached 59.4 mm in the sprint. These observations guided the
changes. They do not identify every possible cause of the reported hum.

The six recorded routes passed **1,230 of 1,230 checks** on December 13.
This count includes one waveform comparison per observed footfall and four
paired thunder recordings. Timing changes can affect the number of steps.
Each effect below has a completed desktop check. The final column tracks
deferred work and the limits of each measurement. No physical run is in progress.

The stage numbers below refer to `After` unless a different run is named.
The [command plan](../../scripts/unity/review/environment-plan.json) fixes
the order. The [checker](../../scripts/unity/review/check-environment.py)
and [gait checks](../../scripts/unity/review/environment_gait.py) contain the exact thresholds. Each row lists what passed on desktop and
what that evidence leaves open.

| Effect | Improved and validated on desktop | Remaining gap |
| --- | --- | --- |
| Rain and shelter | 14â€“19 and 81. Drizzle ramps into heavy rain and a storm. The falling streak has its own mask. Sampled impacts use the original splash art. Glass, leaves, a roof and a cave clear precipitation. Roof and glass filter the mix at 1,450 and 3,200 Hz. Stepping outside restores the bed. | A volume around the player approximates local rain. Only a subset of drops collide. Occlusion through individual gaps and mobile overdraw remain visual checks. |
| Water surface | Creative 15â€“20. The recorder captured a nearby rain ring in each pool. The reduced setting and dry tail clear them. Fluid wall masks update across a horizontal and vertical chunk boundary. | Ring height samples the surface wave when emitted. Refraction and stereo depth at grazing angles remain unmeasured. |
| Fog, cloud and cave | 12â€“13, 16â€“19 and Dunes 10â€“13. Blend cloud, mist and distance fog, attenuate outdoor fog and wind below ground, restore them at the opening. EditMode adds a cave mouth, multiple ceilings and water overhead. | Surface exposure uses a voxel column and four short side probes. Complex cave echoes are outside its scope. |
| Lightning and thunder | 19â€“24 and Storm 3â€“12. A single strike gives one delayed clap. Two simultaneous strikes share one visual pulse. Reduced Flash removes the bolt and flash while both sounds still play. PlayMode covers multiple pending claps, cancellation, pause during decay and a change of weather before the sound arrives. | A controlled strike proves feedback following the event. It does not estimate strike frequency across seeds. Flash comfort remains unmeasured. |
| Snow and wind | 24â€“32, 84â€“89 and Dunes 8â€“9. Light snow changes to a wind-driven blizzard. Check lateral and downward travel, particle limits, reduced density, loop handoff, true mute, pause, resume, then clear. Dry gusts use Ambience. Snow uses one Weather wind source. | These captures predate the dedicated dry breeze. In new runs, expect `wind_loop` at native speed during dry gusts and `snow_wind_loop` during snowfall. Mixing on small speakers and visible flake count at device resolution remain open. |
| Fire and light | 34â€“39 and 65â€“72. Hot embers, smoke and a torch follow the nearest eligible sources. At stage 65, 40 closer lamps take all 24 real-time light slots. The campfire outside that budget retains smoke, flame and sound alongside the torch. Both coexist with rain. Independently mute, pause, resume and remove them. Check particle and voice teardown. Compare incremental solid, plant and fluid mesh data after 16 edits with fresh full bakes. | One source per heat type supplies local effects. One light can cast a shadow. A 1,024-emitter PlayMode scene reuses the same 24 lights as the viewer crosses the room. Replacing a nearby molten block with a lamp keeps its shadow and updates colour and intensity. Shadow cost and noise floor need device profiling. |
| Emberflow and cooling | 56â€“57 and 73â€“80. The shore loop gives way to immersion sound. Contact deals damage without a water entry splash. Exposed molten rock steams in rain. Roof and Reduced Particles suppress steam. A real fluid tick cools two sources to basalt, gives one short hiss and puff, then leaves the rain running. | Local effects are bounded and clustered. No multi-client visual synchrony claim. |
| Heat and cold | Dunes 2â€“4, 41 and 84â€“89. Dry daytime air at or above 30 Â°C shows dust. Cold air at or below 2 Â°C produces intermittent breath with or without snow. Freezing nights silence insects. One exhale emits four pairs of translucent wisps in world space. Check that the emission rate and live snow count both reach zero before the clear-air capture. Lower particle load clears near-eye cues while preserving wind. | Device comfort of near-eye particles remains open. No forced camera shake or heat distortion. |
| Sky, wildlife and music | 3â€“12, Dunes 5â€“7, Creative 6â€“14 and Mix 0â€“14. Check intermediate dawn and dusk star values, phase direction, brightness, habitat gain, menu and cave music, mutes, switch fade and one natural gap. | One music interval samples the schedule. Pure tests bound the entire random range. The night recording is reused with temperature, habitat, filtering and level changes. |
| Swimming and bubbles | 45â€“59, 93â€“101. Check wade, eye dip with support, entry, stillness, strokes, underwater filtering, surface strokes, shallows, submersion during rain, view and audio restarts, pause, reduced bubbles, brine, Emberflow and exit. Wading has no entry splash. A real entry splashes once. Check restored ambient mix and zero bubbles on exit. | The fixture moves the simulated head and uses controller input. It does not measure physical swimming ergonomics or a real headset's waterline stability. |
| Teleport and water entry | [FocusCycle and WaterArrival](automated-testing.md#system-menus-and-focus) supplement the six routes. A held ray finds a safe surface. Verify dry contacts with normal and reduced particle counts, one splash on deep entry and no unrequested dive. Hold B and A to descend and return, checking bubbles, sound and view against eye immersion. | These controller runs have their own counts. The surface check uses a static pool and passive sinking off. The replay simulates system interruptions. Physical interruptions and comfort remain unmeasured. |
| Gait and surface | 45, 60â€“63 and Dunes 15, plus the Pace lane. Compare every contact with the independent surface sequence. Stop and restart, change pace, switch to Smooth and back. Supplemental tests cover partial support, turn-only movement, teleports and received peer poses. | Remote footsteps infer motion from accepted poses. No physical network or speaker timing result. |
| Survival and controls | 102â€“113 and Creative 3â€“5. Consume a berry, filled flask and bandage. The empty flask stays in slot 7 even with slot 0 free. Check inventory deltas and audio, injury, death, respawn and return to title. Break and undo nine materials in both sound modes. Reopen Boot with the saved settings in PlayMode. | Desktop settings persistence is covered. A platform process restart and real-world listening remain outside this pass. |

### Overlapping lightning strikes

The Storm route places two strikes about 14 m and 42 m from the player in
the same frame. In four takes, the near clap began after 0.421â€“0.428 s
and the distant one after 1.241â€“1.247 s. Before the change the distant
clap replaced the near one. Three pairs also triggered two visual pulses.
The fourth had Reduced Flash enabled. The baseline passed 30 of 41 checks.

The new route passed all 41. Two playback sources retain independent gains.
The [waveform check](../../scripts/unity/review/environment_thunder.py) compares
the actual listener samples from 1.44 to 1.94 seconds against both master
recordings. It fits the gains at mixer block boundaries. Together the two
sources must explain at least 96% of the measured energy and add four
percentage points over the better single-source fit. All four new takes
passed. All four baseline takes failed that check. The full tails in stages
3 and 11 decay to silence. Muting and pausing in the other two takes leave
no thunder on resume. A third simultaneous clap can replace the oldest one.

### Which view owns an effect

Start through Boot and **New World**, then tag an outdoor spectator camera
as Main Camera while the player enters a cave. Shelter, music and lighting
must follow the player across the threshold. Disabling the tracked view
under water must clear the underwater presentation. The spectator must
keep its original background and clear flags until the tracked view returns.
The camera tests run in PlayMode alongside the mirror and lightning checks.

### Music and sound distance

The Mix replay reached the cave track through the menu, surface and night
contexts. At stage 9 the next cave track started **127.555 seconds** after
the first idle poll. Polling runs four times a second. A one-second sample
20 seconds into the gap was digital silence. The Music slider and Mute All
also produced silence, and raising them restored playback.

Stage 12 measured each sound at one metre, at 80% of its intended radius
and a quarter metre beyond it. The middle column compares root mean square
levels with the same sound at one metre. A zero in the last column means
the recorded samples were silent. These are software mix levels, independent
of any speaker or microphone.

| Sound | Radius | Level at 80% of radius | Level beyond radius |
| --- | ---: | ---: | ---: |
| Block break | 12 m | 21.8% | 0 |
| Opening a container | 8 m | 22.9% | 0 |
| Footstep | 8 m | 23.4% | 0 |
| Campfire | 10 m | 22.2% | 0 |
| Torch | 4 m | 26.7% | 0 |

### Footsteps in the recorded mix

Across the longer surface lanes, wading and the pace tests, all **238**
contacts used the expected surface bank and matched the audio in the
listener recording. The minimum waveform similarity was **0.974** and
the median was **0.989**. The run exercised all 44 clips in 11 banks.
The 1,892 intentionally wrong combinations of clip and name in the
offline control all fell below 0.92. The reported motion and timing
measurements are from the desktop simulation.

### Pace replay results

On the two-block strips, all **130** recorded contacts matched the supporting
surface or its cover on the same frame. The replay alternates turf, stone,
gravel, snow, planks, leafmoss and granite. Footstep-only stages were quiet
after stopping. The maximum measured motion with bob on was **18 mm**.

| Pass | Contacts | Mixer attacks paired with camera lows | Median absolute offset | Maximum |
| --- | ---: | ---: | ---: | ---: |
| Three slow walks at 0.41 m/s | 25 | 25 | 27 ms | 28 ms |
| Seven continuous speed segments between 0.41 and 1.8 m/s | 38 | 38 | 40 ms | 69 ms |
| Walk, sprint, walk, sprint, walk | 28 | 28 | 27 ms | 41 ms |
| Bob on, then off, then on, then off while moving | 7, 9, 8, 15 | 7, 0, 8, 0 | 41 ms and 40.5 ms with bob on | 69 ms |

The sprint run included 17 contacts at 3.96 m/s. One contact on the
separate 39-step main walk ended before the next camera low. It was
checked for material and onset. The other 38 contacts on that walk
had a median offset of 28 ms and a maximum offset of 82 ms. All 24 steps in the
two Smooth segments were audible with 0 mm of camera bob. The separate
Dunes route checks earth, sand, glass, ore, charred wood, snow blocks and
leaf litter.

A surface sample must also have a valid floor. The first
`SurfaceStepsRequireALiveEnabledRigAndSupportingGround` run heard five
footsteps for deep water, midair, a disabled listener, a resumed listener
on turf and a destroyed world. The result after the correction was
**0, 0, 0, 1, 0**. A separate Boot test disables the contact listener
before the teleport callback. The fallback previously played a generic
step and now stays quiet. An active dry landing still plays one surface
sound. A deep-water landing leaves the splash to the swimming system.

The timing values describe this recording. Operator response times vary.
A previous 39-block fixture allowed a delayed release to take the player
past the last block into a pool. The validator caught both the splash and
the unexpected sustained audio. The pace fixture now uses 76 blocks. The
second sprint has time to finish before the stick's safety release. Replays
must still show two complete transitions into and out of sprint.

### Contact and world changes

The tracked eyes determine head contact. Foot contact uses the centre of
the collision capsule 10 cm above its base, and ground contact samples
10 cm below the base. This works when the player crouches, uses a seated
height, stands tall or leans over an adjacent block. A rig with only head
tracking still uses the previous height estimate until its controller is
available. The test positions a campfire under a player who jumps clear,
then places thorns at eye level with fire in the adjacent column. Only
contact with the thorns should hurt. These are point probes. They do not
simulate contact with individual arms or the full volume of the body.

A source and flow of Emberflow touching the same player count once per
damage interval. New lives and restored worlds clear the old scan, damage
and drinking cooldowns. Switching a world clock unsubscribes the previous
clock, so only ticks from the current world can reduce hunger. The
`SurvivalVitalsFeedbackEditModeTests` fixture checks each case.

### World changes and reconnects

Weather rolls and the two independent random sequences now belong to the
loaded world. The first melt check waits 100 ticks. A reload with the same
seed repeats the first lightning choice, even if the previous world had
seen several strikes. A stale column or an authority bound to a different
world cannot melt or scorch its replacement.

The generated network prefab includes the lightning relay. The host sends
strikes only to admitted guests. A guest waits for a completed terrain
snapshot, discards positions outside it and binds the new message dispatcher
on each visit. The local host and client test
`GuestsReceiveEachHostLightningStrikeOnceIncludingAfterReconnect` sends a
valid and an invalid position on both visits. Only the valid one reaches the
guest's feedback event, once each time. The in-game recordings establish
the separate flash, thunder and Reduced Flash behavior. Network latency,
perceived synchrony between headsets and device performance are still open.

The sun, sky and simulation share a clock. Before the fix, one 1,200-second
day at fixed 72, 90 and 120 Hz drifted from the saved ticks by approximately
0.80, 1.10 and 2.48 seconds respectively. In the corrected tests the phase
after one day is within 0.000001 of its start and the restored phase is
within one simulation tick. Clock corrections discard a partial tick. A new
world resets Creative's time override and speed. When a guest joins during
terrain generation, the latest host weather and time take effect together
once the world is ready. Disconnecting discards the pending values.

The first-person hands sample light separately at their own tracked anchors.
The light driver blends samples using elapsed time. Covering one hand must
leave the other unchanged. Test at 72, 90 and 120 Hz. Disable the driver
mid-transition and check that each original material property block returns.
Change worlds while in a dark cave and check that both hands recover outdoors.
`HandLightFollowsItsOwnAnchorRestoresPropertyBlocksAndLeavesTheOldCave`
covers the transition in PlayMode. The ray and input rig checks also remove
one controller and reconnect it. The surviving hand keeps its own ray,
and reacquiring the missing one does not redirect the player to another rig.

[Saving a rainy world at dusk](automated-testing.md#returning-to-a-saved-world)
uses a separate controller route. Its 34 checks are counted separately
from the 1,230 above. Confirm the silence on Title, compare the journal's
clock to the saved ticks, and listen to the rain after Continue. The
[tool comparison](automated-testing.md#tool-visibility-at-dusk) uses the
same pose at the edge of daylight.

### Quieting a detached rig

`LosingTheWorldClearsTheViewAndMusicUntilRebound` removes the active
world while a second one contains water. The first rig must clear its
underwater presentation and stop music. Resetting weather or advancing
the second world's clock must not start rain or drain the original
player's hunger. See `ReloadingWeatherEffectsCannotAdoptAnotherLoadedWorld`
and `LosingTheWorldDetachesItsClockUntilExplicitlyRebound`.

In `DisabledWorldFeedbackStaysQuietUntilItsOwnRigResumes` disable audio,
particles and haptics in the Boot scene. Trigger a world event and check
for zero sound, dust and pulses. Re-enable the listeners and repeat to
catch duplicate subscriptions. The desktop check observes haptic
requests. It cannot measure what a controller motor feels like.

### Environmental sound replacements

The earlier desktop recordings document the previous mix. For a new pass, keep
**Ambience** at its default of 30% and leave **Weather** and **Effects**
audible. Listen through a full 32-second night loop and a 28-second dry gust.
Switch to snow and then shelter. Check for a brief crossfade and listen for
any repeating whistle or click. Mute Weather to isolate the breeze outside snow.
Compare drizzle with a downpour and check that distant thunder is audible over it.

Cross the waterline while swimming. The same three takes rotate on either
side, with a 1,250 Hz low-pass filter only while the head is submerged.
Stand by Emberflow, then enter it. The 22-second bubbling bed should move
from the quieter shore source to the immersion mix. Check the small flame
beside a campfire, scooping water, landing, and four steps each on leaves,
soil, gravel and shallow water. Break glass and ore, then place leaves and gravel.

Use fresh recordings for waveform comparisons. The old thunder and footstep
references have changed. `EnvironmentAudioRigPlayModeTests` checks the actual
Boot clip bindings, loop lengths, streaming, pitch and stroke rotation.

### Related automated checks

- `BlockiverseGaitCycleEditModeTests`, `BlockiverseGlideBobControllerEditModeTests`,
  `BlockiverseMaterialAudioEditModeTests` and `RemoteFootstepTrackerEditModeTests`
  cover the shared stride, offsets, capsule support, bank selection and remote filtering.
- `EnvironmentDynamicsEditModeTests`, `CreativeWorldSwitchStateEditModeTests` and
  `MultiplayerChunkAuthoritySnapshotSerializationEditModeTests` cover world
  replacement, clock ownership, pending snapshots and disconnects.
- `WeatherExposureEditModeTests`, `BlockiverseWeatherVolumeEditModeTests`,
  `ChunkLightingInvalidationEditModeTests`, `LightingCycleEditModeTests` and
  `SkyGradientSolverEditModeTests` exercise geometry, light, weather and masks.
- `BlockiverseMusicEditModeTests`, `BlockiverseAudioCuePlayerEditModeTests`,
  `EnvironmentFeedbackPlayModeTests`, `ThunderDelayPlayModeTests`,
  `LightningBoltPlayModeTests`, `WaterRenderingPlayModeTests` and
  `FieldJournalPlayModeTests` cover state, mix changes and teardown.
- `BlockiverseWadeDepthEditModeTests`, `BlockiverseSwimPlayModeTests` and
  `BlockiverseWaterPhysicsPlayModeTests` cover solid shelf support, deeper
  adjacent cells, swimming transitions and collision.

For source provenance and offline processing see the [asset manifest](../content/audio/audio-asset-manifest.md).
The [audio rules](../game-design/rulesets/voxel_audio_vfx_ruleset.md) and
[environment rules](../game-design/rulesets/voxel_world_environment_effects.md) own
runtime behavior. Generated captures and negative-test copies are local only.

## Repeatable desktop checks

Run the [Unity gate](README.md). The comparison starts at Alpha 48
(`3ca5da05`) and includes Alpha 51 (`caa5974b`) and Alpha 52 (`7ce5c267`).
Use disposable profiles and worlds only.

| Save written by | Survival Terrain, widths 192 / 256 / 384 / 512 | Flat Builder, width 192 |
| --- | --- | --- |
| Alpha 48 | Refuse all four | Open |
| Alpha 51 | Refuse all four | Open |
| Alpha 52 | Open all four | Open |

On December 21, each historical checkout created and reopened its five
fixtures. All 15 loads on the candidate matched this table. Hash every file
before and after loading and check the file list. The comparison found no
changes. On open, regenerate the map and apply the save. Check the bedroll,
Glowwick, three Embercoal and, on Survival Terrain, Nell. Also test an active
population with a missing or mismatched fingerprint. See the
[save rules](../game-design/rulesets/voxel_save_versioning_schema.md#alpha-52-world-compatibility)
for the limits of detection.

1. In LAN PlayMode, refuse a disposable old host world, confirm a replacement,
   then save and restart. The original must be unchanged. At 128 profiles, stop
   tracking a connected guest and introduce another player. Reconnect and check
   both the journal and pet ownership.
2. With two guests, place and remove a bed across each edge. Unload and revisit
   the area, then join late. Replace a generated leaf with a persistent copy and
   wait past natural decay. Check both the existing and new guests.
3. Run `RepeatedWetTripsRetainOnlyTheLoadedWindow` with the other frontier seam
   tests. In the failing case a single 64-column trip left 1,024 queued cells.
   Three corrected trips each peaked at 16 and ended at zero. Compare the
   reported elapsed time and managed heap change with the first pass. These are
   editor measurements for a whole trip. Measure frame time and retained memory
   separately on Quest.
4. Build a Linux server and development client with identical full versions.
   Run [the container checks](../../scripts/server/smoke-container.py) for boot,
   restart and the loopback guest. Verify the ordinary APK with
   [the resident build checker](../../scripts/unity/review/check_resident_builds.py).

## Wearer route after publication

Record the installed **signed Alpha** version, headset model, refresh rate and
draw distance. Keep results separate from editor, server and private pilot runs.
Use a fresh Survival Terrain world, seed **6401**, with a unique name. The core
spans 0 through 383 on both horizontal axes. Use the same path each lap.

Spawn is at X 192, Z 192. Wickkeeper Camp is at 180, 216 and Reedwater
Landing is at 362, 194. These coordinates are for the new 384-block map.
For the unload checks travel solo, since another player's view can keep
the starting column loaded. The default view covers ten chunks and retains
two extra chunks. Both routes below move 14 chunks along X.

| Route | Cross X | Bank just outside the core (X, Z) | Turn back at (X, Z) |
| --- | --- | --- | --- |
| Reedwater | 383 to 384 | Dry turf at 385, 191 | Meadow at 609, 182 |
| Snow | 0 to −1 | Snow at −1, 246 | Snow at −233, 241 |

1. Cross the boundary, travel to the far bank, then return. Check for gaps,
   collision, lighting and a visible edge at 160 m. Check both sides of the map.
2. Follow the same wet route out and back three times.
   Compare the first lap with later laps at the same landmarks. Record frame
   times, dropped frames and app memory after settling. Check water levels,
   spray and sound on return. Check snow and lightning when weather allows.
3. Put a lamp across a diagonal corner and compare its light on return. Save
   beside a partly used Spark Flare outside the core. Resume without moving
   and wait for the remaining fuel to expire.
4. Point at a resident's shoulder, a wall, a dropped item and a menu with each
   controller. Aim at two different targets, then alternate hands. Lose and
   regain tracking and release teleport. Verify that each dot matches the
   action on that hand. Open either wrist and the turn-stick fallback. Check
   that the status band never intercepts the ray. Open Pack and the Journal.
5. Start a visit, step away and block sight. Check early interruptions in a
   storm and near a threat. Record cases you could not trigger as untested.
   Repeat bed placement and guest reconnect with a second player when available.

## Alpha 56 streaming comparison (A56-01, A56-59)

Use the same device, build type, seed 6401, settings, weather and starting
clock phase on both revisions. Keep 72 Hz and the same render resolution,
foveation and view distance. Collect three runs per revision, separating
60 seconds stationary at spawn, 60 seconds walking uphill from camp with
water to the left, a stationary recovery and the return trip. Compare cold
and repeat crossings on the Reedwater route above. Record device temperature
and clock throttling before and after each run.

Use Unity Profiler Timeline with deep profiling off. Split worker
`Blockiverse.Frontier.Generate` from main-thread `Blockiverse.Frontier.Demand`,
`Adopt` and `Release`. Inside adoption, compare `Lighting`, `Presentation`
and `Simulation`. Check deferred `Blockiverse.Lighting.SelectEmitters`
separately. Split `Blockiverse.ChunkMeshBuilder.Build` from
`Blockiverse.VoxelWorldRenderer.Upload` and `Cook`. Do not sum nested samples.
Record CPU and GPU frame times separately (median, p95, p99 and maximum),
frames above 13.89 ms, dropped frames, GC allocations, resident memory and
time for mesh and collider backlogs to drain. Note any late ground or
collision around the viewer. Compare headset metrics without a profiler
attached as a control.

The initial main-thread slice is 3 ms shared by column publication and
retirement, mesh generation with upload, and collision cooking. One operation
may finish past the slice. Record its cost before changing the slice or
splitting a unit. Spawn collision is synchronous and must be checked separately.
This slice is a scheduling parameter. The headset target remains 72 Hz.

### Compare review receipts

For the isolated synthetic route, pass the JSON receipts from
`scripts/unity/quest-review-route.ps1 Read` in corresponding pair order.
Use one build per group. Run from the project root with Python 3.10 or newer.

```sh
python -B scripts/unity/compare-quest-review-routes.py \
  --baseline before1.json before2.json before3.json \
  --candidate after1.json after2.json after3.json > comparison.json
python -B scripts/unity/test_quest_review_routes.py
```

For timing review add `--require-matched`. It requires at least three
chronological pairs, each with one run of each build, at 72 Hz without
stage profiling. Phase, weather or thermal mismatches invalidate this
comparison. Eligibility for comparison says nothing about achieved FPS.
A suspended startup records the last known XR signals and the pause count.
Do not resume a partial run as a fresh measurement.

Add `--csv` for flat rows. JSON includes the run identifiers, build GUIDs
and receipt hashes. The comparison rejects reused runs, incomplete legs,
route geometry changes and different display settings. Review each
stage's weather, clock and thermal caveats before drawing conclusions.
For attribution, enable `-ProfileStages` on both builds in a separate
set of runs. The comparison rejects mixed profiling modes and reports
unavailable markers per segment. A new marker can have a candidate
measurement without a baseline or delta. Do not sum nested CPU samples.
Each reported percentile is the median of the corresponding per-run
percentiles available for that build. Delta is the median of paired
candidate minus baseline differences. Missing counters remain blank and
the pair count shows coverage. The synthetic camera path cannot establish
controller response, local collision or player comfort.

### Desktop column benchmark

Run the existing .NET 10 sweep with `--frontier` to measure synchronous
per-column costs for generation, adoption with edit replay, sky profiling,
emitter indexing and release. It follows the centreline of the Quest
route's frontier transect on seed 6401, columns 24 through 38 in row 11.
The core is empty. Every third column has a saved Glowwick, verified
after each adoption. Each pass unloads all 15 columns so the next pass
exercises the same work in reverse. Two warmup passes precede 16 measured
passes. JSON contains per-stage elapsed milliseconds and managed bytes
allocated on the calling thread, with 240 observations per stage.

```sh
dotnet run --project scripts/unity/review/sweep -c Release -- --frontier
```

For before and after measurements, use the same sweep source for both
variants. Build once per checkout with
`dotnet build scripts/unity/review/sweep -c Release -p:Game=/absolute/checkout/Assets/Blockiverse --artifacts-path /distinct/output`.
Run each resulting `bin/Sweep/release/Sweep.dll` with `dotnet` and
`--frontier`, sequentially, alternating the order. Keep JIT settings
identical. Report medians of the per-run percentiles. This excludes
worker scheduling, the surrounding view radius, simulation callbacks,
rendering, collider cooking and XR. Use paired Quest receipts for actual
frame-time and queue behavior.

On December 24, three sequential pairs compared Alpha 56 (`554f11a3`)
and the P1 changes using the fresh Survival terrain revision. Both ran
under .NET 10.0.16 Release with `DOTNET_TieredCompilation=0` while a
separate PlayMode validation was active. Each run recovered all 80
expected lamps and released every column and emitter bucket. Values
below are milliseconds per column, median of three run percentiles.

| Stage | Alpha 56 p50 / p95 / p99 | P1 p50 / p95 / p99 |
|---|---|---|
| Generate | 0.8034 / 1.1113 / 1.2148 | 0.8354 / 1.1454 / 1.2278 |
| Adopt and replay | 0.0007 / 0.0051 / 0.0096 | 0.0007 / 0.0076 / 0.0103 |
| Skylight | 0.1744 / 0.1995 / 0.2590 | 0.1747 / 0.1969 / 0.2123 |
| Emitter index | 0.4229 / 0.4760 / 0.5817 | 0.0640 / 0.0996 / 0.1041 |
| Release | 0.0004 / 0.0010 / 0.0033 | 0.0003 / 0.0008 / 0.0011 |

Emitter indexing improved in each pair. Generation p95 varied in both
directions across the pairs. Adoption p95 rose by a few microseconds.
These measurements cannot establish whether the uphill stutter improved.

## Shoreline and water visibility (A56-02, A56-66)

Run `WaterRenderingPlayModeTests.FixedLightShorelineKeepsTheGravelPathDistinctFromWaterAndTurf`
in the graphics-enabled Editor. A camera 1.65 m above a gravel path
looks 25 degrees down toward level freshwater and an unlit grass bank.
At noon, dusk and midnight, each eye projects the same three world points
and averages 9 by 9 pixels per point. The regression checks reject a
nearly black path (image luma below 8 out of 255), vanishing boundaries
(RGB distance below 3), or a night path as bright as 80% of noon.
These image checks catch gross regressions. They do not establish comfort
or device luminance. Set `BLOCKIVERSE_WATER_PREVIEWS=1` for six PNGs and
`Shore.csv` under `TestResults/Unity/Water`. Without a graphics device
only the environmental state checks run.

Run `WaterRenderingPlayModeTests.FixedLightDescentUsesTheSameMediumOnBothSidesOfTheWaterline`
in a graphics-enabled Editor with `BLOCKIVERSE_WATER_PREVIEWS=1` to capture
synthetic parallel views 64 mm apart. The 48 PNGs under
`TestResults/Unity/Water` cover three fixed clock phases, both water
families, four eye heights and two eye positions. `Optics.csv` records
the central four tiles' mean image luma and the difference between turf
and stone in green minus blue, both in 8-bit image units. After writing
the captures the test requires greater near-bed contrast than the surface
and above-water views in both eyes at each phase. Inspect the captures
too. The same test runs the medium assertions without writing
images when previews are off.

At fixed noon, dusk and midnight, compare the same shore path, shaded bank,
lamp-lit doorway and enclosed unlit space. Repeat in clear and overcast
weather at the same moon phase. Confirm the path and shore remain distinct
and lamps stand out. Check both eyes independently and together.

For freshwater and brine, track one bed tile from above, at the waterline,
halfway down and one metre away. Record per-eye visibility and contrast at
the same angle, keeping daylight fixed through each descent. A closer tile
should get clearer. Look for a pop on crossing and for seams at shallows,
steep banks, overhangs and mixed water. Compare GPU timings for the same
route before and after the optical change. A model test cannot establish
headset legibility, stereo comfort or sustained frame rate.

### Column and water contact checks

Run `FrontierStreamerEditModeTests` and `FrontierSeamEditModeTests`. The
controlled task scheduler can complete a retired job last. The renderer test
limits each pump to one upload and one cook and observes
`VoxelWorldRenderer.ChunkRevisions` for the ground, trunk and canopy across
two columns. Generation changes after retirement. A zero visual revision
indicates an unpublished layer. Matching solid and visual revisions mean
its solid collision has caught up. Check the same ordering on the uphill
route as the supporting column leaves and re-enters view. Keep the paired
Quest timing run separate.

Run `FluidFlowServiceEditModeTests`, `WaterRenderingEditModeTests` and
`FluidLedgeEditModeTests` together. On a bank beside stacked permanent
sources, mining opens a one-square-metre side until the next fluid step.
Freshwater feeds a level-seven cell and brine feeds level five. The internal
side should disappear. A sealed cavity stays dry and an open vertical drop
still pours straight down. Compare the same cells on a restored peer.

At a trail crossing on seed 6401, inspect from both sides of the waterline.
Where water reaches the underside of a deck the common rim holds still as
the open edge dips. Above an actual pier or soil the solid occupies that
space. Between fresh and briny water check equal surfaces, a height step
and a submerged view. Only the exposed step should have vertical triangles.
Both liquids retain their own color, flow cadence and gameplay identity.

## Reading the evidence

The replay checks the ordered command plan, including restarts and changes
within a continuous input sequence. It samples settled values and transitions.
An audio cue by itself only says that code requested playback. The recorder
also observes the active sources, gain, filter, position, current track, and
a mono downmix of the actual game listener. No microphone is used. Samples
are converted to signed 16-bit PCM without normalization. Zero means digital
silence at that resolution. The recordings are deliberately short except
for the gait lanes, gain measurements and one uninterrupted music gap.

For gait, the test records the supporting block and cover independently of
the runtime bank selector. It reads the mixer sample cursor at each contact.
The first 1 ms window reaching 2% of the highest window energy in the next
240 ms marks the attack. The [gait checker](../../scripts/unity/review/environment_gait.py) compares it with the nearest measured
low of the moving camera offset. A stop can leave a half-stride with no low.
It checks pair counts, individual attack times, medians by pace, and the
overall maximum. Smooth Glide must stay level even while steps play.

The same contact must pass a second check on the actual PCM. Resample
up to 105 ms of the expected source attack and compare its waveform with
the game mix at mixer block boundaries in the next 90 ms. Require cosine
similarity of 0.92 or better. This tolerates the gain and conversion that
Unity applies to the recording. The comparison applies to isolated lanes
in the updated build. Older footage uses earlier source masters.

Run the following command without Unity.

```powershell
python -m unittest discover -s scripts/unity/review -p 'test_environment_*.py'
```

The control tests compare all 44 variants with each other at reduced gain
and with a buffer of delay. They also reject silence, late or missing audio,
short recordings, unknown clips and invalid markers. Thunder controls pass
an overlapping pair and reject either isolated clap, a faint remnant, a
reversed signal, a truncated recording and silence.

A change in movement mode can split an attack across WAV files. The
recorder switches buffers before writing the previous file. The checker
uses the next recording only if its sample rate and buffer size agree,
the elapsed mixer time between the two contact markers accounts for
exactly the recorded sample count, and the next marker is valid. It
stops before the next contact. A one-sample gap or overlap is rejected.

The buffer and display path after the mixer remain unmeasured. See
[Unity's buffer documentation](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/AudioSettings.GetDSPBufferSize.html),
[Meta audio guidance](https://developers.meta.com/vr/design/audio/) and
[locomotion guidance](https://developers.meta.com/vr/design/locomotion-best-practices/).

Particle counts include the entire simulation volume. A separate view count
projects the particle centres into the camera frustum. This includes particles
that terrain might occlude. Short flashes, quench bursts, breath and rain
rings use a Unity frame captured during the effect. The other views use the
composited left eye. Rendering costs, stereo clarity and physical comfort
cannot be inferred from the editor's playback rate.
