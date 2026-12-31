#if UNITY_EDITOR
using System.Collections;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class CreaturePoseTests
    {
        readonly BlockPosition cell = new(5, 2, 5);
        GameObject root;
        NpcRig rig;
        Mesh posed;
        VoxelWorld world;
        int nextId;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Creature pose check");
            rig = new NpcRig(root.transform);
            posed = new Mesh();
            world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            world.SetBlock(new BlockPosition(5, 1, 5), BlockRegistry.MeadowTurf, false);
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(posed);
            Object.Destroy(root);
        }

        Bounds Sample()
        {
            rig.Skin.BakeMesh(posed);
            posed.RecalculateBounds();
            var bounds = posed.bounds;
            bounds.center += Vector3.up * (rig.Root.position.y - cell.Y);
            return bounds;
        }

        // Check the imported, skinned vertices. The nominal height does not
        // include the animated reach of claws, tails, wing tips or a rolling shell.
        [UnityTest]
        public IEnumerator PosesClearTheirHabitatAtAllThreeDetails()
        {
            var passive = new[] { NpcAction.Walk, NpcAction.Watch, NpcAction.Rest, NpcAction.Graze, NpcAction.Cower };
            var hostile = new[] { NpcAction.Walk, NpcAction.Watch, NpcAction.Telegraph, NpcAction.Strike,
                NpcAction.Retreat, NpcAction.Cower };
            foreach (NpcKind kind in System.Enum.GetValues(typeof(NpcKind)))
            {
                if (!kind.Animal() && !kind.Hostile()) continue;
                var motion = kind.Motion();
                bool bank = motion is NpcMotion.FreshBank or NpcMotion.BrineBank or NpcMotion.Shorebird;
                bool swimmer = bank || motion is NpcMotion.Fresh or NpcMotion.Brine or NpcMotion.Ray;
                var water = motion is NpcMotion.Brine or NpcMotion.BrineBank or NpcMotion.Ray
                    ? BlockRegistry.Brine : BlockRegistry.Freshwater;
                for (int lod = 0; lod < 3; lod++)
                {
                    rig.SetModel(new NpcRigArt(kind, 0, lod));
                    world.SetBlock(cell, swimmer ? water : BlockRegistry.Air, false);
                    foreach (var action in kind.Hostile() ? hostile : passive) CheckMotion(kind, lod, action);
                    if (!bank) continue;
                    world.SetBlock(cell, BlockRegistry.Air, false);
                    foreach (var action in kind.Hostile() ? hostile : passive) CheckMotion(kind, lod, action);
                }
                yield return null;
            }
        }

        void CheckMotion(NpcKind kind, int lod, NpcAction action)
        {
            rig.UpdateView(new NpcView(++nextId, kind, cell, action, 0, 0, 1, 0), 0, world);
            float lowest = float.MaxValue, highest = float.MinValue, lift = float.MinValue;
            bool clipped = false;
            for (int i = 0; i <= 80; i++)
            {
                float time = i * .037f;
                float age = action == NpcAction.Strike ? i * .36f / 80 : time;
                if (action == NpcAction.Rest && kind.Motion() == NpcMotion.Fly)
                    rig.Animate(time, .037f);
                else
                    rig.Pose(kind, action, time, age, action is NpcAction.Walk or NpcAction.Retreat);
                var b = Sample();
                lowest = Mathf.Min(lowest, b.min.y);
                lift = Mathf.Max(lift, b.min.y);
                highest = Mathf.Max(highest, b.max.y);
                var visible = rig.Skin.localBounds;
                clipped |= !visible.Contains(posed.bounds.min) || !visible.Contains(posed.bounds.max);
            }
            string label = $"{kind} LOD{lod} {action} in cell {world.GetBlock(cell)}";
            Assert.That(lowest, Is.GreaterThanOrEqualTo(-.008f), label);
            Assert.That(clipped, Is.False, label);
            if (kind.Motion() == NpcMotion.Glide)
                Assert.That(highest, Is.LessThan(2), label);
            if (kind.Motion() == NpcMotion.Ray)
                Assert.That(highest, Is.LessThan(1), label);
            if (kind is NpcKind.Hollowbell or NpcKind.SlateRattler or NpcKind.Dunewheel or NpcKind.Rootlurker ||
                kind.Motion() == NpcMotion.Fly && action == NpcAction.Rest)
                Assert.That(lift, Is.LessThan(.02f), label);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void SiftfootPawsRemainGroundedWhileSettlingAndLookingUp(int lod)
        {
            rig.SetModel(new NpcRigArt(NpcKind.Siftfoot, 0, lod));
            rig.UpdateView(new NpcView(1, NpcKind.Siftfoot, cell, NpcAction.Rest, 0, 0, 8, 0), 0, world);
            for (int i = 0; i <= 60; ++i)
            {
                bool observing = i >= 20 && i <= 35;
                rig.ObserveWhileResting(rig.Root.position + Vector3.forward * (observing ? 2 : 8), .05f);
                rig.Animate(i * .05f, .05f);
                Assert.That(Sample().min.y, Is.InRange(-.008f, .02f), $"LOD {lod}, frame {i}");
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void TuftbackGrazesWithinItsReservedLengthAtEveryDetail(int lod)
        {
            rig.SetModel(new NpcRigArt(NpcKind.Tuftback, 0, lod));
            var view = new NpcView(1, NpcKind.Tuftback, cell, NpcAction.Graze, 0, 0, 8, 0);
            rig.UpdateView(view, 0, world);
            float front = new NpcFootprint(view.Kind, view.Action).Length / 2 +
                new NpcFootprint(view.Kind, view.Action).Forward;
            for (int frame = 0; frame <= 40; frame++)
            {
                rig.Animate(frame * .05f, .05f);
                var b = Sample();
                Assert.That(b.max.z, Is.LessThanOrEqualTo(front), $"LOD {lod}, frame {frame}");
                Assert.That(b.min.y, Is.GreaterThanOrEqualTo(-.008f), $"LOD {lod}, frame {frame}");
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void RestingTuftbackRaisesItsHeadWithoutLeavingTheGround(int lod)
        {
            rig.SetModel(new NpcRigArt(NpcKind.Tuftback, 0, lod));
            rig.UpdateView(new NpcView(1, NpcKind.Tuftback, cell, NpcAction.Rest, 0, 0, 8, 0), 0, world);
            rig.Animate(1, 1);
            var body = rig.Skin.bones[(int)NpcRigArt.Joint.Back];
            var eyes = rig.Skin.bones[(int)NpcRigArt.Joint.Eyes];
            Assert.That(body.position.y - cell.Y, Is.LessThan(.36f));
            var shape = new NpcFootprint(NpcKind.Tuftback, NpcAction.Rest);
            Assert.That(Sample().max.z, Is.LessThanOrEqualTo(shape.Length * .5f + shape.Forward));
            Assert.That(eyes.localScale.y, Is.LessThan(.1f));
            float asleep = eyes.position.y;
            var at = rig.Root.position;
            rig.ObserveWhileResting(at + new Vector3(1, 1, 1), .5f);
            rig.Animate(1.5f, .5f);
            Assert.That(eyes.position.y, Is.GreaterThan(asleep + .04f));
            Assert.That(eyes.localScale.y, Is.GreaterThan(.5f));
            Assert.That(rig.Root.position, Is.EqualTo(at));
            Assert.That(Sample().min.y, Is.InRange(-.008f, .02f));
            rig.ObserveWhileResting(at + Vector3.forward * 8, 1);
            rig.Animate(2.5f, 1);
            Assert.That(eyes.localScale.y, Is.LessThan(.1f));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void TuftbackFoldsFourFullLengthLegsUnderItsChestThenStands(int lod)
        {
            var model = new NpcRigArt(NpcKind.Tuftback, 0, lod);
            rig.SetModel(model);
            var bones = rig.Skin.bones;
            Vector3 At(Joint joint) => rig.Root.InverseTransformPoint(bones[(int)joint].position);
            NpcView View(NpcAction action) => new(1, NpcKind.Tuftback, cell, action, 2, 0, 8, 0);
            void CheckFold(Joint upper, Joint knee, Joint hoof, float forward)
            {
                var thigh = At(knee) - At(upper);
                var shin = At(hoof) - At(knee);
                var pivots = model.Pivots;
                Assert.That(thigh.magnitude, Is.EqualTo((pivots[(int)knee] - pivots[(int)upper]).magnitude).Within(.001f));
                Assert.That(shin.magnitude, Is.EqualTo((pivots[(int)hoof] - pivots[(int)knee]).magnitude).Within(.001f));
                // Front knees point ahead, rear hocks behind. The shins run
                // almost parallel to the turf and return under the belly.
                Assert.That(thigh.z * forward, Is.GreaterThan(.09f));
                Assert.That(shin.z * forward, Is.LessThan(-.14f));
                Assert.That(Mathf.Abs(shin.y), Is.LessThan(.04f));
                Assert.That(Mathf.Abs(At(knee).x), Is.GreaterThan(Mathf.Abs(At(upper).x) + .04f));
                Assert.That(At(knee).y, Is.InRange(.045f, .095f));
            }

            rig.UpdateView(View(NpcAction.Idle), 0, world);
            rig.Animate(0, .05f);
            var standing = At(Joint.Back);
            rig.UpdateView(View(NpcAction.Rest), 0, world);
            for (int i = 1; i <= 20; i++)
            {
                rig.Animate(i * .05f, .05f);
                Assert.That(Sample().min.y, Is.InRange(-.008f, .02f), $"Settling frame {i}");
            }
            Assert.That(standing.y - At(Joint.Back).y, Is.GreaterThan(.235f));
            CheckFold(Joint.LeftArm, Joint.LeftHand, Joint.LeftWrist, 1);
            CheckFold(Joint.RightArm, Joint.RightHand, Joint.RightWrist, 1);
            CheckFold(Joint.LeftLeg, Joint.LeftFoot, Joint.LeftAnkle, -1);
            CheckFold(Joint.RightLeg, Joint.RightFoot, Joint.RightAnkle, -1);
            rig.UpdateView(View(NpcAction.Idle), 1, world);
            for (int i = 1; i <= 6; i++)
            {
                rig.Animate(1 + i * .05f, .05f);
                Assert.That(Sample().min.y, Is.InRange(-.008f, .02f), $"Rising frame {i}");
            }
            Assert.That(At(Joint.Back).y, Is.EqualTo(standing.y).Within(.01f));
        }

        [Test]
        public void VeilpawStalkUsesGroundTravelAndAuthoritativeCadence()
        {
            rig.SetModel(new NpcRigArt(NpcKind.Veilpaw, 0, 0));
            NpcView Step(int offset) => new(1, NpcKind.Veilpaw,
                cell + new BlockPosition(0, 0, offset), NpcAction.Stalk, 0, 0, 12, 0);
            rig.UpdateView(Step(0), 0, world, 0);
            rig.UpdateView(Step(1), 1, world, 6);
            int contacts = 0;
            for (int frame = 1; frame <= 22; frame++)
            {
                rig.Animate(1 + frame / 72f, 1f / 72);
                if (rig.StepContact) contacts++;
            }
            Assert.That(contacts, Is.InRange(2, 3));
            Assert.That(rig.Root.position.z, Is.EqualTo(cell.Z + 1.5f).Within(.001f));
            rig.UpdateView(Step(2), 2, world, 16);
            rig.Animate(2.25f, .25f);
            Assert.That(rig.Root.position.z, Is.EqualTo(cell.Z + 2).Within(.001f));
        }

        [TestCase(NpcKind.Nell)]
        [TestCase(NpcKind.Tuftback)]
        public void WalkingRigUsesTheTreadAtItsFeetAndReturnsToLevelGround(NpcKind kind)
        {
            rig.SetModel(new NpcRigArt(kind, 0, 0));
            world.SetBlock(new BlockPosition(5, 2, 6), BlockRegistry.WoodenStairs);
            var step = new BlockPosition(5, 3, 6);
            NpcView At(BlockPosition p) => new(1, kind, p, NpcAction.Walk, 0, 0, 8, 0);
            rig.UpdateView(At(cell), 0, world);
            rig.UpdateView(At(step), 1, world);
            float prior = rig.Root.position.y;
            for (int frame = 0; frame <= 72; frame++)
            {
                rig.Animate(1 + frame / 72f, 1 / 72f);
                Assert.That(rig.Root.position.y - prior, Is.InRange(-.001f, .15f));
                prior = rig.Root.position.y;
            }
            Assert.That(prior, Is.EqualTo(2f + BlockState.StairHeight(0, .5f, .5f)).Within(.001f));
            rig.UpdateView(At(cell), 2, world);
            rig.Animate(3, 1);
            Assert.That(rig.Root.position.y, Is.EqualTo(2f).Within(.001f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TuftbackClearsAnUphillLipBeforeCrossingAndDescendsAfterTheRearPaws(bool uphill)
        {
            rig.SetModel(new NpcRigArt(NpcKind.Tuftback, 0, 0));
            var lip = new BlockPosition(5, 2, 6);
            var top = new BlockPosition(5, 3, 6);
            world.SetBlock(lip, BlockRegistry.MeadowTurf);
            NpcView At(BlockPosition p) => new(1, NpcKind.Tuftback, p, NpcAction.Walk,
                (byte)(uphill ? 0 : 4), 0, 8, 0);
            rig.UpdateView(At(uphill ? cell : top), 0, world);
            rig.UpdateView(At(uphill ? top : cell), 1, world);
            var bones = rig.Skin.bones;
            bool crossed = false;
            for (int frame = 0; frame <= 72; frame++)
            {
                rig.Animate(1 + frame / 72f, 1 / 72f);
                foreach (var contact in new[] { NpcRigArt.Joint.LeftWrist, NpcRigArt.Joint.RightWrist,
                    NpcRigArt.Joint.LeftAnkle, NpcRigArt.Joint.RightAnkle })
                {
                    Vector3 at = bones[(int)contact].position;
                    if (at.z < lip.Z) continue;
                    crossed = true;
                    Assert.That(at.y, Is.GreaterThan(3f), $"{contact} passed under the lip at frame {frame}");
                }
            }
            Assert.That(crossed);
            Assert.That(rig.Root.position.y, Is.EqualTo(uphill ? 3f : 2f).Within(.001f));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void LandingAndTakingOffClearThePerch(int lod)
        {
            foreach (NpcKind kind in System.Enum.GetValues(typeof(NpcKind)))
            {
                if (kind.Motion() != NpcMotion.Fly) continue;
                rig.SetModel(new NpcRigArt(kind, 0, lod));
                int id = ++nextId;
                for (int phase = 0; phase < 3; phase++)
                {
                    var action = phase == 1 ? NpcAction.Rest : NpcAction.Walk;
                    // Check the original stationary takeoff and banked diagonal departures.
                    bool turn = phase == 2 && lod > 0;
                    var position = turn ? new BlockPosition(cell.X + 1, cell.Y, cell.Z + 1) : cell;
                    byte facing = turn ? (byte)lod : (byte)0;
                    rig.UpdateView(new NpcView(id, kind, position, action, facing, 0, 1, 0), phase, world);
                    for (int frame = 0; frame < 72; frame++)
                    {
                        rig.Animate(phase + frame / 72f, 1f / 72);
                        var low = Sample().min.y;
                        Assert.That(low, Is.GreaterThanOrEqualTo(-.008f), $"{kind} {phase} at {frame}");
                        if (phase == 1 && frame == 71) Assert.That(low, Is.LessThan(.01f), kind.ToString());
                    }
                }
            }
        }
    }
}
#endif
