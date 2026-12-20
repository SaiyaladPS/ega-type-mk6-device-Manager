using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Cmk6
{
    /// <summary>พื้นหลังโปรแกรมที่ผู้ใช้เลือกเอง: สี หรือรูปภาพ</summary>
    partial class MainForm
    {
        static readonly string[] BgSwatches = { Theme.DefaultBg, "#000000", "#0F1B2D", "#1E1430", "#10241A", "#2B1216", "#F2F3F5", "#FFE9F0", "#E6F1FF" };
        Button bgRemove;
        Slider bgFade, bgPanel;
        Label bgFadeText, bgPanelText, bgHint;
        Image bgSource;                 // รูปที่ครอบพอดีหน้าต่างแล้ว ยังไม่ได้กลบสี

        string BgFile { get { return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), "background.png"); } }

        void BuildBackground(Panel settings)
        {
            var p = Theme.Area().At(settings, 0, 104, 890, 188);
            Theme.Label("พื้นหลังโปรแกรม", Theme.Accent).At(p, 16, 10, 400, 28);
            bgHint = Theme.Label("เมื่อใช้รูปภาพ จะมีแถบปรับความจางของรูปและความทึบของแผงตรงนี้", Theme.Dim).At(p, 16, 100, 800, 34);
            for (int i = 0; i < BgSwatches.Length; i++)
            {
                string hex = BgSwatches[i];
                var b = Theme.Button("", () => ChangeBackground(() => cfg.BgColor = hex)).At(p, 16 + i * 38, 48, 32, 32);
                b.BackColor = LightState.Parse(hex).Value; b.Tag = "swatch";
            }
            Theme.Button("เลือกสีเอง…", PickBgColor).At(p, 372, 45, 120, 38);
            Theme.Button("เลือกรูปภาพ…", PickBgImage, true).At(p, 500, 45, 130, 38);
            bgRemove = Theme.Button("เอารูปออก", () => ChangeBackground(() => cfg.BgImage = false)).At(p, 756, 45, 110, 38);
            Theme.Button("ค่าเริ่มต้น", () => ChangeBackground(() => { var d = new Config(); cfg.BgColor = d.BgColor; cfg.BgImage = false; cfg.BgFade = d.BgFade; cfg.PanelOpacity = d.PanelOpacity; })).At(p, 638, 45, 110, 38);
            bgFadeText = Theme.Label("").At(p, 16, 98, 190, 34);
            bgFade = new Slider { Maximum = 90 }.At(p, 212, 98, 300, 34);
            bgPanelText = Theme.Label("").At(p, 16, 138, 190, 34);
            bgPanel = new Slider { Minimum = 20, Maximum = 100 }.At(p, 212, 138, 300, 34);
            bgFade.ValueChanged += (s, e) => { if (!loading) { cfg.BgFade = bgFade.Value; ApplyBackground(Theme.Palette); RefreshBackground(); } };
            bgPanel.ValueChanged += (s, e) => { if (!loading) { cfg.PanelOpacity = bgPanel.Value; ApplyBackground(Theme.Palette); RefreshBackground(); } };
            bgFade.Released += () => Save(); bgPanel.Released += () => Save();
        }

        void RefreshBackground()
        {
            bool was = loading; loading = true;
            bool image = bgSource != null;
            bgRemove.Visible = bgFade.Visible = bgPanel.Visible = bgFadeText.Visible = bgPanelText.Visible = image;
            bgHint.Visible = !image;
            bgFade.Value = cfg.BgFade; bgPanel.Value = cfg.PanelOpacity;
            bgFadeText.Text = "กลบรูปให้จาง  " + cfg.BgFade + "%"; bgPanelText.Text = "ความทึบของแผง  " + cfg.PanelOpacity + "%";
            loading = was;
        }

        void PickBgColor()
        {
            using (var d = new ColorDialog { FullOpen = true, Color = Theme.Bg })
                if (d.ShowDialog(this) == DialogResult.OK) ChangeBackground(() => cfg.BgColor = LightState.ToHex(d.Color));
        }

        void PickBgImage()
        {
            using (var d = new OpenFileDialog { Filter = "รูปภาพ|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff", Title = "เลือกรูปพื้นหลัง" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                UseBgImage(d.FileName);
            }
        }

        /// <summary>เก็บสำเนาที่ย่อแล้วไว้ข้างไฟล์ตั้งค่า ย้ายหรือลบรูปต้นฉบับได้ ไม่แตะไฟล์ต้นฉบับ</summary>
        void UseBgImage(string file)
        {
            try
            {
                using (var img = Image.FromFile(file))
                {
                    Upright(img);
                    using (var fit = Cover(img, ClientSize.Width, ClientSize.Height))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(BgFile));
                        fit.Save(BgFile, ImageFormat.Png);
                    }
                }
            }
            catch (Exception ex) { Warn("ใช้รูปนี้ไม่ได้: " + (ex is OutOfMemoryException ? "ไฟล์ไม่ใช่รูปภาพที่รองรับ" : ex.Message)); return; }     // GDI+ แจ้งไฟล์เสียเป็น OutOfMemory
            ChangeBackground(() => cfg.BgImage = true);
        }

        /// <summary>รูปจากมือถือเก็บทิศทางไว้ใน EXIF</summary>
        static void Upright(Image img)
        {
            if (!img.PropertyIdList.Contains(0x0112)) return;
            int o = BitConverter.ToUInt16(img.GetPropertyItem(0x0112).Value, 0);
            if (o == 3) img.RotateFlip(RotateFlipType.Rotate180FlipNone);
            else if (o == 6) img.RotateFlip(RotateFlipType.Rotate90FlipNone);
            else if (o == 8) img.RotateFlip(RotateFlipType.Rotate270FlipNone);
        }

        public static Bitmap Cover(Image img, int w, int h)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            double k = Math.Max((double)w / img.Width, (double)h / img.Height);
            float sw = (float)(w / k), sh = (float)(h / k);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(img, new Rectangle(0, 0, w, h), (img.Width - sw) / 2, (img.Height - sh) / 2, sw, sh, GraphicsUnit.Pixel);
            }
            return b;
        }

        void LoadBgSource()
        {
            if (bgSource != null) { bgSource.Dispose(); bgSource = null; }
            if (!cfg.BgImage || !File.Exists(BgFile)) return;
            try { using (var ms = new MemoryStream(File.ReadAllBytes(BgFile))) using (var img = Image.FromStream(ms)) bgSource = Cover(img, ClientSize.Width, ClientSize.Height); }
            catch (Exception ex) { if (!(ex is ArgumentException || ex is IOException || ex is OutOfMemoryException || ex is UnauthorizedAccessException)) throw; }     // รูปเสีย = ใช้สีแทน
        }

        void ChangeBackground(Action change)
        {
            var old = Theme.Palette;
            change();
            LoadBgSource();
            Theme.Set(LightState.Parse(cfg.BgColor).Value, bgSource != null);
            ApplyBackground(old);
            Save(); RefreshAll();
        }

        void ApplyBackground(Color[] old)
        {
            if (bgSource == null && cfg.BgImage) LoadBgSource();
            var before = BackgroundImage;
            if (bgSource == null) BackgroundImage = null;
            else
            {
                var b = new Bitmap(bgSource.Width, bgSource.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b))
                using (var veil = new SolidBrush(Color.FromArgb(cfg.BgFade * 255 / 100, Theme.Bg))) { g.DrawImage(bgSource, 0, 0, b.Width, b.Height); g.FillRectangle(veil, 0, 0, b.Width, b.Height); }
                BackgroundImageLayout = ImageLayout.None;
                BackgroundImage = b;
            }
            if (before != null) before.Dispose();

            Theme.PanelAlpha = bgSource != null ? cfg.PanelOpacity * 255 / 100 : 255;
            if (IsHandleCreated) Theme.Chrome(this);
            var map = new Dictionary<int, Color>();
            var now = Theme.Palette;
            for (int i = 0; i < old.Length; i++) map[old[i].ToArgb()] = now[i];
            SuspendLayout();
            BackColor = Theme.Bg; ForeColor = Theme.Text;
            foreach (Control c in Controls) Recolor(c, map, bgSource != null);
            ResumeLayout();
            Invalidate(true);
        }

        static Color Swap(Dictionary<int, Color> map, Color c) { Color n; return map.TryGetValue(c.ToArgb(), out n) ? n : c; }

        void Recolor(Control c, Dictionary<int, Color> map, bool image)
        {
            foreach (Control k in c.Controls) Recolor(k, map, image);
            string role = c.Tag as string;
            if (role == "swatch") return;
            c.ForeColor = Swap(map, c.ForeColor);
            if (role == "area") c.BackColor = Color.FromArgb(Theme.PanelAlpha, Theme.Panel);
            else if (role == "solid") c.BackColor = Theme.Panel;
            else if (role == "field") c.BackColor = Theme.Field;
            else if (role == "page" || c is KeyboardView) c.BackColor = image ? Color.Transparent : Theme.Bg;
            else if (c is Slider || c is Label || c is CheckBox || c is RadioButton || c is SmoothPanel || c is Meter) c.BackColor = Color.Transparent;
            else if (c is DataGridView)
            {
                var d = (DataGridView)c;
                d.BackgroundColor = Theme.Bg; d.GridColor = Theme.Line;
                d.DefaultCellStyle = new DataGridViewCellStyle(d.DefaultCellStyle) { BackColor = Theme.Panel, ForeColor = Theme.Text, SelectionBackColor = Theme.Field, SelectionForeColor = Theme.Text };
                d.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle(d.ColumnHeadersDefaultCellStyle) { BackColor = Theme.Panel, ForeColor = Theme.Accent, SelectionBackColor = Theme.Panel, SelectionForeColor = Theme.Accent };
            }
            else c.BackColor = Swap(map, c.BackColor);
            if (c is ListBox || c is TextBox || c is ComboBox) Theme.Scroll(c);
            var b = c as Button;
            if (b != null) b.FlatAppearance.BorderColor = Swap(map, b.FlatAppearance.BorderColor);
        }
    }
}
