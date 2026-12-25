using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PCEkspertiz.Core
{
    /// <summary>Dış kaynağa bağlanmayan, tek dosyalık HTML rapor.</summary>
    public static class ReportHtml
    {
        public static string FileName(Snapshot s)
        {
            var m = s.Hardware?.DisplayName ?? "Bilgisayar";
            var bad = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder();
            foreach (var c in m) sb.Append(bad.Contains(c) || char.IsWhiteSpace(c) || c == '.' ? '-' : c);
            var name = sb.ToString();
            while (name.Contains("--")) name = name.Replace("--", "-");
            name = name.Trim('-');
            if (name.Length > 60) name = name.Substring(0, 60).Trim('-');
            if (name.Length == 0) name = "Bilgisayar";
            return "Rapor-" + name + "-" + s.Time.ToString("yyyyMMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture) + ".html";
        }

        static string E(string s) => (s ?? Fmt.Unread).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

        static string Cls(Status s)
        {
            switch (s) { case Status.Good: return "ok"; case Status.Caution: return "warn"; case Status.Bad: return "bad"; default: return "none"; }
        }

        public static string Build(Snapshot s)
        {
            var b = new StringBuilder();
            var hw = s.Hardware ?? new HardwareInfo();
            var sections = s.Sections().ToList();
            var model = hw.DisplayName ?? "Bilgisayar";

            b.Append("<!DOCTYPE html>\n<html lang=\"tr\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
            b.Append("<title>PC Ekspertiz raporu: ").Append(E(model)).Append("</title><style>").Append(Css).Append("</style></head><body><main>");
            b.Append("<header><p class=\"app\">PC Ekspertiz raporu</p><h1>").Append(E(model)).Append("</h1><p class=\"meta\">")
             .Append(s.Time.ToString("d MMMM yyyy, HH.mm", Fmt.Tr)).Append(" · Seri no ").Append(E(hw.Serial)).Append("</p>");
            if (s.IsDemo) b.Append("<p class=\"note bad\">Bu rapor örnek veriyle üretildi; gerçek bir bilgisayara ait değildir.</p>");
            if (!s.IsAdmin && !s.IsDemo) b.Append("<p class=\"note\">Yönetici izni olmadan çalıştırıldı; disk ve pil verisi eksik olabilir.</p>");
            b.Append("</header>");

            b.Append("<section><h2>").Append(E(Judge.Headline(sections.Select(x => x.Value)))).Append("</h2><table class=\"sum\">");
            foreach (var x in sections)
            {
                b.Append("<tr><th>").Append(x.Key).Append("</th><td>").Append(Tag(x.Value.Status)).Append("</td><td>").Append(E(x.Value.Summary));
                foreach (var r in x.Value.Reasons.Where(r => r != x.Value.Summary)) b.Append("<br><small>").Append(E(r)).Append("</small>");
                b.Append("</td></tr>");
            }
            b.Append("</table></section>");

            // Disk
            b.Append("<section><h2>Disk</h2>");
            if (s.Disks.Count == 0) b.Append("<p>Disk bulunamadı.</p>");
            foreach (var d in s.Disks)
            {
                var v = Judge.Disk(d);
                b.Append("<h3>").Append(E(d.Model)).Append(' ').Append(Tag(v.Status, d.External ? "Harici" : null)).Append("</h3>");
                var rows = new List<string[]> { new[] { "Tür", Fmt.KindName(d.Kind) + (d.Bus == null ? "" : " (" + d.Bus + ")") }, new[] { "Kapasite", Fmt.Capacity(d.SizeBytes) } };
                if (!d.External) rows.AddRange(DiskRows(d));
                Table(b, rows);
            }
            b.Append("</section>");

            // Donanım
            b.Append("<section><h2>Donanım</h2>");
            if (s.Listing.Any(r => r.State != MatchState.Empty))
            {
                b.Append("<h3>İlan karşılaştırması</h3><table class=\"cmp\"><tr><th></th><th>İlanda</th><th>Bilgisayarda</th><th></th></tr>");
                foreach (var r in s.Listing)
                {
                    var mark = r.State == MatchState.Match ? "<b class=\"ok\">✓ uyuyor</b>" : r.State == MatchState.Mismatch ? "<b class=\"bad\">✗ uymuyor</b>"
                        : r.State == MatchState.Caution ? "<b class=\"warn\">! dikkat</b>" : r.State == MatchState.Unknown ? "<b class=\"warn\">karşılaştırılamadı</b>" : "";
                    b.Append("<tr><th>").Append(r.Label).Append("</th><td>").Append(r.State == MatchState.Empty ? "yazılmadı" : E(r.Claimed)).Append("</td><td>")
                     .Append(E(r.Actual)).Append("</td><td>").Append(mark);
                    if (r.Note != null) b.Append("<br><small>").Append(E(r.Note)).Append("</small>");
                    b.Append("</td></tr>");
                }
                b.Append("</table>");
            }
            Table(b, HardwareRows(hw));
            b.Append("</section>");

            // Klavye
            b.Append("<section><h2>Klavye</h2>");
            var k = s.Keyboard;
            if (k == null || !k.Finished) b.Append("<p>Klavye testi yapılmadı.</p>");
            else
            {
                b.Append("<p>").Append(k.Done).Append(" / ").Append(k.Total).Append(" tuş test edildi. Fn tuşu yazılımla algılanamaz.</p>");
                KeyList(b, k, MissingMark.Broken, "Çalışmayan tuşlar");
                KeyList(b, k, MissingMark.None, "Basılmayan tuşlar");
                KeyList(b, k, MissingMark.Absent, "Bu klavyede bulunmayan tuşlar");
            }
            b.Append("</section>");

            b.Append("<section><h2>Ekran</h2><p>").Append(E(s.PixelVerdict?.Summary ?? "Test yapılmadı")).Append(".</p></section>");

            // Pil
            b.Append("<section><h2>Pil</h2>");
            var bt = s.Battery ?? new BatteryState();
            if (bt.Present == false || bt.Items.Count == 0) b.Append("<p>").Append(E(s.BatteryVerdict?.Summary)).Append(".</p>");
            foreach (var p in bt.Items)
            {
                var w = BatteryMath.WearPercent(p.DesignMwh, p.FullMwh);
                if (w.HasValue)
                    b.Append("<div class=\"bar\"><i style=\"width:100%\"></i><span>İlk kapasite ").Append(Fmt.Num(p.DesignMwh.Value)).Append(" mWh</span></div>")
                     .Append("<div class=\"bar now\"><i style=\"width:").Append((100 - w.Value).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))
                     .Append("%\"></i><span>Bugünkü kapasite ").Append(Fmt.Num(p.FullMwh.Value)).Append(" mWh</span></div>");
                Table(b, BatteryRows(p, bt));
            }
            b.Append("</section><footer>Değerler bilgisayarın kendi bildirimlerinden okunmuştur; “okunamadı” yazan alanlarda veri alınamamıştır; “disk bildirmiyor” yazan alanları diskin kendisi vermemektedir.</footer></main></body></html>");
            return b.ToString();
        }

        // Panel ve rapor aynı satırları kullanır.
        public static List<string[]> DiskRows(DiskInfo d)
        {
            var r = new List<string[]>
            {
                new[] { "Sağlık", d.HealthPercent.HasValue ? Fmt.Percent(d.HealthPercent.Value) : d.Kind == DiskKind.Hdd ? "HDD ömür yüzdesi bildirmez" : Fmt.Missing(d) },
                new[] { "Çalışma süresi", d.PowerOnHours.HasValue ? Fmt.Num(d.PowerOnHours.Value) + " saat (" + Fmt.HoursAsDays(d.PowerOnHours.Value) + ")" : Fmt.Missing(d) },
                new[] { "Açılma sayısı", Fmt.NumOr(d.PowerCycles, d) },
                new[] { "Sıcaklık", d.TemperatureC.HasValue ? d.TemperatureC + " °C" : Fmt.Missing(d) },
                new[] { "Toplam yazılan veri", (d.WrittenApprox && d.WrittenBytes.HasValue ? "yaklaşık " : "") + Fmt.Written(d) }
            };
            r.AddRange(ErrorRows(d));
            r.Add(new[] { "Kaynak", d.Sources.Count > 0 ? string.Join(" + ", d.Sources) : d.ReadNote ?? Fmt.Unread });
            return r;
        }

        public static List<string[]> ErrorRows(DiskInfo d)
        {
            var r = new List<string[]>();
            if (d.CriticalWarning.HasValue || d.Kind == DiskKind.Nvme)
            {
                r.Add(new[] { "Kritik uyarı", !d.CriticalWarning.HasValue ? Fmt.Unread : d.CriticalWarning == 0 ? "yok" : "0x" + d.CriticalWarning.Value.ToString("X2") });
                r.Add(new[] { "Veri hatası", Fmt.NumOr(d.MediaErrors) });
                r.Add(new[] { "Ani kapanma", Fmt.NumOr(d.UnsafeShutdowns) });
            }
            else
            {
                r.Add(new[] { "Yeniden atanmış sektör", Fmt.NumOr(d.Reallocated, d) });
                r.Add(new[] { "Bekleyen sektör", Fmt.NumOr(d.Pending, d) });
                r.Add(new[] { "Düzeltilemeyen sektör", Fmt.NumOr(d.Uncorrectable, d) });
            }
            return r;
        }

        public static string CpuText(HardwareInfo h) => h.Cpu == null ? Fmt.Unread
            : ListingMatcher.CleanName(h.Cpu) + (h.Cores.HasValue ? " (" + h.Cores + " çekirdek, " + h.Threads + " iş parçacığı)" : "");

        public static string GpuText(GpuInfo g) =>
            ListingMatcher.CleanName(g.Name) + (g.Integrated ? " (dahili)" : g.VramBytes.HasValue ? " (" + Fmt.Gib(g.VramBytes) + ")" : " (bellek " + Fmt.Unread + ")");

        public static List<string[]> HardwareRows(HardwareInfo h)
        {
            var r = new List<string[]>
            {
                new[] { "Model", h.DisplayName ?? Fmt.Unread },
                new[] { "Seri no", h.Serial ?? Fmt.Unread },
                new[] { "İşlemci", CpuText(h) },
                new[] { "Ekran kartı", h.Gpus.Count == 0 ? Fmt.Unread : string.Join("\n", h.Gpus.Select(GpuText)) },
                new[] { "RAM", Fmt.Gib(h.RamBytes) + (h.RamSlots.HasValue && h.Ram.Count > 0 ? ", " + h.RamSlots + " yuvanın " + h.Ram.Count + " tanesi dolu" : "") }
            };
            if (h.Ram.Count > 0) r.Add(new[] { "RAM modülleri", string.Join("\n", h.Ram.Select(RamText)) });
            r.Add(new[] { "Ekran", h.Screen ?? Fmt.Unread });
            r.Add(new[] { "Windows", (h.Windows ?? Fmt.Unread) + (h.Activated == true ? ", etkin" : h.Activated == false ? ", etkinleştirilmemiş" : ", etkinleştirme " + Fmt.Unread) });
            r.Add(new[] { "BIOS", (h.BiosDate.HasValue ? h.BiosDate.Value.ToString("d MMMM yyyy", Fmt.Tr) : "tarih " + Fmt.Unread) + (h.BiosVersion == null ? "" : ", sürüm " + h.BiosVersion) });
            return r;
        }

        public static string RamText(RamModule m) =>
            string.Join(" ", new[] { m.Slot == null ? null : m.Slot + ":", Fmt.Gib(m.CapacityBytes), m.Type, m.SpeedMhz.HasValue ? m.SpeedMhz + " MT/s" : null, m.Maker }.Where(x => !string.IsNullOrWhiteSpace(x)));

        public static List<string[]> BatteryRows(BatteryInfo p, BatteryState s)
        {
            var w = BatteryMath.WearPercent(p.DesignMwh, p.FullMwh);
            return new List<string[]>
            {
                new[] { "Kapasite kaybı", w.HasValue ? Fmt.Percent(w.Value) : Fmt.Unread },
                new[] { "Döngü sayısı", p.Cycles.HasValue ? Fmt.Num(p.Cycles.Value) : "bildirilmiyor" },
                new[] { "Şu anki şarj", s.ChargePercent.HasValue ? Fmt.Percent(s.ChargePercent.Value) : Fmt.Unread },
                new[] { "Güç", s.OnAc == true ? "Prize takılı" : s.OnAc == false ? "Pilden çalışıyor" : Fmt.Unread },
                new[] { "Kimya", p.Chemistry ?? Fmt.Unread },
                new[] { "Üretici", p.Maker ?? Fmt.Unread }
            };
        }

        static void KeyList(StringBuilder b, KeyboardSession k, MissingMark m, string title)
        {
            var l = k.Missing.Where(x => k.MarkOf(x.Id) == m).Select(x => x.Name).ToList();
            if (l.Count > 0) b.Append("<p><b>").Append(title).Append(":</b> ").Append(E(string.Join(", ", l))).Append("</p>");
        }

        static string Tag(Status s, string text = null) => "<b class=\"" + Cls(s) + "\">" + (text ?? Fmt.StatusName(s)) + "</b>";

        static void Table(StringBuilder b, IEnumerable<string[]> rows)
        {
            b.Append("<table>");
            foreach (var r in rows) b.Append("<tr><th>").Append(r[0]).Append("</th><td>").Append(E(r[1]).Replace("\n", "<br>")).Append("</td></tr>");
            b.Append("</table>");
        }

        const string Css = @"
body{margin:0;background:#fff;color:#1b1f23;font:15px/1.5 'Segoe UI',system-ui,sans-serif;font-variant-numeric:tabular-nums}
main{max-width:820px;margin:0 auto;padding:32px 24px 48px}
h1{font-size:26px;line-height:1.2;margin:2px 0 4px;font-weight:600}h2{font-size:18px;margin:0 0 10px;font-weight:600}h3{font-size:15px;margin:16px 0 4px;font-weight:600}
.app,.meta,small,footer{color:#59626b}.app,.meta{margin:0}
section{border-top:1px solid #d5dade;padding:20px 0}header{padding-bottom:20px}
table{width:100%;border-collapse:collapse}th,td{text-align:left;vertical-align:top;padding:5px 12px 5px 0;border-bottom:1px solid #eceff1}
th{width:190px;font-weight:400;color:#59626b}.sum th{width:100px;color:inherit;font-weight:600}.sum td:nth-child(2){width:90px}.cmp th{width:110px}
.ok{color:#1b7a4b}.warn{color:#935f00}.bad{color:#b93423}.none{color:#59626b}
.note{margin:12px 0 0;padding:8px 12px;border:1px solid #d5dade}
.bar{position:relative;height:26px;background:#f1f3f5;margin:4px 0}.bar i{position:absolute;inset:0 auto 0 0;background:#cfd6dc}.bar.now i{background:#9cc7e0}.bar span{position:relative;padding:0 8px;line-height:26px;font-size:13px}
footer{border-top:1px solid #d5dade;padding-top:12px;font-size:13px}
@media print{main{padding:0}section{break-inside:avoid}.bar,.bar i{-webkit-print-color-adjust:exact;print-color-adjust:exact}}
@media(max-width:560px){th{width:120px}}
";
    }
}
