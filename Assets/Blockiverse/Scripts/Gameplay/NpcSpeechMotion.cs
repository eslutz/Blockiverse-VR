using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public readonly struct NpcMouthPose
    {
        public readonly float Open, Round, Wide, Press;
        // Zero is an active closed-mouth sound. Restore the model's own resting face
        // when nobody is speaking or the line has no recorded performance.
        public static NpcMouthPose Rest => new(-1f);

        public NpcMouthPose(float open, float round = 0, float wide = 0, float press = 0)
        {
            Open = open;
            Round = round;
            Wide = wide;
            Press = press;
        }
    }

    // A short, precomputed animation for one verified mono reply. The playback
    // cursor owns time, even when the journal pauses the world or frames drop.
    public sealed class NpcSpeechMotion
    {
        public const int Frequency = 24000;
        const int Step = Frequency / 100;
        readonly NpcMouthPose[] poses;
        public int SampleCount { get; }

        public static bool Valid(string cues, int sampleCount)
        {
            if (sampleCount <= 0 || sampleCount > Frequency * 18 || cues == null ||
                cues.Length != (sampleCount + Step - 1) / Step) return false;
            foreach (char c in cues)
                if (c < '0' || c > '8') return false;
            return true;
        }

        // One byte per 10 ms of a reviewed recording, indexed by the same
        // speaker and caption hash as the WAV. Expand only the current line.
        internal static Dictionary<string, (int Samples, byte[] Track)> ReadRecordings(byte[] bytes,
            System.Threading.CancellationToken token = default)
        {
            var entries = new Dictionary<string, (int, byte[])>(StringComparer.Ordinal);
            if (bytes == null) return entries;
            using var stream = new MemoryStream(bytes, false);
            using var reader = new BinaryReader(stream);
            try
            {
                if (reader.ReadUInt32() != 0x314D5642) return entries; // BVM1
                while (stream.Position < stream.Length)
                {
                    token.ThrowIfCancellationRequested();
                    int size = reader.ReadByte();
                    if (size < 1 || size > 127) throw new InvalidDataException();
                    string path = "Speech/" + Encoding.ASCII.GetString(reader.ReadBytes(size));
                    stream.Position += 32; // Source WAV hash, verified by the offline tools.
                    int count = reader.ReadInt32();
                    if (count < Frequency / 2 || count > Frequency * 18) throw new InvalidDataException();
                    int frames = (count + Step - 1) / Step;
                    byte[] track = reader.ReadBytes(frames);
                    if (track.Length != frames || !entries.TryAdd(path, (count, track)))
                        throw new InvalidDataException();
                    foreach (byte value in track)
                        if ((value >> 4) > 8) throw new InvalidDataException();
                }
            }
            catch (Exception e) when (e is EndOfStreamException or InvalidDataException)
            {
                // A bad bank must not prevent normal audio or the level fallback.
                entries.Clear();
            }
            return entries;
        }

#if UNITY_EDITOR
        static Dictionary<string, (int Samples, byte[] Track)> reviewTracks;
        public static NpcSpeechMotion Recording(string path, int samples, int frequency)
        {
            if (reviewTracks == null)
            {
                var asset = Resources.Load<TextAsset>("People/speech_timing");
                reviewTracks = ReadRecordings(asset != null ? asset.bytes : null);
            }
            return Recording(reviewTracks, path, samples, frequency);
        }
#endif

        internal static NpcSpeechMotion Recording(Dictionary<string, (int Samples, byte[] Track)> recorded,
            string path, int samples, int frequency)
        {
            if (recorded == null || string.IsNullOrEmpty(path) || frequency != Frequency) return null;
            if (!recorded.TryGetValue(path, out var entry) || entry.Samples != samples) return null;

            var raw = new NpcMouthPose[entry.Track.Length];
            for (int i = 0; i < raw.Length; i++)
            {
                byte value = entry.Track[i];
                float level = (value & 15) / 15f;
                raw[i] = Shape((char)('0' + (value >> 4)), .16f * level * level);
            }
            return new NpcSpeechMotion(samples, raw);
        }

        NpcSpeechMotion(int samples, NpcMouthPose[] raw)
        {
            SampleCount = samples;
            poses = Smooth(raw);
        }

        public NpcSpeechMotion(float[] samples, string cues = null)
        {
            if (samples == null || samples.Length == 0 || samples.Length > Frequency * 18 ||
                (cues != null && !Valid(cues, samples.Length)))
                throw new ArgumentException("Expected one short 24 kHz reply with matching timing.");
            SampleCount = samples.Length;
            int frames = (samples.Length + Step - 1) / Step;
            var raw = new NpcMouthPose[frames];
            for (int i = 0; i < frames; ++i)
                raw[i] = Measure(samples, i * Step, cues == null ? '\0' : cues[i]);

            poses = Smooth(raw);
        }

        static NpcMouthPose[] Smooth(NpcMouthPose[] raw)
        {
            int frames = raw.Length;
            // Blend adjacent sounds, starting the transition slightly before the
            // vowel. A short P/B/M must still meet in the middle of the sound.
            var poses = new NpcMouthPose[frames + 1];
            for (int i = 0; i < frames; ++i)
            {
                float open = 0, round = 0, wide = 0, press = 0;
                for (int j = Math.Max(i - 2, 0); j <= Math.Min(i + 4, frames - 1); ++j)
                {
                    float weight = (4 - Math.Abs(j - i - 1)) / 16f;
                    var p = raw[j];
                    open += p.Open * weight;
                    round += p.Round * weight;
                    wide += p.Wide * weight;
                    press = Mathf.Max(press, p.Press * Mathf.Clamp01(1.25f - .45f * Math.Abs(j - i - 1)));
                }
                float gap = 1 - press;
                poses[i] = new NpcMouthPose(open * gap, round * gap, wide * gap, press);
            }
            return poses;
        }

        static NpcMouthPose Measure(float[] samples, int start, char cue)
        {
            if (cue is '0' or '1') return Shape(cue, 0);
            int end = Math.Min(start + Step, samples.Length);
            float energy = 0, changes = 0;
            float previous = samples[start];
            for (int j = start; j < end; j++)
            {
                float sample = samples[j];
                energy += sample * sample;
                changes += (sample - previous) * (sample - previous);
                previous = sample;
            }
            float rms = Mathf.Sqrt(energy / (end - start));
            if (cue == '\0')
            {
                float loud = Mathf.Clamp01((rms - .004f) * 6.8f);
                // Realtime audio has no phoneme durations. Use the balance of
                // high and low frequencies to narrow noisy consonants and
                // round voiced sounds. This is an estimate, never word timing.
                if (loud == 0) return default;
                float edge = Mathf.Sqrt(changes / energy);
                float hiss = Mathf.InverseLerp(.31f, .80f, edge);
                return new NpcMouthPose(Mathf.Sqrt(loud) * (1 - .78f * hiss),
                    .6f * loud * Mathf.InverseLerp(.23f, .06f, edge),
                    .62f * Mathf.Sqrt(loud) * Mathf.InverseLerp(.15f, .40f, edge));
            }

            return Shape(cue, rms);
        }

        static NpcMouthPose Shape(char cue, float rms)
        {
            if (cue == '0') return default;
            if (cue == '1') return new NpcMouthPose(0, press: 1);
            float loud = Mathf.Clamp01((rms - .004f) * 6.8f);
            // The local cast sends one code per 10 ms, measured from the final
            // PCM including pauses, pitch changes and any spliced delivery.
            float voice = Mathf.Clamp01(rms * 150);
            float strength = .45f * voice + .55f * loud;
            return cue switch
            {
                '2' => new NpcMouthPose(.11f * voice, wide: .23f, press: .19f),
                '3' => new NpcMouthPose(.24f * strength, wide: .36f * voice),
                '4' => new NpcMouthPose(.53f * strength, wide: .93f * voice),
                '5' => new NpcMouthPose(strength, wide: .14f * voice),
                '6' => new NpcMouthPose(.61f * strength, .97f * voice),
                '7' => new NpcMouthPose(.40f * strength, .69f * voice),
                _ => new NpcMouthPose(.58f * strength)
            };
        }

        public NpcMouthPose At(int sample)
        {
            if (sample < 0 || sample >= SampleCount) return default;
            int frame = sample / Step;
            float t = (sample % Step) / (float)Step;
            var a = poses[frame];
            var b = poses[frame + 1];
            return new NpcMouthPose(Mathf.LerpUnclamped(a.Open, b.Open, t), Mathf.LerpUnclamped(a.Round, b.Round, t),
                Mathf.LerpUnclamped(a.Wide, b.Wide, t), Mathf.LerpUnclamped(a.Press, b.Press, t));
        }
    }
}
