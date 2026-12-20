## เลือกไฟล์ที่ต้องโหลด

| ระบบ | ไฟล์ | ได้อะไร |
|---|---|---|
| Windows 10/11 (64-bit, 32-bit, ARM) | `…windows-setup.exe` | โปรแกรมเต็ม มีหน้าต่าง: ตั้งค่าปุ่ม มาโคร โปรไฟล์ ไฟ RGB ไฟตามเพลง |
| macOS ชิป Apple (M1 ขึ้นไป) | `…macos-apple-silicon.pkg` | คำสั่ง `cmk6` ใน Terminal: สั่งไฟอย่างเดียว |
| macOS ชิป Intel | `…macos-intel.pkg` | เหมือนข้างบน |
| Ubuntu / Debian | `…linux-amd64.deb` หรือ `…linux-arm64.deb` | เหมือนข้างบน |
| Linux อื่น | `…linux-….tar.gz` แล้วสั่ง `sudo ./install.sh` | เหมือนข้างบน |

การสั่งไฟต้องต่อคีย์บอร์ดด้วยสาย USB ทุกระบบ

ไฟล์ยังไม่ได้เซ็นด้วยใบรับรองแบบเสียเงิน ระบบจึงเตือนตอนเปิดครั้งแรก
- Windows: กด **More info** แล้ว **Run anyway**
- macOS: เปิดไฟล์หนึ่งครั้ง แล้วไปที่ **System Settings → Privacy & Security → Open Anyway**

เวอร์ชัน macOS และ Linux ผ่านการทดสอบกับคีย์บอร์ดจำลองเท่านั้น ยังไม่ได้ลองกับ CMK6 จริงบนสองระบบนี้
