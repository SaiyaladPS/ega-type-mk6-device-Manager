using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Cmk6
{
    /// <summary>ตัดสินใจว่าปุ่มที่กดควรทำอะไร แยกจาก Windows hook เพื่อให้ทดสอบได้</summary>
    public class Engine
    {
        /// <summary>สิ่งที่เกิดขึ้นตอนกดปุ่มลง เพื่อปล่อยให้ตรงกันตอนยกนิ้ว แม้โปรไฟล์จะเปลี่ยนไประหว่างนั้น</summary>
        class Held { public bool Pass, Layer; public List<KeyDef> Keys; public CancellationTokenSource Loop; }

        public readonly object Lock = new object();
        public Config Cfg;
        public bool Suspended;          // หน้าทดสอบปุ่มเปิดอยู่
        public bool Connected = true;
        public Action<KeyDef, bool> SendKey = (k, d) => Native.SendKey(k, d, Native.Marker);
        public Action<string> SendText = Native.SendText;
        public Action<string, string> Run = DefaultRun;
        public Action EnabledChanged = () => { };
        public Action<string> Error = m => { };

        Profile current;
        Action<KeyDef, bool> capture;
        readonly Dictionary<string, Held> held = new Dictionary<string, Held>();
        readonly HashSet<string> phys = new HashSet<string>();
        readonly Dictionary<string, CancellationTokenSource> running = new Dictionary<string, CancellationTokenSource>();

        public Engine(Config cfg) { Cfg = cfg; current = cfg.Find(cfg.Active); }

        public Profile Current { get { lock (Lock) return current; } }
        public bool Active { get { return Cfg.Enabled && !Suspended && (Connected || !Cfg.OnlyWhenConnected); } }

        /// <summary>แก้ config อย่างปลอดภัย: ปล่อยปุ่มที่ค้างก่อนเสมอ</summary>
        public void Mutate(Action a)
        {
            lock (Lock)
            {
                ReleaseAll();
                a();
                if (!Cfg.Profiles.Contains(current)) current = Cfg.Find(Cfg.Active);
            }
        }

        public void Use(Profile p)
        {
            lock (Lock)
            {
                if (p == null || p == current) return;
                ReleaseAll();
                current = p;
            }
        }

        public void SetState(bool? connected = null, bool? suspended = null)
        {
            lock (Lock)
            {
                bool was = Active;
                if (connected.HasValue) Connected = connected.Value;
                if (suspended.HasValue) Suspended = suspended.Value;
                if (was && !Active) ReleaseAll();
            }
        }

        public void Capture(Action<KeyDef, bool> cb) { lock (Lock) { ReleaseAll(); capture = cb; } }

        /// <summary>หยุดมาโครและปล่อยปุ่มที่โปรแกรมกดค้างไว้ทั้งหมด</summary>
        public void ReleaseAll(bool forgetPhysical = false)
        {
            lock (Lock)
            {
                foreach (var c in running.Values) c.Cancel();
                foreach (var id in held.Keys.ToList())
                {
                    var h = held[id];
                    if (h.Pass) continue;
                    if (h.Keys != null) Up(h.Keys);
                    held[id] = new Held();      // ยังต้องกลืน key-up จริงที่จะตามมา
                }
                if (forgetPhysical) { phys.Clear(); held.Clear(); }
            }
        }

        void Up(List<KeyDef> keys) { for (int i = keys.Count - 1; i >= 0; i--) SendKey(keys[i], false); }

        /// <summary>คืน true = กลืนปุ่มนี้ไว้ ไม่ส่งต่อให้โปรแกรมอื่น</summary>
        public bool OnKey(KeyDef key, bool down)
        {
            bool toggled = false, swallow;
            lock (Lock) swallow = Handle(key, down, ref toggled);
            if (toggled) EnabledChanged();
            return swallow;
        }

        bool Handle(KeyDef key, bool down, ref bool toggled)
        {
            string id = key.Id;
            Held h;
            bool known = held.TryGetValue(id, out h);
            if (!down)
            {
                phys.Remove(id);
                if (known)
                {
                    held.Remove(id);
                    if (h.Loop != null) h.Loop.Cancel();
                    if (h.Keys != null) Up(h.Keys);
                    return !h.Pass;
                }
                if (capture != null) { capture(key, false); return true; }
                return false;
            }

            bool repeat = !phys.Add(id);
            if (id == "F12" && !repeat && (phys.Contains("LAlt") || phys.Contains("RAlt")) && (phys.Contains("LCtrl") || phys.Contains("RCtrl")))
            {
                ReleaseAll();
                Cfg.Enabled = !Cfg.Enabled;
                toggled = true;
                held[id] = new Held();
                return true;
            }
            if (known && repeat)
            {
                if (h.Keys != null) SendKey(h.Keys[h.Keys.Count - 1], true);   // auto-repeat
                return !h.Pass;
            }
            if (capture != null) { if (!repeat) capture(key, true); return true; }

            var n = new Held();
            held[id] = n;
            if (!Active || current == null) { n.Pass = true; return false; }
            if (id == current.LayerKey) { n.Layer = true; return true; }

            Act a = null;
            bool layer = held.Values.Any(x => x.Layer);
            if (!(layer && current.Layer.TryGetValue(id, out a)) && !current.Base.TryGetValue(id, out a)) { n.Pass = true; return false; }

            switch (a.Type)
            {
                case "key":
                    n.Keys = Keys6.ParseCombo(a.Value);
                    if (n.Keys != null) foreach (var k in n.Keys) SendKey(k, true);
                    break;
                case "text":
                    string t = a.Value;
                    ThreadPool.QueueUserWorkItem(_ => SendText(t));
                    break;
                case "run":
                    string f = a.Value, g = a.Args;
                    ThreadPool.QueueUserWorkItem(_ => { try { Run(f, g); } catch (Exception ex) { Error("เปิด " + f + " ไม่ได้: " + ex.Message); } });
                    break;
                case "macro":
                    n.Loop = StartMacro(a.Value);
                    break;
            }
            return true;
        }

        static void DefaultRun(string file, string args)
        {
            using (Process.Start(new ProcessStartInfo(file, args ?? "") { UseShellExecute = true })) { }
        }

        /// <summary>เริ่มมาโคร คืน token เฉพาะแบบวนขณะกดค้าง (ปล่อยปุ่มแล้วหยุด)</summary>
        CancellationTokenSource StartMacro(string name)
        {
            CancellationTokenSource old;
            string err;
            var m = Cfg.FindMacro(name);
            if (m == null) { Error("ไม่พบมาโคร “" + name + "”"); return null; }
            if (running.TryGetValue(name, out old)) { old.Cancel(); return null; }   // กดซ้ำ = หยุด
            var steps = MacroScript.Parse(m.Script, out err);
            if (steps == null) { Error("มาโคร “" + name + "” " + err); return null; }
            if (steps.Count == 0) return null;
            var cts = new CancellationTokenSource();
            running[name] = cts;
            int repeat = m.Repeat;
            new Thread(() => RunMacro(name, steps, repeat, cts)) { IsBackground = true }.Start();
            return repeat == 0 ? cts : null;
        }

        void RunMacro(string name, List<MacroStep> steps, int repeat, CancellationTokenSource cts)
        {
            var down = new List<KeyDef>();
            var wait = cts.Token.WaitHandle;
            try
            {
                for (int n = 0; repeat == 0 || n < repeat; n++)
                {
                    foreach (var s in steps)
                    {
                        if (cts.IsCancellationRequested) return;
                        switch (s.Op)
                        {
                            case "wait": wait.WaitOne(s.Ms); break;
                            case "text": SendText(s.Text); break;
                            case "down": foreach (var k in s.Keys) { SendKey(k, true); if (!down.Contains(k)) down.Add(k); } break;
                            case "up": foreach (var k in s.Keys) { SendKey(k, false); down.Remove(k); } break;
                            case "key":
                                foreach (var k in s.Keys) SendKey(k, true);
                                wait.WaitOne(15);
                                Up(s.Keys);
                                foreach (var k in s.Keys) down.Remove(k);
                                break;
                        }
                    }
                    if (wait.WaitOne(10)) return;      // กันวนลูปกิน CPU
                }
            }
            finally
            {
                Up(down);
                lock (Lock) running.Remove(name);
            }
        }
    }

    /// <summary>ติดตั้ง keyboard hook บนเธรดของตัวเอง เพื่อไม่ให้หน้าจอทำให้การพิมพ์หน่วง</summary>
    public class Hook : IDisposable
    {
        readonly Engine engine;
        readonly Native.HookProc proc;      // ต้องเก็บอ้างอิงไว้ ไม่ให้ GC เก็บ
        IntPtr handle;
        Control pump;
        public bool AcceptInjected;         // ใช้ในการทดสอบเท่านั้น
        public Action<uint, bool> OwnKeySeen;
        public Action<KeyDef, bool> KeySeen;        // ปุ่มจริงทุกปุ่ม (ใช้กับไฟที่ตอบสนองการพิมพ์)
        public volatile Action<KeyDef> Capture;     // มีค่า = กลืนปุ่มทุกปุ่มแล้วส่งมาที่นี่ (ใช้ตอนจับคู่ไฟ)
        readonly HashSet<KeyDef> captured = new HashSet<KeyDef>();
        public string InstallError;

        public Hook(Engine e)
        {
            engine = e;
            proc = Callback;
            var ready = new ManualResetEvent(false);
            var t = new Thread(() =>
            {
                pump = new Control();
                var force = pump.Handle;
                Install();
                ready.Set();
                Application.Run();
                Native.UnhookWindowsHookEx(handle);
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "keyboard hook" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            ready.WaitOne();
        }

        void Install()
        {
            if (handle != IntPtr.Zero) Native.UnhookWindowsHookEx(handle);
            handle = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, proc, Native.GetModuleHandle(null), 0);
            InstallError = handle == IntPtr.Zero ? "ติดตั้ง keyboard hook ไม่ได้ (รหัส " + Marshal.GetLastWin32Error() + ")" : null;
        }

        /// <summary>Windows อาจถอด hook หลังพักเครื่อง/ล็อกจอ จึงติดตั้งใหม่</summary>
        public void Reinstall()
        {
            engine.ReleaseAll(true);
            pump.BeginInvoke((Action)Install);
        }

        IntPtr Callback(int code, IntPtr w, IntPtr l)
        {
            if (code == 0)
            {
                var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(Native.KBDLLHOOKSTRUCT));
                bool down = (k.flags & 0x80) == 0, injected = (k.flags & 0x10) != 0;
                if (k.extra == Native.Marker)
                {
                    if (OwnKeySeen != null) OwnKeySeen(k.vk, down);
                }
                else if (!injected || AcceptInjected)
                {
                    var key = Keys6.FromScan((int)k.scan, (k.flags & 1) != 0);
                    var capture = Capture;
                    if (key != null && !down && captured.Remove(key)) return new IntPtr(1);
                    if (key != null && down && captured.Contains(key)) return new IntPtr(1);       // กดค้าง
                    if (key != null && down && capture != null) { captured.Add(key); capture(key); return new IntPtr(1); }
                    try { if (key != null && KeySeen != null) KeySeen(key, down); if (key != null && engine.OnKey(key, down)) return new IntPtr(1); }
                    catch (Exception ex) { engine.Error(ex.Message); }
                }
            }
            return Native.CallNextHookEx(handle, code, w, l);
        }

        public void Dispose()
        {
            engine.ReleaseAll();
            pump.Invoke((Action)Application.ExitThread);
        }
    }
}
