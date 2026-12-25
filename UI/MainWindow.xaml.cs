using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PCEkspertiz.Core;
using PCEkspertiz.Probe;

namespace PCEkspertiz.UI
{
    public partial class MainWindow : Window
    {
        /// <summary>Çökme yolunda da kaldırılabilsin diye süreç genelinde tutulur.</summary>
        internal static KeyboardHook ActiveHook;

        readonly Section _disk = new Section("Disk"), _hw = new Section("Donanım"), _kb = new Section("Klavye"),
                         _px = new Section("Ekran"), _bat = new Section("Pil");
        Section[] All => new[] { _disk, _hw, _kb, _px, _bat };

        List<DiskInfo> _disks = new List<DiskInfo>();
        HardwareInfo _hardware = new HardwareInfo();
        BatteryState _battery = new BatteryState();
        List<MatchRow> _matches = new List<MatchRow>();
        bool _disksReady, _hwReady;
        bool _scanning;
        KeyboardSession _keys = new KeyboardSession();
        bool? _sawDead; bool _pixelTested;
        bool? _twoColumns;

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

        public MainWindow()
        {
            InitializeComponent();
            var wa = SystemParameters.WorkArea;
            Width = Math.Min(1320, wa.Width); Height = Math.Min(860, wa.Height);
            if (App.ShotPath != null)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = -30000; Top = -30000; ShowInTaskbar = false; ShowActivated = false;
            }
            else if (wa.Width < 1400) WindowState = WindowState.Maximized;

            AdminBar.Visibility = App.IsAdmin || App.Demo ? Visibility.Collapsed : Visibility.Visible;
            DemoBar.Visibility = App.Demo ? Visibility.Visible : Visibility.Collapsed;

            BuildListingTable();
            BuildKeyboard();
            BuildPixel();
            Place(true);
            foreach (var s in All) s.Set(new Verdict());
            _kb.Set(_keys.Evaluate()); _px.Set(Judge.Pixels(null, false));
            UpdateHeader();

