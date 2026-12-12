# Toglie tutto ciò che installa.ps1 ha messo: programma, avvio con Windows, impostazioni, app e driver.
$ErrorActionPreference = 'Stop'
$dir = "$env:LOCALAPPDATA\Programs\TabletMonitor"

Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' TabletMonitor -ErrorAction SilentlyContinue
Get-Process TabletMonitor -ErrorAction SilentlyContinue | Stop-Process -Force

if (Test-Path "$dir\TabletMonitor.exe") {
    & "$dir\TabletMonitor.exe" --off | Out-Host   # il monitor virtuale può essere rimasto acceso
    $adb = "$dir\adb.exe"
    $serials = @(& $adb devices | Where-Object { $_ -match '\tdevice$' } | ForEach-Object { ($_ -split '\t')[0] })
    if (-not $serials) { Write-Warning 'Nessun tablet collegato: l''app resta sul tablet, toglila da lì.' }
    foreach ($serial in $serials) { & $adb -s $serial uninstall it.tabletmonitor }   # sugli altri dispositivi non fa nulla
    & $adb kill-server
}

if (Test-Path "$env:ProgramFiles\TabletMonitor\driver") {
    'Rimuovo il driver del monitor virtuale (richiede l''amministratore)'
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\rimuovi-driver.ps1`""
    if ($p.ExitCode -ne 0) { Write-Warning "Driver non rimosso: vedi $env:TEMP\rimuovi-driver.log" }
}

foreach ($folder in $dir, "$env:APPDATA\TabletMonitor") {
    if (Test-Path $folder) { Remove-Item -Recurse -Force $folder }
}
'Disinstallazione completata.'
