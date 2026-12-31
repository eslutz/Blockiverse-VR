# Art and audio acceptance

## Rebuild and check the art

1. Run `python scripts/art/generate-art-assets.py --grove-only`. The generator
   combines the unchanged Enhanced sources with the recipes in
   `scripts/art/grove_tiles.py`. Use `python scripts/art/test_grove_tiles.py` to
   check all 100 source images, atlas pixels, GUIDs and archive exports.
   `python scripts/art/prepare-block-texture-sets.py --atlas-only` rebuilds all
   five authoring sets. Check the resulting diff before accepting regenerated files.
2. After geometry or tile changes, run **Blockiverse → Art → Render block
   inventory icons** in Unity. Inspect the inventory, belt and held model together.
3. Run `python scripts/art/export-archived-packs.py` and extract the four ZIPs
   in `TestResults/Unity/ArchivedPacks` into one empty directory. Each pack has
   its own subdirectory, manifest and 97 PNGs. In v1 each flowing liquid shares
   its source tile. The three independent flow studies remain in the art sources.
4. Set `BLOCKIVERSE_ARCHIVE_REVIEW` to that directory, `BLOCKIVERSE_MESH_REVIEW`
   to an empty output directory and `UNITY_EDITMODE_NOGRAPHICS=0`. In an isolated,
   graphics-enabled project with no open editor, run
   `bash scripts/unity/run-tests.sh --results-name Grove` with the desktop XR
   simulator configured. Check both XML reports. Expect 97 OBJ meshes and 10
   preview stills in the mesh directory and 141 views in
   `TestResults/Unity/GroveHeld`. Confirm a legacy selection falls back to Grove
   while its archive is absent and picks up the matching installed archive
   without replacing the saved ID. See the [pack format](../game-design/rulesets/voxel_texture_pack_format.md).
5. Keep the Unity import target fixed for byte comparisons. The original held
   renders use the Linux standalone target in the Windows editor. Android
   imports can give the same silhouette with small color differences. Use
   the same target to separate changes in the models from import differences.

## Record the Workshop

Use an isolated copy of the project with the same player settings and URP
assets. Copy `scripts/unity/review/BlockiverseWorkshopReview.cs` into its
`Assets/Blockiverse/Tests/PlayMode` folder for this capture only. Set
`BLOCKIVERSE_WORKSHOP_REVIEW` to a new absolute output directory. Set
`BLOCKIVERSE_WORKSHOP_MOVIE=1` for 1152×720 JPEG sequences at 30 fps. Omit that
variable for PNG stills. Leave `BLOCKIVERSE_WORKSHOP_FILTER` empty for all scenarios,
or select any of `freshwater`, `brine`, `emberflow`, `shelf`, `lights`, `carry`,
`pool`, `dip`, `flood`, `cycle`, `signal` and `canopy`. Run the following from that copy.

```sh
bash scripts/unity/run-tests.sh --platform PlayMode --filter BlockiverseWorkshopReview --results-name Workshop
```

Keep the capture fixture and its generated meta file out of the normal suite.
For the earlier view, the December 14 comparison uses Enhanced with the
`528b7c1` mesh builder, voxel shader and input include, and particle mask in
a separate test copy. The builder needs the partial class declaration and
the mask enum needs the extra Flame and Foam entries for compatibility.
`BLOCKIVERSE_PREVIOUS_ART=1` selects the older staging in that copy. Merely
switching packs in the new game retains the new geometry and fluid behavior.

These clips use scripted cameras and fixed lighting. The carry view shows the
light and item in motion. The six-second dip lowers the torch and lantern
through the same pool. Each frame checks the light against the height of its
socket. Check that the wet wrapping turns dark without changing the silhouette
or another player's dry torch. Inspect the flame before immersion, underwater
and after lifting it out. Verify one ring on each crossing, no extra rings
while hovering and no relight until the wick clears the water by 6 cm.
The separate first-person capture below exercises the Boot scene. Clip
cadence does not measure headset speed.

