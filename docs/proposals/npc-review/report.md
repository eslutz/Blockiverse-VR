# NPC systems review: Blockiverse VR

Path shorthand: `Npc/`, `Networking/`, `Gameplay/`, `UI/`, `WorldRuntime/` and `Persistence/` are under `Assets/Blockiverse/Scripts/`. `Tests/` is `Assets/Blockiverse/Tests/`. This is a read-only review: nothing was run or profiled. Every cost below comes from reading the code. The only measured numbers are the ones already recorded in `docs/testing/living-settlements.md`.

## 1. Overview

The NPC system is built in four layers:

1. **Simulation.** An engine-free, host-only simulation in `Blockiverse.Npc` (`noEngineReferences: true`). `NpcSimulation` is a partial class split across 19 files. It advances every 4 world ticks (5 Hz) and is capped at 64 actors and 8 hostiles. It uses a 14-search budget per step with fixed node budgets, and drops distant actors to a 40-59 tick decision cadence.
2. **Networking.** `MultiplayerSurvivalSync` runs the simulation on the host (solo, LAN host or dedicated server). Each guest receives a private full-state datagram per step, covering actors within 48 blocks plus their own journal. Requests and replies are reliable, and every reward and damage decision is made on the host.
3. **Presentation.** One `NpcWorldPresenter` drives pooled `NpcRig` objects with procedural posing: 23 joints, analytic IK, three mesh LODs and pose-rate LOD.
4. **UI.** The `NpcJournalController` UI Toolkit screen, plus a private voice pilot that is compiled out of release builds.

Overall health is good. Determinism, the authority split, save validation and allocation discipline are all sound, and none of the review areas called for a rewrite.

The real problems are at the seams between systems, and they fall into four groups:
- **Clock and timing edges:** sleep fast-forward, offline players, and timers on actor fields that are reused for different purposes.
- **Behaviour gaps players will see:** jobs finish instantly, stalled residents stand in place, storm shelter is inconsistent, and perception sits behind idle timers.
- **Presentation pops:** a LOD swap shows the bind pose, and root motion is throttled along with the pose.
- **Missing tests:** soak runs, reaction coverage, and the wire format.

Nothing in the NPC path has been profiled on a Quest. The 0.5 ms target in `docs/testing/living-settlements.md:35` is unverified. The desktop editor figure is about 1 ms p95 on a deliberate worst-case fixture (`:213`).

## 2. What is working well (keep)

- **Engine-free, deterministic core.** All randomness goes through `DeterministicHash` with distinct salts, and the simulation advances only on `WorldTimeClock` ticks (`Npc/NpcSimulation.cs:180-184`, `NpcEncounters.cs:11`). Do not add UnityEngine, NavMesh or per-NPC MonoBehaviours.
- **Clean separation between simulation and presentation.** The only crossing point is the readonly `NpcView` (`Npc/NpcState.cs:280-322`). The presenter is a single manager with pooled rigs.
- **Bounded cost by construction.** Fixed caps, a search budget, time-sliced route and meeting searches, a per-step light cache, and preallocated navigation buffers. No allocation per tick was found in the core.
- **Validation is re-run against the live world** before every step, furniture claim and workshop action. Search never mutates the world. Doors and the kiln change only through the host's `TrySubmitMutation` (`Networking/MultiplayerSurvivalSync.Population.cs:335-344`).
- **Careful save boundaries.** `NpcActor.Copy` strips transient state (`NpcState.cs:181-202`), `NpcSave.IsValid` is thorough, and claims are revalidated on load (`NpcSimulation.cs:86-98`).
- **Transactional inventory.** Trades, quests and workshops stage on a copy (`NpcSocial.cs:54-67`, `NpcQuests.cs:344-364`), and workshops use the real recipe book.
- **Hardened network receive path.** Full-state samples repair themselves after packet loss, guest journals are private, and requests are rate-limited.
- **Procedural posing instead of Animator.** Pose rate drops with LOD, and lip-sync is driven by the audio cursor.
- **Strong content and test sweeps.** `LivingWorldReviewTests` dialogue-to-recording sweep, step-legality assertions in `CommuteTests` and `ResidentWorkdayTests`, and hostile light tests parameterised over every species.
- **Deliberate choices that look like bugs but are not:**
  - The 42 vs 48 block radii are intentional.
  - Lazy path revalidation (instead of invalidating on `BlockChanged`) is intentional.
  - Text-hash clip keys are intentional; captions cannot drift from recordings.
  - `book = null` on a failed memory-vault write is a tested privacy guarantee.

## 3. Ranked improvements

Items are numbered by value against effort across the whole report. Effort: S = hours to a day, M = a few days, L = larger.

### Behaviour (routines, reactions, jobs)

**1. Sleeping players get hit with no warning.**
- **Evidence:** During sleep the clock advances 96 ticks per frame (`Networking/MultiplayerSurvivalSync.Rest.cs:17,249`), but `RefreshPopulation` calls `Advance` only once per frame (`MultiplayerSurvivalSync.Population.cs:145-162`). Every encounter timer is shorter than that stride: warning 16-24 ticks, recovery 32, safe period 24 (`Npc/NpcEncounters.cs:323,451-456,520,554`). So a hostile telegraphs on one step and lands the hit on the next. Nothing wakes or exempts the sleeper (`Rest.cs:149-178`, `NpcEncounters.cs:402-406`), and the spawner runs on every sleep frame.
- **Scope:** Only sleepers outside a settlement, in light 4 or lower, and in line of sight.
- **Change:** Add an `Asleep` flag to `NpcPlayer`. When a hostile targets a sleeper, wake them (set `restDirty`) before the telegraph. Refuse to claim a bed while a visible hostile is within about 18 blocks. Skip `SpawnHostile` for sleepers. Do not sub-step `Advance` 24 times per frame. Add an EditMode test that steps at 96-tick strides.
- **Effort:** M. **Buys:** removes an unfair, unexplained death.

