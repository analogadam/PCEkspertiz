using System;
using System.Collections.Generic;
using System.Management;

namespace PCEkspertiz.Probe
{
    /// <summary>WMI sorgusu; hata verirse boş liste (alan "okunamadı" kalır, uygulama çökmez).</summary>
    static class Wmi
    {
        public const string Cimv2 = @"root\cimv2", RootWmi = @"root\wmi", Storage = @"root\Microsoft\Windows\Storage";

        public static List<ManagementObject> Query(string scope, string wql)
        {
            var list = new List<ManagementObject>();
            try
            {
                using (var s = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(wql),
                    new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(25), ReturnImmediately = true, Rewindable = false }))
                using (var r = s.Get())
                    foreach (ManagementObject o in r) list.Add(o);
            }
            catch (Exception) { /* sınıf yok, izin yok ya da zaman aşımı */ }
            return list;
        }

        static object Val(ManagementBaseObject o, string p)
        {
            try { return o[p]; } catch (Exception) { return null; }
        }

        public static string Str(ManagementBaseObject o, string p)
        {
            var s = Val(o, p)?.ToString().Trim('\0', ' ');
            return string.IsNullOrEmpty(s) ? null : s;
        }

        public static long? Long(ManagementBaseObject o, string p)
        {
            var v = Val(o, p);
            if (v == null) return null;
            try { return Convert.ToInt64(v); } catch (Exception) { return null; }
        }

        public static int? Int(ManagementBaseObject o, string p)
        {
            var v = Long(o, p);
            return v.HasValue && v >= int.MinValue && v <= int.MaxValue ? (int?)v.Value : null;
        }

        public static bool? Bool(ManagementBaseObject o, string p) => Val(o, p) as bool?;

        public static DateTime? Date(ManagementBaseObject o, string p)
        {
            var s = Str(o, p);
            if (s == null || s.Length < 8) return null;
            return DateTime.TryParseExact(s.Substring(0, 8), "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var d) ? d : (DateTime?)null;
        }
    }
}
