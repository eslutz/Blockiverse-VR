# Blockiverse architecture plan — Addendum K

**Shared microphone capture and private-server spatial voice** · December 29, 2026

This addendum settles the voice decision in Sections 6 and 9 of the *Blockiverse architecture plan*. It replaces the earlier blanket exclusion of in-game voice for one session type. It defines planned behavior. It makes no claim that a current build can transmit speech.

## The decision

**Offer optional spatial voice to eligible players on access-controlled, player-operated dedicated servers.** Keep in-game voice off in solo play and player-hosted LAN co-op. Support optional avatar lip sync in all three. Keep Quest party chat available as an external alternative. Preserve the Quest solo and two-headset LAN priorities in Addenda E and J.

| Session | Optional local microphone use | What other players can receive |
| --- | --- | --- |
| Single-player | Avatar animation | Nothing. No network voice path exists. |
| LAN host or guest | Avatar animation | Permitted mouth movement in the avatar pose. No raw or compressed speech. |
| Dedicated private server | Avatar animation, voice chat, or both | Permitted pose values and, separately, one mono Opus stream per authorized speaker when voice is enabled. |

A Quest hosting another Quest on home Wi-Fi is a LAN game. A separate dedicated process on that same network can qualify for voice. Decide from the authenticated session and its capabilities. A hostname, a private IP address, a friend invitation or possession of the room password cannot establish who else is present.

## Getting permission to speak

Voice Chat starts **off**. Both the operator and each participating player must enable it. The operator can withdraw it for everyone. Enabling voice for a world never opens a player's microphone. Before the player opts in, show the destination, the potential audience and the fact that a private operator relays the sound. Require a deliberate player choice for the session. Remember mode, sensitivity and volume separately from permission to send.

**Voice Activation is the default mode after opt-in.** Detect speech with an adaptive threshold, room calibration and user-adjustable sensitivity. Keep a short, bounded lead-in only after the player enables voice and all other authorization checks pass. Keep transmission active briefly between syllables and suppress silence. Never include audio captured before opt-in, while muted or during an interruption.

**Push-to-Talk is an alternative.** Begin on a fresh press of a rebindable control. Send only while held. Release, input loss, focus loss and cancellation cut transmission immediately. No lead-in from before the press and no trailing speech after release. Continuous Open Microphone is a possible later choice, outside the initial release.

Use the controls defined in Addendum G. Never infer a voice choice from an old microphone grant, an avatar preference or a moving mouth.

| Action | Microphone-driven animation | Outgoing voice | Incoming voice |
| --- | --- | --- | --- |
| Deny or revoke OS microphone permission | Off | Off | Voice Chat turns off |
| Disable Microphone in the game | Off, with capture released | Off | Can continue |
| Mute Microphone | Unchanged | Off, with pending samples cleared | Can continue |
| Disable facial animation | Off | Unchanged | Unchanged |
| Turn Voice Chat off | Unchanged | Off | Off |

These choices never disable gameplay. Listening always requires a valid receive authorization and session opt-in. Restoring microphone access cannot turn chat back on.

## One capture owner, two consumers

The client owns at most one microphone session. For example, when a LAN player speaks, the client updates the local face and sends only mouth motion to the other headset. In a permitted private session, the same samples can also feed the voice encoder without a second recording session.

The capture service manages the device. Acquire it only while at least one permitted consumer needs it. Use bounded, short-lived memory. Neither consumer waits for the other. Release the device when the last consumer stops.

| Boundary | Responsibility |
| --- | --- |
| `IMicrophoneCapture` | Report permission, device availability, routing and capture state. Supply timestamped mono samples to approved consumers. Stop and clear pending work on loss of access. |
| `ILipSyncProvider` | Produce compact visemes or jaw motion locally. Apply immediately to the local avatar. Share permitted values over the existing transient pose path under Addendum A. |
| `IVoiceTransport` | Surface negotiated availability and separate send and receive authorization. Accept encoded frames only while authorized. Deliver frames with a server-assigned speaker and stream identity. Invalidate old streams on reset. |
| `IVoicePlayback` | Manage a bounded buffer, decoder, mute state and spatial source per active remote speaker. Flush and release them on departure or loss of authorization. |

Prefer a supported avatar provider that accepts the shared input or supplies permitted expressions without a competing capture session. A runtime that only supplies expressions cannot supply speech samples to the encoder. If concurrent use is unsupported, use a compatible local analyzer or the resting face. Never open a second recorder to work around platform routing.

