# Builds the self test (and the mod kit, if present), runs it in the real game and prints the results.
param([switch]$WithoutKit, [switch]$WithoutPack, [ValidateSet("kit", "pack", "extras")][string]$Suite = "kit", [switch]$Minimized)
$ErrorActionPreference = 'Stop'
if ($Minimized) { Add-Type -Namespace SelfTest -Name Window -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr window, int command);' }
$game = 'D:\SteamLibrary\steamapps\common\Friction'
$plugins = "$game\BepInEx\plugins"
$results = "$game\BepInEx\selftest-results.txt"
if (Get-Process Friction -ErrorAction Ignore) { throw 'Close Friction first.' }
dotnet build "$PSScriptRoot\selftest" -c Release -v q --nologo
if ($LASTEXITCODE) { throw 'Self test build failed.' }
if (-not $WithoutKit) {
    dotnet build "$PSScriptRoot\src" -c Release -v q --nologo
    if ($LASTEXITCODE) { throw 'Mod kit build failed.' }
    Copy-Item "$PSScriptRoot\src\bin\Release\FrictionModKit.dll" $plugins
}
if (-not $WithoutPack -and -not $WithoutKit) {
    dotnet build "$PSScriptRoot\pack" -c Release -v q --nologo
    if ($LASTEXITCODE) { throw 'Mod pack build failed.' }
    Copy-Item "$PSScriptRoot\pack\bin\Release\FrictionModPack.dll" $plugins
    New-Item -ItemType Directory -Force "$game\BepInEx\songs" | Out-Null
    Copy-Item "$PSScriptRoot\songs\*.ogg" "$game\BepInEx\songs"
}
$flag = "$game\BepInEx\selftest-$Suite.flag"
if ($Suite -ne 'kit') { Set-Content $flag '' }
Copy-Item "$PSScriptRoot\selftest\bin\Release\FrictionModKit.SelfTest.dll" $plugins
if (Test-Path $results) { Remove-Item $results }
try {
    Start-Process 'steam://rungameid/4781090'
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt 90) {
        Start-Sleep 1
        if ((Test-Path $results) -and (Get-Content $results) -contains 'DONE') { break }
    }
    if (Test-Path $results) { Get-Content $results } else { 'No results were written.' }
    for ($i = 0; $i -lt 8 -and (Get-Process Friction -ErrorAction Ignore); $i++) { Start-Sleep 1 }
}
finally {
    if (Test-Path $flag) { Remove-Item $flag }
    Remove-Item "$plugins\FrictionModKit.SelfTest.dll" -ErrorAction Continue
}
