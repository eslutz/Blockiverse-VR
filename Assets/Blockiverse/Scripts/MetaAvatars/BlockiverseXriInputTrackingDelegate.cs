using Oculus.Avatar2;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using InputTrackingState = UnityEngine.XR.InputTrackingState;

namespace Blockiverse.MetaAvatars
{
    /// <summary>
    /// Feeds the Meta Avatars body solver from the XRI rig's own transforms instead of
    /// OVRInput. The Avatar SDK expects poses in tracking space — relative to the entity
    /// root, which Blockiverse pins to the XR Origin (rig root, floor level) — so every
    /// pose is converted from world space into rig-local space here.
    ///
    /// Deliberate consequence: everything between the rig root and the source transforms
    /// counts as tracking data, including synthetic Camera Offset motion — the glide walk
    /// bob (BlockiverseGlideBobController, ±1.5 cm) rides into the avatar pose and the
    /// network stream. That is wanted (the presented body bobs in step with the view);
    /// any future system writing larger offsets into Camera Offset should revisit this.
    /// </summary>
    public sealed class BlockiverseXriInputTrackingDelegate : OvrAvatarInputTrackingDelegate
    {
        readonly Transform trackingOrigin;
        readonly Transform head;
        readonly Transform leftHand;
        readonly Transform rightHand;
        readonly BlockiverseXriAvatarInputManager manager;
        HandFit leftFit, rightFit;

#if UNITY_ANDROID && !UNITY_EDITOR
        // Diagnostic flags for the paired headset check. Never log or save raw poses,
        // body dimensions, account identifiers, or microphone data.
        struct ArmCheck
        {
            bool joints, flexed, assisted;
            int frames;

            public void Sample(bool left, bool ready, bool bent, bool corrected)
            {
                joints |= ready;
                flexed |= bent;
                assisted |= corrected;
                if (++frames < 720) return;
                Debug.Log($"[ArmCheck] {(left ? "left" : "right")} joints={joints} bent={flexed} assisted={assisted}");
                this = default;
            }
        }

        ArmCheck leftCheck, rightCheck;
        void CheckArm(bool left, bool ready, bool bent, bool corrected)
        {
            if (left) leftCheck.Sample(true, ready, bent, corrected);
            else rightCheck.Sample(false, ready, bent, corrected);
        }
#endif

        struct HandFit
        {
            Vector3 wristOffset;
            Pose previous;
            bool valid;
            int frame;

            public Pose Fit(in AvatarArmReach arm, Pose grip, Vector3 outside)
            {
                if (valid && Time.frameCount - frame > 4) valid = false;
                if (!valid) wristOffset = new Vector3(0, -.025f, -.075f);
                // Learn the device-to-wrist offset from stable, bent poses.
                // Never learn from a stretched arm or a stale pose.
                if (valid && frame != Time.frameCount && arm.Flexion > 32 &&
                    Vector3.Distance(grip.position, previous.position) < .018f &&
                    Quaternion.Angle(grip.rotation, previous.rotation) < 6)
                {
                    Vector3 sample = Quaternion.Inverse(previous.rotation) * (arm.Wrist - previous.position);
                    if (sample.magnitude is > .035f and < .15f && sample.z < -.015f)
                        wristOffset = Vector3.Lerp(wristOffset, sample, .08f);
                }
                frame = Time.frameCount;
                valid = true;
                previous = arm.Constrain(grip, wristOffset, outside);
                return previous;
            }
        }

        public BlockiverseXriInputTrackingDelegate(Transform trackingOrigin, Transform head, Transform leftHand, Transform rightHand,
            BlockiverseXriAvatarInputManager manager = null)
        {
            this.trackingOrigin = trackingOrigin;
            this.head = head;
            this.leftHand = leftHand;
            this.rightHand = rightHand;
            this.manager = manager;
        }

