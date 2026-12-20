using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Cmk6
{
    /// <summary>ส่วนอัปเดตโปรแกรม: เช็กเองตอนเปิดและทุก 24 ชั่วโมง ติดตั้งเมื่อผู้ใช้กดเท่านั้น</summary>
    partial class MainForm
    {
        Label updateText;
        Button updateButton, updateBadge;
        CheckBox updateAuto;
        Version newer;
        bool updating;
        readonly Timer updateTimer = new Timer { Interval = 24 * 3600 * 1000 };
        /// <summary>ตัวติดตั้งที่ต้องเปิดหลังโปรแกรมปิดสนิท</summary>
        public string SetupToRun { get; private set; }

        static string VersionName { get { return Updates.IsDev ? "รุ่นพัฒนา" : "เวอร์ชัน " + Updates.Current; } }

        static string NewerText(Version v) { return "มีเวอร์ชัน " + v + " (ใช้อยู่ " + Updates.Current + ")"; }

        void BuildUpdate(Panel settings)
        {
            var p = Theme.Area().At(settings, 452, 0, 438, 92);
            updateText = Theme.Label(VersionName).At(p, 16, 10, 250, 34);
            updateButton = Theme.Button("ตรวจหาอัปเดต", () => { if (newer == null) CheckUpdate(true); else InstallUpdate(); }).At(p, 272, 9, 152, 36);
            updateAuto = Theme.Check("เช็กเวอร์ชันใหม่อัตโนมัติ", true).At(p, 16, 48, 300, 34);
            updateAuto.CheckedChanged += (s, e) => { if (!loading) { cfg.CheckUpdates = updateAuto.Checked; Save(); } };
            updateBadge = Theme.Button("มีเวอร์ชันใหม่", () => { Go("ตั้งค่า"); InstallUpdate(); }, true).At(side, 10, 500, 146, 36);
            updateBadge.Visible = false;
            updateTimer.Tick += (s, e) => AutoCheck();
        }

        /// <summary>เริ่มเช็กอัตโนมัติ (เรียกเฉพาะตอนเปิดโปรแกรมจริง ไม่เรียกในการทดสอบ)</summary>
        public void StartUpdates() { updateTimer.Start(); AutoCheck(); }
        void AutoCheck() { if (cfg.CheckUpdates && !Updates.IsDev && newer == null) CheckUpdate(false); }

        void CheckUpdate(bool asked)
        {
            if (updating) return;
            updating = true;
            if (asked) updateText.Text = "กำลังตรวจ…";
            Task.Factory.StartNew(() => Updates.Latest()).ContinueWith(t => Ui(() =>
            {
                updating = false;
                if (t.IsFaulted)
                {
                    var ex = t.Exception.GetBaseException();        // เช็กเองแล้วไม่มีเน็ต ไม่ต้องรบกวน
                    updateText.Text = VersionName + (asked ? " · ตรวจไม่ได้" : "");
                    if (asked) Warn("ตรวจหาอัปเดตไม่ได้: " + ex.Message);
                    return;
                }
                ShowLatest(t.Result, !asked);
            }));
        }

        void ShowLatest(Version latest, bool notify)
        {
            if (latest == null || latest <= Updates.Current) { updateText.Text = VersionName + (latest == null ? " · ยังไม่มีเวอร์ชันที่ออก" : " · ล่าสุดแล้ว"); return; }
            newer = latest;
            updateText.Text = NewerText(latest);
            updateButton.Text = "อัปเดตเลย"; updateButton.BackColor = Theme.Accent; updateButton.ForeColor = Color.Black;
            updateBadge.Text = "อัปเดต " + latest; updateBadge.Visible = true;
            if (notify) tray.ShowBalloonTip(5000, "CMK6 Manager", "มีเวอร์ชันใหม่ " + latest + " กดปุ่มอัปเดตในโปรแกรมเพื่อติดตั้ง", ToolTipIcon.Info);
        }

        void InstallUpdate()
        {
            if (updating || newer == null) return;
            if (!Ask("ติดตั้งเวอร์ชัน " + newer + "?\nโปรแกรมจะปิดและเปิดใหม่เอง การตั้งค่ายังอยู่ครบ")) return;
            updating = true;
            var v = newer;
            string folder = Path.Combine(Path.GetTempPath(), "CMK6Manager-update");
            int shown = -1;
            updateText.Text = "กำลังโหลด…";
            Task.Factory.StartNew(() => Updates.Download(v, folder, n => { if (n == shown) return; shown = n; Ui(() => { if (updating) updateText.Text = "กำลังโหลด… " + n + "%"; }); })).ContinueWith(t => Ui(() =>
            {
                updating = false;
                if (t.IsFaulted)
                {
                    updateText.Text = NewerText(v);
                    if (Ask("อัปเดตไม่สำเร็จ: " + t.Exception.GetBaseException().Message + "\nเปิดหน้าดาวน์โหลดแทนไหม?")) using (Process.Start(Updates.Page)) { }
                    return;
                }
                SetupToRun = t.Result;
                exiting = true; Close();
            }));
        }
    }
}
