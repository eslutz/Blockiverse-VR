# Catalog art rollout validation

## Final integration on Unity 6000.6.11f1

After the editor upgrade (`b36dbe9`) and texture-settings and save-path fixes (`cc34f18`), **all 1,719 EditMode tests and all 148 PlayMode tests passed**, with zero skipped. EditMode ran with graphics enabled and rendered a fresh pilot preview. The 20 offline art tests passed, and local provenance reconciliation verified all 229 catalog entries against staging. Physical Quest validation remains deferred.

The final reports and preview are `TestResults/Unity/Rollout/FinalEditMode.xml`, `FinalPlayMode.xml` and `IntegratedPilotPreview.png` in the same directory. Earlier baseline failures and build attempts below are retained as historical evidence.

The final local development APK is `TestResults/Unity/Rollout/Blockiverse-integrated.apk`, SHA-256 `f00116bf1c6487d87793eb0886783fac1c5e0fced200d9e943ed426e980b24c4`. Android SDK tools verified its v2 signature, debuggable flag, package ID `dev.ericslutz.blockiversevr` and ARM64 architecture. ZIP integrity, the Addressables catalog and all 49 equipped-tool bundles passed inspection. No SDK sample avatar archives appeared in the final ZIP directory.

To reproduce this gate, run `scripts/unity/build-development-apk.sh`. The command prepares the preset directory before Unity starts and verifies the signed package against the canonical tool registry. The historical integration build log is `IntegratedAndroidNoSamples.log`. See the [Android build instructions](README.md#apkquest-gate).

## Coverage

The November 30, 2026 rollout covers 229 category and ID pairs. The same tool has a separate equipped model and inventory icon. The canonical IDs and existing inventory sprite GUIDs remain stable. The [manifest](../art-direction/rollout-catalog.json) identifies each production file, its source or local recipe, any approval receipt, and the output hash. See the [production workflow](../art-direction/ai-asset-pipeline.md#reproducing-the-production-assets) for regeneration.

| Category | Assets shipped in the Unity project | Checks |
| --- | --- | --- |
| Enhanced environment | 27 approved cutouts, eight cubes, three decals, one canopy cutout | 39 registry entries use 41 padded atlas slots, including two log ends. All other atlas pixels match the pre-rollout image. The existing mesher, collision and biome placement supply the shapes and positions. |
| Inventory | 48 standalone sprites, 49 equipped-model renders, 44 block-geometry renders | All 141 resolve through the rig. Unity reproduced the 44 block renders. Transparent 64 px sprites were also reviewed at 48 px. |
| Equipped tools | 49 grip-centered prefabs across seven families and seven tiers | Each local address has one textured mesh and one material. The Android content build emitted 49 individually packed tool bundles. |

## Unity and multiplayer

Unity version was 6000.5.8f1. The art suite runs offline with `python -m unittest discover -s scripts/art -p 'test*.py'`. All 20 tests passed both in the development checkout and in a fresh checkout of `5523aac` without private staging. With private staging available, `python scripts/art/reconcile_catalog.py` also verified the 229 entries against the approved source files.

Use `scripts/unity/run-tests.sh --platform EditMode` and `scripts/unity/run-tests.sh --platform PlayMode` for the repository suites. Enable graphics and select the installed Meta XR Simulator runtime for PlayMode. The rollout fixtures exercise canonical inventory lookups, deterministic block renders, grip pivots, material assignments, slot changes, controller tracking, authoritative inventory, observer authorization and dedicated-server behavior.

| Unity gate | Result |
| --- | --- |
| PlayMode | **148 passed out of 148.** Includes hand switching, rapid selection and partial tracking loss on the real Boot rig, host/client equipment, a late observer, reconnect, and dedicated-server authorization. |
| EditMode | **1,713 passed, five failed, one skipped** out of 1,719. All three catalog art tests passed. The headless run skipped the graphics-only pilot preview. |

All five EditMode failures reproduced in an isolated checkout of the pilot revision `e8ed027`, before the environment, inventory and networking rollout. Four concern localization or menu declarations. The fifth uses a Unix-style path in the save-path test on Windows. The five reproduction cases and their assertion messages are in `Before.xml`.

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

## Android smoke build

On November 30, 2026, the local Windows smoke build succeeded with Unity 6000.6.11f1 (34837772f4f8) and Addressables 5.0.0. The development APK is `TestResults/Unity/Rollout/Blockiverse-6000.6.11f1.apk` (188,797,855 bytes). Its SHA-256 is `8157448f4f603890f837365db4000771987517200e9531d4abf97e26b116918d`.

Android SDK Build Tools 36.0.0 verified the APK v2 signature and reported the debuggable package `dev.ericslutz.blockiversevr` with ARM64 native code. ZIP integrity passed for every entry, including the Unity player library, compiled Android code, Addressables catalog and 49 equipped-tool bundles. The build log is `UpgradeAndroid2.log`. Physical Quest validation remains deferred.

On this editor the repository PlayMode suite passed all 148 cases. The EditMode suite had 1,713 passes, the same five baseline failures listed above, and one graphics-only skip. The local results are `UpgradePlayFinal.xml` and `UpgradeEditFinal.xml`.

The Windows build at `99cfceb` completed Android Addressables packing. Unity then stopped when Windows Application Control blocked the pinned editor's `PlayerBuildProgramLibrary.dll` with error `0x800711C7`. This attempt produced no APK. The repository's Quest CI workflow supports an independent Linux build using the same editor and `BlockiverseBuildSmoke.BuildDevelopmentAndroid`.

### Clean-checkout APK verification

The one-command development build passed from a fresh checkout of `f1fca7f` with Unity 6000.6.11f1. The resulting `Blockiverse-repeatable.apk` has SHA-256 `7663de4e748fc5270869d5cbf138fc5daae2419e5e870529a0dbd72c172d247e`. A second build with both Quest sample avatar archives present in the checkout also passed. Both APKs passed Android v2 signature verification, contained all 49 canonical equipped-tool bundles, and excluded the sample archives. The graphics-enabled EditMode suite passed all 1,723 tests and PlayMode passed all 148. The reports are `TestResults/Unity/Rollout/ApkGateEditMode.xml` and `ApkGatePlayMode.xml`. Physical Quest validation remains deferred.
