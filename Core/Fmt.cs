using System;
using System.Globalization;

namespace PCEkspertiz.Core
{
    /// <summary>Hedef bilgisayarın dilinden bağımsız Türkçe biçimlendirme.</summary>
    public static class Fmt
    {
        public static readonly CultureInfo Tr = MakeCulture();
        public const string Unread = "okunamadı";
        /// <summary>SMART tablosu okundu ama disk bu değeri hiç vermiyor.</summary>
        public const string NotReported = "disk bildirmiyor";
        public const string UnitUnknown = "birimi belirsiz";

        /// <summary>Diskin eksik alanı: tablo okunduysa eksik olan diskin kendisidir, okuma değil.</summary>
        public static string Missing(DiskInfo d) => d != null && d.SmartTableRead ? NotReported : Unread;
        public static string NumOr(long? v, DiskInfo d) => v.HasValue ? Num(v.Value) : Missing(d);
        public static string Written(DiskInfo d) => d.WrittenBytes.HasValue ? Written(d.WrittenBytes) : d.WrittenUnitUnknown ? UnitUnknown : Missing(d);

        static CultureInfo MakeCulture()
        {
            var c = (CultureInfo)CultureInfo.GetCultureInfo("tr-TR").Clone();
            c.NumberFormat.NumberGroupSeparator = ".";
            c.NumberFormat.NumberDecimalSeparator = ",";
            return c;
        }

        public static string Num(long v) => v.ToString("#,0", Tr);
        public static string NumOr(long? v) => v.HasValue ? Num(v.Value) : Unread;

        /// <summary>Üretici birimi (1 GB = 10⁹ bayt).</summary>
        public static string Capacity(long? bytes)
        {
            if (!bytes.HasValue) return Unread;
            var gb = bytes.Value / 1e9;
            return gb >= 995 ? (gb / 1000).ToString("0.##", Tr) + " TB" : gb.ToString("0", Tr) + " GB";
        }

        public static string Written(double? bytes)
        {
            if (!bytes.HasValue) return Unread;
            var gb = bytes.Value / 1e9;
            return gb >= 1000 ? (gb / 1000).ToString("#,0.0", Tr) + " TB" : gb.ToString("0", Tr) + " GB";
        }

        public static string Gib(long? bytes)
        {
            if (!bytes.HasValue) return Unread;
            var g = bytes.Value / 1073741824.0;
            return g >= 1 ? g.ToString("0.#", Tr) + " GB" : (bytes.Value / 1048576.0).ToString("0", Tr) + " MB";
        }

        /// <summary>12.345 saat → "514 gün, yaklaşık 1,4 yıl" (aralıksız çalışma karşılığı).</summary>
        public static string HoursAsDays(long hours)
        {
            var days = hours / 24.0;
            if (days < 1) return "1 günden az";
            var s = Num((long)Math.Round(days)) + " gün";
            if (days >= 60) s += ", yaklaşık " + (days / 365.25).ToString("0.0", Tr) + " yıl";
            return s;
        }

        public static string Percent(double v) => "%" + v.ToString("0", Tr);

        public static string KindName(DiskKind k)
        {
            switch (k)
            {
                case DiskKind.Nvme: return "NVMe SSD";
                case DiskKind.Ssd: return "SSD";
                case DiskKind.Hdd: return "HDD";
                case DiskKind.Emmc: return "eMMC";
                default: return "Tür " + Unread;
            }
        }

        public static string StatusName(Status s)
        {
            switch (s)
            {
                case Status.Good: return "İyi";
                case Status.Caution: return "Dikkat";
                case Status.Bad: return "Sorunlu";
                case Status.NoData: return "Veri yok";
                case Status.NotApplicable: return "Yok";
                default: return "Bekliyor";
            }
        }
    }
}