In movie mode, `cycle` runs a shared 12-second camera and inlet sequence
separately for freshwater, brine and Emberflow. The inlet opens on frame 12
and closes on frame 192. Compare their maximum reach on the bed (8, 6 and 4
cells respectively). Each run checks the active fall, unsupported film,
empty channel and particle cleanup. The earlier seven-second freshwater
example keeps its original timings.

The **Flow speeds** chapter in the local Workshop uses
these measured times from the three December 14 recordings. Landing starts
at inlet opening. Drainage starts at cutoff and ends on the first dry frame
after the last wet frame on the centerline. Reach includes the landing cell.

| Liquid | Step | Landing | Reach | Drainage |
| --- | ---: | ---: | ---: | ---: |
| Freshwater | 0.25 s | 1.10 s | 8 cells | 1.10 s |
| Brine | 0.30 s | 1.40 s | 6 cells | 1.40 s |
| Emberflow | 0.60 s | 2.60 s | 4 cells | 2.60 s |

The simulation clock runs at 20 ticks per second. Other heights, terrain
and start ticks can change the measured times.

The six-second `flood` study raises two layers of water at frame 48 and
drains them at frame 120. It checks the two placed lights and torch sound
source on every frame and the visible particles before, during and after
immersion. The comparison uses the earlier Grove lighting code with
`BLOCKIVERSE_EARLY_WICK=1` to assert its stale point light. Leave this
variable unset for current runs. It changes the expected result only.

For `signal`, compare the same Spark Flare in a blizzard outdoors and under
a roof. The fixture advances the host at 20 ticks per second for two 47-second
recordings. Check both are lit at first, only the sheltered one remains
after 33.75 seconds, and both are gone at 45 seconds. Check the empty cell,
zero spent fuel, light removal and particle cleanup. Only the outdoor camera
uses the local snow effect.

The 24-second `canopy` replay uses the original study’s 7×7 turf patch and
3×3 leaf crown on a freezing plateau. The fixture targets those columns
directly through the host’s settlement and thaw methods, so it demonstrates
depth and shelter without waiting for random sampling across a world.
Revisit each column every five seconds during snowfall. After three passes,
check a fourth attempt cannot add another layer. Switch to clear weather
and condense the thaw to two-second steps. Check the open and sheltered
cells, emission and particle cleanup. The studio stills stay available
below the replay in the private gallery.

### First-person placement

Copy `scripts/unity/review/BlockiverseLightWalkReview.cs` and its sibling
`BlockiverseStereoCapture.cs` into the isolated PlayMode test assembly. Set `BLOCKIVERSE_LIGHT_WALK` to an empty
absolute directory and `BLOCKIVERSE_WORKSHOP_MOVIE=1`. Run once with the
default right hand and again with `BLOCKIVERSE_LIGHT_WALK_LEFT=1` and a
fresh output directory and results name.

```sh
bash scripts/unity/run-tests.sh --platform PlayMode --filter BlockiverseLightWalkReview --results-name LightWalk
```

This fixture stages the room and inventory in Boot. It feeds simulated poses,
grip and trigger events through Unity’s Input System. It verifies the hit
block and normal, preview bounds, one press per item, the spent stacks and
the two live emitters. A stationary camera at the player’s eye records 240
1280×800 frames at 30 fps. The two angled views use a spectator camera after
placement, with the bench removed and the supports changed. Run with the
world’s normal collider and lighting budgets outside the initial room setup.
Leave this fixture outside the project for the regular tests and player build.

The comparison shows the first Grove preview with an opaque placement cube,
then the translucent shape at the same point in each replay. The wall and
ceiling comparisons show Grove before and after the brackets. These views
are independent of the earlier Enhanced versus Grove artwork comparisons.

### Check the original silent Workshop clips

