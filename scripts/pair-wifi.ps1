# Pairs the tablet with the PC for wireless debugging (only once). See docs\wifi.md.
$ErrorActionPreference = 'Stop'
$adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
if (-not (Test-Path $adb)) { $adb = (Get-Command adb).Source }

'On the tablet: Developer options > Wireless debugging > Pair device with pairing code'
$address = Read-Host 'IP address and port shown in the pairing box (e.g. 192.168.1.20:37123)'
$code = Read-Host 'Pairing code (6 digits)'
& $adb pair $address $code
if ($LASTEXITCODE -ne 0) { throw 'Pairing failed: check address and code, and that PC and tablet are on the same network' }
'Done. Start the program: it will find the tablet without the cable.'
