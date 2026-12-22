# Removes everything install.ps1 added: program, start with Windows, settings, app and driver.
$ErrorActionPreference = 'Stop'
$dir = "$env:LOCALAPPDATA\Programs\TabletMonitor"

Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' TabletMonitor -ErrorAction SilentlyContinue
Get-Process TabletMonitor -ErrorAction SilentlyContinue | Stop-Process -Force

if (Test-Path "$dir\TabletMonitor.exe") {
    & "$dir\TabletMonitor.exe" --off | Out-Host   # the virtual monitor may still be on
    $adb = "$dir\adb.exe"
    $serials = @(& $adb devices | Where-Object { $_ -match '\tdevice$' } | ForEach-Object { ($_ -split '\t')[0] })
    if (-not $serials) { Write-Warning 'No tablet connected: the app stays on the tablet, remove it from there.' }
    foreach ($serial in $serials) { & $adb -s $serial uninstall it.tabletmonitor }   # does nothing on other devices
    & $adb kill-server
}

if (Test-Path "$env:ProgramFiles\TabletMonitor\driver") {
    'Removing the virtual monitor driver (needs administrator)'
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\remove-driver.ps1`""
    if ($p.ExitCode -ne 0) { Write-Warning "Driver not removed: see $env:TEMP\remove-driver.log" }
}

# the last two belong to the single-file program: adb next to its settings, and what old versions unpacked
foreach ($folder in $dir, "$env:APPDATA\TabletMonitor", "$env:LOCALAPPDATA\TabletMonitor", "$env:TEMP\.net\TabletMonitor") {
    if (Test-Path $folder) { Remove-Item -Recurse -Force $folder }
}
'Uninstall complete.'
