#if UNITY_EDITOR
using System.Collections;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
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
