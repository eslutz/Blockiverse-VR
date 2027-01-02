# ADR 002: Quest rendering and asset ownership

## Decision

Quest builds use OpenXR, Vulkan, URP, IL2CPP, ARM64 and Single Pass Instanced
rendering. Keep `com.unity.xr.compositionlayers` and `com.unity.addressables`
as direct dependencies. The [runtime UI decision](004-ui-toolkit-runtime-ui.md)
owns UI placement and the startup splash exception.

### Lighting and secondary cameras

Share one directional light between the sun and moon. Budget hard shadows and
local emitters so the scene retains readable night lighting and placed lights.
Reserve realtime punctual shadows for the nearest eligible emitter. Use the
shadow map for that emitter, the baked voxel occlusion gate for other emitters
and a handoff to the bake as the shadow map fades. Blend from the raw realtime
shadow sample to avoid applying the URP fade twice. Gameplay light queries use
voxel state independently of the camera budget. See the
[environment rules](../../game-design/rulesets/voxel_world_environment_effects.md)
and [Quest performance guide](../../validation/performance.md).

The placeable avatar mirror may use a dedicated 512² RenderTexture camera
restricted to the isolated mirror avatar layer. Disable shadows and post
processing on that camera. The main camera excludes the mirror avatar layer.
Render the loopback avatar rather than reflecting the full scene. The mirror
inherits avatar access restrictions and needs a Quest GPU cost measurement.

### Addressables ownership

Use Addressables for large or variant-heavy content. Keep small, stable
bootstrap-critical assets as direct serialized references. Use keys or
runtime-intent labels for larger content. Avoid synchronous waits in gameplay.

Release each handle through its owning runtime system. Shared caches define
who holds references and when teardown releases them.