Use a disabled transport for solo, LAN and unavailable voice. Do not instantiate a voice encoder, decoder or voice send queue in those sessions. The session adapter selects the implementation once and updates the capability on change. Avatar, gameplay and menu code consume the resulting state. Guard both ends of the network path as well.

Keep party audio, system playback, resident dialogue and private NPC speech experiments outside both inputs. A private NPC pilot has a separate build, consent and data path. Never redirect player speech into a pilot, model, transcription service or recording.

## Negotiating a private conversation

1. **Admit the player normally.** Keep Addendum C's exact compatibility checks and the operator's gameplay requirements. Complete the protected handshake before exchanging voice permissions. A saved destination or LAN discovery field such as `voiceMode` is only a hint.
2. **Verify the session.** Require a dedicated authority with restricted membership, a world voice switch, a compatible voice protocol and authenticated encryption on every participating connection. Negotiate the voice version, codec, frame duration, media clock and limits. Missing or incompatible optional support leaves voice off.
3. **Verify each participant.** Bind a current authenticated account to its live world membership. The server needs trustworthy evidence of voice eligibility under Addendum I. A client flag, room secret, display ID, reconnect token or account login alone is insufficient. Grant send and receive separately. Initially withhold both sending and listening for child or parent-managed accounts and whenever eligibility is unknown, stale or unverifiable. Follow Addendum I for parental authorization, reporting and the required review before changing that policy. Never broadcast age, account proofs or restriction reasons.
4. **Apply local choices.** Only start the send path when the participant has opted in, capture is permitted and available, mute is clear and the chosen input gate permits it. Authorize incoming audio independently of the local speaking gate. Show when speech is actually being sent.
5. **Recheck on change.** Apply revocations to queued and future traffic. A block, loss of membership, changed operator policy or expired proof takes effect without waiting for another join. Drop voice if required evidence cannot be refreshed. Leave otherwise authorized gameplay intact.

