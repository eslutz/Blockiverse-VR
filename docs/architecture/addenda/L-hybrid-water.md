# Blockiverse architecture plan — Addendum L

**Hybrid water · Finite freshwater and buildable springs** · Revised January 1, 2027

Design direction for the freshwater system. This addendum extends Sections 6 and 7 of the architecture plan and Addenda B, C, G, H and J. Start with two controlled test sites. Existing builds still use the earlier source-and-flow model.

## Start at the village pool

Break one block in the pool wall. The upper water runs out through the opening, follows the bank and collects downhill. Watch the waterline inside the pool drop. If the breach starts halfway up the wall, water below that edge stays in the pool. Repairing the wall stops the leak. The player still has to bring the lost water back or feed the pool from a spring.

**The pool stores water. A spring supplies it.** Once emitted, spring water behaves exactly like water tipped from a bucket. The old ten-block freshwater limit no longer decides where a stream ends. Terrain, available volume, the space downstream and the rate of supply do. This applies in Survival and Creative, including on player-built terraces.

## The shared rule

| Situation | Expected result |
| --- | --- |
| Open space below | Fall into available space first. Water that lands can spread or continue downhill. A fall adds no volume or supply. |
| Connected basin | Share water through open faces toward a level surface. Lower ground fills first. A ridge holds water back until it reaches the lowest open edge. |
| Narrow or wide breach | An opening passes only the water that can reach its lower edge, called the sill. More open width can pass more water. A blocked downstream channel can slow discharge. |
| Continuing inflow | A narrow outlet can leave the pool above the sill. With no remaining feed, drainage tapers and leaves the volume that the basin still contains. |
| Thin sheet | Keep the stored amount even when local rendering fades it. The first pass introduces no drying, infiltration or automatic refill. |
| Capped or obstructed bore | Stop adding water. Previously emitted water continues moving. Resume only once the bore is open and there is somewhere for the next increment to go. Never bank missed output. |

A spring contributes a steady amount per open bore per unit of simulated time, limited by actual room for discharge. Adjacent bores share a name and an outline for interaction. Each still produces independently. Splitting, merging or reloading a group never multiplies its supply.

## Survival · Make a spring

Craft a reusable **Well Auger** (`well_auger`). The tool is the progression investment. Each new bore still takes excavation and one successful use of the auger. Final ingredients, station and bore output need playtesting. Avoid consuming a new auger for every square.

**Initial depth rule.** Count the first solid block removed at the local surface as block one. Dig two blocks with ordinary tools. Use the auger on the exposed third block. A player-built terrace qualifies. The player can create a high waterfall without plumbing from sea level.

| Step in one horizontal column | Example starting at block Y = 72 |
| --- | --- |
| Before the first qualifying removal | Record the exposed ground block at 72 as the starting height for this column. Thin decoration, fluid and a tunnel ceiling cannot establish a false surface. |
| Excavate | Remove blocks 72 and 71 in order. Both spaces must remain clear of solids. Water in an otherwise open shaft does not change the reference. |
| Drill | The auger targets the intact floor at 70. The authority validates reach, permission, tool, recorded depth and the current floor before creating one open bore. |
| Widen | Excavate another column and drill at 70. Only edge-adjacent bores at the same elevation form one spring. Diagonals and different heights stay separate. |
| Regulate | Cap one bore to stop only its supply. Remove the cap to reopen it. A blocked open bore resumes when space returns. A deliberate cap stays closed across reloads. |

Record the reference on the first qualifying dig, before changing the cell. Do not recalculate from the bottom of a hole, the player's head or a neighboring column. Save unfinished work with the world. A solid refill in the shaft, a changed floor or rebuilding the column above it invalidates that unfinished record. Start a fresh qualifying cut from the new surface. A deeper ordinary dig cannot promote itself into a completed bore. Once drilled, persist the bore independently of its former excavation record. Terrain edits elsewhere leave it alone.

**How a deep bore reaches the surface.** Treat the bore as a feature with an outlet into its own open shaft. Newly supplied volume can fill that shaft from the bottom and raise the connected free surface. When the rim spills, the water follows gravity. A sealed outlet pauses. The first pass provides no pumps, pressure-driven uphill pipes or flow through solid ceilings.