**4. Social deadlines run out for players who are offline.**
- **Evidence:** The day rolls over before the zero-player early return (`Npc/NpcSimulation.cs:188-203`). `NewDay` then advances every stored profile (`NpcWildlife.cs:31-40`), so an expired promise becomes `PromiseBroken` (-24 trust and a grievance, `NpcRelationships.cs:123-127,152`). The dedicated server keeps its clock running with nobody connected (`Server/BlockiverseDedicatedServerBootstrap.cs:300-301`). Half-tamed animals also reset after 3 days (`NpcWildlife.cs:18`).
- **Change:** In `NewDay`, for profiles not in the current observation list, push `promiseDue` and the owner's `fedDay` forward by one. Skipping `AdvanceDay` alone does not work, because `Apply` evaluates it lazily (`NpcRelationships.cs:139`). Test: three empty dawns, then an interaction, then assert no broken promise.
- **Effort:** S. **Buys:** co-op and server players are no longer punished for being away.

**9. A named resident whose station is missing or occupied stands guard mid-street for the whole work window.**
- **Evidence:** `PauseJob` always returns true for named residents (`Npc/NpcWorkshopShift.cs:82-102`). The check runs before the approach, so the pause happens wherever they stand (`:142-151`), and the cooldown branch also guards in place (`:132-139`). Workers fall back to their rounds instead. Triggers include a player leaving any item in the station (`Networking/MultiplayerSurvivalSync.Population.cs:78-84`). The current behaviour is tested at `Tests/EditMode/Npc/ResidentWorkdayTests.cs:133-136`.
- **Change (cheapest):** Plan the approach first, by moving the checks at `:142-151` after the `Commute`, so the resident waits beside the station where it reads clearly.
- **Change (fuller):** A worker-style fallback with a remembered blocker. This must not re-fire `DutyChanged` every 160 ticks, which would break the "exactly one event" asserts.
- **Effort:** S-M. **Buys:** no more apparently stuck NPCs. Keep player-slot priority.

**10. Storms cancel workshop work for everyone, but only Owen and Tess react.**
- **Evidence:** Workshops refuse work in a storm (`Npc/NpcWorkshopShift.cs:122`). Named residents then fall into the destination switch, where only Owen and Tess read `Storm` (`NpcPeople.cs:89-129`). The trace still labels them `weather_shelter` (`:148`). Workers go to bed cells (`NpcWorkday.cs:56-66`). `Storm` also covers HeavyRain (`MultiplayerSurvivalSync.Population.cs:160-161`). The test checks only the label (`ResidentWorkdayTests.cs:178-180`).
- **Change:** Add a storm branch that sends every resident except Kate to `a.Home`. Keep the label only on that branch, and assert a roofed cell in the test. Decide the rain handoff separately: the `!Wet` skip at `NpcWorkday.cs:70` also drops that day's `DeliverSupplies`.
- **Effort:** S. **Buys:** consistent shelter behaviour that players can read.

**11. Every non-kiln job finishes on the first call.**
- **Evidence:** `ticks` is used only in Clara's branch (`Npc/NpcWorkshop.cs:211-242`). Every other trade does `Completed++` immediately, and the work pose is held for 48 ticks (`NpcWorkshopShift.cs:224`). That is about 5 s of visible work per resident per day. Worker rounds all default to `Watch` (`NpcWorkday.cs:38,86-121`).
- **Change:** Add a per-trade `WorkTicks` accumulated from the `elapsed` value that is already computed. Consume ingredients only when the job completes, or reserve them the way the kiln does. Relax `NpcWorkshopState.Valid` (`NpcWorkshop.cs:45`) to allow non-kiln `progress`, which stays within schema v1. Fit both batches before the shift cut-offs (`NpcWorkshopShift.cs:122-128`). Use `NpcAction.Work` only for hands-on rounds, and check that `Cue.Work` is rate-limited.
- **Effort:** M. **Buys:** workshops visibly staffed during the day.

**8. Ground animals only perceive threats when their idle timer expires.**
- **Evidence:** `Tend` returns while `now < nextMove` (`Npc/NpcWildlife.cs:53`), before the follow, predator, noise and forage checks. Grazing sets that timer to 58-120 ticks (`:213`, also `:76,120`), while noise lives 40 ticks (`NpcSimulation.cs:177`). A single block break near a grazing Tuftback, Chimehorn or Sailbill is missed about half the time, and a Follow order can be ignored for up to 6 s (`:268-269`). The flee `Move` at `:89` ignores failure.
- **Change:** Add a non-serialized `idleUntil` for graze, dig, rest and cower. Keep the `nextMove` gate (it is the step duration and must not be cleared mid-step). Run perception, then gate on `idleUntil`. Follow clears `idleUntil`. A failed flee becomes `Watch`. Add tests that start mid-graze.
- **Effort:** M. **Buys:** wildlife that reacts.

**12. A following pet has no catch-up or give-up path.**
- **Evidence:** The follow branch ignores the result of `Move` (`Npc/NpcWildlife.cs:54-61`). No animal code reads `stuck`. Beyond 42 blocks the pet decides only every 40-60 ticks (`NpcSimulation.cs:253-257`), so it can never catch up.
- **Change:** Exempt following tamed pets from the far throttle, the same way travelling residents are. When stuck past a threshold or beyond a leash distance, `Relocate` near the owner at a cell that passes `UnseenSpawn`, or back off. No test covers follow today (the only one, `NpcSimulationTests.cs:330`, asserts a rejection).
- **Effort:** M. **Buys:** pets that keep up.

