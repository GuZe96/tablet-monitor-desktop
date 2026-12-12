# Installa Tablet Monitor per l'utente corrente: programma, app sul tablet, driver del monitor, avvio con Windows.
# Chiede l'amministratore solo per il driver, e solo se manca. Si può rilanciare per aggiornare.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dir = "$env:LOCALAPPDATA\Programs\TabletMonitor"
function Invoke-Checked([string]$exe) {
    & $exe @args
    if ($LASTEXITCODE -ne 0) { throw "$exe $args : errore $LASTEXITCODE" }
}

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "$env:ProgramFiles\dotnet\dotnet.exe" }
$env:JAVA_HOME = "$env:ProgramFiles\Android\Android Studio\jbr"

# il programma aperto e il server adb tengono occupati i file
Get-Process TabletMonitor -ErrorAction SilentlyContinue | Stop-Process -Force
Get-Process adb -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$dir\*" } | Stop-Process -Force

Invoke-Checked $dotnet publish "$root\pc\TabletMonitor" -c Release -r win-x64 --self-contained -o $dir -v q --nologo
# con i sorgenti Android l'app si compila; altrimenti serve TabletMonitor.apk, dalla release dell'app
$apk = "$root\TabletMonitor.apk"
if (Test-Path "$root\android") {
    Push-Location "$root\android"
    try { Invoke-Checked .\gradlew.bat assembleDebug -q } finally { Pop-Location }
    $apk = "$root\android\app\build\outputs\apk\debug\app-debug.apk"
}

$adb = "$dir\adb.exe"
if (-not (Test-Path $adb)) { throw "adb.exe non copiato: installa Android platform-tools e rilancia" }
$serial = & $adb devices | Where-Object { $_ -match '\tdevice$' } | ForEach-Object { ($_ -split '\t')[0] } |
    Sort-Object { $_ -match ':|_adb-tls' } | Select-Object -First 1
if (-not (Test-Path $apk)) { Write-Warning "Manca $apk : app sul tablet non installata." }
elseif ($serial) { Invoke-Checked $adb -s $serial install -r $apk }
else { Write-Warning 'Nessun tablet collegato: app non installata. Collega il cavo e rilancia.' }

if (-not (Get-CimInstance Win32_PnPEntity | Where-Object { $_.HardwareID -contains 'Root\MttVDD' })) {
    'Installo il driver del monitor virtuale (richiede l''amministratore)'
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\installa-driver.ps1`""
    if ($p.ExitCode -ne 0) { throw "Driver non installato: vedi $env:TEMP\installa-driver.log" }
}

Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' TabletMonitor "`"$dir\TabletMonitor.exe`" --background"
Start-Process "$dir\TabletMonitor.exe" '--background'
"Installato in $dir. Si avvia con Windows; l'icona è vicino all'orologio."