The [server security baseline](https://github.com/eslutz/Blockiverse-VR/blob/e9bc4b76da85b8edde80b194a2f31b5c8251ee71/docs/server/security-posture.md) permits configurations with encryption or identity checks disabled. Require verified DTLS protection on both client-to-server and server-to-recipient legs for voice. Validate the server identity and protected connection, including on a private network. Never fall back to plaintext. Disable voice on an otherwise permitted unprotected game connection. If the game itself requires secure admission, preserve that requirement.

This design protects traffic on each link. The relay can access the encoded speech. Explain that a modified server or another participant could record a conversation. The supplied software must never record, retain or transcribe conversations. Keep speech out of logs, analytics, crash reports, saves and player reports. A private invitation reduces exposure but cannot guarantee a trusted audience.

## From the speaker to the listener

**Encode once.** Use a maintained implementation of [Opus](https://www.rfc-editor.org/rfc/rfc6716.html), a low-delay audio codec, in speech mode. Start with one mono 20 ms frame per voice message. That gives 50 frames per second of continuous speech and balances delay against packet overhead and the impact of losing one frame. Transport batching can change the datagram count. Compare 16 and 24 kHz codec input sample rates, corresponding to 320 and 480 samples per frame and up to 8 and 12 kHz of audio bandwidth. The device capture rate and compressed bitrate in kb/s are separate choices. Test variable bitrate and silence suppression on both Quest models before fixing defaults.

**Carry live frames on the game connection.** Use Netcode for GameObjects and the existing UDP-based Unity Transport connection. Explicitly select `NetworkDelivery.UnreliableSequenced` in both directions for speech. Use acknowledged control messages for permissions, blocks and stream changes. Never retransmit speech. By the time a retry arrived, playback might already have passed it. Keep speech out of world snapshots. No second socket, port, managed voice provider or separate hosting service is needed initially.

**Identify the stream.** Use a server-bound stream generation, per-speaker frame sequence, media timestamp, bounded payload length and Opus payload. Derive the speaker from the authenticated sender. Ignore claimed identities. Handle sequence wrap, speech restarts and intentional silence. Reject stale generations, duplicates, impossible lengths, unexpected framing and over-budget traffic before forwarding. Bound per-client frames, bytes, bursts and total fan-out. Keep a frame within the available unfragmented payload budget.

**Relay without mixing.** For each frame, enforce membership, current send rights, world policy and limits. Forward only to other opted-in, eligible recipients in that world, applying blocks in both directions. Suppress muted routes where supported and always enforce local mute. Validate the envelope without decoding speech. Clients must also handle invalid codec data safely. Never mix, decode, record or persist audio on the server. Discard forwarded or expired data immediately. Keep only the short-lived state needed for delivery and abuse controls.

**Play on time.** Start with an adaptive 40–80 ms jitter buffer per speaker, roughly two to four frames. Bound its growth and discard expired frames. [Unity Transport's sequenced stage](https://docs.unity3d.com/Packages/com.unity.transport@6.7/api/Unity.Networking.Transport.UnreliableSequencedPipelineStage.html) discards out-of-order packets before the application sees them. The buffer smooths delivery timing and cannot recover those packets. Reordering at the application level would require a transport mode that delivers out-of-order frames.

**Handle gaps.** Use [Opus packet-loss concealment](https://opus-codec.org/docs/opus_api-1.5/group__opus__decoder.html) for short gaps, then fade to silence. Evaluate in-band forward error correction only when the next frame arrives in time. Never conceal an intentional pause as continuous speech.

**Place the voice in the world.** Decode each speaker separately into a mono [Unity AudioSource](https://docs.unity3d.com/6000.0/Documentation/Manual/AudioSource-reference.html) attached to the remote avatar's head. Let Unity or the selected spatializer generate stereo output from the listener's orientation, relative position and distance. Preserve distinct sources for simultaneous speakers. Suppress playback until the correct avatar is bound. Test occlusion later. Distance attenuation changes what a listener hears. Only server-side filtering restricts who receives packets. Disclose that initial delivery can reach all permitted participants in the world.

## Interruptions and performance

A voice fault must never disconnect a healthy game, change inventory, delay a world save or invalidate a pose. On suspension, profile change, disconnect or removal of voice permission, stop the affected paths and clear queued samples, lead-in, decoder state and stale speaker indicators. Discard late callbacks from the previous session. Invalidate the old stream. Require a fresh authorization and deliberate resume before sending again. A temporary loss of microphone routing can leave permitted listening active. Clear the send queue and require a fresh action to resume speaking after a party-chat switch. Never replay buffered audio on return. See Addendum B.

Use the current four-player dedicated support limit in Addendum E to test up to three remote speakers per listener. Bound decoder and source pools, buffers, work per update and relay bandwidth. Give world updates priority. Measure whether different speakers or unrelated sequenced messages suppress one another on a shared connection. If measurements show material contention, try isolating media sequencing first. Consider a separate voice port or service behind the same interface only if performance, security or maintenance evidence justifies the extra deployment work. Apply Addendum H's sustained Quest measurements.

## Delivery and acceptance

| Stage | Evidence required |
| --- | --- |
| 1. Shared input and lip sync | On Quest 3 and 3S, deny, grant and revoke access. Switch profiles and party routing. Verify one capture owner, immediate local movement, remote pose only and neutral recovery. Inspect outgoing message types in solo and both LAN roles. No raw samples, encoded speech or voice subscriptions may leave the client. |
| 2. Private-server prototype | Keep testing to controlled participants and synthetic audio until identity, protected transport, eligibility checks and rate limits work. Exercise the full four-player case, simultaneous speech, activation, push-to-talk, mute, block, volume and moving sources. Connect a compatible participant without voice. Verify a disabled world, an open server and a plaintext connection carry no voice. |
| 3. Production readiness | Test rejected, stale and missing proofs in both directions, malformed traffic, overload, loss, jitter, interrupted input, server restart, profile replacement and reconnect. Verify no stale playback, no capture after OS revocation, no voice after withdrawal of chat consent even if lip sync continues, no voice artifacts in diagnostics and uninterrupted permitted gameplay. Complete on-device performance, accessibility, reporting, platform, privacy and legal review before enabling release voice. |

## Canonical guidance to reconcile before implementation

Use this decision where older guidance says all communication is external. Preserve the earlier LAN prohibition on transmitting speech. The implementation change must update the applicable rules and checks together.

| Project area | Required change |
| --- | --- |
| Architecture plan §§6 and 9, roadmap and player capabilities | Record this scoped decision, keep the phased rollout and distinguish ordinary microphone uses from private NPC pilots. |
| Multiplayer and networking rules, especially §13, and server operator guide | Document opt-in capability negotiation, protected identity, access restrictions, limits, routing, recovery and negative tests. Preserve external party chat. |
| Audio/VFX rules and Survival menus | Separate player voice volume and limits from resident dialogue, ambient effects and externally managed party chat. Document capture, lip sync and communication controls in every session. |
| Living Settlements, Android packaging and release checks | Keep recorded residents and private pilots separate. Permit microphone access only for intentionally included features. Check manifests, validators and the exact signed package. |
| Store declarations, data inventory and privacy notice | Distinguish local analysis, replicated expression values and relayed speech. Review recipients, operator responsibilities, account restrictions, reporting and retention under Addendum I. |
