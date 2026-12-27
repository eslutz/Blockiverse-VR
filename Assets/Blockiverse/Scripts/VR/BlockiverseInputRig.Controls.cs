using Blockiverse.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseInputRig : IControllerContext, IEquipPointers
    {
        bool allowLeftPanel, allowRightPanel;
        Collider sharedPanel;
        bool panelOwnsInput;
        bool waitForPointerRelease;
        Role? wristPointer;
        bool equipPointers, waitForEquipRelease;
        double lostAt = -1;
        bool DualEquip => equipPointers && PanelOwnsInput && !SingleControllerEnabled;

        // An absent controller can retain a pressed value. Its own release
        // gate keeps it disarmed on return without blocking the tracked hand.
        bool EquipPressHeld => IsUiPressHeld ||
            (leftButtons.Working && CanUseHand(Role.Left)) ||
            (rightButtons.Working && CanUseHand(Role.Right));

        public void SetEquipPointers(bool active)
        {
            if (equipPointers == active) return;
            equipPointers = active;
            waitForEquipRelease = EquipPressHeld;
            leftPress = rightPress = default;
        }

#if UNITY_EDITOR || DEBUG
        int lastPointerState = -1;
        int traceBudget = 128;
        void TracePointerState()
        {
            if (traceBudget == 0 || !BlockiverseTrace.Enabled) return;
            int flags = (IsTrackedOrUnconfigured(Role.Left) ? 1 : 0) |
                (IsTrackedOrUnconfigured(Role.Right) ? 2 : 0) |
                (leftButtons.Working ? 4 : 0) | (rightButtons.Working ? 8 : 0) |
                (PointerHand == Role.Right ? 16 : 0) | (waitForPointerRelease ? 32 : 0) |
                (DualEquip ? 64 : 0) | (InputSuspended ? 128 : 0);
            if (lastPointerState == flags) return;
            lastPointerState = flags;
            traceBudget--;
            string reason = InputSuspended ? "suspended" : DualEquip ? "equip" :
                SingleControllerEnabled ? "single" : wristPointer.HasValue ? "wrist" :
                lostAt >= 0 ? "tracking" : waitForPointerRelease ? "transfer" : "active";
            BlockiverseTrace.Write("pointer", "ownership",
                $"{{\"flags\":{flags},\"hand\":\"{PointerHand}\",\"reason\":\"{reason}\"}}");
        }
#endif
        internal System.Func<Role, bool> UseHeldFood { get; set; }
        internal event System.Action<Role> PointerChanged;
        public Role PointerHand => SingleControllerEnabled ? UiHand : actingHand;

        // Keep drag, hover feedback and reticle on XRI's one cached physical hit.
        // Never project a captured pointer onto a document it has already left.
        public bool TryReadPanelHit(Role hand, Collider surface, out Vector3 point)
        {
            point = default;
            if (surface == null || !CanPoint(hand)) return false;
            var hit = BlockiverseRayDefaults.ReadHit(hand == Role.Left ? leftInteractionRay : rightInteractionRay);
            if (!hit.OnPanel || hit.Contact.collider != surface) return false;
            point = hit.Contact.point;
            return true;
        }

        public bool CanPoint(Role hand) => CanUseHand(hand) && (hand == PointerHand || DualEquip) && !waitForEquipRelease &&
            !waitForPointerRelease && !Teleporting(Role.Left) && !Teleporting(Role.Right);

        void Focus(Role hand, bool consumePress)
        {
            if (SingleControllerEnabled || actingHand == hand) return;
            actingHand = hand;
            uiFeedbackHand = hand;
            waitForPointerRelease = consumePress;
            leftPress = rightPress = default;
            PointerChanged?.Invoke(hand);
        }

        // Keep stick eligibility and direct hand actions independent of pointer focus.
        // While the transfer press is held the new XRI interactor must not receive it.
        void UpdatePointerFocus()
        {
            if (waitForEquipRelease)
            {
                if (EquipPressHeld) return;
                waitForEquipRelease = false;
            }
            if (DualEquip)
            {
                lostAt = -1;
                return;
            }
            if (SingleControllerEnabled)
            {
                waitForPointerRelease = false;
                return;
            }
            Role other = OppositeHand(actingHand);
            var owner = actingHand == Role.Left ? leftButtons : rightButtons;
            var spare = other == Role.Left ? leftButtons : rightButtons;
            if (!owner.Working && CanUseHand(actingHand)) waitForPointerRelease = false;
            bool lost = !IsTrackedOrUnconfigured(actingHand);
            if (!lost) lostAt = -1;
            else if (lostAt < 0) lostAt = Time.unscaledTimeAsDouble;
            if (!CanUseHand(other)) return;
            if (lost)
            {
                // Eligibility disarms the missing ray immediately. Brief idle occlusion
                // must not bounce focus. A held input takes the safe release path.
                if (!owner.Working && !spare.Working && Time.unscaledTimeAsDouble - lostAt < .35) return;
                Focus(other, spare.Working);
                return;
            }
            if (waitForPointerRelease || wristPointer.HasValue || Teleporting(Role.Left) || Teleporting(Role.Right))
                return;
            bool use = spare.Use?.WasPressedThisFrame() == true;
            if (!use && spare.Take?.WasPressedThisFrame() != true) return;
            if (use && CanInteract(other) && !BeltAvailable && !allowLeftPanel && !allowRightPanel &&
                UseHeldFood?.Invoke(other) == true) return;
            if (!owner.Working) Focus(other, true);
        }


        public bool PanelOwnsInput
        {
            get => panelOwnsInput;
            set
            {
                if (panelOwnsInput == value) return;
                panelOwnsInput = value;
                if (!value) SetEquipPointers(false);
                if (value)
                {
                    allowLeftPanel = allowRightPanel = false;
                    sharedPanel = null;
                    wristPointer = null;
                }
                ApplyRayMasks();
            }
        }

        public void SetWorldPanelAccess(bool left, bool right, Collider surface = null)
        {
            // A panel sharing the world ray cannot claim it during a modal or a transition.
            if (PanelOwnsInput) return;
            if (!left && !right) surface = null;
            if (allowLeftPanel == left && allowRightPanel == right && sharedPanel == surface) return;
            allowLeftPanel = left;
            allowRightPanel = right;
            sharedPanel = surface;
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
            // A visible control can be in front of the rendered world but
            // physically overlap it. Choose the input layers from the actual
            // interactive collider, never the full bounds of its document.
            // Only XRI supplies a target, hit point, hover or click.
            if (shared && sharedPanel != null && sharedPanel.enabled && sharedPanel.gameObject.activeInHierarchy &&
                hand == PointerHand && TryGetInteractionRayPose(hand, out var origin, out var direction))
            {
                var ray = hand == Role.Left ? leftInteractionRay : rightInteractionRay;
                if (sharedPanel.Raycast(new Ray(origin, direction), out _, ray.maxRaycastDistance))
                    return panel;
            }
            return GetVoxelInteractionRaycastLayerMask().value | (shared ? panel : 0);
        }

        public bool BeltAvailable { get; set; }
        public bool ScrollOwnsStick { get; set; }
        public Vector2 ScrollAxis => CanUseHand(UiHand) ? StickValue(UiHand) : default;

        // One input sample per hand before UI dispatch. Recheck the live gate at
        // dispatch as well. A trigger that opens or closes UI cannot edit a block.
        struct HandPress
        {
            public int Frame;
            public uint Generation;
            public bool Use, Take;
            public bool Releasing;
        }

        HandPress leftPress, rightPress;
        public bool TakeHeld(Role hand) => CanDrive(hand) &&
            (hand == Role.Left ? leftButtons.Take : rightButtons.Take)?.IsPressed() == true;

        internal event System.Action WorldEntered;

        public InteractionCoach Coach { get; } = new();

        public void BeginWorld()
        {
            lostAt = -1;
#if UNITY_EDITOR || DEBUG
            traceBudget = 128;
#endif
            // Startup has already resolved the local preference and saved
            // overrides. Focus can then transfer without moving equipment.
            wristPointer = null;
            waitForPointerRelease = false;
            actingHand = GetTurnHand();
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
        public void SetPreviewHand(Role hand) => Focus(hand, false);
#endif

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

        internal bool CanInteract(Role hand) => CanDrive(hand) &&
            BlockiverseRuntimeState.AllowWorldInput && !Teleporting(hand) && !PanelOwnsInput &&
            !BlockiverseKeyboardHandVisibilityController.KeyboardVisible;

        internal bool CanApproachMouth(Role hand) =>
            CanInteract(hand) && !BeltAvailable && !wristPointer.HasValue && !allowLeftPanel && !allowRightPanel &&
            !waitForPointerRelease && !Teleporting(OppositeHand(hand)) && !Resting &&
            !leftButtons.Working && !rightButtons.Working &&
            leftButtons.Use?.WasPressedThisFrame() != true && rightButtons.Use?.WasPressedThisFrame() != true &&
            BlockiverseControllerAnchor.HasTrackedPose(HeadPoseDriver) && IsTracked(AnchorFor(hand));

        void ReadPress(Role role, in HandActions actions, XRRayInteractor ray, ref HandPress state)
        {
            state.Frame = Time.frameCount;
            state.Generation = InteractionGeneration(role);
            bool tracked = CanPoint(role);
            bool ui = RayTargetsUi(ray);
            bool press = actions.Use?.WasPressedThisFrame() == true;
            if (tracked && press && (ui || !BlockiverseRuntimeState.AllowWorldInput) &&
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

        internal void ReadWorldButtons(Role role, in BlockiverseRayDefaults.PointerHit hit, out bool use, out bool take)
        {
            var state = role == Role.Left ? leftPress : rightPress;
            // ReadPress blocks a surface that closed during dispatch. The resolved
            // contact also protects a panel that opened since that input sample.
            bool valid = state.Frame == Time.frameCount && state.Generation == InteractionGeneration(role) &&
                CanPoint(role) && CanInteract(role) && !hit.OnPanel;
            use = valid && state.Use;
            take = valid && state.Take;
        }

        bool FaceAvailable => CanDrive(GetTurnHand()) && !PanelOwnsInput &&
            BlockiverseRuntimeState.AllowWorldInput && !BlockiverseKeyboardHandVisibilityController.KeyboardVisible;
        internal bool Resting { get; set; }
        internal int StandingClearance => heightReset != null ? heightReset.StandingClearance : 2;

        internal bool TrySetSeatPose(Blockiverse.Voxel.BlockPosition cell, bool seated, Vector3 facing = default)
        {
            if (heightReset == null || !heightReset.TrySetSeatPose(cell, seated, characterController, facing))
                return false;
            SetSeated(seated);
            return true;
        }

        internal void SetSeated(bool seated)
        {
            if (Sitting == seated) return;
            Sitting = seated;
            CancelPendingTeleport();
            teleportPush = default;
            waitForMoveNeutral |= moveHeld;
            waitForUpRelease |= cachedPrimaryAction?.IsPressed() == true;
            waitForDownRelease |= cachedCrouchAction?.IsPressed() == true;
            moveInput.manualValue = Vector2.zero;
            sprintActive = crouchHeld = crouchToggled = false;
            SetJump(false);
            comfortApplied = false;
            ApplyComfortSettingsToProviders();
        }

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
            if (Sitting)
            {
                // This is the same tracked, handed sample that drives XRI.
                // Consume the push before a provider can queue any motion.
                StandPressed |= MoveInputMagnitude > StickNeutralThreshold;
                moveInput.manualValue = Vector2.zero;
                if (StandPressed) waitForMoveNeutral |= moveHeld;
            }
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
            bool swim = SwimLocomotionActive;
            if (lastSwimming != swim) sprintActive = false;
            if (!CanDrive(GetMoveHand()) || MoveInputMagnitude <= StickNeutralThreshold ||
                swim && !HasTrackedHead || BlockiverseRuntimeState.IsGamePaused ||
                !CreativeFlightLocomotionActive && comfortSettings != null &&
                comfortSettings.LocomotionMode == BlockiverseLocomotionMode.Teleport)
                sprintActive = false;
            else if (SingleControllerEnabled)
                sprintActive = stick.Running;
            else if (swim)
                sprintActive = cachedSprintAction?.IsPressed() == true;
            else if (cachedSprintAction?.WasPressedThisFrame() == true)
                sprintActive = true;
        }
    }
}
