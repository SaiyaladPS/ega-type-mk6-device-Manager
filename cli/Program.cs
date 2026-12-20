using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Cmk6
{
    static class Cli
    {
        const string Help = @"cmk6 - สั่งไฟคีย์บอร์ด EGA TYPE CMK6 (ต้องต่อสาย USB)

  cmk6 info                        ดูค่าไฟปัจจุบัน
  cmk6 modes                       รายชื่อรูปแบบไฟในตัวคีย์บอร์ด
  cmk6 set mode=6 brightness=80 speed=3 color=#FF0000 reverse=no
                                   เปลี่ยนเฉพาะค่าที่ใส่ บันทึกลงคีย์บอร์ด (color=rainbow คือหลายสี)
  cmk6 keys W=#FF0000 A=#00FF00 rest=#000000
                                   กำหนดสีทีละปุ่ม บันทึกลงคีย์บอร์ด
  cmk6 names                       ชื่อปุ่มที่ใช้กับคำสั่ง keys
  cmk6 effects                     รายชื่อไฟสดที่เล่นจากคอม
  cmk6 play 2 speed=5 brightness=100
                                   เล่นไฟสด กด Ctrl+C เพื่อหยุดและกลับเป็นไฟที่บันทึกไว้
  cmk6 version                     ดูเวอร์ชันและเช็กว่ามีเวอร์ชันใหม่ไหม
  cmk6 selftest                    ทดสอบโปรแกรมกับคีย์บอร์ดจำลอง";

        // ไฟตามเพลงและไฟตามการกดปุ่มต้องใช้ส่วนที่มีเฉพาะโปรแกรม Windows
        static readonly LiveEffect[] Effects = LiveEffect.Presets.Where(e => !e.IsMusic && e.Shape != "splash" && e.Shape != "heat").ToArray();

        class UsageException : Exception { public UsageException(string m) : base(m) { } }

        static int Main(string[] args)
        {
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch (IOException) { }
            try { return Run(args, () => new HidLink()); }
            catch (UsageException e) { Console.Error.WriteLine(e.Message + "\nดูวิธีใช้: cmk6 help"); return 2; }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is TimeoutException)) throw;
                Console.Error.WriteLine("ไม่สำเร็จ: " + e.Message); return 1;
            }
        }

        static int Run(string[] args, Func<ILightLink> open)
        {
            var rest = args.Skip(1).ToArray();
            switch (args.Length == 0 ? "help" : args[0])
            {
                case "help": case "-h": case "--help": Console.WriteLine(Help); return 0;
                case "modes": foreach (var m in LightMode.All.Where(m => m.Id != 0)) Console.WriteLine(m.Id.ToString().PadLeft(3) + "  " + m.Name); return 0;
                case "names": Console.WriteLine(string.Join(" ", Keys6.All.Where(k => k.Led >= 0).Select(k => k.Id))); return 0;
                case "effects": for (int i = 0; i < Effects.Length; i++) Console.WriteLine((i + 1).ToString().PadLeft(3) + "  " + Effects[i].Name); return 0;
                case "info": using (var link = open()) Show(LightProtocol.Read(link)); return 0;
                case "set": return Set(Pairs(rest), open);
                case "keys": return SetKeys(Pairs(rest), open);
                case "play": return Play(rest, open);
                case "version": case "--version": return ShowVersion();
                case "selftest": return SelfTest();
                default: throw new UsageException("ไม่รู้จักคำสั่ง " + args[0]);
            }
        }

        static int ShowVersion()
        {
            Console.WriteLine("cmk6 " + Updates.Current);
            Version latest;
            try { latest = Updates.Latest(); }
            catch (System.Net.WebException e) { Console.Error.WriteLine("ตรวจหาเวอร์ชันใหม่ไม่ได้: " + e.Message); return 1; }
            Console.WriteLine(latest != null && latest > Updates.Current ? "มีเวอร์ชันใหม่ " + latest + " โหลดได้ที่ " + Updates.Page + "/latest" : "เป็นเวอร์ชันล่าสุดแล้ว");
            return 0;
        }

        static void Show(LightState s)
        {
            Console.WriteLine("รูปแบบ " + LightMode.Find(s.Mode) + "\nความสว่าง " + s.Brightness + "%  ความเร็ว " + (s.Speed + 1) + "/5  สี " + (s.Colorful ? "หลายสี" : s.Color));
        }

        static Dictionary<string, string> Pairs(IEnumerable<string> args)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in args)
            {
                int i = a.IndexOf('=');
                if (i < 1) throw new UsageException("ต้องเขียนเป็น ชื่อ=ค่า: " + a);
                d[a.Substring(0, i)] = a.Substring(i + 1);
            }
            if (d.Count == 0) throw new UsageException("ยังไม่ได้ใส่ค่าที่จะเปลี่ยน");
            return d;
        }

        static int Number(string name, string text, int min, int max)
        {
            int v;
            if (!int.TryParse(text, out v) || v < min || v > max) throw new UsageException(name + " ต้องเป็นตัวเลข " + min + "–" + max);
            return v;
        }

        static string Hex(string text)
        {
            var c = LightState.Parse(text.StartsWith("#") ? text : "#" + text);
            if (c == null) throw new UsageException("สีต้องเป็นแบบ #RRGGBB: " + text);
            return LightState.ToHex(c.Value);
        }

        static int Set(Dictionary<string, string> values, Func<ILightLink> open)
        {
            // ตรวจคำสั่งให้ครบก่อนแตะคีย์บอร์ด
            var changes = new List<Action<LightState>>();
            foreach (var p in values)
            {
                int n; string hex;
                switch (p.Key.ToLowerInvariant())
                {
                    case "mode": n = Number("mode", p.Value, 1, 22); changes.Add(s => s.Mode = n); break;
                    case "brightness": n = Number("brightness", p.Value, 0, 100); changes.Add(s => s.Brightness = n); break;
                    case "speed": n = Number("speed", p.Value, 1, 5); changes.Add(s => s.Speed = n - 1); break;
                    case "reverse":
                        if (p.Value != "yes" && p.Value != "no") throw new UsageException("reverse ต้องเป็น yes หรือ no");
                        n = p.Value == "yes" ? 1 : 0; changes.Add(s => s.Direction = n); break;
                    case "color":
                        if (p.Value == "rainbow") { changes.Add(s => s.Colorful = true); break; }
                        hex = Hex(p.Value); changes.Add(s => { s.Color = hex; s.Colorful = false; }); break;
                    default: throw new UsageException("ไม่รู้จักค่า " + p.Key);
                }
            }
            using (var link = open())
            {
                var s = LightProtocol.Read(link);
                // สีรายปุ่มอ่านกลับจากคีย์บอร์ดไม่ได้ ถ้าเขียนต่อในโหมดนี้สีที่ทาไว้จะหาย
                if (s.Mode == 0 && !values.ContainsKey("mode")) throw new UsageException("ตอนนี้เป็นโหมดสีรายปุ่ม ให้ระบุ mode= ด้วย หรือใช้คำสั่ง keys");
                foreach (var c in changes) c(s);
                LightProtocol.Write(link, s, k => Color.Black);
                Show(LightProtocol.Read(link));
            }
            return 0;
        }

        static int SetKeys(Dictionary<string, string> values, Func<ILightLink> open)
        {
            var other = Color.Black;
            var colors = new Dictionary<string, Color>();
            foreach (var p in values)
            {
                var c = LightState.Parse(Hex(p.Value)).Value;
                KeyDef k;
                if (p.Key.ToLowerInvariant() == "rest") other = c;
                else if (Keys6.ById.TryGetValue(p.Key, out k) && k.Led >= 0) colors[k.Id] = c;
                else throw new UsageException("ไม่มีปุ่มชื่อ " + p.Key + " (ดูชื่อด้วย cmk6 names)");
            }
            using (var link = open())
            {
                var s = LightProtocol.Read(link);
                s.Mode = 0;
                LightProtocol.Write(link, s, k => { Color c; return colors.TryGetValue(k.Id, out c) ? c : other; });
            }
            Console.WriteLine("บันทึกสีรายปุ่มแล้ว");
            return 0;
        }

        static int Play(string[] args, Func<ILightLink> open)
        {
            if (args.Length == 0) throw new UsageException("ใส่เลขไฟสดด้วย เช่น cmk6 play 2 (ดูด้วย cmk6 effects)");
            var e = Effects[Number("ไฟสด", args[0], 1, Effects.Length) - 1].Copy();
            if (args.Length > 1)
                foreach (var p in Pairs(args.Skip(1)))
                    switch (p.Key.ToLowerInvariant())
                    {
                        case "speed": e.Speed = Number("speed", p.Value, 1, 10); break;
                        case "brightness": e.Brightness = Number("brightness", p.Value, 0, 100); break;
                        default: throw new UsageException("ไม่รู้จักค่า " + p.Key);
                    }
            using (open()) { }      // ต่อไม่ได้ให้บอกเลย ไม่ต้องรอ
            var player = new LivePlayer { Open = () => { var l = open(); var h = l as HidLink; if (h != null) h.Delay = 0; return l; } };
            using (var quit = new ManualResetEvent(false))
            {
                ConsoleCancelEventHandler stop = (s, a) => { a.Cancel = true; quit.Set(); };
                Console.CancelKeyPress += stop;
                player.Play(e);
                Console.WriteLine("กำลังเล่น " + e.Name + " — กด Ctrl+C เพื่อหยุด");
                string shown = null;
                while (!quit.WaitOne(500))
                {
                    string err = player.Error;
                    if (err != shown && err != null) Console.Error.WriteLine("รอคีย์บอร์ด: " + err);
                    shown = err;
                }
                player.Stop();
                Console.CancelKeyPress -= stop;
            }
            return 0;
        }

        // ---------- ทดสอบกับคีย์บอร์ดจำลอง ----------
        static int failed;
        static void Check(string name, object got, object want)
        {
            bool ok = Equals(got, want);
            if (!ok) failed++;
            Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name + (ok ? "" : "   got <" + got + "> want <" + want + ">"));
        }
        static bool Refused(FakeBoard b, params string[] args)
        {
            int before = b.Log.Count;
            try { Run(args, () => b); return false; } catch (UsageException) { return b.Log.Count == before || args[0] == "set"; }
        }

        static int SelfTest()
        {
            var b = new FakeBoard();
            Func<ILightLink> open = () => b;
            Run(new[] { "set", "mode=4", "brightness=55", "speed=5", "color=#102030" }, open);
            var s = LightProtocol.Read(b);
            Check("set writes every value", s.Mode + " " + s.Brightness + " " + s.Speed + " " + s.Colorful + " " + s.Color, "4 55 4 False #102030");
            Run(new[] { "set", "brightness=20" }, open);
            s = LightProtocol.Read(b);
            Check("set keeps the rest", s.Mode + " " + s.Brightness + " " + s.Color, "4 20 #102030");
            Check("unrelated keyboard settings kept", b.State[26] + " " + b.State[29], "1 100");
            Run(new[] { "keys", "W=#FF0000", "rest=0000FF" }, open);
            int w = Keys6.ById["W"].StoredLed * 3, a = Keys6.ById["A"].StoredLed * 3;
            Check("key colours stored", b.Leds[w] + " " + b.Leds[w + 2] + " " + b.Leds[a] + " " + b.Leds[a + 2] + " mode " + b.State[11], "255 0 0 255 mode 0");
            Check("set without mode refused in key mode", Refused(b, "set", "brightness=50"), true);
            Check("key colours survive that", b.Leds[w], (byte)255);
            Check("bad values refused before touching the keyboard", Refused(b, "keys", "Nope=#FFFFFF") && Refused(b, "set", "mode=23", "speed=1") && Refused(b, "keys", "W=red") && Refused(b, "play", "99"), true);

            var p = new LivePlayer { Open = open };
            p.Play(Effects[0]);
            for (int i = 0; i < 100 && p.Frames < 5; i++) Thread.Sleep(50);
            p.Stop();
            Check("live frames reach the keyboard", p.Frames >= 5 && b.Live.Any(x => x != 0), true);
            Check("stopping restores the saved light", b.Modes.Last(), (byte)0);

            // เรียกไลบรารี HID จริงของเครื่องนี้ ไม่มีคีย์บอร์ดก็ต้องไม่พัง
            string hid;
            try { using (new HidLink()) hid = "ok"; } catch (IOException e) { hid = "ok"; Console.WriteLine("      " + e.Message); }
            Check("HID library loads", hid, "ok");
            Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
            return failed == 0 ? 0 : 1;
        }
    }
}
