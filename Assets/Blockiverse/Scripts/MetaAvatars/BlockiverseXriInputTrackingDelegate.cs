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

        public BlockiverseXriInputTrackingDelegate(Transform trackingOrigin, Transform head, Transform leftHand, Transform rightHand)
        {
            this.trackingOrigin = trackingOrigin;
            this.head = head;
            this.leftHand = leftHand;
            this.rightHand = rightHand;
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
                inputTrackingState.leftController = ToTrackingSpace(trackingOrigin, leftHand);
            }

            if (HasPose(rightHand, XRController.rightHand))
            {
                inputTrackingState.rightControllerActive = true;
                inputTrackingState.rightControllerVisible = true;
                inputTrackingState.rightController = ToTrackingSpace(trackingOrigin, rightHand);
            }

            return true;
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
