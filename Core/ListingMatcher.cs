using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PCEkspertiz.Core
{
    /// <summary>İlanda yazanı gerçek donanımla esnek karşılaştırır.</summary>
    public static class ListingMatcher
    {
        public static List<MatchRow> Compare(Listing l, HardwareInfo hw, IEnumerable<DiskInfo> disks)
        {
            var inner = disks.Where(d => !d.External).ToList();
            var gpus = hw.Gpus.Where(g => !string.IsNullOrWhiteSpace(g.Name)).ToList();
            return new List<MatchRow>
            {
                Text("İşlemci", l.Cpu, hw.Cpu, hw.Cpu == null ? new List<GpuInfo>() : new List<GpuInfo> { new GpuInfo { Name = hw.Cpu } }),
                Text("Ekran kartı", l.Gpu, gpus.Count == 0 ? null : string.Join(" + ", gpus.Select(g => CleanName(g.Name))), gpus),
                Ram(l.Ram, hw.RamBytes),
                Disk(l.Disk, inner)
            };
        }

        /// <summary>"Intel(R) Core(TM) i7-7700HQ CPU @ 2.80GHz" → "Intel Core i7-7700HQ".</summary>
        public static string CleanName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return s;
            s = Regex.Replace(s, @"\((R|TM|C)\)|[®™]", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            s = Regex.Replace(s, @"\s*@.*$", "");
            s = Regex.Replace(s, @"\bCPU\b|\b\d+-Core Processor\b|\bProcessor\b", " ");
            return Regex.Replace(s, @"\s+", " ").Trim();
        }

        static MatchRow Text(string label, string claimed, string actualText, List<GpuInfo> candidates)
        {
            bool cpu = label == "İşlemci";
            var row = new MatchRow { Label = label, Claimed = (claimed ?? "").Trim(), Actual = cpu ? CleanName(actualText) : actualText };
            if (row.Claimed.Length == 0) { row.State = MatchState.Empty; return row; }
            if (candidates.Count == 0) { row.State = MatchState.Unknown; row.Note = "Gerçek değer okunamadı"; return row; }

            // Birden çok kart varsa en iyi sonuç geçerli. Modeli okunamayan kart, ilan üreticiyi belli etmiyorsa ✗'i örtmez.
            bool vendorKnown = Parse(row.Claimed).Vendor != null;
            int Rank(MatchState s) => s == MatchState.Match ? 3 : s == MatchState.Caution ? 2 : s == MatchState.Unknown ? (vendorKnown ? 1 : -1) : 0;
            bool first = true;
            foreach (var c in candidates)
            {
                var st = CompareName(row.Claimed, c.Name, c.VramBytes, cpu, out var note);
                bool better = first || Rank(st) > Rank(row.State)
                    || (st == MatchState.Mismatch && row.State == st && row.Note.EndsWith("bulunamadı", StringComparison.Ordinal));
                if (better) { row.State = st; row.Note = note; }
                first = false;
            }
            return row;
        }

        // ---------------------------------------------------------------- ad ayrıştırma

        /// <summary>Model numarası: "A370M" → A + 370 + M; "1070 Ti" → 1070 + TI.</summary>
        sealed class ModelNo
        {
            public string Prefix = "", Digits, Suffix = "", Display;
        }

        sealed class ParsedName
        {
            public readonly HashSet<string> Families = new HashSet<string>(); // GTX, RYZEN, I …
            public readonly HashSet<string> Tiers = new HashSet<string>();    // "I 7", "R 5", "VEGA 8" …
            public readonly List<ModelNo> Numbers = new List<ModelNo>();
            public bool MaxQ;
            public string Vendor;
            public int? Generation;
            public double? MemoryGb;
        }

        // Aynı gruptaki farklı seriler çelişir (GTX ↔ RTX, i7 ↔ Celeron).
        static readonly string[][] Groups =
        {
            new[] { "GTX", "RTX", "GT", "MX", "RX", "HD", "UHD", "IRIS", "ARC" },
            new[] { "I", "RYZEN", "ULTRA", "CELERON", "PENTIUM", "ATHLON", "XEON", "ATOM", "FX", "SNAPDRAGON" }
        };
        static readonly HashSet<string> FamilyWords = new HashSet<string>(Groups.SelectMany(g => g).Where(w => w != "I")
            .Concat(new[] { "QUADRO", "VEGA", "XE", "TITAN", "THREADRIPPER" }));

        static readonly Dictionary<string, string> Vendors = new Dictionary<string, string>
        {
            { "NVIDIA", "NVIDIA" }, { "GEFORCE", "NVIDIA" }, { "GTX", "NVIDIA" }, { "RTX", "NVIDIA" }, { "GT", "NVIDIA" }, { "MX", "NVIDIA" }, { "QUADRO", "NVIDIA" }, { "TITAN", "NVIDIA" },
            { "AMD", "AMD" }, { "RADEON", "AMD" }, { "RX", "AMD" }, { "VEGA", "AMD" }, { "RYZEN", "AMD" }, { "ATHLON", "AMD" }, { "FX", "AMD" }, { "THREADRIPPER", "AMD" },
            { "INTEL", "INTEL" }, { "IRIS", "INTEL" }, { "UHD", "INTEL" }, { "ARC", "INTEL" }, { "CELERON", "INTEL" }, { "PENTIUM", "INTEL" }, { "XEON", "INTEL" }, { "ATOM", "INTEL" }
        };

        // Ayrı yazılsa da ("7700 HQ", "1070 Ti") numaranın parçası sayılan sonekler.
        static readonly HashSet<string> Suffixes = new HashSet<string>
        {
            "H", "HQ", "HK", "HS", "HX", "K", "KF", "KS", "U", "Y", "P", "F", "T", "X", "X3D", "G", "GE", "G1", "G4", "G7", "M", "MQ", "QM", "XM",
            "TI", "SUPER", "XT", "XTX", "GRE"
        };
        // Yalnız bitişikken sonek sayılanlar. Listede olmayan bitişik ekler ("1070li") yok sayılır.
        static readonly HashSet<string> GluedSuffixes = new HashSet<string>(Suffixes) { "E", "C", "L", "V", "S", "B", "EQ", "HE", "UE", "TISUPER" };

        static ParsedName Parse(string name)
        {
            var p = new ParsedName();
            var s = Upper(CleanName(name));

            var gen = Regex.Match(s, @"\b(\d{1,2})\s*(\.|TH|ST|ND|RD)?\s*(NESIL|GEN)\w*");
            if (gen.Success) { p.Generation = int.Parse(gen.Groups[1].Value); s = s.Remove(gen.Index, gen.Length).Insert(gen.Index, " "); }
            var mem = Regex.Match(s, @"\b(?:(\d{1,3})\s*GB|(\d{1,2})\s*G)\b");
            if (mem.Success)
            {
                p.MemoryGb = double.Parse(mem.Groups[1].Success ? mem.Groups[1].Value : mem.Groups[2].Value, CultureInfo.InvariantCulture);
                s = s.Remove(mem.Index, mem.Length).Insert(mem.Index, " ");
            }

            // Model olmayan sayılar: hız, önbellek, güç, çekirdek, yıl, çözünürlük.
            s = Regex.Replace(s, @"\b\d+([.,]\d+)?\s*(GHZ|MHZ|HZ|MB|WATT|W|NM|BIT)\b", " ");
            s = Regex.Replace(s, @"\b\d{1,2}\s*-?\s*(CEKIRDEK|CORE|THREAD|IZLEK|IS PARCACI)\w*", " ");
            s = Regex.Replace(s, @"\b20[12]\d\s*(MODEL|YIL)\w*|\b(1080|1440|2160)P\b", " ");
            s = Regex.Replace(s, @"(?<![A-Z0-9])\d{1,2}[.,]\d{1,2}(?!\d)", " ");
            var maxQ = Regex.Replace(s, @"\bMAX[\s-]*Q\b", " ");
            p.MaxQ = maxQ != s;
            s = maxQ;

            // Bitişik yazımları ayır: "GTX1070" → "GTX 1070", "I77700HQ" → "I7 7700HQ".
            s = Regex.Replace(s, @"\b(GEFORCE|RADEON|INTEL|NVIDIA|AMD|" + string.Join("|", FamilyWords) + @")(?=\d)", "$1 ");
            s = Regex.Replace(s, @"(?<![A-Z0-9])(I|RYZEN|R)[\s-]*([3579])(?=\d{4,5}(?!\d))", "$1$2 ");

            foreach (Match m in Regex.Matches(s, "[A-Z]+"))
            {
                if (FamilyWords.Contains(m.Value)) p.Families.Add(m.Value);
                if (p.Vendor == null && Vendors.TryGetValue(m.Value, out var v)) p.Vendor = v;
            }

            void Tier(string pattern, string key, string family)
            {
                foreach (Match m in Regex.Matches(s, pattern))
                {
                    p.Tiers.Add((key ?? m.Groups[1].Value) + " " + m.Groups[m.Groups.Count - 1].Value);
                    if (family != null) p.Families.Add(family);
                }
            }
            Tier(@"(?<![A-Z0-9])I[\s-]*([3579])(?!\d)", "I", "I");
            Tier(@"\bRYZEN[\s-]*(?:(?:PRO|AI)[\s-]*)*([3579])(?!\d)", "R", "RYZEN");
            Tier(@"(?<![A-Z0-9])R-?([3579])(?!\d)", "R", "RYZEN"); // "R5 5600H"
            Tier(@"\bULTRA[\s-]*([3579])(?!\d)", "U", null);
            Tier(@"\bCORE\s+([3579])(?!\d)", "C", null);
            Tier(@"\bVEGA[\s-]*(\d{1,2})(?!\d)", "VEGA", null);
            Tier(@"(?<![A-Z0-9])([AEMNVX])-?(\d{1,2})(?![A-Z0-9])", null, null); // A8-7410, E3-1505M v5, N95
            if (p.Vendor == null && p.Families.Contains("I")) p.Vendor = "INTEL";
            if (p.Vendor == null && p.Families.Contains("RYZEN")) p.Vendor = "AMD";

            foreach (Match m in Regex.Matches(s, @"(?<![A-Z0-9])(?:([A-Z]{1,3})|([A-Z]|HX)[\s-]+)?(\dY\d{2}|\d{3,5})(?!\d)([A-Z][A-Z0-9]*)?"))
            {
                var n = new ModelNo { Prefix = m.Groups[1].Value + m.Groups[2].Value, Digits = m.Groups[3].Value, Suffix = m.Groups[4].Value };
                if (n.Prefix == "I") n.Prefix = "";
                n.Display = n.Prefix + n.Digits + (n.Suffix == "TI" ? " Ti" : n.Suffix);
                int at = m.Index + m.Length;
                while (true)
                {
                    var x = Regex.Match(s.Substring(at), @"^[\s-]+([A-Z][A-Z0-9]*)");
                    if (!x.Success || !Suffixes.Contains(x.Groups[1].Value)) break;
                    n.Suffix += x.Groups[1].Value;
                    n.Display += " " + (x.Groups[1].Value == "TI" ? "Ti" : x.Groups[1].Value);
                    at += x.Length;
                }
                p.Numbers.Add(n);
            }
            return p;
        }

        /// <summary>
        /// Yalnız anlamlı belirteçler (seri, model numarası, sonek, nesil, VRAM) çelişince Mismatch döner.
        /// Tanınmayan kelimeler sonucu etkilemez; hiçbir anlamlı belirteç doğrulanamazsa Unknown.
        /// </summary>
        public static MatchState CompareName(string claimed, string actual, long? vram, bool cpu, out string note)
        {
            note = null;
            var c = Parse(claimed);
            var a = Parse(actual);
            bool matched = false, numberUnverified = false;
            string caution = null;
            var other = cpu ? "aynı işlemci olmayabilir" : "aynı kart olmayabilir";

            if (c.Numbers.Count > 0)
            {
                var pairs = (from x in c.Numbers from y in a.Numbers where x.Digits == y.Digits select new { x, y, s = CompareNumber(x, y) }).ToList();
                if (pairs.Count > 0)
                {
                    var best = pairs.FirstOrDefault(z => z.s == MatchState.Match) ?? pairs.FirstOrDefault(z => z.s == MatchState.Caution) ?? pairs[0];
                    if (best.s == MatchState.Mismatch) { note = "Gerçek model " + best.y.Display; return MatchState.Mismatch; }
                    if (best.s == MatchState.Caution)
                        caution = (best.x.Prefix == best.y.Prefix ? "İlanda sonek yok" : "İlanda model tam yazılmamış") + "; gerçek model " + best.y.Display + ", " + other;
                    else if (a.MaxQ && !c.MaxQ) caution = "İlanda Max-Q yazmıyor; gerçek model " + best.y.Display + " Max-Q, " + other;
                    else if (c.MaxQ && !a.MaxQ) caution = "Max-Q olduğu sürücü adından doğrulanamadı";
                    matched = true;
                }
                else if (a.Numbers.Count > 0) { note = "“" + c.Numbers[0].Display + "” bulunamadı"; return MatchState.Mismatch; }
                else numberUnverified = true;
            }

            foreach (var g in Groups)
            {
                var want = c.Families.Where(g.Contains).ToList();
                if (want.Count > 0 && a.Families.Any(g.Contains) && !want.Any(a.Families.Contains))
                {
                    note = "“" + (want[0] == "I" ? c.Tiers.First(t => t[0] == 'I').Replace("I ", "i") : want[0]) + "” bulunamadı";
                    return MatchState.Mismatch;
                }
            }
            foreach (var g in c.Tiers.GroupBy(t => t.Split(' ')[0]))
            {
                var have = a.Tiers.Where(t => t.Split(' ')[0] == g.Key).ToList();
                if (have.Count == 0 || g.Any(have.Contains)) continue;
                note = "“" + TierName(g.First()) + "” değil, gerçekte " + TierName(have[0]);
                return MatchState.Mismatch;
            }
            matched |= c.Families.Overlaps(a.Families) || c.Tiers.Overlaps(a.Tiers);

            if (c.Generation.HasValue)
            {
                var real = IntelGeneration(actual);
                if (real.HasValue && real != c.Generation) { note = "Gerçekte " + real + ". nesil"; return MatchState.Mismatch; }
                matched |= real.HasValue;
            }

            if (!matched)
            {
                bool vendorDiffers = c.Vendor != null && a.Vendor != null && c.Vendor != a.Vendor;
                if (c.Numbers.Count > 0 || c.Families.Count > 0 || c.Tiers.Count > 0)
                {
                    bool descriptive = a.Numbers.Count > 0 || a.Tiers.Count > 0 || a.Families.Any(f => Groups.Any(g => g.Contains(f)));
                    if (descriptive || vendorDiffers) { note = "“" + (claimed ?? "").Trim() + "” bulunamadı"; return MatchState.Mismatch; }
                    note = "Bilgisayar model adını bildirmiyor";
                    return MatchState.Unknown;
                }
                if (vendorDiffers) { note = "“" + (claimed ?? "").Trim() + "” bulunamadı"; return MatchState.Mismatch; }
                matched = c.Vendor != null && a.Vendor != null;
            }

            // Paylaşımlı bellekli kartlarda VRAM anlamlı değil; yalnız 1 GB üstü bilinen değeri karşılaştır.
            if (c.MemoryGb.HasValue && vram.HasValue && vram.Value >= 1L << 30)
            {
                if (Math.Abs(vram.Value / 1073741824.0 - c.MemoryGb.Value) > Math.Max(0.5, c.MemoryGb.Value * 0.08))
                {
                    note = "Belleği " + Fmt.Gib(vram);
                    return MatchState.Mismatch;
                }
                matched = true;
            }

            if (!matched) { note = cpu ? "Model yazın (ör. i7-7700HQ)" : "Model yazın (ör. GTX 1070)"; return MatchState.Unknown; }
            if (numberUnverified && caution == null) caution = "Bilgisayar model numarasını bildirmiyor, “" + c.Numbers[0].Display + "” doğrulanamadı";
            note = caution;
            return caution == null ? MatchState.Match : MatchState.Caution;
        }

        static MatchState CompareNumber(ModelNo claimed, ModelNo actual)
        {
            var suffix = claimed.Suffix == actual.Suffix || Known(claimed.Suffix) ? claimed.Suffix : "";
            if (claimed.Prefix != "" && claimed.Prefix != actual.Prefix) return MatchState.Mismatch;
            if (suffix != "" && suffix != actual.Suffix) return MatchState.Mismatch;
            return suffix == actual.Suffix && claimed.Prefix == actual.Prefix ? MatchState.Match : MatchState.Caution;
        }

        // Birleşik sonekler ("TI" + "SUPER") parça parça tanınır.
        static bool Known(string suffix) => GluedSuffixes.Contains(suffix) || Suffixes.Any(x => suffix.EndsWith(x, StringComparison.Ordinal) && GluedSuffixes.Contains(suffix.Substring(0, suffix.Length - x.Length)));

        static string TierName(string tier)
        {
            var t = tier.Split(' ');
            return t[0] == "I" ? "i" + t[1] : t[0] == "R" ? "Ryzen " + t[1] : t[0] == "U" ? "Ultra " + t[1] : t[0] == "C" ? "Core " + t[1] : t[0] == "VEGA" ? "Vega " + t[1] : t[0] + t[1];
        }

        public static int? IntelGeneration(string cpu)
        {
            var m = Regex.Match(cpu ?? "", @"\bi[3579]-(\d{4,5})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!m.Success) return null;
            var d = m.Groups[1].Value;
            return int.Parse(d.Length == 5 || d[0] == '1' ? d.Substring(0, 2) : d.Substring(0, 1));
        }

        /// <summary>Büyük harf, Türkçe harfler ve aksanlar sadeleşmiş: "çekirdek" → "CEKIRDEK", "İ7" → "I7".</summary>
        static string Upper(string s)
        {
            var b = new StringBuilder();
            foreach (var ch in (s ?? "").Replace('ı', 'i').Replace('×', 'x').Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) b.Append(ch);
            return b.ToString().ToUpperInvariant();
        }

        // ---------------------------------------------------------------- kapasite

        const string Times = @"(?:(?<n>\d{1,2})\s*(?:X|\*|ADET|TANE)\s*)?";
        // "6 Gb/s", "6 Gbps" hızdır, boyut değil.
        static readonly Regex WithUnit = new Regex(@"(?<![\d.,])" + Times + @"(?<v>\d+(?:[.,]\d+)?)\s*(?<u>TB|GB|TERA|GIGA|[TG](?![A-Z0-9]))(?!\s*/\s*S|PS|IT)");
        static readonly Regex Bare = new Regex(@"(?<![A-Z\d.,])" + Times + @"(?<v>\d+)(?![A-Z\d""]|[.,]\d)");

        /// <summary>"16", "2x8 GB", "512 GB SSD + 1 TB HDD" → GB parçaları. Birimli sayı varsa yalnız onlar boyuttur;
        /// birimsiz tam sayı ancak "+" ile ayrılmış parçada tek başınaysa sayılır.</summary>
        public static List<double> ParseSizes(string text, bool isDisk)
        {
            var s = Upper(text);
            // "16GB (2x8)": parantez dökümdür, toplamı ikinci kez ekleme.
            var open = Regex.Replace(s, isDisk ? @"\((?![^)]*[TG]B)[^)]*\)" : @"\([^)]*\)", " ");
            if (WithUnit.IsMatch(open)) s = open;
            if (!isDisk) s = Regex.Replace(s, @"\b(\d+\s*GB)\s*X\s*(\d{1,2})\b", "$2X$1"); // "8 GB x 2"

            bool anyUnit = WithUnit.IsMatch(s);
            var res = new List<double>();
            foreach (var part in s.Split('+'))
            {
                var hits = WithUnit.Matches(part).Cast<Match>().ToList();
                if (hits.Count == 0)
                {
                    var plain = Regex.Replace(part, @"\b(LP)?DDR\s*\d?[A-Z]?\b|\bGEN\s*\d\b|\bM\.\s*2\b|\bSATA\s*\d?\b|\d+\s*(MHZ|RPM)|SSD|HDD|NVME|PCIE|RAM|DISK", " ");
                    if (anyUnit && Regex.IsMatch(plain, "[A-Z]")) continue; // "+ 1 boş yuva"
                    hits = Bare.Matches(plain).Cast<Match>().Where(m => isDisk || m.Groups["v"].Value.Length <= 3).ToList(); // RAM'de 3200 hızdır
                    if (hits.Count != 1) continue;
                }
                foreach (var m in hits)
                {
                    var raw = m.Groups["v"].Value; var unit = m.Groups["u"].Value;
                    if (unit.StartsWith("G") && Regex.IsMatch(raw, @"^\d\.\d{3}$")) raw = raw.Replace(".", ""); // 1.024 GB
                    if (!double.TryParse(raw.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v <= 0) continue;
                    if (unit.StartsWith("T") || (unit == "" && isDisk && v <= 8)) v *= 1000;
                    int times = m.Groups["n"].Success ? Math.Min(16, int.Parse(m.Groups["n"].Value)) : 1;
                    for (int i = 0; i < times; i++) res.Add(v);
                }
            }
            // "16GB 2x8GB": toplam ve dökümü birlikte yazılmış.
            if (!isDisk && res.Count >= 3 && Regex.IsMatch(s, @"\d\s*[X*]\s*\d") && res.Max() * 2 == res.Sum()) return new List<double> { res.Max() };
            return res;
        }

        static MatchRow Ram(string claimed, long? bytes)
        {
            var row = new MatchRow { Label = "RAM", Claimed = (claimed ?? "").Trim(), Actual = bytes.HasValue ? Fmt.Gib(bytes) : null };
            if (row.Claimed.Length == 0) { row.State = MatchState.Empty; return row; }
            if (!bytes.HasValue) { row.State = MatchState.Unknown; row.Note = "Gerçek değer okunamadı"; return row; }
            var parts = ParseSizes(row.Claimed, false);
            if (parts.Count == 0) { row.State = MatchState.Unknown; row.Note = "Sayı yazın (ör. 16)"; return row; }
            double want = parts.Sum(), have = bytes.Value / 1073741824.0;
            row.State = Math.Abs(have - want) <= Math.Max(0.5, want * 0.08) ? MatchState.Match : MatchState.Mismatch;
            if (row.State == MatchState.Mismatch) row.Note = have > want ? "İlandakinden fazla" : "İlandakinden az";
            return row;
        }

        static MatchRow Disk(string claimed, List<DiskInfo> disks)
        {
            var sizes = disks.Where(d => d.SizeBytes.HasValue).Select(d => d.SizeBytes.Value).ToList();
            var row = new MatchRow
            {
                Label = "Disk",
                Claimed = (claimed ?? "").Trim(),
                Actual = sizes.Count == 0 ? null : string.Join(" + ", disks.Where(d => d.SizeBytes.HasValue)
                    .Select(d => Fmt.Capacity(d.SizeBytes) + (d.Kind == DiskKind.Unknown ? "" : " " + Fmt.KindName(d.Kind))))
            };
            if (row.Claimed.Length == 0) { row.State = MatchState.Empty; return row; }
            if (sizes.Count == 0) { row.State = MatchState.Unknown; row.Note = "Gerçek değer okunamadı"; return row; }
            var parts = ParseSizes(row.Claimed, true);
            if (parts.Count == 0) { row.State = MatchState.Unknown; row.Note = "Sayı yazın (ör. 512)"; return row; }

            // Her ilan parçası ayrı bir diskle eşleşmeli; olmazsa toplamı dene.
            var left = sizes.ToList();
            bool all = true;
            foreach (var p in parts.OrderByDescending(x => x))
            {
                var hit = left.FindIndex(b => SizeClose(b, p));
                if (hit < 0) { all = false; break; }
                left.RemoveAt(hit);
            }
            if (all)
            {
                row.State = MatchState.Match;
                if (left.Count > 0) row.Note = "Fazladan " + left.Count + " disk daha var";
            }
            else if (SizeClose(sizes.Sum(), parts.Sum())) { row.State = MatchState.Match; row.Note = "Toplam kapasite uyuyor"; }
            else
            {
                row.State = MatchState.Mismatch;
                row.Note = sizes.Sum() / 1e9 > parts.Sum() ? "İlandakinden fazla" : "İlandakinden az";
            }
            return row;
        }

        /// <summary>512 GB ilan ≈ 512,1 / 500,1 GB disk ≈ Windows'ta görünen 476 GiB; tolerans %5.</summary>
        public static bool SizeClose(long bytes, double claimedGb)
        {
            double gb = bytes / 1e9, gib = bytes / 1073741824.0;
            return Math.Abs(gb - claimedGb) <= claimedGb * 0.05 || Math.Abs(gib - claimedGb) <= claimedGb * 0.02;
        }
    }
}
