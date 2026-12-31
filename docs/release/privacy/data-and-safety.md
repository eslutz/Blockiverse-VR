# Data Use and Safety declarations

Use this inventory to review the exact release build in the Meta Developer Dashboard. The
[public privacy policy](https://blockiversevr.com/privacy/) lives in the website repository.
Publish the matching policy before submitting changed data flows for review.

The [December review](../../validation/release-acceptance.md) recorded active User ID,
User profile, User age group and Avatars grants. The initial beta keeps
`BLOCKIVERSE_QUEST_INVITES` off. See [the separate draft request](../compliance/meta-access-review.md)
before enabling the optional invitation flow. Enrollment emails are controlled
by the private release channel.

## What the game handles

| Information | Where it goes | Purpose and retention |
| --- | --- | --- |
| App ownership and user age category | The client requests platform results from Meta. The game does not ask for a birthdate. | Entitlement and feature eligibility. The game checks both age signals when available. It may cache the broad category and time locally. Neither teen band is stored separately. Cached data cannot authorize profile use. |
| Horizon avatar ID and pose stream | Eligible clients use the signed-in user ID with Meta. The session host can relay the ID and avatar movement to admitted peers. | Render avatars. The game uses short-lived stream buffers. The in-world mirror uses a local copy. |
| Identity proof | An identity-required session receives the Meta user ID and a one-time nonce. The dedicated server validates them with Meta over HTTPS. | Join authorization. The server can keep access and ban records. Keep the app secret on the server. Never include it in a client or diagnostic bundle. |
| Head, controller and body motion | Tracked locally. Multiplayer peers share head and hand poses and equipped item state through the host, including when fallback characters are used. In Swing mode the host receives the striking hand, current and preceding contact positions, face normal, stroke group, target and equipment for validation. | Movement, interaction, reach and remote presentation. Unfinished swing progress expires after 1.25 seconds. The game saves the outcome. Optional development traces can contain derived motion. |
| Network addresses and discovery | A LAN host advertises a sanitized device name, port and player counts. The source address is visible on the LAN. Players may also connect to a self-hosted server outside the LAN. | Discover and join a game. Discovery entries expire. A connection may also create an address bookmark or host-side log. |
| Reconnect identity | A locally generated identifier and credential travel to the host. World saves store a derived lookup key for returning players. Older player files and backups can contain bearer credentials. | Restore inventories and manage access. Protect world directories and backups. Clearing local app data loses the credential. |
| Server bookmarks | Up to 16 recent entries in local app storage can contain address, nickname, join time, transport settings, pinned certificates and a room secret. | Reconnect after admission. A remembered room secret is plaintext under [ADR 0007](../../architecture/decisions/0007-self-hosted-dedicated-server.md). The challenge sends a response computed from it. Players can turn off **Remember room passwords** in LAN Multiplayer and confirm to clear the saved passwords while keeping the server list. Use a separate room password. |
| Worlds and inventories | Single-player saves stay local. Multiplayer actions and state travel to the host. Shared state goes to other players. Hosts can persist world, environment, station, container and player records. | Gameplay, saves and reconnect. The host controls its own files, logs and backups. |
| Preferences | Local app storage | Journal theme, mining mode, comfort, controls, sound and texture choices persist until reset or app data removal. |
| Player reports | Players can use Meta’s encrypted reporting form. The developer reviews reports in the restricted inbox. | Moderation and follow-up. Verify access, retention and deletion procedures in the reporting dashboard. Keep reports out of public issues. |
| Diagnostics | Device or host logs. Players can voluntarily send support materials. | The Quest build disables Unity engine diagnostic data collection. The game has no automatic log upload. Review Meta services separately. Redact identifiers, addresses, room secrets, tokens and app credentials before sharing. |

## Access and deletion

Players can clear app storage or uninstall to remove device data. This can lose saved worlds
and reconnect access. Operators control retention and deletion of their own server files.
Players should contact the host for host-side copies, Meta for platform records and the
support contact on the public policy for files sent to the developer.

Children, unknown or pending age results, offline-only results and failed eligibility checks
use fallback avatars and skip signed-in proofs. Base offline and LAN play remain available.
A server that requires verified identity can refuse the join. The current game offers no
in-app voice or text chat. Quest party chat is a separate platform feature. There is no
in-game advertising, advertising ID use, precise location feature or third-party analytics
integration in gameplay code. Meta and Unity platform services have their own data handling.

The signed game uses authored dialogue, local playback and optional captions.
It does not request microphone access or connect to a model. Verify the
release manifest and packaged content on every build. The separately
installed, opt-in voice development pilot is outside this declaration.

## SDK and build settings

[Unity 6.7 changed how diagnostics work](https://docs.unity.com/en-us/engine/6000.7/manual/upgrade-guides/upgrade-guide-unity67).
A cloud-linked project can enable collection on upgrade even if the old
project flag was off. Check the [active Android profile](../../validation/automated-testing.md#android-diagnostic-collection)
for each candidate, including builds from fresh CI workers.

[Meta Core adds a project identifier](../../../Packages/com.meta.xr.sdk.core/Editor/OVRManifestPreprocessor.cs)
to the Android manifest under `com.oculus.telemetry.project_guid`.
Copies of the same build share this value. Its presence does not establish
which platform events Meta receives. Review platform data handling separately
from the game's own logs and the [optional invitation request](../compliance/meta-access-review.md).

## Release checks

- [ ] Before enabling Quest invites, confirm Deep Linking and Invites, configure
  `blockiverse_coop`, and review the [draft disclosure](privacy-policy.md) for the
  public policy, store listing and age declarations. No in-game party audio is captured.

- [ ] Compare the candidate against Meta's [platform requirements](https://developers.meta.com/vr/documentation/native/ps-requirements/), [data handling questions](https://developers.meta.com/vr/resources/data-handling-questions/) and [Data Use Checkup](https://developers.meta.com/vr/resources/publish-data-use/). Recheck the active age signal, entitlement, avatar and user ID grants, including failure states.
- [ ] Recheck the **signed release APK** for permissions. Only internet and network-state access are expected. Exercise Quest system keyboard, playback, LAN, TLS and avatars without a microphone prompt.
- [ ] Confirm the public policy and deletion path are live. Do not promise confidentiality on unencrypted sessions. Advise players to join trusted hosts and select encryption on servers that support it.
- [ ] Verify SDK telemetry, crash reporting, platform data categories, store audience and retention with the actual organization and build settings. Review [the social session proposal](../../planning/active/quest-social-sessions.md) again **before** enabling any new social feature.
