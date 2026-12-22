using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.ControlsScreen, "Assets/Blockiverse/UI/Documents/ControlsScreen.uxml",
        1160, 770, UiToolkitPlacementProfile.Menu)]
    public sealed class ControlsScreenController : UiToolkitScreenController
    {
        public override string ScreenId => MenuActions.ControlsScreen;
        Label title, intro, wrist, flight;
        VisualElement body;
        Button close, reset;
        public const string BodyElementName = "bv-controls-body";
        public const string CloseButtonElementName = "bv-controls-close";

        protected override bool OnAttach(VisualElement root)
        {
            bool ok = true;
            title = Require<Label>(root, "bv-controls-title", ref ok);
            intro = Require<Label>(root, "bv-controls-intro", ref ok);
            body = Require<VisualElement>(root, BodyElementName, ref ok);
            wrist = Require<Label>(root, "bv-controls-wrist", ref ok);
            flight = Require<Label>(root, "bv-controls-flight", ref ok);
            close = Require<Button>(root, CloseButtonElementName, ref ok);
            reset = Require<Button>(root, "bv-tips", ref ok);
            if (ok) Draw();
            return ok;
        }

        protected override void OnRegisterCallbacks()
        {
            close?.RegisterCallback<ClickEvent>(Close);
            reset?.RegisterCallback<ClickEvent>(ResetTips);
            LocalizationSettings.SelectedLocaleChanged += OnLocale;
        }

        protected override void OnUnregisterCallbacks()
        {
            close?.UnregisterCallback<ClickEvent>(Close);
            reset?.UnregisterCallback<ClickEvent>(ResetTips);
            LocalizationSettings.SelectedLocaleChanged -= OnLocale;
        }

        protected override void OnDetach()
        {
            title = intro = wrist = flight = null;
            close = reset = null;
            body = null;
        }

        void Close(ClickEvent evt)
        {
            if (!AcceptsInput) return;
            PlayUiFeedback(BlockiverseAudioCue.UiCancel);
            RequestClose();
        }

        public void RequestClose() => DispatchAction(MenuActions.ControlsClose);

        void ResetTips(ClickEvent evt)
        {
            if (!AcceptsInput) return;
            InteractionLearning.ShowAgain();
            reset.text = T("reset_done");
            PlayUiFeedback(BlockiverseAudioCue.UiConfirm);
        }

        void OnLocale(Locale locale) => Draw();
        protected override void OnShown() => Draw();
        static string T(string key) => UiText.Get("ui.guide." + key);
        static string Face(Role hand, ControllerControl control) => ControllerScheme.Face(hand, control);
        static string Action(string name, string meaning) => UiText.Get("ui.guide.action", ("button", name),
            ("action", meaning));

        void Draw()
        {
            if (body == null) return;
            var c = FindRigComponent<BlockiverseComfortSettings>();
            bool single = c != null && c.SingleControllerEnabled;
            bool walk = c != null && c.LocomotionMode == BlockiverseLocomotionMode.Glide;
            var turn = ControllerScheme.TurnHand(c != null && c.SwapSticks, single,
                c != null ? c.SingleControllerHand : Role.Right);
            title.text = T("title");
            reset.text = T("reset");
            close.text = UiText.Get("ui.generated.common.close");
            intro.text = T(single ? "single" : "both");
            body.Clear();
            if (!single || turn == Role.Left) Diagram(Role.Left, turn == Role.Left, single, walk);
            if (!single || turn == Role.Right) Diagram(Role.Right, turn == Role.Right, single, walk);
            wrist.text = T("aim");
            flight.text = UiText.Get("ui.guide.fly", ("up", Face(turn, ControllerScheme.Lower)),
                ("down", Face(turn, ControllerScheme.Upper)));
        }

        void Diagram(Role hand, bool turns, bool single, bool walk)
        {
            bool left = hand == Role.Left;
            var card = new VisualElement { name = left ? "bv-left-guide" : "bv-right-guide", pickingMode = PickingMode.Ignore };
            card.AddToClassList("guide-card");
            if (single) card.AddToClassList("guide-card-wide");
            var art = new TouchDrawing(left);
            var legend = new VisualElement { pickingMode = PickingMode.Ignore };
            legend.AddToClassList("guide-legend");
            card.Add(art);
            card.Add(legend);
            body.Add(card);

            Line(T(left ? "left" : "right"), "guide-heading");
            Verb(ControllerScheme.Trigger, T("use"));
            Verb(ControllerScheme.Grip, T("take"));
            string stick = single ? T(walk ? "single_walk" : "single_teleport") :
                turns ? T("turn") : T(walk ? "walk" : "teleport");
            Line(Action(UiText.Get(ControllerScheme.Stick.LabelKey), stick));
            Line(T(turns ? "wrist" : walk ? "run" : "step"));
            if (turns)
            {
                FaceLine(ControllerScheme.Lower);
                FaceLine(ControllerScheme.Upper);
            }
            else Line(UiText.Get("ui.guide.belt", ("previous", Face(hand, ControllerScheme.Lower)),
                ("next", Face(hand, ControllerScheme.Upper))));
            if (left) Line(Action(UiText.Get(ControllerScheme.SystemMenu.LabelKey), T("open")));
            else if (single) Line(T("right_menu"));

            void FaceLine(ControllerControl control) => Line(Action(Face(hand, control), UiText.Get(control.LabelKey)));

            void Verb(ControllerControl control, string verb)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("guide-verb");
                var symbol = new JournalSymbol { Symbol = control.Family == ControlFamily.Use ?
                    JournalSymbol.Mark.Trigger : JournalSymbol.Mark.Grip };
                symbol.AddToClassList("guide-icon");
                row.Add(symbol);
                var label = new Label(Action(UiText.Get(control.LabelKey), verb)) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("hs-semibold");
                row.Add(label);
                legend.Add(row);
            }

            void Line(string text, string style = null)
            {
                var label = new Label(text) { pickingMode = PickingMode.Ignore };
                if (style != null) label.AddToClassList(style);
                legend.Add(label);
            }
        }

        // The face buttons are labelled on the same mirrored drawing as the stick,
        // index trigger and inner grip. These are passive shapes, not UI buttons.
        sealed class TouchDrawing : VisualElement
        {
            // Right-hand face in player view. Mirror once for the left, including
            // both the printed letters and their discs. The stick sits outboard.
            static readonly Vector2 Stick = new(111, 70);
            static readonly Vector2 Upper = new(46, 86);
            static readonly Vector2 Lower = new(76, 125);
            static readonly Vector2 SystemButton = new(125, 130);
            readonly bool left;

            public TouchDrawing(bool leftHand)
            {
                left = leftHand;
                pickingMode = PickingMode.Ignore;
                AddToClassList("guide-controller");
                generateVisualContent += DrawController;
                Letter(ControllerScheme.Upper, Upper);
                Letter(ControllerScheme.Lower, Lower);
            }

            Vector2 P(float x, float y) => new(left ? 182 - x : x, y);

            void Letter(ControllerControl control, Vector2 centre)
            {
                var at = P(centre.x, centre.y);
                var letter = new Label(Face(left ? Role.Left : Role.Right, control)) { pickingMode = PickingMode.Ignore };
                letter.AddToClassList("guide-letter");
                letter.style.left = at.x - 20;
                letter.style.top = at.y - 20;
                Add(letter);
            }

            void DrawController(MeshGenerationContext context)
            {
                var pen = context.painter2D;
                Color shell = new Color32(246, 241, 219, 255);
                Color ink = new Color32(39, 52, 53, 255);
                Color accent = new Color32(206, 113, 46, 255);
                pen.lineWidth = 3;
                pen.lineCap = LineCap.Round;
                pen.strokeColor = ink;
                pen.BeginPath();
                pen.MoveTo(P(36, 57));
                pen.BezierCurveTo(P(30, 20), P(74, 4), P(110, 25));
                pen.LineTo(P(146, 110));
                pen.BezierCurveTo(P(154, 174), P(154, 226), P(144, 273));
                pen.BezierCurveTo(P(138, 312), P(73, 313), P(66, 276));
                pen.LineTo(P(48, 158));
                pen.BezierCurveTo(P(23, 126), P(9, 88), P(36, 57));
                Fill(shell);
                pen.BeginPath();
                pen.MoveTo(P(38, 55));
                pen.BezierCurveTo(P(30, 14), P(72, 4), P(91, 33));
                pen.LineTo(P(60, 65));
                Fill(accent);
                pen.BeginPath();
                pen.MoveTo(P(51, 151));
                pen.BezierCurveTo(P(29, 159), P(44, 213), P(60, 221));
                pen.LineTo(P(70, 164));
                Fill(accent);
                Disc(new Vector2(90, 97), 75, shell);
                Disc(new Vector2(90, 97), 68, ink);
                Disc(Stick, 28, Color.gray);
                Disc(Stick, 21, ink);
                Disc(Upper, 21, shell);
                Disc(Lower, 21, shell);
                Disc(SystemButton, 14, left ? shell : Color.gray);
                if (!left) return;
                pen.BeginPath();
                for (int offset = -5; offset <= 5; offset += 5)
                {
                    float y = SystemButton.y + offset;
                    pen.MoveTo(P(SystemButton.x - 6, y));
                    pen.LineTo(P(SystemButton.x + 6, y));
                }
                pen.Stroke();

                void Fill(Color colour)
                {
                    pen.ClosePath();
                    pen.fillColor = colour;
                    pen.Fill();
                    pen.Stroke();
                }
                void Disc(Vector2 centre, int r, Color colour)
                {
                    pen.BeginPath();
                    pen.Arc(P(centre.x, centre.y), r, Angle.Degrees(0), Angle.Degrees(360));
                    Fill(colour);
                }
            }
        }
    }
}
