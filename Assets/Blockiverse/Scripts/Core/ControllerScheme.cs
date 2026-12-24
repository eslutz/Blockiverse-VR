using UnityEngine;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Core
{
    public enum ControlFamily { Use, Take, Lower, Upper, Stick, StickClick, Menu }

    public readonly struct ControllerControl
    {
        public readonly ControlFamily Family;
        public readonly string Binding;
        public readonly string LabelKey;
        public ControllerControl(ControlFamily family, string binding, string labelKey)
        {
            Family = family;
            Binding = binding;
            LabelKey = labelKey;
        }
    }

    // Input generation, both diagrams, coaching and the target-label icons read
    // the same physical controls. Stick and face roles are the only ones that swap.
    public static class ControllerScheme
    {
        public static readonly ControllerControl Trigger = new(ControlFamily.Use, "triggerPressed", "ui.aim.trigger");
        public static readonly ControllerControl Grip = new(ControlFamily.Take, "gripPressed", "ui.aim.take");
        public static readonly ControllerControl Lower = new(ControlFamily.Lower, "primaryButton", "ui.guide.up");
        public static readonly ControllerControl Upper = new(ControlFamily.Upper, "secondaryButton", "ui.guide.down");
        public static readonly ControllerControl Stick = new(ControlFamily.Stick, "thumbstick", "ui.guide.stick");
        public static readonly ControllerControl Press = new(ControlFamily.StickClick, "thumbstickClicked", "ui.guide.click");
        public static readonly ControllerControl SystemMenu = new(ControlFamily.Menu, "menuButton", "ui.wrist.menu");
        public static string Use => Trigger.Binding;
        public static string Take => Grip.Binding;
        public static string Primary => Lower.Binding;
        public static string Secondary => Upper.Binding;
        public static string Axis => Stick.Binding;
        public static string Click => Press.Binding;
        public static string Menu => SystemMenu.Binding;

        public static Role Opposite(Role hand) => hand == Role.Left ? Role.Right : Role.Left;
        public static Role TurnHand(bool swapped, bool one, Role single) =>
            one ? single : swapped ? Role.Left : Role.Right;
        public static Role MoveHand(bool swapped, bool one, Role single) =>
            one ? single : Opposite(TurnHand(swapped, false, single));

        public static string Face(Role hand, ControllerControl control) =>
            control.Family == ControlFamily.Lower ? (hand == Role.Left ? "X" : "A") :
            control.Family == ControlFamily.Upper ? (hand == Role.Left ? "Y" : "B") : string.Empty;
    }

    public enum StickIntent { Neutral, Move, Turn, Scroll, Blocked }

    // Lock the axis at the start of a push. Disabling input or changing from a
    // scroll to locomotion cannot turn a held stick into a new movement.
    public struct SingleStick
    {
        public const float Neutral = .24f;
        public StickIntent Intent { get; private set; }
        public Vector2 Move { get; private set; }
        public Vector2 Turn { get; private set; }
        public bool Running => Move.y >= .93f;

        public void Read(Vector2 value, bool ready, bool overList)
        {
            Move = Turn = Vector2.zero;
            if (value.sqrMagnitude <= Neutral * Neutral)
            {
                Intent = StickIntent.Neutral;
                return;
            }
            if (!ready || (Intent == StickIntent.Scroll && !overList))
                Intent = StickIntent.Blocked;
            else if (overList && Intent != StickIntent.Blocked)
                Intent = StickIntent.Scroll;
            else if (Intent == StickIntent.Neutral)
                Intent = Mathf.Abs(value.y) >= Mathf.Abs(value.x) ? StickIntent.Move : StickIntent.Turn;

            if (Intent == StickIntent.Move) Move = new Vector2(0, value.y);
            if (Intent == StickIntent.Turn) Turn = new Vector2(value.x, 0);
        }
    }
    // A push owns one action until centre. Moving off a scrollable area,
    // regaining tracking or rolling the stick never starts a second action.
    public struct TurnPush
    {
        const float Deflect = .55f;
        bool latched;
        float smoothDirection;

        public Vector2 Read(Vector2 axis, bool ready, bool smooth)
        {
            if (axis.sqrMagnitude <= SingleStick.Neutral * SingleStick.Neutral)
            {
                this = default;
                return default;
            }
            if (!ready)
            {
                latched = true;
                smoothDirection = 0;
            }
            // ContinuousTurnProvider scales its angular speed by this magnitude and
            // integrates deltaTime once. A snap threshold on analog input would jump
            // directly from still to more than half the configured turn speed.
            bool horizontal = Mathf.Abs(axis.x) > Mathf.Abs(axis.y);
            if (!latched && smooth && horizontal && Mathf.Abs(axis.x) > SingleStick.Neutral)
            {
                latched = true;
                smoothDirection = Mathf.Sign(axis.x);
            }
            if (!latched && axis.sqrMagnitude >= Deflect * Deflect)
            {
                latched = true;
                if (!horizontal)
                    return axis.y < 0 ? Vector2.down : default;
                return Vector2.right * Mathf.Sign(axis.x);
            }
            float travel = axis.x * smoothDirection;
            return smooth && travel > SingleStick.Neutral
                ? Vector2.right * (smoothDirection * Mathf.InverseLerp(SingleStick.Neutral, 1f, travel))
                : default;
        }
    }

    public struct TeleportPush
    {
        bool latched;
        public bool BlockArc { get; private set; }

        public Vector2 Read(Vector2 axis, bool ready)
        {
            if (axis.sqrMagnitude <= SingleStick.Neutral * SingleStick.Neutral)
            {
                this = default;
                return default;
            }
            if (!ready)
                latched = BlockArc = true;
            if (latched || axis.sqrMagnitude < .25f) return default;
            latched = true;
            if (axis.y >= Mathf.Abs(axis.x)) return default;
            BlockArc = true;
            return -axis.y >= Mathf.Abs(axis.x)
                ? Vector2.down : Vector2.right * Mathf.Sign(axis.x);
        }
    }
}
