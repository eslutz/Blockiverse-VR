# Quest performance

## Quest 72 Hz performance standards

Use the following targets for Blockiverse Alpha on Quest. They are project
criteria. Store eligibility, graphics quality and worn comfort need their
own checks. Compare equivalent routes, settings and builds. A previous
personal best is context, not an acceptance threshold.

| Signal | Good | Monitor | Investigate |
| --- | --- | --- | --- |
| Mean application FPS per scene | ≥71.5 | 70 to below 71.5 | below 70 |
| Precision-adjusted late intervals per scene | ≤1% | above 1% through 2% | above 2% |
| Repeated refreshes across the run | ≤0.5% | above 0.5% through 1% | above 1% |
| Repeated refreshes per scene | ≤1% | above 1% through 2% | above 2% |
| Longest reported consecutive repeats | 0–3 | 4–6 | 7 or more |
| Missing terrain frames | 0 | — | any |
| Thermal throttling | none | isolated | sustained |
| Player-reported stutter | none | isolated | reproducible |

Use unrounded values. Divide repeat counts by 72 times the number of
eligible one-second runtime samples. Sum numerators and denominators
before calculating the route rate. Count actual reported bursts separately.
Do not add app lateness to compositor repeats. Use the adjusted counter
that allows 0.001 ms for clock rounding. Keep strict counts for diagnosis.
A positive end-of-scene thermal status is a warning signal. Two consecutive
positive scene readings trigger investigation as a proxy for sustained
pressure. Confirm throttling separately during longer battery testing.

The worst rating wins. Good and monitor pass the automated check.
Monitor calls for watching the affected moments in ordinary play.
Investigate blocks automatic acceptance. An incomplete measurement
needs valid evidence. Unassessed player comfort stays open. Reproducible
hitches or discomfort override a numerical pass. Stop if uncomfortable.
Assess dynamic resolution by visible blur, distraction, time reduced and
depth of reduction. A brief minimum by itself does not fail the check.

Run the [Quest diagnostics](../../scripts/diagnostics/README.md) at
meaningful milestones. Use the integrated 12-scene route for comparison.
An unattended test cannot establish physical acceptance.

## Performance Reports

Keep captures in local TestResults or CI artifacts. Attach the report to the candidate.

Minimum internal target:

- Stable 72 FPS on Quest 3 and Quest 3S, with 90 FPS treated as an optimization goal when content allows
- No runaway chunk mesh allocations, no recurring per-frame managed allocations in gameplay/input/UI hot paths, and no synchronous Addressables waits during gameplay
- No extended hitches during normal chunk rebuilds, menu routing, save/load, or world streaming transitions
- Stable two-player session performance with Meta avatar or fallback-proxy pose traffic enabled

## Instrumentation

- **Frame stats:** the generated World object carries `PerformanceStatsOverlay`
  (Gameplay), which reports FPS (avg/min), frame time, chunk count, triangle count,
  and the rebuild queue depth in development builds. It draws through IMGUI
  (`OnGUI`), which never reaches a VR eye buffer, so **on device the only place these
  numbers surface is its periodic `Performance sample` log line** — captured
  automatically by `scripts/perf/capture-gpu-counters.sh`. `queuedRebuilds` is the
  one to watch for anything that rewrites blocks (settling snow, fluid spread),
  because chunk remeshing costs CPU that GPU counters cannot see.
- **ProfilerMarkers:** generation, meshing, save/load, menu routing, world-session
  transitions, and host-authoritative networking are wrapped with named markers for
  the Unity Profiler and OVR Metrics Tool. Watch at least:
  `Blockiverse.SurvivalLiteWorldPreset.Generate`,
  `Blockiverse.VoxelWorldRenderer.RebuildAll` / `RebuildDirty` / `RebuildChunk`,
  `Blockiverse.ChunkMeshBuilder.Build`,
  `Blockiverse.WorldSaveService.Save` / `Load`,
  `Blockiverse.WorldSession.ApplyLoadedWorld`,
  `Blockiverse.UiScreenRouter.PushScreen` / `PopScreen`, and
  `Blockiverse.ChunkAuthority.HandleMutationRequest` / `ApplyBufferedChunkDeltas`.
- **CPU proxy tests:** `WorldGenerationStressEditModeTests` generates and meshes the full
  canonical `survival_terrain` world or the largest currently shipped canonical preset and
  asserts the work is deterministic and bounded. Run it before each headset capture.

Keep the performance overlay and other debug-only UI out of release builds.
Record headset evidence using the [performance report template](performance-report-template.md).
Use editor stress tests as a CPU proxy and collect headset captures for acceptance.
The Quest best-practices governance test checks the CPU marker watch list.

## GPU counters from the device (`ovrgpuprofiler`)

Fill-rate questions cannot be answered from the editor: the Quest GPU is a tiler and
the desktop numbers do not transfer. Horizon OS ships `ovrgpuprofiler` at
`/system_ext/bin/ovrgpuprofiler`, reachable through `hzdb`:

```sh
scripts/perf/capture-gpu-counters.sh <label> [seconds]
```

The script checks the device is attached and that our package is actually in the
foreground, then writes a timestamped log to `TestResults/Performance/` with the
build's version name recorded in the header, so two captures can be diffed
directly. It refuses to run against the system dashboard rather than producing a
plausible-looking file full of the wrong numbers.

What it does, if you need to drive it by hand:

```sh
hzdb device list                                   # confirm the headset is attached
hzdb app install <path-to.apk>                     # must print "Installation successful"
hzdb app launch dev.ericslutz.blockiversevr
hzdb app foreground                                # must report our package, not vrshell
hzdb shell "timeout 10 ovrgpuprofiler -r"          # one metrics block per second
```

Notes that cost time to rediscover:

- The `timeout` must run **on the device** — macOS has no `timeout` binary.
- The app has to be **foregrounded and the headset worn**. With the headset off the
  system shell owns the compositor and the counters describe the dashboard, not the
  game. `hzdb app foreground` is the check that the reading is about our app at all.
- `ovrgpuprofiler -m` lists the available metric IDs; `-r "1,3"` restricts the stream.
- For frame timing and CPU/GPU overlap, use `hzdb perf capture` (Perfetto) and
  `hzdb perf compare` between two traces rather than the counter stream.

For a comparison to mean anything, both captures must be taken on the **same world
seed and the same head pose**. Stand still, look at the subject of the measurement,
and take the readings back to back; a rebuild-and-reinstall between captures keeps
the pose if the player does not move between them.

Counters worth reading first for a fill-rate change: `% Shaders Busy`,
`% Time ALUs Working`, `GPU % Bus Busy`, `% Texture Fetch Stall`, and
`Write Total (Bytes/sec)`.

## Recording a capture

1. Copy the [report template](performance-report-template.md) to `report-YYYY-MM-DD.md`.
2. Fill in the build, device, targets table, and per-scenario observations.
3. Attach the report and screenshots to the candidate in CI or the release record.

## Investigating misses

Compare the same seed, route inventory, app settings and device conditions. Review per-scene repeats, longest repeat streaks, terrain gaps and late submission together. Compare the digging, underwater, night walk, storm streaming and shoreline cases independently. Capture a short submission trace only with approval. Distinguish mesh rebuilds and collider updates from render-thread waits, shader initialization and compositor deadlines. Recheck shadow quality with identical daylight and sun speed. Never carry a prior APK result forward.

Use the [report template](performance-report-template.md).
