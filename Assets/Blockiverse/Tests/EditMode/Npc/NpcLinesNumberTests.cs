using System;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    // Review items #45 and #46 (docs/planning/proposals/settlements.md): every quest
    // has an explicit arm in each quest switch, and every number a recorded line
    // says aloud is pinned to the constant the simulation uses.
    public sealed class NpcLinesNumberTests
    {
        static NpcQuest[] Quests => Enum.GetValues(typeof(NpcQuest)).Cast<NpcQuest>().ToArray();

        static NpcKind[] Residents =>
            Enum.GetValues(typeof(NpcKind)).Cast<NpcKind>().Where(k => k.Named()).ToArray();

        [Test]
        public void EveryQuestHasAnExplicitArmInEveryQuestSwitch()
        {
            var center = new Blockiverse.Voxel.BlockPosition(32, 10, 32);
            foreach (var quest in Quests)
            {
                Assert.That(NpcSimulation.Objective(quest), Is.Not.Empty, quest.ToString());
                Assert.That(NpcQuestMarkers.Destination(quest), Is.Not.Empty, quest.ToString());
                Assert.That(NpcSimulation.Thanks(quest), Is.Not.Empty, quest.ToString());
                Assert.That(NpcSimulation.Reward(quest).Count, Is.GreaterThan(0), quest.ToString());
                Assert.DoesNotThrow(() => NpcQuestMarkers.HasLightPath(quest), quest.ToString());
                for (int i = 0; i < NpcSimulation.LightPathCount; i++)
                    Assert.DoesNotThrow(() => NpcQuestMarkers.Marker(center, quest, i), quest.ToString());
            }
        }

        [Test]
        public void UnknownQuestValuesThrowInsteadOfFallingThrough()
        {
            var unknown = (NpcQuest)(Quests.Max(q => (int)q) + 1);
            Assert.Throws<ArgumentOutOfRangeException>(() => NpcSimulation.Objective(unknown));
            Assert.Throws<ArgumentOutOfRangeException>(() => NpcQuestMarkers.Destination(unknown));
            Assert.Throws<ArgumentOutOfRangeException>(() => NpcSimulation.Thanks(unknown));
            Assert.Throws<ArgumentOutOfRangeException>(() => NpcSimulation.Reward(unknown));
        }

        [Test]
        public void PromiseWindowMatchesTheSpokenTwoDays()
        {
            Assert.That(NpcRelationshipState.PromiseDays, Is.EqualTo(2));
            Assert.That(Residents, Is.Not.Empty);
            foreach (var kind in Residents)
                Assert.That(NpcLines.Promise(kind), Does.Contain("two days").IgnoreCase, kind.ToString());
        }

        [Test]
        public void ExpeditionLengthMatchesTheSpokenThreeMinutes()
        {
            Assert.That(NpcSimulation.ExpeditionTicks, Is.EqualTo(3 * 60 * WorldConstants.TicksPerSecond));
            Assert.That(NpcLines.ExpeditionStart, Does.StartWith("Three minutes."));
        }

        [Test]
        public void ForgeBricksMatchBramsFourFiredBricks()
        {
            Assert.That(NpcSimulation.ForgeBricks, Is.EqualTo(4));
            Assert.That(NpcLines.Quest(NpcKind.Bram), Does.StartWith("Four fired bricks"));
            Assert.That(NpcSimulation.Objective(NpcQuest.Forge), Does.Contain("four fired bricks"));
        }

        [Test]
        public void LightShardsMatchClarasTwoShards()
        {
            Assert.That(NpcSimulation.LightShards, Is.EqualTo(2));
            Assert.That(NpcLines.Quest(NpcKind.Clara), Does.Contain("two shards"));
            Assert.That(NpcSimulation.Objective(NpcQuest.Light), Does.Contain("two glass shards"));
        }

        [Test]
        public void LightPathMatchesTheSpokenThreeLights()
        {
            Assert.That(NpcSimulation.LightPathCount, Is.EqualTo(3));
            Assert.That(NpcLines.Quest(NpcKind.Nell), Does.Contain("Three should see us"));
            Assert.That(NpcLines.Quest(NpcKind.Owen), Does.Contain("my three windows"));
            Assert.That(NpcLines.Quest(NpcKind.Ben), Does.Contain("Three lights"));
        }
    }
}
