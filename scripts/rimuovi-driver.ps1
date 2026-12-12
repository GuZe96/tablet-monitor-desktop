#Requires -RunAsAdministrator
# Toglie il monitor virtuale e tutto quello che installa-driver.ps1 ha messo.
param([string]$Log = "$env:TEMP\rimuovi-driver.log")
$ErrorActionPreference = 'Stop'
Start-Transcript $Log | Out-Null
try {
    $dir = "$env:ProgramFiles\TabletMonitor\driver"
    $nefcon = "$dir\nefcon\x64\nefconc.exe"
    & $nefcon remove 'Root\MttVDD'
    "rimozione dispositivo: $LASTEXITCODE"
    & $nefcon --remove-driver-store-package --inf-name mttvdd.inf
    "rimozione pacchetto: $LASTEXITCODE"
    Remove-Item -Recurse -Force 'C:\VirtualDisplayDriver', "$env:ProgramFiles\TabletMonitor"
    'RIMOZIONE COMPLETATA'
}
catch { "ERRORE: $_"; exit 1 }
finally { Stop-Transcript | Out-Null }
