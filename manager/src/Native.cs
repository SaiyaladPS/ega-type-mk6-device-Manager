using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Cmk6
{
    static class Native
    {
        public const int WH_KEYBOARD_LL = 13, WM_INPUT = 0xFF;
        public static readonly IntPtr Marker = new IntPtr(0x434D4B36);   // "CMK6" ติดกับทุกปุ่มที่โปรแกรมนี้ส่งเอง

        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] public struct KBDLLHOOKSTRUCT { public uint vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public KEYBDINPUT ki; [FieldOffset(0)] public MOUSEINPUT mi; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public UNION u; }

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string n);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int height, bool repaint);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateSolidBrush(int color);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] public static extern int SetTextColor(IntPtr dc, int color);
        [DllImport("gdi32.dll")] public static extern int SetBkColor(IntPtr dc, int color);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr h, string app, string id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);

        static INPUT Make(ushort vk, ushort scan, uint flags, IntPtr extra)
        {
            var i = new INPUT { type = 1 };
            i.u.ki = new KEYBDINPUT { vk = vk, scan = scan, flags = flags, extra = extra };
            return i;
        }

        static void Send(INPUT[] a) { SendInput((uint)a.Length, a, Marshal.SizeOf(typeof(INPUT))); }

        public static void SendKey(KeyDef k, bool down, IntPtr extra)
        {
            ushort scan = k.Scan != 0 ? k.Scan : (ushort)MapVirtualKey(k.Vk, 0);
            Send(new[] { Make(k.Vk, scan, (k.Ext || k.Scan == 0 ? 1u : 0u) | (down ? 0u : 2u), extra) });
        }

        public static void SendText(string s)
        {
            var l = new List<INPUT>();
            foreach (char c in s.Replace("\r\n", "\n"))
            {
                if (c == '\n' || c == '\t')
                {
                    var k = Keys6.ById[c == '\n' ? "Enter" : "Tab"];
                    l.Add(Make(k.Vk, k.Scan, 0, Marker));
                    l.Add(Make(k.Vk, k.Scan, 2, Marker));
                }
                else
                {
                    l.Add(Make(0, c, 4, Marker));
                    l.Add(Make(0, c, 6, Marker));
                }
            }
            if (l.Count > 0) Send(l.ToArray());
        }

        // ---- Raw Input: หาคีย์บอร์ดที่ต่ออยู่ และบอกว่าปุ่มมาจากตัวไหน ----
        [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICELIST { public IntPtr h; public uint type; }
        [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort page, usage; public uint flags; public IntPtr hwnd; }
        [StructLayout(LayoutKind.Sequential)] public struct RAWINPUTHEADER { public uint type, size; public IntPtr device, wparam; }
        // ช่องสำรองท้าย struct: RAWINPUT จริงใหญ่เท่า RAWMOUSE
        [StructLayout(LayoutKind.Sequential)] public struct RAWKEYBOARD { public RAWINPUTHEADER h; public ushort make, flags, reserved, vkey; public uint message, extra, pad1, pad2; }
        [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([Out] RAWINPUTDEVICELIST[] l, ref uint n, uint size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetRawInputDeviceInfoW")] static extern uint GetRawInputDeviceInfo(IntPtr h, uint cmd, StringBuilder sb, ref uint size);
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, out RAWKEYBOARD d, ref uint size, uint header);

        public static string DeviceName(IntPtr h)
        {
            uint n = 0;
            GetRawInputDeviceInfo(h, 0x20000007, null, ref n);
            if (n == 0) return "";
            var sb = new StringBuilder((int)n + 1);
            GetRawInputDeviceInfo(h, 0x20000007, sb, ref n);
            return sb.ToString();
        }

        public static List<string> KeyboardNames()
        {
            var r = new List<string>();
            uint n = 0, size = (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICELIST));
            GetRawInputDeviceList(null, ref n, size);
            var a = new RAWINPUTDEVICELIST[n + 8];
            n = (uint)a.Length;
            uint got = GetRawInputDeviceList(a, ref n, size);
            if (got == uint.MaxValue) return r;
            for (int i = 0; i < got; i++) if (a[i].type == 1) r.Add(DeviceName(a[i].h));
            return r;
        }

        public static bool RegisterKeyboard(IntPtr hwnd)
        {
            return RegisterRawInputDevices(new[] { new RAWINPUTDEVICE { page = 1, usage = 6, hwnd = hwnd } }, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        }

        public static bool ReadKeyboard(IntPtr lparam, out RAWKEYBOARD k)
        {
            uint size = (uint)Marshal.SizeOf(typeof(RAWKEYBOARD));
            uint got = GetRawInputData(lparam, 0x10000003, out k, ref size, (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER)));
            return got != uint.MaxValue && got > 0 && k.h.type == 1;
        }
    }

    public static class Devices
    {
        /// <summary>คืน "bt", "usb", "2.4g" หรือ null ถ้าไม่ใช่ CMK6</summary>
        public static string ModeOf(string rawName)
        {
            var n = (rawName ?? "").ToUpperInvariant();
            if (n.Contains("VID_5566&PID_0008")) return "usb";
            if (n.Contains("VID&000204E8_PID&7021")) return "bt";
            if (n.Contains("VID_3151&PID_6001")) return "2.4g";
            return null;
        }

        public static string Label(string mode)
        {
            return mode == "usb" ? "สาย USB" : mode == "bt" ? "Bluetooth" : mode == "2.4g" ? "ดองเกิล 2.4G" : "ไม่พบ CMK6";
        }

        public static string Current()
        {
            string best = null;
            foreach (var n in Native.KeyboardNames())
            {
                var m = ModeOf(n);
                if (m == "usb") return m;
                if (m == "bt" || (m != null && best == null)) best = m;
            }
            return best;
        }
    }
}
