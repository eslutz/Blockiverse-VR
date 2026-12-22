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
        bool CanDrive(Role role) => CanUseHand(role) && !LocomotionSuppressed &&
            (!SingleControllerEnabled || role == SingleHand);

        Vector2 StickValue(Role role) =>
            (role == Role.Left ? leftButtons.Stick : rightButtons.Stick)?.ReadValue<Vector2>() ?? default;

        public bool AllowsTeleport(Role hand) =>
            hand == GetMoveHand() && CanDrive(hand) && !teleportPush.BlockArc &&
            comfortSettings != null && comfortSettings.LocomotionMode == BlockiverseLocomotionMode.Teleport &&
            (!SingleControllerEnabled || !ScrollOwnsStick && stick.Intent == StickIntent.Move);

        void ResetControllerState()
        {
            leftGeneration++;
            rightGeneration++;
            sprintActive = crouchHeld = crouchToggled = false;
            waitForUpRelease = waitForDownRelease = false;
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
        void UpdateStickInput()
        {
            bool canTurn = CanDrive(GetTurnHand());
            var value = StickValue(GetTurnHand());
            if (SingleControllerEnabled)
            {
                stick.Read(value, canTurn, ScrollOwnsStick);
                moveInput.manualValue = stick.Move;
                value = stick.Turn;
            }
            else
            {
                moveInput.manualValue = CanDrive(GetMoveHand()) ? StickValue(GetMoveHand()) : Vector2.zero;
            }
            bool smooth = comfortSettings != null && comfortSettings.SmoothTurnEnabled;
            turnInput.manualValue = turn.Read(value, canTurn && !ScrollOwnsStick, smooth);
            var step = teleportPush.Read(MoveInput, CanBeginTeleport(comfortSettings) &&
                (!SingleControllerEnabled || stick.Intent == StickIntent.Move));
            if (step != Vector2.zero) Step(step);
        }
    }
}
