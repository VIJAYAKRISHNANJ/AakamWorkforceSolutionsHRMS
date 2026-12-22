@echo off
rem Aakam HRMS - take a database backup now (the same backup that runs every night).
rem Backups are saved in C:\AakamHRMS\backups. Asks for administrator rights.
net session >nul 2>&1 || (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "C:\AakamHRMS\backup.ps1" -Reason manual
echo.
pause
