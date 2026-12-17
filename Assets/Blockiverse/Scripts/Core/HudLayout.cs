using UnityEngine;

namespace Blockiverse.Core
{
    // Stable identifiers for local preferences. No part of this is sent to a world or player.
    public enum HudPanel { None, Clock, Vitals, Belt, Hint, Notice, Pin }

    public interface IHudGrabSource
    {
        bool TryGetHudPointer(out Pose aim, out bool gripping);
    }

    public sealed class HudLayout
    {
        public const int PanelCount = (int)HudPanel.Pin;
        readonly Pose?[] poses = new Pose?[PanelCount + 1];
        public int Revision { get; private set; }

        public Pose? this[HudPanel panel]
        {
            get => poses[(int)panel];
            set
            {
                poses[(int)panel] = value.HasValue && Valid(value.Value) ? Constrain(value.Value) : null;
                Revision++;
            }
        }

        static bool Valid(Pose pose)
        {
            var rotation = pose.rotation;
            return float.IsFinite(pose.position.sqrMagnitude) &&
                Quaternion.Dot(rotation, rotation) is > .9f and < 1.1f;
        }

        // Keep each panel in front, comfortably legible and reachable for the next grab.
        public static Pose Constrain(Pose pose)
        {
            Vector3 p = pose.position;
            p.z = Mathf.Clamp(p.z, .78f, 1.65f);
            p.x = Mathf.Clamp(p.x, -.82f * p.z, .82f * p.z);
            p.y = Mathf.Clamp(p.y, -.75f * p.z, .75f * p.z);
            Quaternion facing = Quaternion.LookRotation(p, Vector3.up);
            return new Pose(p, Quaternion.RotateTowards(facing, pose.rotation.normalized, 53f));
        }

        // Drag at the actual hit point. The ray points, wrist rotation tilts the panel,
        // and bringing the controller toward the player also adjusts reading distance.
        public static Pose Drag(Pose panel, Pose start, Pose now, float reach)
        {
            var rotation = now.rotation * Quaternion.Inverse(start.rotation);
            var initialHit = start.position + start.rotation * Vector3.forward * reach;
            var hit = now.position + now.rotation * Vector3.forward * reach;
            return Constrain(new Pose(hit + rotation * (panel.position - initialHit), rotation * panel.rotation));
        }

        public static bool TryHit(Pose panel, Vector2 size, Pose pointer, out float distance)
        {
            var ray = new Ray(pointer.position, pointer.rotation * Vector3.forward);
            if (!new Plane(panel.rotation * Vector3.forward, panel.position).Raycast(ray, out distance))
                return false;
            Vector3 hit = Quaternion.Inverse(panel.rotation) * (ray.GetPoint(distance) - panel.position);
            return Mathf.Abs(hit.x) <= size.x * .5f + .012f && Mathf.Abs(hit.y) <= size.y * .5f + .012f;
        }
    }
}
