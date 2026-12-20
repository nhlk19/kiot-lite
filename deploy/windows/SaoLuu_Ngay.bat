@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0SaoLuu_TuDong.ps1" -FailIfNotRunning
if errorlevel 1 (
    echo.
    echo Sao luu gap loi. Hay xem chi tiet trong C:\KiotLite_Backups\backup.log
    pause
) else (
    echo.
    echo Sao luu thanh cong!
    pause
)
