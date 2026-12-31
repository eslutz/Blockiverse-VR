# Blockiverse

Blockiverse is a voxel sandbox for Meta Quest 3 and Quest 3S. Build in Creative, gather materials in Survival or host a world for another player on the same network. The project uses Unity 6.7, C#, URP, OpenXR, Meta XR SDK and Netcode for GameObjects.

See the [documentation index](docs/README.md), [private beta review](docs/validation/release-acceptance.md), [release checklist](docs/release/store-submission/checklist.md) and [validation guide](docs/validation/README.md).

Check [player capabilities by session and build](docs/game-design/player-capabilities.md)
before testing a new release or connecting to a server.

## Target

- Primary platforms: Meta Quest 3 and Meta Quest 3S
- Input: Quest controllers
- Unsupported initially: hand-tracking-only mode, non-VR desktop mode, mobile, and PC VR

## Initial Gameplay Scope

- Ruleset-defined survival and creative modes
- Canonical bounded world presets: `survival_terrain` and `flat_builder`
- Canonical voxel registries, terrain, caves, resources, structures, vegetation, and environment systems
- Tracked inventory items, a ten-slot hotbar, crafting, stations, farming, containers and player survival stats
- Light and Dark Field Journal menus, a wrist menu on either side and selectable one-controller play
- [Living settlements](docs/player-guides/living-settlements/README.md) with ten voiced neighbors, eleven stories, ten village trades, 21 animals and twelve creatures that retreat from light
- Personal errands, changing friendships, shared visits and a searchable [Field Guide](docs/player-guides/field-guide/README.md)
- Ten cultivated land species and eighteen underwater plants with different growing conditions
- Either Trigger to use or place, either Grip to take or mine, and optional physical Swing
- Ten Belt slots, vitals, time and recipe pin on the wrist, with one pointer per controller across the world and menus
- Local saves for newly created worlds. Start a fresh Survival world if the older world's generation or population is incompatible.
- LAN host-authoritative co-op with Meta Horizon avatars or fallback proxies
- A self-hosted Linux dedicated server, so a world can stay up with nobody wearing a headset

Future expansion scope, including seasons, full survival expansion, and paid cloud hosting, is tracked in the execution plan's future-features section.

## Self-Hosted Dedicated Server

A world normally lives on one player's headset, which means it ends when they take the headset off and only reaches their LAN. The dedicated server is the same authoritative simulation with no local player, no renderer, and no XR, so it stays up on its own and can be reached from outside your network.

For a first run, follow the [container setup](docs/engineering/server/README.md#running-the-container) or
[Linux installation](docs/engineering/server/README.md#installing-on-linux). Set a join password before opening
the server to players. The Compose example binds to the local machine until you choose a private
network address. Use a trusted network or encrypted transport for remote play.

- [Setup and running](docs/engineering/server/README.md) — install, upgrade, connect, back up, administer
- [Configuration reference](docs/engineering/server/configuration.md) — every setting, and the ones that deliberately do not exist
- [Security posture](docs/engineering/server/security-posture.md) — read this before forwarding a port

**The server and its clients must be the same version**, or every join is refused. Four players is the supported ceiling; higher is honoured but unmeasured. Design rationale is in [ADR 0007](docs/architecture/decisions/0007-self-hosted-dedicated-server.md).

## Development Model

This repository uses trunk-based development:

- `main` is protected and should remain releasable.
- Feature work uses short-lived `feature/*`, `fix/*`, `chore/*`, `spike/*`, and `hotfix/*` branches.
- There is no long-lived `develop` branch.
- Releases are cut from commits on `main` only.
- Release tags use `v*` naming, such as `v0.1.0`.

## Licensing

Current licensing state: source-available / All Rights Reserved. See [LICENSE.md](LICENSE.md) and [NOTICE.md](NOTICE.md).

The compiled dedicated server is the one exception: it carries a binary-only distribution grant so operators may run and redistribute the official artifact, with use additionally governed by [SERVER-EULA.md](SERVER-EULA.md). The source remains All Rights Reserved.

Third-party assets may only be committed when redistribution is allowed. Secrets, keystores, API credentials, `.env` files, and local Unity generated folders must never be committed.

## Roadmap

The canonical development/design source of truth is:

- [docs/planning/roadmap.md](docs/planning/roadmap.md)
- [docs/game-design/rulesets/](docs/game-design/rulesets)

GitHub issues and the `Blockiverse VR Roadmap` project are lightweight workflow aids for active bugs, blockers, reviews, and current initiatives. They are not the canonical roadmap or a required issue hierarchy.
