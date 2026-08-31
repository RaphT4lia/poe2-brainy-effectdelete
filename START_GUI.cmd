@echo off
setlocal
cd /d "%~dp0runtime"
if not exist "RuneRewardScanner.exe" (
  echo ERROR: runtime\RuneRewardScanner.exe not found.
  pause
  exit /b 1
)
start "POE2 Rune Reward Scanner" "RuneRewardScanner.exe" --gui
endlocal
