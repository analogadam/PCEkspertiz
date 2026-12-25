using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PCEkspertiz.Core;

namespace PCEkspertiz.Probe
{
    static class HardwareProbe
    {
        static readonly int[] LaptopChassis = { 8, 9, 10, 11, 12, 14, 30, 31, 32 };

        public static bool IsLaptop()
        {
            foreach (var o in Wmi.Query(Wmi.Cimv2, "SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                try { if (o["ChassisTypes"] is ushort[] t && t.Any(x => LaptopChassis.Contains(x))) return true; }
                catch (Exception) { }
            return Wmi.Query(Wmi.Cimv2, "SELECT PCSystemType FROM Win32_ComputerSystem").Any(o => Wmi.Int(o, "PCSystemType") == 2);
        }

        public static HardwareInfo Read()
        {
            var h = new HardwareInfo { IsLaptop = IsLaptop() };

            var cs = Wmi.Query(Wmi.Cimv2, "SELECT Manufacturer, Model, TotalPhysicalMemory FROM Win32_ComputerSystem").FirstOrDefault();
            var board = Wmi.Query(Wmi.Cimv2, "SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault();
            if (cs != null) { h.Maker = Real(Wmi.Str(cs, "Manufacturer")); h.Model = Real(Wmi.Str(cs, "Model")); }
            var product = Wmi.Query(Wmi.Cimv2, "SELECT Version, IdentifyingNumber FROM Win32_ComputerSystemProduct").FirstOrDefault();
            // Lenovo "20L5..." kodunu Model'e, "ThinkPad T480" adını Version'a yazar.
            if (product != null && (h.Maker ?? "").StartsWith("LENOVO", StringComparison.OrdinalIgnoreCase))
            {
                var name = Real(Wmi.Str(product, "Version"));
                if (name != null) h.Model = h.Model == null ? name : name + " (" + h.Model + ")";
            }
            if (board != null) { h.Maker = h.Maker ?? Real(Wmi.Str(board, "Manufacturer")); h.Model = h.Model ?? Real(Wmi.Str(board, "Product")); }

            var bios = Wmi.Query(Wmi.Cimv2, "SELECT SerialNumber, ReleaseDate, SMBIOSBIOSVersion FROM Win32_BIOS").FirstOrDefault();
            if (bios != null)
            {
                h.Serial = Real(Wmi.Str(bios, "SerialNumber"));
                h.BiosDate = Wmi.Date(bios, "ReleaseDate");
                h.BiosVersion = Wmi.Str(bios, "SMBIOSBIOSVersion");
            }
            if (h.Serial == null && product != null) h.Serial = Real(Wmi.Str(product, "IdentifyingNumber"));
            if (h.Serial == null && (bios != null || product != null)) h.Serial = "üretici yazmamış";

            var cpus = Wmi.Query(Wmi.Cimv2, "SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
            if (cpus.Count > 0)
            {
                h.Cpu = Wmi.Str(cpus[0], "Name");
                h.Cores = cpus.Sum(c => Wmi.Int(c, "NumberOfCores") ?? 0);
                h.Threads = cpus.Sum(c => Wmi.Int(c, "NumberOfLogicalProcessors") ?? 0);
            }

            ReadGpus(h);
            ReadRam(h, cs);
            try { h.Screen = ReadScreen(); } catch (Exception) { }

            var os = Wmi.Query(Wmi.Cimv2, "SELECT Caption, BuildNumber FROM Win32_OperatingSystem").FirstOrDefault();
            if (os != null)
            {
                var ver = RegValue(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion") as string;
                h.Windows = ((Wmi.Str(os, "Caption") ?? "Windows").Replace("Microsoft ", "") + " " + ver).Trim() + " (derleme " + Wmi.Str(os, "BuildNumber") + ")";
            }
            var lic = Wmi.Query(Wmi.Cimv2, "SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL");
            if (lic.Count > 0) h.Activated = lic.Any(l => Wmi.Int(l, "LicenseStatus") == 1);
            return h;
        }

        /// <summary>Üreticinin doldurmadığı SMBIOS alanlarını ele.</summary>
        static string Real(string s)
        {
            if (s == null) return null;
            var t = s.Trim();
            var u = t.ToUpperInvariant();
            if (t.Length == 0 || u.Contains("TO BE FILLED") || u.Contains("DEFAULT STRING") || u.Contains("SYSTEM MANUFACTURER") || u.Contains("SYSTEM PRODUCT") ||
                u.Contains("SYSTEM SERIAL") || u.Contains("SYSTEM VERSION") || u == "NONE" || u == "INVALID" || u == "N/A" || u == "NOT APPLICABLE" ||
                u == "NOT SPECIFIED" || u == "UNKNOWN" || u == "O.E.M." || u == "OEM" || t.All(c => c == '0' || c == ' ' || c == '-')) return null;
            return t;
        }

        static object RegValue(string path, string name)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default))
                using (var k = b.OpenSubKey(path)) return k?.GetValue(name);
            }
            catch (Exception) { return null; }
        }

        static void ReadGpus(HardwareInfo h)
        {
            var all = Wmi.Query(Wmi.Cimv2, "SELECT Name, PNPDeviceID, AdapterRAM FROM Win32_VideoController");
            var real = all.Where(g => (Wmi.Str(g, "PNPDeviceID") ?? "").StartsWith("PCI", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var g in real.Count > 0 ? real : all)
            {
                var pnp = Wmi.Str(g, "PNPDeviceID");
                var name = Wmi.Str(g, "Name");
                var info = new GpuInfo { Name = name };
                // AdapterRAM 32 bit olduğundan 4 GB üstünde yanlış; sürücünün 64 bitlik kaydını oku.
                if (pnp != null && RegValue(@"SYSTEM\CurrentControlSet\Enum\" + pnp, "Driver") is string drv)
                {
                    var v = RegValue(@"SYSTEM\CurrentControlSet\Control\Class\" + drv, "HardwareInformation.qwMemorySize");
                    if (v is long q && q > 0) info.VramBytes = q;
                    else if (v is byte[] raw && raw.Length >= 8) info.VramBytes = BitConverter.ToInt64(raw, 0);
                }
                var ar = Wmi.Long(g, "AdapterRAM");
                if (info.VramBytes == null && ar > 0 && ar < 4L * 1073741824 - 2 * 1048576) info.VramBytes = ar;
                var u = (name ?? "").ToUpperInvariant();
                info.Integrated = (u.Contains("INTEL") && !u.Contains("ARC")) || u.EndsWith("RADEON(TM) GRAPHICS") || u.EndsWith("RADEON GRAPHICS") || u.Contains("VEGA");
                h.Gpus.Add(info);
            }
            h.Gpus = h.Gpus.OrderBy(g => g.Integrated).ToList();
        }

        static void ReadRam(HardwareInfo h, System.Management.ManagementObject cs)
        {
            foreach (var m in Wmi.Query(Wmi.Cimv2, "SELECT * FROM Win32_PhysicalMemory"))
            {
                var maker = Real(Wmi.Str(m, "Manufacturer"));
                var part = Real(Wmi.Str(m, "PartNumber"));
                h.Ram.Add(new RamModule
                {
                    Slot = Wmi.Str(m, "DeviceLocator"),
                    CapacityBytes = Wmi.Long(m, "Capacity"),
                    SpeedMhz = Positive(Wmi.Int(m, "ConfiguredClockSpeed")) ?? Positive(Wmi.Int(m, "Speed")),
                    Type = MemType(Wmi.Int(m, "SMBIOSMemoryType")),
                    Maker = maker ?? part
                });
            }
            var sum = h.Ram.Sum(r => r.CapacityBytes ?? 0);
            h.RamBytes = sum > 0 ? sum : cs == null ? null : Wmi.Long(cs, "TotalPhysicalMemory");
            var slots = Wmi.Query(Wmi.Cimv2, "SELECT MemoryDevices FROM Win32_PhysicalMemoryArray WHERE Use = 3").Sum(a => Wmi.Int(a, "MemoryDevices") ?? 0);
            if (slots >= h.Ram.Count && slots > 0) h.RamSlots = slots;
        }

        static int? Positive(int? v) => v > 0 ? v : null;

        static string MemType(int? t)
        {
            switch (t)
            {
                case 24: return "DDR3"; case 26: return "DDR4"; case 29: return "LPDDR3"; case 30: return "LPDDR4";
                case 34: return "DDR5"; case 35: return "LPDDR5"; default: return null;
            }
        }

        // ---- ekran

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);

        static string ReadScreen()
        {
            var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
            if (!EnumDisplaySettings(null, -1, ref dm)) return null; // null = birincil ekran
            var s = dm.dmPelsWidth + " × " + dm.dmPelsHeight;
            if (dm.dmDisplayFrequency > 1) s += ", " + dm.dmDisplayFrequency + " Hz";
            var sizes = Wmi.Query(Wmi.RootWmi, "SELECT MaxHorizontalImageSize, MaxVerticalImageSize FROM WmiMonitorBasicDisplayParams WHERE Active = TRUE");
            if (sizes.Count == 1) // birden çok ekranda hangisinin birincil olduğu bilinmez
            {
                double w = Wmi.Int(sizes[0], "MaxHorizontalImageSize") ?? 0, v = Wmi.Int(sizes[0], "MaxVerticalImageSize") ?? 0;
                if (w > 0 && v > 0) s += ", yaklaşık " + (Math.Sqrt(w * w + v * v) / 2.54).ToString("0.#", Fmt.Tr) + " inç";
            }
            return s;
        }
    }
}
