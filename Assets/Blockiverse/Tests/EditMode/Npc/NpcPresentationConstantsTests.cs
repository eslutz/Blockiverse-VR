using Blockiverse.Gameplay;
using Blockiverse.Npc;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class NpcPresentationConstantsTests
    {
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(42)]
        [TestCase(96)]
        public void PhaseOffsetMatchesTheOriginalSpreadForSmallIds(int id)
        {
            Assert.That(NpcRig.PhaseOffset(id), Is.EqualTo(id * 1.73f));
        }

        [TestCase(97)]
        [TestCase(1_000_003)]
        [TestCase(int.MaxValue)]
        [TestCase(int.MinValue)]
        [TestCase(-1)]
        public void PhaseOffsetStaysBoundedForAnyId(int id)
        {
            float offset = NpcRig.PhaseOffset(id);
            Assert.That(offset, Is.GreaterThanOrEqualTo(0));
            Assert.That(offset, Is.LessThan(NpcRig.PhaseOffsetPeriod * NpcRig.PhaseOffsetStep));
        }

        [Test]
        public void ReactionRangesKeepTheirValues()
        {
            Assert.That(NpcSoundscape.ReactionRange(NpcKind.Artisan, NpcAction.Work), Is.EqualTo(12));
            Assert.That(NpcSoundscape.ReactionRange(NpcKind.Artisan, NpcAction.Warn), Is.EqualTo(12));
            Assert.That(NpcSoundscape.ReactionRange(NpcKind.Tuftback, NpcAction.Warn), Is.EqualTo(22));
            Assert.That(NpcSoundscape.ReactionRange(NpcKind.Tuftback, NpcAction.Graze), Is.EqualTo(17));
            Assert.That(NpcSoundscape.FootfallRange, Is.EqualTo(10));
        }

        [Test]
        public void DetailTiersKeepTheirDeadBand()
        {
            Assert.That(NpcWorldPresenter.DetailLevel(8.5f * 8.5f, 0), Is.EqualTo(0));
            Assert.That(NpcWorldPresenter.DetailLevel(8.5f * 8.5f, -1), Is.EqualTo(1));
            Assert.That(NpcWorldPresenter.DetailLevel(7.5f * 7.5f, 1), Is.EqualTo(1));
            Assert.That(NpcWorldPresenter.DetailLevel(20.5f * 20.5f, 1), Is.EqualTo(1));
            Assert.That(NpcWorldPresenter.DetailLevel(19.5f * 19.5f, 2), Is.EqualTo(2));
            Assert.That(NpcWorldPresenter.DetailLevel(20.5f * 20.5f, -1), Is.EqualTo(2));
        }
    }
}
