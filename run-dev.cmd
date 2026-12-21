@echo off
rem Starts Aakam HRMS for local development in two Command Prompt windows:
rem   API  -> http://localhost:5080   (needs PostgreSQL running and api\src\Aakam.Hrms.Api\appsettings.Local.json)
rem   Web  -> http://localhost:5173   (open this in your browser)
rem Close the two windows (or press Ctrl+C in them) to stop.

setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul || (echo .NET SDK not found. Install it: winget install --id Microsoft.DotNet.SDK.10 --exact & exit /b 1)
where npm >nul 2>nul || (echo Node.js not found. Install it from https://nodejs.org & exit /b 1)

if not exist "api\src\Aakam.Hrms.Api\appsettings.Local.json" (
  echo Missing api\src\Aakam.Hrms.Api\appsettings.Local.json ^(database and sign-in settings^).
  echo Copy it from the machine where the project was set up, then run this again.
  exit /b 1
)

if not exist "web\node_modules" (
  echo Installing web packages ^(first run only^)...
  call npm --prefix web install || exit /b 1
)

start "Aakam HRMS - API" cmd /k "cd /d "%~dp0api" && dotnet run --project src\Aakam.Hrms.Api --launch-profile http"
start "Aakam HRMS - Web" cmd /k "cd /d "%~dp0web" && npm run dev"

echo.
echo Starting... the API window shows "Now listening on: http://localhost:5080" when ready.
echo Then open http://localhost:5173 in your browser.
rem wait ~8 seconds (ping works even where timeout cannot read the keyboard)
ping -n 9 127.0.0.1 >nul
start "" http://localhost:5173
endlocal
