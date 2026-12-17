#if UNITY_EDITOR || ((DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE) || BLOCKIVERSE_ALPHA_DIALOGUE)
using System;

namespace Blockiverse.UI
{
    /// <summary>
    /// Segment a turn on the headset. Only the energy of successive 20 ms frames
    /// lives here. Samples stay in the short microphone ring until a phrase ends.
    /// </summary>
    public sealed class NpcSpeechGate
    {
        public const int FramesPerSecond = 50;
        const int PreRoll = 10, Tail = 8, Pause = 25;
        const int Limit = NpcTurn.Seconds * FramesPerSecond;
        float noise = .0012f, peak, quiet;
        int rise, active, last;
        public bool Speaking { get; private set; }
        public int Start { get; private set; }
        public int Length { get; private set; }
        public int Processed { get; private set; }
        public bool Modulated => peak > quiet * 1.15f;

        public bool Feed(float[] samples)
        {
            double sum = 0, squares = 0;
            foreach (float value in samples)
            {
                if (!float.IsFinite(value)) return false;
                sum += value;
                squares += value * value;
            }
            double mean = sum / samples.Length;
            return Advance((float)Math.Sqrt(Math.Max(0, squares / samples.Length - mean * mean)));
        }

        public bool Advance(float rms)
        {
            Processed++;
            float onset = Math.Max(.0055f, noise * 3.2f);
            if (!Speaking)
            {
                if (rms < onset)
                {
                    noise += (Math.Min(.012f, rms) - noise) * .08f;
                    rise = 0;
                    return false;
                }
                if (++rise < 4) return false;
                Speaking = true;
                Start = Math.Max(0, Processed - PreRoll - rise);
                peak = quiet = rms;
                active = rise - 1;
            }
            if (rms > onset * .6f)
            {
                last = Processed;
                active++;
                peak = Math.Max(peak, rms);
                quiet = Math.Min(quiet, rms);
            }
            if (Processed - last < Pause && Processed - Start < Limit) return false;
            if (active >= 7 && peak > quiet * 1.25f)
            {
                Length = Math.Min(Limit, Math.Min(last + Tail, Processed) - Start);
                return true;
            }
            // Ignore a short bump or a steady hum. Keep listening locally.
            if (active > FramesPerSecond) noise = Math.Min(.012f, quiet);
            Speaking = false;
            rise = active = 0;
            return false;
        }
    }
}
#endif
