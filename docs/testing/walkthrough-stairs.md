# Walkable stairs and room clearance

The fixture uses a fresh Survival world, seed 6401. Coordinates are offsets
from the named site at foot height. Each flight rises toward +Z. A level
turn leads into the room at the end. Four treads per metre give the
CharacterController a 0.25 m rise with its existing 0.30 m step limit.

| Location | Lower landing | Upper end | Material |
| --- | --- | --- | --- |
| Copper Kettle Inn at Market | (3, 0, 9) | (3, 4, 13) | Wood |
| Inn cellar at Market | (3, −4, 9) | (3, 0, 13) | Cutstone |
| Garden at Village | (−4, 0, 5) | (−4, 4, 9) | Wood |
| Joinery at Market | (12, 0, 9) | (12, 4, 13) | Wood |
| Survey cellar at Kiln | (4, −8, −2) | (4, 0, 6) | Cutstone |

## R04 room checks

The inn's guest bedroll at Market + (2, 0, 13) occupies one cell. Its
sleeper extends into (2, 0, 12), formerly the table in two of three layouts.
This is a plausible explanation for the reported clipping. The video does
not establish Mara's exact position or bed assignment. Verify those in the
simulation before closing the report. Full wooden beds require two cells.

Use `SettlementInteriorTests.EveryHomeHasAnEntranceAndReachableIndoorFurniture`
to exercise the furnished lots, two open lanes at the inn door, working
stations, clear bed halves, room access and reverse navigation. Include
the random seed cases. Recheck the level turn at the back of the survey
cellar and the path on the east side of the inn stairwell. Validate only
fresh generation. Leave player edits intact on reload.

## R44 technical checks

- `GeneratedInnStairsWalkBothWaysWithoutJumpOrTeleport` runs a full-block
  obstruction control followed by all five generated flights with Unity
  colliders and XRI continuous movement. Teleport is disabled.
- `BuiltStairsCrossChunkSeamBothWaysAtWalkAndSprint` assembles Creative
  wood and Survival cutstone in a test world, then crosses the chunk
  boundary at an angle both ways at 2 and 4 m/s.
- The EditMode stair cases cover facing, rejected requests, crafting,
  harvest, replay conflicts, clipboard, worker snapshots, internal face
  removal and a new save with a missing middle stair. Retain the same
  block and facing after reconnecting a guest. Use a fresh schema 2 world
  and matching protocol 16 builds on the host and guest.
- On a separately approved device pass, compare the same room and route
  with the same lighting and resolution settings. Record mesh size,
  collision preparation, NPC time, delivered frames and repeated frames.
  Include stopping midway, turning and reversing on the landing, and
  head clearance with both height modes. A successful automated traverse
  alone cannot establish wearer comfort.

## R35, R41 and R42 water checks

Compare dry path supports and the wet bed from just above and below the
same waterline at a fixed time and weather. Test both water families.
The eye-side correction uses one local surface plane. Multiple separated
pools and overhangs remain approximations. Verify deep water still looks
deep. Ambient bubbles should rise in occasional clusters that stay in
the water as the swimmer moves on. Stroke feedback remains independent.

`SwimSprintCoversMoreDistanceAndReturnsToCruisingOnRelease` measures
three equal intervals with the move stick held. Normal swim is 55% of
walk speed. The new 1.8× boost reaches 99% while held. The passive sink,
vertical controls and low-air warning stay independent of this change.