For a new recording use the [stereo workflow](#compare-tool-surfaces-and-capture-stereo-sound) below.
To reproduce the earlier comparison, encode the original Unity frames at 30 fps. Convert the full-range JPEG
sequence to limited-range BT.709 and tag the output explicitly. The first
version played correctly in a file decoder, but Edge clipped the brightest
snow and crushed shadows around the torch. For the RGB first-person captures,
use `%04d.png` and omit `:in_color_matrix=bt601`.

```sh
ffmpeg -n -framerate 30 -i %04d.jpg -an \
  -vf 'scale=in_range=full:out_range=limited:out_color_matrix=bt709:in_color_matrix=bt601:flags=accurate_rnd+full_chroma_int+full_chroma_inp,format=yuv420p' \
  -color_range tv -colorspace bt709 -color_primaries bt709 -color_trc bt709 \
  -c:v libx264 -preset medium -crf 14 -g 30 -movflags +faststart review.mp4
```

Compare a browser screenshot at native size with the same frame from Unity.
On canopy frame 405, check the blue flecks on the snow, the shaded trunk
and the sky. Check the dry and submerged frames in the dim room separately.

### Compare tool surfaces and capture stereo sound

Use an isolated project with graphics and audio enabled. Keep all capture
fixtures outside the normal Unity project, unfiltered suites and player builds.

1. Install `BlockiverseFacetReview.cs` from `scripts/unity/review` in the isolated
   EditMode test assembly. Set `UNITY_EDITMODE_NOGRAPHICS=0` and
   `BLOCKIVERSE_FACE_REVIEW` to a fresh absolute output directory. Run
   `bash scripts/unity/run-tests.sh --platform EditMode --filter BlockiverseFacetReview --results-name Faces`.
   Compare the 330 images with the same run on the previous artwork at the
   same import target. Also compare the primary tile or material atlas and
   64 px inventory icon for all 55 items.
2. For stage footage install `BlockiverseWorkshopReview.cs`,
   `BlockiverseImpactReview.cs` and `BlockiverseStereoCapture.cs` in the
   isolated PlayMode assembly. Set `BLOCKIVERSE_WORKSHOP_MOVIE=1`,
   `BLOCKIVERSE_WORKSHOP_REVIEW` to a fresh absolute path and leave
   `BLOCKIVERSE_PREVIOUS_ART` and `BLOCKIVERSE_WORKSHOP_FILTER` unset.
   Run `bash scripts/unity/run-tests.sh --platform PlayMode --filter BlockiverseWorkshopReview.SoundTakes --results-name Impacts`.
   The optional filter accepts comma-separated names from this table.
3. For [first-person placement](#first-person-placement) keep the stereo
   helper with the Boot fixture. The right-hand run also creates live
   brine and Emberflow pools. The left-hand run repeats placement only.
   Check `sound.txt` for ignition, placement and pop events. An
   `offscreen` prefix identifies the Unity frame outside the recording.
   The other entries use the zero-based frame in the named video. In
   `settle.txt` check the separate release times after each source removal.
4. Remove the opt-in fixtures from the isolated project before the normal
   suites and clean build. See [environment checks](environment.md).

| Recording | Duration | What to check |
| --- | ---: | --- |
| torch, campfire, carry | 6 s each | The flame reaches above the body. A carried flame follows the moving wick and rises vertically. |
| freshwater, brine, emberflow | 8 s each | Four open edges. Reverse view at 3 s, overhead at 5 s. Look for the different wet and hot landings. |
| curtain | 8 s | Two columns against a wall. Two front edges and two ends. No internal seam or back spray. |
| crossing | 11 s | Start dry, open water and hot sources, close water first, then the hot source. End with silent impact buses. This stage excludes the separate shore bed. |
| interaction | 8 s per hand | Placement and ignition audio from Boot. |
| falls | 8 s | Reduced Particles from 3 to 5 s with sound on. After recording, submerge the simulated head and surface. Pause, resume and remove each supply. Confirm the quieter molten shore returns. |

`AudioRenderer` supplies 48 kHz stereo float PCM in the review runs. Check
the actual mixer rate in the capture log. Each captured frame advances
audio by the same time as the image, independent of file encoding speed.
Verify that peak amplitude is below one and duration differs by at most
one mixer buffer. Trim padding at the end only. For a 240-frame take at
30 fps and 48 kHz, encode 384,000 sample frames per channel.

```sh
ffmpeg -n -framerate 30 -i freshwater/%04d.jpg \
  -f f32le -ar 48000 -ac 2 -i freshwater.f32 \
  -vf 'scale=in_range=full:out_range=limited:out_color_matrix=bt709:in_color_matrix=bt601:flags=accurate_rnd+full_chroma_int+full_chroma_inp,format=yuv420p' \
  -color_range tv -colorspace bt709 -color_primaries bt709 -color_trc bt709 \
  -c:v libx264 -preset medium -crf 14 -g 30 -movflags +faststart \
  -af 'apad,atrim=end_sample=384000' -c:a aac -b:a 192k -t 8 freshwater.mp4
```

Use the PNG conversion above for Boot. Decode the final videos, compare
short-window levels to the raw recordings and check the peak of each
staged pop against its frame number. Check playback with audio in a browser.
The private player offers a listening boost. Its encoded gains are 14 dB
for the two torch studies, 8 dB for the other stage clips and 5 dB for Boot.
The game-level option compensates by `10^(-gain/20)`. This changes no game
settings. Use the unboosted PCM when assessing absolute levels.

## Fluid replay

The regular EditMode suite includes three-spring reconnection and a newly
fed stream edge at join time. For the longer comparison, copy
`scripts/unity/review/BlockiverseFluidReplayReview.cs` into the isolated
`Assets/Blockiverse/Tests/EditMode` folder. Run the following there.

```sh
BLOCKIVERSE_FLUID_REPLAY_SEEDS=10000 bash scripts/unity/run-tests.sh --platform EditMode --filter BlockiverseFluidReplayReview --results-name FluidReplay
```

The fixture defaults to 100 seeds. It uses batches of up to 250 seeds to
stay within the normal per-test timeout. For each seed it changes a 12×8×12
world 55 times and restores the blocks without copying the flow worklist.
It checks every block and level before and after advancing a continuous
simulation in batches and a restored one a tick at a time. Finally it removes
the sources, advances 350 ticks and checks that the basin is empty and idle.
Remove the opt-in fixture and its generated meta from the test copy before
running ordinary suites.

## Acceptance checks

- Inspect bare terrain and canopy, then 1/16, 2/16 and 3/16 snow layers. Walk
  through a cap, remove its support and thaw it one step at a time. Existing
  snowpack keeps its full height and previous clear-weather melt rule.
- Equip each portable light in Creative and Survival. Lose and reacquire
  tracking, stow it and place the last unit. Check the single light budget and
  guest equipment on join. Submerge the torch and the waterproof lantern
  in hand, then on the floor. Check point lights, mesh lighting, flame
  particles and sound sources during a flood and after drainage.
  Aim at a floor, wall and ceiling. Check the translucent preview leaves the
  support visible and the selected belt slot agrees with the held model.
- Check the 45-second Spark Flare, accelerated exposed blizzard burn, save
  restoration and host expiry. Join partway through its lifetime. Confirm
  the guest cannot consume fuel and sees the host remove unsupported snow.
- Check the basket opening, jar shoulder and stopper, fire tray and logs.
  Compare held tools with their icons, especially the darker material tiers.
- Watch all three liquids spill, drain and reconnect across cells. Test slopes,
  the edge of a waterfall, eye immersion, feet and swim strokes. Compare spray,
  rings, bubbles, sparks and hot flecks. Inspect reduced effects, pause, world
  replacement and cleanup separately. See [environment checks](environment.md).
- Run a clean Android Vulkan build and inspect shader messages, packaged URP
  resources, the two selected atlases and the player credential boundary.
  Headset legibility, thermal behavior, stereo appearance and sustained
  frame timing remain separate release checks.

## Coverage

The November 30, 2026 rollout covers 229 category and ID pairs. The same tool has a separate equipped model and inventory icon. The canonical IDs and existing inventory sprite GUIDs remain stable. The [manifest](../content/art/rollout-catalog.json) identifies each production file, its source or local recipe, any approval receipt, and the output hash. See the [production workflow](../content/art/ai-asset-pipeline.md#reproducing-the-production-assets) for regeneration.

| Category | Assets shipped in the Unity project | Checks |
| --- | --- | --- |
| Enhanced environment | 27 approved cutouts, eight cubes, three decals, one canopy cutout | 39 registry entries use 41 padded atlas slots, including two log ends. All other atlas pixels match the pre-rollout image. The existing mesher, collision and biome placement supply the shapes and positions. |
| Inventory | 48 standalone sprites, 49 equipped-model renders, 44 block-geometry renders | All 141 resolve through the rig. Unity reproduced the 44 block renders. Transparent 64 px sprites were also reviewed at 48 px. |
| Equipped tools | 49 grip-centered prefabs across seven families and seven tiers | Each local address has one textured mesh and one material. The Android content build emitted 49 individually packed tool bundles. |

## Stereo review

Meta XR Simulator 207.1 ran a focused Quest 3 session at a 72 Hz target. Both-eye images cover Flint Pickaxe, Deepsteel Axe, Starforged Mallet, Bronze Knife, Rosycopper Sickle, Reedwood Spade and Ironroot Tiller. Dark tool heads retained an outline against dark terrain, with less internal detail than the lighter finishes. The knife has little screen area edge-on. The live hotbar, inventory and crafting panels displayed production sprites. In a loopback host/guest session the pickaxe had a measured zero positional offset from each replicated grip.

The foliage fixture used the same 8 × 8 patch of Frost Fern, Wildflower Cluster and Meadow Tuft, mesh, camera pose and material for both captures. Only the atlas changed. The view includes near and far rows. Each run discarded 30 warm-up frames and sampled 180 Editor frames.

| Metric | Before | Enhanced |
| --- | ---: | ---: |
| Median draw calls | 255 | 255 |
| Draw-call range | 255–258 | 255–258 |
| Median frame interval | 13.82 ms | 13.90 ms |
| 95th-percentile frame interval | 15.56 ms | 14.78 ms |

These timings measure the desktop simulator. On-device GPU time, stereo readability, comfort, sustained performance and thermal behavior remain deferred for a physical Quest session.

### Evidence and reproduction

The run writes evidence under `TestResults/Unity/Rollout/`. Per repository policy the PNGs, CSVs, XML and build logs stay outside version control.

| Local evidence | Contents |
| --- | --- |
| `SimulatorReview.jpg`, `Inventory48.png` | Simulator review montage and all inventory sprites at hotbar size |
| `<tool-id>-left.png`, `<tool-id>-right.png` | Seven tool families captured from both eyes |
| `RemoteLeftHand-*.png`, `RemoteRightHand-*.png` | Networked guest's pickaxe viewed from the host |
| `hotbar-*.png`, `inventory-*.png`, `crafting-*.png` | Live UI panels |
| `FoliageBaseline-*.png`, `FoliageEnhanced-*.png`, `*Frames.csv` | Identical camera pose and geometry, with raw frame samples |
| `PlayGate.xml`, `EditGate.xml`, `Before.xml`, `Android.log` | Repository test suites, isolated EditMode failure reproduction and Windows Android build log |

To repeat the visual review, open Boot in a fresh offline Play session with simulated head and controller tracking active. Use the editor-only `CatalogSimulatorReview.Select(id, left)` to equip through the normal inventory and tracked-hand presenter. Use `Panels("inventory")`, `Panels("crafting")` or `Panels("hotbar")` to populate the live panels. Capture each eye through Meta XR Simulator. The remote check requires a connected guest with the item in its authoritative inventory.

For the foliage comparison, import the pre-refresh Enhanced atlas from revision `e8ed027` as the temporary editor asset `Assets/CatalogReviewBaseline.png` with a unique GUID and the same import settings as Enhanced. Keep the simulated head fixed, run `CatalogSimulatorReview.Foliage(true)`, wait for the baseline CSV, then run `Foliage(false)` and wait for the Enhanced CSV. Remove the temporary baseline after the session.

## Audio and fixture assets

Rebuild the inventory icons after model changes. Verify the [art catalog](../content/art/rollout-catalog.json) hashes and [audio manifest](../content/audio/audio-asset-manifest.md). Compare campfire, joined hearth and lantern motion at equal frame rates. Check wick placement, daylight standby, depleted fuel and smoke clearance. Verify movement and calls against species animations.
