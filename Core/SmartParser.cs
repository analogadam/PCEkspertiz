using System;
using System.Collections.Generic;
using System.Linq;

namespace PCEkspertiz.Core
{
    public sealed class SmartAttribute
    {
        public int Id;
        public int Flags;
        public int Current;
        public int Worst;
        public long Raw;       // 48 bit
        public int Threshold;  // 0 = bilinmiyor/tanımsız
        public long Raw32 => Raw & 0xFFFFFFFFL;
    }

    /// <summary>ATA SMART READ DATA (D0h) ve READ THRESHOLDS (D1h) sektörleri.</summary>
    public static class SmartParser
    {
        public const string SourceName = "SATA SMART";

        public static List<SmartAttribute> Parse(byte[] data, byte[] thresholds)
        {
            var list = new List<SmartAttribute>();
            if (data == null || data.Length < 362) return list;
            for (int i = 0; i < 30; i++)
            {
                int o = 2 + i * 12;
                if (data[o] == 0) continue;
                long raw = 0;
                for (int b = 5; b >= 0; b--) raw = (raw << 8) | data[o + 5 + b];
                list.Add(new SmartAttribute
                {
                    Id = data[o],
                    Flags = data[o + 1] | (data[o + 2] << 8),
                    Current = data[o + 3],
                    Worst = data[o + 4],
                    Raw = raw
                });
            }
            if (thresholds != null && thresholds.Length >= 362)
                for (int i = 0; i < 30; i++)
                {
                    int o = 2 + i * 12;
                    var a = list.FirstOrDefault(x => x.Id == thresholds[o] && x.Id != 0);
                    if (a != null) a.Threshold = thresholds[o + 1];
                }
            return list;
        }

        public static bool Apply(List<SmartAttribute> attrs, DiskInfo d)
        {
            if (attrs == null || attrs.Count == 0) return false;
            SmartAttribute A(int id) => attrs.FirstOrDefault(x => x.Id == id);
            var model = (d.Model ?? "").ToUpperInvariant();

            d.SmartTableRead = true;
            d.Reallocated = A(5)?.Raw32;
            d.Pending = A(197)?.Raw32;
            d.Uncorrectable = A(198)?.Raw32;
            d.PowerCycles = A(12)?.Raw32;

            var hours = A(9)?.Raw32;
            // 34 yıldan uzun süre: üretici başka birim (dakika/saniye) kullanıyor; tahmin yürütme.
            if (hours.HasValue && hours.Value <= 300000) d.PowerOnHours = hours;

            foreach (var id in new[] { 194, 190 })
            {
                var a = A(id);
                if (a == null) continue;
                int t = (int)(a.Raw & 0xFF);
                if (t > 0 && t < 110) { d.TemperatureC = t; break; }
            }

            if (d.Kind != DiskKind.Hdd) d.HealthPercent = Life(A, model);
            ApplyWritten(A, model, d);

            d.FailingAttributes = attrs
                .Where(a => (a.Flags & 1) != 0 && a.Threshold > 0 && a.Threshold < 254 && a.Current > 0 && a.Current <= a.Threshold)
                .Select(a => a.Id).ToList();
            d.Sources.Add(SourceName);
            return true;
        }

        /// <summary>Ömür özniteliği üreticiye göre değişir; normalize değer 100 = yeni.</summary>
        static int? Life(Func<int, SmartAttribute> A, string model)
        {
            // Samsung'da 202 başka anlam taşır, aşınma 177'dedir.
            var order = model.Contains("SAMSUNG") ? new[] { 177, 231, 233 } : new[] { 231, 202, 233, 177 };
            foreach (var id in order)
            {
                var a = A(id);
                if (a != null && a.Current >= 1 && a.Current <= 100) return a.Current;
            }
            return null;
        }

        static void ApplyWritten(Func<int, SmartAttribute> A, string model, DiskInfo d)
        {
            var a = A(241);
            if (a == null && (model.StartsWith("CT") || model.Contains("CRUCIAL") || model.Contains("MICRON"))) a = A(246);
            if (a == null || a.Raw == 0) return;
            // Toshiba/KIOXIA SATA SSD: 241'in birimi doğrulanmadı (GiB sayınca yazma ömrünü aşan rakam çıkıyor).
            if (d.Kind != DiskKind.Hdd && (model.Contains("KIOXIA") || model.Contains("TOSHIBA"))) { d.WrittenUnitUnknown = true; return; }
            double raw = a.Raw;
            // 241'in birimi standart değil: çoğunda LBA (512 B), Intel'de 32 MiB, birçok SSD'de GB.
            if (d.Kind == DiskKind.Hdd || model.Contains("SAMSUNG") || a.Id == 246 || raw > 5e6) d.WrittenBytes = raw * 512;
            else if (model.Contains("INTEL")) d.WrittenBytes = raw * 33554432;
            else d.WrittenBytes = raw * 1073741824;
            d.WrittenApprox = true;
        }
    }
}
