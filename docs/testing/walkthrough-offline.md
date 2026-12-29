# Alpha 56 offline follow-up

This pass starts from `32533ff8` on `fix/alpha56-walkthrough`. The [earlier Quest
measurements](walkthrough-final.md#local-candidate-fc329389) apply to the earlier
`fc329389` Review. Do not transfer those results to a new package.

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
For the next approved verification use one cold `integrated` run, seed
6401, casting off, automatic resolution, same scenario order. Compare the
individual intervals at the crossings and the digging repeats, longest
burst, rebuilds, cooks, GPU level, resolution and missing columns. Check
all other sections for regressions before drawing conclusions from averages.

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

## Remaining acceptance

1. For the next separately approved Review session, build from a clean tree
   and verify its identity. Reuse the known route and feature scenarios with
   casting off. Capture the render and main threads around the night walk
   near 41.9 s and swimming near 19 s. Include a normal autosave interval.
   Check Pack, lodge, storm, blizzard and digging. Compare repeats and burst
   length, as well as app FPS ≥71.5, late frames ≤1% after timer precision
   and zero missing terrain columns. Retain strict counts.
2. Match crowd, nonzero casters, sun, view, render scale and GPU clock for
   camp and shore. Keep the 0.5 ms incremental shadow budget. Record the
   foveation setting reported by the runtime at both render scales.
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