**24. Kate holds the Talk pose for up to 20 s after an escort.**
- **Evidence:** `restUntil` means several different things (`Npc/NpcState.cs:156`). An escort ends with `restUntil = now+400` (`NpcPeople.cs:236-242`). Talk keeps the maximum of the two (`NpcQuests.cs:304-306`), and `Routine` returns at `NpcPeople.cs:78`. The same reuse lets Talk-then-Invite bypass the rest cooldown across a day rollover (`NpcQuests.cs:285`).
- **Change:** Add a non-serialized `talkUntil`, used at `NpcQuests.cs:306`, `NpcPeople.cs:78`, `NpcVisits.cs:99,219`, and reset in `Copy`. Simplify `:285` to `restUntil > now`. Add a test.
- **Effort:** S. **Buys:** a correct pose and removes a cooldown bypass.

**25. At light level exactly 5, hostiles freeze until the player leaves.**
- **Evidence:** The level-5 branch returns unconditionally, and only a fleeing creature may step (`Npc/NpcEncounters.cs:149-176`). Strike still allows hits (`:560`). It is reachable when light changes under a stationary creature (`NpcSimulation.cs:438-442`). This matches ruleset line 218 as written, but the hold is unbounded.
- **Change:** Either allow any paused creature to step into an adjacent dark cell, or bound the hold with `DarkRecovery` and then fall through to the existing escape path. Amend ruleset line 218 to match.
- **Effort:** S. **Buys:** removes a statue exploit.

**26. Relocating an NPC from an impassable cell can pass through walls or ceilings.**
- **Evidence:** `Relocate(a, a.Feet, 3)` runs for walkers regardless of whether a player is near (`Npc/NpcSimulation.cs:269`), and similarly for hostiles (`:241`). `FindFloor` checks the column and then rings with no step check (`NpcNavigation.cs:130-145`). The bad case is a block placed in the head cell: the NPC goes onto a 2-high pillar it cannot leave, or through a ceiling.
- **Change:** When a player is near, keep the plausible same-column results (step up one, or fall), then try `Step` neighbours using the 2-hop pattern of `FindRattlerFloor` (`:106-128`), then fall back. Add tests.
- **Effort:** S. **Buys:** no teleports in view.

**39. Visits and conversation pre-empt the threat check.**
- **Evidence:** `Routine` returns for listen, talk and visit (`Npc/NpcPeople.cs:71-79`) before the threat scan (`:131-141`). Exposed venues are the cellar, landing and dock (`NpcVisits.cs:113,122,126`). Hostiles never target residents, so the issue is cosmetic.
- **Change:** Extract `Threatened(a)` and call it inside `VisitRoutine` behind its `nextMove` gate. Set Warn without cancelling the visit.
- **Effort:** S.

**36. Mara's and Ben's favourite deeds cannot be earned in release builds.**
- **Evidence:** Tease and Confidence (`Npc/NpcRelationships.cs:55,61`) are produced only by `NpcSpokenTreatment` (`:37-39`), whose only caller is in the private pilot (`MultiplayerSurvivalSync.Population.cs:260-283`).
- **Change:** Make menu Confide apply `Deed.Confidence` (`NpcSocial.cs:126`). Retarget Mara's favourite, or document it as pilot-only. Add a static test that each resident's favourite is reachable.
- **Effort:** S.

**38. An exclusivity breach shares the daily bit used by expired supply promises.**
- **Evidence:** The result of `Apply(Deed.PromiseBroken)` is ignored (`Npc/NpcCourtship.cs:243-248`). The dawn expiry sets the same bit (`NpcRelationships.cs:123-127`), so on that day the breach costs nothing. The penalty for disclosing is equal to being caught, which is specified behaviour (ruleset line 130, `VisitTests.cs:185-187`), so leave that.
- **Change:** Add a `BreakAgreement(day)` method that applies the deltas directly, plus a test for the same-day overlap.
- **Effort:** S.

**44. The Talk rotation drops lines.**
- **Evidence:** Once the quest is done, turn 0 is always the post-quest line, so the whole fallback switch is unreachable (`Npc/NpcPeople.cs:287-300,329-348`). Kate's flirt lines replace all three turns (`:280-286`). The Initiative line recurs (`:277-279`).
- **Change:** Use a 4-turn cycle. Interleave Kate's flirt lines. Throttle Initiative with a new per-day field; do not reuse `lastAdvance`.
- **Effort:** S.

**47. Refusals hide the real cause.**
- **Evidence:** Kate's Invite returns one line for four different causes (`Npc/NpcQuests.cs:285-287`), and "Invite Kate" is always shown (`UI/ToolkitScreens/Screens/NpcJournalController.cs:647-650`). A Hostile resident still accepts quest hand-ins with a warm Thanks (`NpcQuests.cs:234-246`).
- **Change:** Use `TooSoon` for standing, add an "already out" line, and decide the hostile hand-in rule in the ruleset.
- **Effort:** S.

**64. Promise followed by Deliver works in a single conversation** (`Npc/NpcSocial.cs:107-116`). This is asserted as the intended daily fast path (`LivingWorldReviewTests.cs:280-295`). It is a design call. The cheaper fix is in the UI: hide Apologize and Explain when there is nothing to repair (`NpcJournalController.Relationships.cs:73-75`).

### Performance on Quest

**20. Measure first, then cache light.**
- **Evidence:** No ProfilerMarker exists in the NPC path. The whole near population decides, and snapshots are built, on one frame every 200 ms (`Npc/NpcSimulation.cs:14,182-184`; `Population.cs:162-175`). The light cache is cleared every step (`NpcSimulation.cs:186`). Each miss runs weather and ambient, sky exposure, and an emitter query (`WorldRuntime/CreativeWorldManager.Npcs.cs:20-44`), with an early exit in open daylight (`:33`). The main consumers are hostiles, animals and gardens, plus one view probe per actor (`Population.cs:178-184`). The load test stubs light out (`Tests/EditMode/Npc/PopulationLoadTests.cs:18-31`).
- **Change:**
  1. Add ProfilerMarkers around `Advance` and around the snapshot loop, then capture a night settlement with hostiles on a Quest 3S.
  2. If light shows up, memoise the ambient term per tick and altitude inside `LightAt`.
  3. Move `GrowBeds` and the spawn pass, both multiples of the period, onto the tick after `Advance`.
  4. Stagger actors across the period only as a last resort: it affects snapshot cadence and hostile timing.
