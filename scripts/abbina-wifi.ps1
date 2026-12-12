# Abbina il tablet al PC per il debug wireless (una volta sola). Vedi docs\wifi.md.
$ErrorActionPreference = 'Stop'
$adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
if (-not (Test-Path $adb)) { $adb = (Get-Command adb).Source }

'Sul tablet: Opzioni sviluppatore > Debug wireless > Abbina dispositivo con codice di abbinamento'
$address = Read-Host 'Indirizzo IP e porta mostrati nel riquadro di abbinamento (es. 192.168.1.20:37123)'
$code = Read-Host 'Codice di abbinamento (6 cifre)'
& $adb pair $address $code
if ($LASTEXITCODE -ne 0) { throw 'Abbinamento non riuscito: controlla indirizzo e codice, e che PC e tablet siano sulla stessa rete' }
'Fatto. Avvia il programma: troverà il tablet anche senza cavo.'
