using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Voxel;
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
            int humans = 0, animals = 0, hostiles = 0;
            for (int k = 0; k < NpcCatalog.SpeciesCount; k++)
            {
                var kind = (NpcKind)k;
                Assert.That(NpcAmbientCalls.Enabled(kind), Is.EqualTo(kind.Animal() || kind.Hostile()));
                if (kind.Hostile())
                {
                    hostiles++;
                    Check(AmbientGesture.Call);
                    Assert.That(bank.Get(kind, 0, AmbientGesture.Huff, 0), Is.Null);
                    continue;
                }
                if (kind.Animal())
                {
                    animals++;
                    Check(NpcAmbientCalls.AnimalGesture(kind));
                    if (kind == NpcKind.SiltbackTerrapin) Check(AmbientGesture.Huff);
                    if (NpcAmbientCalls.HasFlap(kind)) Check(AmbientGesture.Flap);
                }
                else
                {
                    humans++;
                    voices.Add((NpcAmbientCalls.VoiceProfile(kind, 0), NpcSoundscape.Pitch(kind, 0)));
                    for (var g = AmbientGesture.Ponder; g <= AmbientGesture.Grunt; g++) Check(g);
                }

                void Check(AmbientGesture gesture)
                {
                    int takes = gesture == AmbientGesture.Huff ? 3 : kind == NpcKind.Frostpad ? 7 :
                        kind.Animal() || kind.Hostile() ? 5 : 3;
                    Assert.That(bank.Get(kind, 0, gesture, takes), Is.Null);
                    for (int i = 0; i < takes; i++)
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
            Assert.That(hostiles, Is.EqualTo(12));
            Assert.That(humans, Is.EqualTo(20));
            Assert.That(voices.Count, Is.EqualTo(humans));
            Assert.That(keys.Count, Is.EqualTo(115 + 12 * 5 + 6 * 11 * 3));
            Assert.That(keys.Count, Is.EqualTo(bank.Count));
        }

        [TestCase(3)]
        [TestCase(5)]
        [TestCase(7)]
        public void EachAnimalSetPlaysBeforeRefillAndAvoidsImmediateRepeats(int size)
        {
            var rng = new System.Random(6401);
            var deck = new NpcAmbientCalls.TakeDeck();
            int last = -1, older = -1;
            var starts = new HashSet<int>();
            for (int cycle = 0; cycle < 200; cycle++)
            {
                var seen = new HashSet<int>();
                for (int i = 0; i < size; i++)
                {
                    int take = deck.Draw(rng.Next(420), size);
                    if (i == 0) starts.Add(take);
                    Assert.That(take, Is.InRange(0, size - 1));
                    Assert.That(seen.Add(take), Is.True);
                    Assert.That(take, Is.Not.EqualTo(last));
                    if (size > 3) Assert.That(take, Is.Not.EqualTo(older));
                    older = last;
                    last = take;
                }
            }
            Assert.That(starts.Count, Is.EqualTo(size));
            Assert.That(NpcAmbientCalls.Enabled(NpcKind.Nell), Is.False);
            Assert.That(NpcAmbientCalls.Enabled(NpcKind.Baker), Is.False);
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
                Assert.That(NpcAmbientCalls.Select(NpcKind.Tuftback, NpcAction.Rest, true, choice), Is.EqualTo(AmbientGesture.None));
                Assert.That(NpcAmbientCalls.Select(NpcKind.Baker, NpcAction.Idle, true, choice), Is.EqualTo(AmbientGesture.Greet));
                for (int i = 0; i < 3; i++)
                    Assert.That(NpcSoundscape.DifferentTake(i, choice), Is.Not.EqualTo(i).And.InRange(0, 2));
            }
            Assert.That(NpcSoundscape.AmbientLimit, Is.EqualTo(2));
            Assert.That(NpcSoundscape.Pitch(NpcKind.Kate, 0), Is.EqualTo(NpcSoundscape.Pitch(NpcKind.Kate, 3)));
        }

        [Test]
        public void WaterSoundsFollowTravelAndTerrapinOnlyHuffsOnTheBank()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var cell = new BlockPosition(4, 3, 4);
            var next = new BlockPosition(5, 3, 4);
            var rig = new NpcRig(null);
            const NpcKind turtle = NpcKind.SiltbackTerrapin;
            try
            {
                foreach (NpcKind kind in System.Enum.GetValues(typeof(NpcKind)))
                {
                    if (!kind.Animal() || NpcAmbientCalls.AnimalGesture(kind) != AmbientGesture.Swim) continue;
                    Assert.That(NpcAmbientCalls.Select(kind, NpcAction.Idle, false, 0), Is.EqualTo(AmbientGesture.None));
                    Assert.That(NpcAmbientCalls.Select(kind, NpcAction.Walk, false, 0), Is.EqualTo(AmbientGesture.None));
                    var water = kind.Motion() is NpcMotion.Brine or NpcMotion.Ray ? BlockRegistry.Brine : BlockRegistry.Freshwater;
                    world.SetBlock(cell, water, false);
                    world.SetBlock(next, kind == NpcKind.GloamSnail ? BlockRegistry.Air : water, false);
                    rig.SetModel(new NpcRigArt(kind, 0, 0));
                    NpcView View(BlockPosition where) => new(1, kind, where, NpcAction.Walk, 0, 0, 1, 0);
                    rig.UpdateView(View(cell), 0, world);
                    rig.Animate(.01f, .01f);
                    Assert.That(rig.MotionSound, Is.EqualTo(AmbientGesture.None), "A Walk snapshot alone is silent.");
                    rig.UpdateView(View(next), .02f, world);
                    rig.Animate(.04f, .02f);
                    Assert.That(rig.MotionSound, Is.EqualTo(AmbientGesture.Swim), kind.ToString());
                    Assert.That(rig.StrokeStarted, Is.True);
                    rig.Animate(.8f, .02f);
                    Assert.That(rig.MotionSound, Is.EqualTo(AmbientGesture.None), "Travel ended before the action changed.");
                    world.SetBlock(cell, BlockRegistry.Air, false);
                    world.SetBlock(next, BlockRegistry.Air, false);
                    rig.UpdateView(View(cell), .81f, world);
                    rig.Animate(.83f, .02f);
                    Assert.That(rig.MotionSound, Is.EqualTo(AmbientGesture.None), "Dry motion never splashes.");
                }
                Assert.That(NpcAmbientCalls.Select(turtle, NpcAction.Rest, false, 0, true), Is.EqualTo(AmbientGesture.Huff));
                Assert.That(NpcAmbientCalls.Select(turtle, NpcAction.Rest, false, 0, false), Is.EqualTo(AmbientGesture.None));
                Assert.That(NpcAmbientCalls.Select(turtle, NpcAction.Retreat, false, 0, true), Is.EqualTo(AmbientGesture.None));
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }

        [TestCase(NpcKind.Reedwing, AmbientGesture.Wing)]
        [TestCase(NpcKind.QuartzwingMoth, AmbientGesture.Wing)]
        [TestCase(NpcKind.Windcrest, AmbientGesture.Flap)]
        [TestCase(NpcKind.LanternSwift, AmbientGesture.Flap)]
        [TestCase(NpcKind.Snowkite, AmbientGesture.Flap)]
        [TestCase(NpcKind.Sailbill, AmbientGesture.Flap)]
        public void WingSoundRequiresAStrokeAndKeepsBirdCalls(NpcKind kind, AmbientGesture sound)
        {
            var rig = new NpcRig(null);
            try
            {
                rig.SetModel(new NpcRigArt(kind, 0, 0));
                bool bird = sound == AmbientGesture.Flap;
                Assert.That(NpcAmbientCalls.Select(kind, NpcAction.Walk, false, 0),
                    Is.EqualTo(bird ? AmbientGesture.Call : AmbientGesture.None));
                int strokes = 0, glides = 0;
                for (int i = 0; i < 144; i++)
                {
                    rig.Pose(kind, kind == NpcKind.Sailbill ? NpcAction.Retreat : NpcAction.Walk, i / 24f, 1, true);
                    if (rig.MotionSound == AmbientGesture.None) glides++;
                    if (!rig.StrokeStarted) continue;
                    strokes++;
                    Assert.That(rig.MotionSound, Is.EqualTo(sound));
                }
                Assert.That(strokes, Is.InRange(1, 40), "Only new strokes emit sounds.");
                if (kind == NpcKind.Sailbill)
                    Assert.That(strokes, Is.InRange(13, 14), "Repeated escape beats allow a delayed sound to join on the next stroke.");
                if (kind == NpcKind.Snowkite) Assert.That(glides, Is.Positive);
                rig.Pose(kind, NpcAction.Rest, 1, 1, false);
                Assert.That(rig.MotionSound, Is.EqualTo(AmbientGesture.None));
                Assert.That(rig.StrokeStarted, Is.False);
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }

        [TestCase(NpcAction.Idle)]
        [TestCase(NpcAction.Graze)]
        public void FrostpadLiftsItsMuzzleThroughThreeHowlsAndSettlesAfterward(NpcAction action)
        {
            for (int lod = 0; lod < 3; lod++) VerifyHowls(action, lod);
        }

        static void VerifyHowls(NpcAction action, int lod)
        {
            var bank = new NpcAmbientCalls();
            var rig = new NpcRig(null);
            var lengths = new HashSet<int>();
            const NpcKind kind = NpcKind.Frostpad;
            try
            {
                rig.SetModel(new NpcRigArt(kind, 0, lod));
                var head = rig.Skin.bones[(int)NpcRigArt.Joint.Head];
                var back = rig.Skin.bones[(int)NpcRigArt.Joint.Back];
                var root = rig.Skin.bones[(int)NpcRigArt.Joint.Root];
                void Neutral() => rig.Pose(kind, action, 1.4f, 1, false);
                Neutral();
                var neutral = head.localRotation;
                var backRest = back.localRotation;
                if (action == NpcAction.Graze)
                    Assert.That(root.InverseTransformDirection(head.forward).y, Is.LessThan(-.5f));
                Assert.That(bank.Get(kind, 0, AmbientGesture.Call, 2).performance, Is.EqualTo("bark"));
                Assert.That(bank.Get(kind, 0, AmbientGesture.Call, 4).performance, Is.EqualTo("growl"));
                foreach (int take in new[] { 3, 5, 6 })
                {
                    var call = bank.Get(kind, 0, AmbientGesture.Call, take);
                    Assert.That(call.performance, Is.EqualTo("howl"));
                    lengths.Add(call.samples / 2400);
                    for (int i = 1; i < 4; i++)
                    {
                        rig.PerformCall(kind, AmbientGesture.Call, call, call.samples * i / 4);
                        Vector3 muzzle = Quaternion.Inverse(neutral) * head.localRotation * Vector3.forward;
                        Assert.That(muzzle.y, Is.GreaterThan(.7f));
                        Assert.That(root.InverseTransformDirection(head.forward).y, Is.GreaterThan(.7f),
                            "The muzzle must point skyward even when starting with a lowered chest.");
                        Neutral();
                        Assert.That(Quaternion.Angle(head.localRotation, neutral), Is.LessThan(.1f));
                        Assert.That(Quaternion.Angle(back.localRotation, backRest), Is.LessThan(.1f));
                    }
                }
                Assert.That(lengths.Count, Is.EqualTo(3));
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }

        [Test]
        public void TerrapinHuffsAreBriefClosedMouthGesturesAtEveryDetail()
        {
            var bank = new NpcAmbientCalls();
            var rig = new NpcRig(null);
            const NpcKind kind = NpcKind.SiltbackTerrapin;
            try
            {
                for (int lod = 0; lod < 3; lod++)
                {
                    rig.SetModel(new NpcRigArt(kind, 0, lod));
                    var head = rig.Skin.bones[(int)NpcRigArt.Joint.Head];
                    var jaw = rig.Skin.bones[(int)NpcRigArt.Joint.Jaw];
                    void Neutral() => rig.Pose(kind, NpcAction.Idle, 1.4f, 1, false);
                    Neutral();
                    var level = head.localRotation;
                    var closed = jaw.localRotation;
                    for (int i = 0; i < 3; i++)
                    {
                        var huff = bank.Get(kind, 0, AmbientGesture.Huff, i);
                        Assert.That(huff.samples, Is.LessThanOrEqualTo(8640));
                        int peak = huff.envelope.IndexOf('Z') * 480;
                        Assert.That(peak, Is.GreaterThanOrEqualTo(0));
                        rig.PerformCall(kind, AmbientGesture.Huff, huff, peak);
                        Assert.That(Quaternion.Angle(level, head.localRotation), Is.GreaterThan(.5f));
                        Assert.That(Quaternion.Angle(closed, jaw.localRotation), Is.LessThan(.1f));
                        Neutral();
                        Assert.That(Quaternion.Angle(level, head.localRotation), Is.LessThan(.1f));
                    }
                }
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }

        [Test]
        public void ADetailChangeCannotReplayTheActiveWingStroke()
        {
            const NpcKind kind = NpcKind.Sailbill;
            var rig = new NpcRig(null);
            try
            {
                foreach (int lod in new[] { 0, 1, 2, 1 })
                {
                    rig.SetModel(new NpcRigArt(kind, 0, lod));
                    rig.Pose(kind, NpcAction.Retreat, .01f, 1, true);
                    Assert.That(rig.StrokeStarted, Is.EqualTo(lod == 0), $"Switched to tier {lod} mid-beat.");
                    Assert.That(rig.MotionSound, Is.EqualTo(AmbientGesture.Flap));
                }
                rig.Pose(kind, NpcAction.Retreat, .30f, 1, true);
                Assert.That(rig.StrokeStarted, Is.False);
                rig.Pose(kind, NpcAction.Retreat, .46f, 1, true);
                Assert.That(rig.StrokeStarted, Is.True, "The next downstroke must still fire.");
                rig.Pose(kind, NpcAction.Walk, .52f, 1, true);
                Assert.That(rig.MotionSound, Is.EqualTo(AmbientGesture.None), "Ordinary paddling stays quiet.");
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }

        [Test]
        public void HostileTakesHaveDistinctMotionEvenWithTheSameVolumeCurve()
        {
            var bank = new NpcAmbientCalls();
            var rig = new NpcRig(null);
            try
            {
                foreach (NpcKind kind in System.Enum.GetValues(typeof(NpcKind)))
                {
                    if (!kind.Hostile()) continue;
                    rig.SetModel(new NpcRigArt(kind, 0, 0));
                    var bones = rig.Skin.bones;
                    const int frames = 24, takes = 5;
                    var samples = new Quaternion[takes, frames, bones.Length];
                    for (int i = 0; i < takes; i++)
                    {
                        var call = bank.Get(kind, 0, AmbientGesture.Call, i);
                        Assert.That(call.TakeNumber, Is.EqualTo(i + 1));
                        // Remove all recorded dynamics from the test copy. Two calls
                        // cannot pass just because one recording is louder or longer.
                        var flat = new NpcCall { TakeNumber = call.TakeNumber, samples = 48000,
                            envelope = new string('U', 101) };
                        for (int f = 0; f < frames; f++)
                        {
                            rig.Pose(kind, NpcAction.Idle, 1.5f, 1, false);
                            rig.PerformCall(kind, AmbientGesture.Call, flat, f * 2000);
                            for (int b = 0; b < bones.Length; b++) samples[i, f, b] = bones[b].localRotation;
                        }
                        for (int other = 0; other < i; other++)
                        {
                            int different = 0;
                            for (int f = 0; f < frames; f++)
                            {
                                for (int b = 1; b < bones.Length; b++)
                                    if (Quaternion.Angle(samples[i, f, b], samples[other, f, b]) > 7)
                                    {
                                        different++;
                                        break;
                                    }
                            }
                            Assert.That(different, Is.GreaterThanOrEqualTo(2), $"{kind} takes {i + 1} and {other + 1}");
                        }
                    }
                }
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }

        [TestCase(3, .48f)]
        [TestCase(4, .48f)]
        [TestCase(4, .84f)]
        [TestCase(5, .90f)]
        [TestCase(5, 1.14f)]
        public void VeilpawSnarlsOnTheStressedNotesWithoutStartingALunge(int take, float seconds)
        {
            const NpcKind kind = NpcKind.Veilpaw;
            var call = new NpcAmbientCalls().Get(kind, 0, AmbientGesture.Call, take - 1);
            var rig = new NpcRig(null);
            try
            {
                rig.SetModel(new NpcRigArt(kind, 0, 0));
                var bones = rig.Skin.bones;
                rig.Pose(kind, NpcAction.Stalk, 1.5f, 1, true);
                var basePose = System.Array.ConvertAll(bones, b => b.localRotation);
                var basePosition = System.Array.ConvertAll(bones, b => b.position);
                rig.PerformCall(kind, AmbientGesture.Call, call, Mathf.RoundToInt(seconds * 24000));
                float Change(NpcRigArt.Joint j) => Quaternion.Angle(basePose[(int)j], bones[(int)j].localRotation);
                Assert.That(Change(NpcRigArt.Joint.Jaw), Is.GreaterThan(15));
                Assert.That(Change(NpcRigArt.Joint.Head), Is.GreaterThan(14));
                Assert.That(Change(NpcRigArt.Joint.LeftEar), Is.GreaterThan(30));
                Assert.That(Change(NpcRigArt.Joint.RightEar), Is.GreaterThan(30));
                foreach (var joint in new[] { NpcRigArt.Joint.Root, NpcRigArt.Joint.LeftWrist, NpcRigArt.Joint.RightWrist,
                    NpcRigArt.Joint.LeftAnkle, NpcRigArt.Joint.RightAnkle })
                    Assert.That(bones[(int)joint].position, Is.EqualTo(basePosition[(int)joint]));
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }

        [Test]
        public void HostileCallsAnimateBeforeAnEncounterAndNeverReplaceWarnings()
        {
            var bank = new NpcAmbientCalls();
            var rig = new NpcRig(null);
            int species = 0;
            try
            {
                foreach (NpcKind kind in System.Enum.GetValues(typeof(NpcKind)))
                {
                    if (!kind.Hostile()) continue;
                    species++;
                    foreach (var action in new[] { NpcAction.Warn, NpcAction.Telegraph, NpcAction.Strike,
                        NpcAction.Recoil, NpcAction.Hesitate, NpcAction.Recover })
                        Assert.That(NpcAmbientCalls.Select(kind, action, false, 0), Is.EqualTo(AmbientGesture.None));
                    Assert.That(NpcAmbientCalls.Select(kind, NpcAction.Stalk, false, 0),
                        Is.EqualTo(AmbientGesture.Call));
                    for (int lod = 0; lod < 3; lod++)
                    {
                        rig.SetModel(new NpcRigArt(kind, 0, lod));
                        var bones = rig.Skin.bones;
                        void Idle() => rig.Pose(kind, NpcAction.Idle, 1.5f, 1, false);
                        Idle();
                        var idle = System.Array.ConvertAll(bones, b => b.localRotation);
                        for (int i = 0; i < 5; i++)
                        {
                            var call = bank.Get(kind, 0, AmbientGesture.Call, i);
                            bool moved = false;
                            for (int sample = 480; sample < call.samples; sample += 480)
                            {
                                rig.PerformCall(kind, AmbientGesture.Call, call, sample);
                                for (int b = 1; b < bones.Length; b++)
                                    moved |= Quaternion.Angle(idle[b], bones[b].localRotation) > .5f;
                                Assert.That(bones[0].localRotation, Is.EqualTo(idle[0]));
                                Idle();
                                if (moved) break;
                            }
                            Assert.That(moved, Is.True, call.key);
                            for (int b = 0; b < bones.Length; b++)
                                Assert.That(bones[b].localRotation, Is.EqualTo(idle[b]), call.key);
                        }
                    }
                }
                Assert.That(species, Is.EqualTo(12));
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }

        [TestCase(NpcKind.Nell, AmbientGesture.Greet)]
        [TestCase(NpcKind.Archivist, AmbientGesture.Cough)]
        [TestCase(NpcKind.Tuftback, AmbientGesture.Call)]
        [TestCase(NpcKind.Ribbonfin, AmbientGesture.Swim)]
        [TestCase(NpcKind.QuartzwingMoth, AmbientGesture.Wing)]
        [TestCase(NpcKind.Reedwing, AmbientGesture.Wing)]
        [TestCase(NpcKind.SiltbackTerrapin, AmbientGesture.Huff)]
        [TestCase(NpcKind.Windcrest, AmbientGesture.Flap)]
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
                if (gesture == AmbientGesture.Flap)
                {
                    var song = new NpcAmbientCalls().Get(kind, 0, AmbientGesture.Call, 1);
                    rig.PerformCall(kind, AmbientGesture.Call, song, song.samples / 2);
                }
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
