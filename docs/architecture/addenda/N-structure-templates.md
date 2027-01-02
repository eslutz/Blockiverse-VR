# Blockiverse architecture plan — Addendum N

**Structure templates and terrain-adaptive settlement generation** · January 1, 2027

Proposed design direction for the next generation revision. Implementation and device validation are pending. Extends Sections 4, 6 and 7 of the [architecture plan](../architecture-plan.md). The [structure rules](../../game-design/rulesets/voxel_structure_generation_ruleset.md) define placement. The [living settlements rules](../../game-design/rulesets/voxel_living_settlements_ruleset.md) define the people and activities each site must support.

## A house that fits its hillside

Follow the road uphill to a cottage. The front step meets the path. On the downhill side a short stone foundation reaches the ground. The bed sits against a complete wall, has room to stand beside it and stays dry in a storm. Further uphill a workshop occupies its own terrace. The ground between the two still looks like a hillside.

**Authors design the buildings. The generator designs the settlement around the terrain.** A builder can change a roofline, move a bed or revise a workshop in Creative and inspect every allowed orientation before the design enters the game. The same seed and generation inputs still yield the same town.

## Why change the boundary

The existing world generator already uses authored floor plans in places. Code expands those plans into walls, openings, roofs and upper floors. Separate routines add furnishings and outdoor bunks. The current generator uses beds under open-sided roofs to house additional residents. Ruins can deliberately lose wall blocks. Those behaviors make it important to distinguish intended damage and temporary shelter from an incomplete occupied house.

A complete voxel design lets an author review the room as a whole. It also removes the need to coordinate a new floor plan with a separate list of furniture offsets in code. A correct design can still fail when a road cuts through it, a rotated door faces a bank, or a tree grows through the roof. Validate the design at authoring time and the complete result at the chosen site. Treat a wall gap seen on a particular seed as a regression to reproduce until its cause is known.

## Ownership

| Responsibility | Owner |
| --- | --- |
| Walls, floors, roofs, glazing, doors, stairs, chimneys, furniture, lights and stations | Versioned voxel template with its clear spaces, support points, named markers and permitted variations |
| Which buildings belong together, capacity, roads, lot positions, turns, foundations and terrain work | Seeded world and settlement planners using the selected generation profile |
| Who sleeps, works or visits, which container holds loot and what advances a quest | Existing gameplay services bound to named features of accepted instances |
| Loading, edits, save recovery and replication | Normal voxel world, persistence and authority systems |
| Preview, highlights, audio, meshes and level of detail | Presentation derived from the same resolved placement and world state |

Use ordinary editable blocks. A generated house can be mined, repaired or enlarged with normal tools. Neither a Unity prefab nor a hidden collision shell may keep a missing wall solid. Unity can supply tooling and presentation. The catalog compiler, coordinate transforms, placement checks and generation decisions operate on plain data and must run without a scene or headset.

## Author once, vary within limits

A `.bvstructure` v1 design describes a bounded block volume in local coordinates. `KEEP` leaves a cell alone, `CLEAR` requests empty space and `PLACE` writes a specific block with approved properties. Record a footprint distinct from roof overhangs, a ground reference, foundation options, protected spaces and the directions the building may face. Rotate the full design in quarter turns, including both parts of a bed, hinges, stair direction, working positions, connections and reservations. Defer reflections.

Use complete variants for differences in layout. A palette may exchange materials with equivalent behavior. Optional decoration goes only in reviewed slots. Never roll a chance to omit a structural wall, expose a sleeping area or move furniture to an arbitrary free cell. An explicitly ruined variant can have broken masonry. An open shelter can be appropriate for a temporary expedition. Neither can satisfy permanent indoor lodging.

A functional marker combines a role, a stable key and a local position with an approach where needed. After placement the binding is `(instanceId, markerId)`. Two cottages can both contain `bed.resident.01`. The inn can move `bed.guest.owen` to a different window in a new design revision without requiring a new coordinate in a quest script. Markers are data. They cannot run code, grant a reward or create an account.

