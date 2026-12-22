using UnityEngine;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Core
{
    // UI consumes poses and the current input state, never the XR provider or a simulated cursor.
    public interface IWristInput
    {
        bool WristUnavailable { get; }
        bool OneController { get; }
        Role TurnHand { get; }
        bool WristClick { get; }
        WristHand ReadWrist(Role hand);
        void SetWristReach(bool left, bool right);
        void SignalWrist(Role hand);
    }

    public readonly struct WristHand
    {
        public readonly bool Tracked, Busy, Working;
        public readonly Pose Grip;
        public readonly Ray Aim;

        public WristHand(Pose grip, Ray aim, bool busy, bool working)
        {
            Tracked = true;
            Grip = grip;
            Aim = aim;
            Busy = busy;
            Working = working;
        }
    }

    // World-space UI stays put once summoned. Only the two actual XRI interactors click it.
    public sealed class WristLauncher
    {
        public const float Arm = .60f, Release = .36f, ArmSeconds = .25f, DismissSeconds = .15f;
        public const int WidthPixels = 445, HeightPixels = 410, StatusPixels = 140;
        public const float Width = WidthPixels * .001f, Height = HeightPixels * .001f;
        public const float ActionHeight = (HeightPixels - StatusPixels) * .001f;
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
                if (now - since < ArmSeconds) return false;
                latched = true;
                return true;
            }

            public void Disarm() { facing = false; latched = true; }
        }

        Glance leftGlance, rightGlance;
        float awaySince = -1;
        bool allowLeft, allowRight;

        public bool Open { get; private set; }
        public bool InFront { get; private set; }
        public Role Summoner { get; private set; }
        public Pose Anchor { get; private set; }
        public float Size { get; private set; }
        public bool CanPoint(Role hand) => Open && (hand == Role.Left ? allowLeft : allowRight);

        public void Close()
        {
            if (Open)
            {
                leftGlance.Disarm();
                rightGlance.Disarm();
            }
            Open = allowLeft = allowRight = false;
            awaySince = -1;
        }

        public bool Tick(float now, Pose head, WristHand left, WristHand right,
            bool unavailable, bool oneController, Role turnHand, bool click, float scale)
        {
            if (unavailable || (!left.Tracked && !right.Tracked))
            {
                if (Open) Close();
                leftGlance = rightGlance = default;
                return false;
            }
            bool working = left.Working || right.Working;
            if (Open)
            {
                if (click && InFront) { Close(); return false; }
                var direction = Anchor.position - head.position;
                if (Vector3.Dot(head.forward, direction.normalized) < Away)
                {
                    if (awaySince < 0) awaySince = now;
                    if (now - awaySince >= DismissSeconds) { Close(); return false; }
                }
                else awaySince = -1;
                if (!click)
                {
                    UpdateEntry(ref allowLeft, left, Role.Left);
                    UpdateEntry(ref allowRight, right, Role.Right);
                    return false;
                }
            }

            bool l = leftGlance.Ready(now, head, left, working);
            bool r = rightGlance.Ready(now, head, right, working);
            if (!click && !l && !r) return false;
            var hand = click ? turnHand : l ? Role.Left : Role.Right;
            WristHand source = hand == Role.Left ? left : right;
            if (!source.Tracked) return false;
            InFront = click || oneController;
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
            // Shift the panel, not the pointer. If no clear position is available, eligibility
            // still requires moving off the panel and returning with both buttons released.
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
            allowLeft = allowRight = false;
            UpdateEntry(ref allowLeft, left, Role.Left);
            UpdateEntry(ref allowRight, right, Role.Right);
            return true;
        }

        static bool Near(WristHand hand, Vector3 point) => hand.Tracked &&
            Vector3.Dot((point - hand.Aim.origin).normalized, hand.Aim.direction) > .990268f;

        void UpdateEntry(ref bool enabled, WristHand sample, Role role)
        {
            if (!sample.Tracked || sample.Working || (!InFront && Summoner == role))
            {
                enabled = false;
                return;
            }
            if (enabled) return;
            var inv = Quaternion.Inverse(Anchor.rotation);
            Vector3 o = inv * (sample.Aim.origin - Anchor.position), d = inv * sample.Aim.direction;
            if (d.z <= .001f || o.z >= 0) { enabled = true; return; }
            var at = o - d * (o.z / d.z);
            enabled = Mathf.Abs(at.x) > Width * Size * .5f || Mathf.Abs(at.y) > Height * Size * .5f;
        }
    }
}
