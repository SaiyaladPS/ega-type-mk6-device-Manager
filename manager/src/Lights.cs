using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Cmk6
{
    /// <summary>ค่าไฟที่ผู้ใช้ตั้ง (เก็บใน config.json)</summary>
    public class LightState
    {
        public int Mode { get; set; }           // 0 = กำหนดสีรายปุ่ม, 1–22 = เอฟเฟกต์
        public int Brightness { get; set; }     // 0–100
        public int Speed { get; set; }          // 0–4 (4 = เร็วสุด)
        public int Direction { get; set; }      // 0/1
        public bool Colorful { get; set; }      // true = หลายสี, false = ใช้ Color
        public string Color { get; set; }       // "#RRGGBB"
        public LightState() { Mode = 1; Brightness = 100; Speed = 3; Colorful = true; Color = "#38E3ED"; }

        public LightState Copy() { return (LightState)MemberwiseClone(); }
        public bool Same(LightState o)
        {
            return Mode == o.Mode && Brightness == o.Brightness && Speed == o.Speed && Direction == o.Direction && Colorful == o.Colorful && Color == o.Color;
        }

        public void Normalize()
        {
            if (LightMode.Find(Mode) == null) Mode = 1;
            Brightness = Math.Max(0, Math.Min(100, Brightness));
            Speed = Math.Max(0, Math.Min(4, Speed));
            Direction = Direction == 1 ? 1 : 0;
            Color = ToHex(Parse(Color) ?? System.Drawing.Color.White);
        }

        public static Color? Parse(string hex)
        {
            int v;
            if (hex == null || hex.Length != 7 || hex[0] != '#' || !int.TryParse(hex.Substring(1), System.Globalization.NumberStyles.HexNumber, null, out v)) return null;
            return System.Drawing.Color.FromArgb(v >> 16 & 255, v >> 8 & 255, v & 255);
        }
        public static string ToHex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
    }

    /// <summary>โหมดไฟในเฟิร์มแวร์ CMK6 (รุ่น RGB) เลขโหมดตรงกับโปรแกรมของ EGA</summary>
    public class LightMode
    {
        public int Id;
        public string Name;
        public bool Speed, Horizontal, Vertical, Color;
        public override string ToString() { return Id == 0 ? Name : Id + ". " + Name; }

        static LightMode M(int id, string name, int caps)
        {
            return new LightMode { Id = id, Name = name, Speed = (caps & 2) != 0, Horizontal = (caps & 4) != 0, Vertical = (caps & 8) != 0, Color = (caps & 0x30) != 0 };
        }

        public static readonly LightMode[] All =
        {
            M(0, "กำหนดสีเองทีละปุ่ม", 0x01),
            M(1, "สเปกตรัม (Spectrum)", 0x03), M(2, "ไล่เฉดสี (Gradient)", 0x31), M(3, "ไฟนิ่ง (Static)", 0x31), M(4, "หายใจ (Breathe)", 0x33),
            M(5, "ดอกไม้ (Flower)", 0x03), M(6, "คลื่น (Wave)", 0x37), M(7, "คลื่นแนวตั้ง (Wave Up)", 0x3B), M(8, "น้ำพุ (Bubbler)", 0x3B),
            M(9, "คลื่นแสง (Wave Light)", 0x3B), M(10, "น้ำวน (Vortex)", 0x37), M(11, "กระแสน้ำ (Tide)", 0x33), M(12, "คลื่นทะเล (Sea Wave)", 0x3B),
            M(13, "วงน้ำเมื่อกด (Ripple)", 0x33), M(14, "วงน้ำต่อเนื่อง (Ripple On)", 0x33), M(15, "สว่างเฉพาะปุ่มที่กด (Single)", 0x33), M(16, "เซลล์ (Cell)", 0x03),
            M(17, "เคาะ (Knock)", 0x33), M(18, "ระยิบระยับ (Glisten)", 0x33), M(19, "สายฝน (Rain)", 0x33), M(20, "ดวงดาว (Star)", 0x33),
            M(21, "พลุ (Firework)", 0x33), M(22, "แถบคลื่น (Wave Bar)", 0x33)
        };
        public static LightMode Find(int id) { return All.FirstOrDefault(m => m.Id == id); }
    }

    /// <summary>ส่ง 1 แพ็กเก็ต (65 ไบต์ ไบต์แรก = report id 0) แล้วรับคำตอบ คืน null ถ้าไม่มีคำตอบ</summary>
    public interface ILightLink : IDisposable { byte[] Exchange(byte[] tx); }

    /// <summary>
    /// โปรโตคอลไฟของชิป ZXW (USB 5566:0008 ช่อง "ZXWCustom")
    ///   [1]=0x55 (ตอบกลับ 0xAA) [2]=คำสั่ง [4]=ผลรวมไบต์ 5..64 [5]=ความยาวข้อมูล [6..7]=ตำแหน่ง [9..]=ข้อมูล
    ///   01 เปิด, 02 ปิด, 05 อ่านค่าไฟ, 06 เขียนค่าไฟ, 0B เขียนสีรายปุ่ม (384 ไบต์ = 128 LED x RGB)
    ///   DD ภาพไฟสด รูปแบบเดียวกับ 0B ไม่แตะค่าที่บันทึก ต้องครอบด้วย 01/02 ทุกภาพ
    /// ตั้งใจไม่ใช้คำสั่งกลุ่ม 07/08/09/0D ซึ่งเป็นผังปุ่มและมาโครในตัวคีย์บอร์ด
    /// </summary>
    public static class LightProtocol
    {
        const int Leds = 128, Chunk = 56;
        public const int FrameBytes = Leds * 3;

        static byte[] Packet(byte cmd, byte length = 0)
        {
            var p = new byte[65];
            p[1] = 0x55; p[2] = cmd; p[5] = length;
            return p;
        }

        static byte[] Send(ILightLink link, byte[] p)
        {
            p[4] = (byte)p.Skip(5).Sum(b => b);
            var r = link.Exchange(p);
            if (r == null || r.Length < 65 || r[1] != 0xAA || r[2] != p[2]) throw new IOException("คีย์บอร์ดไม่ตอบรับคำสั่งไฟ (0x" + p[2].ToString("X2") + ")");
            return r;
        }

        static T Session<T>(ILightLink link, Func<T> work)
        {
            Send(link, Packet(0x01));
            T result;
            try { result = work(); }
            catch { try { Send(link, Packet(0x02)); } catch (IOException) { } throw; }
            Send(link, Packet(0x02));
            return result;
        }

        static byte[] ReadRaw(ILightLink link)
        {
            var r = Send(link, Packet(0x05, 0x20));
            // ไม่รู้จักรูปแบบ = ไม่เขียนทับ
            if (r[10] != 0xAA || r[11] > 24 || r[12] > 100 || r[13] > 4) throw new IOException("ข้อมูลไฟที่คีย์บอร์ดตอบมาไม่ใช่รูปแบบที่รู้จัก จึงไม่เขียนทับ");
            return r;
        }

        public static LightState Read(ILightLink link)
        {
            var r = Session(link, () => ReadRaw(link));
            var s = new LightState
            {
                Mode = r[11], Brightness = r[12], Speed = 4 - r[13], Direction = r[14], Colorful = r[15] != 0,
                Color = LightState.ToHex(Color.FromArgb(r[17], r[18], r[19]))
            };
            s.Normalize();
            return s;
        }

        /// <summary>เขียนค่าไฟลงคีย์บอร์ด แล้วอ่านกลับมาตรวจ</summary>
        public static void Write(ILightLink link, LightState s, Func<KeyDef, Color> keyColor)
        {
            s.Normalize();
            Session(link, () =>
            {
                var p = ReadRaw(link);      // เก็บไบต์อื่น (เช่น ล็อกปุ่ม Win) ไว้ตามเดิม
                var c = LightState.Parse(s.Color).Value;
                p[0] = 0; p[1] = 0x55; p[2] = 0x06; p[3] = 0; p[5] = 0x20;
                bool custom = s.Mode == 0; byte old = p[11];
                p[11] = custom ? Static : (byte)s.Mode;     // ออกจากโหมด 0 ก่อน ไม่อย่างนั้นคีย์บอร์ดโชว์สีรายปุ่มชุดเก่าค้าง
                p[12] = (byte)s.Brightness; p[13] = (byte)(4 - s.Speed); p[14] = (byte)s.Direction;
                p[15] = (byte)(!custom && (s.Colorful || !LightMode.Find(s.Mode).Color) ? 1 : 0); p[16] = 0;
                p[17] = c.R; p[18] = c.G; p[19] = c.B;
                var want = p.ToArray();
                // โหมดเดิมซ้ำ = คีย์บอร์ดไม่โหลดใหม่และอาจค้างภาพสดไว้ จึงแวะโหมดอื่นก่อน
                if (old == p[11]) SendMode(link, p, old == Static ? (byte)1 : Static);
                Send(link, p);
                var now = ReadRaw(link);
                if (now[11] != want[11] || now[12] != want[12]) throw new IOException("คีย์บอร์ดรับคำสั่งแต่ค่าไฟไม่เปลี่ยนตาม");
                return 0;
            });
            if (s.Mode != 0) return;
            // สีรายปุ่มต้องส่งเป็นลำดับสุดท้าย: เฟิร์มแวร์สลับเป็นโหมด 0 เองเมื่อได้รับ 0B
            // ห้ามส่ง 06 โหมด 0 ตามหลัง (โปรแกรมของ EGA ก็ไม่ส่ง)
            Session(link, () => { WriteKeys(link, keyColor); return 0; });
            if (Session(link, () => ReadRaw(link))[11] != 0) throw new IOException("คีย์บอร์ดไม่ได้เปลี่ยนเป็นโหมดกำหนดสีเอง");
            // ส่งภาพเดียวกันทางช่องไฟสดปิดท้าย ให้สิ่งที่เห็นตรงกับที่ทาทันที
            Session(link, () => { SendFrame(link, 0xDD, KeyFrame(keyColor, k => k.Led, s.Brightness)); return 0; });
        }

        static void WriteKeys(ILightLink link, Func<KeyDef, Color> keyColor)
        {
            SendFrame(link, 0x0B, KeyFrame(keyColor, k => k.StoredLed, 100));
        }

        public static byte[] KeyFrame(Func<KeyDef, Color> keyColor, Func<KeyDef, int> led, int brightness)
        {
            var buf = new byte[FrameBytes];
            foreach (var k in Keys6.All.Where(k => led(k) >= 0))
            {
                var c = keyColor(k); int at = led(k) * 3;
                buf[at] = (byte)(c.R * brightness / 100); buf[at + 1] = (byte)(c.G * brightness / 100); buf[at + 2] = (byte)(c.B * brightness / 100);
            }
            return buf;
        }

        /// <summary>ส่งภาพต่อเนื่องจนกว่าตัวสร้างภาพจะคืน null</summary>
        public static void Stream(ILightLink link, Func<Func<byte[]>> start)
        {
            var next = start();
            byte[] frame;
            // ต้องปิดด้วย 02 ทุกภาพ (เหมือน EGA) ไม่อย่างนั้นคีย์บอร์ดตอบรับแต่ไม่แสดง
            while ((frame = next()) != null) { var f = frame; Session(link, () => { SendFrame(link, 0xDD, f); return 0; }); }
            // เขียนค่าไฟเดิมกลับทุกไบต์ ให้คีย์บอร์ดเลิกแสดงภาพสด
            Session(link, () =>
            {
                var p = ReadRaw(link);
                SendMode(link, p, p[11] == Static ? (byte)1 : Static);     // สลับไปโหมดอื่นก่อน เพื่อบังคับให้โหลดใหม่
                SendMode(link, p, p[11]);
                return 0;
            });
        }

        const byte Static = 3;

        static void SendMode(ILightLink link, byte[] state, byte mode)
        {
            var p = state.ToArray();
            p[0] = 0; p[1] = 0x55; p[2] = 0x06; p[3] = 0; p[5] = 0x20; p[11] = mode;
            Send(link, p);
        }

        /// <summary>เขียนสีดิบของทั้ง 128 ดวงลงหน่วยความจำถาวร</summary>
        public static void WriteFrame(ILightLink link, byte[] frame) 
        {
            Session(link, () => { SendMode(link, ReadRaw(link), Static); return 0; });
            Session(link, () => { SendFrame(link, 0x0B, frame); return 0; });
        }

        static void SendFrame(ILightLink link, byte cmd, byte[] buf)
        {
            for (int at = 0; at < buf.Length; at += Chunk)
            {
                int n = Math.Min(Chunk, buf.Length - at);
                var p = Packet(cmd, (byte)n);
                p[6] = (byte)at; p[7] = (byte)(at >> 8);
                Array.Copy(buf, at, p, 9, n);
                Send(link, p);
            }
        }
    }

    /// <summary>ช่อง USB HID จริงของคีย์บอร์ด</summary>
    public class UsbLightLink : ILightLink
    {
        [StructLayout(LayoutKind.Sequential)] struct IFDATA { public int size; public Guid cls; public int flags; public IntPtr reserved; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct IFDETAIL { public int size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 512)] public string path; }
        [StructLayout(LayoutKind.Sequential)] struct CAPS { public ushort usage, page, input, output, feature; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] rest; }
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr d);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr d);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr d, out CAPS c);
        [DllImport("hid.dll")] static extern bool HidD_FlushQueue(SafeFileHandle h);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevsW(ref Guid g, string e, IntPtr w, int flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid g, int i, ref IFDATA d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref IFDATA d, ref IFDETAIL o, int size, IntPtr need, IntPtr dev);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string p, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr t);

        readonly SafeFileHandle handle;
        readonly FileStream stream;
        readonly byte[] rx = new byte[65];
        Task<int> pending;
        public int Delay = 10;      // จังหวะเดียวกับโปรแกรมของ EGA

        public static string FindPath()
        {
            Guid g;
            HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevsW(ref g, null, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1)) return null;
            try
            {
                var d = new IFDATA { size = Marshal.SizeOf(typeof(IFDATA)) };
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d); i++)
                {
                    var o = new IFDETAIL { size = IntPtr.Size == 8 ? 8 : 6 };
                    if (SetupDiGetDeviceInterfaceDetailW(set, ref d, ref o, Marshal.SizeOf(typeof(IFDETAIL)), IntPtr.Zero, IntPtr.Zero)
                        && o.path.IndexOf("vid_5566&pid_0008&mi_02", StringComparison.OrdinalIgnoreCase) >= 0) return o.path;
                }
                return null;
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }

        public UsbLightLink()
        {
            string path = FindPath();
            if (path == null) throw new IOException("ไม่พบ CMK6 ทางสาย USB");
            handle = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (handle.IsInvalid) throw new IOException("เปิดช่องสั่งไฟไม่ได้: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
            IntPtr pre;
            CAPS c = new CAPS();
            if (HidD_GetPreparsedData(handle, out pre)) { HidP_GetCaps(pre, out c); HidD_FreePreparsedData(pre); }
            if (c.input != 65 || c.output != 65) { handle.Dispose(); throw new IOException("ช่องสั่งไฟไม่ใช่แบบที่รู้จัก (" + c.input + "/" + c.output + " ไบต์)"); }
            stream = new FileStream(handle, FileAccess.ReadWrite, 1, true);
            HidD_FlushQueue(handle);
        }

        public byte[] Exchange(byte[] tx)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (Delay > 0) Thread.Sleep(Delay);
                // รอรับไว้ก่อนส่ง; ถ้าครั้งก่อนหมดเวลา ใช้การอ่านที่ค้างอยู่ต่อ ไม่ให้คำตอบหาย
                if (pending == null) pending = stream.ReadAsync(rx, 0, rx.Length);
                if (!stream.WriteAsync(tx, 0, tx.Length).Wait(500)) return null;
                if (pending.Wait(250))
                {
                    int n = pending.Result;
                    pending = null;
                    if (n == 65 && rx[1] == 0xAA && rx[2] == tx[2]) return rx.ToArray();
                    // คำตอบของคำสั่งอื่น (มีโปรแกรมอื่นคุยอยู่ด้วย): รอคำตอบของเราต่อ ไม่อย่างนั้นอาจอ่านได้ค่า 0 แล้วเขียนทับ
                    for (int skip = 0; skip < 8 && n == 65; skip++)
                    {
                        pending = stream.ReadAsync(rx, 0, rx.Length);
                        if (!pending.Wait(100)) break;
                        n = pending.Result; pending = null;
                        if (n == 65 && rx[1] == 0xAA && rx[2] == tx[2]) return rx.ToArray();
                    }
                }
            }
            return null;
        }

        public void Dispose()
        {
            handle.Dispose();
            if (pending != null) pending.ContinueWith(t => { var ignored = t.Exception; });   // การอ่านที่ค้างจะจบด้วย error เมื่อปิด handle
            try { stream.Dispose(); } catch (IOException) { } catch (ObjectDisposedException) { }
        }
    }
}
