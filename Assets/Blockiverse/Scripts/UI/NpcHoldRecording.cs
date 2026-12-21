#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)
using System;
using UnityEngine;

namespace Blockiverse.UI
{
    /// <summary>Owns the recorder for exactly one held press. Disposing never submits a turn.</summary>
    internal sealed class NpcHoldRecording : IDisposable
    {
        readonly double started = Time.realtimeSinceStartupAsDouble;
#if UNITY_EDITOR
        AudioClip fixture;
        public NpcHoldRecording(Func<AudioClip> input)
        {
            fixture = input?.Invoke();
            if (fixture == null) throw new InvalidOperationException("Expected an isolated synthetic recording.");
        }
#elif UNITY_ANDROID
        AndroidJavaObject input = new("dev.blockiverse.pilot.PilotMicrophone");
#endif
        double polled = Time.realtimeSinceStartupAsDouble;
        public bool Full(double now)
        {
            // Never bridge a pause, a blocked input thread or the loss of the audio device.
            if (now - polled > 1) throw new InvalidOperationException("Lost recording continuity.");
            polled = now;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (input.Call<bool>("poll")) return true;
#endif
            return now - started >= NpcTurn.Seconds;
        }

        public string Finish()
        {
            try
            {
                if (Time.realtimeSinceStartupAsDouble - polled > 1) return null;
#if UNITY_EDITOR
                int channels = fixture.channels, hz = fixture.frequency;
                if (channels is < 1 or > 2 || hz < NpcTurn.Frequency || hz > 96000 ||
                    fixture.samples > NpcTurn.Seconds * hz) return null;
                var samples = new float[fixture.samples * channels];
                try { return fixture.GetData(samples, 0) ? NpcTurn.EncodeSamples(samples, hz, channels) : null; }
                finally { Array.Clear(samples, 0, samples.Length); }
#elif UNITY_ANDROID
                // finish stops AudioRecord before any encoding or network operation.
                short[] pcm = input.Call<short[]>("finish");
                if (pcm == null) return null;
                try
                {
                    if (pcm.Length > NpcTurn.Seconds * NpcTurn.Frequency) return null;
                    float[] samples = new float[pcm.Length];
                    try
                    {
                        for (int i = 0; i < pcm.Length; i++) samples[i] = pcm[i] / 32768f;
                        return NpcTurn.EncodeSamples(samples);
                    }
                    finally { Array.Clear(samples, 0, samples.Length); }
                }
                finally { Array.Clear(pcm, 0, pcm.Length); }
#else
                return null;
#endif
            }
            finally { Dispose(); }
        }

        public void Dispose()
        {
#if UNITY_EDITOR
            if (fixture != null) UnityEngine.Object.Destroy(fixture);
            fixture = null;
#elif UNITY_ANDROID
            if (input == null) return;
            try { input.Call("close"); }
            catch (AndroidJavaException) { /* Already disconnected. */ }
            input.Dispose();
            input = null;
#endif
        }
    }
}
#endif
