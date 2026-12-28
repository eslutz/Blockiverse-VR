using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class NpcAmbientCallTests
    {
        [Test]
        public void EveryActorHasRecordedChoicesAndEveryTakeHasAPlayableClock()
        {
            var bank = new NpcAmbientCalls();
            var keys = new HashSet<string>();
            var voices = new HashSet<(int, float)>();
            int humans = 0, animals = 0;
            for (int k = 0; k < NpcCatalog.SpeciesCount; k++)
            {
                var kind = (NpcKind)k;
                if (kind.Hostile())
                {
                    Assert.That(bank.Get(kind, 0, AmbientGesture.Call, 0), Is.Null);
                    continue;
                }
                if (kind.Animal())
                {
                    animals++;
                    Check(NpcAmbientCalls.AnimalGesture(kind));
                    if (kind.Motion() == NpcMotion.Walk) Check(AmbientGesture.Breathe);
                }
                else
                {
                    humans++;
                    voices.Add((NpcAmbientCalls.VoiceProfile(kind, 0), NpcSoundscape.Pitch(kind, 0)));
                    for (var g = AmbientGesture.Ponder; g <= AmbientGesture.Grunt; g++) Check(g);
                }

                void Check(AmbientGesture gesture)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var call = bank.Get(kind, 0, gesture, i);
                        Assert.That(call, Is.Not.Null, $"{kind} {gesture} {i}");
                        if (!keys.Add(call.key)) continue;
                        var clip = Resources.Load<AudioClip>(call.Path);
                        Assert.That(clip, Is.Not.Null, call.key);
                        Assert.That(clip.channels, Is.EqualTo(1));
                        Assert.That(clip.frequency, Is.EqualTo(24000));
                        Assert.That(clip.samples, Is.EqualTo(call.samples), call.key);
                        Assert.That(call.Strength(-1), Is.Zero);
                        Assert.That(call.Strength(call.samples), Is.Zero);
                        Assert.That(call.Strength(call.samples - 1), Is.InRange(0f, 1f));
                        Assert.That(call.envelope, Does.Contain("Z"));
                    }
                }
            }
            Assert.That(animals, Is.EqualTo(21));
            Assert.That(humans, Is.EqualTo(20));
            Assert.That(voices.Count, Is.EqualTo(humans));
            Assert.That(keys.Count, Is.EqualTo(264));
            Assert.That(keys.Count, Is.EqualTo(bank.Count));
        }

        [Test]
        public void ConversationThreatsAndSleepPreemptGreetingsAndTakesDoNotRepeat()
        {
            for (int choice = 0; choice < 16; choice++)
            {
                Assert.That(NpcAmbientCalls.Select(NpcKind.Tess, NpcAction.Talk, true, choice), Is.EqualTo(AmbientGesture.None));
                Assert.That(NpcAmbientCalls.Select(NpcKind.Mason, NpcAction.Warn, true, choice), Is.EqualTo(AmbientGesture.None));
                Assert.That(NpcAmbientCalls.Select(NpcKind.Chimehorn, NpcAction.Warn, false, choice), Is.EqualTo(AmbientGesture.None));
                Assert.That(NpcAmbientCalls.Select(NpcKind.Nell, NpcAction.Sleep, true, choice), Is.EqualTo(AmbientGesture.Snore));
                Assert.That(NpcAmbientCalls.Select(NpcKind.Tuftback, NpcAction.Rest, true, choice), Is.EqualTo(AmbientGesture.Breathe));
                Assert.That(NpcAmbientCalls.Select(NpcKind.Baker, NpcAction.Idle, true, choice), Is.EqualTo(AmbientGesture.Greet));
                for (int i = 0; i < 3; i++)
                    Assert.That(NpcSoundscape.DifferentTake(i, choice), Is.Not.EqualTo(i).And.InRange(0, 2));
            }
            Assert.That(NpcSoundscape.AmbientLimit, Is.EqualTo(2));
            Assert.That(NpcSoundscape.Pitch(NpcKind.Kate, 0), Is.EqualTo(NpcSoundscape.Pitch(NpcKind.Kate, 3)));
        }

        [TestCase(NpcKind.Nell, AmbientGesture.Greet)]
        [TestCase(NpcKind.Archivist, AmbientGesture.Cough)]
        [TestCase(NpcKind.Tuftback, AmbientGesture.Call)]
        [TestCase(NpcKind.Ribbonfin, AmbientGesture.Swim)]
        [TestCase(NpcKind.QuartzwingMoth, AmbientGesture.Wing)]
        public void PerformanceFollowsRecordedPeakAndRestoresRegularPose(NpcKind kind, AmbientGesture gesture)
        {
            var rig = new NpcRig(null);
            try
            {
                var call = new NpcAmbientCalls().Get(kind, 0, gesture, 0);
                int peak = 480 * call.envelope.IndexOf('Z');
                Assert.That(peak, Is.Positive, call.key);
                rig.SetModel(new NpcRigArt(kind, 0, 0));
                void Pose() => rig.Pose(kind, NpcAction.Idle, 1.4f, 1, false);
                Pose();
                var bones = rig.Skin.bones;
                var rotations = System.Array.ConvertAll(bones, b => b.localRotation);
                rig.PerformCall(kind, gesture, call, peak);
                bool changed = false;
                for (int i = 0; i < bones.Length; i++)
                    changed |= Quaternion.Angle(rotations[i], bones[i].localRotation) > .5f;
                Assert.That(changed, Is.True);
                Pose();
                for (int i = 0; i < bones.Length; i++)
                    Assert.That(bones[i].localRotation, Is.EqualTo(rotations[i]), bones[i].name);
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }
    }
}
