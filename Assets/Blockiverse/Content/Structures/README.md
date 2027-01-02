# Addendum N pilot assets

These v1 templates describe complete block volumes for the cottage, bakery workshop, Wickkeeper lodge and Copper Kettle Inn. The current settlement floor plans and architecture provided the room, fixture and route references. See [Addendum N](../../../../docs/architecture/addenda/N-structure-templates.md) and the [structure rules](../../../../docs/game-design/rulesets/voxel_structure_generation_ruleset.md).

| Design | Ground datum | Beds | Dining seats | Interior |
| --- | ---: | ---: | ---: | --- |
| Market Cottage | −1 | 2 | 2 | Rear bedroom, a window-side table and a clear middle aisle connecting the porch and Prep Board. |
| Mossroot Bakery | −1 | 2 | 2 | Separate staff room, bakery counter and oven on one side, customer seating on the other. |
| Wickkeeper Lodge | −1 | 4 | 3 | Bunkroom off the central passage, dining by the hearth and Nell’s workbench at the back. |
| Copper Kettle Inn | 3 | 4 | 8 | Six common-room seats, a service kitchen, two through passages and a cellar. Upstairs has a private guest room, two resident rooms and a two-seat landing nook. |

The first three designs put the floor at local Y 0, one block above the grade datum. The inn's basement slab is at local Y 0 and its ground floor is at local Y 4. The `footprint` lists the columns bearing the shell or authored approach platforms. The surrounding grade and the approach beyond the platforms depend on the selected site.

Each operation has a `position` and can specify an inclusive-start `extent` measured in cells. A missing cell is KEEP. CLEAR requests empty space within an authored interior, approach, stair shaft, chimney outlet or similar clearance volume. PLACE gives a registry block ID. These files contain fixtures and marker intent without personal identities, storage contents, payouts or fuel values.

The compiler turns the furniture, door markers and approaches together. Every bed marker points to a full wooden frame with matched head and foot blocks. Each dining marker identifies a seat next to a table and a clear standing cell beside the seat. Travelers can check in with Owen and respawn beside the upstairs guest bed while the full frame and bedside space remain usable. Quest window markers point to empty light-placement cells outside the glazing.

Bedroom partitions meet the roof, and residents can open the doors from either side. The inn’s upstairs guest room has a continuous wall to the exterior shell between it and the adjoining resident room.

## Play the pilot

In Unity, enable **Blockiverse → Structure Pilot → Use for New Survival Worlds**, then create a fresh Survival Terrain world in Boot. Use seed **6401** for the streamed-world review route. Look for the lodge at Wickkeeper Camp, the bakery at Mossroot Village, and the cottage and inn at Glassway Market. The editor setting applies to new worlds in this process. A pilot world is a local play session for validating placement and behavior.

The pilot uses the town and road planner, fits the four designs to their allocated pads, and checks cellar excavation before selecting the market lot. Each converted lot has one building writer. Later furnishing and lighting passes reserve the authored volume. Before Boot opens a world, validation checks full bed support, seating, fireplace vents, bedroom enclosures and two-way routes to the doors, approaches and stairs.

## Validate the pilot sources

Open **Blockiverse → Validate Structure Pilot** in the Unity editor, or run `Blockiverse.Editor.StructurePilotValidation.Run` with `-executeMethod`. The command compiles the four files against the block registry and checks the expected role counts independently of the asset data. Run the pilot EditMode fixtures with the `Blockiverse.Tests.EditMode.Structure` filter to verify format validation, the catalog and the worked cottage grade.

The grade fixture uses a dry 9×9 lot. At grade 65 it proposes nine cuts and nine fills. Adjacent grades exceed the 20-cell disturbance budget. The planner returns the plan for inspection without writing the terrain. The live pilot adds tests for finished placements and resident access across seeds, a rotated bed, and a blocked production approach. `MenuFlowPlayModeTests.StructurePilotEntersTheLiveBootWorldFromNewSurvival` exercises the regular New World and gameplay entry path.

## Revision 2 baseline

In the seed 6401 engine-free generation probe, the 128, 192, 256 and 384 block cores each contained 17 deliberately open overflow bunks. In the 128-block core, Mossroot's bed at (109,65,100) leads to a foot at (109,65,101) under a plank roof and an open end at (109,65,102). This case reproduces outdoor lodging under the existing rules. It does not establish a missing wall in an enclosed building.

| Core width | Towns | Wooden bed heads | Open overflow bunks |
| ---: | ---: | ---: | ---: |
| 128 | 4 | 29 | 17 |
| 192 | 4 | 29 | 17 |
| 256 | 5 | 32 | 17 |
| 384 | 5 | 32 | 17 |

The revision 2 baseline and an overlay of its tracked block and directional state changes reproduced the original cell/state fingerprint in all four cores. This checked regeneration in memory. Save-slot recovery, headset performance and generated template placement need their own tests.
