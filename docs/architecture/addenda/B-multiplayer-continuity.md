# Blockiverse architecture plan — Addendum B

**Multiplayer continuity, suspension, and recovery** · Revised January 1, 2027

Companion to Sections 3, 4, 6 and 7 of the *Blockiverse architecture plan*. Addendum J defines solo recovery. This addendum covers the next step, a local session between two Quest headsets. F covers finding and joining the game. D covers recovery of an individual player’s record.

## The decision

**Keep one writer for each running world.** On the LAN, the hosting headset runs the simulation and owns the hosted save. The guest can leave and rejoin. A guest cannot continue a lost host’s world from a local copy. Keep solo and hosted saves separate even when they use the same underlying format.

## A two-headset evening

1. Start a hosted Survival world on Quest 3 and join from Quest 3S using the ordinary LAN paths. Establish which device saves the world. Keep both players’ existing solo slots untouched.
2. Place blocks together and use shared storage. Have both players try to take the last item. The host accepts only one transfer. Both players see the same remaining quantity and only one receives the item.
3. Let the guest open Menu. Local actions stop while the host continues. The host’s Menu also leaves the shared world live. Make save ownership and the effect of leaving clear on each headset.
4. Interrupt the guest during crafting, then restore the connection. Repeat with tracking loss while still connected. Recovery should reflect which interruption happened.
5. Close the hosted world deliberately, reopen it on the same host and reconnect from the same guest profile and destination. Compare the structure, storage, personal packs and the world clock with the saved state. Check that opening a solo slot afterward restores its own state.
6. Reverse the headset roles in a separate hosted world. This exercises the 3S as host without transferring ownership of the first world.

For a group that needs availability after the host leaves, retain the self-hosted Linux server. It owns its own world. The [networking rules](../../game-design/rulesets/voxel_multiplayer_networking_ruleset.md) start player-hosted LAN play at two seats including the host. The main plan’s three-friend example is a future scenario for headset hosting. Within the current support limits, use a dedicated server for three players.

## Treat each interruption according to what was lost

The device a player wears, the machine running their client, the connection to the world, and the machine running the simulation can all be different. Determine which of these changed before deciding how to recover.

| Interruption | World and session | Player experience |
| --- | --- | --- |
| A Quest guest suspends or loses Wi-Fi | The authority continues. The old connection may expire. | Resume a valid session or rejoin the current world. Discard obsolete previews and input. |
| A Quest host sleeps unexpectedly | The game may become unreachable to everyone. There is no automatic successor. | Stop accepting local edits on guests. Identify the interruption as host loss, retain the destination, and offer rejoin when the host returns. |
| The host chooses to close the world | The host saves before shutting down. | Explain that the group will disconnect. Surface a failed save and keep the session open where possible so the host can recover. |
| Later, a Steam Deck sleeps | Apply the same host or guest rule. | Identify the role before sleep where possible and restore the current session or offer rejoin. |
| Steam Frame loses a stream while the source PC remains connected | The PC still represents the player. It can even be the world host. | Stop stale input and reconnect the display to the existing player. Avoid creating a second player or closing the world. |
| A standalone Frame client suspends | The headset itself runs the client. Its role determines the consequence. | Apply the guest or host rule, as on Quest. |
| A private-server voice stream fails | A healthy world connection remains active. | Stop the failed stream and clear its speaker indicator. Keep building, saving and seeing permitted poses. Offer voice recovery separately. |
| The dedicated process stops | Its world is unavailable until the operator brings it back. | Reconnect to the restored authority. A guest never takes over a server-owned save. |

A headset losing tracking while its process remains healthy is an input interruption. Release grabs, stop continuous edits, cancel pending UI gestures, and let stale poses and expressions settle. Preserve the session where possible. The affected player remains subject to the world’s normal rules. Temporary loss of facial input preserves Automatic under Addendum A.

## Rejoin the present world

Consider a guest who pressed Craft just before the headset went to sleep. The host may have consumed the materials and granted the tool before the response arrived. Repeating the craft could charge the player twice. Restoring the old inventory could undo an accepted change.

On a lost connection, clear unconfirmed commands and temporary predictions. Recheck compatibility, admission, and the returning player’s claim to their record. A rejoin never silently submits an old action again.

Clear permissions and inventory views from the previous session while waiting. Apply the current world mode, complete snapshot, subsequent accepted changes and private inventory before exposing actions. A Creative guest returning to Survival must lose flight and Creative tools. If the host cannot restore an earlier record, explain the options in Addendum D before starting a separate pack.

In the craft example, an uninterrupted host has either committed the tool and charged the materials once, or done neither. After a host crash, compare against the recovered save instead.

A resumed display on a still-connected PC has a different recovery path. Restore the view and current controls without repeating admission or assigning a new player. Moving from standalone Frame to a separate PC client is a new connection. Live transfer between processes remains a separate product decision.

