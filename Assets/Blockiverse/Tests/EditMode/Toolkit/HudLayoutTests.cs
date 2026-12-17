using Blockiverse.Core;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class HudLayoutTests
    {
        [Test]
        public void OffCentreGripRetainsThePickedPointWhileTilting()
        {
            var panel = new Pose(new Vector3(0, 0, 1.1f), Quaternion.identity);
            var aim = new Pose(new Vector3(.12f, 0, .3f), Quaternion.identity);
            Assert.That(HudLayout.TryHit(panel, new Vector2(.76f, .092f), aim, out float range), Is.True);
            Assert.That(HudLayout.TryHit(panel, new Vector2(.12f, .092f), aim, out _), Is.False);
            Pose next = new(new Vector3(.15f, .07f, .42f), Quaternion.Euler(8, 9, -12));
            var moved = HudLayout.Drag(panel, aim, next, range);
            var grip = moved.position + moved.rotation * new Vector3(.12f, 0, 0);
            var point = next.position + next.rotation * Vector3.forward * range;
            Assert.That(Vector3.Distance(grip, point), Is.LessThan(.0001f));
            Assert.That(Quaternion.Angle(moved.rotation, next.rotation), Is.LessThan(.01f));
        }

        [Test]
        public void DamagedPreferencesCannotHideAPanel()
        {
            var layout = new HudLayout();
            layout[HudPanel.Hint] = new Pose(Vector3.negativeInfinity, Quaternion.identity);
            Assert.That(layout[HudPanel.Hint], Is.Null);
            layout[HudPanel.Clock] = new Pose(Vector3.zero, default);
            Assert.That(layout[HudPanel.Clock], Is.Null);
            layout[HudPanel.Vitals] = new Pose(new Vector3(-22, 8, -100), Quaternion.Euler(0, 165, 0));
            var p = layout[HudPanel.Vitals].Value;
            Assert.That(p.position.z, Is.InRange(.78f, 1.65f));
            Assert.That(Vector3.Angle(p.position, p.rotation * Vector3.forward), Is.LessThan(54f));
        }
    }
}
