# Blockiverse architecture plan — Addendum J

**Quest single-player gameplay and world recovery** · Revised January 1, 2027

Start here for the next playable milestone. This addendum applies Sections 1, 4, 6 and 7 of the *Blockiverse architecture plan* to a person playing alone on Quest 3 or Quest 3S. Addendum E sets the development order. G covers interaction, H covers performance and I covers device and account access. The examples below describe intended behavior and ways to check it.

## The decision

**Make a complete solo session the reference for every other way to play.** A player should be able to start a world, learn by doing, make meaningful progress, put the headset down and come back confident that their work is still there.

Run the world locally. The player can start without opening a network listener, discovering peers, creating a Blockiverse account, enabling the microphone or waiting on social services. Honor any required platform entitlement and account restrictions. Keep authored residents, tasks, ordinary conversations, captions, crafting and construction available independently of the private dialogue pilots.

After a first session, ask the player what they accomplished, what they want to try next and what they expect to find when they return.

## A first evening in Survival

Use an ordinary new world first. Use seed `6401` when comparing the same route across builds. The specific resident and task below come from the [settlement guide](../../player-guides/living-settlements/README.md). Players remain free to explore in their own order.

1. **Get comfortable.** Choose locomotion and handedness, adjust height, and reach the wrist controls from a seated or standing position. Return to the menu with one controller. Start a Survival world without needing to understand seeds, graphics options or multiplayer roles.
2. **Make a useful tool.** Gather materials, inspect a recipe, pin it, check what is missing and craft it at the appropriate location. The recipe, Pack and wrist summary must agree. Equip the tool and use it. A refusal should explain the missing material, tool, reach or station without consuming anything.
3. **Meet a resident.** Find Nell at Wickkeeper Camp, accept *Before the Sun Goes Down* and trade a resin knot for three glowwicks. Follow the Journal to place the first light. Save and leave partway through the task.
4. **Return at the right point.** Reopen the same slot. The first light is still there. The remaining supplies, Journal and Nell’s understanding of the task agree. Place the remaining lights, revisit the path at dusk and turn the task in once. Reopening the conversation must never duplicate the reward.
5. **Live in the world.** Build shelter, transfer part of a stack to storage, find food and water, use a bed and explore beyond familiar ground. Check daylight, weather, shoreline hazards and navigation at night. Treat swimming and breath as later checks while the swim investigation in Addendum H remains open. Compare returning home on foot with saving away from home and resuming there.

Watch where a new player gets stuck. A recipe that works only with outside instructions, an unreadable nighttime path or a resident who cannot be reached is a gameplay issue even when the underlying rules execute correctly.

## The world between visits

The world should give the player a reason to return. Let the same simulation drive the daylight a traveler sees, the work a resident can do and the conditions that affect a planted crop. If a storm interrupts a trip or a resident leaves a workstation, the Journal should still say what the player has done and how to continue. Keep authored dialogue, task state and rewards consistent when the player walks away in the middle of a visit.

Use the world clock for time-dependent rules. Loading a save, changing visual quality or reopening a menu cannot reset the day or trigger a second reward. When terrain leaves memory, use the world rules to decide what pauses, persists or catches up. A visual object disappearing cannot by itself cancel a task, destroy the contents of a crate or undo a placement.

Check the same journey with sound and haptics reduced. Directional audio can help a player locate a resident or notice danger. Essential warnings and interaction results also need a visible cue. Let the player inspect an objective without leaving a permanent overlay across the view.

## A village pool the player can change

Use Addendum L’s village pond as a second solo route. From a dry bank, open one low block. Watch the pool drop while water collects downhill. Try a higher opening on a clean copy. Repairing the wall should retain the water left below the cut. Walk away, save and return. Neither generation nor a resident’s routine may quietly refill the basin.

Craft a Well Auger and make a raised terrace in the spring valley. Dig the first two blocks normally, saving after the first. Auger the third. Add a second bore beside it, then cap each separately. The output should reflect the number of open bores and the room available. A blocked shaft should be understandable without a debugging overlay. A resident path, a garden or a dry exit affected by the spill should respond to the actual waterline.

Try each difficulty with a full and partly filled bucket. On Easy, pour four blocks into a basin with room for 1½. Confirm 2½ remain in the same bucket after moving it to storage and reloading. Bring water back to a drained garden or use a spring. The player should be able to tell what changed and why. Continue to observe the existing swimming test hold in Addendum H.

## A separate Creative session

Start Creative in Flat Builder for a predictable construction exercise. Repeat on Survival Terrain to exercise slopes, water and streamed terrain. Preserve the distinction between **mode** and **terrain**. Survival uses Survival Terrain. Creative can use either preset. Loading a world restores its saved mode.

Find Cutstone Stairs under Crafted in Blocks and build a staircase facing uphill. Continue building in flight, then try a region edit, undo and redo. Verify that the preview matches the committed shape and that a rejected edit leaves earlier work intact. Save, restart and inspect the structure, including oriented and multi-block pieces. The required result is the saved construction. Do not assume undo history persists across launches.

