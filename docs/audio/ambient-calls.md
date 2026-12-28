# Village voices and wildlife

## Source and auditing

The 270 mono masters in `Assets/Blockiverse/Audio/Resources/VillageCalls` are the inputs for the animation timing tool. The bank includes three distinct takes per cue. The existing directed dialogue is separate.

- 231 masters use excerpts from 99 [CC0](https://creativecommons.org/publicdomain/zero/1.0/) recordings. The [source index](../../scripts/audio/village-calls-sources.json) identifies the original, performer or uploader, recording URL, license, edits and hash for each master. The source recordings retain their CC0 dedication.
- 18 English greetings were rendered locally using [Kokoro 82M v1.0](https://huggingface.co/hexgrad/Kokoro-82M) and the [offline ONNX export](https://github.com/thewh1teagle/kokoro-onnx/releases/tag/model-files-v1.1). Each register has three phrases. The source index includes the voice preset, speed, text and mastering. No model ships with the game. Recording, voice cloning, a network connection and an AI service are unnecessary at runtime.
- 21 existing Blockiverse sounds remain, including the four bird calls. See the [repository license](../../LICENSE.md) for project-authored material.

The [generated manifest](audio-asset-manifest.md) lists each file. The adjacent `VillageCalls.json` ties the sample count and one amplitude measurement per 20 ms plus a trailing zero to each master. Mono PCM16 at 24 kHz matches the existing field sound bank. The game loads clips on demand.

Run from the project root using Python 3. The reel command is for local listening. Its output is outside the Unity project assets.

```sh
python scripts/audio/ambient_calls.py --check
python scripts/audio/ambient_calls.py --reel TestResults/Diagnostics/VillageCalls.wav
python scripts/audio/validate-audio-assets.py
```

For replacements, review the source license, master the WAV and update its entry and SHA-256 in the source index. Run `python scripts/audio/ambient_calls.py --bake` and `python scripts/audio/make-audio-docs.py` to rebuild timing and attribution, then repeat the checks. Keep the WAVs under Git LFS with their importer metadata. Review volume and intelligibility on Quest before accepting the cast.

## Auditioning the motion

From a graphics-enabled Unity Editor, choose **Blockiverse → Review → Village calls**. Open `TestResults/Unity/CharacterPilot/VillageCalls/index.html` in a local browser. Each card plays a short WAV against a 15 fps strip of actual skinned poses. Pausing and seeking follow the clip clock. There is one example for each non-hostile species and human gesture, plus resting breath. The game follows the source sample at its regular pose rate. The preview omits scene attenuation and obstruction.

## Direction

- Each of the 21 non-hostile species has three different takes. Tuftbacks bleat, Chimehorns low and Bramblebacks grunt. Resting land animals can breathe softly. The terrapin huffs ashore. Warning cues retain their established meanings.
- Nearby swimmers make quiet splashes on their strokes. Reedwing wing motion triggers insect buzzing. Sailbills, Windcrests, Lantern Swifts and Snowkites can flap audibly during active flight and still call. Gliding and stationary poses do not start strokes. One motion channel within the two incidental voices covers the nearest 10 metres. A clip that loads too late must wait for a fresh stroke.
- All ten named residents and ten settlement professions use stable voice profiles. Each of six registers pairs a consistent spoken voice with recorded human reactions from multiple performers. Fine pitch settings distinguish speakers within a set. Changing a named resident's hairstyle leaves the voice unchanged.
- Each set has three takes each for a thoughtful hum, a questioning sound, sigh, cough, sneeze, laugh, giggle, greeting, snore, melodic hum and exertion. Greetings are infrequent, captioned “Hi!”, “Hey!” or “Hello!” on approach. The other reactions use no spoken words. Recorded hums follow three original melodies.
- `NpcSoundscape` shares six spatial emitters. It admits at most two incidental sounds at once, always reserving two channels for warnings. Threat cues, speech and pause interrupt incidental sounds. Wildlife follows the Creatures slider and human sounds follow NPC Dialogue. Selection is presentation-only and does not consume simulation randomness, update network state, or change NPC tasks.
- `NpcRig.PerformCall` adds the appropriate jaw, head, torso, ear, wing, tail, face or wave pose to the current activity. It uses the source playback cursor, so pitch changes and asynchronous loading preserve alignment. It restores joints on the next pose and never repositions the actor or its feet.

## Acceptance

Run `NpcAmbientCallTests` in EditMode for coverage, take diversity, timing and pose restoration. Keep the existing PlayMode warning pressure and asset retirement tests. For a listening pass, compare a quiet group, a busy workplace and shore wildlife, check left and right positioning, and confirm that the first spoken reply remains clear during a greeting. Use an isolated Review build. Automated asset and motion checks cannot establish subjective voice quality.
