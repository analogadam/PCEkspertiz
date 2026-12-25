using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using PCEkspertiz.Core;

namespace PCEkspertiz.Probe
{
    /// <summary>Yalnız OKUR: NVMe günlüğü → SATA SMART → ATA geçişi → Windows depolama sayaçları.</summary>
    static class DiskProbe
    {
        const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX = 0x000700A0,
                   SMART_RCV_DRIVE_DATA = 0x0007C088, IOCTL_ATA_PASS_THROUGH = 0x0004D02C;
        const int BusScsi = 1, BusAta = 3, BusUsb = 7, BusRaid = 8, BusSata = 11, BusSd = 12, BusMmc = 13, BusNvme = 17;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inLen, [In, Out] byte[] outBuf, int outLen, out int ret, IntPtr ov);

        static SafeFileHandle Open(int n, bool rw) =>
            CreateFile(@"\\.\PhysicalDrive" + n, rw ? 0xC0000000u : 0u, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);

        public static List<DiskInfo> Read()
        {
            var list = new List<DiskInfo>();
            var physical = Wmi.Query(Wmi.Storage, "SELECT * FROM MSFT_PhysicalDisk");
            var drives = Wmi.Query(Wmi.Cimv2, "SELECT Index, Model, SerialNumber, Size, InterfaceType FROM Win32_DiskDrive");

            for (int n = 0; n < 32; n++)
            {
                var ms = physical.FirstOrDefault(p => Wmi.Str(p, "DeviceId") == n.ToString());
                var w32 = drives.FirstOrDefault(p => Wmi.Int(p, "Index") == n);
                try
                {
                    var d = ReadOne(n, ms, w32);
                    if (d != null) list.Add(d);
                }
                catch (Exception ex)
                {
                    list.Add(new DiskInfo { Number = n, Model = w32 == null ? "Disk " + n : Wmi.Str(w32, "Model"), ReadNote = "Okuma hatası: " + ex.Message });
                }
            }
            return list.OrderBy(d => d.External).ThenBy(d => d.Number).ToList();
        }

        static DiskInfo ReadOne(int n, System.Management.ManagementObject ms, System.Management.ManagementObject w32)
        {
            var d = new DiskInfo { Number = n };
            int bus = -1;
            bool? seek = null;
            using (var h = Open(n, false))
            {
                if (h.IsInvalid && ms == null && w32 == null) return null;
                if (!h.IsInvalid)
                {
                    ReadDescriptor(h, d, ref bus);
                    d.SizeBytes = ReadSize(h);
                    seek = ReadSeekPenalty(h);
                }
            }

            if (ms != null)
            {
                d.Model = Wmi.Str(ms, "FriendlyName") ?? d.Model;
                if (bus < 0) bus = Wmi.Int(ms, "BusType") ?? -1;
                d.SizeBytes = d.SizeBytes ?? Wmi.Long(ms, "Size");
                d.WindowsHealth = Wmi.Int(ms, "HealthStatus");
            }
            if (w32 != null)
            {
                d.Model = d.Model ?? Wmi.Str(w32, "Model");
                d.Serial = d.Serial ?? Wmi.Str(w32, "SerialNumber");
                d.SizeBytes = d.SizeBytes ?? Wmi.Long(w32, "Size");
            }
            if ((d.SizeBytes ?? 0) == 0) return null; // boş kart okuyucu

            d.Bus = BusName(bus);
            d.External = bus == BusUsb || bus == BusSd || bus == 4 || bus == 14 || bus == 15 || bus == 16;
            var media = ms == null ? null : Wmi.Int(ms, "MediaType"); // 3 HDD, 4 SSD
            d.Kind = bus == BusNvme ? DiskKind.Nvme
                : bus == BusMmc ? DiskKind.Emmc
                : media == 3 ? DiskKind.Hdd : media == 4 ? DiskKind.Ssd
                : seek == true ? DiskKind.Hdd : seek == false ? DiskKind.Ssd : DiskKind.Unknown;
            if (d.External) return d;

            using (var rw = Open(n, true))
            {
                int err = rw.IsInvalid ? Marshal.GetLastWin32Error() : 0;
                bool ok = false;
                if (bus != BusSata && bus != BusAta && bus != BusMmc)
                {
                    ok = !rw.IsInvalid && TryNvme(rw, d);
                    if (!ok)
                        using (var ro = Open(n, false)) ok = !ro.IsInvalid && TryNvme(ro, d);
                    if (ok) d.Kind = DiskKind.Nvme;
                }
                if (!ok && bus != BusNvme && bus != BusMmc && !rw.IsInvalid) ok = TrySmart(rw, n, d);
                if (!ok && err == 5) d.ReadNote = "Yönetici izni gerekli";
            }

            if (ms != null && (d.HealthPercent == null || d.PowerOnHours == null || d.TemperatureC == null || d.PowerCycles == null))
                TryReliability(ms, d, bus);
            return d;
        }

