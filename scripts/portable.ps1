# Builds dist\TabletMonitor.exe: the program as a single file, with .NET, adb and the tablet app inside.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "$env:ProgramFiles\dotnet\dotnet.exe" }

if (-not (Test-Path "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe")) { throw 'adb.exe missing: install Android platform-tools and run again' }
if (-not (Test-Path "$root\TabletMonitor.apk") -and -not (Test-Path "$root\..\tablet-monitor-android\TabletMonitor.apk")) {
    Write-Warning 'TabletMonitor.apk missing: the program will not be able to install the tablet app.'
}

& $dotnet publish "$root\pc\TabletMonitor" -c Release -r win-x64 --self-contained -o "$root\dist" -v q --nologo `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw "publish: error $LASTEXITCODE" }
"Ready: $root\dist\TabletMonitor.exe"
