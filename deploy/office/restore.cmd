@echo off
rem Aakam HRMS - restore the database from a backup. Asks for administrator rights.
rem Without arguments it lists the backups in C:\AakamHRMS\backups and asks which one.
rem To restore a copy from elsewhere:  restore.cmd -File "D:\HRMS-Backups\aakam-hrms-20260101-2100.dump"
net session >nul 2>&1 || (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -ArgumentList '%*' -Verb RunAs"
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "C:\AakamHRMS\restore.ps1" %*
echo.
pause
