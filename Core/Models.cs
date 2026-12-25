using System;
using System.Collections.Generic;

namespace PCEkspertiz.Core
{
    /// <summary>Bir kontrolün sonucu. NotApplicable (ör. masaüstünde pil) sayaçlara katılmaz.</summary>
    public enum Status { Waiting, Good, Caution, Bad, NoData, NotApplicable }

    public sealed class Verdict
    {
        public Status Status = Status.Waiting;
        public string Summary = "";
        public List<string> Reasons = new List<string>();

        public Verdict() { }
        public Verdict(Status s, string summary, params string[] reasons)
        {
            Status = s; Summary = summary; Reasons.AddRange(reasons);
        }
    }

    public enum DiskKind { Unknown, Nvme, Ssd, Hdd, Emmc }

    /// <summary>Bir fiziksel disk. null alan = okunamadı.</summary>
    public sealed class DiskInfo
    {
        public int Number;
        public string Model;
        public string Serial;
        public DiskKind Kind;
        public string Bus;
        public long? SizeBytes;
        /// <summary>USB/SD/sanal disk: gösterilir ama değerlendirilmez (araç USB bellekten çalışıyor).</summary>
        public bool External;

        public int? HealthPercent;
        public long? PowerOnHours;
        public long? PowerCycles;
        public int? TemperatureC;
        public double? WrittenBytes;
        public bool WrittenApprox;
        /// <summary>Disk yazılan veriyi bildiriyor ama birimi bu modelde doğrulanmadı; yanlış rakam gösterilmez.</summary>
        public bool WrittenUnitUnknown;

        // SATA sayaçları
        public long? Reallocated;
        public long? Pending;
        public long? Uncorrectable;
        public List<int> FailingAttributes = new List<int>();
        public bool SmartTableRead;

        // NVMe sayaçları
        public int? CriticalWarning;
        public long? MediaErrors;
        public long? UnsafeShutdowns;
        public int? SparePercent;
        public int? SpareThreshold;

        /// <summary>MSFT_PhysicalDisk.HealthStatus: 0 sağlıklı, 1 uyarı, 2 sağlıksız.</summary>
        public int? WindowsHealth;
        public List<string> Sources = new List<string>();
        public string ReadNote;
    }

    public sealed class GpuInfo
    {
        public string Name;
        public long? VramBytes;
        public bool Integrated;
    }

    public sealed class RamModule
    {
        public string Slot;
        public long? CapacityBytes;
        public int? SpeedMhz;
        public string Type;
        public string Maker;
    }

    public sealed class HardwareInfo
    {
        public string Maker;
        public string Model;
        public string Serial;
        public bool? IsLaptop;
        public string Cpu;
        public int? Cores;
        public int? Threads;
        public List<GpuInfo> Gpus = new List<GpuInfo>();
        public List<RamModule> Ram = new List<RamModule>();
        public long? RamBytes;
        public int? RamSlots;
        public string Screen;
        public string Windows;
        public bool? Activated;
        public string BiosVersion;
        public DateTime? BiosDate;

        public string DisplayName
        {
            get
            {
                var a = (Maker ?? "").Trim(); var b = (Model ?? "").Trim();
                if (a.Length == 0 && b.Length == 0) return null;
                if (a.Length > 0 && b.StartsWith(a, StringComparison.OrdinalIgnoreCase)) return b;
                return (a + " " + b).Trim();
            }
        }
    }

    public sealed class BatteryInfo
    {
        public string Id;
        public string Name;
        public string Maker;
        public string Chemistry;
        public long? DesignMwh;
        public long? FullMwh;
        public long? Cycles;
    }

    public sealed class BatteryState
    {
        /// <summary>true: pil var, false: yok, null: belirlenemedi.</summary>
        public bool? Present;
        public bool IsLaptop;
        public int? ChargePercent;
        public bool? OnAc;
        public List<BatteryInfo> Items = new List<BatteryInfo>();
        public string Source;
    }

    public sealed class Listing
    {
        public string Cpu = "", Gpu = "", Ram = "", Disk = "";
        public bool IsEmpty =>
            string.IsNullOrWhiteSpace(Cpu) && string.IsNullOrWhiteSpace(Gpu) &&
            string.IsNullOrWhiteSpace(Ram) && string.IsNullOrWhiteSpace(Disk);
    }

    /// <summary>Caution: çelişki yok ama ilan modeli tam belirtmiyor (ör. sonek eksik).</summary>
    public enum MatchState { Empty, Match, Caution, Mismatch, Unknown }

    public sealed class MatchRow
    {
        public string Label;
        public string Claimed;
        public string Actual;
        public MatchState State;
        public string Note;
    }

    /// <summary>Raporun ihtiyaç duyduğu her şey.</summary>
    public sealed class Snapshot
    {
        public DateTime Time = DateTime.Now;
        public bool IsAdmin;
        public bool IsDemo;
        public List<DiskInfo> Disks = new List<DiskInfo>();
        public HardwareInfo Hardware = new HardwareInfo();
        public BatteryState Battery = new BatteryState();
        public List<MatchRow> Listing = new List<MatchRow>();
        public KeyboardSession Keyboard;
        public Verdict DiskVerdict, HardwareVerdict, KeyboardVerdict, PixelVerdict, BatteryVerdict;

        public IEnumerable<KeyValuePair<string, Verdict>> Sections()
        {
            yield return new KeyValuePair<string, Verdict>("Disk", DiskVerdict ?? new Verdict());
            yield return new KeyValuePair<string, Verdict>("Donanım", HardwareVerdict ?? new Verdict());
            yield return new KeyValuePair<string, Verdict>("Klavye", KeyboardVerdict ?? new Verdict());
            yield return new KeyValuePair<string, Verdict>("Ekran", PixelVerdict ?? new Verdict());
            yield return new KeyValuePair<string, Verdict>("Pil", BatteryVerdict ?? new Verdict());
        }
    }
}
