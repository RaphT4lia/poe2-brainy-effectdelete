@echo off
setlocal
cd /d "%~dp0runtime"
RuneRewardScanner.exe --self-test
echo.
echo Expected: RUNE_SCANNER_SELFTEST=PASS
pause
endlocal
