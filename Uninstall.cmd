@echo off
rem Double-click to remove TinyFPS. Your settings in %APPDATA%\TinyFPS are kept.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1"
echo.
pause
