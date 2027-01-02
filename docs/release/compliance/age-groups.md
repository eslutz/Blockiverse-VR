# Quest age-group compliance

Check current platform requirements and dashboard settings before each submission. The Mixed Ages implementation uses a session age-category service and feature gates. Verify base gameplay when the API is unavailable and confirm restricted features remain gated.

## Implementation Status

Implemented in-repo on 2026-06-13 for the Mixed Ages path:

- Runtime age-category service, SDK adapter, cache, and policy assembly under `Assets/Blockiverse/Scripts/MetaPlatform/`.
- Boot scene generation through `BlockiverseProjectBootstrapper` with one `BlockiverseUserAgeCategoryService`.
- Meta avatar/profile lookup gate for child accounts plus fallback identity/avatar messaging in the LAN session menu.
- Focused EditMode coverage for policy/cache/service behavior, avatar gating, LAN notice behavior, and Boot-scene service wiring.
- Android development APK build succeeds with the `UNITY_ANDROID` Meta Platform adapter compiled into `Blockiverse.MetaPlatform.dll`.
- Store/privacy/data-use/VRC/ruleset/roadmap documentation aligned with the implemented behavior.



## Release checks

Keep Meta profile and avatar lookups gated on current eligibility. Child or unknown age results retain fallback identity and visuals. See [avatar identity and sync](../../game-design/rulesets/voxel_multiplayer_networking_ruleset.md#meta-avatar-stream-sync).

Validate child, teen, adult, unknown and unavailable responses, cached fallback, avatar access, social features, LAN disclosure and first launch on release-channel accounts. Record the dashboard declaration and Data Use Checkup status. Review [Meta access](meta-access-review.md) and [privacy disclosures](../privacy/privacy-policy.md) before approval.

## Source References

- Meta Unity Get Age Category API: <https://developers.meta.com/horizon/documentation/unity/ps-get-age-category-api/>
- Meta age group self-certification and youth requirements: <https://developers.meta.com/horizon/resources/age-groups/>
- Installed SDK surface:
  - `Library/PackageCache/com.meta.xr.sdk.platform@dfb2e10f4ace/Scripts/Platform.cs`
  - `Library/PackageCache/com.meta.xr.sdk.platform@dfb2e10f4ace/Scripts/AccountAgeCategory.cs`
  - `Library/PackageCache/com.meta.xr.sdk.platform@dfb2e10f4ace/Scripts/Models/UserAccountAgeCategory.cs`
