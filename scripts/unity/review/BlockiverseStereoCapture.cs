#if UNITY_EDITOR
using System.IO;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;

namespace Blockiverse.Tests.PlayMode
{
    // Frame-synchronous float PCM from the actual listener. Never read the
    // microphone, a desktop loopback, or the user's system volume.
    sealed class BlockiverseStereoCapture : System.IDisposable
    {
        readonly BinaryWriter pcm;
        public int Rate { get; }
        public long Samples { get; private set; }
        public float Peak { get; private set; }
        bool recording;

        public BlockiverseStereoCapture(string path)
        {
            Assert.That(AudioSettings.GetConfiguration().speakerMode, Is.EqualTo(AudioSpeakerMode.Stereo));
            Rate = AudioSettings.outputSampleRate;
            pcm = new BinaryWriter(File.Create(path));
            recording = AudioRenderer.Start();
            if (!recording)
            {
                pcm.Dispose();
                Assert.Fail("The editor must be able to render audio.");
            }
        }

        public void Frame(bool include = true)
        {
            int frames = AudioRenderer.GetSampleCountForCaptureFrame();
            using var output = new NativeArray<float>(frames * 2, Allocator.Temp);
            Assert.That(AudioRenderer.Render(output), Is.True);
            if (!include) return;
            Samples += frames;
            for (int j = 0; j < output.Length; j++)
            {
                Peak = Mathf.Max(Peak, Mathf.Abs(output[j]));
                pcm.Write(output[j]);
            }
        }

        public void Check(string name, int seconds)
        {
            Assert.That(Samples, Is.EqualTo(Rate * seconds).Within(1024), name);
            Assert.That(Peak, Is.InRange(.0005f, .9999f), name);
        }

        public void Dispose()
        {
            if (!recording) return;
            recording = false;
            AudioRenderer.Stop();
            pcm.Dispose();
        }
    }
}
#endif
