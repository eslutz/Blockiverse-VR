# Diagnostics

Tools for finding out why something is slow or looks different. None of them is a release gate. The required tests stay
in `scripts/unity`.

| Tool | What it answers | Needs |
| --- | --- | --- |
| `quest-measure.sh` | Runs the review route or probe once on an unattended headset and collects the receipt and runtime log | Headset, owner approval for each run |
| `quest_delivery.py` | Compare application intervals with headset frame delivery and performance levels | Completed timing or profiled runs |
| `quest_gpu_legs.py` | GPU time and stale frames for each leg of a route | Files from `quest-measure.sh` |
| `quest_probe.py` | GPU time for each view and look of a probe | Files from `quest-measure.sh --mode probe` |
| `measure-build.sh` | Route and fixed views of one build, with every table below | As `quest-measure.sh` |
| `quest_compare_legs.py` | Late frames and frame rate of several route runs side by side | Files from `quest-measure.sh` |
| `quest_stage_frames.py` | Slowest interval, largest player loop and app CPU samples by leg, plus the work on intervals above 1.5 refresh periods | A stages or scenarios CSV and its matching JSON when available |
| `unity_allocations.py` | Separate temporary allocation lifetime warnings and persistent allocation notices, with line numbers | Editor or game logs |
| `Sweep --profile` | Check the planned swim path and measure a day of camp activity without starting Unity | Completed Review scenario JSON and the .NET SDK |
| `quest-pictures.sh` | What the review app shows on the headset while a probe runs | Headset, a probe that is not used for timing |
| `quest_name_pictures.py` | Which view and look each of those pictures shows | The probe log and the pictures |
| `build-review.sh` | Builds the review app from the current commit and prints its identity | Unity, a clean tree |
| `full-gate.sh` | All required tests with graphics on, then the simulator suites | Unity, Meta XR Simulator |
| `apk-identity.sh` | Package, version, permissions, signer and hash of an APK | Android tools of the pinned editor |
| `compare-images.ps1` | Which pictures differ between two folders, and by how much | PowerShell 7 |
| `nunit_summary.py` | Counts and failure messages from a Unity test result | Nothing |

Unity code lives in `Assets/Blockiverse/Diagnostics`, because Unity only compiles code under `Assets`:

- `Editor/VisibilityCensus.cs` counts the terrain drawn at the route's fixed views in seed 6401, and how much of it a
  sight line can reach. It takes about a minute and needs no headset:

  ```sh
  "$UNITY_EDITOR" -batchmode -nographics -quit -projectPath . \
    -executeMethod Blockiverse.Editor.Diagnostics.VisibilityCensus.Run -logFile census.log
  cat TestResults/Diagnostics/visibility-census.txt
  ```

- `Editor/PlanCensus.cs` is run the same way (`PlanCensus.Run`, report in `plan-census.txt`). It times the crop growth
  check in two worlds and counts the terrain drawn along the route's slow walk back. The times are the Editor's, so use
  them only as proportions. `-returnsOnly` skips the crops.

- `ReviewRoute/BlockiverseReviewRoute.Probe.cs` holds a fixed view on the headset and removes one part of the picture at
  a time. It is part of the review route, so it exists only in the Editor and in builds made with `--review`, and it
  starts only when asked for at launch. Some looks are wrong pictures on purpose. Nobody should wear the headset.
  The views `far` and `return` compare ways to draw distant land: two blocks as one from 288, 240 or 192 blocks, or never.
  `fixed-size` keeps the headset from lowering the resolution by itself, and `everything` against `everything-fixed`
  shows whether it does so under a heavy load. `--coarse <chunks>` and `--resolution fixed` change either setting for a
  whole run of any mode, without another build. The receipt records both.

- `ReviewRoute/BlockiverseReviewRoute.Scenarios.cs` measures what the standard route leaves out: night, rain, a storm over
  new terrain, a blizzard, turning at the heaviest view, digging, swimming and an open pack. Start it with
  `--mode scenarios`. `--seed <number>` runs any mode in another world. The standard route stays as it was, so its runs
  remain comparable. `EveryScenarioRunsInTheConditionsItNames` plays all of it on the desktop first.

## Investigating an isolated stall offline

Run `python scripts/diagnostics/quest_stage_frames.py <label>.frames.csv underwater`. Keep the receipt of the
same name beside it. Each leg starts at sample zero. The interval, PlayerLoop and frame timing counters can peak on
different samples. Compare the reported offsets and neighboring rows before connecting a wait to a stall.
An interval exceeding 200 ms counts as one late row even if the headset repeated the image for many refreshes.