## Plan a town before changing its terrain

1. **Establish needs.** From world size, population settings and story sites, determine required dwellings, guest capacity, workplaces, landmarks, public amenities and routes. Protect required story sites, spawn, water and road corridors before placing optional ruins.
2. **Try lots.** Sample every support column and check the entire transformed envelope, including overhangs, exterior stairs, foundations, access and required empty space. Compare a bounded set of positions, orientations and building sizes in a stable order. Reject any hard violation before comparing terrain costs.
3. **Choose a fit.** Minimize disturbance using the rules below. Plan paths with the lots so a door can meet a walkable landing. Reserve every affected cell, including the air an approach needs. Resolve conflicts across chunks once.
4. **Build a provisional site.** Stage graded terrain, supports, buildings and roads together. Resolve markers, fixtures, lighting, vegetation and any initial water. No late pass can silently overwrite an earlier protected feature.
5. **Walk and inspect the result.** Verify the shell and use the same movement constraints as residents. Check required routes in both directions. Reject the plan if the final terrain, water or furnishings invalidate a previously valid design.
6. **Commit once.** Publish the coherent site and its bindings before activating residents, loot or simulation. Discard a failed attempt completely. Try another rotation, a smaller suitable variant or another site. Omit an optional feature when its budget runs out. For a mandatory site use a validated fallback or fail world creation with an actionable reason. Never silently remove a required character, bed or quest.

| Terrain | Permitted adaptation | Reason to look elsewhere |
| --- | --- | --- |
| Nearly level | Small cuts and fills within the marked lot | A cut would enter a cave, spring, protected deposit or another lot |
| Gentle hillside | Exposed masonry down to stable support, steps to a landing | A high blank plinth, floating corner or buried window |
| Steeper hillside | Separate terraces linked by walkable paths, or an authored split-level building | Leveling the whole settlement or bending a normal room around a slope |
| Wetland or shore | A stilt or dock design with bounded posts and a dry route | Unreachable bed, blocked flow or unsupported post |
| Cave, cellar or cliff | Excavation inside a declared envelope with a viable entrance | Exposed interior, breach into fluid or walling off the only exit |
| Crossing | Span between verified banks with the designed clearance below | Unsupported end, accidental dam or route ending in midair |

