using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Cmk6
{
    public class Act
    {
        public string Type { get; set; }    // key | text | macro | run | disable
        public string Value { get; set; }
        public string Args { get; set; }

        public string Describe()
        {
            switch (Type)
            {
                case "key": return Keys6.Pretty(Value);
                case "text": return "“" + Value.Replace("\r", "").Replace("\n", " ") + "”";
                case "macro": return "▶ " + Value;
                case "run":
                    var i = Value.TrimEnd('/', '\\').LastIndexOfAny(new[] { '/', '\\' });
                    return "↗ " + Value.TrimEnd('/', '\\').Substring(i + 1);
                case "disable": return "ปิดปุ่ม";
            }
            return "";
        }
    }

    public class Profile
    {
        public string Name { get; set; }
        public string Process { get; set; }     // สลับอัตโนมัติเมื่อโปรแกรมนี้อยู่หน้าสุด
        public string LayerKey { get; set; }
        public Dictionary<string, Act> Base { get; set; }
        public Dictionary<string, Act> Layer { get; set; }
        public Profile() { Process = ""; LayerKey = ""; Base = new Dictionary<string, Act>(); Layer = new Dictionary<string, Act>(); }
    }

    public class Macro
    {
        public string Name { get; set; }
        public string Script { get; set; }
        public int Repeat { get; set; }         // 0 = วนขณะกดค้าง
        public Macro() { Script = ""; Repeat = 1; }
    }

    public class MacroStep
    {
        public string Op, Text;
        public List<KeyDef> Keys;
        public int Ms;
    }

    public static class MacroScript
    {
        public static List<MacroStep> Parse(string script, out string error)
        {
            error = null;
            var steps = new List<MacroStep>();
            var lines = (script ?? "").Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].TrimStart();
                if (line.Trim() == "" || line[0] == '#') continue;
                string at = "บรรทัด " + (i + 1) + ": ";
                int sp = line.IndexOf(' '), ms;
                string op = (sp < 0 ? line : line.Substring(0, sp)).Trim().ToLowerInvariant();
                string arg = sp < 0 ? "" : line.Substring(sp + 1);
                var s = new MacroStep { Op = op };
                if (op == "text")
                {
                    if (arg == "") { error = at + "ไม่มีข้อความ"; return null; }
                    s.Text = arg;
                }
                else if (op == "wait")
                {
                    if (!int.TryParse(arg.Trim(), out ms) || ms < 0 || ms > 600000) { error = at + "wait ต้องเป็น 0–600000 มิลลิวินาที"; return null; }
                    s.Ms = ms;
                }
                else if (op == "key" || op == "down" || op == "up")
                {
                    s.Keys = Keys6.ParseCombo(arg);
                    if (s.Keys == null) { error = at + "ไม่รู้จักปุ่ม “" + arg.Trim() + "”"; return null; }
                }
                else { error = at + "ไม่รู้จักคำสั่ง “" + op + "” (ใช้ key, down, up, wait, text)"; return null; }
                steps.Add(s);
            }
            return steps;
        }
    }

    public class Config
    {
        public bool Enabled { get; set; }
        public bool OnlyWhenConnected { get; set; }
        public bool AutoSwitch { get; set; }
        public string Active { get; set; }
        public List<Profile> Profiles { get; set; }
        public List<Macro> Macros { get; set; }
        public LightState Light { get; set; }
        public List<LiveEffect> LiveEffects { get; set; }            // เอฟเฟกต์ที่ผู้ใช้สร้าง
        public LiveEffect Live { get; set; }                         // กำลังเล่นอยู่ (null = ไม่เล่น)
        public Dictionary<string, string> KeyColors { get; set; }     // ใช้กับโหมดกำหนดสีเอง
        public Dictionary<string, int> LedMap { get; set; }          // ผัง LED ช่องไฟสดที่วัดจากบอร์ดนี้ (null = ผังของ EGA)
        public Dictionary<string, int> StoredLedMap { get; set; }    // เหมือนกัน แต่ของช่องที่บันทึกลงคีย์บอร์ด
        public bool PaintLive { get; set; }                          // โหมดกำหนดสีเอง: แสดงผ่านไฟสดแทนการบันทึก
        public bool RotateOn { get; set; }                           // สลับรูปแบบไฟเองตามเวลา
        public int RotateMinutes { get; set; }
        public bool RotateRandom { get; set; }
        public bool CheckUpdates { get; set; }                       // เช็กเวอร์ชันใหม่เองตอนเปิดโปรแกรม
        public List<int> RotateModes { get; set; }
        public string BgColor { get; set; }                          // สีพื้นหลังโปรแกรม
        public bool BgImage { get; set; }                            // ใช้รูป background.png ข้างไฟล์ตั้งค่า
        public int BgFade { get; set; }                              // กลบรูปด้วยสีพื้นกี่ % (0–90)
        public int PanelOpacity { get; set; }                        // ความทึบของแผงเมื่อใช้รูป (20–100)
        public LightState SavedLight { get; set; }                   // ค่าที่คีย์บอร์ดยืนยันว่ารับไว้ล่าสุด
        public bool PaintOn { get; set; }                            // กำลังแสดงอยู่ ให้แสดงต่อเมื่อเปิดโปรแกรม

        public Config()
        {
            Enabled = true; OnlyWhenConnected = true; AutoSwitch = true;
            Profiles = new List<Profile>(); Macros = new List<Macro>();
            CheckUpdates = true;
            BgColor = Theme.DefaultBg; BgFade = 60; PanelOpacity = 75;
            RotateMinutes = 5; RotateModes = LightRotation.DefaultModes();
            LiveEffects = new List<LiveEffect>(); Light = new LightState(); KeyColors = new Dictionary<string, string>();
        }

        public Profile Find(string name) { return Profiles.FirstOrDefault(p => p.Name == name); }
        public Macro FindMacro(string name) { return Macros.FirstOrDefault(m => m.Name == name); }

        public static string DefaultPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CMK6Manager", "config.json"); }
        }

        /// <summary>เติมค่าที่ขาดและตัดรายการที่ใช้ไม่ได้ เพื่อให้ไฟล์ที่แก้ด้วยมือไม่ทำให้โปรแกรมล้ม</summary>
        public void Normalize()
        {
            Profiles = (Profiles ?? new List<Profile>()).Where(p => p != null && !string.IsNullOrWhiteSpace(p.Name)).GroupBy(p => p.Name).Select(g => g.First()).ToList();
            Macros = (Macros ?? new List<Macro>()).Where(m => m != null && !string.IsNullOrWhiteSpace(m.Name)).GroupBy(m => m.Name).Select(g => g.First()).ToList();
            foreach (var m in Macros) { m.Script = m.Script ?? ""; m.Repeat = Math.Max(0, Math.Min(1000, m.Repeat)); }
            if (Profiles.Count == 0) Profiles.Add(new Profile { Name = "ทั่วไป" });
            foreach (var p in Profiles)
            {
                p.Process = p.Process ?? "";
                if (p.LayerKey == null || !Keys6.ById.ContainsKey(p.LayerKey)) p.LayerKey = "";
                p.Base = Clean(p.Base);
                p.Layer = Clean(p.Layer);
            }
            Light = Light ?? new LightState();
            Light.Normalize();
            LiveEffects = (LiveEffects ?? new List<LiveEffect>()).Where(e => e != null && !string.IsNullOrWhiteSpace(e.Name)).ToList();
            foreach (var e in LiveEffects) e.Normalize();
            if (Live != null) Live.Normalize();
            KeyColors = (KeyColors ?? new Dictionary<string, string>()).Where(e => Keys6.ById.ContainsKey(e.Key) && LightState.Parse(e.Value) != null).ToDictionary(e => e.Key, e => e.Value);
            if (LightState.Parse(BgColor) == null) BgColor = Theme.DefaultBg;
            BgFade = Math.Max(0, Math.Min(90, BgFade)); PanelOpacity = Math.Max(20, Math.Min(100, PanelOpacity));
            RotateMinutes = Math.Max(1, Math.Min(LightRotation.MaxMinutes, RotateMinutes)); RotateModes = LightRotation.Valid(RotateModes);
            LedMap = ValidLeds(LedMap); StoredLedMap = ValidLeds(StoredLedMap);
            if (Active == null || Find(Active) == null) Active = Profiles[0].Name;
        }

        static Dictionary<string, Act> Clean(Dictionary<string, Act> d)
        {
            var r = new Dictionary<string, Act>();
            if (d != null)
                foreach (var e in d)
                {
                    KeyDef k;
                    if (Keys6.ById.TryGetValue(e.Key, out k) && Valid(e.Value)) r[k.Id] = e.Value;
                }
            return r;
        }

        static bool Valid(Act a)
        {
            if (a == null) return false;
            switch (a.Type)
            {
                case "disable": return true;
                case "key": return Keys6.ParseCombo(a.Value) != null;
                case "text": case "macro": case "run": return !string.IsNullOrEmpty(a.Value);
            }
            return false;
        }

        static Dictionary<string, int> ValidLeds(Dictionary<string, int> map)
        {
            if (map == null) return null;
            var ok = map.Where(e => Keys6.DefaultLeds.ContainsKey(e.Key) && e.Value >= -1 && e.Value < 128).ToList();
            var lit = ok.Where(e => e.Value >= 0).ToList();
            return ok.Count == Keys6.DefaultLeds.Count && lit.Select(e => e.Value).Distinct().Count() == lit.Count ? ok.ToDictionary(e => e.Key, e => e.Value) : null;
        }

        public static Config Parse(string json)
        {
            var c = new JavaScriptSerializer().Deserialize<Config>(json);
            if (c == null) throw new InvalidDataException("ไฟล์ว่าง");
            c.Normalize();
            return c;
        }

        public string ToJson() { return new JavaScriptSerializer().Serialize(this); }

        public static Config Load(string path, out string warning)
        {
            warning = null;
            if (File.Exists(path))
            {
                try { return Parse(File.ReadAllText(path, Encoding.UTF8)); }
                catch (Exception ex)
                {
                    var bad = path + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
                    File.Copy(path, bad, true);
                    warning = "อ่านไฟล์ตั้งค่าไม่ได้ (" + ex.Message + ")\nเริ่มด้วยค่าเริ่มต้น และเก็บไฟล์เดิมไว้ที่\n" + bad;
                }
            }
            var c = new Config();
            c.Normalize();
            return c;
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, ToJson(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, path + ".bak"); else File.Move(tmp, path);
        }
    }
}
