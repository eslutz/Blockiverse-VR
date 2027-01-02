# Voxel Multiplayer and Networking Ruleset

**Document status:** Proposed implementation ruleset
**Project:** Blockiverse VR
**Primary target:** Meta Quest 3 / Quest 3S
**Engine/runtime target:** Unity 6, C#, URP, OpenXR, Meta XR SDK, Netcode for GameObjects, Unity Transport
**Primary multiplayer scope:** Local LAN co-op and self-hosted dedicated servers; paid hosted worlds later

> **Addendum L · Proposed hybrid freshwater amendment.** The current wire sizes and approval handshake describe the baseline. Hybrid water requires coordinated changes to admission, world snapshots, simulation and inventories. Use the same water rules for solo authority, LAN hosts and private dedicated servers.

> **[Addendum N](../../architecture/addenda/N-structure-templates.md) · Planned structure templates.** Sections 4–8 describe the coordinated changes needed before hosting template worlds. The existing approval payload and header sizes remain the baseline for comparison.

> **Amendment 2026-08-21 — dedicated server mode.** This ruleset originally described two session
> modes (host and client) on a LAN. It now also covers a **self-hosted dedicated server**: a headless
> process that owns the authoritative world with no local player. See
> [ADR 003](../../architecture/decisions/003-self-hosted-dedicated-server.md). Sections marked *(amended 2026-08-21)*
> carry the change; everything else is unchanged and still binding.

This document defines the multiplayer/networking rules for the canonical Blockiverse VR world. The runtime should reuse proven Unity/C# patterns such as host-authoritative mutation validation, compact custom messages, and Meta avatar integration while replacing temporary world data with the registries and schemas defined in the ruleset documents.

---

## 1. Design goals

| Goal | Rule |
|---|---|
| VR comfort first | Local head/controller tracking and locomotion must remain responsive and should not wait on network round trips. |
| Host-authoritative world | The host owns world generation, block mutation validation, authoritative world state, survival command validation, and multiplayer save state. |
| LAN-first release | The first shippable multiplayer mode is LAN host/client co-op. No public matchmaking or paid hosting is required for the initial release. |
| Self-hosted servers | A dedicated server build must run the same authoritative simulation headlessly, with no local player, renderer, or XR. It is operator-run software, not a managed service. |
| Two-player first | The implementation target is host + one client. Protocols should not hard-code assumptions that prevent later 3–4 player testing. |
| Operator-set player count *(amended 2026-08-21)* | The dedicated server does not enforce a player ceiling. Counts above 4 are operator's risk and unsupported: late-join sends a whole-world delta snapshot per joiner and inventory snapshots broadcast at 4 KB reliable-fragmented, neither of which is measured beyond 4. |
| Command-based gameplay | Clients send intent commands. The host validates commands and broadcasts accepted authoritative state changes. |
| Comfort without prediction | LAN round trips are short enough that host-authoritative edits already feel immediate. Speculative prediction is deferred rather than shipped (§7.5). |
| Bounded in-flight work | A client never accumulates unbounded unanswered commands, and recovers by resync when its view may have drifted (§7.5). |
| Deterministic correction | Rejected or stale client commands must produce explicit rejection/correction messages and client reconciliation. |
| Streamed frontier *(amended 2026-12-20, ADR 007)* | Every peer generates the core and the frontier from the seed. Player edits travel as before, anywhere inside the 8,192-block limit; a peer that has not loaded the column keeps the edit until it does. The host alone simulates frontier columns and broadcasts what changes there, and it keeps every player's area loaded. |
| Meta identity for players | Local and remote players should use Meta Horizon avatars when available, with a simple fallback proxy for development or unavailable avatar data. |
| No in-app voice in initial release | Voice communication is handled by Meta Quest party chat, not by Blockiverse-owned voice capture or transmission. |

---

## 2. Networking stack

| Layer | Rule |
|---|---|
| Unity networking | Use Netcode for GameObjects for session lifecycle, NetworkObjects, NetworkVariables, RPCs, and custom messages. |
| Transport | Use Unity Transport for LAN host/client transport. |
| Session prefab | A single network session object should own `NetworkManager`, `UnityTransport`, and the Blockiverse session wrapper. |
| Gameplay sync | Use custom named messages for high-frequency or compact gameplay commands where explicit payload control is useful. |
| Avatar fallback sync | Relay sequenced poses to admitted peers through unreliable RPCs. |
| Meta avatar stream | Use owner-to-server-to-client avatar stream relay when Meta Horizon avatar data is available. |
| Session discovery | Hosts broadcast a signed UDP beacon so clients can find them without typing an address. Manual address entry remains supported and is the fallback when broadcast is filtered. |
| Voice | Do not create an in-app microphone transport for the initial LAN release. Use platform party chat outside the game protocol. |

### Default LAN config

```txt
Default join address: 127.0.0.1
Default listen address: 0.0.0.0
Default port: 7777
Default discovery port: 7778
Initial max players: 2
Recommended protocol headroom: 4 players
Dedicated server max players: operator-configured, unenforced, unsupported above 4
```

### Transport configuration

Unity Transport's defaults are tuned for a wired link to a dedicated server. The generated
`NetworkManager` prefab sets these explicitly instead of inheriting them:

```txt
Max payload size:        16384 bytes   (sizes the fragmentation stage; the real per-message ceiling)
Max packet queue size:   256           (late join bursts a header plus every block batch)
Heartbeat timeout:       500 ms
Connect timeout:         1000 ms
Max connect attempts:    10
Disconnect timeout:      5000 ms       (a Wi-Fi roam should not end the session)
Netcode tick rate:       30 Hz
```

Any single message must fit inside the payload size above. Snapshot and inventory payloads are
batched or bounded accordingly — see §6 and §14.

### LAN discovery beacon

| Field | Rule |
|---|---|
| Transport | UDP broadcast to `255.255.255.255` on the discovery port. |
| Cadence | One beacon per second while hosting, whether or not the LAN panel is open. |
| Listening | Clients listen only while the LAN menu is open. |
| Payload | Magic, protocol version, game port, player count, max players, host name — signed with the session join code (HMAC-SHA256). |
| Address source | The joining address is taken from the packet's sender, never from the payload. |
| Expiry | A session disappears from the list after 3 seconds without a beacon. |
| Failure mode | If the socket cannot bind or broadcast is filtered (AP client isolation), the list stays empty and manual address entry is unaffected. |

### Session security *(added 2026-08-23)*

Join secret, transport encryption, and Meta identity verification for a self-hosted dedicated
server exposed beyond the LAN. A LAN-only host/join session is unaffected — these are opt-in per
server.

**Join secret: a post-connect challenge, not an approval-payload signature.** Netcode's connection
approval is a single client-to-server message with no round trip, so there is nowhere in it to put
a server-chosen nonce; a static signature over a fully predictable payload would be replayable and
offline-attackable from one captured join. The secret is instead verified after connect:

```ts
1. Client connects; server generates a random 32-byte nonce and sends it.
2. Client responds with HMAC-SHA256(secret, "blockiverse-join-v1" || nonce || clientId).
3. Server verifies with a constant-time comparison.
4. World state (late-join snapshot, survival channels, mutations) is withheld until authorized.
   Mismatch or timeout disconnects the client.
```

The pre-shared key in the approval payload is a version compatibility check. It cannot
authenticate a player. Use a long random room password and encrypted transport. The
challenge prevents replay, but a captured answer can still expose a weak password to
guessing. A pending challenge, account proof or access check expires on the host.

