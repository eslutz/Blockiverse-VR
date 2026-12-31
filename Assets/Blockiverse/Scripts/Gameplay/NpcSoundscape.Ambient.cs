using Blockiverse.Core;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcSoundscape
    {
        // Owned by the pooled presenter entry. No global actor dictionary or audio
        // RPCs. A nearby school still shares one species timer with its old cues.
        internal struct Incidental
        {
            internal float next, greetingAfter;
            internal bool close;
        }

        NpcAmbientCalls calls;
        readonly System.Random random = new();
        readonly int[,] previousTake = new int[NpcCatalog.SpeciesCount, (int)AmbientGesture.Count];
        readonly NpcAmbientCalls.TakeDeck[,] animalTakes =
            new NpcAmbientCalls.TakeDeck[NpcCatalog.SpeciesCount, (int)AmbientGesture.Count];
        readonly float[] nextGesture = new float[(int)AmbientGesture.Count];
        float nextGreeting, nextReaction, captionUntil, nextStroke, strokeStartBy;
        NpcKind greeter;
        string caption;

        public (NpcKind Kind, string Text, float Progress) AmbientCaption =>
            Time.time < captionUntil ? (greeter, caption, 0f) : default;

        // Use a shared clock for admission across species, keeping two channels
        // free even for long overlapping melodies. Historic calls also count.
        public const int AmbientLimit = 2;
        public int AmbientCount
        {
            get
            {
                int n = 0;
                for (int i = 2; i < voices.Length; i++)
                    if (voices[i].incidental && voices[i].Busy) n++;
                return n;
            }
        }

        bool Suppressed
        {
            get
            {
                if (BlockiverseRuntimeState.IsGamePaused || settings != null && settings.ForegroundAudio) return true;
                for (int i = 0; i < voices.Length; i++)
                    if (voices[i].warning && voices[i].Busy) return true;
                return false;
            }
        }

        internal void InterruptAmbient()
        {
            captionUntil = 0;
            for (int i = 2; i < voices.Length; i++)
                if (voices[i].incidental) Release(ref voices[i]);
        }

        public static int DifferentTake(int previous, int roll) =>
            previous < 0 ? roll % 3 : (previous + 1 + roll % 2) % 3;

        // A distinct register and stable tuning per person. Hair changes on
        // named residents never change their voice.
        public static float Pitch(NpcKind kind, int variant) =>
            1 + (((int)kind * 7 + (kind.Worker() ? variant * 3 : 0)) % 23 - 11) * .009f;

        internal void Consider(NpcView view, Vector3 position, float distanceSquared, ref Incidental state, bool ashore)
        {
            float now = Time.time;
            bool animal = view.Kind.Animal() || view.Kind.Hostile();
            if (!NpcAmbientCalls.Enabled(view.Kind)) return;
            // The longer warning radius is reserved for encounter cues.
            if (view.Kind.Hostile() && distanceSquared >= CallRange * CallRange) return;
            if (state.next == 0) state.next = now + .6f + (view.Id % 17) * .19f;
            if (distanceSquared > 36) state.close = false;
            bool greet = !animal && !state.close && distanceSquared < 12.25f &&
                now >= state.greetingAfter && now >= nextGreeting;
            if ((!greet && now < state.next) || now < nextReaction || Suppressed) return;
            if (animal && (now < nextCall[(int)view.Kind] || now < nextAmbient)) return;
            var gesture = NpcAmbientCalls.Select(view.Kind, view.Action, greet, animal ? 0 : random.Next(16), ashore);
            if (gesture == AmbientGesture.None) return;
            state.next = now + (animal ? random.Next(10, 19) : random.Next(16, 31));
            if (distanceSquared < 12.25f) state.close = true;
            if (!animal && now < nextGesture[(int)gesture]) return;
            if (!TryAmbient(view, position, gesture)) return;
            nextReaction = now + 1.7f;
            if (animal)
            {
                nextCall[(int)view.Kind] = state.next;
                nextAmbient = now + 1.9f;
            }
            else nextGesture[(int)gesture] = now + 9;
            if (gesture == AmbientGesture.Greet)
            {
                nextGreeting = now + 22;
                state.greetingAfter = now + 120;
            }
        }

        bool TryAmbient(NpcView view, Vector3 position, AmbientGesture gesture)
        {
            if (!NpcAmbientCalls.Enabled(view.Kind) || AmbientCount >= AmbientLimit) return false;
            bool animal = view.Kind.Animal() || view.Kind.Hostile();
            bool motion = NpcAmbientCalls.FollowsMotion(gesture);
            int slot = -1;
            for (int i = 2; i < voices.Length; i++)
            {
                // One shared motion voice. It must leave the second incidental
                // slot available for calls, including one by this same bird.
                if (voices[i].incidental &&
                    (motion ? NpcAmbientCalls.FollowsMotion(voices[i].gesture) :
                        voices[i].actor == view.Id && !NpcAmbientCalls.FollowsMotion(voices[i].gesture)))
                    return false;
                if (slot < 0 && !voices[i].Busy) slot = i;
            }
            if (slot < 0) return false;

            var category = animal ? BlockiverseAudioCategory.Creatures : BlockiverseAudioCategory.NpcDialogue;
            binding.Resolve(this, ref settings);
            float volume = Gain(category);
            if (volume <= 0 || Suppressed) return false;
            calls ??= new NpcAmbientCalls();
            int group = animal ? (int)view.Kind : NpcAmbientCalls.VoiceProfile(view.Kind, view.Variant);
            if (gesture == AmbientGesture.Flap) group = 0;
            ref int last = ref previousTake[group, (int)gesture];
            // Each possible number of choices through seven divides 420, avoiding modulo bias.
            int take = animal ? animalTakes[group, (int)gesture].Draw(random.Next(420),
                NpcAmbientCalls.TakeCount(view.Kind, gesture)) :
                DifferentTake(last - 1, random.Next(6));
            var call = calls.Get(view.Kind, view.Variant, gesture, take);
            if (call == null) return false;
            last = take + 1;

            ref var v = ref Voice(slot);
            Release(ref v);
            v.actor = view.Id;
            v.incidental = true;
            v.call = call;
            v.kind = view.Kind;
            v.gesture = gesture;
            v.take = take;
            v.asset = new NpcAsset<AudioClip>(call.Path);
            v.category = category;
            v.gain = gesture switch
            {
                AmbientGesture.Swim => view.Kind == NpcKind.GloamSnail ? .06f : .15f,
                AmbientGesture.Flap => .14f,
                AmbientGesture.Wing => .17f,
                AmbientGesture.Huff => .23f,
                AmbientGesture.Hum or AmbientGesture.Snore => .21f,
                AmbientGesture.Greet => .42f,
                _ => .32f
            };
            var source = v.source;
            source.transform.position = position;
            BlockiverseAudioCuePlayer.ConfigureSpatial(source, motion ? FootfallRange : animal ? CallRange : WorkRange,
                1.5f, motion ? 185 : 168);
            SpatialSoundObstruction.ResetChannel(source);
            SpatialSoundObstruction.SetGain(source, volume * v.gain);
            source.pitch = animal ? (view.Young ? 1.17f : 1f) + (view.Id % 7 - 3) * .016f :
                Pitch(view.Kind, view.Variant);
            BeginCue(ref v);
            return true;
        }

        // Run after PoseBody, including at reduced detail. No additional emitter
        // or timer per animal, and no flaps from a perched bird or a quiet glide.
        public void AnimateCall(in NpcView view, NpcRig rig, float distanceSquared)
        {
            bool close = distanceSquared < FootfallRange * FootfallRange;
            if (close && rig.StrokeStarted && Time.time >= nextStroke &&
                TryAmbient(view, rig.HeadPosition, rig.MotionSound))
            {
                strokeStartBy = Time.time + .065f;
                nextStroke = Time.time + .32f;
            }
            for (int i = 2; i < voices.Length; i++)
            {
                ref var voice = ref voices[i];
                if (voice.actor != view.Id || voice.call == null) continue;
                bool motion = NpcAmbientCalls.FollowsMotion(voice.gesture);
                if (motion && (!close || rig.MotionSound != voice.gesture) ||
                    voice.gesture == AmbientGesture.Huff && !rig.Ashore)
                {
                    Release(ref voice);
                    continue;
                }
                voice.source.transform.position = rig.HeadPosition;
                // A slow first load waits for the next stroke instead of playing
                // the accent midway through a glide or the return sweep.
                if (motion && voice.source.clip == null && (rig.StrokeStarted || Time.time <= strokeStartBy))
                    BeginCue(ref voice);
                if (!voice.source.isPlaying) continue;
                rig.PerformCall(voice.kind, voice.gesture, voice.call, voice.source.timeSamples);
            }
        }
    }
}
