# Shadow and horizon review

## What to compare

| Finding | Repeatable check | Remaining decision |
| --- | --- | --- |
| R32 and R40 | Run `TerrainVisibilityPlayModeTests.WickkeeperFloorAndOutdoorShadowsSeparateLightingFromCameraAndTexture` in a graphics-enabled Editor. Set `BLOCKIVERSE_SHADOW_PREVIEWS=1` to write left and right views in `TestResults/Unity/FloorShadows`. | Follow the bright rows through the lodge images. Compare the same row with and without the directional shadow, the static campfire light and the plank texture. A change in pixel count alone cannot establish what Eric saw. |
| R23 | `NpcWorkshopRigTests.NearbyOutdoorBodiesCanShareTheMainShadowMap` checks material support and caster eligibility. | Compare contact-only and directional shadows in the same scene on Quest. Inspect a worker and a Tuftback beside the player's shadow in sunlight, under a roof and near the distance cutoff. Confirm that feet stay grounded without a second mark. |
| R43 | `FrontierSeamEditModeTests` loads a crown from the side and across a corner, unloads it and returns from another direction. The root layer and trunk must precede the crown on host and guest. `TerrainVisibilityPlayModeTests.DistantTerrainHasNoHolesAndKeepsItsColour` checks the far picture. | Check the coastline from the same hill on approach and return. Keep the existing radius and blend unless the transition remains conspicuous in the headset. |

The floor check generates the seed 6401 lodge and uses an aisle view toward the workbench. It compares fixed and restored solar angles with an advancing angle, a small head translation and a hard-shadow control in each eye. Open ground and a submerged view provide separate receivers. Shader time stays fixed within each comparison. The synthetic camera and static hearth isolate variables and cannot reproduce every headset condition. A headless run provides no picture evidence.

The reported shadow movement was steady. The earlier back-and-forth flicker was absent during the walkthrough. Keep the continuous solar rotation. Leave the floor issue open until a visible pattern correlates with a specific input.

For an authorized device comparison, disable capture and hold the world, weather, clock, camera path, resolution policy and thermal conditions constant. Compare GPU time, delivered frames and repeated frames with the four-caster limit and with contact marks only. Separate the cost of the directional shadow map by switching it off once at the same load. Keep the existing 72 Hz target, with at least 71.5 fps and at most 1% late frames per section. No physical pass follows from an Editor render.
