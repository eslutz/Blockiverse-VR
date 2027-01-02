# ADR 003: Self-hosted dedicated server

## Decision

Provide a Linux x86-64 headless Unity Dedicated Server as an archive and a
container. Run the same authoritative world simulation as a LAN host.
`NetworkSessionMode.Server` and `StartServer()` create a server without a local
player, seat, renderer, or XR runtime.

Keep world orchestration in `Blockiverse.WorldRuntime`. Use
`IWorldPresentation` for the optional client renderer. The simulation owns
sky occlusion and must initialize its clock and environment in a bare scene.

The current server build excludes the Gameplay, UI and VR assemblies via
`excludePlatforms: ["LinuxStandalone64"]`. A `!UNITY_SERVER` assembly constraint
would also remove them while compiling Editor tooling under the active server
target, breaking the build entry point. Coordinate any exclusion changes with
future Linux client support under the [architecture plan](../architecture-plan.md).

Preserve the shared network player prefab's behaviour set on both builds,
including the avatar stream relay and its assemblies. Guard platform-specific
calls at their boundary. Keep compatibility and admission governed by the
[multiplayer rules](../../game-design/rulesets/voxel_multiplayer_networking_ruleset.md).

Resolve configuration from defaults, file, environment, then CLI. Reject
unknown or invalid values. Expose administration through stdin and the
operator-only Unix socket. Document operation and shutdown in the
[server guide](../../engineering/server/README.md). Distribution follows the
[license](../../../LICENSE.md) and [server EULA](../../../SERVER-EULA.md).
