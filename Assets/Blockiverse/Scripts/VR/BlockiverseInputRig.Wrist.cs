using Blockiverse.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseInputRig : IWristInput
    {
        // Cache both maps. They belong to the hand, irrespective of which stick turns.
        struct HandActions
        {
            internal InputAction Use, Take, Primary, Secondary, Stick, Click, Teleport;
            internal void Bind(BlockiverseInputRig rig, Role hand)
            {
                string map = GetControllerMapName(hand);
                rig.TryFindAction(map, BlockiverseInputActionNames.Select, out Use);
                rig.TryFindAction(map, BlockiverseInputActionNames.Activate, out Take);
                rig.TryFindAction(map, BlockiverseInputActionNames.PrimaryButton, out Primary);
                rig.TryFindAction(map, BlockiverseInputActionNames.SecondaryButton, out Secondary);
                rig.TryFindAction(map, BlockiverseInputActionNames.Move, out Stick);
                rig.TryFindAction(map, BlockiverseInputActionNames.Sprint, out Click);
                rig.TryFindAction(map, BlockiverseInputActionNames.TeleportMode, out Teleport);
            }
            internal bool Working => Use?.IsPressed() == true || Take?.IsPressed() == true;
            internal bool Busy => Working || Primary?.IsPressed() == true || Secondary?.IsPressed() == true ||
                Click?.IsPressed() == true || (Stick?.ReadValue<Vector2>() ?? default).sqrMagnitude > StickNeutralThreshold * StickNeutralThreshold;
        }

        HandActions leftButtons, rightButtons;
        BlockiverseLocomotionRayMediator leftMediator, rightMediator;
        bool wristLeft, wristRight;
        internal bool Mining { get; set; }
        float leftSwingUntil, rightSwingUntil;
        internal void ReportSwing(Role hand)
        {
            if (hand == Role.Left) leftSwingUntil = Time.unscaledTime + .5f;
            else rightSwingUntil = Time.unscaledTime + .5f;
        }
        int lastWristClick = -1;
        public bool WristClick => lastWristClick == Time.frameCount;
        public bool WristUnavailable => !isActiveAndEnabled || InputSuspended || LocomotionSuppressed ||
            !BlockiverseRuntimeState.AllowWorldInput || PanelOwnsInput ||
            BlockiverseKeyboardHandVisibilityController.KeyboardVisible ||
            (leftMediator != null && leftMediator.TeleportActive) ||
            (rightMediator != null && rightMediator.TeleportActive);

        bool IWristInput.OneController => SingleControllerEnabled;
        Role IWristInput.TurnHand => GetTurnHand();

        public WristHand ReadWrist(Role hand)
        {
            var anchor = AnchorFor(hand);
            if (!IsTracked(anchor) || (SingleControllerEnabled && hand != GetTurnHand()) ||
                !TryGetInteractionRayPose(hand, out var origin, out var direction)) return default;
            var buttons = hand == Role.Left ? leftButtons : rightButtons;
            var ray = hand == Role.Left ? leftInteractionRay : rightInteractionRay;
            bool working = (Mining && ActingHand == hand) ||
                Time.unscaledTime < (hand == Role.Left ? leftSwingUntil : rightSwingUntil) ||
                (buttons.Working && !RayTargetsUi(ray));
            return new WristHand(new Pose(anchor.transform.position, anchor.transform.rotation), new Ray(origin, direction),
                buttons.Busy || (hand == Role.Left && cachedMenuAction?.IsPressed() == true), working);
        }

        public void SetWristReach(bool left, bool right)
        {
            if (wristLeft == left && wristRight == right) return;
            wristLeft = left;
            wristRight = right;
            ApplyRayMasks();
        }

        void ApplyRayMasks()
        {
            if (leftInteractionRay != null) leftInteractionRay.raycastMask = MaskFor(Role.Left);
            if (rightInteractionRay != null) rightInteractionRay.raycastMask = MaskFor(Role.Right);
        }

        LayerMask MaskFor(Role hand)
        {
            const int panel = BlockiverseProject.PanelLayerMask;
            if (PanelOwnsInput) return panel;
            bool wrist = hand == Role.Left ? wristLeft : wristRight;
            return GetVoxelInteractionRaycastLayerMask().value | (wrist ? panel : 0);
        }

        public void SignalWrist(Role hand)
        {
            var haptics = GetHapticsForRole(hand);
            if (haptics != null) haptics.SendPattern(BlockiverseHapticPattern.UiTick);
        }

        void UpdateWristShortcut()
        {
            if (WristUnavailable || !IsTrackedOrUnconfigured(GetTurnHand())) return;
            var buttons = GetTurnHand() == Role.Left ? leftButtons : rightButtons;
            if (buttons.Click?.WasPressedThisFrame() != true) return;
            if (SingleControllerEnabled && (buttons.Stick?.ReadValue<Vector2>() ?? default).sqrMagnitude >
                StickNeutralThreshold * StickNeutralThreshold) return;
            lastWristClick = Time.frameCount;
        }
    }
}
