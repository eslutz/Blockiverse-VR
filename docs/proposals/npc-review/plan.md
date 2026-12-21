# Plan: living towns, open worlds and the NPC review

Status: draft for Eric's approval, 2026-12-20. Nothing in this plan has been implemented.

This plan covers four things:

- every item in the [NPC systems review](report.md);
- making residents more active and immersive than "rest or work";
- spreading the named residents across several towns;
- replacing fixed world sizes with worlds that grow as the player explores.

Item numbers like **#11** refer to the review report.

## 1. Where things stand

- **One crowded cluster.** All 10 named residents and all 10 workers live in one cluster: camp, Mossroot Village, Glassway Market and the kiln survey camp. Every site is placed by chaining from spawn, so the farthest is about 150 blocks out (`WorldGen/SettlementLayout.cs:18-21`). With wildlife and pets, a player near the market routinely sees 20-30 characters at once.
- **Fixed, fully loaded worlds.** A world is a fixed box of 192², 256², 384² or 512² blocks, 128 high. The whole box is held in memory as one `int` per block, about 128 MiB for the largest size (`Voxel/VoxelWorld.cs:66`). The renderer keeps a mesh for every chunk in the box, and nothing is ever unloaded.
- **Hard-coded geography.** The NPC simulation hard-codes one set of sites: `NpcSimulation.cs:33` holds the anchors, `Populate` spawns one of each kind, and `DailySite`, `Routine`, `Assignment`, visits and quests all name these sites directly.
- **Docs disagree with the code.** The ruleset still says three to eight workers per trade, and several docs still describe 128-block or "infinite preview" worlds.

## 2. Decisions this plan asks for

| # | Decision | Recommendation |
|---|---|---|
| D1 | Remove the Unity Behavior package and the NavMesh walk-hint trial | **Yes.** Already approved; done in Phase 1 |
| D2 | Replace fixed world sizes with streamed worlds that generate on demand | **Yes, with a soft limit** of ±8,192 blocks from spawn (about 16 km across). See section 6 |
| D3 | Spread the named residents across towns | **Yes, five towns.** The proposed map is in section 5 |
| D4 | Several workers per trade, as the ruleset says | **Two or three per town**, drawn from the trades that suit that town |
| D5 | New actions (Eat, Carry, Wave, Sweep, Fish, Play, Point, Read) | **Yes.** This changes the save and wire format inside schema v1; dev saves are recreated, per CLAUDE.md |
| D6 | Ruleset changes | Living settlements (towns, activities), multiplayer networking (streamed worlds), save schema (unbounded regions), world environment (no fixed edge). Each needs your sign-off before its phase merges |

## 3. Phases

Each phase is a separate branch and PR. Within a phase, every change gets a filtered test run, and each PR gets the full gate once at the end.

| Phase | Content | Depends on | Size |
|---|---|---|---|
| 1 | Review quick wins, package removals, measurement | none | about 1-2 weeks |
| 2 | Activity system and new behaviour | 1 | about 2-3 weeks |
| 3 | Several towns in today's worlds | 1; best after 2 | about 2-3 weeks |
| 4 | Streamed, growing worlds | 3 | about 6-10 weeks |
| 5 | Remaining review items, docs, wiki and website | runs alongside 2-4 | ongoing |

Phases 2 and 3 are worthwhile on their own, even if Phase 4 slips. Phase 3 works inside a 512² world, and Phase 4 then spreads the towns farther apart.

### Phase 1: quick wins, removals, measurement

**Removals (D1):**
- Remove `com.unity.behavior` and the duty graph: `Networking/NpcDutyGraph.cs`, `Editor/ResidentDutyBuilder.cs`, the reflection builder and the graph asset. `NpcDutyRequest`'s plain ladder becomes the only runner. Update `ResidentDutyTests` to drop the graph runner (#53 becomes moot).
- Check that App UI has left the lockfile. Drop its Android-permission and server exclusions in `docs/testing/living-settlements.md:159,165`.
- Remove the walk-hint trial: `Networking/SettlementWalkHints.cs`, `Npc/NpcWalkHints.cs` and their tests. Remove the AI Navigation package if nothing else uses it.
- Re-validate the APK and the server build.

