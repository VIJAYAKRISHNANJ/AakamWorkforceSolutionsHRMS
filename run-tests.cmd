@echo off
rem Runs the automated API tests. Each run creates a temporary PostgreSQL database and deletes it afterwards.
rem Needs PostgreSQL running and api\src\Aakam.Hrms.Api\appsettings.Local.json. The database login in that file
rem must be allowed to create databases (once, as postgres):  ALTER ROLE aakam_dev CREATEDB;
setlocal
cd /d "%~dp0api"
dotnet test Aakam.Hrms.slnx --logger "console;verbosity=normal"
set "RESULT=%errorlevel%"
echo.
if "%RESULT%"=="0" (echo ALL TESTS PASSED) else (echo SOME TESTS FAILED - see the messages above)
endlocal & exit /b %RESULT%
