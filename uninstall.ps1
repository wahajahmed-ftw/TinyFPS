# Removes TinyFPS: stops it, removes its startup task and its program folder.
# Settings in %APPDATA%\TinyFPS are kept unless you add -RemoveSettings.
param([string] $InstallDir = (Join-Path $env:ProgramFiles 'TinyFPS'), [switch] $RemoveSettings)
$ErrorActionPreference = 'Stop'

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) {
    Write-Host "TinyFPS needs admin rights to uninstall. Click Yes on the Windows prompt."
    $argList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-InstallDir', "`"$InstallDir`"")
    if ($RemoveSettings) { $argList += '-RemoveSettings' }
    try { $p = Start-Process powershell.exe -Verb RunAs -Wait -PassThru -ArgumentList $argList }
    catch { Write-Host "Uninstall cancelled." -ForegroundColor Yellow; exit 1 }
    if ($p.ExitCode -eq 0) { Write-Host "TinyFPS has been removed." -ForegroundColor Green }
    else { Write-Host "Uninstall failed (code $($p.ExitCode))." -ForegroundColor Red }
    exit $p.ExitCode
}

try {
    Get-Process TinyFPS -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill(); $_.WaitForExit(5000) | Out-Null }

    $pm = Join-Path $InstallDir 'PresentMon.exe'
    if (Test-Path $pm) {
        # Close the frame-capture session TinyFPS left open, if any.
        Start-Process $pm -ArgumentList '--terminate_existing_session', '--session_name', 'TinyFPS' -WindowStyle Hidden -Wait
    }

    schtasks.exe /Delete /TN TinyFPS /F 2>$null | Out-Null

    # Only remove a folder that really is a TinyFPS install.
    if (Test-Path (Join-Path $InstallDir 'TinyFPS.exe')) {
        Remove-Item $InstallDir -Recurse -Force
        Write-Host "Removed $InstallDir"
    }
    if ($RemoveSettings) {
        $data = Join-Path $env:APPDATA 'TinyFPS'
        if (Test-Path $data) { Remove-Item $data -Recurse -Force; Write-Host "Removed $data" }
    }
}
catch {
    Write-Host "Uninstall failed: $($_.Exception.Message)" -ForegroundColor Red
    Read-Host "Press Enter to close"
    exit 1
}
