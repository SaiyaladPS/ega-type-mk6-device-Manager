using System;
using System.Collections.Generic;
using System.Linq;

namespace Cmk6
{
    /// <summary>ปุ่มหนึ่งปุ่ม: ใช้ scan code ระบุตัวตน จึงไม่ขึ้นกับภาษาแป้นพิมพ์ (ไทย/อังกฤษ)</summary>
    public class KeyDef
    {
        public string Id, Label;
        public ushort Vk, Scan;
        public bool Ext;
        public int Row = -1;        // แถวบนผัง CMK6, -1 = ไม่อยู่บนผัง
        public float X, W;          // หน่วยเป็น u (ปุ่มปกติ = 1u)
        public int Led = -1;        // ตำแหน่ง LED ในช่องไฟสด
        public int StoredLed = -1;  // ตำแหน่ง LED ในช่องที่บันทึกลงคีย์บอร์ด
        public bool FnOutput;       // ปุ่มที่ CMK6 ส่งออกมาเมื่อกด Fn ร่วม
    }

    public static class Keys6
    {
        public static readonly List<KeyDef> All = new List<KeyDef>();
        public static readonly Dictionary<string, KeyDef> ById = new Dictionary<string, KeyDef>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<int, KeyDef> byScan = new Dictionary<int, KeyDef>();
        public static readonly string[] Mods = { "Ctrl", "Shift", "Alt", "Win" };

        /// <summary>เลข LED ตามผังของ EGA; บอร์ดจริงอาจต่างไป ดู LedMapper</summary>
        public static readonly Dictionary<string, int> DefaultLeds = new Dictionary<string, int>();

        public static void ApplyLeds(IDictionary<string, int> map, IDictionary<string, int> stored)
        {
            foreach (var d in DefaultLeds)
            {
                int led;
                ById[d.Key].Led = map != null && map.TryGetValue(d.Key, out led) ? led : d.Value;
                ById[d.Key].StoredLed = stored != null && stored.TryGetValue(d.Key, out led) ? led : d.Value;
            }
        }

        static float cursor;
        static int row;

        static KeyDef Add(string id, string label, int vk, int scan, bool ext)
        {
            var k = new KeyDef { Id = id, Label = label, Vk = (ushort)vk, Scan = (ushort)scan, Ext = ext };
            All.Add(k);
            ById[id] = k;
            if (scan != 0) byScan[scan | (ext ? 0x10000 : 0)] = k;
            return k;
        }

        static void NewRow(int r) { row = r; cursor = 0; }

        static void K(string id, string label, int vk, int scan, float w = 1, bool ext = false)
        {
            var k = Add(id, label, vk, scan, ext);
            k.Row = row; k.X = cursor; k.W = w;
            cursor += w;
        }

        static void Letters(string s, int scan) { foreach (char c in s) K(c.ToString(), c.ToString(), c, scan++); }
        static void F(string id, string label, int vk, int scan, bool ext = false) { Add(id, label, vk, scan, ext).FnOutput = true; }
        static void O(string id, string label, int vk, int scan = 0, bool ext = false) { Add(id, label, vk, scan, ext); }

