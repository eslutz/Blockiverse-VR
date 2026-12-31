using UnityEngine;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Core
{
    // UI consumes poses and the current input state, never the XR provider or a simulated cursor.
    public interface IWristInput : IWorldPanelInput
    {
        bool WristUnavailable { get; }
        bool OneController { get; }
        Role TurnHand { get; }
        bool WristClick { get; }
        WristHand ReadWrist(Role hand);
        void SignalWrist(Role hand);
        void SetWristPointer(Role? hand);
    }

    public readonly struct WristHand
    {
        public readonly bool Tracked, Busy, Working;
        public readonly Pose Grip;
        public readonly Ray Aim;
        public static System.Func<bool, Vector3?> LocalJoint;

        public WristHand(Pose grip, Ray aim, bool busy, bool working)
        {
            Tracked = true;
            Grip = grip;
            Aim = aim;
            Busy = busy;
            Working = working;
        }
    }

    // World-space UI stays put once summoned. The active XRI interactor clicks it.
    public sealed class WristLauncher
    {
        public const float Arm = .60f, Release = .36f, ArmSeconds = .25f, DismissSeconds = .15f;
        public const int WidthPixels = 445, HeightPixels = 410;
        public const float Width = WidthPixels * .001f, Height = HeightPixels * .001f;
        public const float Offset = .17f;
        const float Look = .819152f;  // cos(35 degrees)
        const float Away = .573576f;  // cos(55 degrees)

        struct Glance
        {
            float since;
            bool facing, latched;

            public bool Ready(float now, Pose head, WristHand hand, bool blocked)
            {
                if (!hand.Tracked)
                {
                    this = default;
                    return false;
                }
                var direction = hand.Grip.position - head.position;
                float distance = direction.magnitude;
                if (distance < .1f) { facing = false; return false; }
                direction /= distance;
                var palm = hand.Grip.rotation * (Quaternion.Euler(50, 0, 0) * Vector3.forward);
                float cosine = Vector3.Dot(palm, direction);
                if (cosine < Release) latched = false;
                if (latched || blocked || hand.Busy || cosine < (facing ? Release : Arm) ||
                    Vector3.Dot(head.forward, direction) < Look)
                {
                    facing = false;
                    return false;
                }
                if (!facing)
                {
                    facing = true;
                    since = now;
                }
                return now - since >= ArmSeconds;
            }

            public void Disarm() { facing = false; latched = true; }
        }

        Glance leftGlance, rightGlance;
        float awaySince = -1;

        public bool Open { get; private set; }
        public bool ButtonVisible { get; private set; }
        public bool Visible => Open || ButtonVisible;
        public Role Opposite => Summoner == Role.Left ? Role.Right : Role.Left;
        public bool InFront { get; private set; }
        public Role Summoner { get; private set; }
        public Pose Anchor { get; private set; }
        public float Size { get; private set; }
        public bool CanPoint(Role hand, in WristHand sample) =>
            Visible && sample.Tracked && !sample.Working && (InFront || Summoner != hand);

        public void Close()
        {
            if (Open)
            {
                leftGlance.Disarm();
                rightGlance.Disarm();
            }
            Open = false;
            ButtonVisible = false;
            awaySince = -1;
        }

        public bool Tick(float now, Pose head, WristHand left, WristHand right,
            bool unavailable, bool oneController, Role turnHand, bool click, float scale)
        {
            if (unavailable || (!left.Tracked && !right.Tracked))
            {
                Close();
                leftGlance = rightGlance = default;
                return false;
            }
            bool working = left.Working || right.Working;
            if (Open)
            {
                if (click || (!InFront && (!left.Tracked || !right.Tracked))) { Close(); return false; }
                var direction = Anchor.position - head.position;
                if (Vector3.Dot(head.forward, direction.normalized) < Away)
                {
                    if (awaySince < 0) awaySince = now;
                    if (now - awaySince >= DismissSeconds) { Close(); return false; }
                }
                else awaySince = -1;
                return false;
            }

            if (click) return ShowMenu(head, left, right, turnHand, true, scale);
            bool blocked = working || oneController || !left.Tracked || !right.Tracked;
            bool l = leftGlance.Ready(now, head, left, blocked);
            bool r = rightGlance.Ready(now, head, right, blocked);
            if (!l && !r) { ButtonVisible = false; return false; }
            if (!ButtonVisible || !(Summoner == Role.Left ? l : r))
            {
                bool preferLeft = Vector3.Dot(head.forward, (left.Grip.position - head.position).normalized)
                    >= Vector3.Dot(head.forward, (right.Grip.position - head.position).normalized);
                Summoner = l && (!r || preferLeft) ? Role.Left : Role.Right;
            }
            ButtonVisible = true;
            InFront = false;
            var grip = Summoner == Role.Left ? left.Grip : right.Grip;
            var joint = WristHand.LocalJoint?.Invoke(Summoner == Role.Left);
            var wrist = joint.HasValue && (joint.Value - grip.position).sqrMagnitude < .04f
                ? joint.Value : grip.position - grip.up * .105f - grip.forward * .035f;
            var position = wrist + (head.position - wrist).normalized * .039f;
            Anchor = new Pose(position, Quaternion.LookRotation(position - head.position, head.up));
            Size = Mathf.Clamp(scale, .85f, 1.35f);
            return false;
        }

        public bool SelectButton(Role pointer, Pose head, WristHand left, WristHand right, float scale)
        {
            if (!ButtonVisible || pointer != Opposite || !left.Tracked || !right.Tracked ||
                left.Working || right.Working) return false;
            return ShowMenu(head, left, right, Summoner, false, scale);
        }

        bool ShowMenu(Pose head, WristHand left, WristHand right, Role hand, bool inFront, float scale)
        {
            WristHand source = hand == Role.Left ? left : right;
            if (!source.Tracked) return false;
            ButtonVisible = false;
            InFront = inFront;
            Summoner = hand;
            float side = hand == Role.Left ? -1 : 1;
            var yaw = Quaternion.Euler(0, head.rotation.eulerAngles.y, 0);
            Vector3 point = InFront
                ? head.position + yaw * Quaternion.Euler(28, 25 * side, 0) * Vector3.forward
                : source.Grip.position + source.Grip.right * (side * Offset);
            float distance = InFront ? 1 : Mathf.Clamp(Vector3.Distance(head.position, point), .32f, .85f);
            var directionToPanel = (point - head.position).normalized;
            if (directionToPanel.sqrMagnitude < .5f) directionToPanel = head.forward;
            Size = distance * Mathf.Clamp(scale, .85f, 1.35f);
            // Prefer a clear position. If the pointer already crosses the
            // panel, a free hand may hover immediately without a press.
            for (int step = 0; step < 5; step++)
            {
                point = head.position + directionToPanel * distance;
                if (!Near(left, point) && !Near(right, point)) break;
                directionToPanel = (directionToPanel + yaw * new Vector3(side * .09f, -.055f, 0)).normalized;
            }
            var eye = head.position - (InFront ? Vector3.zero : yaw * (Vector3.right * (.075f * side)));
            Anchor = new Pose(point, Quaternion.LookRotation(point - eye, Vector3.up));
            awaySince = -1;
            Open = true;
            return true;
        }

        static bool Near(WristHand hand, Vector3 point) => hand.Tracked &&
            Vector3.Dot((point - hand.Aim.origin).normalized, hand.Aim.direction) > .990268f;
    }
}
