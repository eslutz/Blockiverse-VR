# Paired Quest 3 walkthrough

Use **Blockiverse VR** from the Alpha channel on the connected Quest. For the separate development app only, add `-SideBySide` to Start. The walk remembers which app to inspect. Keep the PC awake and accept USB debugging on the headset. Use the [legacy pilot setup](private-voice-pilot.md) only for its separate development app. For a terrain and population retest, create a fresh **Survival** world at the default size with seed **6401**. Give it a new name to keep the last test world.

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

**Frame** checks the active package before and after capture. It saves a numbered still in the session folder under **TestResults/Unity/PairedWalk**. **Sync** checks the pilot filename and ignores all screenshots present at Start or previously imported. It leaves the originals on the Quest. **Note** attaches text to the latest frame by default. **Arms** displays recent development checks for the elbow test. **Stop** ends a cast requested for this walk and keeps the local notes and frames. These commands do not record microphone input, submit a voice request or change the live allowance.

Open **index.html** in the walk folder to see the numbered screenshots with their notes. Select a frame to see it at full size. Refresh the page after adding more observations. The gallery works offline and reads only the images beside it.

## Retest the seven reports

| Stop | Wearer | Operator |
| --- | --- | --- |
| 01 · Pasture | Watch an adult and a young Tuftback graze. Walk behind them, then crouch and view from the side. | Look for visible ground through the wool. Check planted hooves, turns and spatial footsteps. Turn World down and back up. |
| 02 · Shore | Walk along the graded edge, watch a fixed post against the water, then swim under the surface. | Check for a dry trench below sea level. Watch the waterline for several seconds from both sides. |
| 03 · Arms | With both controllers tracked, start with hands at rest. Reach forward, bend both elbows toward the chest, turn palms and repeat for 15 seconds. | Compare the mirror with the intended motion. Check Arms before and after. The flags report available joints, an observed bend and reach assistance. A bent flag alone cannot establish a comfortable pose. |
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
   tips and resume. Check Teleport, Walk, run, jump, crouch, neutral buoyancy,
   bank exit and Creative flight. Cancel an armed tool. Undo and redo a block.
   Repeat with swapped sticks. Watch for accidental movement after scrolling.
7. Open Menu during a save and check completion from Settings. Resume after
   headset removal and controller loss. Compare solo pause with a live guest.
   Measure steady FPS, frame times and memory at spawn and on the same route.
   Stop the wearable test if uncomfortable. Keep missed checks marked open.

Record the world name, the nearest landmark and what changed just before any defect. Link the frame number to the expected behavior and the observed behavior. Use the same spot and action on the next build.
