# Blockiverse architecture plan — Addendum H

**Performance scalability and visual fidelity** · Revised January 1, 2027

Companion to Sections 2–7 of the *Blockiverse architecture plan* and Addenda B, E, G and J. Establish sustained comfort in solo play on Quest 3 and 3S. Then measure what changes when one of those headsets hosts the other over a LAN.

## The decision

**Keep movement, interaction and simulation trustworthy as visual detail changes.** A player crossing a hillside must be able to see the ground that supports them, point at the intended block and act without a hitch. A quality change can reduce the number of snowflakes. It must preserve the storm’s effect on visibility, the accumulation on blocks and the player’s footing.

Prioritize sustained comfort, responsive controls, readable information and consistent simulation. Use remaining capacity for richer presentation. Preserve room for near-field terrain, both eyes, input and essential feedback as a headset warms up.

## Separate three kinds of work

| Work | Owner | What can change |
| --- | --- | --- |
| Simulation | Solo game, LAN host, or dedicated server | Improve how work is scheduled and avoid redundant computation. Preserve authoritative outcomes, shared time, world bounds, and rules. |
| Network synchronization | Authority and connected peers | Manage the cost of joining, snapshots, updates, and transient poses within the shared protocol. Preserve the order and meaning of committed changes. |
| Presentation | Each graphical client | Choose rendering detail, animation cost, local audio and effects, and display settings for the actual device and play mode. |

## World loading follows the world rules

**The world authority determines which regions of the world remain loaded and simulated according to the active world generation and streaming rules. A client’s local rendering distance, graphics settings, and performance optimizations must never independently alter authoritative simulation, world persistence, or gameplay outcomes for other players.**

This applies equally when one headset runs both the local world and its renderer. The solo game owns the rules. A change of graphics preset must never change how much food a crop produces or erase an edit beyond the visible horizon. A display refresh rate, a server process frame rate and a networking tick rate serve different purposes.

The [streamed worlds decision](../decisions/0013-streamed-worlds.md) illustrates two cases. Survival Terrain has a generated core and a streamed frontier, including when played in Creative. Flat Builder has no streamed frontier. Use the active preset and save rules when deciding how an area behaves on departure and return. Keep radii, scheduling budgets, catch-up rules and terrain dimensions in the relevant implementation and world documents. A different loading strategy should still satisfy this addendum.

## Measure the solo experience first

| Situation | What to observe on both Quest models |
| --- | --- |
| Fresh start and busy settlement | Compare quiet spawn with a populated camp. Walk, turn, reach for objects, open the wrist menu and talk to a resident. Check hand response, comfort, stereo focus and readable text. |
| Uphill travel and return | Cross into new terrain, turn back and repeat. Ensure the surface and collision arrive together, foliage has supporting ground and a distant approximation never exposes hidden resources. |
| Water, weather and darkness | Inspect the waterline from shore, follow a lit path at night and revisit it during weather. Preserve depth cues, navigable exits, important warnings and reduced-flash settings. |
| Construction and persistence | Edit rapidly, watch nearby geometry catch up, save near an edge, reload and return to a modified location. Confirm the edit, lighting, item state and safe landing. Repeat in Flat Builder as a comparison without streaming. |