Build the same high waterfall twice. Place **Water** at the lip, let the finite pour end and inspect the hollow below. Start again with **Spring** in the same location. The fall should continue until obstructed or capped. Save with the cap on, reload and remove it. No excavation or auger is required in Creative.

Load the Survival slot again. The player should regain the Survival Pack and equipment with no Creative flight, region tools, catalog or pending selection carried over. Keep solo-only tools behind the [world and role permissions](../../game-design/player-capabilities.md).

## One local action from beginning to end

Consider a player pointing at a storage crate while holding food in the other hand.

| Responsibility | What must hold |
| --- | --- |
| Input and UI | Resolve which control owns the press. A menu selection, hand switch or interrupted gesture cannot also eat food or edit terrain. Keep independent held-item actions available during play. |
| Player and gameplay | Express the intended action, target and item without requiring a Meta object, a live controller transform or a network connection in the rules. |
| Local world | Check the active mode, reach, item, quantity and relevant world state. Apply an accepted action once. A failed transfer cannot remove the source stack or manufacture a second one. |
| Feedback | Give immediate aim and focus feedback. Base the final count, visible result, sound, haptics and Journal changes on the accepted outcome. |
| Persistence | Capture a coherent result. A restored save must never combine the old crate contents with the new backpack contents. |

Keep the direct local path responsive. A future mouse click or gamepad selection should exercise the same rules. A LAN guest can later submit the same request to a host. Neither extension requires a solo game to simulate a client connection or wait for a network tick.

## Leaving and returning safely

| Moment | Expected behavior |
| --- | --- |
| Open Menu | Pause the solo world and request a save. Show progress until the write completes, then report completion or failure even inside a submenu. The Pack, Journal and station screens leave time running. |
| Lose tracking or open a system overlay | Cancel unsafe input, preserve equipment and release pending grabs. On return require usable tracking, neutral controls and a fresh action. Do not turn a held input into a step, bite, teleport or placement. |
| Request Return to Title | Finish the save before closing. On failure, keep the active world available for retry where possible. Avoid presenting a pending write as saved. |
| Suspend or lose power | Save when the platform allows it. On restart, recover the latest complete generation for the selected slot. Make possible loss of newer progress clear. |
| Load near water, a building or a streamed edge | Restore the saved player and world together. Establish reliable nearby ground, collision and interaction targets before enabling movement. Keep the player out of a partial scene. |
| Encounter an incompatible world | Preserve it, explain why it cannot open and offer a separate new world. A list refresh must never change which slot a pending operation targets. |

Keep a world’s terrain edits, clock, weather, containers, player state, residents and task progress consistent at a save boundary. Preserve each compatible world’s calendar and generation rules. Rebuild focus and hand poses from current input. Discard pending gestures. See the [save rules](../../game-design/rulesets/voxel_save_versioning_schema.md) and [menu behavior](https://github.com/eslutz/Blockiverse-VR/blob/e9bc4b76da85b8edde80b194a2f31b5c8251ee71/docs/rulesets/voxel_survival_menus.md).

## When to add the second headset

Repeat the Survival and Creative sessions on **both Quest models**, including a warm device, a restart and a deliberate input interruption. Automate checks for inventory conservation, one-time rewards, world isolation, save recovery and permission changes. Have a person judge depth, comfort, reach, legibility, spatial audio, pacing and whether the next action is understandable.

Prioritize faults that lose progress, leave the player stuck, cause unintended motion or repeatedly interrupt comfortable play. Preserve a known-good Quest build while fixing them. Record which paths were actually exercised and which remain unverified. The next comparison adds one guest to a separate hosted world under Addenda B and F. Wider multiplayer work can wait.

## Electricity integration — Addendum M

Add a workshop route after basic crafting: assemble a boiler over a lit fuel-free campfire, refill from a bucket, wire a distribution block, inspect coverage and switch on a lamp. Add a garden branch, observe shorter runtime, isolate it, run dry, refill and save/reopen. Repeat in Creative with the same operating rules. Preserve early quests and ordinary lighting.

## Spend a night in a hillside town · Addendum N

Visit a new [template settlement](N-structure-templates.md) on Quest 3 and 3S. Walk from the road into a cottage at dusk. Check the uphill windows and downhill supports, close the door in rain and watch a resident reach a dry bed. Follow both public routes through the Wickkeeper lodge and the Copper Kettle Inn. Use the inn’s upstairs guest bed and check that respawn lands beside the full frame. Verify that the upstairs route works after dark.

Remove a wall block, return after an overnight save and inspect the same opening. Shelter and resident behavior should reflect the damage. Repair it with ordinary blocks and confirm the room can be used again. Repeat without a network connection. In a separate solo Creative world, save a design in Flat Builder, try it on uneven ground in Creative Survival Terrain, cancel one preview and undo one accepted placement. These checks apply to the proposed generation revision.
