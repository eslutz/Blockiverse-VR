# Alpha 55 remediation register

Baseline `24d21a70` (Alpha 55). The implementation branch is `codex/alpha55-game-stabilization`.
The audit register defines acceptance. A source change alone does not establish a passing result.

## Baseline

Unity 6000.7.0f1, URP 17.7, XRI 3.7, OpenXR 1.19, Netcode for GameObjects 3.3.
Android min API 32, target 34. Inventory includes 16 player assemblies, 22 UI documents and 46 inputs.
Historical EditMode 2,775 and PlayMode 370. The 58.19 FPS sample was collected on Alpha 53.
New baseline model replay confirmed lost persistent leaf state after paste and undo, and brick output after just one tick between clay and pigment. All 141 recipes were executable in isolation. Seeds 6401, 1, -626627309, 55 and 20261222 had no blocked recipe paths.

## Review checkpoints

One integration review follows P1, P2 and P3 checkpoints. No intermediate release.
Physical Quest verification follows the approved signed release. Record Quest 3S and multi-device checks separately. The private pilot refresh follows release verification.

| ID | Priority | Task | Acceptance | Evidence and status |
|---|---|---|---|---|
| BV-01 | P1 | Commit a whole save as one generation | Inject failure after every write, rename and cleanup on a disposable two-player world. Relaunch with exactly the prior or new inventory, chest, station, population and regions. Also cover disk full. | 9970076a, e149ab2f. The rejected region swap left tick 42 before the change. Recovery now returns tick 0. InterruptedGeneration compares every file except the timestamped manifest and checks the selected manifest separately. |
| BV-02 | P1 | Make calibration and stance share one height calculation | With tracked eyes at 0.8, 1.1, 1.7 and 2.1 m, repeat crouch, reset, stand and recenter in both modes. Require stable baseline, no floor penetration and no sudden viewpoint jump. | 09cf4f85, 60751da0. Absolute height and XRI capsule. See [tracked eye heights](testing/quest-modernization.md). Physical recenter pending. |
| BV-03 | P1 | Protect occupied voxels using the actual body | Move the simulated HMD as well as toggling crouch. Attempt placement at feet, head, capsule edges and a guest’s body, including two-cell doors and undo. Reject occupied cells and allow adjacent cells. | 2e21d52b, 183f5198, 46194354. Pure capsule intersection at host and preview. Separate geometry probe passed 7,685 checks. Multi-device check pending. |
| BV-04 | P1 | Stop raw stick motion when pose tracking is lost | Hold a stick while toggling position validity without disconnecting the device. Require zero displacement while invalid and until neutral after reacquisition, also after suspended UI and swapped sticks. | 68b92d3c, 23c77def. Tracking eligibility, neutral and release gates. Physical tracking loss pending. |
| BV-05 | P1 | Keep block state through Creative editing | Test fill, copy, paste, replace, delete, undo and redo with persistent leaves. Include a state-only conflict, decay ticks, frontier reload and save round trip. No duplication of contents. | 183f5198, 46194354. Clipboard and undo state was 0, now 1. Region conflicts and authoritative replay compare state. No inventory or actor data on clipboard. |
| BV-06 | P1 | Apply Creative permissions when a guest joins | Start a fresh guest against a Creative dedicated server. Open Blocks, place, break and undo via host approval. Deny region and host actions. Rejoin Survival and verify inventory and vitals restore. | d690b44a, 46194354. ClientBlockMutationRequests now joins Creative instead of Survival. Dedicated validation pending. |
| BV-07 | P1 | Get Ben and other distant workers to their shifts | Run all producers on those three 384-wide worlds plus randomized seeds for four days. Verify reachable shifts, material debit, product, handoffs and recovery after blocked doors, unloaded terrain and reload. Keep 64-actor CPU within budget. | 07f524a3. Ben went from zero to four shifts on both failed seeds. Control kept four shifts. [52 simulated days](testing/alpha55-residents.md). Performance in BV-32. |
| BV-08 | P1 | End conversation state when an escort starts | Test close, linger, walk away, invite, storm, simultaneous visitors and save during the transition. An eligible escort should act on its first available decision and retain the advertised duration. | eb433717. Kate and visit handoff regressions passed. [Duty tests](testing/alpha55-residents.md). |
| BV-09 | P1 | Restore growth timers at the snapshot boundary | Join and force resync one tick before regrowth. Compare cell state and timer hashes across host and guest through harvest, unload, reload and sleep. Include old-peer refusal if the payload changes. | 46194354 and protocol 11. LateJoinAndResync restored 1,199 ticks instead of zero. See [network contract](rulesets/voxel_multiplayer_networking_ruleset.md). |
| BV-10 | P1 | Align OpenXR foveation and verify the frame budget | Capture matched Quest 3 and 3S runs with baseline, off and Unity SRP. Confirm effective level with runtime metrics, stable text and both eyes after resume. At 72 Hz the frame interval is 13.89 ms. Report dropped frames, CPU, GPU and thermal behavior. | a2a003ff. Generated Unity SRP fixed foveation and display restart handling. Matched Quest runs pending. |
| BV-11 | P1 | Recover when the only selected controller disappears | Disconnect left and right in turn during gameplay and in a long list. Open settings without system interruption, scroll, switch and reconnect. No unintended action or movement on return. | 68b92d3c. Spare controller recovery routing. Physical disconnect and scrolling pending. |
| BV-12 | P1 | Keep night threats readable during group sleep | Test an occupied bed outside spawn in darkness, safe light, late join, disconnection and a mid-sleep attack. Verify the group wakes consistently and can react before damage. Compare sim hashes at dawn. | f17f0272. Group threat rejection, interruption and restored normal-time warning. See [simulation evidence](testing/alpha55-residents.md). |
| BV-13 | P2 | Keep nearby residents and pets on connected ground | Remove and restore support behind a wall with two viewers. Saturate navigation with a pet three cells away. Require continuous legal steps, no visible snap, bounded retries and eventual offscreen recovery. | ed4087f9. Deferred movement, pets, walls and observation. Three targeted regressions reproduced then passed. |
| BV-14 | P2 | Share Talk eligibility and give the card a stable exit radius | Trigger Talk from both hands around cell edges, seated and standing. Lean without moving the feet, then walk away or obstruct sight. Confirm stable card, matching dot and no extra action reach. | 9bc6dcbf, 7b822bd7. Shared feet and sight checks for Talk and commands. Reserve occupied host cells before first placement. Talk ray tests passed for both controllers. |
| BV-15 | P2 | Choose a compatible save for Continue | Try only-old, mixed, corrupt, changed catalog, valid Flat and new Survival sets. Check selection stability and file hashes. Explicitly document older layouts rewritten by Alpha 52 that cannot be distinguished reliably. | 0f104185, 950f1dfe. Older worlds remain visible. Continue skips them. Slot actions and writes reject incompatible metadata. |
| BV-16 | P2 | Display loading feedback before blocking work | Measure first feedback and longest frame with a large world, pending autosave and slow storage. Interrupt and retry. Require one active world, valid locomotion and no unobserved task failure. | 881198c0, 7c1e021a, b7be07cb, 0d3c5ba6. Coordinator handles transitions, first-write recovery and cancellation of stale listings. |
| BV-17 | P2 | Bound mesh and collider work across the whole frame | Queue rapid edits, wet terrain and a joining peer while crossing a column. Measure builds, collider cooks, worst frame and queue age. Test that nearby collision is ready before entry and distant work drains without starvation. | 293a3a40, 08b671a5, 1c5f1c41. Mesh and collider work share one budget. Retiring a column unlinks queued jobs. Renderer queue tests passed. See measured geometry transfer below. |
| BV-18 | P2 | Scale frontier maintenance with changed columns | Compare one and four stationary and moving players on clean and 100,000-edit saves. Record scans, allocation, queue age, memory and p95/p99 frame times. Check cell hashes after unload and revisit. | 38eb0aff. Cached multi-focus demand and indexed state and edits. Stationary demand fixture exercises 100 updates. |
| BV-19 | P2 | Replicate Creative clock controls with elapsed ticks | Set night, freeze, resync, late join and resume. Compare normalized time, ticking, lighting and simulation. Confirm Survival sleep remains correct and clients cannot edit host time. | 90180fe9. Clock controls and elapsed ticks use protocol 11. An ahead-of-host guest resynchronizes when frozen. |
| BV-20 | P2 | Validate mode and terrain as a pair on every entry path | Run every supported mode/preset combination through client and dedicated configuration. Require identical verdicts, actionable diagnostics and unchanged files on rejection. | 2c13d85b. WorldPresetIds.Supports governs preset and mode pairs. Legacy defaults preserved. |
| BV-21 | P2 | Release streamed columns on an idle dedicated server | Join, travel well outside the core, disconnect everyone during generation and wait. Verify resident columns and memory settle to the idle target. Rejoin and compare edits and routines. | 38eb0aff. After five seconds without observers up to two columns retire per pump. Test verifies returned edits. |
| BV-22 | P2 | Make multi-ingredient kiln intent explicit | Repeat all ingredient orders with fuel first and last, delayed packets, another observer and a full output slot. A selected tile batch must never consume clay as brick or charge twice. | f09a6d03, 91fc50ed. Explicit recipe choice uses the host station visit. Audit delays of 0, 1 and 10 ticks now produce painted tile. LAN station test passed. |
| BV-23 | P2 | Make wrist readiness agree with Craft and stations | Pin instant and timed recipes, step out of range, fill the pack, return and collect the output. Verify text, list order and auto-clear after authoritative success in both solo and LAN. | b74e529e, 30dec483, dc735745. RecipeReadiness and context on four surfaces. All immediate and timed recipe tests and five 384-wide seeds passed. |
| BV-24 | P2 | Route delayed feedback to the initiating hand | Issue right then left edits, click UI and reorder replies, rejections and timeouts. Verify one correctly scaled impulse per eligible event and none after suspend or disconnect. | 21f9ab9e, c1ad3631. Pending feedback retains initiating hand and generation. Deferred feedback PlayMode passed. Physical vibration pending. |
| BV-25 | P2 | Unify new-world, active-world and fallback textures | Load Enhanced with Grove preferred, create from an installed pack, remove it, reload, restore it and rejoin LAN. Verify selected name, rendered atlas and saved token at each step. | 950f1dfe, 30dec483. Shared catalog distinguishes device default, requested world selection and effective atlas. World and pack restoration covered. |
| BV-26 | P2 | Bind the wrist to the XR origin instead of hierarchy names | Rename both hierarchy children without changing references. Open the wrist from both sides, stick shortcut and after recenter. A malformed rig must fail the validation test. | 2dcfdd93. XR Origin bindings. Typed viewer test passed. Physical wrist alignment pending. |
| BV-27 | P2 | Remove synchronous localization waits from gameplay | Open menus and trigger the first subtitle with cold caches and change locale while visible. Check no runtime WaitForCompletion, missing-key leakage or stale subtitle. Profile the first visible frame. | 30dec483. GameTextTable preloads Unity Localization. Cold and missing-key cases pass. |
| BV-28 | P2 | Separate held-item visibility from asset ownership | Alternate menu and tracking loss 30 times with a tool and portable light. Verify no reload per toggle, hidden lights off, no incorrect hand attachment and all handles released on world exit. | 8b2e8236, 6aa365e4. Pickup and equipment PlayMode tests passed with the corrected release condition. |
| BV-29 | P2 | Run actual Unity behavioral tests in automation | Prove an intentionally failing assertion fails the check and an empty assembly fails discovery. Require the exact tested commit, platform, toolchain and counts. Preserve lightweight checks for ordinary PRs. | 680c1a03. Run scripts/unity/run-local-validation.sh. Receipt requires complete discovery, named probes and verified package. Hosted checks stay deterministic. |
| BV-30 | P2 | Split authority and command processing along tested boundaries | Compare trusted fixtures across offline, host, dedicated and guest flows, including reordered or duplicate replies. Require unchanged outcomes, server authority, save round trips and allocation budget. Avoid refactoring unrelated working paths. | 91fc50ed. Typed decoder, shared inventory rules, command authorization and replay guards. New serialization and rules tests passed. |
| BV-31 | P2 | Prove the shared pointer contract on the shipped headset | Use either hand and simultaneous pointers on title, world, water, wrist, Pack, long lists, Nell and confirmation. Check both eyes, sunlight and night, seated and standing, menu closure while held, tracking loss and keyboard return. One press must never activate two targets. | aaae01ff, 5d04db54. Both controllers use resolved contacts. Forward contacts and all three Nell ray rechecks passed. Traces omit displayed text. See [device checks](testing/quest-modernization.md). |
| BV-32 | P2 | Measure movement quality and responsiveness in a populated town | Compare Quest 3 and 3S solo, host and guest with work, rain, pursuit, stairs, chairs and Talk. Target project p95 extra host CPU at or below 0.5 ms and sustained 72 Hz. Verify no foot snaps, frozen nearby speakers or divergent outcomes. | 842260dc, 3ff88ee7. Unity 64-actor timings and sampling caveats in [resident evidence](testing/alpha55-residents.md). Hardware pending. |
| BV-33 | P2 | Bound first-use resident asset work | Measure first and repeated greeting, swap residents before completion and visit all ten. Require correct speaker, subtitle and mouth timing, no audio from retired actors and stable memory after returning to title. | b9a2b1be, e6ff05db. Bounded resident leases, background imports and speaker-bound completion. Dialogue tests validated 993 recordings. Ten-resident PlayMode test passed. Repeat visits and memory on Quest pending. |
| BV-34 | P3 | Virtualize save rows and retire unused list controls | Exercise 0, 1 and 200 saves while changing locale, renaming, deleting, scrolling and holding both triggers. No operation may be redirected to another slot. Measure live row count. | 6461ba1c. UI Toolkit ListView uses slot identity. 0/1/200 and two-pointer recycled-row tests passed in P3A. |
| BV-35 | P3 | Replace reflective dominant-hand lookup with a typed adapter | Run release IL2CPP on left, right and unknown preferences. Test offline and unavailable platform states, existing preferences and clearing only a disposable profile. | 91fe1118. Typed OVRInput adapter with manual preference and unavailable fallback. Editor cases passed. Verify first-run detection on release IL2CPP. |
| BV-36 | P3 | Remove ambiguity in generated input actions | Regenerate from bootstrap twice and compare assets. Run both stick assignments and controller reconnects. Each retained action needs a runtime consumer, explicit platform role or documented reservation. | 44c7905a. Generated input catalog reduced from 46 to 34 actions. Two consecutive focused Unity generations produced byte-identical hashes across all 72 assets, sidecars, prefab and scenes. Serialized XRI checks passed. |
| BV-37 | P3 | Make C# and Unity diagnostics repeatable | Run against Editor and Android symbols. Verify a deliberately broken fixture is caught, runtime callbacks stay intact and no generated or embedded third-party code changes. Record accepted suppressions with reasons. | 3f2a24ec, c12da0af. Scoped formatting and diagnostic checks. Project warning baseline is zero. Gate checks fresh editor and Android logs. |
| BV-38 | P3 | Reconcile shipping documentation and unused mode seams | Cross-check against generated Boot and the signed APK. Do not expose mixed-mode authority accidentally, resurrect the removed trial or add hidden controls purely to consume methods. | bf2199b8, fb12cddc. Removed voluntary mode APIs. Players adopt authoritative world capabilities. See the updated rulesets and build guidance. |
| BV-39 | P3 | Verify spatial audio and warning intelligibility | Compare left/right, front/back and above/below cues while turning, speaking and working in rain. Verify warnings survive source pressure and independent volume controls, captions and mute behavior work. | d42285be. Unity 3D AudioSource rolloff, priorities and caption checks. Compare threatening sounds during conversation and rain on the signed build. Physical directionality remains open. |