- **Effort:** M. **Buys:** a real number to compare against the 0.5 ms target.

**7. Root motion is throttled together with the pose.**
- **Evidence:** `Animate` is gated to 24 Hz at LOD1 and 10 Hz at LOD2 (`Gameplay/NpcWorldPresenter.cs:108-111`). The root lerp is inside it (`Gameplay/NpcRig.cs:166-217`), so bodies 8-42 m away step at 24 or 10 Hz in a 72-90 Hz headset. The contact shadow steps with them.
- **Change:** Split `Animate` into `Move`, run every frame (lerp, stride, `StepContact`, root yaw), and `PoseBody`, kept throttled. Move the footfall check out of the gate. Pass the true elapsed time to the throttled part. Check the kinematic body cost.
- **Effort:** S. **Buys:** removes judder at the distances where villagers are usually watched.

**3. A LOD swap shows the bind pose and has no hysteresis.**
- **Evidence:** `SetModel` resets the joints (`Gameplay/NpcRig.cs:76-81`), but `nextPose` is not cleared (`NpcWorldPresenter.cs:173-184`). The rig shows bind pose for up to 1/10 s on a 2→1 swap and up to 1/24 s on a 1→0 swap. The 8 m and 20 m thresholds are hard (`:162`).
- **Change:** Set `actor.nextPose = 0` next to `actor.lod = lod`; this is one line and follows the same idiom as `Speech.cs:251`. Add hysteresis to the 8 m and 20 m tiers.
- **Effort:** S. **Buys:** removes a visible pop on every tier crossing.

**21. Search slots are handed out unfairly.**
- **Evidence:** Hostiles run first, are exempt from the cap, but still count toward it (`Npc/NpcSimulation.cs:422-423`). Residents are served last (`:249`). A refused resident idles 20-31 ticks (`NpcPeople.cs:180`). The case that matters is a named resident fleeing in Warn, since most other walks use `Commute`.
- **Change:** Keep the total cap of 14. On refusal, set `nextMove = now + Period` and return early without the long idle. Let Warn residents bypass the cap, or rotate the start index. Count only real `walk.Next` calls. Add a progress test.
- **Effort:** S.

**30. The A* heap has no tie-break.**
- **Evidence:** Heap comparisons use priority only (`Npc/NpcNavigation.cs:283,302-303`), and the Manhattan estimate is exact on flat ground, so open diagonals spread sideways. The cost is bounded, so the effect is route latency rather than CPU.
- **Change:** Write a test counting road ticks for a long open diagonal. If it over-expands, prefer larger `cost` on ties.
- **Effort:** S.

**32. The load test logs allocations and timing but asserts neither.**
- **Evidence:** `Tests/EditMode/Npc/PopulationLoadTests.cs:103-112`. The fixture is a flat world with empty sites, so commutes, workshops and `TakeBreak` are never exercised under load.
- **Change:** Read the logged allocation count and assert zero or a ceiling. Optionally add a node-expansion counter. Add a settlement-world case. Record a Quest IL2CPP number next to `living-settlements.md:35`.
- **Effort:** S.

**Profile-gated items.** Do these only if item 20 shows they matter:
- **54.** Skip `PoseBody` for invisible rigs (`NpcWorldPresenter.cs:105-132`). Skinning of culled rigs is already skipped, so this saves only the C# pose math.
- **55.** Per-light-level shared materials instead of `MaterialPropertyBlock` (`Gameplay/NpcRig.cs:102-109`). The SRP Batcher gain is cheaper per-draw setup only; draw count does not change.
- **56.** Async-load field models on first sight, and defer speech playback until the clip has loaded in the background (`Gameplay/NpcRigArt.cs:33`, `NpcWorldPresenter.Speech.cs:118-121`). The speech change requires updating `NpcDialogueTests.cs:97-100`.
- **57.** Re-claim the previous seat or bed before scanning all rest places (`Npc/NpcFurniture.cs:85-104`). Keep the 16-tick wake-up.
- **58.** Run the host-local garden view at 1 Hz (`Population.cs:170`). Do not make it event-driven, because the view also depends on world blocks.

### Architecture and maintainability

**16. The daily schedule is duplicated as float literals, and it has already drifted.**
- **Evidence:**
  - The Lamptender night window is in `Npc/NpcWorkday.cs:51`, `NpcFurniture.cs:69` and `NpcWorkshopShift.cs:124`.
  - The midday handoff is in `NpcWorkday.cs:70` and `NpcWorkshopShift.cs:127`.
  - Owen's window is in `NpcPeople.cs:27,118` and `NpcWorkshopShift.cs:126`; Ben's in `NpcPeople.cs:28,127` and `NpcWorkshopShift.cs:125`.
  - Drift today: `DailySite` says Landing for Tess and Dock/Landing for Ben during rest hours, while `Routine` sends them to the village or market (`NpcPeople.cs:28-29` vs `:122,126`).
- **Change:** Add named static predicates next to `RestHours` (`LamptenderNight`, `DeliveryWindow`, `OwenMarket`, `BenLanding`, `MealHours`, `Rests(kind, phase)`). Use them everywhere, including `DailySite`. Add a phase sweep asserting `DailySite` agrees with `Routine`, which fails today. Keep the stateless re-derivation from phase; do not build a large schedule table.
- **Effort:** S-M.

