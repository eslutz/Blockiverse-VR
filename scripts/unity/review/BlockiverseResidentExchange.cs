// Run only in a disposable EditMode test project. See scripts/npc_dialogue/README.md.
// The tone is synthesized here. No microphone, account, network, or real memory vault.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseResidentExchange
    {
        sealed class Vault : INpcMemoryVault
        {
            string content = "";
            public string Read() => content;
            public void Write(string json) => content = json;
            public void Reset() => content = "";
        }

        static string FileFor(NpcKind kind, bool enabled, string part)
        {
            string folder = Environment.GetEnvironmentVariable("BLOCKIVERSE_EXCHANGE_TEST");
            Assert.That(Directory.Exists(folder), Is.True, "Supply an isolated local exchange folder.");
            return Path.Combine(folder, $"{NpcCatalog.Get(kind).Id}-{(enabled ? "share" : "off")}-{part}.json");
        }

        [Test]
        public void ExportSyntheticResidentRequests()
        {
            var vault = new Vault();
            var book = new NpcMemoryBook(vault);
            var profile = new NpcProfile { key = "fixture" };
            foreach (var kind in NpcCatalog.Residents)
                Assert.That(book.Remember(kind, "topic", kind.ToString()), Is.True);
            foreach (bool enabled in new[] { true, false })
            {
                if (book.Enabled != enabled) Assert.That(book.SetEnabled(enabled), Is.True);
                book = new NpcMemoryBook(vault);
                foreach (var kind in NpcCatalog.Residents)
                {
                    var samples = new float[enabled ? NpcTurn.Frequency / 4 : NpcTurn.Frequency * NpcTurn.Seconds];
                    for (int i = 0; i < samples.Length; ++i)
                        samples[i] = .12f * Mathf.Sin(2 * Mathf.PI * 330f * i / NpcTurn.Frequency);
                    var turn = new NpcTurn
                    {
                        character = NpcCatalog.Get(kind).Id, audio = NpcTurn.EncodeSamples(samples),
                        context = NpcTurnContext.Create(kind, profile, book, 12,
                            NpcWhereabouts.DailySite(kind, .25f), !enabled, !enabled)
                    };
                    Assert.That(turn.audio, Is.Not.Empty);
                    Assert.That(turn.context.memories.Length, Is.EqualTo(enabled ? 1 : 0));
                    File.WriteAllBytes(FileFor(kind, enabled, "query"), Encoding.UTF8.GetBytes(JsonUtility.ToJson(turn)));
                }
            }
        }

        [Test]
        public void ValidateRecordedConnections()
        {
            var guide = NpcGuide.Load();
            var journal = new NpcProfile { key = "fixture" };
            foreach (var kind in NpcCatalog.Residents) journal.seen |= 1UL << (int)kind;
            string before = JsonUtility.ToJson(journal);
            foreach (var speaker in NpcCatalog.Residents)
            foreach (var subject in NpcCatalog.Residents)
            {
                if (speaker == subject) continue;
                string file = FileFor(speaker, true, "about-" + NpcCatalog.Get(subject).Id);
                Assert.That(NpcTurnReply.TryRead(File.ReadAllText(file), speaker, out var result), Is.True, file);
                Assert.That(result.About, Is.EqualTo(subject));
                Assert.That(result.Samples, Is.Null);
                Assert.That(result.Clear, Is.False);
                Assert.That(result.MemoryKind, Is.Null);
                var words = guide.Account(journal, speaker, result.About.Value);
                Assert.That(words, Is.Not.Null.And.Not.Empty);
                string path = NpcWorldPresenter.RecordingPath(speaker, words);
                var clip = Resources.Load<AudioClip>(path);
                Assert.That(clip, Is.Not.Null, path);
                Assert.That(clip.samples, Is.GreaterThan(0), path);
                Resources.UnloadAsset(clip);
            }
            Assert.That(JsonUtility.ToJson(journal), Is.EqualTo(before));
        }

        [Test]
        public void ValidateBufferedResidentResponses()
        {
            var vault = new Vault();
            var book = new NpcMemoryBook(vault);
            foreach (var kind in NpcCatalog.Residents)
            foreach (bool enabled in new[] { true, false })
            {
                string body = File.ReadAllText(FileFor(kind, enabled, "reply"));
                Assert.That(NpcTurnReply.TryRead(body, kind, out var result), Is.True, kind.ToString());
                var wrong = NpcCatalog.Residents.First(other => other != kind);
                Assert.That(NpcTurnReply.TryRead(body, wrong, out _), Is.False);
                Assert.That(result.Clear, Is.EqualTo(enabled));
                Assert.That(result.NeedsConfirmation, Is.False);
                Assert.That(result.Intent, Is.EqualTo(enabled ? SpokenIntent.Kindness : SpokenIntent.Neutral));
                Assert.That(result.MemoryKind, Is.EqualTo(enabled ? "interest" : "none"));
                Assert.That(result.MemoryValue, Is.EqualTo(enabled ? "lantern making" : ""));
                if (enabled)
                {
                    Assert.That(book.Review(kind), Is.Empty);
                    Assert.That(book.Remember(kind, result.MemoryKind, result.MemoryValue), Is.True);
                }

                var samples = result.Samples;
                var clip = AudioClip.Create("Local exchange", samples.Length, 1, NpcTurnReply.Frequency, false);
                try
                {
                    Assert.That(clip.SetData(samples, 0), Is.True);
                    var decoded = new float[samples.Length];
                    Assert.That(clip.GetData(decoded, 0), Is.True);
                    Assert.That(decoded.SequenceEqual(samples), Is.True);
                }
                finally { UnityEngine.Object.DestroyImmediate(clip); }
            }
            foreach (var kind in NpcCatalog.Residents)
                Assert.That(new NpcMemoryBook(vault).Review(kind).Single().value, Is.EqualTo("lantern making"));
        }
    }
}
#endif
