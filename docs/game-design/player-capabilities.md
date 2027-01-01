# Player capabilities

This table describes the Alpha 56 remediation candidate. It requires
matching builds and fresh worlds using save schema 2. Update every participant together. Release and
device acceptance require independent evidence from the candidate's own build.

## World authority

The manifest or host selects the world mode. New Survival worlds use
`survival_terrain`. Creative supports `survival_terrain` and `flat_builder`.
Fresh headset LAN hosting defaults to Survival. A compatible saved world
retains its mode. A dedicated server can configure the fresh world explicitly.
Keep incompatible saves untouched and offer a new world.

| Action | Solo | Headset host | LAN guest | Dedicated guest | Private comparison app |
|---|---|---|---|---|---|
| Survival Pack, crafting, consumption and vitals | Local | Host | Host validates | Server validates | Same as ordinary play |
| Creative Blocks, flight, placement and removal | Local | Host | Host validates edits | Server validates edits | Same as ordinary play |
| Creative undo and redo | Local | Own history | Own accepted edits | Own accepted edits | Same as ordinary play |
| Creative time and environment controls | Yes | Yes | No | No | World owner only |
| Creative region selection, fill, replace and clipboard | Yes | No | No | No | Offline solo only |
| Change a player's game mode during play | No | No | No | No | No |
| Authored resident dialogue | Yes | Yes | Yes | Yes | Yes |
| Eligible adult romance | Solo only | No | No | No | Same solo eligibility |
| Private live dialogue | No | No | No | No | Enrolled, consenting adult in eligible solo play only |

[PlayerCapabilities](../../Assets/Blockiverse/Scripts/Networking/CreativePermissionPolicy.cs)
derives access from the accepted world, player mode and session role. A mode
mismatch withholds both inventories. Rejoining Survival must drop all Creative
privileges. A dedicated server has no local player or player-facing controls.
Its guests follow the same rules as LAN guests. A host revalidates reach,
occupancy and block state before publishing an edit. The client keeps a
refused undo available. See [networking](rulesets/voxel_multiplayer_networking_ruleset.md)
for snapshot order and replay handling.

## Proposed freshwater actions · Addendum L

The table above describes the integration candidate. A hybrid-water build
requires a compatible rules and protocol revision before any of the following
actions can be exchanged.

| Action | Who can request it | Required authority check |
| --- | --- | --- |
| Dig and auger a bore | Survival builder with the relevant tools | Recorded column, two clear cuts, third-block floor, tool, permission and reach |
| Scoop or pour | Player with a valid vessel and permitted interaction | Owned slot, actual contents, available water or space and an atomic debit and credit |
| Place Water or Spring | Creative builder with fluid placement enabled | One full finite measure or a valid bore position at the chosen height |
| Cap or uncap | Player allowed to edit that bore | Current bore identity and cap state. Change no downstream fill. |
| Undo a Creative edit involving water | Owner of the accepted action under the existing undo rules | All affected state still matches. Refuse a stale reversal. |

Solo play validates locally. A headset host or dedicated server validates
shared edits. None of these actions grants guests region tools, administrative
controls or authority over the simulation. Losing focus or reconnecting
cannot resubmit an accepted action.

## Proposed structure authoring · Addendum N

[Save as Structure](rulesets/voxel_creative_ruleset.md#126-save-as-structure)
extends region editing in a future build. The current capability table
remains in force until these tools ship.

| Context | Proposed access |
| --- | --- |
| Offline solo Creative, either preset | Select a complete region, save a local design, validate, preview and place it. Undo or redo a placement as one action. |
| Survival | Play in generated structures and edit blocks under ordinary Survival rules. No structure editor or template placement. |
| Headset host, LAN guest or dedicated guest | Ordinary authorized block edits only. No template capture, placement, file transfer or replay of offline region history. |
| Dedicated server | Generate approved lots under world authority. Accept no player template or placement requests. |

Apply the same restrictions to the private comparison app. Check mode,
role and session again at confirmation. Cancel a pending preview on focus
loss or session change. Opening a solo world to LAN revokes the structure
tools and leaves completed builds in place. The local design library stays
on the author’s device.

[Addendum N](../architecture/addenda/N-structure-templates.md) separates
approved world generation from user designs. Placing a house in Creative
grants no resident assignment, quest progress or settlement privileges.

## Quest controls

Either Trigger uses or places, either Grip takes or mines. One XRI ray and
one reticle per controller resolve the same contact for pointing, selection
and feedback. A held press belongs to its original control until release.
Passive text and decorations leave the ray available. Select the button on a turned wrist or
press Menu to access the Belt, vitals, clock and recipe pin.
The diagnostic overlay requires the Editor or a development build.
[Controls and recovery](rulesets/voxel_survival_menus.md) also cover the
single-controller layout. See [ADR 0010](../architecture/decisions/0010-ui-toolkit-runtime-ui.md)
for the current interaction decision and historical designs.

## Verification before promotion

1. Generate Boot. Check the rig references, input consumers and all 22 UI
   documents. In PlayMode, exercise both pointers, wrist and Talk, tracking
   loss and recovery, a Creative join, a forced resync and a Survival rejoin.
   Compare the table above against each session. Check the server separately
   with a matching client.
2. Archive the [licensed validation receipt](../validation/README.md) and project
   diagnostics. Verify the ordinary APK has the release identity, all ten
   recorded voices and no private dialogue code or microphone permission.
   Repeat on the exact signed artifact after approval and upload.
3. On Quest, record the app version and test both hands, loss of either
   controller, seated reach, legibility and performance in a fresh world.
   Track any missing second-device or Quest 3S coverage separately.
4. Refresh the separate combined pilot only from the verified release commit.
   Keep its existing application ID, signer, enrollment, consent and history.
   Verify OpenAI Realtime, MiniCPM-o with Kokoro and PersonaPlex configuration
   without invoking a provider. Packaging and installation must leave the
   ordinary app, microphone grant and user data unchanged.

## Electrical interactions

Solo, LAN host and authorized guests use the same electrical actions under existing mode, reach and edit permissions. Creative palette and bulk editing retain existing role restrictions. Inspecting coverage grants no edit permission. Refills, wiring, switching, pairing and resets commit through the world authority. No microphone or platform service is needed.
