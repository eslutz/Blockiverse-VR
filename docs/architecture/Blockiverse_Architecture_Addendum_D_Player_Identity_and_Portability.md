# Blockiverse architecture plan — Addendum D

**Player identity, profile portability, and progression** · Revised December 29, 2026

Companion to Sections 5–7 and 9 of the *Blockiverse architecture plan* and Addendum A. This addendum distinguishes the character other people recognize from the evidence a world uses to restore a returning player’s progress.

## The decision

**Keep the native character portable and progression bound to its world.** Start with one person reopening a solo save on Quest. The same character can appear in two worlds with different equipment, tasks and privileges. Changing that character’s outfit or losing access to a Meta renderer must leave the selected world and its progress intact.

## A household with two headsets

A player spends an evening alone in Survival, then joins a friend’s hosted world. They should recognize their character, see the equipment appropriate to that hosted world and find their original pack again when they return to solo play. Keep solo slots, the local hosted save and guest reconnect information distinct. Do not transfer items merely because both worlds use the same seed or name.

Restore the active local profile before opening its saves or using its destinations. On an account switch, close access to the previous player’s data and resolve the new person’s choices. The other headset, a platform friend relationship or a matching display name cannot authorize access to that data.

Keep ordinary offline and LAN play available without a Blockiverse cloud account. A dedicated server may independently require an identity provider for admission. Explain that policy before a player commits to joining.

## What follows a player

| Information | Who controls it | What a change of device means |
| --- | --- | --- |
| Native appearance | The player’s Blockiverse profile | A portable description can reproduce the chosen parts, colors, and proportions. Missing parts use safe defaults without erasing the original choices. |
| Display name and visible identity | The player and the current session’s presentation rules | Provide a recognizable label in the world and player list. A matching label never proves ownership. |
| Meta avatar preference | The player, subject to provider eligibility on each client | Preserve the native appearance and resolve Meta availability again on each device and for each viewer. |
| Inventory, equipment, shared progress and roles | The solo game or the authority for the hosted world | Restore only the record the returning player may use. Joining a different world never imports those benefits. |
| Personal information saved locally for a world | The active player on this device under the relevant rules | Keep local recipe pins and personal state scoped to that player and world. A local preference cannot award an item or override a host permission. |
| Local preferences and permissions | The current player, device, operating system, and runtime | Re-evaluate comfort, controls, privacy choices, and available inputs locally. Never import a microphone grant, voice authorization or live pose with a character. |
| Reconnect credentials and platform proofs | The client and the relevant authority or provider | Keep them out of appearance exports, display data, analytics, and ordinary cloud profile copies. |

## Recognizable across different renderers

A Quest friend might see a modern Meta jacket while a Deck friend sees a voxel tunic. Preserve the details people use to coordinate. Both should be able to identify the same teammate in the session, see which tool they are holding, and recognize gameplay-relevant equipment. Where names collide, distinguish the participants within that session without exposing private account identifiers.

Let a player preview the native appearance other participants may see even when Meta is selected. Keep that appearance editable. A viewer losing access to Meta rendering should see the same player continue through the native presentation, with the same position, interaction target, and inventory. Rendering a different outfit never changes reach, hitboxes, protection, or privileges.

## Returning to a world

Follow three separate decisions when someone joins.

1. **Can this player enter?** Apply the current world’s admission rules, restrictions, and any required provider verification. An invitation helps locate a session. It cannot override a denial.
2. **Which existing record can they resume?** The authority evaluates the returning player’s evidence. An avatar, display name, copied profile, or claimed platform identifier cannot recover an inventory.
3. **How should each client show the player?** Choose the permitted native or Meta presentation independently. Cosmetic fallback should never create another player record.

