using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Cmk6
{
    /// <summary>เลือกรูปแบบไฟถัดไปของการสลับอัตโนมัติ</summary>
    public static class LightRotation
    {
        public const int MaxMinutes = 1440;

        /// <summary>ค่าเริ่มต้น: ทุกแบบยกเว้นแบบที่มืดจนกว่าจะกดปุ่ม</summary>
        public static List<int> DefaultModes() { return LightMode.All.Where(m => m.Id != 0 && !LightPreview.NeedsPress(m.Id)).Select(m => m.Id).ToList(); }

        public static List<int> Valid(List<int> modes)
        {
            var ok = (modes ?? new List<int>()).Where(i => i != 0 && LightMode.Find(i) != null).Distinct().OrderBy(i => i).ToList();
            return ok.Count > 0 ? ok : DefaultModes();
        }

        public static int Next(List<int> modes, int current, bool random, Random rnd)
        {
            var others = modes.Where(m => m != current).ToList();
            if (others.Count == 0) return current;
            if (random) return others[rnd.Next(others.Count)];
            int i = others.FindIndex(m => m > current);
            return others[i < 0 ? 0 : i];
        }
    }

    partial class MainForm
    {
        CheckBox rotateOn;
        NumberBox rotateMinutes;
        DateTime rotateDue;
        bool matching;                  // กำลังจับคู่ไฟ ห้ามสลับ
        readonly Random rotateRnd = new Random();

        void BuildRotate(Panel ed)
        {
            rotateOn = Theme.Check("เปลี่ยนเองทุก").At(ed, 16, 162, 126, 32);
            rotateOn.CheckedChanged += (s, e) => { if (!loading) SetRotate(rotateOn.Checked); };
            rotateMinutes = new NumberBox { Minimum = 1, Maximum = LightRotation.MaxMinutes, BackColor = Theme.Field, ForeColor = Theme.Text }.At(ed, 142, 162, 92, 30);
            rotateMinutes.ValueChanged += (s, e) => { if (loading) return; cfg.RotateMinutes = (int)rotateMinutes.Value; RestartRotate(); Save(); };
            Theme.Label("นาที").At(ed, 240, 161, 40, 32);
            Theme.Button("เลือกแบบที่จะวน…", PickRotate).At(ed, 282, 160, 158, 34);
        }

        void RestartRotate() { rotateDue = DateTime.UtcNow.AddMinutes(cfg.RotateMinutes); }

        /// <summary>ใช้ช่องไฟสดเสมอ: ถ้าเขียนลงคีย์บอร์ดทุกไม่กี่นาที หน่วยความจำถาวรจะเสื่อม</summary>
        void SetRotate(bool on)
        {
            cfg.RotateOn = on;
            if (on) { cfg.PaintLive = true; RestartRotate(); }
            Save(); RefreshRgb();
            if (on) SendLights();
        }

        void TickRotate()
        {
            if (!cfg.RotateOn || live.Playing || matching || rgbBusy) return;
            if (rotateDue == default(DateTime)) RestartRotate();
            var left = rotateDue - DateTime.UtcNow;
            if (left <= TimeSpan.Zero)
            {
                cfg.Light.Mode = LightRotation.Next(cfg.RotateModes, cfg.Light.Mode, cfg.RotateRandom, rotateRnd);
                RestartRotate();
                StartPaint();
                RefreshRgb();
                return;
            }
            if (page != "ไฟ RGB") return;
            string text = "▶ สลับแบบเองอยู่ — เปลี่ยนครั้งถัดไปใน " + (int)left.TotalMinutes + ":" + left.Seconds.ToString("00");
            if (rgbHint.Text != text) rgbHint.Text = text;
        }

        void PickRotate()
        {
            using (var f = new Form { Text = "เลือกรูปแบบไฟที่จะวน", Font = Theme.Ui, BackColor = Theme.Bg, ForeColor = Theme.Text, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(Theme.S(380), Theme.S(590)) })
            {
                var modes = LightMode.All.Where(m => m.Id != 0).ToArray();
                var list = new CheckedListBox { BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, CheckOnClick = true, IntegralHeight = false }.At(f, 16, 16, 348, 470);
                foreach (var m in modes) list.Items.Add(m, cfg.RotateModes.Contains(m.Id));
                var random = Theme.Check("สุ่มลำดับ").At(f, 16, 496, 200, 32);
                random.Checked = cfg.RotateRandom;
                Theme.Button("ตกลง", () =>
                {
                    if (list.CheckedItems.Count == 0) { Warn("เลือกอย่างน้อย 1 แบบ"); return; }
                    f.DialogResult = DialogResult.OK;
                }, true).At(f, 114, 538, 120, 38);
                Theme.Button("ยกเลิก", () => f.DialogResult = DialogResult.Cancel).At(f, 244, 538, 120, 38);
                f.HandleCreated += (s, e) => Theme.Chrome(f);
                if (f.ShowDialog(this) != DialogResult.OK) return;
                cfg.RotateModes = list.CheckedItems.Cast<LightMode>().Select(m => m.Id).ToList();
                cfg.RotateRandom = random.Checked;
                Save();
            }
        }
    }
}
