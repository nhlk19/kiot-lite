@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0CapNhat_BanMoi.ps1" %*
if errorlevel 1 (
    echo.
    echo Cap nhat that bai. Du lieu cu da duoc sao luu truoc do.
    pause
) else (
    echo.
    pause
)
