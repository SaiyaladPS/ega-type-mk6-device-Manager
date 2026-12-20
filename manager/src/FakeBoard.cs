using System;
using System.Collections.Generic;

namespace Cmk6
{
    /// <summary>คีย์บอร์ดจำลองสำหรับทดสอบโปรโตคอลไฟ ใช้ร่วมกันทั้งโปรแกรม Windows และเครื่องมือใน cli/</summary>
    class FakeBoard : ILightLink
    {
        public byte[] State = new byte[65];
        public readonly byte[] Leds = new byte[384], Live = new byte[384];
        public readonly List<byte> Log = new List<byte>();
        public readonly List<byte> Modes = new List<byte>();
        public byte Refuse;
        bool open;
        public FakeBoard() { State[1] = 0xAA; State[2] = 5; State[5] = 0x20; State[10] = 0xAA; State[11] = 6; State[12] = 80; State[13] = 1; State[15] = 1; State[26] = 1; State[29] = 0x64; }
        public byte[] Exchange(byte[] p)
        {
            Log.Add(p[2]);
            int sum = 0;
            for (int i = 5; i < 65; i++) sum += p[i];
            if (p.Length != 65 || p[0] != 0 || p[1] != 0x55 || p[4] != (byte)sum || p[2] == Refuse) return null;
            if (p[2] != 1 && !open) return null;
            var r = new byte[65];
            if (p[2] == 1) open = true;
            else if (p[2] == 2) open = false;
            else if (p[2] == 5) r = (byte[])State.Clone();
            else if (p[2] == 6) { State = (byte[])p.Clone(); Modes.Add(p[11]); }
            else if (p[2] == 0x0B || p[2] == 0xDD) { Array.Copy(p, 9, p[2] == 0xDD ? Live : Leds, p[6] | p[7] << 8, p[5]); if (p[2] == 0x0B) State[11] = 0; }
            else return null;
            r[0] = 0; r[1] = 0xAA; r[2] = p[2];
            return r;
        }
        public void Dispose() { }
    }
}
