using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Small vector marks keep the meters and slot selection legible without
    // depending on the font atlas for pictographs. Geometry is cached by Toolkit.
    [UxmlElement]
    public partial class JournalSymbol : VisualElement
    {
        public enum Mark { Pointer, Heart, Bolt, Pin, Check, Sun, Moon, Drop, Food, Missing, Pack, Journal, Menu, Blocks, Tools, Trigger, Grip, Microphone }

        Mark symbol;

        [UxmlAttribute]
        public Mark Symbol
        {
            get => symbol;
            set
            {
                if (symbol == value)
                    return;
                symbol = value;
                MarkDirtyRepaint();
            }
        }

        public JournalSymbol()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Paint;
        }

        void Paint(MeshGenerationContext context)
        {
            Painter2D pen = context.painter2D;
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size <= 0f)
                return;
            float scale = size / 24f;
            Vector2 Point(float x, float y) => contentRect.center + new Vector2(x - 12f, y - 12f) * scale;
            pen.fillColor = pen.strokeColor = resolvedStyle.color;
            pen.lineWidth = 2.5f * scale;
            pen.lineJoin = LineJoin.Round;
            pen.lineCap = LineCap.Round;
            pen.BeginPath();
            switch (symbol)
            {
                case Mark.Pointer:
                    pen.MoveTo(Point(0, 5));
                    pen.LineTo(Point(24, 5));
                    pen.LineTo(Point(12, 18));
                    break;
                case Mark.Heart:
                    pen.MoveTo(Point(12, 22));
                    pen.BezierCurveTo(Point(-8, 9), Point(5, -3), Point(12, 6));
                    pen.BezierCurveTo(Point(19, -3), Point(32, 9), Point(12, 22));
                    break;
                case Mark.Bolt:
                    pen.MoveTo(Point(14, 0));
                    pen.LineTo(Point(3, 14));
                    pen.LineTo(Point(11, 14));
                    pen.LineTo(Point(9, 24));
                    pen.LineTo(Point(21, 9));
                    pen.LineTo(Point(13, 9));
                    break;
                case Mark.Pin:
                    pen.MoveTo(Point(13, 1));
                    pen.LineTo(Point(23, 11));
                    pen.LineTo(Point(20, 12));
                    pen.LineTo(Point(15, 15));
                    pen.LineTo(Point(14, 20));
                    pen.LineTo(Point(10, 16));
                    pen.LineTo(Point(1, 23));
                    pen.LineTo(Point(8, 14));
                    pen.LineTo(Point(4, 10));
                    pen.LineTo(Point(9, 9));
                    pen.LineTo(Point(12, 4));
                    break;
                case Mark.Check:
                    pen.MoveTo(Point(3, 12));
                    pen.LineTo(Point(9, 18));
                    pen.LineTo(Point(21, 5));
                    pen.Stroke();
                    return;
                case Mark.Missing:
                    pen.MoveTo(Point(5, 12));
                    pen.LineTo(Point(19, 12));
                    pen.Stroke();
                    return;
                case Mark.Sun:
                    pen.Arc(Point(12, 12), 5f * scale, Angle.Degrees(0), Angle.Degrees(360));
                    pen.Fill();
                    pen.BeginPath();
                    for (int i = 0; i < 8; i++)
                    {
                        float angle = i * Mathf.PI / 4f;
                        Vector2 direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * scale;
                        pen.MoveTo(contentRect.center + direction * 8f);
                        pen.LineTo(contentRect.center + direction * 10.5f);
                    }
                    pen.Stroke();
                    return;
                case Mark.Moon:
                    pen.MoveTo(Point(11, 1));
                    pen.BezierCurveTo(Point(-9, 6), Point(9, 36), Point(23, 15));
                    pen.BezierCurveTo(Point(13, 18), Point(7, 10), Point(11, 1));
                    break;
                case Mark.Pack:
                    pen.MoveTo(Point(9, 7)); pen.LineTo(Point(9, 3)); pen.LineTo(Point(15, 3)); pen.LineTo(Point(15, 7));
                    pen.MoveTo(Point(5, 7)); pen.LineTo(Point(19, 7)); pen.LineTo(Point(20, 21));
                    pen.LineTo(Point(4, 21)); pen.ClosePath();
                    pen.MoveTo(Point(8, 14)); pen.LineTo(Point(16, 14)); pen.Stroke(); return;
                case Mark.Journal:
                    pen.MoveTo(Point(2, 4)); pen.LineTo(Point(12, 7)); pen.LineTo(Point(22, 4));
                    pen.LineTo(Point(22, 17)); pen.LineTo(Point(12, 20)); pen.LineTo(Point(2, 17));
                    pen.ClosePath(); pen.MoveTo(Point(12, 7)); pen.LineTo(Point(12, 20)); pen.Stroke(); return;
                case Mark.Menu:
                    for (int y = 5; y < 20; y += 7) { pen.MoveTo(Point(3, y)); pen.LineTo(Point(21, y)); }
                    pen.Stroke(); return;
                case Mark.Blocks:
                    pen.MoveTo(Point(12, 2)); pen.LineTo(Point(21, 7)); pen.LineTo(Point(21, 17));
                    pen.LineTo(Point(12, 22)); pen.LineTo(Point(3, 17)); pen.LineTo(Point(3, 7));
                    pen.ClosePath(); pen.MoveTo(Point(3, 7)); pen.LineTo(Point(12, 12));
                    pen.LineTo(Point(21, 7)); pen.MoveTo(Point(12, 12)); pen.LineTo(Point(12, 22)); pen.Stroke(); return;
                case Mark.Tools:
                    pen.MoveTo(Point(3, 21)); pen.LineTo(Point(17, 7));
                    pen.MoveTo(Point(9, 3)); pen.LineTo(Point(15, 3)); pen.LineTo(Point(21, 9));
                    pen.LineTo(Point(21, 15)); pen.Stroke(); return;
                case Mark.Microphone:
                    pen.MoveTo(Point(9, 5));
                    pen.BezierCurveTo(Point(9, .5f), Point(15, .5f), Point(15, 5));
                    pen.LineTo(Point(15, 11));
                    pen.BezierCurveTo(Point(15, 15), Point(9, 15), Point(9, 11));
                    pen.ClosePath(); pen.Fill();
                    pen.BeginPath(); pen.MoveTo(Point(5, 10));
                    pen.BezierCurveTo(Point(5, 20), Point(19, 20), Point(19, 10));
                    pen.MoveTo(Point(12, 18)); pen.LineTo(Point(12, 22));
                    pen.MoveTo(Point(8, 22)); pen.LineTo(Point(16, 22));
                    pen.Stroke(); return;
                case Mark.Trigger:
                    pen.MoveTo(Point(3, 4)); pen.LineTo(Point(21, 4)); pen.LineTo(Point(21, 9));
                    pen.BezierCurveTo(Point(13, 9), Point(16, 20), Point(7, 21));
                    pen.LineTo(Point(7, 17)); pen.BezierCurveTo(Point(11, 12), Point(10, 10), Point(3, 8));
                    break;
                case Mark.Grip:
                    pen.MoveTo(Point(7, 2)); pen.LineTo(Point(17, 4)); pen.LineTo(Point(14, 22));
                    pen.LineTo(Point(7, 20)); pen.ClosePath(); pen.Stroke();
                    pen.BeginPath(); pen.MoveTo(Point(19, 7)); pen.LineTo(Point(22, 9));
                    pen.LineTo(Point(21, 15)); pen.LineTo(Point(18, 16));
                    break;
                case Mark.Drop:
                    pen.MoveTo(Point(12, 1));
                    pen.BezierCurveTo(Point(10, 6), Point(4, 10), Point(4, 15));
                pen.BezierCurveTo(Point(4, 25), Point(20, 25), Point(20, 15));
                pen.BezierCurveTo(Point(20, 10), Point(14, 6), Point(12, 1));
                    break;
                case Mark.Food:
                    pen.MoveTo(Point(11, 7));
                    pen.BezierCurveTo(Point(5, 2), Point(-3, 11), Point(9, 22));
                    pen.LineTo(Point(15, 22));
                    pen.BezierCurveTo(Point(27, 11), Point(19, 2), Point(13, 7));
                    pen.LineTo(Point(17, 1));
                    pen.LineTo(Point(13, 1));
                    break;
                default:
                    return;
            }
            pen.ClosePath();
            pen.Fill();
        }
    }
}
