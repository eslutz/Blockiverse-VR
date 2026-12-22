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
        readonly XRInputValueReader<Vector2> singleMove =
            new("Single controller move", XRInputValueReader.InputSourceMode.ManualValue);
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
        InputAction cachedStickAction;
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
                if (!PanelOwnsInput || IsTrackedOrUnconfigured(selected)) return selected;
                var other = OppositeHand(selected);
                return IsTracked(AnchorFor(other)) ? other : selected;
            }
        }

        internal BlockiverseControllerAnchor AnchorFor(Role role) => role == Role.Left ? leftAnchor : rightAnchor;
        static bool IsTracked(BlockiverseControllerAnchor anchor) => anchor != null && anchor.IsTracked;
        bool IsTrackedOrUnconfigured(Role role) => AnchorFor(role) == null || IsTracked(AnchorFor(role));
        internal BlockiverseControllerAnchor ToolHandAnchor => AnchorFor(ActingHand);

        public bool CanUseHand(Role role) => !InputSuspended && IsTrackedOrUnconfigured(role) &&
            (!SingleControllerEnabled || role == UiHand);

        public bool AllowsTeleport(Role hand) =>
            hand == GetMoveHand() && CanUseHand(hand) && !teleportPush.BlockArc &&
            comfortSettings != null && comfortSettings.LocomotionMode == BlockiverseLocomotionMode.Teleport &&
            (!SingleControllerEnabled || !ScrollOwnsStick && stick.Intent == StickIntent.Move);

        void ResetControllerState()
        {
            sprintActive = crouchHeld = crouchToggled = false;
            waitForUpRelease = waitForDownRelease = false;
            stick = default;
            turn = default;
            teleportPush = default;
            singleMove.manualValue = turnInput.manualValue = Vector2.zero;
            SetJump(false);
        }

        void ConfigureSingleControllerProviders()
        {
            bool left = GetTurnHand() == Role.Left;
            if (continuousMoveProvider != null)
            {
                continuousMoveProvider.leftHandMoveInput = left ? singleMove : unusedStick;
                continuousMoveProvider.rightHandMoveInput = left ? unusedStick : singleMove;
            }
            ConfigureTurning();
            if (jumpProvider != null) jumpProvider.jumpInput = jump;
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
            bool canTurn = CanUseHand(GetTurnHand()) && !LocomotionSuppressed;
            var value = cachedStickAction?.ReadValue<Vector2>() ?? default;
            if (SingleControllerEnabled)
            {
                stick.Read(value, canTurn, ScrollOwnsStick);
                singleMove.manualValue = stick.Move;
                value = stick.Turn;
            }
            bool smooth = comfortSettings != null && comfortSettings.SmoothTurnEnabled;
            turnInput.manualValue = turn.Read(value, canTurn && !ScrollOwnsStick, smooth);
            var step = teleportPush.Read(MoveInput, CanBeginTeleport(comfortSettings) &&
                CanUseHand(GetMoveHand()) && (!SingleControllerEnabled || stick.Intent == StickIntent.Move));
            if (step != Vector2.zero) Step(step);
        }
    }
}
