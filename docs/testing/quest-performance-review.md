# Quest 3 performance review and recommended experiments

## Recommendation

Keep 72 Hz, the current 18-chunk coarse boundary, both eyes at the same automatic 0.70–1.00 scale and Snap as the default. Concentrate first on the repeatable swim stall, delivery of fresh frames and short CPU bursts. A lower resolution floor would not explain or reliably fix any of those. No new quality reduction, SDK, performance-level override or additional device run is approved.

## Implementation and evidence after the review

The table below records what changed locally. The original measurements and ranked decisions follow it.
No new headset measurement, physical acceptance or package upgrade is implied.

| Order | Change and evidence | Next decision |
|---|---|---|
| 1 | Preserve the swim route and record warm-up time, eye state and native PlayerLoop peaks. In the archived 6401 and 2718 scenarios, the loop peak preceded the largest interval by one row. The runtime reported 16 stale frames in each affected window. | Inspect the next authorized 6401 capture before changing gameplay. Confirm an identified cause in both seeds. |
| 2 | Retain the live irrigation lookup. Measure growth separately inside the world tick with `Blockiverse.World.CropGrowth`. | The earlier samples predate the lookup. Confirm growth below 5 ms in 2718 on Quest. |
| 3 | [Frame delivery analysis](../../scripts/diagnostics/README.md#examine-frame-delivery-offline) joins individual logged legs to runtime samples. The first eligible second accounts for 27 of 97 stale frames on the cold return and 17 of 93 on repeat. The largest later second in either leg had nine. | Compare transitions and steady walks at matched power and scale. Keep every eligible sample in the totals. |
| 4 | Index search nodes in fixed storage owned by the navigation workspace. Count local searches and expanded nodes separately from deferrals. Preserve heap order, light queries, all 64 actors and 5 Hz. | Check the separate fixed daylight route. The full population met the desktop median criterion, with considerable variability. |
| 5 | Column generation uses short stack spans. Frontier simulation tests the section palette, skips water with no path to a change, and reuses scan buffers with a retention limit of 4,096 positions per buffer. | Profile cold-approach allocation stacks on the device. The local savings below apply only to these owners. |
| 6 | On the archived night walk in 2718 a 10.85 ms distant update included 9.06 ms of synchronous surface generation. Reuse one of the existing two workers for this idle work. Only the current revision may update a distant picture. A near edit and its collision keep priority. | Compare queue age, terrain arrival, near collision, worker time and new fluid and distant upload markers on repeat visits. |
| 7 | Distinguish view synchronization, speaker animation, audio leases, pose, and replication markers. Keep the half-second audio grace. Repeat visits cover every named resident. | Require a correlated spike before changing leases or reducing pose work. |
| 8 | The largest recorded regular upload was 1.60 ms, versus a 10.71 ms publication peak on another frame. Distant upload now has its own timer. | The evidence does not justify a MeshData or Jobs rewrite. Revisit if upload time dominates a repeatable peak. |
| 9 | Reuse the calculated column distance for both visibility thresholds. Record render counts and applied scale alongside stages. | Check a matched Frame Debugger capture for repeated meshes and compatible materials before trying instancing. Preserve shadow casters, foliage and stereo culling. |
| 10 | Keep the current resolution range, MSAA, foveation, population, draw distance and clock policy. | Any quality or power experiment requires a separate approved comparison. |

### Local comparisons

- In the desktop .NET harness, 40 columns per seed retained identical block and state hashes. Generation allocated 2,150 and 2,167 fewer bytes per column on average in seeds 6401 and 2718. Across four warm passes of 80 adjacent columns, fluid registration went from 125,676 to 7,947 and 250,343 to 19,739 bytes per column. The median of the per-pass mean times fell from 0.89 to 0.42 ms and 1.35 to 0.66 ms. Individual peaks still exceeded 5 ms. The allocation savings are not per-frame measurements.
- Old and new fluid simulations matched across 8,126,464 cell comparisons on seeds 6401, 2718, 123 and 42. These checked block identity, state, fluid levels, active counts and notification order through edits, ticks, removal and return. NPC traces matched across 732 steps and 46,848 actor states in the separate model.
- Across three independent Unity runs, full population p95 in milliseconds was 0.542, 0.451, 0.454 in daylight and 0.481, 0.580, 0.415 in darkness. Medians were 0.454 and 0.481. The fixed route measured 0.7275, 0.4649, 0.6487 and 0.1775, 0.6350, 0.3126 respectively. Its daylight median of 0.6487 remains above 0.5. All runs retained the original light counts and recorded zero managed allocation events. The two workloads differ. The runs do not establish a general speedup or device performance.

### Offline walkthrough follow-up

The [camp and swim profile](../../scripts/diagnostics/README.md#profile-a-camp-and-inspect-unity-logs-offline)
adds an ordinary population workload beside the 64-actor stress test. With one observer at camp,
25–29 actors existed in the model. Between 9 and 14 were within 42 blocks in seed 6401 and between
4 and 10 in 2718. These are distance counts, independent of visibility.

Three fresh desktop processes per seed and revision measured 9,600 decision steps per day after warm-up.
Checking an immediately available recipe no longer copies stock when its sole output already fits.
Tight inventories, byproducts and commits still use the full transaction. Habitat and trail lookups
use indexed reads to avoid allocating enumerators. Managed bytes fell from 645,632 to 33,432 in
6401 and from 316,008 to 33,432 in 2718. The step counters matched. The median run p95 changed
from 42.1 to 43.0 microseconds and from 42.6 to 46.2 respectively. There is no demonstrated time saving.

Four older swim captures place the large intervals about 16.75–16.80 seconds into 6401 and
31.36–31.46 seconds into 2718. Both nominal paths stay in fresh water. Within 29 samples either
side, the recorded collection marker stayed at zero and NPC advance never exceeded 0.266 ms.
The earlier APK lacks live eye and loop-step data. Check those before assigning a cause.
Report runtime frame reuse separately even when the app mean passes.

The prior Editor logs have two distinct native diagnostics. PlayMode and the terrain repeat
each had four temporary allocation lifetime warnings. The detailed job-validation repeat was
quiet. Three build logs separately report four persistent allocations each during shutdown.
Keep both open until an allocation stack identifies an owner. The managed improvement above
does not establish a fix for either warning.

## Original measurements

### What the raw data supports

The tested gameplay is 661e17f3. One Quest 3 on USB, unworn, with a historical presence override. Results do not transfer to the next APK, battery operation, Quest 3S, human comfort or an extended session. The new measurement launcher leaves the proximity sensor alone. Do not pool runs across presence modes.

- I checked 102,547 frame rows against 31 leg receipts, one complete route and two scenario runs. All met the declared application criteria of at least 71.5 FPS and at most 1% of intervals over 1000/72 ms. Zero empty-column frames were reported on the route. No result from the interrupted final-route launch is included.
- The first and repeat walks back went from 71.324 and 71.331 FPS on 4b62e872 to 71.820 and 71.892. Over-budget shares fell from 1.449% and 1.308% to 0.766% and 0.788%. The corresponding counts of intervals longer than 1.5 display periods fell from 41 and 37 to 9 and 7. The remaining margins are smaller than the observed run-to-run spread. Treat the same-seed Alpha 56 comparison as historical context. The three matched low-overhead pairs for the final candidate do not exist.
- I re-aligned VrApi records to the individual logged starts, excluding the first 1.25 seconds and all gaps between scenes. GPU App p95 across the one-second observations on the return legs fell from 12.15 and 12.47 ms to 10.58 ms on each. The post-change maxima were 10.91 ms. The apparent 3.31 ms difference between 13.89 and 10.58 is not guaranteed spare time for each frame. A one-second counter cannot bound a single-frame spike.
- In both 6401 runs the underwater interval reached 222 ms at 16.75–16.80 seconds. In both 2718 runs it reached 194 ms at 31.36–31.46 seconds. Each world had the same minimum one-second runtime rate across builds, 57 and 60 FPS respectively. These intervals start during the swim, well after entry. The narrow eight-frame windows in the local Swim.csv include job waits that cannot explain the entire stall.
- The headset still logged 1.64 and 1.58 stale frames per sampled second on those returns, and 1.84 during digging in 6401. The app interval test and compositor delivery answer different questions. Unity reported dropped frames as unavailable (-1) and no useful render-thread or GPU samples. Zero-filled fields must not be interpreted as zero cost. Retain both metrics. Require a separate delivery check before declaring smoothness.
- FrameTiming CPU p95 ranged from 15.14 to 17.73 ms and includes waits. XR update alone was 5.41 ms median on the first return. Compare busy work separately from blocked time. Do not sum nested markers, align all counters by array index or subtract independent percentiles. Use 11–12 ms as an exploratory target for measured active CPU and GPU time independently. No evidence yet establishes it for CPU.
- A fixed view saved 2.04 ms at one GPU level when distant land was simplified. Moving the threshold closer to 240 or 192 blocks saved only another 0.32 or 0.37 ms there. In two artificially overloaded views, dynamic resolution raised 55.3 to 63.9 and 46.9 to 54.0 FPS. Neither reaches 72. On the measured route, scale dipped to 0.856 at camp and 0.70 on arrival, briefly. The 20 scenario minima were 1.0. Some runs also used GPU level 5. The fixed-resolution switch does not remove this confound.
- Peak reported runtime temperature reached 40 °C in world 2718. That session started warmer. End-of-run process PSS was about 1.93 GiB on the route and 1.77 / 1.86 GiB after scenarios. Heap size and PSS describe different pools. USB power and separate runs cannot establish battery cost, sustained thermal behavior or a leak.
- The fresh 64-actor Unity tests met their deterministic work limits. The isolated full-population fixtures missed the separate 0.5 ms p95 budget in both light conditions. NPC host and NPC presentation costs require separate counters. No Quest host clearance is inferred.

### Host simulation · desktop Editor

The integrated suite measured 0.536 ms daylight and 0.404 ms dark for the full population. Following the existing comparison procedure, three separate Editor runs each sampled 160 host steps after warm-up at each light level. The fixed route daylight p95 values were 0.5346, 0.4470 and 0.3964 ms, with median 0.4470. Darkness gave 0.1586, 0.1525 and 0.1549, with median 0.1549.

Full population daylight p95 was 0.665, 0.527 and 0.522 ms. Darkness gave 0.566, 0.534 and 0.482. The respective medians, 0.527 and 0.534 ms, exceed the goal by 0.027 and 0.034 ms. The earlier P2 medians were 0.454 and 0.394. Host fixtures had zero recorded allocation events. Each run issued 47,766 daylight probes and 1,458 in darkness. The low dark probe count alongside a comparable cost warrants a look at simulation outside pathfinding. These data do not isolate a regression to a particular change.

At the next focused CPU pass, measure decisions, visibility, navigation, collision avoidance, resident work and replication separately in the full population fixture. Compare busiest ticks with the fixed route and look for shared work that repeats within the same tick. Only optimize measured costs. Require unchanged movement, duty outcomes, safety, seed determinism and probe budgets, 64 actors at 5 Hz, no allocations and median p95 ≤0.5 ms in both light conditions. Repeat the same three runs after a change, keeping outliers.

## Ranked decisions

Effort is small for a local isolated change, medium for a subsystem change and large for cross-system ownership changes. Confidence refers to the diagnosis. Estimated improvements are independent and must not be added. A measured peak is an exposure, not the expected saving.

| Order and decision | Evidence and likely benefit | Approach and cost | Risk, smallest check and rollback |
|---|---|---|---|
| 1 · Immediate, isolate swim stall | 6401 at 16.75–16.80 s and 2718 at 31.36–31.46 s across two builds. 222 and 194 ms, about 16 and 14 refresh periods. High repeatability, low cause confidence. | Review-only Unity ProfilerRecorder peak, pose, immersion and bubble counts added. Small diagnosis, correction unknown. Job waits account for only 36–98 ms. | No production quality or power change. Compare the peak with its parent stages using one approved 6401 capture only if feasible with normal safety settings. Preserve the same preceding scenarios. Verify both seeds after attribution. Disable stage capture outside profiling. |
| 2 · Immediate, growth bursts | 2718 previously 5.9–9.4 ms in the device trace. Fixed-light CPU model medians 0.6801→0.3637 ms and 0.2790→0.1159 ms in 6401. High desktop confidence. Device savings unknown. | The candidate uses live section rows for irrigation and reuses readers. Small. No new dependency. | No intended visual, power or economy change. Match wet counts and growth with loaded, removed, boundary and flowing water. Require <5 ms in 2718 on hardware. Revert lookup and reader change together if divergence appears. |
| 3 · Immediate, verify actual frame delivery | Returns still average more than 1.5 stale frames/s despite passing application FPS. High signal, attribution open. | Compare compositor stale counts, main/render stalls, scheduling and thermal level in aligned windows. Use low-overhead mode for acceptance and profile mode for attribution. Small. | No quality change. Success means stale bursts decline without higher clocks or new late frames. Keep the original application thresholds. Restore only diagnostic settings after capture. |
| 4 · Profile full-population decisions | Three independent Editor runs put host p95 slightly over 0.5 ms in both lighting conditions. High confidence in this sample, low in attribution. | Add targeted Unity markers only after identifying which stage differs from the fixed route. Preserve all decision and path budgets. Small diagnosis. | No scaling down of actors, cadence or movement. Check probes, actor positions, tasks and allocation counts across the established fixture. Revert if work migrates to later ticks. |
| 5 · Low risk, reduce streaming allocations | Median GC bytes/frame 21,084 on arrival, 17,016 cold and 2,828 on repeat. At 72 Hz the arrival median corresponds to roughly 1.45 MiB/s if sustained. High attribution to workload, unknown split by owner. | Use Unity allocation stacks in a bounded cold approach, distinguish diagnostics, packages, workers and owned calls. Reuse only proven scratch buffers with ownership and capacity limits. Medium. | Likely less GC pressure. Do not retain world references or expand resident memory. Require stable repeated visits and lower owned allocations. Revert individual pools that retain memory. |
| 6 · Low risk, measure one-frame publication | Frontier adoption peak 10.84 ms uphill, partial publication peak 10.71 ms in 2718 storm, pending distant work peak 10.85 ms at night. These are different frames. Medium confidence. | Separate copy, upload and collider costs within the existing terrain budget. Test splitting only long noninteractive work at safe boundaries. Preserve the queue order for ground, dependent vegetation and nearby collision. Medium. | Avoid more pop-in, seams or latency. Compare cold, return, edit, teleport and unload fixtures. Reject if near collision lags, queue age rises or the workload simply moves. Revert the scheduler change. |
| 7 · Low risk, NPC presentation and audio bursts | NPC presentation peaked at 6.72 ms once on return, p99 there 0.236 ms. Release was absent near swim stalls. Low confidence of broad gain. | Check pooled pose updates, visibility and resident sound leases on repeat visits before changing the existing 0.5 s release grace. Small. | Keep full simulation cadence, captions, gestures, obstruction and voice timing. Compare 64 actors and ten repeat conversations with retained handles. Restore prior lease or pose policy on regression. |
| 8 · Architecture, mesh upload | Asset upload or submission may dominate a subset of peaks. No demonstrated broad delay waiting for background meshing. Medium implementation confidence, unknown saving. | Only if order 6 shows an upload bottleneck, prototype bounded Unity writable MeshData batches or Jobs for a measured numeric stage. Keep immutable snapshots and discard obsolete revisions. Large. | CPU and memory may rise, jobs may serialize. Require lower p95 and peak, byte-equivalent fixtures, correct borders and no retained buffers. Drop prototype if it loses. |
| 9 · Architecture, visibility and submission | Visibility p99 1.254 ms on cold return. No isolated evidence yet that draw-call batching is limiting. Low confidence. | Inspect URP batches, material variants, shadow-only casters, foliage and repeated props in Unity Frame Debugger. Evaluate instancing only for repeated meshes with identical materials. Medium. | More batching can worsen culling. Compare both eyes and moving silhouettes, shadows and GPU level at equal scale. Keep existing draw path if gains are below noise. |
| 10 · Optional quality or power tradeoff | Prior face rejection saved ≤0.2 ms. Extra coarsening saved ≤0.37 ms in one view. Level 5 improved some views and did little elsewhere. High confidence to defer. | Keep current MSAA, foveation, render scale, draw distance and population. Consider a quality variant only after the owner approves a controlled A/B. Medium. | Watch text, shadows, wet transparency, foliage and peripheral shimmer. Evaluate battery drain and sustained thermal status at matched starting temperature. Keep 18 chunks and 0.70–1.00 as rollback values. |

### What stays unchanged

Do not force CPU/GPU levels, lower visual settings, adopt spacewarp, change networking cadence or upgrade packages based on these traces. Pack-open GPU p95 was 9.02 / 9.71 ms. Rain and blizzard scenes were inside the sampled GPU budget. No measured case justifies reducing particle quality, NPC count or eye resolution. Treat larger-world capacity as a question for the streaming and allocation tests first. Evaluate physics cooking, audio source limits, replication and additional shader work only with a matching spike in those subsystems.

### Measurement and technical references

- [Unity frame timing](https://docs.unity3d.com/6000.0/Documentation/Manual/frame-timing-manager.html) explains delayed timing results. [Meta metric definitions](https://developers.meta.com/vr/documentation/unity/ts-ovrstats/) distinguish stale frames and application GPU time.
- [Unity job scheduling](https://docs.unity3d.com/6000.0/Documentation/Manual/JobSystemCreatingJobs.html) and [writable MeshData](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Mesh.AllocateWritableMeshData.html) describe potential experiments. No new dependencies are required for this review.
- Retain the raw receipts, logs and CSVs in the local evidence directory. The offline report provides per-section readouts and reproduction scripts. Never include raw logs, owner paths, serials or APKs in a public PR.
