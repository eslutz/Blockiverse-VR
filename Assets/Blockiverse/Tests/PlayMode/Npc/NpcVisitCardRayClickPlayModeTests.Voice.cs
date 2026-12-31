#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Networking;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Tests.PlayMode
{
    public sealed partial class NpcVisitCardRayClickPlayModeTests
    {
        [UnityTest, Timeout(300000)]
        public IEnumerator VoiceRequiresExplicitConsentAndOneUnbrokenTrackedHoldPerTurn() =>
            WithTrackedHands(false, Role.Left, true, VoiceVisit);

        IEnumerator VoiceVisit(CardVisit left, XRController other)
        {
            var right = OtherHand(left, other);
            var sync = left.Sync;
            var journal = left.Journal;
            var root = journal.Root;
            var captions = Find<StatusToastController>();
            var original = BlockiverseMetaSocialPolicy.IsEntitledAdultCallback;
            var fixture = new NpcStoryInvite
            {
                endpoint = "https://127.0.0.1:8876/v1/talk",
                certificateSha256 = new string('0', 64),
                invite = "bv_" + new string('x', 36)
            };
            int opened = 0;
            AudioClip Sample()
            {
                opened++;
                var data = new float[6400];
                for (int i = 0; i < data.Length; i++) data[i] = Mathf.Sin(.17f * i) * .2f;
                var clip = AudioClip.Create("Synthetic speech", data.Length, 1, NpcTurn.Frequency, false);
                Assert.That(clip.SetData(data, 0), Is.True);
                return clip;
            }
            Button Get(string name) => root.Q("bv-visit-actions").Query<Button>().ToList()
                .FirstOrDefault(b => b.text == name);
            IEnumerator Click(CardVisit player, string name)
            {
                yield return Until(() => Get(name) != null, () => "expected " + name + " with " +
                    root.Q<Label>("bv-visit-status").text + " " + root.Q<Label>("bv-visit-text").text);
                yield return PointAndClick(player, journal, Get(name));
            }
            bool LiveIcon() => captions.Root.Q("bv-microphone").resolvedStyle.display != DisplayStyle.None;
            IEnumerator Begin(CardVisit player)
            {
                yield return Until(() => root.Q<Button>("bv-hold-to-talk") != null, () => "a fresh Speak hold");
                yield return null;
                yield return null;
                var target = root.Q<Button>("bv-hold-to-talk");
                var point = CentreInWorld(journal, target);
                var pivot = player.Head.position + Vector3.down * .16f + player.Head.forward * .15f;
                yield return Aim(player, pivot, (point - pivot).normalized);
                Assert.That(player.Ray.TryGetCurrent3DRaycastHit(out var hit), Is.True);
                Assert.That(hit.collider, Is.SameAs(player.Card));
                PointerRendering.AssertVisible(player.Head, GameObject.Find(player.PressingHand + " pointer hit"), hit.point);
                int previous = opened;
                Press(player.Trigger);
                yield return null;
                yield return null;
                yield return null;
                Assert.That(opened, Is.EqualTo(previous + 1), "Only a fresh press starts capture.");
                Assert.That(LiveIcon(), Is.True, "Recording indicator missing");
                Assert.That(journal.AcceptsInput && left.Card.enabled && root.ClassListContains("npc-listening"), Is.True);
                Assert.That(root.Q<Label>("bv-visit-status").text, Does.StartWith("Listening"));
            }
            IEnumerator End(CardVisit player)
            {
                Release(player.Trigger);
                yield return null;
                yield return null;
                yield return null;
                Assert.That(LiveIcon(), Is.False);
            }

            try
            {
                Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
                BlockiverseMetaSocialPolicy.IsEntitledAdultCallback = () => true;
                yield return Until(() => sync.VisibleNpcs.Any(n => n.Kind == NpcKind.Nell), () => "Nell at camp");
                left.Resident = right.Resident = sync.VisibleNpcs.First(n => n.Kind == NpcKind.Nell);
                yield return Until(() => sync.CanSpeakLocally(left.Resident.Id, NpcKind.Nell), () => "verified solo player");
                yield return OpenVisit(left);
                Assert.That(left.OpenFailure, Is.Null);
                Assert.That(Get("Speak"), Is.Null, "No invitation means no voice control.");
                journal.RehearseVoiceForTests(fixture, Sample, false);
                yield return Click(right, "Speak");
                yield return Click(left, "I agree");
                Assert.That(Get("Talk"), Is.Not.Null, "Permission refusal must leave recorded questions available.");
                Assert.That(opened, Is.Zero);
                journal.RehearseVoiceForTests(fixture, Sample, true);
                yield return Click(left, "Speak");
                yield return Click(right, "I agree");
                Assert.That(Get("Mute"), Is.Not.Null);
                Assert.That(opened, Is.Zero, "Consent does not start the microphone.");
                Assert.That(LiveIcon(), Is.False);
                yield return Begin(left);
                Press(right.Trigger);
                yield return null;
                Assert.That(left.Rig.PointerHand, Is.EqualTo(left.PressingHand));
                Assert.That(right.Ray.isActiveAndEnabled, Is.False);
                Release(right.Trigger);
                yield return null;
                Assert.That(journal.SyntheticSubmissions, Is.Zero);
                Assert.That(LiveIcon(), Is.True);
                yield return End(left);
                yield return Until(() => journal.SyntheticSubmissions == 1, () => "one turn from the owning trigger");
                yield return Until(() => captions.CurrentCaption.Contains("How is the camp"), () => "player transcript");
                Assert.That(opened, Is.EqualTo(1));
                yield return Begin(right);
                yield return Aim(right, right.Head.position - .12f * Vector3.up, right.Head.right);
                yield return End(right);
                Assert.That(journal.SyntheticSubmissions, Is.EqualTo(1), "Moving off the control cancels.");
                yield return Begin(right);
                Release(right.Device.isTracked);
                InputState.Change(right.Device.trackingState, 0);
                yield return null;
                yield return End(right);
                Assert.That(journal.SyntheticSubmissions, Is.EqualTo(1), "Tracking loss cannot send.");
                Press(right.Device.isTracked);
                InputState.Change(right.Device.trackingState, 3);
                yield return null;
                yield return Begin(left);
                yield return Until(() => !LiveIcon(), () => "recording to stop after 12 seconds");
                Assert.That(Get("Release"), Is.Not.Null, () => "The recording was cancelled: " + root.Q<Label>("bv-visit-status")?.text);
                Assert.That(journal.SyntheticSubmissions, Is.EqualTo(1));
                yield return End(left);
                yield return Until(() => journal.SyntheticSubmissions == 2, () => "capped turn after release");
                yield return Begin(right);
                yield return Aim(right, right.Head.position - .12f * Vector3.up, right.Head.right);
                yield return End(right);
                yield return Click(left, "Mute");
                Assert.That(Get("Unmute"), Is.Not.Null);
                Assert.That(journal.SyntheticSubmissions, Is.EqualTo(2));
                yield return Click(left, "Unmute");
                yield return Click(right, "I agree");
                yield return Begin(right);
                sync.GetComponent<SurvivalVitalsRuntime>().Vitals.ApplyDamage(1);
                yield return Until(() => !journal.IsVisible, () => "damage to close the card");
                yield return End(right);
                Assert.That(journal.SyntheticSubmissions, Is.EqualTo(2));
                yield return OpenVisit(left);
                yield return Click(left, "Speak");
                yield return Click(right, "I agree");
                yield return Begin(left);
                BlockiverseMetaSocialPolicy.IsEntitledAdultCallback = () => false;
                yield return End(left);
                Assert.That(Get("Speak"), Is.Null);
                Assert.That(journal.SyntheticSubmissions, Is.EqualTo(2));
            }
            finally
            {
                BlockiverseMetaSocialPolicy.IsEntitledAdultCallback = original;
                left.Menu.ClosePeopleScreen();
            }
        }
    }
}
#endif
