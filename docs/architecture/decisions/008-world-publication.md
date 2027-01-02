# ADR 008: Coherent world publication

## Decision

Capture persistent state at one simulation boundary. Inventory, stations,
regions, population and environment must agree so a crash cannot preserve
both sides of a transfer. Clone mutable state before handing it to the
writer. Serialize publication and recovery in-process and keep one process
owner per world slot.

Stage the next generation and verify it before publishing. Preserve prior
components, publish the manifest last and use the prepared and committed
journal markers to distinguish rollback from cleanup. Recover a prepared
generation even if its manifest is visible. Use fixed component names and
explicit absence markers for recovery. Slot operations must account for
pending writers.

Capture blocks and public simulation state at the same network sequence.
Apply the base, changes, markers and environment before replaying queued
updates. Resynchronize when prediction cannot rewind safely. Encode only
public snapshot fields. Keep inventories, journals and relationships on their
permission-checked channels, and keep frequent actor poses separate.

Use the [save schema](../../game-design/rulesets/voxel_save_versioning_schema.md)
and [network rules](../../game-design/rulesets/voxel_multiplayer_networking_ruleset.md)
for version policy. Exercise interrupted writes, repeated recovery and
late-join convergence. Device power-loss durability requires device evidence.
