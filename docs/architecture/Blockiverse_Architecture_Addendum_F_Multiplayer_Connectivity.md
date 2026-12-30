# Blockiverse architecture plan — Addendum F

**Multiplayer connectivity and native invitations** · Revised December 29, 2026

Companion to Sections 2, 3, 6, and 7 of the *Blockiverse architecture plan* and Addenda B–E. This addendum defines the supported ways to host, find, and join a world. It excludes global join codes, third-party gameplay relays and direct internet hosting from a player’s game client. Addendum K allows the private dedicated authority to forward speech within its own world.

## The first multiplayer experience

**One Quest hosts. One Quest joins on the same LAN.** Test with a Quest 3 and a Quest 3S, each running a compatible build under its own eligible player profile. The pair needs no separate server, internet matchmaking service, social invitation or microphone. Let a solo session start independently of LAN discovery.

1. **Host deliberately.** Identify the headset that owns the hosted save. Explain that sleeping or closing it interrupts the other player. Use a separate hosted slot. A fresh headset-hosted game defaults to Survival. A compatible hosted save retains its mode. Preserve incompatible saves even if the owner chooses a separate new world.
2. **Find the game.** Prefer local discovery. Show enough information to distinguish the intended host and whether the session has room. Offer manual local address entry if discovery traffic is filtered but direct communication still works.
3. **Join deliberately.** Confirm the destination, apply the normal access and compatibility checks and wait for the current world, mode and personal inventory. Explain a full, stale, unreachable or incompatible session with a relevant next action. A failed join must not replace local saves.
4. **Play together.** Build a shelter, exchange supplies through storage, walk out of sight and return. A guest’s controller feedback stays responsive while the host decides edits. A rejected placement preserves the selected item. If the host closes, stop guest edits and offer rejoin.
5. **Return together.** Repeat from the saved destination after the host reopens the world. Reverse the hardware roles in a separate world. Exercise the same steps with optional social features unavailable and with a permitted restricted profile.

A network that prevents devices from reaching one another will also block manual joining. Explain the difference between an empty discovery list and an unreachable host. Avoid suggesting that the player expose their headset to the internet.

