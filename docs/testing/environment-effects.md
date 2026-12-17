# Environment, water and movement checks

This is a desktop pass through the game. It covers the Quest configuration in
the Unity editor, the Meta XR Simulator, the audio mixer, and the gameplay
systems in the generated Boot scene. It makes no claim about physical devices.
For the adjacent inventory, UI, platform and build work see
[Quest modernization](quest-modernization.md).

## Falling liquids and fire

The [Studio replay](grove-art-review.md#compare-tool-surfaces-and-capture-stereo-sound)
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

Use an isolated, bootstrapped checkout with the [local simulator and Operator](meta-xr-simulator-and-mcp.md).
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
| Teleport and water entry | [FocusCycle and WaterArrival](quest-modernization.md#system-menus-and-focus) supplement the six routes. A held ray finds a safe surface. Verify dry contacts with normal and reduced particle counts, one splash on deep entry and no unrequested dive. Hold B and A to descend and return, checking bubbles, sound and view against eye immersion. | These controller runs have their own counts. The surface check uses a static pool and passive sinking off. The replay simulates system interruptions. Physical interruptions and comfort remain unmeasured. |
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

[Saving a rainy world at dusk](quest-modernization.md#returning-to-a-saved-world)
uses a separate controller route. Its 34 checks are counted separately
from the 1,230 above. Confirm the silence on Title, compare the journal's
clock to the saved ticks, and listen to the rain after Continue. The
[tool comparison](quest-modernization.md#tool-visibility-at-dusk) uses the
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

For source provenance and offline processing see the [asset manifest](../audio/audio-asset-manifest.md).
The [audio rules](../rulesets/voxel_audio_vfx_ruleset.md) and
[environment rules](../rulesets/voxel_world_environment_effects.md) own
runtime behavior. Generated captures and negative-test copies are local only.