**29. Duty reasons are strings that also act as control state.**
- **Evidence:** `Npc/NpcWorkshopShift.cs:90,93,176,179,183`. Interleaved duties (conversation, meal) overwrite `job.Duty` and drop `check_lights` and `entrance_blocked`.
- **Change:** Add `const string` reasons (the `DutyChanged` signature stays). Give the entrance-check and alternate-route state their own bool fields. Have `Work()` return a result enum so a full output is not reported as `supplies_missing` (`:216`).
- **Effort:** S.

**27. The 42-block "near" radius is an unnamed literal in six places.**
- **Evidence:** `Npc/NpcSimulation.cs:212,253`, `NpcPeople.cs:156`, `NpcWorkday.cs:152`, `NpcHabitats.cs:28` (which uses `>=`), and `Gameplay/NpcWorldPresenter.cs:161`. There is zero margin against the presenter cull, and the catch-up `Relocate` radius of 3 can land an actor about 4 blocks inside it (`NpcPeople.cs:157`). `NpcVisits` (48 blocks, radius 3) is already correctly margined.
- **Change:** Add `NpcCatalog` constants: a view/cull radius, and an unseen radius around 48 used for the near and catch-up checks. Make the presenter reference them, and assert their ordering in a test.
- **Effort:** S.

**33. The Unity Behavior duty graph is a two-leaf selector equal to `Rest() || Work()`.** This is an owner decision.
- **Evidence:** `Networking/NpcDutyGraph.cs:46-68` versus `Npc/NpcDutyRequest.cs:30`. The real cost is the dependency: it transitively brings back App UI (`Packages/packages-lock.json:74-86`), which needed Android-permission and server exclusions (`docs/testing/living-settlements.md:159,165`), and it relies on a reflection builder on internal types (`Editor/ResidentDutyBuilder.cs:24-40`). The ruleset records it as chosen design (lines 54, 267).
- **Change now:** Log once when `CreateForHost` returns null (`Population.cs:65`).
- **Owner decision:** Either remove it (manifest change, ruleset and roadmap edits, re-validate the APK and server build), or give it real selection logic.
- **Effort:** S now; S-M to remove.

**34. The NavMesh walk-hint trial ships in every build.**
- **Evidence:** `Networking/SettlementWalkHints.cs:59-197` is compiled into the server and release builds but is reachable only in debug builds (`:25`). By construction it can only skip a short A* (`Npc/NpcWalkHints.cs:20-30`).
- **Change:** Run the Quest comparison the ruleset calls for, then remove it (with owner approval for the manifest change) or move it to a dev-only assembly behind a public hook. A partial class cannot span assemblies. At minimum, wrap the whole class in `#if UNITY_EDITOR || !UNITY_SERVER`.
- **Effort:** S.

**61. Per-hostile combat parameters live in `kind` switches.**
- **Evidence:** `Npc/NpcEncounters.cs:440-468,395-400`, and the guardian pair repeated at `:252,270,294,406`.
- **Change:** Add a separate `HostileProfile` table with required fields and a fail-fast static constructor. Do not widen the `NpcDefinition` struct used in inner loops. Pin the values with a test; do not assert "non-default", because 2 / 16 / ReedFiber are legitimate values.
- **Effort:** M.

**51. NPC anchor cells are 47 raw site offsets with no test, and two fallback rest cells sit on fixtures.**
- **Evidence:** Netmender `M(9,10)` is the Joinery build table, and Mason `Y(-2,-2)` is the Quarry table (`Npc/NpcWorkday.cs:62-63`; `WorldGen/SettlementFurnishings.cs:62`). Floor-plan variants cannot move job fixtures (`WorldGen/SettlementBuilding.cs:110-144`).
- **Change:** Add an EditMode test that every `Assignment` and destination cell is walkable and not a fixture. Fix the two cells. Derive "beside fixture X" cells from `Post.Locate`.
- **Effort:** S.

**60. The journal re-implements host rules to decide which buttons exist** (`UI/ToolkitScreens/Screens/NpcJournalController.cs:633-650`, `Relationships.cs:44-134`). The host still validates everything and returns in-character refusals.
- **Change:** Add a small engine-free `NpcMenu` helper over profile-derivable predicates, returning label IDs, with a test that each offered request is not refused for a profile reason. Localisation also needs keys in the core's lines, so treat it as a separate item.
- **Effort:** M.

**62/63. Host hooks and static queries.**
- **Change:** Declare all optional host hooks together in one partial with their null behaviour documented. Keep them optional, since the tests rely on that. Move the eight state-free statics used by the UI (`DailySite`, `Marker`, `Destination`, `Offer`, `InnBundle`, `Supply`, ...) into small static classes.
- **Effort:** S.

**Low-priority tidy-ups:**
- **45.** Make the quest wildcard arms explicit and throw on unknown values (`Npc/NpcQuests.cs:25,45,361`). Extract the Lanterns and Windows predicates (`:132-136` vs `:340-343`). Add a test over every `NpcQuest` value.
- **46.** Name the constants that prose restates (`PromiseDays`, `ExpeditionTicks`, `ForgeBricks`). The promise window is duplicated at `NpcSocial.cs:110` and `NpcRelationships.cs:102`. Pin them to the voiced number words in a test.
- **50.** Stop destroying workshop tool assets on pool return (`Gameplay/NpcRig.Workshop.cs:82`).
- **49.** Bound the animation phase offset (`Gameplay/NpcRig.cs:220`, `NpcWorldPresenter.Speech.cs:234`), for example `(id % 97) * 1.73f`. Large ids quantise the pose time in long-lived worlds.
- **48.** Resolve the field model before activating the actor, and log and skip on failure (`Gameplay/NpcWorldPresenter.cs:163-181`). The PlayMode test already covers the asset matrix.
- **70.** Rename `NpcTrades`/`Trade` to jobs, since "trade" also means barter.
- **71.** Move the `Speak` literals (`Npc/NpcPeople.cs:281-348`) and the triple-duplicated "Only if all three of us are ready." (`NpcCourtship.cs:187,202,285`) into `NpcLines`, byte-identical, because clips are keyed by the text hash.
- **72.** Move presentation radii into shared constants, reused by `NpcSoundscape` (`NpcWorldPresenter.cs:110,113,161-162,187`; `NpcSoundscape.cs:150,201`).

