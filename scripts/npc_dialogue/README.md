# Resident speech and the supervised voice pilot

## Record all new stories for Alpha

Use [recording_manifest.json](recording_manifest.json) as the complete recording
script for all ten residents. Every line needs an approved performance.
The Group 1 import includes 124 approved story lines, 613 replacement
performances and 256 unchanged originals. The cast uses 993 timing tracks.
The historical workshop presets predate the approved recast. Keep the
imported audio and matching bank together. Do not regenerate the original
cast or worker reactions from the historical presets.

1. From the repository root, use Python 3.11 or later with Git LFS materialized.
   After a reviewed [story script](../../Assets/Blockiverse/UI/Resources/People/stories.json)
   edit, run `python -B scripts/npc_dialogue/recordings.py --manifest scripts/npc_dialogue/recording_manifest.json`.
   Review and track that entire manifest. Each row includes its stable line ID,
   resident, exact subtitle, scene, unlock, direction, pronunciation and a
   reference from the existing cast. Find reference files under
   `Assets/Blockiverse/Audio/Resources/Speech`. Keep original subtitles and
   recordings intact. Export the matching spreadsheet with
   `python -B scripts/npc_dialogue/recordings.py --csv <path.csv>`.
2. Stage new takes **outside the repository** in a separate folder. Use the
   manifest's relative `file` path for each take. Save mono 24 kHz PCM16 WAV
   with a 44-byte header, 0.7–18 seconds exclusive, peak 1351–31129 in absolute
   sample units and 50 ms below 165 at each end. Keep the recording and
   pronunciation faithful to the exact displayed words.
3. **WAVs alone are enough for delivery.** Run
   `python -B scripts/npc_dialogue/recordings.py --draft-timing <folder>`
   on any batch to estimate missing shapes from the recording's energy and
   frequency changes. This local step needs no model and never generates audio.
   It leaves existing cues untouched. If you replace a WAV, set the previous
   cues aside first. These estimates need timing review, especially lip closures.
   Check and adjust against each take or supply reviewed cues directly.
   The sidecar uses the same filename with
   `.poses` replacing `.wav`, plain ASCII with one digit for each 240 samples
   (10 ms, round the last group up). Begin and end at rest. Use 0 for rest,
   1 for closed lips, 2 for teeth on lip, 3 for dental, 4 for spread, 5 for open,
   6 for rounded, 7 for softly rounded and 8 for mid. The importer computes jaw
   levels from the supplied WAV and keeps the original BVM1 tracks unchanged.
4. Run `python -B scripts/npc_dialogue/recordings.py --review <folder>`.
   This prepares a new `review.json` in the staging folder with **no approvals**.
   Listen to each take for voice identity, intelligibility, levels and subtitle
   match. Check lip movement and obtain Eric's approval before changing that
   row's `approved` from `false` to `true`. Keep the script and audio hashes
   untouched. Any change to the script, audio or timing requires a new review.
5. Once the full cast passes, run
   `python -B scripts/npc_dialogue/recordings.py --import-reviewed <folder>`.
   Include the approved WAVs, Unity metadata, performance index, timing bank and
   `scripts/npc_dialogue/recording_approvals.json` in the review. If a caption
   changes after import, explicitly review and retire the orphaned WAV and its
   metadata. The tool will block on unexpected recordings.
