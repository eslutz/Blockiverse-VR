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
        public void WristSeparationIsMeasuredWithoutShorteningTheGrip(int side, float height, float upper, float lower)
        {
            var shoulder = new Vector3(side * .16f, height, -.08f);
            var elbow = shoulder + Vector3.forward * upper;
            var wrist = elbow + Vector3.forward * lower;
            var arm = new AvatarArmReach(shoulder, elbow, wrist);
            Assert.That(arm.Valid, Is.True);
            Assert.That(arm.WristKink(wrist + Vector3.forward * .08f), Is.False);
            Assert.That(arm.WristKink(wrist + Vector3.down * .08f), Is.True);
            Assert.That(new AvatarArmReach(shoulder, elbow, wrist - Vector3.forward * .05f).ChangesLength(arm), Is.True);
            Assert.That(arm.Flexion, Is.EqualTo(0).Within(.05f));
            Assert.That(arm.Detached(wrist + Vector3.forward * .08f), Is.False);
            Assert.That(arm.Detached(wrist + Vector3.forward * .22f), Is.True);
            Assert.That(default(AvatarArmReach).Detached(wrist), Is.False);
            var folded = new AvatarArmReach(shoulder, shoulder + Vector3.down * upper,
                shoulder + Vector3.down * upper + Vector3.up * lower);
            Assert.That(folded.ChangesLength(arm), Is.False);
            Assert.That(folded.Flexion, Is.EqualTo(180).Within(.05f));
        }
    }
}
