using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using Blockiverse.Core;
using Blockiverse.Gameplay;

namespace Blockiverse.VR
{
    /// <summary>
    /// Draws the continuous-locomotion walk bob as a vertical offset on the XR Origin's camera
    /// offset. When GlideStyle is Bobbing and locomotion is Glide (and not flying), the shared
    /// <see cref="BlockiverseGaitCycle"/> phase is shaped into a subtle vertical oscillation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlockiverseGlideBobController : MonoBehaviour
    {
        [SerializeField] BlockiverseInputRig inputRig;
        [SerializeField] BlockiverseComfortSettings comfortSettings;
        [SerializeField] XROrigin xrOrigin;
        [SerializeField] BlockiverseGaitCycle gaitCycle;
        public const float MaximumOffsetMeters = 0.018f;
        [SerializeField, Range(0f, MaximumOffsetMeters)] float amplitude = 0.015f;
        [SerializeField] float speedFollowRate = 6.0f;

        static readonly List<XRInputSubsystem> ScratchInputSubsystems = new();

        readonly List<XRInputSubsystem> subscribedInputSubsystems = new();
        float lastAppliedBobY;
        float followedSpeed;
        int subsystemRescanCountdown;

        public float Amplitude
        {
            get => amplitude;
            set => amplitude = Mathf.Clamp(value, 0f, MaximumOffsetMeters);
        }

        public BlockiverseGaitCycle GaitCycle => gaitCycle;

        void OnEnable()
        {
            SubscribeToTrackingOriginUpdates();
        }

        void OnDisable()
        {
            foreach (XRInputSubsystem subsystem in subscribedInputSubsystems)
            {
                if (subsystem != null)
                    subsystem.trackingOriginUpdated -= OnTrackingOriginUpdated;
            }

            subscribedInputSubsystems.Clear();
            if (lastAppliedBobY != 0f && xrOrigin != null && xrOrigin.CameraFloorOffsetObject != null)
                xrOrigin.CameraFloorOffsetObject.transform.localPosition -= Vector3.up * lastAppliedBobY;
            ClearAppliedOffset();
        }

        // A recenter (Meta-button long press) or boundary recalibration makes XROrigin rewrite the
        // camera offset's Y absolutely, silently discarding any bob folded into it. Forgetting our
        // applied offset on that signal keeps the next frame from subtracting a bob that the new
        // base height no longer contains. Subsystems can start after OnEnable, so the scan retries
        // on a slow cadence from LateUpdate until one is found.
        void SubscribeToTrackingOriginUpdates()
        {
            SubsystemManager.GetSubsystems(ScratchInputSubsystems);
            foreach (XRInputSubsystem subsystem in ScratchInputSubsystems)
            {
                if (subscribedInputSubsystems.Contains(subsystem))
                    continue;

                subsystem.trackingOriginUpdated -= OnTrackingOriginUpdated;
                subsystem.trackingOriginUpdated += OnTrackingOriginUpdated;
                subscribedInputSubsystems.Add(subsystem);
            }
        }

        void OnTrackingOriginUpdated(XRInputSubsystem subsystem)
        {
            ClearAppliedOffset();
        }

        void Awake()
        {
            if (inputRig == null)
                inputRig = GetComponent<BlockiverseInputRig>();
            if (comfortSettings == null)
                comfortSettings = GetComponent<BlockiverseComfortSettings>();
            if (xrOrigin == null)
                xrOrigin = GetComponent<XROrigin>();
            if (gaitCycle == null)
                gaitCycle = GetComponent<BlockiverseGaitCycle>();
        }

        void LateUpdate() => Advance(Time.deltaTime);

        /// <summary>Advance the camera offset using the same frame interval as the gait.</summary>
        public void Advance(float deltaTime)
        {
            if (xrOrigin == null || xrOrigin.CameraFloorOffsetObject == null)
                return;

            if (--subsystemRescanCountdown <= 0)
            {
                subsystemRescanCountdown = 60;
                SubscribeToTrackingOriginUpdates();
            }

            Transform cameraOffset = xrOrigin.CameraFloorOffsetObject.transform;
            Vector3 localPos = cameraOffset.localPosition;

            // Strip last frame's bob to recover the base height. Other systems (crouch easing, the
            // height reset, the eye-height slider) also write this Y, but they all write a delta on
            // top of whatever is there, so subtracting our own offset recovers the base whether or
            // not they touched it. Absolute writes call ClearAppliedOffset instead.
            localPos.y -= lastAppliedBobY;

            ResolveGaitCycle();

            bool bobbingEnabled = comfortSettings != null &&
                                  comfortSettings.LocomotionMode == BlockiverseLocomotionMode.Glide &&
                                  comfortSettings.GlideStyle == GlideStyle.Bobbing;
            if (!bobbingEnabled || deltaTime <= 0f || amplitude <= 0f || gaitCycle == null || !gaitCycle.isActiveAndEnabled ||
                gaitCycle.IsSuppressed || !gaitCycle.IsGrounded ||
                (inputRig != null && (inputRig.InputSuspended || inputRig.CreativeFlightLocomotionActive || inputRig.SwimLocomotionActive)))
            {
                // An explicit comfort change or a new movement mode takes effect this frame.
                if (lastAppliedBobY != 0f)
                    cameraOffset.localPosition = localPos;
                ClearAppliedOffset();
                return;
            }

            // Follow the gait speed instead of reading it raw. Raw speed drops to zero the frame the
            // stick is released, which would snap the offset to level from wherever the curve was;
            // ramping the amplitude eases the bob in and out while leaving its shape untouched, and
            // doubles as a low-pass over the per-frame jitter in a measured speed.
            // Follow only the visible range. Speed beyond the comfort cap
            // used to leave a frozen offset for several frames after a sprint.
            float visibleSpeed = BlockiverseGaitCycle.WalkSpeedMetersPerSecond *
                MaximumOffsetMeters / Mathf.Max(amplitude, .001f);
            float targetSpeed = gaitCycle.IsStepping ? Mathf.Min(gaitCycle.Speed, visibleSpeed) : 0f;
            float follow = Mathf.Max(.01f, speedFollowRate);
            if (targetSpeed == 0f)
                follow = Mathf.Max(follow, visibleSpeed / .18f);
            followedSpeed = Mathf.MoveTowards(followedSpeed, targetSpeed, follow * deltaTime);

            float newBobY = 0.0f;
            if (followedSpeed > 0f)
            {
                // -cos puts the trough exactly on phase 0, which is the point the gait cycle raises
                // its footfall ahead of, so the step lands as the view drops into the low point.
                float shape = -Mathf.Cos(2f * Mathf.PI * gaitCycle.BobPhase01);
                float strength = followedSpeed / BlockiverseGaitCycle.WalkSpeedMetersPerSecond;
                newBobY = shape * Mathf.Clamp(strength * amplitude, 0f, MaximumOffsetMeters);
            }

            localPos.y += newBobY;
            cameraOffset.localPosition = localPos;
            lastAppliedBobY = newBobY;
        }

        /// <summary>
        /// Forgets the currently applied bob offset without touching the transform. Call this right
        /// after writing an absolute camera-offset height (height reset / eye-height slider) so the
        /// next frame does not subtract a bob that is no longer part of the new base height.
        /// </summary>
        public void ClearAppliedOffset()
        {
            lastAppliedBobY = 0.0f;
            followedSpeed = 0.0f;
        }

        void ResolveGaitCycle()
        {
            if (gaitCycle != null)
                return;

            gaitCycle = GetComponent<BlockiverseGaitCycle>();

            // Rigs generated before the gait cycle existed still need one; the bootstrapper puts it
            // on the prefab, this only covers a stale prefab at runtime.
            if (gaitCycle == null && Application.isPlaying)
            {
                gaitCycle = gameObject.AddComponent<BlockiverseGaitCycle>();

                if (inputRig != null)
                    gaitCycle.Configure(inputRig.CharacterController);
            }
        }
    }
}
