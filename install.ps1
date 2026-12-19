# Installs (or updates) TinyFPS and starts it. Asks for admin rights once.
#
# The default folder, C:\Program Files\TinyFPS, can only be changed by admins. That matters because
# TinyFPS runs with admin rights: a folder anyone can write to would let other programs swap the file.
# Settings live in %APPDATA%\TinyFPS and are kept when you update.
param([string] $InstallDir = (Join-Path $env:ProgramFiles 'TinyFPS'))
$ErrorActionPreference = 'Stop'

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    Write-Host "TinyFPS needs admin rights to install. Click Yes on the Windows prompt."
    try {
        $p = Start-Process powershell.exe -Verb RunAs -Wait -PassThru -ArgumentList @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-InstallDir', "`"$InstallDir`"")
    }
    catch { Write-Host "Install cancelled." -ForegroundColor Yellow; exit 1 }
    if ($p.ExitCode -eq 0) {
        Write-Host "TinyFPS is installed and running." -ForegroundColor Green
        Write-Host "Its icon (three green bars) is in the system tray. Start a game and it appears in the top-right corner."
    }
    else { Write-Host "Install failed (code $($p.ExitCode))." -ForegroundColor Red }
    exit $p.ExitCode
}

try {
    # Files come from this folder (release zip) or from .\dist (after build.ps1).
    $from = $PSScriptRoot
    if (-not (Test-Path (Join-Path $from 'TinyFPS.exe'))) { $from = Join-Path $PSScriptRoot 'dist' }
    if (-not (Test-Path (Join-Path $from 'TinyFPS.exe'))) { throw "TinyFPS.exe not found. Run build.ps1 first." }

    Get-Process TinyFPS -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill(); $_.WaitForExit(5000) | Out-Null }

    New-Item -ItemType Directory -Force $InstallDir | Out-Null
    $files = 'TinyFPS.exe', 'PresentMon.exe', 'LICENSE', 'THIRD-PARTY-NOTICES.md'
    foreach ($f in $files) { Copy-Item (Join-Path $from $f) $InstallDir -Force }
    Copy-Item (Join-Path $PSScriptRoot 'uninstall.ps1') $InstallDir -Force

    Start-Process (Join-Path $InstallDir 'TinyFPS.exe') -WorkingDirectory $InstallDir
    Write-Host "Installed to $InstallDir and started."
}
catch {
    Write-Host "Install failed: $($_.Exception.Message)" -ForegroundColor Red
    Read-Host "Press Enter to close"
    exit 1
}
