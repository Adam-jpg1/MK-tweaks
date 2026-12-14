@echo off
setlocal
cd /d "%~dp0"
if not exist "runtime\node.exe" (
  echo Extract the entire ZIP before starting Tweaks.
  pause
  exit /b 1
)
"runtime\node.exe" --disable-warning=ExperimentalWarning "runtime\playtest.mjs" --portable
if errorlevel 1 pause
