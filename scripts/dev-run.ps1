# Builds, installs the app on the tablet (USB) and streams the virtual monitor.
# The program sets up the adb tunnel and starts the app.
# Usage: scripts\dev-run.ps1            virtual monitor (Ctrl+C to quit)
#      scripts\dev-run.ps1 -Monitor 2   mirror an existing monitor (list: TabletMonitor.exe --list)
param([int]$Monitor = -1)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
function Invoke-Checked([string]$exe) {
    & $exe @args
    if ($LASTEXITCODE -ne 0) { throw "$exe $args : error $LASTEXITCODE" }
}

$adb = (Get-Command adb -ErrorAction SilentlyContinue).Source
if (-not $adb) { $adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe" }
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "$env:ProgramFiles\dotnet\dotnet.exe" }

# a running server would keep the file and the port busy
Get-Process TabletMonitor -ErrorAction SilentlyContinue | Stop-Process -Force

Invoke-Checked $dotnet build "$root\pc\TabletMonitor" -v q --nologo
# the app from its release, or just built in its repository next to this one (release.ps1)
$apk = "$root\TabletMonitor.apk"
if (-not (Test-Path $apk)) { $apk = "$root\..\tablet-monitor-android\TabletMonitor.apk" }

$pc = "$root\pc\TabletMonitor\bin\Debug\net10.0-windows10.0.22621.0\TabletMonitor.exe"
# with cable and Wi-Fi together adb needs to be told which: cable first
$serial = & $adb devices | Where-Object { $_ -match '\tdevice$' } | ForEach-Object { ($_ -split '\t')[0] } |
    Sort-Object { $_ -match ':|_adb-tls' } | Select-Object -First 1
if (-not $serial) { throw 'No tablet: plug in the cable or turn on wireless debugging' }
if (Test-Path $apk) { Invoke-Checked $adb -s $serial install -r $apk }
Invoke-Checked $adb -s $serial shell setprop log.tag.TabletMonitor VERBOSE   # the tablet drops logs below "error"
# Out-Host: the program has no console of its own, and PowerShell would not wait for it
if ($Monitor -ge 0) { Invoke-Checked $pc --monitor $Monitor | Out-Host } else { Invoke-Checked $pc | Out-Host }
