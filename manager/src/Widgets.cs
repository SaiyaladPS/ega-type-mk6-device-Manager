using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Cmk6
{
    /// <summary>แผงที่วาดมุมโค้งได้ และเห็นพื้นหลังของหน้าต่างผ่านมุม</summary>
    class SmoothPanel : Panel
    {
        public int Radius;
        public bool Framed, Hot;        // มีเส้นขอบ / กำลังพิมพ์อยู่ข้างใน
        public SmoothPanel() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Radius == 0 || Parent == null) { base.OnPaintBackground(e); return; }
            Theme.Under(this, e, InvokePaintBackground);
            Theme.Fill(e.Graphics, new RectangleF(0, 0, Width, Height), Radius, BackColor, Framed ? (Hot ? Theme.Accent : Theme.Line) : Color.Empty);
        }
    }

    /// <summary>ปุ่มมุมโค้ง: BackColor คือสีของตัวปุ่ม</summary>
    class RoundButton : Button
    {
        public bool Nav, Selected;
        public string Glyph = "";
        bool over, down;
        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { over = down = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { down = e.Button == MouseButtons.Left; base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Under(this, e, InvokePaintBackground);
            var all = new RectangleF(0, 0, Width, Height);
            if (Nav)
            {
                if (Selected) Theme.Fill(g, all, Theme.S(8), Theme.Mix(Theme.Panel, Theme.Accent, 0.2), Color.Empty);
                else if (over) Theme.Fill(g, all, Theme.S(8), Theme.Field, Color.Empty);
                if (Selected) Theme.Fill(g, new RectangleF(0, Height * 0.25f, Theme.S(4), Height * 0.5f), Theme.S(2), Theme.Accent, Color.Empty);
                TextRenderer.DrawText(g, Glyph, Theme.Icons, new Rectangle(Theme.S(12), 0, Theme.S(26), Height), Selected ? Theme.Accent : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(Theme.S(44), 0, Width - Theme.S(44), Height), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            else
            {
                var back = !Enabled ? Theme.Panel : down ? Theme.Mix(BackColor, Color.Black, 0.18) : over ? Theme.Mix(BackColor, Theme.Night ? Color.White : Color.Black, 0.1) : BackColor;
                Theme.Fill(g, all, Theme.S(8), back, BackColor == Theme.Accent ? Color.Empty : over ? Theme.Mix(Theme.Line, Theme.Text, 0.3) : Theme.Line);
                TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? ForeColor : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
            if (Focused && ShowFocusCues) Theme.Fill(g, new RectangleF(2, 2, Width - 4, Height - 4), Theme.S(6), Color.Empty, Theme.Text);
        }
    }

    /// <summary>ช่องติ๊กหรือสวิตช์เปิดปิดที่วาดเอง</summary>
    class Tick : CheckBox
    {
        public bool Switch;
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            OnPaintBackground(e);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = Theme.S(Switch ? 38 : 18), h = Theme.S(Switch ? 20 : 18);
            var r = new RectangleF(1, (Height - h) / 2, w, h);
            bool on = Checked;
            Theme.Fill(g, r, Theme.S(Switch ? 10 : 5), on ? Theme.Accent : Theme.Field, on ? Color.Empty : Theme.Mix(Theme.Line, Theme.Text, 0.35));
            if (Switch)
            {
                float d = Theme.S(14), gap = (h - d) / 2;
                using (var b = new SolidBrush(on ? Color.Black : Theme.Dim)) g.FillEllipse(b, on ? r.Right - gap - d : r.X + gap, r.Y + gap, d, d);
            }
            else if (on)
                using (var p = new Pen(Color.Black, Theme.S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(p, new[] { new PointF(r.X + w * 0.24f, r.Y + h * 0.52f), new PointF(r.X + w * 0.43f, r.Y + h * 0.7f), new PointF(r.X + w * 0.76f, r.Y + h * 0.32f) });
            int x = w + Theme.S(Switch ? 10 : 7);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x, Height), Enabled ? Theme.Text : Theme.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (Focused && ShowFocusCues) Theme.Fill(g, new RectangleF(x - 3, 2, Width - x + 2, Height - 4), Theme.S(4), Color.Empty, Theme.Line);
        }
    }

    /// <summary>ตัวเลือกแบบแท็บ เลือกได้ทีละอัน</summary>
    class Pill : RadioButton
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            OnPaintBackground(e);
            Theme.Fill(e.Graphics, new RectangleF(0, 0, Width, Height), Height / 2, Checked ? Theme.Accent : Theme.Field, Checked ? Color.Empty : Theme.Line);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Checked ? Color.Black : Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) Theme.Fill(e.Graphics, new RectangleF(2, 2, Width - 4, Height - 4), Height / 2 - 2, Color.Empty, Theme.Text);
        }
    }

    /// <summary>ช่องเลือกที่วาดกรอบและลูกศรเอง รายการข้างในยังเป็นของ Windows</summary>
    class Picker : ComboBox
    {
        bool over;
        public Picker() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        // control ที่วาดเองจะไม่ได้รับฟอนต์จาก WinForms แต่ช่องพิมพ์ข้างในยังต้องใช้
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.Scroll(this); PlaceEdit(); }
        void PlaceEdit()
        {
            if (!IsHandleCreated || DropDownStyle != ComboBoxStyle.DropDown) return;
            var edit = Native.GetWindow(Handle, 5);
            if (edit == IntPtr.Zero) return;
            if (font == IntPtr.Zero) font = Font.ToHfont();
            Native.SendMessage(edit, 0x30, font, (IntPtr)1);
            Native.MoveWindow(edit, Theme.S(8), (Height - Font.Height) / 2, Width - Theme.S(40), Font.Height, true);
        }

        IntPtr brush, font; int brushColor = -1;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg != 0x133)      // WM_CTLCOLOREDIT: สีของช่องพิมพ์ข้างใน
            {
                base.WndProc(ref m);
                if (m.Msg == 0x30 || m.Msg == 0x47 || m.Msg == 0x153 || m.Msg == 0x31A) PlaceEdit();      // Windows จัดช่องพิมพ์ใหม่หลังเปลี่ยนฟอนต์ ขนาด หรือธีม
                return;
            }
            int back = ColorTranslator.ToWin32(Theme.Field);
            if (back != brushColor) { if (brush != IntPtr.Zero) Native.DeleteObject(brush); brush = Native.CreateSolidBrush(brushColor = back); }
            Native.SetTextColor(m.WParam, ColorTranslator.ToWin32(Theme.Text)); Native.SetBkColor(m.WParam, back);
            m.Result = brush;
        }
        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Under(this, e, InvokePaintBackground);
            Theme.Fill(g, new RectangleF(0, 0, Width, Height), Theme.S(7), Theme.Field, Focused ? Theme.Accent : over ? Theme.Mix(Theme.Line, Theme.Text, 0.3) : Theme.Line);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = Width - Theme.S(16), y = Height / 2f, a = Theme.S(4);
            using (var p = new Pen(Enabled ? Theme.Text : Theme.Dim, Theme.S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(p, new[] { new PointF(x - a, y - a / 2), new PointF(x, y + a / 2), new PointF(x + a, y - a / 2) });
            if (DropDownStyle == ComboBoxStyle.DropDownList && SelectedItem != null)
                TextRenderer.DrawText(g, SelectedItem.ToString(), Font, new Rectangle(Theme.S(10), 0, Width - Theme.S(38), Height), Enabled ? Theme.Text : Theme.Dim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>ช่องตัวเลข ซ่อนลูกศรของ Windows แล้วใช้ปุ่ม − + ข้าง ๆ แทน</summary>
    class NumberBox : NumericUpDown
    {
        public NumberBox() { BorderStyle = BorderStyle.None; TextAlign = HorizontalAlignment.Center; Controls[0].Visible = false; }
    }

    /// <summary>แถบแสดงความคืบหน้า</summary>
    class Meter : Control
    {
        float part;
        public Meter()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; TabStop = false;
        }
        public float Part { get { return part; } set { part = value; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Fill(e.Graphics, new RectangleF(0, 0, Width, Height), Height / 2, Theme.Field, Theme.Line);
            if (part > 0) Theme.Fill(e.Graphics, new RectangleF(0, 0, Math.Max(Height, Width * part), Height), Height / 2, Theme.Accent, Color.Empty);
        }
    }
}
