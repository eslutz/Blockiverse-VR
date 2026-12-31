using Unity.XR.CoreUtils;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;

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

        public HeightRecovery Recovery
        {
            get
            {
                if (origin == null) return HeightRecovery.None;
                if (settings == null || !settings.RealPlayerHeightEnabled) return HeightRecovery.Recalibrate;
                float tracked = origin.Camera != null ? origin.Camera.transform.localPosition.y : 0f;
                return TracksFloor(tracked) ? HeightRecovery.None : HeightRecovery.RestoreOffset;
            }
        }

        bool TracksFloor(float tracked) =>
            origin.CurrentTrackingOriginMode == TrackingOriginModeFlags.Floor ||
            (origin.CurrentTrackingOriginMode == TrackingOriginModeFlags.Unknown &&
                (origin.RequestedTrackingOriginMode == XROrigin.TrackingOriginMode.Floor ||
                 origin.RequestedTrackingOriginMode == XROrigin.TrackingOriginMode.NotSpecified && tracked > 0f));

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

        // The destination must fit the *standing* capsule and eyes even if
        // the player crouched before sitting or stood up in the real room.
        internal int StandingClearance
        {
            get
            {
                float eye = origin != null && origin.Camera != null ?
                    origin.Camera.transform.localPosition.y + standingOffset : DefaultStandingEyeHeight;
                float height = body != null ? body.StandingCapsuleHeightMeters : PlayerCapsule.StandingHeight;
                return Mathf.Max(height, eye) > 2f ? 3 : 2;
            }
        }

        internal bool TrySetSeatPose(BlockPosition cell, bool seated, CharacterController controller, Vector3 facing = default)
        {
            if (origin == null || origin.Camera == null || origin.CameraFloorOffsetObject == null ||
                !HasTrackedHead || !float.IsFinite(origin.CameraInOriginSpaceHeight)) return false;
            if (!calibrated) ApplyHeight(0f);
            if (!calibrated || calibratedForFloor && origin.Camera.transform.localPosition.y <= 0f) return false;
            bool enabled = controller != null && controller.enabled;
            if (enabled) controller.enabled = false;
            try
            {
                // Use the tracked room offset (including any crouch) only to
                // align the origin with the floor. Resolve the new stance in
                // this same update, before physics or rendering sees it.
                var target = new Vector3(cell.X + .5f,
                    cell.Y + (seated ? .5f : 0f) + origin.CameraInOriginSpaceHeight, cell.Z + .5f);
                if (!origin.MoveCameraToWorldLocation(target)) return false;
                if (seated && facing.sqrMagnitude > .5f)
                    origin.MatchOriginUpCameraForward(Vector3.up, facing);
                UpdateStance(false, seated, false, float.PositiveInfinity);
            }
            finally { if (enabled) controller.enabled = true; }
            BlockiverseRigPlacement.NotifyRelocation(origin.transform);
            return true;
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
            bool floor = TracksFloor(tracked);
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
