# Builds dist\TabletMonitor.exe: the program as a single file, with .NET and adb inside.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "$env:ProgramFiles\dotnet\dotnet.exe" }

& $dotnet publish "$root\pc\TabletMonitor" -c Release -r win-x64 --self-contained -o "$root\dist" -v q --nologo `
    -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw "publish: error $LASTEXITCODE" }
"Ready: $root\dist\TabletMonitor.exe"
