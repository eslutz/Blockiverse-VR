# Streamed worlds on Quest

## Changes for Alpha testers

**Start a new world if the game reports an earlier layout.** Survival Terrain
saves created before Alpha 52 can place buildings and residents on different
ground. Keep your original save. Use a new slot for solo play. On a LAN, choose
**New World** to confirm a separate hosted save or **Cancel** to stop. Server
operators should point [world.dir](../server/configuration.md) at a new directory.
There is no conversion. A save already rewritten in Alpha 52 can look current
even if it began on the old terrain. If towns or terrain look wrong, keep that
save and start fresh.

- Guests keep their journal and pets when tracking drops. Beds crossing a
  terrain boundary keep both halves and player-placed leaves stay put for late
  joiners.
- Hosts and guests see a loading screen while distant terrain builds. Wait
  for loading to finish before moving. Both players should stay connected.
- Partly used Spark Flares resume burning on load. Fluid simulation drops work
  for areas left behind. Snow, lightning, waterfalls and nearby light sources
  follow the loaded terrain.
- Each Touch controller can point, use and take. Check that the dot on each
  hand follows the same target as its Trigger. Weather, danger, distance and
  blocked sight can interrupt a visit.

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
[save rules](../rulesets/voxel_save_versioning_schema.md#alpha-52-world-compatibility)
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

## Desktop measurements on December 21

The full Unity gate passed 2,791 EditMode and 355 PlayMode tests with
graphics enabled. All project test assemblies ran and no tests were skipped.
On the Linux player, 18 checks passed. Eight older Survival saves stopped
before listening, with their contents unchanged. Seven compatible saves
retained their widths and seeds. The three new worlds covered Survival with
a generated seed and with seed 6401 (both 384 blocks wide), and Flat Builder
(256 blocks wide).

The Boot client rejected an incorrect password, joined the Linux server,
spoke with Nell and reconnected after an operator kick. The private journal
retained the meeting and appreciation. The test supplies synthetic movement
with XRI gravity suppressed for the scripted walk.

In a separate Mono check, the game streamer processed the two routes below
in four-block steps. At the default view it released and reloaded the first
frontier column on all six round trips. After each return the loaded column
count settled at 273 on the Reedwater route and 277 on the snow route.
This checks generated terrain and streaming events. Collision, frame time
and the view from the headset still need the wearer route.

With the same seed 6401 and a 384-block core, the stock renderer spent
13.21 seconds setting up host graphics and 13.11 seconds on the joining
client. Switching to the existing incremental mesh builder reduced that
synchronous work to 0.71 and 0.70 seconds respectively. Total synchronous
fresh host setup fell from 15.38 to 2.83 seconds. These were single
instrumented editor runs. The rest of the meshes still have to finish
before play begins. Verify the host and guest both stay connected, pressing
Menu cannot skip loading and stopping the session returns to the title.

For a longer wet route, run the compiled voxel and fluid simulation under
Unity's Mono runtime. Use the same water arrangement as the EditMode test.
Visit 64 columns once for warm-up, then six new 64-column strips out and back
with a release after every column. Run as host and guest separately. The
table compares 832 visits per role. Time is the median for the 12 measured
laps. Heap change uses managed memory after collection on the last lap
compared with the warm-up. It includes runtime noise.

| Build and role | Active cells after final unload | Median per 64 columns | Managed heap change |
| --- | ---: | ---: | ---: |
| Alpha 52 host | 7,168 | 31.72 ms | +383,712 B |
| Candidate host | 0 | 15.15 ms | +4,712 B |
| Alpha 52 guest | 7,168 | 22.80 ms | +337,952 B |
| Candidate guest | 0 | 15.54 ms | +13,672 B |

On the candidate, every lap ended with zero loaded columns, active cells
and cached flow levels. The host peaked at 16 active cells, the guest at
zero. This simulation excludes rendering, network traffic and Quest hardware.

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