## Survival · Carry water

One full voxel always holds the same physical volume. Difficulty controls how much a full bucket carries. Let `Q` be the integer units in one full cell. Choose a multiple of four so the smallest bucket is exact.

| Difficulty | Capacity in blocks | Capacity in units | Example if Q = 16 |
| --- | ---: | ---: | ---: |
| Easy | 4 | 4 × Q | 64 |
| Normal | 1 | Q | 16 |
| Hard | ¼ | Q ÷ 4 | 4 |

A bucket stores its **actual contents**. Scooping removes the lesser of free bucket space and accessible water. Pouring adds the lesser of the amount carried and the free space at the destination. Use a bounded search through connected, reachable water or available space near the selected face. A direct bucket action at a tagged ocean uses the boundary rule below. Never reach through a wall, a sealed rim, an unloaded boundary or another liquid. Commit the world and the item together. Reject an invalid transfer without changing either.

**Example.** An Easy bucket contains four blocks. A basin has room for one and a half. The basin gains one and a half and the bucket retains two and a half. At the candidate precision the transaction is 64 → 24 placed + 40 carried. The same bucket can take more water later. Lifting water from a spring-fed pool leaves the bore intact.

Keep contents through hand swaps, drops, storage, saves and reconnection. Never multiply contents by a new difficulty setting. For the initial balance test, require a full bucket for the existing one-flask recipe and return the empty vessel. Reject a partial ingredient intact. Review that balance separately from the physical transfer rule. Bucket capacity cannot change spring output.

## Creative · Choose a volume or a supply

| Palette entry | Result of one accepted placement |
| --- | --- |
| **Water** | Add exactly one full cell of finite freshwater, independent of difficulty. If the local destination cannot take a full measure, decline without a partial placement. |
| **Spring** | Create one open bore (`freshwater_spring`) at the chosen elevation. Skip the auger and excavation checks. Use the same output, cap and adjacency rules as Survival. |

Show different previews for stored water and a persistent supply. Removing or capping a spring stops future emission. It cannot retrieve water that has already flowed away. Undo must validate the affected state and permissions. Decline a stale reversal that would duplicate or erase redistributed water. Preserve existing limits on guest actions and bulk editing.

## Simulation contract

**Authority.** Continue evaluating `FluidFlowService` on the synchronized world tick. Keep freshwater state in the world simulation, available without a camera or headset. Trial integer fill from zero to `Q` per cell, starting with **16 units per full cell**. Settle the resolution, flow cadence, output per bore and transfer limit per opening after the two reference worlds pass. Version those choices together. They cannot vary with a client's graphics settings.

**A candidate step.** Use the following as an implementation starting point. The observable behavior and conservation checks govern acceptance.

1. Apply accepted edits once in stable order. Wake the changed cells, affected faces, supports and outlets. A solid placed in water must displace it into valid capacity atomically or the edit must fail.
2. From a consistent state, reserve downward transfers first. Then resolve lateral transfers using connected water levels, exposed openings, available volume above the sill and downstream capacity. Resolve competing edges in a deterministic order and reserve each donor unit and recipient space only once.
3. Admit only spring output that fits. Count actual accepted output per bore. Bound any fractional rate remainder to a fraction of a unit. Never accumulate a blocked bore's missed deliveries.
4. Commit the transfers together. Wake changed neighbors and keep pending work in a stable order. Newly reached water advances on a subsequent step. Put settled areas to sleep and wake them on edits, arrivals or newly available outlet space.

A one-unit rounding difference must not become a permanent dam. Test long flat channels with a continuing feed. If local neighbor updates stall, propagate available downstream capacity along the connected level or redistribute a bounded section of that level deterministically. A transfer budget limits work per tick, never total distance. Avoid endless exchanges of the last unit between equal neighbors.

**Conservation check.** Sum finite freshwater in loaded and dormant cells, water-bearing plant cells, frozen reserves and carried or stored buckets, including dropped items. Under [Addendum M](M-electricity-automation.md), include the water in installed, carried, stored and dropped boilers. Count each unit once. Record water used for steam as explicit consumption. Changes must equal measured supply and withdrawals.

