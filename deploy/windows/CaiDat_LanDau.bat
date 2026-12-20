@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0CaiDat_LanDau.ps1"
if errorlevel 1 (
    echo.
    echo Co loi xay ra khi cai dat. Vui long chup anh man hinh gui cho nguoi ho tro.
    pause
) else (
    echo.
    pause
)
