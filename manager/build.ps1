# Builds dist\CMK6-Manager.exe with the C# compiler that ships with Windows, then runs the self-test.
# Usage: powershell -ExecutionPolicy Bypass -File manager\build.ps1 [-Version 1.2.3] [-NoHook]
#   Version 0.0.0 means a local build: it does not check for updates by itself.
#   -NoHook skips the test that presses real keys, for build servers.
param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '0.0.0', [switch]$NoHook)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$root = Split-Path $PSScriptRoot
$dist = Join-Path $root 'dist'
$exe = Join-Path $dist 'CMK6-Manager.exe'
New-Item -ItemType Directory -Force $dist | Out-Null

$info = Join-Path ([IO.Path]::GetTempPath()) "cmk6-version-$PID.cs"
"[assembly: System.Reflection.AssemblyVersion(`"$Version.0`")]" | Set-Content $info -Encoding UTF8
# anycpu: one exe runs natively on 64-bit, 32-bit and ARM Windows
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /warnaserror+ "/out:$exe" "/win32icon:$root\packaging\cmk6.ico" `
    /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll $info "$PSScriptRoot\src\*.cs"
$code = $LASTEXITCODE
Remove-Item $info
if ($code -ne 0) { throw 'Build failed. If the exe is in use, exit CMK6 Manager from the tray icon first.' }

$log = Join-Path ([IO.Path]::GetTempPath()) 'cmk6-selftest.txt'
$test = @('--selftest', "`"$log`"")
if ($NoHook) { $test += '--no-hook' }
$p = Start-Process $exe -ArgumentList $test -PassThru -Wait
Get-Content $log -Encoding UTF8
if ($p.ExitCode -ne 0) { throw 'Self-test failed.' }
Write-Host "Built $exe ($Version)"
