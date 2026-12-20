using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Cmk6
{
    /// <summary>เช็กเวอร์ชันล่าสุดจากหน้า Releases ของ GitHub ไม่ส่งข้อมูลใดของผู้ใช้ออกไป</summary>
    public static class Updates
    {
        public const string Page = "https://github.com/SaiyaladPS/ega-type-mk6-device-Manager/releases";

        /// <summary>0.0.0 = build เองในเครื่อง ไม่ใช่ตัวที่ออก Releases</summary>
        public static Version Current { get { var v = Assembly.GetExecutingAssembly().GetName().Version; return new Version(v.Major, v.Minor, v.Build); } }
        public static bool IsDev { get { return Current == new Version(0, 0, 0); } }

        static HttpWebRequest Request(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2: .NET รุ่นเก่าไม่เปิดให้เอง
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "CMK6-Manager"; r.Timeout = r.ReadWriteTimeout = 15000;
            return r;
        }

        /// <summary>อ่านเลขจาก ".../releases/tag/v1.2.3" คืน null ถ้ายังไม่มี release</summary>
        public static Version ParseTag(string location)
        {
            var m = Regex.Match(location ?? "", @"/releases/tag/v(\d{1,9}\.\d{1,9}\.\d{1,9})$");
            return m.Success ? new Version(m.Groups[1].Value) : null;
        }

        /// <summary>เวอร์ชันล่าสุด หรือ null ถ้ายังไม่เคยออก (ใช้หน้าเว็บที่ส่งต่อไปแท็กล่าสุด จึงไม่ติดโควตา API)</summary>
        public static Version Latest()
        {
            var r = Request(Page + "/latest");
            r.AllowAutoRedirect = false;
            using (var a = (HttpWebResponse)r.GetResponse()) return ParseTag(a.Headers["Location"]);
        }

        public static string SetupName(Version v) { return "CMK6-Manager-" + v + "-windows-setup.exe"; }

        /// <summary>หาแฮชของไฟล์ในรายการแบบ sha256sum</summary>
        public static string FindHash(string sums, string file)
        {
            return sums.Split('\n').Select(l => Regex.Match(l.Trim(), @"^([0-9a-fA-F]{64}) [ *](.+)$")).Where(m => m.Success && m.Groups[2].Value == file).Select(m => m.Groups[1].Value.ToLowerInvariant()).FirstOrDefault();
        }

        public static string HashOf(string path)
        {
            using (var s = File.OpenRead(path)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>โหลดตัวติดตั้งและตรวจว่าไฟล์ครบถ้วนก่อนคืนที่อยู่ไฟล์</summary>
        public static string Download(Version v, string folder, Action<int> percent)
        {
            string name = SetupName(v), from = Page + "/download/v" + v + "/", path = Path.Combine(folder, name), want;
            using (var a = Request(from + "SHA256SUMS.txt").GetResponse()) using (var t = new StreamReader(a.GetResponseStream())) want = FindHash(t.ReadToEnd(), name);
            if (want == null) throw new IOException("release นี้ไม่มีตัวติดตั้งสำหรับ Windows");
            Directory.CreateDirectory(folder);
            using (var a = Request(from + name).GetResponse())
            using (var s = a.GetResponseStream())
            using (var f = File.Create(path))
            {
                var buf = new byte[65536]; int n; long got = 0;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) { f.Write(buf, 0, n); got += n; if (a.ContentLength > 0) percent((int)(got * 100 / a.ContentLength)); }
            }
            if (HashOf(path) != want) { File.Delete(path); throw new IOException("ไฟล์ที่โหลดมาไม่สมบูรณ์ ลองใหม่อีกครั้ง"); }
            return path;
        }
    }
}
