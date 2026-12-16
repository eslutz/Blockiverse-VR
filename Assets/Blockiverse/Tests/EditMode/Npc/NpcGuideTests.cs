using System;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class NpcGuideTests
    {
        [Test]
        public void EachProfileAndPortraitMatchesTheSimulationAndEveryPairHasOneStory()
        {
            var guide = NpcGuide.Load();
            Assert.That(guide.people.Length, Is.EqualTo(NpcCatalog.PeopleCount));
            Assert.That(guide.links.Length, Is.EqualTo(15));
            for (int i = 0; i < NpcCatalog.SpeciesCount; i++)
            {
                var spec = NpcCatalog.Get((NpcKind)i);
                bool named = i < NpcCatalog.PeopleCount;
                var texture = Resources.Load<Texture2D>((named ? "People/" : "Bestiary/") + spec.Id);
                Assert.That(texture, Is.Not.Null, spec.Id);
                Assert.That(Math.Max(texture.width, texture.height), Is.LessThanOrEqualTo(512));
                if (!named) continue;
                var person = guide.people[i];
                Assert.That(person.name, Is.EqualTo(spec.Name));
                Assert.That(person.id, Is.EqualTo(spec.Id));
                Assert.That(person.role, Is.EqualTo(spec.Description));
                Assert.That(person.height, Is.EqualTo(Mathf.RoundToInt(spec.Height * 100)));
                Assert.That(person.age, Is.GreaterThanOrEqualTo(18));
                Assert.That(person.quest, Is.EqualTo(NpcCatalog.QuestTitle((NpcQuest)i)));
                for (int j = i + 1; j < guide.people.Length; j++)
                {
                    var story = guide.links.Single(pair => pair.a == i && pair.b == j);
                    Assert.That(story.text, Is.Not.Empty);
                }
            }
            Assert.That(guide.people[(int)NpcKind.Della].age, Is.EqualTo(36));
            Assert.That(guide.people[(int)NpcKind.Clara].age, Is.EqualTo(32));
            Assert.That(guide.people[(int)NpcKind.Kate].role, Is.EqualTo("Warrior"));
            Assert.That(guide.joint.title, Is.EqualTo(NpcCatalog.QuestTitle(NpcQuest.Lanterns)));
        }

        [Test]
        public void PrivateTestStoriesAreShortPlainTextOnly()
        {
            var reply = new NpcStoryReply { line = "I can hear the moths bumping against the glass.", emotion = "warm" };
            Assert.That(reply.Valid, Is.True);
            foreach (string line in new[] { "", "my.site.", "<b>click</b>", "three\nlines.", new string('a', 124) + ".",
                "Trade 50 coins.", "Two sentences. Really!", "?!" })
            {
                reply.line = line;
                Assert.That(reply.Valid, Is.False, line);
            }
            reply.line = "On my way.";
            reply.emotion = "give";
            Assert.That(reply.Valid, Is.False);
            var config = new NpcStoryInvite { endpoint = "https://example.invalid/v1/story", invite = "bv_" + new string('x', 32) };
            Assert.That(config.Valid, Is.True);
            foreach (string address in new[] { "http://example.invalid/v1/story", "https://name@example.invalid/v1/story",
                "https://example.invalid/v1/story?q=foo", "https://example.invalid/v1/other" })
            {
                config.endpoint = address;
                Assert.That(config.Valid, Is.False, address);
            }
        }
    }
}
