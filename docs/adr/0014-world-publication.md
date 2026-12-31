# ADR 0014 — Publish coherent world generations

Status — proposed for integration with protocol 12.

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

Retain the following publication checks from Alpha 55.

- **BV-01** Inject disk-full and interruption failures at each write, rename and cleanup. Recover twice. Inventory, stations, population and regions must all come from one generation.
- **BV-09 and BV-19** Join just before regrowth, change the Creative clock and resynchronize. Compare elapsed ticks, cells and the next growth transition through unload, reload and sleep.
- **BV-15** Mix corrupt, incompatible and valid Flat and Survival saves. Continue must consistently select a compatible world and leave rejected saves untouched.
- **BV-16** Check first loading feedback, interruption and retry during an autosave on slow storage. Require one active world, working movement and observed task errors.
