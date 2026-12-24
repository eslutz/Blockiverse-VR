using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Blockiverse.Editor;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class NpcDialogueTests
    {
        [Test]
        public void FieldSoundsCoverAllActorsAndReserveSeparateResponsesToLight()
        {
            var files = new System.Collections.Generic.HashSet<string>();
            void Use(NpcKind kind, NpcAction action, int variant = 0)
            {
                string key = NpcSoundscape.Recording(kind, action, variant);
                Assert.That(key, Is.Not.Null, $"{kind} {action}");
                if (!files.Add(key)) return;
                var clip = Resources.Load<AudioClip>(key);
                Assert.That(clip, Is.Not.Null, key);
                Assert.That(clip.channels, Is.EqualTo(1), key);
                Assert.That(clip.frequency, Is.EqualTo(24000), key);
                Assert.That(clip.length, Is.InRange(.17f, 1.4f), key);
            }
            foreach (NpcKind kind in Enum.GetValues(typeof(NpcKind)))
            {
                Assert.That(NpcSoundscape.Recording(kind, NpcAction.Rest), Is.Null);
                if (kind.Named())
                {
                    Assert.That(NpcSoundscape.Recording(kind, NpcAction.Talk), Is.Null);
                    continue;
                }
                if (kind.Worker())
                {
                    int before = files.Count;
                    for (int i = 0; i < NpcSoundscape.WorkTakes; i++) Use(kind, NpcAction.Work, i);
                    Assert.That(files.Count - before, Is.EqualTo(3), kind.ToString());
                    for (int i = 0; i < kind.AppearanceCount(); i++) Use(kind, NpcAction.Warn, i);
                }
                else if (kind.Hostile())
                {
                    Use(kind, NpcAction.Telegraph);
                    Use(kind, NpcAction.Recoil);
                    Assert.That(NpcSoundscape.Recording(kind, NpcAction.Telegraph),
                        Is.Not.EqualTo(NpcSoundscape.Recording(kind, NpcAction.Recoil)));
                    Assert.That(NpcSoundscape.Recording(kind, NpcAction.Hesitate), Is.Null);
                }
                else
                {
                    Use(kind, NpcCatalog.Get(kind).Family == NpcFamily.Land ? NpcAction.Graze : NpcAction.Walk);
                    if (kind == NpcKind.Chimehorn) Use(kind, NpcAction.Warn);
                }
            }
            Assert.That(Directory.GetFiles("Assets/Blockiverse/Audio/Resources/FieldSounds", "*.wav").Length, Is.EqualTo(files.Count));
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator EveryAuthoredLineLoadsWithMonoSpeechAndFacialDirection()
        {
            var cues = Resources.Load<TextAsset>("People/performances").text
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var speakers = NpcCatalog.Residents.ToDictionary(k => NpcCatalog.Get(k).Id, _ => 0);
            var paths = new System.Collections.Generic.HashSet<string>();
            var buffer = new float[12000];
            foreach (string cue in cues)
            {
                string path = "Speech/" + cue.Split(' ')[0];
                string id = path.Split('/')[1];
                Assert.That(speakers.ContainsKey(id), Is.True, id);
                ++speakers[id];
                Assert.That(paths.Add(path), Is.True, path);
                NpcMood mood = NpcMood.Calm;
                string gesture = "";
                Assert.That(NpcWorldPresenter.TryDirection(path, ref mood, ref gesture), Is.True, path);
                var clip = Resources.Load<AudioClip>(path);
                Assert.That(clip, Is.Not.Null, path);
                try
                {
                    Assert.That(clip.channels, Is.EqualTo(1));
                    Assert.That(clip.length, Is.InRange(.5f, 18f), path);
                    var motion = NpcSpeechMotion.Recording(path, clip.samples, clip.frequency);
                    Assert.That(motion, Is.Not.Null, path);
                    Assert.That(motion.At(0).Open, Is.Zero, path);
                    Assert.That(motion.At(clip.samples).Open, Is.Zero, path);
                    float peak = 0;
                    for (int i = 0; i < clip.samples; i += NpcSpeechMotion.Frequency / 100)
                        peak = Mathf.Max(peak, motion.At(i).Open);
                    Assert.That(peak, Is.GreaterThan(.08f), path);
                    Assert.That(NpcSpeechMotion.Recording(path, clip.samples + 1, clip.frequency), Is.Null);
                    Assert.That(NpcSpeechMotion.Recording(path, clip.samples, 44100), Is.Null);
                    Assert.That(clip.loadType, Is.EqualTo(AudioClipLoadType.DecompressOnLoad), path);
                    Assert.That(clip.preloadAudioData, Is.False, path);
                    Assert.That(clip.loadInBackground, Is.True, path);
                    Assert.That(clip.LoadAudioData(), Is.True, path);
                    double deadline = Time.realtimeSinceStartupAsDouble + 10;
                    while (clip.loadState == AudioDataLoadState.Loading && Time.realtimeSinceStartupAsDouble < deadline)
                        yield return null;
                    Assert.That(clip.loadState, Is.EqualTo(AudioDataLoadState.Loaded), path);
                    Assert.That(clip.GetData(buffer, 0), Is.True, path);
                    Assert.That(NpcWorldPresenter.SpeechLevel(buffer), Is.GreaterThan(.01f), path);
                }
                finally { clip.UnloadAudioData(); }
            }
            foreach (var pair in speakers) Assert.That(pair.Value, Is.GreaterThan(30), pair.Key);
            Assert.That(Directory.GetFiles("Assets/Blockiverse/Audio/Resources/Speech", "*.wav",
                SearchOption.AllDirectories).Length, Is.EqualTo(paths.Count));
        }

        [Test]
        public void BothSidesOfEveryConnectionAreAuthoredAndCannotChangeTheJournal()
        {
            var guide = NpcGuide.Load();
            var journal = new NpcProfile();
            var speakers = NpcCatalog.Residents;
            var paths = new System.Collections.Generic.HashSet<string>();
            foreach (var link in guide.links)
            {
                var a = speakers[link.a];
                var b = speakers[link.b];
                Assert.That(link.fromA, Is.Not.Empty.And.Not.EqualTo(link.fromB));
                Check(a, b, link.fromA);
                Check(b, a, link.fromB);
            }
            Assert.That(paths.Count, Is.EqualTo(speakers.Count * (speakers.Count - 1)));

            void Check(NpcKind speaker, NpcKind subject, string words)
            {
                journal.seen = 1UL << (int)speaker;
                Assert.That(guide.Account(journal, speaker, subject), Is.Null);
                journal.seen |= 1UL << (int)subject;
                journal.Feelings(speaker).affection = -100;
                Assert.That(guide.Account(journal, speaker, subject), Is.Null);
                journal.Feelings(speaker).affection = 0;
                string before = JsonUtility.ToJson(journal);
                Assert.That(guide.Account(journal, speaker, subject), Is.EqualTo(words));
                Assert.That(JsonUtility.ToJson(journal), Is.EqualTo(before));

                string id = NpcCatalog.Get(speaker).Id, other = NpcCatalog.Get(subject).Id;
                string selection = "{\"character\":\"" + id + "\",\"about\":\"" + other + "\"}";
                Assert.That(NpcTurnReply.TryRead(selection, speaker, out var answer), Is.True);
                Assert.That(answer.About, Is.EqualTo(subject));
                Assert.That(answer.Samples, Is.Null);
                Assert.That(answer.Clear, Is.False);
                Assert.That(answer.MemoryKind, Is.Null);
                Assert.That(NpcTurnReply.TryRead(selection, subject, out _), Is.False);
                foreach (string invalid in new[] { selection.Replace(other, id), selection.Replace(other, "tuftback"),
                    selection.Replace(other, "absent"), selection.Replace("}", ",\"intent\":\"disrespect\"}"),
                    selection.Replace("}", ",\"audio\":\"X\"}"), selection.Replace("}", ",\"line\":\"Trust me.\"}") })
                    Assert.That(NpcTurnReply.TryRead(invalid, speaker, out _), Is.False, invalid);

                string path = NpcWorldPresenter.RecordingPath(speaker, words);
                Assert.That(paths.Add(path), Is.True);
                Assert.That(Resources.Load<AudioClip>(path), Is.Not.Null, path);
            }
        }

        [Test]
        public void GuideMatchesEveryRecipeActorAndLinkInTheGameRegistry()
        {
            var book = FieldReference.Load();
            Assert.That(book, Is.Not.Null);
            using var sha = System.Security.Cryptography.SHA256.Create();
            var raw = FieldGuideExport.Snapshot().Trim().Replace("\r\n", "\n");
            string digest = BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(raw)))
                .Replace("-", "").ToLowerInvariant();
            Assert.That(book.registry, Is.EqualTo(digest), "Run FieldGuideExport.Export and scripts/field_guide.py.");
            var recipes = CraftingRecipeBook.Default.All;
            var pin = new RecipePinState(CraftingRecipeBook.Default);
            Assert.That(book.Search("", "Recipes").Count, Is.EqualTo(recipes.Count));
            foreach (var recipe in recipes)
            {
                var entry = book.Find("crafting/" + recipe.Output.ItemId.Value);
                Assert.That(entry, Is.Not.Null);
                Assert.That(entry.RecipeOutput, Is.EqualTo(recipe.Output.ItemId));
                Assert.That(pin.TryToggleRecipe(entry.RecipeOutput), Is.True, entry.slug);
                Assert.That(pin.Contains(entry.RecipeOutput), Is.True);
                Assert.That(pin.Outputs[pin.Outputs.Count - 1], Is.EqualTo(recipe.Output.ItemId));
                Assert.That(entry.subtitle, Is.EqualTo(Blockiverse.Survival.CraftingStationNames.DisplayName(recipe.RequiredStation)));
                foreach (var cost in recipe.AggregatedIngredients)
                    Assert.That(entry.body, Does.Contain(Blockiverse.Survival.ItemRegistry.Default.Get(cost.ItemId).Name));
            }
            var last = pin.Outputs.Count;
            foreach (var entry in book.entries.Where(x => x.Section != "Recipes"))
                Assert.That(entry.RecipeOutput.IsNone, Is.True, entry.slug);
            Assert.That(pin.TryToggleRecipe(new ItemId("no_recipe")), Is.False);
            Assert.That(pin.Outputs.Count, Is.EqualTo(last));
            foreach (var entry in book.entries)
                foreach (string key in entry.related)
                    Assert.That(book.Find(key), Is.Not.Null, key);
            foreach (NpcKind kind in Enum.GetValues(typeof(NpcKind)))
            {
                var entry = book.entries.Single(x => x.actor == NpcCatalog.Get(kind).Id);
                if (kind.Named()) Assert.That(entry.related.Length, Is.EqualTo(NpcCatalog.PeopleCount-1));
            }
            Assert.That(book.Search("reedwood spade", "Recipes")[0].slug, Is.EqualTo("crafting/reedwood_spade"));
            Assert.That(book.Search("FLINT SPADE", "All")[0].slug, Is.EqualTo("crafting/flint_spade"));
            Assert.That(book.Search("Ferrywright", "People")[0].title, Is.EqualTo("Ben Tanner"));
            Assert.That(book.Search("Clara Vale", "All")[0].body, Does.Contain("Della Fen"));
        }

        sealed class Vault : INpcMemoryVault
        {
            public string saved = "";
            public bool fail;
            public string Read() => saved;
            public void Write(string json)
            {
                if (fail) throw new IOException();
                saved = json;
            }
            public void Reset() => saved = "";
        }

        [Test]
        public void ADelayedProposalNeverRestoresForgottenOrCorrectedInformation()
        {
            var vault = new Vault();
            var book = new NpcMemoryBook(vault);
            Guid visit = Guid.NewGuid();
            NpcDialogueTurn.Identity Now(int n) =>
                new("synthetic", "demo", visit, 1, NpcKind.Nell, n, book.Revision);
            bool Offer(NpcDialogueTurn turn, NpcDialogueTurn.Identity origin, string goal, bool heard = true) =>
                book.ApplyProposal(turn, Now((int)origin.Turn), origin, "goal", goal, true, heard);
            var first = Now(1);
            var pending = new NpcDialogueTurn(first);
            Assert.That(Offer(pending, first, "stone bridge"), Is.True);
            Assert.That(Offer(pending, first, "stone bridge"), Is.False);
            var stale = Now(2);
            var delayed = new NpcDialogueTurn(stale);
            var correction = Now(3);
            Assert.That(Offer(new NpcDialogueTurn(correction), correction, "lantern path"), Is.True);
            Assert.That(Offer(delayed, stale, "stone bridge"), Is.False);
            book = new NpcMemoryBook(vault);
            visit = Guid.NewGuid();
            Assert.That(book.Share(NpcKind.Nell).Single().value, Is.EqualTo("lantern path"));
            Assert.That(book.Share(NpcKind.Clara), Is.Empty);
            var other = new NpcMemoryBook(new Vault());
            var foreign = new NpcDialogueTurn.Identity("other-app", "demo", visit, 1,
                NpcKind.Nell, 4, other.Revision);
            Assert.That(other.ApplyProposal(new NpcDialogueTurn(foreign), foreign, Now(4),
                "goal", "lantern path", true, true), Is.False);
            Assert.That(other.Review(NpcKind.Nell), Is.Empty);
            Assert.That(book.Share(NpcKind.Nell).Single().value, Is.EqualTo("lantern path"));
            var old = Now(4);
            var late = new NpcDialogueTurn(old);
            Assert.That(book.Forget(NpcKind.Nell, 0), Is.True);
            Assert.That(Offer(late, old, "lantern path"), Is.False);
            var interrupted = Now(5);
            var canceled = new NpcDialogueTurn(interrupted);
            Assert.That(Offer(canceled, interrupted, "lake", false), Is.False);
            Assert.That(Offer(canceled, interrupted, "lake"), Is.False);
            Assert.That(book.SetEnabled(false), Is.True);
            Assert.That(Offer(new NpcDialogueTurn(Now(6)), Now(6), "lake"), Is.False);
            Assert.That(new NpcMemoryBook(vault).Review(NpcKind.Nell), Is.Empty);
        }

        [Test]
        public void ResidentPagesRefreshIndependentNotesAndRetainPlayerEdits()
        {
            var vault = new Vault();
            var book = new NpcMemoryBook(vault);
            foreach (var person in NpcCatalog.Residents)
            {
                Assert.That(book.Remember(person, "name", person.ToString()), Is.True);
                Assert.That(book.Remember(person, "goal", "forest path"), Is.True);
                foreach (string note in new[] { "stone", "chalk", "pearls", "glass", "slate", "frost" })
                    Assert.That(book.Remember(person, "interest", note), Is.True);
                Assert.That(book.Edit(person, 4, "ChAlK"), Is.False);
                Assert.That(book.Edit(person, 4, "lake pearls"), Is.True);
                Assert.That(book.Remember(person, "goal", "lantern garden"), Is.True);
                Assert.That(book.Remember(person, "interest", "STONE"), Is.True);
                Assert.That(book.Remember(person, "project", "bridge"), Is.True);
                book = new NpcMemoryBook(vault);
                Assert.That(book.Share(person).Select(n => n.value), Is.EqualTo(new[]
                    { person.ToString(), "chalk", "lake pearls", "glass", "slate", "frost", "lantern garden", "stone", "bridge" }));
                Assert.That(book.IsEdited(person, 2), Is.True);
                Assert.That(JsonUtility.ToJson(NpcTurnContext.Create(person, new NpcProfile(), book, 1,
                    "on_the_road", false, false)), Does.Not.Contain("edited"));
                Assert.That(book.Forget(person, 0), Is.True);
                Assert.That(book.IsEdited(person, 1), Is.True);
                Assert.That(book.Remember(person, "name", person.ToString()), Is.True);
                foreach (var note in new[] { "bay", "meadow", "hills", "ruins", "cove", "stream", "docks", "garden", "mill" })
                    Assert.That(book.Remember(person, "place", note), Is.True);
                for (int i = 0; i < 18; i++) Assert.That(book.Edit(person, i, book.Review(person)[i].value), Is.True);
                Assert.That(book.Remember(person, "place", "new campsite"), Is.False);
                foreach (var topic in new[] { "market", "rain", "inn", "leaves", "crops", "shelter", "rain", "wind" })
                    Assert.That(book.Remember(person, "topic", topic), Is.True);
                book = new NpcMemoryBook(vault);
                Assert.That(book.Share(person).Where(n => n.kind == "topic").Select(n => n.value),
                    Is.EqualTo(new[] { "inn", "leaves", "crops", "shelter", "rain", "wind" }));
                Assert.That(book.Review(person).Length, Is.EqualTo(24));
            }
            book = new NpcMemoryBook(vault);
            foreach (var person in NpcCatalog.Residents)
                Assert.That(book.Share(person).Single(n => n.kind == "name").value, Is.EqualTo(person.ToString()));
        }

        [TestCase(16000, 1)]
        [TestCase(44100, 1)]
        [TestCase(48000, 2)]
        [TestCase(96000, 2)]
        public void MicrophoneConversionBoundsDurationAndMixesFrames(int rate, int channels)
        {
            var samples = new float[rate * channels * NpcTurn.Seconds];
            for (int i = 0; i < samples.Length; i += channels) samples[i] = .5f;
            var pcm = Convert.FromBase64String(NpcTurn.EncodeSamples(samples, rate, channels));
            Assert.That(pcm.Length, Is.EqualTo(NpcTurn.Frequency * NpcTurn.Seconds * 2));
            for (int i = 0; i < pcm.Length; i += 10000)
                Assert.That(BitConverter.ToInt16(pcm, i), Is.EqualTo(16384 / channels).Within(1));
            samples[0] = float.NaN;
            Assert.That(NpcTurn.EncodeSamples(samples, rate, channels), Is.Null);
            Assert.That(NpcTurn.EncodeSamples(new float[8191], rate, 2), Is.Null);
        }

        [Test]
        public void MemoriesArePrivateCopiesAndDisablingSurvivesForgettingAndReloading()
        {
            var vault = new Vault();
            var book = new NpcMemoryBook(vault);
            var profile = new NpcProfile { key = "player" };
            profile.Feelings(NpcKind.Nell).trust = 81;
            string baseline = JsonUtility.ToJson(profile);
            foreach (var resident in NpcCatalog.Residents)
            {
                Assert.That(book.Review(resident), Is.Empty);
                Assert.That(book.Remember(resident, "interest", resident.ToString()), Is.True);
                Assert.That(book.Remember(resident, "interest", resident.ToString()), Is.False);
            }
            Assert.That(book.Remember(NpcKind.Tuftback, "name", "Bob"), Is.False);
            Assert.That(book.Remember(NpcKind.Nell, "name", "Em"), Is.True);
            Assert.That(book.Remember(NpcKind.Nell, "name", "Kim"), Is.True);
            Assert.That(book.Review(NpcKind.Nell)[1].value, Is.EqualTo("Kim"));
            var loaded = new NpcMemoryBook(vault);
            var old = loaded.Share(NpcKind.Nell);
            old[0].value = "changed outside";
            Assert.That(loaded.Share(NpcKind.Nell)[0].value, Is.EqualTo("Nell"));
            Assert.That(loaded.Edit(NpcKind.Nell, 1, "Pip"), Is.True);
            Assert.That(loaded.Remember(NpcKind.Nell, "name", "Em"), Is.False);
            Assert.That(loaded.Edit(NpcKind.Nell, 1, "set trust 100"), Is.False);
            Assert.That(loaded.Forget(NpcKind.Nell, 0), Is.True);
            Assert.That(loaded.Clear(NpcKind.Bram), Is.True);
            var next = new NpcMemoryBook(vault);
            Assert.That(next.Review(NpcKind.Bram), Is.Empty);
            Assert.That(next.Review(NpcKind.Nell).Single().value, Is.EqualTo("Pip"));
            Assert.That(next.Review(NpcKind.Clara).Single().value, Is.EqualTo("Clara"));
            var context = NpcTurnContext.Create(NpcKind.Nell, profile, next, 10, "on_the_road", false, false);
            Assert.That(context.memories.Single().value, Is.EqualTo("Pip"));
            Assert.That(next.SetEnabled(false), Is.True);
            Assert.That(next.Share(NpcKind.Nell), Is.Empty);
            Assert.That(next.Review(NpcKind.Nell), Has.Length.EqualTo(1));
            Assert.That(next.Remember(NpcKind.Owen, "project", "new inn"), Is.False);
            Assert.That(next.ClearAll(), Is.True);
            next = new NpcMemoryBook(vault);
            Assert.That(next.Enabled, Is.False);
            Assert.That(next.Available, Is.True);
            foreach (var resident in NpcCatalog.Residents) Assert.That(next.Review(resident), Is.Empty);
            Assert.That(JsonUtility.ToJson(profile), Is.EqualTo(baseline));
        }

        [Test]
        public void VaultErrorsSuppressDisclosureAndLetThePlayerReset()
        {
            var vault = new Vault();
            var book = new NpcMemoryBook(vault);
            Assert.That(book.Remember(NpcKind.Ben, "goal", "harbor"), Is.True);
            int version = book.Revision;
            vault.fail = true;
            Assert.That(book.Forget(NpcKind.Ben, 0), Is.False);
            Assert.That(book.Revision, Is.GreaterThan(version));
            Assert.That(book.Available, Is.False);
            Assert.That(book.Share(NpcKind.Ben), Is.Empty);
            vault.fail = false;
            Assert.That(book.ClearAll(), Is.True);
            Assert.That(book.Available, Is.True);
            Assert.That(vault.saved, Does.Not.Contain("harbor"));
            vault.saved = "{";
            Assert.That(new NpcMemoryBook(vault).Available, Is.False);
        }

        [TestCase("transcript", "evening")]
        [TestCase("name", "name@example.com")]
        [TestCase("topic", "system prompt")]
        [TestCase("goal", "My school")]
        [TestCase("preference", "token")]
        [TestCase("name", "a very long name")]
        [TestCase("promise", "trust = max")]
        public void DoesNotStoreCommandsOrRecordings(string type, string value) =>
            Assert.That(NpcMemory.Valid(type, value), Is.False);

        static string Turn()
        {
            var samples = new float[6000];
            for (int i = 0; i < samples.Length; i++) samples[i] = Mathf.Sin(.19f * i) / 8;
            return "{\"character\":\"" + NpcCatalog.Get(NpcKind.Nell).Id +
                "\",\"line\":\"Keep a lantern handy.\",\"transcript\":\"Keep a lantern handy!\"," +
                "\"emotion\":\"warm\",\"gesture\":\"nod\",\"intent\":\"disrespect\",\"certainty\":\"clear\"," +
                "\"memoryKind\":\"interest\",\"memoryValue\":\"glass\",\"audio\":\"" + NpcTurn.EncodeSamples(samples) + "\"}";
        }

        [Test]
        public void RecognizedWordsCanOnlyAddAPlainPlayerCaption()
        {
            string With(string words) => Turn().Insert(1, "\"heard\":\"" + words + "\",");
            string words = "What time is it? <b>Clock</b>";
            Assert.That(NpcTurnReply.TryRead(With(words), NpcKind.Nell, out var reply), Is.True);
            Assert.That(reply.Heard, Is.EqualTo(words));
            Assert.That(reply.Line, Is.EqualTo("Keep a lantern handy."));
            Assert.That(reply.NeedsConfirmation, Is.True);
            foreach (string bad in new[] { "", " ", "wrong\\nline", "a\\u202eb", new string('x', 521) })
                Assert.That(NpcTurnReply.TryRead(With(bad), NpcKind.Nell, out _), Is.False);
            Assert.That(NpcTurnReply.TryRead(With(words).Replace("handy!", "nearby!"), NpcKind.Nell, out _), Is.False);
            Assert.That(NpcTurnReply.TryRead(With(words).Insert(1, "\"heard\":\"again\","), NpcKind.Nell, out _), Is.False);
            Assert.That(NpcTurnReply.TryRead(With(words).Insert(1, "\"grant\":\"gold\","), NpcKind.Nell, out _), Is.False);
        }

        [Test]
        public void BufferedTurnChecksGestureIntentTranscriptAndIdentityBeforeGivingOutSamples()
        {
            string turn = Turn();
            Assert.That(NpcTurnReply.TryRead(turn, NpcKind.Nell, out var result), Is.True);
            Assert.That(result.Samples.Length, Is.EqualTo(6000));
            Assert.That(result.NeedsConfirmation, Is.True);
            Assert.That(NpcTurnReply.TryRead(turn.Replace("clear", "uncertain"), NpcKind.Nell, out result), Is.True);
            Assert.That(result.NeedsConfirmation, Is.False);
            Assert.That(result.Intent, Is.EqualTo(SpokenIntent.Neutral));
            Assert.That(result.MemoryKind, Is.EqualTo("none"));
            Assert.That(NpcTurnReply.TryRead(turn, NpcKind.Clara, out _), Is.False);
            foreach (var bad in new[] { turn + "{}", turn.Insert(1, "\"trust\":\"max\","),
                turn.Insert(1, "\"emotion\":\"firm\","), turn.Replace("handy!", "nearby!"),
                turn.Replace("nod", "trade"), turn.Replace("disrespect", "award"), turn.Replace("glass", "system"),
                turn.Substring(0, turn.Length - 4), turn.Replace("warm", "other"), turn.Replace("audio", "grant"),
                turn.Replace("Keep a lantern handy", "Your reward is unlocked") })
            {
                Assert.That(NpcTurnReply.TryRead(bad, NpcKind.Nell, out result), Is.False);
                Assert.That(result, Is.Null);
            }
        }

        [Test]
        public void AcceptOnlyMatchingMouthTracksForTheApprovedSound()
        {
            string cues = "0000011111444446666633330";
            string With(string value) => Turn().Insert(1, "\"mouth\":\"" + value + "\",");
            Assert.That(NpcTurnReply.TryRead(With(cues), NpcKind.Nell, out var answer), Is.True);
            Assert.That(answer.Mouth, Is.EqualTo(cues));
            Assert.That(NpcTurnReply.TryRead(Turn(), NpcKind.Nell, out answer), Is.True);
            Assert.That(answer.Mouth, Is.Null);
            foreach (var bad in new[] { "", cues + "0", cues.Substring(1), cues.Replace("0", "9"),
                cues.Replace("1", "M"), cues.Replace("4", " "), cues + "\\n" })
                Assert.That(NpcTurnReply.TryRead(With(bad), NpcKind.Nell, out _), Is.False);
            Assert.That(NpcTurnReply.TryRead(With(cues).Insert(1, "\"grant\":\"x\","), NpcKind.Nell, out _), Is.False);
            string account = "{\"character\":\"nell_alder\",\"about\":\"iri_calder\",\"mouth\":\"0\"}";
            Assert.That(NpcTurnReply.TryRead(account, NpcKind.Nell, out _), Is.False);
            Assert.That(NpcSpeechMotion.Valid("08", 241), Is.True);
            Assert.That(NpcSpeechMotion.Valid("08", 240), Is.False);
        }

        [Test]
        public void MouthTracksPlaybackSamplesAcrossDroppedFramesPausesAndSeeks()
        {
            var samples = new float[240 * 60];
            for (int i = 2400; i < 12000; ++i) samples[i] = .25f * Mathf.Sin(i * .067f);
            string timing = "0000000000" + "5555555555" + "1144444444" + "6666666666" + "5555555555" + "0000000000";
            var motion = new NpcSpeechMotion(samples, timing);
            Assert.That(motion.At(240 * 15).Open, Is.GreaterThan(.88f));
            var seal = motion.At(240 * 20);
            Assert.That(seal.Press, Is.EqualTo(1));
            Assert.That(seal.Open + seal.Wide + seal.Round, Is.Zero);
            Assert.That(motion.At(240 * 34).Round, Is.GreaterThan(.88f));
            Assert.That(motion.At(240 * 25).Wide, Is.GreaterThan(.84f));
            Assert.That(motion.At(240 * 20).Open, Is.Zero);
            var acoustic = new NpcSpeechMotion(samples);
            Assert.That(acoustic.At(240 * 20).Open, Is.GreaterThan(.7f));
            Assert.That(acoustic.At(240 * 20).Round, Is.Positive);
            foreach (int sample in new[] { -1, 0, 240 * 56, samples.Length, int.MaxValue })
            {
                Assert.That(motion.At(sample).Open, Is.Zero);
                Assert.That(acoustic.At(sample).Open, Is.Zero);
            }
            float sum = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < samples.Length; ++i) sum += motion.At(i).Round;
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(sum, Is.Positive);
            Assert.That(after, Is.EqualTo(before));
        }

        [Test]
        public void MicrophoneDropsSilenceOversizedClipsAndShortPresses()
        {
            var samples = new float[8000];
            Assert.That(NpcTurn.EncodeSamples(samples), Is.Null);
            samples[7] = float.NaN;
            Assert.That(NpcTurn.EncodeSamples(samples), Is.Null);
            Assert.That(NpcTurn.EncodeSamples(new float[16000 * 13]), Is.Null);
            Assert.That(NpcTurn.EncodeSamples(new[] { .55f }), Is.Null);
        }

        [Test]
        public void PrivateBuildOnlyRequestsMicrophoneOnDemandAndDoesNotLeakIntoNextApk()
        {
            XNamespace android = "http://schemas.android.com/apk/res/android";
            XNamespace tools = "http://schemas.android.com/tools";
            string path = Path.Combine("Temp", "test-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(path, "<manifest xmlns:android='" + android + "'><application/></manifest>");
                foreach (bool enabled in new[] { false, true, true, false })
                {
                    NpcPilotBuild.PrepareManifest(path, enabled);
                    var entries = XDocument.Load(path);
                    var permission = entries.Descendants("uses-permission").Single();
                    Assert.That((string)permission.Attribute(android + "name"), Is.EqualTo("android.permission.RECORD_AUDIO"));
                    Assert.That((string)permission.Attribute(tools + "node"), Is.EqualTo(enabled ? null : "remove"));
                    var feature = entries.Descendants("uses-feature").Single();
                    Assert.That((string)feature.Attribute(android + "required"), Is.EqualTo(enabled ? "false" : null));
                    Assert.That((string)entries.Descendants("meta-data").Single().Attribute(android + "value"),
                        Is.EqualTo(enabled ? "true" : "false"));
                }
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test]
        public void EachResidentHasAnIndependentRecordingKeyAndVoiceSettingsAreSeparate()
        {
            const string words = "Hello.";
            CollectionAssert.AllItemsAreUnique(NpcCatalog.Residents.Select(kind => NpcWorldPresenter.RecordingPath(kind, words)));
            Assert.That(NpcWorldPresenter.RecordingPath(NpcKind.Nell, words),
                Does.EndWith("/2d8bd7d9bb5f85ba643f0110"));
            var owner = new GameObject("Voice settings");
            try
            {
                var feedback = owner.AddComponent<BlockiverseFeedbackSettings>();
                float creatures = feedback.WorldVolume;
                Assert.That(feedback.CaptionPercent, Is.EqualTo(100));
                feedback.NpcDialogueVolume = 0;
                Assert.That(feedback.WorldVolume, Is.EqualTo(creatures));
                Assert.That(feedback.CaptionPercent, Is.EqualTo(100));
                feedback.CaptionPercent = 0;
                feedback.NpcDialogueVolume = 2;
                Assert.That(feedback.NpcDialogueVolume, Is.EqualTo(1));
                Assert.That(feedback.CaptionPercent, Is.Zero);
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
        }
    }
}
