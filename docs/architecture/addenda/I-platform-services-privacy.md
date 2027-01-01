# Blockiverse architecture plan — Addendum I

**Platform services, privacy, and account restrictions** · Revised January 1, 2027

Companion to Sections 2, 5–7, and 9 of the *Blockiverse architecture plan* and Addenda A, D, F and K. This addendum defines how the game decides which platform features a player can use, what information those features may share, and what happens when access changes.

## The decision

**Evaluate access separately for each capability.** Selecting a Meta avatar, inviting a Steam friend, using a microphone, joining a server, and recovering an inventory are independent decisions. Approval for one grants no authority over the others.

Keep the native avatar, local saves, and ordinary LAN play independent of optional social services. Preserve required storefront ownership checks and operator-selected admission rules. Do not introduce a Blockiverse account system, hosted identity service, central player directory, or developer-operated backend.

## Ordinary Quest play

Check the two experiences in order. First, open an existing solo world and complete an authored resident interaction with social features unavailable. Then have a second authorized headset join a LAN world through local discovery or manual entry. Test with distinct players, including a restricted profile permitted to play. Preserve the native appearance, ordinary gameplay and captions in both cases.

A microphone, Meta avatar, social invitation and private dialogue pilot are unnecessary for either experience. Follow the permissions of the actual build. A build with no microphone feature must not request microphone permission. For builds that include Addendum A or K, verify the signed package, validation rules, purpose explanation, actual data flows and published disclosures together. Keep permission optional for gameplay.

On a profile change, stop the prior player’s live activity and remove access to their settings, world list, remembered secrets, invitations and cached permissions from the active session. Preserve the rightful player’s stored data. Resolve required permissions again before resuming. Neither headset should reveal the other player’s eligibility category.

For Windows and SteamOS, keep desktop startup and local gameplay independent of optional social and synchronization services. Preserve required ownership checks in the relevant distribution channel. A failed invitation or absent storefront overlay should affect only the feature that uses it.

## Four questions for any integration

| Question | Who answers it | What the answer controls |
| --- | --- | --- |
| Is this build or feature available to the player? | The relevant storefront and client adapter | Apply ownership and entitlement requirements at the scope the platform requires. |
| May the current account use this service? | Current platform eligibility, parental restrictions, and Blockiverse policy | Decide separately whether profile lookup, social invitations, presence, or identity proof is permitted. |
| May this device supply the input? | The operating system and the player’s choice for that feature | Limit access to the approved purpose. Recheck when the active player or permission changes. |
| May this player enter, recover a record, or perform an action? | The local solo game, LAN host or dedicated server under the world’s rules | Enforce membership, compatibility, inventory ownership, roles, and gameplay permissions. |

If a required answer is missing, withhold the affected capability and explain what remains available. For example, losing access to a friend picker should leave an existing LAN game running. Never route a rejected request through a different provider to obtain the same restricted data.

## Shared headsets and restricted accounts

Consider two family members taking turns on one Quest. The first player can use a Meta avatar and send invitations. The second player uses a restricted profile. End the first player’s presence, clear their active profile references and pending invitations, and resolve the new account’s permissions before requesting any personal data. Keep saved choices associated with the correct local player. A cached result cannot authorize another person’s profile. Recheck Addendum A’s animation choice and Addendum K’s independent voice choice even if the device still grants the application microphone access. Release capture and clear media buffers before switching players.

Preserve the project’s current Quest policy for Meta profile features. Require ownership and a current eligible Teen or Adult result. A child, unknown, offline, or cached-only result uses the native Blockiverse character. Skip restricted lookups, publication of Meta identifiers, and requests for other players’ Meta avatars. Keep native appearance editing and eligible LAN play available.

Apply each platform’s own restrictions through its adapter. Do not transfer a Quest age result to a Steam account or infer age from a display name. Share only the availability decision needed by the interface. Never publish age categories or parental status to other players.

## Voice eligibility on a private server

**Admission, identity and voice permission are three decisions.** An operator can restrict a world to invited friends and still lack evidence that a given account may use voice. Neither a party invitation, a room secret, a microphone grant nor avatar eligibility authorizes in-game speech. An operator can narrow access but cannot waive a player’s restrictions.

