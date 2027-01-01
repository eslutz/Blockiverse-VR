# Voxel Electricity and Automation Ruleset

**Status:** Intended gameplay rules; balance values provisional. Companion to [Addendum M](../../architecture/addenda/M-electricity-automation.md) and [Addendum L](../../architecture/addenda/L-hybrid-water.md).

## 1. Scope and progression

First deliver steam generation, wire, area distribution and electric lights. Extend with capacity, breakers and grouped switches, then sensors and machinery, alternative generation and settlement integration. No structure detection, voltage, resistance, per-appliance wiring or external service. Existing non-electric lights and quests remain valid. All initial components must be craftable without electricity. Bronze boiler, Rosycopper wire and glass fittings are candidate materials; recipe quantities and stations are to be validated against existing progression.

## 2. Components

Proposed canonical IDs (verify against registry before adoption): `steam_boiler`, `electric_wire`, `electric_junction`, `power_distribution`, `electric_ceiling_light`, `electric_wall_light`, `electric_post_light`, `electric_wall_switch`, `electrical_pairing_tool`. Use existing `campfire`. A boiler mounted immediately above a lit campfire forms one generator. Campfires consume no fuel, including ordinary cooking. Preserve weather extinguishing and manual relighting; the boiler itself is not shelter. A missing or extinguished fire stops generation without emptying the tank.

## 3. Water and generation

Use Addendum L's finite freshwater units. Tank capacity initially one block. Transfer only available water and free capacity atomically; retain bucket remainder, reject brine and other fluids. Creative Water adds one block to an empty tank; partial fills use buckets. No free automatic refill. Track fractional consumption deterministically across changes and saves. Steam is a measured sink, not a liquid source. Dismantling retains remaining water and fractional progress once. Copying creates empty tanks.

Full tank runtime in simulated minutes for one generator, continuously lit:

| Difficulty | 1 enabled area | 2 | 3 |
|---|---:|---:|---:|
| Easy | 96 | 64 | 48 |
| Normal | 64 | 42 min 40 sec | 32 |
| Hard | 48 | 32 | 24 |

For each connected network, T is the single-area runtime above, B is the count of distinct connected enabled non-tripped distribution blocks, and G is the count of enabled generators with heat and water. If B or G is zero, consumption is zero. Otherwise each running generator consumes (1 + B/G)/(2*T) tanks per simulated minute. Integrate the old rate up to a state change, then recompute. A dry generator contributes nothing. Enabled areas consume water even with all appliances off. Opening a breaker removes that area from consumption. No arbitrary hard distribution count limit; runtime is the practical constraint. Two full Normal generators with three areas run 51 min 12 sec. Difficulty changes must not create water. Tune combined bucket effort and refill frequency on hardware.

## 4. Wire and distribution

Connect terminals through explicit wire routes and junctions; crossing wires do not connect implicitly. Preview route, cost and validity; commit inventory and topology together. A break disconnects downstream equipment unless another intact route exists. Loops never multiply supply or demand. Distribution blocks do not create power.

Trial coverage is 17 × 9 × 17 cells, inclusive offsets ±8 horizontally and ±4 vertically from the distribution block. Walls and floors do not block it. Use fixture anchor cell for eligibility. Placement and selection show the same nonblocking outline, including when unpowered; indicate clipped simulation boundaries and in-range devices. Assign each fixture to one eligible authorized block, nearest by default with stable position tie-break. Show assignment and allow explicit reassignment. Overlap does not join networks or bypass breakers. If the assigned block disappears, offer reassignment rather than silently changing networks.

## 5. Capacity and outages

Trial 20 units per running generator; lit fixture 1, future fan/door 2, pump 4, workshop machine 5. Only operating loads count. A requested overload trips the requesting branch. On partial generation loss, trip newest enabled branch with active demand until remaining demand fits. Persist enable order. Total generation loss is an outage, not a breaker trip. Restore oldest branches first, checking capacity. Reset requires deliberate action and sufficient capacity. Preserve device switch state while dark; allow switching off during outages. Never repeatedly auto-reset. Show actual cause, remaining capacity and water runtime; no fuel countdown.

