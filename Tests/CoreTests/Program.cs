using System;
using System.Collections.Generic;
using System.Linq;
using PCEkspertiz.Core;
using PCEkspertiz.Probe;

static class Program
{
    static int _ok, _bad;

    static void Eq<T>(string name, T expected, T actual)
    {
        if (EqualityComparer<T>.Default.Equals(expected, actual)) { _ok++; return; }
        _bad++;
        Console.WriteLine("KALDI  " + name + ": beklenen [" + expected + "], gelen [" + actual + "]");
    }
    static void True(string name, bool v) => Eq(name, true, v);

    static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Nvme(); Smart(); Battery(); Matching(); Thresholds(); Keyboard(); Hook(); Report();
        Console.WriteLine("Geçen: " + _ok + "  Kalan: " + _bad);
        return _bad == 0 ? 0 : 1;
    }

    static void Put(byte[] b, int o, ulong v) => BitConverter.GetBytes(v).CopyTo(b, o);

    static void Nvme()
    {
        var log = new byte[512];
        int k = 41 + 273; log[1] = (byte)k; log[2] = (byte)(k >> 8);
        log[3] = 100; log[4] = 10; log[5] = 7;
        Put(log, 48, 24_000_000); Put(log, 112, 1834); Put(log, 128, 8760); Put(log, 144, 52);
        var d = new DiskInfo { Kind = DiskKind.Nvme };
        True("nvme geçerli", NvmeHealthParser.Apply(log, d));
        Eq("nvme sağlık", 93, d.HealthPercent.Value); Eq("nvme sıcaklık", 41, d.TemperatureC.Value);
        Eq("nvme saat", 8760L, d.PowerOnHours.Value); Eq("nvme açılma", 1834L, d.PowerCycles.Value);
        Eq("nvme yazılan", "12,3 TB", Fmt.Written(d.WrittenBytes)); Eq("nvme ani kapanma", 52L, d.UnsafeShutdowns.Value);
        Eq("nvme kritik", 0, d.CriticalWarning.Value); Eq("nvme medya", 0L, d.MediaErrors.Value);
        Eq("nvme karar", Status.Good, Judge.Disk(d).Status);

        log[0] = 4; NvmeHealthParser.Apply(log, d);
        Eq("kritik uyarı sorunlu", Status.Bad, Judge.Disk(d).Status);
        log[0] = 0; log[5] = 130; NvmeHealthParser.Apply(log, d);
        Eq("aşırı aşınma 0'a iner", 0, d.HealthPercent.Value);
        log[5] = 1; log[3] = 5; NvmeHealthParser.Apply(log, d);
        Eq("yedek blok sınır altı", Status.Bad, Judge.Disk(d).Status);
        True("boş günlük reddedilir", !NvmeHealthParser.Apply(new byte[512], new DiskInfo()));
        True("kısa günlük reddedilir", !NvmeHealthParser.Apply(new byte[100], new DiskInfo()));
        True("null günlük reddedilir", !NvmeHealthParser.Apply(null, new DiskInfo()));
    }

    static byte[] Table(params (int id, int flags, int cur, long raw)[] a)
    {
        var b = new byte[512];
        for (int i = 0; i < a.Length; i++)
        {
            int o = 2 + i * 12;
            b[o] = (byte)a[i].id; b[o + 1] = (byte)a[i].flags; b[o + 3] = (byte)a[i].cur; b[o + 4] = (byte)a[i].cur;
            for (int j = 0; j < 6; j++) b[o + 5 + j] = (byte)(a[i].raw >> (8 * j));
        }
        return b;
    }

    static DiskInfo Sata(string model, DiskKind kind, byte[] table, byte[] thr = null)
    {
        var d = new DiskInfo { Model = model, Kind = kind };
        SmartParser.Apply(SmartParser.Parse(table, thr), d);
        return d;
    }

    static void Smart()
    {
        // Sıcaklık ham değerinin üst baytlarında en düşük/en yüksek bilgisi bulunur.
        var hdd = Sata("ST1000LM035", DiskKind.Hdd, Table((5, 0x33, 100, 0), (9, 0x32, 80, 0x1A00004E20), (12, 0x32, 99, 1500), (194, 0x22, 36, 0x002D000F0024), (197, 0x12, 100, 0), (198, 0x10, 100, 0), (241, 0, 100, 40_000_000_000)));
        Eq("hdd saat (alt 32 bit)", 20000L, hdd.PowerOnHours.Value); Eq("hdd açılma", 1500L, hdd.PowerCycles.Value);
        Eq("hdd sıcaklık", 36, hdd.TemperatureC.Value); Eq("hdd yazılan", "20,5 TB", Fmt.Written(hdd.WrittenBytes));
        True("hdd sağlık yüzdesi uydurulmaz", hdd.HealthPercent == null);
        Eq("hdd temiz iyi", Status.Good, Judge.Disk(hdd).Status);

        Eq("bekleyen sektör dikkat", Status.Caution, Judge.Disk(Sata("X", DiskKind.Hdd, Table((5, 0x33, 100, 0), (197, 0x12, 100, 1)))).Status);
        Eq("yeniden atanmış dikkat", Status.Caution, Judge.Disk(Sata("X", DiskKind.Hdd, Table((5, 0x33, 100, 8), (197, 0x12, 100, 0)))).Status);
        Eq("çok bekleyen sorunlu", Status.Bad, Judge.Disk(Sata("X", DiskKind.Hdd, Table((197, 0x12, 100, 64)))).Status);

        var thr = new byte[512]; thr[2] = 5; thr[3] = 36;
        Eq("SMART sınırı aşıldı", Status.Bad, Judge.Disk(Sata("X", DiskKind.Hdd, Table((5, 0x33, 20, 0)), thr)).Status);

        var sam = Sata("Samsung SSD 860 EVO 500GB", DiskKind.Ssd, Table((177, 0x13, 96, 40), (202, 0x32, 50, 0), (241, 0x32, 99, 20_000_000_000)));
        Eq("samsung 177 öncelikli", 96, sam.HealthPercent.Value); Eq("samsung LBA", "10,2 TB", Fmt.Written(sam.WrittenBytes));
        Eq("crucial 202", 85, Sata("CT500MX500SSD1", DiskKind.Ssd, Table((202, 0x30, 85, 15))).HealthPercent.Value);
        Eq("intel 32MiB", "33,6 TB", Fmt.Written(Sata("INTEL SSDSC2BB", DiskKind.Ssd, Table((233, 0x32, 98, 0), (241, 0x32, 100, 1_000_000))).WrittenBytes));
        Eq("kingston 231 + GB", "5,4 TB", Fmt.Written(Sata("KINGSTON SA400S37", DiskKind.Ssd, Table((231, 0, 90, 90), (241, 0, 100, 5000))).WrittenBytes));
        // KIOXIA-EXCERIA SATA SSD (gerçek tablo): ömür ve sektör öznitelikleri yok, 241'in birimi belirsiz.
        var kio = Sata("KIOXIA-EXCERIA SATA SSD", DiskKind.Ssd, Table((9, 0x12, 100, 7405), (12, 0x12, 100, 2456), (167, 0x22, 100, 0), (168, 0x12, 100, 0), (169, 0x03, 100, 0), (173, 0x12, 194, 0), (192, 0x12, 100, 123), (194, 0x23, 72, 0x00250010001C), (241, 0x32, 100, 404128)));
        Eq("kioxia saat", 7405L, kio.PowerOnHours.Value); Eq("kioxia sıcaklık", 28, kio.TemperatureC.Value);
        True("kioxia ömür uydurulmaz", kio.HealthPercent == null); True("kioxia yazılan gösterilmez", kio.WrittenBytes == null && kio.WrittenUnitUnknown);
        Eq("kioxia yazılan metni", "birimi belirsiz", Fmt.Written(kio)); Eq("kioxia sektör metni", "disk bildirmiyor", Fmt.NumOr(kio.Reallocated, kio));
        Eq("kioxia dikkat", Status.Caution, Judge.Disk(kio).Status); True("kioxia 'temiz' denmez", !Judge.Disk(kio).Reasons[0].Contains("temiz"));
        True("kioxia rapor", ReportHtml.Build(new Snapshot { Disks = { kio } }).Contains("disk bildirmiyor"));
        Eq("tablo okunmadıysa okunamadı", "okunamadı", Fmt.NumOr(null, new DiskInfo())); Eq("toshiba hdd yazılan sürer", "20,5 TB", Fmt.Written(Sata("TOSHIBA MQ01ABD100", DiskKind.Hdd, Table((241, 0, 100, 40_000_000_000)))));
        Eq("ömürsüz SSD dikkat", Status.Caution, Judge.Disk(Sata("X", DiskKind.Ssd, Table((5, 0x33, 100, 0)))).Status);
        True("ömür 0 okunamadı", Sata("X", DiskKind.Ssd, Table((231, 0, 0, 0))).HealthPercent == null); True("ömür 101+ okunamadı", Sata("X", DiskKind.Ssd, Table((202, 0, 200, 0))).HealthPercent == null);
        Eq("ömür 1 geçerli", 1, Sata("X", DiskKind.Ssd, Table((231, 0, 1, 0))).HealthPercent.Value); Eq("ömür 100 geçerli", 100, Sata("X", DiskKind.Ssd, Table((231, 0, 100, 0))).HealthPercent.Value);
        True("saçma saat gösterilmez", Sata("X", DiskKind.Ssd, Table((9, 0x32, 100, 90_000_000))).PowerOnHours == null);
        Eq("kısa tablo", 0, SmartParser.Parse(new byte[10], null).Count);
    }

    static void Battery()
    {
        Eq("50000→25000", 50.0, BatteryMath.WearPercent(50000, 25000).Value);
        Eq("yeni pil 0", 0.0, BatteryMath.WearPercent(50000, 51000).Value);
        True("tasarım 0 → yok", BatteryMath.WearPercent(0, 100) == null);
        True("null → yok", BatteryMath.WearPercent(null, 100) == null);
        Eq("kimya LION", "Lityum iyon", BatteryMath.ChemistryFromUInt(0x4E4F494C));
        Eq("kimya LiP", "Lityum polimer", BatteryMath.ChemistryName("LiP"));

        const string xml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<BatteryReport xmlns=""http://schemas.microsoft.com/battery/2012""><Batteries><Battery><Id>DELL XYZ</Id><Manufacturer>SMP</Manufacturer>
<SerialNumber>12</SerialNumber><Chemistry>LION</Chemistry><LongTerm>1</LongTerm><RelativeCapacity>0</RelativeCapacity>
<DesignCapacity>56000</DesignCapacity><FullChargeCapacity>39200</FullChargeCapacity><CycleCount>412</CycleCount></Battery></Batteries></BatteryReport>";
        var l = BatteryMath.ParseReportXml(xml);
        Eq("xml adet", 1, l.Count); Eq("xml ad", "DELL XYZ", l[0].Name); Eq("xml döngü", 412L, l[0].Cycles.Value);
        Eq("xml kayıp", 30, (int)Math.Round(BatteryMath.WearPercent(l[0].DesignMwh, l[0].FullMwh).Value));
        Eq("pilsiz xml", 0, BatteryMath.ParseReportXml("<BatteryReport xmlns=\"http://schemas.microsoft.com/battery/2012\"><Batteries/></BatteryReport>").Count);
    }

    static MatchState N(string a, string b, long? vram = null) => ListingMatcher.CompareName(a, b, vram, true, out _);
    static bool M(string a, string b, long? vram = null) => N(a, b, vram) == MatchState.Match;
    /// <summary>Kesin çelişki; "dikkat" ya da "karşılaştırılamadı" yetmez.</summary>
    static bool X(string a, string b, long? vram = null) => N(a, b, vram) == MatchState.Mismatch;
    static bool D(string a, string b, long? vram = null) => N(a, b, vram) == MatchState.Caution;

    static void Matching()
    {
        const string cpu = "Intel(R) Core(TM) i7-7700HQ CPU @ 2.80GHz";
        True("i7-7700HQ", M("i7-7700HQ", cpu)); True("i7 7700hq", M("i7 7700hq", cpu)); True("İ7-7700HQ (Türkçe İ)", M("İ7-7700HQ", cpu));
        True("intel core i7 7700hq 2.8ghz", M("intel core i7 7700hq 2.8ghz", cpu)); True("7700HQ", M("7700HQ", cpu)); True("i7", M("i7", cpu));
        True("i7-7700 dikkat", D("i7-7700", cpu)); True("i7 7. nesil", M("i7 7. nesil işlemci", cpu));
        True("i5 ✗", X("i5-7700HQ", cpu)); True("8750H ✗", X("i7-8750H", cpu)); True("8. nesil ✗", X("i7 8. nesil", cpu)); True("7700K ✗", X("i7-7700K", cpu));
        True("770 ✗", X("i7 770", cpu));
        Eq("nesil 1135G7", 11, ListingMatcher.IntelGeneration("i5-1135G7").Value); Eq("nesil 12700", 12, ListingMatcher.IntelGeneration("i7-12700H").Value);
        True("ryzen", M("Ryzen 5 5600H", "AMD Ryzen 5 5600H with Radeon Graphics")); True("ryzen 7 ✗", X("Ryzen 7", "AMD Ryzen 5 5600H"));

        const string gpu = "NVIDIA GeForce GTX 1070"; long g8 = 8L << 30;
        True("GTX 1070", M("GTX 1070", gpu)); True("gtx1070 bitişik", M("gtx1070", gpu)); True("1070 8GB", M("GTX 1070 8 GB", gpu, g8));
        True("1060 ✗", X("GTX 1060", gpu)); True("Ti ✗", X("GTX 1070 Ti", gpu)); True("VRAM ✗", X("GTX 1070 6GB", gpu, g8));
        True("3060 laptop", M("RTX3060 6GB", "NVIDIA GeForce RTX 3060 Laptop GPU", 6L << 30));

        const string mx = "NVIDIA GeForce MX150", r3060 = "NVIDIA GeForce RTX 3060 Laptop GPU", ti = "NVIDIA GeForce GTX 1070 Ti";
        foreach (var x in new[] { "MX 150", "MX150", "mx-150", "Nvidia MX 150 2GB" }) True(x + " ✓", M(x, mx, 2L << 30));
        foreach (var x in new[] { "RTX3060", "RTX-3060", "RTX 3060", "GeForce RTX3060 laptop ekran kartı 6GB GDDR6 192 bit" }) True(x + " ✓", M(x, r3060, 6L << 30));
        foreach (var x in new[] { "i7-7700HQ 4 çekirdek", "i7-7700HQ 4 ÇEKİRDEK 8 izlek", "i7 7700 HQ", "i7-7700-HQ", "i77700HQ", "Intel Core i7-7700HQ işlemci 2.8 GHz 6 MB önbellek", "İ7 7700HQ güçlü İŞLEMCİ",
                                  "ı7-7700hq", "i7-7700HQ (7. nesil) 3,8GHz turbo", "Intel® Core™ i7-7700HQ @ 2.80GHz", "i7-7700HQ 2017 model", "7.nesil i7", "Intel" }) True(x + " ✓", M(x, cpu));
        True("i5 yalın ✗", X("i5", cpu)); True("7700U ✗", X("i7 7700 U", cpu)); True("ryzen ↔ intel ✗", X("Ryzen 7", cpu)); True("i7-7700HQ 8. nesil ✗", X("i7-7700HQ 8. nesil", cpu)); True("i5 4 çekirdek ✗", X("i5 4 çekirdek", cpu)); True("AMD ✗", X("AMD", cpu));
        Eq("yalnız açıklama karşılaştırılamaz", MatchState.Unknown, N("4 çekirdek işlemci", cpu));
        True("1070 ↔ 1070 Ti dikkat", D("GTX 1070", ti)); True("1070ti ✓", M("gtx1070ti", ti)); True("1070li ✓", M("GTX 1070li", gpu)); True("2060 ↔ SUPER dikkat", D("RTX 2060", "NVIDIA GeForce RTX 2060 SUPER"));
        True("1070 ↔ Max-Q dikkat", D("GTX 1070", "NVIDIA GeForce GTX 1070 with Max-Q Design")); True("4070 Ti ↔ Ti SUPER ✗", X("RTX 4070 Ti", "NVIDIA GeForce RTX 4070 Ti SUPER")); True("4070 Ti Super ✓", M("rtx 4070ti super", "NVIDIA GeForce RTX 4070 Ti SUPER"));
        True("RX 580 ↔ 5800 ✗", X("RX 580", "AMD Radeon RX 5800")); True("RX580 ✓", M("RX580", "Radeon RX 580 Series")); True("GTX 3060 ✗", X("GTX 3060", r3060));
        True("3050 4GB ↔ 6 GB ✗", X("RTX 3050 4GB", "NVIDIA GeForce RTX 3050 6GB Laptop GPU", 6L << 30)); True("3050 6GB ✓", M("3050 6GB", "NVIDIA GeForce RTX 3050 6GB Laptop GPU", 6L << 30));
        True("R5 5600H ✓", M("R5 5600H", "AMD Ryzen 5 5600H with Radeon Graphics")); True("5600HS ✗", X("Ryzen 5 5600HS", "AMD Ryzen 5 5600H with Radeon Graphics"));
        True("i5 1135 G7 ✓", M("i5 1135 G7", "11th Gen Intel(R) Core(TM) i5-1135G7 @ 2.40GHz")); True("12. nesil ✓", M("i7 12. nesil", "12th Gen Intel(R) Core(TM) i7-12700H"));
        True("A370M ✓", M("Arc A370M", "Intel(R) Arc(TM) A370M Graphics")); True("N95 ↔ N100 ✗", X("N95", "Intel(R) N100")); True("Ultra 7 155H ✓", M("Ultra 7 155H", "Intel(R) Core(TM) Ultra 7 155H"));
        Eq("adı eksik kart", MatchState.Unknown, N("Vega 8", "AMD Radeon(TM) Graphics")); True("adı eksik kart, başka üretici ✗", X("GTX 1650", "AMD Radeon(TM) Graphics")); True("UHD 620 ↔ UHD dikkat", D("UHD 620", "Intel(R) UHD Graphics"));

        var two = new HardwareInfo(); two.Gpus.Add(new GpuInfo { Name = "AMD Radeon(TM) Graphics", Integrated = true }); two.Gpus.Add(new GpuInfo { Name = "NVIDIA GeForce RTX 3050 6GB Laptop GPU", VramBytes = 6L << 30 });
        MatchRow G(string x) => ListingMatcher.Compare(new Listing { Gpu = x }, two, new List<DiskInfo>())[1];
        Eq("iki kart 3050", MatchState.Match, G("3050").State); Eq("iki kart 3050 4GB ✗", MatchState.Mismatch, G("3050 4GB").State); Eq("iki kart VRAM notu", "Belleği 6 GB", G("3050 4GB").Note); Eq("iki kart 1060 ✗", MatchState.Mismatch, G("1060").State);

        void Sizes(string x, bool disk, params double[] want) => Eq("boyut " + x, string.Join("+", want), string.Join("+", ListingMatcher.ParseSizes(x, disk)));
        Sizes("1TB NVMe M.2 PCIe 4.0 SSD", true, 1000); Sizes("256 GB SSD 2.5\"", true, 256); Sizes("M.2 PCIe 3.0 x4 512GB", true, 512); Sizes("2.5\" SATA 3 6Gb/s 500 GB", true, 500); Sizes("SSD 2.5\"", true);
        Sizes("512", true, 512); Sizes("512 SSD", true, 512); Sizes("512 GB SSD + 1 TB HDD", true, 512, 1000); Sizes("512 + 1 TB", true, 512, 1000); Sizes("1TB SSD + 1 boş yuva", true, 1000); Sizes("1.024 GB", true, 1024); Sizes("1,5 TB", true, 1500);
        Sizes("16GB (2x8)", false, 16); Sizes("16 GB (2x8GB)", false, 16); Sizes("16GB 2x8GB", false, 16); Sizes("2x8 GB", false, 8, 8); Sizes("2x8", false, 8, 8); Sizes("8+8 GB", false, 8, 8); Sizes("8 GB x 2", false, 8, 8);
        Sizes("16 GB DDR4 3200", false, 16); Sizes("16 DDR4 3200", false, 16); Sizes("16GB DDR4 3200MHz", false, 16); Sizes("16", false, 16);

        long ram32 = 32L << 30;
        var hw = new HardwareInfo { Cpu = cpu, RamBytes = ram32 };
        hw.Gpus.Add(new GpuInfo { Name = gpu, VramBytes = g8 }); hw.Gpus.Add(new GpuInfo { Name = "Intel(R) HD Graphics 630", Integrated = true });
        var disks = new List<DiskInfo> { new DiskInfo { SizeBytes = 512110190592, Kind = DiskKind.Nvme }, new DiskInfo { SizeBytes = 64_000_000_000, External = true } };
        List<MatchRow> C(string r, string d) => ListingMatcher.Compare(new Listing { Cpu = "i7-7700HQ", Gpu = "GTX 1070", Ram = r, Disk = d }, hw, disks);
        True("dördü de uyar", C("32 GB", "512 GB").All(x => x.State == MatchState.Match));
        Eq("ram 32", MatchState.Match, C("32", "")[2].State); Eq("ram 2x16", MatchState.Match, C("2x16 GB DDR4", "")[2].State);
        Eq("ram 16 ✗", MatchState.Mismatch, C("16", "")[2].State); Eq("ram boş", MatchState.Empty, C("", "")[2].State);
        Eq("disk 476", MatchState.Match, C("", "476")[3].State); Eq("disk 1 TB ✗", MatchState.Mismatch, C("", "1 TB")[3].State);
        Eq("disk 256 ✗", MatchState.Mismatch, C("", "256")[3].State); Eq("USB sayılmaz", MatchState.Mismatch, C("", "512 + 64")[3].State);
        Eq("anlamsız disk", MatchState.Unknown, C("", "var")[3].State);
        disks.Add(new DiskInfo { SizeBytes = 1000204886016, Kind = DiskKind.Hdd });
        Eq("512 SSD + 1 TB HDD", MatchState.Match, C("", "512 GB SSD + 1TB HDD")[3].State); Eq("1 = 1 TB", MatchState.Match, C("", "1")[3].State);
        Eq("NVMe 1 TB ilanı", MatchState.Match, C("", "1TB NVMe M.2 PCIe 4.0 SSD")[3].State);
        Eq("16 ↔ 15,9 GB", MatchState.Match, ListingMatcher.Compare(new Listing { Ram = "16" }, new HardwareInfo { RamBytes = (long)(15.9 * (1L << 30)) }, disks)[2].State);
        Eq("kısmi: ram okunmadı", MatchState.Unknown, ListingMatcher.Compare(new Listing { Ram = "8" }, new HardwareInfo(), disks)[2].State);
    }

    static Status Bat(long design, long full, long? cyc = null)
    {
        var s = new BatteryState { Present = true }; s.Items.Add(new BatteryInfo { DesignMwh = design, FullMwh = full, Cycles = cyc });
        return Judge.Battery(s).Status;
    }

    static void Thresholds()
    {
        Status H(int h) => Judge.Disk(new DiskInfo { Kind = DiskKind.Nvme, HealthPercent = h }).Status;
        Eq("%90", Status.Good, H(90)); Eq("%89", Status.Caution, H(89)); Eq("%70", Status.Caution, H(70)); Eq("%69", Status.Bad, H(69));
        Eq("veri yok", Status.NoData, Judge.Disk(new DiskInfo { WindowsHealth = 0 }).Status);
        Eq("harici", Status.NotApplicable, Judge.Disk(new DiskInfo { External = true }).Status);
        Eq("iki disk en kötüsü", Status.Caution, Judge.Disks(new List<DiskInfo> { new DiskInfo { HealthPercent = 100 }, new DiskInfo { HealthPercent = 80 } }).Status);
        Eq("disk yok", Status.NoData, Judge.Disks(new List<DiskInfo>()).Status);

        Eq("pil %19", Status.Good, Bat(100000, 81000)); Eq("pil %20", Status.Caution, Bat(100000, 80000));
        Eq("pil %40", Status.Caution, Bat(100000, 60000)); Eq("pil %41", Status.Bad, Bat(100000, 59000));
        Eq("pil sahte %0", Status.Caution, Bat(50000, 50000, 500)); Eq("pil yeni", Status.Good, Bat(50000, 50000, 3));
        Eq("masaüstü pil yok", Status.NotApplicable, Judge.Battery(new BatteryState { Present = false }).Status);
        Eq("dizüstü pil yok", Status.Caution, Judge.Battery(new BatteryState { Present = false, IsLaptop = true }).Status);
        Eq("pil okunamadı", Status.NoData, Judge.Battery(new BatteryState { Present = true }).Status);

        Eq("piksel evet", Status.Bad, Judge.Pixels(true, true).Status); Eq("piksel hayır", Status.Good, Judge.Pixels(false, true).Status); Eq("piksel bekler", Status.Waiting, Judge.Pixels(null, false).Status);

        var hw = new HardwareInfo { Cpu = "i7-7700HQ", RamBytes = 8L << 30, Activated = true };
        Status Hw(Listing l) => Judge.Hardware(hw, ListingMatcher.Compare(l, hw, new List<DiskInfo>())).Status;
        Eq("ilan boş bekler", Status.Waiting, Hw(new Listing())); Eq("ilan uyar", Status.Good, Hw(new Listing { Cpu = "i7" })); Eq("ilan uymaz", Status.Bad, Hw(new Listing { Ram = "16" }));
        var unsure = Judge.Hardware(hw, ListingMatcher.Compare(new Listing { Cpu = "i7-7700" }, hw, new List<DiskInfo>()));
        Eq("soneksiz ilan dikkat", Status.Caution, unsure.Status); Eq("soneksiz ilan gerekçesi", "İşlemci: İlanda sonek yok; gerçek model 7700HQ, aynı işlemci olmayabilir", unsure.Reasons[0]);
        Eq("✗ dikkati bastırır", Status.Bad, Hw(new Listing { Cpu = "i7-7700", Ram = "16" }));
        hw.Activated = false; Eq("etkin değil", Status.Caution, Hw(new Listing { Cpu = "i7" }));
    }

    static void Keyboard()
    {
        string F(int vk, int scan, bool ext = false) => KeyboardLayout.Find(vk, scan, ext, out _)?.Name;
        Eq("sol shift", "Sol Shift", F(0xA0, 0x2A)); Eq("sağ shift", "Sağ Shift", F(0xA1, 0x36)); Eq("sağ shift ext", "Sağ Shift", F(0xA1, 0x36, true));
        Eq("sol ctrl", "Sol Ctrl", F(0xA2, 0x1D)); Eq("sağ ctrl", "Sağ Ctrl", F(0xA3, 0x1D, true)); Eq("sol alt", "Sol Alt", F(0xA4, 0x38)); Eq("altgr", "AltGr", F(0xA5, 0x38, true));
        Eq("prtsc", "Print Screen", F(0x2C, 0x37, true)); Eq("alt+prtsc", "Print Screen", F(0x2C, 0x54)); Eq("numlock", "Num Lock", F(0x90, 0x45, true));
        Eq("Ğ", "Ğ", F(0xDB, 0x1A)); Eq("Ü", "Ü", F(0xDD, 0x1B)); Eq("Ş", "Ş", F(0xBA, 0x27)); Eq("İ", "İ", F(0xDE, 0x28)); Eq("I", "I", F(0x49, 0x17)); Eq("Ç", "Ç", F(0xDC, 0x34)); Eq("Ö", "Ö", F(0xBF, 0x33));
        Eq("sayısal enter", "Sayısal Enter", F(0x0D, 0x1C, true)); Eq("yukarı ok", "Yukarı ok", F(0x26, 0x48, true)); Eq("sayısal 8", "Sayısal 8", F(0x68, 0x48));
        KeyboardLayout.Find(0xA2, 0x21D, false, out var fake); True("sahte ctrl yok sayılır", fake);
        KeyboardLayout.Find(0x13, 0x45, false, out fake); True("pause gerçek ama çizimde yok", !fake);
        Eq("kimlikler tekil", KeyboardLayout.Keys.Count, KeyboardLayout.Keys.Select(k => k.Id).Distinct().Count());
        True("tuşlar çizime sığar", KeyboardLayout.Keys.All(k => k.Y + k.H <= KeyboardLayout.Height + 1e-6 && k.X + k.W <= (k.Numpad ? KeyboardLayout.WidthWithNumpad : KeyboardLayout.Width) + 1e-6));
        True("tuşlar çakışmaz", !KeyboardLayout.Keys.Any(a => KeyboardLayout.Keys.Any(b => a != b && a.X + a.W > b.X + 1e-6 && b.X + b.W > a.X + 1e-6 && a.Y + a.H > b.Y + 1e-6 && b.Y + b.H > a.Y + 1e-6 && !(a.IsoEnter || b.IsoEnter))));

        var s = new KeyboardSession(); Eq("tuş sayısı", 80, s.Total);
        Eq("başlamadı", Status.Waiting, s.Evaluate().Status);
        foreach (var k in KeyboardLayout.Active(false).Skip(2)) s.Tested.Add(k.Id);
        s.Finished = true; Eq("eksik dikkat", Status.Caution, s.Evaluate().Status); Eq("eksik 2", 2, s.Missing.Count);
        s.Marks[s.Missing[0].Id] = MissingMark.Absent; s.Marks[s.Missing[1].Id] = MissingMark.Absent; Eq("yok işaretli iyi", Status.Good, s.Evaluate().Status);
        s.Marks[s.Missing[1].Id] = MissingMark.Broken; Eq("bozuk sorunlu", Status.Bad, s.Evaluate().Status);
        foreach (var k in KeyboardLayout.Active(false)) s.Tested.Add(k.Id); Eq("hepsi iyi", Status.Good, s.Evaluate().Status);
        s.Numpad = true; Eq("numpad ekler", 97, s.Total);
    }

    static void Hook()
    {
        var h = new KeyboardHook(); int events = 0; h.Key += (a, b, c, d) => events++;
        True("basış yutulur", h.Handle(0x5B, 0x5B, 1)); True("yineleme yutulur", h.Handle(0x5B, 0x5B, 1)); True("bırakış yutulur", h.Handle(0x5B, 0x5B, 0x81));
        Eq("yineleme olay üretmez", 2, events);
        True("öncesinde basılı tuşun bırakılışı geçer", !h.Handle(0x20, 0x39, 0x80));
        h.Handle(0x41, 0x1E, 0); h.Capture = false;
        True("önde değilken geçer", !h.Handle(0x42, 0x30, 0)); True("yutulmuş basışın bırakılışı yutulur", h.Handle(0x41, 0x1E, 0x80));
        // Esc'yi basılı tutma. Kanca Windows'a kurulmaz, yalnız işleyici sürülür.
        var x = new KeyboardHook { ExitHoldMs = 300 }; int exits = 0; x.ExitHeld += () => System.Threading.Interlocked.Increment(ref exits);
        x.Handle(0x1B, 1, 0); x.Handle(0x1B, 1, 0x80); System.Threading.Thread.Sleep(600); Eq("kısa Esc çıkarmaz", 0, exits);
        x.Handle(0x41, 0x1E, 0); System.Threading.Thread.Sleep(600); Eq("başka tuş çıkarmaz", 0, exits);
        x.Handle(0x1B, 1, 0); x.Handle(0x1B, 1, 0); System.Threading.Thread.Sleep(600); Eq("uzun Esc bir kez çıkarır", 1, exits); x.Handle(0x1B, 1, 0x80);
        x.Handle(0x1B, 1, 0); x.Dispose(); System.Threading.Thread.Sleep(600); Eq("kapatılan kanca çıkış üretmez", 1, exits);
        Eq("çıkış süresi 2 sn", 2000, new KeyboardHook().ExitHoldMs);
        // Gerçek kurulum: yutma kapalı, tuşlar etkilenmez.
        using (var real = new KeyboardHook { Capture = false })
        {
            True("kanca kuruldu", real.Start() && real.Installed);
            real.Stop(); True("kanca kaldırıldı", !real.Installed);
            True("yeniden kurulabilir", real.Start() && real.Installed);
            real.Dispose(); True("dispose kaldırır", !real.Installed);
        }
    }

    static void Report()
    {
        var hw = new HardwareInfo { Maker = "ASUS", Model = "ROG Strix <GL502> /ğüşıöç", Serial = "A&B", Cpu = "Intel(R) Core(TM) i7-7700HQ CPU @ 2.80GHz", Cores = 4, Threads = 8, RamBytes = 16L << 30 };
        var s = new Snapshot { Time = new DateTime(2026, 12, 25, 14, 5, 0), Hardware = hw, IsAdmin = true, Keyboard = new KeyboardSession() };
        s.Disks.Add(new DiskInfo { Model = "Samsung", Kind = DiskKind.Nvme, HealthPercent = 80, SizeBytes = 512110190592, PowerOnHours = 12345 });
        s.Battery = new BatteryState { Present = true, ChargePercent = 66, OnAc = true }; s.Battery.Items.Add(new BatteryInfo { DesignMwh = 50000, FullMwh = 25000 });
        s.Listing = ListingMatcher.Compare(new Listing { Cpu = "i7-7700HQ", Ram = "32" }, hw, s.Disks);
        s.DiskVerdict = Judge.Disks(s.Disks); s.HardwareVerdict = Judge.Hardware(hw, s.Listing); s.BatteryVerdict = Judge.Battery(s.Battery);
        s.PixelVerdict = Judge.Pixels(false, true); s.KeyboardVerdict = s.Keyboard.Evaluate();
        var h = ReportHtml.Build(s);
        True("html kaçış", h.Contains("&lt;GL502&gt;") && h.Contains("A&amp;B") && !h.Contains("<GL502>"));
        True("html bölümler", new[] { "Disk", "Donanım", "Klavye", "Ekran", "Pil" }.All(x => h.Contains("<h2>" + x + "</h2>")));
        True("html kayıp %50", h.Contains("%50") && h.Contains("width:50.0%")); True("html ilan ✗", h.Contains("✗ uymuyor") && h.Contains("✓ uyuyor"));
        True("html saat", h.Contains("12.345 saat (514 gün, yaklaşık 1,4 yıl)")); True("html dış kaynak yok", !h.Contains("http"));
        True("html okunamadı", h.Contains("okunamadı"));
        s.Listing = ListingMatcher.Compare(new Listing { Cpu = "i7-7700" }, hw, s.Disks); True("html dikkat", ReportHtml.Build(s).Contains("! dikkat</b><br><small>İlanda sonek yok"));
        var f = ReportHtml.FileName(s); True("dosya adı " + f, f.StartsWith("Rapor-ASUS-ROG-Strix-GL502-") && f.EndsWith("-20261225-1405.html") && f.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0);
        Eq("başlık", "3 bölümde sorun var", Judge.Headline(new[] { new Verdict(Status.Bad, ""), new Verdict(Status.Bad, ""), new Verdict(Status.Bad, "") }));
        True("boş anlık görüntü çökmez", ReportHtml.Build(new Snapshot()).Contains("okunamadı"));
    }
}
