# Runs the tests, then builds ntfy-desktop-setup.exe (needs Inno Setup 6) and the update zip.
param([string]$Version = '1.3.0')
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)

dotnet test tests/NtfyTray.Core.Tests
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

Remove-Item dist -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish src/NtfyTray -c Release -r win-x64 --self-contained -p:Version=$Version `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

Copy-Item LICENSE, NOTICE dist/
Compress-Archive dist/* ntfy-desktop-windows-x64.zip -Force

$iscc = "${env:LOCALAPPDATA}\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Install Inno Setup 6 first: winget install JRSoftware.InnoSetup' }
& $iscc /Qp "/DAppVersion=$Version" installer\ntfy-desktop.iss
if ($LASTEXITCODE -ne 0) { throw 'The installer was not built.' }
Write-Host 'Done: ntfy-desktop-setup.exe'