## Recovering a world while water moves

A guest pours from a bucket into a nearly full basin just as the connection drops. The authority may already have accepted part of the pour. On return, restore the committed basin and the remaining amount in that same bucket. Do not repeat the pour, empty the bucket from the old preview or reconstruct the pool from its initial terrain.

Use Addendum L’s water revision with the world clock, pending transfers, partially excavated wells, bores, caps, frozen reserves and carried amounts. Restore changed dry cells as carefully as wet ones. Resume each authority-owned simulation area from its committed step. A sleeping or unloaded bore earns no backlog. If the host kept running while a guest was away, show the water that actually moved during that time.

Test disconnection after a scoop and while capping one of two neighboring bores. On rejoin, compare the authority’s quantities, group membership and next water step. Drop stale cues and input. A waterfall already in progress can resume its loop without replaying an entry splash.

## Returning to a private conversation

Treat Addendum K’s voice permission as live session state. On disconnect, suspension, account switch or loss of the display stream that carries the player’s controls, stop sending, cancel held Push-to-Talk and discard buffered speech. Clear old playback, speaker indicators and stream bindings. Never replay speech from the previous connection. Release capture while suspended. A microphone routing change alone can leave permitted listening active.

After a rejoin, restore the world independently. Verify the current destination, membership, protected connection, account permissions and block rules before opening a new voice stream. Preserve mute choices and require a deliberate resume before sending. Push-to-Talk needs a fresh press. A reconnect credential can restore a pack without authorizing speech. In a solo or LAN session the voice transport stays disabled.

Test a player speaking during a disconnect, then joining a different world while their old connection expires. The new group must hear nothing from the old stream. Reusing a connection number must never attach old speech or an old identity to a new avatar.

## Make the recovery limits visible

Show players which machine keeps the world running and distinguish leaving from closing it for everyone. Where the platform gives advance notice of suspension, offer a chance to save or keep hosting. Sudden power loss may provide no such opportunity.

A change acknowledged by the host may still be newer than the last durable save. After a crash, explain that recovery uses the latest successful save and that more recent changes may be lost. If the destination now runs another world or an incompatible release, stop the rejoin and explain the difference. Never replace an incompatible world as a side effect of recovery.

## Boundary for future host migration

**Defer automatic host migration.** If continuity without a dedicated server becomes a product priority, consider a voluntary handoff between trusted players first. It gives the departing host a chance to authorize a successor, save a coherent checkpoint, and explicitly transfer responsibility for future saves. That transfer also changes who holds private player records and controls the world.

An unexpected disconnect is harder. Two separated devices could each believe the other disappeared. Any future design needs a way to establish a single successor, retire the old writer, preserve player permissions and inventory, and bring everyone back to the same checkpoint. When ownership is uncertain, pause or end the session. Do not let two writable histories develop.

## Project responsibilities

- **Client and platform adapters** report lifecycle, input, tracking, and stream changes independently.
- **Networking and Player** own session membership, reconnects, and authoritative resynchronization. Addenda C and D govern compatibility and identity.
- **WorldRuntime, Persistence, and Server** keep simulation, save ownership, and shutdown behavior consistent across hosting modes.
- **UI** explains who is affected and which action is available. It never promotes a guest or selects a replacement save.

Carry this direction into the [multiplayer rules](../../game-design/rulesets/voxel_multiplayer_networking_ruleset.md), the [save rules](../../game-design/rulesets/voxel_save_versioning_schema.md), and [ADR 0007 on dedicated servers](../decisions/0007-self-hosted-dedicated-server.md). Recovery timing, checkpoint mechanics, user interface details, and validation remain with the implementation agent.

## Electricity integration — Addendum M

Restore boiler contents, fractional consumption, fire state, wiring, breaker order, assignments and control settings in the same committed world revision. A reconnect never repeats a refill, wire placement or breaker action. A running authority advances the network while a guest is absent; a paused or dormant simulation does not accrue consumption.

## Returning to an edited settlement · Addendum N

For a [template world](N-structure-templates.md), restore the accepted building placements and their current changes at the same simulation boundary as residents, inventory and terrain. Reconstruct the pinned baseline, then apply the authoritative snapshot and subsequent ordered changes. A reconnect cannot re-run furnishing, award loot or silently replace a missing door. Hold interaction with an incomplete site until every affected loaded chunk and dependent record agrees.

Use a house crossing a chunk boundary. Let the guest disconnect, remove the lower door panel on the host, empty a crate and move a work fixture. Rejoin, then close and reopen the world. Both headsets must agree on the complete opening, storage, fixture and current route availability. An incompatible generation catalog follows [Addendum C](C-release-compatibility.md) before the guest can change the world.
