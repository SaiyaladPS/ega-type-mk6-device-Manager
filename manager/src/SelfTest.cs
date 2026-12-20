using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Cmk6
{
    /// <summary>ทดสอบตรรกะทั้งหมด และทดสอบผ่าน hook จริงของ Windows ด้วยปุ่ม F13–F24 ที่ไม่มีผลกับโปรแกรมอื่น</summary>
    static class SelfTest
    {
        static StringBuilder log;
        static int failed;

        static void Check(string name, object got, object want)
        {
            bool ok = Equals(got, want);
            if (!ok) failed++;
            log.AppendLine((ok ? "PASS  " : "FAIL  ") + name + (ok ? "" : "   got <" + got + "> want <" + want + ">"));
        }

        static Act A(string type, string value) { return new Act { Type = type, Value = value, Args = "" }; }

        public static Config Sample()
        {
            var c = new Config { OnlyWhenConnected = false };
            var p = new Profile { Name = "ทั่วไป", LayerKey = "CapsLock" };
            p.Base["RAlt"] = A("key", "Ctrl+C");
            p.Base["Q"] = A("macro", "M");
            p.Base["F1"] = A("run", "https://example.com/");
            p.Base["LWin"] = A("disable", "");
            p.Base["T"] = A("text", "สวัสดี");
            p.Layer["H"] = A("key", "Left");
            c.Profiles.Add(p);
            c.Profiles.Add(new Profile { Name = "เกม", Process = "game.exe" });
            c.Macros.Add(new Macro { Name = "M", Script = "key Ctrl+A\r\nwait 20\r\ndown B\r\nup B" });
            c.Macros.Add(new Macro { Name = "Loop", Script = "down W\nwait 5", Repeat = 0 });
            c.Normalize();
            return c;
        }

        public static int Run(string output, bool hook = true)
        {
            log = new StringBuilder();
            try { Logic(); Lights(); Live(); Music(); Files(); Update(); if (hook) RealHook(); }
            catch (Exception ex) { failed++; log.AppendLine("FAIL  exception " + ex); }
            log.AppendLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
            File.WriteAllText(output, log.ToString(), Encoding.UTF8);
            return failed == 0 ? 0 : 1;
        }

        static void Logic()
        {
            Check("63 keys on board", Keys6.All.Count(k => k.Row >= 0), 63);
            for (int r = 0; r < 5; r++) Check("row " + r + " is 15u", Keys6.All.Where(k => k.Row == r).Sum(k => k.W), 15f);
            foreach (var k in Keys6.All.Where(k => k.Scan != 0)) if (Keys6.FromScan(k.Scan, k.Ext) != k) Check("scan lookup " + k.Id, false, true);
            Check("RShift with extended flag", Keys6.FromScan(0x36, true).Id, "RShift");
            Check("bad combo", Keys6.ParseCombo("Ctrl+Nope"), null);

            var sent = new List<string>();
            var texts = new List<string>();
            var c = Sample();
            var e = new Engine(c)
            {
                SendKey = (k, d) => { lock (sent) sent.Add((d ? "+" : "-") + k.Id); },
                SendText = s => { lock (sent) texts.Add(s); }
            };
            Func<string, bool, bool> press = (id, d) => e.OnKey(Keys6.ById[id], d);
            Func<string> take = () => { lock (sent) { var s = string.Join(" ", sent); sent.Clear(); return s; } };

            Check("unmapped passes", press("A", true) || press("A", false), false);
            Check("combo swallowed", press("RAlt", true), true);
            press("RAlt", true);
            Check("combo release swallowed", press("RAlt", false), true);
            Check("combo + repeat + release", take(), "+LCtrl +C +C -C -LCtrl");
            Check("disable swallows", press("LWin", true) && press("LWin", false), true);
            Check("disable sends nothing", take(), "");
            press("T", true); press("T", false); Thread.Sleep(100);
            lock (sent) Check("text action", string.Join("|", texts), "สวัสดี");

            Check("layer key swallowed", press("CapsLock", true), true);
            press("H", true);
            press("CapsLock", false);
            press("H", false);
            Check("layer output released after layer key", take(), "+Left -Left");
            Check("H normal again", press("H", true) || press("H", false), false);

            press("Q", true); press("Q", false); Thread.Sleep(250);
            Check("macro", take(), "+LCtrl +A -A -LCtrl +B -B");
            e.Mutate(() => c.Profiles[0].Base["Q"] = A("macro", "Loop"));
            press("Q", true); Thread.Sleep(120); press("Q", false); Thread.Sleep(120);
            var loop = take();
            Check("hold loop repeats", loop.Split(' ').Count(x => x == "+W") > 1, true);
            Check("hold loop releases key", loop.EndsWith("-W"), true);
            Thread.Sleep(60);
            Check("hold loop stopped", take(), "");

            press("RAlt", true); take();
            e.Use(c.Find("เกม"));
            Check("profile switch releases held output", take(), "-C -LCtrl");
            Check("old key-up still swallowed", press("RAlt", false), true);
            Check("new profile passes key", press("RAlt", true) || press("RAlt", false), false);
            e.Use(c.Find("ทั่วไป")); take();

            int toggles = 0;
            e.EnabledChanged = () => toggles++;
            press("LCtrl", true); press("LAlt", true); press("F12", true); press("F12", false);
            Check("emergency off", c.Enabled, false);
            Check("off passes mapped key", press("RAlt", true) || press("RAlt", false), false);
            press("F12", true); press("F12", false); press("LAlt", false); press("LCtrl", false);
            Check("emergency on again", c.Enabled && toggles == 2, true);

            e.SetState(suspended: true);
            Check("suspended passes", press("RAlt", true) || press("RAlt", false), false);
            e.SetState(suspended: false);
            c.OnlyWhenConnected = true; e.SetState(connected: false);
            Check("disconnected passes", press("RAlt", true) || press("RAlt", false), false);
            e.SetState(connected: true);

            string got = "";
            e.Capture((k, d) => got += (d ? "+" : "-") + k.Id);
            Check("capture swallows", press("A", true) && press("A", false), true);
            e.Capture(null);
            Check("capture reports", got, "+A-A");

            string err;
            Check("macro error line", MacroScript.Parse("key A\nfoo", out err) == null && err.Contains("2"), true);
            Check("device bt", Devices.ModeOf(@"\\?\HID#{00001124-0000-1000-8000-00805f9b34fb}_VID&000204e8_PID&7021&Col01#a"), "bt");
            Check("device usb", Devices.ModeOf(@"\\?\HID#VID_5566&PID_0008&MI_00&Col01#8"), "usb");
            Check("device other", Devices.ModeOf(@"\\?\ACPI#FUJ7401#4"), null);
        }

        /// <summary>คีย์บอร์ดจำลอง: ตรวจ checksum และเก็บค่าตามที่เฟิร์มแวร์ทำ</summary>
        static string Hex(IEnumerable<byte> b) { return string.Join(" ", b.Select(x => x.ToString("X2"))); }

        static void Lights()
        {
            Check("63 unique LEDs", Keys6.All.Where(k => k.Led >= 0).Select(k => k.Led).Distinct().Count(), 63);
            Check("LED anchors", string.Join(",", new[] { "Esc", "Backspace", "Enter", "Up", "RShift", "Space", "Right", "Fn" }.Select(i => Keys6.ById[i].Led)), "0,79,81,94,76,35,101,77");
            Check("22 effects + custom", LightMode.All.Length, 23);

            var b = new FakeBoard();
            var s = LightProtocol.Read(b);
            Check("read state", s.Mode + "," + s.Brightness + "," + s.Speed + "," + s.Colorful, "6,80,3,True");
            Check("read changes nothing", Hex(b.Log), "01 05 02");

            b.Log.Clear();
            LightProtocol.Write(b, new LightState { Mode = 3, Brightness = 55, Speed = 4, Colorful = false, Color = "#FF8001" }, null);
            Check("write sequence", Hex(b.Log), "01 05 06 05 02");
            Check("write bytes", Hex(b.State.Skip(11).Take(9)), "03 37 00 00 00 00 FF 80 01");
            Check("other settings preserved", b.State[26] == 1 && b.State[29] == 0x64, true);
            LightProtocol.Write(b, new LightState { Mode = 1, Colorful = false }, null);
            Check("mode without colour choice stays colourful", b.State[15], (byte)1);

            b.Log.Clear();
            LightProtocol.Write(b, new LightState { Mode = 0 }, k => k.Id == "Right" ? System.Drawing.Color.FromArgb(1, 2, 3) : k.Id == "Esc" ? System.Drawing.Color.Red : System.Drawing.Color.Black);
            Check("per-key sequence", Hex(b.Log), "01 05 06 05 02 01 0B 0B 0B 0B 0B 0B 0B 02 01 05 02 01 DD DD DD DD DD DD DD 02");
            Check("live copy matches", b.Live.SequenceEqual(b.Leds), true);
            Check("per-key leaves mode 0 first so new colours load", b.Modes.Last(), (byte)3);
            Check("per-key mode has rainbow off", b.State[11] + "," + b.State[15], "0,0");
            Check("per-key bytes", Hex(b.Leds.Take(3)) + "|" + Hex(b.Leds.Skip(303).Take(3)) + "|" + b.Leds.Count(x => x != 0), "FF 00 00|01 02 03|4");

            var m = new LedMapper();
            int first = m.Current;
            Check("mapper lights one LED", m.Frame()[first * 3] + "," + m.Frame().Count(x => x == 255), "255,3");
            m.Assign("Right"); Check("mapper rejects a repeated key", m.Assign("Right"), false);
            m.Back(); Check("mapper back", m.Current, first);
            var right = new LedMapper(); while (!right.Done) right.Assign(Keys6.DefaultLeds.First(e => e.Value == right.Current).Key);
            Check("matching a normal board keeps the default map", right.Step + "," + right.Map().All(e => e.Value == Keys6.DefaultLeds[e.Key]), "63,True");
            // บอร์ดสมมุติที่เรียงกลับด้าน
            var ids = Keys6.DefaultLeds.Keys.ToList();
            var rev = ids.Select((id, i) => new { id, led = Keys6.DefaultLeds[ids[ids.Count - 1 - i]] }).ToDictionary(x => x.id, x => x.led);
            while (!m.Done) m.Assign(rev.First(e => e.Value == m.Current).Key);
            var map = m.Map();
            Check("mapper learns a different board", ids.Count(id => map[id] == rev[id]), 63);
            Check("stored and live maps are separate", Keys6.ById["Esc"].Led + "," + Config.Parse(new Config { StoredLedMap = map, PaintLive = true }.ToJson()).StoredLedMap["Esc"], "0,77");
            var half = LightProtocol.KeyFrame(k => k.Id == "1" ? System.Drawing.Color.FromArgb(200, 0, 0) : System.Drawing.Color.Black, k => k.Led, 50);
            Check("live paint frame", half[21] + "," + half.Count(x => x != 0), "100,1");
            Check("LED map survives saving", Config.Parse(new Config { LedMap = map }.ToJson()).LedMap["Esc"], 77);
            try
            {
                Keys6.ApplyLeds(null, map);
                LightProtocol.Write(b, new LightState { Mode = 0 }, k => k.Id == "Esc" ? System.Drawing.Color.Red : System.Drawing.Color.Black);
                Check("colour follows the learned map", b.Leds[77 * 3] + "," + b.Leds.Count(x => x != 0), "255,1");
            }
            finally { Keys6.ApplyLeds(null, null); }
            var part = new LedMapper(); int skipped = part.Current; part.Skip(); int given = part.Current;
            var other = Keys6.DefaultLeds.First(e => e.Value != skipped && e.Value != given).Key; part.Assign(other);
            Check("unseen key is never double-mapped", part.Map()[other] == given && part.Map()[Keys6.DefaultLeds.First(e => e.Value == skipped).Key] == -1 && part.Map()[Keys6.DefaultLeds.First(e => e.Value == given).Key] == -1, true);

            b.Log.Clear(); b.Modes.Clear(); b.State[11] = 6;
            LightProtocol.Write(b, new LightState { Mode = 6 }, null);
            Check("same mode is reloaded", string.Join(",", b.Modes), "3,6");
            b.Log.Clear(); b.Refuse = 6;
            bool threw = false;
            try { LightProtocol.Write(b, new LightState(), null); } catch (IOException) { threw = true; }
            Check("failure reported and session closed", threw && b.Log.Last() == 2, true);
            b.Refuse = 0; b.State[11] = 200; b.Log.Clear(); threw = false;
            try { LightProtocol.Write(b, new LightState(), null); } catch (IOException) { threw = true; }
            Check("unknown format is never written", threw && !b.Log.Contains(6), true);
        }

        static void Live()
        {
            var r = new LiveRenderer();
            r.Audio = () => new AudioFrame();
            foreach (var e in LiveEffect.Presets.Where(e => !e.IsMusic))
            {
                e.Normalize();
                r.Key(Keys6.ById["G"], true); r.Key(Keys6.ById["G"], false);
                var a = r.Render(e, r.Now + 0.3); var b = r.Render(e, r.Now + 1.1);
                Check("live effect lights and moves: " + e.Shape, a.Any(x => x > 0) && !a.SequenceEqual(b), true);
            }
            foreach (var s in LiveEffect.Shapes)
                for (int i = 0; i < 40; i++) r.Render(new LiveEffect { Shape = s[0], Size = 1 + i % 10, Speed = 10, Reverse = i % 2 == 1, Colors = { "#FFFFFF" } }, i * 1.7);
            var dark = LiveEffect.Presets.First(e => !e.IsMusic).Copy(); dark.Brightness = 0;
            Check("brightness 0 is dark", r.Render(dark, 5).All(x => x == 0), true);

            foreach (var mode in LightMode.All.Where(x => x.Id != 0))
                foreach (bool many in new[] { true, false })
                {
                    var pv = new LightPreview();
                    var ls = new LightState { Mode = mode.Id, Colorful = many, Color = "#FF0000" };
                    double now = 5; pv.Clock = () => now;
                    var shots = Enumerable.Range(0, 30).Select(i => { now = 5 + i * 0.1; return pv.Frame(ls, now); }).ToList();
                    bool moves = shots.Any(f => !f.SequenceEqual(shots[0])), lit = shots.Any(f => f.Any(x => x > 0));
                    bool pure = many || !mode.Color || shots.All(f => !f.Where((x, i) => i % 3 != 0).Any(x => x > 0));
                    bool still = mode.Id == 2 || mode.Id == 3 && !many;
                    Check("preview " + mode + (many ? " multi" : " one colour"), lit + "," + (moves != still) + "," + pure, "True,True,True");
                }
            Check("preview respects brightness", new LightPreview().Frame(new LightState { Mode = 6, Brightness = 0 }, 1).All(x => x == 0), true);
            Check("preview shows direction", new LightPreview().Frame(new LightState { Mode = 6 }, 1).SequenceEqual(new LightPreview().Frame(new LightState { Mode = 6, Direction = 1 }, 1)), false);

            var board = new FakeBoard();
            var before = board.State.Skip(10).Take(17).ToArray();
            var p = new LivePlayer { Open = () => board };
            p.Play(LiveEffect.Presets.First(e => !e.IsMusic)); Thread.Sleep(400); p.Stop();
            var log = board.Log.Select(x => x.ToString("X2")).ToList();
            Check("every live frame is committed", string.Join(" ", log.Take(9)), "01 DD DD DD DD DD DD DD 02");
            Check("live ends by restoring the saved light", string.Join(" ", log.Skip(log.Count - 5)) + "," + before.SequenceEqual(board.State.Skip(10).Take(17)), "01 05 06 06 02,True");
            var palettes = new List<string>();
            foreach (int r3 in new[] { 0, 64, 128, 192, 255 }) foreach (int g2 in new[] { 0, 64, 128, 192, 255 }) foreach (int b3 in new[] { 0, 64, 128, 192, 255 })
                    {
                        Theme.Set(System.Drawing.Color.FromArgb(r3, g2, b3));
                        if (new[] { Theme.Bg, Theme.Panel, Theme.Field }.Any(x => Theme.Contrast(Theme.Text, x) < 4.2) || Theme.Contrast(Theme.Dim, Theme.Panel) < 2.9 || Theme.Contrast(Theme.Accent, Theme.Bg) < 2.9 || Theme.Contrast(Theme.Warn, Theme.Panel) < 2.9) palettes.Add(LightState.ToHex(Theme.Bg));
                    }
            Theme.Set(LightState.Parse(Theme.DefaultBg).Value);
            Check("text readable on 125 backgrounds", string.Join(" ", palettes), "");
            using (var wide = new System.Drawing.Bitmap(400, 100))
            {
                using (var gg = System.Drawing.Graphics.FromImage(wide)) { gg.Clear(System.Drawing.Color.Red); gg.FillRectangle(System.Drawing.Brushes.Blue, 150, 0, 100, 100); }
                using (var crop = MainForm.Cover(wide, 50, 50)) Check("image is centre-cropped without stretching", crop.Width + "x" + crop.Height + " " + LightState.ToHex(crop.GetPixel(4, 25)) + " " + LightState.ToHex(crop.GetPixel(45, 25)), "50x50 #0000FF #0000FF");
            }
            var bgc = Config.Parse("{\"BgColor\":\"oops\",\"BgFade\":500,\"PanelOpacity\":1}");
            Check("background settings cleaned", bgc.BgColor + "," + bgc.BgFade + "," + bgc.PanelOpacity, "#181A1F,90,20");
            var three = new List<int> { 2, 6, 19 }; var rr = new Random(1);
            Check("rotation in order wraps", string.Join(",", new[] { 2, 6, 19, 0, 10 }.Select(i => LightRotation.Next(three, i, false, rr))), "6,19,2,2,19");
            Check("random rotation never repeats", Enumerable.Range(0, 50).All(i => { int n = LightRotation.Next(three, 6, true, rr); return n == 2 || n == 19; }), true);
            Check("rotation with one mode stays", LightRotation.Next(new List<int> { 6 }, 6, false, rr), 6);
            var rc = Config.Parse("{\"RotateMinutes\":0,\"RotateModes\":[99,0,6,6]}");
            Check("rotation settings cleaned", rc.RotateMinutes + "," + string.Join(",", rc.RotateModes), "1,6");
            Check("old config gets rotation defaults", Config.Parse("{}").RotateMinutes + "," + Config.Parse("{}").RotateModes.Count + "," + Config.Parse("{}").RotateOn, "5,18,False");
            var board2 = new FakeBoard(); var pv2 = new LightPreview(); var st2 = new LightState { Mode = 21 };
            var p2 = new LivePlayer { Open = () => board2, Source = () => pv2.Frame(st2, pv2.Now) };
            p2.Play(LiveEffect.Presets.First(e => !e.IsMusic)); Thread.Sleep(1200); var shown = p2.LastFrame; p2.Stop();
            Check("keyboard shows the on-screen preview", p2.Frames > 10 && shown.Any(x => x > 0) && board2.Live.Any(x => x > 0), true);
            Check("live never writes per-key memory", board.Log.Contains(0x0B), false);
        }

        static float[] Tone(double hz, double amp) { return Enumerable.Range(0, AudioAnalyzer.Window).Select(i => (float)(amp * Math.Sin(2 * Math.PI * hz * i / 48000))).ToArray(); }
        static int Loudest(double hz) { var b = AudioAnalyzer.Spectrum(Tone(hz, 0.3), 48000); return Array.IndexOf(b, b.Max()); }

        static void Music()
        {
            Check("tones land left to right", string.Join(",", new[] { 100.0, 1000, 8000 }.Select(Loudest)), "2,8,13");

            var a = new AudioAnalyzer();
            AudioFrame f = null;
            for (int i = 0; i < 50; i++) f = a.Next(null, 48000, 0.02);
            Check("silence is dark", f.Bands.Max() == 0 && f.BeatCount == 0, true);
            foreach (double amp in new[] { 0.02, 0.5 })     // เพลงเบาหรือดังต้องเห็นจังหวะเท่ากัน
            {
                a = new AudioAnalyzer();
                for (int i = 0; i < 200; i++) f = a.Next(i % 25 < 5 ? Tone(80, amp) : Tone(3000, amp / 20), 48000, 0.02);   // กระเดื่องทุก 0.5 วินาที 4 วินาที
                Check("120 bpm kick gives 8 beats at volume " + amp, f.BeatCount, 8);
            }

            var snd = new AudioFrame(); snd.Bands[1] = 1; snd.Beat = 1; snd.Bass = 1;
            var r = new LiveRenderer { Audio = () => snd };
            Func<string, byte[]> draw = s => { var e = LiveEffect.Presets.First(x => x.Shape == s).Copy(); byte[] o = null; for (int i = 1; i <= 40; i++) o = r.Render(e, i / 30.0); return o; };
            Func<byte[], string, int> lum = (b, id) => { int l = Keys6.ById[id].Led * 3; return b[l] + b[l + 1] + b[l + 2]; };
            var bars = draw("bars");
            Check("bar rises in its own column only", lum(bars, "1") > 0 && lum(bars, "9") == 0, true);
            Check("beat flash lights board", lum(draw("beat"), "Fn") > 200, true);
            Check("bass wave reaches edges", lum(draw("boom"), "Esc") > 100, true);
            snd = new AudioFrame();
            Check("bars go dark when quiet", draw("bars").All(x => x == 0), true);
        }

        static void Update()
        {
            Check("release tag parsed", Updates.ParseTag(Updates.Page + "/tag/v1.2.10"), new Version(1, 2, 10));
            Check("no release or odd tag ignored", Updates.ParseTag(Updates.Page) == null && Updates.ParseTag(null) == null && Updates.ParseTag(Updates.Page + "/tag/v1.2-beta") == null, true);
            Check("1.0.10 is newer than 1.0.9", new Version("1.0.10") > new Version("1.0.9"), true);
            string h = new string('a', 64), name = Updates.SetupName(new Version(1, 2, 3));
            Check("checksum found by exact name", Updates.FindHash(new string('b', 64) + "  x-" + name + "\n" + h + "  " + name + "\n", name), h);
            Check("missing checksum refused", Updates.FindHash("<html>", name), null);
        }

        static void Files()
        {
            string dir = Path.Combine(Path.GetTempPath(), "cmk6-test-" + Guid.NewGuid().ToString("N")), f = Path.Combine(dir, "config.json"), warn;
            try
            {
                Check("missing file gives default", Config.Load(f, out warn).Profiles.Count == 1 && warn == null, true);
                var c = Sample();
                c.Save(f); c.Save(f);
                Check("save/load round trip", Config.Load(f, out warn).ToJson(), c.ToJson());
                File.WriteAllText(f, "{broken");
                Config.Load(f, out warn);
                Check("broken file reported and kept", warn != null && Directory.GetFiles(dir, "*.broken-*").Length == 1, true);
                var odd = Config.Parse("{\"Profiles\":[{\"Name\":\"x\",\"Base\":{\"Nope\":{\"Type\":\"key\",\"Value\":\"A\"},\"a\":{\"Type\":\"key\",\"Value\":\"B\"},\"B\":null}}]}");
                Check("invalid entries dropped", string.Join(",", odd.Profiles[0].Base.Keys), "A");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        /// <summary>F20 -> F21 ผ่าน SetWindowsHookEx/SendInput จริง</summary>
        static void RealHook()
        {
            var c = new Config { OnlyWhenConnected = false };
            var p = new Profile { Name = "t" };
            p.Base["F20"] = A("key", "F21");
            c.Profiles.Add(p); c.Normalize();
            var seen = new List<string>();
            var lat = new List<double>();
            using (var h = new Hook(new Engine(c)))
            {
                Check("hook installed", h.InstallError, null);
                h.AcceptInjected = true;
                h.OwnKeySeen = (vk, d) => { lock (seen) seen.Add((d ? "+" : "-") + vk.ToString("X2")); };
                var sw = System.Diagnostics.Stopwatch.StartNew();
                foreach (var d in new[] { true, false })
                {
                    sw.Restart();
                    Native.SendKey(Keys6.ById["F20"], d, IntPtr.Zero);
                    lat.Add(sw.Elapsed.TotalMilliseconds);
                }
                Thread.Sleep(300);
                lock (seen) seen.Add("|");
                var got = new List<string>();
                h.Capture = k => { lock (seen) if (k.Id == "F20") got.Add(k.Id); };
                foreach (var d in new[] { true, true, false }) Native.SendKey(Keys6.ById["F20"], d, IntPtr.Zero);
                Thread.Sleep(200);
                h.Capture = null;
                lock (seen) Check("capture swallows the key once", string.Join(" ", got) + seen.Last(), "F20|");
            }
            lock (seen) Check("F20 -> F21 through Windows", string.Join(" ", seen), "+84 -84 |");
            log.AppendLine("info  injected key round trip " + lat.Max().ToString("0.0") + " ms");
            log.AppendLine("info  CMK6 now: " + (Devices.Current() ?? "not found"));
        }
    }
}
