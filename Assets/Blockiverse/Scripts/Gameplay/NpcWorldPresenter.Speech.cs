using System;
using System.Security.Cryptography;
using System.Text;
using Blockiverse.Core;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcWorldPresenter
    {
        // One local exchange, even in a crowd. No generated text or audio goes on the network.
        readonly float[] amplitude = new float[240];
        SceneBinding<BlockiverseFeedbackSettings> speechBinding;
        BlockiverseFeedbackSettings speechSettings;
        AudioSource dialogue;
        AudioClip transient;
        NpcAsset<AudioClip> recording, greeting;
        NpcSpeechBank bank;
        NpcKind? warmedKind;
        bool waitingForLine;
        float waitingSeconds;
        string pendingPath;
        public bool PreparingSpeech => waitingForLine;
        public bool SpeechUnavailable { get; private set; }
        NpcSpeechMotion motion;
        string speechText;
        public (NpcKind Kind, string Text, float Progress) Speech =>
            (speakerKind, speechText, duration > 0f ? Mathf.Clamp01(elapsed / duration) : 0f);
        int speaker;
        NpcKind speakerKind;
        string delivery;
        NpcMood expression;
        float elapsed, duration, envelope;

        // Caption reading time can outlast playback. Microphone gating follows
        // the audio, including the frame before the mixer has started the clip.
        public bool ReplyPlaying(int id) => speaker == id && (waitingForLine ||
            dialogue != null && dialogue.clip != null && (dialogue.isPlaying || elapsed < .12f));

        // Leave a margin for the mixer queue. Only complete words can enter the next prompt.
        public int PlayedMilliseconds(int actor)
        {
            if (!ReplyPlaying(actor) || dialogue == null || !dialogue.isPlaying || dialogue.mute || dialogue.volume <= 0 ||
                dialogue.clip.frequency <= 0) return 0;
            return Mathf.Clamp((int)(1000L * dialogue.timeSamples / dialogue.clip.frequency) - 100, 0, 18000);
        }

        public static string RecordingPath(NpcKind kind, string words)
        {
            using var sha = SHA256.Create();
            byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(words));
            string id = BitConverter.ToString(bytes, 0, 12).Replace("-", "").ToLowerInvariant();
            return "Speech/" + NpcCatalog.Get(kind).Id + "/" + id;
        }

        void PrepareSpeech(NpcKind? closest)
        {
            if (closest == null && speaker == 0)
            {
                greeting?.Dispose();
                greeting = null;
                warmedKind = null;
                bank?.Dispose();
                bank = null;
                return;
            }
            bank ??= new NpcSpeechBank();
            if (closest == null || closest == warmedKind || speaker != 0) return;
            greeting?.Dispose();
            warmedKind = closest;
            var kind = closest.Value;
            greeting = new NpcAsset<AudioClip>(RecordingPath(kind, NpcLines.Musing(kind)));
        }

#if UNITY_EDITOR
        static System.Collections.Generic.Dictionary<string, (NpcMood, string)> reviewCues;
        public static bool TryDirection(string recording, ref NpcMood mood, ref string gesture)
        {
            if (reviewCues == null)
            {
                var asset = Resources.Load<TextAsset>("People/performances");
                reviewCues = NpcSpeechBank.ReadDirections(asset != null ? asset.text : null);
            }
            return TryDirection(reviewCues, recording, ref mood, ref gesture);
        }
