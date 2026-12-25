using System;

namespace PCEkspertiz.Core
{
    /// <summary>NVMe SMART / Health Information günlüğü (sayfa 0x02, 512 bayt).</summary>
    public static class NvmeHealthParser
    {
        public const string SourceName = "NVMe sağlık günlüğü";

        /// <returns>Günlük geçerli değilse false; disk değişmez.</returns>
        public static bool Apply(byte[] log, DiskInfo d)
        {
            if (log == null || log.Length < 192) return false;
            int kelvin = log[1] | (log[2] << 8);
            // Bazı denetleyici/sürücüler başarı döndürüp boş günlük verir.
            bool blank = true;
            for (int i = 0; i < 192; i++) if (log[i] != 0) { blank = false; break; }
            if (blank) return false;

            d.CriticalWarning = log[0];
            if (kelvin > 200 && kelvin < 420) d.TemperatureC = kelvin - 273;
            d.SparePercent = log[3];
            d.SpareThreshold = log[4];
            d.HealthPercent = Math.Max(0, 100 - log[5]); // 100'ün üstüne çıkabilir (255'e kadar)
            d.WrittenBytes = U128(log, 48) * 512000.0;   // birim: 1000 × 512 bayt
            d.WrittenApprox = false;
            d.PowerCycles = Clamp(U128(log, 112));
            d.PowerOnHours = Clamp(U128(log, 128));
            d.UnsafeShutdowns = Clamp(U128(log, 144));
            d.MediaErrors = Clamp(U128(log, 160));
            d.Sources.Add(SourceName);
            return true;
        }

        static double U128(byte[] b, int o) =>
            BitConverter.ToUInt64(b, o) + BitConverter.ToUInt64(b, o + 8) * 18446744073709551616.0;

        static long Clamp(double v) => v >= long.MaxValue ? long.MaxValue : (long)v;
    }
}
