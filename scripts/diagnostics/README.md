# Diagnostics

Tools for finding out why something is slow or looks different. None of them is a release gate. The required tests stay
in `scripts/unity`.

| Tool | What it answers | Needs |
| --- | --- | --- |
| `quest-measure.sh` | Runs the review route or probe once on an unattended headset and collects the receipt and runtime log | Headset, owner approval for each run |
| `quest_gpu_legs.py` | GPU time and stale frames for each leg of a route | Files from `quest-measure.sh` |
| `quest_probe.py` | GPU time for each view and look of a probe | Files from `quest-measure.sh --mode probe` |
| `measure-build.sh` | Route and fixed views of one build, with every table below | As `quest-measure.sh` |
| `quest_compare_legs.py` | Late frames and frame rate of several route runs side by side | Files from `quest-measure.sh` |
| `quest_stage_frames.py` | Slowest interval, largest player loop and app CPU samples by leg, plus the work on late frames | A stages or scenarios CSV and its matching JSON when available |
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

## A headset run

```sh
scripts/diagnostics/quest-measure.sh --serial <serial> --adb <adb> --apk <review.apk> --out <folder> --label <name> --mode probe
python scripts/diagnostics/quest_probe.py <folder> <name>
```

Measurement requires the exact APK to be installed separately. It leaves power and proximity settings unchanged.
Keep the headset unworn. Stop on a boundary prompt, loss of tracking or suspension. If off-head tracking is
unavailable, leave the synthetic route pending. Never wear the headset during the synthetic route.
Keep the results outside the repository. Do not run Unity on the same PC meanwhile: it can restart adb and cut the log.

- The headset runtime's `App=` value is the GPU time. Unity's own GPU counters return no samples on Quest 3.
- `App=` is one reading a second, so a nine-second look gives about six. Compare `shipped` with `shipped-again`: their
  difference is the noise. `everything` minus `shipped` is what hiding and simplifying terrain save.
- Check the `map` lines. They show the eye size and geometry each look really had.
- Do not stand the route on the hill top at (180, 324). The player takes damage there and dies within a minute.
