# Blockiverse architecture plan — Addendum M

**Electricity and automation · Steam generation and area distribution** · Revised January 1, 2027

Design direction for the first electrical system. This addendum extends Sections 4, 6 and 7 of the [architecture plan](../architecture-plan.md). It uses the freshwater rules in [Addendum L](L-hybrid-water.md), the solo progression in J, the interaction and performance requirements in G and H, and the recovery and compatibility rules in B and C.

## The first light

At dusk, fill a boiler above a campfire, light the fire and run a length of wire to a distribution block in the workshop. A flywheel starts turning. Fit a lamp above the workbench and flip its switch. Move it to the opposite wall and it still works. No rewiring is necessary.

Now extend the wire to a second distribution block beside the garden. Before connecting it, check the boiler gauge. The same water will run out sooner. The player can refill more often, switch off the workshop branch at night or build a second generator.

**Wire the generator to the distribution blocks. Place appliances anywhere inside their coverage.** The size and shape of a building never enter the calculation. A roof, a shared wall, a mine tunnel and an open field follow the same rule.

## Build the generator

| Component | What the player does |
| --- | --- |
| Campfire | Build and light an ordinary Campfire. It consumes no fuel. An extinguished fire stops generation. |
| Boiler | Craft the boiler assembly and mount it immediately above the fire. It includes the steam engine, flywheel and electrical terminal. Fill it with freshwater. |
| Wire | Craft wire, select a terminal and lay a route to a distribution block. Preview the route, required length and available wire before committing. |
| Distribution block | Place it, check coverage and connect the wire. A physical breaker lets the player isolate the area or reset a trip. |
| Electric fixture | Place a light in range and use its own switch immediately. A separate wall switch is optional. |

Start with Rosycopper wire, a bronze boiler assembly and glass light fittings. Use the existing kiln, Bellows Forge and Build Table progression. Confirm ingredients and yields in playtests. A player must be able to craft the first working system without electricity.

Join wire at terminals or explicit junctions. Crossing wires do not connect by accident. A second distribution block can tap the same run. Its breaker controls only its own area, so shutting down the workshop leaves the garden connected. If the shared wire breaks, every block beyond the break loses its feed unless another intact route exists.

Treat the mounted pair as one generator. Keep one water tank and the Campfire lit state. Campfires require no ongoing fuel, whether standalone or assembled. Preserve cooking contents, station permissions and weather rules. Check exposure above the assembly so the boiler alone cannot shelter its own fire. Losing the heat source leaves the water in the boiler. Relighting a fire restores service if the other conditions still hold.

In Creative, offer the components and fixtures directly in the palette. The Water entry adds one block to an empty tank under Addendum L. Use a bucket for partial top-ups. Preserve the same operating rules, including refills, capacity and trips, so a player can test a Survival design. Apply the usual world and guest permissions.

## Freshwater and refills

**Every steam generator eventually needs a refill.** A running boiler consumes freshwater at a steady rate for its current difficulty and number of connected, enabled distribution blocks. Even an area with every lamp switched off costs water while the player keeps its distribution block energized. Opening that breaker saves water. A disconnected, disabled or tripped block costs nothing.

Use the actual bucket contents from Addendum L. Transfer only the amount that fits and leave the remainder in the bucket. Reject brine and other fluids without spending anything. Include boiler contents in the world's finite water total. Moving water between a pool, bucket and boiler preserves volume. Steam consumption is an explicit withdrawal. Steam particles cannot refill a pond.

### First balance test

Try a tank holding **one full block of freshwater**. The figures below assume a full tank, one generator, continuous heat and unchanged connections. Minutes measure elapsed simulation at normal speed. The tank size, timings and curve are playtest values.

| Difficulty | One full bucket | 1 distribution block | 2 distribution blocks | 3 distribution blocks |
| --- | --- | ---: | ---: | ---: |
| Easy | Fills four empty tanks | 96 min | 64 min | 48 min |
| Normal | Fills one empty tank | 64 min | 42 min 40 sec | 32 min |
| Hard | Fills ¼ tank | 48 min | 32 min | 24 min |

One Hard bucket should carry a single area through the 12 minutes from dusk to dawn on the standard new-world calendar. A full Normal tank should last two complete days under the same load. Check the actual number of trips for water; no fuel trips are required. The smaller Hard bucket already increases the effort of refilling.

For each connected steam network, let `T` be the full-tank runtime with one distribution block, `B` the number of distinct enabled distribution blocks reachable through intact wire and `G` the number of connected generators with heat, water and generation enabled.

```text
When B or G is zero, steam consumption is zero.
Otherwise, each running boiler uses (1 + B/G) / (2 × T) tanks per minute.
```

