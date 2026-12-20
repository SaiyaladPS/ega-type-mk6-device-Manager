using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Cmk6
{
    /// <summary>สีและตัวช่วยสร้าง control ให้หน้าตาเหมือนกันทั้งโปรแกรม</summary>
    static class Theme
    {
        public const string DefaultBg = "#181A1F";
        public static Color Bg, Panel, Field, Line, Text, Dim, Accent, Warn;
        public static bool Night;               // พื้นเข้ม ตัวหนังสือสว่าง
        public static int PanelAlpha = 255;     // แผงโปร่งเมื่อใช้รูปพื้นหลัง
        static Theme() { Set(LightState.Parse(DefaultBg).Value); }

        public static Color[] Palette { get { return new[] { Bg, Panel, Field, Line, Text, Dim, Accent, Warn }; } }
        public static Color Mix(Color a, Color b, double f) { return Color.FromArgb((int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f)); }

        static double Lin(byte v) { double c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        public static double Lum(Color c) { return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B); }
        /// <summary>อัตราส่วนความต่างของสี ตามสูตร WCAG (1–21)</summary>
        public static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

        static Color Readable(Color c, params Color[] on)
        {
            for (int i = 0; i < 20 && on.Any(o => Contrast(c, o) < 3); i++) c = Mix(c, Text, 0.1);
            return c;
        }

        /// <summary>คิดสีทั้งชุดจากสีพื้นหลังสีเดียว ให้ตัวหนังสืออ่านออกเสมอ</summary>
        public static void Set(Color bg, bool image = false)
        {
            Bg = Color.FromArgb(bg.R, bg.G, bg.B);
            Color light = Color.FromArgb(232, 234, 238), dark = Color.FromArgb(16, 18, 22);
            bool night = Contrast(light, bg) >= Contrast(dark, bg);
            if (Math.Max(Contrast(light, bg), Contrast(dark, bg)) < 5) { light = Color.White; dark = Color.Black; night = Contrast(light, bg) >= Contrast(dark, bg); }   // พื้นกลาง ๆ ต้องใช้ขาว/ดำสนิท
            Text = night ? light : dark; Night = night;
            double l = Lum(bg);
            // พื้นเข้มมาก/สว่างมากขยับเข้าหาตัวหนังสือได้ แต่พื้นกลาง ๆ ต้องขยับหนี ไม่อย่างนั้นอ่านยาก
            var toward = night ? (l < 0.05 ? Color.White : Color.Black) : (l > 0.6 ? Color.Black : Color.White);
            Panel = Mix(Bg, toward, 0.045); Field = Mix(Bg, toward, 0.1); Line = Mix(Bg, toward, 0.2);
            Dim = Readable(Mix(Text, Bg, image ? 0.1 : 0.3), Bg, Panel);
            Accent = Readable(Color.FromArgb(126, 200, 60), Bg, Panel); Warn = Readable(Color.FromArgb(240, 170, 70), Bg, Panel);
        }

        /// <summary>แผงที่มีสีของตัวเอง ถ้าใช้รูปพื้นหลังจะโปร่งให้เห็นรูปได้</summary>
        public static Panel Area() { return new SmoothPanel { BackColor = Panel, Tag = "area", Radius = S(12) }; }
        public static readonly Font Ui = new Font("Leelawadee UI", 9.75f), Big = new Font("Leelawadee UI", 14f, FontStyle.Bold), Mono = new Font("Consolas", 10.5f);
        public static readonly Font Icons = new Font(FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", 12.5f);

        public static GraphicsPath Round(RectangleF r, float d)
        {
            var p = new GraphicsPath();
            d = Math.Max(1, Math.Min(d, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>กล่องมุมโค้ง สีว่าง = ไม่วาดส่วนนั้น</summary>
        public static void Fill(Graphics g, RectangleF r, float radius, Color back, Color line)
        {
            var was = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            if (!line.IsEmpty) { r.Width -= 1; r.Height -= 1; }
            else { r.X -= 0.5f; r.Y -= 0.5f; }
            using (var p = Round(r, radius * 2))
            {
                if (!back.IsEmpty) using (var b = new SolidBrush(back)) g.FillPath(b, p);
                if (!line.IsEmpty) using (var n = new Pen(line)) g.DrawPath(n, p);
            }
            g.SmoothingMode = was;
        }

        /// <summary>วาดพื้นหลังของ parent ใต้ control เพื่อให้มุมโค้งกลืนกับสิ่งที่อยู่ข้างหลัง</summary>
        public static void Under(Control c, PaintEventArgs e, Action<Control, PaintEventArgs> paint)
        {
            var s = e.Graphics.Save();
            e.Graphics.TranslateTransform(-c.Left, -c.Top);
            using (var a = new PaintEventArgs(e.Graphics, c.Bounds)) paint(c.Parent, a);
            e.Graphics.Restore(s);
        }

        /// <summary>แถบเลื่อนของ Windows ให้เข้มตามพื้น</summary>
        public static void Scroll(Control c) { if (c.IsHandleCreated) Native.SetWindowTheme(c.Handle, Night ? "DarkMode_Explorer" : "Explorer", null); }

        /// <summary>แถบชื่อเรื่องสีเดียวกับหน้าต่าง (Windows รุ่นเก่าไม่รองรับก็ข้ามไปเอง)</summary>
        public static void Chrome(Form f)
        {
            int dark = Night ? 1 : 0, bar = Panel.R | Panel.G << 8 | Panel.B << 16;
            Native.DwmSetWindowAttribute(f.Handle, 20, ref dark, 4);
            Native.DwmSetWindowAttribute(f.Handle, 35, ref bar, 4);
        }

        // พิกัดในโค้ดคิดที่ 96 dpi แล้วคูณตามสเกลจอ (ฟอนต์หน่วย pt ขยายเองอยู่แล้ว)
        static readonly float scale = ReadScale();
        static float ReadScale() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f; }
        public static int S(int v) { return (int)Math.Round(v * scale); }

        public static T At<T>(this T c, Control parent, int x, int y, int w, int h) where T : Control
        {
            if (c is TextBox || c is NumberBox || c is ListBox) { Wrap(c, parent, S(x), S(y), S(w), S(h)); return c; }
            c.SetBounds(S(x), S(y), S(w), S(h));
            parent.Controls.Add(c);
            return c;
        }

        /// <summary>ช่องกรอกของ Windows มีแต่กรอบเหลี่ยม จึงวางในกรอบมุมโค้งของเราแทน</summary>
        static void Wrap(Control c, Control parent, int x, int y, int w, int h)
        {
            bool list = c is ListBox;
            var f = new SmoothPanel { Tag = list ? "solid" : "field", BackColor = list ? Panel : Field, Radius = S(list ? 12 : 7), Framed = !list };
            f.SetBounds(x, y, w, h);
            parent.Controls.Add(f);
            c.Font = Ui;
            f.Controls.Add(c);
            var box = c as TextBox; var num = c as NumberBox;
            int pad = S(list ? 6 : 8);
            if (num != null)
            {
                int side = S(26);
                // ช่องพิมพ์เว้นที่ให้ลูกศรของ Windows เสมอ จึงทำให้กว้างเกินแล้วตัดส่วนนั้นทิ้ง
                var clip = new SmoothPanel { Tag = "field", BackColor = Field };
                clip.SetBounds(side, S(2), w - 2 * side, h - S(4));
                f.Controls.Add(clip); clip.Controls.Add(c);
                c.SetBounds(0, (clip.Height - c.Height) / 2 + S(1), clip.Width + SystemInformation.VerticalScrollBarWidth, c.Height);
                foreach (int way in new[] { -1, 1 })
                {
                    int step = way;
                    var b = Button(way < 0 ? "−" : "+", () => { if (!num.Enabled) return; if (step < 0) num.DownButton(); else num.UpButton(); });
                    b.SetBounds(way < 0 ? S(2) : w - side, S(2), side - S(2), h - S(4)); b.TabStop = false;
                    f.Controls.Add(b);
                }
            }
            else if (box != null && !box.Multiline) c.SetBounds(pad, (h - box.PreferredHeight) / 2, w - 2 * pad, box.PreferredHeight);
            else c.SetBounds(pad, pad, w - 2 * pad, h - 2 * pad);
            c.Enter += (s, e) => { f.Hot = true; f.Invalidate(); };
            c.Leave += (s, e) => { f.Hot = false; f.Invalidate(); };
            c.HandleCreated += (s, e) => Scroll(c);
        }

        public static Label Label(string text, Color? color = null)
        {
            return new Label { Text = text, ForeColor = color ?? Text, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        }

        public static RoundButton Button(string text, Action click, bool primary = false)
        {
            var b = new RoundButton { Text = text, FlatStyle = FlatStyle.Flat, BackColor = primary ? Accent : Field, ForeColor = primary ? Color.Black : Text, UseMnemonic = false };
            b.FlatAppearance.BorderColor = primary ? Accent : Line;
            b.Click += (s, e) => click();
            return b;
        }

        public static TextBox Box(bool multi = false)
        {
            return new TextBox { BackColor = Field, ForeColor = Text, BorderStyle = BorderStyle.None, Multiline = multi, AcceptsReturn = multi, ScrollBars = multi ? ScrollBars.Vertical : ScrollBars.None };
        }

        public static ComboBox Combo(bool editable = false)
        {
            var c = new Picker
            {
                Font = Ui,
                BackColor = Field, ForeColor = Text, FlatStyle = FlatStyle.Flat, MaxDropDownItems = 16,
                DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(24)
            };
            c.DrawItem += (s, e) =>
            {
                if ((e.State & DrawItemState.ComboBoxEdit) != 0) return;        // ส่วนที่ปิดอยู่ Picker วาดเอง
                bool hot = (e.State & DrawItemState.Selected) != 0;
                using (var b = new SolidBrush(hot ? Accent : Field)) e.Graphics.FillRectangle(b, e.Bounds);
                if (e.Index >= 0) TextRenderer.DrawText(e.Graphics, c.Items[e.Index].ToString(), c.Font, new Rectangle(e.Bounds.X + S(6), e.Bounds.Y, e.Bounds.Width - S(6), e.Bounds.Height), hot ? Color.Black : Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
            };
            return c;
        }

        public static CheckBox Check(string text, bool sw = false) { return new Tick { Text = text, Switch = sw, ForeColor = Text, BackColor = Color.Transparent, UseMnemonic = false, Cursor = Cursors.Hand }; }

        public static ListBox List()
        {
            var l = new ListBox { BackColor = Panel, ForeColor = Text, BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(32) };
            l.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                bool on = (e.State & DrawItemState.Selected) != 0;
                using (var b = new SolidBrush(Panel)) e.Graphics.FillRectangle(b, e.Bounds);
                var r = new Rectangle(e.Bounds.X, e.Bounds.Y + 1, e.Bounds.Width - 1, e.Bounds.Height - 2);
                if (on) Fill(e.Graphics, r, S(7), Mix(Panel, Accent, 0.22), Color.Empty);
                r.X += S(10); r.Width -= S(12);
                TextRenderer.DrawText(e.Graphics, l.Items[e.Index].ToString(), l.Font, r, Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            };
            return l;
        }
    }

    /// <summary>แถบเลื่อนที่วาดเอง เพราะของ Windows ใช้พื้นหลังโปร่งไม่ได้</summary>
    class Slider : Control
    {
        int min, max = 10, val;
        public event EventHandler ValueChanged;
        public event Action Released;       // ปล่อยเมาส์แล้ว (ใช้บันทึก)

        public Slider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand;
        }
        public int Minimum { get { return min; } set { min = value; Value = val; } }
        public int Maximum { get { return max; } set { max = value; Value = val; } }
        public int Value
        {
            get { return val; }
            set
            {
                int v = Math.Max(min, Math.Min(max, value));
                if (v == val) return;
                val = v; Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        float Pad { get { return Theme.S(10); } }
        void Pick(int x) { Value = min + (int)Math.Round((x - Pad) / Math.Max(1, Width - 2 * Pad) * (max - min)); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) Pick(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Pick(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { if (Released != null) Released(); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Left && e.KeyCode != Keys.Right) { base.OnKeyDown(e); return; }
            Value += (e.KeyCode == Keys.Left ? -1 : 1) * Math.Max(1, (max - min) / 20);
            if (Released != null) Released();
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            float y = Height / 2f, at = Pad + (Width - 2 * Pad) * (val - min) / Math.Max(1, max - min), r = Theme.S(8);
            var on = Enabled ? Theme.Accent : Theme.Line;
            using (var back = new Pen(Theme.Line, Theme.S(4))) using (var fill = new Pen(on, Theme.S(4))) using (var knob = new SolidBrush(on)) using (var ring = new Pen(Theme.Text, 2))
            {
                g.DrawLine(back, Pad, y, Width - Pad, y);
                g.DrawLine(fill, Pad, y, at, y);
                g.FillEllipse(knob, at - r, y - r, 2 * r, 2 * r);
                if (Focused) g.DrawEllipse(ring, at - r, y - r, 2 * r, 2 * r);
            }
        }
    }

    /// <summary>ผัง CMK6 63 ปุ่ม + แถวปุ่มที่ได้จาก Fn</summary>
    class KeyboardView : Control
    {
        public Func<KeyDef, string> Caption = k => "";
        public event Action<KeyDef> KeyPicked;
        public KeyDef Selected;
        public string LayerKey = "";
        public bool TestMode;
        public Func<KeyDef, Color?> Paint6;     // โหมดไฟ: สีของแต่ละปุ่ม (ไม่แสดงแถว Fn)
        public readonly HashSet<string> Down = new HashSet<string>(), Tested = new HashSet<string>();
        KeyDef hover;

        public KeyboardView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Bg;
            TabStop = false;
        }

        // เผื่อขอบไว้วาดตัวเครื่องรอบปุ่ม
        float Edge { get { return Theme.S(10); } }
        float Rows { get { return Paint6 != null ? 5f : 7.35f; } }
        float U { get { return Math.Min((Width - 2 * Edge) / 15f, (Height - 2 * Edge) / Rows); } }
        float Left0 { get { return (Width - 15 * U) / 2; } }
        float Top0 { get { return (Height - Rows * U) / 2; } }
        RectangleF Rect(KeyDef k)
        {
            float u = U;
            if (k.Row >= 0) return new RectangleF(Left0 + k.X * u, Top0 + k.Row * u, k.W * u, u);
            int i = Keys6.All.Where(x => x.FnOutput).ToList().IndexOf(k);
            float w = 15f / 11;
            return new RectangleF(Left0 + i % 11 * w * u, Top0 + (5.55f + i / 11 * 0.9f) * u, w * u, 0.9f * u);
        }

        IEnumerable<KeyDef> Shown { get { return Keys6.All.Where(k => k.Row >= 0 || (k.FnOutput && Paint6 == null)); } }
        KeyDef Hit(Point p) { return Shown.FirstOrDefault(k => Rect(k).Contains(p) && (k.Vk != 0 || Paint6 != null)); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (TestMode) return;
            var h = Hit(e.Location);
            if (h == hover) return;
            hover = h; Cursor = h == null ? Cursors.Default : Cursors.Hand; Invalidate();
            if (Paint6 != null && e.Button == MouseButtons.Left && h != null && KeyPicked != null) KeyPicked(h);     // ลากเพื่อทาสี
        }
        protected override void OnMouseLeave(EventArgs e) { hover = null; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            var h = Hit(e.Location);
            if (TestMode || h == null) return;
            Selected = h;
            Invalidate();
            if (KeyPicked != null) KeyPicked(h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = U;
            Theme.Fill(g, new RectangleF(0, 0, Width, Height), Theme.S(14), Color.FromArgb(Theme.PanelAlpha, Theme.Panel), Theme.Line);
            using (var f = new Font(Theme.Ui.FontFamily, u * 0.24f, GraphicsUnit.Pixel))
            using (var small = new Font(Theme.Ui.FontFamily, u * 0.2f, GraphicsUnit.Pixel))
            {
                if (Paint6 == null) TextRenderer.DrawText(g, "ปุ่มที่ได้จากการกด Fn ร่วม", small, new Point((int)(Left0 + u * 0.06f), (int)(Top0 + 5.17f * u)), Theme.Dim);
                foreach (var k in Shown)
                {
                    var r = Rect(k);
                    r.Inflate(-u * 0.04f, -u * 0.04f);
                    string cap = TestMode ? "" : k.Id == LayerKey && LayerKey != "" ? "⇧ เลเยอร์" : Caption(k) ?? "";
                    Color back = k.Vk == 0 ? Theme.Bg : k == hover ? Theme.Line : Theme.Field, fore = k.Vk == 0 ? Theme.Dim : Theme.Text;
                    if (TestMode && Down.Contains(k.Id)) { back = Theme.Accent; fore = Color.Black; }
                    else if (TestMode && Tested.Contains(k.Id)) back = Theme.Mix(Theme.Field, Theme.Accent, 0.4);
                    else if (cap != "") back = Theme.Mix(Theme.Field, Theme.Accent, 0.18);
                    bool marked = k == Selected && !TestMode && Paint6 == null;
                    if (Paint6 != null)
                    {
                        cap = "";
                        var c = Paint6(k);
                        back = c ?? Theme.Field;
                        fore = back.R * 0.299 + back.G * 0.587 + back.B * 0.114 > 130 ? Color.Black : Color.FromArgb(232, 234, 238);
                    }
                    if (Paint6 != null && back.R + back.G + back.B > 60)      // แสงลอดรอบปุ่ม
                    {
                        var glow = r; glow.Inflate(u * 0.055f, u * 0.055f);
                        Theme.Fill(g, glow, u * 0.16f, Color.FromArgb(90, back), Color.Empty);
                    }
                    // ขอบล่างเข้มกว่าหน้าปุ่ม ให้ดูเป็นปุ่มนูน
                    Theme.Fill(g, r, u * 0.12f, Theme.Mix(back, Color.Black, Theme.Night ? 0.4 : 0.22), Color.Empty);
                    r.Height -= u * 0.07f;
                    Theme.Fill(g, r, u * 0.12f, back, Theme.Mix(back, Color.White, Theme.Night ? 0.1 : 0.4));
                    if (marked || (Paint6 != null && k == hover))
                        using (var path = Theme.Round(r, u * 0.24f)) using (var pen = new Pen(Paint6 != null ? Theme.Text : Theme.Accent, u * 0.05f)) g.DrawPath(pen, path);
                    var box = Rectangle.Round(r);
                    box.Inflate(-(int)(u * (cap == "" ? 0.05f : 0.11f)), -(int)(u * 0.06f));
                    if (cap == "") TextRenderer.DrawText(g, k.Label, f, box, fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    else
                    {
                        TextRenderer.DrawText(g, k.Label, small, box, Theme.Dim, TextFormatFlags.Top | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                        TextRenderer.DrawText(g, cap, small, box, Theme.Accent, TextFormatFlags.Bottom | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                    }
                }
            }
        }
    }
}
