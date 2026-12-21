#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Collections;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    // The optional exchange uses the same tracked rays and UI Toolkit dispatch as the game.
    public sealed partial class NpcVisitCardRayClickPlayModeTests
    {

        static AudioClip FixtureAudio(byte[] samples)
        {
            var data = new float[samples.Length / 2];
            for (int i = 0; i < data.Length; ++i)
                data[i] = BitConverter.ToInt16(samples, i * 2) / 32767f;
            var clip = AudioClip.Create("Synthetic fixture", data.Length, 1, 16000, false);
            Assert.That(clip.SetData(data, 0), Is.True);
            return clip;
        }

        static IEnumerator Until(Func<bool> passed, float seconds, string failure)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (!passed() && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(passed(), Is.True, failure);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator BlockiverseVoicePilotTestsJournalPlaysAnApprovedSyntheticTurn() =>
            WithTrackedHands(false, BlockiverseControllerRole.Right, true, ProbeVisit);

        IEnumerator ProbeVisit(CardVisit player, UnityEngine.InputSystem.XR.XRController second)
        {
            string folder = Environment.GetEnvironmentVariable("BLOCKIVERSE_SYNTHETIC_PROBE");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("Requires an explicitly started synthetic probe.");
            Assert.That(BlockiversePlayerStorage.Root != Application.persistentDataPath, Is.True);
            string mode = File.ReadAllText(Path.Combine(folder, "case.txt")).Trim();
            Assert.That(mode is "rehearsal" or "live-nell" or "spent" or "untrusted" or "cast", Is.True);
            bool live = mode == "live-nell";
            var invitation = JsonUtility.FromJson<NpcStoryInvite>(File.ReadAllText(Path.Combine(folder, "probe.json")));
            Assert.That(invitation.Valid && new Uri(invitation.endpoint).Host == "127.0.0.1" &&
                new Uri(invitation.endpoint).Port != 8746, Is.True);
            var samples = File.ReadAllBytes(Path.Combine(folder, "question.pcm"));
            using var sha = SHA256.Create();
            string digest = BitConverter.ToString(sha.ComputeHash(samples)).Replace("-", "").ToLowerInvariant();
            Assert.That(digest == File.ReadAllText(Path.Combine(folder, "fixture.sha256")).Trim(), Is.True);
            int captures = 0;
            var originalPolicy = BlockiverseMetaSocialPolicy.IsEntitledAdultCallback;
            var menu = Find<BlockiverseMenuController>();
            var world = Find<CreativeWorldManager>();
            var sync = Find<MultiplayerSurvivalSync>();
            var rig = Find<BlockiverseInputRig>();
            var origin = rig.GetComponent<XROrigin>();
            var journal = Find<NpcJournalController>();
            Assert.That(journal, Is.Not.Null);
            try
            {
                double deadline = Time.realtimeSinceStartupAsDouble + 8;
                while ((!sync.VisibleNpcs.Any(n => n.Kind == NpcKind.Nell) || Find<NpcWorldPresenter>().VisibleCount == 0) &&
                       Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                var nell = sync.VisibleNpcs.FirstOrDefault(n => n.Kind == NpcKind.Nell);
                Assert.That(nell.Id, Is.Positive, "The host should publish a nearby wickkeeper.");
                Assert.That(Find<NpcWorldPresenter>().VisibleCount, Is.Positive);
                // The synthetic platform result is scoped to this test and restored in finally.
                BlockiverseMetaSocialPolicy.IsEntitledAdultCallback = () => false;
                Assert.That(sync.CanSpeakLocally(nell.Id, NpcKind.Nell), Is.False);
                BlockiverseMetaSocialPolicy.IsEntitledAdultCallback = () => true;
                Assert.That(sync.AdultSoloAvailable, Is.True);
                journal.SetSyntheticCaptureForTests(invitation, () => { ++captures; return FixtureAudio(samples); });
                var presenter = Find<NpcWorldPresenter>();
                var root = journal.Root;
                bool Has(string text) => root.Query<Button>().ToList().Any(b => b.text == text);
                string Body() => string.Join(" ", root.Q("bv-visit-rows").Query<Label>().ToList().Select(b => b.text));
                IEnumerator PressOption(string label)
                {
                    var action = root.Q("bv-visit-actions").Query<Button>().ToList().First(b => b.text == label);
                    yield return PointAndClick(player, journal, action);
                }
                IEnumerator Speak()
                {
                    yield return Until(() => root.Q("bv-hold-to-talk") != null, 6, "Speak did not become ready.");
                    yield return null;
                    yield return null;
                    var speak = root.Q("bv-hold-to-talk");
                    Vector3 from = player.Head.position - .15f * Vector3.up;
                    Vector3 point = CentreInWorld(journal, speak);
                    yield return Aim(player, from, (point - from).normalized);
                    Assert.That(player.Ray.TryGetCurrent3DRaycastHit(out var hit), Is.True);
                    Assert.That(hit.collider, Is.SameAs(player.Card));
                    PointerRendering.AssertVisible(player.Head, GameObject.Find("Right pointer hit"), point);
                    Press(player.Trigger);
                    yield return null;
                    yield return null;
                    Assert.That(root.ClassListContains("npc-listening"), Is.True);
                    Release(player.Trigger);
                    yield return null;
                    yield return null;
                    Assert.That(root.ClassListContains("npc-listening"), Is.False);
                }
                var book = NpcMemoryBook.Local;
                Assert.That(book.Enabled && NpcCatalog.Residents.All(r => book.Share(r).Length == 0), Is.True);
                var residents = mode == "cast" ? NpcCatalog.Residents.ToArray() : mode == "rehearsal"
                    ? new[] { NpcKind.Nell, NpcKind.Nell } : new[] { NpcKind.Nell };
                if (mode == "cast")
                    foreach (var resident in residents)
                        Assert.That(book.Remember(resident, "topic", resident.ToString()), Is.True);
                for (int visit = 0; visit < residents.Length; visit++)
                {
                    var person = residents[visit];
                    if (mode == "cast" && person != NpcKind.Nell)
                    {
                        string place = NpcWhereabouts.DailySite(person, world.WorldTimeClock.NormalizedTime);
                        Assert.That(world.Sites.TryFind(place, out var stop), Is.True, place);
                        origin.MoveCameraToWorldLocation(new Vector3(stop.X + .5f, stop.Y + 1.6f, stop.Z + .5f));
                        BlockiverseRigPlacement.NotifyRelocation(rig.transform);
                        yield return Until(() => sync.VisibleNpcs.Any(n => n.Kind == person), 8, "Visit " + person);
                    }
                    var actor = sync.VisibleNpcs.First(n => n.Kind == person);
                    if (person != NpcKind.Nell)
                    {
                        var feet = actor.Feet;
                        origin.MoveCameraToWorldLocation(new Vector3(feet.X + .5f, feet.Y + 1.6f, feet.Z + .5f));
                        BlockiverseRigPlacement.NotifyRelocation(rig.transform);
                        yield return null;
                        yield return null;
                    }
                    yield return Until(() => sync.CanSpeakLocally(actor.Id, person), 5, "Await nearby verified solo sample for " + person);
                    sync.InspectNpc(actor.Id);
                    yield return null;
                    yield return null;
                    Assert.That(journal.AcceptsInput, Is.True);
                    if (mode == "cast")
                        Assert.That(presenter.GetComponentsInChildren<AudioSource>(true).Any(a =>
                            a.clip != null && a.name == "Resident dialogue" && a.clip.name != "Private reply"),
                            Is.True, "A recorded greeting must bind the current speaker immediately at " + person);
                    yield return PressOption("Speak");
                    yield return null;
                    yield return Until(() => Has("I agree") || Body().StartsWith("The pilot PC") ||
                        Body().StartsWith("No live turns"), 9, "PC preflight was not drawn.");
                    int before = mode == "rehearsal" && visit == 1 ? 2 : visit;
                    Assert.That(captures, Is.EqualTo(before));
                    if (mode is "spent" or "untrusted")
                    {
                        Assert.That(Has("I agree"), Is.False);
                        Assert.That(Body(), Does.StartWith(mode == "spent" ? "No live turns" : "The pilot PC"));
                        Assert.That(Has("Talk offline"), Is.True);
                        yield return PressOption("Talk offline");
                        yield return null;
                        Assert.That(book.Review(NpcKind.Nell), Is.Empty);
                        yield return Until(() => root.Q<Button>("bv-offer-Talk") != null, 2, "Authored Talk missing.");
                        yield return PointAndClick(player, journal, "bv-offer-Talk");
                        Assert.That(presenter.Speech.Text, Is.Not.Null);
                        break;
                    }
                    Assert.That(Has("I agree"), Is.True, "HTTPS preflight failed.");
                    Assert.That(Body(), Does.Contain("sharing is ON"));
                    Assert.That(Body(), Does.Contain(live ? "audio to OpenAI" : "voice locally"));
                    yield return null;
                    if (visit == 0) FieldJournalPlayModeTests.CapturePanel("Pilot-consent-" + mode, journal);
                    yield return PressOption("I agree");
                    yield return null;
                    Assert.That(root.Q<VisualElement>("bv-visit").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                    Assert.That(player.Card.enabled && journal.AcceptsInput && rig.PanelOwnsInput, Is.True);
                    Assert.That(menu.Router.IsGamePaused, Is.False);
                    Assert.That(captures, Is.EqualTo(before), "Consent alone cannot open the microphone.");
                    yield return Speak();
                    Assert.That(captures, Is.EqualTo(before + 1));
                    double start = Time.realtimeSinceStartupAsDouble;
                    yield return null;
                    yield return null;
                    AudioSource Speaker() => presenter.GetComponentsInChildren<AudioSource>(true)
                        .FirstOrDefault(x => x.name == "Resident dialogue" && x.clip != null && x.clip.name == "Private reply");
                    yield return Until(() => Speaker() != null || Has("Talk offline") || !Has("Mute"), 55,
                        "No voice response or fallback.");
                    var source = Speaker();
                    Assert.That(source, Is.Not.Null, "Unable to play the live response. Review the safe stage report.");
                    Assert.That(source.spatialBlend, Is.Positive);
                    var reply = source.clip;
                    Assert.That(reply.frequency, Is.EqualTo(24000));
                    Assert.That(reply.channels, Is.EqualTo(1));
                    float[] audio = new float[reply.samples];
                    Assert.That(reply.GetData(audio, 0) && audio.Any(x => Mathf.Abs(x) > .01f), Is.True);
                    if (mode == "cast")
                    {
                        for (int i = 0; i < residents.Length; ++i)
                        {
                            var page = book.Share(residents[i]);
                            Assert.That(page[0].value, Is.EqualTo(residents[i].ToString()));
                            Assert.That(page.Length, Is.EqualTo(i <= visit ? 2 : 1), residents[i].ToString());
                        }
                    }
                    else Assert.That(NpcCatalog.Residents.Where(r => r != NpcKind.Nell).All(r => book.Share(r).Length == 0), Is.True);
                    Debug.Log($"[Pilot] {mode} {person} visit={visit + 1} length={reply.length:F2} spatial={source.spatialBlend:F2} " +
                        $"latency={Time.realtimeSinceStartupAsDouble - start:F2} notes={book.Share(person).Length}");
                    yield return null;
                    yield return null;
                    SkinnedMeshRenderer face = null;
                    if (!live)
                    {
                        // This is the speaker in the running Boot scene. Check
                        // the actual mesh while the journal has paused world time.
                        face = Find<NpcWorldPresenter>().GetComponentsInChildren<SkinnedMeshRenderer>()
                            .Single(item => item.name == NpcCatalog.Get(person).Name);
                        Assert.That(face.sharedMesh.blendShapeCount, Is.EqualTo(9));
                        var until = Time.realtimeSinceStartupAsDouble + reply.length + 2;
                        float open = 0, shape = 0, press = 0;
                        int sample = 0;
                        while (sample < reply.samples * .78f && Time.realtimeSinceStartupAsDouble < until)
                        {
                            sample = Math.Max(sample, source.timeSamples);
                            open = Mathf.Max(open, face.GetBlendShapeWeight(4));
                            shape = Mathf.Max(shape, Mathf.Max(face.GetBlendShapeWeight(5), face.GetBlendShapeWeight(6)));
                            press = Mathf.Max(press, face.GetBlendShapeWeight(7));
                            yield return null;
                        }
                        Debug.Log($"[PilotMouth] {person} sample={sample}/{reply.samples} open={open:F0} " +
                            $"roundedOrWide={shape:F0} pressed={press:F0}");
                        Assert.That(sample, Is.GreaterThan(reply.samples / 2));
                        Assert.That(open, Is.GreaterThan(14));
                        Assert.That(shape, Is.GreaterThan(20));
                        Assert.That(book.Share(person).Length, Is.EqualTo(mode == "cast" ? 2 : 1));
                        Assert.That(book.Share(person).Last().value, Is.EqualTo("gardening").IgnoreCase);
                        FieldJournalPlayModeTests.CapturePanel("Pilot-reply-" + mode + "-" + visit, journal);
                        Assert.That(captures, Is.EqualTo(before + 1), "Mic restarted while a reply was playing.");
                        if (mode == "rehearsal" && visit == 0)
                        {
                            yield return Until(() => root.Q("bv-hold-to-talk") != null, reply.length + 3,
                                "The second turn did not become ready.");
                            Assert.That(captures, Is.EqualTo(1), "The microphone must wait for a new hold.");
                            yield return Speak();
                            Assert.That(captures, Is.EqualTo(2));
                            yield return Until(() => Speaker() != null && Speaker().clip != reply, 55,
                                "No second reply in the same session.");
                            Assert.That(menu.Router.IsGamePaused, Is.False);
                            Assert.That(root.Q<Button>("bv-hold-to-talk"), Is.Null);
                            Assert.That(book.Share(person).Length, Is.EqualTo(1));
                        }
                    }
                    BlockiverseMetaSocialPolicy.IsEntitledAdultCallback = () => false;
                    yield return null;
                    yield return null;
                    Assert.That(Speaker(), Is.Null);
                    if (face != null)
                        for (int i = 4; i < 9; ++i)
                            Assert.That(face.GetBlendShapeWeight(i), Is.Zero, "Pose persisted after stop.");
                    Assert.That(root.Q<Button>("bv-hold-to-talk"), Is.Null);
                    menu.ClosePeopleScreen();
                    yield return null;
                    Assert.That(rig.PanelOwnsInput, Is.False);
                    BlockiverseMetaSocialPolicy.IsEntitledAdultCallback = () => true;
                }
            }
            finally
            {
                BlockiverseMetaSocialPolicy.IsEntitledAdultCallback = originalPolicy;
                menu.ClosePeopleScreen();
                NpcMemoryBook.Local.ClearAll();
            }
        }
    }
}
#endif
