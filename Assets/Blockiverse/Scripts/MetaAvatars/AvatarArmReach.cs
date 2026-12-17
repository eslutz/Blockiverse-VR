using UnityEngine;

namespace Blockiverse.MetaAvatars
{
    /// <summary>
    /// Constrain only the avatar's IK targets, in metres in unscaled tracking
    /// space. The controller, ray, grab and locomotion transforms stay raw.
    /// </summary>
    public readonly struct AvatarArmReach
    {
        public readonly Vector3 Shoulder, Elbow, Wrist;
        public readonly float Upper, Forearm;

        public AvatarArmReach(Vector3 shoulder, Vector3 elbow, Vector3 wrist)
        {
            Shoulder = shoulder;
            Elbow = elbow;
            Wrist = wrist;
            Upper = Vector3.Distance(shoulder, elbow);
            Forearm = Vector3.Distance(elbow, wrist);
        }

        // During an avatar swap the monitor can briefly contain no pose.
        public bool Valid => Upper is > .12f and < .52f && Forearm is > .12f and < .48f;
        public float Flexion => Vector3.Angle(Elbow - Shoulder, Wrist - Elbow);

        public Pose Constrain(Pose grip, Vector3 wristInGrip, Vector3 outside)
        {
            if (!Valid) return grip;
            Vector3 target = grip.position + grip.rotation * wristInGrip;
            Vector3 offset = target - Shoulder;
            float distance = offset.magnitude;
            float span = Upper + Forearm;
            // Leave lost tracking, outliers and hands tucked against the
            // shoulder to the SDK's normal tracking filters.
            if (distance < Mathf.Abs(Upper - Forearm) + .025f || distance > 1.15f) return grip;

            Vector3 axis = offset / distance;
            // At full extension a two-link chain has no unique elbow plane.
            // Ease through the final 10% of reach and retain ~23 degrees
            // of flexion, with a continuous first derivative at the join.
            float start = .88f * span, soft = .10f * span;
            float reach = distance <= start ? distance :
                start + soft * (1 - Mathf.Exp(-(distance - start) / soft));
            target = Shoulder + axis * reach;

            // The last solved elbow gives a stable bend plane, including
            // when crossing the midline. At the singularity prefer down
            // and out, mirrored in the avatar's own shoulder frame.
            Vector3 bend = Vector3.ProjectOnPlane(Elbow - Shoulder, axis);
            Vector3 relaxed = Vector3.ProjectOnPlane(Vector3.down + outside * .62f, axis);
            if (relaxed.sqrMagnitude < .0001f) relaxed = Vector3.ProjectOnPlane(outside, axis);
            Vector3 pole = Vector3.Lerp(relaxed.normalized, bend.normalized,
                Mathf.InverseLerp(.015f, .10f, bend.magnitude));
            if (pole.sqrMagnitude < .001f) pole = relaxed;
            float along = (Upper * Upper + reach * reach - Forearm * Forearm) / (2 * reach);
            float radius = Mathf.Sqrt(Mathf.Max(0, Upper * Upper - along * along));
            Vector3 elbow = Shoulder + axis * along + pole.normalized * radius;
            Vector3 forearm = (target - elbow).normalized;
            Vector3 palm = grip.rotation * -wristInGrip.normalized;
            float angle = Vector3.Angle(forearm, palm);
            // Retain pronation and supination. Swing only the excess angle
            // around the wrist, without rotating the underlying XRI pose.
            float limit = Mathf.Lerp(76, 53, Mathf.InverseLerp(.7f, .98f, reach / span));
            if (angle <= limit && distance <= start) return grip;
            Quaternion rotation = grip.rotation;
            if (angle > limit)
            {
                Quaternion correction = Quaternion.FromToRotation(palm, forearm);
                rotation = Quaternion.RotateTowards(Quaternion.identity, correction, angle - limit) * rotation;
            }
            return new Pose(target - rotation * wristInGrip, rotation);
        }
    }
}
