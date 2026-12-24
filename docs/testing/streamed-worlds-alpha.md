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
