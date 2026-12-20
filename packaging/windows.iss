; ตัวติดตั้ง Windows (Inno Setup)  ISCC /DVersion=1.2.3 packaging\windows.iss
#ifndef Version
  #define Version "1.0.0"
#endif

[Setup]
AppId={{6D1F6C0E-9C1B-4C4E-9B53-CB0B3C6E5566}
AppName=CMK6 Manager
AppVersion={#Version}
DefaultDirName={autopf}\CMK6 Manager
DisableProgramGroupPage=yes
; ติดตั้งเฉพาะผู้ใช้นี้ ไม่ต้องใช้สิทธิ์ผู้ดูแล
PrivilegesRequired=lowest
MinVersion=10.0
AppMutex=Local\CMK6Manager
OutputDir=..\out
OutputBaseFilename=CMK6-Manager-{#Version}-windows-setup
SetupIconFile=cmk6.ico
UninstallDisplayIcon={app}\CMK6-Manager.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes

[Files]
Source: "..\dist\CMK6-Manager.exe"; DestDir: "{app}"; Flags: ignoreversion

[Tasks]
Name: desktop; Description: "สร้างไอคอนบนเดสก์ท็อป"
Name: startup; Description: "เปิดโปรแกรมพร้อม Windows"; Flags: unchecked

[Icons]
Name: "{autoprograms}\CMK6 Manager"; Filename: "{app}\CMK6-Manager.exe"
Name: "{autodesktop}\CMK6 Manager"; Filename: "{app}\CMK6-Manager.exe"; Tasks: desktop

[Registry]
; ค่าเดียวกับสวิตช์ "เปิดโปรแกรมพร้อม Windows" ในโปรแกรม
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "CMK6Manager"; ValueData: """{app}\CMK6-Manager.exe"" --tray"; Tasks: startup
; เคยเปิดไว้แล้ว: ให้ชี้มาที่ตัวที่เพิ่งติดตั้ง ไม่ใช่ไฟล์เก่า
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "CMK6Manager"; ValueData: """{app}\CMK6-Manager.exe"" --tray"; Check: StartupOn
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "CMK6Manager"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\CMK6-Manager.exe"; Description: "เปิด CMK6 Manager"; Flags: nowait postinstall skipifsilent
; อัปเดตจากในโปรแกรม: เปิดกลับให้เอง
Filename: "{app}\CMK6-Manager.exe"; Flags: nowait; Check: Relaunch

[Code]
function StartupOn: Boolean;
begin
  Result := RegValueExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'CMK6Manager');
end;

function Relaunch: Boolean;
begin
  Result := ExpandConstant('{param:relaunch|0}') = '1';
end;
