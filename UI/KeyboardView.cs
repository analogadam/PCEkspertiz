using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using PCEkspertiz.Core;

namespace PCEkspertiz.UI
{
    /// <summary>Türkçe Q klavye çizimi. Tuş birimi 44 px; dışarıdaki Viewbox genişliğe göre ölçekler.</summary>
    public sealed class KeyboardView : Canvas
    {
        const double U = 44, Gap = 4;

        sealed class Cap { public KeyDef Key; public Shape Shape; public TextBlock Text; }
        readonly Dictionary<string, Cap> _caps = new Dictionary<string, Cap>();
        readonly HashSet<string> _down = new HashSet<string>();
        KeyboardSession _s;

        public void Build(KeyboardSession s)
        {
            _s = s;
            Children.Clear(); _caps.Clear();
            Width = (s.Numpad ? KeyboardLayout.WidthWithNumpad : KeyboardLayout.Width) * U - Gap;
            Height = KeyboardLayout.Height * U - Gap;
            foreach (var k in KeyboardLayout.Keys)
            {
                if (k.Numpad && !s.Numpad) continue;
                double w = k.W * U - Gap, h = k.H * U - Gap;
                Shape shape;
                if (k.IsoEnter)
                {
                    // Alt parça üst satırdan çeyrek tuş içeride başlar (ISO Enter).
                    var top = new RectangleGeometry(new Rect(0, 0, w, U - Gap), 4, 4);
                    var low = new RectangleGeometry(new Rect(.25 * U, 0, w - .25 * U, h), 4, 4);
                    shape = new Path { Data = new CombinedGeometry(GeometryCombineMode.Union, top, low) };
                }
                else shape = new Rectangle { Width = w, Height = h, RadiusX = 4, RadiusY = 4 };
                shape.StrokeThickness = 1;
                SetLeft(shape, k.X * U); SetTop(shape, k.Y * U);
                Children.Add(shape);

                var t = Pal.T(k.Label, k.Label.Length > 1 ? 11.5 : 15);
                t.Width = w; t.TextAlignment = TextAlignment.Center; t.IsHitTestVisible = false; t.TextTrimming = TextTrimming.None;
                t.Measure(new Size(w, h));
                SetLeft(t, k.X * U + (k.IsoEnter ? 3 : 0)); SetTop(t, k.Y * U + (h - t.DesiredSize.Height) / 2);
                Children.Add(t);
                _caps[k.Id] = new Cap { Key = k, Shape = shape, Text = t };
            }
            Refresh();
        }

        public void Press(string id, bool down)
        {
            if (down) _down.Add(id); else _down.Remove(id);
            if (_caps.TryGetValue(id, out var c)) Paint(c, !down);
        }

        public void Refresh()
        {
            if (!_s.Running) _down.Clear();
            foreach (var c in _caps.Values) Paint(c, false);
        }

        void Paint(Cap c, bool animate)
        {
            SolidColorBrush fill, line, text;
            double[] dash = null;
            if (!c.Key.Observable) { fill = Pal.Bg; line = Pal.Line; text = Pal.Muted; dash = new double[] { 2, 3 }; }
            else if (_down.Contains(c.Key.Id)) { fill = Pal.Accent; line = Pal.Accent; text = Pal.OnAccent; }
            else if (_s.Tested.Contains(c.Key.Id)) { fill = Pal.GoodTint; line = Pal.GoodTint; text = Pal.Good; }
            else if (_s.Finished && _s.MarkOf(c.Key.Id) == MissingMark.Broken) { fill = Pal.BadTint; line = Pal.Bad; text = Pal.Bad; }
            else if (_s.Finished && _s.MarkOf(c.Key.Id) == MissingMark.Absent) { fill = Pal.Bg; line = Pal.Line; text = Pal.LineStrong; }
            else if (_s.Finished) { fill = Pal.CautionTint; line = Pal.Caution; text = Pal.Caution; }
            else if (_s.Running) { fill = Pal.Raised; line = Pal.Muted; text = Pal.Text; }
            else { fill = Pal.Raised; line = Pal.LineStrong; text = Pal.Soft; }

            c.Shape.Stroke = line; c.Text.Foreground = text;
            c.Shape.StrokeDashArray = dash == null ? null : new DoubleCollection(dash);
            if (animate && !Pal.NoAnimation && c.Shape.Fill is SolidColorBrush old)
            {
                var b = new SolidColorBrush(old.Color);
                b.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(fill.Color, TimeSpan.FromMilliseconds(220)));
                c.Shape.Fill = b;
            }
            else c.Shape.Fill = fill; // basışta gecikme olmasın
        }
    }
}
