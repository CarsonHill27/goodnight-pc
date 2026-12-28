@echo off
if not exist "%~dp0files\setup.ps1" (
  echo Please unzip the whole folder first, then run this again.
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0files\setup.ps1"
pause
