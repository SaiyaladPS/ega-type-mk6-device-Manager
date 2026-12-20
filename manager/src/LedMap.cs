using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Cmk6
{
    /// <summary>จับคู่ LED กับปุ่มจากของจริง: สว่างทีละดวง แล้วผู้ใช้บอกว่าเป็นปุ่มไหน</summary>
    public class LedMapper
    {
        readonly List<int> order;
        readonly List<string> answers = new List<string>();     // null = ข้าม
        public readonly int Likely;

        public LedMapper()
        {
            // สุ่มลำดับ เพื่อให้กดไล่ตามแถวโดยไม่ได้เห็นไฟแล้วได้ผังผิดไม่ได้
            var rnd = new Random(6);
            order = Keys6.DefaultLeds.Values.OrderBy(x => rnd.Next()).ToList();
            Likely = order.Count;
            order.AddRange(Enumerable.Range(0, LightProtocol.FrameBytes / 3).Except(order).ToList());
        }

        public int Step { get { return answers.Count; } }
        public int Matched { get { return answers.Count(a => a != null); } }
        public bool Done { get { return Matched == Keys6.DefaultLeds.Count || Step == order.Count; } }
        public bool CanFinish { get { return Matched > 0 && (Done || Step >= Likely); } }
        public int Current { get { return Done ? -1 : order[Step]; } }
        public bool Has(string key) { return answers.Contains(key); }

        public bool Assign(string key)
        {
            if (Done || !Keys6.DefaultLeds.ContainsKey(key) || Has(key)) return false;
            answers.Add(key);
            return true;
        }
        public void Skip() { if (!Done) answers.Add(null); }
        public void Back() { if (Step > 0) answers.RemoveAt(Step - 1); }

        /// <summary>ปุ่มที่ไม่ได้จับคู่ใช้ค่าเดิมถ้าดวงนั้นยังว่าง ไม่อย่างนั้นไม่สั่งไฟปุ่มนั้น (-1)</summary>
        public Dictionary<string, int> Map()
        {
            var map = new Dictionary<string, int>();
            for (int i = 0; i < Step; i++) if (answers[i] != null) map[answers[i]] = order[i];
            var seen = new HashSet<int>(order.Take(Step));
            foreach (var d in Keys6.DefaultLeds) if (!map.ContainsKey(d.Key)) map[d.Key] = seen.Contains(d.Value) ? -1 : d.Value;
            return map;
        }

        public static byte[] White() { return Enumerable.Repeat((byte)255, LightProtocol.FrameBytes).ToArray(); }

        public byte[] Frame()
        {
            var b = new byte[LightProtocol.FrameBytes];
            if (Current >= 0) for (int i = 0; i < 3; i++) b[Current * 3 + i] = 255;
            return b;
        }
    }

    class LedMapForm : Form
    {
        public readonly LedMapper Mapper = new LedMapper();
        readonly LivePlayer player;
        readonly Hook hook;
        readonly KeyboardView board;
        readonly Label title, hint, progress, note;
        readonly Button finish, skip, back, yes, no;
        enum Phase { AskStored, AskLive, Match, Dark }
        Phase phase = Phase.AskStored;
        public bool Stored { get { return stored; } }    // ผังนี้เป็นของช่องที่บันทึกลงคีย์บอร์ด (ไม่ใช่ช่องไฟสด)
        bool stored = true;
        Task writing;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 300 };

        public LedMapForm(LivePlayer player, Hook hook)
        {
            this.player = player; this.hook = hook;
            Text = "จับคู่ไฟกับปุ่ม"; Font = Theme.Ui; BackColor = Theme.Bg; ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Theme.S(780), Theme.S(440));
            title = Theme.Label("").At(this, 20, 14, 740, 30);
            hint = Theme.Label("", Theme.Dim).At(this, 20, 44, 740, 28);
            board = new KeyboardView { Paint6 = k => Mapper.Has(k.Id) ? Theme.Accent : Theme.Field }.At(this, 20, 80, 740, 247);
            board.KeyPicked += k => Answer(k.Id);
            progress = Theme.Label("", Theme.Accent).At(this, 20, 334, 360, 30);
            note = Theme.Label("", Theme.Warn).At(this, 380, 334, 380, 30);
            yes = Theme.Button("เห็นไฟขาวทั้งแผง", () => { phase = Phase.Match; Next(); }, true).At(this, 20, 380, 200, 40);
            no = Theme.Button("ไม่เห็น", () =>
            {
                if (phase == Phase.AskStored) { phase = Phase.AskLive; stored = false; if (writing != null) try { writing.Wait(3000); } catch (AggregateException) { } player.Fixed = LedMapper.White(); player.Play(LiveEffect.Presets.First(p => !p.IsMusic)); } else phase = Phase.Dark;
                Next();
            }).At(this, 230, 380, 130, 40);
            skip = Theme.Button("ไม่มีไฟติด (ข้าม)", () => { Mapper.Skip(); Next(); }).At(this, 20, 380, 180, 40);
            back = Theme.Button("ย้อนกลับ", () => { Mapper.Back(); Next(); }).At(this, 210, 380, 130, 40);
            finish = Theme.Button("เสร็จ ใช้ผังนี้", () => DialogResult = DialogResult.OK, true).At(this, 440, 380, 180, 40);
            Theme.Button("ยกเลิก", () => DialogResult = DialogResult.Cancel).At(this, 630, 380, 130, 40);
            timer.Tick += (s, e) => { if (!Stored && player.Error != null) note.Text = "รอคีย์บอร์ด: " + player.Error; };
            Next();
        }

        void Answer(string key)
        {
            if (Mapper.Done || phase != Phase.Match) return;
            if (Stored && writing != null && !writing.IsCompleted) return;      // ไฟยังไม่เปลี่ยน กดเร็วไปจะเลื่อนทั้งผัง
            if (Mapper.Assign(key)) Next();
            else note.Text = Mapper.Has(key) ? "ปุ่มนี้จับคู่ไปแล้ว ถ้ากดผิดให้กด ย้อนกลับ" : "ปุ่มนี้ไม่มีบน CMK6";
        }

        void Next()
        {
            note.Text = "";
            bool match = phase == Phase.Match;
            title.Text = match ? "ดูที่คีย์บอร์ดจริง จะมีไฟสีขาวติดทีละปุ่ม (สุ่มตำแหน่ง) — กดเฉพาะปุ่มที่ไฟติด"
                : phase == Phase.Dark ? "คีย์บอร์ดไม่แสดงไฟทั้งสองวิธี กด ยกเลิก — ยังจับคู่ไม่ได้"
                : phase == Phase.AskStored ? "ตอนนี้ไฟบนคีย์บอร์ดเป็นสีขาวทั้งแผงไหม?" : "ลองอีกวิธีแล้ว ตอนนี้ไฟเป็นสีขาวทั้งแผงไหม?";
            hint.Text = match ? "ปุ่ม Fn กดแล้วคอมมองไม่เห็น ให้คลิกที่ภาพแทน ระหว่างนี้ปุ่มที่กดจะไม่พิมพ์หรือสั่งงานอะไร" : phase == Phase.Dark ? "" : "รอสัก 2 วินาที แล้วตอบตามที่เห็นบนคีย์บอร์ดจริง";
            yes.Visible = no.Visible = phase == Phase.AskLive || phase == Phase.AskStored;
            skip.Visible = back.Visible = progress.Visible = match;
            if (phase != Phase.Dark) Show(match ? Mapper.Frame() : LedMapper.White());
            progress.Text = Mapper.Done ? "ครบแล้ว กด “เสร็จ ใช้ผังนี้”" : "ดวงที่ " + (Mapper.Step + 1) + "   จับคู่แล้ว " + Mapper.Matched + " / " + Keys6.DefaultLeds.Count;
            finish.Visible = Mapper.CanFinish;
            board.Invalidate();
        }

        void Show(byte[] frame)
        {
            player.Fixed = frame;
            if (!Stored || !Visible) return;
            Action write = () => { using (var link = player.Open()) { var usb = link as UsbLightLink; if (usb != null) usb.Delay = 10; LightProtocol.WriteFrame(link, frame); } };
            writing = (writing == null ? Task.Factory.StartNew(write) : writing.ContinueWith(t => { var seen = t.Exception; write(); }));
            writing.ContinueWith(t => { string m = t.Exception.GetBaseException().Message; if (IsHandleCreated) BeginInvoke((Action)(() => note.Text = m)); }, TaskContinuationOptions.OnlyOnFaulted);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e); Theme.Chrome(this);
            hook.Capture = k => { if (IsHandleCreated && phase == Phase.Match) BeginInvoke((Action)(() => { if (!IsDisposed) Answer(k.Id); })); };
        }
        protected override void OnDeactivate(EventArgs e) { hook.Capture = null; base.OnDeactivate(e); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Show(LedMapper.White()); timer.Start(); }
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            hook.Capture = null; timer.Dispose();
            player.Stop(); player.Fixed = null;
            if (writing != null) try { writing.Wait(3000); } catch (AggregateException) { }
            base.OnFormClosed(e);
        }
    }
}