**Current test scope.** The [Quest walkthrough notes](https://github.com/eslutz/Blockiverse-VR/blob/e9bc4b76da85b8edde80b194a2f31b5c8251ee71/docs/alpha56-walkthrough.md#L7-L22) call for investigating a recorded stall before resuming in-headset swimming checks. Use shoreline observations and recorded diagnostics in the meantime. After the cause is understood, check entry, swimming, the breath indicator and a clear exit. Keep untested paths marked open. Do not ask a wearer to reproduce dizziness or double vision.

Run the unload and return check solo first. A second player standing near the test location could keep the area active and hide a recovery fault.

## Measure a breach and a settled pool

Apply Addendum L to the village pool and the hand-authored spring valley. On the same build and seed, compare the intact bank, the first breach, the widest active spill and the settled basin. Then open one bore, add a second, cap both and watch the flow subside. Compare a normal chunk edge with the closed core–frontier seam. Keep the swimming hold above in force. Use dry viewpoints and automated immersion checks until the headset investigation is cleared.

**Simulation cost.** Record active cell and face counts, work performed and deferred per synchronized step, oldest pending work, time to settle and the volume balance. Compare equal ticks on the two Quest models and headless simulation. Bound work by deterministic rules, carry outstanding work forward and wake affected neighbors when capacity changes. A quiet basin should leave the active queue. A lower frame rate cannot change the amount produced by a bore or the distance a spill may travel.

**Presentation cost.** Separate fill calculation from mesh invalidation, chunk rebuilds, upload, water transparency, stereo fog, lighting, audio and spray. Coalesce repeat changes and refresh both sides of an edge. Compare rendering tiers at the same physical waterline. A fading film still exists. Preserve target feedback, depth cues, legible exits and breath warnings. No quality tier may change the water precision, skip a transfer, move the player with a visual wave or turn a dry cell wet.

**Evidence.** Reuse the frame-time and thermal criteria below. Include a late join during a spill and an unload and return. Try the candidate 16 units per block and the current Creative work ceiling as separate experiments. Record the precision, bore rate, outlet throughput and stable work budget chosen for the shared rules before promotion.

## Add one LAN guest

Use the solo route as a baseline. Run the Quest 3 as host and the 3S as guest, then reverse roles. Compare players together, moving far apart in streamed terrain and meeting again. Include a late join or rejoin during weather and rapid edits to a well-used world. A snapshot may cost more as edits accumulate even with only two people.

Measure host and guest separately. On the host, check snapshot preparation, simulation, terrain work and stereo rendering together. On the guest, verify that nearby geometry, inventory and the current mode become usable together. Protect tracking and local feedback on both. Never hide overload by skipping accepted edits, changing shared rules or slowing the clock for one player.

## Measure capture and speech separately

When Addenda A and K are implemented, repeat the same Quest route with the microphone disabled, then with local lip sync. Repeat on both sides of the two-headset LAN game. Compare animation cost, microphone routing, power and motion traffic. Verify one capture owner and zero voice media traffic. No LAN encoder, playback pool or jitter buffer should consume resources.

On a dedicated private server, compare voice off, one speaker and three simultaneous remote speakers at the current four-player support limit. Include a client speaking while receiving all three. Turn toward moving avatars during a weather event, a late join and rapid building. Confirm that essential warnings, captions, head tracking and editing stay responsive. The server forwards encoded data and never runs spatial audio or speech decoders.

Measure end-to-end speech delay separately from jitter-buffer depth. Record underruns, discarded and concealed frames, packet and byte rates on each leg, server fan-out, audio-thread time, main-thread stalls, allocations, memory, temperature and battery use. Measure on warm Quest 3 and 3S hardware with both good and impaired connections. Use synthetic or consented test speech and aggregate counters. Keep voice content and player identifiers out of traces.

Bound simultaneous sources, decoders, queues and work per frame. Account for player speech in the total audio budget alongside residents and environmental cues. Use pools where useful. Under pressure, discard stale speech and limit optional voice before delaying gameplay. If voice affects the shared transport, test isolation under Addendum K. A successful solo or LAN measurement cannot establish the private-server voice budget.

## Evidence for a performance decision

Use the existing Quest target of sustained **72 FPS at 72 Hz**, about **13.89 ms per frame**. Treat 90 FPS as an optimization goal where feasible. The frame interval covers the whole frame. The time reserved for terrain work must fit alongside all other work in that interval.

Use the [Quest performance guidance](../../validation/performance.md) and [repeatable terrain routes](../../validation/environment.md). Compare like conditions by build, headset, seed, route, weather, clock, settings and thermal state. Separate first visits from repeat visits. Include sustained play and a return to rest.

Record CPU and GPU frame times separately, including median, p95, p99 and worst frames. Check missed frames, memory growth, allocation spikes, backlog recovery and time until the player can act after loading. Relate each stall to what the wearer saw. Separate generation, adoption, lighting, meshing, upload, collision, simulation and saves before choosing an optimization. A stable average can conceal a recurring stumble on a slope.

## What may scale locally

| Area | Local choices | What players can rely on |
| --- | --- | --- |
| Terrain and view distance | Distant mesh detail, draw distance, and the order of visual rebuilds | Preserve nearby surfaces, collision, occlusion, reachable targets, and accurate placement previews. Never expose underground resources through missing geometry. |
| Light and shadows | Shadow sharpness, distant shadows, decorative lights, and surface shading | The same world light values govern creatures, and the same sunlight governs crops. Turning down shadows cannot change harvests or remove the need for light underground. |
| Weather and effects | Particle counts, cloud detail, reflections, and decorative debris | Keep fog and storms meaningful, preserve local rain or snow conditions, and show the consequences of lightning, accumulation, and flowing hazards. |
| Avatars and equipment | Detail on distant characters, cosmetic motion, and the frequency of expensive visual updates | Preserve recognizable players, held tools, actionable poses, and equipment cues. Maintain native fallback and Addendum A’s privacy choices. |
| Sound, haptics, and UI | Limit repeated ambient sounds and decorative effects. Simplify costly background panels. | Keep warnings, confirmations, captions, microphone status, focus and legible text. The accessibility choices in Addendum G take precedence over a visual preset. |

**Example — lighting a farm.** The player places a lamp beside a crop. The authority resolves the placement and the world’s light calculation determines whether creatures avoid the area. The crop still grows by sunlight alone. A PC may draw a soft moving shadow while Quest uses simpler shading. Both clients still show the lamp and its effect on the scene. Neither renderer decides whether the crop receives enough sunlight.

**Example — rapid Creative edits.** A solo player changes a structure faster than the renderer can rebuild it. Prioritize the area under the player’s feet and the surface they are pointing at. Apply the same rule when a guest receives a burst of changes. Keep confirmed world data separate from geometry waiting to be drawn. Where a trustworthy target cannot be shown, withhold the misleading interaction until presentation catches up. Never issue a new edit simply to repair stale visuals.

## Carry the same expectations to the next devices

- **Windows desktop.** Scale visual detail to the actual hardware. Check mouse response, frame pacing, focus recovery and readable menus on a conventional display. Establish desktop targets from evidence.
- **SteamOS on Steam Deck.** Measure handheld power use, heat, sustained frame pacing, gamepad response, small-screen readability and suspend recovery. Check docking separately. Keep the same save, controls and accessibility choices.
- **Later environments.** Apply the mobile VR approach to standalone Frame. For PC VR and streamed Frame, separate source rendering from stream delivery. Evaluate TV readability on Steam Machine and the capabilities of other desktops independently. Keep graphical Linux distinct from the headless server, which owns simulation, persistence and synchronization without presentation.

## Respond to pressure at its source

Start from conservative device and play-mode defaults. Keep player preferences separate from temporary reductions in detail. Avoid visible oscillation between quality levels. Restore richer presentation gradually when there is sustained headroom.

If the graphics processor is overloaded, reduce expensive visual work. If settling snow and spreading fluids are causing a backlog of chunk rebuilds on the CPU, lowering display resolution alone will do little. Bound transient work and memory use during generation, rapid edits, joins, and saves. Preserve confirmed changes and essential feedback before retaining optional caches or effects.

When the authority itself cannot sustain the load, treat supported world size and player count as explicit product decisions under Addendum E. A more powerful rendering device never grants broader permissions, additional reach, or a higher supported server capacity.

## Project responsibilities

Keep simulation in the world modules, shared state delivery in Networking, and local quality decisions in the client and presentation layers. Use Unity’s shared rendering and profiling facilities first. Isolate hardware-specific optimizations in adapters. Keep useful local diagnostics available without adding a hosted analytics service.

Retain the [environment rules](../../game-design/rulesets/voxel_world_environment_effects.md) and [audio and effects rules](../../game-design/rulesets/voxel_audio_vfx_ruleset.md) when scaling presentation. Apply Addendum K to the new player voice category and revise the older external-only audio guidance before implementation. The implementation agent owns budgets, presets, profiling scenarios, rendering techniques, and validation.

## Electricity integration — Addendum M

Profile electrical topology edits, network splits, dusk switching and many fixtures on warm Quest 3 and 3S. Update connectivity on changes, not per wire per frame; bound dirty work and preserve authoritative timing. Separate logical light from local dynamic lights, shadows, steam and audio. Quality and camera distance cannot alter power, water consumption or crop light. Test solo first, then two-headset hosting.

## Measure template generation and preview · Addendum N

[Authored buildings](N-structure-templates.md) move geometry work into a catalog. Terrain scoring, path searches, final enclosure checks and mesh rebuilds still cost time. Compare identical seed sets, population options and device conditions on Quest 3 and 3S. Track the amount of content placed, including usable beds and occupied lots, so skipped buildings cannot masquerade as an improvement.

| Workload | Measure and inspect |
| --- | --- |
| Cold creation and warm load | Catalog bytes, parse and compile time, candidate attempts, rejection reasons, path and enclosure work, peak temporary memory and time until safe movement |
| Dense town at dusk | CPU and GPU frame times, lighting and mesh rebuilds, visible seams, solid walls, complete roofs and readable doorways at every supported detail level |
| Steep or impossible site | Maximum retries, worst planning time and scratch space, orderly fallback and absence of partial writes |
| Creative turn, placement and undo | Input latency, stale preview rejection, allocations, affected chunks and frame spikes during remeshing |
| LAN rejoin | Host frame delivery, snapshot bytes and time until the guest can interact with a complete site |

Prevalidate packaged variants. Reuse compact block runs, footprints and rotation data within measured memory limits. Reject impossible terrain before expensive path checks. Keep preparation on bounded worker jobs with stable ordering. Batch mesh and lighting invalidations by affected chunk. Local detail settings may simplify the preview and distant decoration. Preserve actual openings, collision, shelter and authoritative light. Compare results against the existing comfort gates before claiming savings.
