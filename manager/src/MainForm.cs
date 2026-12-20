using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Cmk6
{
    partial class MainForm : Form
    {
        class KeyItem
        {
            public string Id, Text;
            public override string ToString() { return Text; }
            public static KeyItem Of(KeyDef k) { return new KeyItem { Id = k.Id, Text = k.Label == k.Id ? k.Label : k.Label + "   (" + k.Id + ")" }; }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "CMK6Manager";
        readonly string path;
        readonly Engine engine;
        readonly Hook hook;
        Config cfg { get { return engine.Cfg; } }

        readonly Dictionary<string, Panel> pages = new Dictionary<string, Panel>();
        readonly Dictionary<string, RoundButton> nav = new Dictionary<string, RoundButton>();
        string page;
        bool loading, exiting;
        Label status, usingLabel, title, subtitle;
        Panel side;
        CheckBox enabled;
        ComboBox profileBox;
        NotifyIcon tray;
        ToolStripMenuItem trayEnabled;
        readonly Timer timer = new Timer { Interval = 400 };
        uint lastPid;
        string lastProcess = "";

        public MainForm(Engine e, Hook h, string configPath)
        {
            engine = e; hook = h; path = configPath;
            Theme.Set(LightState.Parse(cfg.BgColor).Value, cfg.BgImage && File.Exists(BgFile));
            SuspendLayout(); DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = "CMK6 Manager";
            Font = Theme.Ui; BackColor = Theme.Bg; ForeColor = Theme.Text;
            ClientSize = new Size(Theme.S(1080), Theme.S(720));
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Icon = MakeIcon();

            BuildHeader();
            BuildKeys(); BuildMacros(); BuildProfiles(); BuildTester(); BuildRgb(); BuildLive(); BuildLights(); BuildSettings();
            int y = 66, at = 0;
            foreach (var n in pages.Keys)
            {
                string name = n;
                var b = Theme.Button(n, () => Go(name)).At(side, 10, y, 146, 40);
                b.Nav = true; b.Glyph = About[at++, 0];
                nav[n] = b;
                y += 44;
            }
            Theme.Label("ปิดฉุกเฉิน\nCtrl+Alt+F12\n(F12 = Fn และ =)", Theme.Dim).At(side, 16, 648, 144, 62);
            ResumeLayout(true);

            BuildTray();
            engine.EnabledChanged = () => Ui(() => { Save(); RefreshHeader(); tray.ShowBalloonTip(1500, "CMK6 Manager", cfg.Enabled ? "เปิดการรีแมปแล้ว" : "ปิดการรีแมปแล้ว", ToolTipIcon.Info); });
            engine.Error = m => Ui(() => tray.ShowBalloonTip(4000, "CMK6 Manager", m, ToolTipIcon.Warning));
            timer.Tick += (s, a) => Poll();
            timer.Start();
            SystemEvents.SessionSwitch += OnSession;
            SystemEvents.PowerModeChanged += OnPower;
            ApplyBackground(Theme.Palette);
            Go("ตั้งค่าปุ่ม");
            Poll();
        }

        // ---------- ทั่วไป ----------
        void Ui(Action a) { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); }
        void OnSession(object s, SessionSwitchEventArgs e) { hook.Reinstall(); }
        void OnPower(object s, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) hook.Reinstall(); }

        bool Save()
        {
            try { cfg.Save(path); return true; }
            catch (Exception ex) { Warn("บันทึกการตั้งค่าไม่ได้: " + ex.Message); return false; }
        }
        void Warn(string m) { MessageBox.Show(this, m, "CMK6 Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        bool Ask(string m) { return MessageBox.Show(this, m, "CMK6 Manager", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes; }

        Panel Page(string name)
        {
            var p = new SmoothPanel { BackColor = Theme.Bg, Visible = false, Tag = "page" }.At(this, 176, 62, 892, 650);
            pages[name] = p;
            return p;
        }

        public IEnumerable<string> PageNames { get { return pages.Keys; } }
        public void Go(string name)
        {
            StopCapture();
            page = name;
            foreach (var p in pages)
            {
                p.Value.Visible = p.Key == name;
                nav[p.Key].Selected = p.Key == name; nav[p.Key].Invalidate();
            }
            title.Text = name; subtitle.Text = About[pages.Keys.ToList().IndexOf(name), 1];
            UpdateTesting();
            RefreshAll();
            if (name == "ทดสอบปุ่ม") tester.Focus();
        }

        static Icon MakeIcon()
        {
            var b = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(b))
            using (var br = new SolidBrush(Theme.Accent))
            {
                g.Clear(Color.Transparent);
                g.FillRectangle(br, 1, 7, 30, 19);
                for (int y = 0; y < 2; y++) for (int x = 0; x < 5; x++) g.FillRectangle(Brushes.Black, 4 + x * 5, 10 + y * 5, 3, 3);
                g.FillRectangle(Brushes.Black, 8, 20, 16, 3);
            }
            return Icon.FromHandle(b.GetHicon());
        }

        // ไอคอนและคำอธิบายของแต่ละหน้า เรียงตามเมนู
        static readonly string[,] About =
        {
            { "\uE765", "เปลี่ยนหน้าที่ของแต่ละปุ่ม" }, { "\uE7C8", "ชุดคำสั่งที่เล่นด้วยปุ่มเดียว" }, { "\uE77B", "แยกชุดปุ่มตามเกมหรือโปรแกรม" }, { "\uE73E", "เช็กว่าทุกปุ่มทำงานครบ" },
            { "\uE706", "เลือกรูปแบบไฟและสีของคีย์บอร์ด" }, { "\uE790", "ออกแบบเอฟเฟกต์เอง และไฟตามเพลง" }, { "\uE945", "สั่งงานที่ตัวคีย์บอร์ดโดยไม่ต้องใช้โปรแกรม" }, { "\uE713", "หน้าตาและการทำงานของโปรแกรม" }
        };

        void BuildHeader()
        {
            side = new SmoothPanel { BackColor = Theme.Panel, Tag = "area" }.At(this, 0, 0, 166, 720);
            var logo = Theme.Label("\uE765", Theme.Accent).At(side, 14, 14, 34, 36);
            logo.Font = new Font(Theme.Icons.FontFamily, 18f);
            Theme.Label("CMK6 Manager").At(side, 50, 11, 112, 22).Font = new Font(Theme.Ui, FontStyle.Bold);
            Theme.Label(VersionName, Theme.Dim).At(side, 50, 33, 112, 20);
            status = Theme.Label("").At(side, 16, 548, 146, 44);
            usingLabel = Theme.Label("", Theme.Dim).At(side, 16, 594, 146, 44);
            title = Theme.Label("").At(this, 178, 5, 440, 30);
            title.Font = Theme.Big;
            subtitle = Theme.Label("", Theme.Dim).At(this, 178, 34, 440, 22);
            Theme.Label("โปรไฟล์").At(this, 640, 14, 60, 32);
            profileBox = Theme.Combo().At(this, 702, 15, 194, 30);
            profileBox.SelectedIndexChanged += (s, e) =>
            {
                if (loading || profileBox.SelectedItem == null) return;
                engine.Mutate(() => cfg.Active = (string)profileBox.SelectedItem);
                engine.Use(cfg.Find(cfg.Active));
                Save(); RefreshAll();
            };
            enabled = Theme.Check("เปิดใช้งานรีแมป", true).At(this, 914, 12, 160, 36);
            enabled.CheckedChanged += (s, e) => { if (!loading) SetEnabled(enabled.Checked); };
        }

        void SetEnabled(bool on) { engine.Mutate(() => cfg.Enabled = on); Save(); RefreshHeader(); }

        void BuildTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("เปิดหน้าต่าง", null, (s, e) => ShowMe());
            trayEnabled = new ToolStripMenuItem("เปิดใช้งานรีแมป", null, (s, e) => SetEnabled(!cfg.Enabled));
            menu.Items.Add(trayEnabled);
            menu.Items.Add("ออกจากโปรแกรม", null, (s, e) => { exiting = true; Close(); });
            tray = new NotifyIcon { Icon = Icon, Text = "CMK6 Manager", ContextMenuStrip = menu };
            tray.DoubleClick += (s, e) => ShowMe();
        }
        public void ShowTray() { tray.Visible = true; ResumeLive(); RefreshLive(); }
        public void ShowMe() { Show(); WindowState = FormWindowState.Normal; Activate(); UpdateTesting(); }
        public void ShowMeFromAnyThread() { Ui(ShowMe); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.Chrome(this);
            Native.RegisterKeyboard(Handle);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                StopCapture();
                Hide();
                UpdateTesting();
                tray.ShowBalloonTip(1500, "CMK6 Manager", "ยังทำงานอยู่ที่ไอคอนมุมขวาล่าง", ToolTipIcon.Info);
                return;
            }
            timer.Stop(); liveTimer.Stop(); updateTimer.Stop(); hook.KeySeen = null;
            live.Stop(); paint.Stop();
            SystemEvents.SessionSwitch -= OnSession;
            SystemEvents.PowerModeChanged -= OnPower;
            tray.Visible = false;
            base.OnFormClosing(e);
        }

        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); StopCapture(); UpdateTesting(); }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); UpdateTesting(); }

        void Poll()
        {
            string mode = Devices.Current();
            engine.SetState(connected: mode != null);
            UpdateRgbStatus();

            Profile target = cfg.Find(cfg.Active);
            if (cfg.AutoSwitch)
            {
                uint pid;
                Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
                if (pid != lastPid)
                {
                    lastPid = pid; lastProcess = "";
                    try { using (var p = Process.GetProcessById((int)pid)) lastProcess = p.ProcessName; }
                    catch (ArgumentException) { }           // โปรแกรมปิดไปแล้ว
                    catch (InvalidOperationException) { }
                }
                if (lastProcess != "") target = cfg.Profiles.FirstOrDefault(p => ProcName(p.Process).Equals(lastProcess, StringComparison.OrdinalIgnoreCase)) ?? target;
            }
            engine.Use(target);

            status.Text = (mode != null ? "●  เชื่อมต่อแล้ว\n     " : "○  ") + Devices.Label(mode);
            status.ForeColor = mode != null ? Theme.Accent : Theme.Warn;
            usingLabel.Text = hook.InstallError ?? (!cfg.Enabled ? "รีแมปปิดอยู่" : engine.Suspended ? "พักรีแมประหว่างทดสอบปุ่ม" : !engine.Active ? "พักไว้จนกว่าจะต่อ CMK6" : "กำลังใช้: " + engine.Current.Name);
        }

        static string ProcName(string s) { s = s.Trim(); return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 4) : s; }

        void RefreshHeader()
        {
            loading = true;
            profileBox.Items.Clear();
            profileBox.Items.AddRange(cfg.Profiles.Select(p => (object)p.Name).ToArray());
            profileBox.SelectedItem = cfg.Active;
            enabled.Checked = trayEnabled.Checked = cfg.Enabled;
            loading = false;
            Poll();
        }

        void RefreshAll()
        {
            Keys6.ApplyLeds(cfg.LedMap, cfg.StoredLedMap);
            if (trayEnabled == null) return;
            RefreshHeader();
            RefreshKeys(); RefreshMacros(); RefreshProfiles(); RefreshSettings(); RefreshRgb(); RefreshLive();
        }

        // ---------- การรับปุ่มจากผู้ใช้ ----------
        Action captureEnded;
        void StartCapture(Action<KeyDef, bool> cb, Action ended)
        {
            StopCapture();
            captureEnded = ended;
            engine.Capture((k, d) => Ui(() => { if (captureEnded != null) cb(k, d); }));
        }
        void StopCapture()
        {
            if (captureEnded == null) return;
            engine.Capture(null);
            var e = captureEnded; captureEnded = null;
            e();
        }

        // ---------- หน้า: ตั้งค่าปุ่ม ----------
        KeyboardView board;
        RadioButton baseLayer, fnLayer;
        Label picked, hint;
        ComboBox kind, outKey, outMacro;
        CheckBox[] mods;
        Button record;
        TextBox outText, outRun, outArgs;
        Panel pKey, pText, pMacro, pRun;
        static readonly string[] Kinds = { "", "key", "text", "macro", "run", "disable" };

        Profile Editing { get { return cfg.Find(cfg.Active); } }
        Dictionary<string, Act> Map { get { return fnLayer.Checked ? Editing.Layer : Editing.Base; } }

        void BuildKeys()
        {
            var p = Page("ตั้งค่าปุ่ม");
            baseLayer = new Pill { Text = "ปกติ", Checked = true, ForeColor = Theme.Text, BackColor = Color.Transparent, Cursor = Cursors.Hand }.At(p, 0, 0, 80, 30);
            fnLayer = new Pill { Text = "เลเยอร์ 2", ForeColor = Theme.Text, BackColor = Color.Transparent, Cursor = Cursors.Hand }.At(p, 86, 0, 100, 30);
            hint = Theme.Label("", Theme.Dim).At(p, 196, 0, 690, 30);
            baseLayer.CheckedChanged += (s, e) => RefreshKeys();
            board = new KeyboardView().At(p, 0, 36, 890, 436);
            board.Caption = k => { Act a; return Map.TryGetValue(k.Id, out a) ? a.Describe() : ""; };
            board.KeyPicked += k => RefreshKeys();

            var ed = Theme.Area().At(p, 0, 484, 890, 158);
            picked = Theme.Label("").At(ed, 16, 10, 250, 32);
            picked.Font = Theme.Big;
            kind = Theme.Combo().At(ed, 16, 52, 230, 28);
            kind.Items.AddRange(new object[] { "ค่าเดิมของปุ่ม", "ส่งปุ่มอื่น / คีย์ลัด", "พิมพ์ข้อความ", "รันมาโคร", "เปิดโปรแกรม / เว็บ", "ปิดปุ่มนี้" });
            kind.SelectedIndexChanged += (s, e) => ShowKind();
            Theme.Button("ใช้กับปุ่มนี้", ApplyKey, true).At(ed, 16, 104, 120, 36);
            Theme.Button("ล้าง", () => { kind.SelectedIndex = 0; ApplyKey(); }).At(ed, 146, 104, 100, 36);

            pKey = new SmoothPanel().At(ed, 270, 8, 610, 142);
            mods = Keys6.Mods.Select((m, i) => Theme.Check(m).At(pKey, i * 80, 6, 76, 30)).ToArray();
            outKey = Theme.Combo().At(pKey, 0, 44, 300, 28);
            outKey.Items.AddRange(Keys6.All.Where(k => k.Vk != 0).Select(k => (object)KeyItem.Of(k)).ToArray());
            record = Theme.Button("", RecordCombo).At(pKey, 314, 41, 220, 34);
            Theme.Label("ติ๊กปุ่มร่วมแล้วเลือกปุ่มหลัก หรือกดบันทึกแล้วกดคีย์ลัดจริงได้เลย", Theme.Dim).At(pKey, 0, 88, 600, 30);

            pText = new SmoothPanel().At(ed, 270, 8, 610, 142);
            outText = Theme.Box(true).At(pText, 0, 4, 604, 134);

            pMacro = new SmoothPanel().At(ed, 270, 8, 610, 142);
            outMacro = Theme.Combo().At(pMacro, 0, 44, 300, 28);
            Theme.Button("จัดการมาโคร", () => Go("มาโคร")).At(pMacro, 314, 41, 140, 34);

            pRun = new SmoothPanel().At(ed, 270, 8, 610, 142);
            Theme.Label("โปรแกรม ไฟล์ โฟลเดอร์ หรือ https://...", Theme.Dim).At(pRun, 0, 0, 400, 24);
            outRun = Theme.Box().At(pRun, 0, 28, 480, 28);
            Theme.Button("เลือกไฟล์", () => { using (var d = new OpenFileDialog()) if (d.ShowDialog(this) == DialogResult.OK) outRun.Text = d.FileName; }).At(pRun, 490, 25, 110, 32);
            Theme.Label("อาร์กิวเมนต์ (ไม่บังคับ)", Theme.Dim).At(pRun, 0, 66, 400, 24);
            outArgs = Theme.Box().At(pRun, 0, 94, 480, 28);
            SetRecordText(false);
        }

        void SetRecordText(bool on)
        {
            record.Text = on ? "กดปุ่มที่ต้องการ…" : "บันทึกจากคีย์บอร์ด";
            record.BackColor = on ? Theme.Warn : Theme.Field;
            record.ForeColor = on ? Color.Black : Theme.Text;
        }

        static string ModName(string id)
        {
            switch (id) { case "LCtrl": case "RCtrl": return "Ctrl"; case "LShift": case "RShift": return "Shift"; case "LAlt": case "RAlt": return "Alt"; case "LWin": return "Win"; }
            return null;
        }

        void RecordCombo()
        {
            if (captureEnded != null) { StopCapture(); return; }
            var on = new HashSet<string>();
            StartCapture((k, down) =>
            {
                string m = ModName(k.Id);
                if (m != null && down) { on.Add(m); return; }
                if (m == null && !down) return;     // ปล่อยปุ่มที่กดมาก่อนเริ่มบันทึก
                if (m != null) { if (!on.Contains(m)) return; on.Clear(); }     // กดแต่ปุ่มร่วมเดี่ยว ๆ
                SetCombo(on, k.Id);
                StopCapture();
            }, () => SetRecordText(false));
            SetRecordText(true);
        }

        void SetCombo(ICollection<string> on, string keyId)
        {
            foreach (var c in mods) c.Checked = on.Contains(c.Text);
            outKey.SelectedItem = outKey.Items.Cast<KeyItem>().FirstOrDefault(i => i.Id == keyId);
        }

        void ShowKind()
        {
            string k = Kinds[Math.Max(0, kind.SelectedIndex)];
            pKey.Visible = k == "key"; pText.Visible = k == "text"; pMacro.Visible = k == "macro"; pRun.Visible = k == "run";
        }

        void RefreshKeys()
        {
            if (kind == null || Editing == null) return;
            if (board.Selected == null) board.Selected = Keys6.ById["CapsLock"];
            board.LayerKey = Editing.LayerKey;
            hint.Text = fnLayer.Checked
                ? (Editing.LayerKey == "" ? "ยังไม่ได้เลือกปุ่มเลเยอร์ — ไปที่หน้า “โปรไฟล์” เพื่อเลือก" : "ทำงานเมื่อกด " + Keys6.ById[Editing.LayerKey].Label + " ค้างไว้")
                : "คลิกปุ่มบนผังเพื่อแก้ไข • กำลังแก้โปรไฟล์ “" + Editing.Name + "”";
            outMacro.Items.Clear();
            outMacro.Items.AddRange(cfg.Macros.Select(m => (object)m.Name).ToArray());
            picked.Text = "ปุ่ม " + board.Selected.Label;

            Act a;
            Map.TryGetValue(board.Selected.Id, out a);
            kind.SelectedIndex = a == null ? 0 : Array.IndexOf(Kinds, a.Type);
            SetCombo(new string[0], null);
            outText.Text = outRun.Text = outArgs.Text = "";
            if (a != null) switch (a.Type)
            {
                case "key":
                    var parts = a.Value.Split('+');
                    var last = parts[parts.Length - 1];
                    // ปลายทางสุดท้ายอาจเป็นชื่อปุ่มร่วมล้วน เช่น "Ctrl"
                    SetCombo(parts.Take(parts.Length - 1).ToArray(), Keys6.ParseCombo(last)[0].Id);
                    break;
                case "text": outText.Text = a.Value; break;
                case "macro": outMacro.SelectedItem = a.Value; break;
                case "run": outRun.Text = a.Value; outArgs.Text = a.Args; break;
            }
            ShowKind();
            board.Invalidate();
        }

        void ApplyKey()
        {
            string id = board.Selected.Id, type = Kinds[Math.Max(0, kind.SelectedIndex)];
            if (type != "" && id == Editing.LayerKey) { Warn("ปุ่มนี้ถูกใช้เป็นปุ่มเลเยอร์อยู่ เปลี่ยนได้ที่หน้า “โปรไฟล์”"); return; }
            var a = new Act { Type = type, Value = "", Args = "" };
            string problem = null;
            switch (type)
            {
                case "key":
                    var item = outKey.SelectedItem as KeyItem;
                    if (item == null) problem = "เลือกปุ่มปลายทางก่อน";
                    else a.Value = string.Join("+", mods.Where(m => m.Checked).Select(m => m.Text).Concat(new[] { item.Id }));
                    break;
                case "text": a.Value = outText.Text; if (a.Value == "") problem = "พิมพ์ข้อความก่อน"; break;
                case "macro": a.Value = outMacro.SelectedItem as string; if (a.Value == null) problem = "เลือกมาโครก่อน (สร้างได้ที่หน้า “มาโคร”)"; break;
                case "run": a.Value = outRun.Text.Trim().Trim('"'); a.Args = outArgs.Text; if (a.Value == "") problem = "ใส่โปรแกรมหรือลิงก์ก่อน"; break;
            }
            if (problem != null) { Warn(problem); return; }
            var map = Map;
            engine.Mutate(() => { if (type == "") map.Remove(id); else map[id] = a; });
            Save(); RefreshKeys();
        }

        // ---------- หน้า: มาโคร ----------
        ListBox macroList;
        TextBox macroName, macroScript;
        NumberBox macroRepeat;
        CheckBox macroHold;
        Button macroRec;
        Panel macroEd;

        void BuildMacros()
        {
            var p = Page("มาโคร");
            macroList = Theme.List().At(p, 0, 0, 220, 590);
            macroList.SelectedIndexChanged += (s, e) => { if (!loading) ShowMacro(); };
            Theme.Button("+ มาโครใหม่", NewMacro, true).At(p, 0, 602, 220, 38);
            macroEd = Theme.Area().At(p, 236, 0, 654, 640);
            Theme.Label("ชื่อ").At(macroEd, 16, 14, 50, 28);
            macroName = Theme.Box().At(macroEd, 70, 14, 300, 28);
            Theme.Label("คำสั่ง (บรรทัดละ 1 คำสั่ง)").At(macroEd, 16, 52, 300, 26);
            macroScript = Theme.Box(true).At(macroEd, 16, 80, 622, 330);
            macroScript.Font = Theme.Mono;
            Theme.Label("key Ctrl+C      กดแล้วปล่อย          down W / up W     กดค้าง / ปล่อย\nwait 100          รอ (มิลลิวินาที)       text สวัสดี             พิมพ์ข้อความ\nกดปุ่มที่ผูกมาโครซ้ำขณะทำงาน = หยุด", Theme.Dim).At(macroEd, 16, 416, 622, 72);
            Theme.Label("เล่นซ้ำ (รอบ)").At(macroEd, 16, 500, 100, 28);
            macroRepeat = new NumberBox { Minimum = 1, Maximum = 1000, BackColor = Theme.Field, ForeColor = Theme.Text }.At(macroEd, 116, 499, 104, 30);
            macroHold = Theme.Check("วนไปเรื่อย ๆ ขณะกดปุ่มค้าง").At(macroEd, 240, 499, 300, 30);
            macroHold.CheckedChanged += (s, e) => macroRepeat.Enabled = !macroHold.Checked;
            macroRec = Theme.Button("", RecordMacro).At(macroEd, 16, 552, 200, 38);
            Theme.Button("บันทึก", SaveMacro, true).At(macroEd, 418, 552, 110, 38);
            Theme.Button("ลบ", DeleteMacro).At(macroEd, 538, 552, 100, 38);
            SetMacroRecText(false);
        }

        void SetMacroRecText(bool on)
        {
            macroRec.Text = on ? "■ หยุดอัด" : "● อัดจากคีย์บอร์ด";
            macroRec.BackColor = on ? Theme.Warn : Theme.Field;
            macroRec.ForeColor = on ? Color.Black : Theme.Text;
        }

        Macro SelMacro { get { return macroList.SelectedItem == null ? null : cfg.FindMacro((string)macroList.SelectedItem); } }

        void RefreshMacros(string select = null)
        {
            select = select ?? macroList.SelectedItem as string;
            loading = true;
            macroList.Items.Clear();
            macroList.Items.AddRange(cfg.Macros.Select(m => (object)m.Name).ToArray());
            macroList.SelectedItem = select;
            if (macroList.SelectedIndex < 0 && macroList.Items.Count > 0) macroList.SelectedIndex = 0;
            loading = false;
            ShowMacro();
        }

        void ShowMacro()
        {
            StopCapture();
            var m = SelMacro;
            macroEd.Visible = m != null;
            if (m == null) return;
            macroName.Text = m.Name;
            macroScript.Text = m.Script.Replace("\r", "").Replace("\n", "\r\n");
            macroHold.Checked = m.Repeat == 0;
            macroRepeat.Value = Math.Max(1, m.Repeat);
        }

        static string Unique(string baseName, Func<string, bool> taken)
        {
            string n = baseName;
            for (int i = 2; taken(n); i++) n = baseName + " " + i;
            return n;
        }

        void NewMacro()
        {
            var m = new Macro { Name = Unique("มาโคร", n => cfg.FindMacro(n) != null) };
            engine.Mutate(() => cfg.Macros.Add(m));
            Save(); RefreshMacros(m.Name);
        }

        IEnumerable<Act> AllActs { get { return cfg.Profiles.SelectMany(p => p.Base.Values.Concat(p.Layer.Values)); } }

        void SaveMacro()
        {
            StopCapture();
            var m = SelMacro;
            string name = macroName.Text.Trim(), err;
            if (name == "") { Warn("ใส่ชื่อมาโครก่อน"); return; }
            if (name != m.Name && cfg.FindMacro(name) != null) { Warn("มีมาโครชื่อนี้แล้ว"); return; }
            if (MacroScript.Parse(macroScript.Text, out err) == null) { Warn(err); return; }
            engine.Mutate(() =>
            {
                foreach (var a in AllActs.Where(a => a.Type == "macro" && a.Value == m.Name)) a.Value = name;
                m.Name = name; m.Script = macroScript.Text; m.Repeat = macroHold.Checked ? 0 : (int)macroRepeat.Value;
            });
            Save(); RefreshMacros(name);
        }

        void DeleteMacro()
        {
            var m = SelMacro;
            int used = AllActs.Count(a => a.Type == "macro" && a.Value == m.Name);
            if (!Ask("ลบมาโคร “" + m.Name + "”?" + (used > 0 ? "\nปุ่ม " + used + " ปุ่มที่ใช้มาโครนี้จะกลับเป็นค่าเดิม" : ""))) return;
            engine.Mutate(() =>
            {
                foreach (var p in cfg.Profiles)
                    foreach (var d in new[] { p.Base, p.Layer })
                        foreach (var k in d.Where(e => e.Value.Type == "macro" && e.Value.Value == m.Name).Select(e => e.Key).ToList()) d.Remove(k);
                cfg.Macros.Remove(m);
            });
            Save(); RefreshMacros();
        }

        void RecordMacro()
        {
            if (captureEnded != null) { StopCapture(); return; }
            var sb = new StringBuilder();
            var sw = new Stopwatch();
            var down = new HashSet<string>();
            StartCapture((k, d) =>
            {
                if (!d && !down.Remove(k.Id)) return;
                if (sw.IsRunning && sw.ElapsedMilliseconds >= 5) sb.Append("wait ").Append(Math.Min(600000, sw.ElapsedMilliseconds)).Append("\r\n");
                sw.Restart();
                if (d) down.Add(k.Id);
                sb.Append(d ? "down " : "up ").Append(k.Id).Append("\r\n");
            }, () =>
            {
                foreach (var id in down) sb.Append("up ").Append(id).Append("\r\n");
                if (sb.Length > 0) macroScript.Text = macroScript.Text.TrimEnd() + (macroScript.Text.Trim() == "" ? "" : "\r\n") + sb;
                SetMacroRecText(false);
            });
            SetMacroRecText(true);
        }

        // ---------- หน้า: โปรไฟล์ ----------
        ListBox profList;
        TextBox profName;
        ComboBox profProc, profLayer;
        CheckBox autoSwitch;

        void BuildProfiles()
        {
            var p = Page("โปรไฟล์");
            profList = Theme.List().At(p, 0, 0, 220, 540);
            profList.SelectedIndexChanged += (s, e) => { if (!loading) ShowProfile(); };
            Theme.Button("+ โปรไฟล์ใหม่", () => AddProfile(new Profile { Name = "โปรไฟล์ใหม่" }), true).At(p, 0, 552, 220, 38);
            Theme.Button("ทำสำเนา", () =>
            {
                var c = Config.Parse(cfg.ToJson()).Find(SelProfile.Name);
                c.Name += " (สำเนา)"; c.Process = "";
                AddProfile(c);
            }).At(p, 0, 602, 106, 38);
            Theme.Button("ลบ", DeleteProfile).At(p, 114, 602, 106, 38);

            var ed = Theme.Area().At(p, 236, 0, 654, 640);
            Theme.Label("ชื่อ").At(ed, 16, 16, 180, 28);
            profName = Theme.Box().At(ed, 200, 16, 300, 28);
            Theme.Label("ใช้อัตโนมัติกับโปรแกรม").At(ed, 16, 64, 180, 28);
            profProc = Theme.Combo(true).At(ed, 200, 64, 300, 28);
            profProc.DropDown += (s, e) => FillProcesses();
            Theme.Label("เช่น chrome หรือ game.exe — เว้นว่างถ้าไม่ต้องการ", Theme.Dim).At(ed, 200, 94, 440, 26);
            Theme.Label("ปุ่มเลเยอร์ 2 (กดค้าง)").At(ed, 16, 136, 180, 28);
            profLayer = Theme.Combo().At(ed, 200, 136, 300, 28);
            profLayer.Items.Add(new KeyItem { Id = "", Text = "ไม่ใช้" });
            profLayer.Items.AddRange(Keys6.All.Where(k => k.Row >= 0 && k.Vk != 0).Select(k => (object)KeyItem.Of(k)).ToArray());
            Theme.Label("ปุ่ม Fn ของ CMK6 ทำงานในตัวคีย์บอร์ดและไม่ส่งมาถึง Windows จึงเลือกไม่ได้\nแนะนำ CapsLock หรือ Alt ขวา (RAlt)", Theme.Dim).At(ed, 200, 168, 446, 50);
            Theme.Button("บันทึกโปรไฟล์", SaveProfile, true).At(ed, 200, 232, 150, 38);
            autoSwitch = Theme.Check("สลับโปรไฟล์ตามโปรแกรมที่อยู่หน้าสุดโดยอัตโนมัติ", true).At(ed, 16, 300, 500, 30);
            autoSwitch.CheckedChanged += (s, e) => { if (!loading) { cfg.AutoSwitch = autoSwitch.Checked; Save(); Poll(); } };
        }

        Profile SelProfile { get { return cfg.Find((string)profList.SelectedItem) ?? Editing; } }

        void FillProcesses()
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses())
                using (p) { try { if (p.MainWindowHandle != IntPtr.Zero) names.Add(p.ProcessName); } catch (InvalidOperationException) { } }
            string t = profProc.Text;
            profProc.Items.Clear();
            profProc.Items.AddRange(names.ToArray());
            profProc.Text = t;
        }

        void RefreshProfiles(string select = null)
        {
            select = select ?? profList.SelectedItem as string ?? cfg.Active;
            loading = true;
            profList.Items.Clear();
            profList.Items.AddRange(cfg.Profiles.Select(p => (object)p.Name).ToArray());
            profList.SelectedItem = cfg.Find(select) != null ? select : cfg.Active;
            autoSwitch.Checked = cfg.AutoSwitch;
            loading = false;
            ShowProfile();
        }

        void ShowProfile()
        {
            var p = SelProfile;
            profName.Text = p.Name; profProc.Text = p.Process;
            profLayer.SelectedItem = profLayer.Items.Cast<KeyItem>().FirstOrDefault(i => i.Id == p.LayerKey) ?? profLayer.Items[0];
        }

        void AddProfile(Profile p)
        {
            p.Name = Unique(p.Name, n => cfg.Find(n) != null);
            engine.Mutate(() => { cfg.Profiles.Add(p); cfg.Active = p.Name; });
            Save(); RefreshHeader(); RefreshProfiles(p.Name);
        }

        void SaveProfile()
        {
            var p = SelProfile;
            string name = profName.Text.Trim(), proc = profProc.Text.Trim(), layer = ((KeyItem)profLayer.SelectedItem).Id;
            if (name == "") { Warn("ใส่ชื่อโปรไฟล์ก่อน"); return; }
            if (name != p.Name && cfg.Find(name) != null) { Warn("มีโปรไฟล์ชื่อนี้แล้ว"); return; }
            var clash = proc == "" ? null : cfg.Profiles.FirstOrDefault(x => x != p && ProcName(x.Process).Equals(ProcName(proc), StringComparison.OrdinalIgnoreCase));
            if (clash != null) { Warn("โปรแกรมนี้ผูกกับโปรไฟล์ “" + clash.Name + "” อยู่แล้ว"); return; }
            if (layer != "" && p.Base.ContainsKey(layer) && !Ask("ปุ่มนี้มีการตั้งค่าอยู่แล้ว ใช้เป็นปุ่มเลเยอร์แทนหรือไม่?")) return;
            engine.Mutate(() =>
            {
                if (cfg.Active == p.Name) cfg.Active = name;
                p.Name = name; p.Process = proc; p.LayerKey = layer;
                if (layer != "") { p.Base.Remove(layer); p.Layer.Remove(layer); }
            });
            Save(); RefreshHeader(); RefreshProfiles(name);
        }

        void DeleteProfile()
        {
            var p = SelProfile;
            if (cfg.Profiles.Count == 1) { Warn("ต้องมีอย่างน้อย 1 โปรไฟล์"); return; }
            if (!Ask("ลบโปรไฟล์ “" + p.Name + "” และการตั้งค่าปุ่มทั้งหมดในนั้น?")) return;
            engine.Mutate(() => { cfg.Profiles.Remove(p); if (cfg.Active == p.Name) cfg.Active = cfg.Profiles[0].Name; });
            Save(); RefreshHeader(); RefreshProfiles(cfg.Active);
        }

        // ---------- หน้า: ทดสอบปุ่ม ----------
        KeyboardView tester;
        Meter testMeter;
        Label testInfo, testCount, testBounce;
        readonly Dictionary<string, long> upAt = new Dictionary<string, long>();
        readonly Dictionary<string, int> bounce = new Dictionary<string, int>();
        bool Testing { get { return page == "ทดสอบปุ่ม" && Visible && ActiveForm == this; } }

        void BuildTester()
        {
            var p = Page("ทดสอบปุ่ม");
            Theme.Label("กดทีละปุ่มให้ครบ ปุ่มที่ทำงานจะเป็นสีเขียว (ปุ่ม Fn ทดสอบโดยกดร่วมกับปุ่มอื่น)", Theme.Dim).At(p, 0, 0, 760, 30);
            Theme.Button("เริ่มใหม่", ResetTest).At(p, 780, 0, 110, 32);
            tester = new KeyboardView { TestMode = true }.At(p, 0, 40, 890, 436);
            testCount = Theme.Label("").At(p, 0, 484, 300, 42);
            testMeter = new Meter().At(p, 310, 500, 580, 12);
            testCount.Font = Theme.Big;
            testInfo = Theme.Label("", Theme.Dim).At(p, 0, 528, 890, 28);
            testBounce = Theme.Label("", Theme.Warn).At(p, 0, 560, 890, 56);
            ResetTest();
        }

        void ResetTest()
        {
            tester.Down.Clear(); tester.Tested.Clear(); upAt.Clear(); bounce.Clear();
            testInfo.Text = testBounce.Text = "";
            ShowTestCount();
            tester.Focus();
        }

        void ShowTestCount()
        {
            int total = Keys6.All.Count(k => k.Row >= 0 && k.Vk != 0);
            int done = tester.Tested.Count(id => Keys6.ById[id].Row >= 0);
            testMeter.Part = (float)done / total;
            testCount.Text = "ผ่านแล้ว " + done + " / " + total + " ปุ่ม";
            tester.Invalidate();
        }

        void UpdateTesting()
        {
            if (tester == null) return;
            engine.SetState(suspended: Testing);
            if (!Testing) { tester.Down.Clear(); tester.Invalidate(); }
        }

        protected override void WndProc(ref Message m)
        {
            Native.RAWKEYBOARD k;
            if (m.Msg == Native.WM_INPUT && Testing && Native.ReadKeyboard(m.LParam, out k))
            {
                var key = Keys6.FromScan(k.make, (k.flags & 2) != 0);
                string mode = Devices.ModeOf(Native.DeviceName(k.h.device));
                if (key != null) TestKey(key, (k.flags & 1) == 0, mode);
            }
            base.WndProc(ref m);
        }

        void TestKey(KeyDef key, bool down, string mode)
        {
            testInfo.Text = "ล่าสุด: " + key.Label + " (" + key.Id + ", scan 0x" + key.Scan.ToString("X2") + ") จาก " + (mode == null ? "คีย์บอร์ดอื่น ไม่ใช่ CMK6 — ไม่นับ" : "CMK6 ทาง " + Devices.Label(mode));
            if (mode == null) return;
            long now = Stopwatch.GetTimestamp(), prev;
            if (down)
            {
                if (tester.Down.Add(key.Id) && upAt.TryGetValue(key.Id, out prev) && (now - prev) * 1000 / Stopwatch.Frequency < 30)
                {
                    int n; bounce.TryGetValue(key.Id, out n); bounce[key.Id] = n + 1;
                    testBounce.Text = "อาจมีอาการเบิ้ล (กดซ้ำเร็วกว่า 30 ms): " + string.Join(", ", bounce.Select(b => Keys6.ById[b.Key].Label + " ×" + b.Value));
                }
                tester.Tested.Add(key.Id);
            }
            else { tester.Down.Remove(key.Id); upAt[key.Id] = now; }
            ShowTestCount();
        }

        // ระหว่างทดสอบ ไม่ให้ Tab/Space/ลูกศรไปกดปุ่มบนหน้าจอ
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) { return Testing || base.ProcessCmdKey(ref msg, keyData); }

        // ---------- หน้า: ไฟและปุ่ม Fn ----------
        static readonly string[,] FnTable =
        {
            { "Fn + \\", "เปลี่ยนเอฟเฟกต์ไฟ", "วน 22 แบบ" }, { "Fn + ;", "เปลี่ยนไฟด้านข้าง", "11 แบบ + ปิด" }, { "Fn + Enter", "เปิด/ปิดไฟคีย์บอร์ด", "" },
            { "Fn + ↑ / ↓", "เพิ่ม/ลดความสว่าง", "5 ระดับ + ปิด, จำค่าไว้" }, { "Fn + ← / →", "ปรับความเร็วเอฟเฟกต์ (Speed− / Speed+)", "5 ระดับ, จำค่าไว้" }, { "Fn + Tab", "เปลี่ยนสีไฟ", "7 สี ในโหมดไฟนิ่ง" },
            { "Fn + Alt ซ้าย", "โหมดทดสอบไฟ", "กดแต่ละครั้งวนแดง/เขียว/น้ำเงิน" }, { "Fn + Space ค้าง 3 วิ", "คืนค่าโรงงาน", "ล้างค่าในตัวคีย์บอร์ด" },
            { "Fn + Z / X", "สลับระบบ Windows / Mac", "" }, { "Fn + W", "สลับ WASD กับปุ่มลูกศร", "" }, { "Fn + Ctrl ซ้าย", "สลับแถว 1 ถึง = เป็น F1–F12", "" },
            { "Fn + 1 … 0, -, =", "F1–F12", "" }, { "Fn + Esc", "` ~", "" }, { "Fn + Backspace", "Delete", "ตามคู่มือ; Fn + M ก็ได้ Delete" },
            { "Fn + U / I / O", "PrtSc / ScrLk / Pause", "" }, { "Fn + J / K / L", "Insert / Home / PgUp", "" }, { "Fn + M / , / .", "Delete / End / PgDn", "" }
        };

        void BuildLights()
        {
            var p = Page("ปุ่มลัด Fn");
            Theme.Label("ปุ่มลัดในตัวคีย์บอร์ด ใช้ปรับไฟตอนต่อ Bluetooth หรือ 2.4G ได้ (ข้อมูลจากคู่มือ EGA)").At(p, 0, 0, 890, 30);
            var g = new DataGridView
            {
                ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false,
                BackgroundColor = Theme.Bg, BorderStyle = BorderStyle.None, GridColor = Theme.Line, EnableHeadersVisualStyles = false, MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells
            }.At(p, 0, 36, 890, 606);
            var cell = new DataGridViewCellStyle { BackColor = Theme.Panel, ForeColor = Theme.Text, SelectionBackColor = Theme.Field, SelectionForeColor = Theme.Text, Padding = new Padding(8, 5, 8, 5) };
            g.DefaultCellStyle = cell;
            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle(cell) { ForeColor = Theme.Accent, SelectionBackColor = Theme.Panel, SelectionForeColor = Theme.Accent };
            foreach (var h in new[] { "กด", "ผลลัพธ์", "หมายเหตุ" }) g.Columns.Add(h, h);
            foreach (DataGridViewColumn c in g.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
            g.CellPainting += (s, e) =>
            {
                if (e.ColumnIndex != 0 || e.RowIndex < 0) return;
                e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground | DataGridViewPaintParts.Border);
                string t = (string)e.Value;
                var r = new Rectangle(e.CellBounds.X + Theme.S(8), e.CellBounds.Y + Theme.S(4), TextRenderer.MeasureText(t, Theme.Ui).Width + Theme.S(12), e.CellBounds.Height - Theme.S(9));
                Theme.Fill(e.Graphics, r, Theme.S(6), Theme.Field, Theme.Line);
                TextRenderer.DrawText(e.Graphics, t, Theme.Ui, r, Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                e.Handled = true;
            };
            for (int i = 0; i < FnTable.GetLength(0); i++) g.Rows.Add(FnTable[i, 0], FnTable[i, 1], FnTable[i, 2]);
        }

        // ---------- หน้า: ตั้งค่า ----------
        CheckBox startup, onlyConn;

        void BuildSettings()
        {
            var p = Page("ตั้งค่า");
            var general = Theme.Area().At(p, 0, 0, 440, 92);
            startup = Theme.Check("เปิดโปรแกรมพร้อม Windows (ย่อไว้ที่มุมขวาล่าง)", true).At(general, 16, 10, 416, 34);
            startup.CheckedChanged += (s, e) => { if (!loading) SetStartup(startup.Checked); };
            onlyConn = Theme.Check("รีแมปเฉพาะตอนที่ CMK6 เชื่อมต่ออยู่ (แนะนำ)", true).At(general, 16, 48, 416, 34);
            onlyConn.CheckedChanged += (s, e) => { if (!loading) { engine.Mutate(() => cfg.OnlyWhenConnected = onlyConn.Checked); Save(); Poll(); } };
            var data = Theme.Area().At(p, 0, 304, 890, 98);
            Theme.Label("สำรองข้อมูล", Theme.Accent).At(data, 16, 10, 400, 28);
            Theme.Button("สำรองการตั้งค่า…", Export).At(data, 16, 46, 170, 38);
            Theme.Button("นำเข้าการตั้งค่า…", Import).At(data, 196, 46, 170, 38);
            Theme.Button("เปิดโฟลเดอร์ตั้งค่า", () => { if (Save()) using (Process.Start("explorer.exe", "/select,\"" + Path.GetFullPath(path) + "\"")) { } }).At(data, 376, 46, 170, 38);
            var notes = Theme.Area().At(p, 0, 414, 890, 228);
            Theme.Label("ข้อจำกัดที่ควรรู้", Theme.Accent).At(notes, 16, 10, 800, 28);
            Theme.Label(
                "•  การรีแมปมีผลกับคีย์บอร์ดทุกตัวในเครื่อง รวมคีย์บอร์ดโน้ตบุ๊ก เพราะ Windows ไม่บอกที่มาของปุ่มก่อนส่งต่อ\n\n" +
                "•  การตั้งค่าปุ่มอยู่ในเครื่องนี้ ต้องเปิดโปรแกรมไว้จึงจะทำงาน (ส่วนค่าไฟ RGB เขียนลงตัวคีย์บอร์ด)\n\n" +
                "•  ใช้ไม่ได้ในหน้าต่างที่เปิดแบบผู้ดูแลระบบ (Run as administrator) เว้นแต่เปิดโปรแกรมนี้แบบผู้ดูแลระบบด้วย\n\n" +
                "•  เกมออนไลน์บางเกมห้ามใช้มาโคร ตรวจกติกาของเกมก่อนใช้", Theme.Dim).At(notes, 16, 42, 866, 176);
            BuildUpdate(p);
            BuildBackground(p);
        }

        void RefreshSettings()
        {
            loading = true;
            onlyConn.Checked = cfg.OnlyWhenConnected; updateAuto.Checked = cfg.CheckUpdates;
            RefreshBackground();
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) startup.Checked = k != null && k.GetValue(RunName) != null;
            loading = false;
        }

        void SetStartup(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --tray"); else k.DeleteValue(RunName, false);
        }

        void Export()
        {
            using (var d = new SaveFileDialog { Filter = "การตั้งค่า CMK6 (*.json)|*.json", FileName = "cmk6-backup.json" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(d.FileName, cfg.ToJson(), new UTF8Encoding(false)); } catch (Exception ex) { Warn("บันทึกไม่ได้: " + ex.Message); }
            }
        }

        void Import()
        {
            using (var d = new OpenFileDialog { Filter = "การตั้งค่า CMK6 (*.json)|*.json" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Config c;
                try { c = Config.Parse(File.ReadAllText(d.FileName, Encoding.UTF8)); } catch (Exception ex) { Warn("อ่านไฟล์ไม่ได้: " + ex.Message); return; }
                var runs = c.Profiles.SelectMany(p => p.Base.Values.Concat(p.Layer.Values)).Where(a => a.Type == "run").Select(a => "   " + a.Value + " " + a.Args).Distinct().ToList();
                if (!Ask("แทนที่การตั้งค่าปัจจุบันด้วย " + c.Profiles.Count + " โปรไฟล์ และ " + c.Macros.Count + " มาโคร?" +
                    (runs.Count > 0 ? "\n\nไฟล์นี้มีปุ่มที่สั่งเปิดโปรแกรม:\n" + string.Join("\n", runs.Take(10)) : ""))) return;
                engine.Mutate(() => engine.Cfg = c);
                Save(); ChangeBackground(() => { }); RefreshAll();
            }
        }
    }
}
