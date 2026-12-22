using Blockiverse.Core;
using Blockiverse.UI.Toolkit;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.UI
{
    internal static class CoachingText
    {
        internal static string For(Lesson? lesson, BlockiverseComfortSettings settings)
        {
            if (!lesson.HasValue) return string.Empty;
            bool one = settings != null && settings.SingleControllerEnabled;
            var turn = ControllerScheme.TurnHand(settings != null && settings.SwapSticks, one,
                settings != null ? settings.SingleControllerHand : Role.Right);
            var move = one ? turn : ControllerScheme.Opposite(turn);
            const string prefix = "ui.coach.";
            string Side(Role hand) => UiText.Get(prefix + (hand == Role.Left ? "left" : "right"));
            string Vertical(string suffix) => UiText.Get(prefix + suffix,
                ("up", ControllerScheme.Face(turn, ControllerScheme.Lower)),
                ("down", ControllerScheme.Face(turn, ControllerScheme.Upper)));
            string Button(string suffix, ControllerControl control) =>
                UiText.Get(prefix + suffix + (one ? "_one" : ""), ("button", UiText.Get(control.LabelKey)));

            return lesson switch
            {
                Lesson.Move => UiText.Get(prefix + (settings != null &&
                    settings.LocomotionMode == BlockiverseLocomotionMode.Glide ? "walk" : "teleport"), ("side", Side(move))),
                Lesson.Turn => UiText.Get(prefix + "turn", ("side", Side(turn))),
                Lesson.Wrist => UiText.Get(prefix + (one ? "wrist_one" : "wrist")),
                Lesson.Take => Button("take", ControllerScheme.Grip),
                Lesson.Use => Button("use", ControllerScheme.Trigger),
                Lesson.Belt when one => UiText.Get(prefix + "belt_one"),
                Lesson.Belt => UiText.Get(prefix + "belt", ("previous", ControllerScheme.Face(move, ControllerScheme.Lower)),
                    ("next", ControllerScheme.Face(move, ControllerScheme.Upper))),
                Lesson.Pack => UiText.Get(prefix + "pack"),
                Lesson.Menu => UiText.Get(prefix + (one && turn == Role.Right ? "close" : "menu")),
                Lesson.Swim => Vertical("swim"),
                Lesson.Fly => Vertical("fly"),
                _ => string.Empty
            };
        }
    }
}
