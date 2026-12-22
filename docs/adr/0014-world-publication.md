# ADR 0014 — Publish coherent world generations

Status — proposed for integration with protocol 11.

## Context

A transfer from a player's pack into a station affects multiple files. Writing the region and player files independently can leave both copies of an item after a crash. An incoming network snapshot has a similar consistency requirement when a plant grows or the host changes the clock while packets are in flight.

## Decision

The host captures state at a simulation boundary. Save capture clones inventory, container, population and environmental data before handing it to the writer. The service serializes publication and recovery in the process. A slot has one process owner. Never start two dedicated hosts against the same directory.

Each write stages the next generation in the slot, preserving unrelated files. A flushed journal records the transaction ID, relative names and SHA-256 checksums. The writer verifies bytes before publication. It retains prior components, publishes the manifest last and renames the prepared journal to mark commit. Recovery uses a fixed list of component names and explicit absence markers. It rolls back prepared generations even if a new manifest is visible. After commit it only finishes cleanup. Closing or listing a world must respect pending writers.

The on-disk format remains schema 1. Incompatible Survival terrain needs a fresh world. Staging costs disk space for another generation and additional I/O. Fault injection covers managed I/O failures and interrupted publication. Device filesystem durability after power loss needs separate evidence.

## Network boundary

The authority captures blocks and simulation state at the same sequence. Bounded reliable Netcode batches carry block IDs and state plus public sapling, wild regrowth and berry records. Environment data supplies the clock and timed state. The receiver applies the base, changes, markers and environment before replaying queued updates. A prediction that cannot rewind safely requires resynchronization.

Only explicitly encoded fields cross this boundary. A save snapshot can contain private journals, inventories and resident relationships. Never send the entire save object or combine snapshot batches with the frequent actor presentation stream. Clients and servers must upgrade to protocol 11 together.

## Verification

See [BV-01, BV-09, BV-15, BV-16 and BV-19](../alpha55-remediation.md). Exercise every publication boundary and recover twice. Join during a growth transition, change the clock, force resynchronization and compare the next transition as well as the restored cells.
