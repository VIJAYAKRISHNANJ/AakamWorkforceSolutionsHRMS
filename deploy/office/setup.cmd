@echo off
rem Installs or updates Aakam HRMS on this PC. Asks for administrator rights.
rem Optional: setup.cmd 8080   (choose the port staff will use; default 8080)
net session >nul 2>&1
if %errorlevel% neq 0 (
  echo Asking for administrator rights...
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -ArgumentList '%*' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup.ps1" %*
echo.
pause