## Save recovery and network compatibility

WorldSaveService captures an independent snapshot before handing data to the disk writer.
Its per-process slot lock spans recovery, publication, reads and slot management.
The stage and prior generation remain inside the slot on the same volume. The ready
journal is flushed with per-file SHA-256 values. Recovery backs out every uncommitted
component using fixed names. Publication moves the manifest last, then the journal
becomes committed. Cleanup can be retried. The fault tests simulate process interruption
and I/O exceptions, not power loss in a device filesystem. The schema stays at 1.
Older Survival layouts require a new world. Protocol 11 peers must upgrade together.

## Integrated validation log

The P1 filtered run passed 362 EditMode and 35 PlayMode tests. The expanded input run exposed a teleport rearm regression. The corrected case passed alongside hosted station choice and late join. The next 160-case EditMode batch passed. These filtered batches overlap and should never be added together.

### Performance evidence

A reconstructed .NET 10 Release benchmark ran 64 actors for 40 warm-up and 160 sampled updates, three times at each light level. With tiered compilation disabled, host p95 was 0.2303–0.2633 ms at light 15 and 0.0455–0.0546 ms at light 2. The sample window went from 11,720 and 512 allocated bytes respectively to zero. These desktop model numbers exclude rendering, presentation and the Quest runtime.

