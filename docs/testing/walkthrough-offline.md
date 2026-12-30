# Alpha 56 offline follow-up

This pass starts from `32533ff8` on `fix/alpha56-walkthrough`. The [earlier Quest
measurements](walkthrough-final.md#local-candidate-fc329389) apply to the earlier
`fc329389` Review. Do not transfer those results to a new package.

## Streaming light reach

On the seed 6401 Quest route, the night walk loaded the same 55 columns
before and after the lantern update. Mesh rebuilds rose from 1,486 to
1,746 on `ef0ccc26`. Storm streaming loaded 314 columns, released 30
and went from 4,355 to 4,608 rebuilds. Across the four complete runs
through `77bb4f95`, all 59 storm stale-frame reports fell in the 115
sampled seconds with rebuilds. The other 60 seconds had none. These
one-second totals cannot identify individual submission deadlines.

Loading and retiring a column applied the longest possible light reach
to every source. The search margin grew from 20 to 29 blocks even for
a Staropal Geode with a five-block radius. The index now keeps the
radius with each source through column retirement. Geometry, water and
daylight still refresh every layer of the immediate neighbours. More
distant layers use the same distance test as direct light edits. Mesh
and actor lighting queries skip sources outside the sample region.
Gameplay queries, light profiles, attenuation and view distance are unchanged.

The EditMode replay `GeneratedMineralsOnlyRefreshTheLocalSeam` loads the
55 frontier columns at the end of the walk in a fixed order. It found
2,037 sources. Layer requests before batching fell from 4,055 to 2,160.
All 1,895 eliminated requests were beyond the immediate neighbours.
Across 440 vertical chunks, visual light candidates fell from 112,091
to 25,810. Every discarded source was out of range. Other cases cover
replacement, long-range light removal, negative chunk coordinates,
stake ordering, wall edits and prepared meshes. The final focused suites
passed 281/281 EditMode and 52/52 PlayMode. An independent geometry
check across all 11 profiles found no excluded receiver within range.

The full Unity run passed 3,257/3,257 EditMode and 543/543 PlayMode with
no skips. This includes the three earlier failures for the placement
preview, the last local light underwater and avatar tracking recovery.

### Quest comparison 7191288c

The untraced, automatic-resolution Quest 3 run on 2026-12-30 UTC used
seed 6401 and passed all 12 scenes. Scene averages were 71.98–72.01 FPS,
with at most 0.679% adjusted late intervals and zero missing terrain frames.
The limits are 71.5 FPS minimum and 1% adjusted late per scene. The app
recorded 36,727 frames. The table shows runtime stale counts / seconds
sampled, independently of application timing. There were no sample gaps.

| Scene | Pre-lantern | 77bb4f95 | ef0ccc26 | 7191288c |
| --- | ---: | ---: | ---: | ---: |
| Night walk | 8 / 44 | 8 / 44 | 15 / 43 | 12 / 44 |
| Storm streaming | 9 / 44 | 18 / 44 | 21 / 44 | 13 / 44 |
| Digging | 11 / 44 | 66 / 44 | 15 / 44 | 9 / 44 |
| Underwater | 0 / 44 | 1 / 44 | Incomplete | 3 / 44 |
| First eight | 35 / 352 | 95 / 350 | 66 / 350 | 37 / 349 |
| All twelve | 45 / 498 | 103 / 496 | Incomplete | 52 / 495 |

The same 55 night-walk columns required 1,324 rebuilds, down from 1,746
on `ef0ccc26`. Storm streaming loaded 314 and released 30 again. Rebuilds
fell from 4,608 to 3,894. The peak visual queues fell from 427 to 318 and
from 1,432 to 1,187 respectively. During digging, the active foreground
rebuild p95 was 2.53 ms with a 3.89 ms peak. At 8.986 seconds there were
42 queued updates. The following 4.5-second cycle counted 70 rebuilds
as that queue drained. The final seven cycles counted 28–29 each.

The only two-period app interval was 27.78 ms at 43.775 seconds in the
storm. The preceding row recorded 6.773 ms of garbage collection and
9.314 ms publishing meshes. These markers can overlap. The pre-lantern
storm also had one two-period interval. Underwater peaked at 13.90 ms.
The largest reported burst was five repeats in Pack. GPU clocks and
temperatures varied. One run per build cannot establish the cause of a
specific repeat or guarantee worn comfort.

The Review APK SHA-256 was
`c26978353cceba3d7b4d9eb418db7b9ba434b8a868ab11b440e6674807221fdb`.
The signed in-place update preserved Alpha and pilot hashes. The app
closed and normal proximity sensing and standby were verified. Local
evidence is under `Delivery-50cfb609/Quest-7191288c` and
`Delivery-50cfb609/StreamingStudy-ef0ccc26`.

### Shared terrain teleport targets

A local experiment on top of `7191288c` keeps every cooked collider and
registers it with a shared Unity XRI teleport area. Each area covers at
most four by four chunks at one height. Water and ground stay separate.
The ray must hit a current member of the area when the player releases
the stick. Removing a column or draining a pond drops its mapping immediately.

One [allocation replay](../../scripts/diagnostics/README.md#profile-short-allocation-windows-on-the-desktop)
per version covered the entire 45-second storm. Three main-thread samples
showed 211 new targets before and 40 after. Total allocations in the
samples fell from 5.26 to 3.99 MB. At 42.5–44.5 seconds both runs cooked
60 colliders. The candidate created no new areas in that window.

| Editor measurement | Before | Candidate |
| --- | ---: | ---: |
| Storm columns loaded / collider cooks | 314 / 1,072 | 315 / 1,069 |
| Storm allocation over 45 seconds | 53.21 MB | 48.05 MB |
| Night walk allocation over 45 seconds | 29.03 MB | 27.17 MB |
| Storm peak / total collection time | 6.11 / 14.51 ms | 4.56 / 15.97 ms |
| Night walk peak / total collection time | 3.48 / 6.50 ms | 7.74 / 10.79 ms |

Neither trip recorded empty columns. Stack capture changes timing.
Focused checks passed 63 EditMode and 74 PlayMode cases, including both
replay modes, final ray hit, headroom, deferred collision, unloading,
return and water removal. The full suites remain pending for this candidate.
Raw evidence is in `Delivery-50cfb609/StormAllocations-7191288c`.

### Side-by-side Quest comparison

[Blockiverse Comparison](../../scripts/diagnostics/README.md#side-by-side-hardware-comparison)
uses `dev.ericslutz.blockiversevr.comparison`. The local build label
`0319b9ef-459d26e7` identifies the base commit and the first eight digits
of the SHA-256 of the uncommitted Blockiverse source patch. Packaging
passed 46 EditMode tests, 14 analysis tests and the simulated launcher checks.
The installed APK SHA-256 was
`601fe82848e79a274fe1ebd97c21ba221e8e9a8462fda4916c07580aa35f4ee9`.

One unattended integrated run on Quest 3 used the same 6401 route, 72 Hz,
automatic resolution and diagnostics as the saved Review run. Both passed
12 of 12 application checks with zero missing terrain frames. Comparison
averaged 71.95–72.01 FPS by scene with at most 0.525% adjusted late frames.
Both headset logs covered all measured windows without gaps.

| Measure | Review 7191288c | Comparison |
| --- | ---: | ---: |
| Headset repeats / sampled seconds | 52 / 495 | 48 / 496 |
| Night walk / digging repeats | 12 / 9 | 4 / 5 |
| Storm / shoreline / underwater repeats | 13 / 4 / 3 | 19 / 7 / 4 |
| Route allocation | 178.54 MB | 163.87 MB |
| Total collection time | 61.35 ms | 70.31 ms |
| Storm allocation / peak collection | 56.43 MB / 6.77 ms | 50.03 MB / 2.71 ms |
| Storm collider work | 201.38 ms | 124.22 ms |
| Two-period application intervals | 1 | 2 |

Both storms loaded 314 columns. Review's long storm interval followed a
collection. Comparison recorded 27.78 ms at 44.099 s in the storm and
10.486 s at the shoreline. No collection or new collider cook appeared
in the nine samples around either Comparison interval. The storm still
had 398 queued visual updates. Both shoreline queues were empty. Per-second
repeat counts cannot assign causes to individual frames.

Device temperatures and clock levels differed across this first pair.
The session ended with
Comparison stopped, normal proximity restored and Alpha, Review and pilot
hashes unchanged. Evidence is in
`Delivery-50cfb609/StormAllocations-7191288c/Comparison`.

### Storm and shoreline confirmation

On 2026-12-30 UTC the same two installed APKs each ran once more.
The integrated route is the only installed profile with both moving
storm and rotating shoreline. It preserved the preceding scenes and
warmup, automatic resolution, 72 Hz, seed 6401 and camera paths.
Use the two scenes below for the merge decision.

| Headset repeats / sampled seconds | Saved Review | Saved Comparison | Fresh Review | Fresh Comparison |
| --- | ---: | ---: | ---: | ---: |
| Storm | 13 / 44 | 19 / 44 | 8 / 43 | 19 / 43 |
| Shoreline | 4 / 29 | 7 / 29 | 0 / 29 | 5 / 29 |

Hold the merge. Comparison had more storm repeats in both pairs despite
the temperature order reversing. Both Comparison runs recorded a 27.78 ms
app interval at 44.099 and 44.104 s respectively. The preceding
`PostLateUpdate.PlayerSendFrameStarted` readings were 16.403 and 17.539 ms.
Neither window contained a GC marker. Review peaked below 1.73 ms in this
marker between 43.65 and 44.35 s on both runs. All storms loaded 314 columns.
In the new pair, allocations fell from 56.42 to 50.27 MB and collider work
from 214.57 to 130.11 ms. The timing marker identifies a useful trace window.
It cannot assign the per-second headset repeats to a specific frame.

The fresh shoreline repeats were all in the first eligible second.
The original 10.486 s hitch did not recur. The one fresh long interval on
Comparison was at 0.032 s, before the eligible runtime samples. Comparison
rendered below full scale for 19.43 s versus 5.22 s in Review. Its minimum
scale dropped to 72.6% versus 90.8%. This deeper dip occurred once.
Neither app rebuilt terrain or cooked colliders during the shoreline.
Check the transition and the 20–23 s sightline separately.

All four runs passed all application checks with no missing terrain.
Clock levels varied. The two fresh sessions had no startup pauses,
tracking interruptions or sample gaps. Normal proximity, both apps stopped
and all four APK hashes were verified after each run. Keep the sources
separate pending Eric's decision. Local evidence is in
`Delivery-50cfb609/StormAllocations-7191288c/Comparison/StormShore-20261230`.

### Storm and shoreline frame delivery

On 2026-12-30 UTC the installed Comparison experiment `0319b9ef-459d26e7`
ran once with two short Meta traces. The gameplay diff against Review
was shared XRI teleport registration. Shading, reduced effects, camera
paths and automatic resolution matched. Neither scene establishes that
registration caused the repeats. Keep the shared targets in the experiment.

XR waits aligned the traces to the frame CSV with correlations above 0.99.
In the captured storm interval (14.33 s to the end), three of four reuses
coincided with column adoption. Completion missed source selection by
0.10–0.61 ms across those four frames. Six more reuses belonged to the
transition after the leg. At 20.55 s in the shoreline turn, the compositor
reused a frame as render scale changed from 91% to 82%. The next app frame
targeted the following refresh. No columns or meshes changed there.
Exclude the traced session from performance comparisons.

The first repair `0319b9ef-4770dfae` reads vertical sections once for sky
and fluid border work, prepares an invisible lightning draw, and omits
unused wave and texture calculations. It passed 224 EditMode and 92
PlayMode tests. An untraced 6401 run passed 12 application checks with
zero empty terrain frames. Counts below compare with the fresh pair above.

| Measurement | Review | Comparison before | First repair |
| --- | ---: | ---: | ---: |
| Storm repeats / sampled seconds | 8 / 43 | 19 / 43 | 20 / 44 |
| Storm managed allocation (MB) | 56.42 | 50.27 | 50.18 |
| Storm collider work (ms) | 214.57 | 130.11 | 126.04 |
| Storm column adoption (ms) | 526.60 | 536.21 | 307.98 |
| Shoreline repeats / sampled seconds | 0 / 29 | 5 / 29 | 2 / 29 |
| Shoreline minimum scale | 90.8% | 72.6% | 72.6% |
| Shoreline time below full scale (s) | 5.22 | 19.43 | 19.00 |

All storms still loaded 314 columns. First-five-second rebuilds increased
from 766 to 925 and collider cooks from 674 to 726 versus the preceding
Comparison. These five seconds accounted for 14 of 20 storm repeats by
sample midpoint. The 44.10 s hitch did not recur, but the new marker
recorded no lightning strike. The lightning hypothesis remains open.
The two shoreline repeats were together at entry. The resolution dip
persisted during the demanding water view. Full-route repeats fell from
71 to 61, including 11 to 3 in digging, while night walk rose from 12
to 16 and underwater from 3 to 5. Keep the merge on hold.

Both sessions ended with normal proximity sensing and cold test apps.
The Review, Alpha and private pilot hashes were unchanged. Evidence is in
`Delivery-50cfb609/StormAllocations-7191288c/Comparison/StormShore-20261230/Delivery`.
Use `Trace.md` for timing alignment and `Report.md` for the untraced run.

### Follow-up streaming and water changes

The follow-up patch `0319b9ef-45035c4e` keeps shared teleport targets and
the section reads. On frames admitting columns, ordinary terrain work
stops starting new units after two of the usual three milliseconds. A unit
already running finishes. Reservations preserve progress across frames,
and direct edits can still use the full budget. New frontier surfaces in
the second chunk ring can use the existing two ordered workers. The
immediate neighbourhood, edit flush and existing surfaces retain their
previous scheduling. The Forward shader skips fully faded punctual
lookups and avoids blending and compressing an all-zero local light term.
Light levels, shadow settings and dynamic resolution limits are unchanged.

An intermediate PlayMode run failed `ThePlayersOwnEditNeverWaitsForAWorker`.
With unused frame time, speculative geometry preparation could also pick
up a lighting-only neighbour. It now requires a geometry change. A new
test deliberately leaves budget available after an interior edit. The
original check, the new check and preparation across actual geometry seams
all passed on the final sources. Focused runs passed 298/298 EditMode and
115/115 PlayMode with no skips. See `Headroom/StormShore-E3.xml` and
`Headroom/StormShore-P3.xml` under the delivery evidence folder.

### Follow-up Quest comparison

On 2026-12-30 UTC the separate Comparison APK `0319b9ef-45035c4e` completed
the 12 integrated scenarios on Quest 3, seed 6401, automatic resolution.
Run `df5edb88b27144b99c4ac3db1ffe45d2` matched all 12 legs of both
Review runs, both original Comparison runs and the first repair. No
samples were missing from the measured windows. The slowest leg averaged
71.93 FPS, the highest adjusted late fraction was 0.525%, and no frames
had missing terrain. All application checks passed.

The subsequently adopted [72 Hz criteria](README.md#quest-72-hz-performance-standards)
rate this run monitor. The overall repeat rate was 0.224%. Night walking,
shoreline and Pack reported consecutive bursts of 4, 6 and 4. The earlier
merge hold was lifted for the walkthrough branch. The same gameplay source
was packaged as Review `f4a2a4f6` and verified on installation. Comparison
was then removed. These results belong to the earlier Comparison APK.

| Measurement | Review, later run | First repair | Follow-up |
| --- | ---: | ---: | ---: |
| Storm repeats / sampled seconds | 8 / 43 | 20 / 44 | 15 / 44 |
| Storm managed allocations (MB) | 56.42 | 50.18 | 50.63 |
| Storm collider work (ms) | 214.57 | 126.04 | 130.22 |
| Storm column adoption (ms) | 526.60 | 307.98 | 327.61 |
| Shoreline repeats / sampled seconds | 0 / 29 | 2 / 29 | 11 / 29 |
| Shoreline minimum scale | 90.8% | 72.6% | 70.0% |
| Shoreline seconds below full scale | 5.22 | 19.00 | 19.84 |
| Digging repeats | 27 | 3 | 18 |
| Underwater repeats | 9 | 5 | 12 |
| Night walk repeats | 7 | 16 | 14 |
| Route repeats / sampled seconds | 69 / 494 | 61 / 495 | 80 / 496 |

All storms loaded 314 columns. In the first five seconds the follow-up
rebuilt 639 meshes and cooked 582 colliders. Eight repeats fell in five
one-second bins by midpoint versus 14 in four bins on the first repair.
At the end of storm 229 visuals and zero colliders were queued. Both
queues were empty by the first measured blizzard frame. There was no
recorded lightning strike. The earlier 44 s hitch remains unverified.

Shoreline had five repeats at entry and six in a sample ending at 12.69 s.
The 70% minimum occurred at 10.52 s. No shoreline meshes or colliders
were rebuilt. Digging and underwater each had a maximum app interval
under 14 ms despite higher repeats. Inspect display timing separately
from app intervals. GPU clocks and temperatures differed between runs.
One run cannot establish the cause of the increase.

The presence override was removed, normal sensing was verified and the
Review, Alpha and private pilot hashes were unchanged. Under the delivery
evidence folder, see `Headroom/Report.md`, `All.csv`, `TimingWindows.csv`
and `Checks.csv` for the runs and caveats.

## Nearby mesh preparation ef0ccc26

Review `ef0ccc26` keeps the lighting bounds check and the foreground edit
and collision path. After a dense edit, a spare worker can prepare one
pending adjacent mesh within the existing budget. The usual queue still
selects the next chunk. A new edit invalidates the snapshot, including a
coalesced request. If a valid result is unavailable the foreground rebuild
proceeds without waiting. Focused Unity tests passed 36/36 PlayMode and
123/123 EditMode, including queue order and an intervening edit.

### Interrupted comparison on 2026-12-29

Only the Review package changed. The installed APK SHA-256 was
`dea21cad1f6c6c5e0517e7c3c55fca630a1f9c4241279d096000de9ff75efcab`.
The untraced Quest 3 run on seed 6401 acquired three consecutive 6DoF
samples after one wake. All eight completed scenes met the application
targets at 71.98–72.02 FPS, at most 0.65% adjusted late intervals and
zero missing terrain frames. Each cell shows the runtime stale count
followed by the number of sampled seconds.

| Scene | Pre-lantern | Bounds fix | Prepared neighbor |
| --- | ---: | ---: | ---: |
| Digging | 11 / 44 | 66 / 44 | 15 / 44 |
| Night walk | 8 / 44 | 8 / 44 | 15 / 43 |
| Storm streaming | 9 / 44 | 18 / 44 | 21 / 44 |
| First eight combined | 35 / 352 | 95 / 350 | 66 / 350 |

In digging, the active foreground rebuild p95 fell from 3.97 to 2.49 ms.
Both segment receipts recorded 297 collider cooks. Median GPU time was
9.86 ms on both builds at the most common matched setting (level 4,
545 MHz). The other seven scenes rose from 29 to 51 stale frames, including
scenes with no terrain rebuilds. This single comparison cannot identify
the cause or count individual frame reuses.

The stationary pose check stopped the route during underwater. Focus and
tracking remained active. The receipt does not distinguish an unavailable
pose from a pose outside the allowed displacement or rotation. Normal
sensing was verified on exit. The failed run has no frame CSV. Exclude
underwater, lodge, shoreline and Pack until a fresh approved run completes.
See `Delivery-50cfb609/Quest-ef0ccc26/Partial.md`, `interrupted.json`,
`plain.log` and `Partial.py` in local evidence. Keep this run separate.

## Digging submission trace 77bb4f95

On 2026-12-29 a separate approved desk session on the installed Review
captured 27 seconds of digging on seed 6401. The route completed, the three
APK hashes stayed unchanged and normal sensing was verified on exit. See
the local evidence under `Delivery-50cfb609/Quest-77bb4f95/Deadlines`,
including `Investigation.md`, `timeline.html`, SQL and offline checks.

Of 1,942 complete refreshes, 87 reused the previous app frame ID. In 84
cases the requested frame targeted that refresh. Three targeted the next.
Of the 84, 75 coincided with the second of two consecutive terrain rebuilds.
For these 75, the median time from submission to compositor source lookup
was 7.19 ms, compared with 14.32 ms between edits. Submission to the fence
completion signal took 10.32 ms in both groups. The median signal was
2.82 ms late on the affected second rebuilds and 3.81 ms early between edits.
All 16 detailed rebuild slices overlapped the render thread waiting for
main-thread commands for their full duration.

The trace reported buffer loss. Detailed Unity markers ended around 2.62 s.
XR frame and refresh IDs remained continuous across the measured window.
The instrumented digging leg averaged 70.62 FPS. Keep this diagnostic
separate from the ordinary comparison below. There were 164 stale flags,
including 77 where the source advanced. The one-second stale counts in
the ordinary runs cannot identify individual frame reuses.

The capture did not identify the dirty reason or chunk for each rebuild.
It motivated the nearby mesh preparation change above.

## Lighting read bounds 77bb4f95

The Quest 3 completed the integrated route on seed 6401 in Review
`77bb4f95` with automatic resolution, normal lighting and no casting.
The APK SHA-256 was `1306bfcd0b976c6d9479159bb1a571686e71e316c909cb4e3951f210db3e35ba`.
The receipt matched the new run and APK build ID. The idle headset acquired
three consecutive positional tracking samples after one wake. Normal sensing
was verified after exit. The Alpha and pilot hashes stayed unchanged.

Compared with `b6484fdd`, all eight steady digging cycles dropped from 38
rebuilds to 30 with 28 collider cooks each. The first two edit positions
returned to two rebuilds each and the other seven were unchanged. Rebuild
time over seconds 9–45 fell from 829.2 to 711.5 ms. The full digging leg
had 10 frames with over 4 ms of rebuild work, down from 21.

All 12 application checks passed at 71.99–72.01 FPS, at most 0.617% adjusted
late frames, no multiple-period intervals and no missing terrain. The
compositor reported 103 repeats in 496 sampled seconds versus 108 in 494.
Digging increased from 52 to 66 repeats in 44 sampled seconds, despite a
lower runtime burst maximum of two. Storm streaming rose from 14 in 43 s
to 18 in 44 s. Night walking fell from 16 to eight and underwater from two to
one. These are single captures with different clock distributions. The bounds
fix removed the extra rebuilds. Frame delivery during digging remains open.
This comparison used one desk session. The separate trace above investigates
render submission and display deadlines.

## Lantern follow-up b6484fdd

The completed Quest 3 run used Review, seed 6401 and the same 12 scenarios.
The APK SHA-256 was `f35ad31eb55fc9367cca34daa4a147f44a070282e69eaa08aed1c435a356c12a`.
The interrupted attempt is excluded. Normal sensing was restored. All scenes
averaged 71.98–72.02 FPS with at most 0.617% adjusted late application frames
and no missing terrain. The compositor repeated 108 frames in 494 sampled
seconds. One run per build and a gap in runtime samples limit comparisons.

| Digging over 45 seconds | Baseline 4d7f2aef | First lantern 3e8efc0d | Cache update b6484fdd |
| --- | ---: | ---: | ---: |
| Repeated frames / sampled seconds | 11 / 44 | 71 / 43 | 52 / 44 |
| Frames with more than 4 ms of rebuild work | 1 | 108 | 21 |
| Total chunk rebuilds | 456 | 516 | 516 |
| Rebuilds per 18 actions after second nine | 30 | 38 | 38 |

### Digging investigation

On the 6401 route, removing and restoring the planks at (179, 64, 218)
and (180, 64, 218) queued two unnecessary relights each time. The Lumen
at (182, 67, 213) puts two western chunks in the conservative search.
Their actual light reads included X 147 and 148. `MeshLightReads` folds
columns every 32 blocks, so the edits at X 179 and 180 matched those reads.

A temporary Editor experiment tracked the minimum and maximum X and Z of
all reads before consulting the bit mask. In PlayMode the warmed route went
from 38 rebuilds per cycle to 30 and back to 38 with the check removed.
Collider cooks stayed at 28. All 504 comparisons with fresh meshes passed
across 28 chunks and 18 actions in a separate EditMode replay. The experiment
left the light matrix, render distance and work budgets alone.

The follow-up implements these bounds in `MeshLightReads` and adds regression
tests for both horizontal axes, negative coordinates, true aliased reads and
reused records. The focused Editor checks passed 110/110 in EditMode, including
the comparison replay, and 22/22 in terrain PlayMode. Measure rebuild counts,
rebuild time and compositor repeats separately on Quest. The runtime samples
cannot attribute individual repeats to a chunk or edit.

## Lantern Review 3e8efc0d

The Quest 3 ran the integrated route on seed 6401 in Review. The APK SHA-256
was `8d2fd5a9aedbe62e2c04b4bd2c1ebe7011bba8f382618b2c19139a63727e45b2`.
The installed normal app and pilot hashes stayed unchanged. Normal proximity
sensing was verified after the run. One startup acquired tracking on the desk.

All 12 scenes averaged 71.97–72.02 FPS. None showed a missing terrain column
or more than 0.56% late application frames after clock precision adjustment.
The compositor repeated 119 frames in 495 sampled seconds, up from 45 in 498
seconds on `4d7f2aef`. Digging rose from 11 to 71, storm streaming from 9 to
18 and underwater from zero to five. The only double interval moved from
storm streaming to digging. GPU clock differences and one run per build
limit attribution. See the [follow-up comparison](#lantern-follow-up-b6484fdd).

During digging the rebuild marker exceeded 4 ms in 108 frames, up from one.
Its 95th percentile on active frames rose from 3.67 to 4.27 ms. The follow-up
prepares lamp properties once per bake and reuses occlusion checks only within
that bake. Direct edits record the light probes they used. An edit that moves
a fixture's wick invalidates its full lighting range. Preserve the light matrix,
the route, the frame budget and the existing draw distance when comparing.

For the Editor measurement set `BLOCKIVERSE_LAMP_BENCH=1` and run
`RepeatedCampEditsRestoreTheSameLighting` in EditMode. Compare the 300
timed bakes after warmup, including the color digest. This uses a smaller
generated camp. Editor latency cannot establish Quest frame delivery.
`MovingTheWickUpdatesSurfacesAcrossTheSeamEvenBehindTheEdit` compares the
incremental result to fresh meshes after adding and removing wall support.

With graphics enabled and `BLOCKIVERSE_MESH_REVIEW` set to an output folder,
`RenderLanternRefuelingAcrossMountHeights` exports Unity pose captures. Set
`BLOCKIVERSE_REFUEL_MOTION=1` for the whole sequence. Verify that the right
hand holds the flask throughout and the stream enters the cap. The refill
is authoritative at tick 44 of 60. Inspect a ground mount, low and high posts,
a wall and a hanging Lantern. The timing route alone does not prove that
the player saw these actions or that a guest observed them in sync.
## Findings and regression coverage

| Area | Result and repeatable check |
|---|---|
| A67, moon | Full moon previously used the sun's falloff. All phases now use the same outer disc. The phase changes the illuminated portion. `LightingCyclePlayModeTests` checks both eyes, center and 30° off axis, a two-pixel limit, all eight phases and the real sky at midnight, 01:26 and 05:30. It compares the veil with the cloud mesh, an opaque deck with and without the halo, a camera sweep and a roof with foliage. |
| A01, A59, N05, timing | Short desktop replays and a five-minute autosave investigation are described below. Keep population limits, collision deadlines, the render horizon and the crop schedule intact. |
| A15, A24, A31, A33, A37, A42, A51, A56, R02–03, R07, R11, R25, R36, N02, N20, controls | Cover both wrist directions, near and normal reach, dismissal, deliberate handoff, Pack dragging and Equip, keyboard handoff on a real overflowing viewport, tracking interruptions and smooth turning with head offset. Exercise both grip inputs through release and recovery. The SDK drives the visible hand. Only worn review can settle its appearance. |
| A39, A65, R23, R32–33, R40, N03, light | Skip the punctual shadow sample when the direct contribution is zero. Shift some directional light to diffuse fill with water depth. Keep the original sun speed, day length and dry lighting. The natural underwater view can lack a moving shadow. A second controlled post uses the real submerged material. Check hard and filtered modes with Nell and a Tuftback casting separately. |
| R44, N09–13, paths | A rise at a shared join could lose its only stair. Check seed 6401 around (177,64,210) and (177,65,211). Reserve level landings and resolve conflicting descents across the network. Walk both directions using the player capsule, without increasing the step limit. Test deck exits from brine and freshwater. Footsteps read the path finish unless a cover such as snow or water takes precedence. Generate a fresh world. |
| A20, R34, N04, N06, N08, sound | The digital listener test compares an unobstructed hearth tone with a passing actor, a wall and a reopened path. Keep the existing recordings. Use the signed wingbeat for the Sailbill's repeated downstrokes. Preserve the movement sound phase through a model detail change and reset it when a different animal takes over. Verify hostile gestures, huffs, swim strokes, wingbeats and interruptions. |
| A03, A12, A61, A63–66, R35, R41–42, water | Compare bank removal, roof removal and drainage across a chunk boundary for both fluid families. Test the path columns beyond the first submerged block, surface transitions, real waterfalls, resource support, air recovery and swim sprint with release. Keep the approved gentle sink. |
| A07, A21, A27–28, A30, A46–47, R04, R14–23, residents | Mara's schedule allows sleep at 12:57. Reserve the full sleeping footprint even when a mat occupies one voxel. Release it on edits. Sample light at both ends of the bed and above them. The blizzard fixture and side-light cases test plausible causes. They do not identify the furniture from the original recording. Also exercise resident tasks, tools, cape, slope and rest poses. |
| A44, R10, drops | The host resolves walls, diagonal corners, stairs and resting contacts before animating a bounded roll. Process stable bases before falling items, preserving IDs and ordering. Check one and nine occupied sites, ceiling clearance, partial pickup, a retry after space opens, persistence and transfer. Walk-over keeps both hands. |
| N14–19 and general regression | Check all 27 converted Grove plant and growth entries plus three ground items under warm and cool light at both detail levels. Keep other packs' artwork. Retain weather, Pack, crate, recipe, recalibration, teleport, comfort and survival checks in the combined suites. |

## Moving wrist control

A left-hand pointer was 1.60 mm away from the moving right wrist button
in the first full PlayMode run. Its cached collider contact could predate
the latest document pose. The shared input bridge now resolves the point
on the live plane of the same XRI target for pointer and drag, then updates
the mark after late placement without dispatching input again. The test
deliberately moves the panel 12 mm in depth after the initial sample,
then off the ray. Both hands retain the 1 mm and one-pixel limits.
Synthetic projections complement live OpenXR matrices when available.

## Timing investigation

On `fc329389`, the 180.555 ms night interval follows a 184.018 ms
Unity loop. Frame start accounts for 135.373 ms and graphics job completion
for 36.309 ms. The 36.647 ms job wait overlaps those measurements. The
41.667 ms underwater interval has a neighboring 47.394 ms loop with 33.913 ms
at frame start. Neither has a collection at that point. The desktop replay
did not reproduce the night pause. A timestamp in the player loop cannot
identify which render thread or runtime condition held it up.

The auto-save cadence aligned with the Pack and blizzard peaks. Capture
now freezes block changes and state-only cells into a contiguous buffer.
The writer resolves IDs from a captured registry and builds the existing
region format. An inspection copy cannot mutate the queued save. Compare
the same 11,632 synthetic cells with the reference path and check unloaded
frontier edits, late join and save parity. The lodge peak still needs its
own attribution.

The [desktop allocation replay](../../scripts/diagnostics/README.md#profile-short-allocation-windows-on-the-desktop)
also found XRI growing its collider and interaction tables during storm
streaming. It did not establish a frame miss from that growth. Do not remove
working teleport surfaces. If this recurs with a stall, check registration
on return trips, late collider completion and relocation before changing it.

### Night walk, swimming and digging

On `eb232210`, seed 6401, all 22 sections met the FPS and adjusted late-frame
thresholds. The night walk still recorded 180.547 ms at 41.861 s and swimming
41.673 ms at 17.608 s. The preceding Unity loops spent 130.527 and 33.708 ms
respectively in `PostLateUpdate.PlayerSendFrameStarted`. The night loop also
spent 36.374 ms finishing graphics jobs. No collection accompanied either pause.

A rendered Editor replay put the last visible local light near Z 291.75 at
night and Z 182.88 underwater. URP can switch off pixel lighting on mobile XR
when the last light leaves view. Voxel Lit now uses uniform branches for
pixel lights and local shadow availability. The Android Vulkan compiler
produced one program per tested material and main-light setting across these
switches, previously three for locally lit surfaces. Keep the directional
shadow quality, per-vertex layout, fog and light limits unchanged. A pipeline
switch is the leading hypothesis. The desktop replay cannot attribute time
inside the Quest driver.

Digging produced 63 compositor repeats in 44 sampled seconds, up from 40,
with a maximum burst of three. Mesh rebuild counts were similar at 3,554
and 3,557. The current change restricts redundant lighting work. Synchronous
relights record the cells and sky columns read by the published mesh. A
revision mismatch, an evicted entry, a change to a light or its immediate
shell, and direct geometry requests keep the conservative rebuild path.
The 54-step seed replay skipped 779 of 1,032 requests and matched fresh
vertex colors for every skipped mesh. The replay measures queue work.
It cannot establish a change in compositor repeats.

The focused runs passed 98 EditMode and 59 PlayMode checks, including a
temporary Android Vulkan comparison. The permanent checks include
`LastVisibleLampAndShadowCasterDoNotSwitchVoxelPipelines` and
`RepeatedDiggingSkipsUnrelatedRelightsButStillTracksBlockedAndOpenRays`.

### Quest comparison on 24a224ff

The 29 December UTC desk run compared `24a224ff` with `eb232210` on the same
Quest 3. Seed 6401, automatic resolution, no casting, same 12 integrated
scenarios in order. The run ID was `521dd90513d4484baa83e21580bdbe28`.
The receipt matched APK build GUID `8683590e50124bb4aa55ca767b211790`.
All sections met the limits at 71.93–72.02 FPS and 0.46–0.71% adjusted late
intervals with zero missing columns, startup pauses or runtime sample gaps.
The headset began at 41°C versus 35°C earlier. Thermal status remained
normal. Proximity was restored. Alpha and pilot hashes stayed unchanged.

| Scenario | Earlier → current | Interpretation |
|---|---|---|
| Night walk | 180.547 → 13.902 ms peak, 23 → 8 repeats, longest burst 14 → 2 | Passed this run. Peak at Z 290–293 was 13.891 ms at full resolution. |
| Swimming | 41.673 → 41.662 ms peak, 6 → 7 repeats, longest burst 4 → 5 | Open. At 17.247 s near Z 182.61 the preceding 44.488 ms loop included 32.655 ms at frame start, without a collection or terrain rebuild. |
| Digging | 3,554 → 930 rebuilds, 595 → 593 cooks, 63 → 55 repeats in 44 sampled seconds | Partial. Burst stayed at three. A 27.778 ms interval followed a 19.150 ms loop with 3.004 ms of collection and 3.665 ms rebuilding terrain. |
| Storm streaming | 32 → 9 repeats, one → three 27.778 ms intervals | Watch app timing separately from compositor delivery. |

The run compared only integrated scenarios. Recheck swimming with render
thread and GPU submission timing around Z 181.5–184.5. For digging, correlate
repeats with collection and frame delivery before further mesh changes.
The single comparison cannot isolate clock changes or demonstrate stability
across runs.

### Digging and underwater follow-up

On the seed 6401 digging replay, a sky probe below an intact roof was
recorded as depending on every cell above it. The light map already knows
both heights of the opaque roof. Check the recorded cells between the
lower affected height and the edit, inclusive. Walls on a light ray
still invalidate the edited cell. Keep the conservative path on a missing
or stale record and for lamp changes. Resolve each loaded ray cell once,
including the distinction between unloaded edits and loaded air.

An edit to a solid also used to queue water and plant targeting colliders
even if their geometry stayed identical. Reuse requires the assigned mesh,
exact vertices and triangle order, and no outstanding or cancelled work
for that layer. Still refresh fluid appearance and foliage visuals.
A pending shape change, a new target, and a change to a triangle take
the normal collision path. The edit, mesh and collider budgets are unchanged.

The PlayMode replay used a loaded patch around camp, 54 requests and 48
actual edits. Against the renderer from `24a224ff`, rebuilds fell from
253 to 112 and collider cooks from 168 to 84. All 54 dig and refill
steps matched both edited chunks' mesh and collision streams. Separate
fresh builds checked vertex colors on all 920 skipped requests out of
1,032 conservative requests.

The longer camp replay used a viewer at (180.5, 66.7, 216.5) and a
ten-chunk view. For 180 requests, 160 edits produced 799 → 322 rebuilds
and 560 → 280 cooks. Median initial call time was 1.335 → 1.296 ms
and p95 was 1.509 → 1.439 ms. Both versions reported zero measured
thread allocations in those calls. An earlier viewerless test had an
18.555 ms first edit. Thirty fresh first edits with the camp viewpoint
had peaks of 6.607 → 7.818 ms.

The uncapped Editor used more ticks to finish the collision work.
Timing until both queues cleared showed a shorter median, 8.61 → 5.30 ms.
Allowing the remainder of a 72 Hz period before each Editor yield gave
34.57 → 30.28 ms median and 56.02 → 37.39 ms p95. Eight edits took an
extra tick, 41 took fewer and 111 matched. No edit spent more ticks
waiting for visual work. Both versions took six updates to empty the
queues on the first edit. The timing fixture adds no waits to the game.
These local tests cannot measure compositor delivery.

In the `24a224ff` run, 53 of 55 digging repeats fell outside the
one-second bin containing collection. The second with the most rebuilds
had no repeats. The profiler also recorded 23 gaps above 18 ms between
successive wall-clock samples, all with terrain work. The compositor
samples cover one second each. They cannot link a specific repeat to a
specific Unity frame.

The old renderer matched the headset's rebuild count in 173 of 179
complete interior edit windows. Five windows contained 124 additional
rebuilds around a simulation tick with a 2.725 ms crop check. One other
window contributed seven. Similar queue jumps accompanied growth in
stationary scenes without digging. The device total of 930 included this
simulation work. Compare full receipts with full receipts and isolated
replays with isolated replays.

After the original 222 ms swim stall, eleven archived seed 6401 captures
each had one 41.66–41.68 ms interval near Z 182.47–183.23. A rendered
Editor replay crossed the last local shadow near Z 182.70. Disabling
that shadow briefly in a controlled replay moved the keyword transition
to Z 182.13. Unity tracked 13 new variants. Toggling just the punctual
caster keyword produced identical Android Vulkan forward programs in
all 160 tested combinations. Standard URP Lit did produce different
programs as additional lights and their shadow atlas switched. The
fallback avatar uses that shader in the Editor. No driver stall or
specific shader has been confirmed on the device. For all 13 entries in
the controlled transition, Unity returned the same Android Vulkan bytes
as a previously observed entry for that shader and pass. The mobile XR
renderer can still take a different path when the local light count hits
zero. The last logged local avatar stage in the desk runs was waiting
for controller tracking. Check which avatar actually drew in the trace.

Across all 12 archived swims, including the original stall, the longest
XR update 8–46 samples after the slow loop occurred at offset 34. That
sample's application interval stayed near 13.89 ms. Record this separately
from the initial stall. The follow-up wait also appeared after the earlier
night-walk stalls at offsets 34 and 35.

The [diagnostic route](../../scripts/diagnostics/README.md) used
`--mode integrated --graphics trace` for attribution. A separate untraced
run compared all twelve scenarios against `24a224ff`. The receipts are
under `Implementation/Delivery-24a224ff`.

### Quest comparison on 50cfb609

The 29 December UTC control is the untraced seed 6401 integrated run
`4fa1404395464991b92d2fba41d2bea1`. Its Review APK SHA-256 starts with
`cefd932ada6d`. All 12 scenarios cleared 71.5 FPS and 1% clock-adjusted
late frames with no empty terrain columns. Digging fell from 930 to 456
mesh rebuilds, 593 to 298 collider cooks and 55 to 16 repeats over 44
sampled seconds. The night walk peaked at 13.897 ms. Keep both as controls.

Underwater still reached 41.667 ms. The separate graphics run
`20158aa38621440581a43aac816219b3` showed fallback hands and one new Lit
state when the last additional light left view. The render-thread wait
was 33.91 ms. Direct pipeline creation timing was unavailable. At a fixed
shadow mode the tracked avatar now uses one compiled URP Lit program
across two fog modes, zero or more pixel lights and palm emission. The
render test checks 12 combinations against stock Lit, including the actual
property block used for local hand lighting.

Storm streaming showed 11 repeats in 44 sampled seconds, up from 9 in
43. A 27.78 ms interval recurred near 5.4 seconds in all five recent runs
beside a 9.1–12.5 ms leaf check. Loading now excludes leaves proven to be
supported by logs in their own column. Uncertain leaves keep their original
tick. Removing a trunk still marks its canopy. Tests cover exact change
order, dense builds, persistence, column unload, negative coordinates and
the core seam.

The runtime reported a maximum of 15 in a one-second sample with only two
repeats. The preceding sample contained 13. Synchronous CSV export between
scenes may have contributed. Scenario and integrated routes now defer frame
CSV formatting until measurement has ended, with bounded storage and the
original time windows. Keep the raw runtime maximum and
repeat count separate. Compare every scene, including the small fluctuations
at night camp, blizzard and Pack. Those three had no long app intervals.
Preserve autosave and weather.

### Review candidate 4d7f2aef

The corrected Review source `4d7f2aef` passed 3,208 EditMode, 535 PlayMode
and 160 Meta XR Simulator checks, with no missing or skipped tests. The
full PlayMode and simulator runs matched Unity's reference colors in all
12 cases. The synthetic 195-column replay reduced the median decay tick
from 3.582 ms to below 0.001 ms with some extra work per incoming column.
Editor timings varied, including a 9.995 ms outlier in one column. Check
the actual Quest frame delivery before calling either hitch fixed.

The isolated Review APK has build GUID `f90cbe1efc204626a5c716120b70d821`
and SHA-256 `950845d66fe9806833112227ba4e783cce183413091039aa8ca7f220ef495cdf`.
The package ID, signer, version, permissions and boot configuration except
for build identity match `50cfb609`. The Android build verified the packed
shader and its multiview shadow variants.

The local evidence is under `Implementation/Delivery-50cfb609`. Keep
the prior control in `Implementation/Delivery-24a224ff/Quest-50cfb609`.
The installed candidate's receipts are in `Quest-4d7f2aef` under the new
evidence folder. All 12 untraced scenarios passed on seed 6401 at automatic
resolution, 71.98–72.02 FPS, under 0.68% adjusted late and zero missing
columns. Run `daf4446c4a8a491da4cd564e971b1633` recorded 45 repeats in
498 sampled seconds versus 54 in 496. Pack rose from three to six.
Digging retained 456 rebuilds and 298 cooks with 11 repeats versus 16.
Storm dropped from 11 to nine. The previous 5.4 s leaf spike cleared.
One 27.78 ms interval at 44.44 s followed 7.34 ms of collection.

The first trace lost its USB log. The approved rerun
`b7a0d007919844988b737f12d887dc22` completed all 12 scenarios. Underwater
peaked at 13.900 ms traced and 13.898 ms untraced versus 41.667 ms before.
At the last lamp the graphics state count held at 24 and the render-thread
wait peaked at 1.325 ms. Direct pipeline timing was unavailable. The trace
had two 27.78 ms digging intervals and one in storm. Keep the untraced
run for comparisons. These results do not establish worn acceptance.

## Software results

The combined graphics run on 28 December passed 3,201 EditMode, 530 PlayMode
and 159 Meta XR Simulator cases. The simulator repeats selected PlayMode
cases. No cases were skipped or removed compared with the archived
`8854b98a` lists. The simulator runtime was active, but the camera under test
did not supply stereo matrices. The two-eye alignment measurements used the
58 mm and 70 mm off-centre projections. Real eye delivery remains open.

The 11,632-cell save fixture recorded 11,638 allocation events for the
old capture and 11 for the new one. The regular 18-animal and peak 22-animal
shoreline steps had 0.0822 ms and 0.0788 ms 95th percentiles in the final
run. At 64 actors the daylight result varied from 0.4565 to 0.6443 ms
across the three full Editor runs. Keep the 0.5 ms stress target open.

For the same small solar step, filtering reduced the squared RGB difference
by 10.91% on land, 62.29% in the lodge and about 53% on the controlled
submerged post. The natural pond showed almost no change. These comparisons
isolate filtering in the Editor. They cannot establish Quest cost or comfort.
Keep the local receipts under `Implementation/Offline-32533ff8` with the
earlier device evidence.

### Shadow comparison on 4d7f2aef

Run `3eeb08ce9ab2484dae6368690352ec18` completed four 12-second views
at full scale on seed 6401. The camp used hard then soft shadows. The shore
reversed that order. All four reached 71.998–72.061 FPS with at most 0.694%
adjusted late and no missing columns. Normal sensing was restored and all
three APK hashes matched. See `Quest-4d7f2aef/shadow.md` and `shadow.json`.

At camp, GPU level 4 and 545 MHz yielded eight hard and five soft samples.
Median soft cost increased by 0.630 ms against a 0.5 ms budget. Presented
actors changed from 11 to 13. Shore had no common GPU clock, so its raw
1.200 ms difference cannot isolate filtering. All four end snapshots had
zero NPC casters. These results leave the cost target open. Sun speed,
shadow settings and game code are unchanged.

## Remaining acceptance

1. Keep the untraced run as the delivery control. Monitor Pack repeats and
   the isolated storm and digging intervals. Both integrated runs are done.
2. Before another GPU comparison use a controlled fixture with a fixed
   crowd and active casters. Match the sun, camera, scale and GPU clock.
   Record foveation at both render scales. Keep the 0.5 ms budget.

3. Group checks in one approved desk session when possible. Wake once.
   Allow up to 30 seconds for initial readiness without input. Stop on a
   persistent boundary prompt, subsequent tracking loss, movement, suspension
   or focus loss. Restore normal sensing at exit.
4. Keep worn comfort, thumb contact, haptics, audio balance, shadow distraction
   and lens appearance open. Do not ask anyone to reproduce double vision or
   dizziness. A34 needs another headset. Combat, death, respawn, threatened
   sleep and directional warnings retain their separate walkthrough.

N01 is excluded. Ambient human reactions remain on hold. Keep the ordinary
Alpha and private pilot intact. No migration, release or publication is part
of this pass. For the later public notes, include the path and footstep
changes, moon and water lighting, sleeping spaces, drop contacts and wing sounds.
