# Sends real key presses and clicks to the installed mod kit in the practice map. Takes over the mouse for ~15 s.
param([int]$SlowMotionY = 253)
$ErrorActionPreference = 'Stop'
$bep = 'D:\SteamLibrary\steamapps\common\Friction\BepInEx'
$flag = "$bep\selftest-input.flag"; $results = "$bep\selftest-results.txt"; $dll = "$bep\plugins\FrictionModKit.SelfTest.dll"
if (Get-Process Friction -ErrorAction Ignore) { throw 'Close Friction first.' }
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class In {
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint f,int x,int y,uint d,UIntPtr e);
[DllImport("user32.dll")] public static extern void keybd_event(byte v,byte s,uint f,UIntPtr e);
[DllImport("user32.dll")] public static extern uint MapVirtualKeyEx(uint c,uint t,IntPtr l);
[DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint t);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,IntPtr p);
// Uses the game window's layout, so letters are right on AZERTY and others.
public static void Letter(char c,bool down){ IntPtr l=GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(),IntPtr.Zero)); keybd_event((byte)c,(byte)MapVirtualKeyEx(c,0,l),down?0u:2u,UIntPtr.Zero); } }
'@
[void][In]::SetProcessDPIAware()
dotnet build "$PSScriptRoot\selftest" -c Release -v q --nologo | Out-Null
if ($LASTEXITCODE) { throw 'Self test build failed.' }
$script:failed = 0
function Check($name, $ok, $detail) { if (-not $ok) { $script:failed++ }; "$(if ($ok) {'PASS'} else {'FAIL'}) $name [$detail]" }
function State { for ($i = 0; $i -lt 20; $i++) { $f = "$(Get-Content $results -Raw -ErrorAction Ignore)".Split('|'); if ($f.Count -eq 7) { return [pscustomobject]@{ Open = $f[0]; Speed = [double]$f[1]; Dash = [double]$f[2]; Cam = [double]$f[3]; Scale = [double]$f[4]; Moved = [double]$f[5]; Label = $f[6].Trim() } }; Start-Sleep -Milliseconds 60 }; throw 'No state from the game.' }
function Focus { if ([In]::GetForegroundWindow() -ne $game.MainWindowHandle) { throw 'Friction lost focus, stopping input.' } }
function Key($vk, $scan) { Focus; [In]::keybd_event($vk, $scan, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [In]::keybd_event($vk, $scan, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 400 }
function Click($x, $y) { Focus; [void][In]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 200; [In]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [In]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 400 }
function Nudge { Focus; 1..10 | ForEach-Object { [In]::mouse_event(1, 12, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 20 }; Start-Sleep -Milliseconds 250 }
Set-Content $flag ''
if (Test-Path $results) { Remove-Item $results }
Copy-Item "$PSScriptRoot\selftest\bin\Release\FrictionModKit.SelfTest.dll" $dll
try {
    Start-Process 'steam://rungameid/4781090'
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ("$(Get-Content $results -Raw -ErrorAction Ignore)" -notmatch '\|') { if ($sw.Elapsed.TotalSeconds -gt 40) { throw 'Game did not reach the practice map.' }; Start-Sleep -Milliseconds 500 }
    $game = Get-Process Friction | Select-Object -First 1
    Start-Sleep 1
    $a = State; Nudge; $b = State
    Check 'camera turns before the menu opens' ($a.Cam -ne $b.Cam) "$($a.Cam) -> $($b.Cam)"
    Key 0x70 0x3B; $a = State
    Check 'F1 opens the menu' ($a.Open -eq 'True') $a.Open
    Nudge; $b = State
    Check 'camera stays still while the menu is open' ($a.Cam -eq $b.Cam) "$($a.Cam) -> $($b.Cam)"
    $a = State; Click 380 153; $b = State
    Check 'clicking the speed slider changes speed' ($b.Speed -gt $a.Speed) "$($a.Speed) -> $($b.Speed)"
    Check 'clicking the menu does not dash' ($a.Dash -eq $b.Dash) "$($a.Dash) -> $($b.Dash)"
    Click 270 373; $c = State
    Check 'reset button restores speed' ($c.Speed -eq $a.Speed) "$($b.Speed) -> $($c.Speed)"
    Check 'clicking reset does not dash' ($c.Dash -eq $b.Dash) "$($b.Dash) -> $($c.Dash)"
    # Mods tab, then the slow motion row (fifth row while every mod is off).
    Click 432 97; Click 51 $SlowMotionY
    $label = (State).Label; [In]::Letter($label, $true); Start-Sleep -Milliseconds 300; $d = State
    [In]::Letter($label, $false); Start-Sleep -Milliseconds 300; $e = State
    Check 'holding the key shown in the Mods tab slows time' ($d.Scale -lt 0.6) "key $label, scale $($d.Scale)"
    Check 'releasing it restores time' ($e.Scale -eq 1) $e.Scale
    Click 51 193
    [In]::Letter('V', $true); Start-Sleep -Milliseconds 80; [In]::Letter('V', $false); Start-Sleep -Milliseconds 200; $a = State
    [In]::keybd_event(0x26, 0x48, 1, [UIntPtr]::Zero); Start-Sleep -Milliseconds 500; [In]::keybd_event(0x26, 0x48, 3, [UIntPtr]::Zero); Start-Sleep -Milliseconds 200; $b = State
    [In]::Letter('V', $true); Start-Sleep -Milliseconds 80; [In]::Letter('V', $false); Click 51 193
    Check 'V flies and the up arrow moves' ([Math]::Abs($b.Moved - $a.Moved) -gt 5) "$($a.Moved) -> $($b.Moved)"
    Check 'clicking the Mods tab does not dash' ($e.Dash -eq $c.Dash) "$($c.Dash) -> $($e.Dash)"
    Key 0x70 0x3B; $a = State
    Check 'F1 closes the menu' ($a.Open -eq 'False') $a.Open
    Start-Sleep 1; Click 960 540; $b = State
    Check 'left click still dashes with the menu closed' ($b.Dash -gt $a.Dash) "$($a.Dash) -> $($b.Dash)"
    "failures: $script:failed"
}
finally {
    Remove-Item $flag -ErrorAction Continue
    for ($i = 0; $i -lt 10 -and (Get-Process Friction -ErrorAction Ignore); $i++) { Start-Sleep 1 }
    Remove-Item $dll -ErrorAction Continue
}
