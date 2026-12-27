using UnityEngine;

namespace Blockiverse.MetaAvatars
{
    /// <summary>
    /// Read-only SDK joint diagnostics, in unscaled tracking metres.
    /// A previous solved skeleton must never feed back into the next grip.
    /// </summary>
    public readonly struct AvatarArmReach
    {
        public readonly Vector3 Shoulder, Elbow, Wrist;
        public readonly float Upper, Forearm;
        // Compare segments in rig space. Never drive the tracked controller
        // from the previous skeleton or record a person's arm measurements.
        public bool ChangesLength(in AvatarArmReach reference) => Valid && reference.Valid &&
            (Mathf.Abs(Upper - reference.Upper) > .03f || Mathf.Abs(Forearm - reference.Forearm) > .03f);
        public bool WristKink(Vector3 grip) => Valid && (grip - Wrist).sqrMagnitude > .0025f &&
            Vector3.Angle(Wrist - Elbow, grip - Wrist) > 75f;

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

        // The tracked source is the controller grip, not the anatomical wrist.
        // Flag a persistent gap larger than a hand without recording body data.
        public bool Detached(Vector3 grip) => Valid && (Wrist - grip).sqrMagnitude > .18f * .18f;
    }
}
