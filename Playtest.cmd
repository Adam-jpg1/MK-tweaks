@echo off
cd /d "%~dp0"
where node >nul 2>nul || (echo Install Node.js 24 LTS and reopen this file. & pause & exit /b 1)
where dotnet >nul 2>nul || (echo Install .NET 10 x64 SDK and reopen this file. & pause & exit /b 1)
node playtest.mjs
if errorlevel 1 pause
