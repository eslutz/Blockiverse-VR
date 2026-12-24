using Blockiverse.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseInputRig
    {
        const float StickNeutralThreshold = SingleStick.Neutral;
        readonly XRInputValueReader<Vector2> moveInput =
            new("Tracked move", XRInputValueReader.InputSourceMode.ManualValue);
        readonly XRInputValueReader<Vector2> turnInput =
            new("Turn", XRInputValueReader.InputSourceMode.ManualValue);
        TurnPush turn;
        TeleportPush teleportPush;
        readonly XRInputValueReader<Vector2> unusedStick = CreateUnusedVector2Reader("Inactive controller");
        readonly XRInputButtonReader jump =
            new("Up", inputSourceMode: XRInputButtonReader.InputSourceMode.ManualValue);
        SingleStick stick;

        BlockiverseControllerAnchor leftAnchor;
        BlockiverseControllerAnchor rightAnchor;
        InputAction cachedPrimaryAction;
        bool leftNeedsRelease, rightNeedsRelease;
        uint leftGeneration, rightGeneration;
        internal uint InteractionGeneration(Role hand) => hand == Role.Left ? leftGeneration : rightGeneration;
        internal bool CanDeliver(Role hand, uint generation) => isActiveAndEnabled &&
            InteractionGeneration(hand) == generation && CanUseHand(hand);
        Role? previousUiHand;
        bool cachedSingleController;
        bool lastSingleController;
        bool waitForUpRelease, waitForDownRelease;
        bool waitForMoveNeutral, waitForTurnNeutral;
        bool sampledSticks, moveHeld, turnHeld;
        bool wasTeleport, wasSmooth, wasPanel, wasWorld;

        public bool SingleControllerEnabled => comfortSettings != null && comfortSettings.SingleControllerEnabled;
        public Role ActingHand => SingleControllerEnabled ? GetTurnHand() : actingHand;
        Role actingHand = Role.Right;
        Role uiFeedbackHand = Role.Right;
        public Role UiFeedbackHand => SingleControllerEnabled ? UiHand : uiFeedbackHand;

        // Allow a player to repair a wrong single-controller choice in a menu.
        // A spare controller never performs an in-world action in that mode.
        public Role UiHand
        {
            get
            {
                Role selected = GetTurnHand();
                if (!SingleControllerEnabled || IsTrackedOrUnconfigured(selected)) return selected;
                var other = OppositeHand(selected);
                return IsTracked(AnchorFor(other)) ? other : selected;
            }
        }

        internal BlockiverseControllerAnchor AnchorFor(Role role) => role == Role.Left ? leftAnchor : rightAnchor;
        static bool IsTracked(BlockiverseControllerAnchor anchor) => anchor != null && anchor.IsTracked;
        bool IsTrackedOrUnconfigured(Role role) => AnchorFor(role) == null || IsTracked(AnchorFor(role));
        internal BlockiverseControllerAnchor ToolHandAnchor => AnchorFor(ActingHand);

        // A tracking loss can reset controls to zero. Only a neutral sample from
        // a tracked device can rearm it, independently for each hand.
        void UpdateHandEligibility()
        {
            Role ui = UiHand;
            if (previousUiHand.HasValue && previousUiHand.Value != ui)
            {
                if (ui == Role.Left) leftNeedsRelease = true;
                else rightNeedsRelease = true;
            }
            previousUiHand = ui;
            if (heightReset != null && !heightReset.HasTrackedHead)
            {
                Disarm(Role.Left, ref leftNeedsRelease);
                Disarm(Role.Right, ref rightNeedsRelease);
            }
            else
            {
                UpdateHand(Role.Left, ref leftNeedsRelease);
                UpdateHand(Role.Right, ref rightNeedsRelease);
            }
        }

        void Disarm(Role role, ref bool needsRelease)
        {
            if (needsRelease) return;
            needsRelease = true;
            if (role == Role.Left) leftGeneration++;
            else rightGeneration++;
            GetHapticsForRole(role)?.StopActiveImpulse();
        }

        void UpdateHand(Role role, ref bool needsRelease)
        {
            if (!IsTrackedOrUnconfigured(role))
                Disarm(role, ref needsRelease);
            else if (needsRelease && (role != Role.Left || cachedMenuAction?.IsPressed() != true) &&
                HandAtRest(GetControllerMapName(role)))
                needsRelease = false;
        }

        public bool CanUseHand(Role role) => !InputSuspended && IsTrackedOrUnconfigured(role) &&
            !(role == Role.Left ? leftNeedsRelease : rightNeedsRelease) &&
            (!SingleControllerEnabled || role == UiHand);

        // A spare may point, click, open the wrist menu and change preferences.
        // Only the selected controller can move or interact with the world.
        bool MotionBlocked => LocomotionSuppressed || BlockiverseRuntimeState.IsGamePaused ||
            (PanelOwnsInput && !BeltAvailable);

        bool CanDrive(Role role) => CanUseHand(role) && !MotionBlocked &&
            (!SingleControllerEnabled || role == SingleHand);

        Vector2 StickValue(Role role) =>
            (role == Role.Left ? leftButtons.Stick : rightButtons.Stick)?.ReadValue<Vector2>() ?? default;

        public bool AllowsTeleport(Role hand) =>
            !Sitting && hand == GetMoveHand() && CanDrive(hand) && !waitForMoveNeutral && !teleportPush.BlockArc &&
            comfortSettings != null && comfortSettings.LocomotionMode == BlockiverseLocomotionMode.Teleport &&
            (!SingleControllerEnabled || !ScrollOwnsStick && stick.Intent == StickIntent.Move);

        void ResetControllerState(bool requireRelease = true)
        {
            // Changing the world, session or hand mapping ends the previous gesture.
            // Only the initial action binding may accept an already-held control.
            if (requireRelease)
            {
                CancelPendingTeleport();
                leftNeedsRelease = rightNeedsRelease = true;
            }
            leftGeneration++;
            rightGeneration++;
            sprintActive = crouchHeld = crouchToggled = false;
            waitForUpRelease = waitForDownRelease = false;
            sampledSticks = waitForMoveNeutral = waitForTurnNeutral = false;
            stick = default;
            turn = default;
            teleportPush = default;
            moveInput.manualValue = turnInput.manualValue = Vector2.zero;
            SetJump(false);
        }

        void ConfigureTurning()
        {
            bool left = GetTurnHand() == Role.Left;
            if (snapTurnProvider != null)
            {
                snapTurnProvider.leftHandTurnInput = left ? turnInput : unusedStick;
                snapTurnProvider.rightHandTurnInput = left ? unusedStick : turnInput;
            }
            if (continuousTurnProvider != null)
            {
                continuousTurnProvider.leftHandTurnInput = left ? turnInput : unusedStick;
                continuousTurnProvider.rightHandTurnInput = left ? unusedStick : turnInput;
            }
        }

        void SetJump(bool held)
        {
            if (held == jump.manualPerformed) return;
            jump.manualPerformed = held;
            jump.manualValue = held ? 1f : 0f;
            if (held) jump.manualFramePerformed = Time.frameCount;
            else jump.manualFrameCompleted = Time.frameCount;
        }

        internal bool Turning => turnInput.manualValue.sqrMagnitude > .01f;

        // A held stick belongs to its original action. Changing modes while
        // moving must not start a teleport, a step, a turn or a scroll on exit.
        void UpdateStickContext(Vector2 movement, Vector2 rotation, bool smooth)
        {
            bool teleport = comfortSettings != null && comfortSettings.LocomotionMode == BlockiverseLocomotionMode.Teleport;
            bool changed = wasPanel != PanelOwnsInput || wasWorld != BlockiverseRuntimeState.AllowWorldInput;
            if (sampledSticks)
            {
                if (changed || wasTeleport != teleport)
                {
                    CancelPendingTeleport();
                    waitForMoveNeutral |= moveHeld;
                }
                if (changed || wasSmooth != smooth)
                    waitForTurnNeutral |= turnHeld;
            }
            wasPanel = PanelOwnsInput;
            wasWorld = BlockiverseRuntimeState.AllowWorldInput;
            wasTeleport = teleport;
            wasSmooth = smooth;
            sampledSticks = true;
            moveHeld = movement.sqrMagnitude > StickNeutralThreshold * StickNeutralThreshold;
            turnHeld = rotation.sqrMagnitude > StickNeutralThreshold * StickNeutralThreshold;
            if (MotionBlocked)
            {
                waitForMoveNeutral |= moveHeld;
                waitForTurnNeutral |= turnHeld;
            }
            if (!moveHeld) waitForMoveNeutral = false;
            if (!turnHeld) waitForTurnNeutral = false;
        }

        void UpdateStickInput()
        {
            bool smooth = comfortSettings != null && comfortSettings.SmoothTurnEnabled;
            var movement = StickValue(GetMoveHand());
            var value = StickValue(GetTurnHand());
            UpdateStickContext(movement, value, smooth);
            bool canTurn = CanDrive(GetTurnHand()) && !waitForTurnNeutral;
            if (SingleControllerEnabled)
            {
                stick.Read(value, canTurn && !waitForMoveNeutral, ScrollOwnsStick);
                moveInput.manualValue = stick.Move;
                value = stick.Turn;
            }
            else
            {
                moveInput.manualValue = CanDrive(GetMoveHand()) && !waitForMoveNeutral ? movement : Vector2.zero;
            }
            turnInput.manualValue = turn.Read(value, canTurn && !ScrollOwnsStick, smooth);
            if (smooth && BlockiverseTrace.Enabled && turnInput.manualValue.x != 0f)
                BlockiverseTrace.Write("locomotion", "smooth_turn", System.FormattableString.Invariant(
                    $"{{\"frame\":{Time.frameCount},\"dt\":{Time.deltaTime},\"stick\":{value.x},\"demand\":{turnInput.manualValue.x},\"speed\":{comfortSettings.ContinuousTurnSpeed},\"yaw\":{transform.eulerAngles.y}}}"));
            var step = teleportPush.Read(MoveInput, CanBeginTeleport(comfortSettings) &&
                (!SingleControllerEnabled || stick.Intent == StickIntent.Move));
            if (step != Vector2.zero) Step(step);
        }
    }
}
