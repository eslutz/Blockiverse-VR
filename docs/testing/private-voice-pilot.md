# Private voice pilot

## Invited tester on signed Alpha

The standard Alpha release version (for example `0.1.0-alpha.run43.1.123abcd`) includes optional microphone support. The ordinary release and development builds omit it. An installed Alpha update retains the app files of the same Quest profile. Do not promote a pilot-enabled binary to a wider channel. Build a new ordinary release instead.

Use the owner's development PC and the authorized Quest owner profile. Install Blockiverse VR from the Meta Alpha channel, then connect the headset by USB. Run `.\scripts\npc_dialogue\pilot.ps1 Connect -Alpha` from the repository. Repeat after restarting the PC. This command verifies the Alpha access ticket, the PC service and the USB mapping. An exhausted ledger allows enrollment only. Approving further calls is a separate decision.

The running PC relay checks the USB route every eight seconds. If Unity, Developer Hub or a cable reconnect clears it, the relay restores a missing mapping only for the enrolled headset with the same owner profile and verified ticket. It leaves occupied ports alone. No background service remains after stopping the relay. If the link is still missing, check USB debugging and run `Connect -Alpha` again.

The invitation is a bearer capability provisioned to the owner's Android app-specific files, separate from the development invite. Protect the headset, USB debugging and files. Do not copy or share the ticket. The player checks the SHA-256 commitment to the ticket and pinned local certificate. The relay checks activation and shares one spending ledger across both apps. To revoke, run `.\scripts\npc_dialogue\pilot.ps1 Disconnect -Alpha` while connected. Replacing the PC invitation requires a new verifier and build. This is profile enrollment, independent of Alpha channel membership. The signing key and OpenAI credentials remain off the headset.

