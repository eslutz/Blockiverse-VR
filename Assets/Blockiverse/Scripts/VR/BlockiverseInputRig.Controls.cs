using Blockiverse.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseInputRig : IControllerContext
    {
        bool allowLeftPanel, allowRightPanel;
        bool panelOwnsInput;

        public bool PanelOwnsInput
        {
            get => panelOwnsInput;
            set
            {
                if (panelOwnsInput == value) return;
                panelOwnsInput = value;
                if (value) allowLeftPanel = allowRightPanel = false;
                ApplyRayMasks();
            }
        }

        public void SetWorldPanelAccess(bool left, bool right)
        {
            // A panel sharing the world ray cannot claim it during a modal or a transition.
            if (PanelOwnsInput || (allowLeftPanel == left && allowRightPanel == right)) return;
            allowLeftPanel = left;
            allowRightPanel = right;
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
            bool shared = hand == Role.Left ? allowLeftPanel : allowRightPanel;
            return GetVoxelInteractionRaycastLayerMask().value | (shared ? panel : 0);
        }

        public bool BeltAvailable { get; set; }
        public bool ScrollOwnsStick { get; set; }
        public Vector2 ScrollAxis => CanUseHand(GetTurnHand()) && !LocomotionSuppressed
            ? cachedStickAction?.ReadValue<Vector2>() ?? default : default;

        // One input sample per hand before UI dispatch. Recheck the live gate at
        // dispatch as well. A trigger that opens or closes UI cannot edit a block.
        struct HandPress
        {
            public int Frame;
            public bool Use, Take;
            public bool Releasing;
        }

        HandPress leftPress, rightPress;
        public bool TakeHeld(Role hand) => CanUseHand(hand) &&
            (hand == Role.Left ? leftButtons.Take : rightButtons.Take)?.IsPressed() == true;

        internal event System.Action WorldEntered;

        public InteractionCoach Coach { get; } = new();

        public void BeginWorld()
        {
            actingHand = BlockiverseDominantHandResolver.TryResolveSystemDominantHand(out var system)
                ? system : Role.Right;
            uiFeedbackHand = ActingHand;
            leftPress = rightPress = default;
            ResetControllerState();
            Coach.Begin(transform.position, transform.eulerAngles.y);
            WorldEntered?.Invoke();
        }

        // A local command may deliver synchronous feedback before it returns.
        internal Role? PressingHand { get; set; }
        internal Role FeedbackHand => PressingHand ?? ActingHand;

#if UNITY_EDITOR
        public void SetPreviewHand(Role hand) => DidAct(hand);
#endif

        internal void DidAct(Role hand)
        {
            if (!SingleControllerEnabled) actingHand = hand;
        }

        internal void StrikeFeedback(Role hand, bool success) =>
            GetHapticsForRole(hand)?.SendPattern(success
                ? BlockiverseHapticPattern.Strike : BlockiverseHapticPattern.StrikeRefused);

        internal bool Teleporting(Role hand)
        {
            var mediator = hand == Role.Left ? leftMediator : rightMediator;
            if (mediator != null && mediator.TeleportActive) return true;
            // The ray mediator may run later in the frame.
            return CanBeginTeleport(comfortSettings) && AllowsTeleport(hand) &&
                (hand == Role.Left ? leftButtons.Teleport : rightButtons.Teleport)?.IsPressed() == true;
        }

        internal bool CanInteract(Role hand) => CanUseHand(hand) && !LocomotionSuppressed &&
            BlockiverseRuntimeState.AllowWorldInput && !Teleporting(hand) && !PanelOwnsInput &&
            !BlockiverseKeyboardHandVisibilityController.KeyboardVisible;

        void ReadPress(Role role, in HandActions actions, XRRayInteractor ray, ref HandPress state)
        {
            state.Frame = Time.frameCount;
            bool tracked = CanUseHand(role);
            bool ui = RayTargetsUi(ray);
            bool press = actions.Use?.WasPressedThisFrame() == true;
            if (press && (ui || !BlockiverseRuntimeState.AllowWorldInput) &&
                IsTrackedOrUnconfigured(role) && (!SingleControllerEnabled || role == UiHand))
                uiFeedbackHand = role;
            if (!tracked || ui || !CanInteract(role))
            {
                state.Use = state.Take = false;
                state.Releasing = actions.Working;
                return;
            }
            if (state.Releasing && !actions.Working) state.Releasing = false;
            state.Use = !state.Releasing && press;
            state.Take = !state.Releasing && actions.Take?.WasPressedThisFrame() == true;
        }

        internal void ReadWorldButtons(Role role, out bool use, out bool take)
        {
            var state = role == Role.Left ? leftPress : rightPress;
            bool valid = state.Frame == Time.frameCount && CanInteract(role) &&
                !RayTargetsUi(role == Role.Left ? leftInteractionRay : rightInteractionRay);
            use = valid && state.Use;
            take = valid && state.Take;
        }

        bool OnPanel => RayTargetsUi(leftInteractionRay) || RayTargetsUi(rightInteractionRay);
        bool FaceAvailable => !LocomotionSuppressed && CanUseHand(GetTurnHand()) && !OnPanel;
        internal bool Resting { get; set; }
        internal bool StandPressed { get; private set; }
        internal bool UpPressed { get; private set; }
        internal bool UpHeld { get; private set; }
        internal bool IsGrounded => gravityProvider != null && gravityProvider.isActiveAndEnabled
            ? gravityProvider.isGrounded : characterController != null && characterController.isGrounded;

        internal void WaitForDownRelease()
        {
            waitForDownRelease = true;
            crouchHeld = crouchToggled = false;
        }

        void UpdateVerticalInput()
        {
            bool ready = FaceAvailable;
            bool up = cachedPrimaryAction?.IsPressed() == true;
            bool down = cachedCrouchAction?.IsPressed() == true;
            bool swimmingOrFlying = CreativeFlightLocomotionActive || SwimLocomotionActive;

            waitForUpRelease = up && (waitForUpRelease || !ready);
            waitForDownRelease = down && (waitForDownRelease || !ready);
            UpPressed = ready && !waitForUpRelease && cachedPrimaryAction?.WasPressedThisFrame() == true;
            StandPressed = UpPressed && (Sitting || Resting);
            if (UpPressed) crouchToggled = false;
            if (StandPressed)
            {
                UpPressed = false;
                waitForUpRelease = true;
            }
            UpHeld = ready && up && !waitForUpRelease && !Sitting && !Resting;
            SetJump(UpHeld && !swimmingOrFlying);
            crouchHeld = ready && down && !waitForDownRelease;
            if (swimmingOrFlying || Sitting || LocomotionSuppressed)
                crouchToggled = false;
            else if (crouchHeld && IsGrounded && cachedCrouchAction.WasPressedThisFrame())
                crouchToggled = !crouchToggled;
        }

        void UpdateSprintInput()
        {
            if (LocomotionSuppressed || !CanUseHand(GetMoveHand()) || MoveInputMagnitude <= StickNeutralThreshold ||
                !CreativeFlightLocomotionActive && comfortSettings != null &&
                comfortSettings.LocomotionMode == BlockiverseLocomotionMode.Teleport)
                sprintActive = false;
            else if (SingleControllerEnabled)
                sprintActive = stick.Running;
            else if (cachedSprintAction?.WasPressedThisFrame() == true)
                sprintActive = true;
        }
    }
}