```text
ending volume = starting volume
              + admitted bore output + accepted Creative additions
              + measured imports from the legacy ocean
              - measured exports to the legacy ocean
              - explicit consumption, conversions and authorized removals
```

Internal transfers, cap changes, sleep, saving, restoring, chunk movement and visual fading contribute zero. A frozen cell reserves its water once. Thawing releases that same reserve. Record actual consumption, including a recipe or destroyed water-bearing item, separately from movement. Never correct an unexplained discrepancy by silently adding or discarding water.

## Where freshwater meets the existing world

These are the initial integration choices. Verify them on authored terrain and generated saves before expanding the scope.

| Boundary | First-pass rule |
| --- | --- |
| Village basins, inland lakes, freshwater caves and raised pools | Initialize the volume once after the banks and structures are known. A generated inland source becomes one full measure of stored water. Only an explicitly placed bore produces a continuing supply. Preserve drained cells against regeneration. Use the compatible generator and saved dimensions for the site. |
| Legacy ocean | Use an explicit generator tag for the fixed reservoir. Never classify a body of water by size, altitude or a connection the player has just dug. No automatic transfer across the tagged boundary. Only an explicit bucket action can import or return a measured amount. The tagged ocean level stays fixed. A channel to the ocean cannot manufacture an inland spring or silently destroy a spill. |
| Brine and Emberflow | Retain their existing sources, reach, timing and collection rules. No freshwater–brine mixing. Continue converting a contacted Emberflow source to black basalt under the existing reaction rule. No new freshwater is created. |
| Ice and weather | Freeze only full, settled, eligible finite cells. Bind exactly one full measure to the resulting ice until thaw or explicit consumption on harvest. Ordinary frostglass has no such reserve. Rain and soil moisture do not refill pools. |
| Plants, paths and inhabitants | Water inside a plant cell is counted once. Recheck depth, salinity, irrigation, wet fixtures, wildlife access and walkable exits after a change. Never restore a drained pond to repair a quest. A bridge requires an actual channel underneath. |

## One waterline for gameplay and presentation

For an exposed cell with bottom elevation `y` and positive fill `f`, the physical top in block units is **`y + f / Q`**. At the trial precision, four units mean a quarter-block layer. Zero is dry. A continuous stack has one exposed top. The shared surface query supplies the undisturbed mesh, targeting, swimming, foot and body contact, breath, teleport checks, underwater fog, lighting and sound.

Keep the current distinction between body support and eye immersion, including the 6 cm eye transition band. Use the same physical height for both eyes while retaining the appropriate view for each. A decorative wave, culled draw call or delayed mesh cannot make the player drown. At a shared face hide overlap and show only a real step. Preserve color and salinity even where equal-height freshwater and brine meet without a visible wall.

## Save, streaming and multiplayer

