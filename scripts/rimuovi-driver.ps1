#Requires -RunAsAdministrator
# Removes the virtual monitor and everything installa-driver.ps1 added.
param([string]$Log = "$env:TEMP\rimuovi-driver.log")
$ErrorActionPreference = 'Stop'
Start-Transcript $Log | Out-Null
try {
    $dir = "$env:ProgramFiles\TabletMonitor\driver"
    $nefcon = "$dir\nefcon\x64\nefconc.exe"
    & $nefcon remove 'Root\MttVDD'
    "device removal: $LASTEXITCODE"
    & $nefcon --remove-driver-store-package --inf-name mttvdd.inf
    "package removal: $LASTEXITCODE"
    Remove-Item -Recurse -Force 'C:\VirtualDisplayDriver', "$env:ProgramFiles\TabletMonitor"
    'REMOVAL COMPLETE'
}
catch { "ERROR: $_"; exit 1 }
finally { Stop-Transcript | Out-Null }
