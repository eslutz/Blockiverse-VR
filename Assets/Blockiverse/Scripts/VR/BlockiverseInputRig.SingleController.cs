using Blockiverse.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseInputRig
    {
        const float StickNeutralThreshold = 0.24f;
        const float HotbarThreshold = 0.72f;
        readonly XRInputValueReader<Vector2> singleMove =
            new("Single controller move", XRInputValueReader.InputSourceMode.ManualValue);
        readonly XRInputValueReader<Vector2> singleTurn =
            new("Single controller turn", XRInputValueReader.InputSourceMode.ManualValue);
        readonly XRInputValueReader<Vector2> unusedStick = CreateUnusedVector2Reader("Inactive controller");
        readonly XRInputButtonReader singleJump =
            new("Single controller jump", inputSourceMode: XRInputButtonReader.InputSourceMode.ManualValue);

        BlockiverseControllerAnchor leftAnchor;
        BlockiverseControllerAnchor rightAnchor;
        InputAction cachedPrimaryAction;
        InputAction cachedStickAction;
        bool cachedSingleController;
        bool lastSingleController;
        ChordButton singlePrimary;
        ChordButton singleSecondary;
        ChordButton singleClick;
        bool stickNeedsCenter;
        bool stickWasMoving;
        bool stickWasModified;
        bool hotbarLatched;

        public bool SingleControllerEnabled => comfortSettings != null && comfortSettings.SingleControllerEnabled;

        // A player who only has the other hand available must still be able to reach Settings.
        // Only menus may borrow the tracked ray. The saved controls never switch automatically.
        public BlockiverseControllerRole ActiveUiHand
        {
            get
            {
                BlockiverseControllerRole selected = GetToolHand();
                if (BlockiverseRuntimeState.AllowWorldInput || IsTrackedOrUnconfigured(selected))
                    return selected;
                BlockiverseControllerRole other = OppositeHand(selected);
                return IsTracked(AnchorFor(other)) ? other : selected;
            }
        }

        internal BlockiverseControllerAnchor AnchorFor(BlockiverseControllerRole role) =>
            role == BlockiverseControllerRole.Left ? leftAnchor : rightAnchor;

        public bool CanUseSupportWrist => isActiveAndEnabled && !InputSuspended && !SingleControllerEnabled &&
            IsTracked(AnchorFor(OppositeHand(GetToolHand())));

        static bool IsTracked(BlockiverseControllerAnchor anchor) =>
            anchor != null && anchor.IsTracked;

        bool IsTrackedOrUnconfigured(BlockiverseControllerRole role)
        {
            BlockiverseControllerAnchor anchor = AnchorFor(role);
            return anchor == null || IsTracked(anchor);
        }

        internal BlockiverseControllerAnchor ToolHandAnchor => AnchorFor(GetToolHand());
        public bool CanUseToolHand => !InputSuspended && IsTrackedOrUnconfigured(GetToolHand());

        public bool AllowsTeleport(BlockiverseControllerRole hand) =>
            !InputSuspended && (!SingleControllerEnabled ||
                (hand == GetToolHand() && CanUseToolHand && !stickWasModified && !stickNeedsCenter &&
                 !IsActiveTurnRayOverUi()));

        void ResetControllerState()
        {
            singlePrimary = singleSecondary = singleClick = default;
            placeModifierHeld = placeModifierToggled = false;
            sprintHeld = sprintToggled = crouchHeld = crouchToggled = false;
            stickNeedsCenter = stickWasMoving = stickWasModified = hotbarLatched = false;
            singleMove.manualValue = singleTurn.manualValue = Vector2.zero;
            SetSingleJump(false);
        }

        // XRI samples these readers after the rig's Update. Keep its normal collision, comfort,
        // gravity, jump and locomotion pipeline, but send a stick value to only one provider.
        void ConfigureSingleControllerProviders()
        {
            bool left = GetToolHand() == BlockiverseControllerRole.Left;
            if (continuousMoveProvider != null)
            {
                continuousMoveProvider.leftHandMoveInput = left ? singleMove : unusedStick;
                continuousMoveProvider.rightHandMoveInput = left ? unusedStick : singleMove;
            }
            if (snapTurnProvider != null)
            {
                snapTurnProvider.leftHandTurnInput = left ? singleTurn : unusedStick;
                snapTurnProvider.rightHandTurnInput = left ? unusedStick : singleTurn;
            }
            if (continuousTurnProvider != null)
            {
                continuousTurnProvider.leftHandTurnInput = left ? singleTurn : unusedStick;
                continuousTurnProvider.rightHandTurnInput = left ? unusedStick : singleTurn;
            }
            if (jumpProvider != null)
                jumpProvider.jumpInput = singleJump;
        }

        void SetSingleJump(bool held)
        {
            if (held == singleJump.manualPerformed)
                return;

            singleJump.manualPerformed = held;
            singleJump.manualValue = held ? 1f : 0f;
            if (held)
                singleJump.manualFramePerformed = Time.frameCount;
            else
                singleJump.manualFrameCompleted = Time.frameCount;
        }

        struct ChordButton
        {
            public bool Consumed { get; private set; }
            bool wasHeld;

            public bool Read(InputAction action, bool modified, bool suppressBaseAction)
            {
                bool held = action?.IsPressed() == true;
                bool chord = held && !wasHeld && modified;
                wasHeld = held;
                // Keep ownership until physical release, even if grip is released first.
                Consumed = held && (Consumed || chord || suppressBaseAction);
                return chord;
            }
        }

        void UpdateSingleControllerInput()
        {
            bool world = BlockiverseRuntimeState.AllowWorldInput;
            bool ready = CanUseToolHand && !locomotionSuppressed;
            bool modifier = world ? PlaceModifierActive : cachedPlaceAction?.IsPressed() == true;
            bool suppress = !ready || (!world && !BlockiverseRuntimeState.InTitleWorld);
            bool menu = singleClick.Read(cachedSprintAction, modifier, suppress);
            bool screens = singleSecondary.Read(cachedCrouchAction, modifier, suppress);
            bool editing = singlePrimary.Read(cachedPrimaryAction, modifier, suppress);

            SetSingleJump(ready && !singlePrimary.Consumed && cachedPrimaryAction?.IsPressed() == true);
            if (ready && menu)
                menuPressed?.Invoke();
            else if (ready && world && screens)
                screensPressed?.Invoke();
            else if (ready && world && editing)
                blockEditingTogglePressed?.Invoke();

            UpdateSingleStick(modifier, ready && !menu && !screens &&
                (BlockiverseRuntimeState.AllowWorldInput || BlockiverseRuntimeState.InTitleWorld) &&
                !IsActiveTurnRayOverUi());
        }

        void UpdateSingleStick(bool modified, bool available)
        {
            singleMove.manualValue = singleTurn.manualValue = Vector2.zero;
            Vector2 stick = cachedStickAction?.ReadValue<Vector2>() ?? Vector2.zero;
            bool moving = stick.sqrMagnitude > StickNeutralThreshold * StickNeutralThreshold;
            // Releasing grip before centering after a turn must not start walking or teleporting.
            if (!moving)
                hotbarLatched = stickNeedsCenter = false;
            else if (!available || (stickWasMoving && modified != stickWasModified))
                stickNeedsCenter = true;
            stickWasMoving = moving;
            stickWasModified = modified;

            if (!available || stickNeedsCenter || !moving)
                return;
            if (!modified)
            {
                singleMove.manualValue = stick;
                return;
            }
            if (hotbarLatched)
                return;

            if (Mathf.Abs(stick.x) > Mathf.Abs(stick.y))
                singleTurn.manualValue = new Vector2(stick.x, 0f);
            else if (Mathf.Abs(stick.y) >= HotbarThreshold && BlockiverseRuntimeState.AllowWorldInput)
            {
                hotbarLatched = true;
                (stick.y > 0f ? hotbarNextPressed : hotbarPreviousPressed)?.Invoke();
            }
        }
    }
}
