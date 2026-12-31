# Village voices and wildlife

## Source and auditing

**Wildlife is active. Human reactions are on hold.** The game and the review page exclude the new human reactions and greetings. The audition assets and animation data remain available. Directed dialogue, work sounds and warnings keep their usual behavior.

The 373 mono masters in `Assets/Blockiverse/Audio/Resources/VillageCalls` are the inputs for the animation timing tool. Wildlife uses 115 sounds across 23 sets and hostile creatures have 60 calls across 12 sets. The remaining 198 files are the held human auditions.

- 334 masters use excerpts from 178 [CC0](https://creativecommons.org/publicdomain/zero/1.0/) recordings. The [source index](../../../scripts/audio/village-calls-sources.json) identifies the original, performer or uploader, recording URL, license, edits and hash for each master. The source recordings retain their CC0 dedication. Each additional layer has its own credits. Some water recordings supply distinct strokes to more than one species.
- 18 English greetings were rendered locally using [Kokoro 82M v1.0](https://huggingface.co/hexgrad/Kokoro-82M) and the [offline ONNX export](https://github.com/thewh1teagle/kokoro-onnx/releases/tag/model-files-v1.1). Each register has three phrases. The source index includes the voice preset, speed, text and mastering. No model ships with the game. Recording, voice cloning, a network connection and an AI service are unnecessary at runtime.
- 21 existing Blockiverse sounds remain, including the four bird calls. See the [repository license](../../../LICENSE.md) for project-authored material.

The [generated manifest](audio-asset-manifest.md) lists each file. The adjacent `VillageCalls.json` ties the sample count and one amplitude measurement per 20 ms plus a trailing zero to each master. Mono PCM16 at 24 kHz matches the existing field sound bank. The game loads clips on demand.

Run from the project root using Python 3. The optional reel contains active wildlife sounds and goes outside the Unity project assets.

```sh
python scripts/audio/ambient_calls.py --check
python scripts/audio/ambient_calls.py --reel TestResults/Diagnostics/VillageCalls.wav
python scripts/audio/validate-audio-assets.py
```

For replacements, review the source license, master the WAV and update its entry and SHA-256 in the source index. Run `python scripts/audio/ambient_calls.py --bake` and `python scripts/audio/make-audio-docs.py` to rebuild timing and attribution, then repeat the checks. Keep the WAVs under Git LFS with their importer metadata. Review volume and intelligibility on Quest before accepting the cast.

## Auditioning the motion

From a graphics-enabled Unity Editor, choose **Blockiverse → Review → Village calls**. Open `TestResults/Unity/CharacterPilot/VillageCalls/index.html` in a local browser. Most cards have five numbered takes. The Frostpad has seven, and the terrapin has three short land huffs in addition to its five swimming strokes. The resting Tuftback is silent. Each one plays a WAV against its own 15 fps strip of skinned poses. Pausing and seeking follow the clip clock. The four flying birds share a wingbeat set with separate animation previews. The game follows the source sample at its regular pose rate. The preview omits scene attenuation and obstruction.

## Direction

- All 21 non-hostile species have at least five takes. The Frostpad barks on 3 and growls on 5. The original howl on 4 and two additional howls on 6 and 7 lift the muzzle through the sustained note. The three terrapin huffs are quick closed-mouth exhales ashore. Resting land animals have no separate breathing audio.
- Each of the 12 hostile species has five distinct ambient calls. Only idle, walking, watching or stalking can start one, within 17 metres. Attack warnings keep their dedicated 22 metre range. Entering a combat action cuts the ambient sound. Calls never initiate attacks or change the simulation.
- The numbered takes in `NpcRig.HostileCalls.cs` use the same order as the preview. Each recording has its own motion timed in source seconds. Review those marks when replacing or trimming a recording. The loudness envelope drives short movements within each phrase. On Veilpaw, 3 snaps the muzzle up, 4 sweeps it across on two rasps and 5 coils before a double snarl. The paws stay on their normal stride.
- The other predators use their own anatomy. Watch the Shadehorn's horns and the Rime Prowler's tail, the Rootlurker's plates and Slate Rattler's rattle, the Hollowbell's ports, Vaultback's mask and Dunewheel's segmented tail. The Reedcaller opens its cheeks, the Rift Skimmer flicks its wingtips, the Saltclaw clicks its pincers and the Siltmaw raises its snout to clear a moving jaw.
- Play every take in a shuffled group before refilling it. Exclude the previous two choices across a reshuffle for sets of five and seven, or the last choice for a set of three. Each species shares its choices across individual animals and activities. Birds sharing wingbeat clips also share their playback history.
- Nearby swimmers make quiet splashes on their strokes. Reedwing wing motion triggers insect buzzing. Sailbills, Windcrests, Lantern Swifts and Snowkites can flap audibly during active flight and still call. Gliding and stationary poses do not start strokes. One motion channel within the two incidental voices covers the nearest 10 metres. A clip that loads too late must wait for a fresh stroke.
- The held human trials cover ten named residents and ten settlement professions. Each of six registers pairs a spoken voice with recorded reactions from multiple performers. Each register includes three takes per gesture. Recorded hums follow three original melodies.
- `NpcSoundscape` shares six spatial emitters. It admits at most two incidental sounds at once, always reserving two channels for warnings. Threat cues, speech and pause interrupt incidental sounds. Wildlife follows the Creatures slider and human sounds follow NPC Dialogue. Selection is presentation-only and does not consume simulation randomness, update network state, or change NPC tasks.
- `NpcRig.PerformCall` adds the appropriate jaw, head, torso, ear, wing, tail, face or wave pose to the current activity. It uses the source playback cursor, so pitch changes and asynchronous loading preserve alignment. It restores joints on the next pose and never repositions the actor or its feet.

## Acceptance

Run `NpcAmbientCallTests` in EditMode for coverage, take diversity, timing and pose restoration. Keep the existing PlayMode warning pressure and asset retirement tests. Compare a quiet group, active birds and shore wildlife, check left and right positioning, and confirm dialogue stays clear. Use an isolated Review build. Automated asset and motion checks cannot establish subjective audio quality.
