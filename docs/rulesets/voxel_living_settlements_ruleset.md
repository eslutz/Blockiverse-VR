# Living settlements

[Player guide](../living-settlements/README.md) · [Validation](../testing/living-settlements.md) · [Runtime definitions](../../Assets/Blockiverse/Scripts/Npc/NpcCatalog.cs)

## World and purpose

Survival gives each creature a use and a clue that the player can read before acting. Light is a way through an encounter. No quest requires killing a creature. People, livestock and working residents are protected from strikes. Creative play and the title background have no active population.

The Survival terrain pass produces `WorldSites` beside the voxel baseline. At least 128 cells on both horizontal axes and sufficient headroom above sea level are required for the full settlement layout. The seed selects locations, grades three routes and records walkable cave samples. Paths avoid the landing and occupied structures. Plank spans cross water. This happens before starter supplies are placed. Both peers rebuild the same baseline and then apply changes. There is no settlement migration, separate terrain revision or live regeneration of occupied towns.

| Site | Everyday use | Personal story |
| --- | --- | --- |
| `wickkeeper_camp` | First lit stop beyond the landing. Nell trades one resin knot for three glowwicks. | **Before the Sun Goes Down** requires three placed lights on the camp path and a visit at dusk or night. Nell gives six glowwicks. |
| `mossroot_village` | Garden houses, 3–5 caretakers and a guaranteed pair of tuftbacks. Della trades two reed fibers for grain. | **A Place to Call Home** follows a tuftback birth. Della gives five grain bundles. |
| `glassway_market` | Workshops, repair bench, glass stall and 5–8 artisans. Bram repairs selected gear and trades two clay lumps for a brick. | **The Forge That Fell Silent** uses four fired bricks to restore the marked hearth at the survey camp. Bram gives two bronze bars. |
| `glassway_market` | Clara exchanges two glass shards for clearpane glass. | **The Light Between Us** requires visiting the yard with a shard, then handing in two shards and one lumen crystal. Clara gives two lumen lamps. |
| `kiln_survey_camp` and `kiln_cellar` | Iri surveys the ruins with 1–3 salvagers. The stairwell is east of the hearth. Ordinary random kiln yards do not replace this site. | **Beneath the World** visits the yard, then its underground survey point. Iri gives five spark flares and trades one shard for two flares. |
| Settlement road | Kate patrols the road. She exchanges a fiber cord for a field bandage. | **The Last One Home** requires three lights around the marked yard and a visit within five blocks of a salvager at night. Kate gives four bandages. |
| Mossroot garden | Della and Clara are romantic partners. Clara walks from Glassway to meet Della in the evening. | **Where the Lanterns Grow** follows both personal stories. Light the garden, then meet either partner there between world phases 0.44 and 0.61. The player receives four lamps, garden ornamentation and maximum trust with both women. |

Gold diamonds disappear individually as players place glowwicks, lumen lamps, campfires or spark flares near their markers. Generated lights, carried items and flooded wicks give no objective credit. The red hearth marker and blue survey marker identify the correct ruins. The host routes restoration through block mutation authority. Every trade and turn-in checks the inventory before applying its changes. Each player claims each story reward once.

### Conversations

Clara, Kate and Della change their hair at dawn. The host selects one of four styles from the saved world day and sends it in the existing appearance byte. Joining, reloading and changing viewing distance preserve the current style. Journal portraits remain fixed.

| Resident | First day | Second | Third | Fourth |
| --- | --- | --- | --- | --- |
| Clara | Half-up twist | Low chignon | High ponytail | Braided updo |
| Kate | High ponytail | Braided updo | Side braid | Low chignon |
| Della | Side braid | High ponytail | Low chignon | Braided updo |

`guide.json` supplies player-facing ages, genders, appearance, motives, schedules, services, rewards and all 15 pairwise relationships. The print guide reveals all connections. The in-world journal reveals a connection once both residents are known. Caretakers, artisans and salvagers have six appearance variants each and their own daily routes. They have guide entries but no buttons, dialogue, trades or inventory actions.

The first conversation per resident per world day earns one trust level. A personal quest adds two, capped at four. The levels are Stranger, Acquaintance, Friend, Trusted Friend and Companion. From Friend onward, Kate can accompany one player at a time for three minutes, once per player per day. She interrupts a nearby threat at most once every five seconds and leaves it at least one health point. Dismissal and losing the player's connection end the trip.

Kate is a warrior with no rank. Her playful dialogue needs an explicit choice in solo play with a current live adult result and entitlement. Neutral and friendly choices remain available and have identical gameplay rewards. No player age or account details enter the dialogue text. Authored responses work offline. The [developer-only story experiment](../../scripts/npc_dialogue/README.md) is excluded from ordinary players.

### Spoken dialogue and captions

Full voice coverage is required for Nell, Bram, Iri, Della, Clara, Kate and every future interactive named character. Each greeting, selected topic reply, and trade or quest line the character says to the player plays in that character's voice. Use reviewed, prerecorded lines bundled with the game for the authored conversations. Background workers and generic villagers use short nonverbal reactions.

