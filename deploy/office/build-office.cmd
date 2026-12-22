@echo off
rem Builds the office install package: dist-office\AakamHRMS
rem   app\        the program (no .NET install needed on the office PC) with the web app inside wwwroot
rem   setup.cmd   run on the office PC as administrator to install or update
rem Copy the whole AakamHRMS folder to the office PC (USB drive or network share).

setlocal
cd /d "%~dp0..\.."
set "OUT=%CD%\dist-office\AakamHRMS"

where dotnet >nul 2>nul || (echo .NET SDK not found. & exit /b 1)
where npm >nul 2>nul || (echo Node.js not found. & exit /b 1)

echo [1/4] Building the web app...
call npm --prefix web install --no-audit --no-fund || exit /b 1
call npm --prefix web run build || exit /b 1

echo [2/4] Building the program (Windows x64, self-contained)...
if exist "%OUT%" rmdir /s /q "%OUT%"
dotnet publish api\src\Aakam.Hrms.Api -c Release -r win-x64 --self-contained true -o "%OUT%\app" -p:DebugType=none || exit /b 1

echo [3/4] Adding the web app...
xcopy /e /i /q /y "web\dist" "%OUT%\app\wwwroot" >nul || exit /b 1
rem Development-only settings must never ship
if exist "%OUT%\app\appsettings.Local.json" del /q "%OUT%\app\appsettings.Local.json"
if exist "%OUT%\app\appsettings.Development.json" del /q "%OUT%\app\appsettings.Development.json"

echo [4/4] Adding install scripts...
copy /y "deploy\office\setup.cmd" "%OUT%\" >nul
copy /y "deploy\office\setup.ps1" "%OUT%\" >nul
copy /y "deploy\office\uninstall.cmd" "%OUT%\" >nul
copy /y "deploy\office\README-OFFICE.txt" "%OUT%\" >nul
for %%f in (backup.ps1 restore.ps1 backup.cmd restore.cmd ADMIN-GUIDE.md) do copy /y "deploy\office\%%f" "%OUT%\" >nul
for /f %%v in ('git rev-parse --short HEAD 2^>nul') do echo %%v> "%OUT%\VERSION.txt"

echo.
echo Done: %OUT%
echo Copy that folder to the office PC and run setup.cmd there.
endlocal
