# Compila, installa l'app sul tablet (USB) e trasmette il monitor virtuale.
# Il tunnel adb e l'avvio dell'app li fa il programma.
# Uso: scripts\prova.ps1              monitor virtuale (Ctrl+C per uscire)
#      scripts\prova.ps1 -Monitor 2   copia di un monitor esistente (elenco: TabletMonitor.exe --list)
param([int]$Monitor = -1)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
function Invoke-Checked([string]$exe) {
    & $exe @args
    if ($LASTEXITCODE -ne 0) { throw "$exe $args : errore $LASTEXITCODE" }
}

$adb = (Get-Command adb -ErrorAction SilentlyContinue).Source
if (-not $adb) { $adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe" }
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "$env:ProgramFiles\dotnet\dotnet.exe" }
$env:JAVA_HOME = "$env:ProgramFiles\Android\Android Studio\jbr"

# un server già aperto terrebbe occupati il file e la porta
Get-Process TabletMonitor -ErrorAction SilentlyContinue | Stop-Process -Force

Invoke-Checked $dotnet build "$root\pc\TabletMonitor" -v q --nologo
# con i sorgenti Android l'app si compila; altrimenti serve TabletMonitor.apk, dalla release dell'app
$apk = "$root\TabletMonitor.apk"
if (Test-Path "$root\android") {
    Push-Location "$root\android"
    try { Invoke-Checked .\gradlew.bat assembleDebug -q } finally { Pop-Location }
    $apk = "$root\android\app\build\outputs\apk\debug\app-debug.apk"
}

$pc = "$root\pc\TabletMonitor\bin\Debug\net10.0-windows10.0.22621.0\TabletMonitor.exe"
# con cavo e Wi-Fi insieme adb vuole sapere quale usare: prima il cavo
$serial = & $adb devices | Where-Object { $_ -match '\tdevice$' } | ForEach-Object { ($_ -split '\t')[0] } |
    Sort-Object { $_ -match ':|_adb-tls' } | Select-Object -First 1
if (-not $serial) { throw 'Nessun tablet: collega il cavo o accendi il debug wireless' }
if (Test-Path $apk) { Invoke-Checked $adb -s $serial install -r $apk }
Invoke-Checked $adb -s $serial shell setprop log.tag.TabletMonitor VERBOSE   # il tablet scarta i log sotto "errore"
# Out-Host: il programma non ha una sua console, e senza PowerShell non lo aspetterebbe
if ($Monitor -ge 0) { Invoke-Checked $pc --monitor $Monitor | Out-Host } else { Invoke-Checked $pc | Out-Host }
