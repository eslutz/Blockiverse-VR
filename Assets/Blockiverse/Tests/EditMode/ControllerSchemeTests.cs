using Blockiverse.Core;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class ControllerSchemeTests
    {
        [Test]
        public void VolumeContactsOnlyShortenTheBeamAndTheDotStaysOnItsAxis()
        {
            var path = new Ray(Vector3.one, Vector3.forward);
            var trace = new BlockiverseRayDefaults.PointerTrace(path, 6, default);
            Assert.That(trace.Consider(path.GetPoint(6.1f)), Is.False);
            Assert.That(trace.Consider(path.GetPoint(-1)), Is.False);
            Assert.That(trace.Point, Is.Null);
            Assert.That(trace.Consider(path.GetPoint(2)), Is.True);
            Assert.That(trace.Consider(path.GetPoint(3)), Is.False);
            Assert.That(trace.Consider(path.GetPoint(.1f) + Vector3.left * .16f, .115f), Is.False,
                "A near-hand pickup off the beam cannot move the dot.");
            Assert.That(trace.Point, Is.EqualTo(path.GetPoint(2)));
            Assert.That(trace.Consider(path.GetPoint(1) + Vector3.left * .08f, .115f), Is.True);
            Assert.That(trace.Point, Is.EqualTo(path.GetPoint(1)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CentreIsRequiredAfterScrollingOrLosingTracking(bool smooth)
        {
            TurnPush turn = default;
            Assert.That(turn.Read(Vector2.left, false, smooth), Is.EqualTo(Vector2.zero));
            Assert.That(turn.Read(Vector2.left, true, smooth), Is.EqualTo(Vector2.zero));
            Assert.That(turn.Read(Vector2.down, true, smooth), Is.EqualTo(Vector2.zero));
            turn.Read(Vector2.zero, true, smooth);
            Assert.That(turn.Read(Vector2.down, true, smooth), Is.EqualTo(Vector2.down));
            Assert.That(turn.Read(Vector2.down, true, smooth), Is.EqualTo(Vector2.zero));
            turn.Read(Vector2.zero, true, smooth);
            Assert.That(turn.Read(Vector2.left, true, smooth), Is.EqualTo(Vector2.left));
            Assert.That(turn.Read(Vector2.left, true, smooth), Is.EqualTo(smooth ? Vector2.left : Vector2.zero));
            Assert.That(turn.Read(Vector2.right, true, smooth), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void AnArcAndAStepNeverShareAPush()
        {
            TeleportPush press = default;
            Assert.That(press.Read(Vector2.up, true), Is.EqualTo(Vector2.zero));
            Assert.That(press.BlockArc, Is.False);
            Assert.That(press.Read(Vector2.left, true), Is.EqualTo(Vector2.zero));
            press.Read(Vector2.zero, true);
            Assert.That(press.Read(Vector2.left, true), Is.EqualTo(Vector2.left));
            Assert.That(press.Read(Vector2.up, true), Is.EqualTo(Vector2.zero));
            Assert.That(press.BlockArc, Is.True);
            press.Read(Vector2.zero, true);
            Assert.That(press.BlockArc, Is.False);
        }
    }
}
