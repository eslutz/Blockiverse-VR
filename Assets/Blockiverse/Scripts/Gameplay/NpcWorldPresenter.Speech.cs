using System;
using System.Security.Cryptography;
using System.Text;
using Blockiverse.Core;
using Blockiverse.Npc;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
        NpcSpeechMotion motion;
        RectTransform bubble;
        TextMeshProUGUI caption;
        int speaker;
        NpcKind speakerKind;
        string delivery;
        NpcMood expression;
        float elapsed, duration, envelope;

        // Caption reading time can outlast playback. Microphone gating follows
        // the audio, including the frame before the mixer has started the clip.
        public bool ReplyPlaying(int id) => speaker == id && dialogue != null && dialogue.clip != null &&
            (dialogue.isPlaying || elapsed < .12f);

        // Leave a margin for the mixer queue. Only complete words can enter the next prompt.
        public int PlayedMilliseconds(int actor)
        {
            if (!ReplyPlaying(actor) || !dialogue.isPlaying || dialogue.mute || dialogue.volume <= 0 ||
                dialogue.clip.frequency <= 0) return 0;
            return Mathf.Clamp((int)(1000L * dialogue.timeSamples / dialogue.clip.frequency) - 100, 0, 18000);
        }

        public float[] SpeechReference(int actor, out int rate)
        {
            rate = 0;
            var clip = actor == speaker && dialogue != null ? dialogue.clip : null;
            if (clip == null || clip.channels != 1 || clip.samples > 20 * clip.frequency) return null;
            rate = clip.frequency;
            var samples = new float[clip.samples];
            return clip.GetData(samples, 0) ? samples : null;
        }

        public static string RecordingPath(NpcKind kind, string words)
        {
            using var sha = SHA256.Create();
            byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(words));
            string id = BitConverter.ToString(bytes, 0, 12).Replace("-", "").ToLowerInvariant();
            return "Speech/" + NpcCatalog.Get(kind).Id + "/" + id;
        }

        static System.Collections.Generic.Dictionary<string, (NpcMood, string)> cues;

        // Only a line in the cast script is speech. Network errors, items,
        // route coordinates and inventory messages stay on the journal page.
        public static bool TryDirection(string recording, ref NpcMood mood, ref string gesture)
        {
            if (cues == null)
            {
                var asset = Resources.Load<TextAsset>("People/performances");
                if (asset == null) return false;
                cues = new System.Collections.Generic.Dictionary<string, (NpcMood, string)>(StringComparer.Ordinal);
                foreach (string row in asset.text.Split('\n'))
                {
                    string[] fields = row.TrimEnd('\r').Split(' ');
                    if (fields.Length == 3 && Enum.TryParse(fields[1], out NpcMood tone))
                        cues.Add("Speech/" + fields[0], (tone, fields[2]));
                }
            }
            if (!cues.TryGetValue(recording, out var direction)) return false;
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
            if (!isActiveAndEnabled || !kind.Named() || !SyncViews() || !actors.TryGetValue(id, out var actor) ||
                actor.state.Kind != kind || string.IsNullOrWhiteSpace(line)) return false;
            // Callers pass only spoken words (NpcResult.Spoken), never journal detail.
            var words = line.Trim();
            string file = RecordingPath(kind, words);
            if (generated == null && !TryDirection(file, ref mood, ref gesture)) return false;
            StopLine();
            speaker = id;
            speakerKind = kind;
            expression = mood;
            delivery = gesture;
            elapsed = envelope = 0;
            transient = generated;
            if (generated != null && timing != null && timing.SampleCount == generated.samples &&
                generated.frequency == NpcSpeechMotion.Frequency) motion = timing;
            var clip = generated != null ? generated : Resources.Load<AudioClip>(file);
            speechBinding.Resolve(this, ref speechSettings);
            duration = Mathf.Clamp(1 + words.Length / 15f, 2.2f, 14f);
            if (clip != null && (generated != null || clip.LoadAudioData()))
            {
                if (generated == null)
                    motion = NpcSpeechMotion.Recording(file, clip.samples, clip.frequency);
                duration = Mathf.Max(duration, clip.length + .25f);
                if (dialogue == null)
                {
                    var emitter = new GameObject("Resident dialogue");
                    emitter.transform.SetParent(transform, false);
                    dialogue = emitter.AddComponent<AudioSource>();
                    dialogue.playOnAwake = false;
                    dialogue.ignoreListenerPause = true;
                    dialogue.spatialBlend = 1;
                    dialogue.dopplerLevel = 0;
                    dialogue.rolloffMode = AudioRolloffMode.Linear;
                    dialogue.minDistance = 2.7f;
                    dialogue.maxDistance = 10;
                    dialogue.priority = 25;
                }
                dialogue.transform.position = actor.rig.HeadPosition;
                dialogue.volume = SpeechGain;
                dialogue.clip = clip;
                dialogue.Play();
            }
            if (bubble == null) CreateBubble();
            caption.text = words;
            bubble.sizeDelta = new Vector2(660, Mathf.Clamp(caption.GetPreferredValues(words, 612, 500).y + 30, 74, 395));
            if (viewer != null) PlaceBubble(actor.rig.HeadPosition);
            return true;
        }

        float SpeechGain => speechSettings != null ? speechSettings.ResolveVolume(BlockiverseAudioCategory.NpcDialogue) : 1;

        void CreateBubble()
        {
            var go = new GameObject("Resident caption", typeof(RectTransform), typeof(Canvas), typeof(Image));
            bubble = go.GetComponent<RectTransform>();
            bubble.SetParent(transform, false);
            bubble.pivot = new Vector2(.5f, 0);
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var background = go.GetComponent<Image>();
            background.raycastTarget = false;
            background.color = new Color(.04f, .095f, .118f, .94f);
            var label = new GameObject("Words", typeof(RectTransform), typeof(TextMeshProUGUI));
            caption = label.GetComponent<TextMeshProUGUI>();
            var box = caption.rectTransform;
            box.SetParent(bubble, false);
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            box.offsetMin = new Vector2(24, 11);
            box.offsetMax = new Vector2(-24, -11);
            caption.raycastTarget = false;
            caption.richText = false;
            caption.color = new Color(1, .965f, .86f);
            caption.alignment = TextAlignmentOptions.Center;
            caption.fontSize = 32;
            caption.enableAutoSizing = true;
            caption.fontSizeMin = 23;
            caption.fontSizeMax = 32;
            go.SetActive(false);
        }

        void PlaceBubble(Vector3 head)
        {
            bool show = speechSettings == null || speechSettings.CaptionPercent > 0;
            if (bubble.gameObject.activeSelf != show) bubble.gameObject.SetActive(show);
            if (!show) return;
            Vector3 bottom = head + Vector3.up * .285f;
            Vector3 forward = bottom - viewer.transform.position;
            if (forward.sqrMagnitude < .01f) return;
            bubble.SetPositionAndRotation(bottom, Quaternion.LookRotation(forward, Vector3.up));
            bubble.localScale = Vector3.one * Mathf.Clamp(.00094f * forward.magnitude, .00085f, .0033f);
        }

        NpcMouthPose Mouth(float delta)
        {
            if (dialogue == null || dialogue.clip == null) return new NpcMouthPose(-1);
            if (motion != null) return dialogue.isPlaying ? motion.At(dialogue.timeSamples) : default;
            float target = 0;
            if (dialogue.isPlaying)
            {
                var clip = dialogue.clip;
                int offset = Mathf.Clamp(dialogue.timeSamples, 0, Mathf.Max(clip.samples - amplitude.Length, 0));
                if (clip.loadState == AudioDataLoadState.Loaded && clip.GetData(amplitude, offset))
                {
                    target = SpeechLevel(amplitude);
                }
            }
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
            if (speaker == 0) return;
            float delta = Time.unscaledDeltaTime;
            elapsed += delta;
            if (elapsed > duration || !actors.TryGetValue(speaker, out var actor) ||
                actor.state.Kind != speakerKind || (actor.rig.HeadPosition - viewer.transform.position).sqrMagnitude > 25)
            {
                StopLine();
                return;
            }
            // Keep the speaker's root moving and seated pose while the line plays.
            if (!BlockiverseRuntimeState.IsGamePaused) actor.rig.Move(clock, Time.deltaTime);
            actor.rig.Converse(speakerKind, viewer.transform.position, elapsed + NpcRig.PhaseOffset(speaker), elapsed,
                expression, delivery, Mouth(delta), delta);
            Vector3 head = actor.rig.HeadPosition;
            if (dialogue != null && dialogue.clip != null)
            {
                dialogue.transform.position = head;
                dialogue.volume = SpeechGain;
            }
            PlaceBubble(head);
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
            speaker = 0;
            if (bubble != null) bubble.gameObject.SetActive(false);
            if (caption != null) caption.text = string.Empty;
            if (dialogue != null)
            {
                var previous = dialogue.clip;
                dialogue.Stop();
                dialogue.clip = null;
                // The single local speaker owns the authored Resources clip.
                // Keep only the current line decoded when browsing the cast.
                if (transient == null && previous != null) previous.UnloadAudioData();
            }
            if (transient != null) Destroy(transient);
            transient = null;
            Array.Clear(amplitude, 0, amplitude.Length);
        }
    }
}
