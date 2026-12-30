# Installs ntfy-desktop for the current user (no admin rights needed), or removes it with -Uninstall.
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'

$folder = Join-Path $env:LOCALAPPDATA 'Programs\ntfy-desktop'
$exe = Join-Path $folder 'ntfy-desktop.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'ntfy-desktop.lnk'

# Close the installed copy so its file can be replaced.
Get-Process ntfy-desktop -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | ForEach-Object {
    Stop-Process -Id $_.Id -Confirm:$false
    $_.WaitForExit()
}

if ($Uninstall) {
    Remove-ItemProperty $runKey -Name ntfy-desktop -ErrorAction SilentlyContinue
    Remove-Item $shortcut, $folder -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "Removed. Your topics and history are still in $env:APPDATA\ntfy-desktop."
    return
}

$fresh = -not (Test-Path $exe)
New-Item -ItemType Directory -Force $folder | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'ntfy-desktop.exe') $exe -Force

$link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
$link.TargetPath = $exe
$link.Save()

# Start at login: on for a fresh install. On an update, keep the user's choice.
if ($fresh -or (Get-ItemProperty $runKey -Name ntfy-desktop -ErrorAction SilentlyContinue)) {
    Set-ItemProperty $runKey -Name ntfy-desktop -Value "`"$exe`" --background"
}

Start-Process $exe
Write-Host 'Installed. ntfy-desktop is in the tray next to the clock, and in the Start menu.'
