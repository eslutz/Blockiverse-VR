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

## BV-13 and BV-14 — Recovery and Talk

All three movement regressions failed before remediation. Removing support under enclosed Nell moved her to a disconnected room. Fourteen real searches caused a following pet to jump instead of waiting. A second observer could watch a distant pet vanish. The new fixtures verify safe waiting and recovery, a single legal retry step, and offscreen catch-up after the witness leaves.

The reach fixture kept a conversation at four blocks while rejecting a new action there. Sight obstruction and moving to five blocks end presence. The same test rejected Talk beside a hostile. The existing visit matrix caught a regression when a weather check initially prevented Owen's sheltered meeting. Weather still interrupts attention and allows the sheltered meeting.

## BV-32 — Population benchmark and profiler

The original `PopulationLoadTests.FullPopulationKeepsItsLimitsInDarknessAndSunlight` is the primary fixture. It uses 64 actors, including pets and a mixed group of hunters, on flat ground with a moving observer at the centre and changing rain. Each light level runs six warmup ticks followed by 160 decisions per actor. This test was identified in the complete Unity log after reconstructing a separate route.

| Light | Original probes | Unity Editor p95 before | Unity Editor p50 / p95 / max after | Allocation events before and after |
| --- | --- | --- | --- | --- |
| 15 | 47,766 | 0.833 ms | 0.284 / 0.492 / 0.588 ms | 9 to 0 |
| 2 | 1,458 | 0.320 ms | 0.137 / 0.248 / 0.388 ms | 34 to 0 |

A paired .NET 10 replay with 24 processes and 24 pairs per process found that skipping held and stake lights at full brightness reduced daylight p95 by 2.50 µs, or 2.95 µs with build order reversed. Identical builds differed by 0.30 µs. Dark timings showed no clear change. Probe counts and final actor positions, actions and health matched.

These Unity 6000.7.0f1 results compare the first P2 full run with the P3A targeted run. The earlier second sample also varied to 0.506 / 0.288 ms p95, so these runs cannot establish a device speedup. Local searches now reuse level destinations and light values only within one synchronous search. Grade changes, edited terrain and multiframe routes still recheck the actual step. Route buffers initialize alongside workers. The measured daylight peak of 524 queries informed the initial light-cache capacity. Both probe totals stayed identical. A .NET 10 replay of the original host loop with byte counters saw 25,904 B and 112 B respectively on its first run, zero bytes in each of two repeats. No recurring allocation was measured there.

`NpcSimulationTests.FixedRouteWithSixtyFourActors` adds a separate flat 64-square world, seed 6401, one moving observer on a 16-block route, all ten residents and ten workers, 36 Tuftbacks, and eight Veilpaws. Spawns are disabled. Forty updates warm the simulation, then 160 samples time only `Advance`. Each run processed 10,240 decisions. Actual work and handoff counters are checked against the saved products in the separate populated four-day test. The following desktop ranges precede the final local-search optimization. The P3A Editor run subsequently measured p95 of 0.3380 ms and 0.1111 ms respectively with zero managed bytes.

| Light | Light reads | Allocations before and after, 160 calls | Desktop p50 range | Desktop p95 range |
| --- | --- | --- | --- | --- |
| 15 | 33,776 | 11,720 B to 0 B | 0.1814–0.1838 ms | 0.2303–0.2633 ms |
| 2 | 1,280 | 512 B to 0 B | 0.0220–0.0275 ms | 0.0455–0.0546 ms |

Three runs used .NET 10 Release with tiered compilation disabled, measured via Stopwatch and GC.GetAllocatedBytesForCurrentThread. The change removes captured predicates on repeated activity decisions and reuses activity labels. Dynamic JIT warmup, Editor instrumentation, a physical Quest, replication, production lighting and populated terrain can all materially change timings. Keep the 0.5 ms p95 device gate open.

