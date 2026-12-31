# Quest social sessions

Implementation notes for [#317](https://github.com/eslutz/Blockiverse-VR/issues/317) • 2026-12-13 • Disabled by default

**December 14 update.** Meta lists both Deep Linking and Invites as Active.
The [destination and remaining checks](../../release/compliance/meta-access-review.md#before-enabling-invitations)
are separate. The destination is unsubmitted and the first private Beta
keeps the invitation feature off.

A host who chooses **Invite on Quest** can invite another headset on the same network.
The recipient sees the destination and a confirmation before leaving their current world.
The host screen says **Same Wi-Fi required**.
Keep **Find LAN games**, direct address entry and self-hosted servers independent of Meta availability.
Cross-network invites require a separately approved way to reach the host.

## Using the gated build

Only a Quest Android build with the scripting symbol `BLOCKIVERSE_QUEST_INVITES`
installs the SDK adapter. Keep this off in production until the checks below pass.
The existing profile grants alone do not establish invite access.

Host a LAN game, then open **Pause → LAN Multiplayer** and choose **Invite on Quest**. The
native picker opens after Meta accepts the presence update. **Stop invites**
withdraws it. Filling the session or suspending the app also ends advertising.
Choose Invite again when ready. The next invitation uses a fresh reference.

On the other headset, open Multiplayer within 90 seconds of receiving the
invitation. If already connected, save and exit normally first. No intent
automatically ends play. Check the address shown and select **Join invite**
or **Decline**. Manual LAN controls remain available. A new intent supersedes
the previous one. A fresh beacon is required even after a cold launch.
The timer starts on receipt because the SDK does not attest the send time.

The host retains its v1 LAN beacon and sends a signed v2 packet with a
32-character random lobby ID while advertising. Both use the existing join
code. The observed UDP address and advertised port go through normal LAN
admission. A matching token alone never opens a connection. Party voice
and recipient selection remain under Quest control.

## Transport and discovery

| Option | What it provides | Trade-off for Blockiverse | Recommendation |
| --- | --- | --- | --- |
| Current NGO and Unity Transport over LAN | Local discovery, direct address entry, host validation and deterministic synchronization | Broadcasts can be blocked by client isolation. An invite alone cannot cross NAT. | Keep as the baseline and fallback. |
| Unity Multiplayer Services, Lobby and Relay | Lobby membership and discovery, a Relay allocation for transport across networks | Requires service authentication, data review and an operating budget. Relay adds a regional hop. A replacement host would still need the authoritative world, inventory, tick and permission state. | Evaluate later for an opt-in internet mode. End a match on host loss until explicit state migration is proven. |
| Meta P2P or NetSync | Legacy P2P was deprecated in 2023. The Platform 210 NetSync client exposes connection, session and voice operations. | NetSync supplies no equivalent of the existing arbitrary reliable and unreliable UTP payload channels. Porting the simulation and admission protocol would add work without solving discovery. | Exclude from the transport plan. |
| Meta Destinations, Group Presence, native invite panel and app deep links | Quest-native invitations and a way to deliver join intent to a running or newly launched app | Requires permission review and a separate way to resolve and reach a live host. | Select this discovery layer over the existing connection and authority path. |

See [Unity sessions](https://docs.unity.com/en-us/mps-sdk/sessions-overview), [Relay limits](https://docs.unity.com/en-us/mps-sdk/relay-limitations), [session host migration](https://docs.unity.com/en-us/mps-sdk/session-host-migration), [Meta P2P status](https://developers.meta.com/vr/documentation/unity/ps-p2p/) and the [NetSync 210 surface](https://developers.meta.com/vr/reference/platform-unity/v210/class_oculus_platform_net_sync/).

## Host and guest flow

1. Keep the feature off by default. Enable it only after portal approval, successful entitlement, a live eligible age result, connectivity and explicit host opt-in. The host must be listening with available slots, a loaded world, and a current permission policy.
2. Define a multiplayer Destination with proposed API name `blockiverse_coop`. Generate a fresh random opaque session reference for each hosting session. Advertise it through a versioned LAN discovery extension and `GroupPresence.Set` with the destination, lobby session ID and joinability. Omit match IDs for a single continuous world. Publish no IPs, names from saves, join secrets, player IDs, persistent identity keys, proof nonces or world seeds in the reference or link.
3. Offer `GroupPresence.LaunchInvitePanel` only after the presence update succeeds. Let Quest display recipients. Keep the in-game roster limited to already connected players. Do not fetch followers, party members or a social graph. Leave voice entirely to Quest party chat.
4. Register join and leave intent callbacks once. At cold launch use `ApplicationLifecycle.GetLaunchDetailsRequest()`. Handle foreground intents with `GroupPresence.SetJoinIntentReceivedNotificationCallback`. Coalesce duplicate deliveries, bound the input, accept only the configured destination and valid opaque references, discard stale requests, and recheck eligibility on resume. Ignore arbitrary URI targets.
5. Resolve only against fresh, compatible LAN beacons. Match the session reference and use the observed packet source. Zero matches, ambiguous matches, expiry or blocked broadcasts return to manual joining with an explanation. A discovery match grants no trust or membership. Never probe addresses from links.
6. Confirm before switching worlds. Save and leave the current session through its normal path. Cancel the switch on a failed save. Recheck capacity and protocol, perform normal approval, join challenge, access-list review, inventory restoration and initial snapshot. Apply the same validation to world edits, item transfers, reach and pose streams. A revoked invite cannot bypass a ban.
7. Mark the session unavailable when full, suspended or closing. Clear presence on opt-out, leave, loss of eligibility or disconnect. Rotate the reference on restart. A failed clear must still invalidate the previous reference locally. Use a bounded retry on service recovery. Keep LAN play running throughout.

The [Destinations documentation](https://developers.meta.com/vr/documentation/unity/ps-destinations-overview/), [invite implementation](https://developers.meta.com/vr/documentation/unity/ps-invite-implementation/) and [Platform 210 Group Presence API](https://developers.meta.com/vr/reference/platform-unity/v210/class_oculus_platform_group_presence/) describe the platform side.

## Portal and disclosure work before enabling

| Scope | Data Use Checkup features | Treatment |
| --- | --- | --- |
| Existing Mixed Ages check | User ID, User Age Group | Verify the app's age certification. Request a category per online session. Keep age local. |
| Existing avatar lookup | User ID, User Profile, Avatars | Confirm **Use Avatars** purpose, app ID, tester access and release channel. |
| Proposed destination and invite panel | User ID, User Profile, Deep Linking, Invites | Declare invitation and destination use. Configure the destination and deep-link handling for the Quest app ID. Exercise cold and warm launches on an approved channel. |
| Excluded expansion | Followers, Parties, Matchmaking, Blocked Users | No app-managed follower chooser, party enumeration, matchmaking or platform block-list retrieval. Review permissions again before adding these. |

Client entitlement checking itself needs no additional DUC grant. Recheck the [DUC feature table](https://developers.meta.com/vr/resources/publish-data-use/), [avatar setup](https://developers.meta.com/vr/documentation/unity/meta-avatars-app-config/), [entitlement requirements](https://developers.meta.com/vr/documentation/unity/ps-entitlement-check/) and [age policy](https://developers.meta.com/vr/documentation/unity/ps-get-age-category-api/) before promotion. This is a proposed request list. No approval or dashboard changes are implied.

- Child, pending, cached-only, unknown, failed or offline age results keep local proxies and ordinary LAN. Hide invite, presence and profile actions. No public discovery or automatic joining. An identity-required server can decline a connection without a verified profile.
- For live teen results, preserve platform restrictions and parental settings. Require affirmative opt-in and confirmation. Expose only the native panel if permitted. For adults use the same private defaults.
- Before enabling, update the website, in-app privacy link, Store social-feature and age disclosures, Data Use Checkup purposes, and data-safety checklist. Describe user IDs and profile data, recipients, destination, opaque lobby reference, joinability, invite delivery, platform handling, the LAN-only limit, expiry, deletion and opt-out. Discard app-side intent data on completion or expiry. Collect no contact list, message body or microphone audio. Revisit retention and processors separately before introducing UGS or an internet directory.

## Two-headset acceptance plan

Use two Quest 3/3S devices running the same approved build and separate permitted test accounts. Record build, device model, OS, expected and observed result, and redacted timing. Leave identifiers and invite contents out of captures.

| Exercise | Pass condition |
| --- | --- |
| Both headsets on one LAN. Invite from A with B closed, then repeat with B already running. | B confirms once, lands in A's world, and observes the same block change and inventory update. Both can still use party chat. |
| B declines while playing. Retry during an unsaved world and simulate a failed save. | B stays in the original world without loss. A sees no phantom player. |
| Fill, pause, resume, opt out, close and restart A. Deliver a duplicate or old intent to B. | Joinability follows actual readiness. Old references expire. One successful connection at most. |
| Use a different network, isolated Wi-Fi, incompatible game, wrong secret or banned account. | The join fails with a useful reason. No personal snapshot or avatar stream is exposed before admission. |
| Disable Meta services, delay age resolution, test child and restricted teen accounts, deny entitlement. | Restricted options stay hidden. Existing LAN and offline saves remain usable. No automatic retries that switch worlds. |
| Disable invitations entirely and repeat direct LAN join and disconnect. | Manual entry, beacon discovery and reconnect still work. Quest handles voice without in-game audio capture. |

These tests remain pending until the feature is promoted and two headsets are available.
