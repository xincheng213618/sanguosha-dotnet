@echo off
if exist "%~dp0src\CardGame.Web\package.json" (
    pwsh.exe -NoLogo -NoProfile -File "%~dp0tools\Start-Web.ps1" %*
) else (
    powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\Start-Game.ps1"
)
if errorlevel 1 pause
