using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PCEkspertiz.Core;

namespace PCEkspertiz.UI
{
    /// <summary>Renkler ve küçük yapı taşları. Tek vurgu rengi; geri kalan renkler yalnız durum bildirir.</summary>
    public static class Pal
    {
        static SolidColorBrush B(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static readonly SolidColorBrush Bg = B("#111315"), Raised = B("#1B1E21"), Field = B("#0C0E0F"),
            Line = B("#25292D"), LineStrong = B("#3A4046"),
            Text = B("#E8EAEC"), Soft = B("#AEB5BC"), Muted = B("#868E96"),
            Accent = B("#62B0D9"), OnAccent = B("#07202E"),
            Good = B("#55BD88"), Caution = B("#E0A63E"), Bad = B("#EC6A56"),
            GoodTint = B("#17301F"), CautionTint = B("#33270F"), BadTint = B("#3A1B16");

        public static Brush Of(Status s)
        {
            switch (s)
            {
                case Status.Good: return Good;
                case Status.Caution: return Caution;
                case Status.Bad: return Bad;
                default: return Muted;
            }
        }

        public static TextBlock T(string text, double size = 13, Brush color = null, bool bold = false, bool wrap = false) => new TextBlock
        {
            Text = text ?? "",
            FontSize = size,
            Foreground = color ?? Text,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis
        };

        public static T At<T>(this T e, int col, int row = 0, int colSpan = 1) where T : UIElement
        {
            Grid.SetColumn(e, col); Grid.SetRow(e, row);
            if (colSpan > 1) Grid.SetColumnSpan(e, colSpan);
            return e;
        }

        public static T Pad<T>(this T e, double l, double t = 0, double r = 0, double b = 0) where T : FrameworkElement
        {
            e.Margin = new Thickness(l, t, r, b);
            return e;
        }

        public static Grid Cols(params GridLength[] w)
        {
            var g = new Grid();
            foreach (var x in w) g.ColumnDefinitions.Add(new ColumnDefinition { Width = x });
            return g;
        }

        public static GridLength Star(double v = 1) => new GridLength(v, GridUnitType.Star);
        public static GridLength Px(double v) => new GridLength(v);

        /// <summary>Durum işareti: renk tek başına kalmasın diye biçim de değişir.</summary>
        public static FrameworkElement Mark(Status s, double size = 14)
        {
            string d;
            switch (s)
            {
                case Status.Good: d = "M2.5,7.5 L5.8,10.8 L11.5,3.8"; break;
                case Status.Caution: d = "M7,2.5 L7,8.2 M7,10.9 L7,11.5"; break;
                case Status.Bad: d = "M3.2,3.2 L10.8,10.8 M10.8,3.2 L3.2,10.8"; break;
                case Status.Waiting: d = "M7,2.8 A4.2,4.2 0 1 1 6.99,2.8"; break;
                default: d = "M3,7 L11,7"; break;
            }
            return new Viewbox
            {
                Width = size, Height = size,
                Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse(d), Stroke = Of(s), StrokeThickness = s == Status.Waiting ? 1.4 : 2,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = 14, Height = 14
                }
            };
        }

        public static bool NoAnimation => App.ShotPath != null || !SystemParameters.ClientAreaAnimation;

        public static void Fade(UIElement e)
        {
            if (NoAnimation) return;
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        }
    }

    /// <summary>Paneldeki bir bölüm: başlık, durum, özet, gerekçeler, içerik.</summary>
    public sealed class Section : Border
    {
        readonly StackPanel _status = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        readonly StackPanel _reasons = new StackPanel();
        readonly Border _busy = new Border { Height = 2, Background = Pal.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = 80, Visibility = Visibility.Hidden };
        public readonly StackPanel Body = new StackPanel();
        public Verdict Verdict { get; private set; } = new Verdict();
        public bool Busy { get; private set; }
        public string Title { get; }

        public Section(string title)
        {
            Title = title;
            BorderBrush = Pal.Line;
            BorderThickness = new Thickness(0, 0, 0, 1);
            Padding = new Thickness(24, 16, 24, 20);
            var head = Pal.Cols(Pal.Star(), GridLength.Auto);
            head.Children.Add(Pal.T(title, 16, bold: true));
            head.Children.Add(_status.At(1));
            var s = new StackPanel();
            s.Children.Add(head);
            s.Children.Add(_reasons);
            s.Children.Add(Body.Pad(0, 12));
            var g = new Grid();
            g.Children.Add(s);
            _busy.VerticalAlignment = VerticalAlignment.Top;
            _busy.Margin = new Thickness(0, -16, 0, 0);
            g.Children.Add(_busy);
            ClipToBounds = true;
            Child = g;
            System.Windows.Automation.AutomationProperties.SetName(this, title);
        }

        public void SetBusy()
        {
            Busy = true;
            _status.Children.Clear(); _reasons.Children.Clear();
            _status.Children.Add(Pal.T("Okunuyor…", 13, Pal.Soft));
            _busy.Visibility = Visibility.Visible;
            if (!Pal.NoAnimation)
            {
                var t = new TranslateTransform();
                _busy.RenderTransform = t;
                t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-104, 700, TimeSpan.FromSeconds(1.4)) { RepeatBehavior = RepeatBehavior.Forever });
            }
        }

        public void Set(Verdict v)
        {
            var changed = Busy || v.Status != Verdict.Status;
            Busy = false; Verdict = v;
            _busy.RenderTransform = null; _busy.Visibility = Visibility.Hidden;
            _status.Children.Clear(); _reasons.Children.Clear();
            _status.Children.Add(Pal.Mark(v.Status).Pad(0, 0, 6));
            _status.Children.Add(Pal.T(v.Status == Status.NotApplicable ? "Pil yok" : Fmt.StatusName(v.Status), 13, Pal.Of(v.Status), true));
            if (v.Status == Status.Caution || v.Status == Status.Bad || v.Status == Status.NoData)
                foreach (var r in v.Reasons.Count > 0 ? v.Reasons : new System.Collections.Generic.List<string> { v.Summary })
                    _reasons.Children.Add(Pal.T(r, 13, v.Status == Status.NoData ? Pal.Soft : Pal.Of(v.Status), wrap: true).Pad(0, 4));
            if (changed) Pal.Fade(_status);
        }
    }
}