### Player paths to verify

| Start | Action | Expected result |
|---|---|---|
| Title | Continue, Load, New World or LAN | Most recent compatible slot, protected older slots, supported presets and local texture choices |
| Survival | Wrist, Pack, Guide, Craft, station | Shared readiness, explicit ambiguous batches and completion after closing |
| Creative | Wrist, Blocks, Tools | Authorized placement, one edit history and restricted host controls |
| Either mode | Spare controller, Settings, switch | Interaction resumes after release, without involuntary movement |
| Settlement | Talk, visit, escort, work, sleep | Both controllers, retained visits and real-time attack warning |
| Host or guest | Late join, reload, resync, disconnect | Protocol 11 timing, state and server-side validation |
| Dedicated | Last player leaves, then rejoins | Bounded frontier unloading and restored edits |

### P2 measurement and decision

[Unity Performance Testing](https://docs.unity3d.com/Packages/com.unity.test-framework.performance@3.2/manual/measure-method.html) measured geometry transfer on the Windows editor with 4 warm-ups and 16 samples. Median was 0.0113 ms using pooled lists and 0.0212 ms for writable MeshData and an immediately completed job, even with native inputs prepared ahead of time. Both produced the same geometry and bounds. Retain pooled lists for the synchronous transfer. The comparison excludes shading, collision and parallel work across chunks. It cannot predict the Quest frame budget.

The development package checker passed its 12 positive and negative tests. A previous development APK verified the extractor against the project layout. Candidate verification requires its own fresh APK and receipt.

The populated Editor workload includes active behavior. It recorded p95 of 0.833 ms in daylight and 0.320 ms in darkness before additional profiling. The daylight result exceeds the 0.5 ms target. Do not substitute the model benchmark for this workload.

After reusing navigation and lighting data for a single decision, the populated day/night test measured 0.492/0.248 ms p95 and zero managed allocation events in P3A. This was one Editor run, close to the daylight budget. The [test description](testing/alpha55-residents.md) distinguishes this workload from the fixed route. See [world publication](adr/0014-world-publication.md) for persistence and network trade-offs.

Alpha 52 could rewrite older layout identifiers. A slot that has already lost its old identifier cannot always be recognized from its manifest. Start fresh when its original layout is uncertain and keep the old folder intact.

## P3 review checkpoint

The first P3 filters passed 100 EditMode cases and 2 PlayMode cases. The next passed 119 and 25. The second batch included both XRI input consumers and six-direction audio pressure. These filters precede the full integrated gate. No public or private package is released by these tests.

## Integration review

Review caught a suspend during landing that could save the title pose and an interrupted first save that left an empty slot. The follow-up 119-case EditMode run passed the lifecycle, empty-slot, malformed-slot and compiler checks. Never reuse an unrecognized nonempty world directory.

The first Linux build passed scene assembly and network configuration checks. Three Meta setup warnings related to XR loaders on the headless Linux target. The fourth warning came from the package sample cache looking for an optional Samples folder. No XR provider is needed on the dedicated server. Check Android independently.

The disposable offline server saved and restarted on the same volume. The separate Boot loopback client rejected a wrong password, joined twice, approached Nell, restored the correct private journal on both visits, returned to the live menu after an administrative disconnect and recovered focus. It left an empty roster. The container used a Linux build that preceded the final review corrections. This does not replace simultaneous physical players.

Station review exposed a disagreement when a guest closed a running kiln. Craft, Guide and wrist now read the same status. A read-only process observation confers no right to transfer items. The 93-case follow-up EditMode batch passed. Delayed panel feedback uses the submitting hand and expires on input generation changes. Suspension disarms both hands even when one hand is absent at resume.

## Release review

Run the licensed gate from the tested commit. The receipt records found assemblies and test counts, compiler diagnostics, package verification and hashes. Run the Linux server build separately and check server component inclusion and Netcode parity. Avoid merging when the discovered suites, command-line results, package checks or pinned project inputs disagree.

After approval and one signed upload, confirm the released commit, signer, artifact hash, installed ordinary package and preserved data. Check physical tracking, comfort, reach and visibility with both hands on the same Quest. Sample CPU, GPU, missed frames, thermals and memory separately, including matched fixed foveation on and off. Record untested Quest 3S and additional-player cases separately. Keep the private application, credentials, consent and conversation records outside this change.
