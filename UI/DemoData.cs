using System;
using System.Collections.Generic;
using System.Linq;
using PCEkspertiz.Core;

namespace PCEkspertiz.UI
{
    /// <summary>PCEKSPERTIZ_DEMO=1 için pilli dizüstü örneği.</summary>
    static class DemoData
    {
        public static List<DiskInfo> Disks() => new List<DiskInfo>
        {
            new DiskInfo { Number = 0, Model = "SAMSUNG MZVLW512HMJP-000H1", Kind = DiskKind.Nvme, Bus = "NVMe", SizeBytes = 512110190592, HealthPercent = 84, PowerOnHours = 12345,
                PowerCycles = 4210, TemperatureC = 43, WrittenBytes = 61.7e12, CriticalWarning = 0, MediaErrors = 0, UnsafeShutdowns = 187, SparePercent = 100, SpareThreshold = 10, Sources = { NvmeHealthParser.SourceName } },
            new DiskInfo { Number = 1, Model = "HGST HTS721010A9E630", Kind = DiskKind.Hdd, Bus = "SATA", SizeBytes = 1000204886016, PowerOnHours = 9120, PowerCycles = 3987, TemperatureC = 37,
                Reallocated = 0, Pending = 0, Uncorrectable = 0, SmartTableRead = true, Sources = { SmartParser.SourceName } },
            new DiskInfo { Number = 2, Model = "SanDisk Ultra", Kind = DiskKind.Unknown, Bus = "USB", SizeBytes = 61530439680, External = true }
        };

        public static HardwareInfo Hardware() => new HardwareInfo
        {
            Maker = "HP", Model = "OMEN by HP Laptop 17", Serial = "ORNEK12345", IsLaptop = true, Cpu = "Intel(R) Core(TM) i7-7700HQ CPU @ 2.80GHz", Cores = 4, Threads = 8,
            Gpus = { new GpuInfo { Name = "NVIDIA GeForce GTX 1070", VramBytes = 8L << 30 }, new GpuInfo { Name = "Intel(R) HD Graphics 630", Integrated = true } },
            RamBytes = 16L << 30, RamSlots = 2, Ram = { new RamModule { Slot = "Bottom-Slot 1", CapacityBytes = 16L << 30, SpeedMhz = 2400, Type = "DDR4", Maker = "Samsung" } },
            Screen = "1920 × 1080, 120 Hz, yaklaşık 17,3 inç", Windows = "Windows 10 Home 22H2 (derleme 19045)", Activated = true, BiosVersion = "F.45", BiosDate = new DateTime(2021, 3, 18)
        };

        public static BatteryState Battery() => new BatteryState
        {
            Present = true, IsLaptop = true, ChargePercent = 76, OnAc = true, Source = "örnek",
            Items = { new BatteryInfo { Name = "Primary", Maker = "Hewlett-Packard", Chemistry = "Lityum iyon", DesignMwh = 50000, FullMwh = 25000, Cycles = 612 } }
        };

        public static Listing Claims() => new Listing { Cpu = "i7-7700", Gpu = "GTX 1070", Ram = "32 GB", Disk = "512 GB SSD + 1 TB" };

        public static KeyboardSession Keys()
        {
            // PCEKSPERTIZ_KLAVYE=bitti: eksik tuş listesi; aksi halde test sürerken.
            bool done = App.Env("PCEKSPERTIZ_KLAVYE") == "bitti";
            var s = new KeyboardSession { Running = !done, Finished = done, Numpad = App.Env("PCEKSPERTIZ_NUMPAD") == "1" };
            foreach (var k in KeyboardLayout.Active(s.Numpad).Where((k, i) => done ? i != 13 && i != 14 && i != 58 : i < 40)) s.Tested.Add(k.Id);
            if (done) { var m = s.Missing; s.Marks[m[0].Id] = MissingMark.Absent; s.Marks[m[2].Id] = MissingMark.Broken; }
            return s;
        }
    }
}
