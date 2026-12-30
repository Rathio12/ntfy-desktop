# Builds the Windows installer: runs the tests, then fills dist\ and zips it.
param([string]$Version = '1.1.0')
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)

dotnet test tests/NtfyTray.Core.Tests
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

Remove-Item dist -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish src/NtfyTray -c Release -r win-x64 --self-contained -p:Version=$Version `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

Copy-Item installer/*, LICENSE, NOTICE dist/
Compress-Archive dist/* ntfy-desktop-windows-x64.zip -Force
Write-Host 'Done. Run dist\Install.cmd, or share ntfy-desktop-windows-x64.zip.'
