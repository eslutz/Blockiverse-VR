# Paired Quest 3 walkthrough

Use **Blockiverse VR** from the Alpha channel for the guided review. Start defaults to Alpha. Add `-Review` for the isolated public-code build or `-SideBySide` for the [legacy voice pilot](private-voice-pilot.md). The walk remembers the exact app and process. Stop and restart the walk if the app restarts. Keep the PC awake and accept USB debugging on the headset. For a terrain and population retest, create a fresh **Survival** world with seed **6401**. Give it a new name to keep the last test world.

## Isolated technical review

Build in Git Bash with `bash scripts/unity/build-development-apk.sh Builds/Android/BlockiverseVR-review.apk --review`. The ordinary development APK shares the Alpha ID, so keep that artifact off an enrolled headset. The review command builds without installing or launching. It uses development signing and checks the packaged recordings, resources, public permissions and absence of private dialogue code. Compare the signer fingerprint in the build log and the APK digest against the intended build before installation.

Check `hzdb --version` and `hzdb device list`, one intended USB headset and available storage. Record the installed Alpha and private pilot identities and hashes before and after review. Install only **Blockiverse Review** (`dev.ericslutz.blockiversevr.review`). Stop on an identity or signing mismatch. Keep all existing applications and data intact. Report the actual avatar provider and reserve any account-dependent check that needs the signed Alpha for release.

~~~powershell
.\scripts\unity\quest-walkthrough.ps1 Status -Review
.\scripts\unity\quest-walkthrough.ps1 Start -Review
.\scripts\unity\quest-walkthrough.ps1 Timing
.\scripts\unity\quest-walkthrough.ps1 Stop
~~~

Timing shows the latest development performance samples from the selected PID. Use a fresh app session to isolate a route. Keep [hardware measurements](performance/README.md) separate from this rolling log. Review disables casting. The offline command `.\scripts\unity\test-quest-walkthrough.ps1` checks target selection and process changes using simulated responses.

### Unattended renderer and terrain measurements

Keep the headset off the wearer throughout the synthetic route. Launch from a stopped **Blockiverse Review** process. The review build alone includes this driver. It requires a fresh one-use file in that app's private storage and an explicit launch argument. The script leaves a running app alone. The route requires a focused, running XR display and a tracked headset. Normal runs require the sensor to report no wearer throughout. Discard interrupted runs, including loss of focus or tracking, suspension, and unexpected presence changes.

If Horizon OS withholds tracking while unworn, record the interruption and stop. A separate, explicitly approved [stationary desk capture](../../scripts/diagnostics/README.md) can use the launcher's timed developer proximity setting. Keep tracking and boundary checks enabled. Stop if the device moves.
Runs with a presence override are a distinct measurement cohort. Do not mix them with normal sensor
runs in matched comparisons. Select the authorized USB serial explicitly when using adb.

~~~powershell
.\scripts\unity\quest-review-route.ps1 Start
.\scripts\unity\quest-review-route.ps1 Read
~~~

Read after the app initializes, then again after about nine minutes plus world loading. For a USB bridge already owned by Android platform tools, pass the installed executable with `-AdbPath` and the chosen `-Serial` on both commands. The fallback requires exactly one authorized device and explicitly selects USB. It leaves the ADB server and its settings alone. Read only accepts the current run's ID, seed and package. Partial and completed JSON receipts go under `TestResults/Unity/ReviewRoute`. Check the build GUID against the installed review build. The script never casts, takes pictures or opens Alpha or pilot storage.

Each run uses the New World flow with a fresh Survival slot and seed 6401. Measure 60 seconds each at spawn and Wickkeeper Camp, then 60 seconds uphill, 15 seconds at rest and 60 seconds back. The original headset track was not recorded. The synthetic uphill endpoint uses the same deterministic search for a higher dry route with water to the left. Compare the actual coordinates in both receipts. Measure the 15-second approach from Reedwater to the bank and the first and repeat crossings to the [documented meadow](streamed-worlds-alpha.md) and back. Each crossing takes 60 seconds. Finish with 15 seconds at rest. Compare actual column loads and releases for each traversal before calling it cold or cached.

Compare headset model, resolution, refresh rate, foveation, weather, starting phase and view distance. Each leg reports frame intervals, CPU and GPU timings, GC bytes, Unity memory, XR drops, consecutive misses above the 72 Hz budget and terrain queues. A zero sample count or a status of −1 indicates unavailable data. Use separate device metrics for process memory, temperature, clock throttling and compositor behavior. This synthetic path moves the XR origin directly. It cannot establish collision, player control, eye comfort or the terrain a wearer actually saw.

Run the same route separately with `Start -ProfileStages` to record Unity profiler markers. A stage sample is the inclusive CPU duration for a frame in which that marker ran. Keep worker generation separate from main-thread work and avoid summing nested markers. A missing marker or counter has zero samples and is unavailable. Compare three or more matched pairs with `python scripts/unity/compare-quest-review-routes.py --baseline a1.json a2.json a3.json --candidate b1.json b2.json b3.json`. Keep unprofiled and profiled results separate.

