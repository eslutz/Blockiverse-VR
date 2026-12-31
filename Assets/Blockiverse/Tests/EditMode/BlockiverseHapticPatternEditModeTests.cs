using Blockiverse.VR;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseHapticPatternEditModeTests
    {
        [Test]
        public void ClampsAmplitudeAndDurationToValidRanges()
        {
            var loud = new BlockiverseHapticPattern(2f, 1f);
            var negative = new BlockiverseHapticPattern(-1f, -1f);

            Assert.That(loud.Amplitude, Is.EqualTo(1f));
            Assert.That(loud.DurationSeconds, Is.EqualTo(1f));
            Assert.That(negative.Amplitude, Is.EqualTo(0f));
            Assert.That(negative.DurationSeconds, Is.EqualTo(0f));
            var invalid = new BlockiverseHapticPattern(float.NaN, float.PositiveInfinity);
            Assert.That(invalid.Amplitude, Is.Zero);
            Assert.That(invalid.DurationSeconds, Is.Zero);
        }

        [Test]
        public void NamedPatternsAreDistinctAndWithinRange()
        {
            BlockiverseHapticPattern[] patterns =
            {
                BlockiverseHapticPattern.BlockBreak,
                BlockiverseHapticPattern.MiningImpact,
                BlockiverseHapticPattern.BlockPlace,
                BlockiverseHapticPattern.UiTick,
                BlockiverseHapticPattern.UiClick,
                BlockiverseHapticPattern.CraftSuccess,
                BlockiverseHapticPattern.CraftFail,
                BlockiverseHapticPattern.TeleportLand,
                BlockiverseHapticPattern.SnapTurn,
                BlockiverseHapticPattern.PlayerDamage,
                BlockiverseHapticPattern.LowHealth,
                BlockiverseHapticPattern.PlayerDeath
            };

            foreach (BlockiverseHapticPattern pattern in patterns)
            {
                Assert.That(pattern.Amplitude, Is.InRange(0f, 1f));
                Assert.That(pattern.DurationSeconds, Is.GreaterThan(0f).And.LessThanOrEqualTo(0.12f));
            }

            Assert.That(BlockiverseHapticPattern.BlockBreak.Amplitude,
                Is.GreaterThan(BlockiverseHapticPattern.BlockPlace.Amplitude));
            Assert.That(BlockiverseHapticPattern.BlockBreak.Amplitude,
                Is.GreaterThan(BlockiverseHapticPattern.MiningImpact.Amplitude * 1.5f));
            Assert.That(BlockiverseHapticPattern.BlockBreak.DurationSeconds,
                Is.GreaterThan(BlockiverseHapticPattern.MiningImpact.DurationSeconds));
            Assert.That(BlockiverseHapticPattern.UiClick.Amplitude, Is.GreaterThan(BlockiverseHapticPattern.UiTick.Amplitude * 1.5f));
            Assert.That(BlockiverseHapticPattern.UiClick.DurationSeconds, Is.GreaterThan(BlockiverseHapticPattern.UiTick.DurationSeconds));
        }
    }
}