        static Keys6()
        {
            // ผัง 63 ปุ่มตามคู่มือ EGA TYPE CMK6
            NewRow(0); K("Esc", "Esc", 0x1B, 0x01); Letters("1234567890", 0x02);
            K("Minus", "-", 0xBD, 0x0C); K("Equal", "=", 0xBB, 0x0D); K("Backspace", "Backspace", 0x08, 0x0E, 2);
            NewRow(1); K("Tab", "Tab", 0x09, 0x0F, 1.5f); Letters("QWERTYUIOP", 0x10);
            K("LBracket", "[", 0xDB, 0x1A); K("RBracket", "]", 0xDD, 0x1B); K("Backslash", "\\", 0xDC, 0x2B, 1.5f);
            NewRow(2); K("CapsLock", "Caps", 0x14, 0x3A, 1.75f); Letters("ASDFGHJKL", 0x1E);
            K("Semicolon", ";", 0xBA, 0x27); K("Quote", "'", 0xDE, 0x28); K("Enter", "Enter", 0x0D, 0x1C, 2.25f);
            NewRow(3); K("LShift", "Shift", 0xA0, 0x2A, 2.25f); Letters("ZXCVBNM", 0x2C);
            K("Comma", ",", 0xBC, 0x33); K("Period", ".", 0xBE, 0x34); K("Slash", "/", 0xBF, 0x35);
            K("Up", "↑", 0x26, 0x48, 1, true); K("RShift", "Shift", 0xA1, 0x36, 1.75f);
            NewRow(4); K("LCtrl", "Ctrl", 0xA2, 0x1D, 1.25f); K("LWin", "Win", 0x5B, 0x5B, 1.25f, true); K("LAlt", "Alt", 0xA4, 0x38, 1.25f);
            K("Space", "Space", 0x20, 0x39, 6.25f); K("RAlt", "Alt", 0xA5, 0x38, 1, true);
            K("Left", "←", 0x25, 0x4B, 1, true); K("Down", "↓", 0x28, 0x50, 1, true); K("Right", "→", 0x27, 0x4D, 1, true);
            K("Fn", "Fn", 0, 0);
            // ตำแหน่ง LED จากไฟล์ผัง 64 ปุ่มของโปรแกรม EGA CMK6 เรียงตามแถวซ้ายไปขวา
            int[] leds =
            {
                0, 7, 13, 19, 25, 31, 37, 43, 49, 55, 61, 67, 73, 79,
                2, 8, 14, 20, 26, 32, 38, 44, 50, 56, 62, 68, 74, 80,
                3, 9, 15, 21, 27, 33, 39, 45, 51, 57, 63, 69, 81,
                4, 10, 16, 22, 28, 34, 40, 46, 52, 58, 64, 94, 76,
                5, 11, 17, 35, 65, 89, 95, 101, 77
            };
            for (int i = 0; i < leds.Length; i++) { All[i].Led = All[i].StoredLed = leds[i]; DefaultLeds[All[i].Id] = leds[i]; }

            F("Grave", "`", 0xC0, 0x29);
            for (int i = 1; i <= 12; i++) F("F" + i, "F" + i, 0x6F + i, i <= 10 ? 0x3A + i : 0x4C + i);
            F("PrintScreen", "PrtSc", 0x2C, 0x37, true); F("ScrollLock", "ScrLk", 0x91, 0x46); F("Pause", "Pause", 0x13, 0x45);
            F("Insert", "Ins", 0x2D, 0x52, true); F("Delete", "Del", 0x2E, 0x53, true);
            F("Home", "Home", 0x24, 0x47, true); F("End", "End", 0x23, 0x4F, true);
            F("PageUp", "PgUp", 0x21, 0x49, true); F("PageDown", "PgDn", 0x22, 0x51, true);

            // ไม่มีบน CMK6: ใช้เป็นปลายทางของการรีแมป
            O("RCtrl", "Ctrl ขวา", 0xA3, 0x1D, true); O("Menu", "Menu", 0x5D, 0x5D, true);
            for (int i = 13; i <= 24; i++) O("F" + i, "F" + i, 0x6F + i, i == 24 ? 0x76 : 0x57 + i);
            O("VolumeUp", "เพิ่มเสียง", 0xAF); O("VolumeDown", "ลดเสียง", 0xAE); O("Mute", "ปิดเสียง", 0xAD);
            O("PlayPause", "เล่น/หยุด", 0xB3); O("NextTrack", "เพลงถัดไป", 0xB0); O("PrevTrack", "เพลงก่อนหน้า", 0xB1); O("StopMedia", "หยุดเพลง", 0xB2);
            O("BrowserBack", "เว็บ: ย้อนกลับ", 0xA6); O("BrowserForward", "เว็บ: ไปหน้า", 0xA7); O("BrowserHome", "เว็บ: หน้าแรก", 0xAC);
            O("Mail", "อีเมล", 0xB4); O("Calculator", "เครื่องคิดเลข", 0xB7);
        }

        public static KeyDef FromScan(int scan, bool ext)
        {
            KeyDef k;
            if (scan == 0x36) ext = false;                           // Windows ติดธง extended ให้ Shift ขวา
            if (scan == 0x54 && !ext) { scan = 0x37; ext = true; }   // Alt+PrtSc = SysRq
            return byScan.TryGetValue(scan | (ext ? 0x10000 : 0), out k) ? k : null;
        }

        static KeyDef Mod(string m)
        {
            switch (m)
            {
                case "Ctrl": return ById["LCtrl"];
                case "Shift": return ById["LShift"];
                case "Alt": return ById["LAlt"];
                default: return ById["LWin"];
            }
        }

        /// <summary>"Ctrl+Shift+S" -> รายการปุ่มตามลำดับกด; คืน null ถ้าไม่ถูกต้อง</summary>
        public static List<KeyDef> ParseCombo(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var r = new List<KeyDef>();
            foreach (var part in text.Split('+'))
            {
                var t = part.Trim();
                var m = Mods.FirstOrDefault(x => x.Equals(t, StringComparison.OrdinalIgnoreCase));
                KeyDef k = m != null ? Mod(m) : null;
                if (k == null && (!ById.TryGetValue(t, out k) || k.Vk == 0)) return null;
                if (!r.Contains(k)) r.Add(k);
            }
            return r;
        }

        public static string Pretty(string combo)
        {
            return string.Join("+", combo.Split('+').Select(p => { KeyDef k; return ById.TryGetValue(p.Trim(), out k) ? k.Label : p.Trim(); }));
        }
    }
}