| Evidence at the time of use | Initial Blockiverse policy |
| --- | --- |
| Current, verified account and positive voice eligibility under applicable platform, region and parental rules | Allow the player to opt in on a qualifying private server. Recheck the speaker and every recipient. Apply blocks before forwarding. |
| Child, under 13 or parent-managed account | Disable network voice in both directions for the initial release. Reconsider only after applicable authorization, platform protections and enforcement are implemented and reviewed. |
| Unknown, expired, offline, contradictory or client-asserted eligibility | Withhold sending and receiving. Preserve permitted gameplay, native appearance and separately eligible local animation. |
| Permission revoked, player blocked or world voice disabled | Stop the affected routes immediately and clear pending audio. A block suppresses both directions between the pair. A personal mute suppresses incoming playback from that speaker. |

On Quest, use [Meta’s age-category API](https://developers.meta.com/vr/documentation/unity/ps-get-age-category-api/) and available parental or communication restrictions as applicable. Follow the current [age-group and youth requirements](https://developers.meta.com/vr/resources/age-groups/). Evaluate teen restrictions separately. A Teen or Adult result by itself cannot grant voice. Do not assume a client age result is verifiable by an independently operated server.

**Open implementation decision.** Identify a supported way for the server to verify a current, narrowly scoped voice decision bound to the authenticated participant. Keep raw birth dates, age categories and family details out of the voice protocol. Treat local lip sync as a separate capability. The lack of network voice permission alone does not bar an otherwise eligible player from using it. Do not expose privileged credentials to operators as a shortcut. If a platform cannot supply trustworthy evidence through an approved design, leave its voice capability disabled. A prototype can use controlled test identities. No custom parental dashboard or central Blockiverse service is assumed.

Review the [COPPA definitions](https://www.ecfr.gov/current/title-16/chapter-I/subchapter-C/part-312/section-312.2) and [parental consent rule](https://www.ecfr.gov/current/title-16/chapter-I/subchapter-C/part-312/section-312.5) for the actual release. An audio file containing a child's voice falls within the definition of personal information. The narrow exception in §312.5(c)(9) covers responding to a specific request under strict limits, including no disclosure. Do not rely on it for conversations relayed to other players. Private membership does not establish verifiable parental consent.

Before production, review audience, actual knowledge, operator roles, transient relay, third-party disclosure, derived motion, retention and jurisdiction with qualified counsel and the applicable platform teams. Determine what notices, authorizations and parental controls are required. The restrictions above are product safeguards. They do not establish legal compliance.

## Behavior when services change

| Capability | Normal behavior | If unavailable or restricted |
| --- | --- | --- |
| Meta avatar | Use the player’s preference where the sender and viewer are eligible. | Stop restricted data flows and show the saved native character. Keep the player’s place in the world. |
| Meta and Steam invitations | Use each platform’s native picker and confirm the intended destination under Addendum F. | Withdraw stale presence and leave permitted LAN discovery and direct server joining intact. |
| Dedicated server identity | Apply the operator’s declared policy. A server may require a verified Meta identity. | If the proof cannot be provided, explain why that server cannot admit the player. Preserve its access rules and offer other eligible sessions. |
| Facial animation | Follow Addendum A’s Automatic or Disabled setting independently of voice. | Declining animation or revoking an input it uses saves Disabled. A temporary interruption preserves Automatic and lets the face rest. |
| Microphone | Explain the installed uses before requesting system permission. Start only for an approved purpose. | On OS denial or revocation, turn Voice Chat off, release the device and clear samples. Never prompt repeatedly or disable ordinary play. |
| Private-server voice | Require Addendum K’s protected session, current eligibility, separate player opt-in and permitted routing. | Disable unavailable routes. A voice-only failure leaves gameplay and permitted avatar motion intact. Never fall back to plaintext or another service. |
| Achievements, if adopted | Report eligible events to the active storefront after gameplay confirms them. | Keep progression in the world. A missing, delayed, or duplicate platform result cannot grant or remove items. |
| Cloud saves, if adopted | Limit the service to deliberately selected portable data under Addendum D. | Keep local play available. Preserve conflicting copies for a player decision. Never silently merge inventories or replace an operator’s world. |

Native Steam invitations remain part of the planned Steam integration. They do not block early handheld gameplay checks. Achievements and cloud synchronization remain future product choices. Installing a storefront SDK does not authorize linking Meta and Steam identities or uploading a world.

## Keep data with its owner

**On the device.** Store preferences, native appearance, solo worlds, and saved destinations under the appropriate local profile. Let players clear remembered room passwords independently of their server list. Explain when clearing local data could remove a world or the credential needed to recover a pack. Exclude credentials, permission decisions, and cached account data from portable character exports.

**In a multiplayer world.** Other players need visible actions, equipment, and permitted pose information. The authority separately handles addresses, admission, inventory, and world records. Keep those purposes distinct. A Meta identifier supplied for avatar rendering cannot serve as verified admission. A player-operated server controls its own saves, administrative records, logs, and backups. Clearing a client bookmark does not delete those records.

**Local motion.** Use microphone samples on-device for lip sync. Share only transient expression values with eligible peers. Explain that mouth movement may reveal speech activity even while muted. Keep expressions out of saves and analytics. Respect external microphone routing. Keep private NPC voice pilots and their consent, packaging and data handling separate.

**Player speech.** Explain that the private operator relays compressed speech to eligible participants, who may include people the speaker does not know. Transport encryption protects each connection. The relay can access encoded audio and recipients can hear it. Never promise confidentiality from the operator or other participants. The supplied software uses bounded transient buffers and never captures a conversation for storage, transcription, moderation evidence, analytics or training. Document any separately retained block settings, moderation records or administrative metadata, their owners and deletion policy.

**Safety controls.** Provide immediate mute and block actions under Addendum G. Keep a reporting route accessible even when voice is disabled. Test the [Quest reporting requirement](https://developers.meta.com/vr/resources/vrc-content-3/) through the Meta button in both LAN and dedicated multiplayer. Confirm that a submitted report reaches the intended restricted review channel. Do not attach voice samples or automatic transcripts. Explain the separate roles of the world operator, platform and developer.

**For diagnostics and reporting.** Keep routine diagnostics local and preserve the current policy of no automatic game-log uploads. Use voluntary, redacted support exports. Exclude secrets, private messages, voice, raw tracking data, identifiers, and addresses from shared diagnostics. Keep player reports in the appropriate restricted reporting channel. Explain which requests the player can resolve locally and which require a server operator, platform provider, or the developer to act. Review any proposed analytics or new external data collection separately, including collection performed by an SDK.

## Project responsibilities

- **Client, MetaPlatform, SteamPlatform, and device adapters** resolve the current service and account state. Invalidate previous decisions when accounts change, permissions are revoked, or the game resumes.
- **UI and presentation** explain restrictions privately, avoid repeated prompts, and provide permitted alternatives. Use the same decisions for menus, shortcuts, mirrors, and remote avatars.
- **Networking, Server, and Persistence** enforce admission and world ownership independently. Preserve operator controls and keep local, server, and platform records separate.

Keep the [Meta access review](../../release/compliance/meta-access-review.md), [data inventory](../../release/privacy/data-and-safety.md), [privacy disclosures](../../release/privacy/privacy-policy.md), and [server documentation](../../engineering/server/security-posture.md) aligned with the features each build actually ships.

Update the local microphone disclosure when animation ships. Before voice ships, also disclose the relay, potential recipients, account checks, mute and block effects, reporting and data handling. Verify each feature independently on the release artifact. Record future Steam data flows separately. Changes to data collection, account linking, or eligibility rules return to the project owner for review. The implementation agent owns SDK integration, storage mechanisms, and validation within these boundaries.

## Local structure designs · Addendum N

Treat the local [Creative design library](N-structure-templates.md) as private content under the active local profile. Scope listing, thumbnails, editing and deletion to that profile. On a shared headset, clear the prior profile's previews and selection when the active user changes. Deleting a design leaves its previously placed blocks in their worlds.

Export only approved block data, local relationships and authoring metadata. Exclude account identifiers, world coordinates, inventories, people, quest state and external references. Keep user-entered names, file paths and previews out of routine diagnostics. Version 1 has no publishing, automatic sharing or cloud synchronization. A future community catalog requires its own review of permissions, moderation and content distribution.
