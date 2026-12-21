# Resident workday

## Run the lodge fixture

Use a fresh Survival world with the 384-block core, seed **6401**. Observe from the lodge approach,
close enough to see every step. Let a normal night cross dawn. Repeat with seeds
**2** and **4**. Use a fresh copy for each obstruction. Keep private saves out of
the test.

For the uphill road regression, include seed `-209527254` at width 128 and
`-844396252` at width 192. Check every step in both directions. Rain hoods
belong above the workshop entrance. A hood on the back wall can block a
traveler's head on a rising path even when both endpoints are clear.
Use the [full survey](living-settlements.md) for the wider sample.

1. Watch Nell leave her bunk, acknowledge Kate if she is nearby and visible,
   and inspect the middle Sundown light position. She should pause and face the
   path, then return through the lodge entrance to make a glowwick at the wick
   table. The inspection does not place a light or advance the player's quest.
2. After Nell steps outside, obstruct both halves of the front entrance with
   solid blocks. Expect one look at the obstruction, a walk through another
   entrance and one completed batch. Check the threshold and each step for
   clipping. Leave the other public entrance clear.
3. Repeat with all entrances sealed. Watch for the glance followed by a
   lookout pose. The host waits 160 world ticks before another route attempt.
   Save and reload here. The blocks must remain. Reopen the entrances, keep
   the table occupied and speak to Nell. She should face the player, resume
   her rounds when free, and yield to a storm before working.
4. Occupy the table again when the afternoon batch is due. Release it after
   dusk and use her previous bed. She should choose another place to sleep or
   rest without completing the missed batch or taking the occupied bed.

Run the EditMode fixture `ResidentWorkdayTests` for a deterministic replay.
It advances the normal simulation through dawn, then samples specific clock
phases to isolate interruptions. The trace gives the host tick, actor, reason,
position, destination and resulting action on each duty change. Action-only
changes have no reason or destination. `DutyChanged` is an optional host
observer. No diagnostics or new spoken lines appear in play.

| Condition | Expected reason and recovery |
| --- | --- |
| Morning rounds | `greet_kate` when visible, then `inspect_path`, `check_lights`, `to_station`, `work` |
| Front door sealed | `entrance_blocked`, `alternate_route`, `work` |
| No route | `route_blocked`, lookout, retry from a different side where possible |
| Station or fixture unavailable | `workstation_occupied` or `fixture_missing`, recheck before spending stock |
| Interrupted | `conversation`, `weather_shelter` or `threat`, re-evaluate the schedule when clear |
| Dusk | `evening` or `sleep`, yield occupied furniture |

Completed rounds and workshop stock survive reload. Route choices, retry
timers, temporary station claims and the listening target are recomputed.
Existing occupied beds and seats are checked against the live world.

## Other behaviors

| Actors | What to observe | Coverage and limits |
| --- | --- | --- |
| Bram, Clara | Face the repair bench or kiln and pause when access or supplies disappear. Resume the interrupted batch when possible. | `WorkshopTests` covers real tools, fuel, damaged fixtures and reload. No borrowing from player inventories. |
| Della, Iri, Mara, Owen, Tess, Ben | Return to the garden, drawing table, kitchen, hearth, landing or dock table when free. | The busy-post test checks all working residents. Existing meals, partner visits, travel and sleep schedules still apply. |
| Kate | Complete the lodge, village and market patrol legs. Face a nearby visible threat or accompany an escort before resuming patrol. | The lodge fixture checks her morning encounter with Nell. She has no production batch. |
| Ten workers | Look toward a blocked post and continue a secondary duty during the retry interval. Recheck without repeating the cue for an unchanged blocker. | `WorkshopTests` checks all ten and existing supply handoffs. No player station is taken over. |
| Land, aquatic and flying animals | A nearby mining impact can startle wild animals. They retreat within their habitat and settle despite another immediate strike. | `HabitatTests` uses a Tuftback, Ribbonfin and Windcrest. Hearing has a 100-tick cooldown. Tamed animals keep their orders. |
| Rootlurker, Vaultback | Cross the edge of their territory during a warning. They turn home, cancel damage and wait 20 ticks before reacquiring. | `HabitatTests` also covers light and sight interruptions. Damage values and other hostile attack patterns stay unchanged. |

Also run `ResidentDutyTests` for player furniture, `SettlementInteriorTests`
for entrances and stairs and `CommuteTests` for longer crossings. For package
acceptance compare the same seed, route, occupancy and observation window
against the baseline. Record frame time and route attempts including blocked
retries separately from the host trace. A simulation pass alone cannot establish
headset performance or whether a wearer can read the gestures.