**Quick wins, all small (S):**
- **#3** Clear `nextPose` when the detail level changes, and add a dead band so models don't flip back and forth at 8 m and 20 m.
- **#2** Add an actor-occupancy check to block placement, shared with door closing.
- **#4** Freeze social deadlines for offline players.
- **#5** Clear the commuter planner's `avoid` set on failure and keep the route across hint steps.
- **#7** Move NPCs every frame; keep only the pose throttled.
- **#24** End Kate's Talk pose when an escort ends.
- **#23** Send an empty sample when observation fails, and clamp replies to 300 characters on both sides.
- **#35** Don't simulate a population in the title world.
- **#10** Send every resident to shelter in a storm.
- **#25** Release the light-5 freeze for hostiles.
- **#21** Retry search refusals fairly.
- **#28** Give save-validation failures reasons and add a catalog hash.
- **#29** Make duty reasons constants and give their state its own fields.
- **#27** Name the distance radii.
- **#15** Keep direction hints live.
- **#42** Defer journal redraws while a button is held.
- **#43** Replace the reply sentinel string; add `SendGear`.

**Measurement and safety net:**
- **#20** Add ProfilerMarkers and capture a night settlement on a Quest 3S. This number is the baseline for Phases 2-4.
- **#32** Assert allocations in the load test, and add a settlement-world case.
- **#22** Add the wire validator and the 64-actor size test.
- **#51** Add the anchor-cell test and fix the two cells that sit on fixtures.
- **#52** Fix the worker counts in the docs and the test filter list. This becomes the Phase 3 worker model.

### Phase 2: activity system and immersion

**What replaces "rest or work"**

You asked what happens if we want more than rest or work. The Behavior graph was never what limited this: it made the same two-way choice that one line of code does. The real limit is that each resident's day is a hand-written switch (`NpcPeople.Routine`, `NpcWorkday.Assignment`).

Replace those switches with an **engine-free activity system** in `Blockiverse.Npc`:

- **Day plans.** Each kind gets a day plan: an ordered list of time slots such as `wake .22-.25`, `morning chores`, `work`, `lunch`, `work`, `evening social`, `supper`, `sleep`. Plans are data in a static table next to `NpcCatalog`, using named schedule predicates (#16).
- **Activities.** Each slot offers a short list of activities. An activity bundles:
  - a place query (for example "nearest well in my town" or "the inn's tables");
  - an action and pose;
  - an optional partner, an optional prop, and a duration;
  - the lines spoken there.
- **Selection.** The selector picks one activity using `DeterministicHash(seed, day, actor, slot)`, weighted by weather, the actor's mood or relationships, and whether a partner is free. It stays pure and deterministic, with no package dependency.
- **Interrupts.** A fixed priority ladder sits above the plan: threat, then storm, then a player conversation, then a visit, then the plan. This fixes **#39** and gives one place that decides what an NPC does next.
- **Jobs that take time (#11).** Every job gets a duration and visible stages: fetch materials, work at the station, carry the result. Workshops stay staffed through the work window.
- **Stalled residents (#9).** When a station is blocked, the resident walks to it, waits beside it, and falls back to a chore activity.

**Activities to add.** Each one uses existing places and poses where it can. New actions are marked "new".

| When | Activity | Who | Needs |
|---|---|---|---|
| Dawn | Wake, stretch, open shutters or shop | All | Door/shutter toggle via host mutation |
| Morning | Fetch water at the well, sweep the doorstep, feed animals | Workers, Della, Clara | Carry and Sweep (new); a well fixture |
| Morning | Baker carries bread to the market stall; Porter moves crates between buildings | Baker, Porter | Carry (new), props |
| Work hours | Visible work stages at stations, with sounds | All trades | Durations (#11) |
| Midday | Shared lunch at the inn or a town table, in groups of 2-4 | Residents and workers | Eat (new), Sit, Talk |
| Afternoon | Fishing from the dock or landing | Ben, Tess, Netmender | Fish (new) |
| Afternoon | Reading or sorting at the archive | Archivist, Iri | Read (new) |
| Evening | Gathering at the lantern square or fire: chatting, music, cheering | Anyone free | Play (new), Celebrate, Talk |
| Evening | Lamplighting round | Lamptender | Exists; add town-wide routes |
| Weekly | Market day: stalls in the market town, residents from other towns visit | Everyone in reach | Travel (Phase 3), stall fixtures |
| Seasonal | Festival: decorations, a group meal and dancing | Town-wide | Celebrate, group poses |
| Any | Errands to another town: deliveries, visiting a friend | Named residents, Porter | Phase 3 roads |
| Any | Ambient NPC-to-NPC chats with two-line exchanges | Pairs who know each other | Existing Talk and line system |

**Reactions to the player** (cheap, high-impact):
- Glance and turn toward a player who comes within 4 m.
- Wave and greet by name when trust is high (Wave is new).
- Comment on what the player is holding, on the weather, or on recent deeds. Gossip spreads a deed to other towns over the next day.
- React to the player building or mining nearby (**#65**): watch, and comment if it is in their town.
- Fixes for the reaction items: **#6** (release attention hold), **#8** (wildlife perception), **#12** (pet follow), **#26** (relocation through walls), **#36** (unearnable favourite deeds), **#38** (shared daily bit), **#44** (lines dropped from the Talk rotation), **#47** (refusals hide the cause), **#64** (single-conversation promise).

**Presentation:**
- Rig poses for the new actions.
- **#13** Let the speaker keep animating during a line.
- **#14** One reach rule for the UI, the ray and the host.
- Props: a bucket, a basket, bread, a rod, a book, an instrument. These are generated original assets.

**Tests:** activity selection is deterministic, every activity's place query resolves on a real seed, and the multi-day soak (**#19**) also covers the reaction tests (**#18**).

### Phase 3: several towns

**Data model:**
- A `Town` record: id, display name, character (farming, market, harbour, mining, scholarly), site anchors and buildings.
- `WorldSites` keyed by town.
- `NpcActor.homeTown`.
- `NpcSimulation` replaces its single anchor set with per-town anchors. `DailySite`, `Routine`, visits, quests, rumours and the journal resolve places through the resident's town.

**World generation:**
- `SettlementLayout` places 5 towns: a small starter camp near spawn, plus four towns of different types.
- Towns are linked by roads, with a waystation between distant towns.
- In today's 512² worlds, towns sit about 150-250 blocks apart. Smaller presets get fewer towns, and residents without a town move to their nearest town.
- In Phase 4 the same placement runs on a seeded grid of town cells (see section 6), and the spacing grows to 400-900 blocks.

**Proposed homes (D3)**, built from each resident's existing role:

| Town | Character | Named residents | Workers (2-3) |
|---|---|---|---|
| Wickkeeper Camp (start, near spawn) | Starter camp, guidance | Nell, Kate (patrols the roads from here) | Lamptender |
| Mossroot Village | Farming, gardens | Della, Clara | Caretaker, Baker |
| Glassway Market | Trade and the inn | Bram, Mara, Owen | Porter, Artisan |
| Reedwater Landing (new) | Wetland harbour | Tess, Ben | Netmender, Pondkeeper |
| Kiln Hollow (new) | Kiln, ruins, scholars | Iri | Mason, Salvager, Archivist |

Notes:
- **Kate** becomes the road warden. Her escort and patrol run between towns, which gives the player a reason to travel.
- **Clara and Della's courtship** stays in one town. Owen's market trips and Ben's dock and landing route become trips between towns.
- **Crowding** drops to about 4-7 characters per town, plus wildlife.
- **Population cap.** The global cap of 64 becomes a cap on actors simulated near players. Towns out of range keep a compact record and catch up when a player arrives.

**Travel between towns:**
- Residents commute along the roads in long hops. The commuter planner is time-sliced already; fix **#5** and **#31** first.
- Off-screen travel is resolved by schedule catch-up, but only to a connected cell (**#26**) and never in view (**#27** radii).

**Content:**
- Quest destinations, rumours (**#69**: display names with distance and direction), visit meeting places and lines that name places are updated by town.
- Lines are keyed by text hash, so changed text needs new recordings, and the generated dialogue pipeline regenerates them.

**Tests:**
- Each town's anchors are walkable and not on fixtures (extends #51).
- Each resident's whole day resolves inside its town or along roads.
- Population per town stays within budget.

### Phase 4: streamed worlds that grow

See section 6 for the design. It gets its own ADR, **0013 streamed worlds**, because it changes storage, rendering, saves, networking and simulation.

**Order inside the phase:**
1. **Chunk-based storage.** Replace the dense `BlockId[]` with a chunk map of 16³ chunks, stored as `ushort` with a palette. `VoxelWorld` keeps its API (`GetBlock`/`SetBlock`/`BlockChanged`), and bounds become "loaded or not".
2. **Generation per column.** World generation runs per chunk column, seed-pure and on background threads, replacing whole-world height and biome maps. Structures and towns come from seeded grid cells, so any column can be generated in isolation.
3. **Streaming around players.**
   - Load radius: about 10 chunks for rendering and 12 for simulation, tuned on device.
   - Unload chunks beyond about 14 chunks.
   - Remove the renderer's whole-world rebuild. Mesh and collider budgets stay per frame.
   - Sky light becomes per chunk column.
4. **Saves.** Regions already store only changed blocks as `r.<rx>.<rz>`, and now hold any number of regions.
   - Change the save from rewriting the whole regions directory to writing only the regions that changed, each atomically.
   - Store the unbounded flag and the soft limit in the manifest.
5. **Networking.**
   - Clients still generate terrain from the seed.
   - On late join, and when they walk into new areas, they ask the host for the changed blocks of each region and receive them as they need them, instead of all at once.
   - The host keeps every player's area loaded.
6. **Simulation in unloaded areas.** The environment simulation runs ungated on every peer, so it must stay in lockstep (CLAUDE.md, cross-cutting invariants). With streaming, peers load different areas, so each chunk records the tick it was last simulated. Loading a chunk then runs a deterministic catch-up from `(seed, clock, chunk)`. Crops, saplings and leaf decay get closed-form catch-up; fluids settle on load. This is the riskiest step: it needs a host/client divergence test, which does not exist today.
7. **NPCs.**
   - The NPC simulation runs only in loaded areas.
   - Towns outside them keep a compact state and catch up on load.
   - Navigation treats unloaded chunks as blocked.
8. **World edge.**
   - Remove the horizon skirt.
   - Add a soft-limit message near ±8,192 blocks.
   - Spawn and resume work without bounds.
9. **Menu.** The size selector goes. New worlds are unbounded. Old dev saves are recreated, not migrated (schema v1 is frozen).

### Phase 5: everything else

**Status (2026-12-20):** done in `1edc0e89`, `d538616f` and `06695d3d` except as noted. Done: #31, #73, #61, #40, #17, #45, #46, #71, #48, #49, #50, #72, #60, #67, #18, #19, #37, #62/63, #70, plus the stale size docs. Not done: #59 stays deferred. The performance items (#30, #54–#58, #41, #68) wait for the device measurement, which has not been taken. The wiki and website checkouts were not on this machine. Found along the way and left for a decision: the journal offers "Express interest" (Clara, Della) before the garden walk and "Invite Kate" below Friendly standing, and the host refuses both (`NpcMenuEditModeTests.KnownGaps`). The host does not yet call `Forget` for guest keys on disconnect.

The remaining review items, grouped:

**Architecture:**
- **#16** Named schedule predicates. Phase 2 absorbs this.
- **#60** `NpcMenu` helper for the journal's buttons.
- **#61** `HostileProfile` table.
- **#62/63** Host hooks in one place; static queries in small static classes.
- **#45** Explicit quest arms.
- **#46** Named constants for numbers the prose restates.
- **#70** Rename trades to jobs.
- **#71** Move `Speak` literals into `NpcLines`.
- **#72** Shared presentation radii.

**Multiplayer:**
- **#17** Profile eviction at the 128 cap.
- **#59** (deferred) Journal as a reliable message.
- **#31** Keep partial routes. Phase 3 needs this.

**Content:**
- **#37** Split spoken text from detail text.
- **#69** Display names in rumours. Phase 3 does this.

**Performance:** do these only if the Phase 1 measurement shows they matter.
- **#30** A* tie-break.
- **#54** Skip posing for invisible rigs.
- **#55** Materials per light level.
- **#56** Async model and clip loading.
- **#57** Re-claim the previous seat or bed first.
- **#58** Garden view at 1 Hz.
- **#41** Spawn pre-reject.
- **#68** Three-state meeting search.

**Wildlife:**
- **#40** A wildlife cap that scales with players. With towns spread out, this becomes per area.
- Wildlife spawn tests.

**Tests:**
- **#18** Reaction tests.
- **#19** Soak test.
- **#73** U-shaped wall test.

**UI:**
- **#67** Pilot-only items.
- **#48/#49/#50** Model resolve order, phase-offset bound, tool assets on pool return.
- **#34** NavMesh trial removal, done in Phase 1.

**Docs:**
- Rulesets per D6.
- Fix the stale size docs: `voxel_survival_menus.md:382`, `voxel_save_versioning_schema.md:25,227`, `voxel_multiplayer_networking_ruleset.md:33,444`, `voxel_world_environment_effects.md:650`, and the horizon skirt comment.
- `MEMORIES.md`.
- Wiki and website: towns, residents' homes, the new world creation flow and known issues.

## 4. Why not keep the Behavior graph for richer behaviour

A behaviour-tree package helps when designers edit behaviour visually and many branches interact. Here:
- behaviour must be deterministic and headless, because the dedicated server runs it;
- the population is small;
- schedules are authored.

A data table of day plans and activities, read by plain C#, is easier to test and diff. It also can't break on a package update. If you later want designers to author behaviour visually, a small editor window over the same table is cheaper than bringing the package back.

## 5. Crowding

Phase 3 moves the population from one cluster of about 22 characters to five towns of 4-7 each. Phase 4 then spreads the towns out:
- **About 150-250 blocks apart in a 512² world.** At walking speed that is roughly one to three minutes of travel.
- **About 400-900 blocks apart in a streamed world.** That is long enough for the road to matter, and short enough that a market-day trip fits in a day.

Ambient life on the roads comes from three sources: Kate's patrol, residents on errands, and wildlife.

## 6. Should worlds grow on demand

**Yes. Drop the size presets and generate as the player explores.** Today's largest world is 512 blocks across, and it is all held in memory at about 128 MiB plus a mesh for every chunk. A streamed world keeps only the area around players: about 21 × 21 columns × 8 chunks, which is roughly 3,500 chunks. At 2 bytes per block with palettes, that is about 30 MiB, so it fits a Quest better than today's x_large preset.

**Three limits remain, and the plan keeps them:**
- **Height stays 128.** Unbounded height would change lighting, generation and the save format for little gain in VR.
- **A soft limit of ±8,192 blocks from spawn.** Unity positions are 32-bit floats. Far from the origin, positions lose precision, and in VR that shows as jitter in hands, held items and physics. At ±8,192 blocks, positions step in about 1 mm increments, which is safe. Going farther needs a floating origin, which re-centres the world around the player. That is possible later, but it touches every system that stores world positions, so it is out of scope here.
- **Changed blocks stay host-authoritative.** Clients generate terrain themselves. Only player edits travel, region by region as players move.

**What it costs:**
- Phase 4 is the largest change in this plan. It touches storage, generation, rendering, lighting, saves, networking and the environment simulation.
- The lockstep catch-up in step 6 needs careful design and a divergence test.
- Three rulesets that currently rule out infinite worlds must change (D6).

**A smaller alternative.** Raise the largest preset to 1,024² with chunk storage and streaming, but keep fixed bounds. This gets most of the memory benefit, avoids the open-ended save and edge questions, and could ship first as a stepping stone. If you want to reduce risk, do this first and remove the bounds afterwards.

## 7. Risks

| Risk | Mitigation |
|---|---|
| Lockstep breaks when peers load different areas | Per-chunk last-simulated tick, deterministic catch-up, and a new host/client divergence test before Phase 4 merges |
| Quest frame time, with more activities and more towns | Phase 1 baseline; simulate only in loaded areas; per-area caps; the profile-gated review items |
| Re-recording lines that name places | Batch the place-text changes in Phase 3. The text-hash sweep test catches any missed line |
| Save churn during alpha | Schema v1 stays frozen; dev saves are recreated, per CLAUDE.md |
| Phase 4 overruns | Phases 2 and 3 ship value without it. The 1,024² bounded step is a fallback |

## 8. Validation per phase

**Every phase:**
- Filtered EditMode and PlayMode runs per change, then the full gate and `check-test-suites.py`.
- Diff the whole tree after each Unity run (CLAUDE.md), and revert package `.meta` churn and the URP asset deletion.

**Phase 1:**
- APK and server build after the package removals.
- A Quest 3S frame-time capture.

**Phases 2-3:**
- A soak test over several game days.
- On a headset: a day in each town, a market day, a trip between towns.

**Phase 4:**
- Walk 2 km out and back on a headset while watching memory and frame time.
- A two-headset LAN session where the players split up and rejoin.
- A dedicated server with players far apart.
