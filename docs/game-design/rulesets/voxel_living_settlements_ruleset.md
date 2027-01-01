# Living settlements

[Player guide](../../player-guides/living-settlements/README.md) · [Validation](../../validation/residents.md) · [Runtime definitions](../../../Assets/Blockiverse/Scripts/Npc/NpcCatalog.cs)

## World and purpose

Survival gives each creature a use and a clue that the player can read before acting. Light is a way through an encounter. No quest requires killing a creature. People, livestock and working residents are protected from strikes. Creative play and the title background have no active population.

[Addendum N](../../architecture/addenda/N-structure-templates.md) defines the next settlement generation revision. The [structure generation ruleset](voxel_structure_generation_ruleset.md) governs template validation, placement and terrain fit. This document defines what a settlement must provide for the people who live there. The examples describe target behavior unless identified as the existing implementation.

Survival produces `WorldSites` alongside the voxel baseline. Retain the minimum 128 cells on both horizontal axes and sufficient vertical headroom for the full settlement layout. The seed still selects town sites, the three main routes and walkable cave samples. Keep each lot and its access within the generated core. Choose a complete authored building for each required lot. Fit each lot to the terrain within its declared limits for cuts, supports and approaches. Reserve the foundations, eaves and entrances. If the fit fails, try another allowed orientation, variant or lot. Keep the interior level and the hillside around the lot intact. Keep the landing and occupied volumes clear. Connect public thresholds to the road network with walkable transitions, including plank spans over water. Check the finished site before assigning residents or issuing starter supplies.

Bind each world's generation revision to its validated catalog and content digest. Reconstruct only its compatible baseline, then replay committed changes. An unavailable baseline leaves the original save untouched. Offer a separate new world. Never replace a room, reassign a quest or rebuild an occupied town because a new design is available.

| Site | Everyday use | Personal story |
| --- | --- | --- |
| `wickkeeper_camp` | First lit stop beyond the landing. Nell trades one resin knot for three glowwicks at the standard rate. | **Before the Sun Goes Down** requires three placed lights on the camp path and a visit at dusk or night. Nell gives six glowwicks. |
| `mossroot_village` | Garden houses, 3–5 caretakers and a guaranteed pair of tuftbacks. Della trades two reed fibers for grain. | **A Place to Call Home** follows a tuftback birth. Della gives five grain bundles. |
| `glassway_market` | Workshops, repair bench, glass stall and 5–8 artisans. Bram repairs selected gear and trades two clay lumps for a brick. | **The Forge That Fell Silent** uses four fired bricks to restore the marked hearth at the survey camp. Bram gives two bronze bars. |
| `glassway_market` | Clara exchanges two glass shards for clearpane glass. | **The Light Between Us** requires visiting the yard with a shard, then handing in two shards and one lumen crystal. Clara gives one Lumen Lantern. |
| `kiln_survey_camp` and `kiln_cellar` | Iri surveys the ruins with 1–3 salvagers. Follow the marked stair entrance beside the hearth to the cellar. Ordinary random kiln yards do not replace this site. | **Beneath the World** visits the yard, then its underground survey point. Iri gives five spark flares and trades one shard for two flares. |
| Settlement road | Kate patrols the road. She exchanges a fiber cord for a field bandage. | **The Last One Home** requires three lights around the marked yard and a visit within five blocks of a salvager at night. Kate gives four bandages. |
| Mossroot garden | Della and Clara are romantic partners. Clara walks from Glassway to meet Della in the evening. | **Where the Lanterns Grow** follows both personal stories. Light the garden, then meet either partner there between world phases 0.44 and 0.61. This strengthens the player's bond with both partners. |
| Copper Kettle Inn | Mara offers meals, cordials and rumors. | **The Empty Table** brings a lost pack back from the market road. |
| Copper Kettle Inn | Owen provides lodging and supplies. | **A Light in Every Window** lights three windows and ends after dark. |
| Freshwater pier at Mossroot or Reedwater Landing | Tess teaches freshwater propagation. | **Below the Waterline** asks the player to plant Brook Ribbon, trim the new growth and deliver a clipping. |
| Wetland docks | Ben marks safe routes between the landing and Glassway. | **Safe Passage** marks a dry exit with a Stout Pole and lights three places along the bank. |

Gold diamonds disappear individually as players place Glowwicks, fueled Lanterns, Lumen Lanterns, Everlight Lanterns, campfires or spark flares near their markers. Generated lights, carried items and flooded wicks give no objective credit. The red hearth marker and blue survey marker identify the correct ruins. The host routes restoration through block mutation authority. Every trade and turn-in checks the inventory before applying its changes. Each player claims each story reward once.

Complete all eleven stories, including the garden walk, to earn an Everlight Lantern. Every player who finishes them in a world earns one there, including guests. Collect it from Nell once, after making space in the pack. From then on it is an ordinary item with no owner on record. Anyone can carry, trade, store, mount or take down any Everlight, and death leaves it in the crate with the rest of the pack. A dropped Everlight does not expire on the ground. Nell does not replace a lost one. Creative copies carry no story credit.

### Towns

A world has up to five towns, generated from the seed with roads between them:

| Town | Id | Character | Who works there |
| --- | --- | --- | --- |
| Wickkeeper Camp | `wickkeeper_camp` | Starter camp near spawn | Nell, Kate (road warden), Lamptender |
| Mossroot Village | `mossroot_village` | Farming and gardens | Della, Caretaker, Baker |
| Glassway Market | `glassway_market` | Trade, the inn and the brine dock | Bram, Clara, Mara, Owen, Porter, Artisan, Netmender |
| Reedwater Landing | `reedwater_landing` | Wetland harbour | Tess, Ben, Pondkeeper |
| Kiln Hollow | `kiln_survey_camp` | Kiln, ruins and the survey | Iri, Mason, Salvager, Archivist |

Reedwater Landing exists on medium and larger worlds (256 blocks and up). Place it near open water when terrain allows. Its three homes and freshwater pier serve Tess, Ben and the Pondkeeper. Ben spends afternoons at the Glassway dock, so test a journey between the two towns. On smaller worlds keep the pier on Mossroot's east side and include all three sleepers in Mossroot's indoor capacity. Keep the teaching beds and dry landing reachable in both layouts. On worlds of 384 blocks and up, the target distance between towns doubles.

Kate is the road warden. Her patrol visits the camp, Mossroot and Glassway. On worlds with Reedwater Landing, she visits it in place of Mossroot every other day, counted from the world clock. Iri works in Kiln Hollow but rents a room in Glassway. Clara keeps her glass workshop in Glassway and spends her garden hours in Mossroot.

