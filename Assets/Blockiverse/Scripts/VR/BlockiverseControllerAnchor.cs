using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using Blockiverse.Core;

namespace Blockiverse.VR
{
    /// <summary>
    /// Identifies a controller anchor's hand role. Controller pose is driven natively by the
    /// <see cref="TrackedPoseDriver"/> on the same GameObject (configured by the rig), so this
    /// component only carries the role used by haptics, avatars, and interaction wiring.
    /// </summary>
    public sealed class BlockiverseControllerAnchor : MonoBehaviour, IControllerTrackingState
    {
        [SerializeField] BlockiverseControllerRole role;
        [SerializeField] TrackedPoseDriver poseDriver;

        public BlockiverseControllerRole Role => role;

        /// <summary>
        /// Whether the controller currently has a complete tracked pose, read from the native
        /// pose driver's tracking-state input. Rays require both position and rotation because a
        /// rotation-only controller pose leaves the ray origin at a stale position.
        /// </summary>
        public bool IsTracked
        {
            get
            {
                if (!isActiveAndEnabled || poseDriver == null || !poseDriver.isActiveAndEnabled)
                    return false;

                InputAction trackingStateAction = poseDriver.trackingStateInput.action;

                if (trackingStateAction == null || !trackingStateAction.enabled)
                    return false;

                const InputTrackingState requiredTracking = InputTrackingState.Position | InputTrackingState.Rotation;
                if (trackingStateAction.type != InputActionType.PassThrough)
                    return ((InputTrackingState)trackingStateAction.ReadValue<int>() & requiredTracking) == requiredTracking;

                // The generated rig uses pass-through actions. They return to Waiting as soon
                // as the callback returns, so action.ReadValue() in LateUpdate always reads 0.
                // The bound control retains its hand's actual tracking state between events.
                var controls = trackingStateAction.controls;
                for (int i = 0; i < controls.Count; i++)
                {
                    if (controls[i] is IntegerControl state && state.device.enabled &&
                        ((InputTrackingState)state.ReadValue() & requiredTracking) == requiredTracking)
                        return true;
                }
                return false;
            }
        }

        public void Configure(BlockiverseControllerRole controllerRole, TrackedPoseDriver controllerPoseDriver = null)
        {
            role = controllerRole;
            poseDriver = controllerPoseDriver != null ? controllerPoseDriver : poseDriver != null ? poseDriver : GetComponent<TrackedPoseDriver>();
        }
    }
}
