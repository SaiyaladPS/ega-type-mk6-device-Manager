using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace Cmk6
{
    /// <summary>เอฟเฟกต์ที่คอมพิวเตอร์คำนวณเองแล้วส่งเป็นภาพสด ไม่ได้อยู่ในเฟิร์มแวร์</summary>
    public class LiveEffect
    {
        public string Name { get; set; }
        public string Shape { get; set; }
        public List<string> Colors { get; set; }
        public int Speed { get; set; }          // 1–10
        public int Size { get; set; }           // 1–10
        public int Brightness { get; set; }     // 0–100
        public bool Reverse { get; set; }
        public const int MaxColors = 6;

        public LiveEffect() { Name = ""; Shape = "wave"; Colors = new List<string>(); Speed = 5; Size = 5; Brightness = 100; }

        public static readonly string[][] Shapes =
        {
            new[] { "wave", "คลื่นแนวนอน" }, new[] { "rise", "คลื่นแนวตั้ง" }, new[] { "slant", "คลื่นเฉียง" }, new[] { "ring", "วงแหวนจากกลาง" },
            new[] { "spiral", "เกลียวหมุน" }, new[] { "pulse", "เปลี่ยนสีพร้อมกัน" }, new[] { "scan", "แถบวิ่งไปกลับ" }, new[] { "plasma", "พลาสมา" },
            new[] { "fire", "เปลวไฟ" }, new[] { "rain", "ฝนตก" }, new[] { "twinkle", "ดาวกะพริบ" },
            new[] { "splash", "วงกระจายเมื่อกดปุ่ม" }, new[] { "heat", "แผนที่ความร้อนการพิมพ์" },
            new[] { "bars", "เพลง: แท่งความถี่" }, new[] { "beat", "เพลง: วาบตามจังหวะ" }, new[] { "boom", "เพลง: คลื่นเบสจากกลาง" }
        };

        public bool IsMusic { get { return Shape == "bars" || Shape == "beat" || Shape == "boom"; } }

        static LiveEffect E(string name, string shape, int speed, int size, params string[] colors)
        {
            return new LiveEffect { Name = name, Shape = shape, Speed = speed, Size = size, Colors = colors.ToList() };
        }
        public static readonly LiveEffect[] Presets =
        {
            E("♪ แท่งเพลง", "bars", 5, 5, "#00FF40", "#C0FF00", "#FF8000", "#FF0000"),
            E("♪ ผับ", "beat", 5, 5, "#FF0060", "#00A0FF", "#FFC000", "#8000FF", "#00FF60"),
            E("♪ ลำโพงเบส", "boom", 6, 5, "#FF00C0", "#6000FF", "#0080FF"),
            E("แสงเหนือ", "plasma", 3, 4, "#003020", "#00FF90", "#00A0FF", "#7000FF"),
            E("เปลวไฟ", "fire", 6, 5, "#000000", "#A00000", "#FF4000", "#FFB000"),
            E("เมทริกซ์", "rain", 6, 5, "#00FF30"),
            E("ธงไทยพลิ้ว", "rise", 2, 5, "#FF0000", "#FFFFFF", "#0000FF", "#0000FF", "#FFFFFF", "#FF0000"),
            E("พระอาทิตย์ตก", "slant", 3, 4, "#FF2000", "#FF8000", "#FF0060", "#500080"),
            E("ไซเบอร์พังก์", "wave", 5, 5, "#FF00A0", "#00E0FF", "#6000FF"),
            E("หลุมดำ", "spiral", 5, 4, "#000000", "#4000FF", "#FF00FF"),
            E("ไนต์ไรเดอร์", "scan", 6, 4, "#FF0000"),
            E("ไฟไซเรน", "pulse", 9, 5, "#FF0000", "#0000FF"),
            E("ดาวเต็มฟ้า", "twinkle", 4, 5, "#FFFFFF", "#80B0FF", "#FFE0A0"),
            E("หยดน้ำสีรุ้ง", "splash", 6, 5, "#FF0000", "#FFFF00", "#00FF00", "#00FFFF", "#0000FF", "#FF00FF"),
            E("ความร้อนการพิมพ์", "heat", 4, 5, "#000030", "#0060FF", "#00FF60", "#FFFF00", "#FF0000")
        };

        public LiveEffect Copy() { var c = (LiveEffect)MemberwiseClone(); c.Colors = Colors.ToList(); return c; }

        public void Normalize()
        {
            if (!Shapes.Any(s => s[0] == Shape)) Shape = "wave";
            Colors = (Colors ?? new List<string>()).Where(c => LightState.Parse(c) != null).Take(MaxColors).ToList();
            if (Colors.Count == 0) Colors.Add("#00FF90");
            Speed = Math.Max(1, Math.Min(10, Speed)); Size = Math.Max(1, Math.Min(10, Size)); Brightness = Math.Max(0, Math.Min(100, Brightness));
        }
    }

    /// <summary>คำนวณสีของทุกปุ่ม ณ เวลาหนึ่ง การกดปุ่มเก็บในหน่วยความจำเท่านั้น ไม่บันทึกลงไฟล์</summary>
    public class LiveRenderer
    {
        struct Press { public float X, Y; public double At; public int Seq; }
        readonly Dictionary<string, double> heat = new Dictionary<string, double>();
        readonly List<Press> presses = new List<Press>();
        readonly HashSet<string> down = new HashSet<string>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        double last;
        int seq;
        readonly double[] bassPast = new double[64];       // เบสย้อนหลัง ช่องละ 1/30 วินาที
        double bassAt;
        public Func<AudioFrame> Audio = AudioListener.Shared.Get;

        public Func<double> Clock;          // เปลี่ยนได้ในการทดสอบ
        public double Now { get { return Clock != null ? Clock() : clock.Elapsed.TotalSeconds; } }

        public void Key(KeyDef k, bool isDown)
        {
            if (k.Led < 0) return;
            lock (heat)
            {
                if (!isDown) { down.Remove(k.Id); return; }
                if (!down.Add(k.Id)) return;
                double h; heat.TryGetValue(k.Id, out h);
                heat[k.Id] = Math.Min(1, h + 0.25);
                presses.Add(new Press { X = k.X + k.W / 2, Y = k.Row + 0.5f, At = Now, Seq = seq++ });
                if (presses.Count > 12) presses.RemoveAt(0);
            }
        }

        static double Frac(double v) { return v - Math.Floor(v); }
        static double Hash(int a, int b) { return Frac(Math.Sin(a * 127.1 + b * 311.7) * 43758.5453); }
        static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        static double[] Mix(double[] a, double[] b, double f) { return new[] { a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f, a[2] + (b[2] - a[2]) * f }; }
        static double[] Cycle(double[][] pal, double p) { double v = Frac(p) * pal.Length; int i = (int)v % pal.Length; return Mix(pal[i], pal[(i + 1) % pal.Length], v - Math.Floor(v)); }
        static double[] Ramp(double[][] pal, double p) { double v = Clamp(p) * (pal.Length - 1); int i = Math.Min((int)v, pal.Length - 1); return Mix(pal[i], pal[Math.Min(i + 1, pal.Length - 1)], v - i); }

        /// <summary>คืนบัฟเฟอร์ 128 LED x RGB</summary>
        public byte[] Render(LiveEffect e, double t)
        {
            var buf = new byte[LightProtocol.FrameBytes];
            var pal = e.Colors.Select(c => { var x = LightState.Parse(c).Value; return new double[] { x.R, x.G, x.B }; }).ToArray();
            double v = e.Speed / 5.0, move = t * v * 0.35 * (e.Reverse ? -1 : 1), size = e.Size / 5.0;
            Press[] hits; Dictionary<string, double> hot;
            lock (heat)
            {
                double fade = Math.Max(0, Math.Min(1, (t - last) * 0.06 * v)); last = t;
                foreach (var id in heat.Keys.ToList()) heat[id] = Math.Max(0, heat[id] - fade);
                hits = presses.ToArray();
                hot = new Dictionary<string, double>(heat);
            }

            AudioFrame sound = e.IsMusic ? Audio() : null;
            if (e.Shape == "boom")
            {
                int steps = Math.Max(0, Math.Min(bassPast.Length, (int)((t - bassAt) * 30)));
                if (t < bassAt || steps == bassPast.Length) bassAt = t; else bassAt += steps / 30.0;
                if (steps > 0)
                {
                    Array.Copy(bassPast, 0, bassPast, steps, bassPast.Length - steps);
                    for (int i = 0; i < steps; i++) bassPast[i] = sound.Bass;
                }
                else bassPast[0] = Math.Max(bassPast[0], sound.Bass);
            }

            foreach (var k in Keys6.All)
            {
                if (k.Led < 0) continue;
                double x = k.X + k.W / 2, y = k.Row + 0.5, dx = x - 7.5, dy = (y - 2.5) * 1.3, dist = Math.Sqrt(dx * dx + dy * dy), level = 1;
                double[] c;
                switch (e.Shape)
                {
                    case "rise": c = Cycle(pal, y / (5 * size) - move + 0.02 * Math.Sin(x * 0.8 - t * 3)); break;
                    case "slant": c = Cycle(pal, (x + y * 1.6) / (18 * size) - move); break;
                    case "ring": c = Cycle(pal, dist / (9 * size) - move); break;
                    case "spiral": c = Cycle(pal, Math.Atan2(dy, dx) / (2 * Math.PI) + dist / (14 * size) - move); break;
                    case "pulse": c = Cycle(pal, move); break;
                    case "scan":
                        double pos = Math.Abs(Frac(move * 0.5) * 2 - 1) * 15;
                        c = Cycle(pal, move * 0.25); level = Math.Pow(Clamp(1 - Math.Abs(x - pos) / (3.5 * size)), 1.6); break;
                    case "plasma":
                        double f = 0.45 / size;
                        c = Cycle(pal, (Math.Sin(x * f + move * 4) + Math.Sin(y * f * 1.7 - move * 3) + Math.Sin((x + y) * f * 0.7 + move * 5)) / 6 + 0.5); break;
                    case "fire":
                        double n = 0.5 + 0.25 * Math.Sin(x * 1.3 + t * v * 5) + 0.25 * Math.Sin(x * 2.9 - t * v * 7.3 + y);
                        c = Ramp(pal, y / 5 * 0.75 + n * 0.45 * size - (1 - y / 5) * 0.2); break;
                    case "rain":
                        int col = (int)x; double drop = t * v * (0.35 + 0.3 * Hash(col, 1)) + Hash(col, 2);
                        double head = Frac(e.Reverse ? -drop : drop) * 9 - 1, tail = e.Reverse ? y - head : head - y;
                        c = Cycle(pal, Hash(col, (int)Math.Floor(drop))); level = tail < 0 ? 0 : Clamp(1 - tail / (3.2 * size)); break;
                    case "twinkle":
                        double life = t * v * 0.5 + Hash(k.Led, 3); int gen = (int)Math.Floor(life);
                        c = Cycle(pal, Hash(k.Led, gen)); level = Hash(k.Led, gen + 50) < 0.12 * e.Size ? Math.Sin(Frac(life) * Math.PI) : 0; break;
                    case "splash":
                        c = new double[3];
                        foreach (var p in hits)
                        {
                            double age = (t - p.At) * v, r = age * 9, far = Math.Sqrt((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y) * 1.7);
                            double a = age < 0 ? 0 : Clamp(1 - Math.Abs(far - r) / (1.6 * size)) * Clamp(1.4 - age);
                            c = Mix(c, pal[p.Seq % pal.Length], a);
                        }
                        break;
                    case "single":      // ใช้กับตัวอย่างของโหมดในเฟิร์มแวร์เท่านั้น
                        c = pal[0]; level = 0;
                        foreach (var p in hits) if (p.X == (float)x && t >= p.At && p.Y == (float)y) { c = pal[p.Seq % pal.Length]; level = Clamp(1.3 - (t - p.At) * v); }
                        break;
                    case "bars":
                        // ปุ่มกว้าง (เช่น Space) ใช้ย่านที่ดังที่สุดที่ปุ่มครอบอยู่
                        double loud = 0;
                        for (int b = (int)k.X; b < Math.Min(AudioFrame.Columns, k.X + k.W - 0.25); b++) loud = Math.Max(loud, sound.Bands[e.Reverse ? AudioFrame.Columns - 1 - b : b]);
                        int up = 4 - k.Row;
                        c = Ramp(pal, up / 4.0); level = Clamp(loud * (0.5 + size * 0.5) * 5 - up); break;
                    case "beat": c = pal[sound.BeatCount % pal.Length]; level = Clamp(0.06 + sound.Beat * (0.5 + size * 0.5)); break;
                    case "boom":
                        double back = (e.Reverse ? 8 - dist : dist) / (0.55 * (2 + v * 5)) ;
                        c = Cycle(pal, dist / 9 - t * 0.05); level = Clamp(Math.Pow(bassPast[(int)Math.Max(0, Math.Min(bassPast.Length - 1, back * 10))], 1.5) * (0.5 + size * 0.5)); break;
                    case "heat": double h; hot.TryGetValue(k.Id, out h); c = Ramp(pal, h); break;
                    default: c = Cycle(pal, x / (15 * size) - move); break;
                }
                for (int i = 0; i < 3; i++) buf[k.Led * 3 + i] = (byte)Math.Max(0, Math.Min(255, c[i] * level * e.Brightness / 100));
            }
            return buf;
        }
    }

    /// <summary>เธรดที่ส่งภาพไฟสดไปคีย์บอร์ด ถ้าสายหลุดจะรอแล้วต่อใหม่เอง</summary>
    public class LivePlayer
    {
        public readonly LiveRenderer Renderer = new LiveRenderer();
        public Func<ILightLink> Open = () => new UsbLightLink { Delay = 0 };
        public const int TargetFps = 30;
        volatile LiveEffect effect;
        volatile bool stop;
        volatile string error;
        Thread thread;
        public int Fps;
        public int Frames;
        public volatile byte[] LastFrame;
        public volatile Func<byte[]> Source;   // ตัวสร้างภาพอื่นแทนเอฟเฟกต์
        public volatile byte[] Fixed;       // ภาพนิ่งแทนเอฟเฟกต์ (ใช้ตอนจับคู่ไฟ)

        public bool Playing { get { return thread != null; } }
        public string Error { get { return error; } }

        public void Play(LiveEffect e)
        {
            e = e.Copy(); e.Normalize();
            effect = e;
            if (thread != null) return;
            stop = false; error = null;
            thread = new Thread(Loop) { IsBackground = true, Name = "live light" };
            thread.Start();
        }

        /// <summary>หยุดและให้คีย์บอร์ดกลับไปใช้ไฟที่บันทึกไว้ในตัว</summary>
        public void Stop()
        {
            if (thread == null) return;
            stop = true;
            thread.Join(3000);
            thread = null; Fps = 0; error = null; LastFrame = null;
        }

        void Loop()
        {
            while (!stop)
            {
                try
                {
                    using (var link = Open())
                        LightProtocol.Stream(link, () =>
                        {
                            var sw = Stopwatch.StartNew();
                            int n = 0; long next = 0;
                            return () =>
                            {
                                if (stop) return null;
                                long wait = next - sw.ElapsedMilliseconds;
                                if (wait > 0) Thread.Sleep((int)wait);
                                next = Math.Max(next + 1000 / TargetFps, sw.ElapsedMilliseconds);
                                if (++n % TargetFps == 0) { Fps = (int)Math.Round(TargetFps * 1000.0 / Math.Max(1, sw.ElapsedMilliseconds)); sw.Restart(); next = 0; }
                                Frames++; error = null;
                                var source = Source;
                                return LastFrame = Fixed ?? (source != null ? source() : null) ?? Renderer.Render(effect, Renderer.Now);
                            };
                        });
                }
                catch (Exception ex)
                {
                    Fps = 0; error = (ex is AggregateException ? ex.GetBaseException() : ex).Message;
                    for (int i = 0; i < 20 && !stop; i++) Thread.Sleep(100);
                }
            }
        }
    }
}
