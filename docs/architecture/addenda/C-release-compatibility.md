# Blockiverse architecture plan — Addendum C

**Release coordination, cross-play, and world compatibility** · Revised January 1, 2027

Companion to Sections 6–9 of the *Blockiverse architecture plan*. Protect existing worlds through rapid Quest iteration. Keep the two headsets in a household compatible. Add coordinated storefront distribution as additional clients actually ship.

## The decision

**Make two independent decisions. Can this build open the world? Can this player join it?** A player opening a local save should not have to contact a multiplayer service. A guest running an incompatible version should receive a useful explanation before any shared state changes.

## The next Quest update

- **One headset.** Create and reopen fresh Survival and Creative worlds. Exercise a compatible older slot and an incompatible copy. Verify calendar, terrain, resident state, player inventory and saved edits where applicable. Declining an incompatible load must leave the original untouched. Offer a separate new slot.
- **Two headsets.** Use one identified candidate on Quest 3 and 3S. Confirm a successful join and rejoin, then exercise a deliberately mismatched pair. Explain which headset needs a compatible build. Respect the current host save and leave local worlds accessible.
- **Release packaging.** Derive the protocol, game version, save schema, rules and required content identifiers from the actual candidate. Automate a comparison of the candidate’s values with the release notes, operator instructions and any server pairing. Flag stale documentation before publication. A branch name, package timestamp or shared alpha schema is insufficient evidence of compatibility.
- **Recovery.** Keep a recoverable copy of the prior compatible world and build together. Verify a restore on a separate copy before relying on a rollback. A known-good source tag alone cannot restore a player’s data.

Keep the Quest release path independent of unpublished Windows or SteamOS targets. Exercise the existing self-hosted server when affected by shared changes. No future store approval is needed to iterate on Quest.

## Four questions about every release

| Question | What answers it | Architectural consequence |
| --- | --- | --- |
| Which software is installed? | The shared game version, release channel, platform package revision, and build provenance | Use a single game version for the intended cross-play group. Preserve package-specific identifiers for distribution and diagnosis. |
| Can the two processes communicate? | Game version, protocol, required network behavior, and player representation | A new optional renderer should not change how the required network player is constructed. |
| Will they interpret the world the same way? | Shared rules, block, item and recipe registries, and other simulation content | A connection that can exchange messages is still unsafe if the same item or action means different things. |
| Can the authority open this saved world? | Save schema, world metadata, generation assumptions, and supported load policy | Decide load compatibility separately from admission to a running session. Protect the original save if the build cannot open it. |

## Preserve the current compatibility rule

The current [multiplayer rules](../../game-design/rulesets/voxel_multiplayer_networking_ruleset.md) reject mismatched game versions, network protocols, world-save schemas, and block, item, or recipe registries. Preserve those checks. One matching value never establishes full compatibility. Apply the same decision to LAN, dedicated servers, direct connections, invitations, and reconnects.

