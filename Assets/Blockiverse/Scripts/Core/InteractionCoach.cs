using UnityEngine;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Core
{
    public struct LessonContext
    {
        public bool Panel, Swimming, Jumped, Creative, Flying, Moving, Turning, Vertical, BeltChoice;
        public Role? Take, Use;
    }

    // One presenting owner per local rig. Completed lessons belong to the
    // player, while timing and the available actions belong to this world.
    public sealed class InteractionCoach
    {
        int revision, resetCount, completed;
        bool wristPrompted, jumped;
        Vector3 lastPosition;
        float lastYaw, elapsed;
        public bool Active { get; private set; }
        public bool Collected { get; set; }
        public Lesson? Showing { get; private set; }
        public Role? Target { get; private set; }

        public void Begin(Vector3 position, float yaw)
        {
            Active = true;
            elapsed = 0;
            lastPosition = position;
            lastYaw = yaw;
            Showing = null;
            Target = null;
            Collected = jumped = wristPrompted = false;
            Refresh();
        }

        void Refresh()
        {
            revision = InteractionLearning.Revision;
            resetCount = InteractionLearning.ResetCount;
            completed = 0;
            for (int i = 0; i <= (int)Lesson.Fly; ++i)
                if (InteractionLearning.Learned((Lesson)i))
                    completed |= 1 << i;
        }

        bool Done(Lesson lesson) => (completed & (1 << (int)lesson)) != 0;

        public void Did(Lesson lesson)
        {
            if (!Active || Done(lesson)) return;
            InteractionLearning.Complete(lesson);
            completed |= 1 << (int)lesson;
            if (Showing == lesson)
            {
                Showing = null;
                Target = null;
            }
        }

        // Returns true just once, when it is time for the wrist haptic.
        public bool Tick(float delta, Vector3 position, float yaw, in LessonContext c)
        {
            if (!Active) return false;
            if (resetCount != InteractionLearning.ResetCount) Begin(position, yaw);
            if (revision != InteractionLearning.Revision) Refresh();
            if (c.Moving && (new Vector2(lastPosition.x - position.x, lastPosition.z - position.z)).sqrMagnitude > .000001f)
                Did(Lesson.Move);
            if (c.Turning && Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)) > .01f)
                Did(Lesson.Turn);
            lastYaw = yaw;
            lastPosition = position;
            if (!c.Panel) elapsed += delta;
            if (c.Swimming && c.Vertical) Did(Lesson.Swim);
            if (c.Flying) Did(Lesson.Fly);
            if (c.Creative && c.Jumped) jumped = true;

            // Only the relevant instruction can be on screen. A panel or
            // immersion temporarily takes precedence over ordinary play.
            Showing = null;
            Target = null;
            if (c.Panel) Offer(Lesson.Menu);
            else
            {
                if (c.Swimming) Offer(Lesson.Swim);
                if (jumped && c.Creative && !c.Swimming) Offer(Lesson.Fly);
                Offer(Lesson.Move);
                Offer(Lesson.Turn);
                if (elapsed >= 20f) Offer(Lesson.Wrist);
                if (c.Take.HasValue) Offer(Lesson.Take, c.Take);
                if (c.Use.HasValue) Offer(Lesson.Use, c.Use);
                if (Collected && !c.Creative) Offer(Lesson.Pack);
                if (c.BeltChoice) Offer(Lesson.Belt);
            }
            if (Showing != Lesson.Wrist || wristPrompted) return false;
            wristPrompted = true;
            return true;
        }

        void Offer(Lesson lesson, Role? hand = null)
        {
            if (Showing.HasValue || Done(lesson)) return;
            Showing = lesson;
            Target = hand;
        }
    }
}
