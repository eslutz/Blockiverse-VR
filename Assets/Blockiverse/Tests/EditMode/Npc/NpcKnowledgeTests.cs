using System;
using System.IO;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using Context = Blockiverse.Npc.NpcKnowledge.Context;
using Turn = Blockiverse.Npc.NpcDialogueTurn;

namespace Blockiverse.Tests.EditMode
{
    public sealed class NpcKnowledgeTests
    {
        NpcKnowledge book;
        NpcProfile player;

        [SetUp]
        public void Load()
        {
            book = JsonUtility.FromJson<NpcKnowledge>(Resources.Load<TextAsset>("People/stories").text);
            player = new NpcProfile { key = "synthetic_visiting_player" };
        }

        void Meet(NpcKind kind)
        {
            player.seen |= 1UL << (int)kind;
            player.Feelings(kind).met = true;
        }

        [Test]
        public void AllSpeakersHaveReachableLinesAndBoundedKnowledge()
        {
            Assert.That(book.version, Is.EqualTo(NpcKnowledge.Version));
            Assert.That(book.facts.Select(x => x.id).Distinct().Count(), Is.EqualTo(book.facts.Length));
            Assert.That(book.lines.Select(x => x.id).Distinct().Count(), Is.EqualTo(book.lines.Length));
            foreach (var k in NpcCatalog.Residents) Meet(k);
            foreach (var kind in NpcCatalog.Residents)
            {
                var id = NpcCatalog.Get(kind).Id;
                var quest = ResidentProfile.For(kind).Quest;
                var state = player.Feelings(kind);
                var context = new Context(kind, player);
                var names = book.Snapshot(context).Select(x => x.id).ToArray();
                Assert.That(names, Has.Length.InRange(6, 24));
                Assert.That(names, Does.Contain("light.retreat"));
                Assert.That(names, Does.Not.Contain(id + ".aftermath"));
                Assert.That(book.Resolve(context, id + ".followup"), Is.Null);
                Assert.That(book.Resolve(context, id + ".task"), Is.Null);
                Assert.That(book.Resolve(context, id + ".rain"), Is.Null);
                player.accepted |= 1 << (int)quest;
                state.trust = 50;
                state.affection = 20;
                var active = new Context(kind, player, true, PrecipitationKind.Rain, id + ".history");
                var choices = book.Choices(active).Select(x => x.scene).ToList();
                Assert.That(choices, Is.SupersetOf(new[] { "light", "work", "history", "followup",
                    "task", "welcome", "night", "rain", "limits" }), id);
                player.completed |= 1 << (int)quest;
                state.grievances = 1;
                context = new Context(kind, player, false, PrecipitationKind.Snow);
                Assert.That(book.Resolve(context, id + ".task"), Is.Null);
                Assert.That(book.Resolve(context, id + ".aftermath"), Is.Not.Null);
                Assert.That(book.Resolve(context, id + ".winter"), Is.Not.Null);
                Assert.That(book.Resolve(context, id + ".repair"), Is.Not.Null);
                choices.AddRange(book.Choices(context).Select(x => x.scene));
                Assert.That(choices, Is.SupersetOf(book.lines.Where(x => x.resident == id).Select(x => x.scene)), id);
                state.givingSpace = true;
                Assert.That(book.Choices(context), Is.Empty);
            }
        }

        [Test]
        public void FactsDoNotTransferBetweenSpeakersOrRevealUnmetPartners()
        {
            Meet(NpcKind.Clara);
            var clara = new Context(NpcKind.Clara, player);
            Assert.That(book.Resolve(clara, "clara_vale.partner"), Is.Null);
            Meet(NpcKind.Della);
            Assert.That(book.Resolve(clara, "clara_vale.partner"), Is.Not.Null);
            Assert.That(book.Resolve(clara, "della_fen.partner"), Is.Null);
            Assert.That(book.Snapshot(clara).Any(f => f.id.StartsWith("della_fen.")), Is.False);
            Meet(NpcKind.Iri);
            Assert.That(book.Snapshot(new Context(NpcKind.Iri, player)).Single(f => f.id == "iri_calder.rumor").truth,
                Is.EqualTo("rumor"));
            Assert.That(book.Choices(new Context(NpcKind.Tuftback, player)), Is.Empty);
            book.version++;
            Assert.That(book.Choices(clara), Is.Empty);
        }