A local development build can reuse a version string across revisions. The [Alpha 56 save rules](../../game-design/rulesets/voxel_save_versioning_schema.md#20-alpha-56-compatibility) keep the schema at version 2 after the approved fresh-world reset. Neither a matching development label nor a shared alpha schema proves that different revisions can safely play together. Keep the existing alpha policy on incompatible saves. Do not imply a migration guarantee before the project adopts one.

Allow visual quality, controller mappings, optional Meta rendering, and facial animation to differ within a compatible release. Missing optional capabilities can fall back independently. A client that cannot interpret required world state must decline the session.

## Freshwater compatibility

Addendum L changes the meaning of a freshwater cell and the contents of a bucket. Treat those as required world rules. Record a water rules identifier and the units per full cell in the manifest and required session checks. Cover bore output, transfer timing and limits, bucket capacity by difficulty, fluid boundaries and the item and feature registries. Preserve the existing exact-version checks. Changing required messages needs a coordinated protocol revision. A client that only understands permanent sources cannot join by ignoring the new fields.

Reject an unknown water revision before generating terrain over a slot, writing region data or letting a guest act. Offer a separate new world. Any supported conversion must operate on a copy and reconcile tag provenance, stored fill, dry overrides and bucket quantities. Preserve the original when conversion is unavailable or ambiguous. See Addendum L for the legacy bucket example.

A water shader, ripple or splash effect can vary with client quality. It cannot change the physical waterline. Test a nominally identical alpha schema with different water rules, a different precision, a restored compatible save and a headless server pairing.

## Optional voice within a compatible release

After the required game checks pass, negotiate Addendum K’s private-server voice capability independently. Match voice protocol version, mono Opus framing, timing and limits before exchanging media. A missing capability, unsupported codec or voice-only version mismatch leaves compatible gameplay and independent facial movement available. Never send unknown voice messages to a peer that has not negotiated them.

If adding capability negotiation changes a required connection message or player layout, update the required protocol and its tests under the normal release rules. An optional feature does not waive exact game compatibility. Keep audio and live grants out of saves. No save migration is needed solely to carry transient voice.

For a release that includes voice, pair a matching client and server with voice enabled, disabled and intentionally mismatched. Check a compatible client without voice, a reconnect and a LAN host receiving no media. Separately confirm that a required gameplay mismatch still refuses admission. Document the supported voice pairing and operator settings with the release.

## When multiple stores distribute compatible releases

Suppose Steam approves a release on Tuesday and Quest is still under review. Approval alone does not split a group. If the Steam build reaches players while their Quest partners still have the older release, the group may be unable to play together. Plan around availability and automatic updates.

**Prepare together.** Build the intended cross-play clients and corresponding server from an identified release baseline. Coordinate the game-version value across the group using [ADR 0005](../decisions/0005-release-versioning.md). Independent platform jobs may have different run numbers and package revisions. Prevent those incidental differences from splitting the game version that peers compare.

**Publish deliberately.** Distinguish a build submitted for review, one approved by a store, and one players can actually install. Where distribution channels allow it, hold a planned incompatible promotion until the participating platforms and the corresponding server are ready. Keep experimental builds in a clearly separate group. This policy does not require delaying every Quest alpha change for platforms that have yet to launch.

**Make unavoidable gaps understandable.** Store rollout delays, automatic updates, or an urgent fix may still separate friends. Identify the affected builds and give a useful next action. For example, if the compatible Quest release is pending, say that the group needs to wait. Reinstalling, deleting a world, or changing an avatar cannot resolve the mismatch. Keep an already compatible world playable for those who can still join.

## Give server operators a stable choice

Publish a durable pairing between a server release and its matching client versions. Support selecting a specific server build so an operator can coordinate with the people using the world. Keep discovery of new releases separate from permission to replace a running server.

Before a change that might affect saved data, preserve a recoverable copy of the world and the corresponding software version. Rolling back an executable alone may leave it unable to read a world written by a newer build. A recovery decision belongs to the world owner. Explain any progress at risk, preserve the newer copy, and avoid silent resets. During alpha this protects the available state without promising that every older world is readable.

## Ownership and future changes

| Area | Responsibility |
| --- | --- |
| Release tooling and Editor | Identify the shared game release, platform artifacts, matching server, and availability by channel. |
| Networking and Server | Enforce the current compatibility contract before admitting a player. Return a reason the client can explain. |
| Persistence and WorldRuntime | Decide whether the authority can safely open a world. Keep this decision independent of a storefront version label. |
| Client and UI | Explain whether to update the client, contact the operator, wait for another store, or select a compatible session. |

If coordinated releases become too restrictive, review a separate multiplayer compatibility identifier for proven equivalent builds. That would change the existing exact-version policy and requires an explicit architectural decision. A shared major or minor version alone is insufficient. The implementation agent owns build mechanics, diagnostics, release automation, and validation.

## Electricity integration — Addendum M

Treat electrical component IDs, required state fields, coverage, capacity and consumption rules as required gameplay compatibility. Version them with water precision and registries; coordinate protocol changes where required. Preserve incompatible saves and do not infer compatibility from the alpha schema alone.

## Version the generated settlement · Addendum N

Under [Addendum N](N-structure-templates.md), a shared seed is insufficient to establish that two builds create the same world. Include the terrain revision, structure generation version, packaged catalog ID and gameplay content digest in the release compatibility record. A changed footprint, rotated state, weight, palette outcome, grade rule or marker binding can move the blocks beneath a saved edit. Version that change and preserve the old generation identity. Keep display translations, thumbnails and the player's local design library out of this comparison.

Validate local load and admission separately. Before replay, select the exact compatible profile and catalog. If unavailable, leave the save untouched and explain how to use a compatible build or create a separate world. A joining peer with a different required digest must receive a clear incompatibility result before state transfer. No silent download or substitute design. Changes to required wire data need the coordinated protocol review in the [network rules](../../game-design/rulesets/voxel_multiplayer_networking_ruleset.md).

Exercise a changed catalog with an unchanged seed, a changed gameplay marker under the same file name and a purely local library edit. The first two must be detected. The third must leave admission and generation unchanged.
