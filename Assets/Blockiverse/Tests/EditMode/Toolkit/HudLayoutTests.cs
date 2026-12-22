using Blockiverse.Core;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class HudLayoutTests
    {
        [Test]
        public void LegacyIdentifiersAreNeverReassigned()
        {
            Assert.That((int)HudPanel.Clock, Is.EqualTo(1));
            Assert.That((int)HudPanel.Belt, Is.EqualTo(3));
            Assert.That((int)HudPanel.Pin, Is.EqualTo(6));
        }

        [Test]
        public void OneContinuousSecondOutsideTheViewClosesAPlacedPanel()
        {
            float away = 0;
            bool Dismiss(Vector3 centre, float delta) => BlockiversePanelPlacement.ShouldDismiss(
                Vector3.zero, Vector3.forward, centre, delta, ref away);
            Assert.That(Dismiss(Vector3.right, .99f), Is.False);
            Assert.That(Dismiss(Vector3.forward, .01f), Is.False);
            Assert.That(away, Is.Zero);
            Assert.That(Dismiss(Vector3.back, .51f), Is.False);
            Assert.That(Dismiss(Vector3.back, .5f), Is.True);
        }

        [Test]
        public void DistanceDismissesImmediatelyEvenWhileLookingAtPanel()
        {
            float away = 0;
            Assert.That(BlockiversePanelPlacement.ShouldDismiss(Vector3.zero, Vector3.forward,
                Vector3.forward * 2, .1f, ref away), Is.False);
            Assert.That(BlockiversePanelPlacement.ShouldDismiss(Vector3.zero, Vector3.forward,
                Vector3.forward * 2.01f, .01f, ref away), Is.True);
        }
    }
}
