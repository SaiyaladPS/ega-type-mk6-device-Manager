using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Cmk6
{
    /// <summary>หน้า "ไฟสร้างเอง": ออกแบบเอฟเฟกต์ ดูตัวอย่างบนจอ และเล่นบนคีย์บอร์ดจริง</summary>
    partial class MainForm
    {
        readonly LivePlayer live = new LivePlayer();
        LiveEffect draft = LiveEffect.Presets[0].Copy();
        byte[] liveFrame = new byte[LightProtocol.FrameBytes];
        ListBox liveList;
        TextBox liveName;
        ComboBox liveShape;
        Slider liveSpeed, liveSize, liveBright;
        CheckBox liveReverse;
        Button livePlay, liveDelete;
        Button[] liveColors;
        KeyboardView liveBoard;
        Label liveStatus, liveSizeText;
        readonly Timer liveTimer = new Timer { Interval = 50 };

        void BuildLive()
        {
            var p = Page("ไฟสร้างเอง");
            liveList = Theme.List().At(p, 0, 0, 200, 546);
            liveList.SelectedIndexChanged += (s, e) => { if (!loading && liveList.SelectedIndex >= 0) { draft = AllLive[liveList.SelectedIndex].Copy(); ShowLive(); LiveEdited(); } };
            liveDelete = Theme.Button("ลบเอฟเฟกต์ของฉัน", DeleteLive).At(p, 0, 558, 200, 36);
            livePlay = Theme.Button("", ToggleLive, true).At(p, 0, 602, 200, 40);

            liveBoard = new KeyboardView { Paint6 = k => k.Led < 0 ? Color.Black : Color.FromArgb(liveFrame[k.Led * 3], liveFrame[k.Led * 3 + 1], liveFrame[k.Led * 3 + 2]) }.At(p, 216, 0, 674, 226);
            liveStatus = Theme.Label("", Theme.Dim).At(p, 216, 232, 674, 32);

            var ed = Theme.Area().At(p, 216, 270, 674, 372);
            Theme.Label("ชื่อ").At(ed, 16, 14, 90, 28);
            liveName = Theme.Box().At(ed, 110, 14, 280, 28);
            Theme.Button("บันทึกเป็นของฉัน", SaveLive).At(ed, 410, 10, 170, 36);
            Theme.Label("การเคลื่อนไหว").At(ed, 16, 60, 94, 28);
            liveShape = Theme.Combo().At(ed, 110, 60, 280, 28);
            liveShape.Items.AddRange(LiveEffect.Shapes.Select(s => (object)s[1]).ToArray());
            liveShape.SelectedIndexChanged += (s, e) => LiveChange(() => draft.Shape = LiveEffect.Shapes[liveShape.SelectedIndex][0]);
            liveReverse = Theme.Check("กลับทิศ").At(ed, 410, 58, 160, 32);
            liveReverse.CheckedChanged += (s, e) => LiveChange(() => draft.Reverse = liveReverse.Checked);

            Theme.Label("สี").At(ed, 16, 108, 90, 36);
            liveColors = Enumerable.Range(0, LiveEffect.MaxColors).Select(i => Theme.Button("", () => PickLiveColor(i)).At(ed, 110 + i * 54, 108, 46, 36)).ToArray();
            Theme.Button("ลบสีท้าย", () => LiveChange(() => { if (draft.Colors.Count > 1) draft.Colors.RemoveAt(draft.Colors.Count - 1); })).At(ed, 446, 108, 134, 36);
            Theme.Label("คลิกช่องสีเพื่อเปลี่ยน หรือช่อง + เพื่อเพิ่ม (สูงสุด 6 สี)", Theme.Dim).At(ed, 110, 146, 480, 26);

            liveSpeed = LiveSlider(ed, "ความเร็ว", 184, 1, 10, v => draft.Speed = v);
            liveSize = LiveSlider(ed, "", 228, 1, 10, v => draft.Size = v);
            liveSizeText = Theme.Label("ขนาด").At(ed, 16, 228, 88, 32);
            liveBright = LiveSlider(ed, "ความสว่าง", 272, 0, 100, v => draft.Brightness = v);
            Theme.Label("เล่นได้เมื่อต่อสาย USB และเปิดโปรแกรมนี้ไว้ ไม่เขียนทับไฟที่บันทึกในคีย์บอร์ด พอหยุดจะกลับเป็นไฟเดิม", Theme.Dim).At(ed, 16, 322, 644, 44);

            hook.KeySeen = (k, down) => { live.Renderer.Key(k, down); rgbPreview.Key(k, down); paintPreview.Key(k, down); };
            liveTimer.Tick += (s, e) => TickLive();
            liveTimer.Start();
        }

        Slider LiveSlider(Panel ed, string text, int y, int min, int max, Action<int> set)
        {
            if (text != "") Theme.Label(text).At(ed, 16, y, 90, 32);
            var t = NewSlider(max).At(ed, 104, y, 300, 36);
            t.Minimum = min;
            t.ValueChanged += (s, e) => LiveChange(() => set(t.Value));
            return t;
        }

        List<LiveEffect> AllLive { get { return cfg.LiveEffects.Concat(LiveEffect.Presets).ToList(); } }
        bool IsMine { get { return liveList.SelectedIndex >= 0 && liveList.SelectedIndex < cfg.LiveEffects.Count; } }

        void LiveChange(Action a) { if (loading) return; a(); ShowLive(); LiveEdited(); }
        void LiveEdited() { if (live.Playing) { live.Play(draft); cfg.Live = draft.Copy(); Save(); } }

        void RefreshLive()
        {
            bool was = loading; loading = true;
            int i = liveList.SelectedIndex;
            liveList.Items.Clear();
            liveList.Items.AddRange(cfg.LiveEffects.Select(e => (object)("★ " + e.Name)).Concat(LiveEffect.Presets.Select(e => (object)e.Name)).ToArray());
            liveList.SelectedIndex = i < liveList.Items.Count ? i : -1;
            loading = was;
            ShowLive();
        }

        void ShowLive()
        {
            bool was = loading; loading = true;
            draft.Normalize();
            if (!liveName.Focused) liveName.Text = draft.Name;
            liveShape.SelectedIndex = Array.FindIndex(LiveEffect.Shapes, s => s[0] == draft.Shape);
            liveReverse.Checked = draft.Reverse;
            liveSpeed.Value = draft.Speed; liveSize.Value = draft.Size; liveBright.Value = draft.Brightness;
            for (int i = 0; i < liveColors.Length; i++)
            {
                bool on = i < draft.Colors.Count;
                liveColors[i].Visible = i <= draft.Colors.Count;
                liveColors[i].BackColor = on ? LightState.Parse(draft.Colors[i]).Value : Theme.Field;
                liveColors[i].Text = on ? "" : "+";
            }
            liveSizeText.Text = draft.IsMusic ? "ความไว" : "ขนาด";
            liveDelete.Visible = IsMine;
            livePlay.Text = live.Playing ? "■ หยุด" : "▶ เล่นบนคีย์บอร์ด";
            loading = was;
        }

        void PickLiveColor(int i)
        {
            using (var d = new ColorDialog { FullOpen = true, Color = LightState.Parse(draft.Colors[Math.Min(i, draft.Colors.Count - 1)]).Value })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                LiveChange(() => { if (i < draft.Colors.Count) draft.Colors[i] = LightState.ToHex(d.Color); else draft.Colors.Add(LightState.ToHex(d.Color)); });
            }
        }

        void SaveLive()
        {
            string name = liveName.Text.Trim();
            if (name == "") { Warn("ใส่ชื่อเอฟเฟกต์ก่อน"); return; }
            if (LiveEffect.Presets.Any(e => e.Name == name)) name += " (ของฉัน)";
            draft.Name = name;
            int at = cfg.LiveEffects.FindIndex(e => e.Name == name);
            if (at >= 0) cfg.LiveEffects[at] = draft.Copy(); else { cfg.LiveEffects.Add(draft.Copy()); at = cfg.LiveEffects.Count - 1; }
            Save(); RefreshLive();
            loading = true; liveList.SelectedIndex = at; liveName.Text = name; loading = false;
            ShowLive();
        }

        void DeleteLive()
        {
            if (!IsMine) return;
            var e = cfg.LiveEffects[liveList.SelectedIndex];
            if (!Ask("ลบเอฟเฟกต์ “" + e.Name + "”?")) return;
            cfg.LiveEffects.Remove(e);
            liveList.SelectedIndex = -1;
            Save(); RefreshLive();
        }

        void ToggleLive()
        {
            if (live.Playing) StopLive();
            else if (rgbBusy) return;
            else { StopPaint(); live.Play(draft); cfg.Live = draft.Copy(); Save(); }
            ShowLive();
        }

        /// <summary>ผู้ใช้สั่งหยุด: ไม่เล่นต่อเองเมื่อเปิดโปรแกรมครั้งหน้า</summary>
        void StopLive() { live.Stop(); cfg.Live = null; Save(); }

        void ResumeLive()
        {
            if (cfg.Live == null) { if (cfg.PaintOn) StartPaint(); return; }
            draft = cfg.Live.Copy();
            live.Play(draft);
        }

        void TickLive()
        {
            TickRotate();
            TickUsb();
            if (page == "ไฟ RGB" && cfg.Light.Mode != 0 && Visible && WindowState != FormWindowState.Minimized)
            {
                rgbFrame = (paint.Playing && painted.Same(cfg.Light) ? paint.LastFrame : null) ?? rgbPreview.Frame(cfg.Light, rgbPreview.Now);     // กำลังส่งอยู่ = ใช้ภาพเดียวกับคีย์บอร์ด
                rgbBoard.Invalidate();
            }
            if (page != "ไฟสร้างเอง" || !Visible || WindowState == FormWindowState.Minimized) return;
            liveFrame = live.Playing ? live.LastFrame ?? liveFrame : live.Renderer.Render(draft, live.Renderer.Now);
            liveBoard.Invalidate();
            string err = live.Error, mute = draft.IsMusic ? AudioListener.Shared.Error : null;
            liveStatus.ForeColor = err != null ? Theme.Warn : live.Playing ? Theme.Accent : Theme.Dim;
            liveStatus.Text = !live.Playing ? "ตัวอย่างบนจอ — กด “เล่นบนคีย์บอร์ด” เพื่อแสดงบน CMK6" : err != null ? "รอคีย์บอร์ด: " + err : "กำลังเล่นบนคีย์บอร์ด" + (live.Fps > 0 ? " " + live.Fps + " ภาพ/วินาที" : "");
            if (err == null && mute != null) { liveStatus.ForeColor = Theme.Warn; liveStatus.Text = mute; }
        }
    }
}
