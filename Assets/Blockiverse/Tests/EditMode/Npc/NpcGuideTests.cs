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
            Assert.That(guide.links.Length, Is.EqualTo(NpcCatalog.PeopleCount * (NpcCatalog.PeopleCount - 1) / 2));
            for (int i = 0; i < NpcCatalog.SpeciesCount; i++)
            {
                var spec = NpcCatalog.Get((NpcKind)i);
                bool named = ((NpcKind)i).Named();
                var texture = Resources.Load<Texture2D>((named ? "People/" : "Bestiary/") + spec.Id);
                Assert.That(texture, Is.Not.Null, spec.Id);
                Assert.That(Math.Max(texture.width, texture.height), Is.LessThanOrEqualTo(512));
                if (!named) continue;
                int slot = spec.Kind.ProfileIndex();
                Assert.That(NpcCatalog.Residents[slot], Is.EqualTo(spec.Kind));
                var person = guide.people[slot];
                Assert.That(person.name, Is.EqualTo(spec.Name));
                Assert.That(person.id, Is.EqualTo(spec.Id));
                Assert.That(person.role, Is.EqualTo(spec.Description));
                Assert.That(person.height, Is.EqualTo(Mathf.RoundToInt(spec.Height * 100)));
                Assert.That(person.age, Is.GreaterThanOrEqualTo(18));
                var quest = ResidentProfile.For(spec.Kind).Quest;
                Assert.That(NpcCatalog.StoryOwner(quest), Is.EqualTo(spec.Kind));
                Assert.That(person.quest, Is.EqualTo(NpcCatalog.QuestTitle(quest)));
                for (int j = slot + 1; j < guide.people.Length; j++)
                {
                    var story = guide.links.Single(pair => pair.a == slot && pair.b == j);
                    Assert.That(story.text, Is.Not.Empty);
                }
            }
            Assert.That(guide.people[NpcKind.Della.ProfileIndex()].age, Is.EqualTo(36));
            Assert.That(guide.people[NpcKind.Clara.ProfileIndex()].age, Is.EqualTo(32));
            Assert.That(guide.people[NpcKind.Kate.ProfileIndex()].role, Is.EqualTo("Warrior"));
            Assert.That(NpcCatalog.StoryOwner(NpcQuest.Lanterns), Is.Null);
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
            foreach (string local in new[] { "10.0.0.4", "172.20.1.4", "192.168.1.4", "story.home.arpa", "story.local" })
            {
                config.endpoint = "https://" + local + ":8543/v1/talk";
                Assert.That(config.Valid, Is.True, local);
            }
            foreach (string address in new[] { "http://example.invalid/v1/story", "https://name@example.invalid/v1/story",
                "https://example.invalid/v1/story?q=foo", "https://example.invalid/v1/other",
                "https://www.example.org/v1/talk", "https://10.1.2.3.example.org/v1/talk", "https://172.32.0.1/v1/talk" })
            {
                config.endpoint = address;
                Assert.That(config.Valid, Is.False, address);
            }
        }
    }
}
