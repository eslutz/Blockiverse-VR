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
            for (int i = 0; i < 26; i++) Assert.That(gate.Advance(.001f), Is.False);
            Assert.That(gate.Advance(.001f), Is.True);
            Assert.That(gate.Start, Is.EqualTo(240));
            Assert.That(gate.Length, Is.EqualTo(103));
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