Players see places by name. The journal shows town names, and Mara's rumours give a place's name, its distance and a compass direction (north is +Z). A rumour never names a town or shows raw ids or coordinates.

### The village pool · Addendum L

Use a lined village pool as the reference for finite freshwater. Start with
a known volume and no hidden source. A low breach lets the pool drain into
reachable lower ground. A higher cut retains water below the sill. Repairs
close the opening. Returning to the settlement, talking to a resident or
loading the save must leave the actual water level intact.

Read the committed waterline when a bank changes. Recheck wet walkways,
usable exits, reachable work locations and aquatic habitat. Residents must
use an available safe route or wait for conditions to change. A dry cell
cannot support a swimmer or count as a submerged planting bed. Use the
existing species and path rules. Do not generate replacement water to
preserve a schedule, a quest or a visual effect.

**Tess and Ben.** Verify *Below the Waterline* in a bed that has drained,
then restore the right depth with buckets or a spring and allow the water to
settle. Explain the unmet planting condition and preserve earned progress.
For *Safe Passage*, check actual dry access when the objective requires it.
A changed shoreline cannot award duplicate credit or erase an accepted turn-in.
Test the pier at its generated location, including worlds where it moves to
Reedwater Landing.

### Field notes for the proposed water system

<!-- water-preview -->
#### Follow the water

A break in the village pool can turn a dry walkway into a stream. Watch where the water settles. Villagers who need to reach a workshop will look for a safe way around the flooded stretch or wait for a route to open.

#### Check the planting bed

During Below the Waterline, look at the depth of the planting bed. If the pool has drained, repair the bank and bring water in buckets or feed the bed from a spring. Give the water time to settle before planting.

#### Walk the approach

For Safe Passage, follow the path all the way to the pier. In some worlds the pier stands at Reedwater Landing. Where the task calls for dry access, check the low spots along the approach after the pool has overflowed.

#### Come back after repairs

Talking to a resident or returning to the village will leave the water where it settled. If the shore changes again, you keep the progress you earned. A second visit to a repaired crossing cannot earn the same reward twice.
<!-- /water-preview -->

### Daily life, furniture and carried objects

Benches face adjacent tables. Sleeping residents rest their arms beside them with eyes closed. Seated residents bend their elbows toward their laps.

**Indoor lodging.** Provide a distinct, reachable indoor sleeping place for every resident and worker who sleeps in the town, plus berths for any concurrent overnight visitors. Use the actual home and lodging schedules. Iri works in Kiln Hollow but needs a room in Glassway. Include Mara's daytime rest and late shifts. Reserve Owen’s guest bedroll separately for player lodging. Neither a job elsewhere nor a free guest bed reduces the number of resident places required.

If a site is short of beds, use a predesigned variant with additional rooms, an extra cottage or an enclosed bunkhouse. Try another valid layout or site if necessary. The village, market and survey yard must never create overflow bunks on open porches or paths. A canopy alone does not enclose a bedroom. An explicitly designated temporary campsite can have field bedding outside permanent housing. That exception never supplies a missing town bed. Players remain free to place their own beds outdoors.

The host owns the furniture claim and its duration. The displayed body approaches the bed, sits and turns around the pelvis to lie down. The pillow, mattress and bedroll dimensions also anchor the head and arms of each rig. Rise before walking away. Interruptions resume from the current pose, and a lost bed foot releases the displayed sleeper. A named sleeper retains the Sleeping label even when Talk is available.

Wooden beds use the world seed and head cell to choose one of three bedding colors. Both halves share that choice across chunk boundaries and reloads. The cover extends to the foot without a plank crossing it. The side panels keep the same cloth scale as the top. The pillow has a raised rim and a lower center for the sleeping pose. Each resident's leg proportions determine where the heels land on the mattress.