- **Ordinary chunk edges** pass water across loaded neighbors in the same simulation domain. Invalidate both sides when the amount changes, even if the material stays freshwater.
- **Streamed terrain** follows the implemented [ADR 0013 boundary](https://github.com/eslutz/Blockiverse-VR/blob/e9bc4b76da85b8edde80b194a2f31b5c8251ee71/docs/adr/0013-streamed-worlds.md#L49). Peers simulate the core in lockstep. Only the authority advances the frontier. Keep the core–frontier boundary closed under `SimSees`. Never send water into an absent column. Pause dormant state and wake eligible edges on adoption. No catch-up burst of spring output.
- **One coherent revision** covers fill changes including dry overrides, bore location and cap, unfinished dig references, ice reserves, bucket quantities, ocean classification, simulation tick and enough pending work to resume deterministically. Rebuild derived groups, surfaces, audio and render meshes. Never debit a bucket in a different save generation from the receiving basin.
- **Shared sessions** use authority-validated actions. Resolve simultaneous scoops against remaining water. Retried actions cannot apply twice. Restore a complete snapshot and newer ordered changes before enabling interaction. A locally predicted splash cannot grant water. See Addenda B and C.
- **Compatibility** requires the same water rules, precision, timing and content definitions. Keep a mismatched world intact and offer a separate new slot. A matching alpha schema number alone cannot establish compatibility.

### Existing freshwater

Do not silently reinterpret an existing save. For a supported offline converter, use a separate copy with a known generator baseline and a verified ocean classification. Apply edits before measuring the old water. Map each inland source to `Q`. For each occupied flow cell integrate its two undisplaced surface triangles over the footprint once, round to the nearest unit with ties up and clamp to 1…Q. Preserve dry cells. Report the resulting quantization. Create no implicit bores or excavation history.

One old full freshwater bucket represented one block. Preserve that amount. On Easy it becomes a quarter-full bucket. On Normal it stays full. On Hard it needs the original vessel and three empty vessels from the same inventory. If the split, ocean classification or source geometry cannot be verified, refuse conversion and retain the original. No converter is promised for the alpha. Test conversion separately from loading an already compatible save.

## What is open for tuning

| Decision to validate | Comparison |
| --- | --- |
| Precision and solver | Start with 16 integer units per block on the shared tick. Check tiny residuals, long flat runs and the cost of sparse updates before choosing a final representation. |
| Flow and supply | Tune per-bore output separately from outlet throughput. Measure equal time intervals with one and two bores and with one and two open spillway cells. |
| Progression | Start at three blocks deep. Check effort on level ground and player-built terraces. Choose the auger recipe and verify that a full-bucket flask recipe works fairly at all three capacities. |

## Acceptance before rollout

Start with the **village pool** and a **hand-authored spring valley** containing a high terrace, a channel longer than ten blocks, a low catch basin and an adjustable dam. Use identical starting states for each comparison. Record starting and ending amounts, admitted supply, outlet discharge and any explicit withdrawals. An unexplained difference of one unit fails the check.

| Scenario | Evidence to collect |
| --- | --- |
| Village pool breach | Open the one-block border, then try a higher sill on a fresh copy. Check the falling upstream surface, downstream pooling and tapering flow. Reseal and reload. The retained level reflects the opening and available water. |
| Spring-fed dam | Measure one bore, then two edge-adjacent bores with ample outlet space. Expect twice the admitted supply over the same interval. Narrow and widen the spillway. Cap one, then both. Verify stored water continues moving and a blocked bore never pays out missed ticks. |
| Bucket transfer | Check full, partial, zero-room and insufficient-water transfers at all three difficulties. Repeat the four-block Easy pour into 1½ blocks of space. Save mid-transfer sequence, swap hands and reopen storage. Rejected operations change neither side. |
| Creative waterfall | Place Water and Spring separately at the same height. The finite pour ends. The spring sustains the fall beyond the old reach, then subsides when capped. Verify equal behavior on a player-built Survival terrace. |

Repeat the tests through a normal chunk edge, at a closed simulation boundary, after unload and reload, and with a late join or conflicting guest action. Vary frame rate and visual quality while comparing equal simulation ticks. Profile the busiest breach and the settled basin on Quest 3 and 3S under Addendum H. Keep its existing swimming test hold until the recorded stall is understood. Record the chosen precision, bore output, transfer budget and observed limitations before locking the rules for release.

## Electricity integration — Addendum M

Extend the conservation ledger to installed, carried, dropped and stored boilers. Bucket-to-tank transfers are atomic and preserve actual quantity; reject non-freshwater. Steam is an explicit measured withdrawal, never a source of liquid. Preserve fractional consumption across rate changes, saves and dismantling; copied boilers are empty. No pumps or waterwheels are required for the first water or electricity release.

## Fit buildings around water · Addendum N

For [template sites](N-structure-templates.md), reserve the pool bed, bank, outlet, spillway, downhill route and catchment before grading adjacent lots. A road crossing needs a real open section under its deck. A stilt design needs a supported bed for each post and sufficient flow space between posts. Reject a fit that buries a bore, creates an unintended dam, floods a required room or relies on water as structural support.

Initialize approved inland fill once after the final geometry is known. A water marker describes a location. Only the world plan may assign initial volume or an explicit bore and cap. A copied basin starts dry. Manual placement must refuse an unsafe change to live water or a bore. Keep saved drains and caps through reload, even if the catalog later changes.

Repeat the village breach with a walkway, then with a solid obstruction. Compare water reaching the lower basin, total stored volume and remaining dry access. A road or decoration pass cannot refill the pool or disguise an obstructed channel.
