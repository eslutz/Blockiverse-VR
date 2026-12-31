using System;
using System.Collections.Generic;
using Blockiverse.Core;
using NUnit.Framework;
using UnityEngine;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Tests.EditMode
{
    public sealed class InteractionCoachTests
    {
        readonly Dictionary<string, int?> backup = new();

        [SetUp]
        public void Save()
        {
            foreach (var lesson in Enum.GetNames(typeof(Lesson))) Keep(lesson);
            Keep("Placed");
            Keep("Mined");
            InteractionLearning.ShowAgain();

            void Keep(string name)
            {
                string key = "Blockiverse.Tips." + name;
                backup[key] = BlockiversePlayerStorage.HasKey(key) ? BlockiversePlayerStorage.GetInt(key) : null;
            }
        }

        [TearDown]
        public void Restore()
        {
            foreach (var (key, value) in backup)
                if (value.HasValue) BlockiversePlayerStorage.SetInt(key, value.Value);
                else BlockiversePlayerStorage.DeleteKey(key);
            BlockiversePlayerStorage.Save();
        }

        [Test]
        public void EveryTipNeedsTheActionAndOnlyOneSurfaceTeachesAtATime()
        {
            var coach = new InteractionCoach();
            coach.Begin(default, 0);
            var context = new LessonContext { Moving = true, Take = Role.Left };
            bool Tick(float delta = 0) => coach.Tick(delta, Vector3.right, 45, context);

            coach.Tick(1, default, 0, context);
            Assert.That(coach.Showing, Is.EqualTo(Lesson.Move), "A held stick against a wall is not movement.");
            Tick();
            Assert.That(coach.Showing, Is.EqualTo(Lesson.Turn));
            coach.Did(Lesson.Turn);
            Tick();
            Assert.That(coach.Showing, Is.Null, "The live grip verb is already on the target.");
            Assert.That(coach.Target, Is.Null);
            context.Panel = true;
            Tick(40);
            Assert.That(coach.Showing, Is.Null, "Panels own their dismissal controls.");
            Assert.That(coach.Target, Is.Null);
            coach.Did(Lesson.Menu);
            context.Panel = false;
            Assert.That(Tick(18), Is.False);
            Assert.That(Tick(1), Is.True);
            Assert.That(Tick(3), Is.False);
            Assert.That(coach.Showing, Is.EqualTo(Lesson.Wrist));
            InteractionLearning.Complete(Lesson.Wrist);
            InteractionLearning.Complete(Lesson.Take);
            context.Use = Role.Right;
            Tick();
            Assert.That(coach.Showing, Is.Null, "The live trigger verb is already on the target.");
            Assert.That(coach.Target, Is.Null);
            coach.Did(Lesson.Use);
            coach.Collected = context.BeltChoice = true;
            Tick();
            Assert.That(coach.Showing, Is.EqualTo(Lesson.Pack));
            coach.Did(Lesson.Pack);
            Tick();
            Assert.That(coach.Showing, Is.EqualTo(Lesson.Belt));
            coach.Did(Lesson.Belt);
            context.Swimming = true;
            Tick();
            Assert.That(coach.Showing, Is.EqualTo(Lesson.Swim));
            context.Vertical = true;
            Tick();
            Assert.That(coach.Showing, Is.Null);
            context.Swimming = false;
            context.Creative = context.Jumped = true;
            Tick();
            Assert.That(coach.Showing, Is.EqualTo(Lesson.Fly));
            context.Flying = true;
            Tick();
            Assert.That(coach.Showing, Is.Null);
            coach.Begin(default, 0);
            coach.Tick(60, default, 0, default);
            Assert.That(coach.Showing, Is.Null);
            for (int i = 0; i < 5; ++i) InteractionLearning.Placed();
            Assert.That(InteractionLearning.Quiet, Is.False);
            for (int i = 0; i < 5; ++i) InteractionLearning.Mined();
            Assert.That(InteractionLearning.Quiet, Is.True);
            InteractionLearning.ShowAgain();
            coach.Tick(1, default, 0, default);
            Assert.That(coach.Showing, Is.EqualTo(Lesson.Move));
            Assert.That(InteractionLearning.Quiet, Is.False);
        }
    }
}