        [Test]
        public void StaleForeignCanceledAndRepeatedProposalsCannotBePlayed()
        {
            Meet(NpcKind.Nell);
            var visit = Guid.NewGuid();
            Turn.Identity Id(string app = "alpha", string owner = "synthetic_visiting_player", int actor = 1, int n = 2, int rev = 9) =>
                new(app, owner, visit, actor, NpcKind.Nell, n, rev);
            var question = new Turn.Proposal(Id(), "nell_alder.work", Turn.Gesture.Nod);
            var context = new Context(NpcKind.Nell, player);
            foreach (var foreign in new[] { Id("pilot"), Id(owner: "other"), Id(actor: 2), Id(n: 3), Id(rev: 10) })
                Assert.That(new Turn(Id()).Read(foreign, question, book, context), Is.Null);
            player.key = "someone_else";
            Assert.That(new Turn(Id()).Read(Id(), question, book, context), Is.Null);
            player.key = Id().Player;
            var turn = new Turn(Id());
            turn.Cancel();
            Assert.That(turn.Read(Id(), question, book, context), Is.Null);
            turn = new Turn(Id());
            Assert.That(turn.Read(Id(), question, book, context), Is.Not.Null);
            Assert.That(turn.Read(Id(), question, book, context), Is.Null);
            Assert.That(Turn.Allows((SpokenIntent)255, true, true), Is.False);
            Assert.That(Turn.Allows(SpokenIntent.Disrespect, false, true), Is.False);
            Assert.That(Turn.Allows(SpokenIntent.BrokenCommitment, true, false), Is.False);
            var harmful = new Turn.Proposal(Id(), "nell_alder.work", Turn.Gesture.Nod, SpokenIntent.Disrespect);
            Assert.That(new Turn(Id()).Read(Id(), harmful, book, context), Is.Null);
            Assert.That(player.Feelings(NpcKind.Nell).grievances, Is.Zero);
        }

#pragma warning disable CS0649 // Synthetic fixture deserialized by JsonUtility.
        [Serializable] sealed class Fixture
        {
            public int version, contract, canon, seed, core_size;
            public string mode;
            public Start context;
            public Scenario[] scenarios;
        }
        [Serializable] sealed class Start { public string[] met, started; }
        [Serializable] sealed class Scenario
        {
            public bool night;
            public string weather;
            public Step[] steps;
            public string[] blocked;
        }
        [Serializable] sealed class Step { public string resident, line, fact, question, paraphrase; }
#pragma warning restore CS0649

        [Test]
        public void SharedScenariosResolveWithoutWritingWorldOrRelationshipState()
        {
            var fixture = JsonUtility.FromJson<Fixture>(File.ReadAllText("scripts/npc_dialogue/benchmark.json"));
            Assert.That(fixture.seed, Is.EqualTo(6401));
            Assert.That(fixture.version, Is.EqualTo(2));
            Assert.That(fixture.mode, Is.EqualTo("Survival"));
            Assert.That(fixture.core_size, Is.EqualTo(384));
            Assert.That(fixture.contract, Is.EqualTo(Turn.Version));
            Assert.That(fixture.canon, Is.EqualTo(book.version));
            Assert.That(fixture.scenarios.Length, Is.EqualTo(3));
            NpcKind Resident(string id) => NpcCatalog.Residents.Single(k => NpcCatalog.Get(k).Id == id);
            foreach (var name in fixture.context.met) Meet(Resident(name));
            foreach (var quest in fixture.context.started) player.accepted |= 1 << (int)Enum.Parse<NpcQuest>(quest);
            var before = JsonUtility.ToJson(player);
            foreach (var scenario in fixture.scenarios)
            {
                string previous = null;
                foreach (var step in scenario.steps)
                {
                    var context = new Context(Resident(step.resident), player, scenario.night,
                        scenario.weather == "HeavyRain" ? PrecipitationKind.Rain : PrecipitationKind.None, previous);
                    var choice = book.Resolve(context, step.line);
                    Assert.That(choice, Is.Not.Null, step.line);
                    Assert.That(choice.fact, Is.EqualTo(step.fact));
                    Assert.That(book.Snapshot(context).Any(f => f.id == step.fact), Is.True);
                    Assert.That(step.question, Is.Not.EqualTo(step.paraphrase));
                    foreach (var hidden in scenario.blocked)
                        Assert.That(book.Resolve(context, hidden), Is.Null, hidden);
                    previous = step.line;
                }
            }
            Assert.That(JsonUtility.ToJson(player), Is.EqualTo(before));
        }
    }
}