The [current reconnect model](https://github.com/eslutz/Blockiverse-VR/blob/main/docs/rulesets/voxel_multiplayer_networking_ruleset.md) uses device-local information and a credential scoped to a destination and transport. A hostname, numeric address, port or encryption change can select a different record even on the same Quest. Prefer a consistent saved destination. Never merge packs based on a name, appearance or apparent address match.

## Who is speaking

For private-server voice under Addendum K, bind each live speaker to an authenticated participant in the current world. Let the server derive that identity from the connection. A name, native character, Meta rendering identifier, room password or recovered pack cannot establish the right to speak or listen. Apply the separate eligibility check in Addendum I.

Use a short-lived speaker reference for playback. Resolve it to the current avatar without exposing a platform identifier to listeners. Key persistent blocks to the appropriate verified account and provider scope. A player changing outfits or reconnecting should remain blocked. A different player inheriting a connection number must never inherit the first player's voice, permissions or mute preferences. If a required block cannot be enforced, withhold the affected voice route.

Store mode, sensitivity, volume and personal mute choices under the active local profile. Keep live permissions, voice packets, buffers and speaker references out of profile transfer, cloud copies, inventory recovery and world saves.

## When the player sees an empty pack

A player may still see yesterday’s shelter while the host has no matching pack to restore. Three situations need different handling.

| Situation | Expected behavior |
| --- | --- |
| The player reconnects through the recognized route and the record exists | Restore that inventory once. Do not create a second writable copy on a simultaneous connection. |
| The destination, device or local profile changed | Keep existing records intact. Offer the saved connection or the original device before starting a separate pack. Never advise weakening transport protection to recover an item. |
| The original record or device is unavailable | Explain the actual recovery options. Do not claim the pack is permanently gone or safely stored elsewhere without evidence. Protect other players’ records. |

If the cause is uncertain, a suitable message is “We couldn’t restore a pack for this connection. If you’ve played here before, try your usual device and saved game address. Starting fresh creates a separate pack.” Offer a way back before the player commits. Avoid revealing whether a named stranger has a record.

**Retention needs its own policy.** The [inventory implementation](https://github.com/eslutz/Blockiverse-VR/blob/e9bc4b76da85b8edde80b194a2f31b5c8251ee71/Assets/Blockiverse/Scripts/Networking/MultiplayerSurvivalSync.cs#L335-L375) limits the disconnected players’ nonempty inventories it keeps. At the reviewed revision, the default is 64. Storing another entry beyond the limit can remove the least recently stored one. The [server configuration](https://github.com/eslutz/Blockiverse-VR/blob/main/docs/server/configuration.md) allows operators to set the limit. The number of players online and the number of retained records are independent.

For the two-headset case, verify the guest’s pack across a disconnect, a clean host save and a restart. Also exercise a changed destination and a retention limit in controlled tests. Document the actual recovery window. Before promising indefinite progress, decide whether to store durable world records independently of the reconnect limit or adopt a stated retention policy. A familiar device alone cannot guarantee recovery.

## Later device choices

A player returning from Quest on a Steam Deck may recognize their shelter and reproduce their appearance. Access to the original inventory still depends on the authority recognizing the player and retaining the record. None of the following proposals is a prerequisite for playing locally on Windows or Deck.

- **Appearance transfer.** Prefer an explicit preview and import of native appearance choices only. Exclude external assets, world saves, credentials and device permissions.
- **Replacing a device.** If approved, let an already recognized player authorize a replacement for one world. Define how the authority retires previous access and resolves a conflict.
- **Taking turns on Quest and Deck.** Repeatedly retiring one device is a poor fit for daily switching. If the project supports multiple trusted devices later, limit a world record to one active writer, revoke old access explicitly and reject stale changes.
- **Losing the original device.** Recovery without an existing trusted session needs a separate ownership decision. A room password, matching avatar or self-claimed account ID is insufficient.

Keep cloud sync and account linking optional. They need separate decisions on eligibility, household profiles, unlinking, deletion and conflicts. An outage must leave local characters and eligible LAN sessions usable.

## Responsibilities and privacy

- **Player, Avatars, and MetaAvatars** separate the portable appearance, live pose, and per-viewer rendering. Provider identifiers remain outside the native character description.
- **Client and platform adapters** apply eligibility on the current device. Preserve existing restrictions on profile lookup and identifier sharing for restricted or unresolved accounts. A native avatar does not bypass a server’s required identity proof.
- **Networking, Server, and Persistence** control membership, record recovery, and world-owned progress. A reconnect follows Addendum B and the compatibility decision in Addendum C.
- **UI** distinguishes changing appearance, transferring a profile, and recovering progress. Follow Addendum A for Automatic, microphone denial, and Disabled on each device.

This guidance builds on [player capabilities](https://github.com/eslutz/Blockiverse-VR/blob/main/docs/architecture/player-capabilities.md) and [ADR 0007](https://github.com/eslutz/Blockiverse-VR/blob/main/docs/adr/0007-self-hosted-dedicated-server.md). The implementation agent owns the profile format, interface, and persistence design. Cross-device claims to existing records and online identity services remain separate product decisions.