## 6. Controls and later devices

Fixtures have local switches. Pair wall switches with one or more devices through explicit select/confirm using a crafted tool. Power and control links are separate. Validate permissions and power before operating; preserve manual exits during outages. Later sensors, timers and relays use bounded event processing and visible loop faults. Pumps, waterwheels, wind, solar, batteries, conveyors and other machinery are future extensions, not first-release requirements. Define energy storage losses and dispatch before combining sources; pumping water uphill must cost more than recovering its flow can yield. Settlement automation must not block existing quests or services.

## 7. Simulation, presentation and authority

Use event-driven connectivity and demand updates, with deterministic elapsed-time consumption on the shared world clock. Bound dirty graph work and memory; avoid per-wire per-frame scans. Respect ordinary chunk edges and existing simulation domains; unavailable paths suspend without catch-up, preserve assignments and recheck on return. Camera distance and graphics quality never change power. World authority validates reach, permissions, resource costs and current state. Solo requires no network. Save and replicate topology, identities, tank contents, fractional progress, fire state, breaker order, switches, assignments and pairings coherently. Rebuild derived graph before actions. Reject incompatible required electrical rules and protocol state under Addendum C.

Powered lights contribute to shared logical light. Local dynamic light, shadow, steam, animation and audio budgets are presentation only. Provide accessible status, route preview, coverage, low-water warning, capacity and outage explanations. Use accepted results for final effects; canceled gestures spend nothing. Creative copies have fresh IDs and empty stores, remap internal links only, and reject stale undo that duplicates resources.

### 7.1 Fittings in structure templates

[Addendum N](../../architecture/addenda/N-structure-templates.md) defines optional design slots for fittings. A template may store compatible blocks, mounting faces, local terminal keys and complete internal routes. Rotate each attachment, endpoint and wire segment in the same coordinate system as the building. Check backing, terminal existence, route legality, boiler position and weather exposure in the final placement. Reject dangling internal references. Report and omit external links on capture.

Allocate fresh device identities for a manual copy. Remap internal links within that copy, then resolve real terminal connections and area coverage using §4. Never clone a network identity, paired external switch, volume, fractional progress, breaker history or live power state. A copied tank is empty. A restored original retains its saved contents and consumption progress. A distribution block can reach an eligible fixture across a property line even if the two designs have different owners, subject to existing permissions.

Commit remapped devices with the same edit as their supports and wiring. If the operation cannot safely restore all affected state on undo, refuse it. Preserve ordinary settlement lamps and independent quest targets. A structure marker supplies neither electricity nor water.

## 8. Validation

- Build and light a workshop, then add a garden branch. Switching off garden lights does not reduce water use; isolating its distribution block does.
- Test exact coverage offsets (8,4,8), (9,0,0), (0,5,0); only first qualifies. Repeat without walls or roof.
- Overlap two networks; count each fixture once. Cut wire and verify outage, then restore or reassign.
- Pour an Easy bucket into a half-full tank: retain 3.5 blocks. Repeat all difficulties and save mid-fraction; compare dry tick with uninterrupted run.
- With two generators and 15 + 10 units of branch demand, lose one generator: newest branch trips, older remains lit. Reset requires five fewer units or restored generation.
- Verify fuel-free campfire cooking and generation, rain extinguishing, relighting, dismantling, copy/undo and no water duplication. Test paused solo, dormant regions, guest reconnect and late join.
- Profile busy village dusk, wire splits and sustained steam on warm Quest 3/3S; compare logical outcomes across graphics settings. Preserve 72 FPS target and essential feedback.

All numerical balance values are candidates until playtesting; implementation agents choose internal APIs and data structures within these rules.

For template placements, turn a wired workshop through all allowed rotations. Place two copies far enough apart to separate coverage. Fill and start one, then save and return. Verify one active installation, no duplicated water and no remote links to the source. Repeat with overlapping coverage and remove one copy through a valid undo before operating it.
