# Blockiverse · Meta access request for owner review

**Draft only, December 13, 2026.** Confirm the declarations below before adding
features to the [Data Use Checkup](https://developers.meta.com/vr/manage/applications/1176905668835795/data-use-checkup/).
Meta requires a separate data-policy agreement on each add form. No agreement
was made and no request, recertification or destination was submitted.

## What the game needs

The live dashboard lists User ID, User profile, User age group and Avatars as
active. Keep all four. The two requested additions support an optional Quest
invitation flow behind `BLOCKIVERSE_QUEST_INVITES`. Keep that symbol off for
the first private beta. Channel invitations are separate.

| Capability | Grants and implementation |
| --- | --- |
| Solo, local saves and settings | No extra platform feature. The [runtime](../../Assets/Blockiverse/Scripts/MetaPlatform/BlockiverseMetaPlatformRuntime.cs) starts the SDK and checks app ownership on Quest. A failed check disables profile features and shows an access notice on the title screen. Offline solo play remains available. |
| Mixed Ages | User ID and User age group. Profile access requires live eligibility and entitlement. A cached age alone never grants access. |
| Eligible avatar and player identity | User ID, User profile and Avatars. Keep the fallback character for unavailable credentials, restricted players, delays and failures. |
| LAN and direct joins | No Meta matchmaking, rooms, followers, hosted transport or device ban service. An optional [server proof](../../Assets/Blockiverse/Scripts/Server/BlockiverseMetaIdentityValidator.cs) validates a one-time identity nonce. It does not check purchases or query server-side store entitlements. |
| Invite another player on the same network | User ID, User profile, **Deep linking** and **Invites**. The [adapter](../../Assets/Blockiverse/Scripts/MetaPlatform/QuestInvitePlatform.cs) uses Meta's picker. The game does not display or retrieve a list of followers. |
| Voice and reporting | Players can use Quest party chat outside the app. No in-app voice, Parties API or microphone access. Reports use Meta's encrypted reporting service. |

This scope follows [Meta's feature table](https://developers.meta.com/vr/resources/publish-data-use/),
[grant requirements](https://developers.meta.com/vr/documentation/unity/ps-requirements/)
and the [Unity v210 GroupPresence API](https://developers.meta.com/vr/reference/platform-unity/v210/class_oculus_platform_group_presence/).
Only add further access if the game actually starts using the corresponding services.

## Proposed Deep linking answer

Select **Use Destinations, Group Presence and App Deep Linking** and
**Enable users to invite others**.

> Blockiverse uses a co-op destination and a random lobby reference so a player who accepts a Quest invitation can find the intended game on the same local network. On launch or while running, we check the destination and match the reference to a single nearby host with space. The player sees the host and chooses whether to join. The link never connects automatically or replaces an open world. Invitations expire locally 90 seconds after receipt and can be declined. The game does not send the host address, join code or save name to Meta in the invitation. We need this permission to identify the requested destination and session.

## Proposed Invites answer

Select **Enable users to invite others**.

> An eligible host can choose Invite on Quest from the multiplayer menu. Blockiverse marks the local session joinable with its co-op destination and a random reference, then opens the Quest invite panel. Meta handles choosing recipients and delivering invitations. The game does not fetch or store a friends list. Recipients must be on the same local network and pass normal host admission. Hosts can stop inviting. When the game fills, the host suspends play or hosting ends, we stop advertising the invitation and request that Meta clear presence. This access lets players choose a nearby game without typing the host address. Manual LAN play remains available.

## Proposed destination

The [destination form](https://developers.meta.com/vr/manage/applications/1176905668835795/platform-services/destinations/)
offers **Submit for Review** as its only save action. Its approval is a separate
decision. No public discovery or event promotion is intended during development.

| Field | Proposed entry |
| --- | --- |
| Display name | Local co-op |
| API name | `blockiverse_coop` |
| Description | Join a shared Blockiverse world on the same Wi-Fi. Open Multiplayer to check the host and confirm the invitation. |
| Audience | Developers only for initial integration. Revisit for testers after the approval and validation steps. |
| Deeplink type | Keep disabled until the app handles the selected route. An arbitrary destination link without a valid local session cannot join a world. |
| Deeplink message | No private data or address. The handler reads the destination API name and lobby session ID, not a custom payload. |
| Minimum and maximum group launch | Leave blank. The game does not launch groups from events or parties. |
| Image | Review `Store-Draft/Blockiverse-Local-Coop.png` in the private review folder. It is a 2560 × 1440, 24-bit PNG from a [staged two-player building session](../testing/quest-modernization.md#co-op-building-and-avatar-handoff). No destination image has been submitted. |

## Before authorizing submission

- Review the [public policy](https://blockiversevr.com/privacy/) and [data map](data-and-safety.md)
  against the planned build. Include the optional invitation flow, transmission of
  the opaque reference to Meta and nearby peers, hosting, retained saves, deletion
  contacts and reporting. Confirm the contact mailbox is monitored.
- Verify each existing grant's purpose and the remaining organizational data
  handling answers. Review Meta's terms and Developer Data Use Policy on the
  actual forms. The dashboard labels the supporting screenshots optional.
- Check the [invitation scenarios](../plans/quest-social-sessions.md) before
  enabling the gate. A DUC approval cannot prove successful delivery, access
  for a particular user or a working destination. The Store submission,
  channel promotion and tester enrollment remain independent actions.
