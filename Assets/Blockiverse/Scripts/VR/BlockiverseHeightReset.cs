using Unity.XR.CoreUtils;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine;
using Blockiverse.Core;

namespace Blockiverse.VR
{
    public sealed class BlockiverseHeightReset : MonoBehaviour, IBlockiverseHeightReset
    {
        const float DefaultStandingEyeHeight = BlockiverseComfortSettings.FixedStandingEyeHeight;

        [SerializeField] XROrigin origin;
        [SerializeField] BlockiverseComfortSettings settings;

        const float StanceSpeed = 3f;
        const float EyeClearance = .1f;
        const float SeatedEyeHeight = .82f;

        BlockiversePlayerBodyManipulator body;
        TrackedPoseDriver head;
        bool headsetBound;
        bool calibrated;
        bool calibratedForFloor;
        bool realHeight;
        bool sitting;
        bool crouching;
        float requestedEyeHeight = DefaultStandingEyeHeight;
        float standingOffset;
        float drop;

        public void Configure(XROrigin xrOrigin, BlockiverseComfortSettings comfortSettings,
            BlockiversePlayerBodyManipulator manipulator = null)
        {
            if (origin != xrOrigin)
                calibrated = false;
            origin = xrOrigin;
            settings = comfortSettings;
            body = manipulator;
            head = origin != null && origin.Camera != null
                ? origin.Camera.GetComponent<TrackedPoseDriver>() : null;
        }

        public void ResetHeight() => ApplyStandingEyeHeight(DefaultStandingEyeHeight);

        public void ApplyStandingEyeHeight(float standingEyeHeight)
        {
            requestedEyeHeight = standingEyeHeight;
            calibrated = false;
            // The settings panel may be ready before the origin has a camera.
            // Store the device-origin reference now and defer pose calibration.
            if (origin != null && origin.Camera == null)
                origin.CameraYOffset = standingEyeHeight;
            ApplyHeight(0f);
        }

        public void UpdateStance(bool crouchRequested, bool seated, bool descending, float deltaTime)
        {
            sitting = seated;
            crouching = seated || (crouchRequested && !descending);
            ApplyHeight(deltaTime);
        }

        internal bool HasTrackedHead
        {
            get
            {
                // A desktop rig may have no HMD. Once bound, losing the entire
                // device must not silently switch the live rig to desktop rules.
                headsetBound |= head != null && head.trackingStateInput.action is { } tracking &&
                    tracking.controls.Count != 0;
                return !headsetBound || BlockiverseControllerAnchor.HasTrackedPose(head);
            }
        }

        void ApplyHeight(float deltaTime)
        {
            if (origin == null || origin.Camera == null || origin.CameraFloorOffsetObject == null)
                return;

            // Never calibrate against a stale pose during headset removal. Keep the
            // baseline across suspension so returning while ducked cannot raise the view.
            if (!HasTrackedHead)
                return;

            float tracked = origin.Camera.transform.localPosition.y;
            bool floor = origin.CurrentTrackingOriginMode == TrackingOriginModeFlags.Floor ||
                (origin.CurrentTrackingOriginMode == TrackingOriginModeFlags.Unknown &&
                    (origin.RequestedTrackingOriginMode == XROrigin.TrackingOriginMode.Floor ||
                     origin.RequestedTrackingOriginMode == XROrigin.TrackingOriginMode.NotSpecified && tracked > 0f));
            if (!float.IsFinite(tracked) || (floor && tracked <= 0f))
                return;

            bool useRealHeight = settings != null && settings.RealPlayerHeightEnabled;
            if (!calibrated || floor != calibratedForFloor || useRealHeight != realHeight)
            {
                realHeight = useRealHeight;
                calibratedForFloor = floor;
                calibrated = true;
                // Device tracking reports displacement from a seated zero. Floor
                // tracking already includes the user's physical height.
                standingOffset = floor ? (realHeight ? 0f : requestedEyeHeight - tracked) : requestedEyeHeight;
                origin.CameraYOffset = requestedEyeHeight;
            }

            float unposedEye = Mathf.Max(BlockiversePlayerBodyManipulator.MinTrackedCapsuleHeight,
                tracked + standingOffset);
            float crouchHeight = body != null ? body.CrouchCapsuleHeightMeters :
                BlockiversePlayerBodyManipulator.DefaultCrouchCapsuleHeight;
            float targetEye = sitting ? SeatedEyeHeight : crouchHeight - EyeClearance;
            float targetDrop = crouching ? Mathf.Max(0f, unposedEye - targetEye) : 0f;
            drop = Mathf.MoveTowards(drop, targetDrop, StanceSpeed * deltaTime);
            drop = Mathf.Min(drop, unposedEye - BlockiversePlayerBodyManipulator.MinTrackedCapsuleHeight);

            // XROrigin may reset the floor transform on recenter or session recovery.
            // Recompose from the baseline every frame, never from the previous offset.
            Transform cameraOffset = origin.CameraFloorOffsetObject.transform;
            Vector3 offset = cameraOffset.localPosition;
            float desiredOffset = unposedEye - drop - tracked;
            if (!Mathf.Approximately(offset.y, desiredOffset))
            {
                offset.y = desiredOffset;
                cameraOffset.localPosition = offset;
            }

            if (body != null)
            {
                body.Crouching = crouching;
                body.UseRealPlayerHeight = realHeight;
                body.SyncCapsule();
            }
        }
    }
}
