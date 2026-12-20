using System;
using System.IO;
using System.Linq;
using System.Threading;
using HidSharp;

namespace Cmk6
{
    /// <summary>ช่องสั่งไฟของ CMK6 ผ่าน HID ที่ใช้ได้ทั้ง macOS และ Linux</summary>
    class HidLink : ILightLink
    {
        readonly HidStream stream;
        public int Delay = 10;

        static bool IsLightPort(HidDevice d)
        {
            // คีย์บอร์ดมีหลายช่อง ช่องสั่งไฟคือช่องเดียวที่รับส่งทีละ 65 ไบต์
            try { return d.GetMaxInputReportLength() == 65 && d.GetMaxOutputReportLength() == 65; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        public HidLink()
        {
            var all = DeviceList.Local.GetHidDevices(0x5566, 0x0008).ToList();
            if (all.Count == 0) throw new IOException("ไม่พบ CMK6 ทางสาย USB (เสียบสาย และเลื่อนสวิตช์เป็นโหมดสาย)");
            var port = all.FirstOrDefault(IsLightPort);
            if (port == null || !port.TryOpen(out stream))
                throw new IOException("พบ CMK6 แต่เปิดช่องสั่งไฟไม่ได้" + (Path.DirectorySeparatorChar == '/' && File.Exists("/etc/os-release") ? " — ติดตั้งไฟล์ 70-cmk6.rules แล้วถอดเสียบสายใหม่ หรือสั่งด้วย sudo" : ""));
            stream.ReadTimeout = 250; stream.WriteTimeout = 500;
        }

        public byte[] Exchange(byte[] tx)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (Delay > 0) Thread.Sleep(Delay);
                try
                {
                    stream.Write(tx);
                    // ข้ามคำตอบของคำสั่งอื่นที่ค้างอยู่
                    for (int skip = 0; skip < 8; skip++)
                    {
                        var rx = stream.Read();
                        if (rx.Length == 65 && rx[1] == 0xAA && rx[2] == tx[2]) return rx;
                    }
                }
                catch (TimeoutException) { }
            }
            return null;
        }

        public void Dispose() { stream.Dispose(); }
    }
}