The profiler uses the installed [Unity Profiling Core 1.0.3 counters](https://docs.unity3d.com/Packages/com.unity.profiling.core@1.0/manual/profilercounter-guide.html). In a Development Player capture `Blockiverse.Npc.Advance`, `Publish`, `SendSnapshot`, `ReceiveSnapshot` and `Present`. Inspect the following counters under the same prefix.

- `Decisions`, `MaxDecisionDelayTicks`, `PathQueue`, `DeferredPaths`, `BlockedPaths`, `FailedPaths`, `IdleWorkerDecisions`, `CompletedBatches`, `SupplyHandoffs`. Idle counts eligible decisions spent waiting on a workstation route. A queue is sampled after each tick. Decision delay measures lateness against the scheduled decision.
- `MaxMovementMm`, `MaxPoseAgeMs`, `Corrections`, `FootContacts` and `SpeechDriftMs`. Corrections count noninitial snaps beyond six metres. Speech drift compares mixer position with the unscaled presentation clock. Gestures and mouth poses follow the mixer during playback.

Run `ResidentStrideAndContactCountFollowTravelAcrossPoseRates` with the existing hoof test. While traversing the populated route, inspect work, carrying, stairs, standing, seating, sleeping, attack warnings and a speaking actor at both detail boundaries. Movement and foot contact follow distance every frame. The existing pooled Unity rig retains its 24 and 10 Hz distant pose limits while preserving fractional cadence. Device measurements must establish any benefit from a replacement animation system.

## BV-33 — Resident asset lifetime

- The presenter uses Unity ResourceRequests for the existing imported field models, mono recordings, performance directions and timing bank. The active set is one model per visible appearance, at most one nearby opening clip and one spoken clip, warnings for visible hostile species, and six field emitters. Shared assets have one request per type and path. A worker decodes copied metadata. Binding uses the current actor, kind and active line on the main thread.
- Unity ResourceRequests have no abort operation. Retiring the final consumer detaches playback immediately, then releases the result on completion. During audio decode, [Unity's frame awaitable](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Awaitable.NextFrameAsync.html) keeps cleanup on the main thread. A new listener can reclaim the same pending request. [UnloadAsset](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Resources.UnloadAsset.html) invalidates other references, so only player-owned imports and exclusive model subassets use it. The Editor retains imported review assets and releases decoded speech.
- All 993 authored speech import settings now enable background loading with preload disabled. The source generator and checks agree. The offline workshop and resident package validator tests passed 11 cases each. These exercise validation logic. Artifact inspection still requires the built Android package.
- All 26 EditMode `NpcDialogueTests` passed in Unity 6000.7.0f1. `EveryAuthoredLineLoadsWithMonoSpeechAndFacialDirection` verified imported background decoding, all timing tracks and each waveform. `WarningsAreBoundedSpatialCuesAndStopAtTheLightBoundary` and `NewSurvivalWorldSupportsAConversationAnErrandAndALiveTrade` passed in PlayMode. The second scenario checked repeated visits to all ten residents, cancelled requests, caption ownership and zero retained resources after the requests drained.
- On Quest compare a cold settlement arrival and three repeat trips. Capture `Blockiverse.Npc.RequestAsset`, `AssetReady`, `PendingAssets` and `RetainedAssets` alongside Unity audio and graphics memory. Verify old speakers stay silent after a quick transfer and that the final pending and retained counts reach zero on exit. Editor resource counts alone cannot establish hardware memory behavior.

## BV-39 — Spatial audio

The project uses 32 real Unity voices and no selected spatializer. [AudioSource spatial blend](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AudioSource-spatialBlend.html) and [voice priority](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AudioSource-priority.html) govern positional sounds. The six field emitters also enforce priority locally so reusing a source cannot cut off a warning in favor of a less important sound. Level changes run through the existing shared mix without changing preferences or activating private capture.

The Unity 6000.7.0f1 targeted EditMode run passed all 18 cue-player, ten sound-settings and eight caption tests. All 25 targeted PlayMode checks passed, including `WarningPressureRetainsDirectionsAndPreemptsOnlyLowerPriorityVoices`, the light-boundary test, both `ConversationMixPlayModeTests` and a ten-resident visit. They covered position, gain, rolloff, cancellation and written speech when muted. None of these tests measures perceived direction.

### Post-release listening protocol

1. Run the ordinary Alpha on Quest 3 and repeat on Quest 3S when available. Record the build, headset, output route, listening level, settings and world seed. Use the same scene and settings across comparisons. Keep the microphone and private pilot inactive.
2. At a fixed observer position, ask a second tester to randomize events on the left, right, ahead, behind, one level above and one level below. Start with a nearby mono block cue or footstep and repeat while slowly turning. Log intended and heard direction before revealing the source. Compare distance near the source and beyond its rolloff radius.
3. Repeat under rain with several workers audible. Test speech and a nearby warning under source pressure. Record missed warnings, words obscured, audible cuts, directional mistakes, caption behavior, Unity real and virtual voices, audio CPU, frame timing and thermal state. Include a dark-to-lit retreat and an interrupted rest. Verify the warning reaches the player before damage.
4. Independently mute World, Music, Dialogue and Master. Vary caption size, then disable captions. Verify silent dialogue still has legible captions when enabled. Restore each fader and verify no unwanted gain changes when a warning or conversation ends.
5. If a repeatable directional or intelligibility problem remains, compare a separate Meta spatializer build under the same blind sequence. Keep it out of the release unless perception improves consistently within the frame budget. No hardware comparison or listening result is implied by the Editor run.