New profiled review runs include elapsed seconds, eye position, immersion (−1 if no view), fluid family (−1 when
dry) and live bubble count. Each leg also saves the Unity loop steps on its longest PlayerLoop sample as
`slowestLoop`. The tool prints steps of at least 0.1 ms after checking the sample against the CSV. The marker
list depends on the player. A missing marker is unmeasured. Durations are inclusive and can overlap a job wait
or another marker. Never sum these to calculate lost time. Use the standard route for performance acceptance.

### Examine frame delivery offline

```sh
python -B scripts/diagnostics/test_review_evidence.py
python -B scripts/diagnostics/quest_delivery.py <folder> <label> > legs.csv
python -B scripts/diagnostics/quest_delivery.py --windows <folder> <label> > windows.csv
python -B scripts/diagnostics/quest_stage_frames.py <folder>/<label>.frames.csv underwater
```

Use the timing run for acceptance and a separate instrumented run for attribution. Check build, seed,
presence mode, power source, performance levels and starting temperature before comparing runs.
Apply the [72 Hz standards](../../docs/validation/README.md#quest-72-hz-performance-standards).
For an integrated capture without graphics tracing, `quest-measure.sh` automatically writes
`<label>.performance.md` after device cleanup. Set `QUEST_PYTHON` to a Python 3 executable if
`python` is unavailable. Launcher exit 7 means investigate, incomplete evidence or scoring error.
To rescore saved runs offline use
`python -B scripts/diagnostics/quest_review.py <receipt.json> --integrated --gate`.
Add `--json` for machine output or `--stutter isolated|reproducible|none` for worn observations.
The offline gate exits 0 for good or monitor, 1 for investigate or incomplete, 2 on invalid input.
Omit `--integrated` for individual diagnostic routes. Never use a trace for acceptance.
The delivery CSV appPass field covers only good application timing and ground, falling back to
strict timing for older receipts. The full verdict requires adjusted timing. Report empty ground,
XR drops and runtime stale frames separately. An empty counter means unavailable. A single hitch can
reuse the same image for many refreshes.

Each headset row covers approximately the preceding second. New builds report the warm-up delay between
the leg announcement and measurement. Older runs have an approximate origin and use summed intervals
when elapsed time is absent. Exclude startup and gaps using the logged timestamps. Keep the first eligible
second in the totals and show it separately. The runtime can report a reuse streak and an FPS dip in a
later window. Peak counters in the same window do not establish that the events share a frame or cause.
The `levels` column lists CPU/GPU level pairs. `thermalEnd` belongs to the whole leg.

Stage runs also report per-frame GC allocations in bytes, applied viewport scale, draw calls, batches,
SetPass calls and triangles where available. Inspect the relevant Unity Profiler and Frame Debugger
samples at matched scale before changing materials, shadows or batching. Compare short CPU bursts in
crop growth, frontier fluid registration, NPC view synchronization, voice and snapshot publication
independently. Their parent markers overlap them.

Keep three different measurements separate at the 72 Hz target.

- `strictOverBudgetPct` (formerly `latePct`) uses the full-precision JSON `overBudget`
  count above 1000/72 ms. This retains the original `appPass` threshold. It can
  classify a nominal 13.88891 ms display tick as over budget even at full cadence.
- `multiPeriodPct` counts application intervals longer than 1.5 periods. The
  estimated extra periods use the nearest whole number of periods per interval,
  with ties rounded down. For example, a single 41.667 ms interval adds one
  multi-period interval and two estimated extra periods. `cadenceSource` names the
  full-precision receipt or a reconstruction from older 0.001 ms frame CSVs.
  Neither metric replaces the strict gate. `longIntervals` uses the CSV alone.
- Runtime stale frames come directly from VrApi in aligned one-second windows.
  An application interval does not establish which frames reached the display.

`decisionActiveP95Ms` is the nearest-rank p95 among positive
`Blockiverse.Npc.Advance` samples only. Check `decisionSamples` against the expected 5 Hz cadence.
Compare `npcMatchedSamples` with `decisionSamples` before interpreting a population.
Actor minima and maxima cover the host population on rows with both positive decision time and
positive decision counts. Search, node, deferred path and individual decision totals use those
same rows. A zero count is measured. Missing counters, old receipts and timing-only runs
leave the corresponding columns blank. Group comparable populations and search loads before
attributing a change in p95 to the simulation.

### Profile a camp and inspect Unity logs offline

```sh
dotnet run --project scripts/unity/review/sweep/Sweep.csproj -c Release --no-launch-profile -- --profile <scenario.json> > camp.csv 2> water.txt
python -B scripts/diagnostics/unity_allocations.py <PlayMode.log> <build.log>
```

Use a completed, unmodified scenario with both `day-camp` and `underwater`. The sweep generates a
384 × 128 × 384 start world, probes static water along the nominal route at the receipt frequency,
then runs a fresh simulation with one stationary observer, controlled daylight and darkness, and
the normal clock curve. Exclude negative ticks (one minute of warm-up) from day totals.
`inRange` and `within10` count actor centers by distance, regardless of sightlines. `us` and `bytes`
measure `NpcSimulation.Advance` on the current desktop thread. Use identical runtime settings for
comparisons. This model omits rendering, headset motion, network transport and live world streaming.

To capture an allocation origin, repeat just the relevant suite in the isolated Editor. Use a fresh
results name each time. For an offline run on the Windows workstation, use the installed simulator,
an unused bridge address and a non-device serial. Keep these exports scoped to the diagnostic shell.

```sh
export XR_RUNTIME_JSON='C:/Program Files/MetaXRSimulator/v210.0/meta_openxr_simulator.json'
export ADB_SERVER_SOCKET=tcp:127.0.0.2:1 ANDROID_SERIAL=W56_EDITOR_NO_DEVICE ADB_MDNS_AUTO_CONNECT=0
UNITY_TEST_NATIVE_LEAK_TRACES=1 bash scripts/unity/run-tests.sh --platform PlayMode \
  --filter 'TerrainBakingPlayModeTests;TerrainMeshingPlayModeTests' --results-name BakeTrace
python -B scripts/diagnostics/unity_allocations.py TestResults/Unity/BakeTrace.log
```

The switch saves a suite log and requires Unity to confirm both native stack capture and temporary job
validation. For a local server build, set `UNITY_JOBS_NATIVE_LEAK_DETECTION_MODE=2` and `UNITY_BUILD_LOG`
to a fresh absolute log path in that command's environment. Check `nativeStacksConfirmed` in the summary.
Local development builds request a script reload after validation so package cleanup runs before exit.
Look for `Post-build assembly reload completed.` in the log.

Read line/age pairs for temporary warnings, line/count pairs for persistent warnings and
`stackLinesAndCounts` for allocation origins. A cleanup site can differ from the allocator.
An intermittent warning can disappear under instrumentation. Repeat with tracing off for timing.

### Profile short allocation windows on the desktop

Close the W56 Editor. Archive any earlier `TestResults/Unity/RouteProfile` directory before starting.
Use an isolated shell with the bridge settings above. No physical device or APK is needed.

```sh
BLOCKIVERSE_ROUTE_ALLOCATIONS=1 UNITY_PLAYMODE_NOGRAPHICS=0 UNITY_TEST_DIAGNOSTIC_LOGS=1 \
  bash scripts/unity/run-tests.sh --platform PlayMode \
  --filter FinalReviewModesExercisePairedSunAndActualWaterDeck --results-name AllocationReplay
```

The Editor replays the 12 gameplay legs and the paired views. On the gameplay route it uses the
45-second path speed and shortens the unrelated sections. It records the night walk at 40.5–43 s,
underwater and Pack at 17–20.5 s, lodge and blizzard at 0–1.8 s, and storm at 0–1, 25.5–27 and 42.5–44.5 s.
The reduced route changes elapsed session time, so a five-minute autosave need not fall in the
same window. Use `SaveSnapshotCapturesQuestSizedDeltasWithoutPerCellObjects` to isolate capture cost.

Keep `desktop.json`, `desktop.frames.csv`, the eight binary Profiler slices and `allocations.tsv` together.
Each TOTAL row sums all managed allocation samples on the main thread of one recorded frame.
Individual rows show every allocation during storm samples and allocations of at least 4 KiB
in the other scenes, with their managed stack or the enclosing
Profiler samples when symbols are unavailable. Frame indices are local to a slice. Stack recording
changes timing. Use the unprofiled headset run for frame delivery.

The stage CSV also includes `PreLateUpdate.EndGraphicsJobsAfterScriptUpdate`,
`PostLateUpdate.PlayerSendFrameStarted` and `Blockiverse.WorldSession.StartAutoSave` on every frame.
These three columns use milliseconds, with −1 when a marker is unavailable. Unity's loop markers
can overlap job waits. Do not add them. Inspect the frame on either side of the longest interval.

### Isolate a crash before the first XR frame

The runtime `--resolution fixed` switch takes effect after world startup. To isolate an OpenXR
startup crash, use `UNITY_REVIEW_FIXED_VIEWPORT=1` with the normal
`scripts/unity/build-development-apk.sh <unique>-review.apk --review` command. This disables
Unity's automatic viewport feature for that Review build only. Normal development, release and
pilot targets retain their settings. Verify the packaged setting and identity before installation.
Use a new measurement label and record the build GUID. A fixed-startup diagnostic has different
rendering settings from a regular Review build and cannot establish normal performance acceptance.

The capture exits early on a fatal signal and rejects a stale receipt before copying frame data.
If startup fails, match the saved failure receipt to the current launch and build before reporting
which condition failed. A focused display alone cannot establish headset tracking.

## Side-by-side hardware comparison

Use this development target to leave an installed Review baseline, Alpha and private
pilot intact. **Blockiverse Comparison** uses `dev.ericslutz.blockiversevr.comparison`,
separate Android storage, the public game content, Review diagnostics and local
development signing. It has no pilot permissions or release target. Record the base
commit, the exact source diff for an uncommitted investigation, and both APK hashes.
Choose a new output filename for every candidate.

```sh
bash scripts/unity/build-development-apk.sh "$CANDIDATE" --comparison
bash scripts/diagnostics/apk-identity.sh "$BASELINE" "$CANDIDATE"
```

Use a path ending in `-comparison.apk`. Confirm both IDs and labels, matching developer
certificates, permissions and versions. With approval, check that the comparison
package is absent and install only that package on the selected USB Quest. Verify its
hash on the headset and compare all other Blockiverse APK hashes with the preinstall
record. Keep the original Review receipt, log and frame CSV together.

For a separately approved desk run with passive startup waiting, use the normal
preflight below. `--app comparison` selects the APK and `--mode integrated` selects
the twelve scenarios. The unrelated `--mode comparison` selects the shadow benchmark.
Without `--app`, the launcher continues to use Review. Never supply an arbitrary package ID.

```sh
bash scripts/diagnostics/quest-measure.sh --serial "$SERIAL" --adb "$ADB" --apk "$CANDIDATE" \
  --out "$OUT" --label trial --app comparison --mode integrated --seed 6401 \
  --desk approved --startup-wait approved
python -B scripts/diagnostics/quest_review.py "$OUT/trial.json" --prior "$PRIOR" --side-by-side
```

The reader accepts this package change only with the explicit option and a prior Review
measurement. Verify normal sensing, cold process state and the protected APK hashes after
the run. Compare application timing and compositor repeats separately.

## A headset run

```sh
scripts/diagnostics/quest-measure.sh --serial <serial> --adb <adb> --apk <review.apk> --out <folder> --label <name> --mode probe
python scripts/diagnostics/quest_probe.py <folder> <name>
```

Measurement requires the exact APK to be installed separately. By default the launcher leaves power and proximity settings unchanged.
For a **separately approved** stationary desk capture only, append `--desk approved`. Keep Unity closed,
the Quest stationary and unworn in a lit room and its real sensor enabled. The launcher checks the
installed Review hash and cold state, a normal off-head sensor and the current foreground activity.
From standby the launcher sends one USB wake and waits for Home. Before the first lock,
a dormant map or orientation-only transition without a conflicting live pose can settle
during the 30-second startup window. Only approved desk startup can use Meta hzdb's
15-minute temporary proximity override. Unknown tracking reports fail closed.
If transition history has rolled off, the launcher can confirm an active map from the live HMD
entry. Position and orientation must both be tracked and valid, and device uptime must put
the valid pose less than a second old. A conflicting 3DoF transition still stops startup.
After acquisition the launcher needs three consecutive 6DoF samples on an active map and checks
again immediately before launch. A lost map after the first good sample always stops the run.
The app monitors the tracked pose for movement. Cleanup restores normal sensing and records
the restored device state. Check that state even after an error.
Keep these receipts separate from normal sensor results. When all three routes are approved together, use
`--mode dry-walk,dry-sprint,scenarios --desk approved` with one fresh label. Each route
gets a mode suffix and its own receipt. Review stops between routes, while the same
15-minute sensor timer continues without renewal. A failed check ends the batch.
Use a single mode for a single approval.

The default is an immediate stop on a boundary prompt. For one separately authorized cold start
only, `--desk approved --startup-wait approved` permits a passive initial wait of up to 30 seconds
from wake (or override if already awake) for a dormant map or an initially invalid HMD pose.
The clock never resets on a change of tracking state. A system screen already visible before
the override still stops the run. The launcher sends no input. While the first screen is visible
it counts no ready samples. The screen must clear by itself, followed by three clear tracking
checks. Once clear, another prompt stops the run. A tracking loss after the first good sample
stops the attempt even if the system screen is still visible. Always stop on suspension.
If a prompt persists, tracking fails or a run is interrupted, record the reason, restore proximity
and request only the intervention needed. Do not retry automatically or wear the headset during
a synthetic route.
Keep the results outside the repository. Do not run Unity on the same PC meanwhile: it can restart adb and cut the log.

- The headset runtime's `App=` value is the GPU time. Unity's own GPU counters return no samples on Quest 3.
- `App=` is one reading a second, so a nine-second look gives about six. Compare `shipped` with `shipped-again`: their
  difference is the noise. `everything` minus `shipped` is what hiding and simplifying terrain save.
- Check the `map` lines. They show the eye size and geometry each look really had.
- Do not stand the route on the hill top at (180, 324). The player takes damage there and dies within a minute.

## Matched dry routes

After separate hardware approval, use the same isolated Review APK with
`--mode dry-walk` and `--mode dry-sprint` in two fresh starts. Use different
output labels, the same serial, seed 6401, a stationary headset and no cast.
Keep automatic resolution for ordinary delivery. Use `--resolution fixed`
only for a separate attribution pair. Do not mix settings in a pair.

Both speeds select the same origin by checking the full sprint distance (119 blocks
rounded up, both endpoints included). A wet column moves the next possible start
past it. Across the 300 rows, prefer the smallest eastward shift from X 336, breaking
ties from the center out. Stop at X 640 for the start and reject a pair with no dry
path. The search reads heights without streaming new chunks. Check that both receipts
have the same first origin. A shifted path can begin in the frontier.
The dry route keeps short legs together in the existing 8,192-frame buffer. At
72 Hz, all three legs fit, so trace formatting happens after the last sample.
Earlier builds wrote a CSV at each turn. Compare the first eligible runtime
second separately as well as including it in totals. The test keeps the
same path, five warm-up frames per leg, sample windows and acceptance rule.

Each run pins clear weather and time and travels east, west and east from that row. Compare
like legs (cold, return, repeat) for 30 seconds each. Walking and sprinting
cover different distances. A fresh run can still have chunks prepared ahead
of the player. Check actual chunk rebuild and cooking counts. These paths
move the XR origin for a repeatable rendering workload, so the separate
walking and stair fixtures still own collision checks.

Require a fresh completed receipt, three named legs and matching per-frame
logs. Inspect application intervals, compositor repeats and longest burst,
CPU/GPU levels, allocation, thermal state and render scale. Report any missing
metric. Apply the shared 72 Hz standards above. Treat compositor repeats separately.
Compare against the earlier mixed walk only as context. A guard interruption
invalidates the capture. Leave sensing enabled unless the specific desk
run and temporary proximity override have been authorized. Stop at a
boundary, tracking loss or suspension. Do not retry or dismiss system UI.

### Final W56 comparison

Use a stationary unworn Quest in a lit room, casting off, and the exact Review
APK already installed. Separate the sessions below so each finishes before the
temporary presence override expires. Only use these flags after approval for
the runs, the override and passive acquisition on each cold start.

```bash
common=(--serial "$SERIAL" --adb "$ADB" --apk "$APK" --out "$OUT" --seed 6401 --desk approved --startup-wait approved)
bash scripts/diagnostics/quest-measure.sh "${common[@]}" --mode dry-walk,dry-sprint,comparison --label delivery
# Verify normal sensing and a clean exit after A. Stop on any interrupted run.
bash scripts/diagnostics/quest-measure.sh "${common[@]}" --mode integrated --label features
python -B scripts/diagnostics/quest_review.py "$OUT/delivery-dry-walk.json" --prior "$OLD/dry-walk.json"
python -B scripts/diagnostics/quest_review.py "$OUT/delivery-dry-sprint.json" --prior "$OLD/sprint2.json"
python -B scripts/diagnostics/quest_review.py "$OUT/delivery-comparison.json"
python -B scripts/diagnostics/quest_review.py "$OUT/features.json" --prior "$OLD/scenarios3.json"
```

### Supplemental Grove workloads

Use a matching Grove Review build and the same approved desk safeguards above.
This optional mode measures three 20-second legs in a separate launch. Keep
its receipts separate from the integrated comparison. Check it against a
previous workloads run with the same seed, patch, camera route and equipment.

```bash
bash scripts/diagnostics/quest-measure.sh "${common[@]}" --mode workloads --label workloads
python -B scripts/diagnostics/quest_review.py "$OUT/workloads.json"
```

- **Dense vegetation** moves ten blocks through a naturally generated patch.
  `vegetationCells` counts plant cells in a 15 by 16 block area ahead of the
  start. It excludes ground finds. The count describes scene density, not
  how many meshes were visible on each frame. Check triangles and GPU time.
- **Active drops** supplies twelve resting stones and repeated waves of
  twelve falling planks to the normal pooled presenter. Its synthetic views
  never become loot, pickup targets or save entries. Compare `dropWaves`,
  `awakeDropFrames`, `peakAwakeDrops` and the physics fixed-update samples.
- **NPC navigation** follows a ten-block camp transect with the host AI active.
  `navigationSamples` counts observed host updates. `decisions`, `searches`,
  `nodes`, `deferred`, `blocked` and `failed` sum those decision samples.
  Compare the NPC Advance marker and the per-frame search and node counts.
  This exercises the local population as a whole, not a scripted villager.

Reject missing activity or incomplete frame traces. The route requires at least
24 plant cells, six simultaneously awake drop bodies and positive decision,
search and expanded-node counts. Use the PlayMode filter
`ReviewRouteProbePlayModeTests.OptionalWorkloadsExerciseFoliageRealBodiesAndNavigation`
to verify the recording path on desktop. Its shortened timings cannot establish
headset performance.

### Comparison and integrated measurements

The comparison fixes resolution only within that launch. It reverses the
order of hard and soft shadows between views, with warm-up before each sample.
Check the paired values by GPU clock and thermal state. Integrated mode adds
a lodge traversal and a water-level crossing before Pack opens. The camera
travels along the lodge aisle without testing door collisions. The shoreline
camera rotates once on the deck. The separate movement fixtures check exits.

Scenarios and integrated mode reserve frame storage before warm-up. Their
frame CSV is written on a worker after the last leg, before the receipt
reports completion. A stopped attempt can have per-leg JSON without a
complete CSV. Never use it for acceptance. Older builds wrote a CSV at
each transition. VrApi reports can lag those writes, especially when
storm streaming follows rain without a settling period. Compare all
original buckets and report transition evidence separately. Keep the
1.25-second runtime alignment and application thresholds unchanged.
Animal counts are end-of-leg snapshots of visible untamed animals. They can
include pasture animals. Never infer a forced 18-animal population from a
route label. The 18 and 22 population fixtures and 64-actor benchmark run in
the Editor. Keep the raw application count, one-microsecond precision count,
extra periods and runtime repeat samples separate.

### Investigating a render wait

For one separately approved diagnostic run, use the same Review APK, seed,
graphics settings and scenario order as the comparison. Append
`--graphics trace` to `--mode integrated` or `--mode scenarios`. The flag
uses the existing desk and tracking checks. A traced run is for diagnosis
only. Use a fresh label and omit the flag when measuring performance.
`quest_review.py` rejects comparisons across the two modes.

The launcher checks the run ID and joins the digging and underwater rows of
`<label>.graphics.csv` to `<label>.frames.csv` by leg, zero-based sample and
rounded elapsed time. The app buffers measurements, lists shader variants
in the log under `[ReviewGraphics]` after each leg, and restores shader
logging when the trace ends. A keyword change alone does not establish a
Vulkan pipeline compilation. Check the actual compilation log, render
waits, changes in pipeline counts, XR timing, and whether the fallback
hands were active at that moment.

Unity marker and XR GPU times use milliseconds. Meta plugin samples are
raw. A negative value indicates missing data. A valid counter can also
stay at zero throughout a run. Report this separately from a measured
duration. Inspect the Unity loop immediately before a long application
interval too. Thread markers can overlap. Keep XR drops, Meta compositor
drops and VrApi stale frames separate. The VrApi totals cover seconds and
cannot identify a single offending edit.
