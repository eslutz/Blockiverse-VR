# Performance Report — <date> / <build>

Copy this file to `report-YYYY-MM-DD.md` and fill in each section from a headset capture.

## Build under test

- Build: <development / release APK file name>
- Commit: <short SHA>
- Device(s): Quest 3 / Quest 3S
- OS / runtime version: <Horizon OS build>

## Targets

Use the [Quest 72 Hz standards](performance.md) and the automated classification for each scene and the full route. Keep missing data marked unavailable. Record the eligible sample count.

| Signal | Result | Good, monitor or investigate |
| --- | --- | --- |
| Mean FPS and adjusted late intervals by scene | | |
| Repeats per scene and weighted run rate | | |
| Longest consecutive repeats | | |
| Missing terrain frames | | |
| Thermal status and reported stutter | | |

## Capture method

- In-headset HUD: use the generated World object's `PerformanceStatsOverlay` in a development build (FPS avg/min/max, frame ms, chunk count, triangles, rebuild queue).
- ProfilerMarkers to watch in the Unity Profiler / OVR Metrics Tool:
  - `Blockiverse.SurvivalLiteWorldPreset.Generate`
  - `Blockiverse.VoxelWorldRenderer.RebuildAll`
  - `Blockiverse.VoxelWorldRenderer.RebuildDirty`
  - `Blockiverse.VoxelWorldRenderer.RebuildChunk`
  - `Blockiverse.ChunkMeshBuilder.Build`
  - `Blockiverse.WorldSaveService.Save`
  - `Blockiverse.WorldSaveService.Load`
  - `Blockiverse.WorldSession.ApplyLoadedWorld`
  - `Blockiverse.UiScreenRouter.PushScreen` / `Blockiverse.UiScreenRouter.PopScreen`
  - `Blockiverse.ChunkAuthority.HandleMutationRequest`
  - `Blockiverse.ChunkAuthority.ApplyBufferedChunkDeltas`
- EditMode proxy: run `WorldGenerationStressEditModeTests` for the CPU-side generation/meshing budget before each capture.

## Scenarios

1. Cold load of the canonical `survival_terrain` world or largest currently shipped canonical preset (generation + first full mesh).
2. Sustained creative editing (rapid break/place near chunk borders to exercise dirty rebuilds).
3. Two-player host-authoritative session (host + one client editing concurrently).

## Observations

- Frame rate:
- Notable hitches (cause, ProfilerMarker, duration):
- Memory / allocation notes:
- Thermal behavior over <N> minutes:

## Follow-ups

-