### Multiplayer and persistence

**2. Placing a block onto an NPC deletes swimmers and fliers and teleports residents.**
- **Evidence:** Placement checks only player overlap (`Networking/MultiplayerSurvivalSync.cs:1862-1931,2749-2793`), whereas door closing checks actors (`MultiplayerSurvivalSync.Doors.cs:40-47`). The simulation then removes the actor with no loot (`Npc/NpcSimulation.cs:240-246,258-265`) or relocates it (`:269`). Placing into water is allowed, so fish cells are valid targets.
- **Change:** Add a public `ActorOccupies(BlockPosition)` that iterates actors (feet, interaction cell, and head cell for people). Use it for both doors and placement, including the furniture partner cell. Keep the fallback for non-player edits.
- **Effort:** S. **Buys:** closes an exploit and a visible glitch.

**6. The resident attention hold exists only in the private pilot.**
- **Evidence:** `KeepResidentListening` sits under `#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)` (`UI/ToolkitScreens/Screens/NpcJournalController.Private.cs:492-504`; `Networking/MultiplayerSurvivalSync.Population.cs:260-283`). Release builds get a single 3 s hold from Talk (`Npc/NpcQuests.cs:306`). After that the resident turns away and may walk off, and the card closes at a hard 3.5 m (`NpcJournalController.cs:317-321,442`).
- **Change:** Do not add an extra RPC; `Npc/NpcPeople.cs:39-40` forbids it. On Talk, record the talking player on the actor (transient). In `Routine`, hold Talk while that player stays within reach with a clear line, up to a cap, releasing on a threat or storm. This also works for guests. Add close hysteresis to the card, and an EditMode test.
- **Effort:** M. **Buys:** release builds behave like the editor.

**17. The 128-profile cap never evicts and fails silently.**
- **Evidence:** `Npc/NpcSimulation.cs:147-155`, with no removal anywhere. The save also caps at 128 (`NpcState.cs:227`). A profile-less player gets no snapshot (`Networking/MultiplayerSurvivalSync.NpcWire.cs:56-57`) and "Wait for the world to be ready." (`Npc/NpcQuests.cs:148`). Guest GUID keys (`Population.cs:126`) come only from duplicate-identity LAN instances (`MultiplayerSurvivalSync.cs:3681-3692`). The realistic route to the cap is 128 distinct identities on a long-lived dedicated server.
- **Change:** Add an engine-free `Forget(key)` that clears actor owner and target, owned pets, `plantedBy` and noise entries. Dropping records in `Save()` without this would make `IsValid` reject the save (`NpcState.cs:244,260`). Use it for guest keys on disconnect and for least-valuable eviction at the cap. Log the refusal on the host. Add a test with a 129th key and a pet-owning record.
- **Effort:** M.

**23. A guest's NPCs freeze silently.**
- **Evidence:** Every rejection in `ReceiveNpcSnapshot` is a bare return (`Networking/MultiplayerSurvivalSync.NpcWire.cs:108-197`), and visible actors never expire on the client (`Population.cs:142`). When `TryObserve` fails, for example on a stale remote pose (`BlockiverseNetworkAvatarRig.cs:567`), the host sends nothing. The reply writer is a fixed 640 bytes with no clamp, against a 300-character read limit (`NpcWire.cs:242-255`).
- **Change:** On observation failure, send a header-only sample with zero actors. Log the first rejection with its stage. Share a 300-character constant between writer and reader, and clamp and null-guard on the host.
- **Effort:** S.

**22. The NPC wire codec is hand-mirrored and has one networked test.**
- **Evidence:** Sizes are hand-maintained (`NpcWire.cs:16-18`) and are currently correct (1,175 bytes at 64 actors). Social bits use separate literals for pack and unpack (`:83-84` vs `:157-168`). The only networked test is `Tests/PlayMode/Networking/MultiplayerSessionPlayModeTests.Npc.cs:19`, which is a broad multi-phase test. Nothing checks the 64-actor size or rejection branches, and nothing ties host emission to the value validators (for example `action > (int)NpcAction.Sleep`, `:195`).
- **Change:**
  1. Add a pure `NpcView.ValidWire(...)` next to `ValidWorkFlags`, plus an EditMode test that every view the simulation emits passes it.
  2. Add a size assertion against the transport limit, mirroring the chunk snapshot test.
  3. Optionally extract a static `NpcWireCodec`, like `SurvivalSyncWireCodec`.
- **Effort:** M.

**28. Population saves are keyed by enum ordinals with no catalog fingerprint, and failures say nothing.**
- **Evidence:** Kinds and actions are serialised as integers (`Npc/NpcState.cs:140-141`), and bitmasks are ordinal (`:98-102`). The manifest records only active/empty (`Persistence/WorldSaveService.cs:605`). A catalog edit is usually rejected as "corrupt" without a reason (`:762-763`), and a failed save throws with no reason (`:539-540`), blocking the whole world save. Note that the block hash only warns (`:731-738`), so there is no existing fail-fast precedent.
- **Change:** Add a population catalog hash to the manifest with an explicit "catalog changed; create a new world" failure. Add `TryValidate(out string reason)` (keep `IsValid` as a wrapper) and include the reason in both messages. Keep save failing closed; do not write a stale population.
- **Effort:** S.

