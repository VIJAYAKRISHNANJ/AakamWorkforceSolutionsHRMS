@echo off
rem Removes the Aakam HRMS Windows service and firewall rule.
rem Keeps C:\AakamHRMS (settings) and the database, so a later setup.cmd picks up where it left off.
net session >nul 2>&1
if %errorlevel% neq 0 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
sc.exe stop AakamHRMS >nul 2>&1
sc.exe delete AakamHRMS
powershell -NoProfile -Command "Get-NetFirewallRule -DisplayName 'Aakam HRMS' -ErrorAction SilentlyContinue | Remove-NetFirewallRule"
echo Aakam HRMS service and firewall rule removed. C:\AakamHRMS and the database were kept.
pause
