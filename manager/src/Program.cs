using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("CMK6 Manager")]

namespace Cmk6
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // สำหรับนักพัฒนา: ใช้ config ชั่วคราว ไม่แตะค่าของผู้ใช้
            if (args.Length == 2 && args[0] == "--selftest") return SelfTest.Run(args[1]);
            if (args.Length == 3 && args[0] == "--selftest" && args[2] == "--no-hook") return SelfTest.Run(args[1], false);      // เครื่อง build ไม่มีหน้าจอให้ดักปุ่ม
            if (args.Length == 2 && args[0] == "--shot") return Shots(args[1]);

            bool first;
            string setup;
            using (var mutex = new Mutex(true, @"Local\CMK6Manager", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\CMK6Manager.Show"))
            {
                if (!first) { show.Set(); return 0; }       // เปิดซ้ำ = เรียกหน้าต่างเดิม
                string warning;
                var cfg = Config.Load(Config.DefaultPath, out warning);
                var engine = new Engine(cfg);
                using (var hook = new Hook(engine))
                using (var form = new MainForm(engine, hook, Config.DefaultPath))
                {
                    var handle = form.Handle;
                    form.ShowTray(); form.StartUpdates();
                    if (warning != null) MessageBox.Show(warning, "CMK6 Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    var reg = ThreadPool.RegisterWaitForSingleObject(show, (s, t) => form.ShowMeFromAnyThread(), null, -1, false);
                    if (!args.Contains("--tray")) form.Show();
                    form.FormClosed += (s, e) => Application.ExitThread();
                    Application.Run();
                    reg.Unregister(null);
                    setup = form.SetupToRun;
                }
                GC.KeepAlive(mutex);
            }
            // ต้องปล่อย mutex ก่อน ตัวติดตั้งจะได้ไม่เห็นว่าโปรแกรมยังเปิดอยู่
            if (setup != null) using (System.Diagnostics.Process.Start(setup, "/SILENT /NORESTART /relaunch=1")) { }
            return 0;
        }

        static int Shots(string dir)
        {
            Directory.CreateDirectory(dir);
            var c = SelfTest.Sample();
            c.Enabled = false;
            var engine = new Engine(c);
            using (var hook = new Hook(engine))
            using (var form = new MainForm(engine, hook, Path.Combine(dir, "config.json")))
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-5000, -5000);
                form.Show();
                int i = 0;
                foreach (var p in form.PageNames.ToList())
                {
                    form.Go(p);
                    Application.DoEvents();
                    using (var b = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(b, new Rectangle(Point.Empty, form.Size));
                        b.Save(Path.Combine(dir, i++ + ".png"));
                    }
                }
            }
            using (var hook = new Hook(new Engine(new Config())))
            using (var f = new LedMapForm(new LivePlayer { Open = () => { throw new IOException("-"); } }, hook))
            {
                f.Mapper.Assign("Esc"); f.Mapper.Assign("1");
                f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-4000, 0);
                f.Show(); Application.DoEvents();
                using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(Point.Empty, f.Size)); b.Save(Path.Combine(dir, "ledmap.png")); }
                f.Close();
            }
            return 0;
        }
    }
}
