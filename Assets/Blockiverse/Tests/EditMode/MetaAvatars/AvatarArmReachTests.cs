using Blockiverse.MetaAvatars;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.MetaAvatars.EditMode
{
    public sealed class AvatarArmReachTests
    {
        [TestCase(-1, 1.47f, .35f, .29f)]
        [TestCase(1, .68f, .24f, .22f)]
        [TestCase(1, 1.1f, .30f, .29f)]
        public void FarTargetsKeepAMeasuredBendWithoutChangingTracking(int side, float height, float upper, float lower)
        {
            Vector3 shoulder = new Vector3(side * .16f, height, -.08f);
            var arm = new AvatarArmReach(shoulder, shoulder + Vector3.forward * upper,
                shoulder + Vector3.forward * (upper + lower));
            Vector3 offset = Vector3.back * .08f;
            Vector3 outside = Vector3.right * side;
            var hand = new Pose(arm.Wrist + Vector3.forward * .22f, Quaternion.identity);
            var before = hand;
            var fit = arm.Constrain(hand, offset, outside);
            float distance = Vector3.Distance(shoulder, fit.position + fit.rotation * offset);
            Assert.That(distance / (upper + lower), Is.InRange(.955f, .981f));
            Assert.That(hand, Is.EqualTo(before));
            var near = new Pose(shoulder + Vector3.forward * .38f, Quaternion.identity);
            Assert.That(arm.Constrain(near, offset, outside), Is.EqualTo(near));
            Assert.That(default(AvatarArmReach).Constrain(hand, offset, outside), Is.EqualTo(hand));
            var lost = new Pose(shoulder + Vector3.up * 1.85f, Quaternion.identity);
            Assert.That(arm.Constrain(lost, offset, outside), Is.EqualTo(lost));
        }

        [Test]
        public void WristSwingRelaxesAndGripRollIsPreserved()
        {
            var arm = new AvatarArmReach(Vector3.zero, Vector3.forward * .3f, Vector3.forward * .59f);
            var local = Vector3.back * .07f;
            var grip = new Pose(new Vector3(0, 0, .66f), Quaternion.Euler(0, 115, 0));
            var relaxed = arm.Constrain(grip, local, Vector3.right);
            Assert.That(Vector3.Angle(relaxed.forward, Vector3.forward), Is.LessThan(70));
            var turned = grip;
            turned.rotation *= Quaternion.AngleAxis(60, Vector3.forward);
            var roll = arm.Constrain(turned, local, Vector3.right);
            Assert.That(Vector3.Distance(relaxed.position, roll.position), Is.LessThan(.0001f));
            Assert.That(Quaternion.Angle(relaxed.rotation, roll.rotation), Is.EqualTo(60).Within(.1f));
        }
    }
}