A starting cottage test uses a 9 × 9 lot, no water under the footprint, at most three blocks of relief, two of cut and three of fill, and a three-block-high clear approach. These are test values for one design. The [placement example](../../game-design/rulesets/voxel_structure_generation_ruleset.md#22-worked-cottage-placement) defines the grade and rejection cases. Tune each family independently.

## What a finished room must prove

- **Enclosure.** Check required solids and permitted openings against the rotated design. In the closed-door state verify a dry interior protected from the exterior, including roof, corners, windows and any stairwell. A missing pane fails even if a neighboring hill happens to block the hole.
- **Access.** With functioning doors usable, trace a supported route from the road through each required doorway to each bed, counter, workstation and story destination. Test stairs, standing space, bedside exits and door operation. A reachable coordinate on the wrong side of a wall fails.
- **Capacity.** Retire overflow sleeping porches for permanent lodging. Provide enough real indoor sleeping places for residents and simultaneous overnight guests. Check the two supported halves of the Copper Kettle Inn’s reserved guest bed and its bedside route separately. A spare bed already assigned to a worker cannot count twice.
- **Function.** Keep the Wickkeeper lodge’s vented Fireplace, lit routes, village pool banks, workshop access and quest destinations usable. Bind homes, work and visitor roles only after the full site passes. A village created without population still needs sound buildings.
- **Player agency.** Generation checks end at publication. A player who removes a wall sees the hole on return. Re-evaluate affected shelter, work and navigation using the edited world. Losing a valid bed must never trigger automatic rebuilding or a newly generated outdoor bunk.

## Creative is the authoring tool

In an offline solo **Flat Builder** world, build a cottage using normal blocks. Choose **Tools → Select region → Save as Structure**. Mark the ground, entrances, required rooms, approaches and anchors. Inspect failures in place, save a local revision and try **Tools → Structures → Preview** on a hillside in a separate solo Creative world. Show the actual cut, fill, supports, clearances and blocked cells before confirmation. A placement and its terrain changes form one reversible edit.

The [Creative workflow](../../game-design/rulesets/voxel_creative_ruleset.md#126-save-as-structure) strips inventories, live supplies, ownership, people and quest state. A saved design cannot mint loot, carry stored boiler water or duplicate a spring. A marker for an inn does not turn a player’s copy into a second quest site. Deleting the local file leaves placed blocks intact.

Keep the private library separate from the packaged generation catalog. A designer can submit a design for validation, review, versioning and inclusion in a future build without changing the generator. Adding a new kind of gameplay behavior still requires implementation. External packs, automatic distribution, multiplayer editing, arbitrary scripts and procedural assembly from interchangeable rooms remain outside v1.

## World integrity and cost

- Follow [ADR 0013](../decisions/0013-streamed-worlds.md) for the core and frontier. Generate these settlements inside the core. A building may cross chunk boundaries. Generate one plan for all affected chunks independent of loading order. Keep manual Creative edits inside one fully loaded simulation domain.
- Pin the generation rules and catalog digest. Store one placement identity and the accepted choices per instance. Reconstruct only a compatible baseline, apply committed changes and restore bindings before simulation. Follow [save rules](../../game-design/rulesets/voxel_save_versioning_schema.md) and [coherent publication](../decisions/0014-world-publication.md). Preserve an incompatible save unchanged. No silent redesign of an existing town.
- Protect [finite freshwater](L-hybrid-water.md) and [electrical installations](M-electricity-automation.md). A filled basin is initialized once from an approved site plan. A boiler needs water and a lit fuel-free Campfire. A building boundary has no electrical effect.
- Compile and validate official designs before packaging. Cache bounded rotation data and inexpensive footprint checks. Reserve expensive full-site checks for viable candidates. Cap attempts and temporary memory. Keep file parsing, path searches and placement planning off the per-frame interaction path. Measure generation time, peak memory and frame delivery on Quest 3 and 3S. Reuse reduces repeated design work. Device savings depend on the cost of fitting, validation, meshing and lighting.

## Rollout and acceptance

| Stage | Evidence required before advancing |
| --- | --- |
| 1 · Reproduce and measure | Capture seed, generator revision, lot, facing and final blocks for exposed beds, wall gaps and overgrading. Separate intentional ruins and overflow bunks. Record baseline device costs. |
| 2 · Pilot complete designs | Build a cottage, workshop, Wickkeeper lodge and Copper Kettle Inn. Validate every allowed turn and variation. Deliberate missing walls, broken bed pairs, blocked chimneys and stale anchors must fail with a useful location. |
| 3 · Prove a settlement | Test compact and larger worlds, a slope, shore, cliff, seam, village pool and an impossible site. Verify indoor capacity, daily schedules, guest check-in, quest routes and protected access after all passes. Remove the old furnishing path for converted lots. |
| 4 · Prove persistence and authoring | Edit the cottage, empty a crate, breach the pool, save and rejoin. Verify the same result on reload and a second Quest. Round-trip a local design, cancel a preview, place and undo across chunk edges. Refuse an incompatible catalog safely. |
| 5 · Expand by family | Convert remaining permanent buildings before enabling the new settlement revision generally. Then extend to landmarks, camps, ruins, cellars and crossings where a template helps. Keep terrain, roads, natural features and support generation procedural. |

The [implementation matrix](../../game-design/implementation-matrix.md) tracks delivery separately. This decision changes the target design. It does not claim a fix for an existing build or migrate a saved world.