For an existing Creative hosted world, verify guest placement and undo of the guest’s own accepted edits. Keep time and environment controls with the owner. Region operations and clipboard tools remain solo-only. Follow the [capability rules](https://github.com/eslutz/Blockiverse-VR/blob/main/docs/architecture/player-capabilities.md) when the mode changes between sessions.

## Supported connection paths over time

**Support LAN games and player-operated dedicated servers only.** Preserve a common LAN path as new clients gain multiplayer support. Friends in different households can meet on a dedicated server that a player or community operates and makes reachable to them.

| Session | Who runs the world | How players join | What keeps it available |
| --- | --- | --- | --- |
| LAN game | One player’s headset, handheld, or computer | Find the game on the local network, enter its local address, or accept a supported native invitation | The host keeps the game running and reachable on the LAN. |
| Player-operated dedicated server | A separate headless Linux process under the operator’s control | Connect directly using the server’s address or hostname and port, or select a saved server | The operator keeps the server and its world storage available. Players can come and go independently. |

Both paths use the existing Netcode for GameObjects and Unity Transport foundation. Keep a single world authority, common player representation, and shared gameplay rules for Quest, PC VR, Steam Frame, handheld, and desktop players. A Steam Frame stream connects a headset to the computer running the game. It has no effect on which multiplayer connections that computer can make.

## LAN games

Keep **Find LAN games** and manual local address entry usable offline. Discovery should work across supported platforms. If a network blocks discovery traffic but still allows devices to reach each other, a player can enter the host’s local address.

When mixed-device play is ready, a Quest player and a Steam Deck player on the same home network should be able to share a world even with different friends lists. Neither needs to link accounts, exchange a cloud-issued code, or use a platform invitation.

Limit player-hosted games to the LAN. Do not offer an internet hosting mode, publish a host’s public IP address through platform presence, or direct players to expose the game client through their router. If friends on separate networks want to play together, point them to a reachable player-operated dedicated server.

## Which connections can carry voice

**A dedicated server can offer voice only when the operator restricts membership and enables it for the world.** A headset hosting another headset remains a LAN game even if both players are authenticated friends. A private dedicated process running in the same house uses the dedicated rules. Session type comes from the connection architecture. No LAN advertisement, saved server name or invitation can upgrade it.

Keep one capability decision in session setup. Solo and player-hosted LAN sessions select Addendum K’s disabled voice transport and reject incoming audio. A capable dedicated server negotiates optional voice only with admitted, eligible peers on authenticated, encrypted connections. Apply Addendum I’s account restrictions to both directions. A missing proof or disabled setting removes voice without weakening the world’s admission rules.

Start with separate mono Opus streams on the existing Unity Transport connection. The operator’s process checks each route and forwards encoded frames. It never mixes or stores them. No extra public port, hosted voice service, matchmaking system or Blockiverse account is required. Never route a player through a second service automatically if voice fails.

## Direct Meta and Steam invitations

Native invitations are optional entry points. A working Quest-to-Quest session through discovery or manual entry is the near-term goal. Validate Windows and Deck solo play independently of their eventual multiplayer integrations.

**Include direct Steam friend invitations when Steam support ships.** Give Steam players the same invitation flow planned for Quest. A host invites a friend through the platform, the friend reviews the proposed session, and Blockiverse uses the normal join flow after confirmation.

| Platform | Invitation experience |
| --- | --- |
| Meta Quest | Preserve the existing [Quest social session design](https://github.com/eslutz/Blockiverse-VR/blob/main/docs/plans/quest-social-sessions.md), including account eligibility, same-network discovery, and its separate release controls. |
| Steam | Use [native Steam friend invitations](https://partner.steamgames.com/doc/api/ISteamFriends#InviteUserToGame) wherever the Steam client integration supports them, including desktop, Deck, Machine, and VR. Handle invitations received during play and when launching the game. |
| Mixed platforms or unavailable social features | Use the same LAN discovery and direct server paths. No shared friends list or Meta-to-Steam invitation bridge is required. |

The platform delivers the invitation. Blockiverse determines whether the intended session is reachable. For a LAN game, match the invitation to a current local host before offering to connect. A Steam friend across town can receive an invitation and still be unable to reach that LAN game. Explain the local-network requirement and leave the current world intact.

For dedicated servers, direct address entry and saved servers remain the standard route. Where a native invitation can refer to an operator-approved server destination, it may open the same confirmation screen. It cannot make a private server reachable or require the operator to sign in to Meta or Steam. Do not add a directory or expose private connection details to support server invitations.

An invitation never joins automatically, closes an active world, grants membership, or changes a player’s role. Never connect to an arbitrary address supplied by an invitation. Keep passwords, reconnect credentials, and private player data out of invitation payloads. Apply normal capacity, version, identity, and access checks. If a session is full, stale, closed, or unreachable, keep the current session intact and explain the available options.

## Who operates what

Blockiverse distributes the game client and dedicated server software. The server operator chooses where to run the server, who can reach it, and who may join. The operator owns availability, access configuration, updates, world storage, and backups. A server can remain private to one LAN or serve players across networks.

For operator convenience, provide a short setup and recovery guide alongside each server release. Cover the matching client build, a stable saved destination, where the world lives, how to confirm a successful save and how to restore a backed-up world with its compatible executable. Document how an operator restricts admission, configures validated DTLS, verifies account access, turns voice off immediately and explains who can hear speech. An unrestricted or unprotected server cannot offer voice. Keep the normal LAN flow independent of this guide.

**No Blockiverse-operated multiplayer infrastructure is required.** Exclude centralized matchmaking, public server directories, internet join-code lookup, automatic router configuration, NAT traversal services, relayed gameplay, and developer-hosted worlds. Do not introduce managed substitutes, usage-based multiplayer services, or a mandatory Blockiverse account.

Meta and Steam social services are optional for players. Losing access to either may remove an invitation option, but it must leave ordinary LAN discovery and direct server joining available wherever existing entitlement and server access policies permit. Retain operator-selected admission requirements. An unavailable identity provider cannot silently lower those requirements.

## Project responsibilities

- **MetaPlatform and SteamPlatform** own native friend selection, invitation delivery, and platform eligibility. Keep provider-specific data inside those adapters.
- **Client and UI** present hosting, local discovery, saved servers, and invitation confirmation. Make the difference between a local game and a dedicated server clear before the host invites anyone.
- **Networking and Player** resolve the destination through the supported connection paths and apply the same admission and reconnect rules regardless of how a player found the session.
- **Server and Persistence** keep the dedicated world independent of storefront clients, headset availability, and any individual player’s connection.

Follow Addendum B for interrupted sessions, C for compatibility, D for returning players, and E for platform rollout. Apply Addendum A to facial movement and Addendum K to voice. Native invitations grant neither microphone access nor the right to speak or listen. External Quest party chat remains available.

Use the [multiplayer rules](https://github.com/eslutz/Blockiverse-VR/blob/main/docs/rulesets/voxel_multiplayer_networking_ruleset.md) and [dedicated server decision](https://github.com/eslutz/Blockiverse-VR/blob/main/docs/adr/0007-self-hosted-dedicated-server.md) as the implementation baseline. Update the multiplayer rules, especially §13, before implementing voice. Developer-hosted worlds and third-party gameplay relays remain outside this direction. The implementation agent owns the SDK details, invitation format, and validation approach.
