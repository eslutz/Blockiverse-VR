# Village voices and wildlife

## Source and auditing

All 264 clips in `Assets/Blockiverse/Audio/Resources/VillageCalls` are original Blockiverse game sounds covered by the [repository license](../../LICENSE.md). The offline generator builds each sound from mathematical oscillators, seeded noise, filters and original note sequences. It uses no sampled performers, downloaded effects, model inference, microphone, service or paid provider. These are stylized voices. The existing directed speech recordings are unchanged.

The [generated manifest](audio-asset-manifest.md) lists each file. The adjacent `VillageCalls.json` records the original source, rights, SHA-256, sample count and one amplitude measurement per 20 ms plus a trailing zero. Mono PCM16 at 24 kHz matches the existing field sound bank and permits sample-accurate timing without resampling. Clip data is loaded on demand.

Run from the project root using Python 3. The reel command is for local listening. Its output is outside the Unity project assets.

```sh
python scripts/audio/ambient_calls.py --check
python scripts/audio/ambient_calls.py --reel TestResults/Diagnostics/VillageCalls.wav
python scripts/audio/validate-audio-assets.py
```

After editing the synthesis, use `python scripts/audio/ambient_calls.py --bake` and `python scripts/audio/make-audio-docs.py`. Keep the WAVs under Git LFS with their importer metadata. Review volume and intelligibility on Quest before accepting the cast.

## Auditioning the motion

From a graphics-enabled Unity Editor, choose **Blockiverse → Review → Village calls**. Open `TestResults/Unity/CharacterPilot/VillageCalls/index.html` in a local browser. Each card plays a short WAV against a 15 fps strip of actual skinned poses. Pausing and seeking follow the clip clock. There is one example for each non-hostile species and human gesture, plus resting breath. The game follows the source sample at its regular pose rate. The preview omits scene attenuation and obstruction.

## Direction

- Each of the 21 non-hostile species has three different takes. Land mammals use a mixture of bleats, grunts, trills, calls and howls. Sailbills quack. Small birds whistle and chirp. The moth flutters. Aquatic fauna and the snail have quieter clicks, bubbles or rustling. Resting land animals can breathe softly. Hostile cues and the Chimehorn warning retain their established meanings.
- All ten named residents and ten settlement professions have a stable voice. Six voice sets vary the vocal tract, breath, pulse shape, pace, pitch and intonation. Fine pitch settings distinguish speakers within a set. Changing a named resident's hairstyle leaves the voice unchanged.
- Each set has three takes each for a thoughtful hum, a questioning sound, sigh, cough, sneeze, laugh, giggle, greeting, snore, melodic hum and exertion. Greetings are infrequent, captioned “Hi!”, “Hey!” or “Hello!” on approach. The other reactions use no spoken words. Three original motifs cover melodic humming.
- `NpcSoundscape` shares six spatial emitters. It admits at most two incidental sounds at once, always reserving two channels for warnings. Threat cues, speech and pause interrupt incidental sounds. Wildlife follows the Creatures slider and human sounds follow NPC Dialogue. Selection is presentation-only and does not consume simulation randomness, update network state, or change NPC tasks.
- `NpcRig.PerformCall` adds the appropriate jaw, head, torso, ear, wing, tail, face or wave pose to the current activity. It uses the source playback cursor, so pitch changes and asynchronous loading preserve alignment. It restores joints on the next pose and never repositions the actor or its feet.

## Acceptance

Run `NpcAmbientCallTests` in EditMode for coverage, take diversity, timing and pose restoration. Keep the existing PlayMode warning pressure and asset retirement tests. For a listening pass, compare a quiet group, a busy workplace and shore wildlife, check left and right positioning, and confirm that the first spoken reply remains clear during a greeting. Use an isolated Review build. Automated asset and motion checks cannot establish subjective voice quality.