            SourceInitialized += (s, e) =>
            {
                int on = 1; var h = new WindowInteropHelper(this).Handle;
                try { if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4); } catch (Exception) { }
            };
            Columns.SizeChanged += (s, e) => Place(e.NewSize.Width >= 1040);
            Activated += (s, e) => { if (ActiveHook != null) ActiveHook.Capture = true; };
            Deactivated += (s, e) => { if (ActiveHook != null) ActiveHook.Capture = false; };
            Closing += (s, e) => StopHook();
            Loaded += async (s, e) =>
            {
                await Scan();
                if (App.ShotPath != null) { await Shot(); Application.Current.Shutdown(Environment.ExitCode); }
            };
        }

        // ================================================================ yerleşim

        void Place(bool two)
        {
            if (_twoColumns == two) return;
            _twoColumns = two;
            LeftCol.Children.Clear(); RightCol.Children.Clear();
            ColL.Width = two ? new GridLength(58, GridUnitType.Star) : new GridLength(1, GridUnitType.Star);
            ColR.Width = two ? new GridLength(42, GridUnitType.Star) : new GridLength(0);
            RightWrap.Visibility = two ? Visibility.Visible : Visibility.Collapsed;
            var left = two ? new[] { _disk, _kb } : All;
            foreach (var x in left) LeftCol.Children.Add(x);
            if (two) foreach (var x in new[] { _hw, _bat, _px }) RightCol.Children.Add(x);
        }


        void UpdateHeader()
        {
            var v = All.Select(s => s.Busy ? new Verdict(Status.Waiting, "Okunuyor…") : s.Verdict).ToList();
            Headline.Text = All.Any(s => s.Busy) ? "Bilgisayar inceleniyor…" : Judge.Headline(v);

            Counts.Inlines.Clear();
            void C(Status s, string word, bool always)
            {
                var n = v.Count(x => x.Status == s);
                if (n == 0 && !always) return;
                if (Counts.Inlines.Count > 0) Counts.Inlines.Add(new Run("    "));
                Counts.Inlines.Add(new Run(n.ToString()) { FontWeight = FontWeights.SemiBold, Foreground = n > 0 && s != Status.Waiting ? Pal.Of(s) : Pal.Text });
                Counts.Inlines.Add(new Run(" " + word));
            }
            C(Status.Good, "iyi", true); C(Status.Caution, "dikkat", true); C(Status.Bad, "sorunlu", true); C(Status.Waiting, "bekliyor", true); C(Status.NoData, "veri yok", false);
            var name = _hardware.DisplayName;
            if (name != null) Counts.Inlines.Add(new Run("    " + name) { Foreground = Pal.Muted });

            Strip.Children.Clear();
            for (int i = 0; i < All.Length; i++)
            {
                var sec = All[i]; var x = v[i];
                var g = Pal.Cols(GridLength.Auto, Pal.Star());
                g.Children.Add(Pal.Mark(x.Status).Pad(0, 1, 8));
                var t = new StackPanel();
                t.Children.Add(Pal.T(sec.Title, 13, bold: true));
                t.Children.Add(Pal.T(x.Summary, 12, Pal.Soft));
                g.Children.Add(t.At(1));
                g.Margin = new Thickness(i == 0 ? 24 : 14, 9, 10, 10);
                var b = new Button
                {
                    Style = (Style)FindResource("BtnPlain"), ToolTip = x.Summary,
                    Content = new Border { BorderBrush = Pal.Line, BorderThickness = new Thickness(i == 0 ? 0 : 1, 1, 0, 0), Child = g }
                };
                System.Windows.Automation.AutomationProperties.SetName(b, sec.Title + ": " + Fmt.StatusName(x.Status) + ". " + x.Summary);
                b.Click += (s, e) => ScrollTo(sec);
                Strip.Children.Add(b);
            }
        }

        void ScrollTo(Section s) => Scroller.ScrollToVerticalOffset(s.TranslatePoint(new Point(0, 0), Columns).Y);

        // ================================================================== tarama

        async Task Scan()
        {
            if (_scanning) return;
            _scanning = true;
            RescanBtn.IsEnabled = ReportBtn.IsEnabled = false;
            _disksReady = _hwReady = false;
            foreach (var s in new[] { _disk, _hw, _bat }) s.SetBusy();
            UpdateHeader();
            try
            {
                await Task.WhenAll(
                    Load(() => App.Demo ? DemoData.Disks() : DiskProbe.Read(), new List<DiskInfo>(), r => { _disks = r; _disksReady = true; ShowDisks(); ShowHardware(); }),
                    Load(() => App.Demo ? DemoData.Hardware() : HardwareProbe.Read(), new HardwareInfo(), r => { _hardware = r; _hwReady = true; ShowHardware(); }),
                    Load(() => App.Demo ? DemoData.Battery() : BatteryProbe.Read(), new BatteryState(), r => { _battery = r; ShowBattery(); }));
            }
            finally
            {
                _scanning = false;
                RescanBtn.IsEnabled = ReportBtn.IsEnabled = true;
                UpdateHeader();
            }
        }

        async Task Load<T>(Func<T> read, T fallback, Action<T> show)
        {
            T r;
            try { r = await Task.Run(read); } catch (Exception) { r = fallback; }
            show(r);
            UpdateHeader();
        }

        // ==================================================================== disk

        static Brush ValueColor(string v) => v == Fmt.Unread ? Pal.Muted : Pal.Text;

        static StackPanel Stat(string label, string value, string sub = null, Brush color = null)
        {
            var s = new StackPanel { Margin = new Thickness(0, 0, 16, 10) };
            s.Children.Add(Pal.T(label, 12, Pal.Muted));
            s.Children.Add(Pal.T(value, 14, color ?? ValueColor(value), value != Fmt.Unread));
            if (sub != null) s.Children.Add(Pal.T(sub, 12, Pal.Soft, wrap: true));
            return s;
        }

        void ShowDisks()
        {
            _disk.Set(Judge.Disks(_disks));
            _disk.Body.Children.Clear();
            bool first = true;
            foreach (var d in _disks)
            {
                var v = Judge.Disk(d);
                var item = new StackPanel { Margin = new Thickness(0, first ? 0 : 14, 0, 0) };
                if (!first) item.Children.Add(new Border { Height = 1, Background = Pal.Line, Margin = new Thickness(0, 0, 0, 14) });
                first = false;

                var head = Pal.Cols(Pal.Star(), GridLength.Auto);
                var title = Pal.T(d.Model ?? "Disk " + d.Number, 14, bold: true); title.ToolTip = d.Serial == null ? null : "Seri no " + d.Serial;
                head.Children.Add(title);
                var tail = Fmt.KindName(d.Kind) + (d.Bus != null && !Fmt.KindName(d.Kind).Contains(d.Bus) ? ", " + d.Bus : "") + "   " + Fmt.Capacity(d.SizeBytes);
                head.Children.Add(Pal.T(d.External ? "Harici, değerlendirilmedi   " + Fmt.Capacity(d.SizeBytes) : tail, 13, Pal.Soft).Pad(16).At(1));
                item.Children.Add(head);
                _disk.Body.Children.Add(item);
                if (d.External) continue;

                var row = Pal.Cols(Pal.Px(118), Pal.Star());
                row.Margin = new Thickness(0, 10, 0, 0);
                var health = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
                health.Children.Add(Pal.T("Sağlık", 12, Pal.Muted));
                if (d.HealthPercent.HasValue)
                {
                    health.Children.Add(new TextBlock { Text = Fmt.Percent(d.HealthPercent.Value), FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = Pal.Of(v.Status), LineHeight = 36, LineStackingStrategy = LineStackingStrategy.BlockLineHeight });
                    health.Children.Add(Meter(d.HealthPercent.Value / 100.0, Pal.Of(v.Status), 4).Pad(0, 4));
                }
                else health.Children.Add(Pal.T(d.Kind == DiskKind.Hdd ? "HDD ömür yüzdesi bildirmez" : Fmt.Missing(d), 13, Pal.Muted, wrap: true).Pad(0, 2));
                row.Children.Add(health);

                var u = new Grid();
                for (int i = 0; i < 4; i++) u.ColumnDefinitions.Add(new ColumnDefinition { Width = Pal.Star(i == 0 ? 1.35 : 1) });
                u.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); u.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                u.Children.Add(Stat("Çalışma süresi", d.PowerOnHours.HasValue ? Fmt.Num(d.PowerOnHours.Value) + " saat" : Fmt.Missing(d), d.PowerOnHours.HasValue ? Fmt.HoursAsDays(d.PowerOnHours.Value) : null).At(0));
                u.Children.Add(Stat("Açılma sayısı", Fmt.NumOr(d.PowerCycles, d)).At(1));
                u.Children.Add(Stat("Yazılan veri", Fmt.Written(d), d.WrittenApprox && d.WrittenBytes.HasValue ? "yaklaşık" : null).At(2));
                u.Children.Add(Stat("Sıcaklık", d.TemperatureC.HasValue ? d.TemperatureC + " °C" : Fmt.Missing(d)).At(3));
                var errs = ReportHtml.ErrorRows(d);
                for (int i = 0; i < errs.Count; i++)
                {
                    var val = errs[i][1];
                    bool alarm = val != "0" && val != "yok" && val != Fmt.Unread && val != Fmt.NotReported && errs[i][0] != "Ani kapanma";
                    u.Children.Add(Stat(errs[i][0], val, null, alarm ? Pal.Caution : null).At(i, 1));
                }
                row.Children.Add(u.At(1));
                item.Children.Add(row);
                var src = d.Sources.Count > 0 ? "Kaynak: " + string.Join(" + ", d.Sources) : d.ReadNote;
                if (src != null) item.Children.Add(Pal.T(src, 12, Pal.Muted, wrap: true));
            }
            Pal.Fade(_disk.Body);
        }

        static Grid Meter(double part, Brush color, double height)
        {
            part = Math.Max(0, Math.Min(1, part));
            var g = Pal.Cols(Pal.Star(part), Pal.Star(1 - part));
            g.Height = height;
            var back = new Border { Background = Pal.Line, CornerRadius = new CornerRadius(2) };
            Grid.SetColumnSpan(back, 2);
            g.Children.Add(back);
            g.Children.Add(new Border { Background = color, CornerRadius = new CornerRadius(2) });
            return g;
        }

        // ================================================================= donanım

        readonly TextBox[] _claims = new TextBox[4];
        readonly TextBlock[] _actual = new TextBlock[4];
        readonly ContentControl[] _marks = new ContentControl[4];
        readonly TextBlock[] _notes = new TextBlock[4];
        readonly StackPanel _hwDetails = new StackPanel();

        void BuildListingTable()
        {
            var labels = new[] { "İşlemci", "Ekran kartı", "RAM", "Disk" };
            var hints = new[] { "ör. i7-7700HQ", "ör. GTX 1070", "ör. 16 GB", "ör. 512 GB" };
            var g = Pal.Cols(Pal.Px(84), Pal.Star(), Pal.Px(136), Pal.Px(28));
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.Children.Add(Pal.T("Bilgisayarda", 12, Pal.Muted).Pad(0, 0, 0, 4).At(1));
            g.Children.Add(Pal.T("İlanda yazan", 12, Pal.Muted).Pad(0, 0, 0, 4).At(2));
            for (int i = 0; i < 4; i++)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 36 });
                g.Children.Add(Pal.T(labels[i], 13, Pal.Soft).Pad(0, 9).At(0, i + 1));
                var cell = new StackPanel { Margin = new Thickness(0, 9, 12, 5) };
                cell.Children.Add(_actual[i] = Pal.T("", 13, wrap: true));
                cell.Children.Add(_notes[i] = Pal.T("", 12, Pal.Soft, wrap: true));
                g.Children.Add(cell.At(1, i + 1));
                _claims[i] = new TextBox { Tag = hints[i], VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0), MaxLength = 80 };
                System.Windows.Automation.AutomationProperties.SetName(_claims[i], "İlanda yazan " + labels[i].ToLower(Fmt.Tr));
                _claims[i].TextChanged += (s, e) => { if (_hwReady) UpdateMatches(); };
                g.Children.Add(_claims[i].At(2, i + 1));
                _marks[i] = new ContentControl { Margin = new Thickness(10, 10, 0, 0), VerticalAlignment = VerticalAlignment.Top, Focusable = false };
                g.Children.Add(_marks[i].At(3, i + 1));
            }
            _hw.Body.Children.Add(g);
            _hw.Body.Children.Add(_hwDetails.Pad(0, 10));
        }

        void ShowHardware()
        {
            if (!_hwReady) return;
            var h = _hardware;
            _actual[0].Text = ReportHtml.CpuText(h);
            _actual[1].Text = h.Gpus.Count == 0 ? Fmt.Unread : string.Join("\n", h.Gpus.Select(ReportHtml.GpuText));
            _actual[2].Text = Fmt.Gib(h.RamBytes) + (h.RamSlots.HasValue && h.Ram.Count > 0 ? ", " + h.RamSlots + " yuvanın " + h.Ram.Count + " tanesi dolu" : "");
            var inner = _disks.Where(d => !d.External).ToList();
            _actual[3].Text = !_disksReady ? "Okunuyor…" : inner.Count == 0 ? Fmt.Unread : string.Join("\n", inner.Select(d => Fmt.Capacity(d.SizeBytes) + " " + Fmt.KindName(d.Kind)));
            foreach (var a in _actual) a.Foreground = ValueColor(a.Text);

            _hwDetails.Children.Clear();
            var skip = new HashSet<string> { "İşlemci", "Ekran kartı", "RAM" };
            foreach (var r in ReportHtml.HardwareRows(h).Where(r => !skip.Contains(r[0])))
                _hwDetails.Children.Add(Pair(r[0], r[1], r[0] == "Windows" && h.Activated == false ? Pal.Caution : null));
            UpdateMatches();
        }

        static Grid Pair(string label, string value, Brush color = null)
        {
            var g = Pal.Cols(Pal.Px(108), Pal.Star());
            g.Margin = new Thickness(0, 3, 0, 3);
            g.Children.Add(Pal.T(label, 13, Pal.Soft));
            g.Children.Add(Pal.T(value, 13, color ?? ValueColor(value), wrap: true).At(1));
            return g;
        }

        void UpdateMatches()
        {
            _matches = ListingMatcher.Compare(new Listing { Cpu = _claims[0].Text, Gpu = _claims[1].Text, Ram = _claims[2].Text, Disk = _claims[3].Text }, _hardware, _disks);
            for (int i = 0; i < 4; i++)
            {
                var m = _matches[i];
                _marks[i].Content = m.State == MatchState.Empty ? null : Pal.Mark(m.State == MatchState.Match ? Status.Good : m.State == MatchState.Mismatch ? Status.Bad : Status.Caution, 16);
                _marks[i].ToolTip = m.State == MatchState.Match ? "Uyuyor" : m.State == MatchState.Mismatch ? "Uymuyor" : m.State == MatchState.Caution ? "Dikkat" : m.State == MatchState.Unknown ? "Karşılaştırılamadı" : null;
                _notes[i].Text = m.State == MatchState.Mismatch ? "İlana uymuyor" + (m.Note == null ? "" : ". " + m.Note) : m.Note ?? "";
                _notes[i].Foreground = m.State == MatchState.Mismatch ? Pal.Bad : m.State == MatchState.Caution ? Pal.Caution : Pal.Soft;
                _notes[i].Visibility = _notes[i].Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
            if (!_disksReady) return; // disk okunmadan karar verme
            _hw.Set(Judge.Hardware(_hardware, _matches));
            UpdateHeader();
        }

        // ===================================================================== pil

        void ShowBattery()
        {
            _bat.Set(Judge.Battery(_battery));
            _bat.Body.Children.Clear();
            if (_battery.Present == false || _battery.Items.Count == 0)
            {
                _bat.Body.Children.Add(Pal.T(_battery.Present == false ? "Bu bilgisayarda pil yok." : "Pil verisi okunamadı.", 13, Pal.Soft));
                return;
            }
            foreach (var p in _battery.Items)
            {
                if (_battery.Items.Count > 1) _bat.Body.Children.Add(Pal.T(p.Name ?? "Pil", 13, bold: true).Pad(0, 4, 0, 6));
                var w = BatteryMath.WearPercent(p.DesignMwh, p.FullMwh);
                if (w.HasValue)
                {
                    double max = Math.Max(p.DesignMwh.Value, p.FullMwh.Value);
                    _bat.Body.Children.Add(CapacityBar("İlk kapasite", p.DesignMwh.Value, max, Pal.Muted));
                    _bat.Body.Children.Add(CapacityBar("Bugünkü kapasite", p.FullMwh.Value, max, Pal.Of(_battery.Items.Count == 1 ? _bat.Verdict.Status : SingleStatus(p))));
                }
                var rows = ReportHtml.BatteryRows(p, _battery);
                var g = new UniformGrid3();
                foreach (var r in rows) g.Children.Add(Stat(r[0], r[1], null, r[0] == "Kapasite kaybı" && w.HasValue ? Pal.Of(SingleStatus(p)) : null));
                _bat.Body.Children.Add(g.Pad(0, 12, 0, -10));
            }
            Pal.Fade(_bat.Body);
        }

        static Status SingleStatus(BatteryInfo p)
        {
            var s = new BatteryState { Present = true };
            s.Items.Add(p);
            return Judge.Battery(s).Status;
        }

        sealed class UniformGrid3 : System.Windows.Controls.Primitives.UniformGrid { public UniformGrid3() { Columns = 3; } }

        static Grid CapacityBar(string label, long mwh, double max, Brush color)
        {
            var g = Pal.Cols(Pal.Px(118), Pal.Star(), Pal.Px(96));
            g.Margin = new Thickness(0, 3, 0, 3);
            g.Children.Add(Pal.T(label, 13, Pal.Soft));
            var m = Meter(mwh / max, color, 12).At(1);
            m.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(m);
            var t = Pal.T(Fmt.Num(mwh) + " mWh", 13).At(2);
            t.HorizontalAlignment = HorizontalAlignment.Right;
            g.Children.Add(t);
            return g;
        }

        // ================================================================== klavye

        readonly KeyboardView _view = new KeyboardView();
        readonly TextBlock _counter = Pal.T("", 13, Pal.Soft), _keyNote = Pal.T("", 12, Pal.Muted, wrap: true), _extras = Pal.T("", 12, Pal.Soft, wrap: true);
        readonly TextBlock _exitHint = Pal.T("Çıkmak için Esc'yi 2 sn basılı tut ya da 'Testi bitir'e tıkla", 13, Pal.Text, wrap: true);
        readonly Button _kbBtn = new Button { Content = "Testi başlat", Focusable = false };
        readonly CheckBox _numpad = new CheckBox { Content = "Sayısal tuş takımı var", Focusable = false };
        readonly StackPanel _missing = new StackPanel();

        void BuildKeyboard()
        {
            var bar = Pal.Cols(GridLength.Auto, Pal.Star(), GridLength.Auto);
            bar.Children.Add(_kbBtn);
            _counter.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(_counter.Pad(14).At(1));
            _numpad.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(_numpad.At(2));
            _kb.Body.Children.Add(bar);
            _kb.Body.Children.Add(_exitHint.Pad(0, 8));
            _kb.Body.Children.Add(new Viewbox { Child = _view, Stretch = Stretch.Uniform, MaxHeight = 330, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 8) });
            _kb.Body.Children.Add(_extras);
            _kb.Body.Children.Add(_missing);
            _keyNote.Text = "Fn tuşu yazılımla algılanamaz; elle deneyin. F1–F12 ses veya parlaklık ayarlıyorsa Fn ile birlikte basın. Test sırasında tuşlar yalnız burada çalışır (Ctrl+Alt+Del hariç).";
            _kb.Body.Children.Add(_keyNote);

            _kbBtn.Click += (s, e) => { if (_keys.Running) FinishKeys(); else StartKeys(); };
            _numpad.Click += (s, e) => { _keys.Numpad = _numpad.IsChecked == true; _view.Build(_keys); RefreshKeys(); };
            _view.Build(_keys);
            RefreshKeys();
        }

        KeyboardHook NewHook(bool capture)
        {
            var hook = new KeyboardHook { Capture = capture };
            hook.Key += (vk, scan, ext, down) => Dispatcher.BeginInvoke(new Action(() => OnKey(hook, vk, scan, ext, down)));
            hook.ExitHeld += () => Dispatcher.BeginInvoke(new Action(() => OnExitHeld(hook)));
            return hook;
        }

        void StartKeys()
        {
            var hook = NewHook(IsActive);
            if (!hook.Start())
            {
                hook.Dispose();
                _extras.Text = "Klavye dinleyicisi başlatılamadı. Bir güvenlik yazılımı engelliyor olabilir.";
                _extras.Visibility = Visibility.Visible;
                return;
            }
            BeginKeys(hook);
        }

        void BeginKeys(KeyboardHook hook)
        {
            ActiveHook = hook;
            _keys = new KeyboardSession { Numpad = _numpad.IsChecked == true, Running = true };
            _view.Build(_keys);
            RefreshKeys();
            ScrollTo(_kb); // küçük ekranda klavye çizimi görünür kalsın
        }

        void OnKey(KeyboardHook from, int vk, int scan, bool ext, bool down)
        {
            if (from != ActiveHook || !_keys.Running) return;
            var k = KeyboardLayout.Find(vk, scan, ext, out var ignore);
            if (ignore) return;
            if (k == null || (k.Numpad && !_keys.Numpad))
            {
                var name = k?.Name ?? KeyName(vk);
                if (down && !_keys.Extras.Contains(name)) { _keys.Extras.Add(name); RefreshKeys(); }
                return;
            }
            // Bırakılınca "test edildi" sayılır; bazı klavyeler PrtSc için yalnız bırakılış gönderir.
            if (!down) _keys.Tested.Add(k.Id);
            _view.Press(k.Id, down);
            if (!down && _keys.Done == _keys.Total) FinishKeys(); else RefreshKeys();
        }

        void OnExitHeld(KeyboardHook from)
        {
            if (from != ActiveHook || !_keys.Running) return;
            var esc = KeyboardLayout.Find(0x1B, 1, false, out _);
            if (esc != null) { _keys.Tested.Add(esc.Id); _view.Press(esc.Id, false); } // basılı tutulabildiğine göre çalışıyor
            FinishKeys();
        }

        static string KeyName(int vk)
        {
            switch (vk)
            {
                case 0x13: return "Pause"; case 0x21: return "Page Up"; case 0x22: return "Page Down"; case 0x23: return "End"; case 0x24: return "Home";
                case 0x5C: return "Sağ Windows"; case 0x5D: return "Menü"; case 0x91: return "Scroll Lock"; case 0xAD: return "Sessiz"; case 0xAE: return "Ses azalt";
                case 0xAF: return "Ses artır"; case 0xB0: return "Sonraki parça"; case 0xB1: return "Önceki parça"; case 0xB3: return "Oynat/Duraklat"; case 0xB7: return "Hesap makinesi";
                default: return "Tuş 0x" + vk.ToString("X2");
            }
        }

        void FinishKeys()
        {
            StopHook();
            _keys.Running = false; _keys.Finished = true;
            _view.Refresh();
            RefreshKeys();
        }

        void StopHook()
        {
            var h = ActiveHook;
            ActiveHook = null;
            h?.Dispose();
        }

        void RefreshKeys()
        {
            _kbBtn.Content = _keys.Running ? "Testi bitir" : _keys.Finished ? "Testi yinele" : "Testi başlat";
            _counter.Text = _keys.Running || _keys.Finished ? _keys.Done + " / " + _keys.Total + " tuş test edildi" : _keys.Total + " tuş, her birine bir kez basın";
            _counter.Foreground = _keys.Running ? Pal.Text : Pal.Soft;
            _numpad.IsEnabled = !_keys.Running;
            _exitHint.Visibility = _keys.Running ? Visibility.Visible : Visibility.Collapsed;
            _extras.Text = _keys.Extras.Count == 0 ? "" : "Çizimde olmayan ama algılanan tuşlar: " + string.Join(", ", _keys.Extras);
            _extras.Visibility = _extras.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            BuildMissing();
            _kb.Set(_keys.Evaluate());
            UpdateHeader();
        }

        void BuildMissing()
        {
            _missing.Children.Clear();
            var miss = _keys.Finished ? _keys.Missing : new List<KeyDef>();
            if (miss.Count == 0) return;

            void MarkAll(MissingMark m) { foreach (var k in miss) _keys.Marks[k.Id] = m; Apply(); }
            void Apply() { _view.Refresh(); RefreshKeys(); }

            var head = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            head.Children.Add(Center(Pal.T("Basılmayan " + miss.Count + " tuşu işaretleyin", 13, bold: true).Pad(0, 0, 14)));
            head.Children.Add(Small("Hepsi: bu tuşlar klavyede yok", false, () => MarkAll(MissingMark.Absent)));
            head.Children.Add(Small("Hepsi: çalışmıyor", false, () => MarkAll(MissingMark.Broken)));
            _missing.Children.Add(head);

            var list = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            foreach (var k in miss)
            {
                var key = k; var m = _keys.MarkOf(k.Id);
                var row = new StackPanel { Orientation = Orientation.Horizontal, Width = 262, Margin = new Thickness(0, 2, 12, 2) };
                var n = Pal.T(k.Name, 13); n.Width = 96;
                row.Children.Add(Center(n));
                void Set(MissingMark x) { _keys.Marks[key.Id] = _keys.MarkOf(key.Id) == x ? MissingMark.None : x; Apply(); }
                row.Children.Add(Small("Klavyede yok", m == MissingMark.Absent, () => Set(MissingMark.Absent)));
                row.Children.Add(Small("Çalışmıyor", m == MissingMark.Broken, () => Set(MissingMark.Broken), true));
                list.Children.Add(row);
            }
            _missing.Children.Add(list);
        }

        static FrameworkElement Center(FrameworkElement e) { e.VerticalAlignment = VerticalAlignment.Center; return e; }

        static Button Small(string text, bool on, Action click, bool danger = false)
        {
            var b = new Button { Content = text, Height = 24, FontSize = 12, Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(0, 0, 6, 0), Focusable = true };
            if (on)
            {
                b.Background = danger ? Pal.BadTint : Pal.LineStrong;
                b.BorderBrush = danger ? Pal.Bad : Pal.Muted;
                if (danger) b.Foreground = Pal.Bad;
            }
            b.Click += (s, e) => click();
            return b;
        }

        // =================================================================== ekran

        readonly StackPanel _pxAnswer = new StackPanel { Orientation = Orientation.Horizontal };

        void BuildPixel()
        {
            var g = Pal.Cols(GridLength.Auto, Pal.Star());
            var b = new Button { Content = "Ölü piksel testini aç", VerticalAlignment = VerticalAlignment.Top };
            b.Click += (s, e) => RunPixel();
            g.Children.Add(b);
            g.Children.Add(Pal.T("Altı düz renk tam ekran gösterilir. Tık veya → ile ilerleyin, Esc ile çıkın.", 13, Pal.Soft, wrap: true).Pad(14, 1).At(1));
            _px.Body.Children.Add(g);
            _px.Body.Children.Add(_pxAnswer);
            RefreshPixel();
        }

        void RunPixel()
        {
            if (_keys.Running) FinishKeys(); // kanca Esc/boşluk tuşlarını yutmasın
            new PixelWindow(new WindowInteropHelper(this).Handle) { Owner = this }.ShowDialog();
            _pixelTested = true; _sawDead = null;
            RefreshPixel();
        }

        void RefreshPixel()
        {
            _pxAnswer.Children.Clear();
            if (_pixelTested)
            {
                _pxAnswer.Margin = new Thickness(0, 12, 0, 0);
                _pxAnswer.Children.Add(Center(Pal.T("Ölü/takılı piksel gördünüz mü?", 13, bold: true).Pad(0, 0, 12)));
                _pxAnswer.Children.Add(Small("Hayır", _sawDead == false, () => { _sawDead = false; RefreshPixel(); }));
                _pxAnswer.Children.Add(Small("Evet", _sawDead == true, () => { _sawDead = true; RefreshPixel(); }, true));
            }
            _px.Set(Judge.Pixels(_sawDead, _pixelTested));
            UpdateHeader();
        }

        // =================================================================== rapor

        Snapshot Snap() => new Snapshot
        {
            IsAdmin = App.IsAdmin, IsDemo = App.Demo, Disks = _disks, Hardware = _hardware, Battery = _battery, Listing = _matches, Keyboard = _keys,
            DiskVerdict = _disk.Verdict, HardwareVerdict = _hw.Verdict, KeyboardVerdict = _kb.Verdict, PixelVerdict = _px.Verdict, BatteryVerdict = _bat.Verdict
        };

        void ReportBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_keys.Running) FinishKeys();
            var s = Snap();
            var html = ReportHtml.Build(s);
            var path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ReportHtml.FileName(s));
            try { File.WriteAllText(path, html, new UTF8Encoding(true)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                var d = new Microsoft.Win32.SaveFileDialog { Title = "Uygulamanın klasörüne yazılamadı, kayıt yeri seçin", FileName = System.IO.Path.GetFileName(path), Filter = "HTML rapor|*.html", DefaultExt = ".html" };
                if (d.ShowDialog(this) != true) return;
                path = d.FileName;
                try { File.WriteAllText(path, html, new UTF8Encoding(true)); }
                catch (Exception ex2) when (ex2 is IOException || ex2 is UnauthorizedAccessException)
                {
                    MessageBox.Show(this, "Rapor kaydedilemedi: " + ex2.Message, "PC Ekspertiz", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
            try
            {
                // explorer üzerinden açmak, tarayıcının yönetici haklarıyla başlamasını önler.
                Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + path + "\"") { UseShellExecute = false });
            }
            catch (Exception)
            {
                MessageBox.Show(this, "Rapor kaydedildi ama tarayıcıda açılamadı:\n" + path, "PC Ekspertiz", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        async void RescanBtn_Click(object sender, RoutedEventArgs e) => await Scan();

        void AdminBtn_Click(object sender, RoutedEventArgs e)
        {
            StopHook();
            if (App.Elevate()) Application.Current.Shutdown();
            else if (_keys.Running) FinishKeys();
        }

        // ============================================================ görünmez test

        /// <summary>PCEKSPERTIZ_SHOT: paneli PNG'ye çizer. PCEKSPERTIZ_BOYUT=1366x768 pencere boyutunu verir, yoksa bütün içerik çizilir.
        /// PCEKSPERTIZ_OLCEK=1.5 çözünürlük; PCEKSPERTIZ_RAPOR=yol raporu da yazar; PCEKSPERTIZ_EKRAN=piksel tam ekran testini çizer.</summary>
        async Task Shot()
        {
            if (App.Demo)
            {
                var c = DemoData.Claims();
                _claims[0].Text = c.Cpu; _claims[1].Text = c.Gpu; _claims[2].Text = c.Ram; _claims[3].Text = c.Disk;
                _keys = DemoData.Keys();
                _numpad.IsChecked = _keys.Numpad;
                _view.Build(_keys);
                if (_keys.Running) _view.Press(KeyboardLayout.Keys.First(k => k.Label == "G").Id, true);
                RefreshKeys();
                _pixelTested = true; _sawDead = false; RefreshPixel();
            }
            if (App.Env("PCEKSPERTIZ_KLAVYE") == "sinama" && !(await SelfTestExit() && SelfTestKeys())) Environment.ExitCode = 3;
            double w = 1320, h = double.PositiveInfinity;
            var size = App.Env("PCEKSPERTIZ_BOYUT")?.Split('x');
            if (size?.Length == 2) { w = double.Parse(size[0]); h = double.Parse(size[1]); }
            double scale = double.TryParse(App.Env("PCEKSPERTIZ_OLCEK"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sc) ? sc : 1;

            FrameworkElement root = Root;
            if (App.Env("PCEKSPERTIZ_EKRAN") == "piksel")
            {
                var p = new PixelWindow(IntPtr.Zero);
                root = (FrameworkElement)p.Content; p.Content = null;
                if (double.IsInfinity(h)) h = 768;
            }
            else Content = null; // pencere boyut sınırlarından bağımsız ölçülebilsin
            // Ebeveynsiz öğede WPF yerleşimi askıya alır; yeni bir kaba koymak yeniden başlatır.
            root = new Border { Child = root };
            TextElementDefaults(root);
            for (int i = 0; i < 3; i++) // sütun düzeni SizeChanged ile değişir, yeniden ölç
            {
                root.InvalidateMeasure();
                root.Measure(new Size(w, h));
                root.Arrange(new Rect(0, 0, w, double.IsInfinity(h) ? root.DesiredSize.Height : h));
                root.UpdateLayout();
                await Task.Delay(50);
            }
            var bmp = new RenderTargetBitmap((int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(App.ShotPath)) enc.Save(f);

            var rep = App.Env("PCEKSPERTIZ_RAPOR");
            if (rep != null) File.WriteAllText(rep, ReportHtml.Build(Snap()), new UTF8Encoding(true));
        }

        /// <summary>Esc ile çıkış: kısa basış testi sürdürür, 2 sn basılı tutmak bitirir. Kanca Windows'a kurulmaz,
        /// yalnız olay işleyicisi sürülür; böylece kullanıcının tuşları sınama sırasında yutulmaz.</summary>
        async Task<bool> SelfTestExit()
        {
            var hook = NewHook(true);
            BeginKeys(hook);
            var esc = KeyboardLayout.Find(0x1B, 1, false, out _).Id;
            bool hint = _exitHint.Visibility == Visibility.Visible;
            hook.Handle(0x1B, 1, 0); await Task.Delay(100); hook.Handle(0x1B, 1, 0x80);
            await Task.Delay(hook.ExitHoldMs + 300);
            bool shortPress = _keys.Running && _keys.Tested.Contains(esc);
            hook.Handle(0x1B, 1, 0);
            await Task.Delay(hook.ExitHoldMs / 2);
            bool notEarly = _keys.Running;
            await Task.Delay(hook.ExitHoldMs / 2 + 500);
            return hint && shortPress && notEarly && _keys.Finished && ActiveHook == null && _exitHint.Visibility == Visibility.Collapsed;
        }

        /// <summary>Test akışını gerçek kancayla uçtan uca yürütür. Pencere etkin olmadığından kanca hiçbir tuşu yutmaz;
        /// olaylar doğrudan OnKey'e verilir.</summary>
        bool SelfTestKeys()
        {
            StartKeys();
            var hook = ActiveHook;
            if (hook == null || !hook.Installed || hook.Capture) return false;
            foreach (var k in KeyboardLayout.Active(_keys.Numpad).ToList())
            {
                OnKey(hook, 0, k.Scan, k.Ext, true);
                OnKey(hook, 0, k.Scan, k.Ext, false);
            }
            return _keys.Finished && ActiveHook == null && !hook.Installed && _kb.Verdict.Status == Status.Good;
        }

        static void TextElementDefaults(FrameworkElement e)
        {
            // Pencereden kopunca kalıtılan yazı özellikleri kaybolur.
            TextElement.SetFontFamily(e, new FontFamily("Segoe UI"));
            TextElement.SetFontSize(e, 13);
            TextElement.SetForeground(e, Pal.Text);
            e.UseLayoutRounding = true;
        }
    }
}