        static string BusName(int b)
        {
            switch (b)
            {
                case BusScsi: return "SCSI"; case BusAta: return "ATA"; case BusUsb: return "USB"; case BusRaid: return "RAID";
                case 10: return "SAS"; case BusSata: return "SATA"; case BusSd: return "SD kart"; case BusMmc: return "eMMC";
                case 14: case 15: return "sanal disk"; case 16: return "depolama havuzu"; case BusNvme: return "NVMe"; case 4: return "FireWire";
                default: return null;
            }
        }

        static byte[] Query(SafeFileHandle h, int property, int outLen)
        {
            var q = new byte[12];
            BitConverter.GetBytes(property).CopyTo(q, 0);
            var o = new byte[outLen];
            return DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, q, q.Length, o, o.Length, out var ret, IntPtr.Zero) && ret >= 8 ? o : null;
        }

        static void ReadDescriptor(SafeFileHandle h, DiskInfo d, ref int bus)
        {
            var o = Query(h, 0, 2048); // STORAGE_DEVICE_DESCRIPTOR
            if (o == null) return;
            string S(int field)
            {
                int p = BitConverter.ToInt32(o, field);
                if (p <= 0 || p >= o.Length) return null;
                int e = p;
                while (e < o.Length && o[e] != 0) e++;
                var s = Encoding.ASCII.GetString(o, p, e - p).Trim();
                return s.Length == 0 ? null : s;
            }
            var vendor = S(12); var product = S(16);
            d.Model = product == null ? vendor : vendor == null || vendor == "NVMe" || vendor == "ATA" ? product : vendor + " " + product;
            d.Serial = S(24);
            bus = BitConverter.ToInt32(o, 28);
        }

        static long? ReadSize(SafeFileHandle h)
        {
            var o = new byte[256];
            return DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, null, 0, o, o.Length, out var ret, IntPtr.Zero) && ret >= 32
                ? BitConverter.ToInt64(o, 24) : (long?)null;
        }

        static bool? ReadSeekPenalty(SafeFileHandle h)
        {
            var o = Query(h, 7, 16);
            return o == null ? (bool?)null : o[8] != 0;
        }

        static bool TryNvme(SafeFileHandle h, DiskInfo d)
        {
            foreach (var property in new[] { 50, 49 }) // aygıt, sonra denetleyici düzeyi
            {
                const int spec = 40, log = 512;
                var buf = new byte[8 + spec + log];
                void Put(int off, int v) => BitConverter.GetBytes(v).CopyTo(buf, off);
                Put(0, property);
                Put(8, 3);          // ProtocolTypeNvme
                Put(12, 2);         // NVMeDataTypeLogPage
                Put(16, 0x02);      // SMART / Health
                Put(24, spec);      // ProtocolDataOffset
                Put(28, log);       // ProtocolDataLength
                if (!DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, buf, buf.Length, buf, buf.Length, out var ret, IntPtr.Zero)) continue;
                int off = 8 + BitConverter.ToInt32(buf, 24), len = BitConverter.ToInt32(buf, 28);
                if (off < 8 || len < 192 || off + log > buf.Length || ret < off + 192) continue;
                var page = new byte[log];
                Buffer.BlockCopy(buf, off, page, 0, log);
                if (NvmeHealthParser.Apply(page, d)) return true;
            }
            return false;
        }

        static bool TrySmart(SafeFileHandle h, int n, DiskInfo d)
        {
            var data = SmartRcv(h, n, 0xD0) ?? AtaPass(h, 0xD0);
            if (data == null) return false;
            var thr = SmartRcv(h, n, 0xD1) ?? AtaPass(h, 0xD1);
            return SmartParser.Apply(SmartParser.Parse(data, thr), d);
        }

        static byte[] SmartRcv(SafeFileHandle h, int n, byte feature)
        {
            var i = new byte[33];
            BitConverter.GetBytes(512).CopyTo(i, 0);
            i[4] = feature; i[5] = 1; i[6] = 1; i[7] = 0x4F; i[8] = 0xC2; i[9] = 0xA0; i[10] = 0xB0;
            i[12] = (byte)n;
            var o = new byte[16 + 512];
            if (!DeviceIoControl(h, SMART_RCV_DRIVE_DATA, i, i.Length, o, o.Length, out var ret, IntPtr.Zero) || ret < 16 + 362 || o[4] != 0) return null;
            return Sector(o, 16);
        }

        static byte[] AtaPass(SafeFileHandle h, byte feature)
        {
            int ptr = IntPtr.Size, tf = ptr == 8 ? 32 : 24, hdr = tf + 16;
            var b = new byte[hdr + 512];
            BitConverter.GetBytes((ushort)hdr).CopyTo(b, 0);
            BitConverter.GetBytes((ushort)3).CopyTo(b, 2);     // DRDY_REQUIRED | DATA_IN
            BitConverter.GetBytes(512).CopyTo(b, 8);
            BitConverter.GetBytes(5).CopyTo(b, 12);            // sn
            if (ptr == 8) BitConverter.GetBytes((long)hdr).CopyTo(b, 24); else BitConverter.GetBytes(hdr).CopyTo(b, 20);
            int c = tf + 8;                                    // CurrentTaskFile
            b[c] = feature; b[c + 1] = 1; b[c + 2] = 1; b[c + 3] = 0x4F; b[c + 4] = 0xC2; b[c + 5] = 0xA0; b[c + 6] = 0xB0;
            if (!DeviceIoControl(h, IOCTL_ATA_PASS_THROUGH, b, b.Length, b, b.Length, out var ret, IntPtr.Zero) || ret < hdr + 362) return null;
            if ((b[c + 6] & 1) != 0) return null;              // durum yazmacında ERR
            return Sector(b, hdr);
        }

        static byte[] Sector(byte[] src, int off)
        {
            var s = new byte[512];
            Buffer.BlockCopy(src, off, s, 0, 512);
            return s.All(x => x == 0) ? null : s;
        }

        static void TryReliability(System.Management.ManagementObject ms, DiskInfo d, int bus)
        {
            try
            {
                using (var rel = ms.GetRelated("MSFT_StorageReliabilityCounter"))
                    foreach (System.Management.ManagementObject c in rel)
                    {
                        bool used = false;
                        var wear = Wmi.Int(c, "Wear");
                        // SATA'da 0 çoğu kez "bildirilmedi" demektir; %100 sağlık diye gösterme.
                        if (d.HealthPercent == null && d.Kind != DiskKind.Hdd && wear >= 0 && wear <= 100 && (wear > 0 || bus == BusNvme))
                        { d.HealthPercent = 100 - wear; used = true; }
                        var hours = Wmi.Long(c, "PowerOnHours");
                        if (d.PowerOnHours == null && hours > 0) { d.PowerOnHours = hours; used = true; }
                        var cyc = Wmi.Long(c, "StartStopCycleCount");
                        if (d.PowerCycles == null && cyc > 0) { d.PowerCycles = cyc; used = true; }
                        var t = Wmi.Int(c, "Temperature");
                        if (d.TemperatureC == null && t > 0 && t < 110) { d.TemperatureC = t; used = true; }
                        if (used) d.Sources.Add("Windows depolama sayaçları");
                        break;
                    }
            }
            catch (Exception) { /* yönetici izni yoksa erişim reddedilir */ }
        }
    }
}
