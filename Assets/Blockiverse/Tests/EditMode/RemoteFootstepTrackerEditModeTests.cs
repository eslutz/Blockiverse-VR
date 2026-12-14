using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using AvatarPose = Blockiverse.Networking.BlockiverseNetworkAvatarRig.AvatarPose;

namespace Blockiverse.Tests.EditMode
{
    public sealed class RemoteFootstepTrackerEditModeTests
    {
        static readonly Vector3 Listener = new(7f, 5.65f, 5.5f);
        VoxelWorld world;
        RemoteFootstepTracker tracker;

        [SetUp]
        public void SetUp()
        {
            tracker = new RemoteFootstepTracker();
            world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 554);
            for (int x = 0; x < 16; x++)
                world.SetBlock(new BlockPosition(x, 3, 5), x < 6 ? BlockRegistry.WorkPlank : BlockRegistry.Graystone);
        }

        static AvatarPose At(float x, float y = 4f)
        {
            var pose = AvatarPose.Default;
            pose.RootPosition = new Vector3(x, y, 5.5f);
            return pose;
        }

        bool Step(float x, double time, float y = 4f) =>
            tracker.TryContact(world, Listener, At(x, y), time, out _, out _);

        [TestCase(1.8f, 5)]
        [TestCase(3.96f, 7)]
        public void CadenceMatchesStrideAndDoesNotReplayAfterStopping(float speed, int expected)
        {
            int count = 0;
            double previous = -1;
            for (int i = 0; i <= 115; i++)
            {
                double time = i / 30d;
                float x = 2 + speed * Mathf.Min(i, 72) / 30f;
                if (!Step(x, time))
                    continue;
                Assert.That(time - previous, Is.GreaterThanOrEqualTo(BlockiverseGaitCycle.MinFootfallIntervalSeconds));
                Assert.That(i, Is.LessThanOrEqualTo(72));
                previous = time;
                count++;
            }
            Assert.That(count, Is.EqualTo(expected));
        }

        [Test]
        public void HeadOffsetChoosesCurrentSurfaceOnTheFirstContact()
        {
            var position = At(4.5f);
            position.RootRotation = Quaternion.Euler(0, 90, 0);
            position.HeadLocalPosition += Vector3.forward * .55f;
            int count = 0;
            for (int i = 0; i <= 21; i++)
            {
                position.RootPosition.x = 4.5f + i * .1f;
                if (i == 16)
                    world.SetBlock(new BlockPosition(7, 4, 5), BlockRegistry.Freshwater);
                if (!tracker.TryContact(world, Listener, position, i / 18d, out var surface, out var foot))
                    continue;
                Assert.That(foot.x, Is.EqualTo(position.RootPosition.x + .55f).Within(.001f));
                Assert.That(foot.y, Is.EqualTo(4f));
                var bank = count switch
                {
                    0 => BlockiverseSurfaceFamily.Wood,
                    1 => BlockiverseSurfaceFamily.Stone,
                    _ => BlockiverseSurfaceFamily.Water
                };
                Assert.That(surface, Is.EqualTo(bank));
                count++;
            }
            Assert.That(count, Is.EqualTo(3));
        }

        [Test]
        public void DiscontinuitiesAndWorldChangesNeverCatchUpAsFootfalls()
        {
            Assert.That(Step(3f, 0), Is.False);
            Assert.That(Step(3.3f, .16), Is.False);
            Assert.That(Step(9f, .2), Is.False);
            Assert.That(Step(9.4f, .2), Is.False, "Duplicate delivery.");
            Assert.That(Step(9.3f, .36), Is.False);
            Assert.That(Step(9.6f, 1), Is.False, "Stale pose.");
            Assert.That(Step(9.9f, 1.16), Is.False);
            var other = new VoxelWorld(world.Bounds, 16, 338);
            other.SetBlock(new BlockPosition(10, 3, 5), BlockRegistry.Graystone);
            Assert.That(tracker.TryContact(other, Listener, At(10.2f), 1.32, out _, out _), Is.False);
            Assert.That(Step(10.5f, 1.48), Is.False);
            Assert.That(Step(10.8f, 1.64), Is.False);
            tracker.Reset();
            Assert.That(Step(11f, 1.78), Is.False);
            Assert.That(Step(11.2f, 1.9), Is.False);
            Assert.That(Step(11.45f, 2.05), Is.True);
        }

        [Test]
        public void InaudibleUnsupportedAndImmersedPosesStaySilent()
        {
            for (int i = 0; i <= 24; i++)
            {
                var pose = At(2f + i * .09f);
                Assert.That(tracker.TryContact(world, Vector3.one * 50f, pose, i / 20d, out _, out _), Is.False);
                Assert.That(Step(pose.RootPosition.x, i / 20d, 5.06f), Is.False, "No floor.");
                Assert.That(Step(pose.RootPosition.x, i / 20d, 4.46f), Is.False, "Airborne.");
            }
            for (int x = 2; x < 6; x++)
                world.SetBlock(new BlockPosition(x, 5, 5), BlockRegistry.Brine);
            for (int i = 0; i <= 30; i++)
                Assert.That(Step(2f + i * .09f, 2d + i / 20d), Is.False);
            Assert.That(Step(float.NaN, 5d), Is.False);
            Assert.That(Step(float.MaxValue, 6d), Is.False);
        }

        [Test]
        public void LeaningAndTurningAroundTheHeadDoNotMoveBothTrackingPoints()
        {
            for (int i = 0; i <= 35; i++)
            {
                var pose = At(6f);
                pose.HeadLocalPosition.x = Mathf.Sin(i * .25f) * .4f;
                Assert.That(tracker.TryContact(world, Listener, pose, i / 20d, out _, out _), Is.False);
            }
            tracker.Reset();
            for (int i = 0; i <= 20; i++)
            {
                var pose = At(6f);
                pose.RootRotation = Quaternion.Euler(0f, i * 10f, 0f);
                pose.HeadLocalPosition.x = .65f;
                pose.RootPosition -= pose.RootRotation * Vector3.right * .65f;
                Assert.That(tracker.TryContact(world, Listener, pose, 2d + i / 20d, out _, out _), Is.False);
            }
        }
    }
}
