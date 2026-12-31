# Blockiverse Dedicated Server — Security Posture

**Read this before exposing a server to the public internet.**

This page states plainly what the server does and does not protect against. It is deliberately
specific about the gaps, because a server operator cannot make a sensible risk decision from
reassurance. Architecture rationale lives in [ADR 0007](../../architecture/decisions/0007-self-hosted-dedicated-server.md).

## Summary

| | |
|---|---|
| **Preferred** | A private game with trusted players on the same LAN or on your VPN. Enable encryption on shared networks. |
| **Acceptable with care** | A server for people you know, with a join secret set (and ideally Meta identity on), backups, and a bounded blast radius (container, unprivileged user, dedicated world directory). |
| **Not recommended** | A public, unrestricted server open to strangers, or a server whose world you cannot afford to lose. |

Blockiverse's multiplayer protocol is designed for co-op among people who trust each other.
A dedicated server makes that protocol reachable beyond the LAN. Keep the group small,
restrict access and take regular backups.

## What the server does protect

**The host controls player changes to the world.** The server validates and commits block
edits. Clients receive the resulting changes. Both sides also simulate the environment
from the shared seed, clock and world state.

**The host checks survival actions.** It resolves harvesting, placing, crafting, station use,
ground pickups, drops and transfers against its inventories. This includes placed storage,
the shared crate and death drops. Players see host snapshots. A command for a placed
container or station must refer to the current visit and a target still in reach. The host
checks the requested slot contents to reject stale transfers. These stores are communal.
Anyone with access to the game who can reach one can use it.

**Actions are reach-limited.** For both block mutations and targeted survival commands, a
remote guest needs a live player object and a valid head pose within the last three
seconds. Pickup and drop use the same position. The host uses the latest accepted
report from the client, independent of visual smoothing (ruleset §16). The limit helps prevent mistakes during lag. It cannot
prove that movement was legitimate.

**Request rate is limited per client.** Block mutations, survival commands, identity handshakes,
crouch updates, and avatar streams are each capped per client. Sustained violations escalate to a
disconnect rather than being silently counted.

**Reconnect state is bounded.** The store of inventories kept for disconnected players is capped and
aged out, so a client cannot grow the server's memory or its save files without limit by
reconnecting repeatedly. Dedicated servers retain an untouched starter kit under the same
inventory limits as other belongings. Reclaiming inventory still requires the original reconnect credentials.

**Starter grants.** Survival grants one spade and one torch per verified Meta account per world.
Without Meta verification, only a GUID explicitly enrolled on the server allowlist qualifies.
An allowlisted GUID is an enrollment slot, not proof of personal identity. A shared join secret
or ban check alone permits no automatic kit. The world stores the verified account ID or normalized
enrollment GUID in its grant ledger. Treat saves and backups as private. At 4,096 recipients,
additional grants stop so earlier claims cannot be evicted. Existing reconnect-key records cannot
be reliably attributed to verified accounts. Use a fresh Alpha 56 world for this rule.

**The join secret gates joining.** With `server.secret` set, every connection must answer a
challenge: the server sends a random nonce and the client proves knowledge of the secret with an
HMAC over it. A new challenge prevents replay of a previous answer. Use a long random
password and DTLS. A short password remains guessable from an observed exchange.
The default response deadline is ten seconds. The host holds back gameplay and world
data until the configured challenges and player access checks have passed.

**Meta identity verification is available.** With `security.identity = meta`, every join must prove
which Meta account it is signed into, verified server-side against Meta's endpoint. Bans by
`meta:<userId>` are per-account and survive reinstalls. If Meta cannot be reached the join is
refused, never waved through.

**Transport can be encrypted.** With `security.tls.*` configured, traffic runs over DTLS. Using an
ACME (Let's Encrypt) certificate on a DNS name means players validate it with zero setup — the
client ships the public roots.

## What the server does NOT protect

Consider these limitations when deciding who may connect.

**An unrestricted server is open.** A reachable server without a password, account
verification or access restrictions accepts compatible clients. A local player ID can be
replaced, so an ID list alone provides limited protection.

**Every player knows the room password.** Changing it affects everyone. The headset can
keep a plain-text copy in its local server bookmarks. Use a unique game password and
limit access to that device. In LAN Multiplayer, turn off **Remember room passwords**
and confirm to remove stored passwords and prevent new ones being saved. Server
addresses, certificate pins and player identities remain. This does not rotate the
server key or clear backups. Use `security.identity = meta` for account-based bans.

**Identity verification trusts Meta's endpoint.** With identity on, the server can only be as
available as `graph.oculus.com`; an outage there refuses joins (deliberately — fail closed). It
also means the server operator holds Meta app credentials; guard the app secret file.

**Traffic is unencrypted unless you enable TLS.** Without it, assume anything on the wire —
including the identity token that grants inventory ownership on reconnect — is visible to anyone
who can observe the network path.

**Inventory recovery relies on a bearer credential.** The client sends the host a stable
local player ID and a secret. A host or observer with both can present them again if they
pass the other access checks. A Meta proof authenticates an account for admission.
It does not establish ownership of a specific inventory.

New clients derive a separate secret for each host name or IP, port and encryption mode.
Existing installs retain the previous shared secret for addresses bookmarked at upgrade.
Those hosts still share a trust boundary. Changing address or encryption may start a fresh
inventory. Current saves record a derived identifier. Protect older saves, orphaned player
files and backups as credentials because earlier versions included the raw secret.

**The server has no authoritative view of player death.** Vitals are simulated locally by each peer by
design. Inventory-drop-on-death is therefore constrained with cooldowns and a notification window
rather than genuinely validated.

**Movement is client-authoritative.** The server trusts each client's reported position for reach
checks. There is no speed or teleport plausibility checking, so a modified client can move
implausibly and act anywhere it claims to be. Reach limits are relative to a claimed position.

**There is no in-game moderation surface.** Kick and ban exist as operator commands on the admin
console. There is no reporting, no chat filtering, and no automatic abuse detection.

## Recommended deployment

1. **Prefer a VPN over a public port.** A mesh VPN gives you real per-device identity, which the
   game protocol does not have. This is the single largest improvement available to you.
2. **If you do expose a port**, forward only the game's UDP port. Do not expose the admin socket —
   it is a filesystem socket precisely so it cannot be reached from the network.
3. **Set a long random `server.secret`.** On a port-forwarded server, also consider
   `security.identity = meta` for per-account bans, and `security.tls.*` for encryption — with an
   ACME certificate, players need no setup for either.
4. **Run unprivileged and contained.** Use the container image, or a dedicated non-root user. Give
   the server its own world directory and nothing else.
5. **Back up the world directory.** Copy it while the server is stopped, or immediately after an
   admin `save`. Save data is the thing you cannot re-create.
6. **Keep the player count small and known.** Counts above 4 are unsupported and unmeasured; see the
   configuration reference.
7. **Update when server releases ship.** Security fixes will arrive as new builds.

## Reporting a vulnerability

Report suspected vulnerabilities privately to the project owner rather than filing a public issue.
Please include the server version, what you observed, and how to reproduce it.