To find what a slow view spends its time on, use the probe and the other [diagnostic tools](../../scripts/diagnostics/README.md).
The probe holds a fixed view and removes one part of the picture at a time, so it is never a release measurement.

### Seat exit regression

In Survival, approach a bench beside a table at an angle. Entry should face the table once and leave free head movement. Use A to stand. Repeat with the movement stick, including a sustained push. Both must return the standing body to open adjacent ground with no dip, jump, forced turn or continued movement before neutral. Repeat with each height setting after crouching. With every side blocked, stay seated and show a reason. Clear one side and retry. Test a removed seat, delayed guest acknowledgement and two players competing for the same floor cell. The host reserves the floor and clearance until the guest confirms the move or reports failure. Since protocol 12 the rest state carries a destination and serial for the offer or a blocked result. Death and disconnect release outstanding reservations.

## Historical walking route for seed 6401

Use the [streamed-world route](streamed-worlds-alpha.md) on current builds.
The map below predates Alpha 52. Its Small setting and coordinates apply only
to the December 16 review.

The [interactive test map](../../TestResults/Unity/QuestReview-20261216/After/Map.html) is a local review artifact. The coordinates below work without it. They use X and Z in a new **Small** Survival world. The letters show the walking order. The numbers below refer to the original reports.

| Stop | X, Z | Landmark |
| --- | --- | --- |
| A | 96, 96 | Spawn meadow. Check the arms and unobstructed view. Look for grazing animals before leaving dry land. |
| B | 92, 98 | Resin knot four blocks toward lower X and two toward higher Z. |
| C | 86, 72 | Follow the strip of land to Wickkeeper Camp. Try the face-to-face controls near Nell. |
| D | 78, 72 | Enter the water beside the camp, then look back at its edge. |
| E | 82, 62 | From underwater, look toward the shore at Z 67. Check for a dry trench. |
| F | 111, 72 | Return to camp and take the long footbridge. Watch the sky partway across. |
| G | 130, 72 | Approach the nearest window at the bend in the bridge. |
| H | 138, 78 | Mossroot village center. Follow workers and test collision. |
| I | 159, 39 | Take the trail to lower Z, then turn toward higher X at Z 39 to reach Glassway. Compare the market with Mossroot. |

## Physical checks for rest and held items

- At A, note which avatar provider draws the arms. Compare relaxed, extended,
  bent and thumb-near-lip poses on both sides, standing and seated. Compare
  the grip and virtual wrist from the same angle. Elbows are estimated. Desktop
  solver fixtures cannot establish a correct fit on the wearer.
- At B, inspect a single held resin knot, a block, a light and a tool. Rotate
  each hand. A food hint belongs beside the held item. Bring food near the
  mouth once and hold it there. Expect one serving, with no second use before
  withdrawal. Repeat with a menu open, where no serving should be consumed.
- At C, compare the daytime prompt with a clear bed at night. Watch the
  bedside transition, number sleeping and wake cue. Verify one dawn advance
  and a collision-free exit with head orientation preserved. Keep hostile
  checks in the separate walkthrough.

## Interface review after the walkthrough

Run the EditMode recipe, inventory and crate fixtures, then the PlayMode
FieldJournal and NpcVisitCardRayClick fixtures. Inspect the recorded
`[PanelBounds]` samples and the `layout` records under `TestResults/Unity/Input/*.jsonl`
for both themes, each Settings scale and each phase
from rest through release. Check thumb bounds and both ends of the Journal
and Craft scroll range, then repeat with the turn stick. Confirm the saved tab
position survives navigation while closing Pack starts a fresh visit.
Use the largest scale for expanded New World, a long mode name and the keyboard.

Use an uncoached layout review for the Craft empty state and a saved crate
holding two Stout Poles and two Resin Knots. The reviewer should identify
the selected belt slot, source, destination and stack size before moving the
poles. Reopen the crate and confirm only the two knots remain. Keep further
recipe permutations in automation.

## Share a view

Run these commands from the repository root in PowerShell. The wearer should be in the game before the operator begins. Use only one connected development headset.

~~~powershell
.\scripts\unity\quest-walkthrough.ps1 Status
.\scripts\unity\quest-walkthrough.ps1 Start -Cast
~~~

**Cast shows the headset display on this PC.** The mirror may show system menus or notifications. Stop before leaving the game. Omit **-Cast** to work entirely from individual frames. If the PC cannot start its casting client, the frame commands work independently.

The human operator watches the mirror. A chat assistant can examine frames sampled during an active chat. It does not hear the wearer through this tool. Use chat or a companion at the PC to call out **mark** and briefly hold the view steady. For a transient issue, take a Quest screenshot immediately. If you are wearing the headset alone, take one screenshot per issue. The PC operator can run **Sync** before stopping to import just the new screenshots from the selected game in capture order. Add notes in chat, by dictation to chat, or using the commands below.