The existing [C# plans](../../../Assets/Blockiverse/Scripts/WorldGen/SettlementBuilding.cs) and [procedural shells](../../../Assets/Blockiverse/Scripts/WorldGen/SettlementBuilding.Architecture.cs) supply the design references below. For new template worlds, preserve each building's purpose, clearances, services and story locations across complete authored variants. The listed dimensions are examples. The earlier generator furnished ten occupied buildings with three layout choices per building type. Preserve the variety of Mossroot workshops and the different dining arrangements across the Glassway square. Choose a seeded mix of suitable variants and avoid identical neighboring homes when alternatives fit.

| Building | Footprint | Rooms and circulation |
| --- | --- | --- |
| West and central cottages | 5×5 or 6×5 | One room with a bed and a dining pair. The wide version uses the eastern overhang. |
| Bakery, nursery, repair and glass workshops | 7×7 | Double doors, a two-wide aisle, a work wall, a dining area and a bed. |
| Garden house and joinery | 7×7 | A workshop downstairs and a bedroom and desk on the upper floor. |
| Wickkeeper lodge | 9×7 | Two beds and shared dining around a Fireplace. A pair of doors at each end serves the lamp walk and the settlement trail. The level landing carries side approaches around the lodge. |
| Copper Kettle Inn | 11×7 | A tavern with a serving counter, kitchen, three seats, pantry and reserved guest bedroll by the back window. Two upstairs sleeping areas share a landing. A cellar holds shelves, a crate and supplies. Keep both public routes through the inn open. |

Keep three marked window locations at the inn for Owen’s quest. Retain accessible public routes through the inn and lodge even if the terrain places them at different street elevations. Give each doorway a clear, level landing on both sides and a route with at least two open cells above the walking surface. Begin a change of grade beyond the landing. Use wooden stairs for the upper rooms and cutstone stairs for both cellars. Walkers enter from the landing and follow the stair axis to change elevation. Keep three open cells above each stair, align the inn flights on the same axis and leave a level turn into the survey cellar. The reference structures space storeys four blocks apart and use four quarter-metre treads per metre of rise. Carry the flue through every intersected floor and the roof. Keep wall lamps clear of the lintels and seating. A lamp cannot replace the wall behind it.

Generated doors start closed. Residents open them on approach and close them once the doorway is clear. Site generation records public thresholds separately from block edits. Only residents and workers can plan to reopen a closed doorway at those coordinates. They request a normal paired door edit from the host when they reach it. A missing panel, blocked opening or rejected edit stops the step. The host saves furniture and door changes as ordinary edits so reloading or joining never resets a room.

The existing revision 2 lodge moved the rise beyond the entrance and restored the lintel. Earlier Survival revisions 0 and 1 still [require a fresh world](voxel_save_versioning_schema.md#20-alpha-56-compatibility). Apply the separate template compatibility checks to new worlds. The lower door cell reads neighboring leaves and jambs to determine the hinge. Two neighboring leaves fold to their outer edges. Interior leaves in a longer run use coordinate parity, limiting the effect of a removed neighbor to the adjacent leaves. The hinge directs the door mesh, its collider and the edge a walker cannot cross.

#### Adding a building

Use the proposed [Save as Structure](voxel_creative_ruleset.md#126-save-as-structure) workflow in offline solo Creative. Include the foundation interface, walls, windows, roof, explicit interior clearance, upstairs rooms, working fixtures and bedding. Mark the local approach and service cells. A designer can change a room or add a compatible variant without editing the generator. Only reviewed entries in the shared Quest and server catalog qualify for generated settlements. Personal saves stay local. The initial implementation uses complete buildings. Assembling a new building at runtime from independent rooms is deferred.

Give each functional anchor a stable role and local slot. Resolve it within the placed instance. Store the binding with the building instance. Move the marker, its facing, both halves of paired blocks and its access cells together through every allowed transform. A variant may move a marker within the design while keeping its role and required count. Never guess a destination from the nearest matching block or a fixed offset from the town center.

| Binding | What must survive a design change |
| --- | --- |
| Public access, e.g. `door.public.01` | Both door cells, hinge space, inside and outside approaches, connection to the intended road and every required public passage. |
| Resident bed, e.g. `bed.resident.01` | A supported head and foot in one enclosed dry room with clear body space, a walkable approach and a free standing cell on exit. Check the final orientation of both halves. |
| Inn lodging, `bed.guest.owen` | The single-cell guest mat by the back window, the adjacent space for the sleeper's legs in the transformed direction, and a safe bedside destination for check-in and respawn. |
| Work, e.g. `work.baker` | The expected station, its reachable operating side and associated furnishings. The host supplies the stock separately. Preserve the Baker's Fireplace and Prep Board, Clara's kiln and cooling shelf, Bram's repair equipment and the inn pantry. |
| Story and social destinations | Three distinct inn windows, Nell's path lights, Della and Clara's garden, the lost pack location, the survey hearth, yard lights, stair and underground survey point. Bind each objective to its own destination. |
| Shore and road access | Tess's planting bed and clipping area, Ben's dry exit and three bank markers, both docks, the landing and Kate's valid patrol routes for this world size. |

**Validate the asset.** Check each variant and allowed orientation before catalog admission. Verify the required marker counts, fixture types, headroom, accessible doors, enclosure and routes with the same movement rules used by residents. Treat closed doors as traversable only for actors allowed to operate them. Verify an enclosed bedroom with doors closed, including glazing, gables and roof. Check that a sleeper can stand and leave after waking.

**Validate the placed town.** In the staged result, after terrain fitting, roads, fixtures, lighting and decoration, recheck every required wall, roof, opening and clear aisle against the transformed design. Check foundation support, water level, door operation, work access, full stair flights and sleeping capacity. Verify that every scheduled sleeper can be assigned a different valid place at the same time. A real route must connect home, job and story stops, including the approach to the pier. Reject an invalid plan before publishing any part of it. Retry within the deterministic placement budget. A failed candidate leaves no occupants, claims, quest progress or partial terrain edits.

**Exercise the finished design.** Extend `SettlementInteriorTests` with an independent expected inventory of beds, work and story markers. Test compact and harbour worlds, sloping lots and lots across chunk edges. Break one roof block, replace a wall with a lamp, block a public aisle, obstruct a stair landing and remove a bed foot in separate test candidates. Each must fail before publication. Repeat the same changes as player edits after generation. Residents must react to the changed world and the changes must survive a save, reload and late join.

#### Daily movement and rest

On each resident decision tick the host first requests a break, then a shift. When both decline, the regular route or encounter takes over. Conversation, visits, an escort or a nearby threat can interrupt work. The decision order is plain engine-free C# in `NpcDutyRequest`, so the dedicated server and EditMode tests run the same code. Every duty carries a reason from `DutyReason`, which the journal and tests read.

Long commutes follow the generated road connections between towns, including bridges. The host plans up to 32 trail steps ahead, using one shared A* search budget of 96 expansions per population tick. Pending searches wait in arrival order. Each step checks current terrain and public access. Occupied crossings, queued searches, planning in progress and unreachable goals have separate duty reasons. A changed route can trigger a detour or a different workstation approach. During a long commute a short meal waits until the worker is near the destination. Meals use nearby furniture, so a table back home cannot reverse a journey.

Residents return to their assigned sleeping town and try their assigned indoor bed first. Most sleep from phase 0.62 until morning. Mara and Owen work late, the lamptender closes after dusk and Kate keeps watch. Short breaks at 0.35–0.39 and 0.414–0.44 let people sit at a table. A worker may use a reachable bench or stool regardless of who built it. Sleeping requires a valid indoor place in permanent housing. The approach must be walkable, the whole fixture clear and neither player nor resident already using it. Reserve the inn bedroll exclusively for guests.

If a player removes a wall, floods a room or blocks an approach, recheck affected sleeping places. Cancel an invalid claim, look for a valid unreserved indoor spare in the same town, or wait and retry. Do not evict another sleeper, take the guest bedroll, place a new bed or rebuild the room. An accepted repair can make the original place available again. Player use of furniture still follows the ordinary rest rules.

Reserve the head and foot space for the full duration of sleep, including
on a single-cell mat. Sample illumination along the occupied bed so a lamp
near the sleeper's feet can also light the body.

The phase clock begins at 06:00. Mara's late shift permits sleep from phase 0.02 to 0.31, approximately 06:29 to 13:26. A midday sleep is expected. Routing, rest and work use the same sleep window. Workers without a task can idle and turn toward open space. A lamptender raises the pole and looks up while checking a lamp. The active work label describes what the worker is doing while the job title remains visible.

### Day plans and activities

The day has named windows: night (0.62–0.05), dawn (0.05–0.09), morning (0.09–0.25), midday (0.25–0.35), afternoon (0.35–0.44) and evening (0.44–0.62). The routine still decides where each person goes. Once they arrive, the day plan in `NpcActivities` decides what they do there, for the rest of that window:

| Window | Activities |
| --- | --- |
| Dawn | Stretch |
| Morning | Sweep the step (Della, Clara, Mara, Owen, caretaker, baker), study a map (Iri, archivist), point out the way (Nell, Iri, Ben) |
| Midday | Lunch, or talk with someone nearby |
| Afternoon | Fish facing water (Ben, Tess, netmender, pondkeeper), read (Iri, Mara, archivist, salvager), chat |
| Evening | Play a flute (Owen, Bram, Ben, artisan), cheer, talk |

The choice is a pure function of the world seed, the day, the actor and the window, weighted per entry. Outdoor entries are skipped in rain. An entry whose place cannot be found, such as fishing with no water within three blocks, is skipped. Kate keeps her patrol. The evening couple keeps its own conversation. Porters and bakers carry a crate between buildings in dry daylight.

Players see the actions Eat, Carry, Wave, Sweep, Fish, Play, Point and Read, with original props built from simple shapes.

Residents react to players. A resident turns toward a player within four blocks in clear view, and waves once a day to a player they count as a friend. They turn and watch toward fresh digging or building within twelve blocks. The pointer, Talk card and host measure from the player's feet to the resident's standing cell, seat or pillow. Opening Talk and all subsequent actions require three blocks or less and clear sight. The open card stays visible out to four blocks with actions disabled beyond reach. Lost sight or walking farther closes it. A resident keeps facing that player for up to a minute. During speech the feet stay planted while the head and torso follow the listener. Turn the whole body only when the listener is more than a right angle away. Clara and Della turn to each other before their evening talk. A threat or storm ends attention even during the first reply or a private visit. A threat suspends a visit and prevents starting a new interaction. Check-out, dismissal and cancellation remain available. Storms can still enable an indoor meeting. Kate returns to patrol or guard duty.

Station work takes time. Each batch needs about 20 seconds (400 ticks) of work at the station, and its materials are spent only when it finishes. The kiln keeps its recipe's firing time. A resident whose station is occupied, missing a fixture or short of supplies walks to it first and waits beside it. Workers return to their rounds.

Grazing, digging, resting and cowering animals keep watching for predators and noise. A following pet that falls more than 24 blocks behind or remains physically blocked can rejoin after two seconds of separation. Both its starting cell and landing cell must be outside every observer's view and away from nearby players. A deferred path search earns a retry on the next tick without counting as a blocked step. A resident stranded by a nearby edit waits for a legal step or connected floor, even if a disconnected room is just across a wall.

The adjacent standing cell stays available to the occupant. A single byte records the relative seat or pillow and optional table or shelf. If there is no surface, a clear standing cell can hold the prop. The importer separates each original hand object using the ranges from `python scripts/art/living/grips.py`. Rebuild that index when changing a character's topology. The pooled character returns the same object to the wrist on standing. Personal effects cannot become inventory loot.

At night a player can use a free bed. Each client has one claim. Living, fully joined Survival players count, including a playing host and idle players. Loading players, the dedicated server process and those awaiting respawn do not count. A disconnect releases the claim. Once everyone is sleeping the host advances up to 96 ordinary world ticks at a time, waits for the other peers to replay the range and confirms the clock and weather at the end. Standing, taking damage, losing a bed, flooding or another active player joining stops further advances until the conditions hold again. Only check-in with Owen changes the inn respawn preference.

An active attack warning or a hostile in position to strike a vulnerable target prevents sleep. During acceleration the host checks again after every four-tick population decision, including the batch endpoint. A threat wakes the whole group. The peers acknowledge only the ticks actually elapsed. The host keeps time stopped until those acknowledgements or their timeout, then the full attack warning runs at ordinary speed. Repeated attempts to use the bed cannot extend an active warning. The host uses state 4 in the 42-byte `Blockiverse.Rest.State` message for a threatened sleeper. The final byte conveys the localized rest outcome. A reply must match both the requested place and serial.

Check distance, ownership, occupancy, clearance, daylight and danger on preview and again when claiming a bed. Show the specific refusal, the active sleeper count on entry and a wake cue on exit. Keep tracked head orientation live at the bedside. Use the same reserved standing space and host acknowledgement as leaving a seat.

### Workshops and supplies

The [earlier furnishing pass](../../../Assets/Blockiverse/Scripts/WorldGen/SettlementFurnishings.cs) added equipment and outdoor bunks as tracked changes. Retain those edits only when restoring a compatible world. In template worlds the accepted building supplies its own fixtures. Do not run a second furnishing pass over it. Removing a station leaves a vacancy. Replacing the correct fixture at its bound post reopens the job once a resident can reach a free operating side.

Each person carries [a private kit and materials](../../../Assets/Blockiverse/Scripts/Npc/NpcJobs.cs) for their job. The host starts producers with two batches of supplies from the recipe book. At dawn it dispatches finished stock and tops up the materials once. Public offers and quest rewards keep their existing prices and quantities. Staff never withdraw materials from player bags, station slots or public storage. The host saves the kit, material counts, wear, delivery day, completed batches, handoff status and active glass firing with the actor.

| Resident or trade | Work and equipment |
| --- | --- |
| Nell and the Lamptender | Nell assembles Glowwicks at the camp Build Table with the Tool Rack in place. Each settlement’s Lamptender carries Lantern Oil from their own supply to low and empty Lanterns. They crouch or reach to pour from a hand-held flask and extend a brass spout for high or wall-mounted fixtures. The three-second visit spends oil and fills the lamp at 2.2 seconds. If interrupted earlier, neither changes. |
| Bram | A Flint Mallet, Tool Rack and Mend Bench support repairs to a worn crew pick. For a personal repair, meet Bram beside a Mend Bench, select worn equipment and bring one matching material. He restores a quarter of maximum durability, capped at full. |
| Clara | Glass Tongs, Clay Kiln and a cooling shelf. Each pane takes two eight-second firings of two Pale Sand into two Glass Shards, followed by a ten-second firing of four shards and one Shellgrit. The kiln charges one Embercoal per firing. A player using the kiln takes priority. Clara resumes her reserved load after an interruption. |
| Iri and the Archivist | Draw Route Boards at the survey worktables. Iri carries a survey map, pencil, lamp and flares. The Archivist keeps a journal and pencil by lamplight. |
| Della and the Caretaker | Make Garden Compost and Garden Kits on separate Prep Boards. Their kits include sickles, baskets, a tiller, seed and water. The Caretaker brings grain to the Baker. |
| Kate | Patrols and interrupts attacks with a Bronze Striker and Guard. Carries a Field Bandage and Glowwick. |
| Mara and Owen | Mara prepares Berry Cordials at the inn Prep Board. Owen bakes Flatbread at the lit Fireplace. Both need the pantry in place. |
| Tess and the Pondkeeper | Tess turns Brook Ribbon Reeds into cuttings and fiber. The Pondkeeper builds Pond Baskets next to the landing. |
| Ben and the Netmender | Ben brings a map, mallet and pole to the dock Build Table to make Route Boards. The Netmender makes Net Floats at the dock Prep Board with a frame and needle. |
| Artisan and Porter | The Porter picks up planks at the freight crate and hands them to the Artisan, who builds Tool Racks. |
| Baker | Uses two Grain Bundles per Flatbread at the lit village Fireplace beside the Prep Board. |
| Mason and Salvager | The Mason cuts blocks at the yard Build Table. The Salvager sorts Graystone into rubble and brings an Inkroot Stem to the Archivist. |

The Baker and Owen pause baking with `SuppliesMissing` when their Fireplace
goes cold and resume once a player [refuels it](voxel_survival_ruleset.md#122-campfires-and-fireplaces).
Lamptenders service standard Lanterns only.

The three midday transfers require the pair to meet within speaking range and sight. Each transfer occurs at most once per day. The staff-only IDs `glass_tongs`, `survey_map`, `field_journal`, `graphite_pencil`, `net_frame` and `net_needle` identify reusable equipment. Clara's tongs and Bram's mallet appear during physical work. Clara lifts a pane when the final firing finishes.

### Conversations

Use either Trigger on the person, animal or task target. Place the visit low
enough to keep the speaker in view. The shared panel input policy keeps both
controller rays on the active panel, including when the resident steps in
front of it. Back returns to the previous set of choices. Leave closes the
visit. Walking away and taking damage never issue a relationship command.
Confirm a deliberate decision to end a relationship separately.

The first page offers relevant tasks, exchanges and services with costs.
Talk opens Chat and up to three questions per page. More opens eligible
groups including Kindness, Help and gifts, Mend things, Feelings and Plans.
Care choices follow the selected animal. Expose the matching destination
for a supply or task action at a work site. Keep these actions off the
Journal's People, Wildlife, Tasks and Guide pages. Reading does not pause time.

A hostile resident or someone taking space can decline. Recheck the speaker,
range, line of sight, current Journal, offer and cost when the player acts.
Bind a follow-up to the current visit and previous answer. Close the pending
turn when leaving. Questions alone never issue gameplay commands.

[Resident stories](../../../Assets/Blockiverse/UI/Resources/People/stories.json)
distinguish shared facts, individual perspectives and rumors. The
[knowledge query](../../../Assets/Blockiverse/Scripts/Npc/NpcKnowledge.cs) exposes
up to 24 eligible facts. Honor introductions, quest stage, time, weather and
standing. A personal account belongs to its speaker. Never feed a complete
biography or locked connection to a dialogue service. Bind each proposed reply
to this app, player, visit, actor, speaker, turn and revision. Ignore an
uncertain interpretation and require confirmation for adverse intent.
Only the existing host rules can change standing, inventory or progress.

Use the [shared benchmark](../../validation/resident-benchmark.md) for comparisons.
All ten residents need recorded, reviewed and packaged lines for Alpha.
An ordinary player has no live dialogue, learned notes or microphone.

Clara, Kate and Della change their hair at dawn. The host selects one of four styles from the saved world day and sends it in the existing appearance byte. Joining, reloading and changing viewing distance preserve the current style. Journal portraits remain fixed.

| Resident | First day | Second | Third | Fourth |
| --- | --- | --- | --- | --- |
| Clara | Half-up twist | Low chignon | High ponytail | Braided updo |
| Kate | High ponytail | Braided updo | Side braid | Low chignon |
| Della | Side braid | High ponytail | Low chignon | Braided updo |

The [cast file](../../../Assets/Blockiverse/UI/Resources/People/guide.json) supplies biographies, delivery notes and 45 unique bonds. All ten residents have nine connections. These are read-only facts for the Journal, print guide and private dialogue relay. Jealousy, friendship, amends and changing agreements only affect how a resident feels about the player.

Caretakers, artisans, salvagers, lamptenders, porters, bakers, pondkeepers, netmenders, masons and archivists each have six looks. Small towns have two or three workers with distinct appearances. Workers reserve role-specific stations, collect supplies, carry occupational props, make handoffs, shelter in bad weather and react with short sounds. They have reference entries but no trade or conversation commands.

### Friendship and adult relationships

`NpcRelationshipState` stores trust, respect, affection, interest, jealousy, mood and agreements independently per resident and player. A greeting alone earns nothing. Authored deeds apply limited daily changes with individual preferences and duplicate protection. Serious grievances last until repaired. Mood and jealousy gradually ease. The Journal uses qualitative descriptions. For the concrete values and thresholds see [the rules in code](../../../Assets/Blockiverse/Scripts/Npc/NpcRelationships.cs).

- Price tiers use integer bundles. Nell trades one Resin Knot for two, three or four Glowwicks. Hostility closes optional trades while leaving quests, apology, relevant amends and a chance to give space until morning available.
- At the Copper Kettle, Mara also takes grain for a packed supper. Owen also exchanges berries for raw morsels. Each button shows both quantities at the current price. If the player is short, the resident asks for the ingredient for the selected trade and the Journal repeats the offer. The host removes nothing until it can deliver the full order.
- After A Light in Every Window, the player can check in with Owen. Respawn at Bedroll prefers the inn's bound guest bedroll by the back window. The reservation belongs to the individual player. Checkout stays available even after a falling out. If the mat is missing, either of the two cells above it is blocked, the sleeper lacks legroom or the bedside destination is unsafe, check other usable beds and fall back to world spawn. The world clock keeps running.
- From Friendly onward, Kate can accompany one player at a time for three minutes, once per player per day. The timer starts at her first eligible escort decision. Saving before departure preserves a pending trip. Saving after departure preserves its deadline. She interrupts a nearby threat at most once every five seconds and leaves it at least one health point. Dismissal and losing the player's connection end the trip.
- Accepting an escort or visit releases conversation focus and furniture reservations for each participant. A lingering Talk panel cannot delay departure. Kate can commit to one of those activities at a time. A threat suspends a visit until the route is safe or the invitation expires. Visit invitations remain session-local, while completed milestones persist.
- Kate is a warrior with no rank. Every resident offers the full friendship route. Attraction, flirting, dating and partnership require both an entitled adult result and a matching solo player. No manual age override exists. Declining or ending a relationship has no automatic penalty.
- The game checks the preferences of each participant. A change in the proposed group invalidates prior votes. Owen can agree to exclusive or open partnerships. Bram can agree to exclusive or group partnerships. Della and Clara always stay together. Their shared path needs the garden story and both partners' agreement. A disclosure or witnessed event can lead to a request for reassurance or a broken promise.
- Personal outings and shared meals, walks, gardening, celebrations and excursions use a time-limited invitation. A flower marks the meeting place. Guests share a bounded reverse search, recheck every step and yield at narrow crossings. Finishing requires attendance and sight. A meal spends one Flatbread only on completion. Shared moments persist. Active invitations lapse on reload, a change of participants or loss of eligibility.

### Spoken dialogue and captions

Each of the 45 permanent connections has a first-person account from each resident.
Journal → People reveals a connection after both introductions. Talk → Ask about
requires a non-hostile speaker within three blocks and a clear line of sight.
These stories never change a friendship, quest, reward or memory. Private voice
questions about a named relationship use the same recording and checks.

All ten residents have distinct local synthetic recordings. Match the resident
and spoken text to the bundled clip. Keep objectives, prices and received items
on the card. Face the listener and animate eyes, mouth, expression and gesture
with positional playback. Name the speaker in the shared rolling caption.
Keep two lines at most and use the caption size chosen in Settings → Sound.
Dialogue volume and caption visibility are independent.

The presenter loads field meshes and audio asynchronously. Keep one model per
visible appearance across its three distance tiers. Warm warnings at sight
range and the closest resident's opening recording inside eight metres.
Playing a line requires the same observed actor and species when the request
finishes. Cancelled requests never start playback. Retire decoded speech,
appearance data and field sounds as their last consumer leaves. Keep the
written response available when a recording or its direction is unavailable.

Use the [offline recording and review tools](../../../scripts/npc_dialogue/README.md) to regenerate the line manifest, review alternatives and check each WAV. For a private conversation, the PC can synthesize the approved sentence with the same local cast and independently transcribe it before releasing the buffer. The optional provider voice route is a separate casting test.

### Private conversation pilot

The [private pilot](../../validation/private-voice-pilot.md) runs separately.
Disclose the route, generated voices, sharing, text review and retention.
Verify the nearby speaker, line of sight, ownership and adult status in solo
Survival. Ask for microphone access only after consent. Keep recorded Talk
available to anyone who declines.

Speak opens the voice controls. Begin a turn with a fresh Trigger press on
Speak. The pressing controller owns that turn. Release over the control to
submit. At twelve seconds stop recording and wait for release. Cancel on
pointer departure, loss of tracking, mute, focus or permission loss, departure
from the visit or loss of eligibility. The other controller cannot send it.
Check the recognised words and require a decision for consequential intent.
Discard stale replies. The routes and budget below apply to this pilot only.

The operator chooses PC recognition and local cast, cloud recognition and local cast, or cloud recognition and cloud speech. All routes use validated structured dialogue and an atomic reservation against the same PC ledger. All routes share a $5 ceiling per credit period and a daily safeguard of 20 turns per invitation. A headset cannot select a different processing route or supply the biography, voice, provider credentials or budget. Keep microphone data, relay credentials and memory notes out of multiplayer state.

Local synthesis supplies one mouth pose every ten milliseconds after final speech timing, cuts and padding. The player validates the sequence against the approved audio and drives close-range lip and jaw controls from the audio sample cursor. Bundled performances use the same poses. Match their timing to the exact approved recording during authoring. If a bundled track is missing or has a different sample count, fall back to the audio level. Cloud audio without a sequence uses measured speech energy and frequency changes. End or cancel a line by releasing all speech poses, including a pooled actor’s resting smile override. No per-frame speech data belongs in saves or multiplayer messages.

The game checks the returned transcript, allowed emotions, gestures, memories and treatment classifications. Only game logic can change a relationship, agreement, price, inventory or quest. Unknown or ambiguous speech cannot impose permanent harm. Permission refusal, invalid replies, loss of eligibility, exhaustion of budget and connectivity failures preserve the offline choices.

**Settings → NPC Memories** manages eighteen personal notes and six topic summaries, encrypted per resident on this app profile. A validated, successfully played turn may update a current goal or requested nickname, refresh a repeat or add a new fact. If space is needed, rotate older topics separately and replace a lower-priority unedited fact other than the preferred name. Keep manual edits protected. Never evict another resident's notes. Disabling memory stops both learning and sending notes. Review, edit, forget, clear one resident or clear everyone without changing permanent bonds, rewards or progression. Keep audio and transcripts out of game storage, saves, networked player records and ordinary logs. The opted-in owner may keep encrypted text review on the PC, pruned at seven days on use. Never read those records as memories.

## Wildlife

| ID | Where it appears | What the player can learn or collect |
| --- | --- | --- |
| `tuftback` | Grassland and woodland, Mossroot | Offer a grain bundle. A fed adult yields three reed fibers once per day. |
| `sailbill` | Freshwater margins and wetlands | Paddles across connected open freshwater to escape danger and heads home at night. Offer a berry cluster. A fed adult yields one reed cutting per day. |
| `siftfoot` | Dunes and drybrush | Its digging pose points toward a mineral block up to two cells away on each horizontal axis and four cells below. It never modifies the seam. |
| `chimehorn` | Highlands and tundra | Turns toward a visible hostile within ten blocks, rings once and watches until the danger passes, including at night. Ignores fleeing creatures. |
| `mossback_hare` | Morning forest edges | Look for berries where it stops to feed. |
| `ironcrest_ibex` | Highlands scree | Its route can suggest a safe descent. Check your footing. |
| `brambleback` | Pinewild and Drybrush at dawn | Look for clay where it digs. |
| `sunpelt` | Dune shade at dawn and dusk | Watch its route between patches of shade. |
| `frostpad` | Sheltered snow breaks | Follow the pair toward winter forage. |
| `gloam_snail` | Damp cave mouths | Its purple feelers disappear at a footfall. |
| `ribbonfin` | Sunlit freshwater beds | Striped schools gather near Brook Ribbon. |
| `glass_minnow` | Clear, sandy shallows | A ripple of silver marks a school escaping a shadow. |
| `siltback_terrapin` | Low freshwater banks | Look for a gentle exit where it climbs out to bask. |
| `saltfan_shrimp` | Shallow brine | Russet fans return to shell deposits. |
| `duskfin` | Shaded pools and flooded caves | A pale stripe traces submerged ledges. |
| `kelpback_ray` | Deep brine basins | Its path marks clear channels above Tide Kelp. |
| `windcrest` | Highlands on clear mornings | A forked tail circles above exposed ridges. |
| `reedwing` | Wetland pools | Look beneath its flight for shallow plant beds. |
| `quartzwing_moth` | Dim cave mouths at dusk | Reflective wings flicker in quiet limestone alcoves. |
| `lantern_swift` | Towers and settlement lamps at dusk | Warm throats catch the light before the flock roosts. |
| `snowkite` | Cold bluffs | A descending kite can signal shelter before heavy snow. |

Wildlife attempts cycle between swimming, flying and foraging. Aim for 18 roaming animals within 42 blocks where habitat permits. Start with eight on land, four in flight and six in water. Land and air may borrow two places from one another. Leave room for brief overlap up to 22 and avoid spawning on paths. Budget 24 roaming animals globally for one player, 30 for more players, within the 64-actor limit. Leave two places and pending births free. Check connected volume and salinity before introducing a school. Only amphibious species and Sailbills can cross banks. Nearby individuals steer with their flock and avoid obstacles. Before allocating the next group, release roaming animals more than 42 blocks from every player. This also applies to flyways and ponds inside settlements. Preserve Della’s two pasture Tuftbacks, animals in care and their young. The first feed reserves an animal for one carer. The second feed on a different day establishes ownership. A partial bond lapses after more than three days without food. Follow, stay and home are individual orders.

Pairing requires two fed adults of the same kind and owner within eight blocks of each other. Both must be near home, with homes within eight blocks. Keep three days between pairings. Each pending birth reserves one of the eight shared pet places. Deliver the young at home at dawn and mature them after two days.

### Gardening and gathering

Ten cultivars include both saplings. The 18 underwater plants occupy fluid cells while preserving their water and salinity. Substrate, depth, lighting, planting and propagation rules come from the garden registry. The [Field Guide](../../player-guides/field-guide/README.md) lists each plant and its clipping, all mining and processing paths and every recipe including tools and stations. Regenerate it from the same registries used for game decisions.

A compact island can lack a meadow, wetland or high ground. Each pond has a short gravel strand with flint and pebbles. Look for berry bushes and resin on the freshwater bank, shells at the brine pool and packed snow at the alpine pool. These occupy the bank outside the teaching beds. When the vein pass places fewer than 64 Rosycopper blocks, a seam follows the gravel four or five blocks below the bank surface, within the configured depth band. A tuning profile that disables copper stays disabled. This preserves the Flint Pickaxe requirement and the kiln and forge sequence. A Brushbean and a Copperroot at the Prep Board provide Raw Morsel independently of Owen’s offer.

## Light and encounters

Read sky access, the day curve, moon and weather, occlusion, the voxel emitter index and the verified location of a light in a tracked hand. These checks do not depend on how many lights the camera renders. Open daylight always reaches at least six. Brightness falls with distance. Walls stop direct rays. A wet glowwick ceases to emit until clear of the fluid. Lanterns keep burning underwater while they have fuel. Lumen and Everlight Lanterns shine permanently.

| Local light | Decision |
| --- | --- |
| 0–4 | Dark. Eligible for a natural spawn or a hunt. |
| 5 | Hesitate and cancel a pending strike. After pausing, the creature can take one step directly into adjacent darkness. |
| 6–15 | Recoil, cancel targeting and run for reachable shade. Stay unharmed. |

Spawning checks natural sites, cave samples and night surface positions. Reject exposed daytime terrain, bright cells, occupied space, nearby construction, the first 16 blocks around spawn, settlement margins and locations within 12 blocks of a player. Avoid creating an actor in a player's forward view. Cap hostiles at eight globally and reject spawns that would bring a player's local cluster above three. Suppress targeting at the landing, in settlements and during entry or respawn grace.

| ID | Health | Base damage | Warning and response |
| --- | ---: | ---: | --- |
| `veilpaw` | 18 | 6 | Stalks on open ground. A short pounce is aimed at a remembered spot. Move away or raise a light. |
| `reedcaller` | 18 | 6 | At wetlands and ruins, a frill opens to alert existing hunters within 14 blocks. The call creates no additional mobs. |
| `dunewheel` | 28 | 10 | On dry terrain, lines up a straight five-cell roll. Stepping aside, a wall or a light interrupts the run. |
| `hollowbell` | 24 | 8 | Listens at its cave post and investigates where a hidden miner struck. Stand still outside its immediate reach or leave the four-block pulse. |
| `vaultback` | 50 | 16 | Guards an underground chamber. The player can withdraw beyond nine blocks of its home. |
| `shadehorn` | 26 | 9 | Highlands passes. Ground scraping warns of a lunge. Move aside. |
| `rootlurker` | 22 | 7 | Guards within five blocks of its hiding place in Pinewild and dark ruins. A raised head warns of a sweep. Back away. |
| `slate_rattler` | 20 | 7 | Dark Slate caves. Listen for rising clicks. A lit bend stops its rush. |
| `siltmaw` | 30 | 10 | Shaded freshwater shallows. Step clear of the ripples and light the bank. |
| `rime_prowler` | 30 | 11 | Tundra dens. Its crouch warns of a pounce. Place a light in the snow. |
| `rift_skimmer` | 20 | 8 | Large cave voids. Cross its glide path before it dives. |
| `saltclaw` | 34 | 11 | Dark brine ledges. It rakes the water before a sweep. Use a waterproof lamp. |

A player receives one attack warning at a time. The host allows 16 ticks to react, 20 for Slate Rattler, Shadehorn and Rime Prowler, and 24 for Vaultback, Saltclaw and Rift Skimmer. It rechecks reach, light and sight. Bright light takes priority over a pending attack. A fleeing creature first favors reachable dark ground and then a lower-exposure route. On uniformly bright ground it moves away from the threat, looks for openings and crouches if trapped. A partial daylight path can retain three further steps. Changes to immediate lighting, other occupants or terrain force re-evaluation. Two continuous seconds in darkness are required to resume hunting. No daylight damage, burning effect or kill reward for forcing a retreat.

### Field gear

| Material | Items | Station | Durability | Striker power | Guard reduction |
| --- | --- | --- | ---: | ---: | ---: |
| Work plank | `reedwood_striker`, `reedwood_guard` | Build Table | 48 | 6 | 10% |
| Bronze bar | `bronze_striker`, `bronze_guard` | Bellows Forge | 160 | 10 | 20% |
| Deepsteel bar | `deepsteel_striker`, `deepsteel_guard` | Bellows Forge | 480 | 15 | 30% |

Each striker costs two matching materials and one fiber cord. A guard costs four and two respectively. The active guard refers to an inventory slot. Equipping, wearing, mending and breaking equipment use the actual inventory. The server checks the selected tool, visibility and distance, enforces a 12-tick cooldown and rejects hits on fleeing creatures. It deducts one durability per accepted strike or absorbed hit. Round encounter damage after applying the guard percentage. The owning vitals component receives the resulting damage. Defeated hostiles leave a modest resource drop.

## Authority and persistence

- `Blockiverse.Npc` is engine-free. Solo, LAN host and headless Linux all advance the same state through `MultiplayerSurvivalSync`. Use four world ticks between decisions, nominally five updates per second. Process urgent threats first, throttle distant routines and never relocate a working person into a player's view for schedule catch-up.
- `NpcNavigation` searches the current walkable voxel surface. Four-way movement can climb or descend one block with head clearance. A* uses Manhattan distance and elevation cost. Light escape uses a bounded Dijkstra search with exposure penalties. Check both cells at a ray corner. Replan from the actual next cell as the world changes.
- Reserve the cells of each observed player's upright capsule for every active decision, including while a panel is open. Exclude storage, stations and furniture from terrain steps. On another immediate reversal toward the same goal, wait and retry the approach. Preserve the shared budget for deferred routes. The reservation keeps attackers out of the player's body but does not shield it. A warned strike connects when its line reaches a cell that the target leans into, provided the target still stands in line. Leaving the warned line avoids it.
- Walking animal definitions carry their measured longitudinal extents in metres. `NpcFootprint` supplies the contact capsule and forward and rear clearance. Check every model detail level after an art change. The server restores a clear heading on load and checks a candidate before committing a step or unseen catch-up. During a step the body can pass over a one-block edge in the direction of travel, so long animals take stairs head first. Standing still requires a fully clear heading. Count a corner too tight for the body as a blocked step, which lets a following pet rejoin out of sight. If mining leaves only a narrow hole below, step aside when a neighbouring cell fits, otherwise fall in.
- Use the actor's current action for the activity label. Keep the profession in the name and journal description. Authoritative cell timestamps drive root travel and distance drives foot contacts and arm swing. A conversation aims the head and upper body while keeping planted feet still. A sleeper settles at the bed edge, pivots around the hips and reverses that path on waking. Apply held or resting prop anchors after the final pose.
- The host caps the entire population at 64. It sends one sequenced datagram per recipient for actors within 48 blocks. The fixed fields take 37 bytes, including the recipient’s room key, each resident takes five bytes and each nearby actor takes 17 including one furniture byte. The ten-resident header is 87 bytes and the largest sample is 1,175 bytes. Each actor packs the host’s 0–15 light sample and facing into one byte. This lets every viewer see carried lights affect creatures through the same occlusion checks used by the simulation. The next complete sample repairs a lost sample. The host sends the recipient their own bounded social fields, 64-bit discoveries, 16-bit quest masks and relative ownership. Romantic details and editable notes stay out of the wire format. Reliable requests and replies use sender, seed, sequence and rate checks. No client provides a reward, damage amount or actor position.
- Save the population marker and an independent copy of actor state and up to 128 personal records in the existing world snapshot. Persist homes, care, timers, trust and story progress. Never replay an unfinished attack on load. Reject missing markers and invalid active snapshots. Do not migrate earlier worlds.
- For template worlds, preserve the accepted building instances, their functional bindings and sleeping assignments with the same world revision as population state. Resolve these before scheduling residents on load. A missing required catalog or inconsistent instance is a compatibility failure. A station, wall or other block that a player removed is a legitimate world edit. Preserve the binding and mark the affected use unavailable. Rejoining cannot restore the fixture, award quest credit or duplicate the population.
- Protect every admitted player's record while connected, including during lost tracking and travel into unloaded terrain. An empty visibility update cannot create a record. At capacity only an offline record may be evicted, starting with the one seen least recently. An evicted finisher keeps any Everlight they collected and starts the stories again.
- `NpcWorldPresenter` pools rigs and caches original meshes by kind, appearance and detail level. Use close models through eight blocks, medium through 20 and distant through 42. Pose the last two at roughly 24 and 10 Hz. One shared ground-contact mesh serves close and medium actors. Spatial effects and NPC speech have separate volume controls. The server has no dependency on the presentation assembly.
- All ten residents, ten worker roles, 21 animals and twelve hostile creatures use [textured models](../../../scripts/art/living/README.md). Each appearance has one skinned renderer with three detail levels. Workers have six looks per role. Bram has a continuous grey beard. Kate wears two studs on each lobe, a silver bar through the right upper ear and two rings on the left. Her woven serpent tattoo runs from the shoulder guard under the cuff, across the right hand and onto the index finger.
- Clara's half-up waves lie over her left shoulder. The raised gold edge of the green dress frames the glass pendant. Embroidered bands run from the brooches over both shoulders to the back of the bodice, framing the gathered linen sleeves. The Tuftback lowers its leaf ruff to graze. The Veilpaw folds its ears before a pounce and recoils when a light interrupts it. The host controls encounter timing and health.
- Tuftbacks share the grazing bend between neck and shoulders. On a full-height ledge, a walking animal rises before the front paws cross and drops once the rear paws clear. On a staircase, the height of each tread at the center of the cell anchors the visible step. Animation never changes the host's navigation cell.
- At night a nearby free Tuftback seeks walkable meadow turf clear of doorways, steps, lamps and campfires. A blocked search allows rest in place before another attempt. Threat responses and pet orders take priority. The animal folds its legs and closes its eyes, then raises its head to watch a nearby viewer without leaving the resting spot.
- The Veilpaw's foot placement follows distance traveled. The interval between host steps sets the pace of the approach, while warnings and attacks keep the host's timing.
- At most four nearby, sky-exposed residents and larger walking animals share the existing directional shadow map. While the sun or moon has no active map, grounding uses the shared contact mesh. A character can contribute to only one of these at a time.

## Why these algorithms

[Unity Learn’s AI course](https://learn.unity.com/course/artificial-intelligence-for-beginners)
separates selecting an action from finding a route. We use that split so a
resident can keep a work goal while the next step changes after a block edit.
The dialogue flow follows the separation of authored lines, choices and
presentation described by [Game Dev Beginner](https://gamedevbeginner.com/dialogue-systems-in-unity/).
Plain C# decisions and the existing journal cover those jobs without an NPC plugin.

The [Red Blob Games pathfinding guide](https://www.redblobgames.com/pathfinding/a-star/introduction.html) explains the difference between searching for a known destination and comparing paths by their costs. This maps well to a known workplace versus an unknown refuge. The utility of keeping intent, movement and presentation separate is illustrated by [Craig Reynolds’ steering paper](https://www.red3d.com/cwr/steer/gdc99/). Here the voxel solver handles locomotion, and the client animates the result.

The [Game AI Pro discussion of position scoring](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter26_Tactical_Position_Selection.pdf) informed the use of hard exclusions before scoring candidate cells. [Unity’s LOD guidance](https://docs.unity3d.com/6000.0/Documentation/Manual/LevelOfDetail.html) informed distance-based detail. The numerical thresholds, cast, encounters and art direction are Blockiverse design decisions. Measure them on Quest hardware before treating the performance targets as proven.
