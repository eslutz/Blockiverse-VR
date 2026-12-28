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
            int humans = 0, animals = 0;
            for (int k = 0; k < NpcCatalog.SpeciesCount; k++)
            {
                var kind = (NpcKind)k;
                Assert.That(NpcAmbientCalls.Enabled(kind), Is.EqualTo(kind.Animal() && !kind.Hostile()));
                if (kind.Hostile())
                {
                    Assert.That(bank.Get(kind, 0, AmbientGesture.Call, 0), Is.Null);
                    continue;
                }
                if (kind.Animal())
                {
                    animals++;
                    Check(NpcAmbientCalls.AnimalGesture(kind));
                    if (kind.Motion() == NpcMotion.Walk && kind != NpcKind.GloamSnail) Check(AmbientGesture.Breathe);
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
                    int takes = kind.Animal() ? 5 : 3;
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
            Assert.That(humans, Is.EqualTo(20));
            Assert.That(voices.Count, Is.EqualTo(humans));
            Assert.That(keys.Count, Is.EqualTo(24 * 5 + 6 * 11 * 3));
            Assert.That(keys.Count, Is.EqualTo(bank.Count));
        }

        [Test]
        public void AllFiveAnimalTakesPlayBeforeRefillAndTheLastTwoStayOutOfRotation()
        {
            var rng = new System.Random(6401);
            var deck = new NpcAmbientCalls.TakeDeck();
            int last = -1, older = -1;
            var starts = new HashSet<int>();
            for (int cycle = 0; cycle < 200; cycle++)
            {
                var seen = new HashSet<int>();
                for (int i = 0; i < 5; i++)
                {
                    int take = deck.Draw(rng.Next(60));
                    if (i == 0) starts.Add(take);
                    Assert.That(take, Is.InRange(0, 4));
                    Assert.That(seen.Add(take), Is.True);
                    Assert.That(take, Is.Not.EqualTo(last).And.Not.EqualTo(older));
                    older = last;
                    last = take;
                }
            }
            Assert.That(starts.Count, Is.EqualTo(5));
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
                Assert.That(NpcAmbientCalls.Select(NpcKind.Tuftback, NpcAction.Rest, true, choice), Is.EqualTo(AmbientGesture.Breathe));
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
                if (kind == NpcKind.Snowkite) Assert.That(glides, Is.Positive);
                rig.Pose(kind, NpcAction.Rest, 1, 1, false);
                Assert.That(rig.MotionSound, Is.EqualTo(AmbientGesture.None));
                Assert.That(rig.StrokeStarted, Is.False);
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
