# Private voice pilot

## Offline Alpha

The ordinary application, including the next signed Alpha, uses authored resident dialogue. **Talk** opens recorded Chat and available questions. A version label cannot enable live dialogue, invitations, learned notes or microphone access. Alpha 46 used a different enrollment path. Earlier tickets and data stay in place and are ignored. The current helper rejects the retired Alpha option and same-package connections before contacting a headset.

Verify the offline APK with the [packaged cast check](../../scripts/npc_dialogue/README.md#verify-the-packaged-cast). Compare a clean export against an ordinary export built after the private development app. Both must use `dev.ericslutz.blockiversevr`, pass the Android signature, identity and network-only permission checks, and exclude pilot code, tickets, relay URLs, microphone declarations and the Android vault. The development player and the signed package both need independent evidence.

With isolated test data and the PC relay and network unavailable, open a new Survival world with a 384-block core at seed **6401**. Meet Nell at Wickkeeper Camp. Check the local voice, captions, a trade and a quest. Open settings and verify there is no NPC Memories action or microphone request. Repeat using a synthetic prior invitation in the isolated profile. Do not copy personal tickets or saves. Record simulator, device and wearer checks separately.

## Legacy side-by-side pilot

The remaining instructions apply only to the separate development app `dev.ericslutz.blockiversevr.voicepilot` on USB 8746. Keep previous installations and mappings intact. A headset operation, human test or paid experiment needs separate approval. Neither of the planned comparison pilots uses this package.

## Rehearse without a headset or a paid call

On the provisioned development PC, close the isolated simulator editor and run the following from the repository root.

```powershell
.\scripts\npc_dialogue\pilot.ps1 Rehearse
.\scripts\npc_dialogue\pilot.ps1 Rehearse -Case cast
```

The first command checks two explicitly submitted turns with Nell and a second visit. Only that visit’s previous reply is available for immediate follow-ups. Nell still remembers her approved gardening note on the next visit. The second checks each of the ten speakers, including speech playback, active mouth shapes, note isolation and cancellation. The commands use the closed desktop copy in `.tmp\N`. To use another matching isolated copy, pass `-Checkout` with its path. They stage a temporary PlayMode fixture and remove it after the editor exits. A synthetic adult profile, tracked controller input and fictional audio exercise the visit card in PlayMode. The local speech engines run for real. A scripted response replaces the paid dialogue request. The rehearsal cannot access a real microphone or spend the headset allowance.

## First headset conversation

1. Sign into the entitled adult Meta account on the headset. Use [Meta’s developer mode instructions](https://developers.meta.com/vr/documentation/android-apps/enable-developer-mode/). Connect one Quest directly to this PC, put it on, and accept **Allow USB debugging** for this computer. File access alone does not authorize debugging.
2. Open PowerShell in the Blockiverse VR repository. Run the two commands below. They read the existing owner configuration, verify the local service and APK, install or update a compatible development build, place the invitation in private app storage and set up the USB tunnel. No manual key or invite entry is needed.

   ```powershell
   .\scripts\npc_dialogue\pilot.ps1 Status
   .\scripts\npc_dialogue\pilot.ps1 Connect -SideBySide -Install
   ```

3. Keep the PC awake and the cable attached. Open **Blockiverse Voice Pilot** from **Library → Unknown Sources** on the Quest. Some library views show its package name, `dev.ericslutz.blockiversevr.voicepilot`. Start a fresh, solo **Survival** world. The simulator route uses seed **6401** with the fixed 384-block core. Meet Nell Alder at Wickkeeper Camp. Stay within three blocks with an unobstructed view. Point at her and press either Trigger. The recorded greeting uses no quota. Talk opens the local exchange. Select **Speak** from the first page for the separate voice route. The world keeps running.
4. Review the disclosure. Only after consent and permission, make a new press and hold **Speak** with either Trigger. Check the listening indicator. Release on the control to send. At 12 seconds capture stops and waits for release. Moving off, tracking loss, Mute, permission loss, focus loss or leaving the visit cancels capture. A second controller cannot send the first controller's audio. A submitted request can still consume its reservation.
5. For a first test, try *Please remember that I like gardening. What do you do here?* Wait for the positional reply, then check **Settings → Memories → Nell Alder**. A clear volunteered fact can become a note. Check another resident to confirm it stayed with Nell. Use **Status** to check the available budget.
6. After a cable reconnect or headset restart, run `.\scripts\npc_dialogue\pilot.ps1 Connect -SideBySide` without `-Install`. To finish, run **Disconnect -SideBySide** while still connected, then **Stop**. Disconnect removes the USB mapping and development invite. It leaves the app, world and memory vault intact.

   ```powershell
   .\scripts\npc_dialogue\pilot.ps1 Disconnect -SideBySide
   .\scripts\npc_dialogue\pilot.ps1 Stop
   ```

Always pass `-SideBySide` for Connect and Disconnect. The helper only provisions the separate, debuggable Voice Pilot on the owner profile. If USB drops, the relay may restore a missing loopback mapping only for the enrolled device with the same private invitation. The pilot still requires current Meta entitlement and an adult account.

For a shared view and numbered issue notes, follow the [paired Quest walkthrough](paired-quest-walkthrough.md). Launching a cast is independent of mic consent.

## What leaves the headset

The authenticated PC relay is bound to loopback port 8746. Android reaches it through [ADB reverse](https://developer.android.com/tools/adb). Unity verifies the configured certificate fingerprint and validity dates. The headset receives a relay-only invitation. The OpenAI credential, TLS private key and accounting database stay on the development PC. The relay connects directly to OpenAI.

The status check sends only the relay credential and an empty request to the PC. No speech, memories, account ID or upstream call is involved. With an active pilot, current adult entitlement, solo play, a nearby speaker and consent, each turn includes the active resident ID, local context, that resident’s enabled notes and a short audio buffer. The mode is fixed at consent. A change of PC route invalidates the request.

| PC mode | What reaches OpenAI | Speech heard in the game | Reserved calls per turn |
| --- | --- | --- | --- |
| `local_audio` (owner default) | Recognized words, character profile, local context and enabled notes | PC rendition with the same cast as the bundled recordings | 1 |
| `local_voice` | Also the microphone audio for recognition | Same PC cast | 2 |
| `turn` | Also the microphone audio and approved text for speech | OpenAI Realtime voice assigned to the resident | 3 |

The project has **model improvement sharing enabled**. OpenAI may train on eligible shared data. [OpenAI sharing settings](https://help.openai.com/en/articles/10306912-sharing-feedback-evaluation-and-fine-tuning-data-and-api-inputs-and-outputs-with-openai) and [API data controls](https://developers.openai.com/api/docs/guides/your-data/) describe that choice and retention. Standard abuse monitoring logs may be kept up to 30 days, longer where required. The game stores no microphone recordings or transcripts. Encrypted text reviews from the historical Alpha experiment are private to the owner. The separate development route never uses those records as context. Records over seven days old are pruned on the next write or read. This is separate from the editable notes. Forgetting a note on the headset cannot undo processing already performed by a provider. Avoid personal details.

## Identity, memories and play

- **Identity** comes from the [illustrated cast guide](../../Assets/Blockiverse/UI/Resources/People/guide.json). The [relay](../../scripts/npc_dialogue/conversation.py) freezes the records on startup. It selects the speaker by stable ID, including that resident’s history, voice direction, habits, work, goals and nine permanent connections. Canon changes only through authoring, a new build and a relay restart. A direct question about another named resident can select a reviewed first-person recording. Clara and Della remain life partners.
- **Player memories** occupy a separate [book](../../Assets/Blockiverse/Scripts/UI/NpcMemoryBook.cs) for the current Android app user, shared across that user's worlds. Each resident has a separate page. A turn can suggest one short, validated phrase volunteered in the speech. A successful response refreshes a matching note, changes a current goal or explicitly requested nickname, or adds a note. Repeats do not create duplicates. Up to eighteen personal notes and six topic summaries rotate separately. The PC selects up to eight for the model, including relevant older notes and recent topics. Edited notes stay protected. If every slot is protected, forget one to make room.
- **Storage** uses [Android Keystore and AES-GCM](../../scripts/npc_dialogue/android/ResidentVault.java) in the app’s no-backup directory. The Editor uses disposable data. Review, edit, forget, clear one resident, clear all or turn memory off in **Settings → NPC Memories**. Off pauses both saving and sharing. If storage cannot be verified, the game withholds notes. An edit during a pending exchange invalidates the old response.
- **Progress** belongs to the game. The PC sees bounded observations such as location, mood, standing, quest and recent events. The game checks the proposed reply, speaker, voice transcript, gesture, intent and memory. Only game rules can change feelings, agreements, prices, rewards or quests. Uncertain speech cannot penalize the player. Insults and broken commitments require confirmation. Forgetting a note leaves progression intact.

## What to listen and look for

At close range the lips should meet on **M**, **B** and **P**, spread on **EE**, and round on **OO**. Try the [Unity face review](../../TestResults/Unity/CharacterPilot/Faces.html#film) for a synthetic comparison. Choose **Talk offline** to check the recorded speech without using a call. Both the recordings and generated local speech include mouth poses timed to the final audio. Cloud speech without sound timings uses an audio estimate. Speech motion follows the audio playback position while the world keeps running. Closing the exchange should stop the voice and release the speech pose.

All characters, routes and headsets share a $5 cap per credit period. The separate daily safeguard is 20 turns per invitation per UTC day. Changing builds or reconnecting cannot replenish the allowance. In `local_audio`, the PC recognizes each question locally and reserves $0.006 for Fast processing for a recognized live turn. Check **Status** for the current balance. There is no timed cooldown between replies. Only one request runs at once. The shared cost ceiling and daily limit still apply. Recorded conversations and status checks use no calls.

A failed request can consume a reservation. Reservations set conservative limits. Actual charges may be lower. Restarting the PC, reinstalling the APK or clearing memories cannot refund a reservation. When the budget is exhausted, recorded conversations and the simulator rehearsal remain available.

## If the pilot stays offline

| What you see | What to check |
| --- | --- |
| USB unauthorized | Reconnect with a data cable, unlock the headset and accept its debugging prompt. Connect only the test Quest. |
| Only the normal greeting | Confirm the USB development APK is installed and provisioned. Verify solo Survival, adult entitlement, range and sight. Select **Speak** after the greeting. Unknown age, no entitlement or multiplayer leaves ordinary conversations available. |
| PC unavailable | Reconnect the cable, run **Status**, then **Connect -SideBySide** for Voice Pilot. An expired certificate or a changed fingerprint needs trusted reprovisioning. Never disable certificate checks. |
| No live turns remaining | The trial counter and current credit window are separate. Calls are reserved before processing. Failures and restarts do not return calls. No automatic retry or paid fallback occurs. |
| A recorded line instead of a generated reply | Check mic permission, speak clearly, stay within three blocks and check the USB connection and remaining allowance. Check for a fresh hold on Speak and release on the button. Talk is always local. A mismatch or failed response cannot update memories. |

For the simulator, testing procedures, model choices and accounting details, see the [engineering guide](../../scripts/npc_dialogue/README.md).
