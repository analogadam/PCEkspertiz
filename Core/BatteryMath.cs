using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace PCEkspertiz.Core
{
    public static class BatteryMath
    {
        /// <summary>50.000 → 25.000 mWh = 50. Tasarımın üstündeki (yeni) pil 0 sayılır.</summary>
        public static double? WearPercent(long? design, long? full)
        {
            if (!design.HasValue || !full.HasValue || design <= 0 || full < 0) return null;
            return Math.Max(0, (design.Value - full.Value) * 100.0 / design.Value);
        }

        /// <summary>WMI kimya alanı: 4 ASCII karakter, uint32 içinde ("LION").</summary>
        public static string ChemistryFromUInt(uint v) =>
            v == 0 ? null : ChemistryName(Encoding.ASCII.GetString(BitConverter.GetBytes(v)));

        public static string ChemistryName(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;
            var raw = new string(code.Where(c => c > 32 && c < 127).ToArray());
            var k = raw.ToUpperInvariant().Replace("-", "");
            if (k.Length == 0) return null;
            if (k.StartsWith("LIP")) return "Lityum polimer";
            if (k.StartsWith("LI")) return "Lityum iyon";
            if (k.StartsWith("NIMH")) return "Nikel metal hidrit";
            if (k.StartsWith("NICD")) return "Nikel kadmiyum";
            if (k.StartsWith("PB")) return "Kurşun asit";
            return raw;
        }

        /// <summary>powercfg /batteryreport /xml çıktısı.</summary>
        public static List<BatteryInfo> ParseReportXml(string xml)
        {
            var list = new List<BatteryInfo>();
            var root = XDocument.Parse(xml).Root;
            if (root == null) return list;
            foreach (var b in root.Descendants().Where(e => e.Name.LocalName == "Battery" && e.Parent?.Name.LocalName == "Batteries"))
            {
                string S(string n)
                {
                    var v = b.Elements().FirstOrDefault(e => e.Name.LocalName == n)?.Value.Trim();
                    return string.IsNullOrEmpty(v) ? null : v;
                }
                long? L(string n) =>
                    long.TryParse(S(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : (long?)null;
                list.Add(new BatteryInfo
                {
                    Name = S("Id"),
                    Maker = S("Manufacturer"),
                    Chemistry = ChemistryName(S("Chemistry")),
                    DesignMwh = L("DesignCapacity"),
                    FullMwh = L("FullChargeCapacity"),
                    Cycles = L("CycleCount")
                });
            }
            return list;
        }
    }
}
