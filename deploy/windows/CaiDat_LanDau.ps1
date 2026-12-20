param(
    [switch]$UseLoadedImage
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "KiotDeployCommon.ps1")

$repoRoot = Get-KiotRepoRoot
Set-Location $repoRoot

Write-Host "=== CAI DAT LAN DAU KIOT-LITE (LOCAL + TAILSCALE + GOOGLE DRIVE BACKUP) ===" -ForegroundColor Cyan

Write-Host "[1/5] Kiem tra Docker Desktop..."
if (-not (Ensure-DockerReady -TimeoutSeconds 120)) {
    throw "Docker Desktop chua san sang. Hay mo Docker Desktop va thu lai."
}

$envFile = Join-Path $repoRoot ".env"
$envExample = Join-Path $repoRoot ".env.example"
if (-not (Test-Path $envFile)) {
    Write-Host "[2/5] Tao file .env voi mat khau ngau nhien 32 ky tu..."
    $pgPass = New-RandomAlphanumericSecret -Length 32
    $minioPass = New-RandomAlphanumericSecret -Length 32
    $content = Get-Content -Path $envExample -Raw -Encoding UTF8
    $content = $content -replace 'POSTGRES_PASSWORD=.*', "POSTGRES_PASSWORD=$pgPass"
    $content = $content -replace 'MINIO_ROOT_PASSWORD=.*', "MINIO_ROOT_PASSWORD=$minioPass"
    [System.IO.File]::WriteAllText($envFile, $content, (New-Object System.Text.UTF8Encoding $false))
}
else {
    Write-Host "[2/5] Da co file .env, giu nguyen cau hinh hien tai."
}

$envMap = Read-EnvMap -EnvPath $envFile
$appPort = 8080
if ($envMap.ContainsKey("APP_PORT") -and [int]::TryParse($envMap["APP_PORT"], [ref]$appPort) -eq $false) {
    $appPort = 8080
}

Write-Host "[3/5] Khoi chay he thong Docker..."
if ($UseLoadedImage) {
    & docker compose up -d --no-build
}
else {
    & docker compose up -d --build
}
if ($LASTEXITCODE -ne 0) {
    throw "docker compose up that bai (ma loi $LASTEXITCODE)."
}

Write-Host "[4/5] Cho he thong san sang tai http://127.0.0.1:$appPort/health ..."
if (-not (Wait-KiotHealth -Port $appPort -TimeoutSeconds 120)) {
    throw "Ung dung chua phan hoi /health sau 120 giay. Kiem tra bang lenh: docker compose logs app"
}

Write-Host "[5/5] Tao icon Desktop va lich sao luu tu dong 23:00..."

# Tao shortcut ngoai Desktop: "Quan ly Cua hang.lnk"
$shortcutName = ("Qu" + [char]0x1EA3 + "n l" + [char]0x00FD + " C" + [char]0x1EED + "a h" + [char]0x00E0 + "ng.lnk")
$desktopDir = [Environment]::GetFolderPath("Desktop")
$shortcutPath = Join-Path $desktopDir $shortcutName
$launcherScript = Join-Path $PSScriptRoot "Mo_Kiot.ps1"

