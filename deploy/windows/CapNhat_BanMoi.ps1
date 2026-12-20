param(
    [string]$ImageTarPath = ""
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "KiotDeployCommon.ps1")

$repoRoot = Get-KiotRepoRoot
Set-Location $repoRoot

Write-Host "=== CAP NHAT PHIEN BAN MOI KIOT-LITE ===" -ForegroundColor Cyan

if (-not (Ensure-DockerReady -TimeoutSeconds 90)) {
    throw "Docker Desktop chua san sang."
}

$envMap = Read-EnvMap -EnvPath (Join-Path $repoRoot ".env")
$appPort = 8080
if ($envMap.ContainsKey("APP_PORT") -and [int]::TryParse($envMap["APP_PORT"], [ref]$appPort) -eq $false) {
    $appPort = 8080
}

Write-Host "[1/3] Sao luu du lieu truoc khi cap nhat..."
& (Join-Path $PSScriptRoot "SaoLuu_TuDong.ps1")

Write-Host "[2/3] Nap va khoi chay phien ban moi..."
if (-not [string]::IsNullOrWhiteSpace($ImageTarPath)) {
    if (-not (Test-Path $ImageTarPath)) {
        throw "Khong tim thay file image: $ImageTarPath"
    }
    & docker load -i $ImageTarPath
    if ($LASTEXITCODE -ne 0) {
        throw "docker load that bai."
    }
    & docker compose up -d --no-build
}
else {
    & docker compose up -d --build
}
if ($LASTEXITCODE -ne 0) {
    throw "docker compose up that bai."
}

Write-Host "[3/3] Cho he thong on dinh..."
if (-not (Wait-KiotHealth -Port $appPort -TimeoutSeconds 120)) {
    throw "Ung dung chua san sang sau cap nhat."
}

Write-Host "Cap nhat thanh cong!" -ForegroundColor Green
