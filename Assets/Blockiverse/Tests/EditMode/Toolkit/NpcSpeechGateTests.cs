using Blockiverse.UI;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class NpcSpeechGateTests
    {
        [Test]
        public void NoTurnForSilenceOneClickOrAConstantFan()
        {
            var gate = new NpcSpeechGate();
            for (int i = 0; i < 1100; i++)
                Assert.That(gate.Advance(i == 10 ? .08f : i >= 300 && i < 980 ? .012f : .001f), Is.False);
        }

        [Test]
        public void PreservesSoftOnsetAndPausesButEndsPromptlyAndTrimsSilence()
        {
            var gate = new NpcSpeechGate();
            for (int i = 0; i < 250; i++) Assert.That(gate.Advance(.001f), Is.False);
            for (int i = 0; i < 85; i++)
                Assert.That(gate.Advance(i >= 36 && i < 52 ? .001f : i % 3 == 0 ? .026f : .009f), Is.False);
            Assert.That(gate.Speaking, Is.True);
            for (int i = 0; i < 24; i++) Assert.That(gate.Advance(.001f), Is.False);
            Assert.That(gate.Advance(.001f), Is.True);
            Assert.That(gate.Start, Is.EqualTo(240));
            Assert.That(gate.Length, Is.EqualTo(103));
        }

        [Test]
        public void EchoAloneNeverInterruptsButIndependentSpeechDoes()
        {
            const int size = NpcDuplexBuffer.Samples;
            var buffer = new NpcDuplexBuffer();
            var voice = new float[60 * size];
            var random = new System.Random(13);
            for (int i = 0; i < voice.Length; i++)
                voice[i] = (float)(.3 * System.Math.Sin(.09 * i) + random.NextDouble() * .08 - .04);
            buffer.Playback(voice, NpcTurn.Frequency);
            var mic = new short[size];
            for (int f = 0; f < 45; f++)
            {
                for (int j = 0; j < size; j++)
                {
                    int k = f * size + j - 1123;
                    double echo = k >= 0 ? voice[k] * .2 : 0;
                    double wearer = f >= 30 ? (.15 + .05 * (f % 3)) * System.Math.Sin(.206 * j) : 0;
                    mic[j] = (short)((echo + wearer) * 32767);
                }
                Assert.That(buffer.Push(mic, true, false), Is.Null);
                if (f < 34) Assert.That(buffer.Interrupt, Is.False);
                if (f >= 34) Assert.That(buffer.Interrupt, Is.True);
            }
            System.Array.Clear(mic, 0, size);
            for (int i = 0; i < 24; i++) Assert.That(buffer.Push(mic, false, false), Is.Null);
            Assert.That(buffer.Push(mic, false, false), Is.Not.Null);
            Assert.That(buffer.Speaking || buffer.Interrupt, Is.False);
        }

        [Test]
        public void SteadyNoiseCannotCutOffAReply()
        {
            var b = new NpcDuplexBuffer();
            var mic = new short[NpcDuplexBuffer.Samples];
            for (int i = 0; i < mic.Length; i++) mic[i] = (short)(i % 2 == 0 ? 840 : -840);
            for (int i = 0; i < 80; i++)
            {
                Assert.That(b.Push(mic, true, true), Is.Null);
                Assert.That(b.Interrupt, Is.False);
            }
        }

        [Test]
        public void ASecondTurnHasNoPreviousAudioEvenAfterTheRingWraps()
        {
            var b = new NpcDuplexBuffer();
            var mic = new short[NpcDuplexBuffer.Samples];
            for (int i = 0; i < 598; i++) Assert.That(b.Push(mic, false, true), Is.Null);
            for (int turn = 0; turn < 2; turn++)
            {
                for (int f = 0; f < 15; f++)
                {
                    for (int j = 0; j < mic.Length; j++)
                        mic[j] = (short)((f % 2 + 1) * (j % 2 == 0 ? 1200 : -1200));
                    Assert.That(b.Push(mic, false, true), Is.Null);
                }
                System.Array.Clear(mic, 0, mic.Length);
                for (int i = 0; i < 24; i++) Assert.That(b.Push(mic, false, true), Is.Null);
                var data = System.Convert.FromBase64String(b.Push(mic, false, true));
                Assert.That(data.Length, Is.EqualTo((turn == 0 ? 33 : 23) * mic.Length * 2));
            }
            b.Reset();
            Assert.That(b.Interrupt, Is.False);
        }

        [Test]
        public void ContinuousSpeechIsCappedAtTheConsentLimit()
        {
            var gate = new NpcSpeechGate();
            int n = 0;
            while (++n <= 620 && !gate.Advance(n % 2 == 0 ? .04f : .01f)) { }
            Assert.That(n, Is.EqualTo(600));
            Assert.That(gate.Length, Is.EqualTo(NpcTurn.Seconds * NpcSpeechGate.FramesPerSecond));
        }
    }
}
