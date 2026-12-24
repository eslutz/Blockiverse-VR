# Alpha 56 environment regression checks

Use the same public world, rendering profile, light direction and weather for both runs. Keep the signed game and private pilot untouched. Follow the [Quest review procedure](paired-quest-walkthrough.md) for the separate device measurements. Record hardware and synthetic results separately.

## Running world and roof

Run `EnvironmentFeedbackPlayModeTests`, `BlockiverseWeatherVolumeEditModeTests` and `WeatherExposureEditModeTests`. The Alpha 56 failure was a lost clip when an open panel took input. The world lifetime controls the loops. Opening Pack, Craft, Journal, Talk or the wrist should retain the source identity, clip and live drops. Leaving the world must release them. Verify bounded resource counts through retries.

The weather volume reuses the sky-column index. The highest precipitation surface is separate from opaque height. In the paired-column test put drops over an open cell and under a glass or solid roof, then edit the roof and move the listener. Check that the indoor floor stays dry and exterior rain remains visible from either side. Capture moving splash contacts independently of the falling streak.

## Light and surface sampling

Run the lighting fixtures, including the off-axis lamp and the covered particle checks, plus the NPC model and garden tests. Outdoors, compare the same body and receiver at noon, dusk and midnight. Enter a lamp-lit room, then leave. Check both tracked hands, held items, non-emissive pigment and intentionally luminous features. Verify remote and local fallback hands and the account-backed avatar independently. Measure draw cost on each provider. Monitor light-source counts and the two bounded particle arrays during transitions.

Run `python scripts/art/check-surface-sampling.py` from the repository root. It sweeps rows of the actual 32-pixel plank and foliage source tiles across all five sets. The first value is peak adjacent-sample change at a one-eighth texel step. The second is total variation per row divided by the original tile width. These are source-mask comparisons without the GPU's coverage scaling or shadow-map projection. A flat control must stay constant. The two-texel minimum applies to cutout casters. Both foreground and background use the same cutoff. Avoid the coarser floor that removed gaps in three source masks. Check the eight-texel gutter on original and enlarged packs. Regenerate the importer settings with `python scripts/art/generate-art-assets.py --refresh-sampling`.

For actual Unity eye offsets set `BLOCKIVERSE_WATER_PREVIEWS=1` and run the graphics-enabled `WaterRenderingPlayModeTests`. The saved projections and `Surface.csv` under `TestResults/Unity/Water` compare 12 frames per eye for fixed sun and pose, moving sun, and moving view. Compare the wood, foliage and log control separately. A blank patch cannot validate stability. Keep the paired submerged checkerboard descent. Compare against the same angle on the shore with the water removed. The seabed receives terrain shadows at a fixed position, independent of the surface waves.

In the headset record centered and off-axis views of the same terrain, icon lines against text and unhighlighted bed and door edges against a wall. Keep resolution, refresh and MSAA fixed. Pair disabled and active foveation runs and record the applied level. Record CPU, GPU, allocations, thermal state, frame misses, both eye projections and whether the wearer noticed instability. Synthetic captures alone cannot settle perception.

## Matched surface results

Run `python scripts/art/check-surface-motion.py TestResults/Unity/Water` after the
paired projections. Compare the same fixture with the Alpha 56 project plus the
test alone. Build both halves of the bed from the canonical partner definition.
Each entry gives mean, 99th percentile and maximum absolute difference between
successive green-channel values in a fixed rectangle, on a scale of 0 to 255.
The 12 frames per eye use the same angle, sun and offset sequences in each build.

| Motion and patch | Alpha 56 | P2 |
| --- | --- | --- |
| Panning, plank interior | 0.909 / 15 / 22 | 0.630 / 5 / 11 |
| Panning, door edge | 1.435 / 68 / 103 | 1.361 / 65 / 93 |
| Panning, bed corner | 1.977 / 40 / 106 | 1.852 / 42 / 104 |
| Panning, stone control | 1.846 / 30 / 73 | 1.669 / 12 / 40 |
| Moving sun, leaf shadow | 0.296 / 9 / 47 | 0.259 / 7 / 43 |
| Moving sun, log shadow | 0.193 / 2 / 45 | 0.189 / 2 / 42 |

The fixed-view maximum was one level for both builds. Panning includes true
silhouette motion. In particular the bed's 99th percentile rose by two levels
despite a lower mean. These small synthetic views do not establish perceived
stability or identify foveation as a cause. Keep binocular confirmation open.

## Spatial sound

`WallMufflesSpatialLoopsAndShotsAndReopeningRestoresTheOriginalMix` uses a loop and one shot at the same range. Insert and remove a solid collider while each plays. Check gain, low-pass cutoff, dry gain restoration and query budget. Sound must remain spatial. Repeat with a moving listener, a door, a window, and a changed slider. Reuse the same source on a clear path to test reset. Verify UI and music stay unfiltered and captions remain legible. Include real speech and footsteps at camp. Test danger cues during weather in the separate encounter walkthrough.