$wsh = New-Object -ComObject WScript.Shell
$sc = $wsh.CreateShortcut($shortcutPath)
$sc.TargetPath = "powershell.exe"
$sc.Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$launcherScript`""
$sc.WorkingDirectory = $repoRoot
$sc.WindowStyle = 7
$browserExe = Find-BrowserExe
if ($browserExe) {
    $sc.IconLocation = "$browserExe,0"
}
$sc.Save()

# Dang ky Task Scheduler chay sao luu moi ngay luc 23:00
$backupScript = Join-Path $PSScriptRoot "SaoLuu_TuDong.ps1"
$taskAction = New-ScheduledTaskAction `
    -Execute "powershell.exe" `
    -Argument "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$backupScript`"" `
    -WorkingDirectory $repoRoot
$taskTrigger = New-ScheduledTaskTrigger -Daily -At "23:00"
$taskSettings = New-ScheduledTaskSettingsSet `
    -StartWhenAvailable `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit (New-TimeSpan -Minutes 15)
Register-ScheduledTask `
    -TaskName "KiotLite_AutoBackup_2300" `
    -Action $taskAction `
    -Trigger $taskTrigger `
    -Settings $taskSettings `
    -Description "Sao luu tu dong du lieu Kiot-Lite (PostgreSQL + MinIO) luc 23:00 hang ngay" `
    -Force | Out-Null

# Cau hinh Tailscale Serve neu da cai va dang nhap Tailscale
$tsExe = Find-TailscaleExe
if ($tsExe) {
    try {
        $prevPref = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        $tsStatusJson = & $tsExe status --json 2>$null
        $tsStatusExit = $LASTEXITCODE
        $ErrorActionPreference = $prevPref

        if ($tsStatusExit -eq 0 -and $tsStatusJson) {
            $tsStatus = $tsStatusJson | ConvertFrom-Json
            if ($tsStatus.BackendState -eq "Running" -and $tsStatus.Self -and $tsStatus.Self.DNSName) {
                $prevPref = $ErrorActionPreference
                $ErrorActionPreference = "Continue"
                $tsServeOut = & $tsExe serve --bg "http://127.0.0.1:$appPort" 2>&1
                $tsServeExit = $LASTEXITCODE
                $ErrorActionPreference = $prevPref

                $dns = $tsStatus.Self.DNSName.TrimEnd('.')
                if ($tsServeExit -eq 0) {
                    Write-Host ""
                    Write-Host ">>> LINK TRUY CAP DIEN THOAI (TAILSCALE HTTPS RIENG TU):" -ForegroundColor Green
                    Write-Host "    https://$dns" -ForegroundColor Yellow
                    Write-Host "    (Chi may tinh nay va dien thoai cung tai khoan Tailscale moi vao duoc)" -ForegroundColor Gray
                }
                else {
                    $errDetail = ($tsServeOut | ForEach-Object { $_.ToString() } | Out-String).Trim()
                    Write-Host "[Luu y] Cau hinh Tailscale Serve that bai (ma loi $tsServeExit): $errDetail" -ForegroundColor Yellow
                    Write-Host "    Hay bat HTTPS Certificates trong Tailscale Admin va chay lai:" -ForegroundColor Yellow
                    Write-Host "    tailscale serve --bg http://127.0.0.1:$appPort" -ForegroundColor Yellow
                }
            }
            else {
                Write-Host "[Luu y] Tailscale da cai nhung chua dang nhap. Hay dang nhap Tailscale roi chay lai:" -ForegroundColor Yellow
                Write-Host "    tailscale serve --bg http://127.0.0.1:$appPort" -ForegroundColor Yellow
            }
        }
    }
    catch {
        Write-Host "[Luu y] Khong the tu cau hinh Tailscale Serve: $($_.Exception.Message)" -ForegroundColor Yellow
    }
}
else {
    Write-Host "[Luu y] Chua cai Tailscale. Neu muon dung tren dien thoai, hay cai Tailscale va chay:" -ForegroundColor Yellow
    Write-Host "    tailscale serve --bg http://127.0.0.1:$appPort" -ForegroundColor Yellow
}

$gdriveDir = Resolve-GoogleDriveBackupDir -ConfiguredDir ($envMap["BACKUP_GDRIVE_DIR"])
if ($gdriveDir) {
    Write-Host ">>> Tu dong sao luu Google Drive tai: $gdriveDir" -ForegroundColor Green
}
else {
    Write-Host "[Luu y] Chua phat hien o Google Drive. Ban backup se luu tai C:\KiotLite_Backups (hay cai Google Drive for Desktop va dien BACKUP_GDRIVE_DIR trong .env neu can)." -ForegroundColor Yellow
}

Write-Host ""
Write-Host "HOAN TAT! Icon da co ngoai Desktop. Dang nhap lan dau voi tai khoan admin / 123456 va DOI MAT KHAU NGAY." -ForegroundColor Green
