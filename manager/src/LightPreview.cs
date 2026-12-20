using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Cmk6
{
    /// <summary>ตัวอย่างบนจอของเอฟเฟกต์ในเฟิร์มแวร์ วาดเลียนแบบตามชื่อโหมด จึงไม่ตรงกับของจริงทุกจังหวะ</summary>
    public class LightPreview
    {
        static readonly string[] Rainbow = { "#FF0000", "#FFFF00", "#00FF00", "#00FFFF", "#0000FF", "#FF00FF" };
        static readonly string[] Shapes =
        {
            "", "pulse", "wave", "pulse", "pulse", "spiral", "wave", "rise", "ring", "slant", "spiral", "scan", "plasma",
            "splash", "splash", "single", "plasma", "splash", "twinkle", "rain", "twinkle", "splash", "bars"
        };
        static readonly int[] OnPress = { 13, 14, 15, 17 };
        readonly LiveRenderer renderer = new LiveRenderer();
        readonly Random rnd = new Random();
        double pressed = -10, demo;

        public LightPreview() { renderer.Audio = () => FakeSound(renderer.Now); }
        public double Now { get { return renderer.Now; } }
        public Func<double> Clock { set { renderer.Clock = value; } }
        public static bool NeedsPress(int mode) { return OnPress.Contains(mode); }

        public void Key(KeyDef k, bool down) { if (down) pressed = Now; renderer.Key(k, down); }

        /// <summary>โหมดที่ตอบสนองการกด: กดให้ดูเองเป็นระยะถ้าผู้ใช้ไม่ได้กด</summary>
        void Demo(int mode, double t)
        {
            if (!(mode == 21 || NeedsPress(mode) && t - pressed > 3) || t - demo < 0.8) return;
            demo = t;
            var keys = Keys6.All.Where(k => k.Led >= 0).ToList();
            var key = keys[rnd.Next(keys.Count)];
            renderer.Key(key, true); renderer.Key(key, false);
        }

        static AudioFrame FakeSound(double t)
        {
            var f = new AudioFrame();
            for (int i = 0; i < f.Bands.Length; i++) f.Bands[i] = (float)(0.5 + 0.45 * Math.Sin(i * 0.7 + t * 3) * Math.Cos(i * 0.31 - t * 2));
            return f;
        }

        public static LiveEffect Effect(LightState s)
        {
            var m = LightMode.Find(s.Mode);
            string shape = Shapes[s.Mode];
            bool many = s.Colorful || !m.Color;
            var c = LightState.Parse(s.Color).Value;
            var colors = many ? Rainbow.ToList() : new List<string> { s.Color };
            // คลื่นสีเดียวต้องมีช่วงมืดถึงจะเห็นว่าเคลื่อน
            if (!many && new[] { "wave", "rise", "slant", "ring", "spiral", "plasma" }.Contains(shape)) colors.Add(LightState.ToHex(Color.FromArgb(c.R / 10, c.G / 10, c.B / 10)));
            bool up = s.Mode == 7;
            return new LiveEffect { Shape = shape, Colors = colors, Speed = 2 + s.Speed * 2, Size = s.Mode == 20 ? 2 : 5, Brightness = s.Brightness, Reverse = (s.Direction == 1) != up };
        }

        public byte[] Frame(LightState s, double t)
        {
            Demo(s.Mode, t);
            var e = Effect(s);
            bool still = s.Mode == 2 || s.Mode == 3 && !s.Colorful;
            if (s.Mode == 4) e.Brightness = (int)(e.Brightness * (0.5 - 0.5 * Math.Cos(t * e.Speed * 0.45)));
            return renderer.Render(e, still ? 0 : t);
        }
    }
}
