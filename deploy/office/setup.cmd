@echo off
rem Installs or updates Aakam HRMS on this PC. Asks for administrator rights.
rem Optional: setup.cmd 8080   (choose the port staff will use; default 8080)
net session >nul 2>&1
if %errorlevel% neq 0 (
  echo Asking for administrator rights...
  if "%~1"=="" (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  ) else (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -ArgumentList '%*' -Verb RunAs"
  )
  if errorlevel 1 (
    echo.
    echo Could not get administrator rights. Right-click setup.cmd and choose "Run as administrator".
    pause
  )
  exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup.ps1" %*
echo.
pause