# Alpha 55 resident and sleep evidence

The starting revision was `24d21a70`. The audit program and a temporary .NET 10 runner compiled the project simulation sources directly with C# 9. The runner invoked 108 cases from CommuteTests, NpcReactionTests, VisitTests, NpcActivityTests, WorkshopTests and ResidentWorkdayTests using the installed NUnit assembly. All passed. This count is separate from licensed Editor discovery, PlayMode, Android and dedicated builds.

## BV-07 — Shifts and navigation

The original four-day probe used a daylight environment, a player at spawn and operational settlement doors. Ben's work table existed on both failed seeds. A reference breadth-first walk found legal approaches 315 and 325 steps away. The shared local search exhausted its workspace, and short meal windows sent him home again.

| 384 × 128 × 384 seed | Days with Ben's product before | Days after | Boards per day after |
| --- | --- | --- | --- |
| 123 | 0/4 | 4/4 | 2 |
| 42 | 0/4 | 4/4 | 2 |
| 6401 | 4/4 | 4/4 | 2 |

The same four-day probe ran on the first ten positive draws from `new System.Random(55).Next()` as listed in the [repeat instructions](living-settlements.md). Across all 52 world-days every productive role completed work, Caretaker, Porter and Salvager marked their handoffs, and each population save validated. Kate guards and has no product. The permanent three-seed fixture also checks Ben's consumed planks against the produced boards. These checks cover controlled daylight with working fixtures. They do not establish the Quest frame budget or guarantee work during interruptions.

### Navigation decision

[Unity AI Navigation](https://docs.unity3d.com/Packages/com.unity.ai.navigation@2.0/manual/index.html) supports dynamic obstacles and links. [Unity's runtime update API](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AI.NavMeshBuilder.UpdateNavMeshDataAsync.html) can rebuild affected navigation data incrementally. The [previous trial](../proposals/npc-review/report.md) offered one flat step and was [removed](../proposals/npc-review/plan.md). It did not provide a settlement route across the bridge and door fixtures. The package is absent from the project.

For these fixtures the authoritative decisions must run with only voxel cells, generated trails, door permissions and the current roster. A native mesh adapter would also need source updates after edits, revocation of stale links, validation of every proposed step and a separate execution environment for the engine-free suite. The implementation uses the existing deterministic host, a generated junction distance table and the shared sliced search. Unity profiling and presentation remain separate. No replacement package was added and no native performance advantage was measured. A runtime NavMesh comparison on matched edited worlds and the dedicated build remains unmeasured.

## BV-08 — Accepted activities

The unchanged probe found Kate still talking at ticks 64 and 1196 before the fix. After the fix she guarded at both samples. The regression case additionally requires a guide step at tick 4, an expiry at tick 3604 and the same expiry after save and reload. A second test gives an outing priority over Talk focus and verifies that cancellation releases the participant. Existing coverage checks storm, threat, disconnect, ownership and relationship rules.

## BV-12 — Cooperative sleep

The audit's ten direct 96-tick calls to the population caused five hits. That program bypasses the host rest coordinator, so it remains an unsafe-stride control. The new path evaluates NPCs at their ordinary four-tick cadence and publishes one resulting sample per accelerated range. Four engine-free tests covered an existing threat, an approaching attacker, expiring protection and a safe sanctuary. They observed no hit before the warning elapsed and a subsequent valid hit for each exposed target.

The [PlayMode fixture](../../Assets/Blockiverse/Tests/PlayMode/Networking/MultiplayerSessionPlayModeTests.Rest.cs) exercises the real clock and rest coordinator at the fortieth tick of a 96-tick batch. Verify it alongside the LAN replay and bed interruption fixtures in the licensed run. Dedicated replay, device costs during acceleration and physical warning visibility require separate evidence.