Place a readable caption bubble above or beside the speaker, synchronized to the line and kept clear of the face. Add a per-player **NPC Caption Bubbles** toggle in Accessibility, enabled by default. Turning off bubbles leaves the voice and Field Journal transcript available. Give **NPC Dialogue Volume** its own setting, separate from creature calls and interface sounds.

Play speech near the character in the listener's game. Keep private conversations local to the player who started them. End or replace the current line if the conversation closes or a new line starts. Speech and captions use the same authored line ID. If optional live dialogue arrives later, play a reviewed authored line with matching audio and captions whenever generated speech is unavailable.

Test the six characters offline. Verify that the caption toggle persists, spoken lines match their captions, stopping a conversation cuts off the voice, and a second co-op player cannot hear private dialogue. Voice assets and runtime integration are pending.

### Private pilot for live voice conversations

Extend the optional private dialogue experiment to let an invited, opted-in adult in a solo session talk aloud to a named character. Keep the pilot off by default. Start with one character for end-to-end validation, then enable the other five and use the same design for future named characters. The existing topic choices and recorded conversations remain the offline path.

- The player selects **Talk** and holds a push-to-talk control. Show a visible listening indicator. Capture only while held, stop on release or at ten seconds, and cancel on exit. Explain the remote processing before asking for microphone access. Offer topic choices when access is declined or unavailable.
- The private service transcribes speech, checks the request, and generates a short reply using the character's authored personality, speech style, relationships, current location and approved game facts. The server supplies the character and topic rules. Treat the transcript as player input. Replies stay in character, redirect unrelated or personal requests, and leave quests, purchases, rewards and relationships to game logic. Kate's existing dialogue preferences still apply.
- Check the reply before generating speech in the character's assigned voice. Use that same reply for the optional caption bubble. If talk is canceled, recognition fails or the service times out, return control promptly and offer a related recorded line or topic list. Voice, text generation and transcription share the pilot's spending cap.
- Keep microphone capture scoped to the selected NPC interaction. Avoid storing raw recordings or transcripts in game saves, app logs or the relay. Verify provider data handling, permission disclosure and age gating before testing with invited players.

Validate on a physical Quest with background noise, interrupted speech, denied microphone permission, expired access, poor connection and exhausted budget. Check that characters stay consistent when asked about lore, refuse to promise unavailable rewards, use the same words in audio and captions, and stop listening on exit. Two-way voice is a planned extension of the pilot.

## Wildlife

| ID | Where it appears | What the player can learn or collect |
| --- | --- | --- |
| `tuftback` | Grassland and woodland, Mossroot | Offer a grain bundle. A fed adult yields three reed fibers once per day. |
| `sailbill` | Freshwater margins and wetlands | Offer a berry cluster. A fed adult yields one reed cutting per day. |
| `siftfoot` | Dunes and drybrush | Its digging pose points toward a mineral block up to two cells away on each horizontal axis and four cells below. It never modifies the seam. |
| `chimehorn` | Highlands and tundra | Turns toward a hostile creature within ten blocks and rings, including at night. Ignores a fleeing creature. |

Animals appear by day near players. Limit untamed animals to 16, with six nearby per spawn check. Unfed wild animals away from players and settlements can be recycled. Protect livestock and ongoing care. The first feed reserves an animal for one carer. The second feed on a different day establishes ownership. A partial bond lapses after more than three days without food. Follow, stay and home are individual orders.

Pairing requires two fed adults of the same kind and owner within eight blocks of each other. Both must be near home, with homes within eight blocks. Keep three days between pairings. Each pending birth reserves one of the eight shared pet places. Deliver the young at home at dawn and mature them after two days.

## Light and encounters

Read sky access, the day curve, moon and weather, occlusion, the voxel emitter index and the verified location of a light in a tracked hand. These checks do not depend on how many lights the camera renders. Open daylight always reaches at least six. Brightness falls with distance. Walls stop direct rays. A wet glowwick ceases to emit until clear of the fluid. Lumen lamps continue underwater.

| Local light | Decision |
| --- | --- |
| 0–4 | Dark. Eligible for a natural spawn or a hunt. |
| 5 | Hesitate and cancel a pending strike. |
| 6–15 | Recoil, cancel targeting and run for reachable shade. Stay unharmed. |

Spawning checks natural sites, cave samples and night surface positions. Reject exposed daytime terrain, bright cells, occupied space, nearby construction, the first 16 blocks around spawn, settlement margins and locations within 12 blocks of a player. Avoid creating an actor in a player's forward view. Cap hostiles at eight globally and reject spawns that would bring a player's local cluster above three. Suppress targeting at the landing, in settlements and during entry or respawn grace.

| ID | Health | Base damage | Warning and response |
| --- | ---: | ---: | --- |
| `veilpaw` | 18 | 6 | Stalks on open ground. A short pounce is aimed at a remembered spot. Move away or raise a light. |
| `reedcaller` | 18 | 6 | At wetlands and ruins, a frill opens to alert existing hunters within 14 blocks. The call creates no additional mobs. |
| `dunewheel` | 28 | 10 | On dry terrain, lines up a straight five-cell roll. Stepping aside, a wall or a light interrupts the run. |
| `hollowbell` | 24 | 8 | Responds to movement or mining in caves. Stand still outside its immediate reach or leave the four-block pulse. |
| `vaultback` | 50 | 16 | Guards an underground chamber. The player can withdraw beyond nine blocks of its home. |

