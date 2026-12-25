using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEkspertiz.Core
{
    /// <summary>Bütün eşikler burada. KULLANIM.md ve docs/TEKNIK.md ile birlikte güncelleyin.</summary>
    public static class Judge
    {
        public const int HealthGood = 90, HealthCaution = 70;
        public const double WearGood = 20, WearCaution = 40;
        public const int PendingBad = 10, ReallocatedBad = 100;

        static int Rank(Status s)
        {
            switch (s)
            {
                case Status.Bad: return 4;
                case Status.Caution: return 3;
                case Status.NoData: return 2;
                case Status.Waiting: return 1;
                default: return 0;
            }
        }

        public static Status Worst(IEnumerable<Status> all) =>
            all.DefaultIfEmpty(Status.NoData).OrderByDescending(Rank).First();

        // ------------------------------------------------------------------ disk

        public static Verdict Disk(DiskInfo d)
        {
            if (d.External) return new Verdict(Status.NotApplicable, "Harici disk, değerlendirmeye alınmadı");
            var v = new Verdict { Status = Status.Good };
            void Hit(Status s, string why) { if (Rank(s) > Rank(v.Status)) v.Status = s; v.Reasons.Add(why); }

            if (d.CriticalWarning > 0) Hit(Status.Bad, "Disk kritik uyarı veriyor: " + CriticalText(d.CriticalWarning.Value));
            if (d.HealthPercent.HasValue)
            {
                if (d.HealthPercent < HealthCaution) Hit(Status.Bad, "Kalan ömür " + Fmt.Percent(d.HealthPercent.Value) + ", %70'in altında");
                else if (d.HealthPercent < HealthGood) Hit(Status.Caution, "Kalan ömür " + Fmt.Percent(d.HealthPercent.Value) + ", %90'ın altında");
            }
            if (d.FailingAttributes.Count > 0)
                Hit(Status.Bad, "SMART arıza sınırı aşılmış (öznitelik " + string.Join(", ", d.FailingAttributes) + ")");
            if (d.Reallocated > 0)
                Hit(d.Reallocated > ReallocatedBad ? Status.Bad : Status.Caution, Fmt.Num(d.Reallocated.Value) + " yeniden atanmış sektör");
            if (d.Pending > 0)
                Hit(d.Pending > PendingBad ? Status.Bad : Status.Caution, Fmt.Num(d.Pending.Value) + " bekleyen (okunamayan) sektör");
            if (d.Uncorrectable > 0) Hit(Status.Caution, Fmt.Num(d.Uncorrectable.Value) + " düzeltilemeyen sektör");
            if (d.MediaErrors > 0) Hit(Status.Caution, Fmt.Num(d.MediaErrors.Value) + " veri bütünlüğü hatası");
            if (d.SparePercent.HasValue && d.SpareThreshold > 0 && d.SparePercent < d.SpareThreshold)
                Hit(Status.Bad, "Yedek blok " + Fmt.Percent(d.SparePercent.Value) + ", üretici sınırının altında");
            if (d.WindowsHealth == 2) Hit(Status.Bad, "Windows bu diski sağlıksız bildiriyor");
            else if (d.WindowsHealth == 1) Hit(Status.Caution, "Windows bu disk için uyarı bildiriyor");

            if (v.Reasons.Count == 0)
            {
                if (d.HealthPercent.HasValue) v.Summary = "Sağlıklı, kalan ömür " + Fmt.Percent(d.HealthPercent.Value);
                else if (d.SmartTableRead && d.Kind == DiskKind.Hdd) v.Summary = "Hata sayaçları temiz";
                else if (d.SmartTableRead)
                {
                    v.Status = Status.Caution;
                    v.Summary = "Ömür yüzdesi bildirilmiyor";
                    bool counters = d.Reallocated.HasValue || d.Pending.HasValue || d.Uncorrectable.HasValue;
                    v.Reasons.Add(counters
                        ? "Hata sayaçları temiz ama disk ömür yüzdesini bildirmiyor; çalışma süresine ve yazılan veriye bakın"
                        : "Bu disk ömür yüzdesini ve sektör sayaçlarını bildirmiyor; çalışma süresine bakın, üreticinin kendi aracıyla doğrulayın");
                }
                else { v.Status = Status.NoData; v.Summary = "Sağlık verisi okunamadı"; }
            }
            else v.Summary = v.Reasons[0];
            return v;
        }

        static string CriticalText(int w)
        {
            var l = new List<string>();
            if ((w & 1) != 0) l.Add("yedek blok azaldı");
            if ((w & 2) != 0) l.Add("sıcaklık sınır dışı");
            if ((w & 4) != 0) l.Add("güvenilirlik düştü");
            if ((w & 8) != 0) l.Add("salt okunur moda geçti");
            if ((w & 16) != 0) l.Add("yedekleme belleği arızalı");
            if (l.Count == 0) l.Add("kod 0x" + w.ToString("X2"));
            return string.Join(", ", l);
        }

        public static Verdict Disks(IList<DiskInfo> disks)
        {
            var inner = disks.Where(d => !d.External).ToList();
            if (inner.Count == 0) return new Verdict(Status.NoData, "Dahili disk bulunamadı");
            var each = inner.Select(d => new { d, v = Disk(d) }).ToList();
            var r = new Verdict { Status = Worst(each.Select(x => x.v.Status)) };
            foreach (var x in each.Where(x => x.v.Status != Status.Good))
                foreach (var why in x.v.Reasons.DefaultIfEmpty(x.v.Summary))
                    r.Reasons.Add(inner.Count > 1 ? (x.d.Model ?? "Disk " + x.d.Number) + ": " + why : why);
            if (r.Status == Status.Good)
                r.Summary = inner.Count == 1 ? each[0].v.Summary : inner.Count + " diskin hepsi sağlıklı";
            else
            {
                var n = each.Count(x => x.v.Status == r.Status);
                var worst = each.First(x => x.v.Status == r.Status).v.Summary;
                r.Summary = n == 1 ? worst : n + " diskte: " + (r.Status == Status.NoData ? "sağlık verisi okunamadı" : "sorun işareti var");
            }
            return r;
        }

        // --------------------------------------------------------------- donanım

        public static Verdict Hardware(HardwareInfo hw, IList<MatchRow> rows)
        {
            if (hw.Cpu == null && hw.RamBytes == null && hw.Gpus.Count == 0)
                return new Verdict(Status.NoData, "Donanım bilgisi okunamadı");
            var v = new Verdict { Status = Status.Good };
            var bad = rows.Where(r => r.State == MatchState.Mismatch).ToList();
            foreach (var r in bad)
                v.Reasons.Add(r.Label + ": ilanda “" + r.Claimed + "”, gerçekte " + r.Actual);
            if (bad.Count > 0) { v.Status = Status.Bad; v.Summary = bad.Count + " özellik ilana uymuyor"; }
            var unsure = rows.Where(r => r.State == MatchState.Caution).ToList();
            foreach (var r in unsure) v.Reasons.Add(r.Label + ": " + r.Note);
            if (unsure.Count > 0 && v.Status == Status.Good) { v.Status = Status.Caution; v.Summary = unsure.Count + " özellik ilanda eksik yazılmış"; }
            if (hw.Activated == false)
            {
                v.Reasons.Add("Windows etkinleştirilmemiş");
                if (v.Status == Status.Good) { v.Status = Status.Caution; v.Summary = "Windows etkinleştirilmemiş"; }
            }
            if (v.Status != Status.Good) return v;

            if (rows.All(r => r.State == MatchState.Empty))
                return new Verdict(Status.Waiting, "İlandaki değerleri yazın");
            var unknown = rows.Count(r => r.State == MatchState.Unknown);
            if (unknown > 0) return new Verdict(Status.Caution, unknown + " özellik karşılaştırılamadı",
                rows.Where(r => r.State == MatchState.Unknown).Select(r => r.Label + ": " + r.Note).ToArray());
            var n = rows.Count(r => r.State == MatchState.Match);
            v.Summary = n == rows.Count ? "Dört özellik de ilana uyuyor" : "Yazılan " + n + " özellik ilana uyuyor";
            return v;
        }

        // ------------------------------------------------------------------- pil

        public static Verdict Battery(BatteryState s)
        {
            if (s.Present == false)
                return s.IsLaptop
                    ? new Verdict(Status.Caution, "Dizüstünde pil algılanmadı", "Bilgisayar dizüstü görünüyor ama pil algılanmadı; pil sökülmüş ya da ölmüş olabilir")
                    : new Verdict(Status.NotApplicable, "Bu bilgisayarda pil yok");
            var wears = s.Items.Select(b => new { b, w = BatteryMath.WearPercent(b.DesignMwh, b.FullMwh) }).Where(x => x.w.HasValue).ToList();
            if (wears.Count == 0) return new Verdict(Status.NoData, "Pil kapasitesi okunamadı");

            var max = wears.OrderByDescending(x => x.w.Value).First();
            var w = max.w.Value;
            var v = new Verdict { Summary = "Kapasite kaybı " + Fmt.Percent(w) };
            if (w > WearCaution) { v.Status = Status.Bad; v.Reasons.Add("Pil ilk kapasitesinin " + Fmt.Percent(w) + " kadarını kaybetmiş; değişim masrafını pazarlığa katın"); }
            else if (w >= WearGood) { v.Status = Status.Caution; v.Reasons.Add("Pil ilk kapasitesinin " + Fmt.Percent(w) + " kadarını kaybetmiş"); }
            else v.Status = Status.Good;

            // Bazı piller tasarım değerini tam şarj değerine eşitler; kayıp hep %0 görünür.
            if (max.b.DesignMwh == max.b.FullMwh && max.b.Cycles > 100)
            {
                v.Status = Status.Caution;
                v.Summary = "Yıpranma verisi güvenilir değil";
                v.Reasons.Add(Fmt.Num(max.b.Cycles.Value) + " döngüye rağmen kayıp %0 görünüyor; pil gerçek kapasitesini bildirmiyor olabilir");
            }
            return v;
        }

        public static Verdict Pixels(bool? sawDead, bool tested)
        {
            if (sawDead == true) return new Verdict(Status.Bad, "Ölü ya da takılı piksel var", "Ekranda ölü/takılı piksel görüldü");
            if (sawDead == false) return new Verdict(Status.Good, "Ölü piksel görülmedi");
            return new Verdict(Status.Waiting, tested ? "Sonucu işaretleyin" : "Test başlatılmadı");
        }

        // ------------------------------------------------------------ genel karar

        public static string Headline(IEnumerable<Verdict> sections)
        {
            var l = sections.ToList();
            int bad = l.Count(v => v.Status == Status.Bad), warn = l.Count(v => v.Status == Status.Caution),
                wait = l.Count(v => v.Status == Status.Waiting), none = l.Count(v => v.Status == Status.NoData);
            if (bad > 0) return bad == 1 ? "Bir bölümde sorun var" : bad + " bölümde sorun var";
            if (warn > 0) return warn == 1 ? "Bir bölüme dikkat edin" : warn + " bölüme dikkat edin";
            if (wait > 0) return wait + " kontrol bekliyor";
            if (none > 0) return "Bazı veriler okunamadı";
            return "Sorun bulunmadı";
        }
    }
}
