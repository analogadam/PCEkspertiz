using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace PCEkspertiz.UI
{
    /// <summary>Ana pencerenin bulunduğu ekranı kaplayan düz renk testi.</summary>
    public sealed class PixelWindow : Window
    {
        static readonly Color[] Steps =
        {
            Colors.Black, Colors.White, Color.FromRgb(255, 0, 0), Color.FromRgb(0, 255, 0), Color.FromRgb(0, 0, 255), Color.FromRgb(128, 128, 128)
        };

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cb; public RECT monitor, work; public int flags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);

        readonly IntPtr _ownerHandle;
        readonly Border _hint;
        readonly DispatcherTimer _hideCursor = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        readonly DispatcherTimer _hideHint = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        readonly Grid _root = new Grid();
        int _i;
        Point _last = new Point(-1, -1);

        public PixelWindow(IntPtr owner)
        {
            _ownerHandle = owner;
            Title = "Ölü piksel testi";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            Topmost = true; ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;

            var t = new StackPanel();
            t.Children.Add(Pal.T("Ekranda farklı renkte kalan nokta arayın", 16, bold: true));
            t.Children.Add(Pal.T("Sonraki renk: tık, boşluk veya →     Önceki: ←     Çıkış: Esc", 13, Pal.Soft).Pad(0, 6));
            _hint = new Border { Background = Pal.Raised, BorderBrush = Pal.LineStrong, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(18, 14, 18, 14),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 60), Child = t };
            _root.Children.Add(_hint);
            Content = _root;
            Paint();

            SourceInitialized += (s, e) => Cover();
            DpiChanged += (s, e) => Dispatcher.BeginInvoke(new Action(Cover));
            Loaded += (s, e) => { Activate(); Focus(); _hideCursor.Start(); _hideHint.Start(); };
            Closed += (s, e) => { _hideCursor.Stop(); _hideHint.Stop(); };
            _hideCursor.Tick += (s, e) => { Cursor = Cursors.None; _hideCursor.Stop(); };
            _hideHint.Tick += (s, e) => { _hint.Visibility = Visibility.Collapsed; _hideHint.Stop(); };
            MouseMove += (s, e) =>
            {
                var p = e.GetPosition(this);
                if (p == _last) return; // imleç değişince de MouseMove gelir
                _last = p;
                Cursor = Cursors.Arrow; _hideCursor.Stop(); _hideCursor.Start();
            };
            MouseLeftButtonDown += (s, e) => Go(1);
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.Space || e.Key == Key.Right) Go(1);
                else if (e.Key == Key.Left) Go(-1);
                else return;
                e.Handled = true;
            };
        }

        void Cover()
        {
            var mi = new MONITORINFO { cb = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(MonitorFromWindow(_ownerHandle, 2), ref mi)) return;
            var r = mi.monitor;
            SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), r.L, r.T, r.R - r.L, r.B - r.T, 0x0020);
        }

        void Go(int d)
        {
            _i += d;
            if (_i >= Steps.Length) { Close(); return; }
            if (_i < 0) _i = 0;
            _hint.Visibility = Visibility.Collapsed;
            Paint();
        }

        void Paint()
        {
            var b = new SolidColorBrush(Steps[_i]);
            Background = b; _root.Background = b;
        }
    }
}
