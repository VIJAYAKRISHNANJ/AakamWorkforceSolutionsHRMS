@echo off
rem Aakam HRMS - restore the database from a backup. Needs administrator rights.
rem Without arguments it lists the backups in C:\AakamHRMS\backups and asks which one.
rem To restore a copy from elsewhere, open Command Prompt as administrator and run:
rem   C:\AakamHRMS\restore.cmd -File "D:\HRMS-Backups\aakam-hrms-20260101-2100.dump"
net session >nul 2>&1
if %errorlevel% neq 0 (
  if not "%~1"=="" (
    echo To restore a file from elsewhere, open Command Prompt as administrator and run this command there.
    pause
    exit /b
  )
  echo Asking for administrator rights...
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  if errorlevel 1 (
    echo.
    echo Could not get administrator rights. Right-click restore.cmd and choose "Run as administrator".
    pause
  )
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "C:\AakamHRMS\restore.ps1" %*
echo.
pause