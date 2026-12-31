# ADR 0013 — Streamed worlds

**Status:** Accepted (implementation in progress)
**Date:** 2026-12-20

## Context

Worlds are generated whole and held whole. `VoxelWorld` is one dense `BlockId[]` over fixed bounds (192² to 512² by 128 high). Generation builds whole-world height and biome maps. The renderer, sky light, saves and late-join sync all iterate across the full width and depth. The largest preset costs about 128 MiB for blocks alone on a Quest, and the world ends at a horizon skirt.

The NPC plan ([docs/planning/proposals/settlements.md](../../planning/proposals/settlements.md), decision D6) chose worlds that generate as players explore, with a soft limit of ±8,192 blocks from spawn. This crosses storage, generation, rendering, lighting, saves, networking and the environment simulation, so it is an ADR rather than a ruleset note.

## Decision

Replace fixed-size worlds with streamed worlds, in this order. Each step lands with its own gate and keeps the game playable.

1. **Chunked storage.** `VoxelWorld` stores 16³ chunks in a map, each a `ushort` palette index array (a single-block chunk is stored as just its block). The public API (`GetBlock`, `SetBlock`, `BlockChanged`, changed-block tracking, per-block state) is unchanged. Bounds keep their meaning until step 3.
2. **A fixed core and a streamed frontier.** The existing generator keeps building the *core*: the 384 × 384 area around spawn in new Survival Terrain worlds, including its towns, roads, ponds, caves and structures. Beyond the core, a *frontier* generator builds each chunk column as a pure function of `(seed, column)` on background threads. Surface height and biome are already pure per column (`SurvivalBiomeResolver`), so the land joins the core without a seam. Fill, strata, fluids, ores and sparse vegetation follow from per-column and per-chunk hashes. Features that span columns, such as caves and structures, stay inside the core or within one frontier chunk. Settlements beyond the core come later, from a seeded grid of town cells.

   *Why not regenerate the whole world per column:* the town, road, pond and cave passes search across the whole area (roads are an A* search over the surface). Making them per column would change every existing seed and is a rewrite of the generator. Keeping the core reuses all of that work and every test that guards it.
3. **Streaming.** Chunks load around players (about 10 chunks for rendering, 12 for simulation) and unload beyond about 14. Bounds become "loaded or not". The renderer drops its whole-world rebuild. Sky light is kept per column.
4. **Saves.** Regions already hold only changed blocks. A save writes only the regions that changed, each atomically, and any number of them. The manifest records that the world is unbounded and its soft limit. Schema v1 stays frozen (CLAUDE.md): dev saves are recreated, not migrated.
5. **Networking.** Clients still generate terrain from the seed. They ask the host for each region's changes as they reach it, instead of receiving the whole world on join. The host keeps every player's area loaded.
6. **Simulation catch-up.** The environment simulation runs on every peer, ungated, and must stay in lockstep (CLAUDE.md, cross-cutting invariants). Peers now load different areas, so each chunk records the tick it was last simulated. Loading a chunk runs a deterministic catch-up from `(seed, clock, chunk)`: closed form for crops, saplings and leaf decay, and settling for fluids. A host/client divergence test lands with this step.
7. **NPCs.** The NPC simulation runs only in loaded areas. Navigation treats unloaded chunks as blocked. Towns outside loaded areas keep a compact state and catch up on load.
8. **World edge and menu.** The horizon skirt and the size selector go. Players see a message near the soft limit.

### Limits we keep

- **Height stays 128.** Unbounded height would change lighting, generation and the save format for little gain in VR.
- **±8,192 blocks from spawn.** Unity positions are 32-bit floats. At that distance they step in about 1 mm, which is safe for hands, held items and physics in VR. Going further needs a floating origin, which is out of scope.
- **Host authority over edits.** Only player edits travel, region by region.

## Consequences

- Memory follows the loaded area, not the world size: about 3,500 chunks around a player, roughly 30 MiB at 2 bytes per block.
- The environment simulation's lockstep becomes the main correctness risk. Step 6 does not merge without the divergence test.
- Three rulesets that describe fixed world sizes change with step 8.
- Alpha 52 changed the core layout when it moved settlements and added Reedwater Landing. Earlier Survival Terrain edits and resident homes cannot safely be applied at the same coordinates. Keep schema v1. Reject incompatible worlds before loading regions, regenerating terrain or starting a host. Preserve the original and require a fresh slot. See the [save compatibility rules](../../game-design/rulesets/voxel_save_versioning_schema.md#alpha-52-world-compatibility).

## Status of the steps

| Step | State |
| --- | --- |
| 1. Chunked storage | Done: 16³ palette chunks behind the unchanged API, identical `CollectBlockPositions` order |
| 2. Frontier generator | Done: `FrontierGenerator` builds a chunk column from the seed. Underground it matches the core block for block; trees are planted per chunk; structures, plants and ground cover stay in the core |
| 3. Streaming | Done: frontier columns live in a sparse map beside the core array, and `VoxelWorld.Contains` replaced every bounds check (188 call sites). `FrontierStreamer` generates one column at a time on a worker into a scratch world, adopts it on the main thread and reapplies recorded edits. It keeps a round view of 10 chunks and drops columns past 12. Sky light, emitters and the renderer load and drop columns. On by default (`CreativeWorldManager.StreamFrontier`), off in the title world |
| 4. Saves | Done: region keys use floor division so negative coordinates save; loading accepts any position inside the limit (`WorldBounds.WithinLimit`), and an edit whose column is not loaded waits in the change log with `VoxelWorld.UnknownBlock` as its previous block until the column generates. The manifest records `FrontierLimit`. *Deviation:* the regions directory is still swapped whole and atomically on each save; it holds only changed blocks, so per-region writes are an optimisation for later |
| 5. Networking | Done: clients generate the frontier from the seed. Edits for columns a client has not loaded wait in its change log; frontier edits are always tracked so a reloaded column regenerates with them. The host streams around every connected player (`MultiplayerSurvivalSync.CollectPlayerHeads`). *Deviation:* the late-join snapshot still carries every changed block and state-only cell rather than fetching regions on demand; changed blocks are sparse, so this is an optimisation for later |
| 6. Simulation | Done, by a different route than planned: instead of a per-chunk catch-up on every peer, the host alone simulates frontier columns and broadcasts what changed (`BroadcastFrontierChange`); clients set `VoxelWorld.SimulatesFrontier` off and mirror it. The core keeps the existing lockstep. In an unloaded column the simulation pauses and keeps its state; crops catch up exactly because their rolls are a pure function of interval. `ClientMirrorsTheHostsFrontierSimulation` is the divergence test. The seam between the core and the frontier is a wall for every simulation (`VoxelWorld.SimSees`): fluids, tree growth, leaf support and crop watering never read or write across it, so the core's lockstep never depends on which columns a peer has loaded (`FrontierSeamEditModeTests`) |
| 7. NPCs | Done: an actor standing in an unloaded column is frozen, navigation treats unloaded cells as blocked, and saves and the wire validate NPC positions against the limit rather than the core. Towns exist only in the core, so no off-screen town state is needed yet |
| 8. Edge and menu | Done: streamed worlds have no horizon skirt, a subtitle warns within 48 blocks of the limit, and the World Size selector is gone; new single-player worlds and hosted Survival Terrain use a 384 × 384 core. Hosted Flat Builder uses 256 × 256. Rulesets updated. Not yet checked on a headset: streaming cost and the look of the loaded edge at 160 m need device validation |