The first term pays for keeping each engine running. The second shares the distribution cost across the engines. On Normal, three blocks run for 32 minutes on one full boiler. Two full boilers together serve those same three blocks for 51 minutes 12 seconds. A second engine gives longer service and more capacity at the cost of crafting and filling another tank.

Count each block once, even in a wiring loop or where two areas overlap. Recalculate after a connection, breaker, heat or water change. Keep the previous rate up to the moment of the change. A dry engine contributes nothing. An idle boiler uses no water. A lit Campfire consumes no fuel. Expansion carries a recurring cost without imposing an arbitrary connection limit.

## Show exactly where power reaches

Try a **17 × 9 × 17 block** volume centered on the distribution block, extending eight cells in each horizontal direction and four up and down. Include the outermost cells. A fixture qualifies by the cell where it is anchored. Use that same test for preview, placement and operation. Walls and floors do not block coverage.

- **While placing**, outline the full volume, mark the upper and lower boundaries and highlight devices in range. Update the preview as the player aims. Show the projected change in runtime when a wire connection would bring the area online.
- **When selected**, show the same outline even if power is out. Distinguish devices assigned here, devices served elsewhere and unassigned devices. Identify the feeding network, demand, remaining capacity and breaker state. Hide the overlay when selection ends.
- **At the edge**, identify why a device is outside coverage. Show any world or simulation boundary that clips service. Let players inspect the range from inside it without an opaque wall across their view.
- **Where areas overlap**, attach a new device to one eligible block. Prefer the nearest authorized block and break ties by stable world position. Show the choice and allow reassignment. A device draws power once. Overlap never joins networks or bypasses a breaker. If its assigned block disappears, offer another connection.

Use icons, text and line patterns alongside color. Keep wire placement, valve operation, pairing and breaker reset usable seated, with either hand or with one controller. Offer point-and-confirm alternatives to physical gestures. Cancel an interrupted preview without spending wire.

## Capacity and controls

Water determines how long the system can run. Electrical capacity determines what can run together. Start with **20 power units per running generator** and **one unit per lit fixture**. Trial a two-unit fan or powered door, a four-unit pump and a five-unit workshop machine when those devices arrive. Connected generators add capacity. Distribution blocks only extend reach.

If switching on a device overloads the network, trip the breaker on its distribution block. Keep other areas running within capacity. If a generator drops out and some capacity remains, trip the most recently enabled branch with active demand, repeating only until demand fits. Preserve that order across saves. Complete loss of generation is an outage. Show the cause and leave breaker positions intact. On restoration, check demand against the available supply in the same priority order, keeping the oldest branches on first.

Show the player which branch tripped and how much capacity is missing. Let them switch off loads while the branch is dark. Require a deliberate reset and refuse it if the requested load still exceeds supply. Never cycle a breaker repeatedly. A disconnected lamp remembers its switch position.

**Pair controls independently of the power wire.** Use a crafted tool to select a switch, select one or more devices and confirm. Show the group before changing it. A paired control can request operation only where the device has power and the player has permission. Start with a wall switch controlling a roomful of lights. Later, a daylight sensor can light the garden at dusk or a water-level sensor can request a pump. Bound automatic updates and stop an unstable loop with a visible fault.

## What players see and hear

Give the boiler a sight glass, a low-water mark, a pressure dial, a moving flywheel and a gentle mechanical chug. On inspection, show the actual water quantity, enabled area count and estimated time until the next boiler runs dry under current conditions. A stopped wheel should lead to a clear explanation such as **Needs water**, **Fire out** or **No active areas**.

Start with a ceiling fixture, wall sconce and outdoor post light. Give electric lights a reason to exist alongside permanent Lumen Lanterns through grouped switching, fixture styles and automatic schedules. Keep Glowwicks, standard Lanterns, Lumen Lanterns, Everlight Lanterns and existing quest requirements intact. A power outage should leave the player a way to find the boiler and operate the breaker.

For a later settlement test, have a daylight sensor switch on the streetlights outside the Copper Kettle Inn. A failed supply gives the player a repair job. The innkeeper can still offer lodging, and Owen’s *A Light in Every Window* keeps its existing objectives.

## World simulation and recovery

