# ADR 007: Streamed worlds

## Decision

Use sparse 16³ chunk storage. Generate the fixed core as one area so features
such as towns and roads can span columns. In Survival Terrain, generate frontier
columns deterministically from seed and coordinates as they load around
players. The authority streams around every connected player. Flat Builder has
no frontier.

The core simulates in lockstep. The host simulates loaded frontier columns and
broadcasts their changes. Clients mirror those results, including changes
for columns they have not loaded yet. Use `WorldBounds.WithinLimit` to validate
persistent or network coordinates, `world.Contains` for loaded block reads,
and `world.Simulates` for local simulation eligibility.

Treat the core–frontier seam as a wall for environment simulation. Use
`world.SimSees` for cross-cell simulation queries so results never depend on
which frontier columns each peer loaded. Pause dormant simulation and retain
its state. Keep generated settlements in the core.

Persist edits against the deterministic baseline. Late join receives tracked
changes and state rather than raw generated terrain. The
[save rules](../../game-design/rulesets/voxel_save_versioning_schema.md) own
world compatibility and dimensions. The
[performance guide](../../validation/performance.md) owns headset acceptance.
