# Crea dist\TabletMonitor.exe: il programma in un solo file, con .NET e adb dentro.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "$env:ProgramFiles\dotnet\dotnet.exe" }

& $dotnet publish "$root\pc\TabletMonitor" -c Release -r win-x64 --self-contained -o "$root\dist" -v q --nologo `
    -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw "publish: errore $LASTEXITCODE" }
"Pronto: $root\dist\TabletMonitor.exe"
