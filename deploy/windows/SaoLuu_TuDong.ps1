param(
    [int]$RetentionDays = 30,
    [switch]$FailIfNotRunning
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "KiotDeployCommon.ps1")

$repoRoot = Get-KiotRepoRoot
Set-Location $repoRoot

$envMap = Read-EnvMap -EnvPath (Join-Path $repoRoot ".env")
$localDir = if ($envMap.ContainsKey("BACKUP_LOCAL_DIR") -and -not [string]::IsNullOrWhiteSpace($envMap["BACKUP_LOCAL_DIR"])) {
    $envMap["BACKUP_LOCAL_DIR"]
}
else {
    "C:\KiotLite_Backups"
}

New-Item -ItemType Directory -Path $localDir -Force | Out-Null
$logFile = Join-Path $localDir "backup.log"

function Write-BackupLog {
    param([string]$Message)
    $stamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    $line = "[$stamp] $Message"
    Add-Content -Path $logFile -Value $line -Encoding UTF8
    Write-Host $line
}

function Invoke-NativeQuiet {
    param([scriptblock]$Command)
    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        & $Command
    }
    finally {
        $ErrorActionPreference = $prevPref
    }
}

if (-not (Test-DockerDaemon)) {
    $msg = "Docker Desktop chua chay."
    if ($FailIfNotRunning) {
        Write-BackupLog "LOI: $msg"
        exit 1
    }
    Write-BackupLog "Bo qua sao luu: $msg"
    exit 0
}

$runningServices = Invoke-NativeQuiet { & docker compose ps --status running --services 2>$null }
if ($LASTEXITCODE -ne 0 -or -not ($runningServices -contains "app")) {
    $msg = "Container kiot-lite-app chua chay."
    if ($FailIfNotRunning) {
        Write-BackupLog "LOI: $msg"
        exit 1
    }
    Write-BackupLog "Bo qua sao luu: $msg"
    exit 0
}

Write-BackupLog "Bat dau tao ban sao luu (PostgreSQL + MinIO)..."
$execOutput = Invoke-NativeQuiet { & docker compose exec -T app dotnet KiotLite.Web.dll --run-backup 2>&1 }
if ($LASTEXITCODE -ne 0) {
    $errText = ($execOutput | ForEach-Object { $_.ToString() } | Out-String).Trim()
    Write-BackupLog "LOI tao ban sao luu: $errText"
    throw "Sao luu that bai: $errText"
}

if ($execOutput | Where-Object { $_.ToString() -match '^BACKUP_WARNING=MINIO_UNAVAILABLE$' }) {
    Write-BackupLog "CANH BAO: MinIO khong san sang luc sao luu; ban sao luu nay chi chua co so du lieu PostgreSQL, chua kem anh san pham."
}

$backupLine = ($execOutput | ForEach-Object { $_.ToString() } | Where-Object { $_ -match '^BACKUP_FILE=(.+)$' } | Select-Object -Last 1)
if (-not $backupLine -or -not ($backupLine -match '^BACKUP_FILE=(.+)$')) {
    $rawOut = ($execOutput | ForEach-Object { $_.ToString() } | Out-String).Trim()
    Write-BackupLog "LOI: Khong doc duoc duong dan file sao luu tu output: $rawOut"
    throw "Khong doc duoc duong dan file sao luu."
}

$containerPath = $Matches[1].Trim()
$fileName = [System.IO.Path]::GetFileName($containerPath)
$localTarget = Join-Path $localDir $fileName

$cpOutput = Invoke-NativeQuiet { & docker compose cp "app:$containerPath" "$localTarget" 2>&1 }
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $localTarget) -or ((Get-Item $localTarget).Length -le 0)) {
    $cpErr = ($cpOutput | ForEach-Object { $_.ToString() } | Out-String).Trim()
    Write-BackupLog "LOI: Khong the copy $containerPath ra ${localTarget}: $cpErr"
    throw "Copy ban sao luu ra may that bai."
}

# Xoa file .tar.gz tam trong container (van giu last-backup.json cho giao dien web MH-13)
Invoke-NativeQuiet { & docker compose exec -T app rm -f "$containerPath" 2>$null } | Out-Null

$sizeMb = [Math]::Round((Get-Item $localTarget).Length / 1MB, 2)
Write-BackupLog "Da luu ban sao luu cuc bo: $localTarget ($sizeMb MB)"

# Dong bo sang Google Drive neu tim thay thu muc Drive
$gdriveDir = Resolve-GoogleDriveBackupDir -ConfiguredDir ($envMap["BACKUP_GDRIVE_DIR"])
if ($gdriveDir) {
    try {
        New-Item -ItemType Directory -Path $gdriveDir -Force | Out-Null
        $gdriveTarget = Join-Path $gdriveDir $fileName
        Copy-Item -Path $localTarget -Destination $gdriveTarget -Force
        Write-BackupLog "Da chep sang Google Drive: $gdriveTarget"
    }
    catch {
        Write-BackupLog "CANH BAO: Khong chep duoc sang Google Drive ($gdriveDir): $($_.Exception.Message)"
    }
}
else {
    Write-BackupLog "Luu y: Chua thay thu muc Google Drive, chi luu cuc bo tai $localDir"
}

# Don dep cac ban cu hon RetentionDays ngay
$cutoff = (Get-Date).AddDays(-$RetentionDays)
foreach ($folder in @($localDir, $gdriveDir)) {
    if ($folder -and (Test-Path $folder)) {
        Get-ChildItem -Path $folder -Filter "kiot-backup-*.tar.gz" -File -ErrorAction SilentlyContinue |
            Where-Object { $_.LastWriteTime -lt $cutoff } |
            ForEach-Object {
                Remove-Item -Path $_.FullName -Force -ErrorAction SilentlyContinue
                Write-BackupLog "Da xoa ban sao luu cu (>$RetentionDays ngay): $($_.FullName)"
            }
    }
}

Write-BackupLog "Hoan tat sao luu."