A player receives one attack warning at a time. The host allows 16 ticks to react, or 24 for a vaultback, then rechecks reach, light and sight. Bright light takes priority over a pending attack. A fleeing creature first favors reachable dark ground and then a lower-exposure route. On uniformly bright ground it moves away from the threat, looks for openings and crouches if trapped. Two continuous seconds in darkness are required to resume hunting. No daylight damage, burning effect or kill reward for forcing a retreat.

### Field gear

| Material | Items | Station | Durability | Striker power | Guard reduction |
| --- | --- | --- | ---: | ---: | ---: |
| Work plank | `reedwood_striker`, `reedwood_guard` | Build Table | 48 | 6 | 10% |
| Bronze bar | `bronze_striker`, `bronze_guard` | Bellows Forge | 160 | 10 | 20% |
| Deepsteel bar | `deepsteel_striker`, `deepsteel_guard` | Bellows Forge | 480 | 15 | 30% |

Each striker costs two matching materials and one fiber cord. A guard costs four and two respectively. The active guard refers to an inventory slot. Equipping, wearing, mending and breaking equipment use the actual inventory. The server checks the selected tool, visibility and distance, enforces a 12-tick cooldown and rejects hits on fleeing creatures. It deducts one durability per accepted strike or absorbed hit. Round encounter damage after applying the guard percentage. The owning vitals component receives the resulting damage. Defeated hostiles leave a modest resource drop.

## Authority and persistence

- `Blockiverse.Npc` is engine-free. Solo, LAN host and headless Linux all advance the same state through `MultiplayerSurvivalSync`. Use four world ticks between decisions, nominally five updates per second. Process urgent threats first, throttle distant routines and never relocate a working person into a player's view for schedule catch-up.
- `NpcNavigation` searches the current walkable voxel surface. Four-way movement can climb or descend one block with head clearance. A* uses Manhattan distance and elevation cost. Light escape uses a bounded Dijkstra search with exposure penalties. Check both cells at a ray corner. Replan from the actual next cell as the world changes.
- The host caps the entire population at 64. Protocol 7 uses one sequenced datagram per recipient for actors within 48 blocks, each with a 35-byte header and 16 bytes per actor. Each actor packs the host’s 0–15 light sample and facing into one byte. This lets every viewer see carried lights affect creatures through the same occlusion checks used by the simulation. The next complete sample repairs a lost sample. Clients see only their own trust, discoveries, objectives and relative ownership. Reliable requests and replies use sender, seed, sequence and rate checks. No client provides a reward, damage amount or actor position.
- Save the population marker and an independent copy of actor state and up to 128 personal records in the existing world snapshot. Persist homes, care, timers, trust and story progress. Never replay an unfinished attack on load. Reject missing markers and invalid active snapshots. Do not migrate earlier worlds.
- `NpcWorldPresenter` pools rigs and caches original meshes by kind, appearance and detail level. Use close models through eight blocks, medium through 20 and distant through 42. Pose the last two at roughly 24 and 10 Hz. One shared ground-contact mesh serves close and medium actors. Six spatial voices share a volume control. The server has no dependency on the presentation assembly.
- All six residents, three worker roles, four animals and five hostile creatures use [textured models](../../scripts/art/living/README.md). Each appearance has one skinned renderer with three detail levels. Workers have six looks per role. Bram has a continuous grey beard. Kate wears two studs on each lobe, a silver bar through the right upper ear and two rings on the left. Her woven serpent tattoo runs from the shoulder guard under the cuff, across the right hand and onto the index finger.
- Clara's half-up waves lie over her left shoulder. The raised gold edge of the green dress frames the glass pendant. Embroidered bands run from the brooches over both shoulders to the back of the bodice, framing the gathered linen sleeves. The Tuftback lowers its leaf ruff to graze. The Veilpaw folds its ears before a pounce and recoils when a light interrupts it. The host controls encounter timing and health.

## Why these algorithms

The [Red Blob Games pathfinding guide](https://www.redblobgames.com/pathfinding/a-star/introduction.html) explains the difference between searching for a known destination and comparing paths by their costs. This maps well to a known workplace versus an unknown refuge. The utility of keeping intent, movement and presentation separate is illustrated by [Craig Reynolds’ steering paper](https://www.red3d.com/cwr/steer/gdc99/). Here the voxel solver handles locomotion, and the client animates the result.

The [Game AI Pro discussion of position scoring](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter26_Tactical_Position_Selection.pdf) informed the use of hard exclusions before scoring candidate cells. [Unity’s LOD guidance](https://docs.unity3d.com/6000.0/Documentation/Manual/LevelOfDetail.html) informed distance-based detail. The numerical thresholds, cast, encounters and art direction are Blockiverse design decisions. Measure them on Quest hardware before treating the performance targets as proven.