**35. After leaving a Survival world, the title screen builds and ticks a hidden population.**
- **Evidence:** `GameMode` stays Survival after unload (`UI/BlockiverseWorldSessionController.cs:259-294`), and `RefreshPopulation` does not check `InTitleWorld` (`Population.cs:134-143`). This contradicts ruleset line 7.
- **Change:** Treat `InTitleWorld` as non-Survival in that gate and set `population = null`.
- **Effort:** S.

**Deferred:**
- **59.** Move the journal into a reliable message sent on `ProfileChanged`, if bandwidth is ever measured as a problem (`NpcWire.cs:63-103`). Do not add an adaptive 1 Hz actor rate.
- **31.** Keep the first 256 steps of an over-long route instead of reporting it blocked (`Npc/NpcNavigation.Routes.cs:46-51`). Keep node-cap exhaustion as the unreachable signal (`ResidentWorkdayTests.cs:153-163`).
- **5.** Fix the commuter planner. `trip.avoid` is never cleared on a failed search, so a blocked chokepoint re-floods about 4096 nodes every retry and holds the single planner about half the time (`Npc/NpcNavigation.Routes.cs:21,65,81,87,135-143`). Clear `avoid` on failure, wait a few decisions before discarding a blocked step, and keep the route across hint steps. Effort S, high value; it is listed here only because it affects shared state.

### Content pipeline

**37. A spoken line's only identity is its English text.** That text is the wire payload, the caption and the clip key.
- **Evidence:** `Npc/NpcState.cs:324-339`; `Gameplay/NpcWorldPresenter.Speech.cs:52-58,106-108`. Spoken and system text share one field through a newline convention (`NpcQuests.cs:254-373`, `NpcSocial.cs:62`, `NpcVisits.cs:101`). Typo drift is already caught by `LivingWorldReviewTests.cs:185-202`.
- **Change now:** Assert line length within the shared 300 limit in the sweep. Split `NpcResult` into `Spoken` and `Detail` fields; no re-recording is needed.
- **Defer:** Stable line IDs until a second locale is scheduled (ADR 0011). At that point keep the hash filenames as asset keys.
- **Effort:** S-M.

**69.** Rumor replies print a raw canonical site ID and `BlockPosition.ToString()` (`Npc/NpcQuests.cs:254,192`), and can name the market Mara is standing in. Use display names with distance and compass direction, and skip settlements.

**Dialogue authoring friction** (`scripts/npc_dialogue/author.py:127-137,181-209`) is covered by `test_author.py:183-214`. Folding item 71 in removes the PAIR prefix rule and the `_ =>` "Ben" rule.

### Tests

**18. Specified reactions with no tests:**
- Kate's escort interrupt: 4-block squared range, hp floor of 1, 100-tick cooldown, and the unequipped early-out (`Npc/NpcPeople.cs:244-261`).
- Trip expiry (`:236-243`).
- Settlement and spawn sanctuary in `Vulnerable` (`NpcEncounters.cs:404`). The fixtures use empty `WorldSites`.
- Reedcaller call propagation (`:286-300`).
- Resident flee (`NpcPeople.cs:131-141`).
- Siftfoot Dig (`NpcWildlife.cs:116-122`).

Add focused EditMode tests in that order. Parameterise the existing sit test for the .414 meal window. **Effort:** M.

**19. Multi-day soak.** No test runs residents, players and spawning across days; all fixtures pin `nextSpawn` far in the future (`NpcSimulationTests.cs:71` and others).
- **Change:** Run 3-5 days on a real seed with spawning on, plus one empty-player day and a mid-run save/restore. After each step assert `IsValid`, unique cells, passable cells, and one day increment per dawn. Check runtime under `--filter` before adding it to the full gate.
- **Effort:** M.

**53.** Run one workshop scenario under both the graph and the fallback runner, and assert the graph has two children in `ResidentDutyTests` SetUp (`Tests/EditMode/Npc/ResidentDutyTests.cs:29-31,105-125`). **Effort:** S.

**52.** Fix the ruleset worker counts (`docs/rulesets/voxel_living_settlements_ruleset.md:14-17`) to one per trade, matching `:119` and `NpcSimulation.cs:338-349`. Fix the test filter list in `docs/testing/living-settlements.md:42`: `NpcRigMemoryTests` is PlayMode-only, and `PopulationLoadTests`, `NpcKnowledgeTests` and `ResidentWorkdayTests` are missing. A namespace filter will not work because the tests share flat namespaces. The hair table is consistent with the code; leave it.

**73.** Add a U-shaped-wall test proving `stuck` rises at a local minimum. The ping-pong worry is not supported by the code, so test before changing anything.

**Wildlife spawning** (`Npc/NpcHabitats.cs:21-246`) has no asserting test. Add tests for the unseen hemisphere, the caps, and weather and kind selection. Despawn is already covered (`NpcSettlementTests.cs:134-180`).

### Remaining UI items

- **14. Four different "close enough" rules.**
  - **Evidence:** The UI uses 3.5 m to `Feet` (`NpcJournalController.cs:442-447`); the ray uses `InteractionCell` (`VR/BlockiverseCreativeInputBridge.Npc.cs:22-61`); the host uses `NpcQuests.cs:201-203`, duplicated in `NpcSpokenTreatment.cs:15-23`; the local speech gates use two different endpoints (`Speech.cs:36-40`, `Stories.cs:82-86`). A ray selection at about 3.4-3.9 m opens the card and closes it on the next frame.
  - **Change:** Add one `NpcReach.Within` helper for the host and the speech gates. Add a named `PresenceRadius` that measures to `InteractionCell`. Skip `StartMeeting` when `Nearby` does not match the focus.
  - **Effort:** M.