~~~powershell
.\scripts\unity\quest-walkthrough.ps1 Sync
.\scripts\unity\quest-walkthrough.ps1 Frame -Note "Grazing beside the tree"
.\scripts\unity\quest-walkthrough.ps1 Note -Number 1 -Note "Look above the collar at full bend"
.\scripts\unity\quest-walkthrough.ps1 Arms
.\scripts\unity\quest-walkthrough.ps1 Stop
~~~

**Frame** checks the active package and PID before and after capture. It saves a numbered still in the session folder under **TestResults/Unity/PairedWalk**. **Sync** checks the selected package filename and ignores all screenshots present at Start or previously imported. It leaves the originals on the Quest. **Note** attaches text to the latest frame by default. **Arms** displays recent development checks for the elbow test. **Stop** ends a cast requested for this walk and keeps the local notes and frames. These commands do not record microphone input, submit a voice request or change the live allowance.

Open **index.html** in the walk folder to see the numbered screenshots with their notes. Select a frame to see it at full size. Refresh the page after adding more observations. The gallery works offline and reads only the images beside it.

## Retest the seven reports

| Stop | Wearer | Operator |
| --- | --- | --- |
| 01 · Pasture | Watch an adult and a young Tuftback graze. Walk behind them, then crouch and view from the side. | Look for visible ground through the wool. Check planted hooves, turns and spatial footsteps. Turn World down and back up. |
| 02 · Shore | Walk along the graded edge, watch a fixed post against the water, then swim under the surface. | Check for a dry trench below sea level. Watch the waterline for several seconds from both sides. |
| 03 · Arms | With both controllers tracked, start with hands at rest. Reach forward, bend both elbows toward the chest, turn palms and repeat for 15 seconds. | Compare the mirror with the intended motion. Check Arms before and after. Record the active provider and height mode. Compare full reach, hands down and thumb near lips while seated and standing. Flags report SDK joints, an observed bend and persistent wrist separation from the tracked grip. A proxy has no measured elbows. A bent flag alone cannot establish a comfortable pose. |
| 04 · Glass | Walk past a window from straight on and at a slant. | Check that scenery remains visible behind the pane and its rim. |
| 05 · Village | Visit the work areas, follow two villagers and return at another time of day. Walk toward a villager, then a large animal. | Count local workers separately from named residents. Check different looks, errands, handoffs, spacing and collision. Check both the normal Survival view and the optional pointer. |
| 06 · Finds and sky | Inspect a resin knot, stones and the shore. Watch birds while standing still and then turn and walk. | Look for shaped resources, birds appearing in open view, hard turns or wing beats without gliding. |
| 07 · Visit | Point either Trigger at Nell. Try Talk, Chat, Your past, Tell me more and Back. | Check local speech and captions with no microphone request. Leave during a reply. Verify no quest or relationship change. |

## Interaction checks after Alpha 53

Use the exact signed candidate once released. Record the version, headset,
controller mode, seed, route, scale, refresh rate and comfort. A desktop check
cannot establish seated reach, sunlight contrast or frame time on a headset.
Keep recordings and microphone input off unless separately authorized.

1. Start fresh Survival at seed 6401. Check the view at rest. The Belt, vitals,
   clock and recipe pin should be absent until the wrist opens. Look at each
   raised wrist in turn. Check the status band and select an outer slot with
   the opposite controller. Click the turn stick and repeat with one hand.
   Test Light and Dark at 85%, 100% and 135%, seated and standing.
2. Follow each ray from terrain to a drop, the wrist, Pack, Craft and back.
   Check a single dot on the actual hit, no dot on empty sky, readable contrast
   against light and dark surfaces, and no interception by passive information.
   Verify Grip never selects a control. Crossing a panel with a held trigger
   must never perform an action behind it. Try both hands at once.
3. Check both Triggers on Nell, each visible option, Back, a confirmation,
   Cancel and Leave. Have a resident cross the ray. The cursor and click must
   agree. Look away briefly, then for a full second. Walk away during a choice.
   Reopen the visit and check that leaving did not end a relationship.
4. Try both Grips on a drop, timed mining, hold to tunnel, press to cancel
   and physical strikes. Confirm the item moves to the acting hand. Pass near
   a drop with an empty hand and with a tool. Automatic pickup keeps the hand.
   Drop an item and check it stays down until you leave and return.
5. Pin a recipe from Guide and check the wrist. Equip from Pack, place and
   open a crate, transfer a stack, craft by hand and at a bench. Change a
   selection with one hand while the other holds a press. Check item counts.
6. Try each controller alone. Reach Menu and Settings through the wrist, reset
   tips and resume. Check Teleport, Walk, run, jump, crouch, gentle descent,
   bank exit and Creative flight. Cancel an armed tool. Undo and redo a block.
   Repeat with swapped sticks. Watch for accidental movement after scrolling.
7. Open Menu during a save and check completion from Settings. Resume after
   headset removal and controller loss. Compare solo pause with a live guest.
   Measure steady FPS, frame times and memory at spawn and on the same route.
   Stop the wearable test if uncomfortable. Keep missed checks marked open.

Record the world name, the nearest landmark and what changed just before any defect. Link the frame number to the expected behavior and the observed behavior. Use the same spot and action on the next build.
