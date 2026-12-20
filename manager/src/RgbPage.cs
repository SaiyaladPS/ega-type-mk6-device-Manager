using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Cmk6
{
    /// <summary>หน้า "ไฟ RGB": ส่งคำสั่งเมื่อกดปุ่มเท่านั้น เพราะทุกครั้งเขียนลงหน่วยความจำถาวรของคีย์บอร์ด</summary>
    partial class MainForm
    {
        KeyboardView rgbBoard;
        Label rgbStatus, rgbResult;
        ComboBox rgbMode, rgbDir;
        Slider rgbBright, rgbSpeed;
        Label rgbBrightText, rgbSpeedText;
        CheckBox rgbColorful, rgbLive;
        readonly LivePlayer paint = new LivePlayer();       // แสดงภาพเดียวกับบนจอผ่านไฟสด
        readonly LightPreview paintPreview = new LightPreview();
        LightState painted = new LightState();
        Button rgbColor, rgbSend, rgbRead;
        Label rgbHint;
        readonly LightPreview rgbPreview = new LightPreview();
        byte[] rgbFrame = new byte[LightProtocol.FrameBytes];
        bool rgbBusy, rgbReady;

        static readonly string[] Swatches = { "#FF0000", "#FF7F00", "#FFFF00", "#00FF00", "#00FFFF", "#0000FF", "#8B00FF", "#FF00A0", "#FFFFFF" };

        void BuildRgb()
        {
            var p = Page("ไฟ RGB");
            rgbStatus = Theme.Label("").At(p, 0, 0, 700, 32);
            rgbRead = Theme.Button("อ่านจากคีย์บอร์ด", ReadLights).At(p, 730, 0, 160, 34);
            rgbBoard = new KeyboardView { Paint6 = PreviewColor }.At(p, 0, 44, 890, 297);
            rgbBoard.KeyPicked += k =>
            {
                if (cfg.Light.Mode != 0) rgbMode.SelectedItem = LightMode.Find(0);
                cfg.KeyColors[k.Id] = cfg.Light.Color;
                rgbBoard.Invalidate();
            };
            rgbHint = Theme.Label("", Theme.Dim).At(p, 0, 350, 465, 34);
            Theme.Button("ไฟไม่ตรงปุ่ม?", MatchLeds).At(p, 470, 350, 160, 34);
            Theme.Button("ทาทุกปุ่ม", () => PaintAll(true)).At(p, 640, 350, 120, 34);
            Theme.Button("ดับทุกปุ่ม", () => PaintAll(false)).At(p, 770, 350, 120, 34);

            var ed = Theme.Area().At(p, 0, 396, 890, 246);
            Theme.Label("รูปแบบไฟ").At(ed, 16, 10, 90, 28);
            rgbMode = Theme.Combo().At(ed, 110, 10, 300, 28);
            rgbMode.Items.AddRange(LightMode.All);
            rgbMode.SelectedIndexChanged += (s, e) => Changed(() => cfg.Light.Mode = ((LightMode)rgbMode.SelectedItem).Id);

            Theme.Label("ความสว่าง").At(ed, 16, 44, 90, 32);
            rgbBright = NewSlider(100).At(ed, 104, 44, 250, 36);
            rgbBright.ValueChanged += (s, e) => Changed(() => cfg.Light.Brightness = rgbBright.Value);
            rgbBrightText = Theme.Label("", Theme.Dim).At(ed, 360, 44, 60, 32);
            Theme.Label("ความเร็ว").At(ed, 16, 82, 90, 32);
            rgbSpeed = NewSlider(4).At(ed, 104, 82, 250, 36);
            rgbSpeed.ValueChanged += (s, e) => Changed(() => cfg.Light.Speed = rgbSpeed.Value);
            rgbSpeedText = Theme.Label("", Theme.Dim).At(ed, 360, 82, 60, 32);
            Theme.Label("ทิศทาง").At(ed, 16, 122, 90, 28);
            rgbDir = Theme.Combo().At(ed, 110, 122, 300, 28);
            rgbDir.SelectedIndexChanged += (s, e) => Changed(() => cfg.Light.Direction = Math.Max(0, rgbDir.SelectedIndex));

            rgbColorful = Theme.Check("หลายสี (ให้คีย์บอร์ดไล่สีเอง)").At(ed, 470, 12, 400, 32);
            rgbColorful.CheckedChanged += (s, e) => Changed(() => cfg.Light.Colorful = rgbColorful.Checked);
            rgbLive = Theme.Check("ให้ไฟตรงกับภาพบนจอ\n(เปิดโปรแกรมทิ้งไว้)").At(ed, 680, 158, 205, 48);
            rgbLive.CheckedChanged += (s, e) => Changed(() => { cfg.PaintLive = rgbLive.Checked; if (!cfg.PaintLive) cfg.RotateOn = false; Save(); });
            Theme.Label("สี").At(ed, 470, 60, 40, 32);
            rgbColor = Theme.Button("", PickColor).At(ed, 510, 58, 130, 36);
            Theme.Button("ให้คีย์บอร์ดเล่นเอง", PlayOnBoard).At(ed, 660, 58, 215, 36);
            for (int i = 0; i < Swatches.Length; i++)
            {
                string hex = Swatches[i];
                var b = Theme.Button("", () => SetColor(hex)).At(ed, 470 + i * 42, 108, 34, 34);
                b.BackColor = LightState.Parse(hex).Value;
            }
            rgbSend = Theme.Button("ส่งไปที่คีย์บอร์ด", SendLights, true).At(ed, 470, 160, 200, 44);
            BuildRotate(ed);
            rgbResult = Theme.Label("", Theme.Dim).At(ed, 16, 208, 860, 32);
        }

        static Slider NewSlider(int max)
        {
            return new Slider { Maximum = max };
        }

        Color? PreviewColor(KeyDef k)
        {
            string hex;
            if (cfg.Light.Mode == 0) return cfg.KeyColors.TryGetValue(k.Id, out hex) ? LightState.Parse(hex) : Color.Black;
            return k.Led < 0 ? Color.Black : Color.FromArgb(rgbFrame[k.Led * 3], rgbFrame[k.Led * 3 + 1], rgbFrame[k.Led * 3 + 2]);
        }

        void Changed(Action a) { if (loading) return; a(); RefreshRgb(); }

        void RefreshRgb()
        {
            var s = cfg.Light;
            var m = LightMode.Find(s.Mode);
            bool was = loading;
            loading = true;
            rgbMode.SelectedItem = m;
            rgbBright.Value = s.Brightness; rgbBrightText.Text = s.Brightness + "%";
            rgbSpeed.Value = s.Speed; rgbSpeedText.Text = m.Speed ? (s.Speed + 1) + " / 5" : "ไม่ใช้";
            rgbSpeed.Enabled = m.Speed;
            rgbDir.Items.Clear();
            if (m.Horizontal) rgbDir.Items.AddRange(new object[] { "ซ้ายไปขวา", "ขวาไปซ้าย" });
            else if (m.Vertical) rgbDir.Items.AddRange(new object[] { "แนวตั้ง แบบ 1", "แนวตั้ง แบบ 2 (กลับทิศ)" });
            else rgbDir.Items.Add("ไม่ใช้กับรูปแบบนี้");
            rgbDir.Enabled = rgbDir.Items.Count > 1;
            rgbDir.SelectedIndex = rgbDir.Enabled ? s.Direction : 0;
            if (m.Id != 0) rgbFrame = rgbPreview.Frame(s, rgbPreview.Now);
            rgbHint.Text = m.Id == 0 ? "เลือกสี แล้วคลิกหรือลากบนปุ่มเพื่อทาสีเอง" : LightPreview.NeedsPress(m.Id) ? "▶ ตัวอย่างบนจอ ลองกดปุ่มดูได้ — ถูกใจแล้วค่อยกดส่ง" : "▶ ตัวอย่างบนจอ — ถูกใจแล้วค่อยกดส่งไปที่คีย์บอร์ด";
            rgbLive.Checked = cfg.PaintLive;
            rotateOn.Checked = cfg.RotateOn; rotateMinutes.Value = cfg.RotateMinutes;
            rgbColorful.Visible = m.Color;
            rgbColorful.Checked = m.Color ? s.Colorful : m.Id != 0;
            var c = LightState.Parse(s.Color).Value;
            rgbColor.BackColor = c; rgbColor.ForeColor = c.GetBrightness() > 0.55f ? Color.Black : Color.White;
            rgbColor.Text = s.Color;
            loading = was;
            rgbBoard.Invalidate();
            UpdateRgbStatus(true);
        }

        void UpdateRgbStatus(bool force = false)
        {
            if (rgbStatus == null || (page != "ไฟ RGB" && !force)) return;
            rgbReady = UsbLightLink.FindPath() != null;
            rgbStatus.Text = rgbReady ? "●  พร้อมสั่งไฟผ่านสาย USB" : "○  ไม่ได้ต่อสาย USB: ตั้งไฟที่ตัวคีย์บอร์ดด้วย Fn+\\ (แบบ)  Fn+Tab (สี)  Fn+↑↓ (สว่าง)  Fn+←→ (เร็ว)";
            rgbStatus.ForeColor = rgbReady ? Theme.Accent : Theme.Warn;
            rgbSend.BackColor = rgbReady ? Theme.Accent : Theme.Field;       // กดตอนไม่พร้อมจะบอกสาเหตุให้
            rgbSend.ForeColor = rgbReady ? Color.Black : Theme.Dim;
            rgbRead.ForeColor = rgbReady ? Theme.Text : Theme.Dim;
        }

        void SetColor(string hex)
        {
            cfg.Light.Color = hex;
            if (LightMode.Find(cfg.Light.Mode).Color) cfg.Light.Colorful = false;
            RefreshRgb();
        }

        void PickColor()
        {
            using (var d = new ColorDialog { FullOpen = true, Color = LightState.Parse(cfg.Light.Color).Value })
                if (d.ShowDialog(this) == DialogResult.OK) SetColor(LightState.ToHex(d.Color));
        }

        void PaintAll(bool on)
        {
            cfg.Light.Mode = 0;
            cfg.KeyColors.Clear();
            if (on) foreach (var k in Keys6.All.Where(k => k.Led >= 0)) cfg.KeyColors[k.Id] = cfg.Light.Color;
            RefreshRgb();
        }

        /// <summary>ทำงานกับ USB นอกเธรดหน้าจอ แล้วรายงานผลกลับมา</summary>
        void RunLights(string doing, Func<ILightLink, LightState> work, Action<LightState> done)
        {
            if (rgbBusy) return;
            if (live.Playing) { StopLive(); ShowLive(); }       // ใช้ช่อง USB ทีละงาน
            StopPaint();
            rgbBusy = true;
            UpdateRgbStatus();
            rgbResult.ForeColor = Theme.Dim; rgbResult.Text = doing;
            Task.Factory.StartNew(() => { using (var link = new UsbLightLink()) return work(link); }).ContinueWith(t => Ui(() =>
            {
                rgbBusy = false;
                if (t.IsFaulted)
                {
                    onBoard = false;
                    var ex = t.Exception.GetBaseException();
                    rgbResult.ForeColor = Theme.Warn;
                    rgbResult.Text = "ไม่สำเร็จ: " + ex.Message + (ex is IOException && rgbReady ? " — ถ้าเปิดโปรแกรมของ EGA อยู่ ให้ปิดก่อนแล้วลองใหม่" : "");
                }
                else { rgbResult.ForeColor = Theme.Accent; done(t.Result); }
                UpdateRgbStatus();
            }));
        }

        void StartPaint()
        {
            if (live.Playing) { StopLive(); ShowLive(); }
            var colors = cfg.KeyColors.ToDictionary(e => e.Key, e => LightState.Parse(e.Value).Value);
            painted = cfg.Light.Copy();
            var state = painted;
            paint.Source = () => paintPreview.Frame(state, paintPreview.Now);
            paint.Fixed = state.Mode != 0 ? null : LightProtocol.KeyFrame(k => { Color c; return colors.TryGetValue(k.Id, out c) ? c : Color.Black; }, k => k.Led, cfg.Light.Brightness);
            paint.Play(LiveEffect.Presets.First(e => !e.IsMusic));
            RestartRotate();
            cfg.PaintOn = true; Save();
        }

        void StopPaint()
        {
            if (!paint.Playing) return;
            paint.Stop();
            cfg.PaintOn = false; Save();
        }

        /// <summary>หยุดไฟสดทั้งหมด แล้วให้คีย์บอร์ดเล่นค่าที่บันทึกเอง (ใช้กับโหมดสาย USB; Bluetooth มีค่าไฟแยกอีกชุด)</summary>
        void PlayOnBoard()
        {
            if (rgbBusy) return;
            cfg.RotateOn = false; cfg.PaintLive = false;
            RefreshRgb();
            onBoard = true;
            SendLights();
        }

        bool onBoard;
        bool? usbSeen;
        int usbTick;

        void LogUsb(string what, LightState s)
        {
            try { File.AppendAllText(Path.Combine(Path.GetDirectoryName(path), "usb-light.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + " " + what + (s == null ? "" : ": แบบ " + s.Mode + " สว่าง " + s.Brightness + " เร็ว " + s.Speed + " หลายสี " + s.Colorful + " " + s.Color) + Environment.NewLine); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>จดค่าที่เหลือในคีย์บอร์ดทันทีที่เสียบสายกลับ เพื่อรู้ว่ามันจำค่าได้หรือไม่</summary>
        void TickUsb()
        {
            if (++usbTick % 20 != 0) return;        // ราววินาทีละครั้ง
            bool now = UsbLightLink.FindPath() != null;
            if (usbSeen == now) return;
            bool back = usbSeen == false && now;
            usbSeen = now;
            if (!back) { if (!now) LogUsb("ถอดสาย", null); return; }
            var saved = cfg.SavedLight;
            Task.Factory.StartNew(() =>
            {
                for (int i = 0; ; i++)
                {
                    try { using (var link = new UsbLightLink()) return LightProtocol.Read(link); }
                    catch (IOException) { if (i == 4) throw; System.Threading.Thread.Sleep(300); }
                }
            }).ContinueWith(t => Ui(() =>
            {
                if (t.IsFaulted) { LogUsb("เสียบกลับ แต่อ่านไม่ได้: " + t.Exception.GetBaseException().Message, null); return; }
                LogUsb("เสียบกลับ คีย์บอร์ดเหลือ", t.Result);
                if (saved == null || rgbBusy) return;
                bool kept = t.Result.Same(saved);
                rgbResult.ForeColor = kept ? Theme.Accent : Theme.Warn;
                rgbResult.Text = kept ? "เสียบสายกลับแล้ว คีย์บอร์ดยังจำค่าไฟของโหมดสาย USB ได้" : "เสียบสายกลับแล้ว: คีย์บอร์ดลืมค่าที่บันทึก กลับไปเป็น " + LightMode.Find(t.Result.Mode);
            }));
        }

        void SendLights()
        {
            Save();
            var copy = Config.Parse(cfg.ToJson());      // กันค่าเปลี่ยนระหว่างส่ง
            RunLights("กำลังส่ง…", link =>
            {
                LightProtocol.Write(link, copy.Light, k => { string hex; return copy.KeyColors.TryGetValue(k.Id, out hex) ? LightState.Parse(hex).Value : Color.Black; });
                return LightProtocol.Read(link);     // เก็บค่าตามที่คีย์บอร์ดถือไว้จริง
            }, s =>
            {
                // บันทึกลงคีย์บอร์ดก่อนเสมอ ถอดสายแล้วจะได้เหลือค่าที่ตั้ง ไฟสดเล่นทับอีกชั้นเท่านั้น
                cfg.SavedLight = s.Copy(); Save();
                LogUsb("บันทึก", s);
                if (cfg.PaintLive) StartPaint();
                rgbResult.Text = onBoard ? "คีย์บอร์ดเล่นเองแล้ว ปิดโปรแกรมได้ — แต่ไฟตอนใช้ Bluetooth ต้องตั้งด้วยปุ่ม Fn"
                    : cfg.PaintLive ? "บันทึกแล้ว และกำลังแสดงภาพจากคอม (เปิดโปรแกรมทิ้งไว้)" : "บันทึกลงคีย์บอร์ดแล้ว ไฟที่เห็นตอนนี้มาจากตัวคีย์บอร์ดเอง";
                onBoard = false;
            });
        }

        /// <summary>วัดผัง LED จากบอร์ดจริง ใช้ช่องไฟชั่วคราวจึงยกเลิกได้โดยไฟเดิมไม่หาย</summary>
        void MatchLeds()
        {
            if (rgbBusy) return;
            Dictionary<string, int> map;
            if (UsbLightLink.FindPath() == null) { Warn("เสียบสาย USB และเลื่อนสวิตช์คีย์บอร์ดเป็นโหมดสายก่อน"); return; }
            if (live.Playing) { StopLive(); ShowLive(); }
            StopPaint();
            using (var f = new LedMapForm(live, hook))
            {
                matching = true;
                bool ok = f.ShowDialog(this) == DialogResult.OK;
                matching = false;
                if (!ok) { SendLights(); return; }       // การตรวจเขียนทับไฟเดิมไปแล้ว จึงส่งค่าที่ตั้งไว้กลับ
                map = f.Mapper.Map();
                if (f.Stored) cfg.StoredLedMap = map; else cfg.LedMap = map;
                if (!f.Stored) cfg.PaintLive = true;
            }
            Keys6.ApplyLeds(cfg.LedMap, cfg.StoredLedMap);
            Save(); RefreshRgb();
            int moved = map.Count(e => e.Value != Keys6.DefaultLeds[e.Key]);
            SendLights();
            Warn(moved == 0 ? "ผังเดิมตรงทุกปุ่มอยู่แล้ว" : "บันทึกผังไฟของบอร์ดนี้แล้ว (ต่างจากผังเดิม " + moved + " ปุ่ม)");
        }

        void ReadLights()
        {
            RunLights("กำลังอ่าน…", LightProtocol.Read, s =>
            {
                cfg.Light = s;
                RefreshRgb();
                rgbResult.Text = "อ่านค่าปัจจุบันแล้ว: " + LightMode.Find(s.Mode);
            });
        }
    }
}