#endif

        // Only a line in the cast script is speech. Network errors, items,
        // route coordinates and inventory messages stay on the journal page.
        static bool TryDirection(System.Collections.Generic.Dictionary<string, (NpcMood, string)> cues,
            string recording, ref NpcMood mood, ref string gesture)
        {
            if (cues == null || !cues.TryGetValue(recording, out var direction)) return false;
            if (mood is not (NpcMood.Hurt or NpcMood.Angry or NpcMood.Uneasy) ||
                direction.Item1 is NpcMood.Hurt or NpcMood.Angry or NpcMood.Reflective)
            {
                mood = direction.Item1;
                gesture = direction.Item2;
            }
            return true;
        }

        public static NpcMood VoiceMood(string emotion) => emotion switch
            {
                "amused" => NpcMood.Playful,
                "thoughtful" => NpcMood.Reflective,
                "delighted" => NpcMood.Delighted,
                "concerned" => NpcMood.Uneasy,
                "hurt" => NpcMood.Hurt,
                "firm" => NpcMood.Angry,
                _ => NpcMood.Grateful
            };

        public bool PlayLine(int id, NpcKind kind, string line, NpcMood mood, string gesture,
            AudioClip generated = null, NpcSpeechMotion timing = null)
        {
            // Journal feedback is synchronous and can arrive before LateUpdate.
            // Bind this frame's speaker even when opening the panel paused time.
            if (!isActiveAndEnabled || !kind.Named() || !SyncViews() || !Observed(id, kind) ||
                string.IsNullOrWhiteSpace(line)) return false;
            // Callers pass only spoken words (NpcResult.Spoken), never journal detail.
            var words = line.Trim();
            string file = generated == null ? RecordingPath(kind, words) : null;
            if (file != null && bank?.Ready == true && bank.Cues?.ContainsKey(file) != true) return false;
            StopLine();
            SpeechUnavailable = false;
            if (file != null) PrepareSpeech(kind);
            audioField?.InterruptAmbient();
            speaker = id;
            speakerKind = kind;
            expression = mood;
            delivery = gesture;
            elapsed = envelope = 0;
            transient = generated;
            if (generated != null && timing != null && timing.SampleCount == generated.samples &&
                generated.frequency == NpcSpeechMotion.Frequency) motion = timing;
            pendingPath = file;
            waitingForLine = true;
            waitingSeconds = 0;
            speechBinding.Resolve(this, ref speechSettings);
            duration = Mathf.Clamp(1 + words.Length / 15f, 2.2f, 14f);
            speechText = words;
            if (actors.TryGetValue(id, out var actor) && actor.state.Kind == kind)
                BeginPlayback(actor);
            return true;
        }

        bool Observed(int id, NpcKind kind)
        {
            for (int i = 0; i < sync.VisibleNpcs.Count; i++)
                if (sync.VisibleNpcs[i].Id == id) return sync.VisibleNpcs[i].Kind == kind;
            return false;
        }

        void BeginPlayback(Actor actor)
        {
            var clip = transient;
            if (pendingPath != null)
            {
                if (!bank.Ready) return;
                if (recording == null)
                {
                    if (!TryDirection(bank.Cues, pendingPath, ref expression, ref delivery))
                    {
                        SpeechUnavailable = true;
                        StopLine();
                        return;
                    }
                    if (greeting?.Path == pendingPath)
                    {
                        recording = greeting;
                        greeting = null;
                    }
                    else recording = new NpcAsset<AudioClip>(pendingPath);
                }
                if (!recording.Ready) return;
                clip = recording.Value;
                if (clip != null)
                {
                    if (clip.loadState == AudioDataLoadState.Unloaded && !clip.LoadAudioData()) clip = null;
                    if (clip != null && clip.loadState == AudioDataLoadState.Loading) return;
                    if (clip != null && clip.loadState != AudioDataLoadState.Loaded) clip = null;
                }
            }
            waitingForLine = false;
            if (clip != null)
            {
                if (pendingPath != null)
                    motion = NpcSpeechMotion.Recording(bank.Tracks, pendingPath, clip.samples, clip.frequency);
                duration = Mathf.Max(duration, clip.length + .25f);
                if (dialogue == null)
                {
                    var emitter = new GameObject("Resident dialogue");
                    emitter.transform.SetParent(transform, false);
                    dialogue = emitter.AddComponent<AudioSource>();
                    dialogue.playOnAwake = false;
                    dialogue.ignoreListenerPause = true;
                    BlockiverseAudioCuePlayer.ConfigureSpatial(dialogue, 10f, 2.7f, 25);
                }
                dialogue.transform.position = actor.rig.HeadPosition;
                SpatialSoundObstruction.SetGain(dialogue, SpeechGain);
                dialogue.clip = clip;
                SpatialSoundObstruction.ResetChannel(dialogue);
                dialogue.Play();
            }
        }

        float SpeechGain => speechSettings != null ? speechSettings.ResolveVolume(BlockiverseAudioCategory.NpcDialogue) : 1;

        NpcMouthPose Mouth(float delta)
        {
            if (dialogue == null || dialogue.clip == null || !dialogue.isPlaying) return NpcMouthPose.Rest;
            if (motion != null) return motion.At(dialogue.timeSamples);
            var clip = dialogue.clip;
            int offset = Mathf.Clamp(dialogue.timeSamples, 0, Mathf.Max(clip.samples - amplitude.Length, 0));
            float target = clip.loadState == AudioDataLoadState.Loaded && clip.GetData(amplitude, offset)
                ? SpeechLevel(amplitude) : 0f;
            envelope = FollowSpeech(envelope, target, delta);
            return new NpcMouthPose(envelope);
        }

        public static float SpeechLevel(float[] window)
        {
            float power = 0;
            foreach (var sample in window) power += sample * sample;
            return Mathf.Clamp01((Mathf.Sqrt(power / window.Length) - .008f) * 6.5f);
        }

        public static float FollowSpeech(float current, float target, float delta) =>
            Mathf.MoveTowards(current, target, (target > current ? 23 : 12) * delta);

        void AnimateSpeaker()
        {
            bank?.Poll();
            if (speaker == 0) return;
            float delta = Time.unscaledDeltaTime;
            if (waitingForLine)
            {
                waitingSeconds += delta;
                if (!Observed(speaker, speakerKind) || waitingSeconds >= 10)
                {
                    SpeechUnavailable = true;
                    StopLine();
                    return;
                }
                if (!actors.TryGetValue(speaker, out var current) || current.state.Kind != speakerKind) return;
                if ((current.rig.HeadPosition - viewer.transform.position).sqrMagnitude > 25)
                {
                    SpeechUnavailable = true;
                    StopLine();
                    return;
                }
                BeginPlayback(current);
                if (speaker == 0 || waitingForLine) return;
            }
            elapsed += delta;
            if (elapsed > duration || !actors.TryGetValue(speaker, out var actor) ||
                actor.state.Kind != speakerKind || (actor.rig.HeadPosition - viewer.transform.position).sqrMagnitude > 25)
            {
                StopLine();
                return;
            }
            // Keep the speaker's root moving and seated pose while the line plays.
            if (!BlockiverseRuntimeState.IsGamePaused) actor.rig.Move(clock, Time.deltaTime);
            float spoken = elapsed;
            if (dialogue != null && dialogue.clip != null && dialogue.isPlaying && dialogue.clip.frequency > 0)
            {
                spoken = (float)dialogue.timeSamples / dialogue.clip.frequency;
#if ENABLE_PROFILER
                speechDrift.Value = Mathf.RoundToInt(Mathf.Abs(elapsed - spoken) * 1000);
#endif
            }
            actor.posedAt = clock;
            actor.rig.Converse(speakerKind, viewer.transform.position, spoken + NpcRig.PhaseOffset(speaker), spoken,
                expression, delivery, Mouth(delta), delta);
            Vector3 head = actor.rig.HeadPosition;
            if (dialogue != null && dialogue.clip != null)
            {
                dialogue.transform.position = head;
                SpatialSoundObstruction.SetGain(dialogue, SpeechGain);
                if (speechSettings != null)
                    speechSettings.SetResidentSpeech(dialogue.isPlaying && dialogue.volume > 0f);
            }
        }

        public void StopLine()
        {
            if (speaker == 0) return;
            if (actors.TryGetValue(speaker, out var actor))
            {
                if (actor.rig.Root != null) actor.rig.CloseMouth();
                actor.nextPose = 0;
            }
            motion = null;
            pendingPath = null;
            waitingForLine = false;
            speaker = 0;
            speechText = null;
            if (dialogue != null)
            {
                if (speechSettings != null) speechSettings.SetResidentSpeech(false);
                dialogue.Stop();
                dialogue.clip = null;
            }
            recording?.Dispose();
            recording = null;
            if (transient != null) Destroy(transient);
            transient = null;
            Array.Clear(amplitude, 0, amplitude.Length);
        }
    }
}
