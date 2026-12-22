# Installs Tablet Monitor for the current user: program, tablet app, monitor driver, start with Windows.
# Asks for administrator only for the driver, and only if missing. Run it again to update.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dir = "$env:LOCALAPPDATA\Programs\TabletMonitor"
function Invoke-Checked([string]$exe) {
    & $exe @args
    if ($LASTEXITCODE -ne 0) { throw "$exe $args : error $LASTEXITCODE" }
}

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "$env:ProgramFiles\dotnet\dotnet.exe" }

# the running program and the adb server keep the files locked
Get-Process TabletMonitor -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process adb -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$dir\*" } | Stop-Process -Force

Invoke-Checked $dotnet publish "$root\pc\TabletMonitor" -c Release -r win-x64 --self-contained -o $dir -v q --nologo
# the app from its release, or just built in its repository next to this one (release.ps1)
$apk = "$root\TabletMonitor.apk"
if (-not (Test-Path $apk)) { $apk = "$root\..\tablet-monitor-android\TabletMonitor.apk" }

$adb = "$dir\adb.exe"
if (-not (Test-Path $adb)) { throw "adb.exe not copied: install Android platform-tools and run again" }
$serial = & $adb devices | Where-Object { $_ -match '\tdevice$' } | ForEach-Object { ($_ -split '\t')[0] } |
    Sort-Object { $_ -match ':|_adb-tls' } | Select-Object -First 1
if (-not (Test-Path $apk)) { Write-Warning "Missing $apk : tablet app not installed." }
elseif ($serial) { Invoke-Checked $adb -s $serial install -r $apk }
else { Write-Warning 'No tablet connected: app not installed. Plug in the cable and run again.' }

if (-not (Get-CimInstance Win32_PnPEntity | Where-Object { $_.HardwareID -contains 'Root\MttVDD' })) {
    'Installing the virtual monitor driver (needs administrator)'
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\install-driver.ps1`""
    if ($p.ExitCode -ne 0) { throw "Driver not installed: see $env:TEMP\install-driver.log" }
}

Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' TabletMonitor "`"$dir\TabletMonitor.exe`" --background"
Start-Process "$dir\TabletMonitor.exe" '--background'
"Installed in $dir. It starts with Windows; the icon is next to the clock."
