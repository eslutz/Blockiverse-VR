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
        public void TurnAndLookOpensOnEitherWristAndOnlyTheOtherHandCanPress(Role wrist)
        {
            var menu = new WristLauncher();
            var a = Hand(Role.Left, wrist == Role.Left);
            var b = Hand(Role.Right, wrist == Role.Right);
            Assert.That(menu.Tick(0, Head, a, b, false, false, Role.Right, false, 1), Is.False);
            Assert.That(menu.Tick(.24f, Head, a, b, false, false, Role.Right, false, 1), Is.False);
            Assert.That(menu.Tick(.26f, Head, a, b, false, false, Role.Right, false, 1), Is.True);
            Assert.That(menu.Summoner, Is.EqualTo(wrist));
            Assert.That(menu.InFront, Is.False);
            Assert.That(menu.CanPoint(wrist), Is.False);
            Assert.That(menu.CanPoint(wrist == Role.Left ? Role.Right : Role.Left), Is.True);
            var where = menu.Anchor;
            menu.Tick(50, Head, Hand(Role.Left, false), Hand(Role.Right, false), false, false, Role.Right, false, 1);
            Assert.That(menu.Open, Is.True, "Lowering the wrist or waiting must not hide a menu in view.");
            Assert.That(menu.Anchor, Is.EqualTo(where));
            var away = new Pose(Head.position, Quaternion.Euler(0, 180, 0));
            menu.Tick(51, away, a, b, false, false, Role.Right, false, 1);
            Assert.That(menu.Open, Is.True);
            menu.Tick(51.16f, away, a, b, false, false, Role.Right, false, 1);
            Assert.That(menu.Open, Is.False);
            Assert.That(menu.CanPoint(Role.Left) || menu.CanPoint(Role.Right), Is.False);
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
            Assert.That(menu.Tick(11.26f, Head, left, default, false, true, Role.Left, false, 1), Is.True);
            Assert.That(menu.InFront, Is.True);
            Assert.That(Vector3.Distance(menu.Anchor.position, Head.position), Is.EqualTo(1f).Within(.001f));
            Assert.That(menu.CanPoint(Role.Left), Is.True);
        }

        [TestCase(.85f)]
        [TestCase(1f)]
        [TestCase(1.35f)]
        public void ClickOpensAtOneMetreAndRequiresReleaseBeforeEntry(float scale)
        {
            var menu = new WristLauncher();
            var right = Hand(Role.Right);
            var held = Hand(Role.Left, false, false, true);
            Assert.That(menu.Tick(0, Head, held, right, false, false, Role.Right, true, scale), Is.True);
            Assert.That(menu.Size, Is.EqualTo(scale).Within(.001f));
            Assert.That(menu.CanPoint(Role.Left), Is.False);
            var aimed = new WristHand(held.Grip, new Ray(Head.position, menu.Anchor.position - Head.position), false, false);
            menu.Tick(1, Head, aimed, right, false, false, Role.Right, false, scale);
            Assert.That(menu.CanPoint(Role.Left), Is.False, "Release on a newly appeared button must never select it.");
            menu.Tick(2, Head, Hand(Role.Left), right, false, false, Role.Right, false, scale);
            Assert.That(menu.CanPoint(Role.Left), Is.True);
            menu.Tick(2.1f, Head, held, right, false, false, Role.Right, false, scale);
            Assert.That(menu.CanPoint(Role.Left), Is.False, "The wrist must relinquish a hand that starts work.");
            menu.Tick(2.2f, Head, aimed, right, false, false, Role.Right, false, scale);
            Assert.That(menu.CanPoint(Role.Left), Is.False, "Finishing over a button is not an intentional entry.");
            menu.Tick(2.3f, Head, Hand(Role.Left), right, false, false, Role.Right, false, scale);
            Assert.That(menu.CanPoint(Role.Left), Is.True);
            menu.Tick(3, Head, aimed, right, false, false, Role.Right, true, scale);
            Assert.That(menu.Open, Is.False);
        }
    }
}
