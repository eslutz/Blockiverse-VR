# Quest Best Practices Checklist

Use this checklist with the [Quest engineering guidance](../../../CLAUDE.md#quest-runtime-engineering) and [release gates](../../validation/release-acceptance.md). Record results against the candidate build.

## Interaction and rendering

| Check | Source and automated evidence | Quest acceptance |
| --- | --- | --- |
| Routed menus, wrist controls, captions, and target labels use direct world-space surfaces. The startup splash is the only UI composition layer. | [Runtime UI decision](../../architecture/decisions/004-ui-toolkit-runtime-ui.md) and `CompositionLayerUiEditModeTests` cover world-space menus and the Android composition splash. | Check text legibility, startup transitions, and menu visibility in both eyes. |
| Both hands use the main-camera ray and passive reticle. Interactive panels route input on UI layer 5. | [Input and rendering](../../architecture/decisions/004-ui-toolkit-runtime-ui.md#input-and-rendering) and `UiToolkitBootstrapEditModeTests` cover both rays. `CompositionLayerUiEditModeTests` covers transparent pass ordering. | Check hits and misses, hand switching, occlusion, and that passive or closed panels leave world interaction available. Exercise comfort and locomotion on the [Quest walkthrough](../../validation/quest-walkthrough.md). |
| Review OpenXR features, mobile URP settings, and Android project setup. | Use the [rendering and asset decision](../../architecture/decisions/002-quest-openxr-rendering-and-asset-policy.md), generated Android settings, and `QuestBestPracticesGovernanceEditModeTests.QuestRuntimePackagesAreDirectDependencies`. | Record candidate settings, refresh stability, and representative lighting and shadow cost. Reconcile Android setup recommendations against the candidate and current release requirements. |
| Validate dependency updates together with affected features. | Use the repository's Unity validation scripts and the package manifest and lockfile. | Recheck input, locomotion, UI, networking, and Android behavior after compatibility changes. |

## Runtime and platform services

| Check | Evidence |
| --- | --- |
| Confirm Addressables ownership, release paths, and nonblocking loading. | Review the [asset policy](../../architecture/decisions/002-quest-openxr-rendering-and-asset-policy.md#addressables-ownership) and exercise load, cancellation, and teardown for affected content. |
| Check hot-path allocations and frame timing. | Use the [performance guide](../../validation/performance.md) and named CPU markers for generation, meshing, rendering, saves, UI, and networking. Capture `GC.Alloc` and CPU/GPU timing during representative Quest play. |
| Review async lifetime and main-thread boundaries. | Check Unity API access, owner-tied cancellation or release, and loading feedback against the [Quest runtime engineering guidance](../../../CLAUDE.md#quest-runtime-engineering). |
| Verify avatar loading, fallback, and age eligibility. | Use the [avatar rules](../../game-design/rulesets/voxel_multiplayer_networking_ruleset.md#10-player-representation-and-avatar-sync) and [age-group compliance checks](age-groups.md). Record Meta dashboard declarations and Data Use Checkup status for release-channel testing. |

EditMode results cover generated structure and documented policy. Use the [release gates](../../validation/release-acceptance.md) for native headset acceptance and candidate sign-off.
