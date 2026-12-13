#Requires -RunAsAdministrator
# Installs the virtual monitor: Virtual-Display-Driver (MIT), created with nefcon (MIT).
param([string]$Log = "$env:TEMP\installa-driver.log")
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Start-Transcript $Log | Out-Null
try {
    # Only an administrator can write in Program Files: verified files cannot be swapped.
    $dir = "$env:ProgramFiles\TabletMonitor\driver"
    if (Test-Path $dir) { Remove-Item -Recurse -Force $dir }
    New-Item -ItemType Directory $dir | Out-Null

    $files = @{
        'vdd.zip'    = @('https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/26.12.3/VirtualDisplayDriver-x64.Driver.Only.zip',
                         '9238068c6288e05445381e7bfb111d71e1a554d44f5f9293d5156d181c83c066')
        'nefcon.zip' = @('https://github.com/nefarius/nefcon/releases/download/v1.21.1/nefcon_v1.21.1.zip',
                         '28292f4b1417484db6ad23c47ffc18ea99d3de3bdb3bbbe60c8ed11703a3780a')
    }
    foreach ($name in $files.Keys) {
        $url, $hash = $files[$name]
        Invoke-WebRequest $url -OutFile "$dir\$name" -UseBasicParsing
        if ((Get-FileHash "$dir\$name").Hash -ne $hash) { throw "SHA-256 hash differs from the expected one: $name" }
        Expand-Archive "$dir\$name" "$dir\$($name -replace '\.zip$')"
    }

    $signed = @{
        "$dir\vdd\MttVDD.cat"          = 'CN=SignPath Foundation,*'
        "$dir\vdd\MttVDD.dll"          = 'CN=SignPath Foundation,*'
        "$dir\nefcon\x64\nefconc.exe"  = 'CN=Nefarius Software Solutions*'
    }
    foreach ($file in $signed.Keys) {
        $s = Get-AuthenticodeSignature $file
        if ($s.Status -ne 'Valid' -or $s.SignerCertificate.Subject -notlike $signed[$file]) { throw "Invalid signature: $file" }
    }

    # If system protection is off, this stops before touching any driver.
    Checkpoint-Computer -Description 'Tablet Monitor: virtual monitor driver' -RestorePointType DEVICE_DRIVER_INSTALL

    $config = 'C:\VirtualDisplayDriver'
    New-Item -ItemType Directory -Force $config | Out-Null
    if (-not (Test-Path "$config\vdd_settings.xml")) { Copy-Item "$dir\vdd\vdd_settings.xml" $config }

    & "$dir\nefcon\x64\nefconc.exe" install "$dir\vdd\MttVDD.inf" 'Root\MttVDD' --no-duplicates
    if ($LASTEXITCODE -notin 0, 3010) { throw "nefconc returned $LASTEXITCODE" }
    if ($LASTEXITCODE -eq 3010) { 'RESTART REQUIRED' }
    'INSTALLATION COMPLETE'
}
catch { "ERROR: $_"; exit 1 }
finally { Stop-Transcript | Out-Null }
