using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Cmk6
{
    /// <summary>สรุปเสียง ณ ขณะหนึ่ง ทุกค่าอยู่ในช่วง 0–1</summary>
    public class AudioFrame
    {
        public const int Columns = 15;
        public double[] Bands = new double[Columns];    // เบสซ้าย -> แหลมขวา
        public double Bass, Beat;                       // Beat พุ่งเป็น 1 เมื่อเจอจังหวะแล้วค่อย ๆ ลด
        public int BeatCount;
    }

    /// <summary>แปลงคลื่นเสียงเป็นความดังแต่ละย่านและจังหวะ (ไม่ยุ่งกับอุปกรณ์เสียง จึงทดสอบได้)</summary>
    public class AudioAnalyzer
    {
        public const int Window = 2048;
        const double Quiet = 0.0015;        // เบากว่านี้ถือว่าเงียบ ไม่ขยายเสียงรบกวน
        readonly double[] level = new double[AudioFrame.Columns];
        double peak = Quiet, bassPeak = Quiet, bassAvg, beat, sinceBeat = 1;
        int beats;

        public static double[] Spectrum(float[] samples, int rate)
        {
            var re = new double[Window]; var im = new double[Window];
            for (int i = 0; i < Window; i++) re[i] = samples[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Window - 1)));
            for (int i = 1, j = 0; i < Window; i++)
            {
                int bit = Window >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; }
            }
            for (int len = 2; len <= Window; len <<= 1)
                for (int k = 0; k < len / 2; k++)
                {
                    double a = -2 * Math.PI * k / len, wr = Math.Cos(a), wi = Math.Sin(a);
                    for (int i = k; i < Window; i += len)
                    {
                        int j = i + len / 2;
                        double xr = re[j] * wr - im[j] * wi, xi = re[j] * wi + im[j] * wr;
                        re[j] = re[i] - xr; im[j] = im[i] - xi; re[i] += xr; im[i] += xi;
                    }
                }
            var bands = new double[AudioFrame.Columns];
            for (int b = 0; b < bands.Length; b++)
            {
                double lo = 40 * Math.Pow(350, b / 15.0), hi = 40 * Math.Pow(350, (b + 1) / 15.0);     // 40 Hz – 14 kHz
                int from = Math.Max(1, (int)Math.Round(lo * Window / rate)), to = Math.Max(from + 1, (int)Math.Round(hi * Window / rate));
                double top = 0;
                for (int i = from; i < to && i < Window / 2; i++) top = Math.Max(top, Math.Sqrt(re[i] * re[i] + im[i] * im[i]) * 4 / Window);
                bands[b] = top * (1 + b * 0.25);        // เสียงแหลมเบากว่าเบสโดยธรรมชาติ
            }
            return bands;
        }

        /// <summary>samples = null เมื่อไม่มีเสียงเล่นอยู่</summary>
        public AudioFrame Next(float[] samples, int rate, double dt)
        {
            var raw = samples == null ? new double[AudioFrame.Columns] : Spectrum(samples, rate);
            double top = raw.Max(), bass = Math.Max(raw[0], Math.Max(raw[1], raw[2]));
            peak = Math.Max(Quiet, Math.Max(top, peak * Math.Exp(-dt / 6)));          // ปรับความไวตามความดังเพลงเอง
            bassPeak = Math.Max(Quiet, Math.Max(bass, bassPeak * Math.Exp(-dt / 6)));
            double fall = Math.Exp(-dt / 0.16);
            for (int i = 0; i < level.Length; i++)
            {
                double v = raw[i] < Quiet / 3 ? 0 : Math.Sqrt(raw[i] / peak);
                level[i] = Math.Max(v, level[i] * fall);
            }
            double low = bass < Quiet / 3 ? 0 : bass / bassPeak;
            sinceBeat += dt;
            if (low > 0.3 && low > bassAvg * 1.35 + 0.05 && sinceBeat > 0.2) { beat = 1; beats++; sinceBeat = 0; }
            else beat *= Math.Exp(-dt / 0.18);
            bassAvg += (low - bassAvg) * (1 - Math.Exp(-dt / 0.35));
            return new AudioFrame { Bands = (double[])level.Clone(), Bass = low, Beat = beat, BeatCount = beats };
        }
    }

    /// <summary>
    /// ฟังเสียงที่คอมกำลังเล่น (WASAPI loopback) ไม่ใช้ไมโครโฟนและไม่บันทึกเสียง
    /// ทำงานเฉพาะตอนมีคนเรียก Get และหยุดเองเมื่อเลิกใช้
    /// </summary>
    public class AudioListener
    {
        public static readonly AudioListener Shared = new AudioListener();
        readonly object gate = new object();
        volatile AudioFrame frame = new AudioFrame();
        volatile string error;
        int lastUse;
        bool running;

        public string Error { get { return error; } }

        public AudioFrame Get()
        {
            lock (gate)
            {
                lastUse = Environment.TickCount;
                if (!running)
                {
                    running = true;
                    var t = new Thread(Loop) { IsBackground = true, Name = "audio" };
                    t.SetApartmentState(ApartmentState.MTA);
                    t.Start();
                }
            }
            return frame;
        }

        bool Wanted() { lock (gate) { if (Environment.TickCount - lastUse < 3000) return true; running = false; return false; } }

        void Loop()
        {
            while (Wanted())
            {
                try { if (!Capture()) break; }
                catch (Exception ex)        // เช่น ถอดหูฟัง หรือไม่มีอุปกรณ์เสียง
                {
                    error = "ฟังเสียงไม่ได้ (0x" + Marshal.GetHRForException(ex).ToString("X8") + ")";
                    frame = new AudioFrame();
                    Thread.Sleep(1000);
                }
            }
            frame = new AudioFrame();
        }

        static string DefaultId(IMMDeviceEnumerator e, out IMMDevice d) { string id; Check(e.GetDefaultAudioEndpoint(0, 1, out d)); Check(d.GetId(out id)); return id; }
        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        /// <summary>คืน true = อุปกรณ์เสียงหลักเปลี่ยน ให้เปิดใหม่, false = ไม่มีใครใช้แล้ว</summary>
        bool Capture()
        {
            var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IAudioClient client = null;
            IntPtr format = IntPtr.Zero;
            try
            {
                IMMDevice device; object o; uint n, flags; ulong p1, p2; IntPtr data;
                string id = DefaultId(devices, out device);
                Guid iid = typeof(IAudioClient).GUID, cap = typeof(IAudioCaptureClient).GUID;
                Check(device.Activate(ref iid, 23, IntPtr.Zero, out o));
                client = (IAudioClient)o;
                Check(client.GetMixFormat(out format));
                int tag = (ushort)Marshal.ReadInt16(format, 0), channels = Marshal.ReadInt16(format, 2), rate = Marshal.ReadInt32(format, 4), bits = Marshal.ReadInt16(format, 14);
                if (tag == 0xFFFE) tag = Marshal.ReadInt32(format, 24);
                bool isFloat = tag == 3 && bits == 32;
                if (!isFloat && !(tag == 1 && (bits == 16 || bits == 32))) throw new NotSupportedException();
                Check(client.Initialize(0, 0x20000, 2000000, 0, format, IntPtr.Zero));
                Check(client.GetService(ref cap, out o));
                var capture = (IAudioCaptureClient)o;
                Check(client.Start());
                error = null;

                var ring = new float[AudioAnalyzer.Window];
                var ordered = new float[AudioAnalyzer.Window];
                var analyzer = new AudioAnalyzer();
                int at = 0, size = channels * bits / 8;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double last = 0, lastSound = -1, lastCheck = 0;
                var bytes = new byte[0];
                while (Wanted())
                {
                    Thread.Sleep(12);
                    double now = clock.Elapsed.TotalSeconds;
                    for (; ; )
                    {
                        Check(capture.GetNextPacketSize(out n));
                        if (n == 0) break;
                        Check(capture.GetBuffer(out data, out n, out flags, out p1, out p2));
                        bool silent = (flags & 2) != 0;
                        int len = (int)n * size;
                        if (bytes.Length < len) bytes = new byte[len];
                        if (!silent) Marshal.Copy(data, bytes, 0, len);
                        Check(capture.ReleaseBuffer(n));
                        for (int i = 0; i < n; i++)
                        {
                            float sum = 0;
                            if (!silent) for (int c = 0; c < channels; c++)
                            {
                                int q = i * size + c * bits / 8;
                                sum += isFloat ? BitConverter.ToSingle(bytes, q) : bits == 16 ? BitConverter.ToInt16(bytes, q) / 32768f : BitConverter.ToInt32(bytes, q) / 2147483648f;
                            }
                            ring[at] = sum / channels;
                            at = (at + 1) % ring.Length;
                        }
                        lastSound = now;
                    }
                    bool playing = lastSound >= 0 && now - lastSound < 0.1;     // ไม่มีอะไรเล่น = Windows ไม่ส่งข้อมูลมา
                    for (int i = 0; i < ring.Length; i++) ordered[i] = ring[(at + i) % ring.Length];
                    frame = analyzer.Next(playing ? ordered : null, rate, now - last);
                    last = now;
                    if (now - lastCheck > 2)
                    {
                        lastCheck = now;
                        if (DefaultId(devices, out device) != id) return true;
                    }
                }
                return false;
            }
            finally
            {
                if (client != null) { client.Stop(); Marshal.ReleaseComObject(client); }
                if (format != IntPtr.Zero) Marshal.FreeCoTaskMem(format);
                Marshal.ReleaseComObject(devices);
            }
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr list);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig] int Initialize(int mode, int flags, long duration, long period, IntPtr format, IntPtr session);
            [PreserveSig] int GetBufferSize(out uint frames);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint frames);
            [PreserveSig] int IsFormatSupported(int mode, IntPtr format, out IntPtr closest);
            [PreserveSig] int GetMixFormat(out IntPtr format);
            [PreserveSig] int GetDevicePeriod(out long normal, out long minimum);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr h);
            [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }
        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong position, out ulong time);
            [PreserveSig] int ReleaseBuffer(uint frames);
            [PreserveSig] int GetNextPacketSize(out uint frames);
        }
    }
}
