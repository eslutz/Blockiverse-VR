using Blockiverse.Core;
using NUnit.Framework;
using UnityEngine;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Tests.EditMode
{
    public sealed class WristLauncherTests
    {
        static Pose Head => new Pose(new Vector3(0, 1.55f, 0), Quaternion.identity);

        static WristHand Hand(Role hand, bool face = true, bool busy = false, bool working = false)
        {
            Vector3 position = Head.position + new Vector3(hand == Role.Left ? -.13f : .13f, -.1f, .41f);
            Quaternion rotation = face ? Quaternion.Euler(-50, 0, 0) : Quaternion.Euler(50, 0, 0);
            return new WristHand(new Pose(position, rotation), new Ray(position, Vector3.forward), busy, working);
        }

        [TestCase(Role.Left)]
        [TestCase(Role.Right)]
        public void TurnAndLookOnlyRevealsButtonUntilOppositeHandSelects(Role wrist)
        {
            var menu = new WristLauncher();
            var a = Hand(Role.Left, wrist == Role.Left);
            var b = Hand(Role.Right, wrist == Role.Right);
            Assert.That(menu.Tick(0, Head, a, b, false, false, Role.Right, false, 1), Is.False);
            Assert.That(menu.Tick(.24f, Head, a, b, false, false, Role.Right, false, 1), Is.False);
            for (int frame = 0; frame <= 30 * 72; frame++)
            {
                Assert.That(menu.Tick(.26f + frame / 72f, Head, a, b, false, false, Role.Right, false, 1), Is.False);
                Assert.That(menu.ButtonVisible && !menu.Open, Is.True);
            }
            Assert.That(menu.SelectButton(wrist, Head, a, b, 1), Is.False);
            Assert.That(menu.SelectButton(menu.Opposite, Head, a, b, 1), Is.True);
            Assert.That(menu.Open && !menu.ButtonVisible, Is.True);
            Assert.That(menu.Summoner, Is.EqualTo(wrist));
            Assert.That(menu.InFront, Is.False);
            Assert.That(menu.CanPoint(wrist, wrist == Role.Left ? a : b), Is.False);
            Assert.That(menu.CanPoint(wrist == Role.Left ? Role.Right : Role.Left,
                wrist == Role.Left ? b : a), Is.True);
            var where = menu.Anchor;
            menu.Tick(50, Head, Hand(Role.Left, false), Hand(Role.Right, false), false, false, Role.Right, false, 1);
            Assert.That(menu.Open, Is.True, "Lowering the wrist or waiting must not hide a menu in view.");
            Assert.That(menu.Anchor, Is.EqualTo(where));
            var away = new Pose(Head.position, Quaternion.Euler(0, 180, 0));
            menu.Tick(51, away, a, b, false, false, Role.Right, false, 1);
            Assert.That(menu.Open, Is.True);
            menu.Tick(51.16f, away, a, b, false, false, Role.Right, false, 1);
            Assert.That(menu.Open, Is.False);
            Assert.That(menu.CanPoint(Role.Left, a) || menu.CanPoint(Role.Right, b), Is.False);
        }

        [TestCase(Role.Left)]
        [TestCase(Role.Right)]
        public void TurnStickDismissesAnyGlanceUntilANewGesture(Role hand)
        {
            var menu = new WristLauncher();
            WristHand left = Hand(Role.Left, hand == Role.Left), right = Hand(Role.Right, hand == Role.Right);
            bool Tick(float now, bool click = false) =>
                menu.Tick(now, Head, left, right, false, false, hand, click, 1);
            Tick(0);
            Assert.That(Tick(.3f), Is.False);
            Assert.That(menu.SelectButton(menu.Opposite, Head, left, right, 1), Is.True);
            Assert.That(Tick(.4f, true), Is.False);
            Assert.That(menu.Open, Is.False);
            Tick(.5f);
            Assert.That(Tick(1), Is.False);
            menu.Tick(2, Head, Hand(Role.Left, false), Hand(Role.Right, false), false, false, hand, false, 1);
            Tick(3);
            Assert.That(Tick(3.4f), Is.False);
            Assert.That(menu.ButtonVisible, Is.True);
            Tick(3.6f);
            menu.Tick(4, Head, left, default, false, false, hand, false, 1);
            Assert.That(menu.Visible, Is.False);
            Assert.That(menu.SelectButton(menu.Opposite, Head, left, right, 1), Is.False);
        }

        [Test]
        public void NoSummonFromGlanceAloneOrWhileEitherHandWorks()
        {
            var menu = new WristLauncher();
            var left = Hand(Role.Left);
            var right = Hand(Role.Right, false, false, true);
            for (int i = 0; i < 10; i++)
            {
                Assert.That(menu.Tick(i, Head, left, right, false, false, Role.Right, false, 1), Is.False);
                Assert.That(menu.Tick(i, Head, Hand(Role.Left, true, true), default, false, false, Role.Right, false, 1), Is.False);
                Assert.That(menu.Tick(i, Head, Hand(Role.Left, false), default, false, false, Role.Right, false, 1), Is.False);
                Assert.That(menu.Tick(i, Head, left, right, true, false, Role.Right, true, 1), Is.False);
            }
            Assert.That(menu.Tick(11, Head, left, default, false, true, Role.Left, false, 1), Is.False);
            Assert.That(menu.Tick(11.26f, Head, left, default, false, true, Role.Left, false, 1), Is.False);
            Assert.That(menu.Visible, Is.False);
            Assert.That(menu.Tick(12, Head, left, default, false, true, Role.Left, true, 1), Is.True);
            Assert.That(menu.InFront, Is.True);
            Assert.That(Vector3.Distance(menu.Anchor.position, Head.position), Is.EqualTo(1f).Within(.001f));
            Assert.That(menu.CanPoint(Role.Left, left), Is.True);
        }

        [TestCase(.85f)]
        [TestCase(1f)]
        [TestCase(1.35f)]
        public void ClickOpensAtOneMetreForFreeTrackedHands(float scale)
        {
            var menu = new WristLauncher();
            var right = Hand(Role.Right);
            var held = Hand(Role.Left, false, false, true);
            Assert.That(menu.Tick(0, Head, held, right, false, false, Role.Right, true, scale), Is.True);
            Assert.That(menu.Size, Is.EqualTo(scale).Within(.001f));
            Assert.That(menu.CanPoint(Role.Left, held), Is.False);
            Assert.That(menu.CanPoint(Role.Left, default), Is.False);
            Assert.That(menu.CanPoint(Role.Left, Hand(Role.Left)), Is.True);
            Assert.That(menu.CanPoint(Role.Right, right), Is.True);
            menu.Tick(3, Head, held, right, false, false, Role.Right, true, scale);
            Assert.That(menu.Open, Is.False);
        }
    }
}
