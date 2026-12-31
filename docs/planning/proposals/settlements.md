# Settlement design decisions and open proposals

Use the [living settlements rules](../../game-design/rulesets/voxel_living_settlements_ruleset.md) and [streaming decision](../../architecture/decisions/0013-streamed-worlds.md) for the approved design. The alternatives and validation ideas below are planning inputs. Track remaining implementation in GitHub.

## Why not keep the Behavior graph for richer behaviour

A behaviour-tree package helps when designers edit behaviour visually and many branches interact. Here:
- behaviour must be deterministic and headless, because the dedicated server runs it;
- the population is small;
- schedules are authored.

A data table of day plans and activities, read by plain C#, is easier to test and diff. It also can't break on a package update. If you later want designers to author behaviour visually, a small editor window over the same table is cheaper than bringing the package back.

## Crowding

Phase 3 moves the population from one cluster of about 22 characters to five towns of 4-7 each. Phase 4 then spreads the towns out:
- **About 150-250 blocks apart in a 512² world.** At walking speed that is roughly one to three minutes of travel.
- **About 400-900 blocks apart in a streamed world.** That is long enough for the road to matter, and short enough that a market-day trip fits in a day.

Ambient life on the roads comes from three sources: Kate's patrol, residents on errands, and wildlife.

## Should worlds grow on demand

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

## Risks

| Risk | Mitigation |
|---|---|
| Lockstep breaks when peers load different areas | Per-chunk last-simulated tick, deterministic catch-up, and a new host/client divergence test before Phase 4 merges |
| Quest frame time, with more activities and more towns | Phase 1 baseline; simulate only in loaded areas; per-area caps; the profile-gated review items |
| Re-recording lines that name places | Batch the place-text changes in Phase 3. The text-hash sweep test catches any missed line |
| Save churn during alpha | Schema v1 stays frozen; dev saves are recreated, per CLAUDE.md |
| Phase 4 overruns | Phases 2 and 3 ship value without it. The 1,024² bounded step is a fallback |

## Validation per phase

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

## Considered and rejected

- **NavMesh for NPC pathing.** The world is mineable and edits are frequent, so a baked mesh goes stale. The existing trial can only shortcut a flat single step the voxel A* already handles. Worth it only if the Quest measurement shows a clear frame-time win, and even then only as an optional hint adapter.
- **An Animator per NPC.** 30+ species share one 23-joint procedural skeleton with pose-rate LOD. Animator update cost and clip memory would be worse on Quest. Worth revisiting only for hand-authored hero animations on a few named residents.
- **A DOTS/ECS or Jobs/Burst rewrite.** The population is capped at 64 and decisions read the live managed `VoxelWorld`, and every search is already bounded. Worth it only if profiling shows NPC posing or search as a material share of the frame after the cheap fixes. The first candidate would then be pose math in a Burst job over a `TransformAccessArray`, not the simulation.
- **A behaviour tree package, GOAP or utility AI.** Schedules are authored and the population is small. An ordered early-return ladder plus named schedule predicates is clearer, deterministic and headless-safe. The existing Unity Behavior graph already shows the cost of a package for a two-leaf selector.
- **A full typed schedule state machine or per-kind schedule table replacing `Routine`.** It cannot express the turn, weather and per-actor conditions, and carries high regression risk. Named predicates give the shared truth at far lower cost.
- **ID-based dialogue on the wire right now.** The text-hash key deliberately guarantees caption and audio match, it is test-guarded, and only English ships. Defer until a second locale is scheduled.
- **A required `INpcHost` interface in place of the optional hooks.** The null defaults are intentional and the tests depend on them. Group and document the hooks instead.
- **An adaptive snapshot rate or a client-side NPC simulation.** This would break the host-authority and self-repair properties to save under a few KB/s per guest.
