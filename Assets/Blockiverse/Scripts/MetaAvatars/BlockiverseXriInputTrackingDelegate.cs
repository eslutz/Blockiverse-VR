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

        // Meta's avatar sample consumes OVRInput controller anchors. The runtime controller
        // model then applies (0, -.03, -.04) and -60° X to recover OpenXR grip space
        // (Meta XR Core, OVRRuntimeController). Invert that rigid
        // transform once at the SDK boundary. The IK solver can now locate the wrist
        // behind the grip rather than folding it below an upright handle. Leave both
        // XRI poses, held model, interaction reach and replicated grip untouched.
        static readonly Quaternion AnchorRotation = Quaternion.AngleAxis(60f, Vector3.right);
        static readonly Vector3 GripInAnchor = new(0, -.03f, -.04f);

        protected override void FilterInput(ref OvrAvatarInputTrackingState tracking)
        {
            base.FilterInput(ref tracking);
            if (tracking.leftControllerActive) ConvertGrip(ref tracking.leftController);
            if (tracking.rightControllerActive) ConvertGrip(ref tracking.rightController);
        }

        static void ConvertGrip(ref CAPI.ovrAvatar2Transform grip)
        {
            Quaternion controller = (Quaternion)grip.orientation * AnchorRotation;
            grip.position = (Vector3)grip.position - controller * GripInAnchor;
            grip.orientation = controller;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // Diagnostic flags for the paired headset check. Never log or save raw poses,
        // body dimensions, account identifiers, or microphone data.
        struct ArmCheck
        {
            bool joints, flexed, detached, compressed, wristKink, near, nearFlexed;
            AvatarArmReach reference;
            int frames, streak;

            public void Sample(bool left, in AvatarArmReach arm, Vector3 grip)
            {
                if (arm.Valid && !reference.Valid) reference = arm;
                compressed |= arm.ChangesLength(reference);
                wristKink |= arm.WristKink(grip);
                bool close = arm.Valid && (grip - arm.Shoulder).sqrMagnitude < .35f * .35f;
                near |= close;
                nearFlexed |= close && arm.Flexion >= 50;
                joints |= arm.Valid;
                flexed |= arm.Valid && arm.Flexion >= 32;
                streak = arm.Detached(grip) ? streak + 1 : 0;
                detached |= streak >= 12;
                if (++frames < 720) return;
                Debug.Log($"[ArmCheck] {(left ? "left" : "right")} joints={joints} bent={flexed} detached={detached} near={near} bentNear={nearFlexed} changedLength={compressed} wristKink={wristKink}");
                this = default;
            }
        }

        ArmCheck leftCheck, rightCheck;
#endif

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
                inputTrackingState.leftController = Hand(leftHand, true);
            }

            if (HasPose(rightHand, XRController.rightHand))
            {
                inputTrackingState.rightControllerActive = true;
                inputTrackingState.rightControllerVisible = true;
                inputTrackingState.rightController = Hand(rightHand, false);
            }

            return true;
        }

        CAPI.ovrAvatar2Transform Hand(Transform source, bool left)
        {
            // The SDK owns shoulder motion, arm lengths and elbow flexion.
            // Feed the same raw XRI grip that owns the equipped model. Never
            // shorten its reach based on last frame's shoulder or wrist.
            var result = ToTrackingSpace(trackingOrigin, source);
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Debug.isDebugBuild)
            {
                AvatarArmReach arm = default;
                var entity = manager == null ? null : manager.LocalEntity;
                if (entity != null) entity.TryArm(left, out arm);
                if (left) leftCheck.Sample(true, arm, result.position);
                else rightCheck.Sample(false, arm, result.position);
            }
#endif
            return result;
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
