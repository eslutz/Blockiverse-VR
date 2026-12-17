#if UNITY_EDITOR || ((DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE) || BLOCKIVERSE_ALPHA_DIALOGUE)
using System;
using UnityEngine;

namespace Blockiverse.UI
{
    // A bounded in-memory ring for the current visit. No samples survive a completed
    // turn. Unity's microphone fallback remains half-duplex on unsupported devices.
    public sealed class NpcDuplexBuffer
    {
        public const int Samples = NpcTurn.Frequency / NpcSpeechGate.FramesPerSecond;
        readonly float[] ring = new float[NpcTurn.Frequency * NpcTurn.Seconds];
        readonly float[] frame = new float[Samples];
        NpcSpeechGate gate = new();
        float[] reference;
        int referenceCursor;
        int voiceFrames;
        public bool Speaking => gate.Speaking;
        public bool Interrupt => Speaking && voiceFrames >= 5 && gate.Modulated;

        public void Playback(float[] audio, int rate)
        {
            ClearReference();
            if (audio == null || rate <= 0) return;
            int count = (int)((long)audio.Length * NpcTurn.Frequency / rate);
            reference = new float[count];
            for (int i = 0; i < count; i++)
            {
                double at = (double)i * rate / NpcTurn.Frequency;
                int j = (int)at;
                reference[i] = Mathf.Lerp(audio[j], audio[Math.Min(j + 1, audio.Length - 1)], (float)(at - j));
            }
            referenceCursor = 0;
        }

        void ClearReference()
        {
            if (reference != null) Array.Clear(reference, 0, reference.Length);
            reference = null;
        }

        // Match the local voice only, with a delay search for the Android mixer,
        // spatialization and microphone queues. The platform AEC handles room reflections.
        void SuppressEcho()
        {
            int lower = Math.Max(0, referenceCursor - NpcTurn.Frequency / 4);
            int upper = Math.Min(reference.Length - Samples, referenceCursor + Samples * 2);
            referenceCursor += Samples;
            if (lower > upper) { ClearReference(); return; }
            float peak = 0;
            for (int j = 0; j < Samples; j++) peak = Mathf.Max(peak, Mathf.Abs(frame[j]));
            if (peak < .004f) return;
            float best = 0;
            int lag = lower;
            // Coarse normalized correlation, then refine the phase at the native sample rate.
            for (int pos = lower; pos <= upper; pos += 3)
            {
                float xy = 0, yy = 1e-6f;
                for (int j = 0; j < Samples; j += 6)
                {
                    float b = reference[pos + j];
                    xy += frame[j] * b;
                    yy += b * b;
                }
                float score = xy * xy / yy;
                if (score > best) { best = score; lag = pos; }
            }
            float energy = 1e-6f, gain = 0;
            for (int j = 0; j < Samples; j++) energy += frame[j] * frame[j];
            best = 0;
            int match = lag;
            for (int pos = Math.Max(lower, lag - 3); pos <= Math.Min(upper, lag + 3); pos++)
            {
                float xy = 0, yy = 1e-6f;
                for (int j = 0; j < Samples; j++)
                {
                    float b = reference[pos + j];
                    xy += frame[j] * b;
                    yy += b * b;
                }
                float score = xy * xy / (yy * energy);
                if (score > best) { best = score; match = pos; gain = xy / yy; }
            }
            if (best > .76f) Array.Clear(frame, 0, Samples);
            else if (best > .24f)
                for (int j = 0; j < Samples; j++) frame[j] -= gain * reference[match + j];
        }

        public string Push(short[] pcm, bool playback, bool platformEcho)
        {
            if (pcm == null || pcm.Length != Samples) throw new ArgumentException("Invalid voice frame.");
            for (int j = 0; j < Samples; j++) frame[j] = pcm[j] / 32768f;
            if (reference != null) SuppressEcho();
            float power = 0;
            for (int j = 0; j < Samples; j++) power += frame[j] * frame[j];
            // Without platform AEC insist on clear near speech over speaker bleed.
            float floor = playback ? (platformEcho ? .008f : .016f) : .0055f;
            bool voiced = power >= Samples * floor * floor;
            if (!voiced && playback) Array.Clear(frame, 0, Samples);
            voiceFrames = voiced ? Math.Min(voiceFrames + 1, 8) : Math.Max(0, voiceFrames - 2);
            Array.Copy(frame, 0, ring, gate.Processed % (ring.Length / Samples) * Samples, Samples);
            if (!gate.Feed(frame)) return null;
            var phrase = new float[gate.Length * Samples];
            try
            {
                int offset = gate.Start % (ring.Length / Samples) * Samples;
                int head = Math.Min(phrase.Length, ring.Length - offset);
                Array.Copy(ring, offset, phrase, 0, head);
                Array.Copy(ring, 0, phrase, head, phrase.Length - head);
                return NpcTurn.EncodeSamples(phrase);
            }
            finally
            {
                Array.Clear(phrase, 0, phrase.Length);
                Reset();
            }
        }

        public void Reset()
        {
            Array.Clear(ring, 0, ring.Length);
            Array.Clear(frame, 0, frame.Length);
            gate = new NpcSpeechGate();
            voiceFrames = 0;
            ClearReference();
        }
    }
}
#endif