- **15. Direction hints freeze.** Head-relative text is computed only on redraw (`NpcJournalController.cs:455-473`), and the panel follows the head (`UiToolkitMenuHost.cs:355`).
  - **Change:** Extract a pure `Direction()` with tests. Update only the affected label on a quantised change of yaw, cell or sample. Do not trigger a full `Draw()`.
  - **Effort:** S.
- **13. The speaker skips `Animate`.** The root lerp, grips and the Sit/Sleep override are frozen for the whole line (`NpcWorldPresenter.cs:108`; `Speech.cs:223-243`; `NpcRig.Conversation.cs:96-100`). This is reachable in release because requests keep seated residents seated (`NpcQuests.cs:214`).
  - **Change:** When unpaused, run `Animate` and then overlay `Converse`. Use the view's Sit or Sleep action and skip the root turn for those. Keep the paused path.
  - **Effort:** M.
- **42.** Defer `Draw()` while a UI press is held, using `IsUiPressHeld` (`NpcJournalController.cs:322`). Move the question-identity side effect out of `DrawQuestions` (`Stories.cs:46-50`). **Effort:** S.
- **43.** Replace the reply sentinel string with a flag and a 3 s unscaled timeout. Add a `SendGear(slot)` so inventory slots never pass through the actor-ID parameter (`NpcJournalController.cs:382-390,783-786`). **Effort:** S.
- **67. Pilot-only items.**
  - Avoid creating a second copy of the reply as a string, and decode off the main thread (`NpcJournalController.Private.cs:705,788`).
  - Warm `NpcMemoryBook.Local` earlier.
  - Add a non-destructive "Try again" that re-reads the vault before "Forget all" (`UI/NpcMemoryBook.cs:144,260`; `Memories.cs:79-84`). Keep the fail-closed `book = null`.

### Lower-value items

- **40.** The global wildlife cap of 12 starves multiplayer players. Exclude pasture and fed animals from the global count, and scale the cap by player count (`Npc/NpcHabitats.cs:23-36`). Keep the local caps.
- **41.** Pre-reject distant site samples before nav queries in `SpawnHostile` (`NpcEncounters.cs:29-62`). Grid-bucket sites only if large worlds feel empty.
- **68.** Make `TowardMeeting` report three states (covered, growing, exhausted), and pre-allocate its buffers (`Npc/NpcNavigation.Meeting.cs`).
- **65.** Residents ignore mining near them. Cheap step: turn and Watch toward unexpired noise, before the `nextMove` gate (`NpcPeople.cs:81`). A Trespass deed is a ruleset decision.
- **66.** Closing doors at night is a ruleset change (line 43 says doors start open). Optional.

## 4. Suggested order of work

1. **Quick wins (S, mostly one-line or local):** 3 (`nextPose = 0`), 2 (placement occupancy), 4 (offline deadlines), 5 (clear `avoid`), 7 (root motion every frame), 24 (`talkUntil`), 23 (empty sample and reply clamp), 35 (title-world gate), 10 (storm shelter), 25 (light-5 hold), 21 (search refusal retry), 28 (validation reasons and catalog hash), 29 (duty constants), 27 (radius constants), 33 (null-graph log), 15, 42, 43.
2. **Measurement and safety net:** 20 (ProfilerMarkers and a Quest capture), 32 (allocation assert), 18 (reaction tests), 19 (soak), 22 (wire validator and size test), 51 (anchor-cell test, fixing the two bad cells), 52 (docs). Record the Quest number against the 0.5 ms target before taking on any profile-gated item (54-58).
3. **Player-visible behaviour:** 1 (sleep and hostiles), 6 (release attention hold), 9 (stalled residents), 11 (job durations), 8 (wildlife perception), 12 (pet follow), 13 (speaker animation), 14 (one reach rule), 16 (schedule predicates and `DailySite` drift), 17 (profile eviction), 26 (connected relocate), 36, 38, 39, 44, 47.
4. **Structure and owner decisions:** 33/34 (Behavior graph and NavMesh trial: keep or remove), 37 (split spoken and detail text; line IDs when localisation is scheduled), 60, 61, 62/63, 45/46, plus the remaining low-priority items.

## 5. Considered and rejected

- **NavMesh for NPC pathing.** The world is mineable and edits are frequent, so a baked mesh goes stale. The existing trial can only shortcut a flat single step the voxel A* already handles. Worth it only if the Quest measurement shows a clear frame-time win, and even then only as an optional hint adapter.
- **An Animator per NPC.** 30+ species share one 23-joint procedural skeleton with pose-rate LOD. Animator update cost and clip memory would be worse on Quest. Worth revisiting only for hand-authored hero animations on a few named residents.
- **A DOTS/ECS or Jobs/Burst rewrite.** The population is capped at 64 and decisions read the live managed `VoxelWorld`, and every search is already bounded. Worth it only if profiling shows NPC posing or search as a material share of the frame after the cheap fixes. The first candidate would then be pose math in a Burst job over a `TransformAccessArray`, not the simulation.
- **A behaviour tree package, GOAP or utility AI.** Schedules are authored and the population is small. An ordered early-return ladder plus named schedule predicates is clearer, deterministic and headless-safe. The existing Unity Behavior graph already shows the cost of a package for a two-leaf selector.
- **A full typed schedule state machine or per-kind schedule table replacing `Routine`.** It cannot express the turn, weather and per-actor conditions, and carries high regression risk. Named predicates give the shared truth at far lower cost.
- **ID-based dialogue on the wire right now.** The text-hash key deliberately guarantees caption and audio match, it is test-guarded, and only English ships. Defer until a second locale is scheduled.
- **A required `INpcHost` interface in place of the optional hooks.** The null defaults are intentional and the tests depend on them. Group and document the hooks instead.
- **An adaptive snapshot rate or a client-side NPC simulation.** This would break the host-authority and self-repair properties to save under a few KB/s per guest.