**Transport encryption (TLS).** UnityTLS has no OS trust store, so the client validates the server
certificate against ISRG (Let's Encrypt) root certificates **embedded in the client build**; a
server with an ACME-issued certificate needs zero player-side setup. Session setup is mode-aware:
the client path must never require or reference the server's private key.

**Meta identity verification.** When enabled, a claimed Meta user id is checked by verifying a
`Users.GetUserProof` nonce against Meta's `graph.oculus.com/user_nonce_validate` endpoint —
**fail-closed**: a network error or invalid proof rejects the join, it never falls through as
unverified. Verified identities can be banned in the form `meta:<userId>`; the ban check runs after
proof verification so an unverified id can't probe ban state.

**Client UI.** Alongside address, port and encrypted transport, the LAN screen offers
a masked server password. A freshly typed password wins over a bookmark for the
same endpoint and transport. Record it only if the server requested a secret and
the player received both the initial world and inventory snapshots for this
connection. Clear the input on address change, transport downgrade and exit. The default single-user preference remembers
accepted passwords in plain text on this device. Turning **Remember room passwords**
off asks for confirmation, clears saved passwords across the server list and stops
future saves. Keep addresses, ordering, TLS pins and reconnect identities. A failed
read or write must not report a successful opt-out.

**Join-port rule.** A bare or empty address always means the discovery/session default port — a
port adopted from a previous join (typed manually, or picked up from the discovery beacon) must
never leak into the next join attempt typed without one.

### Session modes

```ts
enum NetworkSessionMode {
  Offline = 0,
  Host = 1,
  Client = 2,
  Server = 3   // dedicated server: authoritative, no local player (amended 2026-08-21)
}
```

`Host` and `Server` share every authority power. They differ only in whether the process also owns a
local player. Authority checks must therefore test `IsServer`, never `IsHost` — a host is a server
that additionally has a client attached. Code gated on `CurrentMode == Host` must be re-read as
"host or server" unless it genuinely concerns the local player.

### Session states

```ts
enum BlockiverseConnectionState {
  Stopped = 0,
  StartingHost = 1,
  Hosting = 2,
  StartingClient = 3,
  ConnectedClient = 4,
  Disconnecting = 5,
  Disconnected = 6,
  Failed = 7,
  StartingServer = 8,  // amended 2026-08-21
  Serving = 9          // amended 2026-08-21
}
```

New values are appended so existing persisted and logged values keep their meaning.

---

## 3. Session flow

```mermaid
stateDiagram-v2
    [*] --> Stopped

    Stopped --> StartingHost: Host LAN Session
    StartingHost --> Hosting: NetworkManager.StartHost succeeds
    StartingHost --> Failed: host start fails
    Hosting --> Disconnecting: Stop Session
    Disconnecting --> Stopped: shutdown complete

    Stopped --> StartingServer: Start Dedicated Server
    StartingServer --> Serving: NetworkManager.StartServer succeeds
    StartingServer --> Failed: server start fails
    Serving --> Disconnecting: Stop Session

    Stopped --> StartingClient: Join LAN Session
    StartingClient --> ConnectedClient: connected to host
    StartingClient --> Failed: client start or connection fails
    ConnectedClient --> Disconnected: host lost / kicked / transport disconnect
    ConnectedClient --> Disconnecting: Stop Session
    Disconnected --> StartingClient: Join again
    Failed --> StartingHost: retry host
    Failed --> StartingClient: retry join
    Failed --> Stopped: cancel
```

### Host start rules

Bind the scene's session, authority, inventory and persistence to one world.
An unloaded manager is unavailable, even if another world is active. Only an
explicit new binding can transfer authority. Host startup may load a saved
world or create a fresh world. Manual save, autosave, application pause and
shutdown must never generate terrain to replace a missing world. Preserve
the last successful save if the current terrain cannot be read.

A client generation request owns the accompanying weather, time, pending
mutations and queued edits. Stop its transfer and discard that state on a
disconnect or a change of session or world. Do not let completion of an
earlier generation task replace the newly bound terrain.

```ts
function StartLanHost(): bool {
  if networkManager.IsListening || networkManager.ShutdownInProgress:
    return false

  if !RunHostStartPreparation():
    state = Failed
    return false

  state = StartingHost
  transport.SetConnectionData(config.address, config.port, config.listenAddress)
  return networkManager.StartHost()
}
```

Host-start preparation must run before `StartHost`. It may load a saved host world, initialize the default world, validate registry compatibility, or reject host start if authoritative save state cannot be restored.

### Dedicated server start rules *(amended 2026-08-21)*

```ts
function StartDedicatedServer(): bool {
  if networkManager.IsListening || networkManager.ShutdownInProgress:
    return false

  if !RunHostStartPreparation():        // same preparation contract as the host
    state = Failed
    return false

  state = StartingServer
  transport.SetConnectionData(config.address, config.port, config.listenAddress)
  return networkManager.StartServer()
}
```

The dedicated server runs the **same** start preparation as the host: world load, default world
initialization, and registry validation are identical, and a preparation failure must refuse the
start the same way. The differences are that no player object is created for the server itself, and
`Serving` is reached from the server-started callback rather than from a local client connecting.

`MaxPlayers` counts **seats**, not connections, in both modes. Connection approval runs before the
joining client is added, so a host seats itself plus `MaxPlayers - 1` remote players while a server
seats `MaxPlayers` remote players.

### Client start rules

```ts
function StartLanClient(address): bool {
  if networkManager.IsListening || networkManager.ShutdownInProgress:
    return false

  state = StartingClient
  target = IsNullOrWhitespace(address) ? DefaultAddress : Trim(address)
  transport.SetConnectionData(target, config.port)
  return networkManager.StartClient()
}
```

### Stop rules

| Current Mode | Stop Action |
|---|---|
| Offline | Set state to `Stopped`; no network action. |
| Host | Run host-shutdown preparation, save world if allowed, then call `NetworkManager.Shutdown()`. |
| Server *(amended 2026-08-21)* | Identical to Host: run shutdown preparation and save the world before `NetworkManager.Shutdown()`. Skipping this for a dedicated server loses the world on every stop. |
| Client | Call `NetworkManager.Shutdown()` and discard pending commands. |
| Shutdown preparation fails | Leave session in `Hosting` (or `Serving`) and report the failure reason. |
| Transport failure | Set state to `Failed` with disconnect reason. |
| Host lost by client | Set client state to `Disconnected`; show reconnect UI. |

### Request limits and abuse handling *(amended 2026-08-22)*

Every client-to-server channel is rate limited per client, not only the command channel:

| Channel | Limit |
|---|---|
| Block mutation requests | 30 / second |
| Survival command requests | 30 / second |
| Player hello (identity bind) | 5 / 10 seconds |
| Player crouch state | 20 / second |

Exceeding a limit drops the message and records a violation. **Violations must be acted on, not
only counted**: sustained abuse escalates to `DisconnectClient`. Violation scores decay so a single
bad network moment cannot accumulate into a disconnect later.

Client-asserted state must never be able to make a server-side check more permissive. The crouch
flag carried on a placement request may only make the player-overlap check stricter; the
authoritative value is the separately tracked, rate-limited crouch state.

Death-drop is **cooldown-limited, not validated**. Vitals are per-peer local simulation by design,
so a server has no authoritative death state to check against. The cooldown bounds the request as a
world-spam primitive; it does not make it authentic. Genuine validation requires server-side vitals.

---

## 4. Authority model

### Authority roles

```ts
enum ChunkAuthorityRole {
  Host,
  Client
}
```

| Capability | Host | Client |
|---|---:|---:|
| Generate authoritative world | Yes | No |
| Validate block mutations | Yes | No |
| Commit authoritative mutations | Yes | No |
| Broadcast chunk deltas | Yes | No |
| Serve late-join snapshots | Yes | No |
| Save multiplayer world | Yes | No |
| Request block mutations | Yes, local direct path | Yes, request host |
| Update local HMD/controller pose | Yes | Yes |
| Publish fallback avatar pose | Owner only | Owner only |
| Play local audio/VFX | Yes | Yes |

### Hybrid freshwater authority

The host owns bucket transfers, spring creation, cap changes, persisted excavation and world edits affecting water. Keep the synced world tick and the simulation split in [ADR 007](../../architecture/decisions/007-streamed-worlds.md#decision).

- **Core.** Peers advance the same integer updates from the same committed inputs, tick and work order. Stamp accepted changes with the effective simulation step and sequence. Apply them once at that boundary. Corrections replace the affected state and pending work. Never add a second spring discharge to a step already simulated.
- **Frontier.** Only the host advances water there. Replicate authoritative results, including changes to fill with unchanged block IDs. Cache unloaded column changes for adoption before use. The host retains suspended work without catch-up flow.
- **Boundaries.** Ordinary active chunk edges pass water exactly once per transfer. The core/frontier `SimSees` seam, unloaded neighbors and world limits have zero flux. Resume eligible work when a neighbor loads. Tagged legacy ocean cells cannot passively fill or drain finite pools. Keep explicit ocean bucket exchanges separate. Preserve brine and Emberflow rules.

Local rendering distance, wave motion and frame rate have no authority over stored volume. Read wading, eye level, breath, targeting and underwater effects from the same committed partial-cell surface. Retain the established local comfort and profile rules for locomotion and needs.

### Structure authority

Use the same [placement rules](voxel_structure_generation_ruleset.md) and packaged catalog on a LAN host, a headless private server and every guest. The host owns accepted sites, instance IDs, resident and furniture claims, loot and world edits. Guests reconstruct the original core from the agreed inputs. No guest can propose a replacement site, trigger a furnishing pass or claim rewards through a marker.

Keep generated lots, supports and entrance work inside the core under [ADR 007](../../architecture/decisions/007-streamed-worlds.md). A core building may span several chunks. Its layout cannot depend on which frontier columns a peer has loaded.

### Single-player rule

Single-player should use the same validation path as the host path:

```ts
singlePlayerBoundary = ChunkAuthorityBoundary.ForHost(localClientId: 0)
```

This prevents single-player logic from diverging from multiplayer host validation.

---

## 5. Connection handshake

The baseline join payload travels in Netcode's connection-approval data and is validated by the host
before the client is admitted. It is a separator-delimited body plus an HMAC-SHA256 signature
keyed on the session join code:

```txt
blockiverse_lan | protocolVersion | rulesetVersion | port | maxPlayers | sessionMode | voiceMode
                | gameVersion | worldSaveSchemaVersion
                | blockRegistryHash | itemRegistryHash | recipeRegistryHash
                | signature
```

| Field | Source |
|---|---|
| `protocolVersion` | `BlockiverseNetworkSession.ApprovalPayloadProtocolVersion` stays at 1 until the first official release. Wire changes before then do not raise it, so build every peer from the same commit. Start counting at release. Hosts validate packed world creation options before applying a snapshot. Retain surfaced paths, stair facing, two independent belt references, inventory revisions, confirmed seat exits, body height, stateful edits and simulation markers. Reject peers with any other protocol before joining. New worlds require save schema 2. Both peers must agree on furniture and work poses, sleep commands, paired blocks, population snapshots, private player journal and social data, 64-bit discoveries, 16-bit story masks, encounter messages, mode, tracked poses, swing commands, inventory, storage, station messages and terrain baselines. Rebuild the selected terrain and site metadata, then apply host edits including starter supplies. |
| `port` | Signed destination port as dialled by the client, from 1 to 65535. Docker and other UDP forwarding can map it to a different listen port. The field never changes the server binding. |
| `gameVersion` | `Application.version`. |
| `worldSaveSchemaVersion` | `WorldSaveService.CurrentSchemaVersion`. |
| `blockRegistryHash` / `itemRegistryHash` / `recipeRegistryHash` | `WorldSaveService.Compute*RegistryHash`, the same hashes the save manifest stores. |
| `maxPlayers` | The joiner's own positive integer capacity is signed for diagnostics. The server checks the connected-player count against its own limit. |

Validation order is deliberate. Capacity is checked first, then the protocol version (before the
field-count check, so a peer on an older payload shape gets `ProtocolMismatch` rather than a
generic "malformed"), then the signature, and only then the content fields. An unsigned or
wrongly-signed payload never produces a specific mismatch reason — it is not trustworthy enough
to report one from.

### Hybrid admission

When adopting Addendum L, revise the required protocol on client and server together. Include `waterRulesId` and `unitsPerCell` in the validated approval data. Match the [save contract](voxel_save_versioning_schema.md) and shared rules for integer precision, ocean tagging, bore output, transfer order, step budgets and boundary behavior. Reject older protocol layouts or mismatched rules before world transfer, even if both advertise the same save schema. Do not silently fall back to source blocks. Keep normal registry and version checks.

### Template admission

Before advertising a world, verify that the host can reconstruct its saved baseline under [the save rules](voxel_save_versioning_schema.md#15-structure-save-schema). Approval is one-way. The guest includes supported generation profiles in its signed payload. Each template profile supplies `terrainRevision`, `structureVersion`, `structureCatalogId` and the locally computed `structureCatalogDigest`. Bound the count, field lengths and total bytes. The host requires an exact match for the saved profile before transfer. After the usual authorization checks, include the selected profile in the snapshot and have the guest verify it before generation.

Upgrade writers and readers together under the existing version policy. Require the exact approved layout even when pre-release protocol numbers match. Never infer compatibility from a matching seed, block registry or game version alone. A Flat Builder world with ordinary player edits requires no personal template library.

### Handshake validation

Rejection reasons are the names of `BlockiverseJoinRejectionReason`. The host returns the name as
the Netcode approval reason; it reaches the client as `NetworkManager.DisconnectReason`, and the
multiplayer session menu maps it to player-facing text.

| Condition | Result |
|---|---|
| Session already full | Reject with `SessionFull`. |
| Protocol version, required hybrid water rules or verified generation profile mismatch | Reject with `ProtocolMismatch`. |
| Malformed, over-long, or wrongly-signed payload | Reject with `InvalidJoinPayload`. |
| Game version mismatch | Reject with `GameVersionMismatch`. |
| World save schema mismatch | Reject with `UnsupportedWorldVersion`. |
| Block registry mismatch | Reject with `BlockRegistryMismatch`. |
| Item registry mismatch | Reject with `ItemRegistryMismatch`. |
| Recipe registry mismatch | Reject with `RecipeRegistryMismatch`. |
| Host not ready | Client waits for the snapshot; mutation and survival commands are rejected locally until it arrives. |

Registry hashes are compared at the door rather than per command. Two peers on mismatched builds
would resolve the same canonical id to different registry contents and diverge silently, which is
far worse to diagnose than a refused join.

---

## 6. World synchronization

### Authoritative world initialization

```ts
function PrepareHostWorldBeforeStart(): bool {
  if savedMultiplayerWorldExists:
    load save
    validate saved metadata equals initialized world metadata
    apply saved changes
  else:
    initialize default world

  return world != null
}
```

### Host world metadata

The host snapshot header must include:

```json
{
  "worldPreset": "survival_terrain | flat_builder",
  "gameMode": "Survival | Creative",
  "width": 128,
  "height": 64,
  "depth": 128,
  "chunkSize": 16,
  "seed": 6401,
  "groundHeight": 32,
  "lastChunkDeltaSequence": 0,
  "changedBlockCount": 0,
  "markerCount": 0,
  "snapshotId": 1,
  "batchCount": 0,
  "spawnPosition": [64, 33, 64],
  "weatherState": 0,
  "weatherTicks": 0,
  "weatherRngState": 1,
  "worldTimeTicks": 0,
  "normalizedPhase": 0.05,
  "timeScale": 1,
  "calendar": 1,
  "fraction": 0,
  "difficulty": 0
}
```

Canonical world presets:

| Preset | Width | Height | Depth | Chunk Size | Default Seed | Ground Height | Purpose |
|---|---:|---:|---:|---:|---:|---:|---|
| `survival_terrain` | 384 | 128 | 384 | 16 | 6401 on LAN | 64 (sea level) | New worlds stream beyond this core. A compatible save retains its dimensions. Earlier Survival Terrain saves require a fresh world (ADR 007). |
| `flat_builder` | 256 on server | 64 | 256 on server | 16 | Operator or random | 8 | A flat world has no streamed frontier. |

### Host world metadata (wire header)

The baseline fixed 112-byte header includes the world's `spawnPosition`, a `snapshotId`, the
`batchCount` and a separate `gameMode` (0 Creative, 1 Survival). A preset supplies terrain.
Only the accepted generation sets the guest's mode, so a cancelled or stale generation
cannot change permissions. Reject unsupported modes and headers of the wrong length.
The host captures the effective tick, normalized day phase, scale (zero freezes), weather, time in weather, weather random
generator state and simulation marker count with the same block sequence. The save
format is schema 2. A packed 32-bit world options word follows the marker count and precedes the environment. Reject invalid values before changing local state. The environment payload occupies 44 bytes.
It adds a 32-bit calendar (0 legacy, 1 dawn), a double-precision fractional tick in
`[0, 1)` and a 32-bit difficulty (0 normal, 1 easy, 2 hard). Reject unknown values.
Host clock edits send these fields on the next update. Loading a world restores
that world's overrides. Each peer resolves texture packs locally.

Guest needs and breath are private to the local player and world profile.
Reconnection restores partial progress without charging offline time. The
clock corrects ordinary missed ticks before replaying a sleep interval. Each
accelerated tick contributes one quarter of ordinary hunger and thirst.
The reliable rest sequence governs sleep ticks while periodic clock corrections
wait. Guest inventory changes continue to require host acknowledgement.

### Hybrid checkpoint and ordered changes

Capture one completed tick and one world sequence. Extend the header with the water rules, integer units per cell (Q), water record counts and the relevant water work position. Carry world difficulty with the same snapshot. Recalculate writer capacities and bounds when changing any wire layout. Never infer hybrid support from the legacy header length.

Include these records with the block baseline and simulation markers.

- Sparse finite fill changes, including explicit zeroes over generated freshwater, frozen reserves and non-regenerable boundary changes.
- Individual `freshwater_spring` positions and cap states, valid excavation anchors and progress. Derive same-height edge-connected groups from the bores.
- Scheduled core water work and ordering needed to produce the same next step. Frontier work stays on the host and is saved there. Guests receive the resulting frontier state.
- Exact per-vessel amounts and revisions through the existing private inventory, visible container, station and ground-item channels. Keep other players’ private inventories out of world batches.

Stage all required records under the same snapshot ID and verify counts, bounds, uniqueness and complete batch coverage. Never apply a partial water checkpoint or start a spring while waiting for missing data. Apply later changes once in order at their effective ticks. If a guest has advanced past a required edit and cannot reproduce the committed order, suspend dependent actions and request §7.5 resynchronization. Do the same on a sequence gap or confirmed divergence. Never replay old player commands during recovery.

### Template checkpoint and ordered changes

Capture the public structure state at the same completed tick and sequence as the blocks and simulation records. Follow the [publication rules](../../architecture/decisions/008-world-publication.md). Extend the template snapshot with the agreed profile, an expected digest of the accepted baseline and counts for additional public records. Recalculate message sizes and limits before enabling the new layout.

1. Reconstruct the original instance set in staging. Compare a canonical digest over stable instance IDs, template IDs and revisions, anchors, rotations, chosen variants and palettes, terrain strategies and grades, resolved cells and functional marker bindings. Exclude private or mutable state. A mismatch blocks adoption. Report incompatible generation and never substitute a local design.
2. Apply host edits including explicit air and state-only changes. Preserve the transformed facing and paired cells of beds and doors across batch and chunk boundaries. Resolve each public fixture update by `(instanceId, markerId)` against the accepted instance. Keep removed fixtures unavailable. Apply public population and occupancy state against the edited cells before exposing the world.
3. Verify complete, unique batch coverage and all required references. Ignore stale snapshots and identical retransmitted batches. Request §7.5 recovery for conflicting duplicates, gaps or incomplete groups. Replay newer committed changes exactly once in sequence before enabling interaction.

Only send the public fields a guest needs. Existing permission-checked channels carry inventories, journals and relationships. Never transfer a save directory, template file, catalog archive, creator path or executable content.

### Late-join snapshot

The changed-block set is **batched**. A single message carrying every changed block exceeds Unity
Transport's fragmentation capacity once a world has been played — fluid flow, crop growth, and
snow settle all count as changed blocks — and an oversized message is simply not delivered, which
leaves the joining client with no world at all. Batching is therefore a correctness requirement,
not an optimization.

| Rule | Value |
|---|---:|
| Blocks per batch | 200 × 20 bytes |
| Simulation records per batch | 125 × 32 bytes for saplings, wild plants or harvested berries |
| Hybrid water records | Batch by actual encoded size under the existing 4,000-byte record payload budget. Include water batches in the common frame budget. |
| Public structure records | Bound each encoded batch to 4,000 bytes of record payload. Count it against the shared snapshot and frame budgets. |
| Delivery | Reliable fragmented sequenced, so the header always precedes its batches |
| Superseded snapshots | Batches whose `snapshotId` does not match the pending snapshot are discarded |
| Warning threshold | Log when the changed-block set exceeds 10,000 |

When a client connects after the host already has changed blocks:

1. Host freezes each changed cell and each cell carrying non-default state exactly once. A replanted leaf that matches the original block still needs its persistent flag. Host allocates a `snapshotId` and sends the world snapshot header with the resulting `batchCount`.
2. The host sends batches of block IDs and state, simulation markers and any required water and public structure records. Their combined total is `batchCount`. All share the same snapshot ID, contiguous indices and eight-batch frame budget. Each marker gives its kind, position, elapsed ticks or deadline, validated registry ID and remaining attempts. The host sends no player data on this channel.
3. Client starts regenerating the world from the header on a background task, and accumulates
   batches as they arrive — generation and transfer overlap.
4. Client verifies the reconstructed baseline and applies changed blocks and dependent public structure state after generation finishes and every batch arrives.
   Each frontier cell must be tracked for regeneration. This includes both cells of a bed
   independently, even when the edit began in the core. Core edits can be applied untracked.
5. Replace all growth and regrowth queues with captured progress, including empty queues. Restore weather and the clock. Cell state carries spent flare fuel. Restore all water state and the correct next work before resuming from the captured tick. A frozen clock adds no missed spring output.
6. Apply newer environment corrections and replay buffered deltas after the snapshot sequence.
   A forward correction advances simulation by the missing ticks. A peer running ahead waits for
   the host. A frozen host cannot catch up, so a peer with a lead requests an authoritative
   snapshot before resuming interaction. A gap over 20 seconds also requests fresh markers
   to bound catch-up cost.
7. Mark the world ready and accept the host's player capabilities. The independent inventory handshake also has to finish before gameplay.

Before starting a LAN host, render the loading screen and wait for the outstanding
save writer. The solo and LAN routes share `WorldTransitionCoordinator` for disk reads
and generation on a worker. Unity objects and NGO startup remain on the main thread.
Cancelling a pending start invalidates its result. Dedicated startup runs the same
adoption checks synchronously before opening a listener.

New and saved Flat Builder worlds require Creative mode. Survival Terrain supports
both Creative and Survival. Reject unsupported combinations before writing a slot.

On a rendered host or guest, bake collision around the landing position immediately,
including saved changes underfoot. Build remaining meshes over successive frames
so the transport keeps processing messages. Hold movement and world input on the
loading screen until the initial view is ready. A dedicated server has no renderer
and never waits for this step.

---

## 7. Block mutation protocol

### Message names

| Message | Direction | Reliability | Purpose |
|---|---|---|---|
| `Blockiverse.ChunkAuthority.MutationRequest` | Client → Host | Reliable sequenced | Request a block edit. |
| `Blockiverse.ChunkAuthority.MutationDelta` | Host → Clients | Reliable sequenced | Broadcast accepted authoritative edit. |
| `Blockiverse.ChunkAuthority.ChunkSnapshot` | Host → Client | Reliable fragmented sequenced | Late-join world header, including batch count. |
| `Blockiverse.ChunkAuthority.ChunkSnapshotBatch` | Host → Client | Reliable fragmented sequenced | One bounded batch of changed blocks, markers or hybrid water records. |
| `Blockiverse.ChunkAuthority.MutationResult` | Host → Client | Reliable sequenced | Report rejection or correction. |
| `Blockiverse.ChunkAuthority.EnvironmentSnapshot` | Host → Client(s) | Reliable sequenced | Weather state/RNG and world time. |
| `Blockiverse.ChunkAuthority.ResyncRequest` | Client → Host | Reliable fragmented sequenced | Ask for a fresh world snapshot after a sequence gap or repeated timeouts. |

### Mutation request payload

```json
{
  "requestId": 1,
  "position": { "x": 42, "y": 31, "z": 77 },
  "newBlockId": 0,
  "hasExpectedCurrentBlock": true,
  "expectedCurrentBlockId": 3,
  "expectedState": -1,
  "newState": 0
}
```

The transport supplies the sender client ID. The message includes two signed 32-bit state
fields. Ordinary placement uses `expectedState = -1` and the host derives the resulting
placement state. History replay requires both the expected ID and matching state. The
host validates the proposed replacement and its occupancy.

### Mutation request rules

```ts
function SubmitMutation(position, newBlock): MutationResult {
  if isClientOnly:
    if !hasHostSnapshot:
      return Reject(AwaitingHostWorldSnapshot)

    requestId = AllocateRequestId()
    expected = world.Bounds.Contains(position) ? world.GetBlock(position) : None
    send MutationRequest(requestId, position, newBlock, expected)
    return Pending(requestId)

  return hostAuthority.TryCommit(request)
}
```

### Host validation rules

| Rule | Rejection Reason |
|---|---|
| Client tries to commit directly | `ClientCannotCommitAuthoritativeState` |
| Position outside world bounds | `PositionOutOfBounds` |
| Requested block ID is not registered | `UnknownBlock` |
| Expected ID or state does not match the host | `ExpectedBlockMismatch` |
| Requested block and state already match | `NoChange` |
| Reserved older rejection code | `BlockEditingDisabled` remains in the enum for numbering. No player edit switch. |
| Client runs host-only validation locally | `HostOnlyAuthorityOperation` |
| Block is outside the requesting player's reach | `OutOfReach` |
| Client already has the maximum unanswered requests in flight | `PendingRequestLimitReached` (rejected locally, never sent) |

### Edits to generated buildings

Apply ordinary gameplay permissions and reach checks. If removing one bed half affects another chunk, validate both halves, the current claim and any occupant before committing. Publish all affected blocks, state, released claims and related public updates under one sequence and effective tick. Update navigation after the complete change. A removed door also invalidates a pending closure for that door. Keep a missing work post unavailable until a valid replacement can be used.

Stage bounded fragments before applying the group. A rejected or repeated request cannot duplicate drops, credit or a resident. Recover gaps through §7.5. Rejoining never restores a broken wall, refills a chest or reruns settlement generation over an edited site.

### Water-affecting edits

Validate the expected water revision as well as the block. A bank excavation, new obstruction, frozen reserve or cap change can affect multiple records. Commit the accepted world changes, affected work and any item transfer as one transaction. Send ordered groups tied to the same effective tick and sequence. Stage bounded fragments before publishing a group. Pair private inventory results by transaction and revision. Never expose a spendable stale vessel alongside a committed world transfer. A block-ID-only delta is insufficient for these operations.

### Accepted mutation delta payload

```json
{
  "requestingClientId": 1,
  "requestId": 12,
  "sequenceId": 55,
  "chunk": { "x": 2, "y": 1, "z": 4 },
  "change": {
    "position": { "x": 42, "y": 31, "z": 77 },
    "previousBlockId": 3,
    "newBlockId": 0,
    "previousState": 0,
    "newState": 0
  }
}
```

### Client delta application

The following simple case is for a standalone block edit. Water groups require the complete transaction above.

```ts
function ApplyDelta(delta): DeltaApplyState {
  if delta.sequenceId == lastAppliedSequence + 1:
    world.SetBlock(delta.position, delta.newBlock, trackChange: false)
    lastAppliedSequence = delta.sequenceId
    completePendingRequestIfOwned(delta.requestingClientId, delta.requestId)
    return Applied

  if delta.sequenceId <= lastAppliedSequence:
    return IgnoredStale

  buffer(delta)
  return WaitingForEarlierDelta
}
```

### Rejection/correction payload

```json
{
  "requestId": 12,
  "position": { "x": 42, "y": 31, "z": 77 },
  "rejectionReason": "ExpectedBlockMismatch",
  "hasAuthoritativeBlock": true,
  "authoritativeBlockId": 8
}
```

On rejection, the client must:

1. Clear the matching pending request.
2. Apply the authoritative block if provided.
3. Show a non-blocking UI/audio failure cue only if the action was locally initiated.
4. Avoid replaying the failed command automatically.

---

## 7.5 In-flight command limits, recovery, and deferred prediction

### Client prediction is deferred

Speculative client-side prediction is **not implemented and is not required for LAN co-op.** On a
LAN the round trip between request and authoritative delta is a few milliseconds — below the
threshold where a player perceives the delay — so a predicted-block state machine would add a
rollback path that can itself desync, in exchange for responsiveness that is already there.

Prediction becomes worth revisiting when the round trip does: cloud-hosted private worlds (§18),
or any topology where the authoritative host is not on the same network segment. Until then, a
client shows an edit when the host's delta arrives.

What follows are the parts of in-flight command management that **do** ship, because they protect
a client whose host has gone quiet — a failure mode that exists at any latency.

### In-flight command limits

| Rule | Value |
|---|---:|
| Maximum unanswered block mutation requests | 64 |
| Maximum unanswered survival commands | 64 |
| Request timeout | 1500 ms |
| Buffered out-of-order deltas retained | 256 |
| Deltas retained while a joining client builds its world | 8,192 |
| Sequence-gap timeout before resync | 1500 ms |
| Minimum spacing between resync requests | 5 s |

A client at the mutation cap rejects new edits locally with `PendingRequestLimitReached` rather
than sending them; a client at the survival-command cap drops the command and logs it. Without a
cap, a client that keeps acting while the host is unreachable grows a pending set that no reply
will ever drain.

### Request timeouts

A request older than the timeout is cleared from the pending set and counted. Timeouts are
evidence that the client's view may have drifted from the host's, so they escalate to a resync
rather than being silently forgotten.

### Missing sequence recovery

Chunk deltas carry strictly increasing sequence ids. A delta that arrives ahead of its
predecessor is buffered; a buffered delta means an earlier sequence never arrived.

1. Buffer newer deltas, up to the retention cap.
2. If the gap persists past the gap timeout — or the buffer hits its cap, or requests keep timing
   out — send `ResyncRequest` to the host.
3. On sending a resync, the client clears its buffer and pending requests and stops accepting
   local edits until the replacement snapshot lands. Nothing is applied on top of a world it can
   no longer prove is in sync.
4. The host serves a resync as a fresh late-join snapshot including the environment, under a
   much tighter rate limit than edits (2 per 10 s per client) because it re-sends the whole world.

Reliable delivery makes a true packet loss gap rare; the case this recovers from is a host-side
handler that threw, or a snapshot that landed stale.

### Authority is unaffected

None of this weakens host validation, save ownership, inventory authority, registry compatibility
checks, or survival command authority. These limits govern only what a client is willing to keep
waiting for.

## 8. Creative editing rules in multiplayer

Guests accept the host's world mode on join and resync. In Creative they have
Blocks, flight and their own edit history. Only the world owner controls the
environment. Region edits require offline play. A Survival world restores
inventory, consumption and vitals. The world mode applies to everyone. See the [session permissions](../player-capabilities.md).

| Action | Host | Client |
|---|---|---|
| Place selected block | Validate and commit directly. | Send mutation request to host. |
| Water or Spring | Check Creative rights and space. Water adds exactly Q finite units where legal. Spring installs one bore without a depth check. | Request the selected action and target. No local discharge or speculative inventory change. |
| Break block | Validate and commit directly. | Send mutation request with `newBlockId = Air`. |
| Undo or redo | Check current block, permissions and occupied cells. | Submit a validated single-block request and advance history only on acceptance. |
| Panel input | Keep local UI controls from also issuing world requests. | Apply the same local gate. The host still validates any command it receives. |
| Region editing | Offline operations only. | Unavailable in network play. |
| Save as Structure, template import or bulk placement | Offline Creative only. Refuse even for the owner while hosting. | No upload, download or placement command. |
| Creative catalog selection | Local UI state only. | Local UI state only. |

### Placement validation

Client and host may both run local preview validation for responsiveness, but the host is final authority.

```ts
canPlacePreview =
  blockEditingEnabled &&
  world.Bounds.Contains(position) &&
  world.GetBlock(position) == Air &&
  !IntersectsPlayerBounds(position)
```

For Water, Spring and cap changes, use the corresponding fluid admission checks from [Creative §15](voxel_creative_ruleset.md) instead of the simple air-only preview. Never restore a stale water snapshot to undo a placement after the water has moved.

A client preview result is not authoritative and must not create a real block until the host delta
arrives. Speculative predicted edits are deferred — see §7.5.

---

## 9. Survival command protocol

Append one signed 32-bit placement state to the `PlaceBlock`
request after the crouch flag. Bits 1 and 2 hold the number of clockwise
quarter turns uphill from +Z. Wooden and cutstone stairs accept 0, 2, 4 or 6.
Every other item requires zero. The host checks the held slot before applying
the edit and owns leaf persistence and flare fuel. Creative uses the existing
expected and requested state fields. A new save keeps stair state in the
schema 2 per-cell state array. There is no conversion of old stair layouts.

Path surfacing uses a separate `SurfacePath` request. Validate the selected
stack and inventory revision, target, reach, surface exposure and expected
block state before committing the inventory transaction. Bits 3 and 4 of
eligible ground cells store dirt, gravel or stone. Bit 5 records explicit
removal so a regenerated road stays cleared. Keep the ground ID and replicate
the changed state even when the ID stays the same. Clients reject worlds made
with the previous settlement layout. There is no migration.

Survival commands use host-authoritative validation just like block edits.

The host places Survival Fireplaces cold and validates each `Refuel` request
against the target cell, reach, belt stack and available capacity. Accept
one Work Plank or one Embercoal per use. The host advances fuel in simulated
cells and publishes each percentage change through burnout. It also sends an
update as soon as another plank fits, even if the percentage stays the same.
Late joiners receive the exact cell state. Each client renders its own smoke
from nearby fires and openings.

### Message names

All names in this table carry the `Blockiverse.Survival.` prefix.

| Name | Direction | Purpose |
|---|---|---|
| `InventoryReady` | Host → Client | Invite a player identity after the configured challenges. |
| `PlayerHello` | Client → Host | Supply the public player ID and reconnect credential. The host checks access before releasing protected state. |
| `CommandRequest` | Client → Host | Request one action with a request number and its typed arguments. |
| `CommandResult` | Host → Client | Resolve an action or explain refusal. Successful opens are acknowledged by the initial view. |
| `InventorySnapshot` | Host → Client | Replace the player's slots, including stack contents and durability. |
| `SharedCrateSnapshot` | Host → Clients | Replace the communal 12-slot inventory. |
| `GroundItems` | Host → Clients | Replace the list of recoverable ground stacks. |
| `ContainerSnapshot` | Host → Viewer | Open, update or invalidate a specific placed storage visit. |
| `StationSnapshot` | Host → Viewer | Open, update or invalidate a specific timed station visit. |
| `PlayerCrouchState` | Client → Host | Supply crouch state for world interactions. |

The separate `Blockiverse.Rest.State` host message stays at 41 bytes. It carries
the seed, state byte, position, sleeping and active player counts and two 64-bit
ticks delimiting an accelerated interval. State 4 interrupts sleep for a nearby
threat. The other values are 0 awake, 1 seated, 2 asleep and 3 refused.
Guests acknowledge each completed interval before another can start.

### Survival commands

`SurvivalCommandKind` in `MultiplayerSurvivalSync.cs` defines the wire order. Append new
commands without renumbering existing ones and update both game and server together.

- Block interactions cover harvest, placement, stripping, tilling, planting and buckets.
- Inventory actions cover swaps, drops, pickups, consumables, repairs and death drops.
- Recipes use immediate crafting or timed stations, with separate input, fuel and output actions.
- Shared storage uses deposit and withdrawal. Deposits address the selected source slot in the entire inventory. Placed storage and stations also have open and close actions.

### General command rules

| Rule | Description |
|---|---|
| Request ID | Each client allocates nonzero sequential `uint` request IDs. |
| Decoding | Before execution, decode the entire typed request. Reject missing, trailing and unknown fields before reserving an ID or changing a visit, inventory or world. |
| Duplicate handling | The host accepts each ID once in a 1,024-ID window per connection. Unseen out-of-order arrivals inside that window can fill gaps. Reject duplicate and older IDs even after their slots are reused. Handle unsigned counter wrap and reset on disconnect. |
| Authorization | Solo, LAN hosts and dedicated servers invoke the same Survival command handlers. Validate world mode and target reach before changing game state. A player may still close a previous visit after leaving range. |
| Transfers | Match the source slot including contents and durability. Reserve capacity for the entire stack before clearing the source. |
| Per-player inventory | Host stores one authoritative inventory per connected client ID. |
| Shared crate | Host owns shared crate inventory; canonical slot count comes from container rules. |
| Client snapshots | Clients replace local inventory/crate views from host snapshots. |
| Command result | Clients clear pending request when matching result is received. |

### Freshwater commands

Send intent, target, observed state, request ID and the relevant hand, slot and inventory revision. The authority checks reach, mode, current terrain, actual tool or vessel and legal target. Never trust a client-supplied fill amount, depth, cap state or emission rate.

- Record the exposed top block T when the first ordinary removal is accepted. For a bore, validate the reusable `well_auger` and the column’s recorded excavation of T and T−1. Reject a rebuilt column, solid refill, changed floor or inaccessible T−2 target. Install the feature once and retire the dig record. Validate each adjacent bore and each cap independently.
- For a scoop or pour, compute accepted units from the actual water available and available destination capacity. A full bucket holds 4Q, Q or Q/4 on Easy, Normal or Hard. Partial fills retain their exact units in every stack transfer. Taking water leaves the bore intact. Never alter bore rate for difficulty. Validate direct drinking and purification against the same water records. Commit the withdrawal and benefit together.
- A bucket explicitly targeting a tagged ocean can import or return measured contents while the ocean level stays fixed. Validate that boundary at the authority. Never automatically export an inland spill or a bucket remainder.
- Serialize competing actions. A rejected or stale request moves no water. A duplicate never spends a bucket or creates a second bore. Return current world and private inventory revisions on correction.

### Swing mining

A Survival swing sends a unique command request ID, block coordinates and expected
block ID, stroke group, hand, world contact, striking point 40 ms earlier, outward
normal and expected hotbar slot and stack. The group follows one target across hits.
The host uses the most recent accepted pose, at most 250 ms old. The owner-to-host
pose RPC carries one tracking byte (bit 0 left, bit 1 right) and a 32-bit floating
point capsule height for authoritative placement validation. The server never counts
a missing controller's fallback transform as a hit. The tracking flags stay on the host.

The host checks the slot, block, hand making the strike, reach, contacted face and voxel clearance.
It prices work from the inward component of motion using `MiningFormula.SwingWork`.
The host accepts one strike per player every 200 ms, with up to 40 ms tolerance
that cannot accumulate. The two hands share progress and cadence. A new group,
target, block or equipped stack starts fresh. Work expires after 1.25 s of inactivity.
Replayed IDs cannot earn work. Rejections and partial progress use the private
`Blockiverse.Survival.SwingProgress` reply with the request ID, earned and required ticks.
Zero earned and required clears the matching indicator. Only completion runs the
regular harvest transaction and sends `HarvestResource` feedback, with one drop and
wear decision. The timed Grip path keeps its original cost and cooldown.

### Harvest processing

```ts
function ProcessHostHarvest(clientId, requestId, position, equippedItem): SurvivalCommandResult {
  if duplicate(clientId, requestId):
    resendSnapshots()
    return Duplicate

  inventory = GetInventory(clientId)
  harvest = HarvestService.TryPreviewHarvest(world, inventory, position, equippedItem)
  if !harvest.Succeeded:
    return Reject(HarvestRejected, harvest.failureReason)

  mutation = ChunkAuthority.TrySubmitMutation(
    requestingClientId: clientId,
    position: position,
    newBlock: Air,
    expectedCurrentBlock: harvest.blockId)

  if !mutation.Accepted:
    return Reject(MutationRejected)

  inventory.TryAddAll(harvest.drop)
  SendInventorySnapshot(clientId)
  return Accept(HarvestResource, harvest.drop)
}
```

### Craft processing

```ts
function ProcessHostCraft(clientId, requestId, outputItemId, station): SurvivalCommandResult {
  if !recipeBook.TryGetByOutput(outputItemId):
    return Reject(MissingRecipe)

  result = CraftingService.TryCraft(GetInventory(clientId), recipe, station)
  if !result.Succeeded:
    return Reject(CraftingRejected, result.failureReason)

  SendInventorySnapshot(clientId)
  return Accept(CraftRecipe, recipe.output)
}
```

### Item transfers, placed storage and timed stations

The sender describes the source slot and stack it actually saw. The host validates the
source, destination, count, item identity, contents and durability before committing.
A failed transfer leaves both sides unchanged. The shared crate is available to admitted
players. A placed container or station requires a real matching block in reach. The host
maintains one current placed view per remote player. The ID of its opening request
identifies the visit, even when the same cell is opened twice. A late close cannot cancel
a newer visit. Only current viewers receive changes. Moving out of reach, replacing the
block, disconnecting or explicitly closing ends the visit. Timed processing continues
while the menu is closed. The client renders the host's progress and never ticks a second
station simulation.

Ground pickups identify a host-assigned stack ID. The host checks proximity (2.5 blocks),
obstruction, recent ownership and inventory capacity. A new drop is protected for three
simulation seconds and expires after ten simulation minutes. A world can hold 128 stacks.
Late joiners receive current ground state. A new session assigns fresh IDs.

Grip requests a deliberate pickup. A separate `CollectItem` request uses the tracked
head and a 1.5-block radius. The host checks reach, line of sight, owner protection
and capacity before transferring the entire stack. Automatic pickup reserves both
hands' empty Belt slots. Deliberate pickup can equip the receiving stack on the
requesting hand while preserving the other hand. A dropped stack stays out of its owner's automatic
pickup until the owner leaves the radius. Deliberate recovery remains available.
The client sends at most one automatic request at a time, at most ten per second.
No pickup can grant items twice or overwrite the held stack.

Remember each drop that did not fit and keep collecting the others. Retry a refused
drop only after a slot opens, a stack shrinks or the reserved hand cells change.
Pickups name a ground item, not a slot. If the bag changed while the request was in
flight, the host still adds the item and keeps its committed hands. Moves, drops,
storage transfers and consumables that refer to an older bag are refused.

Include the observed inventory revision, selection generation and
both Belt slot references on pickups, automatic collection, slot moves, drops,
placed and shared storage transfers, consumable use and bucket actions. This lets the host validate the selection even if the
avatar update arrives later in the same frame. Only successful actions commit the
accompanying choice. An older generation cannot change either hand. Drinking and
filling or pouring a bucket keep the vessel in its original slot. The next host
snapshot acknowledges the accepted generation with the resulting slot references
and inventory.

The private inventory snapshot starts with an opaque 16-byte world identifier.
This same identifier persists in the optional schema 2 manifest field ProfileScope.
A rename retains it and a duplicate gets a fresh identifier. Only the local profile
holds pinned output IDs, keyed by player and world. No peer receives another
player's recipe list.

A slot move carries the observed source, destination and exact quantity. A
drop carries the source and quantity. The authority compares full stacks,
including contents and durability, and checks capacity before mutation. A
placed container transfer must match both its open visit and authoritative
storage revision. Shared has a revision too. A stale view receives fresh
inventory and storage snapshots. Accepted deposits release the empty hand.

Explicit Equip from Pack skips the other hand's reserved empty slot.
The host swaps the slots and equips the originating hand together. A request
that would displace the opposite hand fails before moving either stack. The
screen may highlight the destination on receipt without equipping it again.
Ordinary slot swaps move existing hand bindings with their stacks.

---

## 10. Player representation and avatar sync

### Player representation rules

| Player Type | Representation |
|---|---|
| Local player | Meta Horizon avatar in first-person when available: Full manifestation with FirstPerson view — hands, arms, and torso. The Avatars SDK's first-person geometry never includes the head or legs (deliberate SDK design with no override; the SDK is End-of-Feature at 40.0.1, so this is final). |
| Remote player | The ThirdPerson view of the Full manifestation includes legs. After admission, the server can share a profile ID with other admitted players via a filtered spawn snapshot or targeted RPC. Until it resolves the stream can pose the SDK default avatar. |
| Profile avatar unavailable (platform failure, no created avatar) | Present the SDK default Meta avatar once the first load attempt settles; keep retrying the profile load with backoff in the background. The fallback proxy shows only until the entity has something drawable. |
| Avatar SDK unavailable (editor, load failure) | Show only the local player's hands in first person. In a mirror and for a remote player, use one tracked block character. |
| Child account or child-restricted Meta profile path | Use Blockiverse fallback proxy avatar; do not request Meta profile/avatar lookup from Blockiverse code unless current Meta policy review explicitly permits it. A child device also never publishes a Meta user id and never fetches peers' profile avatars (its platform token chain never runs). |
| NPC/mob | Original articulated Blockiverse character. The [host population](voxel_living_settlements_ruleset.md#authority-and-persistence) supplies the pose and action. No Meta account or player avatar is used for a resident. |

Wait for the first accepted pose before drawing a remote character or its shadow.
The visible block character follows the smoothed head and hand anchors. It uses
the shadow rig's pose without casting another shadow. A silent avatar stream
restores the block character while head and hand poses are fresh. Stale tracking
hides the body, shadow and equipped item. Keep the SDK entity running while hidden
so that it can resume. A dedicated server only needs tracking anchors.

The owning client sends its selected Belt slot and acting hand when either changes.
Either controller can act. A successful world action transfers the visible item.
Pointing, navigating a menu, a rejected request and automatic collection leave it in place.
The host resolves the visible tool from that player's current inventory and replicates
the canonical item ID and hand on the avatar. The dedicated server filters spawn
snapshots and reliable updates per recipient. A peer that finishes its identity
challenge receives the current selection then. Clients attach the locally shipped mesh at the hand grip and clear it on
tool loss, stale tracking, or departure. The dedicated server needs only the state.

The Avatar SDK manager is a scene-authored, asset-configured object (bootstrapper-owned,
inactive until Quest runtime activates it): its serialized references to the Style-2 shader
configurations and GPU-skinning shaders are what ship those assets in the Android build.
The avatar entity root is the floor-level tracking origin — identity local pose under the
rig root (local) or the network player object (remote); it must never be moved to the head.

### Fallback proxy pose sync

| Field | Rule |
|---|---|
| Authority | The owner reports a pose. The host filters it for admission, sequence and validity, then forwards it to other admitted observers. |
| Transport | Unreliable RPC (`SendTo.Server` then `SendTo.SpecifiedInParams`). Skip late and duplicate poses. |
| Send rate | 30 Hz target. |
| Pose fields | Root position/rotation, head local pose, left hand local pose, right hand local pose, plus a send sequence. |
| Ordering | Each pose carries a monotonic sequence; a receiver drops any pose not newer than the last one applied. Unreliable delivery reorders, and applying a stale pose snaps a remote head backwards — the jitter VR punishes hardest. Comparison uses serial-number arithmetic so it survives the counter wrap. |
| Wire size | ~50 bytes. Root position is full precision (world coordinates); head/hand offsets are 16-bit fixed point over ±4 m; rotations use a 32-bit smallest-three packing (~0.16°). |
| Source | HMD/camera, left controller, right controller. |
| Remote smoothing | Interpolate remote pose over `50–100 ms`; do not delay local owner tracking. |

Meta Avatars are preferred when available. Keep the fallback proxy supported
for editor, offline, restricted-account and unavailable-SDK paths. Enable Meta
sample preset avatars or package sample preset assets only when the release
intentionally ships and discloses them.

### Meta avatar stream sync

| Field | Rule |
|---|---|
| Stream source | The owner records the first-person avatar on the same tracking rig as the local player. System overlays suspend capture. Replacing or disabling the provider ends access to its profile and frames. |
| Send rate | 15 Hz target. |
| Relay | The server forwards size-limited fragments from admitted owners to admitted observers. Reassemble only once per frame. |
| Identity | An entitled owner with a current eligible age result can publish a Meta user ID for avatar display. Zero means unresolved. Treat this display value as unverified. A device needs its own current eligibility result before it can request a peer's avatar. The server uses a separate proof for account-based admission. |
| Owner display | Hide fallback proxy when Meta avatar is ready. |
| Remote display | The proxy hides only when the remote entity is actually renderable AND a stream frame has posed it — a stream applied to a model-less entity must not hide the proxy (that renders the player invisible). |
| Failure mode | Continue showing fallback proxy when avatar stream is unavailable. |

### Gameplay authority separation

Avatar streams and rendered bodies are visual data. Never use a Meta profile or
animation frame to grant access. The server can reject an action using distance
from the most recent reported head. It must still validate admission, inventory,
world rules and the operation itself.

---

## 11. Movement and interaction sync

| System | Networking Rule |
|---|---|
| Head tracking | Local only for immediate rendering; replicated only as avatar pose. |
| Controller tracking | Local only for immediate interaction; replicated only as avatar pose. |
| Continuous movement | Local client simulation for comfort; no server correction for cooperative building unless later gameplay requires it. |
| Snap/continuous turn | Local comfort setting; no gameplay authority. |
| Teleport movement | Local locomotion provider; remote players see pose update. |
| Block ray interaction | Local ray can preview; only host delta commits world state. |
| UI interaction | Local only; no network sync except resulting gameplay command. |
| Pointer and dot | Per-controller feedback stays local. Replicate the selected item and acting hand through the existing pose and equipment state. |

For cooperative LAN building, players are trusted for their own position because there is no competitive scoring. When combat, hazards, or progression enforcement are added, player position should become server-validated or at least host-audited.

---

## 12. Multiplayer persistence

### Host-only save ownership

```ts
canSaveMultiplayerWorld = currentBoundary.Role == Host
```

| Action | Rule |
|---|---|
| Host start | Load saved multiplayer world before opening the LAN session. |
| Host shutdown | Save world before disconnecting clients. |
| Client shutdown | Do not save authoritative world. |
| Client disconnect | Clear pending requests and keep only local settings. |
| Save mismatch | Refuse to host if saved world metadata does not match initialized world metadata. |

### Default multiplayer save path

```txt
Application.persistentDataPath/Saves/multiplayer-world.vxlworld/
```

The multiplayer host uses the [same save format as solo worlds](voxel_save_versioning_schema.md).
An incompatible default LAN world stays in place. Host startup stops and offers a fresh
world. Only confirmation selects `Saves/Hosted/multiplayer-world.vxlworld/`. Subsequent
sessions resume that replacement. Explicit server paths never redirect.

### Required save metadata match

A multiplayer save may be restored only when these fields match the initialized host world:

```txt
worldPreset
width
height
depth
chunkSize
seed
waterRulesId, unitsPerCell and persisted world difficulty for hybrid worlds
terrainRevision and the applicable structureVersion, structureCatalogId and structureCatalogDigest
resolved instance and marker agreement for template worlds
```

Recommended future additions:

```txt
rulesetVersion
blockRegistryHash
itemRegistryHash
recipeRegistryHash
worldSaveSchemaVersion
```

---

## 13. Voice and social features

| Feature | Initial LAN Rule |
|---|---|
| Voice chat | Use Meta Quest party chat. |
| In-app microphone capture | Not implemented. |
| In-app voice moderation | Not implemented because the app does not transmit voice. |
| Player invites | Use platform-level flow later; LAN join by IP for the initial LAN release. |
| Player identity | Use Meta account/platform identity only when needed for avatars/platform features. |
| Age group policy | Signed-in avatar and identity-proof requests require current Teen or Adult eligibility and ownership. The detailed age signal, when available, must agree with the broad category. Both teen groups share the same policy. The game never stores the finer band. Cached data alone cannot grant access. Unknown, offline or child results preserve ordinary LAN play with fallback visuals. A server requiring a proof can decline the join. |
| Privacy | Joining can create a local bookmark with a room password. Peers exchange poses, equipment, gameplay state and eligible avatar data. The host receives the player's network address, local ID and inventory credential. A configured server sends the account ID and proof to Meta to verify access. |

If Blockiverse later adds in-app voice, this document must be updated before implementation. Required additions would include microphone permission flow, mute/block UI, moderation/reporting rules, voice privacy disclosures, parental controls, platform policy review, and packet-level voice transport rules.

---

## 14. Bandwidth and rate limits

### Current application-payload estimates

These are baseline estimates. For hybrid worlds, measure a sustained spill beyond eight cells and a late join during a spring-fed breach. Include queue depth, snapshot bytes, frame pacing, correction rate and actual changed cells per tick. Bound transmission work without dropping committed transfers. Do not send every unchanged cell or treat simulation updates as extra player requests.

| Message | Current Writer Capacity |
|---|---:|
| Client mutation request | 128 bytes |
| Host mutation delta broadcast | 160 bytes |
| Host rejection/result response | 128 bytes |
| Late-join snapshot header | 112 bytes |
| Late-join snapshot batch | 16-byte header and up to 4,000 bytes of block or simulation records |
| Fallback avatar pose | ~50 bytes per player per send (30 Hz), plus tracking byte and 4-byte height on owner submissions |
| LAN discovery beacon | <512 bytes, once per second while hosting |

For a two-player accepted client edit:

```txt
client -> host request:       ~128 bytes
host -> remote delta:         ~160 bytes
approximate total payload:    ~288 bytes
```

| Accepted Client Edits | Approximate Payload |
|---:|---:|
| 10 edits/sec | 2.88 KB/s |
| 20 edits/sec | 5.76 KB/s |

These estimates exclude Netcode headers, Unity Transport headers, retransmits, connection management, avatar updates, and external Quest party-chat traffic.

### Recommended edit-rate limits

| Source | Limit |
|---|---:|
| Client mutation requests accepted by the host | 30 requests/sec/client (`PerClientRequestRateLimiter`); excess is dropped, not queued |
| Client survival commands accepted by the host | Rate-limited per client on the same limiter |
| Client resync requests served by the host | 2 per 10 s/client — a resync re-sends the whole world |
| Held-trigger repeat edits | 10 accepted edits/sec/client default (client-side input pacing) |
| Batch world edit | Host-only; max 512 blocks per command for the initial LAN release |
| Late-join snapshot | 200 blocks, 125 markers or a bounded batch of water records. Warn above 10,000 changed blocks. |
| Pending commands | Max 64 pending per client for block edits and for survival commands (§7.5) |

The host limiter counts *requests received*, which is deliberately above the ~20 edits/sec a
player can physically produce: the limiter exists to bound a misbehaving client, while ordinary
held-trigger building is paced client-side and never reaches it.

### Reliability choices

| Data Type | Recommended Delivery |
|---|---|
| Block mutation requests | Reliable sequenced |
| Block mutation deltas | Reliable sequenced |
| Hybrid water changes | Reliable sequenced groups with complete bounded batches for larger updates. |
| Snapshot data | Reliable fragmented sequenced, batched under the transport payload ceiling (§2, §6) |
| Survival commands | Reliable sequenced |
| Inventory snapshots | Reliable fragmented sequenced |
| Fallback avatar pose | Unreliable owner→server→others RPC, sequence-gated on the receiver (§10) |
| Meta avatar stream | Unreliable, manually fragmented; tolerate dropped frames |
| LAN discovery beacon | UDP broadcast outside the Netcode transport entirely |

---

## 15. Error handling and reconnect

### Host disconnect behavior

Initial LAN implementation:

When a client loses the host:

1. Set state to `Disconnected`.
2. Clear pending mutation and survival command request dictionaries.
3. Clear buffered chunk deltas and the client recovery timers.
4. Keep the last entered join address.
5. Show reconnect/session-ended UI.
6. Prevent further gameplay commands.
7. Preserve local client settings only.

The initial LAN implementation does not support host migration.

Because the host is the only authoritative world owner, a host disconnect ends the session
instead of promoting a client. Shared progress is bounded by the host's last successful
multiplayer save: graceful host shutdown saves before disconnecting clients, while an
unexpected host loss can lose edits made since the previous host autosave. Clients must not
attempt to save or continue the authoritative world from their local mirrored snapshot.

### Future host migration support

Host migration is a future enhancement and is not required for the first multiplayer milestone.

Goals:

- Allow a multiplayer session to continue after host departure.
- Preserve world state without disconnecting remaining players.
- Maintain host-authoritative gameplay.

Required capabilities:

- Periodic authoritative world checkpoints.
- Transferable save metadata.
- Host election or explicit host promotion.
- Ownership rebinding.
- Inventory ownership transfer.
- Pending request cleanup.
- Full world resynchronization after migration.

Migration rules:

- Correctness is preferred over seamlessness.
- A short gameplay pause is acceptable.
- In-flight commands may be discarded during migration.
- Remaining clients must not continue simulation until a new authoritative host is established.
- A promoted host must serve a fresh authoritative snapshot before gameplay resumes.
- Divergent client-local world state must be discarded in favor of the promoted host's authoritative checkpoint.

Recommended host selection order:

1. Explicitly designated backup host.
2. Lowest latency connected player.
3. Longest connected player.
4. Manual host selection.

Host migration should not be implemented until:

- LAN co-op is stable.
- Late join is stable.
- Reconnect is stable.
- Save/load is stable.
- Prediction/reconciliation is stable.

### Client reconnect behavior

```ts
function RejoinPreviousHost(): void {
  state = StartingClient
  clearPendingRequests()
  startClient(lastJoinAddress)
  waitForHostSnapshot()
}
```

The reconnecting client receives a fresh authoritative snapshot. A local GUID identifies
the player for access lists. A device-local random key derives a separate 128-bit
reconnect credential per destination and transport via HMAC-SHA256. Equivalent default
ports and IPv6 spellings reuse the same destination. Different ports, names, IPs and
encryption modes can select different inventories. Only the list of endpoints remembered
before the first upgraded connection retains access to the old shared credential. See
[server security](../../engineering/server/security-posture.md) for the residual trust and backup risks.

### Host stop behavior

When the host intentionally stops:

1. Run host shutdown preparation.
2. Save authoritative world.
3. Shutdown NetworkManager.
4. Disconnect clients.
5. Clients show session-ended message.

### Failure status strings

| Failure | Player-Facing Message |
|---|---|
| Host unavailable | `Unable to reach LAN session. Check that the host is on the same LAN and try Join again.` |
| Host disconnected | `LAN session ended because the host disconnected. Use Join to reconnect when the LAN host is available again.` |
| Save failed on host shutdown | `Unable to stop LAN session because the multiplayer world could not be saved.` |
| Transport failure | `LAN session failed due to a transport error.` |
| Snapshot pending | `Waiting for host world state...` |

---

## 16. Security and cheat-resistance rules

LAN co-op is not a hostile competitive environment, but the host must still validate client input.

| Risk | Rule |
|---|---|
| Client sends out-of-bounds block edit | Reject and optionally rate-limit client. |
| Client sends unknown block ID | Reject. |
| Client sends stale expected block | Reject with authoritative correction. |
| Client sends impossible inventory transfer | Reject and send inventory snapshot. |
| Client sends duplicate request | Return duplicate result and snapshots; do not execute twice. |
| Client sends too many commands | Rate-limit and drop/reject excess. |
| Client registry mismatch | Reject the join outright with the specific mismatch reason (§5). A registry-mismatched peer is refused at the door, not allowed in with commands disabled. |
| Client edits a block it could not reach | Reject with `OutOfReach`. |
| Client modifies save locally | Ignored in multiplayer; host save is authoritative. |

### What the reach check is for *(amended 2026-08-22)*

**Reach validation is an anti-accident and anti-desync gate. It is not a defence against a
modified client, and must not be described or relied upon as one** — including on a self-hosted
dedicated server, where the temptation to read it as a security boundary is strongest.

The reason is structural, not a gap to be closed by tuning the number. The position the check
validates against is **authored by the client being validated**. There is no `NetworkTransform`
anywhere in the project; a player's server-side transform is written entirely from the
`AvatarPose` values that client publishes, with no speed, continuity, collision, or ground
validation. A modified client can therefore place its own head next to any loaded block, wait one
30 Hz pose tick, and submit an edit that both server-side gates accept. This is identical on a LAN
host and on a dedicated server.

What the check does buy, and why it stays: it catches desynchronised or stale client state, bounds
the blast radius of an ordinary bug, and stops a confused client from editing across the world. Those
are real and worth keeping.

Actual cheat-resistance needs server-side movement validation or a server-authoritative transform.
That is a separate piece of work with its own design cost, and it must not be smuggled in under the
heading of reach validation.

### One formula, one tolerance *(amended 2026-08-22)*

**Every server-side reach gate MUST call `BlockiverseInteractionLimits.IsWithinReach` with
`MaxHostValidatedReachMeters`.** No gate may define its own distance formula or its own limit.

| Rule | Value |
|---|---:|
| Local interaction reach | 6.0 m (`BlockiverseInteractionLimits.MaxBlockInteractionReachMeters`) |
| Host tolerance on top of it | 1.5 m (`HostReachToleranceMeters`) |
| Enforced server-side limit | 7.5 m (`MaxHostValidatedReachMeters`), measured to the edited block's **box**, never its centre |

The tolerance exists because the server's view of a remote head arrives at 30 Hz over unreliable
delivery and therefore trails the client's own view by up to a frame or two of locomotion;
enforcing exactly the local limit would reject legitimate edits made while moving. Measuring to the
box rather than the centre means the limit means the same thing regardless of which face the player
faces.

An earlier version of this section claimed the local preview and the host check "share one
implementation in `Blockiverse.Core` so they cannot drift apart." **They drifted.** The survival
command gate carried its own `Vector3.Distance` to the block *centre* at a hardcoded 6.0 m — tighter
than the chunk gate by the entire 1.5 m tolerance plus up to sqrt(3)/2 ≈ 0.87 m of centre-versus-box.
The visible symptom was a survival harvest or placement at the far end of reach being rejected as
`OutOfReach` while the identical creative edit succeeded. Sharing a helper is not the same as being
required to use it, which is why this is now a rule rather than an observation.

Gates currently bound by it: `MultiplayerChunkAuthoritySync.IsWithinHostValidatedReach` and
`MultiplayerSurvivalSync.IsBlockWithinInteractionReach`.

### Unresolvable requester position *(amended 2026-12-13)*

On both a listen host and a dedicated server, require a fresh, finite pose from
a connected guest for block edits, targeted survival commands, pickup and drop.
Reject before the first pose, while the rig is unavailable and after three
seconds without an update. Rotate the tracked head offset into world space
using the latest accepted root. Display interpolation would allow interactions
along a teleport path. Resume on the first fresh report. The client still
reports its position, so these checks cannot prove movement was legitimate.

Recommended additional host checks before public/cloud multiplayer:

```txt
line-of-sight check for block edits
role/permission check for creative edits
region protection check
cooldowns per command type
server-side inventory stack validation
```

---

## 17. Permissions and roles

### Initial LAN role model

| Role | Can Host | Can Join | Can Edit Blocks | Can Use Survival Commands | Can Save World | Can Stop Host Session |
|---|---:|---:|---:|---:|---:|---:|
| Host Player | Yes | — | Yes | Yes | Yes | Yes |
| LAN Client | No | Yes | Yes, host-validated | Yes, host-validated | No | Client disconnect only |

### Future role model

| Role | Permission Set |
|---|---|
| Owner | Full control, save, permissions, world settings. |
| Builder | Place/break blocks and use shared containers. |
| Survivor | Harvest, craft, use containers, limited block edits. |
| Visitor | Move, view, use non-mutating interactions. |

Region edits and manual template operations require offline Creative play. A previously saved build joins as ordinary world edits. Only the owner controls weather.

---

## 18. Cloud private worlds upgrade path

Cloud-hosted persistent private worlds are a future feature tracked in the execution plan. The current protocol should evolve without rewriting gameplay logic.

| Current LAN Host | Future Cloud Host |
|---|---|
| Player device owns authoritative world. | Dedicated cloud process owns authoritative world. |
| Join by LAN IP. | Join by invite/world ID. |
| Host saves to local persistent data. | Cloud saves to server storage. |
| Host stop ends session. | World spins down after idle timeout. |
| Quest party chat for voice. | Quest party chat may remain; in-app voice still optional. |

Required future additions:

```txt
world ownership records
invite/member list
cloud save snapshots
server authentication
session discovery
NAT traversal or relay if non-LAN
server process health checks
automatic spin-up/spin-down
moderation/reporting if public social features expand
```

---

### Quest invitations (opt-in, #317)

The [Quest social session proposal](../../planning/active/quest-social-sessions.md) selects Group Presence,
Destinations and native invitations for optional discovery. The initial proposal only resolves
nearby hosts on the same network. Keep normal LAN and self-hosted joining independent. A join
intent must never authorize access, select an arbitrary network target, bypass capacity or
transfer world authority. Preserve existing NGO and Unity Transport validation. Keep voice
outside the app. Do not add a cloud directory, Relay or a second identity service as part of
this change. Activation requires the roadmap, privacy and two-device gates in the proposal.

## 19. Testing and validation

### EditMode tests

| Test Area | Required Assertions |
|---|---|
| Block mutation authority | Host accepts valid edits, rejects invalid/stale edits, clients cannot commit directly. |
| Chunk delta log | Sequence IDs are nonzero, increasing, replayable, and wrap safely. |
| Join handshake | Payload carries the compatibility fields; each mismatch yields its own rejection reason; an unsigned payload never yields a specific one. |
| Snapshot batching | Round-trip `snapshotId` and `batchCount`. Keep each batch under the payload ceiling. Reject counts inconsistent with the full set of block, marker, water and public structure records. |
| Template admission | Match seed and registry but change one palette or marker. Reject the verified digest mismatch. Reject missing fields, invalid lengths and unexpected layouts. Local library changes do not change admission. |
| Structure snapshot | Reproduce the same baseline under different chunk orders. Reject duplicate markers within one instance and accept identical local marker IDs in separate homes. Abort adoption on a divergent baseline. |
| Avatar pose wire format | Compressed pose round-trips within visual tolerance; stale sequences are dropped; comparison survives the counter wrap. |
| LAN discovery beacon | Round-trips session details; rejects wrong join code, tampered payload, oversized payload, and missing source address; host names are sanitized. |
| Survival commands | Harvest/craft/crate commands are validated and do not duplicate on repeated request ID. |
| Inventory snapshots | Snapshot shape and contents round-trip. |
| Save metadata | Multiplayer save refuses mismatched dimensions/chunk size/seed. |
| Registry hash | Stable hash changes when registry definitions change. |

### PlayMode tests

| Test Area | Required Assertions |
|---|---|
| Late join at a multi-chunk home | Break a bed across a core chunk boundary and open a chest while a guest joins. Delay and duplicate batches, reconnect, then compare both cells, the released claim, chest contents and resident count on LAN and a headless private server. |
| Creative library isolation | Refuse network authoring and bulk placement. Delete the local design after an offline placement and host the save. Guests see the same build without receiving its file. |
| Village pool and spring valley | Breach and cap during late join. Compare total fill, per-cell state and the next discharge tick, including a dry override, an ordinary chunk edge and a closed core/frontier seam. |
| Competing transfers | Two clients scoop the last units. Duplicate, delay and reorder requests. Account for every unit in the world and buckets after rejoin at each difficulty. |
| Creative waterfall | Distinguish a one-block Water placement from a permanent Spring. Reconnect during draining and confirm no replicated source appears. |
| Host/client lifecycle | Host starts, client joins, both stop cleanly. |
| Client block edit | Client request is host-validated and converges on host/client. |
| Host block edit | Host edit broadcasts to connected clients. |
| Late join | Late join receives generated world + changed blocks. |
| Conflict | Competing edits converge to host-authoritative winner. |
| 100 ms simulated latency | Active block edit converges with no pending request left open. |
| Large late join | A world with far more changed blocks than fit one message syncs completely — every batch applied, no gaps. |
| Host reach check | An edit far outside the requesting player's reach is rejected; an adjacent edit still commits. |
| In-flight limits | The client refuses edits past the pending cap, ages out timed-out requests, and escalates to a resync. |
| Simulated packet loss | Ordered deltas eventually converge or trigger resync. |
| Host disconnect | Client sees session-ended/reconnect UI. |
| Host shutdown save | Saved edits reload before next hosted session. |

### Quest-device validation

Before store candidate:

```txt
Quest 3 host + Quest 3S client LAN smoke test
Quest 3S host + Quest 3 client LAN smoke test
same-router Wi-Fi test
LAN discovery test (host listed without typing an address)
discovery-blocked network test (manual address entry still joins)
mismatched-build join test (refusal shows an actionable reason)
blocked/unavailable host test
host disconnect/reconnect test
OVR Metrics or equivalent frame pacing capture
bandwidth capture for active block editing
avatar fallback test without Meta avatar availability
Meta avatar test when platform account support is configured
Quest party chat coexistence test
```

---

## 20. Implementation checklist

```txt
NetworkManager prefab
UnityTransport config
BlockiverseNetworkSession wrapper
LAN Host/Join/Stop menu
Session state status text
Host start preparation hook
Host shutdown preparation hook
BlockMutationAuthority pure C# validation
Client mutation request sender
Host mutation request handler
Host chunk delta broadcaster
Client ordered delta applier
Late-join snapshot sender/applier (batched)
Required hybrid rules verification and complete water checkpoint
Generation profile agreement, baseline validation and atomic structure updates
Atomic bucket changes and authoritative bore validation
Client resync request/serve path
LAN discovery beacon + session list
Survival command request/result protocol
Per-player host inventory map
Shared crate host inventory
Inventory and crate snapshots
Duplicate request tracking
Host-only save/load hooks
Fallback proxy avatar sync
Meta avatar stream relay
Reconnect/session-ended UX
Simulator latency tests
Simulator packet loss tests
Quest LAN smoke test plan
```

## Electricity and automation — Addendum M

The authority validates wire edits, refills, breaker changes, switches and pairing against permissions, reach and current state. Commit resources once and replicate authoritative topology and state, including late joins. No client-side prediction grants water or power. Required electrical rules and registry changes participate in compatibility checks. No new networking service is required.