Without enrollment, Talk uses authored dialogue and the memory settings stay hidden. The owner accepts the local route, OpenAI sharing, PC review and retention terms during enrollment. See [review setup](../../scripts/npc_dialogue/README.md#owner-only-alpha-conversation-review). In solo Survival with verified adult entitlement, choose **Talk** near Nell. Allow Android microphone permission once. Grant it in Quest app settings if previously denied.

### Alpha headset check

1. Start seed **6401**, Small. At Wickkeeper Camp (86, 72) select Nell, then Talk. The panel disappears. Watch for her attention and a small nod as you speak. No jump or hold button is needed.
2. Introduce yourself naturally, ask what she calls you and mention an interest. After her reply, revisit and ask about both. Review her notes separately from another resident.
3. Listen for the music and ambience to soften when Talk starts. Interrupt a long reply with a different question. Her audio and lip movements should stop, including the old caption. She should address the interruption without assuming you heard the rest. Test twice with headset speakers and once with headphones. During a quiet reply, confirm she does not answer her own voice. When you leave, check that both backgrounds return smoothly to the levels you selected, including mute.
4. Pause briefly within a sentence, then pause for half a second at its end. Tap Nell again or walk away. Verify the mic indicator ends and world controls return. Try the same checks after removing the USB cable. Record any failures and check the PC allowance.

The separate development app instructions do not apply to signed Alpha.



This is the owner test for the ten named residents in Blockiverse VR. It runs in a development APK with the matching Windows PC online and a USB data cable attached. The ordinary build has recorded dialogue and no microphone access.

## Rehearse without a headset or a paid call

On the provisioned development PC, close the isolated simulator editor and run the following from the repository root.

```powershell
.\scripts\npc_dialogue\pilot.ps1 Rehearse
.\scripts\npc_dialogue\pilot.ps1 Rehearse -Case cast
```

The first command checks an automatic follow-up with Nell and a second visit. Only that visit’s previous reply is available for immediate follow-ups. Nell still remembers her approved gardening note on the next visit. The second checks each of the ten speakers, including speech playback, active mouth shapes, note isolation and cancellation. The commands use the closed desktop copy in `.tmp\N`. To use another matching isolated copy, pass `-Checkout` with its path. They stage a temporary PlayMode fixture and remove it after the editor exits. A synthetic adult profile and fictional audio exercise the journal in Meta XR Simulator. The local speech engines run for real. A scripted response replaces the paid dialogue request. The rehearsal cannot access a real microphone or spend the headset allowance.

## First headset conversation

1. Sign into the entitled adult Meta account on the headset. Use [Meta’s developer mode instructions](https://developers.meta.com/vr/documentation/android-apps/enable-developer-mode/). Connect one Quest directly to this PC, put it on, and accept **Allow USB debugging** for this computer. File access alone does not authorize debugging.
2. Open PowerShell in the Blockiverse VR repository. Run the two commands below. They read the existing owner configuration, verify the local service and APK, install or update a compatible development build, place the invitation in private app storage and set up the USB tunnel. No manual key or invite entry is needed.

   ```powershell
   .\scripts\npc_dialogue\pilot.ps1 Status
   .\scripts\npc_dialogue\pilot.ps1 Connect -SideBySide -Install
   ```

3. Keep the PC awake and the cable attached. Open **Blockiverse Voice Pilot** from **Library → Unknown Sources** on the Quest. Some library views show its package name, `dev.ericslutz.blockiversevr.voicepilot`. Start a fresh, solo **Survival** world. The simulator route uses seed **6401** with the default size. Meet Nell Alder at Wickkeeper Camp. Stay within three blocks with an unobstructed view. Point at her and press the trigger. Choose **Talk** on the small panel. The world keeps running. The initial recorded greeting uses no quota. **Journal** is a separate reading and trade view.
4. On a route without prior enrollment, read the disclosure before granting permission. Speak naturally. A half-second pause or twelve-second clip limit submits a turn. Tap the resident again or walk away to stop. Twenty-five seconds of inactivity also stops capture. A submitted request can still consume its reservation.
5. For a first test, try *Please remember that I like gardening. What do you do here?* Wait for the positional reply, then check **Settings → NPC Memories → Nell Alder**. A clear volunteered fact can become a note. Check another resident to confirm it stayed with Nell. Use **Status** to check the available budget.
6. After a cable reconnect or headset restart, run `.\scripts\npc_dialogue\pilot.ps1 Connect -SideBySide` without `-Install`. To finish, run **Disconnect** while still connected, then **Stop**. Disconnect removes the USB mapping and development invite. It leaves the app, world and memory vault intact.

   ```powershell
   .\scripts\npc_dialogue\pilot.ps1 Disconnect -SideBySide
   .\scripts\npc_dialogue\pilot.ps1 Stop
   ```

Use `-SideBySide` when you have a signed Alpha or store installation. This keeps each app’s saves, settings, permissions and encrypted notes separate. The pilot still requires live Meta entitlement and an adult account. A successful install or USB check alone cannot establish eligibility. If the pilot has no live access, check the account and app configuration and leave Alpha installed.

For an existing same-ID development installation, omit `-SideBySide` from both commands and open **Blockiverse**. The installer refuses non-development replacements, signature conflicts and downgrades. It never uninstalls an app or clears its data.

For a shared view and numbered issue notes, follow the [paired Quest walkthrough](paired-quest-walkthrough.md). Launching a cast is independent of mic consent.

## What leaves the headset

The authenticated PC relay is bound to loopback port 8746. Android reaches it through [ADB reverse](https://developer.android.com/tools/adb). Unity verifies the configured certificate fingerprint and validity dates. The headset receives a relay-only invitation. The OpenAI credential, TLS private key and accounting database stay on the development PC. The relay connects directly to OpenAI.

The status check sends only the relay credential and an empty request to the PC. No speech, memories, account ID or upstream call is involved. With an active pilot, current adult entitlement, solo play, a nearby speaker and consent, each turn includes the active resident ID, local context, that resident’s enabled notes and a short audio buffer. The mode is fixed at consent. A change of PC route invalidates the request.

| PC mode | What reaches OpenAI | Speech heard in the game | Reserved calls per turn |
| --- | --- | --- | --- |
| `local_audio` (owner default) | Recognized words, character profile, local context and enabled notes | PC rendition with the same cast as the bundled recordings | 1 |
| `local_voice` | Also the microphone audio for recognition | Same PC cast | 2 |
| `turn` | Also the microphone audio and approved text for speech | OpenAI Realtime voice assigned to the resident | 3 |

The project has **model improvement sharing enabled**. OpenAI may train on eligible shared data. [OpenAI sharing settings](https://help.openai.com/en/articles/10306912-sharing-feedback-evaluation-and-fine-tuning-data-and-api-inputs-and-outputs-with-openai) and [API data controls](https://developers.openai.com/api/docs/guides/your-data/) describe that choice and retention. Standard abuse monitoring logs may be kept up to 30 days, longer where required. The game stores no microphone recordings or transcripts. For the enrolled owner, encrypted text review on the PC keeps both sides of successful turns and timings. Records over seven days old are pruned on the next write or read. This is separate from the editable notes. Forgetting a note on the headset cannot undo processing already performed by a provider. Avoid personal details.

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
| Only the normal greeting | Confirm the USB development APK is installed and provisioned. Verify solo Survival, adult entitlement, range and sight. Select **Talk** after the greeting. Unknown age, no entitlement or multiplayer leaves ordinary conversations available. |
| PC unavailable | Reconnect the cable, run **Status**, then **Connect -Alpha** for Alpha or **Connect -SideBySide** for Voice Pilot. An expired certificate or a changed fingerprint needs trusted reprovisioning. Never disable certificate checks. |
| No live turns remaining | The trial counter and current credit window are separate. Calls are reserved before processing. Failures and restarts do not return calls. No automatic retry or paid fallback occurs. |
| A recorded line instead of a generated reply | Check mic permission, speak clearly, stay within three blocks and check the USB connection and remaining allowance. Choose Talk and wait for the panel to disappear. A mismatch or failed response cannot update memories. |

For the simulator, testing procedures, model choices and accounting details, see the [engineering guide](../../scripts/npc_dialogue/README.md).