6. Run `python -B scripts/npc_dialogue/recordings.py` to check drafts and
   print progress by resident. Use `--release` before the release-triggering
   merge and again before upload. Missing approval blocks Alpha even outside
   the benchmark scenes. Confirm the packaged per-resident counts against the
   source totals using the [APK check](#verify-the-packaged-cast) and verify
   spatial playback in Unity.

The historical pilot and original cast workflows below are separate from the
offline Alpha recording handoff.

## Turn taking and resident memory

The separate private app asks for Android microphone permission once per install. If denied, use Quest app permissions to enable it. During Talk the resident listens with a slight lean and nod, then glances aside while preparing an answer. Quest uses Android VOICE_COMMUNICATION capture, hardware echo cancellation where supported and a delayed PCM reference to suppress playback. Five sustained 20 ms frames of varying near speech can interrupt a pending turn or playback. A cancelled POST may still use its reservation. The PC keeps only finished words from the interrupted reply using the playback cursor, a 100 ms mixer margin and matched word boundaries. An answer still in flight or with uncertain timing contributes no words. If Android voice capture is unavailable, Unity microphone capture alternates between recording and playback. Leaving, loss of focus, a permission change or the silence timeout stops capture.

The updated headset keeps 18 personal facts and six short topic summaries per resident in the encrypted vault. A clear turn can suggest one verified phrase. When no new personal fact takes priority it can summarize a discussion as a topic. Repeated notes refresh their position. Names and user edits are protected. The PC chooses at most eight notes for the model by relevance, recency and priority, retaining the latest two topics when available. Settings can edit or forget either type. Turning memory off stops persistence and retrieval, while short conversational context remains available within the active visit. Review files are never a source of memories.

## Historical Alpha conversation review

Alpha 46 allowed owner enrollment for live dialogue. This branch ignores the old enrollment, including active markers. The relay no longer accepts or issues derived Alpha tickets. Existing encrypted text reviews stay private on the owner PC. The historical review tool prunes records older than seven days on access. Never use real reviews for fixtures or prompts.

Ordinary play uses authored lines, caption bubbles and spatial recordings. The [cast](../../Assets/Blockiverse/UI/Resources/People/guide.json) supplies the permanent bonds, public facts, delivery notes and assigned provider voices. This development set has distinct locally generated performances for all ten adults. Neither Internet access nor an API key is required to hear them. The PC can synthesize new validated replies with that same cast. The OpenAI voice assignments are a separate casting test. Compare their delivery before using them outside the private pilot.

## Review the game recordings offline

Use Python 3.11 or newer from the repository root with Git LFS materialized. No voice model is needed for these commands. Install FFmpeg separately for the browser copies. Supply the path to its executable.

```sh
python -B -m unittest discover -s scripts/npc_dialogue
python scripts/npc_dialogue/author.py --review
python scripts/npc_dialogue/booth.py --ffmpeg /path/to/ffmpeg
python scripts/npc_dialogue/preview.py --bundled --prepare
```

- `TestResults/Unity/CharacterPilot/Voices.html` contains the entire English script. Click a resident, filter for a mood or scene, or select **Whole cast**. Choose **Compare cast** to hear the other residents respond to the same situation. For lines shared by Clara and Della, **Same line** compares the two readings. **Both sides** filters the library to the two accounts of a connection. Select a pair and choose **Play both sides** to hear them in sequence. The Journal also links directly to each pair. When the chaptered film is present, select **Watch pair** to see the same two lines on the characters in Unity. **Retake** flags the current performance. Add a time and export notes before closing the tab. The MP3s are small browser copies.
- The last command prepares two lines per actor using the actual game WAVs. Run the Unity batch method `Blockiverse.Editor.FieldArtReview.Dialogue` with graphics, then `python scripts/npc_dialogue/preview.py --ffmpeg /path/to/ffmpeg --film`. Supply the same `--project` to both Python commands when capturing in an isolated Unity project. `Dialogue.html` embeds all twenty Unity clips. `Blockiverse-voices.wav` is a lossless sampler. With FFmpeg and libass, the optional `--film` switch also creates a captioned MP4 with ten chapters, one per resident. Each pair shows two different emotions. The tooling checks recording digests and decoded frame counts. Keep these review artifacts outside Assets.
- Keep `NPC Caption Bubbles` on or turn them off independently of `NPC Dialogue Volume`. The performer loads a line on demand, uses sample-timed mouth motion and unloads the decoded audio after playback. Only the reply's spoken part is voiced; its journal detail (passed as `detail:` in the C# source) never enters the script. The journal can still show an objective, trade contents or controls beneath it.

- The [interactive companion](../art/living/README.md) uses the game recordings with actual simulation responses. `Journal.html` lets you search the reference while `World.html` follows decisions through to their outcome. For new speaking characters, provide a profile, individual delivery, permanent connections, authored lines, a local cast assignment and a private pilot profile. Run the dialogue and simulation fixtures before packaging.

### Test the Unity exchange without live access

Stage [BlockiverseResidentExchange.cs](../unity/review/BlockiverseResidentExchange.cs) in the isolated project's `Assets/Blockiverse/Tests/EditMode` folder. Point `BLOCKIVERSE_EXCHANGE_TEST` at the same empty absolute folder for the two Unity runs and the Python process.

1. Run the EditMode filter `ExportSyntheticResidentRequests`. Unity serializes a generated tone for each resident at the shortest and longest accepted durations. Each resident has a different synthetic note. The second round disables memory sharing.
2. From the checkout with the WAV files, run `python -B -m unittest discover -s scripts/npc_dialogue -p test_conversations.py -k test_unity_buffers`. The in-process relay fixture uses temporary accounting, mock recognition and dialogue, and real local recordings. It also writes the 90 speaker and subject selections returned for connection questions. No microphone, invitation file, account or network connection is used.
3. Run the EditMode filters `ValidateBufferedResidentResponses;ValidateRecordedConnections`. Unity resolves the 90 selections to playable local assets and checks that the Journal is unchanged. For synthesized replies, Unity checks the speaker, intent, note and PCM, rejects a wrong speaker, and reads the speaker samples back from an AudioClip. Remove the temporary fixture and unset the variable before ordinary tests. These checks do not establish the sound or accuracy of a future live service.

### Check continuity without a provider

With the local models below installed, run the exchange test a second time using `-k test_local_cast_rehearsal` and set `BLOCKIVERSE_CAST_REHEARSAL` to the absolute workshop directory for this test process. Run only the Unity filter `ValidateBufferedResidentResponses` on this second folder. The provider and accounting clock remain simulated. Nell goes first. The test stages two new replies per resident across seven emotions. A local recognizer hears only the generated reply with no text hint. The relay and Unity both verify the words before playback.

For side-by-side review, keep the synthetic exchange in a different directory from the first run. Supply that rehearsal directory to `python scripts/npc_dialogue/readthrough.py --rehearsal <exchange-directory>` after generating the mood takes. Open **Voice match** in `Range.html`. Each pair starts with a bundled game recording, then plays the new sentence in the same voice and mood. The page uses only the fixed [test lines](cast_scenes.py) and cast WAVs. Never point it at a live conversation or export real player data.

### Conversations about another resident

The [illustrated guide](../../Assets/Blockiverse/UI/Resources/People/guide.json) stores two first-person accounts per connection. Keep `fromA` and `toneA` with speaker `a`, and `fromB` and `toneB` with speaker `b`. The same text selects the recording in Unity and the browser. In the game, stand near the speaker and choose **People → Connections → Ask about** after meeting both people.

For a private voice question, the PC still recognizes speech and interprets the request. A clear question naming one other resident can select an approved account. The relay then returns just the speaker and subject IDs. Unity checks the identities, discovery, standing, distance and sight line before playing the bundled clip. No synthesis, treatment change or memory update occurs on this path. The full call allowance for a turn stays reserved even when synthesis is skipped.

### Film the two perspectives

Run the same Unity capture in a second pass for the paired accounts. Each preparation writes its own `Readings/takes.json`, so finish the twenty-line sampler first. All frame and film outputs live outside Assets.

1. From the source checkout, run `python scripts/npc_dialogue/stories.py --project <isolated-project> --prepare`.
2. Execute `Blockiverse.Editor.FieldArtReview.Dialogue` in the matching Unity project with graphics. Check for two performances per connection.
3. Run `python scripts/npc_dialogue/stories.py --project <isolated-project> --ffmpeg <path-to-ffmpeg>`. The film uses the bundled recordings, the exact Unity performance frames, hard captions and one chapter per pair. Each of the ten residents appears once in the first five chapters.
4. Rebuild `booth.py` before packaging. It verifies the movie and each linked recording against the chapter receipt before it offers **Watch pair**.

## Record and verify changes locally

This historical workflow covers the original C# lines and cast connections.
Use [the recording handoff](#record-all-new-stories-for-alpha) for the new
resident stories. The synthesis commands skip externally supplied lines, and
`align_cast.py --bake` refuses to overwrite a bank containing approved external
performances. Verification without `--bake` covers the entire installed cast.

1. Edit the authored C# dialogue, including character-specific branches, then run `python scripts/npc_dialogue/author.py --sync --review`. Review the offline script in `.tmp/blockiverse-dialogue/auditions/script.json` and changes to `performances.txt`. Each WAV path uses the speaker ID and the first 24 hex characters of the SHA-256 of the exact UTF-8 caption.
2. For the local recording workshop use an isolated environment with `kokoro-onnx==0.6.1`, `onnxruntime==1.32.0`, `onnx==1.23.2` and NumPy. Use the [Kokoro 1.0 float ONNX and voices](https://github.com/thewh1teagle/kokoro-onnx/releases/tag/model-files-v1.0). Put `kokoro-v1.0.onnx` and `voices-v1.0.bin` in `.tmp/voice-workshop/`. The workshop checks the file digests. See the [base model card](https://huggingface.co/hexgrad/Kokoro-82M) for provenance. Never include model weights, caches or Python runtimes in Unity.
3. `workshop.py` alone renders the twenty sample lines to the ignored cast directory. `workshop.py --script` renders each scripted speaker and caption under `.tmp/character-pilot/ensemble/`. Each role has a two-style blend, register and cadence. Direction changes pitch, pauses and vocal effort. Only changed takes are rerendered. Run scripts here with `python scripts/npc_dialogue/<script>`.
   - To audition a controlled comparison, run `python scripts/npc_dialogue/readthrough.py --models .tmp/voice-workshop` before `booth.py`. The comparison is optional. Thirty additional readings stay outside Assets. On a machine without the model, omit `--models` to reuse previously generated takes for this revision.
   - Open `TestResults/Unity/CharacterPilot/Range.html`. Listen before revealing the direction. Each character says the same sentence three ways. Order changes between visits. Words, pacing and intonation in actual game dialogue vary, so check a story scene as well before choosing a retake.
4. For the offline pronunciation check use `faster-whisper==1.2.1`, `ctranslate2==4.9.3` and `scipy==1.18.1` with [small.en](https://huggingface.co/Systran/faster-whisper-small.en/tree/d1d751a5f8271d482d14ca55d9e2deeebbae577f) in `.tmp/voice-workshop/check/`. Run `auditor.py --check`. It reads the authored cast WAVs only, checks format, levels, gaps and margins, and transcribes locally with no prompt. An exact normalized word match checks intelligibility. Listen separately for acting and pronunciation.
5. Listen to every mismatch. Correct the pronunciation hints or delivery and repeat the checks. For takes heard and accepted despite spelling differences, record an object mapping relative WAV paths to their full reviewed SHA-256 digests. Pass the file to `auditor.py --import-checked /path/to/approvals.json`. Use an empty object for a clean pass. Missing, stale, altered or unreviewed takes block import. Remove obsolete clips and their metadata only after confirming they no longer belong to the script. Rebuild both review pages and run the unit and Unity dialogue tests.

### Match the approved recordings to the mouth animation

Run `python -B scripts/npc_dialogue/align_cast.py --bake` in the local workshop after importing approved takes. It reproduces each approved WAV in memory and accepts phoneme durations only if the complete audio file is byte-identical. Earlier takes used the model’s natural pauses. For newer recordings the tool can also reproduce the extra sentence and clause pauses. The WAVs stay untouched and the tool makes no API requests. Cached results under the workshop are keyed by the recorded audio and timing code.

Run `python -B scripts/npc_dialogue/align_cast.py` without flags to check the packed asset against every caption key, recording digest and sample count. This step needs no speech model. The BVM1 file at `UI/Resources/People/speech_timing.bytes` stores each speaker and recording key with a one-byte length, the original SHA-256, a little-endian 32-bit sample count and one byte per 10 ms. The high four bits select the mouth shape. The low four bits encode the square root of the normalized sound level. Unity expands only the active performance. A recording plays offline at any budget or consent state.

## Field and worker sounds

Only named residents have scripted lines. Six brief worker reactions follow their six appearances. Run `workshop.py --workers` with the same local models to audition those. `python scripts/audio/field_sounds.py --with-workers` previews them with the 76 original work, wildlife, warning and retreat sounds in `.tmp/field-sounds/`. Listen to each `Listen*.wav` and check cues in isolation, then rerun with `--import-reviewed` to import only the identical previews. Omit `--with-workers` to work on the field sounds independently. The game uses six spatial emitters, with two reserved for warnings. Work sounds use Effects, worker reactions use NPC Dialogue Volume and wildlife and enemy calls use Creatures.

Each trade has three work takes. The base filename is the original gesture. The two alternatives use suffixes `_1` and `_2`. The soundscape excludes the last take per trade, even across different workers.

## Verify the packaged cast

Unity writes two APK layouts. For a compressed development player the
checker runs WebExtract on `data.unity3d`. For a release player it reads
the loose `globalgamemanagers` index, rejoins numbered asset parts and
checks serialized resources stored under their Unity GUIDs. Both paths
require the same cast, timing, story content and private dialogue checks.

After Unity checks signature, package identity and permissions, run this for each ordinary APK, including the signed Alpha, with the matching source and editor's WebExtract tool. A separate private build is optional.

```sh
python scripts/unity/review/check_resident_builds.py --web-extract /path/to/Editor/Data/Tools/WebExtract --ordinary Builds/LivingWorld/LivingWorld-development.apk
```

To also check an existing side-by-side pilot, append `--private Builds/LivingWorld/LivingWorld-usb-side-private.apk`. Every speech and field audio resource path must match. The APK must contain the same binary mouth timing data as the workstation. The checker also looks for shared relationship code in both builds and the private memory and Android vault code only in the private build. This checks the resource index. Listen to the clips separately to check the performances and test spatial playback on a headset.

## Owner USB pilot

For explicitly approved legacy pilot work, build only the separate **Blockiverse Voice Pilot** in a closed, isolated Unity checkout. Leave the ordinary app and its saves in place.

```sh
bash scripts/unity/build-development-apk.sh Builds/LivingWorld/LivingWorld-usb-side-private.apk --private-dialogue-side-by-side
```

Verify the developer signature and ARM64 manifest, the `dev.ericslutz.blockiversevr.voicepilot` ID, and the packaged cast using the private path above. Place the verified APK in the owner checkout at the same relative path with the matching `.apk.sha256` file. Pass `-SideBySide` on both `Connect` and `Disconnect`. Only `Connect -SideBySide -Install` installs or updates this package. The installer also checks the embedded application ID before installation.

Use `hzdb device list` and `hzdb app list` for device and package checks. The provisioning helper uses the bundled Android tools directly for the exact USB serial, binary stdin to `run-as`, APK digest comparison, and a reverse mapping that refuses to replace a different binding. The invite never appears in command arguments.

Use the [headset quick start](../../docs/testing/private-voice-pilot.md) with [pilot.ps1](pilot.ps1). Run `Status` for the ledger and local availability. `Connect -SideBySide -Install` starts or reuses the pinned PC service, verifies a single USB Quest and the development APK digest, updates a compatible development package, checks the installed bytes, provisions the app-private invitation through `run-as` stdin, then verifies the ADB reverse mapping. `Connect -SideBySide` never installs. `Disconnect -SideBySide` removes that mapping and invite. `Stop` ends the owner service. The PC must have its private files under `%LOCALAPPDATA%/BlockiverseVR/NpcVoicePilot`, the dedicated project key, and the checked cast in `.tmp/voice-workshop`. The helper never creates or replenishes an allowance. No gateway or LAN exposure is needed.

The authenticated `POST /v1/status` with body `{}` checks the selected mode and remaining eligibility before microphone consent. The application sends no player data in this request. The relay rejects a mismatch between the mode the user saw and the `X-Blockiverse-Route` header on a voice turn. `X-Blockiverse-Next` reports whether another question can be attempted. Status is advisory. A transaction reserves usage before any provider request. The local speech recognizer can reject an empty question before a reservation. With project data sharing enabled, eligible inputs and outputs may be used for [model improvement](https://help.openai.com/en/articles/10306912-sharing-feedback-evaluation-and-fine-tuning-data-and-api-inputs-and-outputs-with-openai). Keep the in-game disclosure accurate for the configured project.

## Exercise the journal in Meta XR Simulator

On the owner PC, `.\scripts\npc_dialogue\pilot.ps1 Rehearse` runs the two-visit check in the isolated desktop copy. Use `-Case cast` for all ten, `-Case spent` for exhausted quota or `-Case untrusted` for a mismatched certificate. These commands supply only the offline probe option, preserve existing local edits and automatically stage the optional fixture. No live credential or trial reservation is used. See [face and speech review](../art/living/README.md#face-and-speech-review) to reproduce the close-ups and synthetic film.

For manual staging, use an isolated Unity project with the same assets and scripts. Stage [BlockiverseVoicePilotTests.cs](../unity/review/BlockiverseVoicePilotTests.cs) in its `Assets/Blockiverse/Tests/PlayMode` directory only for these tests. Set the editor and Meta XR Simulator OpenXR runtime as for other desktop PlayMode checks. Run the following from the primary checkout on the provisioned PC with the local Python runtime. Each run needs a unique results tag. The harness uses the local TLS certificate, a disposable token and a known synthetic question. The editor uses a test profile. It cannot use a real microphone in the fixture.

```powershell
python -B scripts/npc_dialogue/pilot_probe.py --checkout .tmp/N --tag PilotRepeatCheck --offline rehearsal
python -B scripts/npc_dialogue/pilot_probe.py --checkout .tmp/N --tag PilotRosterCheck --offline cast
python -B scripts/npc_dialogue/pilot_probe.py --checkout .tmp/N --tag PilotSpentCheck --offline spent
python -B scripts/npc_dialogue/pilot_probe.py --checkout .tmp/N --tag PilotBadPinCheck --offline untrusted
```

These cases never load the provider key or use the owner ledger. The rehearsal returns to Nell and checks the next request for the saved hobby. The cast run checks the full roster with a unique note on each page and verifies each actor's biography and connections. Both use actual local recognition, synthesis, independent transcript checking, UI input, TLS, resident audio and note writes. Only the generated proposal is replaced by a fixed test response. Exhausted and untrusted routes exercise recorded fallback. The separate one-use live Nell probe uses the shared ledger and requires a previously unused ledger and a funded turn. It makes up to three upstream requests and cannot run again after reservation. Never reset the ledger to repeat it.

## Provisioning details for a separate supervised PC

**Live voice testing is separate from credential setup.** The relay has offline tests using fake responses. It requires a dedicated provider project and a funded pilot ledger before it serves conversations. Do not use an ordinary developer key.

1. Before any live testing, verify the dedicated project, remaining eligible promotional balance and exact UTC expiration, current rates, project alerts and approved spending controls. The development PC can read the Git-ignored `.env.npc-voice.local` at the checkout root. Keep other credentials, invitations, TLS material and the ledger outside the checkout. Keep secrets out of Assets, logs and builds. Use one persistent ledger on one PC for both production and testing. Losing or cloning it invalidates the allowance.
2. Build the [separate USB pilot](#owner-usb-pilot). Never set `BLOCKIVERSE_PRIVATE_DIALOGUE` globally. Require adult entitlement, solo play, proximity and explicit consent before requesting microphone access. Ordinary APKs exclude the private build’s microphone capability and Android Keystore-backed vault.
3. On the owner PC, use a distinct random `bv_` token followed by 32 random bytes encoded as unpadded base64url. Retain only the token digest in the relay allowlist. The private invite uses the loopback endpoint and mandatory certificate pin below. Provision through the helper into the pilot’s no-backup directory only.

4. Configure the following in a dedicated PC process outside the repository. Only the live synthesis adapter needs the package in `requirements.txt`. The listener supports a supervised single-user test. Use loopback HTTPS and a pinned certificate for the USB route. Never disable certificate checks.

| Variable | Value |
| --- | --- |
| `BLOCKIVERSE_OPENAI_PROJECT` | Dedicated project ID, beginning with `proj_` |
| `BLOCKIVERSE_VOICE_KEY_FILE` | Optional absolute path to a private file outside the checkout with one `OPENAI_API_KEY` assignment. Defaults to the Git-ignored `.env.npc-voice.local` at the repository root. An ambient `OPENAI_API_KEY` is ignored. |
| `BLOCKIVERSE_STORY_DB` | Absolute path to the single shared SQLite ledger |
| `BLOCKIVERSE_STORY_INVITE_HASHES` | Comma-separated invite digests |
| `BLOCKIVERSE_STORY_BIND` | One private IPv4 interface address for direct HTTPS. Defaults to loopback only. |
| `BLOCKIVERSE_STORY_CERT`, `BLOCKIVERSE_STORY_TLS_KEY` | Absolute paths to the PEM certificate chain and private key. Both are mandatory for any LAN bind. |

5. Only after verification, `spending.py --verified-credit-cents N --expires-utc UTC_TIMESTAMP --confirmed-project-alerts` initializes the ledger. No arguments reads the balance. `relay.py` serves port 8746. Without TLS configuration it listens only on `127.0.0.1` and requires a private HTTPS proxy with logging disabled. Allow only `POST /v1/talk` and optionally the text-only `POST /v1/story`. Never forward credentials or requests elsewhere. Start with Nell. Remove invite files and revoke their digests at the end of testing. Restart the service for allowlist changes.

   For an organization with an active credit grant and no API payment method, use `--confirmed-credit-only` in place of the project alert confirmation. Choose a pilot allowance within the verified balance and a cutoff no later than the grant expiry. The local budget and daily safeguards apply in both modes.

   For a USB-only Quest pilot, bind the TLS relay to `127.0.0.1` and forward port 8746 over ADB reverse. Provision the owner's configuration over USB with `endpoint` set to `https://127.0.0.1:8746/v1/talk` and `certificateSha256` set to the lowercase SHA-256 fingerprint of the relay's leaf certificate in DER format. The private build requires this pin and the exact IPv4 loopback endpoint. A mismatched or expired certificate fails the request.

### Playback and timing

Local synthesis maps the encoder’s duration outputs onto the final 24 kHz track after phrase splicing, pitch adjustment, trimming and padding. It sends one digit per 240 samples in the optional `mouth` field. The sequence includes rest, closed lips, lip against teeth, dental consonants, spread vowels, open vowels, rounded vowels, softer rounding and relaxed sounds. The PC adds it after transcript verification. A model response cannot supply it. Reject invalid lengths, codes and additional fields. The game computes smooth transitions once per clip and indexes poses using the playback sample. The cloud route without timings uses acoustic estimates. Bundled lines use the same mouth controls and smoothing. If a timing record is missing or has the wrong sample count, the player follows the level of that clip. No audio or animation track is saved. The owner review exception for text is described above.

### Optional matching voices on the PC

Leave `BLOCKIVERSE_LOCAL_CAST` unset for the planned OpenAI speech trial. Set it to the absolute workshop directory in the relay process before launch to use the PC cast. That directory needs both verified workshop models and the local recognition model under `check/`. All invitations, opt-in, eligibility and provider funding checks still apply. The headset cannot select the backend.

The `local_voice` path uses OpenAI recognition and dialogue. With `BLOCKIVERSE_LOCAL_INPUT=1` and the same cast installed, `local_audio` recognizes player audio on the PC and calls only the structured response endpoint. The approved text, synthetic PCM and independent check transcript stay in memory during local synthesis. No recordings or new models are written to the headset. A mismatch, timeout or missing model cannot trigger a paid synthesis retry. If this path is unavailable the game falls back to ordinary recorded dialogue.

## Phase A acceleration

The owner relay reuses a drained TLS connection and requests [Fast processing](https://developers.openai.com/api/docs/guides/fast-mode) for local_audio. It does not retry an uncertain POST. The shared ledger reserves twice the standard dialogue allowance using the [published rates](https://developers.openai.com/api/docs/pricing). If performance changes, compare recognition, model and verified local speech timings separately.

For a Windows CUDA 12 machine with the existing cast and recognizer installed, use Python 3.12 and the following optional isolated packages. Keep ONNX Runtime on the last CUDA 12 line for compatibility with this CTranslate2 build. CUDA 13 builds require a separate compatibility check. Neither model nor GPU runtime ships in the APK. Set BLOCKIVERSE_SPEECH_CPU=1 before starting the relay to force CPU use.

```powershell
python -m pip install --only-binary=:all: --no-deps --target "$env:LOCALAPPDATA/BlockiverseVR/NpcVoicePilot/gpu12" -r scripts/npc_dialogue/gpu-windows.txt
```

## Boundaries and cost accounting

`BEGIN IMMEDIATE` reserves the whole bounded call sequence before contacting the provider. One turn using OpenAI speech reserves **three** calls. With the PC cast, online recognition and dialogue reserve **two** calls. Local recognition with PC voices reserves **one** call for dialogue. One recorded provider line or text story reserves **one**. All routes share a **$5 cap per credit period**, including earlier reservations. There is no batch counter. No endpoint or reconnect raises the limit. Refusals, errors and timeouts receive no refunds or automatic retries. Each invite is limited to 20 requests per UTC day. A busy relay declines concurrent turns. Another question may follow playback immediately.

| Component | Request bounds | Local reservation |
| --- | --- | --- |
| [GPT-Transcribe](https://developers.openai.com/api/docs/models/gpt-transcribe) | 12 seconds of mono 16 kHz PCM | $0.002 |
| [GPT-6 Luna](https://developers.openai.com/api/docs/models/gpt-6-luna) | 20 KiB request, 448 output tokens, no tools | $0.003 standard or $0.006 Fast |
| [GPT-Realtime-2.1 mini](https://developers.openai.com/api/docs/models/gpt-realtime-2.1-mini) | 2 KiB voice request, 512 output tokens, at most 18 seconds accepted | $0.013 |

These are conservative application estimates. Recheck provider prices, eligibility and actual usage before authorizing live requests. Project alerts alone cannot enforce the local limit. A new credit period requires a fresh verified balance after the old period expires. Reconfirming an existing period cannot increase the allowance.

The service buffers and verifies the complete audio transcript against the approved line. The game validates the reply and applies its own bounded treatment rules. Generated content cannot award inventory or set relationship values. The PC ledger stores usage counts, timestamps, project ID and hashed invite throttles. It stores no speech, conversation text or memories. The headset can retain short editable facts per resident. **Settings → NPC Memories** manages those notes independently of quests, gifts and relationship state. [OpenAI data controls](https://developers.openai.com/api/docs/guides/your-data/) describe provider retention. Review that disclosure before each trial.

The unit suite can also exercise the full HTTPS boundary using an ephemeral fixture on loopback, a rejected untrusted chain, a fake invite and mocked provider responses. Supply `BLOCKIVERSE_TEST_OPENSSL` pointing to the installed OpenSSL executable if it is outside PATH. The test installs no certificates and needs no actual pilot settings.