        // The driver preserves its last Transform when OpenXR loses a grip or the
        // HMD is suspended. Use the tracking bits as well as the object's lifetime.
        internal static bool Tracked(TrackedDevice device)
        {
            const InputTrackingState pose = InputTrackingState.Position | InputTrackingState.Rotation;
            return device != null && device.added && device.enabled && device.isTracked.isPressed &&
                ((InputTrackingState)device.trackingState.ReadValue() & pose) == pose;
        }

        internal static bool HasPose(Transform source, TrackedDevice device) =>
            source != null && source.gameObject.activeInHierarchy && Tracked(device);

        public override bool GetRawInputTrackingState(out OvrAvatarInputTrackingState inputTrackingState)
        {
            inputTrackingState = default;

            if (trackingOrigin == null || !HasPose(head, InputSystem.GetDevice<XRHMD>()))
                return false;

            inputTrackingState.headsetActive = true;
            inputTrackingState.headset = ToTrackingSpace(trackingOrigin, head);

            if (HasPose(leftHand, XRController.leftHand))
            {
                inputTrackingState.leftControllerActive = true;
                inputTrackingState.leftControllerVisible = true;
                inputTrackingState.leftController = Hand(leftHand, true, ref leftFit);
            }

            if (HasPose(rightHand, XRController.rightHand))
            {
                inputTrackingState.rightControllerActive = true;
                inputTrackingState.rightControllerVisible = true;
                inputTrackingState.rightController = Hand(rightHand, false, ref rightFit);
            }

            return true;
        }

        CAPI.ovrAvatar2Transform Hand(Transform source, bool left, ref HandFit fit)
        {
            var entity = manager == null ? null : manager.LocalEntity;
            if (entity == null || !entity.TryArm(left, out var arm))
            {
                fit = default;
#if UNITY_ANDROID && !UNITY_EDITOR
                if (Debug.isDebugBuild) CheckArm(left, false, false, false);
#endif
                return ToTrackingSpace(trackingOrigin, source);
            }
            ComputeTrackingSpacePose(trackingOrigin.position, trackingOrigin.rotation, trackingOrigin.lossyScale,
                source.position, source.rotation, out var position, out var rotation);
            Vector3 side = Quaternion.Inverse(trackingOrigin.rotation) * head.right;
            var result = fit.Fit(arm, new Pose(position, rotation), left ? -side : side);
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Debug.isDebugBuild)
                CheckArm(left, true, arm.Flexion >= 32,
                    (result.position - position).sqrMagnitude > .000025f || Quaternion.Angle(rotation, result.rotation) > 2);
#endif
            return new CAPI.ovrAvatar2Transform(result.position, result.rotation);
        }

        static CAPI.ovrAvatar2Transform ToTrackingSpace(Transform origin, Transform source)
        {
            ComputeTrackingSpacePose(
                origin.position, origin.rotation, origin.lossyScale,
                source.position, source.rotation,
                out Vector3 localPosition, out Quaternion localRotation);
            return new CAPI.ovrAvatar2Transform(localPosition, localRotation);
        }

        /// <summary>
        /// World pose -> tracking-space pose. Division by the origin's scale mirrors
        /// Transform.InverseTransformPoint, so a player-size-scaled rig hands the solver
        /// unscaled tracking data and the entity root's own scale re-applies the size.
        /// </summary>
        public static void ComputeTrackingSpacePose(
            Vector3 originPosition,
            Quaternion originRotation,
            Vector3 originScale,
            Vector3 worldPosition,
            Quaternion worldRotation,
            out Vector3 localPosition,
            out Quaternion localRotation)
        {
            Quaternion inverseRotation = Quaternion.Inverse(originRotation);
            Vector3 rotated = inverseRotation * (worldPosition - originPosition);
            localPosition = new Vector3(
                originScale.x != 0.0f ? rotated.x / originScale.x : rotated.x,
                originScale.y != 0.0f ? rotated.y / originScale.y : rotated.y,
                originScale.z != 0.0f ? rotated.z / originScale.z : rotated.z);
            localRotation = inverseRotation * worldRotation;
        }
    }
}
