using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Short, original nonverbal calls. Spatialize at the actor, bound the voice
    // count, and give warning sounds priority over incidental wildlife.
    public sealed class NpcSoundscape : MonoBehaviour
    {
        const int Rate = 24000;
        readonly AudioSource[] voices = new AudioSource[6];
        readonly Dictionary<(NpcKind, bool), AudioClip> clips = new();
        readonly float[] nextCall = new float[NpcCatalog.SpeciesCount];
        SceneBinding<BlockiverseFeedbackSettings> binding;
        BlockiverseFeedbackSettings settings;

        public void React(NpcView view, Vector3 position)
        {
            if (!view.Kind.Hostile() && !view.Kind.Animal()) return;
            bool urgent = view.Action == NpcAction.Telegraph || view.Action == NpcAction.Warn;
            bool flee = view.Action == NpcAction.Recoil;
            int kind = (int)view.Kind;
            if (!urgent && !flee && view.Action != NpcAction.Graze && view.Action != NpcAction.Dig) return;
            if (!urgent && Time.time < nextCall[kind]) return;
            nextCall[kind] = Time.time + (flee ? 2 : 7 + view.Id % 6);
            binding.Resolve(this, ref settings);
            if (settings != null && settings.ResolveVolume(BlockiverseAudioCategory.Creatures) == 0) return;
            int slot = -1;
            for (int i = urgent ? 0 : 2; i < voices.Length; i++)
                if (voices[i] == null || !voices[i].isPlaying) { slot = i; break; }
            if (slot < 0)
            {
                if (!urgent) return;
                slot = view.Id % 2;
            }
            if (voices[slot] == null)
            {
                var emitter = new GameObject("Creature call");
                emitter.transform.SetParent(transform, false);
                var source = voices[slot] = emitter.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1;
                source.dopplerLevel = 0;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 2;
                source.maxDistance = 22;
            }
            if (!clips.TryGetValue((view.Kind, urgent), out var clip))
            {
                clip = MakeCall(view.Kind, urgent);
                clips.Add((view.Kind, urgent), clip);
            }
            var voice = voices[slot];
            voice.transform.position = position;
            voice.priority = urgent ? 64 : 150;
            voice.volume = Gain * (urgent ? .78f : .42f);
            voice.pitch = (view.Young ? 1.25f : .96f) + view.Variant * .016f;
            voice.clip = clip;
            voice.Play();
        }

        float Gain => settings != null ? settings.ResolveVolume(BlockiverseAudioCategory.Creatures) : .8f;

        void Update()
        {
            for (int i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (voice == null || !voice.isPlaying) continue;
                voice.volume = Gain * (voice.priority == 64 ? .78f : .42f);
            }
        }

        static AudioClip MakeCall(NpcKind kind, bool warning)
        {
            var (frequency, sweep, tremolo) = kind switch
            {
                NpcKind.Tuftback => (259, -66, 13),
                NpcKind.Sailbill => (710, 275, 5),
                NpcKind.Siftfoot => (1130, -335, 8),
                NpcKind.Chimehorn => (669, 12, 3),
                NpcKind.Veilpaw => (142, 91, 17),
                NpcKind.Dunewheel => (102, 130, 24),
                NpcKind.Reedcaller => (387, 188, 9),
                NpcKind.Hollowbell => (318, -22, 2),
                _ => (82, 58, 8)
            };
            bool bell = kind == NpcKind.Hollowbell || kind == NpcKind.Chimehorn;
            int length = warning ? 16320 : 11040;
            var samples = new float[length];
            double phase = 0, noise = 0;
            var rng = new System.Random((int)kind + 1);
            const double tau = 2 * Math.PI;
            for (int i = 0; i < length; i++)
            {
                double t = (double)i / Rate, u = (double)i / length;
                double pulse = Math.Sin(t * tau * tremolo);
                phase += tau / Rate * (frequency + sweep * (warning ? u : Math.Sin(u * 4)) + pulse * (bell ? .6 : 9));
                double attack = Math.Min(1, t * (bell ? 130 : 38));
                double fade = Math.Min(1, (1 - u) * 9) * (bell ? Math.Exp(-u * 3) : Math.Pow(Math.Sin(u * Math.PI), .76));
                noise = noise * .79 + .21 * (rng.NextDouble() * 2 - 1);
                double tone = Math.Sin(phase) + .46 * Math.Sin(phase * (bell ? 2.71 : 2)) +
                    .23 * Math.Sin(phase * (bell ? 4.17 : 3)) + (bell ? 0 : .41 * noise);
                samples[i] = (float)(tone * .32 * attack * fade * (.72 + .28 * pulse));
            }
            var result = AudioClip.Create(kind + (warning ? " Warning" : " Call"), length, 1, Rate, false);
            result.SetData(samples, 0);
            return result;
        }

        void OnDestroy()
        {
            foreach (var clip in clips.Values) if (clip != null) Destroy(clip);
            foreach (var voice in voices) if (voice != null) Destroy(voice.gameObject);
        }
    }
}
