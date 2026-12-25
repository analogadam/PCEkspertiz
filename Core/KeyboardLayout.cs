using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEkspertiz.Core
{
    public sealed class KeyDef
    {
        public string Id;
        public string Label;
        public string Name;      // listelerde görünen ad
        public double X, Y, W = 1, H = 1;
        public int Scan;
        public bool Ext;
        public bool Numpad;
        public bool Observable = true;
        public bool IsoEnter;
    }

    /// <summary>Türkçe Q dizüstü klavyesi; konumlar tuş birimiyle (1 = harf tuşu).</summary>
    public static class KeyboardLayout
    {
        public const double Width = 15, WidthWithNumpad = 19.4, Height = 5.8;
        public static readonly IReadOnlyList<KeyDef> Keys = Build();
        static readonly Dictionary<int, KeyDef> ByScan = Keys.Where(k => k.Observable).ToDictionary(k => Code(k.Scan, k.Ext));

        static int Code(int scan, bool ext) => scan | (ext ? 0x100 : 0);

        public static IEnumerable<KeyDef> Active(bool numpad) => Keys.Where(k => k.Observable && (numpad || !k.Numpad));

        /// <summary>Düşük seviyeli kanca olayını çizimdeki tuşa çevirir.
        /// null + ignore=true: Windows'un ürettiği sahte Shift/Ctrl; null + false: çizimde olmayan gerçek tuş.</summary>
        public static KeyDef Find(int vk, int scan, bool ext, out bool ignore)
        {
            ignore = false;
            // AltGr'nin sahte sol Ctrl'ü 0x21D, sayısal tuşların sahte Shift'i 0x22A/E0 2A ile gelir.
            if (scan > 0xFF || (ext && scan == 0x2A)) { ignore = true; return null; }
            if (scan == 0x36) ext = false;                                   // sağ Shift bazen "extended" işaretli gelir
            if (scan == 0x54 && vk == 0x2C) { scan = 0x37; ext = true; }     // Alt+PrtSc
            if (vk == 0x2C) { scan = 0x37; ext = true; }
            if (vk == 0x13) return null;                                     // Pause, NumLock ile aynı tarama kodunu taşır
            if (vk == 0x90) { scan = 0x45; ext = true; }
            return ByScan.TryGetValue(Code(scan, ext), out var k) ? k : null;
        }

        static List<KeyDef> Build()
        {
            var l = new List<KeyDef>();
            double x = 0, y = 0;
            void K(string label, int scan, double w = 1, bool ext = false, string name = null, double h = 1)
            {
                l.Add(new KeyDef { Id = (ext ? "E" : "") + scan.ToString("X2"), Label = label, Name = name ?? label, X = x, Y = y, W = w, H = h, Scan = scan, Ext = ext });
                x += w;
            }
            void Row(double ny) { x = 0; y = ny; }
            void Letters(string s, int scan) { foreach (var c in s) K(c.ToString(), scan++); }

            const double f = 15.0 / 16;
            K("Esc", 0x01, f, h: .8);
            for (int i = 0; i < 10; i++) K("F" + (i + 1), 0x3B + i, f, h: .8);
            K("F11", 0x57, f, h: .8); K("F12", 0x58, f, h: .8);
            K("PrtSc", 0x37, f, true, "Print Screen", .8);
            K("Ins", 0x52, f, true, "Insert", .8);
            K("Del", 0x53, f, true, "Delete", .8);

            Row(.8);
            K("\"", 0x29, name: "\" (é)"); Letters("1234567890", 0x02); K("*", 0x0C); K("-", 0x0D); K("Backspace", 0x0E, 2);

            Row(1.8);
            K("Tab", 0x0F, 1.5); Letters("QWERTYUIOPĞÜ", 0x10);
            K("Enter", 0x1C, 1.5, h: 2); l[l.Count - 1].IsoEnter = true;

            Row(2.8);
            K("Caps", 0x3A, 1.75, name: "Caps Lock"); Letters("ASDFGHJKLŞİ", 0x1E); K(",", 0x2B, name: ", (virgül)");

            Row(3.8);
            K("Shift", 0x2A, 1.25, name: "Sol Shift"); K("<", 0x56); Letters("ZXCVBNMÖÇ", 0x2C); K(".", 0x35, name: ". (nokta)");
            K("Shift", 0x36, 2.75, name: "Sağ Shift");

            Row(4.8);
            K("Ctrl", 0x1D, 1.25, name: "Sol Ctrl");
            l.Add(new KeyDef { Id = "FN", Label = "Fn", Name = "Fn", X = x, Y = y, Observable = false }); x += 1;
            K("Win", 0x5B, 1, true, "Windows"); K("Alt", 0x38, 1.25, name: "Sol Alt");
            K("Boşluk", 0x39, 5); K("AltGr", 0x38, 1.25, true); K("Ctrl", 0x1D, 1.25, true, "Sağ Ctrl");
            K("←", 0x4B, 1, true, "Sol ok");
            K("↑", 0x48, 1, true, "Yukarı ok", .5);
            x -= 1; y += .5; K("↓", 0x50, 1, true, "Aşağı ok", .5); y -= .5;
            K("→", 0x4D, 1, true, "Sağ ok");

            int from = l.Count;
            const double nx = 15.4;
            void N(string label, int scan, double cx, double cy, double w = 1, double h = 1, bool ext = false, string name = null)
            {
                x = nx + cx; y = cy; K(label, scan, w, ext, name ?? "Sayısal " + label, h);
            }
            N("Num", 0x45, 0, .8, ext: true, name: "Num Lock"); N("/", 0x35, 1, .8, ext: true); N("*", 0x37, 2, .8); N("-", 0x4A, 3, .8);
            N("7", 0x47, 0, 1.8); N("8", 0x48, 1, 1.8); N("9", 0x49, 2, 1.8); N("+", 0x4E, 3, 1.8, 1, 2);
            N("4", 0x4B, 0, 2.8); N("5", 0x4C, 1, 2.8); N("6", 0x4D, 2, 2.8);
            N("1", 0x4F, 0, 3.8); N("2", 0x50, 1, 3.8); N("3", 0x51, 2, 3.8); N("Enter", 0x1C, 3, 3.8, 1, 2, true);
            N("0", 0x52, 0, 4.8, 2); N(",", 0x53, 2, 4.8);
            for (int i = from; i < l.Count; i++) l[i].Numpad = true;
            return l;
        }
    }

    public enum MissingMark { None, Absent, Broken }

    /// <summary>Bir klavye testinin durumu; arayüzden bağımsız.</summary>
    public sealed class KeyboardSession
    {
        public bool Numpad;
        public bool Running;
        public bool Finished;
        public readonly HashSet<string> Tested = new HashSet<string>();
        public readonly Dictionary<string, MissingMark> Marks = new Dictionary<string, MissingMark>();
        public readonly List<string> Extras = new List<string>();

        public int Total => KeyboardLayout.Active(Numpad).Count();
        public int Done => KeyboardLayout.Active(Numpad).Count(k => Tested.Contains(k.Id));
        public List<KeyDef> Missing => KeyboardLayout.Active(Numpad).Where(k => !Tested.Contains(k.Id)).ToList();
        public MissingMark MarkOf(string id) => Marks.TryGetValue(id, out var m) ? m : MissingMark.None;

        public Verdict Evaluate()
        {
            if (Running) return new Verdict(Status.Waiting, Done + " / " + Total + " tuş test edildi");
            if (!Finished) return new Verdict(Status.Waiting, "Test başlatılmadı");
            var missing = Missing;
            if (missing.Count == 0) return new Verdict(Status.Good, "Tüm tuşlar çalışıyor (" + Total + " tuş)");
            var broken = missing.Where(k => MarkOf(k.Id) == MissingMark.Broken).ToList();
            var open = missing.Where(k => MarkOf(k.Id) == MissingMark.None).ToList();
            if (broken.Count > 0)
                return new Verdict(Status.Bad, broken.Count + " tuş çalışmıyor", "Çalışmayan: " + Names(broken));
            if (open.Count > 0)
                return new Verdict(Status.Caution, open.Count + " tuşa basılmadı", "Basılmayan: " + Names(open));
            return new Verdict(Status.Good, "Klavyede bulunan " + Done + " tuşun hepsi çalışıyor");
        }

        static string Names(List<KeyDef> k)
        {
            var s = string.Join(", ", k.Take(12).Select(x => x.Name));
            return k.Count > 12 ? s + " ve " + (k.Count - 12) + " tuş daha" : s;
        }
    }
}