1. **Track connections as the world changes.** Store generators, wire connections, distribution blocks and assigned devices. Rebuild affected connections on edits, splits and joins. Update demand when device state changes. Avoid scanning every room or simulating current along every wire each tick.
2. **Use the shared simulation clock.** Accumulate water use deterministically at the active rate. Keep fractional progress across switching, topology changes, saves and dismantling. A carried boiler retains its contents and progress once. Never refund spent water or duplicate the assembly. A pause or a change of sunlight alone consumes no extra water.
3. **Respect simulation boundaries.** Ordinary active chunk edges allow connections. For the first pass, keep wiring and coverage inside one simulation domain under the streamed-world rules in Addendum L. Suspend unavailable paths, preserve assignments and recheck them on return. Dormant equipment accrues no backlog. Camera distance never switches equipment off.
4. **Commit each action once.** The world authority validates reach, permission, available materials and current state. Commit the bucket debit and tank increase together. Save fire lit state, water, consumption progress, wiring, breaker positions and order, switch settings, assignments and control pairings together. Restore the network before accepting new actions. Version the rules and saved fields under Addenda B and C.
5. **Keep gameplay light consistent.** An energized, switched-on lamp contributes to the existing world light model but never grows crops. Update affected lighting when it changes. On Quest 3 and 3S, prioritize nearby lights and limit real-time shadows, steam and audio loops under Addendum H. Rendering quality cannot change creature lighting, controller feedback or the power budget.

## Build outward from the workshop

| Stage | Playable result |
| --- | --- |
| 1 · First light | Craft the generator, fill it, connect a distribution block, inspect coverage and light the workshop. Let it run dry, refill it and recover the same setup after saving. |
| 2 · Expansion | Add a garden branch, a second generator, capacity limits, physical breakers and group switches. Inspect the cost of each connection. |
| 3 · Automation | Introduce pressure plates, motion and daylight sensors, timers, relays, powered doors, pumps and workshop machinery. Keep manual exits usable through outages. |
| 4 · More sources | Evaluate waterwheels driven by actual flow, wind, solar, larger steam engines and batteries. Define dispatch and storage losses before combining them. A pump returning water uphill must cost more power than a wheel can recover. |
| 5 · Living settlements | Let residents light streets at dusk and offer jobs to restore a workshop, repair a supply line or expand the village network. Keep early lighting quests achievable without electricity. |

## Acceptance checks

| Test | Expected result |
| --- | --- |
| Workshop and garden | Wire two areas, switch off all garden lamps, then isolate the garden breaker. Only isolation reduces water use. Restore it and confirm the forecast changes again. |
| Exact boundary | With the trial dimensions, place lamps at offsets (8, 4, 8), (9, 0, 0) and (0, 5, 0). Only the first qualifies. Repeat indoors, after removing the roof and on open ground. Preview and selection agree. |
| Overlap and wire break | Overlap independently wired areas. Count one lamp once and both energized blocks once each. Cut the assigned wire. The lamp goes dark until the path returns or the player reassigns it. |
| Measured refills | Test every difficulty. Pour an Easy bucket into a half-full tank and retain 3½ blocks. Save with a partly spent water unit, reload and compare the dry tick with uninterrupted operation. |
| Failure and recovery | With two 20-unit engines, run 15 units in the workshop and then 10 in the garden. Let one tank empty. The garden trips and the workshop stays lit. A reset fails until the load falls by five units or generation returns. Repeat after a late join. |
| Busy village | Switch a street of lamps at dusk. Compare the same simulation ticks at different graphics settings and after unload and return. Check frame time, hand response, lighting, water totals and accessibility cues. |

Record refill trips, unattended runtime, coverage errors and the time a new player takes to diagnose an outage. Tune the tank, rate curve, area dimensions, recipes and capacity against those observations before fixing release values.

## Canonical integration

The dedicated [electricity and automation ruleset](../../game-design/rulesets/voxel_electricity_automation_ruleset.md) defines the shared rules. Campfires consume no fuel; water is the recurring steam-generation resource. The provisional values above remain playtest parameters. Creative copies preserve configuration, not stored resources or external links. Reconcile the companion documents before implementation.

## Electrical fittings in a building design · Addendum N

A [structure template](N-structure-templates.md) can reserve wall mounts, fixture positions, terminals and complete internal wire routes. Rotate the attachments and endpoints together. Validate backing, access, wire continuity and boiler clearance after grading. Assign fresh identities on a manual placement. Rebuild connectivity and coverage from the final world. Moving a wall or changing the lot boundary never extends power.

A copied boiler starts empty and a Campfire consumes no fuel. Never copy stored water, live output, elapsed consumption, ownership or a link to an external circuit. Preserve committed device state when restoring an existing world. Mandatory settlement lighting and quests remain usable without steam power. Electrical fittings can be introduced after the basic building pilot.

Place two copies of a workshop. Connect and fill just one. Check that no copied link spans the two workshops, that any shared coverage comes only from real distribution blocks and that undo removes the new installation without changing the original.
