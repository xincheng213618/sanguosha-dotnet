@echo off
pwsh.exe -NoLogo -NoProfile -File "%~dp0tools\Start-Web.ps1" %*
if errorlevel 1 pause
