using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using PCEkspertiz.Core;

namespace PCEkspertiz.Probe
{
    static class BatteryProbe
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_POWER_STATUS { public byte Ac, Flag, Percent, Saver; public int Life, Full; }

        [DllImport("kernel32.dll")]
        static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

        public static BatteryState Read()
        {
            var b = new BatteryState { IsLaptop = HardwareProbe.IsLaptop() };
            if (GetSystemPowerStatus(out var p))
            {
                if (p.Flag != 255) b.Present = (p.Flag & 128) == 0;
                if (p.Percent <= 100) b.ChargePercent = p.Percent;
                if (p.Ac <= 1) b.OnAc = p.Ac == 1;
            }
            if (b.Present == false) return b;

            FromWmi(b);
            if (b.Items.Count == 0 || b.Items.Any(i => i.DesignMwh == null || i.FullMwh == null || i.Cycles == null)) FromPowercfg(b);
            if (b.Present == null) b.Present = b.Items.Count > 0 ? true : (bool?)null;
            return b;
        }

        static void FromWmi(BatteryState b)
        {
            BatteryInfo Of(string id)
            {
                var x = b.Items.FirstOrDefault(i => i.Id == id);
                if (x == null) b.Items.Add(x = new BatteryInfo { Id = id });
                return x;
            }
            foreach (var o in Wmi.Query(Wmi.RootWmi, "SELECT * FROM BatteryFullChargedCapacity"))
                Of(Wmi.Str(o, "InstanceName")).FullMwh = Pos(Wmi.Long(o, "FullChargedCapacity"));
            foreach (var o in Wmi.Query(Wmi.RootWmi, "SELECT * FROM BatteryStaticData"))
            {
                var x = Of(Wmi.Str(o, "InstanceName"));
                x.DesignMwh = Pos(Wmi.Long(o, "DesignedCapacity"));
                x.Name = Wmi.Str(o, "DeviceName");
                x.Maker = Wmi.Str(o, "ManufactureName");
                var c = Wmi.Long(o, "Chemistry");
                if (c > 0) x.Chemistry = BatteryMath.ChemistryFromUInt((uint)c.Value);
            }
            foreach (var o in Wmi.Query(Wmi.RootWmi, "SELECT * FROM BatteryCycleCount"))
                Of(Wmi.Str(o, "InstanceName")).Cycles = Pos(Wmi.Long(o, "CycleCount"));
            if (b.Items.Count > 0) b.Source = "Windows pil sürücüsü";
        }

        static long? Pos(long? v) => v > 0 ? v : null;

        static void FromPowercfg(BatteryState b)
        {
            var tmp = Path.Combine(Path.GetTempPath(), "pce-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "powercfg.exe");
                using (var p = Process.Start(new ProcessStartInfo(exe, "/batteryreport /xml /output \"" + tmp + "\"")
                { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden }))
                    if (!p.WaitForExit(20000)) { try { p.Kill(); p.WaitForExit(2000); } catch (Exception) { } return; }
                if (!File.Exists(tmp)) return;
                Merge(b, BatteryMath.ParseReportXml(File.ReadAllText(tmp)));
            }
            catch (Exception) { /* kaynak yok: alanlar "okunamadı" kalır */ }
            finally { try { File.Delete(tmp); } catch (Exception) { } }
        }

        static void Merge(BatteryState b, List<BatteryInfo> rep)
        {
            if (rep.Count == 0) return;
            if (b.Items.Count == 0) b.Items.AddRange(rep);
            else if (rep.Count == b.Items.Count)
                foreach (var x in b.Items)
                {
                    // Sıra güvenilir değil: önce ad, sonra tam şarj kapasitesiyle eşle.
                    var r = rep.Count == 1 ? rep[0] : rep.FirstOrDefault(y => y.Name != null && y.Name == x.Name) ?? rep.FirstOrDefault(y => y.FullMwh != null && y.FullMwh == x.FullMwh);
                    if (r == null) continue;
                    x.DesignMwh = x.DesignMwh ?? r.DesignMwh; x.FullMwh = x.FullMwh ?? r.FullMwh; x.Cycles = x.Cycles ?? r.Cycles;
                    x.Chemistry = x.Chemistry ?? r.Chemistry; x.Maker = x.Maker ?? r.Maker; x.Name = x.Name ?? r.Name;
                }
            b.Source = b.Source == null ? "Windows pil raporu" : b.Source + " + pil raporu";
        }
    }
}
