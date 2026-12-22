using Blockiverse.Core;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
#endif

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseInputRig
    {
        bool sessionAvailable = true;
        int focusRestoredFrame;

        // System overlays and headset removal can leave the last sampled buttons
        // down. Keep the actions enabled for tracking and for observing release.
        // The ordinary loading gate has its own lifetime.
        public bool InputSuspended { get; private set; }

#if UNITY_ANDROID && !UNITY_EDITOR
        bool applicationPaused;
        bool applicationFocused = true;

        void OnApplicationPause(bool paused)
        {
            applicationPaused = paused;
            if (paused)
                SuspendInput();
        }

        void OnApplicationFocus(bool focused)
        {
            applicationFocused = focused;
            if (!focused)
                SuspendInput();
        }

        void PollSession()
        {
            var settings = XRGeneralSettings.Instance;
            bool openXR = settings != null && settings.Manager != null &&
                settings.Manager.activeLoader is OpenXRLoader;
            SetSessionAvailability(applicationFocused && !applicationPaused &&
                !BlockiverseKeyboardHandVisibilityController.KeyboardVisible,
                !openXR || OpenXRUtility.IsSessionFocused, !openXR || OpenXRUtility.IsUserPresent);
        }
#endif

        // The simulator can exercise each independent signal without a system overlay.
        public void SetSessionAvailability(bool applicationReady, bool sessionFocused, bool userPresent)
        {
            if (!applicationReady || !sessionFocused || !userPresent)
            {
                SuspendInput();
                return;
            }

            if (!sessionAvailable)
            {
                sessionAvailable = true;
                // Do not arm on the runtime's initial, possibly empty input sample.
                focusRestoredFrame = Time.frameCount;
            }
        }

        void SuspendInput()
        {
            sessionAvailable = false;
            if (InputSuspended)
                return;

            InputSuspended = true;
            CancelPendingTeleport();
            // A controller can disappear while the session is suspended. Its
            // untracked zeroes must never count as a physical release.
            leftNeedsRelease = rightNeedsRelease = true;
            leftControllerHaptics?.StopActiveImpulse();
            rightControllerHaptics?.StopActiveImpulse();
            ResetControllerState();
            if (wiredGaitCycle != null)
                wiredGaitCycle.ResetMotion();
            foreach (var mediator in GetComponentsInChildren<BlockiverseLocomotionRayMediator>(true))
                mediator.SuspendRays();
            RefreshLocomotionProviderState();
        }

        public bool CanStartFlight =>
            TryGetComponent(out BlockiverseCreativeFlightController flight) && flight.CanStartFlight;

        public void SetFlight(bool active)
        {
            if (TryGetComponent(out BlockiverseCreativeFlightController flight) && (!active || flight.CanStartFlight))
                flight.SetFlightActive(active);
        }

        public void RestoreCreativeFlight(bool flying)
        {
            if (TryGetComponent(out BlockiverseCreativeFlightController flight))
                flight.ResetForWorld(flying);
        }

        bool WaitingForInput()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            PollSession();
#endif
            if (!InputSuspended)
                return false;

            if (!sessionAvailable || Time.frameCount == focusRestoredFrame || !ControlsAtRest())
                return true;

            UpdateHandEligibility();
            InputSuspended = false;
            RefreshLocomotionProviderState();
            // Skip all button edges from the release frame.
            return true;
        }

        // The same trigger drives world interaction and pointer clicks. A menu opened
        // by a world action must wait for that press to finish, even in toggle-grip mode.
        public bool IsUiPressHeld => SingleControllerEnabled
            ? PressedOn(UiHand)
            : PressedOn(BlockiverseControllerRole.Left) || PressedOn(BlockiverseControllerRole.Right);

        // UI Toolkit pointer IDs are independent of XRI device IDs. A held control keeps
        // its originating tracked hand until a physical release or loss of tracking.
        public bool TryReadUiPress(BlockiverseControllerRole hand, out bool held)
        {
            held = false;
            if (!isActiveAndEnabled || !CanUseHand(hand) ||
                !TryFindAction(GetControllerMapName(hand), BlockiverseInputActionNames.UiPress, out var action) ||
                !action.enabled) return false;
            held = action.IsPressed();
            return true;
        }

        bool PressedOn(BlockiverseControllerRole hand) =>
            CanUseHand(hand) &&
            TryFindAction(GetControllerMapName(hand), BlockiverseInputActionNames.UiPress, out var press) &&
            press.IsPressed();

        bool ControlsAtRest()
        {
            // Never require a player to release a controller that is not in use.
            // When a menu borrows a tracked pointer it is that trigger that matters.
            if (SingleControllerEnabled)
            {
                var hand = UiHand;
                return (hand != BlockiverseControllerRole.Left || cachedMenuAction?.IsPressed() != true) &&
                    HandAtRest(GetControllerMapName(hand));
            }

            return (!IsTrackedOrUnconfigured(BlockiverseControllerRole.Left) ||
                    (cachedMenuAction?.IsPressed() != true && HandAtRest(BlockiverseInputActionNames.LeftHandMap))) &&
                (!IsTrackedOrUnconfigured(BlockiverseControllerRole.Right) ||
                    HandAtRest(BlockiverseInputActionNames.RightHandMap));
        }

        bool HandAtRest(string map)
        {
            if (TryFindAction(map, BlockiverseInputActionNames.Move, out var move) &&
                move.ReadValue<Vector2>().sqrMagnitude > StickNeutralThreshold * StickNeutralThreshold)
                return false;

            return !Pressed(BlockiverseInputActionNames.Select) &&
                   !Pressed(BlockiverseInputActionNames.UiPress) &&
                   !Pressed(BlockiverseInputActionNames.Activate) &&
                   !Pressed(BlockiverseInputActionNames.TeleportMode) &&
                   !Pressed(BlockiverseInputActionNames.TeleportSelect) &&
                   !Pressed(BlockiverseInputActionNames.Sprint) &&
                   !Pressed(BlockiverseInputActionNames.PrimaryButton) &&
                   !Pressed(BlockiverseInputActionNames.SecondaryButton);

            bool Pressed(string name) => TryFindAction(map, name, out var action) && action.IsPressed();
        }
    }
}
